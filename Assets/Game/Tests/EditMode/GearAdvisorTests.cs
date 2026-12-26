using System.Linq;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class GearAdvisorTests
    {
        private static readonly string[] Slots = { "weapon", "helmet", "armor", "necklace", "ring", "boots" };
        private static readonly BattleStats Basis = new BattleStats(1000, 5000, 500, 100);

        // 按 id、set、kind（string）及 slot、value（int）构造一件测试装备，返回 EquipmentInventoryItem。
        private static EquipmentInventoryItem Gear(string id, int slot, string set, string kind, int value) =>
            new EquipmentInventoryItem
            {
                instanceId = id, slot = Slots[slot], setId = set, itemLevel = 85,
                mainStat = new EquipmentStatValue { kind = kind, value = value },
                substats = new EquipmentStatValue[0]
            };

        // 传入 inventory、worn、pending（装备数组）、role（string）和 basis（BattleStats），返回推荐变动数组。
        private static EquipmentInventoryItem[] Plan(EquipmentInventoryItem[] inventory, EquipmentInventoryItem[] worn = null,
            EquipmentInventoryItem[] pending = null, string role = "thief", BattleStats basis = null) =>
            GearAdvisor.Recommend(basis ?? Basis, new HomeHeroArt.Hero { heroClass = role }, 0, 0, inventory, worn, pending);

        // 无参数、无返回值。弱单件可以组成四件套，更高单件分数也不能随意拆套。
        [Test]
        public void ScoresTheWholeBuildBeforeBreakingOrCompletingSpeed()
        {
            var worn = new EquipmentInventoryItem[6];
            for (int i = 0; i < 4; i++) worn[i] = Gear("w" + i, i, "speed", "attack", 30);
            var loose = Gear("loose", 0, "attack", "attack", 50);
            loose.substats = new[] { new EquipmentStatValue { kind = "speed", value = 3 } };
            Assert.That(Plan(new[] { loose }, worn), Is.Empty);
            var fourth = worn[0];
            worn[0] = loose;
            Assert.That(Plan(new[] { fourth }, worn), Is.EqualTo(new[] { fourth }));
        }

        // 无参数、无返回值。保留手选，排除别人的装备，余下五件同时完成四件套和两件套。
        [Test]
        public void CombinesSetsAroundManualSlotWithoutBorrowing()
        {
            var pending = new EquipmentInventoryItem[6];
            pending[0] = Gear("manual", 0, "speed", "attack", 12);
            var desired = Enumerable.Range(1, 5).Select(i => Gear("s" + i, i, i < 4 ? "speed" : "critical", "attack", 25)).ToArray();
            var other = Gear("other", 1, "speed", "attack", 900);
            other.equippedHeroId = "someone";
            var bag = desired.Concat(new[] { other, Gear("replace", 0, "attack", "attack", 950),
                Gear("loose", 5, "hit", "attack", 29) }).ToArray();
            Assert.That(Plan(bag, pending: pending), Is.EquivalentTo(desired));
            Assert.That(pending.Count(item => item != null), Is.EqualTo(1));
        }

        // 无参数、无返回值。职业偏好要影响同套主属性取舍，且输入顺序不能左右结果。
        [Test]
        public void ValuesOffenseAndSurvivalByRole()
        {
            var attack = Gear("a", 4, "health", "attackPct", 5000);
            var health = Gear("b", 4, "health", "healthPct", 5000);
            Assert.That(Plan(new[] { health, attack }).Single(), Is.SameAs(attack));
            Assert.That(Plan(new[] { attack, health }, role: "knight").Single(), Is.SameAs(health));
            Assert.That(Plan(new[] { health, attack }, role: "soul_weaver").Single(), Is.SameAs(health));
        }

        // 无参数、无返回值。暴击溢出不加分，真实副属性会影响结果，同属性不反复换装。
        [Test]
        public void IgnoresOvercapAndKeepsEquivalentWornItem()
        {
            var full = new BattleStats(1000, 5000, 500, 100, 10000, 35000);
            var crit = Gear("a", 3, "critical", "critChanceBp", 4500);
            crit.substats = new[] { new EquipmentStatValue { kind = "critDamageBp", value = 1000 } };
            var speed = Gear("b", 3, "critical", "health", 100);
            speed.substats = new[] { new EquipmentStatValue { kind = "speed", value = 5 } };
            Assert.That(Plan(new[] { crit, speed }, basis: full).Single(), Is.SameAs(speed));
            var worn = new EquipmentInventoryItem[6];
            worn[3] = speed;
            var equal = Gear("0", 3, "critical", "health", 100);
            equal.substats = speed.substats;
            Assert.That(Plan(new[] { equal }, worn), Is.Empty);
        }

        // 无参数、无返回值。已有五个部位时，将高暴击候选和速度候选放在同套的最后一格比较。
        [Test]
        public void AccountsForCritOnOtherPiecesAndStackingTwoPieceBonuses()
        {
            var pinned = new EquipmentInventoryItem[6];
            for (int i = 0; i < 5; i++) pinned[i] = Gear("p" + i, i, "critical", "critChanceBp", 1000);
            var crit = Gear("a", 5, "critical", "attack", 10);
            crit.substats = new[] { new EquipmentStatValue { kind = "critChanceBp", value = 1800 } };
            var speed = Gear("b", 5, "critical", "speed", 10);
            var loose = Gear("c", 5, "hit", "speed", 16);
            Assert.That(Plan(new[] { crit, speed, loose }, pending: pinned).Single(), Is.SameAs(speed));
        }

        // 无参数、无返回值。有减益的英雄会为命中让出部分攻击，非减益英雄保留攻击。
        [Test]
        public void DebuffsChangeTheValueOfEffectiveness()
        {
            var attack = Gear("a", 4, "speed", "attackPct", 2500);
            var hit = Gear("b", 4, "speed", "effectivenessBp", 5000);
            var bag = new[] { hit, attack };
            var profile = new HomeHeroArt.Hero { heroClass = "mage", skills = new[]
            {
                new HomeHeroArt.Skill { effects = new[] { new HomeHeroArt.RelatedEffect { debuff = true } } }
            }};
            Assert.That(Plan(bag, role: "mage").Single(), Is.SameAs(attack));
            Assert.That(GearAdvisor.Recommend(Basis, profile, 0, 0, bag, null, null).Single(), Is.SameAs(hit));
        }

        // 无参数、无返回值。免疫套只有首次生效，第二套不应挤掉能实际带来收益的速度。
        [Test]
        public void DoesNotRewardStackingImmunity()
        {
            var pins = new EquipmentInventoryItem[6];
            for (int i = 0; i < 3; i++) pins[i] = Gear("p" + i, i, "immunity", "attack", 10);
            var duplicate = Gear("a", 3, "immunity", "attack", 10);
            var fast = Gear("b", 3, "health", "speed", 6);
            Assert.That(Plan(new[] { duplicate, fast }, pending: pins).Single(), Is.SameAs(fast));
        }

        // 无参数、无返回值。满背包覆盖全部套装和六部位，逆序输入得到相同的六件装备，再次推荐无变动。
        [Test, Timeout(5000)]
        public void FullBagIsStableAndDoesNotCycle()
        {
            var bag = Enumerable.Range(0, 500).Select(i => Gear("gear" + i, i % 6,
                EquipmentSets.Ids[i / 6 % EquipmentSets.Ids.Count], "attack", 10 + i % 37)).ToArray();
            foreach (var item in bag) item.ToPiece();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var first = Plan(bag);
            watch.Stop();
            TestContext.WriteLine("500 件装备推荐耗时（毫秒） " + watch.Elapsed.TotalMilliseconds);
            Assert.That(first.Select(item => item.slot), Is.EqualTo(Slots));
            Assert.That(Plan(bag.Reverse().ToArray()), Is.EqualTo(first));
            foreach (var item in first) item.equippedHeroId = "hero";
            Assert.That(Plan(bag, first), Is.Empty);
        }
    }
}
