using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleB08RulesTests;

public sealed class BattleB11ReactionTests
{
    internal static BattleMatch Start(BattleCatalogData data, string first = "hero", int allies = 0,
        int enemies = 0, int heroHealth = 10000, int enemyHealth = 10000, int allyHealth = 10000,
        int otherHealth = 10000, int defense = 0, int resistance = 0, ulong seed = 17,
        int heroSpeed = 1, int enemySpeed = 1, bool wind = false, bool mixed = false, int allyMaxHealth = 10000,
        uint rulesVersion = BattlePreviewFactory.RulesVersion)
    {
        BattleUnit Make(string id, BattleSide side, int position, int hp, int speed)
        {
            string[] ids = data.skills.Where(row => row.heroId == id).OrderBy(row => row.slot)
                .Select(row => row.id).ToArray();
            var form = new BattleUnitForm("normal", id, ids.Length == 0 ? ["idle"] : ids);
            int maxHp = id.StartsWith("ally", StringComparison.Ordinal) ? allyMaxHealth : 10000;
            var element = wind && !(id == "ally0" && mixed) ? BattleElement.Wind : BattleElement.Dark;
            var unit = BattleUnit.CreateMonster(id, new MonsterDefinition(id, id, element, form),
                new BattleSlot(side, position), 60, MonsterRank.Normal,
                new BattleStats(id == "ally0" ? 1100 : 1000, maxHp, defense, id == first ? 500 : speed, critChanceBp: 10000,
                    effectResistanceBp: resistance));
            unit.ApplyDamage(maxHp - hp);
            return unit;
        }
        var units = new List<BattleUnit>
        {
            Make("hero", BattleSide.Ally, 1, heroHealth, heroSpeed),
            Make("enemy", BattleSide.Enemy, 1, enemyHealth, enemySpeed)
        };
        for (int i = 0; i < allies; i++) units.Add(Make("ally" + i, BattleSide.Ally, i + 2, allyHealth, 1));
        for (int i = 0; i < enemies; i++) units.Add(Make("other" + i, BattleSide.Enemy, i + 2, otherHealth, 1));
        return new BattleMatch("b11-reactions", rulesVersion, seed, new BattleFormation(units),
            new BattleSkillResolver(data, enhancementRank: (_, id) => data.enhancements.Count(row => row.skillId == id),
                randomDualChanceBp: 0), new BattleFlowRules(openingReadinessMaxBp: 0, initialAllySoul: 30));
    }

    internal static BattleCommandResult Cast(BattleMatch m, string skill, string? target = null, bool burn = false)
    {
        var s = m.Snapshot;
        ulong sequence = s.LastCommandSequence + 1;
        var result = m.Submit(new BattleSkillCommand(s.BattleId, s.RulesVersion, sequence, "b11-" + sequence,
            s.CurrentActorId, skill, target!, burn));
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        return result;
    }

    [Theory]
    [InlineData(true, false, 1000)]
    [InlineData(true, true, 1550)]
    [InlineData(false, false, 0)]
    public void ReactionUsesDistinctRecipientsNotDamageRows(bool followUp, bool enhanced, int healing)
    {
        var lead = S("enemy.s1", 1, "one_enemy", true);
        var follow = S("enemy.s4", 4, "all_enemies", true);
        follow.hidden = true;
        var passive = S("hero.s2", 2, "passive");
        var rows = new List<BattleCatalogData.EffectRow>
        {
            E(lead.id, 1, "impact", "damage"), E(follow.id, 1, "impact", "damage"), E(follow.id, 2, "impact", "damage"),
            E(passive.id, 1, "after_team_attacked", "reaction_team_heal", "allies", 500),
            E(passive.id, 2, "after_team_attacked", "reaction_team_readiness", "allies", 500)
        };
        if (followUp) rows.Add(E(lead.id, 2, "after_attack", "trigger_skill", "self", 4));
        var data = D([lead, follow, passive], rows.ToArray());
        if (enhanced) data.enhancements = [new() { skillId = passive.id, kind = "healing_bp", step = 1, value = 5500 }];
        var m = Start(data, "enemy", allies: 1, heroHealth: 7500, allyHealth: 7500, defense: 3000);
        Seed(m, "ally0", BattleStatusKind.Unhealable, 3);
        Seed(m, "hero", BattleStatusKind.Restrict, 3);
        var before = m.Snapshot.GetUnit("ally0").ReadinessBp;
        var result = Cast(m, lead.id, "hero");
        Assert.Equal(healing, result.Events.Where(x => x.Kind == BattleFlowEventKind.Healing).Sum(x => x.Amount));
        if (!followUp) return;
        Assert.Single(result.Events, x => x.Kind == BattleFlowEventKind.Healing && x.TargetId == "hero");
        var readiness = Assert.Single(result.Events, x => x.Kind == BattleFlowEventKind.ReadinessChanged && x.SourceId == "hero");
        Assert.Equal("ally0", readiness.TargetId);
        Assert.Equal(before + 1000, readiness.Amount);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void CounterAndDualEachTriggerOneHealButOrdinaryHitDoesNot(bool counter, bool dual)
    {
        var attack = S("hero.s1", 1, "one_enemy", true);
        var basic = S("enemy.s1", 1, "one_enemy", true);
        var helper = S("other0.s1", 1, "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        var rows = new List<BattleCatalogData.EffectRow>
        {
            E(attack.id, 1, "impact", "damage"), E(basic.id, 1, "impact", "damage"),
            E(helper.id, 1, "impact", "damage"),
            E(passive.id, 1, "after_team_attacked", "reaction_team_heal", "allies", 500)
        };
        if (dual) rows.Add(E(basic.id, 2, "after_attack", "force_dual_exclusive", "self"));
        var m = Start(D([attack, basic, helper, passive], rows.ToArray()), counter ? "hero" : "enemy",
            enemies: 1, heroHealth: 7000, defense: 300);
        if (counter) Seed(m, "enemy", BattleStatusKind.Counter, 3, 10000);
        var result = counter ? Cast(m, attack.id, "enemy") : Cast(m, basic.id, "hero");
        Assert.Equal(counter || dual ? 500 : 0,
            result.Events.Where(x => x.Kind == BattleFlowEventKind.Healing && x.SourceId == "hero").Sum(x => x.Amount));
    }

    [Theory]
    [InlineData(false, 1600)]
    [InlineData(true, 2400)]
    public void EnemyDefeatHealingSharesOneCooldownForMultipleDeaths(bool enhanced, int expected)
    {
        var attack = S("hero.s1", 1, "all_enemies", true);
        var passive = S("hero.s2", 2, "passive");
        passive.cooldownTurns = 1;
        var data = D([attack, passive], [E(attack.id, 1, "impact", "damage"),
            E(passive.id, 1, "after_unit_defeated", "death_target_heal", "allies", 1600)]);
        if (enhanced) data.enhancements = [new() { skillId = passive.id, kind = "healing_bp", step = 1, value = 5000 }];
        var result = Cast(Start(data, allies: 1, enemies: 1, heroHealth: 5000, allyHealth: 5000,
            enemyHealth: 1, otherHealth: 1), attack.id);
        Assert.Equal(2, result.Events.Count(x => x.Kind == BattleFlowEventKind.UnitDefeated));
        var heals = result.Events.Where(x => x.Kind == BattleFlowEventKind.Healing).ToArray();
        Assert.Equal(2, heals.Length);
        Assert.All(heals, e => Assert.Equal(expected, e.Amount));
        Assert.Single(result.Events, x => x.Kind == BattleFlowEventKind.CooldownChanged && x.SkillId == passive.id && x.Amount == 1);
    }

    [Theory]
    [InlineData("self", false)]
    [InlineData("self", true)]
    [InlineData("ReviveBuff", false)]
    [InlineData("ReviveBuff", true)]
    [InlineData("SpiritlordProtection", false)]
    [InlineData("SpiritlordProtection", true)]
    public void EnemyAuraGuardsEveryAutoReviveAndItsFollowUps(string kind, bool blocked)
    {
        var hit = S("hero.s1", 1, "one_enemy", true);
        var aura = S("hero.s2", 2, "passive");
        var self = S("enemy.s2", 2, "passive");
        self.cooldownTurns = 3;
        var rows = new List<BattleCatalogData.EffectRow> { E(hit.id, 1, "impact", "damage") };
        if (kind == "self") rows.Add(E(self.id, 1, "on_defeated", "self_revive", "self", 3000));
        if (blocked) rows.Add(E(aura.id, 1, "passive", "block_enemy_revive", "enemies"));
        var m = Start(D(new[] { hit, aura, self }.Where(s => rows.Any(e => s.id == e.skillId)).ToArray(),
            rows.ToArray()), enemyHealth: 1, enemies: 1);
        if (kind != "self") Seed(m, "enemy", Enum.Parse<BattleStatusKind>(kind), 3, 3000);
        var result = Cast(m, hit.id, "enemy");
        Assert.Equal(!blocked, result.Snapshot.GetUnit("enemy").IsAlive);
        Assert.False(result.Snapshot.GetUnit("enemy").IsExtinct);
        Assert.Equal(blocked ? 1 : 0, result.Events.Count(IsRevivalBlocked));
        if (!blocked) return;
        Assert.DoesNotContain(result.Events, x => x.TargetId == "enemy" &&
            (x.Kind == BattleFlowEventKind.ReadinessChanged || x.Kind == BattleFlowEventKind.CooldownChanged));
    }

    // item 为战斗事件。返回 bool，区分临时禁止复活和永久灭亡。
    internal static bool IsRevivalBlocked(BattleFlowEvent item) =>
        item.Kind == BattleFlowEventKind.EffectRejected && item.EffectRejection == BattleEffectRejection.RevivalBlocked;

    // aura 为禁止范围，holder 为施加者状态，version 为战斗规则号，expected 为是否提示。未携带复活能力也应在阵亡时提示一次。
    [Theory]
    [InlineData("block_enemy_revive", "active", 43u, true)]
    [InlineData("block_all_revive", "active", 43u, true)]
    [InlineData("block_enemy_revive", "dead", 43u, false)]
    [InlineData("block_all_revive", "dead", 43u, false)]
    [InlineData("block_enemy_revive", "sealed", 43u, false)]
    [InlineData("block_all_revive", "sealed", 43u, false)]
    [InlineData("block_enemy_revive", "active", 42u, false)]
    [InlineData("block_all_revive", "active", 42u, false)]
    public void RevivalNoticeUsesTheEffectiveBanAtDeath(string aura, string holder, uint version, bool expected)
    {
        var hit = S("hero.s1", 1, "one_enemy", true);
        var passive = S("ally0.s2", 2, "passive");
        var data = D([hit, passive], [E(hit.id, 1, "impact", "damage"), E(passive.id, 1, "passive", aura, "self")]);
        var m = Start(data, allies: 1, enemies: 1, enemyHealth: 1, allyHealth: holder == "dead" ? 0 : 10000, rulesVersion: version);
        if (holder == "sealed") Seed(m, "ally0", BattleStatusKind.Seal, 2);
        var result = Cast(m, hit.id, "enemy");
        var death = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.UnitDefeated);
        Assert.False(result.Snapshot.GetUnit("enemy").IsExtinct);
        Assert.Equal(expected ? 1 : 0, result.Events.Count(IsRevivalBlocked));
        if (!expected) return;
        var notice = result.Events.Single(IsRevivalBlocked);
        Assert.Equal(death.SourceId, notice.SourceId);
        Assert.Equal(death.TargetId, notice.TargetId);
        Assert.True(notice.Sequence > death.Sequence);
        Assert.Null(notice.StatusKind);
        Assert.Null(notice.Status);
    }

    // extinct 指明技能是否附带灭亡。灭亡覆盖临时禁复活，不死未触发阵亡，两者均不重复提示。
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RevivalNoticeSkipsExtinctionAndPreventedDeath(bool extinct)
    {
        var hit = S("hero.s1", 1, "one_enemy", true);
        var aura = S("hero.s2", 2, "passive");
        var data = D([hit, aura], [E(hit.id, 1, "impact", "damage"), E(hit.id, 2, "impact", "extinction", value: 1),
            E(aura.id, 1, "passive", "block_enemy_revive", "enemies")]);
        var m = Start(data, enemyHealth: 1, enemies: 1);
        if (!extinct) Seed(m, "enemy", BattleStatusKind.Immortality, 2);
        var result = Cast(m, hit.id, "enemy");
        Assert.Equal(extinct, result.Snapshot.GetUnit("enemy").IsExtinct);
        Assert.Equal(!extinct, result.Snapshot.GetUnit("enemy").IsAlive);
        Assert.Equal(extinct ? 1 : 0, result.Events.Count(e => e.Kind == BattleFlowEventKind.UnitExtinct));
        Assert.DoesNotContain(result.Events, IsRevivalBlocked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RemovingReviveBlockerRestoresActiveReviveInTheSameSkill(bool killBlocker)
    {
        var skill = S("hero.s3", 3, "one_enemy", true);
        var aura = S("enemy.s2", 2, "passive");
        var data = D([skill, aura], [E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "after_attack", "revive", "dead_allies", 3000),
            E(aura.id, 1, "passive", "block_enemy_revive", "enemies")]);
        var m = Start(data, allies: 1, enemies: 1, allyHealth: 0, enemyHealth: killBlocker ? 1 : 10000);
        var result = Cast(m, skill.id, "enemy");
        Assert.Equal(killBlocker ? 3000 : 0, result.Snapshot.GetUnit("ally0").CurrentHealth);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void RandomReviveNeverGrantsReadinessOrNullifierToBlockedTarget(bool blocked, bool alive)
    {
        var skill = S("hero.s3", 3, "one_enemy", true);
        var aura = S("other0.s2", 2, "passive");
        var rows = new List<BattleCatalogData.EffectRow> { E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "after_attack", "revive_random_ally_on_kill", "self", 3000) };
        if (blocked) rows.Add(E(aura.id, 1, "passive", "block_enemy_revive", "enemies"));
        var m = Start(D(blocked ? [skill, aura] : [skill], rows.ToArray()), allies: 1, enemies: 1,
            allyHealth: 0, enemyHealth: 1);
        var result = Cast(m, skill.id, "enemy");
        var ally = result.Snapshot.GetUnit("ally0");
        Assert.Equal(alive, ally.IsAlive);
        Assert.Equal(alive, ally.GetStatus(BattleStatusKind.SkillNullifier) != null);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void HasteRevivesOnlyOnKillAndOnlySuccessfullyRevivedAlliesReceiveImmortality(bool killed,
        bool blocked, bool alive)
    {
        var skill = S("hero.s3", 3, "one_enemy", true);
        var aura = S("other0.s2", 2, "passive");
        var revive = E(skill.id, 2, "after_attack", "revive_all_on_kill", "dead_allies", 0, "Immortality", 1);
        revive.condition = "defeated_target";
        var rows = new List<BattleCatalogData.EffectRow> { E(skill.id, 1, "impact", "damage"), revive };
        if (blocked) rows.Add(E(aura.id, 1, "passive", "block_enemy_revive", "enemies"));
        var m = Start(D(blocked ? [skill, aura] : [skill], rows.ToArray()),
            allies: 2, enemies: 1, allyHealth: 0, enemyHealth: killed ? 1 : 10000);
        var result = Cast(m, skill.id, "enemy");
        Assert.Null(result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Immortality));
        foreach (string id in new[] { "ally0", "ally1" })
        {
            var ally = result.Snapshot.GetUnit(id);
            Assert.Equal(alive ? 1 : 0, ally.CurrentHealth);
            Assert.Equal(alive ? 1 : 0, ally.GetStatus(BattleStatusKind.Immortality)?.RemainingTurns ?? 0);
        }
    }

    [Theory]
    [InlineData(false, true, 0)]
    [InlineData(true, false, 0)]
    [InlineData(true, true, 1)]
    public void AdditionalAttackNeedsActualDispelAndBurnSkipsResistance(bool buff, bool burn, int expected)
    {
        var skill = S("hero.s1", 1, "one_enemy", true);
        skill.soulBurnKind = "ignore_resistance";
        skill.soulBurnCost = 10;
        var follow = S("hero.s4", 4, "one_enemy", true);
        follow.hidden = true;
        follow.casterHealthHealBp = 1000;
        var data = D([skill, follow], [E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "after_hit", "dispel", value: 1),
            E(skill.id, 3, "after_attack", "trigger_if_dispelled", "self", 4),
            E(follow.id, 1, "impact", "damage"), E(follow.id, 2, "after_attack", "heal", "allies")]);
        var m = Start(data, heroHealth: 5000, resistance: 20000);
        if (buff) Seed(m, "enemy", BattleStatusKind.AttackUp, 3, 5000);
        var result = Cast(m, skill.id, "enemy", burn);
        Assert.Equal(expected, result.Events.Count(x => x.Kind == BattleFlowEventKind.Action && x.SkillId == follow.id));
        Assert.Equal(5000 + expected * 1000, result.Snapshot.GetUnit("hero").CurrentHealth);
    }

    [Fact]
    public void BloodAuraDoublesThirdSkillAndCannotBeStripped()
    {
        Assert.True(Enum.TryParse<BattleStatusKind>("BloodAura", out var blood));
        var skill = S("hero.s3", 3, "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        var bonus = E(skill.id, 2, "impact", "damage_bonus", "self", 10000);
        bonus.condition = "caster_blood_aura";
        var data = D([skill, passive], [E(skill.id, 1, "impact", "damage"), bonus,
            E(passive.id, 1, "passive", "normal_hit_only", "self", 1),
            E(passive.id, 2, "passive", "defense_penetration", "self", 10000)]);
        int Hit(bool active, int defense)
        {
            var m = Start(data, defense: defense);
            if (active) Seed(m, "hero", blood, 2, 3000);
            var damage = Assert.Single(Cast(m, skill.id, "enemy").Events, e => e.Kind == BattleFlowEventKind.Damage);
            Assert.Equal(BattleHitKind.Normal, damage.HitKind);
            return damage.Amount;
        }
        int normal = Hit(false, 0);
        Assert.Equal(normal, Hit(false, 9000));
        Assert.InRange(Hit(true, 9000), normal * 2 - 1, normal * 2 + 1);

        var dispel = S("enemy.s3", 3, "one_enemy");
        var match = Start(D([dispel], [E(dispel.id, 1, "impact", "dispel_all")]), "enemy");
        Seed(match, "hero", blood, 2, 3000);
        Seed(match, "hero", BattleStatusKind.AttackUp, 2, 5000);
        var stripped = Cast(match, dispel.id, "hero").Snapshot.GetUnit("hero");
        Assert.Null(stripped.GetStatus(BattleStatusKind.AttackUp));
        Assert.NotNull(stripped.GetStatus(blood));
    }

    [Theory]
    [InlineData(false, 3000)]
    [InlineData(true, 4050)]
    public void AllyDeathsShareOneCooldownForBarrierImmunityAndBloodAura(bool enhanced, int barrier)
    {
        Assert.True(Enum.TryParse<BattleStatusKind>("BloodAura", out var blood));
        var hit = S("enemy.s1", 1, "all_enemies", true);
        var passive = S("hero.s2", 2, "passive");
        passive.cooldownTurns = 4;
        var data = D([hit, passive], [E(hit.id, 1, "impact", "damage"),
            E(passive.id, 1, "after_ally_defeated", "caster_health_barrier", "allies", 3000, turns: 2),
            E(passive.id, 2, "after_ally_defeated", "apply_status", "allies", 0, "Immunity", 2),
            E(passive.id, 3, "after_ally_defeated", "apply_status", "self", 3000, "BloodAura", 2)]);
        if (enhanced) data.enhancements = [new() { skillId = passive.id, step = 1, kind = "barrier_multiplier_bp", value = 3500 }];
        var m = Start(data, "enemy", allies: 2, allyHealth: 1);
        var result = Cast(m, hit.id);
        Assert.Equal(2, result.Events.Count(e => e.Kind == BattleFlowEventKind.UnitDefeated));
        var hero = result.Snapshot.GetUnit("hero");
        Assert.Equal(4, hero.GetCooldown(passive.id));
        Assert.Equal(barrier, hero.GetStatus(BattleStatusKind.Barrier)!.Strength);
        Assert.Equal(2, hero.GetStatus(BattleStatusKind.Immunity)!.RemainingTurns);
        Assert.Equal(3000, hero.GetStatus(blood)!.Strength);
        Assert.Single(result.Events, x => x.Kind == BattleFlowEventKind.CooldownChanged && x.SkillId == passive.id);
    }

    [Fact]
    public void BloodAuraAffectsActionOrderAndResistanceChecksLikeItsPrintedStats()
    {
        Assert.True(Enum.TryParse<BattleStatusKind>("BloodAura", out var blood));
        var wait = S("enemy.s1", 1, "self");
        var data = D([wait], [E(wait.id, 1, "impact", "readiness", "self")]);
        string Next(bool active)
        {
            var m = Start(data, "enemy", heroSpeed: 230);
            if (active) Seed(m, "hero", blood, 2, 3000);
            return Cast(m, wait.id).Snapshot.CurrentActorId;
        }
        Assert.Equal("enemy", Next(false));
        Assert.Equal("hero", Next(true));

        var debuff = S("hero.s1", 1, "one_enemy");
        var program = D([debuff], [E(debuff.id, 1, "impact", "apply_status", "targets", 7000, "DefenseDown", 1)]);
        bool Lands(ulong seed, BattleStatusKind? status)
        {
            var m = Start(program, resistance: 10000, seed: seed);
            if (status.HasValue) Seed(m, "hero", status.Value, 2, 3000);
            return Cast(m, debuff.id, "enemy").Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.DefenseDown) != null;
        }
        bool hit = false, resisted = false;
        for (ulong seed = 1; seed <= 36; seed++)
        {
            Assert.False(Lands(seed, null));
            bool landed = Lands(seed, blood);
            Assert.Equal(Lands(seed, BattleStatusKind.EffectivenessUp), landed);
            hit |= landed;
            resisted |= !landed;
        }
        Assert.True(hit && resisted);
    }
}
