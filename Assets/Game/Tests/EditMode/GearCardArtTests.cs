using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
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
        // 无参数，返回 void。逐个验证管理页可选图标按部位解析，强化、重铸及缺图回退均不改变普通掉落映射。
        [Test]
        public void MailGearUsesOnlyRegisteredSlotArtAndKeepsItAfterReforge()
        {
            var table = JObject.Parse(File.ReadAllText(GearCardImporter.PathName));
            var cards = AssetDatabase.LoadAssetAtPath<GearCardArt>(GearCardImporter.PathName);
            var embedded = AssetDatabase.LoadAllAssetsAtPath(GearCardImporter.PathName).OfType<Sprite>()
                .ToDictionary(sprite => sprite.name);
            var source = GearCardImporter.Compile(table, key => embedded.TryGetValue(key, out var sprite)
                ? sprite : AssetDatabase.LoadAssetAtPath<Sprite>(GearCardImporter.Folder + key + ".png"));
            // Unity 可为相同子资源重新创建托管包装。核对序列化引用的 GUID 和文件内 ID，不能仅比较同名图。
            static (string guid, long id) AssetId(Sprite sprite)
            {
                Assert.That(sprite, Is.Not.Null);
                Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out string guid, out long id), Is.True);
                return (guid, id);
            }
            var checkedIcons = new HashSet<(string, long)>();
            foreach (var row in source.GroupBy(entry => (entry.slot, entry.sprite)).Select(group => group.First()))
            {
                string path = AssetDatabase.GetAssetPath(row.sprite);
                string key = path == GearCardImporter.PathName ? row.sprite.name : Path.GetFileNameWithoutExtension(path);
                var data = new JObject
                {
                    ["templateId"] = "mail_0123456789abcdef0123456789abcdef", ["slot"] = row.slot,
                    ["setId"] = "speed", ["grade"] = "epic", ["itemLevel"] = 85, ["displayIcon"] = key
                };
                var item = JsonUtility.FromJson<EquipmentInventoryItem>(data.ToString());
                Assert.That(AssetId(cards.Icon(item)), Is.EqualTo(AssetId(row.sprite)), key);
                checkedIcons.Add(AssetId(row.sprite));
                item.enhanceLevel = 15;
                item.itemLevel = 90;
                Assert.That(AssetId(cards.Icon(item)), Is.EqualTo(AssetId(row.sprite)), key);
            }
            Assert.That(checkedIcons.Count, Is.EqualTo(134));
            var ordinary = new EquipmentInventoryItem { slot = "weapon", setId = "speed", grade = "epic", itemLevel = 85 };
            var expected = cards.Icon(ordinary);
            foreach (var invalid in new[] { "missing", "IconEqBootArena026" })
            {
                var item = JsonUtility.FromJson<EquipmentInventoryItem>(JsonUtility.ToJson(ordinary));
                JsonUtility.FromJsonOverwrite("{\"templateId\":\"mail_0123456789abcdef0123456789abcdef\",\"displayIcon\":\"" + invalid + "\"}", item);
                Assert.That(cards.Icon(item), Is.SameAs(expected), invalid);
            }
        }

        [Test]
        public void EquipmentLevelFontAlsoContainsTheRequiredTextMeshProUnderline()
        {
            var card = NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/EquipmentItemCard.prefab");
            var font = card.GetComponent<Client.Common.BindingMap>().Require<Client.Common.GameText>("level").font;
            foreach (var glyph in "0123456789_")
                Assert.That(font.HasCharacter(glyph), Is.True, glyph.ToString());
        }

        [Test]
        public void EveryWearableSetHasItsOwnBadgeAndEveryDropIsMapped()
        {
            var table = JObject.Parse(File.ReadAllText(GearCardImporter.PathName));
            var ids = table["sets"].ToObject<string[]>();
            CollectionAssert.AreEqual(AstralOath.Shared.Battle.EquipmentSets.Ids, ids);
            var cards = AssetDatabase.LoadAssetAtPath<GearCardArt>(GearCardImporter.PathName);
            var distinct = new System.Collections.Generic.HashSet<Sprite>();
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(GearCardImporter.AtlasPath);
            SpriteAtlasUtility.PackAtlases(new[] { atlas }, EditorUserBuildSettings.activeBuildTarget);
            var badges = new System.Collections.Generic.HashSet<Sprite>();
            foreach (var id in ids)
            {
                var badge = cards.SetIcon(id);
                Assert.That(badge, Is.Not.Null, id);
                Assert.That(badge.name, Is.EqualTo((string)table["setIcons"][id]), id);
                Assert.That(badges.Add(badge), Is.True, id);
                if (id != "speed" && id != "critical") Assert.That(atlas.CanBindTo(badge), Is.True, id);
            }
            foreach (var id in ids)
            foreach (var level in new[] { 30, 44, 58, 70, 75, 78, 85, 90 })
            foreach (var slot in new[] { "weapon", "helmet", "armor", "boots", "necklace", "ring" })
            foreach (var grade in new[] { "normal", "good", "rare", "heroic", "epic" })
            {
                var icon = cards.Icon(new EquipmentInventoryItem { slot = slot, grade = grade, setId = id, itemLevel = level });
                Assert.That(icon, Is.Not.Null, $"{id}/{level}/{slot}/{grade}");
                distinct.Add(icon);
            }
            Assert.That(distinct.Count, Is.EqualTo(126));
            foreach (var icon in distinct) Assert.That(atlas.CanBindTo(icon), Is.True, icon.name);
            Assert.That(cards.SetIcon("dummy"), Is.Null);
        }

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
        }

        [TestCase("eah31w", "weapon", "IconEqWeaponArena026", "荣耀斗士战斧")]
        [TestCase("eah31h", "helmet", "IconEqHelmetArena026", "荣耀斗士头盔")]
        [TestCase("eah31a", "armor", "IconEqArmorArena026", "荣耀斗士胸甲")]
        [TestCase("eah31n", "necklace", "IconEqNeckArena026", "荣耀斗士颈甲")]
        [TestCase("eah31r", "ring", "IconEqRingArena026", "荣耀斗士拳套")]
        [TestCase("eah31b", "boots", "IconEqBootArena026", "荣耀斗士战靴")]
        public void ArenaSeasonGearKeepsItsArtAndTextWhenEquippedAndEnhanced(string id, string slot, string icon, string name)
        {
            var cards = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset").gearCards;
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(GearCardImporter.Folder + icon + ".png");
            var item = new EquipmentInventoryItem { templateId = id, slot = slot, grade = "epic", setId = "speed", itemLevel = 88 };
            Assert.That(sprite, Is.Not.Null);
            Assert.That(cards.TemplateIcon(id), Is.SameAs(sprite));
            Assert.That(cards.Icon(item), Is.SameAs(sprite));
            var textId = cards.TextId(item);
            Assert.That(textId, Is.Not.Null.And.Not.Empty);
            var key = "home.gear.item." + textId + ".";
            var locale = JObject.Parse(File.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"]
                .ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            Assert.That(locale[key + "name"], Is.EqualTo(name));
            Assert.That(locale[key + "description"], Does.Contain("逐风赛季"));
            item.equippedHeroId = "Hero";
            item.enhanceLevel = 15;
            Assert.That(cards.Icon(item), Is.SameAs(sprite));
            Assert.That(cards.TextId(item), Is.EqualTo(textId));
            item.templateId = "other_88";
            Assert.That(cards.Icon(item), Is.Null);
            Assert.That(cards.TextId(item), Is.Null);
        }

        [Test]
        public void EquipmentTextCoversRegisteredGroupsAndSupportsIndependentTemplateOverrides()
        {
            var table = JObject.Parse(File.ReadAllText(GearCardImporter.PathName));
            var locale = JObject.Parse(File.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"]
                .ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            var stock = AssetDatabase.LoadAssetAtPath<GearCardArt>(GearCardImporter.PathName);
            var item = new EquipmentInventoryItem { slot = "ring", grade = "epic", setId = "riposte", itemLevel = 85 };
            Assert.That(stock.TextId(item), Is.EqualTo("ecp6r"));
            var sprite = stock.Icon(item);
            var entries = GearCardImporter.Compile(table, _ => sprite);
            foreach (var row in entries.Where(row => row.templateId == null || row.textId != null))
            {
                var id = stock.TextId(new EquipmentInventoryItem { itemLevel = row.level, setId = row.setId,
                    grade = row.grade, slot = row.slot, templateId = row.templateId ?? "gm_forge_" + row.slot });
                Assert.That(id, Is.Not.Null.And.Not.Empty);
                Assert.That(id, Is.EqualTo(row.textId));
                foreach (string field in new[] { "name", "description" })
                    Assert.That(locale["home.gear.item." + id + "." + field], Is.Not.Null.And.Not.Empty, id);
            }

            var cards = ScriptableObject.CreateInstance<GearCardArt>();
            try
            {
                var rule = new JObject { ["level"] = 88, ["grade"] = "epic", ["setId"] = "riposte", ["slot"] = "ring",
                    ["templateId"] = "event_ring_88", ["icon"] = sprite.name, ["textId"] = "event_ring" };
                ((JArray)table["templates"]).Add(rule);
                var variant = (JObject)rule.DeepClone();
                variant.Remove("templateId");
                variant.Remove("icon");
                variant["level"] = 85;
                variant["textId"] = "rare_story";
                ((JArray)table["overrides"]).Add(variant);
                cards.SetEntries(GearCardImporter.Compile(table, _ => sprite));
                item.templateId = "event_ring_88";
                Assert.That(cards.TextId(item), Is.EqualTo("rare_story"), "An 88 template must not leak into an 85 drop");
                Assert.That(cards.Icon(item), Is.SameAs(sprite));
                item.grade = "heroic";
                Assert.That(cards.TextId(item), Is.EqualTo("ecp6r"));
                item.grade = "epic";
                item.itemLevel = 88;
                Assert.That(cards.TextId(item), Is.EqualTo("event_ring"));
                item.slot = "weapon";
                Assert.That(cards.TextId(item), Is.Null);
                rule["textId"] = "../invalid";
                Assert.Throws<InvalidDataException>(() => GearCardImporter.Compile(table, _ => sprite));
            }
            finally { UnityEngine.Object.DestroyImmediate(cards); }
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
