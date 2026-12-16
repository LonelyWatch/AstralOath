using System;
using System.IO;
using AstralOath.Editor;
using Newtonsoft.Json.Linq;
using UnityEditor.U2D;
using UnityEngine.U2D;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class GearCardArtTests
    {
        [Test]
        public void AllSupportedDropsAndLegacyForgeResolveTheirAuthoredSprite()
        {
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var cards = art.gearCards;
            Assert.That(cards, Is.Not.Null, "The home art loaded by the inventory must carry the equipment registry.");
            var distinct = new System.Collections.Generic.HashSet<Sprite>();
            var series = new[] { "complete003", "complete004", "complete005", "bone005", "alchemi_001", "alchemi_001", "bone006", "bone007" };
            var keys = new[] { "weapon", "helm", "armor", "boot", "neck", "ring" };
            var slots = new[] { "weapon", "helmet", "armor", "boots", "necklace", "ring" };
            var levels = new[] { 30, 44, 58, 70, 75, 78, 85, 90 };
            for (int i = 0; i < levels.Length; ++i)
            for (int s = 0; s < slots.Length; ++s)
            foreach (string grade in new[] { "normal", "good", "rare", "heroic", "epic" })
            foreach (string set in new[] { "critical", "speed" })
            {
                var item = new EquipmentInventoryItem { slot = slots[s], grade = grade, itemLevel = levels[i], setId = set,
                    templateId = "gm_forge_" + slots[s] };
                var sprite = cards.Icon(item);
                distinct.Add(sprite);
                string suffix = keys[s] == "ring" ? series[i].Replace("bone0", "bone1") : series[i];
                Assert.That(sprite, Is.Not.Null, levels[i] + "/" + slots[s]);
                Assert.That(sprite.name, Is.EqualTo("icon_eq_" + keys[s] + "_" + suffix));
                Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(84f, 84f)));
            }
            Assert.That(distinct.Count, Is.EqualTo(42));
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>("Assets/Game/Modules/Home/Res/Atlas/Equipment.spriteatlasv2");
            SpriteAtlasUtility.PackAtlases(new[] { atlas }, EditorUserBuildSettings.activeBuildTarget);
            foreach (var icon in distinct)
                Assert.That(atlas.CanBindTo(icon), Is.True, icon.name);
        }

        [Test]
        public void SpecificTemplateWinsOverACombinationWithoutChangingOtherGrants()
        {
            var table = JObject.Parse(File.ReadAllText(GearCardImporter.PathName));
            var stock = AssetDatabase.LoadAssetAtPath<GearCardArt>(GearCardImporter.PathName);
            var variant = stock.TemplateIcon("training_speed_weapon");
            var custom = stock.TemplateIcon("training_critical_weapon");
            var normal = AssetDatabase.LoadAssetAtPath<Sprite>(GearCardImporter.Folder + "IconEqWeaponArena026.png");
            var cards = ScriptableObject.CreateInstance<GearCardArt>();
            var item = new EquipmentInventoryItem { slot = "weapon", grade = "epic", setId = "speed", itemLevel = 88 };
            try
            {
                Assert.That(stock.Icon(item), Is.Null, "88 is not a generic drop tier.");
                var rule = new JObject { ["slot"] = "weapon", ["grade"] = "epic", ["setId"] = "speed",
                    ["level"] = 88, ["icon"] = "Custom", ["templateId"] = "event_weapon_88" };
                var templates = (JArray)table["templates"];
                templates.Add(rule);
                var other = (JObject)rule.DeepClone();
                other["templateId"] = "event_alternate_88";
                other["icon"] = "Variant";
                templates.Add(other);
                var overrides = (JArray)table["overrides"];
                var replacement = (JObject)other.DeepClone();
                replacement.Remove("templateId");
                replacement["level"] = 85;
                overrides.Add(replacement);
                Sprite Resolve(string key) => key == "Custom" ? custom : key == "Variant" ? variant : normal;
                cards.SetEntries(GearCardImporter.Compile(table, Resolve));
                Assert.That(cards.Icon(item), Is.Null);
                item.templateId = "event_weapon_88";
                Assert.That(cards.TemplateIcon(item.templateId), Is.SameAs(custom));
                Assert.That(cards.Icon(item), Is.SameAs(custom));
                item.templateId = "event_alternate_88";
                Assert.That(cards.Icon(item), Is.SameAs(variant));
                item.slot = "ring";
                Assert.That(cards.Icon(item), Is.Null);
                item.slot = "weapon"; item.itemLevel = 85; item.templateId = "gm_forge_weapon";
                Assert.That(cards.Icon(item), Is.SameAs(variant));
                item.setId = "critical";
                Assert.That(cards.Icon(item), Is.SameAs(normal));
                item.setId = "speed"; item.grade = "heroic";
                Assert.That(cards.Icon(item), Is.SameAs(normal));
                item.grade = "epic"; item.templateId = "event_weapon_88";
                rule["level"] = 85;
                cards.SetEntries(GearCardImporter.Compile(table, Resolve));
                Assert.That(cards.Icon(item), Is.SameAs(custom));
                templates.Add(rule.DeepClone());
                Assert.Throws<InvalidDataException>(() => GearCardImporter.Compile(table, Resolve));
                templates.Last.Remove();
                overrides.Add(replacement.DeepClone());
                Assert.Throws<InvalidDataException>(() => GearCardImporter.Compile(table, Resolve));
            }
            finally { UnityEngine.Object.DestroyImmediate(cards); }
        }
    }
}
