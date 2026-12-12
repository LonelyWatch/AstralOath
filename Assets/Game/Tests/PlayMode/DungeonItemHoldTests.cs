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
        const string CardPath = "Assets/Game/Common/Res/Prefab/EquipmentItemCard.prefab";

        [Test]
        public void ReadyAndBossRewardsReuseTheSameSquareCard()
        {
            var ready = AssetDatabase.LoadAssetAtPath<GameObject>(ReadyPath).GetComponent<BindingMap>();
            foreach (var map in new[] { ready, ready.Require<BindingMap>("bossPanel") })
            {
                var template = map.Require<BindingMap>("rewardTemplate");
                var rect = (RectTransform)template.transform;
                Assert.That(rect.sizeDelta, Is.EqualTo(new Vector2(100, 100)), "Preparation rewards are square, not the inventory's 100x129 profile.");
                var card = template.GetComponentInChildren<EquipmentCardLayout>(true);
                Assert.That(card, Is.Not.Null);
                Assert.That(card.SquareArtwork, Is.True);
                Assert.That(card.ItemProfile, Is.False);
                Assert.That(UnityEditor.PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(card.gameObject), Is.EqualTo(CardPath));
                Assert.That(template.transform.parent.GetComponent<GridLayoutGroup>().cellSize, Is.EqualTo(new Vector2(100, 100)));
            }
        }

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
            public int Inspections;
            public BindingScope InspectionScope;
            public Func<BindingScope, Task> Inspect = _ => Task.CompletedTask;

            public async Task Open()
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
                var stage = new DungeonStageDto { id = "gold_1", typeId = "gold", displayName = "Fixture", energyCost = 4, unlocked = true, battleAvailable = true, unlockRank = 1,
                    fixedRewards = new[] { new DungeonItemDto { id = "gold", quantity = 5000 } } };
                var squads = new DungeonSquadsDto { selectedSquad = 1, squads = new[] { new DungeonSquadDto { number = 1, name = "One", heroInstanceIds = new[] { "a", "", "", "" } } } };
                var services = new DungeonUiServices
                {
                    ReadPage = _ => Task.FromResult(new DungeonPageDto { rank = 10, energy = 100, stages = new[] { stage } }),
                    ReadHeroes = _ => Task.FromResult(new[] { new DungeonHeroDto { instanceId = "a", templateId = "c1001", name = "Hero", level = 1, stars = 3 } }),
                    ReadSquads = _ => Task.FromResult(squads), ReadEnemies = (_, __) => Task.FromResult(new[] { new DungeonEnemyDto { id = "boss", name = "Boss", level = 1, isBoss = true } }),
                    SelectSquad = (_, __) => Task.FromResult(squads), SaveSquad = (_, __) => Task.FromResult(squads),
                    CreateFormationRendering = (_, __, ___) => Task.FromResult(new FormationRendering { ShowTeam = _ => { } }), Start = (_, __, ___) => Task.CompletedTask,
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
