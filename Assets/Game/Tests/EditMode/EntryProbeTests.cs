#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Editor;
using UnityEditor;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class EntryProbeTests
    {
        private static readonly Type ClientType = typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.EntryWebClient", true);
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

        // 在临时启动对象上验证正式 API 写入和无效地址拒绝，不打开或保存原场景。无参数，返回 void，通过断言报告结果。
        [Test]
        public void ReleaseSceneBakesAnOriginAndRefusesLocalFallback()
        {
            var root = new UnityEngine.GameObject("API fixture") { hideFlags = UnityEngine.HideFlags.HideAndDontSave };
            try
            {
                var boot = root.AddComponent<FoundationBootstrap>();
                var properties = new SerializedObject(boot);
                properties.FindProperty("showGameHome").boolValue = true;
                properties.ApplyModifiedPropertiesWithoutUndo();
                FoundationSceneEndpoint.ConfigurePlayer(boot, "https://api.astraloath.com:9443/");
                properties.Update();
                Assert.That(properties.FindProperty("baseUrl").stringValue, Is.EqualTo("https://api.astraloath.com:9443"));
                Assert.Throws<UnityEditor.Build.BuildFailedException>(
                    () => FoundationSceneEndpoint.ConfigurePlayer(boot, "https://localhost"));
                properties.Update();
                Assert.That(properties.FindProperty("baseUrl").stringValue, Is.EqualTo("https://api.astraloath.com:9443"));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [TestCase("http://127.0.0.1:7728")]
        [TestCase("http://localhost:7728")]
        public void LocalEntryTransportBypassesSystemProxyAndRefusesRedirects(string address)
        {
            var factory = ClientType.GetMethod("CreateHttpHandler", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(factory, Is.Not.Null, "The local entry path needs an explicit direct HTTP transport.");
            using var handler = (HttpClientHandler)factory.Invoke(null, new object[] { new Uri(address) });
            Assert.That(handler.UseProxy, Is.False);
            Assert.That(handler.AllowAutoRedirect, Is.False);
        }

        [UnityTest]
        public IEnumerator LocalLoginAndRealmSelectionKeepAdmissionOnTheRealmRequest()
        {
            var actionType = ClientType.Assembly.GetType("AstralOath.Client.Bootstrap.EntryAuthAction", true);
            var kindType = ClientType.Assembly.GetType("AstralOath.Client.Bootstrap.EntryAuthKind", true);
            var action = Activator.CreateInstance(actionType, Enum.Parse(kindType, "Login"), "fixture", "fixture-only", "", "");
            using var login = new LoopbackListener(200, "{\"token\":\"fixture-admission\"}");
            var auth = Call(NewClient(login.Address), "AuthenticateAsync", action, false, CancellationToken.None);
            yield return Finish(auth);
            Assert.That(auth.IsFaulted || auth.IsCanceled, Is.False);
            Assert.That(login.Request, Does.StartWith("POST /api/entry/login HTTP/1.1"));
            Assert.That(login.Request, Does.Not.Contain("Authorization:").IgnoreCase);

            using var realm = new LoopbackListener(200, "{\"token\":\"fixture-session\",\"player\":{\"id\":\"1\",\"displayName\":\"Fixture\"}}");
            var select = Call(NewClient(realm.Address), "SelectRealmAsync", Result(auth), "0.3.1", CancellationToken.None);
            yield return Finish(select);
            Assert.That(select.IsFaulted || select.IsCanceled, Is.False);
            Assert.That(realm.Request, Does.StartWith("POST /api/entry/select-realm HTTP/1.1"));
            Assert.That(realm.Request, Does.Contain("Authorization: Bearer fixture-admission\r\n").IgnoreCase);
        }

        [UnityTest]
        public IEnumerator RealmPostNeverFollowsARedirect()
        {
            using var target = new LoopbackListener(200, "{}");
            using var redirect = new LoopbackListener(307, "", headers: "Location: " + target.Address + "\r\n");
            var task = Call(NewClient(redirect.Address), "SelectRealmAsync", "fixture-admission", "0.3.1", CancellationToken.None);
            yield return Finish(task);
            AssertError(task, "network");
            Assert.That(redirect.Request, Does.StartWith("POST /api/entry/select-realm HTTP/1.1"));
            Assert.That(target.Request, Is.Null);
        }

        [UnityTest]
        public IEnumerator ValidVersionPolicyUsesOnlyTheExistingVersionEndpoint()
        {
            using var server = new LoopbackListener(200, "{\"minimumAppVersion\":\"0.2.0\",\"realmId\":\"undying-memory\"}");
            object client = NewClient(server.Address);
            var task = Probe(client, CancellationToken.None);
            yield return Finish(task);
            Assert.That(task.IsFaulted || task.IsCanceled, Is.False);
            object policy = Result(task);
            Assert.That(policy.GetType().GetField("realmId").GetValue(policy), Is.EqualTo("undying-memory"));
            Assert.That(server.Request, Does.StartWith("GET /api/entry/version HTTP/1.1"));
            Assert.That(server.Request, Does.Not.Contain("Authorization:"));
            Assert.That(server.Request, Does.Not.Contain("password"));
            Assert.That(ClientType.GetProperty("Endpoint", Members)?.GetValue(client), Is.SameAs(server.Address));
        }

        [UnityTest]
        public IEnumerator EmptyOrInvalidPolicyNeverPassesConnectivity()
        {
            foreach (string json in new[] { "{}", "", "broken-json", "[]", "null", "{\"realmId\":\" \"}",
                "{\"realmId\":\"bad realm\"}", "{\"realmId\":\"undying-memory\",\"minimumAppVersion\":\"invalid\"}" })
            {
                using var server = new LoopbackListener(200, json);
                var task = Probe(NewClient(server.Address), CancellationToken.None);
                yield return Finish(task);
                AssertError(task, "invalid_version");
            }
        }

        [UnityTest]
        public IEnumerator OversizedPolicyAndNoContentAreRejected()
        {
            using (var server = new LoopbackListener(200, "{\"realmId\":\"undying-memory\",\"padding\":\"" + new string('x', 8200) + "\"}"))
            {
                var task = Probe(NewClient(server.Address), CancellationToken.None);
                yield return Finish(task);
                AssertError(task, "invalid_version");
            }
            using (var server = new LoopbackListener(204, ""))
            {
                var task = Probe(NewClient(server.Address), CancellationToken.None);
                yield return Finish(task);
                AssertError(task, "invalid_version");
            }
        }

        [UnityTest]
        public IEnumerator ServiceErrorsUseOnlyTheApprovedConnectivityCodes()
        {
            foreach (var response in new[] { (404, "", "network"), (500, "{\"code\":\"maintenance\"}", "network"), (429, "", "rate_limited") })
            {
                using var server = new LoopbackListener(response.Item1, response.Item2);
                var task = Probe(NewClient(server.Address), CancellationToken.None);
                yield return Finish(task);
                AssertError(task, response.Item3);
            }
        }

        [UnityTest]
        public IEnumerator RedirectDoesNotReachAnotherEndpoint()
        {
            using var target = new LoopbackListener(200, "{\"realmId\":\"undying-memory\"}");
            using var redirect = new LoopbackListener(302, "", headers: "Location: " + target.Address + "\r\n");
            var task = Probe(NewClient(redirect.Address), CancellationToken.None);
            yield return Finish(task);
            AssertError(task, "network");
            Assert.That(target.Request, Is.Null, "Probe must not follow redirects or try another network root.");
        }

        [UnityTest]
        public IEnumerator RefusedConnectionNeverFallsThroughAsAnOfflineSuccess()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var address = new Uri("http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/");
            listener.Stop();
            var task = Probe(NewClient(address), CancellationToken.None);
            yield return Finish(task);
            AssertError(task, "network");
        }

        [UnityTest]
        public IEnumerator InFlightCancellationPropagatesWithoutANetworkSubstitution()
        {
            using var server = new LoopbackListener(200, "{\"realmId\":\"undying-memory\"}", delayMilliseconds: 10000);
            using var cancel = new CancellationTokenSource();
            var task = Probe(NewClient(server.Address), cancel.Token);
            var watch = Stopwatch.StartNew();
            while (server.Request == null && watch.Elapsed.TotalSeconds < 3) yield return null;
            Assert.That(server.Request, Is.Not.Null, "The controlled probe must have reached its own loopback server.");
            cancel.Cancel();
            yield return Finish(task, 2);
            Assert.That(task.IsCanceled, Is.True);
        }

        [UnityTest]
        public IEnumerator AlreadyCanceledDoesNotSendAnyRequest()
        {
            using var server = new LoopbackListener(200, "{\"realmId\":\"undying-memory\"}");
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            var task = Probe(NewClient(server.Address), cancel.Token);
            yield return Finish(task);
            Assert.That(task.IsCanceled, Is.True);
            Assert.That(server.Request, Is.Null);
        }

        // 无参数，返回 IEnumerator，逐帧检查远程版本策略在临时网关错误后只重试一次。网络请求仅走本机夹具。
        [UnityTest]
        public IEnumerator RemoteProbeRecoversOnceFromTransientGatewayErrors()
        {
            foreach (int status in new[] { 408, 502, 503, 504 })
            {
                using var server = new LoopbackListener(status, "{\"realmId\":\"undying-memory\"}", nextStatus: 200);
                var task = Call(NewClient(server.Address), "ProbeWithBudgetAsync", true, CancellationToken.None);
                yield return Finish(task);
                Assert.That(task.IsFaulted || task.IsCanceled, Is.False);
                Assert.That(server.Count, Is.EqualTo(2));
                Assert.That(server.Request, Does.StartWith("GET /api/entry/version HTTP/1.1"));
            }
            using var unavailable = new LoopbackListener(503, "");
            var failure = Call(NewClient(unavailable.Address), "ProbeWithBudgetAsync", true, CancellationToken.None);
            yield return Finish(failure);
            AssertError(failure, "network");
            Assert.That(unavailable.Count, Is.EqualTo(2));
        }

        // 无参数，返回 IEnumerator，检查错误响应、回环探针和验证码请求都只提交一次。
        [UnityTest]
        public IEnumerator ProbeNeverReplaysRejectedResponsesOrOtherEntryCalls()
        {
            foreach (var response in new[] { (200, "{}", "invalid_version"), (302, "", "network"),
                (404, "", "network"), (429, "", "rate_limited"), (503, "{\"code\":\"maintenance\"}", "network") })
            {
                using var server = new LoopbackListener(response.Item1, response.Item2);
                var task = Call(NewClient(server.Address), "ProbeWithBudgetAsync", true, CancellationToken.None);
                yield return Finish(task);
                AssertError(task, response.Item3);
                Assert.That(server.Count, Is.EqualTo(1));
            }
            using var local = new LoopbackListener(503, "");
            var probe = Probe(NewClient(local.Address), CancellationToken.None);
            yield return Finish(probe);
            AssertError(probe, "network");
            Assert.That(local.Count, Is.EqualTo(1));
            using var mail = new LoopbackListener(503, "");
            var send = Call(NewClient(mail.Address), "RequestCodeAsync", "test@example.invalid", CancellationToken.None);
            yield return Finish(send);
            AssertError(send, "network");
            Assert.That(mail.Count, Is.EqualTo(1));
        }

        // 无参数，返回 IEnumerator，检查调用方取消后不会再发送下一次远程探针。
        [UnityTest]
        public IEnumerator RemoteProbeHonorsCallerCancellation()
        {
            using var server = new LoopbackListener(503, "", delayMilliseconds: 1000);
            using var cancel = new CancellationTokenSource();
            var task = Call(NewClient(server.Address), "ProbeWithBudgetAsync", true, cancel.Token);
            var watch = Stopwatch.StartNew();
            while (server.Count == 0 && watch.Elapsed.TotalSeconds < 3) yield return null;
            cancel.Cancel();
            yield return Finish(task, 2);
            Assert.That(task.IsCanceled, Is.True);
            Assert.That(server.Count, Is.EqualTo(1));
        }

        // 无参数，返回 IEnumerator，检查远程慢连接可超过本机的三秒窗口，同时仍受远程单次预算约束。
        [UnityTest]
        public IEnumerator RemoteProbeAllowsSlowFirstHandshake()
        {
            using var server = new LoopbackListener(200, "{\"realmId\":\"undying-memory\"}", delayMilliseconds: 3600);
            var task = Call(NewClient(server.Address), "ProbeWithBudgetAsync", true, CancellationToken.None);
            yield return Finish(task, 8);
            Assert.That(task.IsFaulted || task.IsCanceled, Is.False);
            Assert.That(server.Count, Is.EqualTo(1));
        }

        // 无参数，返回 IEnumerator，检查首次无响应时在八秒后重新探测，第二次成功即可继续启动。
        [UnityTest]
        public IEnumerator RemoteProbeRetriesAfterSilentFirstConnection()
        {
            using var server = new LoopbackListener(0, "{\"realmId\":\"undying-memory\"}", delayMilliseconds: 9000, nextStatus: 200);
            var watch = Stopwatch.StartNew();
            var task = Call(NewClient(server.Address), "ProbeWithBudgetAsync", true, CancellationToken.None);
            yield return Finish(task, 18);
            Assert.That(task.IsFaulted || task.IsCanceled, Is.False);
            Assert.That(server.Count, Is.EqualTo(2));
            Assert.That(watch.Elapsed.TotalSeconds >= 8 && watch.Elapsed.TotalSeconds <= 18, Is.True);
        }

        [UnityTest]
        public IEnumerator ProbeTimesOutAtThreeSecondsWhileOrdinaryPolicyKeepsItsLongerBudget()
        {
            using (var server = new LoopbackListener(200, "{\"realmId\":\"undying-memory\"}", delayMilliseconds: 10000))
            {
                var watch = Stopwatch.StartNew();
                var task = Probe(NewClient(server.Address), CancellationToken.None);
                yield return Finish(task, 7);
                AssertError(task, "network");
                Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(6), "Probe must not inherit the ordinary twenty-second login timeout.");
            }
            using (var server = new LoopbackListener(200, "{\"realmId\":\"undying-memory\"}", delayMilliseconds: 3600))
            {
                var task = Call(NewClient(server.Address), "ReadPolicyAsync", CancellationToken.None);
                yield return Finish(task, 8);
                Assert.That(task.IsFaulted || task.IsCanceled, Is.False, "Ordinary policy must retain its twenty-second budget.");
            }
        }

        private static object NewClient(Uri address) => Activator.CreateInstance(ClientType, Members, null, new object[] { address }, null);
        private static Task Probe(object client, CancellationToken token) => Call(client, "ProbeAsync", token);
        private static Task Call(object client, string method, params object[] arguments)
        {
            var member = ClientType.GetMethod(method, Members);
            Assert.That(member, Is.Not.Null, method + " must be provided by EntryWebClient.");
            return (Task)member.Invoke(client, arguments);
        }
        private static object Result(Task task) => task.GetType().GetProperty("Result").GetValue(task);
        private static IEnumerator Finish(Task task, double seconds = 5)
        {
            var watch = Stopwatch.StartNew();
            while (!task.IsCompleted && watch.Elapsed.TotalSeconds < seconds) yield return null;
            Assert.That(task.IsCompleted, Is.True, "Controlled loopback request exceeded its test budget.");
        }
        private static void AssertError(Task task, string code)
        {
            Assert.That(task.IsCanceled, Is.False);
            Assert.That(task.IsFaulted, Is.True, "Invalid or unavailable version service must not count as connected.");
            Exception error = task.Exception.GetBaseException();
            Assert.That(error.GetType().Name, Is.EqualTo("EntryRequestException"));
            Assert.That(error.GetType().GetProperty("Code", Members).GetValue(error), Is.EqualTo(code));
        }

        private sealed class LoopbackListener : IDisposable
        {
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly CancellationTokenSource stop = new CancellationTokenSource();
            private readonly Task worker;
            private TcpClient connection;
            private string request;
            internal Uri Address { get; }
            internal string Request => Volatile.Read(ref request);
            private int count;
            internal int Count => Volatile.Read(ref count);

            // 构造仅回环的受控服务，无返回值。status（int）为首个状态码，零表示不响应，body（string）为响应正文，
            // delayMilliseconds（int）为首次响应延时毫秒，headers（string）为响应头，nextStatus（int?）指定后续状态码。
            internal LoopbackListener(int status, string body, int delayMilliseconds = 0, string headers = "", int? nextStatus = null)
            {
                listener.Start();
                Address = new Uri("http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/ignored-prefix");
                // Register the accept before an already-cancelled caller can dispose this listener.
                var pending = listener.AcceptTcpClientAsync();
                worker = Task.Run(async () =>
                {
                    try
                    {
                        while (!stop.IsCancellationRequested)
                        {
                            using var active = await pending;
                            connection = active;
                            await Respond(active, Count == 0 ? status : nextStatus ?? status);
                            if (stop.IsCancellationRequested) break;
                            pending = listener.AcceptTcpClientAsync();
                        }
                    }
                    catch (InvalidOperationException) when (stop.IsCancellationRequested) { }
                    catch (Exception error) when (error is OperationCanceledException || error is ObjectDisposedException || error is IOException || error is SocketException) { }

                    // active（TcpClient）为单次请求，code（int）为状态码。返回 Task，完成时响应已发送或连接已终止。
                    async Task Respond(TcpClient active, int code)
                    {
                        using var stream = active.GetStream();
                        var bytes = new byte[1];
                        var header = new StringBuilder();
                        while (header.Length < 8192 && await stream.ReadAsync(bytes, 0, 1, stop.Token) != 0)
                        {
                            header.Append((char)bytes[0]);
                            if (header.Length >= 4 && header.ToString(header.Length - 4, 4) == "\r\n\r\n") break;
                        }
                        string head = header.ToString();
                        foreach (string line in head.Split('\n'))
                        {
                            if (!line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) continue;
                            int length = int.Parse(line.Substring("Content-Length:".Length).Trim());
                            if (length < 0 || length > 8192) throw new InvalidDataException("Invalid fixture payload size.");
                            for (int i = 0; i < length; i++)
                                if (await stream.ReadAsync(bytes, 0, 1, stop.Token) == 0) return;
                        }
                        Volatile.Write(ref request, head);
                        Interlocked.Increment(ref count);
                        if (Count == 1 && delayMilliseconds > 0) await Task.Delay(delayMilliseconds, stop.Token);
                        if (code == 0) return;
                        var payload = Encoding.UTF8.GetBytes(body);
                        var prefix = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + " Controlled\r\nContent-Type: application/json\r\nContent-Length: " + payload.Length + "\r\nConnection: close\r\n" + headers + "\r\n");
                        await stream.WriteAsync(prefix, 0, prefix.Length, stop.Token);
                        await stream.WriteAsync(payload, 0, payload.Length, stop.Token);
                    }
                });
            }
            public void Dispose()
            {
                stop.Cancel(); listener.Stop(); connection?.Dispose();
                if (!worker.Wait(2000)) throw new TimeoutException("Controlled loopback worker did not stop.");
                stop.Dispose();
            }
        }
    }
}
#endif
