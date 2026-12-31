#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Client.Home;
using AstralOath.Client.Mail;
using NUnit.Framework;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GearRouteTests
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const string Inventory = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string HeroArt = "Assets/Game/Modules/Home/Configs/HomeHeroArt.asset";
        static readonly Type Navigation = Assembly.Load("AstralOath.Client.FoundationDemo")
            .GetType("AstralOath.Client.FoundationDemo.StartupNavigation", true);
        static BindingMap Browser => AssetDatabase.LoadAssetAtPath<GameObject>(Inventory)
            .GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
        static GearCardArt Cards => AssetDatabase.LoadAssetAtPath<HomeHeroArt>(HeroArt).gearCards;
        static EquipmentInventoryItem Gear(int level, string grade) => new EquipmentInventoryItem
        {
            instanceId = Guid.NewGuid().ToString("N"), slot = "boots", setId = "speed",
            itemLevel = level, grade = grade, templateId = $"dungeon_{level}_{grade}_boots_speed",
            mainStat = new EquipmentStatValue {kind = "speed", value = 8},
            substats = Array.Empty<EquipmentStatValue>()
        };

        static void Verify(Image image, EquipmentInventoryItem piece)
        {
            Assert.That(image.enabled && image.sprite, Is.True);
            Assert.That(image.sprite, Is.Not.SameAs(Browser.Require<Image>("icon_boots").sprite),
                "Awarded boots must not show the old slot-only arena image.");
            Assert.That(Cards, Is.Not.Null);
            Assert.That(image.sprite, Is.SameAs(Cards.Icon(piece)));
        }

        [Test]
        public void HeldEquipmentUsesTheAwardedArtworkAndIndependentGradeAndSet()
        {
            var browser = Browser;
            var view = Object.Instantiate(browser.Require<BindingMap>("singleSlot"));
            try
            {
                var piece = Gear(85, "epic");
                SingleSlotEquipmentBinder.ShowPreview(view, browser, new Labels(), piece, Cards);
                var card = view.Require<BindingMap>("popupItem").Require<BindingMap>("card");
                Verify(card.Require<Image>("icon"), piece);
                Assert.That(card.Require<Image>("gradeFrame").sprite, Is.SameAs(browser.Require<Image>("grade_epic").sprite));
                Assert.That(card.Require<Image>("setIcon").sprite, Is.SameAs(browser.Require<Image>("set_speed").sprite));
            }
            finally { Object.DestroyImmediate(view.gameObject); }
        }

        [Test]
        public void OnlyLegacyInventoryMayShowSlotArtworkForAnUnrecognizedPiece()
        {
            var browser = Browser;
            var item = new EquipmentInventoryItem { slot = "boots", templateId = "missing_template" };
            Assert.That(Cards, Is.Not.Null);
            Assert.That(SingleSlotEquipmentBinder.ResolveIcon(browser, Cards, item), Is.Null);
            Assert.That(SingleSlotEquipmentBinder.ResolveIcon(browser, null, item),
                Is.SameAs(browser.Require<Image>("icon_boots").sprite));
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator SweepUsesEachReceiptRowEvenForTwoDropsOfTheSameSlot() => SweepRows(false);

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator LargeSweepScrollsToTheLastEquipmentAndOpensItsOwnDetails() => SweepRows(true);

        // 无参数，返回逐帧测试。验证换装面板淡出后，扫荡长按仍能看到装备，松手后可关闭结算。
        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator SweepHoldAfterGearChangeShowsDetailsAndReleases() => SweepRows(false, true);

        // 无参数，返回逐帧测试。验证同一缓存状态下，滚动后的普通点击不会留下无法关闭的透明层。
        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator SweepTapAfterGearChangeCanDismissBothLayers() => SweepRows(true, true);

        // large 选择多行掉落，afterChange 先淡出背包装备详情。返回逐帧操作与断言。
        static System.Collections.IEnumerator SweepRows(bool large, bool afterChange = false)
        {
            using var render = new AnchorRenderScope(new Vector2Int(2464, 1200));
            var root = render.Root;
            using var owner = new BindingScope(default);
            var views = new UIViewRegistry();
            views.Register<HeroInventory>();
            views.Register<RewardNotice>();
            var assets = new Prefabs();
            var startup = FormatterServices.GetUninitializedObject(Navigation);
            var pages = Navigation.GetField("pages", Members);
            var cache = new FoundationDemo.HomePagePreparation(views, assets, root.transform, owner);
            pages.SetValue(startup, cache);
            CanvasGroup source = null;
            if (afterChange)
            {
                var inventory = cache.Inventory.Get().GetAwaiter().GetResult();
                var slot = inventory.Root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser")
                    .Require<BindingMap>("singleSlot");
                var popup = slot.Require<GameObject>("popup");
                var fade = WindowFade.ForPanels(owner.Token);
                yield return WaitFor(fade(popup, true));
                yield return WaitFor(fade(popup, false));
                source = popup.GetComponent<CanvasGroup>();
                Assert.That(source.alpha, Is.Zero);
                Assert.That(source.interactable, Is.False);
            }
            Navigation.GetField("views", Members).SetValue(startup, views);
            Navigation.GetField("assets", Members).SetValue(startup, assets);
            Navigation.GetField("parent", Members).SetValue(startup, root.transform);
            var pieces = new[]{Gear(30, "good"), Gear(85, "epic"), Gear(85, "epic")};
            pieces[2].setId = "critical";
            pieces[2].templateId = "dungeon_85_epic_boots_critical";
            if (large) pieces = Enumerable.Range(1, 14).Select(i => pieces[i % 3]).ToArray();
            var art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
            string materials = large ? "{\"id\":\"gold\",\"quantity\":7500}" : "";
            string json = "{\"count\":3,\"energyCost\":24,\"accountExperience\":30,\"rewards\":{\"materials\":[" + materials + "],\"equipment\":[" +
                string.Join(",", pieces.Select(p => JsonUtility.ToJson(p))) + "]}}";
            var receipt = JsonUtility.FromJson(json, Navigation.GetNestedType("SweepReceipt", BindingFlags.NonPublic));
            var locale = SummonClarityTests.Chinese();
            var copy = Activator.CreateInstance(Navigation.GetNestedType("DungeonCopy", BindingFlags.NonPublic), locale,
                AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Dungeons/Configs/Labels.json"));
            var notice = (Task)Navigation.GetMethod("ShowSweepReceipt", Members).Invoke(startup,
                new object[]{owner, receipt, art, copy});
            if (notice.IsCompleted) notice.GetAwaiter().GetResult();
            var portal = root.transform.GetChild(root.transform.childCount - 1);
            var noticeMap = portal.GetComponentInChildren<BindingMap>(true);
            var grid = noticeMap.Require<RectTransform>("grid");
            Assert.That(noticeMap.Require<Image>("banner").GetComponentInChildren<RawImage>(true), Is.Not.Null,
                "Sweep receipts use the common reward intro.");
            var rows = grid.Cast<Transform>().Where(t => t.gameObject.activeSelf).Select(t => t.GetComponent<BindingMap>()).ToArray();
            if (large)
            {
                Assert.That(rows[0].Require<Image>("icon").sprite, Is.SameAs(art.Material("gold")));
                Assert.That(rows[0].Require<GameText>("quantity").text, Is.EqualTo("7,500"));
                rows = rows.Skip(1).ToArray();
            }
            Assert.That(rows.Length, Is.EqualTo(pieces.Length));
            for (int i=0; i<rows.Length; ++i)
            {
                var origin = rows[i].Require<Image>("icon");
                Assert.That(origin.enabled, Is.False, "The shared equipment card replaces the ordinary item.");
                var card = origin.GetComponentInChildren<EquipmentCardLayout>().GetComponent<BindingMap>();
                Verify(card.Require<Image>("icon"), pieces[i]);
                Assert.That(card.Require<Image>("gradeFrame").sprite,
                    Is.SameAs(Browser.Require<Image>("grade_" + pieces[i].grade).sprite));
                Assert.That(card.Require<Image>("setIcon").sprite, Is.SameAs(Cards.SetIcon(pieces[i].setId)));
                Assert.That(card.Require<GameText>("level").text, Is.EqualTo(pieces[i].itemLevel.ToString()));
                Assert.That(card.Require<GameButton>("select").GetComponent<GameLongPress>().Held, Is.Not.Null);
            }
            yield return new WaitForSecondsRealtime(.55f);
            render.Layer();
            Canvas.ForceUpdateCanvases();
            var directory = Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_CAPTURE_DIR");
            void Capture(string state)
            {
                if (string.IsNullOrEmpty(directory)) return;
                render.Layer();
                Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame { state = state,
                    crop = new Rect(0, 0, render.Resolution.x, render.Resolution.y) }, directory, null);
            }
            var caster=portal.GetComponent<GraphicRaycaster>();
            if (large)
            {
                var material=grid.GetChild(0).GetComponent<BindingMap>().Require<Image>("icon");
                var press=MailPresentationTests.Press(caster,material.rectTransform);
                Assert.That(press.pointerPress,Is.EqualTo(material.gameObject));
                yield return new WaitForSecondsRealtime(.22f);
                var tip=portal.GetComponentsInChildren<BindingMap>().Single(x=>x.name.Contains("ItemTooltip"));
                Assert.That(tip.Require<GameText>("tooltipName").text,Is.EqualTo("金币"));
                Capture("SweepGoldHeld");
                MailPresentationTests.Release(caster,press);
                Assert.That(tip.gameObject.activeSelf,Is.False);
                Assert.That(press.eligibleForClick,Is.False);
                var scroll = noticeMap.Require<GameObject>("gridRoot").GetComponent<ScrollRect>();
                Assert.That(scroll.content.rect.height, Is.GreaterThan(scroll.viewport.rect.height));
                scroll.verticalNormalizedPosition = 0;
                Canvas.ForceUpdateCanvases();
                var last = (RectTransform)rows.Last().transform;
                Assert.That(scroll.viewport.rect.Contains(scroll.viewport.InverseTransformPoint(last.TransformPoint(last.rect.center))));
            }
            var select = rows.Last().GetComponentInChildren<EquipmentCardLayout>().GetComponent<BindingMap>().Require<GameButton>("select");
            Assert.That(select.IsInteractable() && select.targetGraphic.raycastTarget && select.targetGraphic.enabled);
            var held=MailPresentationTests.Press(caster,select.targetGraphic.rectTransform);
            Assert.That(held.pointerPress,Is.EqualTo(select.gameObject));
            yield return new WaitForSecondsRealtime(.22f);
            var preview = portal.GetChild(portal.childCount - 1).GetComponent<BindingMap>();
            Assert.That(preview.GetComponent<CanvasGroup>().blocksRaycasts,Is.False);
            var popupView = preview.Require<GameObject>("popup");
            Capture((afterChange ? "AfterChange" : "") + (large ? "SweepLastGearHeld" : "SweepGearHeld"));
            if (afterChange)
            {
                Assert.That(popupView.activeInHierarchy, Is.True);
                Assert.That(popupView.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f), "长按时装备详情必须可见");
            }
            MailPresentationTests.Release(caster,held);
            Assert.That(held.eligibleForClick,Is.False);
            Assert.That(preview.gameObject.activeSelf,Is.False);
            Assert.That(notice.IsCompleted,Is.False);
            MailPresentationTests.Release(caster,MailPresentationTests.Press(caster,select.targetGraphic.rectTransform));
            Assert.That(preview.gameObject.activeSelf,Is.True);
            Assert.That(preview.GetComponent<CanvasGroup>().blocksRaycasts,Is.True);
            var detail = preview.Require<BindingMap>("popupItem").Require<BindingMap>("card");
            Verify(detail.Require<Image>("icon"), pieces.Last());
            Assert.That(detail.Require<Image>("setIcon").sprite, Is.SameAs(Cards.SetIcon(pieces.Last().setId)));
            var dismiss = preview.Require<GameButton>("dismiss");
            Assert.That(dismiss.IsInteractable(), Is.True, "装备关闭按钮不能继承背包淡出状态");
            var close = MailPresentationTests.Press(caster, (RectTransform)dismiss.transform, 2, .05f, .05f);
            Assert.That(close.pointerPress, Is.EqualTo(dismiss.gameObject));
            MailPresentationTests.Release(caster, close);
            Assert.That(preview.gameObject.activeSelf, Is.False, "点击空白处后不能留下拦截输入的全屏装备层");
            Assert.That(notice.IsCompleted, Is.False);
            Capture(large ? "GearSweepLastRow" : "GearSweep");
            if (afterChange)
            {
                Assert.That(source.alpha, Is.Zero, "预览不能改动背包缓存");
                Assert.That(source.interactable, Is.False);
            }
            var back = noticeMap.Require<GameButton>("dismiss");
            MailPresentationTests.Release(caster, MailPresentationTests.Press(caster, (RectTransform)back.transform, 3, .05f, .05f));
            yield return WaitFor(notice);
        }

        // task 是面板动画或结算任务，返回有超时保护的逐帧等待，避免交互无响应时测试挂起。
        static System.Collections.IEnumerator WaitFor(Task task)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 3;
            while (!task.IsCompleted && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(task.IsCompleted, Is.True, "面板未在期限内完成开关");
            task.GetAwaiter().GetResult();
        }

        // 无参数，返回 void。验证邮件回执和普通附件使用启动页同一装备图标解析器。
        [Test]
        public void MixedMailRewardsResolveOnlyEquipmentByTemplateKey()
        {
            var root = new GameObject("GearMail", typeof(RectTransform), typeof(Canvas));
            try
            {
                using var owner = new BindingScope(default);
                using var api = new MailApi(new Uri("http://fixture.invalid/"), _ => throw new InvalidOperationException());
                using var session = new MailSession(api);
                var views = new UIViewRegistry();
                views.Register<MailWindow>();
                var view = views.CreateAsync<MailWindow>(new Prefabs(), root.transform, owner).GetAwaiter().GetResult();
                var binder = new MailWindowBinder(view, owner, null, session, () => {}, (_,__) => Task.CompletedTask);
                var icon = Browser.Require<Image>("icon_training_speed_weapon").sprite;
                Navigation.GetMethod("BindMailGear", Members | BindingFlags.Static).Invoke(null, new object[] { binder, Cards });
                var type = typeof(MailWindowBinder);
                var awards = new MailClaimReceipt { rewards = new[]
                {
                    new MailReward{kind="equipment", key="training_speed_weapon", icon="weapon", quantity=1},
                    new MailReward{kind="energy", key="energy", icon="to_stamina", quantity=20}
                }};
                type.GetField("shownReceipt", Members).SetValue(binder, awards);
                type.GetMethod("PresentRewards", Members).Invoke(binder, null);
                Assert.That(view.Map.Require<Image>("rewardIcon0").sprite, Is.SameAs(icon));
                Assert.That(view.Map.Require<Image>("rewardIcon1").sprite, Is.SameAs(view.Map.Require<Image>("art_to_stamina").sprite));
                awards.rewards[0].key = "missing_template";
                type.GetMethod("PresentRewards", Members).Invoke(binder, null);
                Assert.That(view.Map.Require<Image>("rewardIcon0").enabled, Is.False);
                Assert.That(view.Map.Require<Image>("rewardIcon0").sprite, Is.Null);
                const string custom = @"{""kind"":""equipment"",""quantity"":1,""key"":""mail_0123456789abcdef0123456789abcdef"",
                    ""equipment"":{""slot"":""weapon"",""setId"":""speed"",""itemLevel"":85,""grade"":""epic"",""displayIcon"":""IconEqWeaponArena026""}}";
                awards.rewards[0] = JsonUtility.FromJson<MailReward>(custom);
                type.GetMethod("PresentRewards", Members).Invoke(binder, null);
                var display = view.Map.Require<Image>("rewardIcon0");
                Assert.That(display.sprite, Is.SameAs(Cards.TemplateIcon("eah31w")));
                Assert.That(display.transform.parent.GetComponent<Image>().sprite,
                    Is.SameAs(view.Map.Require<GameObject>("tooltip").GetComponentInChildren<BindingMap>(true).Require<Image>("rewardGrade5").sprite));
                awards.rewards[0] = JsonUtility.FromJson<MailReward>(custom.Replace("IconEqWeaponArena026", ""));
                type.GetMethod("PresentRewards", Members).Invoke(binder, null);
                Assert.That(display.sprite, Is.SameAs(Cards.Icon(new EquipmentInventoryItem
                    { slot = "weapon", grade = "epic", setId = "speed", itemLevel = 85 })));
            }
            finally { Object.DestroyImmediate(root); }
        }

        sealed class Prefabs : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                scope.Token.ThrowIfCancellationRequested();
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(address switch
                {
                    HeroInventory.Address => Inventory,
                    HomeHeroArt.Address => HeroArt,
                    MailWindow.Address => "Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab",
                    RewardNotice.Address => "Assets/Game/Common/Res/Prefab/RewardNotice.prefab",
                    _ => throw new InvalidOperationException(address)
                }));
            }
        }

        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-CN";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string locale) { }
            public void SelectVoice(string locale) { }
            public string Resolve(string key) => key == "dungeon.sweep.level" ? "Lv.{0}" : key;
        }
    }
}
#endif
