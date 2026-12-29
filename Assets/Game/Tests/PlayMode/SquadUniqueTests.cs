#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class SquadUniqueTests
    {
        private sealed class Assets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object => Task.FromResult(
                AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Arena/" + (address == ArenaTower.Address
                    ? "Res/Prefab/ArenaTower.prefab" : "Configs/ArenaZhHans.json")));
        }

        // 无参数，返回 IEnumerator。队伍刻印入口交给当前编队的实例，刷新战力不产生队伍写请求。
        [UnityTest]
        public IEnumerator ArenaFormationCanOpenImprintsAndRefreshPower() => Run(f =>
        {
            var ui=f.Overlay.Require<BindingMap>("formation");
            var button=ui.Require<GameButton>("formationEffects");
            Assert.That(button.IsInteractable(),Is.True,"竞技场配队应允许查看并切换队员刻印");
            button.onClick.Invoke();
            Assert.That(f.ImprintSlots,Is.EqualTo(f.Slots));
            Assert.That(ui.Require<GameText>("teamSize").text,Is.EqualTo((2100+1996+1995+1994).ToString("N0")));
            Assert.That(f.Saves,Is.Zero);
        });

        // 满队时同名英雄替换原位置。无参数，返回 IEnumerator 供配队测试执行。
        [UnityTest]
        public IEnumerator AnotherCopyReplacesTheSameHeroInItsOriginalSlotEvenWhenTheSquadIsFull() => Run(f =>
        {
            f.Focus("copy"); f.Click("rosterAction");
            Assert.That(f.Slots, Is.EqualTo(new[] { "copy", "mercedes", "angelica", "rose" }));
            f.Click("rosterAction");
            Assert.That(f.Slots, Is.EqualTo(new[] { "", "mercedes", "angelica", "rose" }));
        });

        // 换入空槽时移走旧实例。无参数，返回 IEnumerator 供配队测试执行。
        [UnityTest]
        public IEnumerator PlacingAnotherCopyIntoAnEmptySlotMovesTheHeroAndKeepsTheRequestedInstance() => Run(f =>
        {
            f.Click("position3"); f.Click("remove3");
            f.Focus("copy"); f.Click("position3");
            Assert.That(f.Slots, Is.EqualTo(new[] { "", "mercedes", "angelica", "copy" }));
            Assert.That(f.Saves, Is.EqualTo(2));
        });

        // 重复阵容修复前不能开战或自动保存。无参数，返回 IEnumerator 供配队测试执行。
        [UnityTest]
        public IEnumerator ExistingDuplicatePresetIsBlockedUntilThePlayerRepairsItWithoutAutomaticWrites() => Run(f =>
        {
            f.Choose(2);
            Assert.That(f.Overlay.Require<GameButton>("confirm").interactable, Is.False);
            Assert.That(f.Overlay.Require<GameText>("feedback").text, Is.EqualTo(f.Locale.Resolve("tower.duplicate_hero")));
            Assert.That(f.Saves, Is.Zero);
            f.Click("confirm");
            Assert.That(f.Starts, Is.Zero, "A disabled button's callback must also reject a programmatic launch.");
            f.Click("position2"); f.Click("remove2");
            Assert.That(f.Overlay.Require<GameButton>("confirm").interactable, Is.True);
            f.Click("confirm");
            Assert.That(f.Starts, Is.EqualTo(1));
        });

        // 替换一份实例即可清理同定义的多份重复。无参数，返回 IEnumerator 供配队测试执行。
        [UnityTest]
        public IEnumerator ReplacingACopyRepairsEveryExistingDuplicateOfThatDefinition() => Run(f =>
        {
            f.Choose(3); f.Focus("fresh"); f.Click("rosterAction");
            Assert.That(f.Slots, Is.EqualTo(new[] { "fresh", "", "", "mercedes" }));
            Assert.That(f.Overlay.Require<GameButton>("confirm").interactable, Is.True);
        });

        // exercise（Action<Fixture>）为页面开启后的同步检查。返回 IEnumerator，等待异步装载并传递断言异常。
        private static IEnumerator Run(Action<Fixture> exercise)
        {
            var work = Exercise();
            while (!work.IsCompleted) yield return null;
            work.GetAwaiter().GetResult();
            // 创建配队页面并在检查结束后释放。无参数，返回 Task 表示本次测试完成。
            async Task Exercise()
            {
                using var f = new Fixture();
                await f.Open();
                exercise(f);
            }
        }

        private sealed class Fixture : IDisposable
        {
            private readonly BindingScope life = new BindingScope(default);
            private readonly GameObject canvas = new GameObject("SquadUniqueFixture", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            private readonly TowerSquadsDto squads = new TowerSquadsDto { selectedSquad = 1, squads = new[] {
                new TowerSquadDto { number=1,name="one",heroInstanceIds=new[]{"ras","mercedes","angelica","rose"} },
                new TowerSquadDto { number=2,name="two",heroInstanceIds=new[]{"ras","","copy",""} },
                new TowerSquadDto { number=3,name="three",heroInstanceIds=new[]{"ras","copy","third","mercedes"} }
            }};
            private WindowCoordinator windows;
            public BindingMap Overlay;
            public ILocaleService Locale;
            public int Saves, Starts;
            public string[] ImprintSlots;
            public string[] Slots => squads.squads[squads.selectedSquad-1].heroInstanceIds;

            public async Task Open()
            {
                canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
                var scaler=canvas.GetComponent<CanvasScaler>();
                scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution=new Vector2(1920,1080);
                windows=new WindowCoordinator(life.Token);
                var assets=new Assets();
                var registry=new UIViewRegistry(); registry.Register<ArenaTower>();
                var view=await registry.CreateAsync<ArenaTower>(assets,canvas.transform,life);
                Locale=await ArenaLabels.LoadAsync(assets,life,"zh-Hans","ja");
                var heroes=new[] { ("ras","c1001"),("copy","c1001"),("third","c1001"),("fresh","c1001"),
                    ("mercedes","c1005"),("angelica","c1062"),("rose","c1003") }
                    .Select((h,i)=>new TowerHeroDto {instanceId=h.Item1,heroId=h.Item2,displayName=h.Item1,
                        level=1,stars=4,combatPower=2000-i}).ToArray();
                var stage=new TowerStageDto {stage=1,level=1,unlocked=true,heroIds=new[]{"c1001"},heroStars=new[]{3}};
                var page=new TowerPageDto {currentStage=1,flags=5,rankId="bronze",playerRank=1,stages=new[]{stage}};
                var binder=new ArenaTowerBinder(view,Locale,windows,_=>Task.FromResult(page),
                    (_,__)=>Task.FromResult(new TowerTeamDto()),_=>Task.FromResult(heroes),
                    (_,__,___)=>{Starts++;return Task.CompletedTask;},global::AstralOath.Editor.TestCharacterArt.Open(life),
                    ()=>Task.CompletedTask,()=>Task.CompletedTask,()=>Task.CompletedTask,_=>{},
                    loadSquads:_=>Task.FromResult(squads),
                    saveSquad:(s,_)=>{squads.squads[s.number-1]=s;Saves++;return Task.CompletedTask;},
                    selectSquad:(n,_)=>{squads.selectedSquad=n;return Task.CompletedTask;});
                binder.ShowImprints = (scope,map,slots,refresh) =>
                {
                    ImprintSlots=slots;
                    refresh("ras",2100);
                    return Task.CompletedTask;
                };
                await windows.ShowPageAsync(binder.OpenAsync);
                var map=view.Root.GetComponent<BindingMap>();
                map.Require<GameButton>("challenge").onClick.Invoke();
                Overlay=map.Require<GameObject>("overlay").GetComponent<BindingMap>();
                var group=Overlay.GetComponent<CanvasGroup>();
                double deadline=Time.realtimeSinceStartupAsDouble+4;
                while(!group.interactable&&Time.realtimeSinceStartupAsDouble<deadline)await Task.Yield();
                Canvas.ForceUpdateCanvases();
                Assert.That(Overlay.Require<GameButton>("confirm").interactable,Is.True);
            }

            public void Focus(string instance)
            {
                var row=Overlay.Require<ScrollRect>("list").content.Cast<Transform>()
                    .Where(t=>t.gameObject.activeSelf).Select(t=>t.GetComponent<BindingMap>())
                    .Single(r=>r.Require<GameText>("name").text==instance);
                row.GetComponent<GameButton>().onClick.Invoke();
            }
            public void Click(string key)=>Overlay.Require<GameButton>(key).onClick.Invoke();
            public void Choose(int number)=>Overlay.Require<ScrollRect>("squads").content.GetChild(number-1)
                .GetComponent<BindingMap>().Require<GameButton>("choose").onClick.Invoke();
            public void Dispose(){windows?.Dispose();life.Dispose();Object.DestroyImmediate(canvas);}
        }
    }
}
#endif
