using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;

namespace AstralOath.Server.Tests;

public sealed class GearBattleTests
{
    private const string Lead = "ally-1", Helper = "ally-2", Target = "enemy-1";

    // 水扇饮料以技能的全体目标类型为准，每个目标各有一段独立的附加伤害。
    [Fact]
    public void DrinkDamagesEveryAreaTargetAndNeverProcsOnSingleAttacks()
    {
        var single = Cast(Duel(artifact: "efr10", artifactLevel: 30), "lead.s1", Target);
        Assert.Single(single.Events, e => e.Kind == BattleFlowEventKind.Damage);
        var area = Cast(Duel(area: true, artifact: "efr10", artifactLevel: 30), "lead.s1", Target);
        var hits = area.Events.Where(e => e.Kind == BattleFlowEventKind.Damage).ToArray();
        Assert.Equal(4, hits.Length);
        Assert.Equal(2, hits.Count(e => e.TargetId == Target));
        Assert.Equal(2, hits.Count(e => e.TargetId == "enemy-2"));
        Assert.Single(area.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered);
    }

    // version 是 uint 对局规则号，independent 表示是否独立计算。返回 void，检查技能及神器各一段追加伤害。
    [Theory]
    [InlineData(39u, false)]
    [InlineData(40u, false)]
    [InlineData(41u, false)]
    [InlineData(42u, true)]
    [InlineData(43u, true)]
    public void AdditionalDamageHasIndependentSkillAndDrinkHits(uint version, bool independent)
    {
        var battle = Duel(area: true, artifact: "efr10", artifactLevel: 30, rulesVersion: version,
            edit: data => data.effects = [.. data.effects, E("lead.s1", 3, "after_attack", "fixed_damage", value: 400)]);
        Seed(battle, Target, BattleStatusKind.DamageLimit, 2, 1000);
        Seed(battle, Target, BattleStatusKind.Barrier, 2, 1100);
        var result = Cast(battle, "lead.s1", Target);
        var hits = result.Events.Where(e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == Target).ToArray();
        Assert.Equal(3, hits.Length);
        Assert.Equal(0, hits[0].Amount);
        Assert.Equal(independent ? 300 : 0, hits[1].Amount);
        Assert.Equal(independent, hits[2].Amount > 0);
        Assert.Equal(independent ? 0 : 100, result.Snapshot.GetUnit(Target).Barrier);
        Assert.Equal(10000 - hits.Sum(h => h.Amount), result.Snapshot.GetUnit(Target).CurrentHealth);
    }

    // 无参数。返回 void，群攻主击已击杀的单位不能再承受技能及神器追加伤害。
    [Fact]
    public void AdditionalDamageHasIndependentDefeatChecks()
    {
        var battle = Duel(area: true, artifact: "efr10", artifactLevel: 30, edit: data =>
        {
            data.skills[0].attackRateBp = 100000;
            data.effects = [.. data.effects, E("lead.s1", 3, "after_attack", "fixed_damage", value: 400)];
        });
        var result = Cast(battle, "lead.s1", Target);
        Assert.Equal(2, result.Events.Count(e => e.Kind == BattleFlowEventKind.UnitDefeated));
        Assert.Equal(2, result.Events.Count(e => e.Kind == BattleFlowEventKind.Damage));
    }

    [Fact]
    public void DrinkRequiresAnAllEnemySkillEvenWithIdenticalTargets()
    {
        var two = Cast(Duel(area: true, artifact: "efr10", artifactLevel: 30,
            edit: data => data.skills[0].target = "two_enemies"), "lead.s1", Target);
        Assert.Equal(2, two.Events.Count(e => e.Kind == BattleFlowEventKind.Damage));
        Assert.DoesNotContain(two.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered);
        var oneLeft = Cast(Duel(artifact: "efr10", artifactLevel: 30,
            edit: data => data.skills[0].target = "all_enemies"), "lead.s1", Target);
        Assert.Equal(2, oneLeft.Events.Count(e => e.Kind == BattleFlowEventKind.Damage));
    }

    [Fact]
    public void BloodyRoseImprovesTheSkillsOwnSingleTargetDebuffsOnly()
    {
        bool Applied(ulong seed, bool area, string? artifact)
        {
            var battle = Duel(target: ["resistance", "resistance", "resistance"], seed: seed, area: area,
                artifact: artifact, artifactLevel: artifact == null ? 0 : 30, edit: data =>
                {
                    var slow = E("lead.s1", 3, "after_attack", "apply_status", "targets", 3000, "SpeedDown", 2);
                    data.effects = [.. data.effects, slow];
                });
            return Cast(battle, "lead.s1", Target).Snapshot.GetUnit(Target).GetStatus(BattleStatusKind.SpeedDown) != null;
        }
        bool improved = false;
        for (ulong seed = 1; seed <= 16; seed++)
        {
            Assert.Equal(Applied(seed, true, null), Applied(seed, true, "efm14"));
            improved |= !Applied(seed, false, null) && Applied(seed, false, "efm14");
        }
        Assert.True(improved);
    }

    private static BattleOwnedHero Hero(string id, string[]? sets, ArtifactTemplate? artifact = null, int artifactLevel = 0) => new(id, 60, 6, 0, artifact, artifactLevel, (sets ?? [])
        .SelectMany(s => Enumerable.Repeat(new EquipmentPiece(s, new("attack", 0), []), EquipmentSets.Pieces(s))).ToArray());

    // Isolate equipment from skill modifiers while exercising real owned-hero construction and Submit.
    internal static BattleMatch Duel(string[]? lead = null, string[]? target = null, string[]? helper = null,
        bool area = false, BattleMode mode = BattleMode.Pvp, ulong seed = 17, Action<BattleCatalogData>? edit = null,
        string? artifact = null, uint rulesVersion = BattlePreviewFactory.RulesVersion, int artifactLevel = 0,
        string? defenderArtifact = null)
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
        var item = artifact == null ? null : AstralOath.Server.Battle.ArtifactCatalogReader.Load().Get(artifact);
        if (!string.IsNullOrEmpty(item?.HeroClass)) data.heroes[0].heroClass = item.HeroClass;
        var allies = new List<BattleOwnedHero> { Hero("lead", lead, item, artifactLevel) };
        if (helper != null) allies.Add(Hero("helper", helper));
        var defense = defenderArtifact == null ? null : AstralOath.Server.Battle.ArtifactCatalogReader.Load().Get(defenderArtifact);
        if (!string.IsNullOrEmpty(defense?.HeroClass)) data.heroes[1].heroClass = defense.HeroClass;
        var defenders = new List<BattleOwnedHero> { Hero("target", target, defense, defense == null ? 0 : 30) };
        if (area) defenders.Add(Hero("target", target));
        return BattlePreviewFactory.CreateOwnedDuel("gear", seed, data, allies, defenders, mode: mode, rulesVersion: rulesVersion);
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

    // 用 version、shield、blocked 对比两个规则版本在护盾与禁疗下的预期治疗量 expected，返回 void。
    [Theory]
    [InlineData(40u, 871, false, 374)]
    [InlineData(40u, 1871, false, 374)]
    [InlineData(40u, 871, true, 0)]
    [InlineData(39u, 871, false, 200)]
    [InlineData(39u, 1871, false, 0)]
    public void LifestealCountsAbsorbedDamageAndHonorsHealingPrevention(uint version, int shield, bool blocked, int expected)
    {
        var battle = Duel(["lifesteal"], edit: SetupTurn, rulesVersion: version);
        Cast(battle, "lead.s3");
        Seed(battle, Target, BattleStatusKind.Barrier, 2, shield);
        if (blocked) Seed(battle, Lead, BattleStatusKind.Unhealable, 2);
        var result = Cast(battle, "lead.s1", Target);
        Assert.Equal(10000 - (1871 - shield), result.Snapshot.GetUnit(Target).CurrentHealth);
        Assert.Equal(5000 + expected, result.Snapshot.GetUnit(Lead).CurrentHealth);
    }

    // version 为 uint 战斗规则，hp、shield、amount、healing 均为 int，依次表示当前血量、护盾、扣盾后伤害和吸血。返回 void，核对不死的伤害口径与最低血量。
    [Theory]
    [InlineData(47u, 1, 0, 0, 0)]
    [InlineData(48u, 1, 0, 1871, 374)]
    [InlineData(48u, 200, 871, 1000, 374)]
    [InlineData(48u, 1, 1871, 0, 374)]
    public void ImmortalTargetPreservesTheHit(uint version, int hp, int shield, int amount, int healing)
    {
        var battle = Duel(["lifesteal"], edit: SetupTurn, rulesVersion: version);
        Cast(battle, "lead.s3");
        BattleB09DeathTests.SetHealth(battle, Target, hp);
        Seed(battle, Target, BattleStatusKind.Immortality, 2);
        if (shield > 0) Seed(battle, Target, BattleStatusKind.Barrier, 2, shield);
        var result = Cast(battle, "lead.s1", Target);
        var hit = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == Target);
        Assert.Equal(amount, hit.Amount);
        Assert.Equal(shield < 1871, hit.ImmortalityPreventedLethalDamage);
        Assert.Equal(1, hit.RemainingHealth);
        Assert.Equal(1, result.Snapshot.GetUnit(Target).CurrentHealth);
        Assert.Equal(0, result.Snapshot.GetUnit(Target).Barrier);
        Assert.Equal(5000 + healing, result.Snapshot.GetUnit(Lead).CurrentHealth);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.UnitDefeated);
    }

    // version 为 uint 战斗规则，guardHp、targetHp 为 int 分摊者与主目标生命，revive 为 bool 是否带苏醒，kills 为 int 击杀数，reward 为 bool 是否触发技能。返回 void。
    [Theory]
    [InlineData(47u, 100, 10000, false, 1, false)]
    [InlineData(48u, 100, 10000, false, 1, true)]
    [InlineData(48u, 100, 10000, true, 1, true)]
    [InlineData(48u, 100, 100, false, 2, true)]
    [InlineData(48u, 10000, 10000, false, 0, false)]
    public void SharedDamageCreditsTheKillingSkill(uint version, int guardHp, int targetHp, bool revive, int kills, bool reward)
    {
        const string guard = "enemy-2";
        var battle = Duel(area: true, rulesVersion: version, artifact: "ef313", artifactLevel: 30, edit: data =>
        {
            data.skills[0].target = "one_enemy";
            var onKill = E("lead.s1", 3, "after_attack", "grant_soul", "self", 7);
            onKill.condition = "defeated_target";
            data.effects = [.. data.effects, onKill];
        });
        BattleB09DeathTests.SetHealth(battle, guard, guardHp);
        BattleB09DeathTests.SetHealth(battle, Target, targetHp);
        Seed(battle, guard, BattleStatusKind.Escort, 2, 4000);
        if (revive) Seed(battle, guard, BattleStatusKind.ReviveBuff, 2, 3000);
        var result = Cast(battle, "lead.s1", Target);
        Assert.Equal(kills, result.Events.Count(e => e.Kind == BattleFlowEventKind.UnitDefeated && e.SourceId == Lead));
        // 满级鬼怪明灯为每名阵亡敌人提供一个灵魂，防止分摊者在即时回调与技能收尾重复记账。
        var soul = result.Events.Where(e => e.Kind == BattleFlowEventKind.SoulChanged).Select(e => e.Amount).ToArray();
        Assert.Equal(kills + (reward ? 1 : 0), soul.Length);
        Assert.Equal(kills + (reward ? 7 : 0), soul.LastOrDefault());
        Assert.Equal(revive || guardHp == 10000, result.Snapshot.GetUnit(guard).IsAlive);
    }

    // 无参数，返回 void。即使攻击伤害超过剩余血量，溢出的部分仍不能用于吸血。
    [Fact]
    public void LifestealStillExcludesOverkill()
    {
        var battle = Duel(["lifesteal"], edit: data =>
        {
            SetupTurn(data);
            data.skills[0].attackRateBp = 60000;
        });
        Cast(battle, "lead.s3");
        var result = Cast(battle, "lead.s1", Target);
        Assert.Equal(0, result.Snapshot.GetUnit(Target).CurrentHealth);
        Assert.Equal(7000, result.Snapshot.GetUnit(Lead).CurrentHealth);
    }

    // kind 为 BattleStatusKind 保护类型，version 为 uint 规则号，expected 为 int 应得治疗量。返回 void，核对吸血与防护原因。
    [Theory]
    [InlineData(BattleStatusKind.Invincible, 45u, 374)]
    [InlineData(BattleStatusKind.SkillNullifier, 45u, 0)]
    [InlineData(BattleStatusKind.Invincible, BattlePreviewFactory.RulesVersion, 374)]
    [InlineData(BattleStatusKind.SkillNullifier, BattlePreviewFactory.RulesVersion, 374)]
    public void LifestealPreservesProtectedHit(BattleStatusKind kind, uint version, int expected)
    {
        var battle = Duel(["lifesteal"], edit: SetupTurn, rulesVersion: version);
        var start = Cast(battle, "lead.s3");
        Assert.DoesNotContain(start.Events, e => e.Kind == BattleFlowEventKind.Healing);
        Seed(battle, Target, kind, 2);
        Seed(battle, Target, BattleStatusKind.Barrier, 2, 500);
        var result = Cast(battle, "lead.s1", Target);
        var damage = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage);
        Assert.Equal(0, damage.Amount);
        Assert.Equal(BattleHitKind.Normal, damage.HitKind);
        Assert.Equal(10000, result.Snapshot.GetUnit(Target).CurrentHealth);
        Assert.Equal(500, result.Snapshot.GetUnit(Target).Barrier);
        Assert.Equal(5000 + expected, result.Snapshot.GetUnit(Lead).CurrentHealth);
        Assert.Equal(expected == 0 ? (BattleStatusKind?)null : kind, damage.StatusKind);
        Assert.Null(result.Snapshot.GetUnit(Target).GetStatus(BattleStatusKind.SkillNullifier));
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.BarrierAbsorbed);
    }

    // version 为 uint 规则号，alsoNullified 为 bool 是否还有技能免伤，expected 为 int 吸血量。返回 void，单独的魔力屏障仍沿用资源规则。
    [Theory]
    [InlineData(45u, true, 0)]
    [InlineData(BattlePreviewFactory.RulesVersion, false, 0)]
    [InlineData(BattlePreviewFactory.RulesVersion, true, 374)]
    public void NullifierRetainsItsDamageBasisWhenMagicBarrierAlsoTriggers(uint version, bool alsoNullified, int expected)
    {
        var battle = Duel(["lifesteal"], rulesVersion: version, edit: data =>
        {
            SetupTurn(data);
            var target = data.heroes.Single(row => row.id == "target");
            target.resourceKind = "fighting_spirit";
            target.resourceOpeningGain = target.resourceMaximum = 100;
            data.effects = [.. data.effects, E("target.s1", 3, "impact", "resource_nullifier", "self", 10)];
        });
        Cast(battle, "lead.s3");
        Seed(battle, Target, BattleStatusKind.MagicBarrier, 2);
        if (alsoNullified) Seed(battle, Target, BattleStatusKind.SkillNullifier, 2);
        var result = Cast(battle, "lead.s1", Target);
        var target = result.Snapshot.GetUnit(Target);
        Assert.Equal(90, target.Resource.Amount);
        Assert.Equal(target.MaximumHealth, target.CurrentHealth);
        Assert.Null(target.GetStatus(BattleStatusKind.SkillNullifier));
        Assert.Equal(expected, result.Snapshot.GetUnit(Lead).CurrentHealth - 5000);
    }

    // 参数 operation 为 string 吸血技能类型，protection 为 BattleStatusKind 防护状态。返回 void，验证受保护的两名敌人按两份伤害吸血，伤口仍为零。
    [Theory]
    [InlineData("lifesteal", BattleStatusKind.Invincible)]
    [InlineData("team_lifesteal", BattleStatusKind.Invincible)]
    [InlineData("lowest_health_ally_lifesteal", BattleStatusKind.Invincible)]
    [InlineData("lifesteal", BattleStatusKind.SkillNullifier)]
    [InlineData("team_lifesteal", BattleStatusKind.SkillNullifier)]
    [InlineData("lowest_health_ally_lifesteal", BattleStatusKind.SkillNullifier)]
    public void LifestealSkillsCountEachProtectedTargetOnceAndLeaveInjuryAtZero(string operation, BattleStatusKind protection)
    {
        var battle = Duel(["injury"], area: true, edit: data =>
        {
            SetupTurn(data);
            data.effects = [.. data.effects, E("lead.s1", 3, "after_attack", operation, "self", 3000)];
        });
        Cast(battle, "lead.s3");
        Seed(battle, Target, protection, 2);
        Seed(battle, "enemy-2", BattleStatusKind.Barrier, 2, 6000);
        var result = Cast(battle, "lead.s1", Target);
        Assert.Equal(1123, Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Healing).Amount);
        Assert.Equal(6000 - 1871, result.Snapshot.GetUnit("enemy-2").Barrier);
        Assert.All(result.Snapshot.Units.Where(u => u.Slot.Side == BattleSide.Enemy), u =>
        {
            Assert.Equal(0, u.InjuryAmount);
            Assert.Equal(10000, u.CurrentHealth);
        });
    }

    // 参数 artifact 为神器模板 ID，guard 为保护效果。返回 void，按同一攻击在无保护时的实际吸血量校验神器。
    [Theory]
    [InlineData("efw01", BattleStatusKind.Barrier)]
    [InlineData("efw01", BattleStatusKind.Invincible)]
    [InlineData("efr01", BattleStatusKind.Barrier)]
    [InlineData("efr01", BattleStatusKind.Invincible)]
    [InlineData("efr01", BattleStatusKind.SkillNullifier)]
    [InlineData("efw01", BattleStatusKind.SkillNullifier)]
    public void LifestealArtifactsRecoverTheSameAmountThroughProtection(string artifact, BattleStatusKind guard)
    {
        int Healing(bool protect)
        {
            var battle = Duel(artifact: artifact, edit: SetupTurn);
            Cast(battle, "lead.s3");
            if (protect) Seed(battle, Target, guard, 2, guard == BattleStatusKind.Barrier ? 6000 : 0);
            var result = Cast(battle, "lead.s1", Target);
            if (protect) Assert.Equal(10000, result.Snapshot.GetUnit(Target).CurrentHealth);
            return Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Healing).Amount;
        }
        Assert.Equal(Healing(false), Healing(true));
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

    // 无参数，无返回值。核对复活套装只在复活成功后基于原行动条增加一次进度。
    [Fact]
    public void RevenantPushesOnceAfterRevivalAndNotOnTheOpeningTurn()
    {
        var battle = Duel(target: ["revenant"], edit: data => data.skills[0].attackRateBp = 60000);
        Assert.DoesNotContain(battle.OpeningEvents, e => e.Kind == BattleFlowEventKind.ReadinessChanged);
        int original = battle.Snapshot.GetUnit(Target).ReadinessBp;
        Seed(battle, Target, BattleStatusKind.ReviveBuff, 2, 3000);
        var result = Cast(battle, "lead.s1", Target);
        var revive = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.UnitRevived);
        var push = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged);
        Assert.True(push.Sequence > revive.Sequence);
        Assert.Equal(Target, push.TargetId);
        Assert.Equal(battle.Snapshot.GetUnit(Target).ReadinessBp, push.Amount);
        Assert.Equal(original + 5000, push.Amount);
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

    // 无参数。返回 void。反击强化和埃布利斯同时符合条件时，持有者每次受击只出手一次，另一名队友仍可独立反击。
    [Fact]
    public void CounterSourcesShareOneResponsePerHero()
    {
        for (ulong seed = 1; seed <= 32; seed++)
        {
            var battle = Duel(target: ["counter"], area: true, seed: seed, defenderArtifact: "efk02");
            Seed(battle, Target, BattleStatusKind.Counter, 2, 10000);
            Seed(battle, "enemy-2", BattleStatusKind.Counter, 2, 10000);
            var result = Cast(battle, "lead.s1", Target);
            var counters = result.Events.Where(e => e.Kind == BattleFlowEventKind.Action && e.Origin == BattleActionOrigin.Counter);
            Assert.Equal(new[] { Target, "enemy-2" }, counters.Select(e => e.SourceId).OrderBy(id => id));
            Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered && e.SourceId == Target);
        }
    }

    // forced 是 bool，是否由技能指定夹攻。返回 void。主攻与夹攻满足同一反击条件时，应先打完夹攻并只反击主攻者一次。
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DualAndPrimaryShareOneCounterWithPriorityForTheInitiator(bool forced)
    {
        var battle = Duel(helper: [], edit: data =>
        {
            data.skills = [.. data.skills, S("target.s2", 2, "passive"), S("helper.s2", 2, "passive")];
            data.effects = [.. data.effects, E("target.s2", 1, "on_ally_attacked", "counter_any_ally", "self", 1),
                E("helper.s2", 1, "passive", "passive_dual_chance", "self", 10000)];
            if (forced)
                data.effects = [.. data.effects, E("lead.s1", 3, "after_attack", "force_dual_exclusive", "self")];
        });
        Seed(battle, Lead, BattleStatusKind.Counter, 2, 10000);
        Seed(battle, Helper, BattleStatusKind.Counter, 2, 10000);
        var actions = Cast(battle, "lead.s1", Target).Events.Where(e => e.Kind == BattleFlowEventKind.Action).ToArray();
        Assert.Equal(new[] { BattleActionOrigin.Primary, BattleActionOrigin.DualAttack, BattleActionOrigin.Counter },
            actions.Select(e => e.Origin));
        Assert.Equal(Lead, actions.Last().TargetId);
    }

    // 无参数，返回 void。主攻命中但夹攻未命中时，闪避反击只选夹攻者。
    [Fact]
    public void EvasionCounterSelectsTheOnlyMissedAttacker()
    {
        var battle = Duel(helper: [], edit: data =>
        {
            data.skills = [.. data.skills, S("target.s3", 3, "self")];
            data.effects = [.. data.effects, E("lead.s1", 3, "after_attack", "force_dual_exclusive", "self"),
                E("helper.s1", 3, "impact", "forced_miss", "self", 1),
                E("target.s3", 1, "impact", "ready_evasion_counter", "self", 1)];
        });
        var result = Cast(battle, "lead.s1", Target);
        var counter = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Action && e.Origin == BattleActionOrigin.Counter);
        Assert.Equal(Helper, counter.TargetId);
    }

    // suppressed 为 bool，是否禁止反击。返回 void。两位受击者分别反击后才结算受击型追加，禁止反击不会拦截追加。
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DefensiveExtrasFollowCountersAndNeverStartASecondCounterChain(bool suppressed)
    {
        var battle = Duel(area: true, edit: data =>
        {
            data.skills = [.. data.skills, S("target.s2", 2, "passive")];
            data.effects = [.. data.effects, E("target.s2", 1, "after_received_aoe", "trigger_skill", "attacker", 1)];
            if (suppressed) data.effects = [.. data.effects, E("lead.s1", 3, "impact", "suppress_counter", "self", 1)];
        });
        Seed(battle, Lead, BattleStatusKind.Counter, 2, 10000);
        Seed(battle, Target, BattleStatusKind.Counter, 2, 10000);
        Seed(battle, "enemy-2", BattleStatusKind.Counter, 2, 10000);
        var actions = Cast(battle, "lead.s1", Target).Events.Where(e => e.Kind == BattleFlowEventKind.Action).Skip(1);
        Assert.Equal(Enumerable.Repeat(BattleActionOrigin.Counter, suppressed ? 0 : 2)
            .Concat(Enumerable.Repeat(BattleActionOrigin.ExtraAttack, 2)), actions.Select(e => e.Origin));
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
