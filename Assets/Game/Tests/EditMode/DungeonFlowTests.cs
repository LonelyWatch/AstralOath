using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonFlowTests
    {
        GameObject root;
        BindingScope scope;
        string[] displayedSlots;
        static readonly DungeonHeroDto[] Heroes =
        {
            new DungeonHeroDto { instanceId = "a", templateId = "c1001", name = "A", level = 10, stars = 3 },
            new DungeonHeroDto { instanceId = "c", templateId = "c1005", name = "C", level = 15, stars = 4 },
            new DungeonHeroDto { instanceId = "b", templateId = "c1001", name = "A2", level = 20, stars = 3 }
        };
        static DungeonStageDto Stage => new DungeonStageDto { id = "gold_1", typeId = "gold", difficulty = 1,
            displayName = "Gold1", battleAvailable = true, unlocked = true, unlockRank = 1, energyCost = 4 };
        static DungeonSquadsDto Squads(params string[] ids) => new DungeonSquadsDto { selectedSquad = 1,
            squads = new[] { new DungeonSquadDto { number = 1, name = "Squad1", heroInstanceIds = ids } } };
        DungeonUiServices Services() => new DungeonUiServices
        {
            ReadPage = _ => Task.FromResult(new DungeonPageDto { revision = 1, rank = 10, energy=100, stages = new[] { Stage } }),
            ReadHeroes = _ => Task.FromResult(Heroes), ReadSquads = _ => Task.FromResult(Squads("a", "", "", "")),
            ReadEnemies = (_, __) => Task.FromResult(Array.Empty<DungeonEnemyDto>()),
            SelectSquad = (_, __) => Task.FromResult(Squads("a", "", "", "")),
            SaveSquad = (row, _) => Task.FromResult(Squads(row.heroInstanceIds)), AddSquad=_=>Task.FromResult(new DungeonSquadsDto{selectedSquad=2,squads=new[]{new DungeonSquadDto{number=1,name="Squad1",heroInstanceIds=new[]{"a","","",""}},new DungeonSquadDto{number=2,name="Squad2",heroInstanceIds=new string[4]}}}), Start = (_, __, ___) => Task.CompletedTask,
            CreateFormationRendering=(_,__,___)=>Task.FromResult(new FormationRendering{ShowTeam=ids=>displayedSlots=(string[])ids.Clone()})
        };
        BindingMap Page(string name)
        {
            root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(DungeonPrefabTestsPath + name + ".prefab"));
            ((RectTransform)root.transform).sizeDelta = new Vector2(1920, 1080);
            scope = new BindingScope(CancellationToken.None); return root.GetComponent<BindingMap>();
        }
        const string DungeonPrefabTestsPath = "Assets/Game/Modules/Dungeons/Res/Prefab/";
        [TearDown] public void Close() { scope?.Dispose(); scope = null; if (root) Object.DestroyImmediate(root); }
        BindingMap Named(string name) => root.GetComponentsInChildren<BindingMap>(true).Single(map => map.name == name);

        [UnityTest] public IEnumerator ReadyExposesTheActualArenaRenameAndAddControls()=>Run(TeamControls());
        async Task TeamControls()
        {
            var map=Page("DungeonReady");await new DungeonReadyBinder(new DungeonReady(map),new Locale(),Services(),()=>Task.CompletedTask).OpenAsync(scope,Stage);var shared=map.Require<BindingMap>("formation");
            Assert.That(shared.Require<GameButton>("rename").gameObject.activeSelf,Is.True,"The actual shared rename pen must be exposed, not replaced with static team text.");
            Assert.That(shared.Require<GameButton>("addSquad").gameObject.activeSelf,Is.True,"The same persistent Add flow must be exposed in PvE.");
        }
        [UnityTest] public IEnumerator MenuUses350msHintAndClosingRejectsTheLateRead() => Run(MenuHint());
        async Task MenuHint()
        {
            var map = Page("DungeonMenu"); var services = Services(); var pending = new TaskCompletionSource<DungeonPageDto>();
            services.ReadPage = _ => pending.Task;
            var opening = new DungeonMenuBinder(new DungeonMenu(map), new Locale(), services, (_, __) => Task.CompletedTask, () => Task.CompletedTask).OpenAsync(scope);
            Assert.That(map.Require<GameText>("status").text, Is.Empty);
            await Task.Delay(100); Assert.That(map.Require<GameText>("status").text, Is.Empty);
            await Task.Delay(290); Assert.That(map.Require<GameText>("status").text, Is.EqualTo("dungeon.loading"));
            scope.Dispose(); pending.SetResult(new DungeonPageDto());
            try { await opening; Assert.Fail("A closed page must reject the response."); } catch (OperationCanceledException) { }
            Assert.That(root.activeSelf, Is.False);
        }
        [UnityTest] public IEnumerator CategoryBothWaysSwapOnlyUnderTheCurtain() => Run(CategoryBothWays());
        async Task CategoryBothWays()
        {
            var map = Page("DungeonMenu");
            var binder = new DungeonMenuBinder(new DungeonMenu(map), new Locale(), Services(), (_, __) => Task.CompletedTask, () => Task.CompletedTask);
            var pending = new TaskCompletionSource<bool>();
            int curtains = 0;
            binder.CategoryTransition = async (swap, token) =>
            {
                curtains++;
                await pending.Task;
                token.ThrowIfCancellationRequested();
                await swap();
            };
            await binder.OpenAsync(scope);
            Assert.That(curtains, Is.Zero);
            var stages = map.Require<GameObject>("stagePanel").GetComponent<CanvasGroup>();
            Named("Category2").Require<GameButton>("button").onClick.Invoke();
            Assert.That(stages.alpha, Is.Zero, "Keep showing the category page while the curtain darkens.");
            Assert.That(curtains, Is.EqualTo(1));
            pending.SetResult(true);
            Assert.That(stages.alpha, Is.EqualTo(1));
            pending = new TaskCompletionSource<bool>();
            map.Require<GameButton>("back").onClick.Invoke();
            Assert.That(stages.alpha, Is.EqualTo(1));
            Assert.That(curtains, Is.EqualTo(2));
            pending.SetResult(true);
            Assert.That(stages.alpha, Is.Zero);
        }

        [UnityTest] public IEnumerator CategoryBackThenReopenKeepsTheSameButtonWorking() => Run(MenuBack());
        async Task MenuBack()
        {
            var map = Page("DungeonMenu");
            await new DungeonMenuBinder(new DungeonMenu(map), new Locale(), Services(), (_, __) => Task.CompletedTask, () => Task.CompletedTask).OpenAsync(scope);
            Named("Category2").Require<GameButton>("button").onClick.Invoke();
            Assert.That(map.Require<GameObject>("stagePanel").GetComponent<CanvasGroup>().alpha, Is.EqualTo(1));
            map.Require<GameButton>("back").onClick.Invoke();
            Assert.That(map.Require<GameObject>("categoryPanel").GetComponent<CanvasGroup>().alpha, Is.EqualTo(1));
            Named("Category2").Require<GameButton>("button").onClick.Invoke();
            Assert.That(map.Require<GameObject>("stagePanel").GetComponent<CanvasGroup>().alpha, Is.EqualTo(1));
        }
        [UnityTest] public IEnumerator ClearedDifficultyUsesOriginalCheckIndependentlyOfSweepAndSelection() => Run(ClearedDifficulty());
        /// <summary>无参数，返回 Task。验证乱序返回的入门关在难度 1 前可点击，通关和选中标记独立。</summary>
        async Task ClearedDifficulty()
        {
            var map = Page("DungeonMenu"); var services = Services();
            var cleared = Stage;
            JsonUtility.FromJsonOverwrite("{\"cleared\":true,\"sweepStreak\":0,\"sweepUnlocked\":false}", cleared);
            var other = Stage; other.id = "gold_2"; other.difficulty = 2;
            var locked = Stage; locked.id = "gold_3"; locked.difficulty = 3; locked.unlockRank = 20; locked.unlocked = false;
            JsonUtility.FromJsonOverwrite("{\"cleared\":true}", locked);
            var starter = Stage;
            starter.id = "gold_starter"; starter.difficulty = 0; starter.displayName = "入门";
            services.ReadPage = _ => Task.FromResult(new DungeonPageDto { rank = 10, stages = new[] { cleared, other, locked, starter } });
            DungeonStageDto entered = null;
            await new DungeonMenuBinder(new DungeonMenu(map), new Locale(), services,
                (stage, _) => { entered = stage; return Task.CompletedTask; }, () => Task.CompletedTask).OpenAsync(scope, other);
            var first = Named("Difficulty1"); var second = Named("Difficulty2"); var third = Named("Difficulty3");
            var entry = Named("Difficulty0");
            Assert.Less(entry.transform.GetSiblingIndex(), first.transform.GetSiblingIndex());
            Assert.AreEqual("入门", entry.Require<GameText>("title").text);
            Assert.False(entry.Require<GameObject>("selected").activeSelf);
            Assert.False(entry.Require<Image>("completed").gameObject.activeSelf);
            Assert.True(entry.Require<GameButton>("button").interactable);
            entry.Require<GameButton>("button").onClick.Invoke();
            Assert.That(entered, Is.SameAs(starter));
            var check = first.Require<Image>("completed");
            Assert.That(check.gameObject.activeSelf, Is.True);
            Assert.That(check.sprite, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/HeroRoster/CmIconCheckB.png")));
            Assert.That(check.raycastTarget, Is.False);
            Assert.That(first.Require<GameObject>("locked").activeSelf, Is.False);
            Assert.That(first.Require<GameObject>("selected").activeSelf, Is.False);
            var gate = first.Require<GameText>("gate");
            Assert.That(gate.text, Is.EqualTo("dungeon.completed"));
            Assert.That(gate.color, Is.EqualTo(check.color));
            Assert.That(check.rectTransform.anchoredPosition.y,Is.EqualTo(-19.5f).Within(1));
            Assert.That(gate.fontSharedMaterial.GetFloat("_OutlineWidth"),Is.GreaterThan(.05f));
            Assert.That(first.Require<GameText>("title").rectTransform.anchoredPosition.y,Is.EqualTo(20).Within(1));
            Assert.That(gate.rectTransform.localPosition.x + gate.rectTransform.rect.xMin,
                Is.GreaterThan(check.rectTransform.localPosition.x + check.rectTransform.rect.xMax));
            Assert.That(second.Require<Image>("completed").gameObject.activeSelf, Is.False);
            Assert.That(second.Require<GameText>("gate").text, Is.EqualTo("dungeon.available"));
            Assert.That(second.Require<GameObject>("selected").activeSelf, Is.True);
            Assert.That(third.Require<Image>("completed").gameObject.activeSelf, Is.False);
            Assert.That(third.Require<GameObject>("locked").activeSelf, Is.True);
            Assert.That(third.Require<GameText>("gate").text, Is.EqualTo("dungeon.rankGate"));
            Assert.That(third.Require<GameButton>("button").interactable, Is.False);
            Assert.That(first.Require<GameButton>("button").interactable, Is.True);
            first.Require<GameButton>("button").onClick.Invoke();
            Assert.That(entered, Is.SameAs(cleared));
        }

        [UnityTest] public IEnumerator LockedDifficultyKeepsLegibleTypeAndSpaceForTheLock() => Run(LockedLabel());
        async Task LockedLabel()
        {
            var map = Page("DungeonMenu"); var services = Services();
            var closed = Stage; closed.id = "gold_2"; closed.difficulty = 2; closed.unlocked = false; closed.unlockRank = 10;
            services.ReadPage = _ => Task.FromResult(new DungeonPageDto { revision = 1, rank = 1, energy = 10, stages = new[] { Stage, closed } });
            await new DungeonMenuBinder(new DungeonMenu(map), new Locale(), services, (_, __) => Task.CompletedTask, () => Task.CompletedTask).OpenAsync(scope, Stage);
            var row = Named("Difficulty2");
            var icon = (RectTransform)row.Require<GameObject>("locked").transform;
            var label = row.Require<GameText>("gate").rectTransform;
            Assert.That(row.Require<GameButton>("button").interactable, Is.False);
            Assert.That(icon.gameObject.activeSelf, Is.True);
            Assert.That(label.localPosition.x + label.rect.xMin, Is.GreaterThan(icon.localPosition.x + icon.rect.xMax + 3));
            foreach (var key in new[] { "title", "gate", "cost" })
                Assert.That(row.Require<GameText>(key).color, Is.EqualTo(Named("Difficulty1").Require<GameText>(key).color), key);
        }

        [UnityTest] public IEnumerator ReturningFromReadyRestoresThePreviousTypeAndRefreshesItsGate() => Run(ReturnToStage());
        async Task ReturnToStage()
        {
            var map = Page("DungeonMenu"); var services = Services(); int reads = 0;
            services.ReadPage = _ => { reads++; return Task.FromResult(new DungeonPageDto { revision = 1, rank = 10, energy=100, stages = new[] { Stage } }); };
            await new DungeonMenuBinder(new DungeonMenu(map), new Locale(), services, (_, __) => Task.CompletedTask, () => Task.CompletedTask).OpenAsync(scope, Stage);
            Assert.That(reads, Is.EqualTo(1));
            Assert.That(map.Require<GameObject>("stagePanel").GetComponent<CanvasGroup>().alpha, Is.EqualTo(1));
            Assert.That(map.Require<GameText>("title").text, Is.EqualTo("dungeon.title"));
            Assert.That(map.Require<GameText>("categoryName").text,Is.EqualTo("dungeon.category.gold"));
            Assert.That(Named("Difficulty1").Require<GameButton>("button").interactable, Is.True);
            Assert.That(Named("Difficulty1").Require<GameObject>("selected").activeSelf, Is.True);
        }
        [UnityTest] public IEnumerator InFlightSaveImmediatelyBlocksStartAndUsesTheAcceptedFourSlots() => Run(SaveGate());
        async Task SaveGate()
        {
            var map=Page("DungeonReady");var services=Services();var pending=new TaskCompletionSource<DungeonSquadsDto>();
            int starts=0;string[] sent=null;
            services.SaveSquad=(row,_)=>{sent=row.heroInstanceIds;return pending.Task;};
            services.Start=(_,ids,__)=>{starts++;Assert.That(ids,Is.EqualTo(new[]{"a","c","",""}));return Task.CompletedTask;};
            await new DungeonReadyBinder(new DungeonReady(map),new Locale(),services,()=>Task.CompletedTask).OpenAsync(scope,Stage);
            var shared=map.Require<BindingMap>("formation");map.Require<GameButton>("rosterToggle").onClick.Invoke();
            Focus(shared,"C");shared.Require<GameButton>("position1").onClick.Invoke();
            Assert.That(sent,Is.EqualTo(new[]{"a","c","",""}));Assert.That(shared.Require<GameButton>("confirm").interactable,Is.False);
            shared.Require<GameButton>("confirm").onClick.Invoke();Assert.That(starts,Is.Zero);
            pending.SetResult(Squads(sent));await Task.Delay(30);
            Assert.That(starts,Is.Zero,"A disabled click must not queue a later launch.");
            Assert.That(shared.Require<GameButton>("confirm").interactable,Is.True);
            shared.Require<GameButton>("confirm").onClick.Invoke();await Task.Delay(10);Assert.That(starts,Is.EqualTo(1));
        }
        [UnityTest] public IEnumerator FullEquipmentBagKeepsThePartyReadyForAnotherStart() => Run(FullEquipmentBag(false));
        [UnityTest] public IEnumerator FullBagOnRepeatShowsWarningOnReopenedPreparation() => Run(FullEquipmentBag(true));
        async Task FullEquipmentBag(bool returning)
        {
            var map = Page("DungeonReady");
            var stage = Stage;
            stage.id = "equipment_1";
            stage.typeId = "equipment";
            stage.equipmentAvailable = true;
            var page = new DungeonPageDto { revision = 1, rank = 10, energy = 100, stages = new[] { stage } };
            var services = Services();
            services.ReadPage = _ => Task.FromResult(page);
            int starts = returning ? 1 : 0;
            services.Start = (_, __, ___) => ++starts == 1
                ? Task.FromException(new IOException("equipment_inventory_full")) : Task.CompletedTask;
            var ready = new DungeonReadyBinder(new DungeonReady(map), new Locale(), services, () => Task.CompletedTask);
            await ready.OpenAsync(scope, stage);
            var start = map.Require<BindingMap>("formation").Require<GameButton>("confirm");
            var panel = map.Require<BindingMap>("sweepPanel");
            panel.Require<GameButton>("cancel").FeedbackSound = GameUiFeedback.Sound.Silent;
            if (returning) ready.ShowInventoryWarning();
            else start.onClick.Invoke();
            Assert.That(panel.gameObject.activeInHierarchy, Is.True);
            Assert.That(panel.Require<GameText>("title").text, Is.EqualTo(stage.displayName));
            Assert.That(panel.Require<GameText>("summary").text, Is.EqualTo("dungeon.sweep.inventory"));
            Assert.That(panel.Require<GameButton>("confirm").gameObject.activeSelf, Is.False);
            Assert.That(panel.Require<BindingMap>("quantity").gameObject.activeSelf, Is.False);
            Assert.That(page.energy, Is.EqualTo(100));
            panel.Require<GameButton>("cancel").onClick.Invoke();
            Assert.That(panel.gameObject.activeInHierarchy, Is.False);
            Assert.That(start.interactable, Is.True);
            start.onClick.Invoke();
            Assert.That(starts, Is.EqualTo(2));
            Assert.That(panel.gameObject.activeInHierarchy, Is.False);
        }
        [UnityTest] public IEnumerator FailedSaveKeepsRetryableDraftButCannotLaunchUntilItIsSaved() => Run(FailedSave());
        async Task FailedSave()
        {
            var map=Page("DungeonReady");var services=Services();string[] submitted=null;bool fail=true;
            services.SaveSquad=(row,_)=>fail?Task.FromException<DungeonSquadsDto>(new IOException("synthetic_failure")):Task.FromResult(Squads(row.heroInstanceIds));
            services.Start=(_,ids,__)=>{submitted=ids;return Task.CompletedTask;};
            await new DungeonReadyBinder(new DungeonReady(map),new Locale(),services,()=>Task.CompletedTask).OpenAsync(scope,Stage);
            var shared=map.Require<BindingMap>("formation");map.Require<GameButton>("rosterToggle").onClick.Invoke();
            Focus(shared,"C");shared.Require<GameButton>("position1").onClick.Invoke();await Task.Delay(10);
            Assert.That(shared.Require<GameText>("feedback").text,Is.EqualTo("tower.save_retry"));
            Assert.That(displayedSlots,Is.EqualTo(new[]{"a","c","",""}),"Retain the visible unsaved draft so retry has a concrete intent.");
            shared.Require<GameButton>("confirm").onClick.Invoke();await Task.Delay(10);Assert.That(submitted,Is.Null);
            fail=false;shared.Require<GameButton>("confirm").onClick.Invoke();await Task.Delay(10);
            Assert.That(submitted,Is.EqualTo(new[]{"a","c","",""}));
        }
        [UnityTest] public IEnumerator AnotherTemplateCopyReplacesTheOriginalAndPanelsCanToggleTwice() => Run(Duplicate());
        async Task Duplicate()
        {
            var map=Page("DungeonReady");var services=Services();int saves=0;
            services.SaveSquad=(row,_)=>{saves++;return Task.FromResult(Squads(row.heroInstanceIds));};
            await new DungeonReadyBinder(new DungeonReady(map),new Locale(),services,()=>Task.CompletedTask).OpenAsync(scope,Stage);
            var shared=map.Require<BindingMap>("formation");
            for(int i=0;i<3;i++)
            {
                var toggle=map.Require<GameButton>("rosterToggle");
                toggle.onClick.Invoke();
                Assert.That(toggle.IsInteractable(),Is.True);
                // The 160 ms cross-fade changes input ownership immediately, before its last frame.
                var details=map.Require<GameObject>("infoPanel").GetComponent<CanvasGroup>();
                Assert.That(details.interactable,Is.EqualTo(i%2==1));
                Assert.That(details.blocksRaycasts,Is.EqualTo(i%2==1));
                Assert.That(map.Require<GameText>("toggleLabel").text,
                    Is.EqualTo(i%2==1?"dungeon.showRoster":"dungeon.hideRoster"));
            }
            Focus(shared,"A2");shared.Require<GameButton>("rosterAction").onClick.Invoke();await Task.Yield();
            Assert.That(saves,Is.EqualTo(1));Assert.That(displayedSlots,Is.EqualTo(new[]{"b","","",""}));
            Assert.That(DungeonSelection.IsValid(displayedSlots,Heroes),Is.True);
            map.Require<GameButton>("rosterToggle").onClick.Invoke();map.Require<GameButton>("rosterToggle").onClick.Invoke();
            Focus(shared,"A2");shared.Require<GameButton>("rosterAction").onClick.Invoke();await Task.Yield();Assert.That(saves,Is.EqualTo(2));Assert.That(displayedSlots,Is.EqualTo(new[]{"","","",""}),"Reopening the roster must retain the same add/remove binding.");
        }
        [UnityTest] public IEnumerator SelectingAnotherSquadUpdatesTheFormationAndOnlyItsOwnSelectionMaps() => Run(SwitchSquad());
        async Task SwitchSquad()
        {
            var map = Page("DungeonReady"); var services = Services();
            var saved = new DungeonSquadsDto { selectedSquad = 1, squads = new[]
            {
                new DungeonSquadDto { number = 1, name = "One", heroInstanceIds = new[] { "a", "", "", "" } },
                new DungeonSquadDto { number = 2, name = "Two", heroInstanceIds = new[] { "c", "", "", "" } }
            } };
            services.ReadSquads = _ => Task.FromResult(saved);
            services.SelectSquad = (number, _) => { saved.selectedSquad = number; return Task.FromResult(saved); };
            if(Debug.isDebugBuild)LogAssert.Expect(LogType.Log,new System.Text.RegularExpressions.Regex(@"^ASTRAL_DUNGEON_READY dataMs=\d+ artMs=\d+ bindingMs=\d+ totalMs=\d+$"));
            await new DungeonReadyBinder(new DungeonReady(map), new Locale(), services, () => Task.CompletedTask).OpenAsync(scope, Stage);
            var shared=map.Require<BindingMap>("formation");var rows=shared.Require<ScrollRect>("squads").content;
            rows.GetChild(1).GetComponent<BindingMap>().Require<GameButton>("choose").onClick.Invoke();await Task.Delay(10);
            Assert.That(displayedSlots,Is.EqualTo(new[]{"c","","",""}));
            Assert.That(rows.GetChild(1).GetComponent<BindingMap>().Require<Image>("selection").enabled,Is.True);
            Assert.That(rows.GetChild(0).GetComponent<BindingMap>().Require<Image>("selection").enabled,Is.False);
            LogAssert.NoUnexpectedReceived();
        }
        [UnityTest] public IEnumerator SuccessfulReadKeepsArtScopeAliveUntilThePageCloses() => Run(ArtLifetime());
        async Task ArtLifetime()
        {
            var map = Page("DungeonReady"); var services = Services(); BindingScope art = null;
            services.ReadHeroes = value => { art = value; return Task.FromResult(Heroes); };
            await new DungeonReadyBinder(new DungeonReady(map), new Locale(), services, () => Task.CompletedTask).OpenAsync(scope, Stage);
            Assert.That(art.Token.IsCancellationRequested, Is.False);
            scope.Dispose(); Assert.That(art.Token.IsCancellationRequested, Is.True);
        }
        [UnityTest] public IEnumerator RewardRendersOnlyReceiptValuesAndConfirmDispatchesOnceWhilePending() => Run(Reward());
        async Task Reward()
        {
            var map = Page("DungeonReward"); var services = Services(); var wait = new TaskCompletionSource<bool>(); int confirms = 0;
            var receipt = new DungeonRewardDto { battleId = "test", outcome = "ally_win", rank = 5, accountExperience = 20,
                heroes = new[] { new DungeonRewardHero { hero = Heroes[0], experience = null } },
                items = new[] { new DungeonItemDto { id = "gold", quantity = 73 } } };
            await new DungeonRewardBinder(new DungeonReward(map), new Locale(), services, () => { confirms++; return wait.Task; }).OpenAsync(scope, receipt);
            Assert.That(Named("Reward0").Require<GameText>("quantity").text, Is.EqualTo("73"));
            Assert.That(map.Require<BindingMap>("hero0").Require<GameText>("experience").gameObject.activeSelf, Is.False);
            map.Require<GameButton>("confirm").onClick.Invoke(); map.Require<GameButton>("confirm").onClick.Invoke();
            Assert.That(confirms, Is.EqualTo(1)); Assert.That(receipt.items[0].quantity, Is.EqualTo(73));
            wait.SetResult(true);
        }
        static void Focus(BindingMap shared,string name)
        {
            var row=shared.Require<ScrollRect>("list").content.Cast<Transform>().Where(t=>t.gameObject.activeSelf)
                .Select(t=>t.GetComponent<BindingMap>()).Single(r=>r.Require<GameText>("name").text==name);
            row.Require<GameButton>("button").onClick.Invoke();
        }
        static IEnumerator Run(Task task)
        {
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(task.Exception.InnerException).Throw();
            if (task.IsCanceled) throw new OperationCanceledException();
        }
        sealed class Locale : ILocaleService
        {
            public string TextLocale => "zh-CN"; public string VoiceLocale => "ja-JP";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string locale) { } public void SelectVoice(string locale) { }
            public string Resolve(string key) => key;
        }
    }
}
