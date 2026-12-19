using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Tests
{
    // Tests the real preview method against real BattleMatch snapshots. No HUD,
    // network, input, graphics or button rendering is created or claimed here.
    public sealed class PreviewSkillTests
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private BattleCatalogData catalog;

        [SetUp]
        public void ReadTheGeneratedPolicyCatalog()
        {
            string path = Path.Combine(Application.dataPath, "Game/Modules/BattleScene/Configs/BattleCatalog.json");
            catalog = JsonConvert.DeserializeObject<BattleCatalogData>(File.ReadAllText(path));
            Assert.That(catalog, Is.Not.Null);
            foreach (string id in new[] { "c2021.s3", "c1024.s2", "c2031.s2", "c3062.s3" })
                Assert.That(catalog.skills.Single(row => row.id == id).target, Is.EqualTo("one_other_ally"),
                    "The final source catalog must be present before the preview RED run.");
        }

        [Test]
        public void DuplicateSkillIconsKeepFirstSpriteAndSubsequentDistinctKeys()
        {
            const string root = "Assets/Game/Modules/CharacterPresentation/Res/";
            var hero = AssetDatabase.LoadAssetAtPath<Sprite>(root + "Characters/C3052/Ui/Skills/SkM0003I.png");
            var monster = AssetDatabase.LoadAssetAtPath<Sprite>(root + "Monsters/Ui/Skill/SkM0003I.png");
            var other = AssetDatabase.LoadAssetAtPath<Sprite>(root + "Monsters/Ui/Skill/SkM0003D.png");
            Assert.That(hero, Is.Not.Null);
            Assert.That(monster, Is.Not.Null.And.Not.SameAs(hero));
            Assert.That(other, Is.Not.Null);
            Assert.That(SourceAssetKey.Of(hero), Is.EqualTo(SourceAssetKey.Of(monster)));

            var index = BattleType("BattleSimulationPreview").GetMethod("IndexSprites", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(index, Is.Not.Null);
            foreach (var icons in new[] { new[] { hero, monster, other }, new[] { monster, hero, other } })
            {
                var lookup = (Dictionary<string, Sprite>)index.Invoke(null, new object[] { icons });
                Assert.That(lookup.Count, Is.EqualTo(2));
                Assert.That(lookup[SourceAssetKey.Of(hero)], Is.SameAs(icons[0]));
                Assert.That(lookup[SourceAssetKey.Of(other)], Is.SameAs(other));
            }
        }

        public static IEnumerable<TestCaseData> OtherAllyCases()
        {
            var ids = new[] { "c2021.s3", "c1024.s2", "c2031.s2", "c3062.s3" };
            foreach (string id in ids)
            foreach (bool online in new[] { false, true })
            foreach (string party in new[] { "alive", "ko", "absent" })
                yield return new TestCaseData(id, online, party);
        }

        [TestCaseSource(nameof(OtherAllyCases))]
        public void ActualPreviewRequiresALivingOtherAlly(string skillId, bool online, string party)
        {
            string heroId = skillId.Split('.')[0];
            var match = MakeMatch(heroId, party);
            var owner = MakePreview(match, online);
            bool actual = InvokePreview(owner, catalog.skills.Single(row => row.id == skillId));
            Assert.That(actual, Is.EqualTo(party == "alive"),
                "Actual CanPreviewSkill, mode=" + (online ? "online" : "local") + ", party=" + party);
            Assert.That(match.Snapshot.LastCommandSequence, Is.EqualTo(0UL));
        }

        [TestCase(false, "alive")]
        [TestCase(false, "ko")]
        [TestCase(false, "absent")]
        [TestCase(true, "alive")]
        [TestCase(true, "ko")]
        [TestCase(true, "absent")]
        public void OrdinaryOneAllySelfSupportRemainsAvailable(bool online, string party)
        {
            var match = MakeMatch("c4041", party);
            var skill = catalog.skills.Single(row => row.id == "c4041.s2");
            Assert.That(skill.target, Is.EqualTo("one_ally"));
            Assert.That(new BattleAiPolicy(catalog).CanSelectTarget(match.Snapshot, skill.id, "hero"), Is.True);
            Assert.That(InvokePreview(MakePreview(match, online), skill), Is.True);
        }

        private BattleMatch MakeMatch(string heroId, string party)
        {
            var units = new List<BattleUnit> {
                Unit("hero", heroId, BattleSide.Ally, 1, 501),
                Unit("enemy", "c1001", BattleSide.Enemy, 1, 1)
            };
            if (party != "absent")
            {
                var ally = Unit("ally", "c1001", BattleSide.Ally, 2, 1);
                if (party == "ko") ally.ApplyDamage(ally.CurrentHealth);
                units.Add(ally);
            }
            var match = new BattleMatch("preview-policy", BattlePreviewFactory.RulesVersion, 17,
                new BattleFormation(units), new BattleSkillResolver(catalog, randomDualChanceBp: 0),
                new BattleFlowRules(openingReadinessMaxBp: 0, initialAllySoul: 50, mode: BattleMode.Pvp));
            Assert.That(match.Snapshot.CurrentActorId, Is.EqualTo("hero"));
            return match;
        }

        private BattleUnit Unit(string instance, string heroId, BattleSide side, int slot, int speed)
        {
            var row = catalog.heroes.Single(hero => hero.id == heroId);
            var form = new BattleUnitForm(row.variant, heroId,
                catalog.skills.Where(skill => skill.heroId == heroId && !skill.hidden).OrderBy(skill => skill.slot)
                    .Select(skill => skill.id));
            var definition = new HeroDefinition(heroId, row.nameKey, (BattleElement)Enum.Parse(typeof(BattleElement), row.element, true),
                row.heroClass, row.zodiac, form, new HeroGrowthPreset("preview-fixture", 3, 60000, 3463204, 60000, speed * 1000),
                Enumerable.Range(1, 6).Select(i => new HeroAwakeningStep(i, 0, 0)));
            return BattleUnit.CreateHero(instance, definition, new BattleSlot(side, slot), 60, 6, 0);
        }

        private object MakePreview(BattleMatch match, bool online)
        {
            Type previewType = BattleType("BattleSimulationPreview");
            var owner = FormatterServices.GetUninitializedObject(previewType);
            Set(owner, "match", match);
            Set(owner, "ai", new BattleAiPolicy(catalog));
            Set(owner, "useSoulBurn", false);
            if (online)
            {
                // Only the session's snapshot property is used. No constructor,
                // HTTP client, polling, scene or lifetime service is started.
                Type sessionType = BattleType("BattleOnlineSession");
                var session = FormatterServices.GetUninitializedObject(sessionType);
                var snapshot = sessionType.GetProperty("Snapshot", Instance);
                Assert.That(snapshot, Is.Not.Null);
                var setter = snapshot.GetSetMethod(true);
                Assert.That(setter, Is.Not.Null);
                setter.Invoke(session, new object[] { match.Snapshot });
                Set(owner, "online", session);
            }
            Assert.That(previewType.GetProperty("Snapshot", Instance).GetValue(owner), Is.SameAs(match.Snapshot));
            return owner;
        }

        private static bool InvokePreview(object owner, BattleCatalogData.SkillRow skill)
        {
            var method = owner.GetType().GetMethod("CanPreviewSkill", Instance);
            Assert.That(method, Is.Not.Null);
            return (bool)method.Invoke(owner, new object[] { skill });
        }

        private static void Set(object owner, string name, object value)
        {
            var field = owner.GetType().GetField(name, Instance);
            Assert.That(field, Is.Not.Null, "Missing actual preview field " + name);
            field.SetValue(owner, value);
        }

        private static Type BattleType(string name) =>
            Type.GetType("AstralOath.Client.BattleScene." + name + ", AstralOath.Client.BattleScene", true);
    }
}
