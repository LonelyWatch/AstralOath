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
            ReadPage = _ => Task.FromResult(new DungeonPageDto { revision = 1, rank = 10, stages = new[] { Stage } }),
            ReadHeroes = _ => Task.FromResult(Heroes), ReadSquads = _ => Task.FromResult(Squads("a", "", "", "")),
            ReadEnemies = (_, __) => Task.FromResult(Array.Empty<DungeonEnemyDto>()),
            SelectSquad = (_, __) => Task.FromResult(Squads("a", "", "", "")),
            SaveSquad = (_, ids, __) => Task.FromResult(Squads(ids)), Start = (_, __, ___) => Task.CompletedTask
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
        [UnityTest] public IEnumerator ReturningFromReadyRestoresThePreviousTypeAndRefreshesItsGate() => Run(ReturnToStage());
        async Task ReturnToStage()
        {
            var map = Page("DungeonMenu"); var services = Services(); int reads = 0;
            services.ReadPage = _ => { reads++; return Task.FromResult(new DungeonPageDto { revision = 1, rank = 10, stages = new[] { Stage } }); };
            await new DungeonMenuBinder(new DungeonMenu(map), new Locale(), services, (_, __) => Task.CompletedTask, () => Task.CompletedTask).OpenAsync(scope, Stage);
            Assert.That(reads, Is.EqualTo(1));
            Assert.That(map.Require<GameObject>("stagePanel").GetComponent<CanvasGroup>().alpha, Is.EqualTo(1));
            Assert.That(map.Require<GameText>("title").text, Is.EqualTo("dungeon.category.gold"));
            Assert.That(Named("Difficulty1").Require<GameButton>("button").interactable, Is.True);
            Assert.That(Named("Difficulty1").Require<GameObject>("selected").activeSelf, Is.True);
        }
        [UnityTest] public IEnumerator InFlightSaveImmediatelyBlocksStartAndUsesTheAcceptedFourSlots() => Run(SaveGate());
        async Task SaveGate()
        {
            var map = Page("DungeonReady"); var services = Services(); var pending = new TaskCompletionSource<DungeonSquadsDto>();
            int starts = 0; string[] sent = null;
            services.SaveSquad = (_, ids, __) => { sent = ids; return pending.Task; };
            services.Start = (_, ids, __) => { starts++; Assert.That(ids, Is.EqualTo(new[] { "a", "c", "", "" })); return Task.CompletedTask; };
            await new DungeonReadyBinder(new DungeonReady(map), new Locale(), services, () => Task.CompletedTask).OpenAsync(scope, Stage);
            map.Require<BindingMap>("seat1").Require<GameButton>("button").onClick.Invoke();
            Named("Hero1").Require<GameButton>("button").onClick.Invoke();
            Assert.That(sent, Is.EqualTo(new[] { "a", "c", "", "" }));
            Assert.That(map.Require<GameButton>("start").interactable, Is.False);
            map.Require<GameButton>("start").onClick.Invoke(); Assert.That(starts, Is.Zero);
            pending.SetResult(Squads(sent)); await Task.Delay(30);
            Assert.That(map.Require<GameButton>("start").interactable, Is.True);
            map.Require<GameButton>("start").onClick.Invoke(); await Task.Delay(10); Assert.That(starts, Is.EqualTo(1));
        }
        [UnityTest] public IEnumerator FailedSaveLeavesPreviousFormationAndDoesNotSubmitTheEditedHero() => Run(FailedSave());
        async Task FailedSave()
        {
            var map = Page("DungeonReady"); var services = Services(); string[] submitted = null;
            services.SaveSquad = (_, __, ___) => Task.FromException<DungeonSquadsDto>(new IOException("synthetic_failure"));
            services.Start = (_, ids, __) => { submitted = ids; return Task.CompletedTask; };
            await new DungeonReadyBinder(new DungeonReady(map), new Locale(), services, () => Task.CompletedTask).OpenAsync(scope, Stage);
            map.Require<BindingMap>("seat1").Require<GameButton>("button").onClick.Invoke();
            Named("Hero1").Require<GameButton>("button").onClick.Invoke(); await Task.Delay(10);
            Assert.That(map.Require<GameText>("status").text, Is.EqualTo("dungeon.network"));
            map.Require<GameButton>("start").onClick.Invoke(); await Task.Delay(10);
            Assert.That(submitted, Is.EqualTo(new[] { "a", "", "", "" }));
        }
        [UnityTest] public IEnumerator DuplicateTemplateNeverSavesAndPanelsCanToggleTwice() => Run(Duplicate());
        async Task Duplicate()
        {
            var map = Page("DungeonReady"); var services = Services(); int saves = 0;
            services.SaveSquad = (_, ids, __) => { saves++; return Task.FromResult(Squads(ids)); };
            await new DungeonReadyBinder(new DungeonReady(map), new Locale(), services, () => Task.CompletedTask).OpenAsync(scope, Stage);
            for (int i = 0; i < 3; i++) map.Require<GameButton>("rosterToggle").onClick.Invoke();
            map.Require<BindingMap>("seat1").Require<GameButton>("button").onClick.Invoke();
            Named("Hero2").Require<GameButton>("button").onClick.Invoke();
            Assert.That(saves, Is.Zero); Assert.That(map.Require<GameText>("status").text, Is.EqualTo("dungeon.duplicate"));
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
            await new DungeonReadyBinder(new DungeonReady(map), new Locale(), services, () => Task.CompletedTask).OpenAsync(scope, Stage);
            Named("Squad2").Require<GameButton>("button").onClick.Invoke(); await Task.Delay(10);
            Assert.That(map.Require<BindingMap>("seat0").Require<GameText>("name").text, Is.EqualTo("C"));
            Assert.That(Named("Squad2").Require<GameObject>("selected").activeSelf, Is.True);
            Assert.That(Named("Squad1").Require<GameObject>("selected").activeSelf, Is.False);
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
