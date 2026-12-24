#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class PotionFilterTests
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        [UnityTest]
        public IEnumerator ActualAwakeningPickerOpensItsElementFilterAndReleasesClosedListeners() => Run(true);

        [UnityTest]
        public IEnumerator ActualPromotionPickerKeepsTheStarsFilterAndReleasesClosedListeners() => Run(false);

        /// <summary>无参数。返回逐帧测试，验证自选箱只用服务端候选，首帧头像齐全，切换排序时复用头像。</summary>
        [UnityTest]
        public IEnumerator HeroChoiceShowsAllUnownedCandidatesTogetherAndReusesTiles()
        {
            using var fixture = new Fixture();
            var opening = fixture.Open(false);
            while (!opening.IsCompleted) yield return null;
            opening.GetAwaiter().GetResult();
            var options = new ChoiceBoxOptions { itemId = "rookie_hero_choice", kind = "hero", quantity = 1, templateIds = new[] { "c1007", "c1017", "c1008" } };
            typeof(HeroInventoryBinder).GetField("bagItem", Members).SetValue(fixture.Binder, new HeroGrowthItem
                { itemId = options.itemId, action = "choice", name = "5★英雄自选箱", quantity = 1 });
            var open = typeof(HeroInventoryBinder).GetMethod("OpenPotionPicker", Members, null, new[] { typeof(ChoiceBoxOptions) }, null);
            Assert.That(open, Is.Not.Null);
            var show = (Task)open.Invoke(fixture.Binder, new object[] { options });
            while (!show.IsCompleted && !fixture.Picker.gameObject.activeInHierarchy) yield return null;
            var grid = fixture.Picker.Require<GridLayoutGroup>("grid").transform;
            var tiles = grid.Cast<Transform>().Where(tile => tile.gameObject.activeInHierarchy).ToArray();
            Assert.That(tiles, Has.Length.EqualTo(options.templateIds.Length));
            foreach (var tile in tiles)
            {
                var binding=tile.GetComponent<BindingMap>();
                var avatar=binding.Require<BindingMap>("avatar");
                Assert.That(avatar.Require<Image>("face").sprite,Is.Not.Null);
                var border=binding.Require<Image>("highlight");
                Assert.That(border.fillCenter,Is.False,"金色选框的半透明黑底不能盖住选中英雄。");
                Assert.That(border.transform.GetSiblingIndex(),Is.LessThan(avatar.transform.GetSiblingIndex()));
            }
            while (!show.IsCompleted) yield return null;
            show.GetAwaiter().GetResult();
            Assert.That(fixture.Fetches, Is.Zero, "候选由自选箱提供，不请求玩家持有列表。");
            Assert.That(fixture.Picker.Require<GameText>("title").text, Is.EqualTo("5★英雄自选箱"));
            yield return MailPresentationTests.Frame(fixture.Picker.GetComponentInParent<Canvas>().rootCanvas.gameObject,
                "HeroChoice",2464,1200,"ASTRAL_POTION_REVIEW_DIR");
            var name = fixture.Picker.Require<GameText>("name");
            var previous = name.text;
            tiles[1].GetComponent<BindingMap>().Require<GameButton>("choose").onClick.Invoke();
            Assert.That(name.text, Is.Not.EqualTo(previous));
            typeof(HeroInventoryBinder).GetMethod("PaintPotionHeroes", Members).Invoke(fixture.Binder, null);
            CollectionAssert.AreEqual(tiles, grid.Cast<Transform>().Where(tile => tile.gameObject.activeInHierarchy).ToArray());
            fixture.Picker.Require<GameButton>("cancel").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(fixture.Picker.gameObject.activeSelf, Is.False);
        }

        // 在内存中打开共用选择界面。参数 awakening 表示觉醒模式。返回 IEnumerator，按帧检查筛选、领取前取消与资源释放。
        static IEnumerator Run(bool awakening)
        {
            using var fixture = new Fixture();
            var opening = fixture.Open(awakening);
            while (!opening.IsCompleted) yield return null;
            opening.GetAwaiter().GetResult();
            fixture.Use();
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(fixture.Picker.gameObject.activeInHierarchy, Is.True);
            if(!awakening)yield return MailPresentationTests.Frame(fixture.Picker.GetComponentInParent<Canvas>().rootCanvas.gameObject,
                "Potion",2464,1200,"ASTRAL_POTION_REVIEW_DIR");
            var filter = fixture.Picker.Require<BindingMap>(awakening ? "awakeningFilter" : "filter");
            var controls = (RosterFilterControls)typeof(HeroInventoryBinder).GetField("potionFilters", Members).GetValue(fixture.Binder);
            Assert.That(controls.Sort, Is.EqualTo(awakening ? "element" : "stars"), "Use the real GrowthBag constructor policy.");
            for (int repeat = 0; repeat < 2; repeat++)
            {
                fixture.Picker.Require<GameButton>("sort").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.35f);
                Assert.That(filter.gameObject.activeInHierarchy, Is.True);
                Assert.That(filter.Require<Image>("sort_" + controls.Sort + "_on").enabled, Is.True);
                bool expected = controls.Sort == "name" ? !controls.Ascending : true;
                filter.Require<GameButton>("sort_name").onClick.Invoke();
                Assert.That(controls.Sort, Is.EqualTo("name"));
                Assert.That(controls.Ascending, Is.EqualTo(expected), "Reopening must attach exactly one live choice listener.");
                filter.Require<GameButton>("close").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.35f);
                Assert.That(filter.gameObject.activeSelf, Is.False);
                bool closed = controls.Ascending;
                filter.Require<GameButton>("sort_name").onClick.Invoke();
                Assert.That(controls.Ascending, Is.EqualTo(closed), "Closed overlay scope must release its listeners.");
            }
            fixture.Picker.Require<GameButton>("cancel").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(fixture.Picker.gameObject.activeSelf, Is.False);
            Assert.That(fixture.Fetches, Is.EqualTo(1), "Only the actual picker entry refreshes this local read-only snapshot.");
        }

        sealed class Assets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope owner) where T : Object => Task.FromResult(
                AssetDatabase.LoadAssetAtPath<T>(address == HeroInventory.Address ? "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab" :
                    "Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"));
        }

        sealed class Fixture : IDisposable
        {
            readonly BindingScope scope = new BindingScope(default);
            readonly GameObject canvas = new GameObject("PotionFilterFixture", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            GameObject events;
            BindingMap bag;
            public BindingMap Picker;
            public HeroInventoryBinder Binder;
            public int Fetches;

            // 创建本地背包样本。参数 awakening 选择觉醒或晋升，返回 Task 表示界面就绪，指定抓图路径时使用多行样本。
            public async Task Open(bool awakening)
            {
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1;
                if (!EventSystem.current) events = new GameObject("PotionFilterEvents", typeof(EventSystem), typeof(StandaloneInputModule));
                var account = new HeroInventorySnapshot { capacity = 100, used = 2, heroes = new[] {
                    new HeroInventoryItem { instanceId = "AwakeTarget", templateId = "c1001", level = 60, stars = 6, awakenings = 0 },
                    new HeroInventoryItem { instanceId = "PromoteTarget", templateId = "c1005", level = 30, stars = 4, awakenings = 0 } } };
                bool review=!awakening && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASTRAL_POTION_REVIEW_DIR"));
                if(review)
                {
                    var samples=new[]{"c1047","c1102","c1002","c1003","c1004","c1006","c1009","c1010","c1011","c1012","c1013","c1014"};
                    account.heroes=samples.Select((id,index)=>new HeroInventoryItem{instanceId="Sample-"+id,templateId=id,
                        level=index<9?50:33,stars=index<9?5:4,awakenings=index==0?5:0}).ToArray();
                    account.used=account.heroes.Length;
                }
                var assets = new Assets(); var registry = new UIViewRegistry(); registry.Register<HeroInventory>();
                var view = await registry.CreateAsync<HeroInventory>(assets, canvas.transform, scope);
                var locale = await ArenaLabels.LoadAsync(assets, scope, "zh-Hans", "ja");
                var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                Binder = new HeroInventoryBinder(view, art, global::AstralOath.Editor.TestCharacterArt.Open(view.Root), locale, _ => { Fetches++; return Task.FromResult(account); }, () => Task.CompletedTask);
                await Binder.OpenAsync(false, scope, account, null);
                var page = view.Root.GetComponent<BindingMap>(); bag = page.Require<BindingMap>("bagGrowth"); Picker = page.Require<BindingMap>("bagPotionPicker");
                // Seed only the read-only inventory input. Production BindGrowthBag, painting,
                // Use/OpenPotionPicker, sort/close and scoped callbacks all execute unchanged.
                var tab = typeof(HeroInventoryBinder).GetField("tab", Members);
                tab.SetValue(Binder, Enum.Parse(tab.FieldType, "Tools"));
                typeof(HeroInventoryBinder).GetField("growthBagState", Members).SetValue(Binder, new HeroGrowthBagState { items = new[] {
                    new HeroGrowthItem { itemId = "PotionCase", category = "tool", subcategory = "all", action = awakening ? "awaken" : "ascend",
                        name = review?"飞翔的灵药":"测试药水", value = 6, rarity = 4, quantity = 1 } } });
                typeof(HeroInventoryBinder).GetMethod("PaintGrowthTabVisibility", Members).Invoke(Binder, null);
                typeof(HeroInventoryBinder).GetMethod("PaintGrowthBag", Members).Invoke(Binder, null);
                Canvas.ForceUpdateCanvases();
                var tile = bag.Require<GridLayoutGroup>("grid").transform.Cast<Transform>().Single(child => child.gameObject.activeSelf);
                tile.GetComponent<BindingMap>().Require<GameButton>("select").onClick.Invoke();
            }

            public void Use()
            {
                var use = bag.Require<GameButton>("use"); Assert.That(use.gameObject.activeInHierarchy && use.interactable, Is.True);
                use.onClick.Invoke();
            }

            public void Dispose() { scope.Dispose(); if (canvas) Object.DestroyImmediate(canvas); if (events) Object.DestroyImmediate(events); }
        }
    }
}
#endif
