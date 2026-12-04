using File = global::AstralOath.Editor.NameFiles;
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class BattleInspectionContentTests
    {
        private const string Catalog = "Assets/Game/Modules/BattleScene/Configs/battle-catalog.json";

        [Test]
        public void EverySkillAndVisibleStatusHasReadableChineseInspectionCopy()
        {
            var catalog = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(Catalog));
            Assert.That(catalog.skills, Is.Not.Empty);
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleInspectionContent, AstralOath.Client.BattleScene", true);
            var content = Activator.CreateInstance(type, catalog);
            const BindingFlags member = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            string Read(string method, object value) => (string)type.GetMethod(method, member)
                .Invoke(content, new[] { value });
            foreach (var skill in catalog.skills)
            {
                string description = Read("SkillDescription", skill);
                Assert.That(description, Does.Match("[\\u4e00-\\u9fff]"), skill.id);
                string burn = Read("SkillBurnDescription", skill);
                if (skill.soulBurnCost > 0)
                    Assert.That(burn, Does.Match("[\\u4e00-\\u9fff]"), skill.id);
                else
                    Assert.That(burn, Is.Empty, skill.id);
            }
            var statusArt = type.Assembly.GetType("AstralOath.Client.BattleScene.BattleStatusArt", true);
            var isDisplayed = (Func<BattleStatusKind, bool>)statusArt
                .GetMethod("IsDisplayed", BindingFlags.Static | BindingFlags.NonPublic)
                .CreateDelegate(typeof(Func<BattleStatusKind, bool>));
            Assert.That(isDisplayed(BattleStatusKind.AttackGrowth), Is.False,
                "Luluca's permanent attack increase is a hidden passive.");
            var otherHiddenKinds = new[] { BattleStatusKind.CriticalCharge, BattleStatusKind.DeathGrowth,
                BattleStatusKind.DefenseGrowth, BattleStatusKind.GuardHitCount };
            foreach (var kind in otherHiddenKinds)
                Assert.That(isDisplayed(kind), Is.False, kind + " is an intrinsic passive state, not a public status icon.");
            foreach (BattleStatusKind kind in Enum.GetValues(typeof(BattleStatusKind)))
            {
                if (kind == BattleStatusKind.AttackGrowth || otherHiddenKinds.Contains(kind)) continue;
                Assert.That(isDisplayed(kind), Is.True, kind.ToString());
                Assert.That(Read("StatusName", kind), Does.Match("[\\u4e00-\\u9fff]"), kind.ToString());
                Assert.That(Read("StatusDescription", kind), Does.Match("[\\u4e00-\\u9fff]"), kind.ToString());
            }

            IEnumerable<(string Title, string Description, BattleStatusKind? Status)> Related(string id) =>
                (IEnumerable<(string,string,BattleStatusKind?)>)type.GetMethod("SkillAuxiliaryEffects", member)
                    .Invoke(content, new object[] { Array.Find(catalog.skills, skill => skill.id == id) });
            (string Title, string Description, BattleStatusKind? Status) Auxiliary(string id) => Related(id).First();
            Assert.That(Related("c1001.s1"), Is.Empty);
            Assert.That(Related("c1024.s3").Select(e=>e.Title), Is.EqualTo(new[]{"无法强化","防御力降低"}));
            Assert.That(Auxiliary("c1001.s2").Title, Is.EqualTo("夹攻"));
            var defense = Auxiliary("c1001.s3");
            Assert.That(defense.Title, Is.EqualTo(Read("StatusName", BattleStatusKind.DefenseUp)));
            Assert.That(defense.Description, Is.EqualTo("防御力提升60%。"));
            Assert.That(Auxiliary("c1005.s3").Description, Is.EqualTo("攻击力提升50%。"));
            Assert.That(defense.Description, Is.EqualTo(Read("StatusDescription", BattleStatusKind.DefenseUp)),
                "The secondary card shows the same original description as a held status icon.");

            var ras = Array.Find(catalog.skills, skill => skill.id == "c1001.s1");
            string enhancements = Read("SkillEnhancements", ras);
            Assert.That(enhancements, Does.StartWith("+1").And.Contain("5%").And.Contain("+5"));
            var silkPassive = Array.Find(catalog.skills, skill => skill.id == "c1004.s2");
            Assert.That(Read("SkillEnhancements", silkPassive), Is.Empty);

            Assert.That(Read("SkillDescription", ras), Is.EqualTo("挥剑攻击敌人，有75%的几率解除1个强化效果。根据自身最大生命值等比提升伤害量。"));
            var arminPassive = Array.Find(catalog.skills, skill => skill.id == "c1008.s2");
            Assert.That(Read("SkillDescription", arminPassive), Is.EqualTo(
                "受到攻击时，有<color=#FF9900>20%</color>的几率发动反击。\n我军人员受到单一攻击时，使其获得30%的<color=#FFFFFF>伤害降低</color>效果。"));
            var angelica = Array.Find(catalog.skills, skill => skill.id == "c1062.s3");
            Assert.That(Read("SkillBurnDescription", angelica), Is.EqualTo("此技能赋予的强化效果持续回合数\n增加2回合。"));
            var corvus = Array.Find(catalog.skills, skill => skill.id == "c1012.s3");
            Assert.That(Read("SkillBurnDescription", corvus), Is.EqualTo("生命值恢复量变为2倍。"));
            Assert.That(Read("StatusDescription", BattleStatusKind.Stealth), Is.EqualTo(
                "若存在其他我军人员，则不会被敌人指定为技能目标。受到全体攻击时，获得伤害降低效果，受到攻击造成的伤害时解除。"));
            Assert.That(Auxiliary("c1001.s2").Description, Is.EqualTo(
                "其他我军人员以基本技能发动攻击时，若自己处于可行动的状态下，也会使用基本技能攻击相同的目标。\n反击时不会触发。"));
        }

        [TestCase("c3011.s2", BattleStatusKind.Stealth, "隐身")]
        [TestCase("c3005.s2", BattleStatusKind.DefenseUp, "防御力提升")]
        public void Batch03PassivePublicBuffHasItsOriginalExplanationCard(
            string skillId, BattleStatusKind expectedStatus, string expectedTitle)
        {
            var catalog = Batch03FormalCatalog();
            var skill = catalog.skills.Single(row => row.id == skillId);
            Assert.That(skill.target, Is.EqualTo("passive"), "Use the actual exported passive, not a synthetic apply-status skill.");
            Assert.That(skill.hidden, Is.False);
            var related = Batch03Related(catalog, skillId).ToArray();
            Assert.That(related.Select(card => card.Status), Is.EqualTo(new BattleStatusKind?[] { expectedStatus }),
                "The public buff promised by the original skill copy needs one status explanation card; internal counters are not cards.");
            Assert.That(related[0].Title, Is.EqualTo(expectedTitle));
            string expectedDescription = expectedStatus == BattleStatusKind.Stealth
                ? "若存在其他我军人员，则不会被敌人指定为技能目标。受到全体攻击时，获得伤害降低效果，受到攻击造成的伤害时解除。"
                : "防御力提升60%。";
            Assert.That(related[0].Description, Is.EqualTo(expectedDescription),
                "Use the original public status explanation, not the passive proc rate, threshold or hidden defense-stack text.");
        }

        [Test]
        public void Batch03AllSkillExplanationCardsKeepIntrinsicCountersHidden()
        {
            var catalog = Batch03FormalCatalog();
            foreach (var skill in catalog.skills)
            {
                var states = Batch03Related(catalog, skill.id).Select(card => card.Status).ToArray();
                Assert.That(states.Any(kind => kind == BattleStatusKind.DefenseGrowth), Is.False, skill.id);
                Assert.That(states.Any(kind => kind == BattleStatusKind.GuardHitCount), Is.False, skill.id);
            }
        }

        [Test]
        public void Batch03CatalogKeepsExistingDirectStatusAndDualAttackExplanationCards()
        {
            var catalog = Batch03FormalCatalog();
            Assert.That(Batch03Related(catalog, "c1001.s1"), Is.Empty);
            var dual = Batch03Related(catalog, "c1001.s2").Single();
            Assert.That(dual.Status, Is.Null);
            Assert.That(dual.Title, Is.EqualTo("夹攻"));
            Assert.That(dual.Description, Is.EqualTo(
                "其他我军人员以基本技能发动攻击时，若自己处于可行动的状态下，也会使用基本技能攻击相同的目标。\n反击时不会触发。"));
            var direct = Batch03Related(catalog, "c1001.s3").Single();
            Assert.That(direct.Status, Is.EqualTo(BattleStatusKind.DefenseUp));
            Assert.That(direct.Title, Is.EqualTo("防御力提升"));
            Assert.That(direct.Description, Is.EqualTo("防御力提升60%。"));
            Assert.That(Batch03Related(catalog, "c1024.s3").Select(card => card.Title),
                Is.EqualTo(new[] { "无法强化", "防御力降低" }), "Preserve original effect-card order and deduplication.");
        }

        private static BattleCatalogData Batch03FormalCatalog()
        {
            var catalog = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(Catalog));
            Assert.That(catalog.heroes.Length, Is.EqualTo(100), "Precondition: load the real formal100 catalog through NameFiles.");
            Assert.That(catalog.skills.Length, Is.EqualTo(302), "Precondition:300 public skills plus the two reachable internal follow-ups.");
            Assert.That(catalog.skills.Count(skill => skill.hidden), Is.EqualTo(2));
            return catalog;
        }

        private static IEnumerable<(string Title, string Description, BattleStatusKind? Status)>
            Batch03Related(BattleCatalogData catalog, string skillId)
        {
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleInspectionContent, AstralOath.Client.BattleScene", true);
            var content = Activator.CreateInstance(type, catalog);
            var skill = catalog.skills.Single(row => row.id == skillId);
            return (IEnumerable<(string, string, BattleStatusKind?)>)type.GetMethod("SkillAuxiliaryEffects")
                .Invoke(content, new object[] { skill });
        }
    }
}
