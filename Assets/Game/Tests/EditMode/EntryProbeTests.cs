#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class EntryProbeTests
    {
        private static readonly Type ClientType = typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.EntryWebClient", true);
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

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
        private static Task Call(object client, string method, CancellationToken token)
        {
            var member = ClientType.GetMethod(method, Members);
            Assert.That(member, Is.Not.Null, method + " must be provided by EntryWebClient.");
            return (Task)member.Invoke(client, new object[] { token });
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
            internal LoopbackListener(int status, string body, int delayMilliseconds = 0, string headers = "")
            {
                listener.Start();
                Address = new Uri("http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/ignored-prefix");
                worker = Task.Run(async () =>
                {
                    try
                    {
                        connection = await listener.AcceptTcpClientAsync();
                        using var stream = connection.GetStream();
                        var bytes = new byte[1];
                        var header = new StringBuilder();
                        while (header.Length < 8192 && await stream.ReadAsync(bytes, 0, 1, stop.Token) != 0)
                        {
                            header.Append((char)bytes[0]);
                            if (header.Length >= 4 && header.ToString(header.Length - 4, 4) == "\r\n\r\n") break;
                        }
                        Volatile.Write(ref request, header.ToString());
                        if (delayMilliseconds > 0) await Task.Delay(delayMilliseconds, stop.Token);
                        var payload = Encoding.UTF8.GetBytes(body);
                        var prefix = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + " Controlled\r\nContent-Type: application/json\r\nContent-Length: " + payload.Length + "\r\nConnection: close\r\n" + headers + "\r\n");
                        await stream.WriteAsync(prefix, 0, prefix.Length, stop.Token);
                        await stream.WriteAsync(payload, 0, payload.Length, stop.Token);
                    }
                    catch (Exception error) when (error is OperationCanceledException || error is ObjectDisposedException || error is IOException || error is SocketException) { }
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
