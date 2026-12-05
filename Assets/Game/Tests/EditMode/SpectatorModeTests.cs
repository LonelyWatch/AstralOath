#if UNITY_EDITOR
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class SpectatorModeTests
    {
        static readonly Assembly Battle = Assembly.Load("AstralOath.Client.BattleScene");
        static Type Need(string name)
        {
            var type = Battle.GetType("AstralOath.Client.BattleScene." + name);
            Assert.That(type, Is.Not.Null, name + " must have a separate observer lifecycle.");
            return type;
        }
        static object Await(object task)
        {
            ((Task)task).GetAwaiter().GetResult();
            return task.GetType().GetProperty("Result").GetValue(task);
        }
        static object Read(object session, ulong after) => Await(session.GetType().GetMethod("ReadAsync")
            .Invoke(session, new object[] { after, CancellationToken.None }));
        static object Online(object session)
        {
            var method = Need("BattleOnlineSession").GetMethod("ForSpectator", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, "Observer must not use the command-capable player factory.");
            return method.Invoke(null, new[] { session });
        }
        static object Invoke(object target, string method, params object[] args) => target.GetType()
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);

        [Test] public void PullSessionLeavesTheCursorWithItsActualConsumer()
        {
            using var fixture = new Fixture();
            Read(fixture.Session, 7);
            Read(fixture.Session, 7);
            Assert.That(fixture.Transport.Paths.Count, Is.EqualTo(2));
            Assert.That(fixture.Transport.Paths[0], Does.Contain("after=7"));
            Assert.That(fixture.Transport.Paths[1], Does.Contain("after=7"));
            Assert.That(fixture.Transport.Posts, Is.Zero);
        }

        [Test] public void BattleObserverCannotSubmitOrSendReadiness()
        {
            using var fixture = new Fixture();
            Read(fixture.Session, 0);
            using var online = (IDisposable)Online(fixture.Session);
            var snapshot = ActualAllyTurn();
            online.GetType().GetProperty("Snapshot", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(online, snapshot);
            Assert.That(online.GetType().GetProperty("CanSubmit", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(online), Is.False);
            foreach (bool ready in new[] { false, true })
            {
                try { Await(Invoke(online, "FetchResponseAsync", new JObject(), 37UL, CancellationToken.None, ready)); }
                catch (InvalidOperationException) { continue; }
                Assert.Fail("Observer transport accepted a command/readiness request.");
            }
            Assert.That(fixture.Transport.Posts, Is.Zero);
            Assert.That(fixture.Transport.Paths.Count, Is.EqualTo(1));
        }

        static BattleSnapshot ActualAllyTurn()
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json");
            Assert.That(text, Is.Not.Null);
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(text.text);
            var left = new[] { "c1001", "c1002", "c1008", "c1005" };
            var right = new[] { "c1003", "c1004", "c1062", "c1007" };
            var match = BattlePreviewFactory.Create("observer-gate", 7723, catalog, left, right, duel: true);
            if (match.Snapshot.GetUnit(match.Snapshot.CurrentActorId).Slot.Side != BattleSide.Ally)
                match = BattlePreviewFactory.Create("observer-gate", 7723, catalog, right, left, duel: true);
            Assert.That(match.Snapshot.GetUnit(match.Snapshot.CurrentActorId).Slot.Side, Is.EqualTo(BattleSide.Ally));
            return match.Snapshot;
        }

        [Test] public void MidMatchOpeningUsesCurrentSnapshotAndDoesNotReplayHistory()
        {
            using var fixture = new Fixture();
            Read(fixture.Session, 0);
            using var online = (IDisposable)Online(fixture.Session);
            object result = Await(Invoke(online, "FetchOpeningAsync", CancellationToken.None));
            var payload = (JObject)result.GetType().GetField("Item1").GetValue(result);
            Assert.That((ulong)payload["snapshot"]["lastEventSequence"], Is.EqualTo(37UL));
            Assert.That((JArray)payload["events"], Is.Empty);
            Assert.That((bool)payload["snapshotReset"], Is.True);
            Assert.That(fixture.Transport.Paths.Count, Is.EqualTo(1), "Opening must reuse the already received current snapshot.");
            Await(Invoke(online, "FetchResponseAsync", null, 37UL, CancellationToken.None, false));
            Assert.That(fixture.Transport.Paths[1], Does.Contain("after=37"));
            Assert.That(fixture.Transport.Posts, Is.Zero);
        }

        sealed class Fixture : IDisposable
        {
            internal readonly Transport Transport = new Transport();
            internal readonly object Session;
            readonly IDisposable api;
            internal Fixture()
            {
                api = (IDisposable)Activator.CreateInstance(Need("SpectatorApi"), new object[]
                    { new Uri("http://127.0.0.1:1"), "fixture-token", "fixture-archive", Transport });
                Session = Activator.CreateInstance(Need("SpectatorSession"), new object[] { api, "room", CancellationToken.None });
            }
            public void Dispose() { (Session as IDisposable)?.Dispose(); api.Dispose(); }
        }
        sealed class Transport : HttpMessageHandler
        {
            internal readonly System.Collections.Generic.List<string> Paths = new System.Collections.Generic.List<string>();
            internal int Posts;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Paths.Add(request.RequestUri.PathAndQuery);
                if (request.Method != HttpMethod.Get) Posts++;
                const string draft = "11111111111111111111111111111111";
                var player = new JObject { ["id"] = "host", ["displayName"] = "Host", ["avatarId"] = "c1001" };
                var root = new JObject
                {
                    ["protocolVersion"] = 1, ["viewerRole"] = "spectator", ["canCommand"] = false, ["canReady"] = false,
                    ["roomId"] = "room", ["draftId"] = draft, ["phase"] = "battle", ["version"] = 1,
                    ["presentationArchiveId"] = "fixture-archive", ["contentHash"] = "fixture-content",
                    ["host"] = player, ["guest"] = new JObject { ["id"] = "guest", ["displayName"] = "Guest", ["avatarId"] = "c1002" },
                    ["draft"] = new JObject { ["id"] = draft, ["roomId"] = "room", ["phase"] = "battle", ["version"] = 1, ["mySide"] = "spectator" },
                    ["battle"] = new JObject
                    {
                        ["contentHash"] = "fixture-content", ["snapshotReset"] = false,
                        ["snapshot"] = new JObject { ["battleId"] = draft, ["lastEventSequence"] = 37 },
                        ["events"] = new JArray(new JObject { ["sequence"] = 1, ["kind"] = "ArtifactTriggered" })
                    }
                };
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(root.ToString()) });
            }
        }
    }
}
#endif
