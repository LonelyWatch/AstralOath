using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;

public sealed class BattleRelease7CoreTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnyDeathPassiveAppliesOnceIncludingDeathsOnTheHoldersSide(bool ownSide)
    {
        var hit = S(ownSide ? "enemy.s1" : "ally0.s1", 1, "all_enemies", true);
        var passive = S("hero.s2", 2, "passive");
        passive.cooldownTurns = 1;
        var data = D([hit, passive], [
            E(hit.id, 1, "impact", "fixed_damage", value: 2000),
            E(passive.id, 1, "after_any_unit_defeated", "readiness", "self", 1500),
            E(passive.id, 2, "after_any_unit_defeated", "apply_status", "self", 5000, "AttackUp", 1)]);
        var match = ownSide ? AllyDeathMatch(data) :
            F(data, first: "ally0", enemyMaximum: 1000, otherEnemies: 2, allies: 1);
        var result = Act(match, hit.id);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.UnitDefeated);
        var push = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero");
        Assert.Equal("hero", push.TargetId);
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.StatusApplied &&
            e.StatusKind == BattleStatusKind.AttackUp && e.TargetId == "hero");
        Assert.Equal(1, result.Snapshot.GetUnit("hero").GetCooldown(passive.id));
    }

    [Fact]
    public void SoulRemovalTargetsTheEnemyPoolAndPublishesItsNewClampedAmount()
    {
        var attack = S("hero.s3", 3, "one_enemy", true);
        attack.soulGain = 2;
        var data = D([attack], [E(attack.id, 1, "impact", "damage"),
            E(attack.id, 2, "after_attack", "reduce_enemy_soul", "targets", 20)]);
        var result = Act(Match(data, rules: new BattleFlowRules(initialAllySoul: 3, initialEnemySoul: 16)), attack.id, "enemy");
        Assert.Equal(0, result.Snapshot.GetSoul(BattleSide.Enemy));
        Assert.Equal(5, result.Snapshot.GetSoul(BattleSide.Ally));
        var soul = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.SoulChanged && e.Side == BattleSide.Enemy);
        Assert.Equal(0, soul.Amount);
    }

    [Fact]
    public void ReadyEvasionOnlyAppliesWhileReadyAndNeverReusesTheCounterReaction()
    {
        var incoming = S("enemy.s1", 1, "one_enemy", true);
        var basic = S("hero.s1", 1, "one_enemy", true);
        var ready = S("hero.s3", 3, "one_enemy", true);
        ready.cooldownTurns = 5;
        var crossedThreshold = false;
        for (ulong seed = 1; seed <= 24; seed++)
        {
            BattleHitKind Hit(bool cooling)
            {
                var rows = new List<BattleCatalogData.EffectRow> {
                    E(incoming.id, 1, "impact", "damage"),
                    E(basic.id, 1, "impact", "damage"),
                    E(ready.id, 1, "impact", "ready_evasion", "self", 5000)
                };
                if (cooling) rows.Add(E(ready.id, 2, "battle_start", "opening_max_cooldown", "self"));
                var data = D([incoming, basic, ready], rows.ToArray());
                var match = F(data, seed: seed, first: "enemy");
                Assert.Equal(cooling ? 5 : 0, match.Snapshot.GetUnit("hero").GetCooldown(ready.id));
                var result = Act(match, incoming.id, "hero");
                Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.Action &&
                    e.SourceId == "hero" && e.Origin == BattleActionOrigin.Counter);
                return Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).HitKind;
            }
            var cooling = Hit(true);
            var open = Hit(false);
            Assert.NotEqual(BattleHitKind.Miss, cooling);
            crossedThreshold |= open == BattleHitKind.Miss;
        }
        Assert.True(crossedThreshold);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EnemySoulDrainDoesNotRequireAHitOrLivingTarget(bool miss)
    {
        var attack = S("hero.s3", 3, "one_enemy", true);
        var passive = S("enemy.s2", 2, "passive");
        var data = D([attack, passive], [E(attack.id, 1, "impact", "damage"),
            E(attack.id, 2, "after_attack", "reduce_enemy_soul", "targets", 20),
            E(passive.id, 1, "passive", "passive_evasion", "self", miss ? 10000 : 0)]);
        var result = Act(F(data, enemyHealth: miss ? 20000 : 1), attack.id, "enemy");
        Assert.Equal(miss, Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).HitKind == BattleHitKind.Miss);
        Assert.Equal(miss, result.Snapshot.GetUnit("enemy").IsAlive);
        Assert.Equal(60, result.Snapshot.GetSoul(BattleSide.Enemy));
    }

    private static BattleMatch AllyDeathMatch(BattleCatalogData data)
    {
        BattleUnit Create(string id, BattleSide side, int position, int speed, int health)
        {
            var skills = data.skills.Where(s => s.heroId == id).Select(s => s.id);
            return BattleUnit.CreateMonster(id,
                new MonsterDefinition(id, id, BattleElement.Dark, new BattleUnitForm("normal", id, skills)),
                new BattleSlot(side, position), 60, MonsterRank.Normal, new BattleStats(1000, health, 300, speed, 0, 15000));
        }
        return new BattleMatch("b07-any-ally-death", BattlePreviewFactory.RulesVersion, 17,
            new BattleFormation([Create("hero", BattleSide.Ally, 1, 1, 10000),
                Create("sacrifice", BattleSide.Ally, 2, 1, 1000), Create("enemy", BattleSide.Enemy, 1, 501, 10000)]),
            new BattleSkillResolver(data, randomDualChanceBp: 0));
    }
}


