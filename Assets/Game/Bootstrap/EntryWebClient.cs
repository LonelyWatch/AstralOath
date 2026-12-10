using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Scripting;

namespace AstralOath.Client.Bootstrap
{
    internal sealed class EntryWebClient
    {
        internal const string RealmId = "undying-memory";
        private readonly Uri endpoint;

        internal EntryWebClient(Uri endpoint) => this.endpoint = endpoint;
        internal Uri Endpoint => endpoint;

        internal async Task<Policy> ProbeAsync(CancellationToken token)
        {
            try
            {
                var policy = await SendAsync<Policy>("version", null, null, token, 3);
                if (policy == null || !IsRealmId(policy.realmId))
                    throw new EntryRequestException("invalid_version");
                if (!string.IsNullOrWhiteSpace(policy.minimumAppVersion)) ReadVersion(policy.minimumAppVersion);
                return policy;
            }
            catch (EntryRequestException error) when (error.Code != "network" && error.Code != "rate_limited" && error.Code != "invalid_version")
            {
                throw new EntryRequestException(error.Code == "invalid_response" ? "invalid_version" : "network");
            }
        }

        private static bool IsRealmId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 32) return false;
            foreach (char c in value)
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-' || c == '_' || c == '.'))
                    return false;
            return true;
        }

        internal Task<Policy> ReadPolicyAsync(CancellationToken token) =>
            SendAsync<Policy>("version", null, null, token);

        internal async Task<Policy> ReadGuestPolicyAsync(CancellationToken token)
        {
            // Use the same managed HTTP stack as the signed content updater on Windows.
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = !endpoint.IsLoopback })
            {
                Timeout = TimeSpan.FromSeconds(3),
                MaxResponseContentBufferSize = 8192
            };
            try
            {
                using var response = await client.GetAsync(new Uri(endpoint, "/api/entry/version"), token);
                if (response.StatusCode == HttpStatusCode.NotFound || response.StatusCode == HttpStatusCode.NoContent)
                    return null;
                if (!response.IsSuccessStatusCode)
                {
                    Debug.LogWarning($"Game version check returned HTTP {(int)response.StatusCode}.");
                    throw new EntryRequestException(response.StatusCode == HttpStatusCode.TooManyRequests ? "rate_limited" : "network");
                }
                var json = await response.Content.ReadAsStringAsync();
                token.ThrowIfCancellationRequested();
                return ReadJson<Policy>(json) ?? throw new EntryRequestException("invalid_version");
            }
            catch (HttpRequestException) when (!token.IsCancellationRequested)
            {
                return null;
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                return null;
            }
        }

        internal Task RequestCodeAsync(string email, CancellationToken token) =>
            SendAsync<Reply>("email-code", new Credentials { email = email }, null, token);

        internal async Task<string> AuthenticateAsync(EntryAuthAction action, bool register, CancellationToken token)
        {
            var request = new Credentials { password = action.Password };
            if (register)
            {
                request.username = action.Account?.Trim();
                request.email = action.Email?.Trim();
                request.code = action.Code?.Trim();
            }
            else request.account = action.Account?.Trim();

            var reply = await SendAsync<Reply>(register ? "register" : "login", request, null, token);
            if (string.IsNullOrWhiteSpace(reply?.token)) throw new EntryRequestException("invalid_response");
            return reply.token;
        }

        internal async Task<GameAccountSession> SelectRealmAsync(string admissionToken, string appVersion, CancellationToken token)
        {
            var reply = await SendAsync<Reply>("select-realm", new Realm { realmId = RealmId, appVersion = appVersion }, admissionToken, token);
            if (string.IsNullOrWhiteSpace(reply?.token) || string.IsNullOrWhiteSpace(reply.player?.id) ||
                string.IsNullOrWhiteSpace(reply.player.displayName))
                throw new EntryRequestException("invalid_response");
            return new GameAccountSession(reply.token, reply.player.id, reply.player.displayName, reply.player.avatarId);
        }

        internal static bool RequiresNewPlayer(string current, string minimum)
        {
            if (string.IsNullOrWhiteSpace(minimum)) return false;
            return ReadVersion(current).CompareTo(ReadVersion(minimum)) < 0;
        }

        private static Version ReadVersion(string value)
        {
            if (!Version.TryParse(value, out var version))
                throw new EntryRequestException("invalid_version");
            return new Version(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
        }

        private async Task<T> SendAsync<T>(string path, object data, string bearer, CancellationToken token, int timeoutSeconds = 20) where T : class
        {
            token.ThrowIfCancellationRequested();
            var uri = new Uri(endpoint, "/api/entry/" + path);
            using var request = new UnityWebRequest(uri, data == null ? "GET" : "POST")
            {
                timeout = timeoutSeconds,
                redirectLimit = 0,
                downloadHandler = new DownloadHandlerBuffer()
            };
            if (data != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(data)));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            request.SetRequestHeader("Accept", "application/json");
            if (!string.IsNullOrEmpty(bearer)) request.SetRequestHeader("Authorization", "Bearer " + bearer);

            var operation = request.SendWebRequest();
            if (!operation.isDone)
            {
                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                void Complete(AsyncOperation _) => completion.TrySetResult(true);
                operation.completed += Complete;
                try
                {
                    using var stop = token.Register(() => completion.TrySetCanceled(token));
                    await completion.Task;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    request.Abort();
                    throw;
                }
                finally { operation.completed -= Complete; }
            }
            token.ThrowIfCancellationRequested();
            if (request.result != UnityWebRequest.Result.Success)
            {

                // Display only our local, approved copy. Never display or log a raw authentication response.
                if (request.responseCode >= 400)
                {
                    var reply = ReadJson<Reply>(request.downloadHandler.text);
                    throw new EntryRequestException(reply?.code ?? (request.responseCode == 429 ? "rate_limited" : "network"));
                }
                throw new EntryRequestException("network");
            }
            if (request.responseCode == 204) return null;
            return ReadJson<T>(request.downloadHandler.text) ?? throw new EntryRequestException("invalid_response");
        }

        private static T ReadJson<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > 8192) return null;
            try { return JsonUtility.FromJson<T>(json); }
            catch (ArgumentException) { return null; }
        }

        [Serializable, Preserve] internal sealed class Policy { public string minimumAppVersion, realmId; }
        [Serializable, Preserve] private sealed class Credentials { public string account, username, email, password, code; }
        [Serializable, Preserve] private sealed class Realm { public string realmId, appVersion; }
        [Serializable, Preserve] private sealed class Reply { public string token, code; public Player player; }
        [Serializable, Preserve] private sealed class Player { public string id, displayName, avatarId; }
    }

    internal sealed class EntryRequestException : IOException
    {
        internal string Code { get; }
        internal EntryRequestException(string code) : base("Entry request failed.") => Code = code;
    }
}
