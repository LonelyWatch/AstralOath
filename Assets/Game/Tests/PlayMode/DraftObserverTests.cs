#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.CharacterPresentation;
using TestArt = global::AstralOath.Editor.TestCharacterArt;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class DraftObserverTests
    {
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const string Room = "11111111111111111111111111111111", Archive = "fixture-archive";
        const string Prefab = "Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab";
        const string SourceGuid = "afdeac38d9e4a274fad0ab58301149e1";

        [UnityTest]
        public IEnumerator FlowRequestsTheExistingDraftAddressAndSourceGuid()
        {
            using var scope = new BindingScope(default);
            var source = new Feed(); using var session = Session(source, scope);
            var art = Art(); source.State = State(art, "preban", 1);
            var parent = new GameObject("ObserverHost", typeof(RectTransform));
            var gate = new AssetGate(); Task opening = null;
            try
            {
                yield return Done(session.ReadAsync(0, scope.Token));
                opening = SpectatorFlow.OpenAsync(session, gate, null, TestArt.Open(scope), parent.transform, new Labels(),
                    _ => Task.CompletedTask, () => Task.CompletedTask, scope.Token);
                yield return Until(() => gate.Address != null);
                Assert.That(gate.Address, Is.EqualTo(ArenaDraft.Address), "Watching must load the existing draft, not a parallel page.");
                Assert.That(Assets.AssetPathToGUID(Prefab), Is.EqualTo(SourceGuid));
            }
            finally
            {
                scope.Dispose(); Object.DestroyImmediate(art); Object.DestroyImmediate(parent);
                if (opening?.IsFaulted == true) _ = opening.Exception;
            }
        }

        [Test]
        public void ExistingDraftAddsOnlyAHiddenSharedExitForObservers()
        {
            var original = Assets.LoadAssetAtPath<GameObject>(Prefab);
            Assert.That(Assets.AssetPathToGUID(Prefab), Is.EqualTo(SourceGuid));
            var exit = original.GetComponent<BindingMap>().Require<GameButton>("watchExit");
            Assert.That(exit.gameObject.activeSelf, Is.False, "A participant must retain its existing page.");
            var source = UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(exit);
            Assert.That(UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long _), Is.True);
            Assert.That(guid, Is.EqualTo("5dd9086a88a2bdc4e84b9300976c7703"));
            Assert.That(exit.transform.IsChildOf(original.transform), Is.True);
        }

        [UnityTest]
        public IEnumerator PublicStatesReuseTheOriginalCardsClockPortraitAndCannotSubmit()
        {
            var entry = Entry();
            using var fixture = new Fixture(); using var scope = new BindingScope(default);
            var source = new Feed(); using var session = Session(source, scope);
            source.State = State(fixture.Art, "preban", 1); yield return Done(session.ReadAsync(0, scope.Token));
            int returned = 0;
            yield return Done(Open(entry, fixture, session, scope, () => { returned++; return Task.CompletedTask; },
                (_, __, ___) => throw new InvalidOperationException("The BP fixture must not launch.")));
            foreach (string phase in new[] { "preban", "pick", "ban", "formation" })
            {
                source.State = State(fixture.Art, phase, (int)source.State["version"] + 1);
                yield return Until(() => session.Current.Version == (int)source.State["version"] && fixture.Map.Require<GameText>("title").text == "arena.spectate." + phase);
                Assert.That(fixture.Map.Require<GameObject>("preban").activeSelf, Is.False);
                Assert.That(fixture.Map.Require<GameObject>("reveal").activeSelf, Is.False, "No opening flip for an observer.");
                foreach (string key in new[] { "action", "preAction", "openRosterFilters", "preSort" })
                {
                    var button = fixture.Map.Require<GameButton>(key);
                    Assert.That(button.gameObject.activeInHierarchy && button.interactable, Is.False, key);
                    button.onClick.Invoke();
                }
                foreach (string side in new[] { "blue", "red" })
                    for (int index = 0; index < 5; index++)
                    {
                        var card = fixture.Map.Require<BindingMap>(side + index);
                        Assert.That(card.Require<GameButton>("button").enabled, Is.False);
                        Assert.That(card.Require<GameButton>("button").interactable, Is.False);
                        card.Require<GameButton>("button").onClick.Invoke();
                        if (phase != "preban" && index < 2)
                        {
                            string seat = side == "blue" ? "host" : "guest";
                            string id = (string)source.State["draft"][seat]["picks"][index];
                            var portrait = card.Require<Image>("portrait");
                            Assert.That(portrait.enabled && portrait.gameObject.activeInHierarchy, Is.True);
                            Assert.That(portrait.sprite, Is.SameAs(TestArt.Sprite(id, CharacterSpriteUse.Card)));
                            Assert.That(portrait.canvasRenderer.GetColor().r, Is.EqualTo(1f).Within(.00001f));
                        }
                    }
                Assert.That((string)session.Current.Draft["mySide"], Is.EqualTo("spectator"));
                Assert.That(session.Current.CanCommand || session.Current.CanReady, Is.False);
                Assert.That(source.Posts, Is.Zero);
                fixture.Record(phase);
            }
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(3440, 1440), new Vector2Int(1600, 1200), new Vector2Int(2464, 1200) })
            { fixture.Resize(size); yield return null; Canvas.ForceUpdateCanvases(); yield return null; fixture.Record("resize"); }
            var exit = fixture.Map.Require<GameButton>("watchExit");
            Assert.That(exit.gameObject.activeInHierarchy && exit.interactable, Is.True);
            exit.onClick.Invoke(); Assert.That(returned, Is.EqualTo(1)); Assert.That(source.Posts, Is.Zero);
            scope.Dispose(); yield return null; Assert.That(source.Disposals, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator PublicBattleHandoffTransfersOneReadOwnerWithoutPollingPastLaunch()
        {
            var entry = Entry();
            using var fixture = new Fixture(); using var scope = new BindingScope(default);
            var source = new Feed(); using var session = Session(source, scope);
            source.State = State(fixture.Art, "formation", 1);
            // A public battle-shaped DTO is sufficient to test transfer. No combat or settlement is fabricated.
            source.State["phase"] = source.State["draft"]["phase"] = "battle";
            source.State["battle"] = new JObject { ["contentHash"] = source.State["contentHash"].DeepClone(),
                ["snapshot"] = new JObject { ["battleId"] = source.State["draftId"].DeepClone() } };
            yield return Done(session.ReadAsync(0, scope.Token)); int launched = 0, reads = source.Gets;
            var entered = new TaskCompletionSource<bool>();
            yield return Done(Open(entry, fixture, session, scope, () => Task.CompletedTask,
                async (actual, players, token) =>
                {
                    Assert.That(actual, Is.SameAs(session)); Assert.That(players.LocalName, Is.EqualTo(session.Current.Host.DisplayName));
                    launched++; entered.SetResult(true); await Task.Delay(Timeout.Infinite, token);
                }));
            yield return Until(() => entered.Task.IsCompleted); yield return null; yield return null;
            Assert.That(launched, Is.EqualTo(1)); Assert.That(source.Gets, Is.EqualTo(reads)); Assert.That(source.Posts, Is.Zero);
            scope.Dispose(); yield return null; Assert.That(source.Disposals, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator OriginalParticipantOpenStillSubmitsItsZeroPrebanChoice()
        {
            using var fixture = new Fixture(); using var scope = new BindingScope(default);
            using var windows = new WindowCoordinator(scope.Token);
            var source = new ParticipantFeed(); using var api = new ArenaApi(new Uri("http://127.0.0.1:1"), scope.Token, null, source);
            var initial = new ArenaDraftState { id = "22222222222222222222222222222222", roomId = Room,
                phase = "preban", version = 1, mySide = "host", firstPick = "host", prebanCount = 0,
                eligibleHeroIds = fixture.Art.Heroes.Select(hero => hero.Id).ToArray(),
                host = new ArenaDraftSeat { player = new ArenaPlayer { id = "host", displayName = "fixture host", avatarId = "c1001" } },
                guest = new ArenaDraftSeat { player = new ArenaPlayer { id = "guest", displayName = "fixture guest", avatarId = "c1003" } } };
            source.State = initial;
            var binder = new ArenaDraftBinder(fixture.View, api, new Labels(), fixture.Art, TestArt.Open(scope), windows, null, null, () => Task.CompletedTask);
            try
            {
                yield return Done(binder.OpenAsync(initial, scope));
                var action = fixture.Map.Require<GameButton>("preAction"); Assert.That(action.interactable, Is.True);
                action.onClick.Invoke(); yield return Until(() => source.Actions == 1);
                Assert.That(source.Kind, Is.EqualTo("preban")); Assert.That(source.Heroes, Is.Zero);
            }
            finally { scope.Dispose(); binder.Dispose(); }
        }

        static MethodInfo Entry()
        {
            var method = typeof(ArenaDraftBinder).GetMethod("OpenSpectatorAsync", Static, null,
                new[] { typeof(ArenaDraft), typeof(ArenaDraftArt), typeof(CharacterUiArt), typeof(ILocaleService), typeof(SpectatorSession), typeof(BindingScope),
                    typeof(Func<Task>), typeof(Func<SpectatorSession, BattleOnlinePlayers, CancellationToken, Task>) }, null);
            Assert.That(method, Is.Not.Null, "Reuse the original draft through an explicit read-only entry."); return method;
        }
        static Task Open(MethodInfo method, Fixture f, SpectatorSession session, BindingScope scope, Func<Task> back,
            Func<SpectatorSession, BattleOnlinePlayers, CancellationToken, Task> launch) =>
            (Task)method.Invoke(null, new object[] { f.View, f.Art, TestArt.Open(scope), new Labels(), session, scope, back, launch });
        static SpectatorSession Session(Feed source, BindingScope owner) =>
            new SpectatorSession(new SpectatorApi(new Uri("http://127.0.0.1:1"), "fixture", Archive, source), Room, owner.Token);
        static ArenaDraftArt Art() => (ArenaDraftArt)typeof(SpectateCapture).GetMethod("NarrowArt", Static).Invoke(null, new object[] { new JArray(), new JObject() });
        static JObject State(ArenaDraftArt art, string phase, int version) =>
            (JObject)typeof(SpectateCapture).GetMethod("PublicDraft", Static).Invoke(null, new object[] { art, phase, version });

        sealed class Fixture : IDisposable
        {
            internal readonly GameObject CanvasObject, CameraObject, Root;
            internal readonly ArenaDraft View = new ArenaDraft(); internal readonly ArenaDraftArt Art;
            internal BindingMap Map => Root.GetComponent<BindingMap>();
            readonly Camera camera; RenderTexture texture; readonly JArray records = new JArray();
            internal Fixture()
            {
                CanvasObject = new GameObject("DraftFixture", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                CameraObject = new GameObject("DraftCamera", typeof(Camera)); camera = CameraObject.GetComponent<Camera>(); camera.enabled = false;
                var canvas = CanvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                var scaler = CanvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1;
                Resize(new Vector2Int(2464, 1200)); Canvas.ForceUpdateCanvases();
                var source = Assets.LoadAssetAtPath<GameObject>(Prefab); Assert.That(Assets.AssetPathToGUID(Prefab), Is.EqualTo(SourceGuid));
                Root = Object.Instantiate(source, CanvasObject.transform, false);
                typeof(UIBaseView).GetMethod("Attach", Instance).Invoke(View, new object[] { Root });
                View.Show(); Canvas.ForceUpdateCanvases(); Art = DraftObserverTests.Art();
            }
            internal void Resize(Vector2Int size)
            {
                camera.targetTexture = null; if (texture) RenderTexture.ReleaseTemporary(texture);
                texture = RenderTexture.GetTemporary(size.x, size.y, 0); camera.targetTexture = texture;
            }
            internal void Record(string state)
            {
                var entries = new JArray();
                foreach (string key in new[] { "layout", "featured", "timer", "host", "guest", "action", "watchExit" })
                {
                    var component = Map.Require<Component>(key); var rect = (RectTransform)component.transform;
                    Assert.That(((RectTransform)rect.parent).rect.width, Is.GreaterThan(0), key);
                    var corners = new Vector3[4]; rect.GetWorldCorners(corners);
                    entries.Add(new JObject { ["role"] = key, ["size"] = new JArray(rect.rect.width, rect.rect.height),
                        ["corners"] = new JArray(corners.Select(p => new JArray(p.x, p.y, p.z))) });
                }
                records.Add(new JObject { ["state"] = state, ["width"] = texture.width, ["height"] = texture.height,
                    ["sourceGuid"] = SourceGuid, ["nodes"] = entries });
            }
            public void Dispose()
            {
                string output = Environment.GetEnvironmentVariable("ASTRAL_DRAFT_OBSERVER_QA");
                if (!string.IsNullOrWhiteSpace(output))
                { Directory.CreateDirectory(output); File.WriteAllText(Path.Combine(output, "Frames" + Guid.NewGuid().ToString("N") + ".json"), records.ToString()); }
                if (Root) Object.DestroyImmediate(Root); if (Art) Object.DestroyImmediate(Art);
                camera.targetTexture = null; if (texture) RenderTexture.ReleaseTemporary(texture);
                Object.DestroyImmediate(CameraObject); Object.DestroyImmediate(CanvasObject);
            }
        }
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => key;
        }
        sealed class AssetGate : IAssetService
        {
            internal string Address;
            public async Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            { Address = address; await Task.Delay(Timeout.Infinite, scope.Token); throw new InvalidOperationException("Unreachable gate."); }
        }
        sealed class Feed : HttpMessageHandler
        {
            internal JObject State; internal int Gets, Posts, Disposals;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested(); if (request.Method != HttpMethod.Get) { Posts++; throw new InvalidOperationException("Observer attempted write."); }
                Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/api/arena/rooms/" + Room + "/spectate")); Gets++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(State.ToString()) });
            }
            protected override void Dispose(bool disposing) { if (disposing) Disposals++; base.Dispose(disposing); }
        }
        sealed class ParticipantFeed : HttpMessageHandler
        {
            internal ArenaDraftState State; internal int Actions, Heroes; internal string Kind;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (request.Method == HttpMethod.Post)
                {
                    Assert.That(request.RequestUri.AbsolutePath, Does.EndWith("/draft/actions"));
                    var body = JObject.Parse(await request.Content.ReadAsStringAsync()); Actions++; Kind = (string)body["kind"]; Heroes = ((JArray)body["heroIds"]).Count;
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonUtility.ToJson(State)) };
            }
        }
        static IEnumerator Done(Task task) { yield return Until(() => task.IsCompleted); task.GetAwaiter().GetResult(); }
        static IEnumerator Until(Func<bool> done)
        { float end = Time.realtimeSinceStartup + 10; while (!done()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), "Fixture deadline."); yield return null; } }
    }
}
#endif
