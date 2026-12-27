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

        // awakening 指联机快照的实例觉醒数，缺失时模拟旧录像。返回 void，核对技能详情与自动战斗读取同一门槛。
        [TestCase(null)]
        [TestCase(-1)]
        [TestCase(7)]
        [TestCase(0)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(6)]
        public void OnlineDestinaUsesInstanceAwakeningInsteadOfThePreviewHero(int? awakening)
        {
            var data = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(Catalog));
            var hero = data.heroes.Single(h => h.id == "c2022");
            var skill = data.skills.Single(s => s.id == "c2022.s3");
            var sessionType = Type.GetType("AstralOath.Client.BattleScene.BattleOnlineSession, AstralOath.Client.BattleScene", true);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var constructor = sessionType.GetConstructors(flags).Single(c => c.GetParameters().Length == 8);
            using var session = (IDisposable)constructor.Invoke(new object[]
            {
                new Uri("http://localhost"), "room", "battle", "content", "local", true,
                Enum.Parse(constructor.GetParameters()[6].ParameterType, "Dungeon"), "content"
            });
            sessionType.GetField("heroes", flags).SetValue(session, data.heroes.ToDictionary(h => h.id));
            var row = Newtonsoft.Json.Linq.JObject.FromObject(new
            {
                instanceId = "ally-1", definitionId = hero.id, level = 60, element = hero.element,
                slot = new { side = "Ally", position = 1 },
                form = new { id = "standard", presentationId = hero.id, skillIds = new[] { "c2022.s1", "c2022.s2", skill.id } },
                stats = new { attack = 621, maxHealth = 6034, defense = 775, speed = 100, critChanceBp = 1500,
                    critDamageBp = 15000, effectivenessBp = 0, effectResistanceBp = 0 },
                cooldowns = new Dictionary<string, int>(), statuses = Array.Empty<object>(),
                currentHealth = 6034, readinessBp = 10000, injuryAmount = 0, openingAttackBonus = 0
            });
            if (awakening.HasValue) row["awakenings"] = awakening.Value;
            BattleUnitSnapshot Read() => (BattleUnitSnapshot)sessionType.GetMethod("ReadUnit", flags).Invoke(session, new object[] { row, null });
            if (awakening < 0 || awakening > 6)
            {
                Assert.That(Assert.Throws<TargetInvocationException>(() => Read()).InnerException, Is.TypeOf<InvalidDataException>());
                return;
            }
            int actual = Read().Awakenings;
            Assert.That(actual, Is.EqualTo(awakening ?? 0));
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleInspectionContent, AstralOath.Client.BattleScene", true);
            var content = Activator.CreateInstance(type, data);
            var description = (string)type.GetMethod("SkillDescriptionAtAwakening").Invoke(content, new object[] { skill, actual });
            Assert.That(description.Contains("复活"), Is.EqualTo(awakening >= 3));
        }

        [Test]
        public void ResourceHintsFollowTheSkillAndPreserveOriginalAwakeningAndPassiveText()
        {
            var data = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(Catalog));
            var labels = Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, string>>(
                File.ReadAllText("Assets/Game/Modules/BattleScene/Res/Configs/BattleEffectWords.zh-Hans.json"));
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleInspectionContent, AstralOath.Client.BattleScene", true);
            var content = Activator.CreateInstance(type, data, labels);
            string Description(string id, int awakening) => (string)type.GetMethod("SkillDescriptionAtAwakening")
                .Invoke(content, new object[] { data.skills.Single(row => row.id == id), awakening });
            string Source(string id) => data.messages.Single(row => row.key == "battle.skill." + id + ".description").zhCn;

            Assert.That(Description("c5071.s1", 0), Is.EqualTo("获得 1 点专注力。\n" + Source("c5071.s1.unawakened")));
            Assert.That(Description("c5071.s1", 3), Is.EqualTo("获得 1 点专注力。\n" + Source("c5071.s1")));
            Assert.That(Description("c5071.s3", 6), Is.EqualTo("施放时获得 3 点专注力。\n" + Source("c5071.s3")));
            Assert.That(Description("c5071.s2", 6), Is.EqualTo(Source("c5071.s2")));
            Assert.That(Description("c5071.s6", 6), Is.EqualTo(Source("c5071.s6")));
            Assert.That(Description("c1009.s1", 6), Does.StartWith("基础获得 25 点斗志。").And.Contain("2倍"));
            Assert.That(Description("c1020.s1", 6), Does.StartWith("基础获得 1 点专注力。").And.Contain("暴击时"));
            Assert.That(Description("c1047.s1", 6), Does.StartWith("基础获得 15 点斗志。"));
            Assert.That(Description("c1019.s3", 6), Does.StartWith("基础消耗 100 点斗志。"));
            Assert.That(Description("c1071.s3", 6), Does.StartWith("主动使用时获得 3 点专注力。"));
            Assert.That(Description("c2007.s3", 6), Does.StartWith("专注力未达到上限时，获得 3 点专注力。"));
        }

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
                BattleStatusKind.DefenseGrowth, BattleStatusKind.GuardHitCount,
                BattleStatusKind.AttackMomentum, BattleStatusKind.SpeedMomentum, BattleStatusKind.KirisFocus,
                BattleStatusKind.SkillDamageMomentum };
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

        [TestCase("c2065.s2", "吸血", "Lifesteal")]
        [TestCase("c2039.s2", "血气（无法解除）", "BloodAura")]
        [TestCase("c2039.s3", "不死", "Immortality")]
        [TestCase("c2062.s1", "夹攻", null)]
        [TestCase("c1103.s2", "隐身", "Stealth")]
        [TestCase("c1109.s2", "隐身", "Stealth")]
        [TestCase("c2024.s3", "无法强化", "Unbuffable")]
        [TestCase("c3103.s2", "激流（无法解除）", "Torrent")]
        [TestCase("c3103.s3", "命中提升", "HitChanceUp")]
        [TestCase("c3104.s1", "防护罩", "Barrier")]
        [TestCase("c4044.s1", "防御力提升", "DefenseUp")]
        [TestCase("c1104.s3", "恐惧", "Fear")]
        [TestCase("c5050.s1", "指定挑衅", "RedirectedProvoke")]
        [TestCase("c5050.s3", "指定挑衅", "RedirectedProvoke")]
        [TestCase("c5004.s1", "封印", "Seal")]
        [TestCase("c4071.s3", "效果命中提升", "EffectivenessUp")]
        public void RelatedCardsIncludeTriggeredEffectsExactlyOnce(string skillId, string title, string status)
        {
            var catalog = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(Catalog));
            var card = Batch03Related(catalog, skillId).Single(row => row.Title == title);
            Assert.That(card.Status?.ToString(), Is.EqualTo(status));
            Assert.That(card.Description, Is.Not.Empty);
        }

        [TestCase("c1012.s3", true)]
        [TestCase("c1011.s2", true)]
        [TestCase("c3074.s1", true)]
        [TestCase("c1004.s1", true)]
        [TestCase("c1001.s2", false)]
        [TestCase("c1062.s3", false)]
        public void SkillExplanationShowsExtraTurnOnlyWhenGranted(string skillId, bool grantsExtraTurn)
        {
            var catalog = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(Catalog));
            var cards = Batch03Related(catalog, skillId).Where(card => card.Title == "额外回合").ToArray();
            Assert.That(cards.Length, Is.EqualTo(grantsExtraTurn ? 1 : 0));
            if (grantsExtraTurn)
            {
                Assert.That(cards[0].Description, Is.EqualTo("令目标可以再行动一次。"));
                Assert.That(cards[0].Status, Is.Null, "Use the shared mechanic card, not a buff or debuff card.");
            }
        }

        [TestCase("c2074.s3", null, true)]
        [TestCase("c2074.s3", 2, true)]
        [TestCase("c2074.s3", 3, true)]
        [TestCase("c1006.s2", 6, true)]
        [TestCase("c2047.s2", 6, true)]
        [TestCase("c3032.s3", 6, false)]
        [TestCase("c1076.s3", 6, false)]
        public void OnlyTheHighlightedPiercingMechanicHasOneRelatedCard(string id, int? stars, bool expected)
        {
            var catalog = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(Catalog));
            var skill = catalog.skills.Single(row => row.id == id);
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleInspectionContent, AstralOath.Client.BattleScene", true);
            var content = Activator.CreateInstance(type, catalog);
            var args = new object[] { skill, stars };
            var description = (string)type.GetMethod("SkillDescriptionAtAwakening").Invoke(content, args);
            Assert.That(description.Contains("<color=#FFFFFF>穿透</color>"), Is.EqualTo(expected), id);
            var related = (IEnumerable<(string Title, string Description, BattleStatusKind? Status)>)type
                .GetMethod("SkillAuxiliaryEffectsAtAwakening").Invoke(content, args);
            var cards = related.ToArray();
            var piercing = cards.Where(card => card.Title == "穿透").ToArray();
            Assert.That(piercing.Length, Is.EqualTo(expected ? 1 : 0), id);
            if (expected)
            {
                Assert.That(piercing[0].Description, Is.EqualTo("无视防御力造成伤害。"));
                Assert.That(piercing[0].Status, Is.Null);
            }
            if (id == "c2074.s3")
                Assert.That(cards.Select(card => card.Title), Is.EqualTo((stars ?? 0) >= 3
                    ? new[] { "攻击力提升", "穿透" } : new[] { "穿透" }));
        }

        [TestCase(0, false)]
        [TestCase(2, false)]
        [TestCase(3, true)]
        [TestCase(6, true)]
        [TestCase(null, false)]
        public void KarinFlashCardsRespectKnownAwakeningAndUseBaseWhenUnknown(int? awakenings, bool grantsExtraTurn)
        {
            var catalog = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(Catalog));
            var skill = catalog.skills.Single(row => row.id == "c1011.s2");
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleInspectionContent, AstralOath.Client.BattleScene", true);
            var content = Activator.CreateInstance(type, catalog);
            var descriptionMethod = type.GetMethod("SkillDescriptionAtAwakening");
            Assert.That(descriptionMethod, Is.Not.Null, "Long-press descriptions need an awakening-aware lookup.");
            var args = new object[] { skill, awakenings };
            string description = (string)descriptionMethod.Invoke(content, args);
            var cards = (IEnumerable<(string Title, string Description, BattleStatusKind? Status)>)type
                .GetMethod("SkillAuxiliaryEffectsAtAwakening").Invoke(content, args);

            Assert.That(description, Does.Contain("防御力降低"));
            Assert.That(description.Contains("额外回合"), Is.EqualTo(grantsExtraTurn));
            Assert.That(cards.Select(card => card.Title), Is.EqualTo(grantsExtraTurn
                ? new[] { "防御力降低", "额外回合" } : new[] { "防御力降低" }));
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

        [TestCase("c2028.s2", 2, "Unhealable")]
        [TestCase("c2028.s2", 3, "Unhealable")]
        [TestCase("c2028.s2", 6, "Unhealable")]
        [TestCase("c2024.s3", 2, "Unbuffable")]
        [TestCase("c2024.s3", 3, "DefenseDown,Unbuffable")]
        [TestCase("c2070.s2", 0, "Barrier")]
        [TestCase("c2070.s3", 2, "穿透")]
        [TestCase("c2070.s3", 3, "Immunity,穿透")]
        [TestCase("c2074.s3", 2, "穿透")]
        [TestCase("c2074.s3", 3, "AttackUp,穿透")]
        [TestCase("c1107.s3", 2, "Barrier,SpeedUp")]
        [TestCase("c1107.s3", 3, "AttackUp,Barrier,SpeedUp")]
        public void SkillCardsFollowActualAwakeningAndRecognizeTeamShields(string id, int awakening, string expected)
        {
            var data = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(Catalog));
            var skill = data.skills.Single(row => row.id == id);
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleInspectionContent, AstralOath.Client.BattleScene", true);
            var content = Activator.CreateInstance(type, data);
            var args = new object[] { skill, awakening };
            var cards = (IEnumerable<(string, string, BattleStatusKind?)>)type
                .GetMethod("SkillAuxiliaryEffectsAtAwakening").Invoke(content, args);
            Assert.That(string.Join(",", cards.Select(c => c.Item3?.ToString() ?? c.Item1)), Is.EqualTo(expected));
            string key = "battle.skill." + id + (awakening < 3 && (skill.slot == 3 || id == "c2028.s2") ? ".unawakened" : "") + ".description";
            string actual = (string)type.GetMethod("SkillDescriptionAtAwakening").Invoke(content, args);
            Assert.That(actual, Does.StartWith(data.messages.Single(m => m.key == key).zhCn));
        }

        private static BattleCatalogData Batch03FormalCatalog()
        {
            var catalog = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(Catalog));
            string[] original100 = new[] { "c1001", "c1002", "c1003", "c1004", "c1005", "c1006", "c1007", "c1008", "c1009", "c1010", "c1011", "c1012", "c1062", "c1013", "c1014", "c1015", "c1016", "c1017", "c1018", "c1019", "c1020", "c1021", "c1022", "c1023", "c1024", "c1027", "c1028", "c1029", "c1030", "c1031", "c1032", "c1033", "c1034", "c1035", "c1036", "c1037", "c1038", "c1039", "c1040", "c1042", "c1043", "c1044", "c1046", "c1047", "c1048", "c1049", "c1050", "c1053", "c1054", "c1055", "c1060", "c1065", "c1066", "c1067", "c1069", "c1070", "c1071", "c1072", "c1073", "c1074", "c1076", "c1079", "c1080", "c1081", "c1082", "c1083", "c1085", "c1086", "c1087", "c1088", "c2022", "c2003", "c2004", "c2005", "c2006", "c2007", "c2008", "c2011", "c2012", "c2013", "c2017", "c2018", "c2020", "c2031", "c2032", "c2033", "c2035", "c2037", "c2047", "c2050", "c3001", "c3002", "c3003", "c3004", "c3005", "c3011", "c3012", "c3013", "c3014", "c3015" };
            Assert.That(catalog.heroes.Take(original100.Length).Select(hero => hero.id), Is.EqualTo(original100), "Preserve the exact original formal100 prefix while later batches append.");
            Assert.That(catalog.skills.Count(skill => original100.Contains(skill.heroId) && !skill.hidden), Is.EqualTo(300));
            Assert.That(catalog.skills.Where(skill => original100.Contains(skill.heroId) && skill.hidden).Select(skill => skill.id).OrderBy(id => id), Is.EqualTo(new[] { "c3012.s4", "c3015.s4" }));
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
