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
using AstralOath.Client.BattleScene;
using AstralOath.Client.ChannelChat;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using AstralOath.Client.Home;
using ChatView = AstralOath.Client.ChannelChat.ChannelChat;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class BattleMapTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const string Room = "11111111111111111111111111111111", Draft = "22222222222222222222222222222222";
        const string Archive = "33333333333333333333333333333333";
        const string TransitionPath = "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset";
        const string GardenPath = "Assets/Game/Modules/BattleScene/Res/Textures/GardenDuel.png";
        readonly List<Scene> scenes = new List<Scene>();
        readonly List<IDisposable> owners = new List<IDisposable>();
        readonly List<Object> copies = new List<Object>();
        Scene originalScene;

        [SetUp]
        public void RememberScene() => originalScene = SceneManager.GetActiveScene();

        [Test]
        public void OnlineTransitionKeepsTheOriginalArenaAndWiresTheOptionalMockGarden()
        {
            var assets = Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>(TransitionPath);
            var field = MockField();
            Assert.That(assets, Is.Not.Null);
            Assert.That(field.GetValue(assets), Is.SameAs(Garden()), "Mock combat must use the pinned native-atlas Garden sprite and its explicit reference frame.");
            var arena = (Sprite)typeof(BattleOnlineTransitionAssets).GetField("arenaBackdrop", Instance).GetValue(assets);
            Assert.That(arena, Is.Not.Null);
            Assert.That(UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(arena)),
                Is.EqualTo("93cd2d9c1d56554cb3a16c6468c3b411"), "The existing Tower/Artifact castle reference must remain unchanged.");
        }

        [UnityTest]
        public IEnumerator PrepareOnlineSelectsTheActualSceneSpriteForEveryPresentationOwner()
        {
            Assert.That(BattleOnlineLaunch.IsActive, Is.False, "Never take over an existing battle.");
            var mockField = MockField();
            var source = Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>(TransitionPath);
            var garden = Garden();
            Assert.That(source, Is.Not.Null);
            Assert.That(mockField.GetValue(source), Is.SameAs(garden), "The real transition resource must be wired before exercising its callers.");
            var catalogText = Assets.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json");
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(catalogText.text);
            var match = BattlePreviewFactory.Create(Draft, 7723, catalog,
                new[] { "c1001", "c1002", "c1008", "c1005" }, new[] { "c1003", "c1004", "c1062", "c1007" }, duel: true);
            var sessionType = Type("BattleOnlineSession");
            var rows = new JArray();
            foreach (string route in new[] { "MockArena", "Spectator", "ReplayArena", "Tower", "ArtifactTrial", "ReplayTower", "MockFallback" })
            {
                var assets = Object.Instantiate(source); copies.Add(assets);
                if (route == "MockFallback") mockField.SetValue(assets, null);
                object online;
                if (route == "Spectator")
                {
                    // A real spectator DTO owner with an in-memory GET transport. No socket or server mutation.
                    var feed = new PublicFeed { Value = Public(JObject.FromObject(match.Snapshot, Serializer())) };
                    var observed = new SpectatorSession(new SpectatorApi(new Uri("http://127.0.0.1:1"), "fixture", Archive, feed), Room, default);
                    owners.Add(observed); yield return Done(observed.ReadAsync(0, default));
                    online = sessionType.GetMethod("ForSpectator", Static).Invoke(null, new object[] { observed });
                    Assert.That(feed.Requests, Is.EqualTo(1)); Assert.That(feed.Posts, Is.Zero);
                }
                else if (route.StartsWith("Replay", StringComparison.Ordinal))
                {
                    var state = JObject.FromObject(match.Snapshot, Serializer());
                    var events = JArray.FromObject(match.OpeningEvents, Serializer());
                    var update = new JObject { ["contentHash"] = new string('b', 64), ["snapshotReset"] = false, ["snapshot"] = state, ["events"] = events };
                    var detail = new JObject { ["record"] = new JObject { ["mode"] = route == "ReplayTower" ? "tower" : "arena",
                        ["contentHash"] = new string('b', 64), ["rulesVersion"] = state["rulesVersion"].DeepClone(), ["replayVersion"] = 1, ["replayAvailable"] = true },
                        ["presentation"] = new JObject { ["archiveId"] = Archive, ["catalogHash"] = new string('c', 64) },
                        ["initial"] = state.DeepClone(), ["result"] = state.DeepClone() };
                    var tape = new JArray(new JObject { ["index"] = 0, ["decisionMilliseconds"] = 0, ["totalWaitMilliseconds"] = 0, ["update"] = update });
                    var data = BattleReplayData.Parse(detail.ToString(), tape.ToString(), Archive);
                    online = sessionType.GetMethod("ForReplay", Static).Invoke(null, new object[] { data });
                }
                else
                {
                    var mode = Enum.Parse(Type("OnlineBattleMode"), route == "MockFallback" ? "MockArena" : route);
                    online = Activator.CreateInstance(sessionType, Instance, null, new object[] {
                        new Uri("http://127.0.0.1:1"), Room, Draft, "fixture-content", "fixture", true, mode, "fixture-content" }, null);
                }
                owners.Add((IDisposable)online);
                // Presentation fixture: real shared initial state, no Fetch/Submit or decision progression.
                sessionType.GetProperty("Snapshot", Instance).SetValue(online, match.Snapshot);
                var presentation = sessionType.GetProperty("PresentationMode", Instance).GetValue(online).ToString();
                Assert.That(presentation, Is.EqualTo(route == "Tower" || route == "ReplayTower" ? "Tower" : route == "ArtifactTrial" ? "ArtifactTrial" : "MockArena"));
                var sceneTests = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("AstralOath.Client.Tests.BattleScenePreviewTests")).Single(type => type != null);
                var scene = (Scene)sceneTests.GetMethod("LoadPlayerOpeningScene", Static).Invoke(null, new object[] { null, false }); scenes.Add(scene);
                yield return Loaded(scene);
                Assert.That(SceneManager.SetActiveScene(scene), Is.True);
                var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(value => value);
                host.AutoStartBattle = false;
                yield return null;
                yield return Done((Task)Call(host, "ConfigureOnlineRosterAsync", match.Snapshot, CancellationToken.None));
                Call(host, "PrepareOnline", online, assets, catalog);
                // Keep the real entry owner paused before Begin/Finish: no battle input, skill audio or polling.
                yield return null;
                var stage = (GameObject)typeof(BattleHudPreview).GetField("stageBackground", Instance).GetValue(host);
                var renderer = stage.GetComponent<SpriteRenderer>();
                var expected = route == "MockArena" || route == "Spectator" || route == "ReplayArena" ? garden :
                    (Sprite)typeof(BattleOnlineTransitionAssets).GetField("arenaBackdrop", Instance).GetValue(assets);
                rows.Add(new JObject { ["route"] = route, ["presentationMode"] = presentation,
                    ["sprite"] = UnityEditor.AssetDatabase.GetAssetPath(renderer.sprite),
                    ["expected"] = UnityEditor.AssetDatabase.GetAssetPath(expected), ["sortingOrder"] = renderer.sortingOrder,
                    ["active"] = renderer.enabled && renderer.gameObject.activeInHierarchy, ["nativeScene"] = scene.path,
                    ["sceneHandle"] = scene.handle, ["loaded"] = scene.isLoaded });
                Save(rows);
                Assert.That(renderer.sprite, Is.SameAs(expected), route + " must select its sprite through the actual PrepareOnline/InstallOnlineBackdrop path.");
                Assert.That(renderer.enabled && stage.activeInHierarchy, Is.True);
                Assert.That(renderer.sortingOrder, Is.EqualTo(-70));
                var simulation = typeof(BattleHudPreview).GetField("simulation", Instance).GetValue(host);
                var routeHud = (BindingMap)typeof(BattleHudPreview).GetField("hud", Instance).GetValue(host);
                Assert.That(routeHud.Require<GameButton>("auto").gameObject.activeSelf, Is.EqualTo(route == "Tower"),
                    route + " must never expose player automation to spectators, replays or live PvP.");
                Assert.That(routeHud.transform.Find("DungeonPause") != null, Is.EqualTo(route == "Tower"),
                    route + " must not borrow the live tower exit action from the battle backdrop.");
                foreach (string property in new[] { "StartedSkillVoices", "StartedSkillSounds", "StartedHitSounds" })
                    Assert.That(simulation.GetType().GetProperty(property).GetValue(simulation), Is.EqualTo(0));
                if (originalScene.IsValid() && originalScene.isLoaded) SceneManager.SetActiveScene(originalScene);
                yield return SceneManager.UnloadSceneAsync(scene);
                ((IDisposable)online).Dispose(); owners.Remove((IDisposable)online);
                Object.DestroyImmediate(assets); copies.Remove(assets);
            }
            Assert.That(rows.Count, Is.EqualTo(7));
        }

        // 无参数，返回 IEnumerator。真实爬塔场景配合隔离的弃权回执，核验菜单不暂停、取消、继续和重复确认。
        [UnityTest, Timeout(90000)]
        public IEnumerator TowerMenuKeepsPlayingAndConfirmsSurrender() => RunTowerBattle(BattleOutcome.InProgress);

        // 无参数，返回 IEnumerator。验证普通竞技场胜利结算的确认按钮只返回一次。
        [UnityTest, Timeout(90000)]
        public IEnumerator TowerVictoryConfirmReturnsOnce() => RunTowerBattle(BattleOutcome.AllyVictory);

        // 无参数，返回 IEnumerator。验证普通竞技场失败结算的确认按钮不会再次投降。
        [UnityTest, Timeout(90000)]
        public IEnumerator TowerDefeatConfirmReturnsOnce() => RunTowerBattle(BattleOutcome.EnemyVictory);

        // 无参数，返回 IEnumerator。核验进场魂力显隐和托管指令，未收到回执时不能重复出手。
        [UnityTest, Timeout(90000)]
        public IEnumerator TowerOpeningSoulsAndAutoUsePlayerTurn() => RunTowerBattle(BattleOutcome.InProgress, true);

        // host（BattleHudPreview）为已入场战斗，dungeon（bool）标识副本。返回 void，核对常态镜头、后排边距和下排脚点。
        internal static void AssertCombatFraming(BattleHudPreview host, bool dungeon)
        {
            var camera = host.GetComponent<Canvas>().worldCamera;
            var viewport = camera.GetComponent<BattlePreviewViewport>();
            var units = host.gameObject.scene.GetRootGameObjects().Single(root => root.name == NodeLabel.Format("Units")).transform;
            var allies = units.Find(NodeLabel.Path("Allies"));
            float previous = camera.orthographicSize;
            try
            {
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(2560, 1080), new Vector2Int(1280, 960) })
                {
                    Call(viewport, "ApplyScreen", size, new Rect(Vector2.zero, size));
                    float aspectFit = Mathf.Max(1f, (16f / 9f) / camera.aspect);
                    if (dungeon && camera.aspect > 16f / 9f)
                        aspectFit = Mathf.Clamp(1.12f * (16f / 9f) / camera.aspect, .84f, 1f);
                    float original = 5.4f * (dungeon ? 1f : .90f) * aspectFit;
                    Assert.That(original / camera.orthographicSize, Is.InRange(1.045f, 1.075f), "战斗镜头拉近幅度 " + size);
                    var lower = camera.WorldToViewportPoint(allies.GetChild(1).position);
                    var rear = camera.WorldToViewportPoint(allies.GetChild(3).position);
                    Assert.That(lower.y, Is.GreaterThanOrEqualTo(.16f), "下排避开底部技能栏 " + size);
                    var upper = camera.WorldToViewportPoint(allies.GetChild(2).position);
                    if (camera.aspect >= 16f / 9f)
                        Assert.That(upper.y - lower.y, Is.GreaterThan(.2f), "上下排错开 " + size);
                    Assert.That(upper.y, Is.LessThan(.49f), "上排预留头顶状态栏 " + size);
                    Assert.That(rear.x, Is.GreaterThanOrEqualTo(dungeon ? .14f : .106f), "后排武器避开副本行动序列并保留屏幕边距 " + size);
                    Assert.That(camera.WorldToViewportPoint(allies.GetChild(0).position).x - rear.x,
                        Is.GreaterThan(.15f), "保留前后排间距 " + size);
                }
            }
            finally
            {
                Call(viewport, "ApplyScreen", new Vector2Int(Screen.width, Screen.height), Screen.safeArea);
            }
            Assert.That(camera.orthographicSize, Is.EqualTo(previous).Within(.001f), "切换长宽比后不得叠加倍率");
        }

        // outcome（BattleOutcome）指定对局状态，checkAuto（bool）选择托管镜头或退出流程，返回 IEnumerator 供 PlayMode 运行。
        IEnumerator RunTowerBattle(BattleOutcome outcome, bool checkAuto = false)
        {
            Assert.That(BattleOnlineLaunch.IsActive, Is.False);
            var source = Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>(TransitionPath);
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(Assets.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/BattleScene/Configs/battle-catalog.json").text);
            var match = BattlePreviewFactory.Create(Draft, 7723, catalog,
                new[] { "c1001", "c1002", "c1008", "c1005" }, new[] { "c1003", "c1004", "c1062", "c1007" }, duel:true);
            var sessionType = Type("BattleOnlineSession");
            var online = Activator.CreateInstance(sessionType, Instance, null, new object[] {
                new Uri("http://127.0.0.1:1"), Room, Draft, "fixture-content", "fixture", true,
                Enum.Parse(Type("OnlineBattleMode"), "Tower"), "fixture-content" }, null);
            owners.Add((IDisposable)online);
            var state = match.Snapshot;
            if (checkAuto)
            {
                sessionType.GetField("heroes", Instance).SetValue(online, catalog.heroes.ToDictionary(h => h.id, StringComparer.Ordinal));
                var actor = state.Units.Where(unit => unit.Slot.Side == BattleSide.Ally).OrderBy(unit => unit.Slot.Position).First();
                state = BattlePresentationWire.Snapshot(state.BattleId, state.RulesVersion, state.LastCommandSequence,
                    state.LastEventSequence, state.TurnNumber, actor.InstanceId, state.Outcome, 20, 10,
                    state.Units.ToArray(), state.Frenzy, state.Mode);
            }
            sessionType.GetProperty("Snapshot", Instance).SetValue(online, state);
            var sceneTests = AppDomain.CurrentDomain.GetAssemblies().Select(assembly =>
                assembly.GetType("AstralOath.Client.Tests.BattleScenePreviewTests")).Single(type => type != null);
            var scene = (Scene)sceneTests.GetMethod("LoadPlayerOpeningScene", Static).Invoke(null, new object[] {null, false});
            scenes.Add(scene);
            yield return Loaded(scene);
            Assert.That(SceneManager.SetActiveScene(scene), Is.True);
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(value => value);
            host.AutoStartBattle = false;
            yield return null;
            yield return Done((Task)Call(host, "ConfigureOnlineRosterAsync", match.Snapshot, CancellationToken.None));
            var feed = new TowerExitFeed();
            var transport = sessionType.GetField("http", Instance);
            ((HttpClient)transport.GetValue(online)).Dispose();
            transport.SetValue(online, new HttpClient(feed));
            int chats = 0;
            using var login = new BindingScope(default);
            var navigation = ChatNavigation(host.transform, login);
            Task chatOpening = null;
            Func<Transform,CancellationToken,Task> showChat = (root, token) =>
            {
                Assert.That(root.gameObject.activeInHierarchy && !token.IsCancellationRequested, Is.True);
                chats++;
                return chatOpening = (Task)Call(navigation, "OpenChannelAsync", root, token);
            };
            Call(host, "SetHudActions", new BattleHudActions { Chat = showChat });
            Call(host, "PrepareOnline", online, source, catalog);
            var hud = (BindingMap)typeof(BattleHudPreview).GetField("hud", Instance).GetValue(host);
            var gate = hud.GetComponent<CanvasGroup>();
            var simulation = typeof(BattleHudPreview).GetField("simulation", Instance).GetValue(host);
            bool PanelOpen() => (bool)simulation.GetType().GetField("panelOpen", Instance).GetValue(simulation);
            if (checkAuto)
            {
                var shots = Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_WAVE_CAPTURE");
                var ally = hud.transform.Find(NodeLabel.Path("Soul Gauge/Soul Indicators"));
                var enemy = hud.transform.parent.Find(NodeLabel.Path("Opponent Soul Rail"));
                Call(host, "BeginOnlineArrival");
                yield return null;
                if (!string.IsNullOrEmpty(shots)) yield return BattleActionFeedbackVisualTests.CaptureScene(scene,"SoulEntry",shots,2348,1320);
                Assert.That(gate.alpha, Is.Zero);
                foreach (string key in new[] { "Auto", "Chat", "Pause" })
                    DungeonWavePlayTests.AssertTopHit(hud.Require<GameButton>("pause").transform.parent.Find(key));
                Assert.That(ally.GetChild(0).gameObject.activeInHierarchy, Is.False, "Soul book orbs leaked through the arrival gate.");
                Assert.That(enemy.gameObject.activeInHierarchy, Is.False, "Opponent dots and orbs must wait for the HUD.");
                yield return new WaitForSecondsRealtime(1.55f);
                Call(host, "FinishOnlineEntry");
                yield return null;
                AssertCombatFraming(host, false);
                if (!string.IsNullOrEmpty(shots)) yield return BattleActionFeedbackVisualTests.CaptureScene(scene, "TowerReady", shots, 2348, 1320);
                Assert.That(ally.Cast<Transform>().Count(item => item.gameObject.activeInHierarchy), Is.EqualTo(2));
                Assert.That(enemy.gameObject.activeInHierarchy, Is.True);
                Assert.That(enemy.GetComponentsInChildren<MeshRenderer>().Length, Is.GreaterThan(0));
                var auto = hud.Require<GameButton>("auto");
                Assert.That(auto.isActiveAndEnabled && auto.IsInteractable(), Is.True);
                var rays = auto.GetComponentInParent<UnityEngine.UI.GraphicRaycaster>();
                var press = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                {
                    position = RectTransformUtility.WorldToScreenPoint(rays.eventCamera, auto.transform.position),
                    button = UnityEngine.EventSystems.PointerEventData.InputButton.Left
                };
                var top = new List<UnityEngine.EventSystems.RaycastResult>();
                rays.Raycast(press, top);
                Assert.That(top.First().gameObject.GetComponentInParent<GameButton>(), Is.EqualTo(auto));
                var strip = hud.Require<BindingMap>("dungeonIntro");
                auto.OnPointerClick(press);
                Assert.That(strip.Require<CanvasGroup>("auto").alpha, Is.EqualTo(1f));
                auto.onClick.Invoke();
                Assert.That(strip.Require<CanvasGroup>("auto").alpha, Is.Zero);
                Assert.That(feed.Attack, Is.Null, "Turning off before the decision must preserve manual control.");
                auto.onClick.Invoke();
                strip.Require<GameButton>("autoButton0").onClick.Invoke();
                hud.Require<GameButton>("pause").onClick.Invoke();
                var options = hud.transform.Find("DungeonPause").GetComponent<BindingMap>();
                options.Require<GameButton>("abandon").onClick.Invoke();
                Assert.That(options.Require<BindingMap>("confirmation").gameObject.activeInHierarchy, Is.True);
                Assert.That(host.IsPaused, Is.False);
                for (int i = 0; i < 90 && feed.Attack == null; i++) yield return null;
                Assert.That(feed.Attack, Is.Not.Null, "The player's automatic choice must reach the tower command endpoint.");
                options.Require<BindingMap>("confirmation").Require<GameButton>("cancel").onClick.Invoke();
                options.Require<GameButton>("resume").onClick.Invoke();
                Assert.That((string)feed.Attack["actorId"], Is.EqualTo(state.CurrentActorId));
                Assert.That((string)feed.Attack["skillId"], Is.EqualTo(state.GetUnit(state.CurrentActorId).Form.SkillIds[0]));
                Assert.That((ulong)feed.Attack["sequence"], Is.EqualTo(state.LastCommandSequence + 1));
                yield return new WaitForSecondsRealtime(.25f);
                if (!string.IsNullOrEmpty(shots)) yield return BattleActionFeedbackVisualTests.CaptureScene(scene,"TowerAuto",shots,2348,1320);
                Assert.That(feed.Commands, Is.EqualTo(1), "An outstanding command must never be submitted twice.");
                var rejection = JObject.FromObject(new { ContentHash = "fixture-content", Snapshot = state,
                    Events = Array.Empty<BattleFlowEvent>(), Status = BattleCommandStatus.InvalidAction },
                    JsonSerializer.Create(new JsonSerializerSettings { ContractResolver = new CamelCasePropertyNamesContractResolver() }));
                feed.Reply(HttpStatusCode.OK, rejection.ToString());
                for (int i = 0; i < 90 && feed.Commands == 1 && strip.Require<CanvasGroup>("auto").alpha > 0f; i++)
                    yield return null;
                Assert.That(feed.Commands, Is.EqualTo(1), "A rejected auto command must not loop on the same snapshot.");
                Assert.That(strip.Require<CanvasGroup>("auto").alpha, Is.Zero);
                Assert.That((bool)sessionType.GetProperty("CanSubmit", Instance).GetValue(online), Is.True);
                yield break;
            }
            gate.alpha = 1; gate.blocksRaycasts = true;
            if (outcome != BattleOutcome.InProgress)
            {
                var options = hud.transform.Find("DungeonPause").GetComponent<BindingMap>();
                if (outcome == BattleOutcome.AllyVictory)
                {
                    hud.Require<GameButton>("pause").onClick.Invoke();
                    options.Require<GameButton>("abandon").onClick.Invoke();
                    Assert.That(options.Require<BindingMap>("confirmation").gameObject.activeInHierarchy, Is.True);
                }
                else
                {
                    hud.Require<GameButton>("pause").transform.parent.Find("Chat").GetComponent<GameButton>().onClick.Invoke();
                    Assert.That(PanelOpen(), Is.True);
                }
                var initial = match.Snapshot;
                var terminal = BattlePresentationWire.Snapshot(initial.BattleId, initial.RulesVersion,
                    initial.LastCommandSequence, initial.LastEventSequence, initial.TurnNumber, null, outcome,
                    initial.AllySoul, initial.EnemySoul, initial.Units.ToArray(), initial.Frenzy, initial.Mode);
                sessionType.GetProperty("Snapshot", Instance).SetValue(online, terminal);
                Call(simulation, "ShowOnlineResult");
                Assert.That(options.gameObject.activeSelf, Is.False);
                Assert.That(PanelOpen(), Is.False);
                if (outcome == BattleOutcome.EnemyVictory)
                {
                    var endingChat = navigation.GetType().GetField("chatPanel", Instance).GetValue(navigation);
                    var endingToken = (CancellationToken)endingChat.GetType().GetProperty("Token", Instance).GetValue(endingChat);
                    Assert.That(endingToken.IsCancellationRequested, Is.True, "结算当帧应撤销聊天窗口的生命周期。");
                    // SocialPanel 在同步上下文变化时把销毁操作派回 Unity 线程。
                    yield return null;
                    Assert.That((bool)endingChat.GetType().GetProperty("IsOpen", Instance).GetValue(endingChat), Is.False);
                }
                var result = hud.GetComponentsInChildren<BindingMap>(true)
                    .Single(map => map.name == global::AstralOath.Client.Core.NodeLabel.Format("BattleResult"));
                var finish = result.Require<GameButton>("confirm");
                Assert.That(finish.isActiveAndEnabled && finish.IsInteractable(), Is.True);
                int returns = 0, exits = 0;
                Func<Task> onReturn = () => { returns++; return Task.CompletedTask; };
                Action onExit = () => exits++;
                BattleOnlineLaunch.Returning += onReturn;
                BattleOnlineLaunch.Exited += onExit;
                try
                {
                    finish.onClick.Invoke();
                    finish.onClick.Invoke();
                    for (int i = 0; i < 30 && exits == 0; i++) yield return null;
                    Assert.That(returns, Is.EqualTo(1), "Result confirmation must return to the arena exactly once.");
                    Assert.That(exits, Is.EqualTo(1));
                    Assert.That(feed.Requests, Is.Zero, "A finished battle must not be surrendered.");
                }
                finally
                {
                    BattleOnlineLaunch.Returning -= onReturn;
                    BattleOnlineLaunch.Exited -= onExit;
                }
                yield break;
            }
            var output = Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_WAVE_CAPTURE");
            var pause = hud.Require<GameButton>("pause");
            yield return null;
            if (!string.IsNullOrEmpty(output)) yield return BattleActionFeedbackVisualTests.CaptureScene(scene,"TowerControls",output,2348,1320);
            var chat = pause.transform.parent.Find("Chat").GetComponent<GameButton>();
            Assert.That(chat && chat.IsInteractable() && chat.targetGraphic.raycastTarget, Is.True);
            var raycaster = chat.GetComponentInParent<UnityEngine.UI.GraphicRaycaster>();
            var pointer = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(raycaster.eventCamera, chat.transform.position),
                button = UnityEngine.EventSystems.PointerEventData.InputButton.Left
            };
            var hits = new List<UnityEngine.EventSystems.RaycastResult>();
            raycaster.Raycast(pointer, hits);
            Assert.That(hits, Is.Not.Empty);
            Assert.That(hits[0].gameObject, Is.EqualTo(chat.gameObject));
            chat.OnPointerClick(pointer);
            chat.onClick.Invoke();
            Assert.That(chats, Is.EqualTo(1));
            Assert.That(PanelOpen(), Is.True);
            Assert.That(host.IsPaused, Is.False);
            yield return new WaitForSecondsRealtime(.35f);
            if (chatOpening.IsFaulted) throw chatOpening.Exception;
            var social = navigation.GetType().GetField("chatPanel", Instance).GetValue(navigation);
            var portal = (Transform)social.GetType().GetProperty("Parent", Instance).GetValue(social);
            Assert.That(portal.IsChildOf(hud.transform), Is.True);
            Assert.That(portal.GetComponent<Canvas>().sortingOrder, Is.GreaterThan(pause.GetComponent<Canvas>().sortingOrder));
            var chatMap = portal.GetComponentInChildren<BindingMap>();
            var closeChat = chatMap.Require<GameButton>("close");
            Assert.That(chatMap.GetComponentsInChildren<TMPro.TMP_Text>().Any(text => text.text.Contains("大家好")), Is.True);
            if (!string.IsNullOrEmpty(output)) yield return BattleActionFeedbackVisualTests.CaptureScene(scene,"TowerChat",output,2348,1320);
            Assert.That(host.IsPaused, Is.False);
            pause.onClick.Invoke();
            Assert.That(hud.transform.Find("DungeonPause").gameObject.activeSelf, Is.False);
            var chatRaycaster = closeChat.GetComponentInParent<UnityEngine.UI.GraphicRaycaster>();
            pointer.position = RectTransformUtility.WorldToScreenPoint(chatRaycaster.eventCamera, closeChat.transform.position);
            hits.Clear();
            chatRaycaster.Raycast(pointer, hits);
            Assert.That(hits, Is.Not.Empty);
            Assert.That(hits[0].gameObject.GetComponentInParent<GameButton>(), Is.EqualTo(closeChat));
            closeChat.OnPointerClick(pointer);
            float resumeBy = Time.realtimeSinceStartup + 3f;
            while(PanelOpen() && Time.realtimeSinceStartup < resumeBy) yield return null;
            Assert.That(chatOpening.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(host.IsPaused, Is.False);
            Assert.That(feed.Requests, Is.Zero);
            Assert.That(pause.isActiveAndEnabled && pause.IsInteractable(), Is.True, "Tower must expose pause beside chat.");
            Assert.That(hud.Require<GameButton>("auto").isActiveAndEnabled, Is.True);
            pause.onClick.Invoke();
            Assert.That(host.IsPaused, Is.False);
            Assert.That(PanelOpen(), Is.True);
            var menu = hud.transform.Find("DungeonPause").GetComponent<BindingMap>();
            Assert.That(menu.gameObject.activeInHierarchy, Is.True);
            Assert.That(menu.GetComponent<Canvas>().overrideSorting, Is.True);
            Assert.That(menu.GetComponent<Canvas>().sortingOrder, Is.GreaterThan(pause.GetComponent<Canvas>().sortingOrder));
            Assert.That(menu.Require<GameButton>("restart").gameObject.activeSelf, Is.False);
            Assert.That(menu.Require<GameButton>("settings").gameObject.activeSelf, Is.False);
            Assert.That(menu.Require<GameButton>("abandon").GetComponentInChildren<GameText>().text, Is.EqualTo("退出对局"));
            if (!string.IsNullOrEmpty(output)) yield return BattleActionFeedbackVisualTests.CaptureScene(scene,"TowerPause",output,2348,1320);
            var panel = menu.Require<BindingMap>("confirmation");
            menu.Require<GameButton>("abandon").onClick.Invoke();
            Assert.That(panel.gameObject.activeInHierarchy, Is.True);
            Assert.That(panel.Require<GameText>("body").text, Does.Contain("失败").And.Contain("连胜"));
            if (!string.IsNullOrEmpty(output)) yield return BattleActionFeedbackVisualTests.CaptureScene(scene,"TowerConfirm",output,2348,1320);
            var area = (RectTransform)panel.transform;
            Assert.That(area.rect.height, Is.EqualTo(585f).Within(.1f), "The pause prompt must use the common height.");
            Assert.That(area.rect.width, Is.EqualTo(((RectTransform)menu.transform).rect.width).Within(.1f));
            var heading = panel.Require<GameText>("title");
            Assert.That(heading.fontSize, Is.EqualTo(39f));
            Assert.That(heading.fontStyle.HasFlag(TMPro.FontStyles.Bold), Is.True);
            Assert.That((Color32)heading.color, Is.EqualTo(new Color32(244,244,244,255)));
            Assert.That(panel.Require<GameText>("body").fontSize, Is.EqualTo(30f));
            panel.Require<GameButton>("cancel").onClick.Invoke();
            Assert.That(host.IsPaused, Is.False);
            Assert.That(PanelOpen(), Is.True);
            Assert.That(menu.Require<GameButton>("abandon").IsInteractable(), Is.True, "Exiting must remain available after cancel.");
            Assert.That(feed.Requests, Is.Zero);
            menu.Require<GameButton>("resume").onClick.Invoke();
            Assert.That(host.IsPaused, Is.False);
            pause.onClick.Invoke();
            menu.Require<GameButton>("abandon").onClick.Invoke();
            var confirm = panel.Require<GameButton>("confirm");
            Assert.That(confirm.isActiveAndEnabled && confirm.IsInteractable(), Is.True);
            confirm.onClick.Invoke(); confirm.onClick.Invoke();
            menu.Require<GameButton>("close").onClick.Invoke();
            Assert.That(feed.Requests, Is.EqualTo(1));
            Assert.That(host.IsPaused, Is.False);
            feed.Reply(HttpStatusCode.ServiceUnavailable, "{}");
            for(int i=0; i<30 && !panel.Require<GameText>("body").text.Contains("重试"); i++) yield return null;
            Assert.That(panel.Require<GameText>("body").text, Does.Contain("重试"));
            Assert.That(host.IsPaused, Is.False);
            confirm.onClick.Invoke();
            Assert.That(feed.Requests, Is.EqualTo(2));
            feed.Reply(HttpStatusCode.Conflict, "{\"code\":\"tower_battle_finished\"}");
            for(int i=0; i<30 && PanelOpen(); i++) yield return null;
            Assert.That(host.IsPaused, Is.False, "Natural outcome won the race, resume the original battle result.");
            Assert.That(menu.gameObject.activeInHierarchy, Is.False);
            int returned = 0, exited = 0;
            Task Returning() { returned++; return Task.CompletedTask; }
            void Exited() => exited++;
            BattleOnlineLaunch.Returning += Returning;
            BattleOnlineLaunch.Exited += Exited;
            try
            {
                pause.onClick.Invoke();
                menu.Require<GameButton>("abandon").onClick.Invoke();
                confirm.onClick.Invoke();
                Assert.That(feed.Requests, Is.EqualTo(3));
                Assert.That(returned, Is.Zero);
                feed.Reply(HttpStatusCode.OK, "{\"surrendered\":true}");
                for(int i=0; i<30 && exited==0; i++) yield return null;
                Assert.That(returned, Is.EqualTo(1));
                Assert.That(exited, Is.EqualTo(1));
                // 该测试的场景由夹具托管，可另模拟服务端终止会话。失效会话只返回，不能再发起投降。
                yield return null;
                host.ResumeBattle();
                sessionType.GetProperty("Terminated", Instance).SetValue(online, true);
                pause.onClick.Invoke();
                for(int i=0; i<30 && exited==1; i++) yield return null;
                Assert.That(exited, Is.EqualTo(2));
                Assert.That(feed.Requests, Is.EqualTo(3));
            }
            finally
            {
                BattleOnlineLaunch.Returning -= Returning;
                BattleOnlineLaunch.Exited -= Exited;
            }
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (originalScene.IsValid() && originalScene.isLoaded) SceneManager.SetActiveScene(originalScene);
            foreach (var scene in scenes) if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            scenes.Clear();
            foreach (var owner in owners) owner.Dispose(); owners.Clear();
            foreach (var copy in copies) if (copy) Object.DestroyImmediate(copy); copies.Clear();
        }

        static FieldInfo MockField()
        {
            var field = typeof(BattleOnlineTransitionAssets).GetField("mockBackdrop", Instance);
            Assert.That(field, Is.Not.Null, "A separate optional Mock backdrop must not overwrite arenaBackdrop for Tower and ArtifactTrial.");
            Assert.That(field.FieldType, Is.EqualTo(typeof(Sprite))); return field;
        }
        static Sprite Garden()
        {
            var sprite = Assets.LoadAssetAtPath<Sprite>(GardenPath); Assert.That(sprite, Is.Not.Null);
            Assert.That(UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(sprite)), Is.EqualTo("08b5e77af902561cbc33da9ba00445b1"));
            return sprite;
        }
        static Type Type(string shortName) => typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene." + shortName, true);
        static object Call(object target, string name, params object[] args)
        {
            try { return target.GetType().GetMethod(name, Instance).Invoke(target, args); }
            catch (TargetInvocationException error) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        static JsonSerializer Serializer() => JsonSerializer.Create(new JsonSerializerSettings { ContractResolver = new CamelCasePropertyNamesContractResolver() });
        static IEnumerator Loaded(Scene scene)
        {
            float end = Time.realtimeSinceStartup + 90;
            while (!scene.IsValid() || !scene.isLoaded)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), "The actual returned BattleScene handle did not finish loading: " + scene.handle);
                yield return null;
            }
            Assert.That(Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Single(loaded => loaded.handle == scene.handle).isLoaded, Is.True);
        }
        static IEnumerator Done(Task task)
        {
            float end = Time.realtimeSinceStartup + 90;
            while (!task.IsCompleted) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), "The owned scene task did not finish."); yield return null; }
            task.GetAwaiter().GetResult();
        }
        static void Save(JArray rows)
        {
            var folder = Environment.GetEnvironmentVariable("ASTRAL_BATTLE_MAP_QA"); if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "MapRoutes.json"), new JObject { ["fixture"] = "Actual scene/8 configured actors/PrepareOnline; initial shared snapshot only",
                ["limits"] = "No HTTP socket, input, battle progression, reward, audio playback or visual acceptance; static Garden atlas composition retains its source limitations.", ["routes"] = rows }.ToString());
        }
        static JObject Public(JObject state)
        {
            JObject Player(string id) => new JObject { ["id"] = id, ["displayName"] = id, ["avatarId"] = "c1001" };
            var host = Player("host"); var guest = Player("guest");
            return new JObject { ["protocolVersion"] = 1, ["viewerRole"] = "spectator", ["canCommand"] = false, ["canReady"] = false,
                ["roomId"] = Room, ["draftId"] = Draft, ["phase"] = "battle", ["version"] = 1, ["presentationArchiveId"] = Archive,
                ["contentHash"] = "fixture-content", ["host"] = host, ["guest"] = guest,
                ["battle"] = new JObject { ["contentHash"] = "fixture-content", ["snapshot"] = state, ["events"] = new JArray(), ["snapshotReset"] = true },
                ["draft"] = new JObject { ["id"] = Draft, ["roomId"] = Room, ["phase"] = "battle", ["version"] = 1, ["mySide"] = "spectator", ["prebanCount"] = 2,
                    ["host"] = new JObject { ["player"] = host.DeepClone(), ["prebans"] = new JArray(), ["picks"] = new JArray() },
                    ["guest"] = new JObject { ["player"] = guest.DeepClone(), ["prebans"] = new JArray(), ["picks"] = new JArray() } } };
        }
        // 组装战斗聊天依赖，root 为场景根，login 为测试登录作用域。仅替换传输层，保留真实导航、弹板、资源和关闭流程。
        static object ChatNavigation(Transform root, BindingScope login)
        {
            var api = new ChannelChatBinderTests.Api();
            api.messages.Add(new ChatMessage { id = "1", kind = "text", channel = 1, text = "大家好",
                createdAt = DateTimeOffset.UtcNow.ToString("O"),
                player = new ChatSender { id = "other", displayName = "云朵", avatarId = "c1002" } });
            var session = new ChannelChatSession(api, login.Token);
            login.Add(session.Dispose);
            var registry = new UIViewRegistry();
            registry.Register<ChatView>();
            var art = new TowerChatAssets();
            var assembly = typeof(FoundationEntry).Assembly;
            var navigationType = assembly.GetType("AstralOath.Client.FoundationDemo.StartupNavigation", true);
            var navigation = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(navigationType);
            void Set(string field, object value) => navigationType.GetField(field, Instance).SetValue(navigation, value);
            Set("views", registry); Set("chatSession", session); Set("assets", art);
            Set("pages", Activator.CreateInstance(assembly.GetType("AstralOath.Client.FoundationDemo.HomePagePreparation", true),
                Instance, null, new object[] { registry, art, root, login }, null));
            return navigation;
        }

        sealed class TowerChatAssets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                if (address.StartsWith("character/", StringComparison.Ordinal))
                    return Task.FromResult(global::AstralOath.Editor.TestCharacterArt.Read<T>(address));
                var path = address == ChatView.Address ? "ChannelChat/Res/Prefab/ChannelChat.prefab" :
                    address == HomeHeroArt.Address ? "Home/Configs/HomeHeroArt.asset" :
                    address == ArtifactArtCatalog.Address ? "Home/Configs/ArtifactArtCatalog.asset" :
                    throw new InvalidOperationException("Unexpected chat asset: " + address);
                return Task.FromResult(Assets.LoadAssetAtPath<T>("Assets/Game/Modules/" + path));
            }
        }

        sealed class TowerExitFeed : HttpMessageHandler
        {
            TaskCompletionSource<HttpResponseMessage> pending;
            internal int Requests, Commands;
            internal JObject Attack;
            // request（HttpRequestMessage）是攻防请求，token（CancellationToken）用于关闭时取消。返回等待测试回复的 Task<HttpResponseMessage>。
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (request.Method == HttpMethod.Get || request.RequestUri.AbsolutePath == "/api/arena/tower/battles/" + Room + "/commands")
                {
                    if (request.Method == HttpMethod.Post)
                    {
                        Attack = JObject.Parse(request.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                        Commands++;
                    }
                    var awaiting = new TaskCompletionSource<HttpResponseMessage>();
                    if (request.Method == HttpMethod.Post) pending = awaiting;
                    token.Register(() => awaiting.TrySetCanceled());
                    return awaiting.Task;
                }
                Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
                Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/api/arena/tower/battles/" + Room + "/surrender"));
                Assert.That(request.Headers.Authorization.ToString(), Is.EqualTo("Bearer fixture"));
                Assert.That(request.Content.ReadAsStringAsync().GetAwaiter().GetResult(), Is.EqualTo("{}"));
                Requests++;
                pending = new TaskCompletionSource<HttpResponseMessage>();
                return pending.Task;
            }
            internal void Reply(HttpStatusCode status, string json) =>
                pending.SetResult(new HttpResponseMessage(status) { Content = new StringContent(json) });
        }
        sealed class PublicFeed : HttpMessageHandler
        {
            internal JObject Value; internal int Requests, Posts;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested(); Requests++; if (request.Method != HttpMethod.Get) Posts++;
                Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Value.ToString(Formatting.None)) });
            }
        }
    }
}
#endif
