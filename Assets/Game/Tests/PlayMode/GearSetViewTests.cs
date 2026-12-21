#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Assets = global::AstralOath.Editor.NameAssetDb;
using Art = global::AstralOath.Editor.TestCharacterArt;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GearSetViewTests
    {
        const string Home = "Assets/Game/Modules/Home/";
        static readonly string[] Sets = ("attack health defense critical hit resistance speed destruction lifesteal counter unity immunity " +
            "rage revenge injury penetration protection torrent revenant riposte opener chase weak might").Split(' ');
        static HomeHeroArt ArtData => Assets.LoadAssetAtPath<HomeHeroArt>(Home + "Configs/HomeHeroArt.asset");
        static GameObject Inventory => Assets.LoadAssetAtPath<GameObject>(Home + "Res/Prefab/HeroInventory.prefab");
        static EquipmentInventoryItem Item(string id, string slot = "weapon", string wearer = null) => new EquipmentInventoryItem
        {
            instanceId = id + slot, templateId = $"dungeon_85_epic_{slot}_{id}",
            setId = id, slot = slot, grade = "epic", itemLevel = 85, equippedHeroId = wearer,
            mainStat = new EquipmentStatValue { kind = "attack", value = 100 },
            substats = Array.Empty<EquipmentStatValue>()
        };

        [Test]
        public void ForgeRosterAndRewardSetNamesMatchTheEquipmentDescription()
        {
            var locale = SummonClarityTests.Chinese();
            foreach (string id in Sets)
            {
                string name = SingleSlotEquipmentBinder.ResolveSetName(locale, id);
                Assert.That(name, Does.EndWith("套装"), id);
                Assert.That(locale.Resolve("arena.draft.filter.set." + id), Is.EqualTo(name), id);
                Assert.That(locale.Resolve("home.gear." + id + "Set"), Is.EqualTo(name), id);
                Assert.That(locale.Resolve("home.gear." + id + "SetEffect"), Does.EndWith("。"), id);
            }
        }

        [Test]
        public void CatalogUsesASeparatedScoreAndPreservesRewardAndWornLayouts()
        {
            var browser = Inventory.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            var preview = Object.Instantiate(browser.Require<BindingMap>("singleSlot"));
            var locale = SummonClarityTests.Chinese();
            var column = preview.Require<BindingMap>("popupItem");
            var item = Item("speed", "helmet");
            item.mainStat = new EquipmentStatValue {kind="health", value=553};
            item.substats = new[] {new EquipmentStatValue {kind="speed",value=5}};
            try
            {
                foreach (var id in new[] { "", "Reward", "" })
                {
                    item.instanceId = id;
                    SingleSlotEquipmentBinder.ShowPreview(preview, browser, locale, item, ArtData.gearCards);
                    var detail = column.Require<GameObject>("detail").transform;
                    var rule = detail.Find("ScoreRule");
                    Assert.That(rule, Is.Not.Null);
                    Assert.That(rule.gameObject.activeSelf, Is.EqualTo(id.Length == 0));
                    Assert.That(rule.GetComponent<Image>().raycastTarget, Is.False);
                    Assert.That(rule.GetComponent<Image>().type, Is.EqualTo(Image.Type.Sliced));
                    Assert.That(detail.Find("SetBand").gameObject.activeSelf, Is.EqualTo(id.Length != 0));
                    Assert.That(column.Require<GameText>("set").text.Contains("(0/4)"), Is.EqualTo(id.Length != 0));
                    Assert.That(detail.Cast<Transform>().Count(child => child.name == "SetEffect"), Is.EqualTo(1));
                    Assert.That(preview.Require<Image>("popupPlate").material.name, Is.EqualTo("ReferenceBackdrop"));
                }
            }
            finally { Object.DestroyImmediate(preview.gameObject); }
        }

        [Test]
        public void AwardedEquipmentShowsDistinctSetEmblemsAndTheActualPieceRequirement()
        {
            var browser = Inventory.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            var preview = Object.Instantiate(browser.Require<BindingMap>("singleSlot"));
            var locale = SummonClarityTests.Chinese();
            var detail = preview.Require<BindingMap>("popupItem");
            var icons = new System.Collections.Generic.HashSet<Sprite>();
            try
            {
                foreach (string id in Sets)
                {
                    SingleSlotEquipmentBinder.ShowPreview(preview, browser, locale, Item(id), ArtData.gearCards);
                    var image = detail.Require<Image>("setIcon");
                    Assert.That(image.enabled && image.sprite && icons.Add(image.sprite), Is.True, id);
                    var card = detail.Require<BindingMap>("card");
                    Assert.That(card.Require<Image>("setIcon").sprite, Is.SameAs(image.sprite), id);
                    Assert.That(card.Require<Image>("icon").sprite, Is.Not.Null, id);
                    int required = id is "attack" or "speed" or "destruction" or "lifesteal" or "counter" or "rage"
                        or "revenge" or "injury" or "protection" or "revenant" or "riposte" or "opener" or "weak" ? 4 : 2;
                    Assert.That(detail.Require<GameText>("set").text, Does.Contain($"(0/{required})"), id);
                }
            }
            finally { Object.DestroyImmediate(preview.gameObject); }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator OwnedHeroesAndManagementSupportTheWholeSetList()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2464, 1200));
            using var scope = new BindingScope(default);
            using var api = new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"),
                _ => throw new InvalidOperationException("Unexpected network request"), scope.Token);
            var root = Object.Instantiate(Inventory, render.Root.transform, false);
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(view, new object[] {root});
            var locale = SummonClarityTests.Chinese();
            var binder = new HeroInventoryBinder(view, ArtData, Art.Open(scope), locale,
                _ => throw new InvalidOperationException("Unexpected hero request"), () => Task.CompletedTask, equipmentApi: api);
            var hero = new HeroInventoryItem { instanceId = "Wearing", templateId = "c1001", level = 1, stars = 3 };
            var other = new HeroInventoryItem { instanceId = "Empty", templateId = "c1001", level = 1, stars = 3 };
            var items = new[] { Item("might", "ring", hero.instanceId), Item("might", "necklace", hero.instanceId),
                Item("opener"), Item("protection"), Item("speed") };
            var load = binder.OpenAsync(true, scope,
                new HeroInventorySnapshot { heroes = new[] { hero, other }, used = 2, capacity = 1000 }, null,
                new EquipmentInventorySnapshot { version = 1, used = items.Length, capacity = 500, items = items,
                    materials = new EquipmentEnhancementBalances() });
            while (!load.IsCompleted) yield return null;
            load.GetAwaiter().GetResult();
            var page = root.GetComponent<BindingMap>();
            var filter = page.Require<BindingMap>("rosterTools").Require<GameObject>("filters").GetComponent<BindingMap>();
            page.Require<GameButton>("rosterFilterButton").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            filter.Require<GameButton>("chooseSet").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            var options = Choices(filter.gameObject);
            ScrollBottom(filter.Require<GameObject>("sets"));
            yield return null;
            Capture(render, "GearRosterSets");
            options["might"].onClick.Invoke();
            yield return null;
            Assert.That(page.Require<GameText>("heroSetLabel0").text, Is.EqualTo("全力套装"));
            Assert.That(page.Require<Image>("heroSetIcon0").overrideSprite, Is.Not.Null);
            var rows = page.Require<ScrollRect>("rosterScroll").content;
            Assert.That(rows.GetComponentsInChildren<BindingMap>().Count(map => map.transform.parent == rows), Is.EqualTo(1));
            page.Require<GameButton>("rosterFilterButton").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            page.Require<GameButton>("gearManage").onClick.Invoke();
            var browser = page.Require<BindingMap>("gearBrowser");
            browser.Require<GameButton>("manageSetFilter").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            var dropdown = Choices(browser.gameObject);
            ScrollBottom(dropdown["opener"].GetComponentInParent<ScrollRect>().gameObject);
            yield return null;
            Capture(render, "GearManagerSets");
            var header = (RectTransform)browser.GetComponentsInChildren<GameButton>()
                .Single(button => button.name == NodeLabel.Format("Set all")).transform;
            var contents = (RectTransform)header.parent; // Excludes the frame's transparent outer shadow.
            Assert.That(contents.rect.Contains(contents.InverseTransformPoint(header.TransformPoint(header.rect.max))), Is.True);
            Assert.That(contents.rect.Contains(contents.InverseTransformPoint(header.TransformPoint(header.rect.min))), Is.True);
            dropdown["opener"].onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(browser.Require<GameText>("manageSetFilterLabel").text, Is.EqualTo("开战套装"));
            var content = browser.Require<ScrollRect>("items").content;
            var card = content.GetComponentsInChildren<BindingMap>().Single(map => map.transform.parent == content);
            card.Require<GameButton>("select").onClick.Invoke();
            yield return null;
            Assert.That(browser.Require<GameText>("manageSet").text, Is.EqualTo("开战套装 (1/4)"));
            Assert.That(browser.Require<GameText>("manageSetEffect").text, Does.Contain("技能冷却时间重置"));
            Capture(render, "GearManagerPreview");
        }

        [UnityTest]
        public IEnumerator SharedFormationFiltersWornSetsIncludingTheLastRow()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2464, 1200));
            using var scope = new BindingScope(default);
            var windows = new WindowCoordinator(scope.Token);
            scope.Add(windows.Dispose);
            windows.ShowPageAsync(_ => Task.CompletedTask).GetAwaiter().GetResult();
            var host = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/TeamFormation.prefab"),
                render.Root.transform, false);
            host.SetActive(true);
            var ui = host.GetComponent<BindingMap>();
            var filter = ui.Require<BindingMap>("filters");
            for (var p = filter.transform.parent; p && p != host.transform; p = p.parent)
                p.gameObject.SetActive(true);
            var roster = FormationPresenter.BindFilter(ui, null, SummonClarityTests.Chinese(), windows, scope, () => { },
                controls => controls.ConfigureSets(EquipmentSets.Ids, ArtData.gearCards.SetIcon));
            var heroes = Sets.Select(id => new FormationHero { instanceId = id, templateId = "c1001", level = 1,
                stars = 3, activeSets = new[] { id } }).ToArray();
            Assert.That(roster.Apply(heroes).Count(), Is.EqualTo(24));
            ui.Require<GameButton>("sort").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            filter.Require<GameButton>("chooseSet").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            var buttons = Choices(filter.gameObject);
            foreach (var id in Sets)
            {
                buttons[id].onClick.Invoke();
                Assert.That(roster.Apply(heroes).Single().instanceId, Is.EqualTo(id));
                buttons[id].onClick.Invoke();
                Assert.That(roster.Apply(heroes).Count(), Is.EqualTo(24));
            }
        }

        static System.Collections.Generic.Dictionary<string, GameButton> Choices(GameObject panel)
        {
            var buttons = panel.GetComponentsInChildren<GameButton>()
                .Where(b => b.interactable && b.transform.Find(NodeLabel.Path("Set icon"))).ToArray();
            Assert.That(buttons, Has.Length.EqualTo(24));
            return Sets.ToDictionary(id => id, id => buttons.Single(button => button.name == NodeLabel.Format("Set " + id)));
        }

        static void ScrollBottom(GameObject panel)
        {
            Canvas.ForceUpdateCanvases();
            panel.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition = 0;
        }

        static void Capture(AnchorRenderScope render, string state)
        {
            string directory = Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_CAPTURE_DIR");
            if (string.IsNullOrEmpty(directory)) return;
            render.Layer();
            Canvas.ForceUpdateCanvases();
            render.Capture(new AnchorRenderScope.Frame { state = state,
                crop = new Rect(0, 0, render.Resolution.x, render.Resolution.y) }, directory, null);
        }
    }
}
#endif
