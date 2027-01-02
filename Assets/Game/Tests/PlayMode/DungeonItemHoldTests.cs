#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonItemHoldTests
    {
        const string ReadyPath = "Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab";
        const string CardPath = "Assets/Game/Common/Res/Prefab/RewardItem.prefab";

        static readonly string[] Popups = { "Home/Res/Prefab/HeroInformation.prefab", "BattleScene/Res/Prefab/BattleResult.prefab" };

        [UnityTest]
        public IEnumerator DungeonCheckCanReachOnlyAnExposedDismissArea([ValueSource(nameof(Popups))] string relative)
        {
            var root = new GameObject("ModalHit", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            try
            {
                root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.scaleFactor = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
                root.GetComponent<Canvas>().scaleFactor = scaler.scaleFactor;
                if (!EventSystem.current)
                    new GameObject("ModalInput", typeof(EventSystem)).transform.SetParent(root.transform, false);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/" + relative);
                var instance = UnityEngine.Object.Instantiate(prefab, root.transform, false);
                instance.SetActive(true);
                var map = instance.GetComponent<BindingMap>();
                if (relative == Popups[1])
                {
                    var statistics = map.Require<GameObject>("statistics");
                    statistics.SetActive(true);
                    var overlay = statistics.GetComponent<Canvas>();
                    overlay.overrideSorting = true;
                    overlay.sortingOrder = 2;
                }
                var dismiss = map.Require<GameButton>("close");
                yield return null;
                Assert.That(dismiss.isActiveAndEnabled && dismiss.IsInteractable(), Is.True);
                var nav = typeof(AstralOath.Client.FoundationDemo.FoundationEntry).Assembly
                    .GetType("AstralOath.Client.FoundationDemo.StartupNavigation+DungeonCheckRun", true);
                var hit = nav.GetMethod("Hit", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                bool Reachable() => (bool)hit.Invoke(null, new object[] { dismiss });
                Canvas.ForceUpdateCanvases();
                var hits = new System.Collections.Generic.List<RaycastResult>();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current)
                    { position = new Vector2(Screen.width, Screen.height) * .5f }, hits);
                Assert.That(hits.Count, Is.Positive);
                Assert.That(hits[0].gameObject.transform.IsChildOf(dismiss.transform), Is.False,
                    "The popup body must intercept the center click.");
                Assert.That(Reachable(), Is.True, "The actual popup leaves the outer dismissal area exposed.");
                var cover = new GameObject("Cover", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
                cover.SetParent(root.transform, false);
                var upper = cover.gameObject.AddComponent<Canvas>();
                upper.overrideSorting = true;
                upper.sortingOrder = 10;
                cover.gameObject.AddComponent<GraphicRaycaster>();
                cover.anchorMin = Vector2.zero; cover.anchorMax = Vector2.one;
                cover.offsetMin = cover.offsetMax = Vector2.zero;
                yield return null;
                Assert.That(Reachable(), Is.False, "A fully covered dismiss control must never receive input.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        // 无参数，返回 void。验证备战与首领攻略共用物品预制且框的实际中心和方格一致。
        [Test]
        public void ReadyAndBossRewardsReuseTheSameSquareCard()
        {
            var ready = AssetDatabase.LoadAssetAtPath<GameObject>(ReadyPath).GetComponent<BindingMap>();
            foreach (var map in new[] { ready, ready.Require<BindingMap>("bossPanel") })
            {
                var template = map.Require<BindingMap>("rewardTemplate");
                var rect = (RectTransform)template.transform;
                Assert.That(rect.sizeDelta, Is.EqualTo(new Vector2(100, 100)), "Preparation rewards are square, not the inventory's 100x129 profile.");
                var card = template.Require<BindingMap>("item");
                var frame = card.Require<Image>("frame").rectTransform;
                Assert.That(frame.rect.width * frame.localScale.x * card.transform.localScale.x, Is.EqualTo(100f).Within(.01f));
                Assert.That(rect.InverseTransformPoint(frame.position).magnitude, Is.LessThan(.01f));
                Assert.That(UnityEditor.PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(card.gameObject), Is.EqualTo(CardPath));
                Assert.That(template.transform.parent.GetComponent<GridLayoutGroup>().cellSize, Is.EqualTo(new Vector2(100, 100)));
            }
        }

        [UnityTest]
        public IEnumerator EnemyOpensOnTapAndNeverDimsWhileInspectionIsLoading()
        {
            using var fixture=new Fixture();
            yield return Await(fixture.Open());
            var button=fixture.EnemyButton();
            var pointer=fixture.Pointer();
            Assert.That(button.IsInteractable(),Is.True);
            var color=button.targetGraphic.canvasRenderer.GetColor();
            ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerDownHandler);
            yield return new WaitForSecondsRealtime(.14f);
            Assert.That(button.targetGraphic.canvasRenderer.GetColor(),Is.EqualTo(color));
            ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler);
            yield return null;
            Assert.That(fixture.EnemyInspections,Is.EqualTo(1));
            Assert.That(button.KeepBrightnessOnPress && button.KeepBrightnessWhenDisabled,Is.True);
            Assert.That(button.targetGraphic.canvasRenderer.GetColor(),Is.EqualTo(color));
            fixture.Done.TrySetResult(true);
            yield return null;
        }

        // tier（int）为装备本的难度。返回 IEnumerator，在备战和首领攻略中核实掉率、数量及真实图标。
        [UnityTest]
        public IEnumerator ReforgeChanceUsesTheCatalogOnBothRewardSurfaces([Values(6, 7)] int tier)
        {
            using var fixture = new Fixture();
            var art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
            var json = Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                id = tier == 6 ? "equipment_50" : "equipment_60", typeId = "equipment", difficulty = tier, displayName = "难度" + tier,
                fixedRewards = Array.Empty<object>(), unlocked = true, battleAvailable = true, energyCost = 8,
                chanceRewards = new[] { new { id = "reforge_crystal", quantity = tier == 6 ? 3 : 4, probabilityBp = tier == 6 ? 2000 : 3000 } }
            });
            var stage = Newtonsoft.Json.JsonConvert.DeserializeObject<DungeonStageDto>(json);
            yield return Await(fixture.Open(stage));
            foreach (bool guide in new[] { false, true })
            {
                var tile = fixture.Reward(guide).Require<BindingMap>("item");
                yield return new WaitForSecondsRealtime(.3f);
                Assert.That(tile.Require<Image>("icon").sprite, Is.Not.Null.And.SameAs(art.Material("reforge_crystal")));
                Assert.That(tile.Require<Image>("frame").sprite, Is.SameAs(art.Frame("quality5")));
                Assert.That(tile.Require<GameText>("quantity").text, Is.EqualTo(tier == 6 ? "3" : "4"));
                var rate = tile.Require<GameText>("caption");
                Assert.That(rate.gameObject.activeInHierarchy && !rate.raycastTarget, Is.True);
                Assert.That(rate.text, Is.EqualTo(tier == 6 ? "20%" : "30%"));
                UiProof.Save(tile.GetComponentInParent<Canvas>().rootCanvas, Environment.GetEnvironmentVariable("ASTRAL_REFORGE_CHANCE_DIR"),
                    (guide ? "Guide" : "Ready") + tier, 1920, 1080);
            }
        }

        // 无参数。返回 IEnumerator，确认短按物品不触发长按提示后结束。
        [UnityTest]
        public IEnumerator AShortTapDoesNotRequestTheHoldTooltip()
        {
            using var fixture = new Fixture();
            yield return Await(fixture.Open());
            foreach (bool guide in new[] { false, true })
            {
                var row = fixture.Reward(guide);
                var pointer = fixture.Pointer();
                ExecuteEvents.Execute(row.Require<GameButton>("button").gameObject, pointer, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(row.Require<GameButton>("button").gameObject, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(row.Require<GameButton>("button").gameObject, pointer, ExecuteEvents.pointerClickHandler);
                Assert.That(fixture.Inspections, Is.Zero, "A reward tap must not open the long-press tooltip.");
                var tile = row.Require<BindingMap>("item");
                Assert.That(tile.Require<GameText>("quantity").text, Is.EqualTo("10,000"));
                Assert.That(tile.Require<GameText>("caption").gameObject.activeInHierarchy, Is.False);
                Assert.That(tile.Require<Image>("frame").sprite, Is.Not.Null);
            }
        }

        [UnityTest]
        public IEnumerator BothRewardEntrypointsCancelTheirOwnTooltipOnRelease()
        {
            using var fixture = new Fixture();
            yield return Await(fixture.Open());
            foreach (bool guide in new[] { false, true })
            {
                var row = fixture.Reward(guide);
                var button = row.Require<GameButton>("button");
                var pointer = fixture.Pointer();
                int before = fixture.Inspections;
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                yield return new WaitForSecondsRealtime(.55f);
                Assert.That(fixture.Inspections, Is.EqualTo(before + 1));
                Assert.That(fixture.InspectionScope, Is.Not.SameAs(fixture.Scope));
                Assert.That(fixture.InspectionScope.Token.IsCancellationRequested, Is.False);
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                Assert.That(fixture.InspectionScope.Token.IsCancellationRequested, Is.True);
                Assert.That(fixture.Scope.Token.IsCancellationRequested, Is.False, "Releasing one reward must keep the preparation page alive.");
                Assert.That(fixture.Inspections, Is.EqualTo(before + 1), "A held pointer release must not dispatch a second click.");
            }
        }

        [UnityTest]
        public IEnumerator ReleaseCancelsAnInspectionWhichHasNotFinishedLoading()
        {
            using var fixture = new Fixture();
            var pending = new TaskCompletionSource<bool>();
            int visible = 0;
            fixture.Inspect = async owner => { await pending.Task; owner.Token.ThrowIfCancellationRequested(); visible++; };
            yield return Await(fixture.Open());
            var row = fixture.Reward(false);
            var pointer = fixture.Pointer();
            ExecuteEvents.Execute(row.Require<GameButton>("button").gameObject, pointer, ExecuteEvents.pointerDownHandler);
            yield return new WaitForSecondsRealtime(.55f);
            Assert.That(fixture.Inspections, Is.EqualTo(1));
            ExecuteEvents.Execute(row.Require<GameButton>("button").gameObject, pointer, ExecuteEvents.pointerUpHandler);
            Assert.That(fixture.InspectionScope.Token.IsCancellationRequested, Is.True);
            pending.SetResult(true);
            yield return null;
            Assert.That(visible, Is.Zero, "A tooltip which finishes after release must not appear.");
        }

        static IEnumerator Await(Task work)
        {
            double until = UnityEditor.EditorApplication.timeSinceStartup + 8;
            while (!work.IsCompleted && UnityEditor.EditorApplication.timeSinceStartup < until) yield return null;
            Assert.That(work.IsCompleted, Is.True);
            work.GetAwaiter().GetResult();
        }

        sealed class Fixture : IDisposable
        {
            readonly GameObject root = new GameObject("DungeonItemHold", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            public readonly BindingScope Scope = new BindingScope(default);
            BindingMap page;
            EventSystem events;
            public int Inspections,EnemyInspections;
            public readonly TaskCompletionSource<bool> Done=new TaskCompletionSource<bool>();
            public GameButton EnemyButton()
            {
                var template=page.Require<BindingMap>("enemyTemplate");
                return template.transform.parent.Cast<Transform>().Single(t=>t.name=="Enemy0").GetComponent<BindingMap>().Require<GameButton>("button");
            }
            public BindingScope InspectionScope;
            public Func<BindingScope, Task> Inspect = _ => Task.CompletedTask;

            // custom（DungeonStageDto）可替换默认金币关卡。返回 Task，完成时副本入口和测试物品已就绪。
            public async Task Open(DungeonStageDto custom = null)
            {
                root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
                events = EventSystem.current;
                if (!events)
                {
                    var input = new GameObject("DungeonItemEvents", typeof(EventSystem));
                    input.transform.SetParent(root.transform, false); events = input.GetComponent<EventSystem>();
                }
                var instance = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ReadyPath), root.transform, false);
                page = instance.GetComponent<BindingMap>();
                var art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
                var stage = custom ?? new DungeonStageDto { id = "gold_1", typeId = "gold", displayName = "Fixture", energyCost = 4, unlocked = true, battleAvailable = true, unlockRank = 1,
                    fixedRewards = new[] { new DungeonItemDto { id = "gold", quantity = 10000 } } };
                var squads = new DungeonSquadsDto { selectedSquad = 1, squads = new[] { new DungeonSquadDto { number = 1, name = "One", heroInstanceIds = new[] { "a", "", "", "" } } } };
                var services = new DungeonUiServices
                {
                    RewardIcon = art.Material, RewardFrame = art.FrameForItem,
                    ReadPage = _ => Task.FromResult(new DungeonPageDto { rank = 70, energy = 100, stages = new[] { stage } }),
                    ReadHeroes = _ => Task.FromResult(new[] { new DungeonHeroDto { instanceId = "a", templateId = "c1001", name = "Hero", level = 1, stars = 3 } }),
                    ReadSquads = _ => Task.FromResult(squads), ReadEnemies = (_, __) => Task.FromResult(new[] { new DungeonEnemyDto { id = "boss", name = "Boss", level = 1, isBoss = true } }),
                    SelectSquad = (_, __) => Task.FromResult(squads), SaveSquad = (_, __) => Task.FromResult(squads),
                    CreateFormationRendering = (_, __, ___) => Task.FromResult(new FormationRendering { ShowTeam = _ => { } }), Start = (_, __, ___) => Task.CompletedTask,
                    InspectEnemy = (_, __) => {EnemyInspections++;return Done.Task;},
                    InspectItem = (_, __, owner) => { Inspections++; InspectionScope = owner; return Inspect(owner); }
                };
                await new DungeonReadyBinder(new DungeonReady(page), new Copy(), services, () => Task.CompletedTask).OpenAsync(Scope, stage);
                Canvas.ForceUpdateCanvases();
            }

            public BindingMap Reward(bool guide)
            {
                if (guide) page.Require<GameButton>("bossGuide").onClick.Invoke();
                var map = guide ? page.Require<BindingMap>("bossPanel") : page;
                var template = map.Require<BindingMap>("rewardTemplate");
                return template.transform.parent.Cast<Transform>().Single(t => t.gameObject.activeSelf && t != template.transform).GetComponent<BindingMap>();
            }
            public PointerEventData Pointer() => new PointerEventData(events) { pointerId = -1, button = PointerEventData.InputButton.Left, position = new Vector2(200, 200) };
            public void Dispose() { Scope.Dispose(); UnityEngine.Object.DestroyImmediate(root); }
        }
        sealed class Copy : ILocaleService
        {
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => key == "tower.default_squad" ? "Team{0}" : key;
        }
    }
}
#endif
