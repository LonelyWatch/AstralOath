#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Common;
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
    public sealed class GearBagTests
    {
        // Offline snapshots exercise the real bag tab and selected item, including the binder's art wiring.
        [UnityTest, Timeout(60000)]
        public IEnumerator DungeonGearKeepsItsArtworkInTheBagAndDetails()
        {
            var items = new[]
            {
                Item("CardA", 85, "weapon", "speed", "epic", "attack", 100),
                Item("CardB", 85, "ring", "critical", "heroic", "effectivenessBp", 1200),
                Item("CardC", 78, "boots", "critical", "rare", "speed", 8),
                Item("CardD", 75, "necklace", "speed", "good", "critDamageBp", 1300),
                Item("CardE", 70, "helmet", "speed", "heroic", "health", 472),
                Item("CardF", 58, "armor", "critical", "normal", "defense", 45),
                Item("CardG", 44, "weapon", "critical", "good", "attack", 63),
                Item("CardH", 30, "ring", "speed", "rare", "resistanceBp", 600)
            };
            string[] icons = { "icon_eq_weapon_bone006", "icon_eq_ring_bone106",
                "icon_eq_boot_alchemi_001", "icon_eq_neck_alchemi_001", "icon_eq_helm_bone005",
                "icon_eq_armor_complete005", "icon_eq_weapon_complete004", "icon_eq_ring_complete003" };

            using var render = new AnchorRenderScope(new Vector2Int(2464, 1200));
            using var scope = new BindingScope(default);
            using var api = new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"),
                _ => throw new InvalidOperationException("Unexpected request in offline test"), scope.Token);
            const string home = "Assets/Game/Modules/Home/";
            var root = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>(home + "Res/Prefab/HeroInventory.prefab"),
                render.Root.transform, false);
            var art = Assets.LoadAssetAtPath<HomeHeroArt>(home + "Configs/HomeHeroArt.asset");
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(view, new object[] { root });
            var binder = new HeroInventoryBinder(view, art, Art.Open(scope), SummonClarityTests.Chinese(),
                _ => throw new InvalidOperationException("Unexpected hero fetch"), () => Task.CompletedTask, equipmentApi: api);
            var hero = new HeroInventoryItem { instanceId = "BagHero", templateId = "c1001", level = 1, stars = 3 };
            var load = binder.OpenAsync(false, scope,
                new HeroInventorySnapshot { heroes = new[] { hero }, used = 1, capacity = 1000 }, null,
                new EquipmentInventorySnapshot { version = 1, used = items.Length, capacity = 500, items = items,
                    materials = new EquipmentEnhancementBalances() });
            while (!load.IsCompleted) yield return null;
            load.GetAwaiter().GetResult();
            var page = root.GetComponent<BindingMap>();
            var browser = page.Require<BindingMap>("gearBrowser");
            var pane = browser.Require<BindingMap>("bagPane");
            page.Require<GameButton>("tabEquipment").onClick.Invoke();
            yield return null;
            yield return null;
            Capture(render, "GearWeapon");
            var detail = pane.Require<BindingMap>("thumbnail").Require<Image>("icon");
            var first = detail.sprite;
            var content = pane.Require<ScrollRect>("items").content;
            var cards = content.GetComponentsInChildren<BindingMap>()
                .Where(map => map.transform.parent == content).ToDictionary(map => map.name);
            Assert.That(cards.Count, Is.EqualTo(items.Length));
            cards[NodeLabel.Format(items[1].instanceId)].Require<GameButton>("select").onClick.Invoke();
            yield return null;
            Capture(render, "GearRing");

            Assert.That(pane.gameObject.activeInHierarchy && detail.isActiveAndEnabled, Is.True);
            Assert.That(first.name, Is.EqualTo(icons[0]));
            Assert.That(detail.sprite.name, Is.EqualTo(icons[1]));
            for (int i = 0; i < items.Length; ++i)
            {
                var item = items[i];
                var card = cards[NodeLabel.Format(item.instanceId)];
                Assert.That(card.Require<Image>("icon").sprite.name, Is.EqualTo(icons[i]), item.templateId);
                Assert.That(card.Require<Image>("gradeFrame").sprite,
                    Is.SameAs(browser.Require<Image>("grade_" + item.grade).sprite), item.templateId);
                Assert.That(card.Require<Image>("setIcon").sprite,
                    Is.SameAs(browser.Require<Image>("set_" + item.setId).sprite), item.templateId);
            }
        }

        private static EquipmentInventoryItem Item(string id, int level, string slot, string set, string grade, string main, int value)
        {
            var stats = new[]
            {
                new EquipmentStatValue { kind = "healthPct", value = 500 },
                new EquipmentStatValue { kind = "attackPct", value = 500 },
                new EquipmentStatValue { kind = "critChanceBp", value = 400 },
                new EquipmentStatValue { kind = "speed", value = 3 }
            };
            int count = Array.IndexOf(new[] { "normal", "good", "rare", "heroic", "epic" }, grade);
            return new EquipmentInventoryItem
            {
                instanceId = id, templateId = $"dungeon_{level}_{grade}_{slot}_{set}",
                slot = slot, setId = set, itemLevel = level, grade = grade,
                mainStat = new EquipmentStatValue { kind = main, value = value }, substats = stats.Take(count).ToArray()
            };
        }

        private static void Capture(AnchorRenderScope render, string state)
        {
            render.Layer();
            Canvas.ForceUpdateCanvases();
            string directory = Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_CAPTURE_DIR");
            if (string.IsNullOrEmpty(directory)) return;
            render.Capture(new AnchorRenderScope.Frame { state = state,
                crop = new Rect(0, 0, render.Resolution.x, render.Resolution.y) }, directory, null);
        }
    }
}
#endif
