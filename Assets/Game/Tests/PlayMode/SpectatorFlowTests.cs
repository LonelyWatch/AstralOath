#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using TestArt = global::AstralOath.Editor.TestCharacterArt;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class SpectatorFlowTests
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string Room = "11111111111111111111111111111111", Draft = "22222222222222222222222222222222", Archive = "33333333333333333333333333333333";
        readonly List<Scene> scenes = new List<Scene>();
        string captureFolder;
        BindingScope routeOwner;

        [UnityTest]
        public IEnumerator ActualLeaveButtonPinsTheReturnedDraftBeforeReadAndExplicitJoinCanReenter()
        {
            var navType = Find("AstralOath.Client.FoundationDemo.StartupNavigation");
            var returning = Need(navType, "ReturnFromSpectatorAsync");
            var opening = Need(navType, "OpenSpectatorAsync");
            var joining = Need(navType, "EnterRoomAsync");
            // Only the route's dependencies are installed. No full startup, account,
            // inventory, metadata bundle or server is initialized by this fixture.
            var navigation = FormatterServices.GetUninitializedObject(navType);
            using var lifetime = routeOwner = new BindingScope(default);
            var canvas = new GameObject("SpectatorRoute", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var roomRead = new PendingRoom();
            using var arena = new ArenaApi(new Uri("http://127.0.0.1:1"), lifetime.Token,
                new GameAccountSession("fixture", "observer", "夹具观众", "c1001"), roomRead, new CurrentPresentation(Archive));
            var blocked = new PendingPage();
            var art = ScriptableObject.CreateInstance<ArenaDraftArt>(); art.Heroes = Array.Empty<ArenaDraftArt.Hero>();
            var serializedArt = new UnityEditor.SerializedObject(art);
            serializedArt.FindProperty("scoreFont").objectReferenceValue = UnityEditor.AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(
                "Assets/Game/Common/Res/Fonts/ScoreClockDigits.asset");
            serializedArt.ApplyModifiedPropertiesWithoutUndo();
            Task reenter = null;
            try
            {
                Set(navigation, "roomId", Room); Set(navigation, "activeDraftId", Draft); Set(navigation, "noticeRoomId", Room);
                Set(navigation, "token", lifetime.Token); Set(navigation, "lifetime", lifetime); Set(navigation, "api", arena);
                Set(navigation, "parent", canvas.transform); Set(navigation, "assets", blocked);
                InstallCharacterPages(navigation, canvas.transform, lifetime);
                var source = new PublicFeed { Current = Public(null) };
                using var session = new SpectatorSession(new SpectatorApi(new Uri("http://127.0.0.1:1"), "fixture", Archive, source), Room, lifetime.Token);
                yield return Done(session.ReadAsync(0, lifetime.Token));
                var registry = new UIViewRegistry(); registry.Register<ArenaDraft>();
                var create = registry.CreateAsync<ArenaDraft>(new NoticePage(), canvas.transform, lifetime);
                yield return Done(create); var view = create.Result;
                yield return Done(ArenaDraftBinder.OpenSpectatorAsync(view, art, TestArt.Open(lifetime), new Labels(), session, lifetime,
                    () => (Task)returning.Invoke(navigation, null), (_, __, ___) => throw new InvalidOperationException("No battle may launch in the route fixture.")));
                var leave = view.Root.GetComponent<BindingMap>().Require<GameButton>("watchExit"); leave.FeedbackSound = GameUiFeedback.Sound.Silent;
                leave.onClick.Invoke();
                yield return Until(() => roomRead.Calls == 1, "The actual leave callback must reach the real ArenaApi read.");
                Assert.That(Field(navigation, "returnedRoomId"), Is.EqualTo(Room));
                Assert.That(Field(navigation, "returnedDraftId"), Is.EqualTo(Draft));
                Assert.That(roomRead.Posts, Is.Zero);
                using var sync = new SpectatorSession(new SpectatorApi(new Uri("http://127.0.0.1:1"), "fixture", Archive,
                    new PublicFeed { Current = Public(null) }), Room, lifetime.Token);
                yield return Done(sync.ReadAsync(0, lifetime.Token));
                var suppressed = (Task)opening.Invoke(navigation, new object[] { sync });
                yield return Done(suppressed);
                Assert.That(blocked.Calls, Is.Zero, "An automatic sync of the just-returned draft must leave the room selected.");

                // Stop at the real WindowCoordinator boundary after the explicit
                // directory-enter policy has run, without creating a fake Room Binder.
                using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
                using var windows = new WindowCoordinator(cancelled.Token); Set(navigation, "windows", windows);
                var joined = new ArenaRoomState { room = new ArenaRoomInfo { id = Room } };
                var join = (Task)joining.Invoke(navigation, new object[] { joined, lifetime.Token });
                yield return Until(() => join.IsCompleted, "Explicit room entry did not reach its page boundary.");
                Assert.That(join.IsCanceled, Is.True); // The deliberately closed page owner is the boundary.
                Assert.That(Field(navigation, "returnedRoomId"), Is.Null);
                Assert.That(Field(navigation, "returnedDraftId"), Is.Null);
                using var fresh = new SpectatorSession(new SpectatorApi(new Uri("http://127.0.0.1:1"), "fixture", Archive,
                    new PublicFeed { Current = Public(null) }), Room, lifetime.Token);
                yield return Done(fresh.ReadAsync(0, lifetime.Token));
                reenter = (Task)opening.Invoke(navigation, new object[] { fresh });
                yield return Until(() => blocked.Calls == 1 || reenter.IsCompleted, "Explicit re-entry must be allowed to load the actual spectator page again.");
                if (reenter.IsCompleted) reenter.GetAwaiter().GetResult();
                Assert.That(blocked.Calls, Is.EqualTo(1));
                lifetime.Dispose();
                yield return Until(() => reenter.IsCompleted && roomRead.Finished, "Closing login must cancel both actual pending operations.");
                Assert.That(reenter.IsCanceled, Is.True); Assert.That(roomRead.Posts, Is.Zero);
            }
            finally
            {
                lifetime.Dispose(); if (reenter?.IsFaulted == true) { var observed = reenter.Exception; }
                Object.DestroyImmediate(art); Object.DestroyImmediate(canvas);
            }
        }

        [TestCase(null)]
        [TestCase("  ")]
        public void LegacyObserverTurnWithoutTemplateShowsBothNamesLiterally(string template)
        {
            var payload = Public(null);
            payload["host"]["displayName"] = "<b>{0}</b>";
            var state = (SpectatorState)Activator.CreateInstance(typeof(SpectatorState), Members, null,
                new object[] { payload, Room, Draft, Archive }, null);
            var hud = FormatterServices.GetUninitializedObject(Find("AstralOath.Client.BattleScene.BattleOnlineHud"));
            var copy = JsonUtility.FromJson("{\"yourTurn\":\"mine\",\"opponentTurn\":\"theirs\"}",
                hud.GetType().GetField("copy", Members).FieldType);
            if (template != null) Set(copy, "observerTurn", template);
            var label = new GameObject("Observer clock", typeof(RectTransform), typeof(GameText));
            try
            {
                Set(hud, "copy", copy);
                Set(hud, "turn", label.GetComponent<GameText>());
                Call(hud, "UseObserverTurns", state);
                Assert.That(Field(hud, "hostTurn"), Is.EqualTo(state.Host.DisplayName));
                Assert.That(Field(hud, "guestTurn"), Is.EqualTo(state.Guest.DisplayName));
                Assert.That(label.GetComponent<GameText>().richText, Is.False);
                Assert.That(Field(copy, "yourTurn"), Is.EqualTo("mine"));
                Assert.That(Field(copy, "opponentTurn"), Is.EqualTo("theirs"));
            }
            finally { Object.DestroyImmediate(label); }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator RealEightActorObserverCanExitWhileParticipantPauseStaysHidden()
            => SceneCheck(victory: false);

        [UnityTest, Timeout(180000)]
        public IEnumerator RealEightActorObserverVictoryConfirmsAndReleasesItsScene()
            => SceneCheck(victory: true);

        IEnumerator SceneCheck(bool victory)
        {
            Assert.That(BattleOnlineLaunch.IsActive, Is.False, "This fixture cannot take over another battle.");
            var prior = SceneManager.GetActiveScene();
            var catalogText = Assets.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json");
            Assert.That(catalogText, Is.Not.Null);
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(catalogText.text);
            var frenzy = new BattleFrenzyRules("observer.fixture", new[] { new BattleFrenzyStage(1, 9, 0, 0, 0, 0, 0) });
            var match = BattlePreviewFactory.Create(Draft, 7723, catalog,
                new[] { "c1001", "c1002", "c1008", "c1005" }, new[] { "c1003", "c1004", "c1062", "c1007" },
                duel: true, frenzy: frenzy, mode: BattleMode.Pvp);
            var update = new JObject { ["contentHash"] = "fixture-content", ["catalogHash"] = Hash(catalogText.text),
                ["snapshot"] = JObject.FromObject(match.Snapshot, JsonSerializer.Create(new JsonSerializerSettings { ContractResolver = new CamelCasePropertyNamesContractResolver() })),
                ["events"] = new JArray(), ["snapshotReset"] = true, ["clock"] = new JObject {
                    ["protocolVersion"] = 1, ["commandSequence"] = match.Snapshot.LastCommandSequence,
                    ["eventSequence"] = match.Snapshot.LastEventSequence, ["actorId"] = match.Snapshot.CurrentActorId,
                    ["serverNowUnixMilliseconds"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ["decisionSeconds"] = 15,
                    ["deadlineUnixMilliseconds"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 15000 } };
            var source = new PublicFeed { Current = Public(update) };
            using var lifetime = new BindingScope(default);
            using var observed = new SpectatorSession(new SpectatorApi(new Uri("http://127.0.0.1:1"), "fixture", Archive, source), Room, lifetime.Token);
            yield return Done(observed.ReadAsync(0, lifetime.Token));
            var onlineType = Find("AstralOath.Client.BattleScene.BattleOnlineSession");
            var online = (IDisposable)onlineType.GetMethod("ForSpectator", Statics).Invoke(null, new object[] { observed });
            IDisposable mock = null;
            var scene = (Scene)Find("AstralOath.Client.Tests.BattleScenePreviewTests").GetMethod("LoadPlayerOpeningScene", Statics)
                .Invoke(null, new object[] { null, false });
            scenes.Add(scene);
            var launch = typeof(BattleOnlineLaunch);
            var oldReturning = launch.GetField("Returning", Statics).GetValue(null);
            var oldExited = launch.GetField("Exited", Statics).GetValue(null);
            var oldHome = launch.GetField("home", Statics).GetValue(null);
            var oldOnline = launch.GetField("onlineScene", Statics).GetValue(null);
            var oldHandle = launch.GetField("sceneHandle", Statics).GetValue(null);
            var oldLoading = launch.GetField("loading", Statics).GetValue(null);
            bool registered = false, exited = false; int returned = 0;
            var meshes = new List<Mesh>();
            try
            {
                yield return null;
                var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(value => value);
                var transition = Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
                Assert.That(transition, Is.Not.Null);
                var faces = TestArt.Open(lifetime).AcquireThumbnailsAsync(new[] { "c1001", "c1003" }, lifetime);
                yield return Done(faces);
                Set(online, "Players", new BattleOnlinePlayers("夹具主办", "夹具客席", "c1001", "c1003",
                    faces.Result.Get("c1001"), faces.Result.Get("c1003")));
                var opening = (Task)Call(online, "FetchOpeningAsync", lifetime.Token); yield return Done(opening);
                object response = opening.GetType().GetProperty("Result").GetValue(opening);
                Call(host, "AcceptOnlineSnapshot", online, response);
                yield return Done((Task)Call(host, "ConfigureOnlineRosterAsync", Property(online, "Snapshot"), lifetime.Token));

                if (!victory)
                {
                    var mode = onlineType.Assembly.GetType("AstralOath.Client.BattleScene.OnlineBattleMode", true);
                    mock = (IDisposable)Activator.CreateInstance(onlineType, Members, null, new object[] {
                        new Uri("http://127.0.0.1:1"), Room, Draft, "fixture-content", "fixture", true,
                        Enum.Parse(mode, "MockArena"), "fixture-content" }, null);
                    Call(mock, "Open", catalogText, catalog, response);
                    Set(mock, "nextPoll", float.MaxValue);
                    Call(host, "PrepareOnline", mock, transition, catalog); Call(host, "FinishOnlineEntry");
                    Assert.That(Hud(host).Require<GameButton>("pause").gameObject.activeSelf, Is.False,
                        "An observer exit fix must preserve the existing participant pause policy.");
                    // PrepareOnline installs one presentation owner for a scene lease;
                    // rebuilding that same HUD a second time is not a production handoff.
                    // Keep the participant control check on its actual, separate scene.
                    yield return SceneManager.UnloadSceneAsync(scene);
                    scene = (Scene)Find("AstralOath.Client.Tests.BattleScenePreviewTests").GetMethod("LoadPlayerOpeningScene", Statics)
                        .Invoke(null, new object[] { null, false });
                    scenes.Add(scene); yield return null;
                    host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(value => value);
                    yield return Done((Task)Call(host, "ConfigureOnlineRosterAsync", Property(online, "Snapshot"), lifetime.Token));
                }
                Call(host, "PrepareOnline", online, transition, catalog); Call(host, "FinishOnlineEntry");
                yield return null;
                Assert.That(Property(online, "CanSubmit"), Is.EqualTo(false));
                Assert.That(Call(online, "Submit", "unowned", "unowned", false), Is.EqualTo(false));
                var hud = Hud(host);
                foreach (string key in new[] { "skill1", "skill2", "skill3", "soulBurn" })
                {
                    var button = hud.Require<GameButton>(key);
                    Assert.That(button.interactable, Is.False, key);
                    Assert.That(button.gameObject.activeInHierarchy, Is.False, key);
                }
                var liveHud = Field(Field(host, "simulation"), "onlineHud");
                var turn = (GameText)Field(liveHud, "turn");
                yield return Until(() => turn.gameObject.activeInHierarchy, "Public turn and server decision clock did not appear.", 10f);
                var hostActs = match.Snapshot.GetUnit(match.Snapshot.CurrentActorId).Slot.Side == BattleSide.Ally;
                Assert.That(turn.text, Is.EqualTo(hostActs ? "夹具主办的回合" : "夹具客席的回合"));
                Assert.That(turn.richText, Is.False, "Player names must be treated as plain text.");
                Assert.That(((GameText)Field(liveHud, "score")).gameObject.activeInHierarchy, Is.True);
                var panel = hud.GetComponentsInChildren<BindingMap>().Single(map => map.name == "BattleFrenzy");
                Assert.That(panel.Require<GameText>("stage").text, Is.EqualTo("0"));
                Assert.That(panel.Require<GameText>("remaining").text, Is.EqualTo("9"));
                Assert.That(panel.Require<GameButton>("toggle").IsInteractable(), Is.True);
                foreach (var side in new[] { "Allies", "Enemies" })
                {
                    var units = scene.GetRootGameObjects().Single(root => root.name == NodeLabel.Format("Units")).transform;
                    var team = units.Find(NodeLabel.Path(side)); var actors = team.GetComponentsInChildren<BattlePreviewActor>();
                    Assert.That(actors.Length, Is.EqualTo(4), side + " must have four actual active models.");
                    foreach (var actor in actors)
                    {
                        var player = (ISkeletonPlayer)Field(actor, "player"); Assert.That(player, Is.Not.Null);
                        var mesh = player.Root.GetComponent<MeshFilter>().sharedMesh; var renderer = player.Root.GetComponent<MeshRenderer>();
                        Assert.That(mesh.vertexCount, Is.GreaterThan(0)); Assert.That(renderer.enabled && renderer.gameObject.activeInHierarchy && !renderer.forceRenderingOff, Is.True);
                        meshes.Add(mesh);
                    }
                }
                var pause = hud.Require<GameButton>("pause");
                Assert.That(pause.gameObject.activeInHierarchy && pause.interactable, Is.True, "A read-only observer must be able to leave a running battle.");
                Assert.That(source.Posts, Is.Zero);
                Assert.That(launch.GetField("sceneHandle", Statics).GetValue(null), Is.Null);
                launch.GetField("Returning", Statics).SetValue(null, (Func<Task>)(() => { returned++; return Task.CompletedTask; }));
                launch.GetField("Exited", Statics).SetValue(null, (Action)(() => exited = true));
                launch.GetField("home", Statics).SetValue(null, prior);
                launch.GetField("onlineScene", Statics).SetValue(null, scene);
                launch.GetField("sceneHandle", Statics).SetValue(null, new SceneLease(scene)); registered = true;
                if (victory)
                {
                    // A labelled terminal public DTO fixture drives the real scene owner;
                    // it is not a server settlement or a replayed full battle.
                    var terminal = (JObject)update.DeepClone(); terminal["snapshot"]["outcome"] = (int)BattleOutcome.AllyVictory;
                    terminal["snapshot"]["currentActorId"] = ""; terminal["clock"] = null;
                    source.Current = Public(terminal); source.Current["winnerSide"] = "host";
                    Set(online, "nextPoll", 0f);
                    yield return Until(() => Field(Field(host, "simulation"), "mockResultPanel") != null, "The true terminal scene owner did not install MockResult.", 20f);
                    var result = host.GetComponentsInChildren<BindingMap>(true).Single(map => map.name == NodeLabel.Format("MockResult"));
                    Assert.That(result.gameObject.activeInHierarchy, Is.True);
                    Assert.That(result.Require<GameText>("winnerName").text, Is.EqualTo("夹具主办"));
                    var winnerFace = result.Require<BindingMap>("avatarMap").Require<Image>("portrait");
                    Assert.That(winnerFace.isActiveAndEnabled, Is.True);
                    Assert.That(winnerFace.sprite, Is.SameAs(faces.Result.Get("c1001")));
                    Assert.That(result.Require<Image>("rank").gameObject.activeSelf, Is.False);
                    yield return Capture(scene, "SpectatorVictory");
                    // Keep the original intro frame and all closing assertions. A second
                    // capture waits for the real scene owner's native animation handoff.
                    var resultBinder = Field(Field(host, "simulation"), "mockResultPanel");
                    var emblem = (ISkeletonPlayer)Field(resultBinder, "emblem");
                    Assert.That(emblem, Is.Not.Null);
                    yield return Until(() => emblem.CurrentAnimation == "victory_loop",
                        "The real winner owner did not finish its native intro.", 15f);
                    yield return Capture(scene, "SpectatorVictorySettled");
                    result.Require<GameButton>("confirm").FeedbackSound = GameUiFeedback.Sound.Silent;
                    result.Require<GameButton>("confirm").onClick.Invoke();
                }
                else { yield return Capture(scene, "SpectatorLive"); pause.FeedbackSound = GameUiFeedback.Sound.Silent; pause.onClick.Invoke(); }
                yield return Until(() => exited, "The actual return/confirm callback did not finish scene unload.", 20f);
                yield return null;
                Assert.That(scene.isLoaded, Is.False); Assert.That(BattleOnlineLaunch.IsActive, Is.False);
                Assert.That(returned, Is.EqualTo(1)); Assert.That(source.Posts, Is.Zero); Assert.That(source.Disposals, Is.EqualTo(1));
                Assert.That(meshes.All(mesh => !mesh), Is.True, "Closing the scene must destroy all eight owned native skeleton meshes.");
            }
            finally
            {
                online.Dispose(); mock?.Dispose();
                if (registered)
                {
                    launch.GetField("Returning", Statics).SetValue(null, oldReturning); launch.GetField("Exited", Statics).SetValue(null, oldExited);
                    launch.GetField("sceneHandle", Statics).SetValue(null, oldHandle); launch.GetField("onlineScene", Statics).SetValue(null, oldOnline);
                    launch.GetField("home", Statics).SetValue(null, oldHome); launch.GetField("loading", Statics).SetValue(null, oldLoading);
                }
            }
        }

        [UnityTearDown]
        public IEnumerator ReleaseScenesEvenAfterAnAssertion()
        {
            // A nested coroutine assertion can stop the test before its iterator finally runs.
            routeOwner?.Dispose();
            routeOwner = null;
            foreach (var scene in scenes) if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            scenes.Clear();
        }
        IEnumerator Capture(Scene scene, string name)
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_SPECTATOR_SCENE_CAPTURE");
            if (string.IsNullOrWhiteSpace(output)) yield break;
            Assert.That(Path.GetFullPath(output).StartsWith("D:\\", StringComparison.OrdinalIgnoreCase), Is.True);
            if (captureFolder == null) { captureFolder = Path.Combine(output, "Run" + DateTime.UtcNow.ToString("MMddHHmmss") + Guid.NewGuid().ToString("N").Substring(0, 6)); Directory.CreateDirectory(captureFolder); }
            yield return (IEnumerator)Find("AstralOath.Client.Tests.BattleActionFeedbackVisualTests").GetMethod("CaptureScene", Statics)
                .Invoke(null, new object[] { scene, name, captureFolder, 2464, 1200 });
            File.WriteAllText(Path.Combine(captureFolder, name + ".json"), new JObject { ["fixture"] = true, ["scene"] = BattleOnlineLaunch.ScenePath,
                ["name"] = name, ["width"] = 2464, ["height"] = 1200, ["actors"] = 8,
                ["method"] = "Actual BattleHudPreview/ConfigureOnlineRoster/PrepareOnline/MockResult plus existing multi-camera CaptureScene",
                ["limits"] = "Local public DTO and terminal outcome fixture; no real account, server settlement, network battle, reference pixel match or audio acceptance." }.ToString());
        }
        static Type Find(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType(name)).FirstOrDefault(type => type != null) ?? throw new InvalidOperationException(name);
        static MethodInfo Need(Type type, string name) { var method = type.GetMethod(name, Members); Assert.That(method, Is.Not.Null, "An explicit spectator route must own " + name); return method; }
        static object Field(object owner, string name) => owner.GetType().GetField(name, Members).GetValue(owner);
        static object Property(object owner, string name) => owner.GetType().GetProperty(name, Members).GetValue(owner);
        static void Set(object owner, string name, object value) { var field = owner.GetType().GetField(name, Members); if (field != null) field.SetValue(owner, value); else owner.GetType().GetProperty(name, Members).SetValue(owner, value); }
        static object Call(object owner, string name, params object[] args)
        {
            var matches = owner.GetType().GetMethods(Members).Where(method => method.Name == name && method.GetParameters().Length == args.Length &&
                method.GetParameters().Select((parameter, index) => args[index] == null ? !parameter.ParameterType.IsValueType : parameter.ParameterType.IsInstanceOfType(args[index])).All(value => value)).ToArray();
            Assert.That(matches.Length, Is.EqualTo(1), owner.GetType().FullName + "." + name + " must resolve the actual parameter types uniquely.");
            try { return matches[0].Invoke(owner, args); }
            catch (TargetInvocationException error) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        static BindingMap Hud(BattleHudPreview host) => (BindingMap)Field(host, "hud");
        static IEnumerator Done(Task task) { yield return Until(() => task.IsCompleted, "The owned task did not settle.", 90f); task.GetAwaiter().GetResult(); }
        static IEnumerator Until(Func<bool> ready, string message, float seconds = 3f) { float end = Time.realtimeSinceStartup + seconds; while (!ready()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), message); yield return null; } }
        static string Hash(string value) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value.TrimStart('\ufeff').Replace("\r\n", "\n")))).Replace("-", "").ToLowerInvariant(); }

        sealed class Labels : ILocaleService
        {
            readonly Dictionary<string, string> rows = JObject.Parse(global::AstralOath.Editor.NameFiles.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"].ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => rows.TryGetValue(key, out var value) ? value : key;
        }
        internal static void InstallCharacterPages(object navigation, Transform parent, BindingScope login)
        {
            var pages = navigation.GetType().GetField("pages", Members);
            var value = Activator.CreateInstance(pages.FieldType, Members, null,
                new object[] { new UIViewRegistry(), new CharacterIndexAssets(), parent, login }, null);
            pages.SetValue(navigation, value);
        }

        sealed class CharacterIndexAssets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                scope.Token.ThrowIfCancellationRequested();
                Assert.That(address, Is.EqualTo(CharacterArtIndex.Address));
                return Task.FromResult(TestArt.Read<T>(address));
            }
        }

        sealed class NoticePage : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            { Assert.That(address, Is.EqualTo(ArenaDraft.Address)); var prefab = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab"); Assert.That(prefab, Is.Not.Null); return Task.FromResult(prefab as T); }
        }
        sealed class PendingPage : IAssetService
        {
            internal int Calls;
            public async Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            { Calls++; Assert.That(address, Is.EqualTo(ArenaDraft.Address)); await Task.Delay(Timeout.Infinite, scope.Token); throw new InvalidOperationException("Unreachable pending page."); }
        }
        sealed class PendingRoom : HttpMessageHandler
        {
            internal int Calls, Posts; internal bool Finished;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Calls++; if (request.Method != HttpMethod.Get) Posts++;
                Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/api/arena/rooms/" + Room));
                try { await Task.Delay(Timeout.Infinite, token); throw new InvalidOperationException("Unreachable room read."); }
                finally { Finished = true; }
            }
        }
        sealed class PublicFeed : HttpMessageHandler
        {
            internal JObject Current; internal int Posts, Disposals;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            { token.ThrowIfCancellationRequested(); if (request.Method != HttpMethod.Get) Posts++; Assert.That(request.Method, Is.EqualTo(HttpMethod.Get)); return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Current.ToString(Formatting.None)) }); }
            protected override void Dispose(bool disposing) { if (disposing) Disposals++; base.Dispose(disposing); }
        }
        sealed class SceneLease : ILoadedScene
        {
            public Scene Scene { get; } internal SceneLease(Scene scene) => Scene = scene;
            public async Task UnloadAsync() { var operation = SceneManager.UnloadSceneAsync(Scene); while (!operation.isDone) await Task.Yield(); }
        }
        static JObject Public(JObject battle)
        {
            JObject Player(string id, string name, string avatar) => new JObject { ["id"] = id, ["displayName"] = name, ["avatarId"] = avatar };
            var host = Player("host", "夹具主办", "c1001"); var guest = Player("guest", "夹具客席", "c1003"); string phase = battle == null ? "preban" : "battle";
            return new JObject { ["protocolVersion"] = 1, ["viewerRole"] = "spectator", ["canCommand"] = false, ["canReady"] = false,
                ["roomId"] = Room, ["draftId"] = Draft, ["phase"] = phase, ["version"] = 1, ["presentationArchiveId"] = Archive,
                ["contentHash"] = "fixture-content", ["host"] = host, ["guest"] = guest, ["battle"] = battle,
                ["draft"] = new JObject { ["id"] = Draft, ["roomId"] = Room, ["phase"] = phase, ["version"] = 1, ["mySide"] = "spectator", ["prebanCount"] = 2,
                    ["host"] = new JObject { ["player"] = host.DeepClone(), ["prebans"] = new JArray(), ["picks"] = new JArray() },
                    ["guest"] = new JObject { ["player"] = guest.DeepClone(), ["prebans"] = new JArray(), ["picks"] = new JArray() } } };
        }
    }
}
#endif
