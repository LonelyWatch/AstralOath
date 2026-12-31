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
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonResultTests
    {
        const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        const string ResultPath = "Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReward.prefab";
        DungeonWavePlayTests wave;
        IEnumerator waveSteps;
        string priorCapture;
        bool captureChanged;

        [UnityTest, Timeout(170000)]
        public IEnumerator ARealQueuedVictoryKeepsCombatHudCoveredThroughResultOverlayChanges()
        {
            priorCapture = Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_WAVE_CAPTURE");
            captureChanged = true;
            Environment.SetEnvironmentVariable("ASTRAL_DUNGEON_WAVE_CAPTURE",
                Environment.GetEnvironmentVariable("ASTRAL_RESULT_CAPTURE") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/DungeonResultFlow")));
            var missingScopes = new List<string>();
            void Inspect(string message,string stack,LogType type)
            {
                if(type==LogType.Warning && message.StartsWith("c_skeleton_",StringComparison.Ordinal) &&
                    message.Contains("Missing jump_forward/"))missingScopes.Add(message);
            }
            Application.logMessageReceived+=Inspect;
            try { yield return CheckQueuedVictory(); }
            finally { Application.logMessageReceived-=Inspect; }
            Assert.That(missingScopes,Is.Empty);
        }

        IEnumerator CheckQueuedVictory()
        {
            wave = new DungeonWavePlayTests();
            waveSteps = wave.QueuedLastKillsKeepTheirOldTargetsThenRunWarningAndDisplayTheActualNextBoss();
            bool checkedResult = false;
            int preparations=0,rankFrames=0;
            BattleHudPreview host = null;
            BindingMap hud = null;
            Transform clear = null, shade = null;
            bool sawClear = false, bodyDuringClear = false, uncoveredBeforeResult = false;
            while (waveSteps.MoveNext())
            {
                yield return waveSteps.Current;
                if (checkedResult) continue;
                if (!host && BattleOnlineLaunch.DungeonOverlayRoot)
                {
                    var scene = (Scene)typeof(DungeonWavePlayTests).GetField("scene", Members).GetValue(wave);
                    host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(value => value);
                    hud = (BindingMap)typeof(BattleHudPreview).GetField("hud", Members).GetValue(host);
                    clear = hud.transform.Find("DungeonClear");
                    shade = hud.transform.Find("DungeonClearShade");
                    var active = typeof(BattleHudPreview).GetField("simulation", Members).GetValue(host);
                    active.GetType().GetField("RankBeforeClear", Members).SetValue(active, (Func<bool,bool>)(ready =>
                    {
                        Assert.That(host.SimulationSnapshot.Outcome.ToString(), Is.EqualTo("AllyVictory"));
                        Assert.That(clear.gameObject.activeInHierarchy, Is.False, "Do not overlap rank and CLEAR.");
                        if(!ready){preparations++;return false;}
                        return ++rankFrames<=2;
                    }));
                }
                if (!host) continue;
                if (clear.gameObject.activeInHierarchy)
                {
                    sawClear = true;
                    var simulation = typeof(BattleHudPreview).GetField("simulation", Members).GetValue(host);
                    var views = (IDictionary)simulation.GetType().GetField("views", Members).GetValue(simulation);
                    bodyDuringClear |= views.Values.Cast<object>().Any(view => (bool)view.GetType().GetProperty("BlocksNextAction", Members).GetValue(view));
                }
                if (sawClear && (!clear.gameObject.activeInHierarchy || !shade.gameObject.activeInHierarchy)) uncoveredBeforeResult = true;
                bool finished = (bool)typeof(BattleOnlineLaunch).GetField("dungeonFinished", Static).GetValue(null);
                if (!finished) continue;
                checkedResult = true;
                BattleOnlineLaunch.CompleteDungeonResult("unrelated-battle", visible: false);
                yield return null; // No result view has been supplied by this controlled subscriber.
                var errors = new List<string>();
                if (!sawClear) errors.Add("CLEAR never appeared.");
                Assert.That(preparations,Is.EqualTo(1),"Read the rank receipt once during the final action.");
                Assert.That(rankFrames,Is.EqualTo(3),"CLEAR follows the visible rank notice without an extra delay.");
                if (bodyDuringClear) errors.Add("CLEAR began before the last body disappeared.");
                var endSimulation = typeof(BattleHudPreview).GetField("simulation", Members).GetValue(host);
                var endViews = (IDictionary)endSimulation.GetType().GetField("views", Members).GetValue(endSimulation);
                if (endViews.Values.Cast<object>().Any(view => (bool)view.GetType().GetProperty("IsDying", Members).GetValue(view)))
                    errors.Add("CLEAR stopped the source death particles before completion.");
                if (uncoveredBeforeResult) errors.Add("Uncovered battle frame between CLEAR and the result notification.");
                if (!clear.gameObject.activeInHierarchy || !shade.gameObject.activeInHierarchy)
                    errors.Add("The result receipt and MVP are still loading but CLEAR is already hidden.");
                Assert.That(errors, Is.Empty);
                AssertCovered(hud);
                BattleOnlineLaunch.CompleteDungeonResult(host.SimulationSnapshot.BattleId, visible: false);
                yield return null;
                Assert.That(clear.gameObject.activeSelf || shade.gameObject.activeSelf, Is.False, "Unblocking after failed composition must also release CLEAR.");
                AssertCovered(hud, false);
                BattleOnlineLaunch.SetDungeonOverlayBlocked(true);
                yield return null;
                AssertCovered(hud);
            }
            Assert.That(checkedResult, Is.True, "The existing real Shared command/scene/event queue must reach its CLEAR-completed result notification.");
        }

        static void AssertCovered(BindingMap hud, bool top = true)
        {
            foreach (string name in new[] { "Active Unit", "Combat Readiness", "Unit Status", "Soul Gauge", "Skills", "Top Bar" })
            {
                var group = hud.transform.Find(NodeLabel.Path(name));
                Assert.That(group, Is.Not.Null, name);
                bool visible = group.gameObject.activeInHierarchy && group.GetComponentsInParent<CanvasGroup>(true).All(canvas => canvas.alpha > .001f);
                Assert.That(visible, Is.EqualTo(name == "Top Bar" && !top),
                    "Combat remains covered after MVP; the original terminal restores only its top bar when unblocked: " + name);
            }
        }

        [Test]
        public void ResultRewardsUseTheSharedSquareCard()
        {
            var map = AssetDatabase.LoadAssetAtPath<GameObject>(ResultPath).GetComponent<BindingMap>();
            var row = map.Require<BindingMap>("rewardTemplate");
            var layout = row.GetComponentInChildren<EquipmentCardLayout>(true);
            Assert.That(layout.SquareArtwork, Is.True);
            Assert.That(layout.ItemProfile, Is.False);
            Assert.That(((RectTransform)row.transform).sizeDelta, Is.EqualTo(new Vector2(100, 100)));
            var grid = row.transform.parent.GetComponent<GridLayoutGroup>();
            Assert.That(grid.cellSize.x, Is.EqualTo(grid.cellSize.y));
            Assert.That(UnityEditor.PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(layout.gameObject),
                Is.EqualTo("Assets/Game/Common/Res/Prefab/EquipmentItemCard.prefab"));
            Assert.That(((Graphic)row.Require<GameButton>("button").targetGraphic).color.a, Is.GreaterThan(0), "The common square shell must not be made invisible for currencies.");
        }

        [UnityTest]
        public IEnumerator ActualTerminalComposerResolvesAllFourLabelsBeforeItBecomesVisible()
        {
            using var fixture = new TerminalFixture();
            var task = fixture.Show();
            yield return Await(task);
            string failure = task.Exception?.GetBaseException().Message;
            Assert.That(task.IsFaulted, Is.False, "The real DungeonCopy must include every terminal key: " + failure);
            task.GetAwaiter().GetResult();
            var terminal = fixture.Terminal();
            foreach (string key in new[] { "leave", "lobby", "repeat", "next" })
                Assert.That(terminal.Require<GameText>(key + "Label").text, Is.EqualTo(fixture.Copy.Resolve("dungeon." + key)));
            Assert.That(terminal.Require<GameText>("repeatCost").text, Is.EqualTo("9/970"), "The real terminal must show price and current authoritative balance together.");
            Assert.That(terminal.Require<GameText>("nextCost").text, Is.EqualTo("10/970"));
        }

        [UnityTest]
        public IEnumerator TerminalButtonsFollowTheBattleCornersAndUseDistinctCostControls()
        {
            using var fixture = new TerminalFixture();
            var task = fixture.Show();
            yield return Await(task);
            task.GetAwaiter().GetResult();
            var template = fixture.Terminal();
            var output = Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
            var issues = new List<string>();
            foreach (var size in new[] { new Vector2Int(2348, 1320), new Vector2Int(2560, 1080), new Vector2Int(1280, 960) })
            {
                using var render = new AnchorRenderScope(size);
                float scale = Mathf.Min(size.x / 1920f, size.y / 1080f); // BattleScene CanvasScaler, Expand.
                render.Canvas.scaleFactor = scale;
                var panel = Object.Instantiate(template, render.Root.transform, false);
                var leave = panel.Require<GameButton>("leave");
                var lobby = panel.Require<GameButton>("lobby");
                var next = panel.Require<GameButton>("next");
                var repeat = panel.Require<GameButton>("repeat");
                render.Layer();
                Canvas.ForceUpdateCanvases();
                void Capture(string state)
                {
                    if (!string.IsNullOrEmpty(output))
                        render.Capture(new AnchorRenderScope.Frame { state = state, crop = new Rect(0, 0, size.x, size.y) }, output, null);
                }
                Capture("Terminal");
                void Check(GameButton button, bool right, float margin, float bottom, float width, float height)
                {
                    var points = render.Corners((RectTransform)button.transform);
                    var rect = new Vector4((right ? size.x - points[2].x : points[0].x) / scale,
                        points[0].y / scale, (points[2].x - points[0].x) / scale, (points[2].y - points[0].y) / scale);
                    if (Vector4.Distance(rect, new Vector4(margin, bottom, width, height)) > 3)
                        issues.Add(size + " " + button.name + " unexpected inset/size " + rect);
                }
                // Cocos result_base logical rectangles include the transparent rim of the sliced plates.
                Check(leave, false, 34.5f, 30, 262.5f, 108);
                Check(lobby, false, 294, 30, 217.5f, 108);
                Check(repeat, true, 33, 30, 420, 108);
                Check(next, true, 34.5f, 141, 418.5f, 97.5f);
                var gold = ((Image)leave.targetGraphic).sprite;
                if (((Image)repeat.targetGraphic).sprite != gold || ((Image)lobby.targetGraphic).sprite != gold ||
                    ((Image)next.targetGraphic).sprite == gold) issues.Add("Expected three gold choices and a separate black next action.");
                if (leave.GetComponentsInChildren<Image>().Count(i => i != leave.targetGraphic && i.sprite) == 0)
                    issues.Add("The leave arrow is missing.");
                if (panel.Require<GameText>("lobbyLabel").text != "大厅" || panel.Require<GameText>("nextLabel").text != "下一个难度" ||
                    panel.Require<GameText>("repeatLabel").text != "重新进行") issues.Add("Terminal captions disagree with the recording.");
                var down = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                var origin = repeat.image.rectTransform.anchoredPosition;
                repeat.OnPointerDown(down);
                Canvas.ForceUpdateCanvases();
                Capture("TerminalPressed");
                if (repeat.image.overrideSprite == gold || repeat.image.rectTransform.anchoredPosition != origin ||
                    panel.Require<GameText>("repeatLabel").canvasRenderer.GetColor().r < .98f)
                    issues.Add("The pressed plate depresses beneath stationary, undimmed lettering.");
                repeat.OnPointerUp(down);
                if (repeat.image.overrideSprite != gold || repeat.image.rectTransform.anchoredPosition != origin)
                    issues.Add("Release should restore repeat.");
            }
            Assert.That(issues, Is.Empty);
        }

        [UnityTest]
        public IEnumerator FailedTerminalCompositionLeavesNoVisibleCostBarsOverTheUsableResult()
        {
            using var fixture = new TerminalFixture();
            var task = fixture.Show(new ThrowingCopy(fixture.Copy));
            yield return Await(task);
            Assert.That(task.IsFaulted, Is.True, "A controlled copy failure must exercise the actual partial-construction path.");
            Assert.That(task.Exception.GetBaseException(), Is.TypeOf<KeyNotFoundException>());
            Assert.That(fixture.ActiveTerminals(), Is.Zero, "A failed terminal may not leave active blank energy bars over MVP.");
            Assert.That(fixture.View.Root.activeInHierarchy, Is.True, "The existing result stays usable when its next panel fails.");
            Assert.That(fixture.View.Root.GetComponent<BindingMap>().Require<GameButton>("confirm").interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator RewardCannotAppearOrReceiveInputBeforeItsPortraitIsReady()
        {
            using var fixture = new TerminalFixture();
            fixture.View.Hide();
            var portrait = new TaskCompletionSource<bool>();
            var services = new DungeonUiServices { ShowMvp = (_, __, ___) => portrait.Task };
            var opening = new DungeonRewardBinder(fixture.View, fixture.Copy, services, () => Task.CompletedTask).OpenAsync(fixture.Owner,
                new DungeonRewardDto { battleId = "result-controls", outcome = "ally_win", mvp = new DungeonHeroDto { name = "MVP" } });
            yield return null;
            bool appearedEarly = fixture.View.Root.activeInHierarchy;
            Assert.That(opening.IsCompleted, Is.False);
            portrait.SetResult(true);
            yield return Await(opening); opening.GetAwaiter().GetResult();
            Assert.That(appearedEarly, Is.False, "Do not publish a partially loaded result under the CLEAR overlay.");
            Assert.That(fixture.View.Root.activeInHierarchy, Is.True);
            Assert.That(fixture.View.Root.GetComponent<BindingMap>().Require<GameButton>("confirm").interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator DefeatShowsTheRefundOverTheStageWithoutAnEmptyRewardPaneOrMvp()
        {
            using var fixture = new TerminalFixture();
            var services = new DungeonUiServices { ShowMvp = (_, __, ___) => throw new InvalidOperationException("No defeat MVP") };
            var opening = new DungeonRewardBinder(fixture.View, fixture.Copy, services, () => Task.CompletedTask).OpenAsync(fixture.Owner,
                new DungeonRewardDto { battleId = "result-controls", outcome = "enemy_win", energyRefund = 4,
                    mvp = new DungeonHeroDto { name = "MVP" } });
            yield return Await(opening); opening.GetAwaiter().GetResult();
            var map = fixture.View.Root.GetComponent<BindingMap>();
            Assert.That(map.Require<GameText>("title").text, Does.Contain("4"));
            Assert.That(map.Require<GameText>("title").gameObject.activeInHierarchy, Is.True);
            Assert.That(map.Require<RawImage>("mvpImage").gameObject.activeSelf, Is.False);
            Assert.That(map.Require<GameObject>("backdrop").GetComponent<Image>().sprite, Is.Null);
            Assert.That(map.Require<GameObject>("rewardPane").activeSelf, Is.False);
            Assert.That(map.Require<GameButton>("confirm").gameObject.activeInHierarchy, Is.True);
        }

        // 无参数。返回 IEnumerator，按难度 6 和 7 的实际两组掉落分别查看三档神器强化石图标和数量。
        [UnityTest]
        public IEnumerator ArtifactStoneRewardsMatchTheTwoLastCatalogTiers()
        {
            const string root = "Assets/Game/Modules/Dungeons/";
            var art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>(root+"Res/DungeonArt.asset");
            var labels = AssetDatabase.LoadAssetAtPath<TextAsset>(root+"Configs/Labels.json");
            var type = Assembly.Load("AstralOath.Client.FoundationDemo").GetType("AstralOath.Client.FoundationDemo.StartupNavigation",true);
            var copy = (ILocaleService)Activator.CreateInstance(type.GetNestedType("DungeonCopy",BindingFlags.NonPublic),
                Members,null,new object[]{new MissingCopy(),labels},null);
            var output = Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_CHARM_CAPTURE");
            foreach (var tier in new[] {6,7})
            {
                using var render = new AnchorRenderScope(new Vector2Int(2348,1320));
                using var owner = new BindingScope(default);
                var map = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ResultPath),render.Root.transform,false).GetComponent<BindingMap>();
                var services = new DungeonUiServices { RewardIcon=art.Material, RewardFrame=art.FrameForItem };
                var items = new[]
                {
                    new DungeonItemDto {id="lesserCharm",quantity=tier==6?2:1},
                    new DungeonItemDto {id=tier==6?"greaterCharm":"epicCharm",quantity=tier==6?2:1}
                };
                var receipt = new DungeonRewardDto
                {
                    battleId=tier==6?"artifact_stone_50":"artifact_stone_60", outcome="ally_win",rank=60,
                    accountExperience=tier==6?20000:25000,items=items
                };
                var opening = new DungeonRewardBinder(new DungeonReward(map),copy,services,()=>Task.CompletedTask).OpenAsync(owner,receipt);
                yield return Await(opening);
                opening.GetAwaiter().GetResult();
                render.Layer();
                Canvas.ForceUpdateCanvases();
                var content = map.Require<ScrollRect>("rewardScroll").content;
                var rows = content.Cast<Transform>().Where(node=>node.gameObject.activeSelf)
                    .Select(node=>node.GetComponent<BindingMap>().Require<BindingMap>("item")).ToArray();
                Assert.That(rows.Length,Is.EqualTo(2));
                for (int i=0;i<rows.Length;i++)
                {
                    var key = items[i].id;
                    var icon = rows[i].Require<Image>("icon");
                    var frame = rows[i].Require<Image>("frame");
                    Assert.That(icon.isActiveAndEnabled && frame.isActiveAndEnabled, Is.True,key);
                    Assert.That(icon.sprite,Is.EqualTo(art.Material(key)),key);
                    Assert.That(frame.sprite,Is.EqualTo(art.Frame("quality"+ItemFrames.Grade(key))),key);
                    Assert.That(rows[i].Require<GameText>("quantity").text,Is.EqualTo(tier==6?"2":"1"),key);
                }
                if (!string.IsNullOrEmpty(output))
                {
                    var pane = render.Corners((RectTransform)map.Require<GameObject>("rewardPane").transform);
                    var top = pane.Max(p=>p.y);
                    var bottom = render.Corners((RectTransform)rows[0].transform).Min(p=>p.y)-48;
                    var bounds = render.Crop(new[]{new[]{new Vector2(pane.Min(p=>p.x),bottom),new Vector2(pane.Max(p=>p.x),top)}},0);
                    render.Capture(new AnchorRenderScope.Frame{state="ArtifactStoneTier"+tier,crop=bounds},output,null);
                }
            }
        }

        // 无参数，返回 IEnumerator。逐帧检查结算混合掉落、三档企鹅内框、千分位和装备专属显示。
        [UnityTest]
        public IEnumerator ResultHidesOnlySingleEquipmentCounts()
        {
            using var fixture = new TerminalFixture();
            var items = new[]
            {
                new DungeonItemDto { id = "boots", instanceId = "boots", itemLevel = 30, quantity = 1 },
                new DungeonItemDto { id = "helmet", instanceId = "helmet", itemLevel = 30, quantity = 2 },
                new DungeonItemDto { id = "ring", itemLevel = 30, quantity = 1 },
                new DungeonItemDto { id = "armor", instanceId = "armor", quantity = 1 },
                new DungeonItemDto { id = "ma_m8011", quantity = 1 },
                new DungeonItemDto { id = "ma_m8021", quantity = 2 },
                new DungeonItemDto { id = "ma_m8031", quantity = 3 },
                new DungeonItemDto { id = "gold", quantity = 5000 }
            };
            var art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
            const string home = "Assets/Game/Modules/Home/";
            var cards = AssetDatabase.LoadAssetAtPath<HomeHeroArt>(home + "Configs/HomeHeroArt.asset").gearCards;
            var browser = AssetDatabase.LoadAssetAtPath<GameObject>(home + "Res/Prefab/HeroInventory.prefab")
                .GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            var gear = items.Take(4).ToDictionary(item => item.id, item => new EquipmentInventoryItem
                {slot=item.id, itemLevel=30, grade="epic", setId="speed"});
            foreach(var item in items.Take(4)) item.setIcon=cards.SetIcon("speed");
            var services = new DungeonUiServices
            {
                RewardIcon = key => gear.TryGetValue(key,out var piece) ? cards.Icon(piece) : art.Material(key),
                RewardFrame = key => gear.ContainsKey(key) ? browser.Require<Image>("grade_epic").sprite : art.FrameForItem(key)
            };
            var opening = new DungeonRewardBinder(fixture.View, fixture.Copy, services, () => Task.CompletedTask)
                .OpenAsync(fixture.Owner, new DungeonRewardDto { battleId = "result-quantity", outcome = "ally_win", items = items });
            yield return Await(opening); opening.GetAwaiter().GetResult();
            var content = fixture.View.Root.GetComponent<BindingMap>().Require<ScrollRect>("rewardScroll").content;
            var rows = content.Cast<Transform>().Where(child => child.gameObject.activeSelf)
                .Select(child => child.GetComponent<BindingMap>()).ToArray();
            yield return MailPresentationTests.Frame(fixture.View.Root.transform.root.gameObject,"Grid",2348,1320,"ASTRAL_DUNGEON_GEAR_CAPTURE");
            Assert.That(rows.Select(row => row.Require<GameText>("quantity").text), Is.EqualTo(new[] { "", "2", "", "", "1", "2", "3", "5,000" }));
            Assert.That(rows[0].Require<GameText>("level").text, Is.EqualTo("30"));
            var layout=content.GetComponent<GridLayoutGroup>();
            Assert.That(layout.cellSize.x,Is.GreaterThanOrEqualTo(120));
            Assert.That(layout.spacing.x,Is.LessThanOrEqualTo(6));
            foreach(var row in rows.Take(4))
            {
                var card=row.GetComponentInChildren<EquipmentCardLayout>(true);
                Assert.That(row.Require<Image>("icon").sprite, Is.Not.Null);
                var shade=(RectTransform)row.Require<GameObject>("unsellable").transform;
                Assert.That(((RectTransform)card.transform).rect.size, Is.EqualTo(layout.cellSize));
                Assert.That(shade.rect.size, Is.EqualTo(layout.cellSize));
                Assert.That(row.Require<Image>("icon").rectTransform.rect.width, Is.GreaterThan(110f));
            }
            for(int i=4;i<rows.Length;i++)
            {
                var tile=rows[i].Require<BindingMap>("item");
                var icon=tile.Require<Image>("icon");
                var frame=tile.Require<Image>("frame").rectTransform;
                Assert.That(icon.sprite,Is.SameAs(art.Material(items[i].id)));
                Assert.That(icon.isActiveAndEnabled,Is.True);
                Assert.That(icon.rectTransform.rect.width,Is.EqualTo(frame.rect.width*80f/96f).Within(.01f));
                Assert.That(icon.rectTransform.rect.height,Is.EqualTo(frame.rect.height*80f/96f).Within(.01f));
                Assert.That(rows[i].Require<GameText>("quantity"),Is.SameAs(tile.Require<GameText>("quantity")));
            }
            Assert.That(layout.padding.horizontal+4*layout.cellSize.x+3*layout.spacing.x,Is.LessThanOrEqualTo(content.rect.width));
            Assert.That(items[0].quantity, Is.EqualTo(1), "Rendering must not mutate the reward.");
        }

        [UnityTest]
        public IEnumerator ResultUsesTheSharedHoldButArrangementStillUsesOrdinarySelection()
        {
            using var fixture = new TerminalFixture();
            var map = fixture.View.Root.GetComponent<BindingMap>();
            int inspected = 0; BindingScope held = null;
            var item = new DungeonItemDto { id = "fixture-gear", instanceId = "owned-gear", quantity = 1 };
            var services = new DungeonUiServices
            {
                InspectItem = (_, __, scope) => { inspected++; held = scope; return Task.CompletedTask; },
                CanSellReward = _ => true, SellRewards = (_, __) => Task.FromResult(false)
            };
            var opening = new DungeonRewardBinder(fixture.View, fixture.Copy, services, () => Task.CompletedTask).OpenAsync(fixture.Owner,
                new DungeonRewardDto { battleId = "result-hold", outcome = "ally_win", rank = 8, items = new[] { item } });
            yield return Await(opening); opening.GetAwaiter().GetResult();
            var row = map.Require<ScrollRect>("rewardScroll").content.Cast<Transform>().Single(child => child.gameObject.activeSelf).GetComponent<BindingMap>();
            var events = EventSystem.current;
            GameObject input = null;
            if (!events) { input = new GameObject("ResultHoldEvents", typeof(EventSystem)); events = input.GetComponent<EventSystem>(); }
            try
            {
                var button = row.Require<GameButton>("button");
                PointerEventData Pointer() => new PointerEventData(events) { pointerId = -1, button = PointerEventData.InputButton.Left, position = new Vector2(200, 200) };
                var pointer = Pointer();
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                yield return new WaitForSecondsRealtime(.55f);
                Assert.That(inspected, Is.EqualTo(1));
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                Assert.That(held.Token.IsCancellationRequested, Is.True);
                Assert.That(inspected, Is.EqualTo(1));
                map.Require<GameButton>("arrange").onClick.Invoke();
                button.onClick.Invoke();
                Assert.That(row.Require<GameObject>("chosen").activeSelf, Is.True);
                pointer = Pointer();
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                yield return new WaitForSecondsRealtime(.55f);
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                Assert.That(inspected, Is.EqualTo(1), "Arrangement holds may not open an item tooltip or compete with selection.");
                Assert.That(row.Require<GameObject>("chosen").activeSelf, Is.True);
            }
            finally { if (input) Object.DestroyImmediate(input); }
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            (waveSteps as IDisposable)?.Dispose(); waveSteps = null;
            if (wave != null) { yield return wave.Cleanup(); wave = null; }
            if (captureChanged) Environment.SetEnvironmentVariable("ASTRAL_DUNGEON_WAVE_CAPTURE", priorCapture);
            captureChanged = false;
        }

        static IEnumerator Await(Task task)
        {
            double until = UnityEditor.EditorApplication.timeSinceStartup + 8;
            while (!task.IsCompleted && UnityEditor.EditorApplication.timeSinceStartup < until) yield return null;
            Assert.That(task.IsCompleted, Is.True, "Only the injected in-memory HTTP response is awaited.");
        }

        // 无参数，返回 IEnumerator。真实返回按钮等待未完成的页面请求时必须保持全黑，只能触发一次。
        [UnityTest]
        public IEnumerator LeaveCoversPendingReturnUntilUnloaded()
        {
            using var fixture = new TerminalFixture();
            yield return Await(fixture.Show());
            var covered = fixture.InstallFade();
            var ready = new TaskCompletionSource<bool>();
            int calls = 0;
            bool unloaded = false;
            Task Wait() { calls++; return ready.Task; }
            void Unloaded() => unloaded = true;
            BattleOnlineLaunch.Returning += Wait;
            BattleOnlineLaunch.Exited += Unloaded;
            try
            {
                var leave = fixture.Terminal().Require<GameButton>("leave");
                leave.onClick.Invoke(); leave.onClick.Invoke();
                float end = Time.realtimeSinceStartup + 5f;
                while (calls == 0 && Time.realtimeSinceStartup < end) yield return null;
                Assert.That(calls, Is.EqualTo(1));
                Assert.That(covered.gameObject.activeSelf && covered.blocksRaycasts, Is.True);
                Assert.That(covered.alpha, Is.EqualTo(1f).Within(.001f));
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(covered.alpha, Is.EqualTo(1f).Within(.001f));
                Assert.That(unloaded, Is.False);
                ready.SetResult(true);
                end = Time.realtimeSinceStartup + 5f;
                while (covered.gameObject.activeSelf && Time.realtimeSinceStartup < end) yield return null;
                Assert.That(unloaded, Is.True);
                Assert.That(covered.gameObject.activeSelf, Is.False);
            }
            finally
            {
                ready.TrySetResult(true);
                BattleOnlineLaunch.Returning -= Wait;
                BattleOnlineLaunch.Exited -= Unloaded;
            }
        }

        internal sealed class TerminalFixture : IDisposable
        {
            const string BattleId = "result-controls";
            readonly GameObject canvas = new GameObject("ResultOverlay", typeof(RectTransform), typeof(Canvas));
            readonly BindingScope owner = new BindingScope(default);
            readonly HttpClient http = new HttpClient(new Feed());
            readonly object navigation;
            readonly Type type;
            public readonly DungeonReward View;
            public readonly ILocaleService Copy;
            public BindingScope Owner => owner;
            public TerminalFixture()
            {
                Assert.That(BattleOnlineLaunch.DungeonOverlayRoot, Is.Null, "A previous test must release its scene-owned overlay.");
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ResultPath), canvas.transform, false);
                View = new DungeonReward(instance.GetComponent<BindingMap>()); View.Show();
                type = Assembly.Load("AstralOath.Client.FoundationDemo").GetType("AstralOath.Client.FoundationDemo.StartupNavigation", true);
                navigation = FormatterServices.GetUninitializedObject(type);
                void Set(string name, object value) => type.GetField(name, Members).SetValue(navigation, value);
                Set("exchangeHttp", http); Set("socialBearer", new Func<CancellationToken, Task<string>>(_ => Task.FromResult("fixture")));
                Set("endpoint", new Uri("http://fixture.invalid/")); Set("token", owner.Token);
                Set("dungeonStage", new DungeonStageDto { id = "gold_1", typeId = "gold", difficulty = 1 });
                var labels = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Dungeons/Configs/Labels.json");
                var copyType = type.GetNestedType("DungeonCopy", BindingFlags.NonPublic);
                Copy = (ILocaleService)Activator.CreateInstance(copyType, Members, null, new object[] { new MissingCopy(), labels }, null);
                typeof(BattleOnlineLaunch).GetMethod("BindDungeon", Static).Invoke(null,
                    new object[] { BattleId, (RectTransform)canvas.transform, (Action<bool>)(_ => { }) });
            }
            // 注入与正式入口相同的屏幕转场。无参数，返回 CanvasGroup 供异步断言。
            public CanvasGroup InstallFade()
            {
                var field=type.GetField("fade",Members);
                var transition=Activator.CreateInstance(field.FieldType,Members,null,new object[]{owner},null);
                field.SetValue(navigation,transition);
                return (CanvasGroup)field.FieldType.GetField("curtain",Members).GetValue(transition);
            }
            public Task Show(ILocaleService copy = null) => (Task)type.GetMethod("ShowDungeonActions", Members).Invoke(navigation, new object[] { View, owner, copy ?? Copy });
            public int ActiveTerminals() => canvas.transform.Cast<Transform>().Count(child => child.gameObject.activeSelf && child.gameObject != View.Root);
            public BindingMap Terminal() => canvas.transform.Cast<Transform>().Single(child => child.gameObject.activeSelf && child.gameObject != View.Root).GetComponent<BindingMap>();
            public void Dispose()
            {
                owner.Dispose();
                typeof(BattleOnlineLaunch).GetMethod("ClearDungeon", Static).Invoke(null, new object[] { BattleId });
                http.Dispose(); Object.DestroyImmediate(canvas);
            }
        }
        sealed class Feed : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/api/dungeons")); token.ThrowIfCancellationRequested();
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"rank\":10,\"energy\":970,\"stages\":[{\"id\":\"gold_1\",\"typeId\":\"gold\",\"difficulty\":1,\"energyCost\":9,\"unlockRank\":1,\"unlocked\":true,\"battleAvailable\":true},{\"id\":\"gold_2\",\"typeId\":\"gold\",\"difficulty\":2,\"energyCost\":10,\"unlockRank\":1,\"unlocked\":true,\"battleAvailable\":true}]}") });
            }
        }
        sealed class MissingCopy : ILocaleService
        {
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => throw new KeyNotFoundException("Missing result copy: " + key);
        }
        sealed class ThrowingCopy : ILocaleService
        {
            readonly ILocaleService source;
            internal ThrowingCopy(ILocaleService source) { this.source = source; }
            public string TextLocale => source.TextLocale; public string VoiceLocale => source.VoiceLocale;
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => key == "dungeon.repeat" ? throw new KeyNotFoundException("Controlled terminal copy failure") : source.Resolve(key);
        }
    }
}
#endif
