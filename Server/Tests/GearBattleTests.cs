using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;

namespace AstralOath.Server.Tests;

public sealed class GearBattleTests
{
    private const string Lead = "ally-1", Helper = "ally-2", Target = "enemy-1";

    private static BattleOwnedHero Hero(string id, string[]? sets) => new(id, 60, 6, 0, null, 0, (sets ?? [])
        .SelectMany(s => Enumerable.Repeat(new EquipmentPiece(s, new("attack", 0), []), EquipmentSets.Pieces(s))).ToArray());

    // Isolate equipment from skill modifiers while exercising real owned-hero construction and Submit.
    private static BattleMatch Duel(string[]? lead = null, string[]? target = null, string[]? helper = null,
        bool area = false, BattleMode mode = BattleMode.Pvp, ulong seed = 17, Action<BattleCatalogData>? edit = null)
    {
        var ids = new[] { "lead", "target", "helper" };
        var skills = ids.Select(id => S(id + ".s1", 1, area && id == "lead" ? "all_enemies" : "one_enemy", true)).ToArray();
        var data = D(skills, skills.SelectMany(s => new[]
        {
            E(s.id, 1, "impact", "damage"), E(s.id, 2, "impact", "normal_hit_only", "self", 1)
        }).ToArray());
        data.heroes = ids.Select(id => new BattleCatalogData.HeroRow
        {
            id = id, nameKey = id, growthPresetId = id, element = "Dark", heroClass = "warrior",
            zodiac = "leo", variant = "normal"
        }).ToArray();
        data.awakeningSteps = [];
        data.growthPresets = ids.Select(id => new BattleCatalogData.GrowthRow
        {
            id = id, nativeStars = 3, attackCoefficientMilli = 132240, defenseCoefficientMilli = 25670,
            healthCoefficientMilli = id == "helper" ? 173161 : 346321,
            speedMilli = id == "lead" ? 200000 : id == "target" ? 120000 : 80000
        }).ToArray();
        edit?.Invoke(data);
        var allies = new List<BattleOwnedHero> { Hero("lead", lead) };
        if (helper != null) allies.Add(Hero("helper", helper));
        var defenders = new List<BattleOwnedHero> { Hero("target", target) };
        if (area) defenders.Add(Hero("target", target));
        return BattlePreviewFactory.CreateOwnedDuel("gear", seed, data, allies, defenders, mode: mode);
    }

    [Fact]
    public void ImmunityLastsOneTurnAndDoesNotStackOrSpread()
    {
        var battle = Duel(["immunity", "immunity"], helper: []);
        var before = battle.Snapshot;
        var status = Assert.Single(before.GetUnit(Lead).Statuses, s => s.Kind == BattleStatusKind.Immunity);
        Assert.Equal(1, status.RemainingTurns);
        Assert.Null(before.GetUnit(Helper).GetStatus(BattleStatusKind.Immunity));
        Assert.Null(before.GetUnit(Target).GetStatus(BattleStatusKind.Immunity));
        Assert.Null(Cast(battle, "lead.s1", Target).Snapshot.GetUnit(Lead).GetStatus(BattleStatusKind.Immunity));
    }

    [Fact]
    public void ProtectionUsesWearersMaximumHealthForTheWholeTeam()
    {
        var state = Duel(["protection"], helper: []).Snapshot;
        Assert.Equal(10000, state.GetUnit(Lead).Stats.MaxHealth);
        Assert.Equal(5000, state.GetUnit(Helper).Stats.MaxHealth);
        foreach (var id in new[] { Lead, Helper })
        {
            Assert.Equal(1200, state.GetUnit(id).Barrier);
            Assert.Equal(2, state.GetUnit(id).GetStatus(BattleStatusKind.Barrier)!.RemainingTurns);
        }
        Assert.Equal(0, state.GetUnit(Target).Barrier);
    }

    [Fact]
    public void OpenerResetsStartingCooldownButDoesNotRemoveCooldownAfterUse()
    {
        static void Prepare(BattleCatalogData data)
        {
            var skill = S("lead.s3", 3, "self");
            skill.cooldownTurns = 4;
            data.skills = [.. data.skills, skill];
            data.effects = [.. data.effects, E(skill.id, 1, "battle_start", "opening_max_cooldown", "self"),
                E(skill.id, 2, "impact", "readiness", "self", 100)];
        }
        Assert.True(Duel(edit: Prepare).Snapshot.GetUnit(Lead).GetCooldown("lead.s3") > 0);
        var battle = Duel(["opener"], edit: Prepare);
        Assert.Equal(0, battle.Snapshot.GetUnit(Lead).GetCooldown("lead.s3"));
        Assert.True(Cast(battle, "lead.s3").Snapshot.GetUnit(Lead).GetCooldown("lead.s3") > 0);
    }

    [Theory]
    [InlineData("opener")]
    [InlineData("protection")]
    public void DungeonWaveTransitionDoesNotRepeatOpeningSets(string set)
    {
        var form = new BattleUnitForm("preview", "slime", [BattlePreviewFactory.SlimeSkillId]);
        var slime = new MonsterDefinition("preview.slime", "battle.preview.slime", BattleElement.Dark, form);
        BattleUnit Enemy(string id) => BattleUnit.CreateMonster(id, slime, new BattleSlot(BattleSide.Enemy, 1),
            1, MonsterRank.Normal, new BattleStats(10, 1, 0, 10));
        BattleWaveDefinition[] waves = [new("first", [Enemy("one")], false), new("last", [Enemy("two")], true)];
        var battle = BattlePreviewFactory.CreateOwnedEncounter("gear-waves", 17, BattleBatch02Tests.Catalog(),
            [Hero("c1001", [set, "immunity"])], waves[0].Enemies, waves: waves);
        Assert.NotNull(battle.Snapshot.GetUnit(Lead).GetStatus(BattleStatusKind.Immunity));
        if (set == "protection") Assert.True(battle.Snapshot.GetUnit(Lead).Barrier > 0);
        var result = Cast(battle, "c1001.s3", "one");
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.WaveStarted);
        var hero = result.Snapshot.GetUnit(Lead);
        Assert.True(hero.GetCooldown("c1001.s3") > 0);
        Assert.Null(hero.GetStatus(BattleStatusKind.Immunity));
        // The acting hero spends a second duration tick entering the next wave.
        Assert.Null(hero.GetStatus(BattleStatusKind.Barrier));
    }

    [Theory]
    [InlineData("rage", 1, false, false, 100, 100)]
    [InlineData("rage", 1, true, false, 130, 100)]
    [InlineData("torrent", 1, false, false, 110, 100)]
    [InlineData("torrent", 3, false, false, 130, 100)]
    [InlineData("penetration", 1, false, false, 100, 85)]
    [InlineData("penetration", 2, false, false, 100, 85)]
    [InlineData("penetration", 1, false, true, 100, 100)]
    public void DamageUsesOnlyEligibleSetBonuses(string set, int copies, bool debuff, bool area, int bonus, int defense)
    {
        var battle = Duel(Enumerable.Repeat(set, copies).ToArray(), area: area);
        if (debuff) Seed(battle, Target, BattleStatusKind.Unhealable, 2);
        var hit = Cast(battle, "lead.s1", Target);
        int expected = EpicSevenCombatMath.Damage(2000, 300 * defense / 100m, 10000, 10000, 10000, 0, 0, 0,
            BattleHitKind.Normal, 15000, damageMultiplier: bonus / 100m);
        Assert.Equal(Enumerable.Repeat(expected, area ? 2 : 1),
            hit.Events.Where(e => e.Kind == BattleFlowEventKind.Damage).Select(e => e.Amount));
    }

    [Theory]
    [InlineData(BattleMode.Pvp, false, 1200)]
    [InlineData(BattleMode.Pvp, false, 371, 1500)]
    [InlineData(BattleMode.Pvp, false, 0, 1871)]
    [InlineData(BattleMode.Pvp, true, 600)]
    [InlineData(BattleMode.Pve, false, 0)]
    public void InjuryUsesActualLossCappedByModeAndTargeting(BattleMode mode, bool area, int expected, int shield = 0)
    {
        var battle = Duel(["injury"], area: area, mode: mode);
        if (shield != 0) Seed(battle, Target, BattleStatusKind.Barrier, 2, shield);
        var hit = Cast(battle, "lead.s1", Target);
        Assert.Equal(Enumerable.Repeat(expected, area ? 2 : 1),
            hit.Snapshot.Units.Where(u => u.Slot.Side == BattleSide.Enemy).Select(u => u.InjuryAmount));
    }

    private static void SetupTurn(BattleCatalogData data)
    {
        data.skills = [.. data.skills, S("lead.s3", 3, "self")];
        data.effects = [.. data.effects, E("lead.s3", 1, "impact", "spend_current_health", "self", 5000),
            E("lead.s3", 2, "after_attack", "grant_extra_turn", "self")];
    }

    [Theory]
    [InlineData(871, false, 200)]
    [InlineData(1871, false, 0)]
    [InlineData(871, true, 0)]
    public void LifestealUsesOnlyHealthLostAndHonorsHealingPrevention(int shield, bool blocked, int expected)
    {
        var battle = Duel(["lifesteal"], edit: SetupTurn);
        Cast(battle, "lead.s3");
        Seed(battle, Target, BattleStatusKind.Barrier, 2, shield);
        if (blocked) Seed(battle, Lead, BattleStatusKind.Unhealable, 2);
        var result = Cast(battle, "lead.s1", Target);
        Assert.Equal(10000 - (1871 - shield), result.Snapshot.GetUnit(Target).CurrentHealth);
        Assert.Equal(5000 + expected, result.Snapshot.GetUnit(Lead).CurrentHealth);
    }

    [Fact]
    public void RevengeChangesTheReadinessClockWhileMissingHealth()
    {
        var battle = Duel(["revenge"], edit: data =>
        {
            SetupTurn(data);
            data.effects = data.effects.Where(e => e.operation != "grant_extra_turn").ToArray();
        });
        var state = battle.Snapshot;
        Assert.Equal(224, state.GetUnit(Lead).Stats.Speed);
        var after = Cast(battle, "lead.s3").Snapshot;
        Assert.Equal(5000, after.GetUnit(Lead).CurrentHealth);
        int ticks = (after.GetUnit(Target).ReadinessBp - state.GetUnit(Target).ReadinessBp) / 120;
        Assert.True(ticks > 0);
        Assert.Equal(280 * ticks, after.GetUnit(Lead).ReadinessBp);
    }

    [Fact]
    public void RevenantPushesOnceAfterRevivalAndNotOnTheOpeningTurn()
    {
        var battle = Duel(target: ["revenant"], edit: data => data.skills[0].attackRateBp = 60000);
        Assert.DoesNotContain(battle.OpeningEvents, e => e.Kind == BattleFlowEventKind.ReadinessChanged);
        Seed(battle, Target, BattleStatusKind.ReviveBuff, 2, 3000);
        var result = Cast(battle, "lead.s1", Target);
        var revive = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.UnitRevived);
        var push = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged);
        Assert.True(push.Sequence > revive.Sequence);
        Assert.Equal(Target, push.TargetId);
        Assert.Equal(5000, push.Amount);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ChaseOnlyAmplifiesTheAdditionalDamageOnce(int copies)
    {
        var battle = Duel(Enumerable.Repeat("chase", copies).ToArray(), edit: data =>
            data.effects = [.. data.effects, E("lead.s1", 3, "after_hit", "fixed_damage", "targets", 500)]);
        var hit = Cast(battle, "lead.s1", Target);
        Assert.Equal(new[] { 1871, 600 }, hit.Events.Where(e => e.Kind == BattleFlowEventKind.Damage).Select(e => e.Amount));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void MightEnhancesOnlyTheNextAttackAfterAnExtraTurn(int copies)
    {
        var battle = Duel(Enumerable.Repeat("might", copies).ToArray(), edit: SetupTurn);
        var start = Cast(battle, "lead.s3");
        Assert.Contains(start.Events, e => e.Kind == BattleFlowEventKind.ExtraTurnGranted);
        var extra = Cast(battle, "lead.s1", Target);
        Assert.Equal(2245, Assert.Single(extra.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
        Cast(battle, "target.s1", Lead);
        var normal = Cast(battle, "lead.s1", Target);
        Assert.Equal(1871, Assert.Single(normal.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
    }

    [Fact]
    public void MightDoesNotIncreaseTheAttackThatGrantsTheExtraTurn()
    {
        var battle = Duel(["might"], edit: data =>
            data.effects = [.. data.effects, E("lead.s1", 3, "after_attack", "grant_extra_turn", "self")]);
        int Strike() => Assert.Single(Cast(battle, "lead.s1", Target).Events, e => e.Kind == BattleFlowEventKind.Damage).Amount;
        Assert.Equal(1871, Strike());
        Assert.Equal(2245, Strike());
    }

    [Fact]
    public void MightCoversEveryTargetOfOneAttackButNotItsTriggeredFollowUp()
    {
        var battle = Duel(["might"], area: true, edit: data =>
        {
            SetupTurn(data);
            data.skills = [.. data.skills, S("lead.s2", 2, "one_enemy", true)];
            data.effects = [.. data.effects,
                E("lead.s1", 3, "after_attack", "trigger_skill", "self", 2),
                E("lead.s2", 1, "impact", "damage"), E("lead.s2", 2, "impact", "normal_hit_only", "self", 1)];
        });
        Cast(battle, "lead.s3");
        var result = Cast(battle, "lead.s1", Target);
        Assert.Contains(result.Events, e => e.SkillId == "lead.s2" && e.Origin == BattleActionOrigin.ExtraAttack);
        Assert.Equal(new[] { 2245, 2245, 1871 },
            result.Events.Where(e => e.Kind == BattleFlowEventKind.Damage).Select(e => e.Amount));
    }

    // Match each roll against the engine's existing chance paths using identical seeds.
    [Theory]
    [InlineData("counter", false, 3000)]
    [InlineData("riposte", true, 7000)]
    [InlineData("riposte", false, 0)]
    [InlineData("counter", false, 0, true)]
    [InlineData("riposte", true, 0, true)]
    public void CounterUsesTheCorrectChanceAndRiposteRequiresEvasion(string set, bool evade, int chance, bool suppress = false)
    {
        bool Counter(ulong seed, bool equipped)
        {
            var battle = Duel(target: equipped ? [set] : [], seed: seed, edit: data =>
            {
                if (suppress)
                    data.effects = [.. data.effects, E("lead.s1", 3, "impact", "suppress_counter", "self", 1)];
            });
            if (evade) Seed(battle, Target, BattleStatusKind.EvasionUp, 2, 10000);
            if (!equipped && chance > 0) Seed(battle, Target, BattleStatusKind.Counter, 2, chance);
            var result = Cast(battle, "lead.s1", Target);
            var counters = result.Events.Where(e => e.Kind == BattleFlowEventKind.Action && e.Origin == BattleActionOrigin.Counter).ToArray();
            if (counters.Length > 0) Assert.Equal(Target, Assert.Single(counters).SourceId);
            return counters.Length > 0;
        }
        CheckRolls(Counter, chance > 0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void UnityAddsEightPercentPerPairToTheHelper(int copies)
    {
        bool Joins(ulong seed, bool equipped)
        {
            var battle = Duel(helper: equipped ? Enumerable.Repeat("unity", copies).ToArray() : [], seed: seed, edit: data =>
            {
                if (equipped) return;
                data.skills = [.. data.skills, S("helper.s2", 2, "passive")];
                data.effects = [.. data.effects, E("helper.s2", 1, "passive", "passive_dual_chance", "self", copies * 800)];
            });
            return Cast(battle, "lead.s1", Target).Events.Any(e => e.Origin == BattleActionOrigin.DualAttack && e.SourceId == Helper);
        }
        CheckRolls(Joins);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WeakRaisesDebuffChanceOnlyAndPreservesResistance(bool beneficial)
    {
        var kind = beneficial ? BattleStatusKind.AttackUp : BattleStatusKind.AttackDown;
        bool Applied(ulong seed, bool equipped)
        {
            var battle = Duel(equipped ? ["weak"] : [], seed: seed, edit: data =>
            {
                var status = E("lead.s1", 3, "after_attack", "apply_status", beneficial ? "self" : "targets", 5000, kind.ToString(), 2);
                status.chanceBp = !equipped && !beneficial ? 5500 : 4000;
                data.effects = [.. data.effects, status];
            });
            return Cast(battle, "lead.s1", Target).Snapshot.GetUnit(beneficial ? Lead : Target).GetStatus(kind) != null;
        }
        CheckRolls(Applied);
    }

    [Fact]
    public void WeakAlsoRaisesTheRandomEnemyDebuffChanceAtTurnStart()
    {
        bool Marked(ulong seed, bool equipped)
        {
            var battle = Duel(equipped ? ["weak"] : [], seed: seed, edit: data =>
            {
                // Same turn-start operation as c3065.s2 and c4065.s2.
                data.skills = [.. data.skills, S("lead.s2", 2, "passive")];
                var mark = E("lead.s2", 1, "turn_start", "random_enemy_status", "self", 1500, "Targeted", 2);
                mark.chanceBp = equipped ? 8000 : 9500;
                data.effects = [.. data.effects, mark];
            });
            return battle.Snapshot.GetUnit(Target).GetStatus(BattleStatusKind.Targeted) != null;
        }
        CheckRolls(Marked);
    }

    private static void CheckRolls(Func<ulong, bool, bool> roll, bool canTrigger = true)
    {
        int triggered = 0;
        for (ulong seed = 1; seed <= 64; seed++)
        {
            bool expected = roll(seed, false);
            if (expected) triggered++;
            Assert.Equal(expected, roll(seed, true));
        }
        Assert.InRange(triggered, canTrigger ? 1 : 0, canTrigger ? 63 : 0);
    }
}
