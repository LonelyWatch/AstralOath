#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using TestArt = global::AstralOath.Editor.TestCharacterArt;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class SpectatorRaceTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string Room = "11111111111111111111111111111111";

        [UnityTest]
        public IEnumerator ExitPendingCannotAcceptALateBattleReadOrHandoff()
        {
            using var fixture = Fixture(); using var owner = new BindingScope(default);
            var art = Field<ArenaDraftArt>(fixture, "Art"); var view = Field<ArenaDraft>(fixture, "View");
            var feed = new Feed { State = Public(art) };
            using var observer = Session(feed, owner);
            yield return Done(observer.ReadAsync(0, owner.Token));
            var destination = new TaskCompletionSource<bool>(); int returns = 0, launches = 0;
            try
            {
                yield return Done(ArenaDraftBinder.OpenSpectatorAsync(view, art, TestArt.Open(owner), new Labels(), observer, owner,
                    () => { returns++; return destination.Task; }, (_, __, ___) => { launches++; return Task.CompletedTask; }));
                yield return Until(() => feed.SecondStarted, "The controlled second public read must actually be in flight.");
                var leave = view.Root.GetComponent<BindingMap>().Require<GameButton>("watchExit");
                leave.FeedbackSound = GameUiFeedback.Sound.Silent; leave.onClick.Invoke();
                yield return Until(() => returns == 1, "The actual exit must enter its pending destination callback.");
                Assert.That(destination.Task.IsCompleted, Is.False);
                var battle = (JObject)feed.State.DeepClone(); battle["phase"] = battle["draft"]["phase"] = "battle";
                battle["version"] = battle["draft"]["version"] = 2;
                battle["battle"] = new JObject { ["contentHash"] = battle["contentHash"],
                    ["snapshot"] = new JObject { ["battleId"] = battle["draftId"] } };
                feed.Late.TrySetResult(battle);
                yield return Until(() => feed.SecondFinished, "The explicitly released response did not settle.");
                // Cross another complete polling interval while the destination is
                // still pending. No render frame or native battle is synthesized.
                float stop = Time.realtimeSinceStartup + .8f;
                while (Time.realtimeSinceStartup < stop)
                { Assert.That(launches, Is.Zero, "An accepted exit cannot launch a late battle."); yield return null; }
                Assert.That(returns, Is.EqualTo(1)); Assert.That(feed.Posts, Is.Zero);
                owner.Dispose(); Assert.That(feed.Disposals, Is.EqualTo(1));
            }
            finally { owner.Dispose(); destination.TrySetResult(true); feed.Late.TrySetResult(feed.State); }
        }

        [UnityTest]
        public IEnumerator LeavingTheRoomWhileDraftAssetsLoadCannotReplaceTheDirectory()
        {
            using var fixture = Fixture(); using var login = new BindingScope(default);
            using var navigationWork = CancellationTokenSource.CreateLinkedTokenSource(login.Token);
            using var windows = new WindowCoordinator(login.Token);
            var parent = Field<GameObject>(fixture, "CanvasObject").transform;
            var art = Field<ArenaDraftArt>(fixture, "Art");
            var feed = new Feed { State = Public(art), HoldSecond = false };
            using var observer = Session(feed, login);
            yield return Done(observer.ReadAsync(0, login.Token));
            var navigation = FormatterServices.GetUninitializedObject(Find("AstralOath.Client.FoundationDemo.StartupNavigation"));
            var assets = new PendingAssets(art); Task opening = null;
            int originalClosed = 0, directoryClosed = 0;
            Set(navigation, "windows", windows); Set(navigation, "lifetime", login); Set(navigation, "token", navigationWork.Token);
            Set(navigation, "navigationWork", navigationWork);
            SpectatorFlowTests.InstallCharacterPages(navigation, parent, login);
            Set(navigation, "parent", parent); Set(navigation, "locale", new Labels()); Set(navigation, "assets", assets);
            Set(navigation, "roomId", Room); Set(navigation, "noticeRoomId", Room);
            try
            {
                yield return Done(windows.ShowPageAsync(scope => { scope.Add(() => originalClosed++); return Task.CompletedTask; }));
                opening = Call(navigation, "OpenSpectatorAsync", observer);
                yield return Until(() => assets.Requests == 1 || opening.IsCompleted, "The real registry must be waiting on its original draft resource.");
                if (opening.IsCompleted) opening.GetAwaiter().GetResult();
                Assert.That(assets.Requests, Is.EqualTo(1));
                Assert.That(opening.IsCompleted, Is.False);
                Func<BindingScope, Task> directory = scope => { scope.Add(() => directoryClosed++); return Task.CompletedTask; };
                yield return Done(Call(navigation, "ShowDirectory", directory));
                Assert.That(originalClosed, Is.EqualTo(1)); Assert.That(Field<string>(navigation, "roomId"), Is.Null);
                Assert.That(assets.PendingToken.IsCancellationRequested, Is.True,
                    "The original pending owner must be cancelled; selecting the same room ID again cannot revive it (ABA).");
                assets.Release.TrySetResult(Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab"));
                yield return Until(() => opening.IsCompleted, "A stale opening must settle after its controlled asset is released.");
                if (opening.IsFaulted) opening.GetAwaiter().GetResult(); // Cancellation is an acceptable stale-load outcome.
                Assert.That(directoryClosed, Is.Zero, "Late old-room assets must not invoke the page switch and close the selected directory.");
                Assert.That(Field<string>(navigation, "roomId"), Is.Null);
                Assert.That(feed.Disposals, Is.EqualTo(1), "The rejected observer transport has exactly one owner and must be released.");
                Assert.That(assets.Releases, Is.EqualTo(assets.Requests), "Every requested asset scope must release exactly once.");
                Assert.That(feed.Posts, Is.Zero);
            }
            finally
            {
                login.Dispose(); windows.Dispose(); observer.Dispose();
                assets.Release.TrySetResult(Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab"));
                if (opening?.IsFaulted == true) _ = opening.Exception;
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ExitAlsoCancelsAHandoffThatAlreadyStartedBeforeTheClick()
        {
            using var fixture = Fixture(); using var owner = new BindingScope(default);
            var art = Field<ArenaDraftArt>(fixture, "Art"); var view = Field<ArenaDraft>(fixture, "View");
            var state = Public(art); state["phase"] = state["draft"]["phase"] = "battle";
            state["battle"] = new JObject { ["contentHash"] = state["contentHash"],
                ["snapshot"] = new JObject { ["battleId"] = state["draftId"] } };
            var feed = new Feed { State = state, HoldSecond = false }; using var observer = Session(feed, owner);
            yield return Done(observer.ReadAsync(0, owner.Token));
            var destination = new TaskCompletionSource<bool>(); var handoffFinished = new TaskCompletionSource<bool>();
            int launches = 0, returns = 0;
            try
            {
                yield return Done(ArenaDraftBinder.OpenSpectatorAsync(view, art, TestArt.Open(owner), new Labels(), observer, owner,
                    () => { returns++; return destination.Task; }, async (_, __, token) =>
                    {
                        launches++;
                        try { await Task.Delay(Timeout.Infinite, token); }
                        finally { handoffFinished.TrySetResult(token.IsCancellationRequested); }
                    }));
                Assert.That(launches, Is.EqualTo(1), "The real observer adapter must already have handed off its cancellation token.");
                var leave = view.Root.GetComponent<BindingMap>().Require<GameButton>("watchExit");
                Assert.That(leave.gameObject.activeInHierarchy && leave.isActiveAndEnabled && leave.IsInteractable(), Is.True,
                    "The real existing exit remains available during the in-flight handoff.");
                leave.FeedbackSound = GameUiFeedback.Sound.Silent; leave.onClick.Invoke();
                yield return Until(() => handoffFinished.Task.IsCompleted && returns == 1, "Accepted exit must cancel the already running handoff before destination completion.");
                Assert.That(handoffFinished.Task.Result, Is.True, "The handoff's own finally must observe actual token cancellation.");
                Assert.That(destination.Task.IsCompleted, Is.False); Assert.That(launches, Is.EqualTo(1));
                Assert.That(feed.Posts, Is.Zero); owner.Dispose(); Assert.That(feed.Disposals, Is.EqualTo(1));
            }
            finally { owner.Dispose(); destination.TrySetResult(true); }
        }

        static IDisposable Fixture() => (IDisposable)Activator.CreateInstance(typeof(DraftObserverTests).GetNestedType("Fixture", BindingFlags.NonPublic), true);
        static T Field<T>(object value, string field) => (T)value.GetType().GetField(field, Instance).GetValue(value);
        static void Set(object value, string field, object data) => value.GetType().GetField(field, Instance).SetValue(value, data);
        static Type Find(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).First(t => t != null);
        static Task Call(object value, string name, params object[] args) => (Task)value.GetType().GetMethods(Instance)
            .Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(value, args);
        static JObject Public(ArenaDraftArt art) => (JObject)typeof(SpectateCapture).GetMethod("PublicDraft", Static).Invoke(null, new object[] { art, "pick", 1 });
        static SpectatorSession Session(Feed feed, BindingScope owner) => new SpectatorSession(
            new SpectatorApi(new Uri("http://127.0.0.1:1"), "fixture", "fixture-archive", feed), Room, owner.Token);
        sealed class PendingAssets : IAssetService
        {
            readonly ArenaDraftArt art;
            internal readonly TaskCompletionSource<GameObject> Release = new TaskCompletionSource<GameObject>();
            internal int Requests, Releases;
            internal CancellationToken PendingToken;
            internal PendingAssets(ArenaDraftArt art) => this.art = art;
            public async Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                Requests++; scope.Add(() => Releases++);
                if (typeof(T) == typeof(GameObject))
                {
                    PendingToken = scope.Token;
                    Assert.That(address, Is.EqualTo(ArenaDraft.Address));
                    return await Release.Task as T; // Deliberately late; the real registry still checks its owner token.
                }
                Assert.That(typeof(T), Is.EqualTo(typeof(ArenaDraftArt))); Assert.That(address, Is.EqualTo(ArenaDraftArt.Address));
                return art as T;
            }
        }
        sealed class Feed : HttpMessageHandler
        {
            internal JObject State; internal bool HoldSecond = true; internal volatile bool SecondStarted, SecondFinished;
            internal int Reads, Posts, Disposals;
            internal readonly TaskCompletionSource<JObject> Late = new TaskCompletionSource<JObject>();
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested(); if (request.Method != HttpMethod.Get) { Posts++; throw new InvalidOperationException("Observer write."); }
                JObject result = State;
                if (++Reads == 2 && HoldSecond)
                { SecondStarted = true; try { result = await Late.Task.ConfigureAwait(false); } finally { SecondFinished = true; } }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(result.ToString()) };
            }
            protected override void Dispose(bool disposing) { if (disposing) Disposals++; base.Dispose(disposing); }
        }
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } } public void SelectText(string s) { } public void SelectVoice(string s) { }
            public string Resolve(string key) => key;
        }
        static IEnumerator Done(Task task) { yield return Until(() => task.IsCompleted, "Task did not settle."); task.GetAwaiter().GetResult(); }
        static IEnumerator Until(Func<bool> ready, string message)
        { float end = Time.realtimeSinceStartup + 12; while (!ready()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), message); yield return null; } }
    }
}
#endif
