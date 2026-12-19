using System;
using System.IO;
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

        internal static HttpClientHandler CreateHttpHandler(Uri address) => new HttpClientHandler
        {
            UseProxy = !address.IsLoopback,
            AllowAutoRedirect = false,
            UseCookies = false
        };

        private static async Task<T> SendLocalAsync<T>(Uri uri, object data, string bearer,
            CancellationToken token, int timeoutSeconds) where T : class
        {
            using var client = new HttpClient(CreateHttpHandler(uri))
            {
                Timeout = TimeSpan.FromSeconds(timeoutSeconds),
                MaxResponseContentBufferSize = 4 * 8192
            };
            using var request = new HttpRequestMessage(data == null ? HttpMethod.Get : HttpMethod.Post, uri);
            if (data != null)
                request.Content = new StringContent(JsonUtility.ToJson(data), Encoding.UTF8, "application/json");
            request.Headers.Accept.ParseAdd("application/json");
            if (!string.IsNullOrEmpty(bearer))
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);

            try
            {
                using var response = await client.SendAsync(request, token);
                string text = await response.Content.ReadAsStringAsync();
                token.ThrowIfCancellationRequested();
                return ReadReply<T>((int)response.StatusCode, text);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new EntryRequestException("network");
            }
            catch (HttpRequestException)
            {
                token.ThrowIfCancellationRequested();
                throw new EntryRequestException("network");
            }
        }

        private async Task<T> SendAsync<T>(string path, object data, string bearer, CancellationToken token, int timeoutSeconds = 20) where T : class
        {
            token.ThrowIfCancellationRequested();
            var uri = new Uri(endpoint, "/api/entry/" + path);
            // The native Windows player can send even 127.0.0.1 through a system proxy despite NO_PROXY.
            // Keep the entire local login exchange on the same direct transport as the content updater.
            if (uri.IsLoopback)
                return await SendLocalAsync<T>(uri, data, bearer, token, timeoutSeconds);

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
            if (request.result != UnityWebRequest.Result.Success && request.responseCode < 400)
                throw new EntryRequestException("network");
            return ReadReply<T>(request.responseCode, request.downloadHandler.text);
        }

        private static T ReadReply<T>(long status, string text) where T : class
        {
            // Only local, approved messages may be displayed. Never log a raw authentication response.
            if (status >= 400)
                throw new EntryRequestException(ReadJson<Reply>(text)?.code ?? (status == 429 ? "rate_limited" : "network"));
            if (status < 200 || status >= 300) throw new EntryRequestException("network");
            if (status == 204) return null;
            return ReadJson<T>(text) ?? throw new EntryRequestException("invalid_response");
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
