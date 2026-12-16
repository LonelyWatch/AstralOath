#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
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
        public System.Collections.IEnumerator SweepUsesEachReceiptRowEvenForTwoDropsOfTheSameSlot()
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
            pages.SetValue(startup, Activator.CreateInstance(pages.FieldType, Members, null,
                new object[]{views, assets, root.transform, owner}, null));
            Navigation.GetField("views", Members).SetValue(startup, views);
            Navigation.GetField("assets", Members).SetValue(startup, assets);
            Navigation.GetField("parent", Members).SetValue(startup, root.transform);
            var pieces = new[]{Gear(30, "good"), Gear(85, "epic"), Gear(85, "epic")};
            pieces[2].setId = "critical";
            pieces[2].templateId = "dungeon_85_epic_boots_critical";
            string json = "{\"count\":3,\"energyCost\":24,\"accountExperience\":30,\"rewards\":{\"materials\":[],\"equipment\":[" +
                string.Join(",", pieces.Select(p => JsonUtility.ToJson(p))) + "]}}";
            var receipt = JsonUtility.FromJson(json, Navigation.GetNestedType("SweepReceipt", BindingFlags.NonPublic));
            var locale = SummonClarityTests.Chinese();
            var copy = Activator.CreateInstance(Navigation.GetNestedType("DungeonCopy", BindingFlags.NonPublic), locale,
                AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Dungeons/Configs/Labels.json"));
            var notice = (Task)Navigation.GetMethod("ShowSweepReceipt", Members).Invoke(startup,
                new object[]{owner, receipt, null, copy});
            if (notice.IsCompleted) notice.GetAwaiter().GetResult();
            var portal = root.transform.GetChild(root.transform.childCount - 1);
            var grid = portal.GetComponentInChildren<BindingMap>(true)
                .Require<RectTransform>("grid");
            var rows = grid.Cast<Transform>().Where(t => t.gameObject.activeSelf).Select(t => t.GetComponent<BindingMap>()).ToArray();
            Assert.That(rows.Length, Is.EqualTo(pieces.Length));
            for (int i=0; i<rows.Length; ++i)
            {
                Verify(rows[i].Require<Image>("icon"), pieces[i]);
                Assert.That(rows[i].Require<Image>("frame").sprite,
                    Is.SameAs(Browser.Require<Image>("grade_" + pieces[i].grade).sprite));
                Assert.That(rows[i].Require<GameText>("quantity").text, Does.Contain(pieces[i].itemLevel.ToString()));
                Assert.That(rows[i].Require<GameText>("caption").text, Is.EqualTo(locale.Resolve("home.gear." + pieces[i].setId + "Set")));
            }
            yield return new WaitForSecondsRealtime(.55f);
            var directory = Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(directory))
            {
                render.Layer();
                Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame { state = "GearSweep",
                    crop = new Rect(0, 0, render.Resolution.x, render.Resolution.y) }, directory, null);
            }
        }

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
                binder.ConfigureGearCards(Cards.TemplateIcon);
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
