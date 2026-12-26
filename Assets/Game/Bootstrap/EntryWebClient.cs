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

        // token（CancellationToken）跟随启动流程取消。返回 Task<Policy>，异步验证入口连通性与版本策略。
        internal Task<Policy> ProbeAsync(CancellationToken token) =>
            ProbeWithBudgetAsync(!endpoint.IsLoopback, token);

        // remote（bool）启用远程探测预算，token（CancellationToken）为调用方取消信号。
        // 返回 Task<Policy>，只在只读版本探测发生瞬断或超时时重试一次，不能重放登录等请求。
        private async Task<Policy> ProbeWithBudgetAsync(bool remote, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
            if (remote) budget.CancelAfter(TimeSpan.FromSeconds(18));
            int seconds = remote ? 8 : 3;
            try
            {
                for (int retries = remote ? 1 : 0; ; retries--)
                {
                    using var attempt = CancellationTokenSource.CreateLinkedTokenSource(budget.Token);
                    attempt.CancelAfter(TimeSpan.FromSeconds(seconds));
                    try
                    {
                        var policy = await SendAsync<Policy>("version", null, null, attempt.Token, seconds);
                        attempt.Token.ThrowIfCancellationRequested();
                        if (policy == null || !IsRealmId(policy.realmId))
                            throw new EntryRequestException("invalid_version");
                        if (!string.IsNullOrWhiteSpace(policy.minimumAppVersion)) ReadVersion(policy.minimumAppVersion);
                        return policy;
                    }
                    catch (EntryRequestException error) when (retries > 0 && error.Transient) { }
                    catch (OperationCanceledException) when (retries > 0 && attempt.IsCancellationRequested && !budget.IsCancellationRequested) { }
                    await Task.Delay(350, budget.Token);
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new EntryRequestException("network");
            }
            catch (EntryRequestException error)
            {
                token.ThrowIfCancellationRequested();
                if (error.Code == "network" || error.Code == "rate_limited" || error.Code == "invalid_version") throw;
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

        // uri（Uri）为回环地址，data（object）为请求体或空，bearer（string）为可选凭据，
        // token（CancellationToken）控制取消，timeoutSeconds（int）为单次超时秒数。返回 Task<T>，异步直连本机读取一次响应。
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
                throw new EntryRequestException("network", true);
            }
            catch (HttpRequestException)
            {
                token.ThrowIfCancellationRequested();
                throw new EntryRequestException("network", true);
            }
        }

        // path（string）为入口子路径，data（object）为请求体或空，bearer（string）为可选凭据，
        // token（CancellationToken）控制取消，timeoutSeconds（int）为单次超时秒数。返回 Task<T>，异步读取一次响应。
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
                throw new EntryRequestException("network",
                    request.responseCode <= 0 && request.result == UnityWebRequest.Result.ConnectionError);
            return ReadReply<T>(request.responseCode, request.downloadHandler.text);
        }

        // status（long）为 HTTP 状态码，text（string）为响应正文。返回解析后的 T，错误时区分临时网关故障与业务拒绝。
        private static T ReadReply<T>(long status, string text) where T : class
        {
            // Only local, approved messages may be displayed. Never log a raw authentication response.
            if (status >= 400)
            {
                string code = ReadJson<Reply>(text)?.code;
                bool transient = string.IsNullOrEmpty(code) && (status == 408 || status == 502 || status == 503 || status == 504);
                throw new EntryRequestException(code ?? (status == 429 ? "rate_limited" : "network"), transient);
            }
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
        internal bool Transient { get; }

        // 构造入口异常，无返回值。code（string）为错误码，transient（bool）指示版本探针可否按预算重试。
        internal EntryRequestException(string code, bool transient = false) : base("Entry request failed.")
        {
            Code = code;
            Transient = transient;
        }
    }
}
