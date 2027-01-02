using AstralOath.Shared.Battle;
using Xunit;
using static AstralOath.Server.Tests.GearBattleTests;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;

namespace AstralOath.Server.Tests;

public sealed class ArtifactDefenseTests
{
    private const string Lead = "ally-1", Helper = "ally-2", Target = "enemy-1";

    // 以真实装备和技能发动敌方攻击。artifact 为 string 神器，rate 为 int 攻击倍率，area、critical 为 bool 全体和暴击开关，
    // ally 为 string 首要受击者，seed 为 ulong 种子，prepare 为 Action<BattleMatch>? 状态准备，返回 BattleCommandResult。
    private static BattleCommandResult Hit(string artifact, int rate = 10000, bool area = false,
        bool critical = false, string ally = Lead, ulong seed = 17, Action<BattleMatch>? prepare = null)
    {
        var match = Duel(helper: [], artifact: artifact, artifactLevel: 30, seed: seed, edit: data =>
        {
            data.growthPresets.Single(p => p.id == "target").speedMilli = 310000;
            var skill = data.skills.Single(s => s.id == "target.s1");
            skill.target = area ? "all_enemies" : "one_enemy";
            skill.attackRateBp = rate;
            if (critical)
            {
                skill.alwaysCritical = true;
                data.effects = data.effects.Where(x => x.skillId != skill.id || x.operation != "normal_hit_only").ToArray();
            }
        });
        prepare?.Invoke(match);
        return Cast(match, "target.s1", ally);
    }

    // artifact 为 string 神器，area、critical 为 bool 受击类型，reduction 为 int 百分比减伤。返回 void。
    [Theory]
    [InlineData("ef501", false, false, 30)]
    [InlineData("ef502", false, false, 0)]
    [InlineData("efw12", false, false, 8)]
    [InlineData("efw20", false, false, 16)]
    [InlineData("efw20", true, false, 0)]
    [InlineData("efw11", false, true, 30)]
    [InlineData("efw11", false, false, 0)]
    [InlineData("efk13", true, false, 20)]
    [InlineData("efk13", false, false, 0)]
    [InlineData("efk08", false, false, 0)]
    public void ReductionsRespectHitTypeAndDoNotStack(string artifact, bool area, bool critical, int reduction)
    {
        var events = Hit(artifact, area: area, critical: critical).Events;
        int expected = EpicSevenCombatMath.Damage(2000, 300, 10000, 10000, 10000, 0, 0, 0,
            critical ? BattleHitKind.Critical : BattleHitKind.Normal, 15000, damageMultiplier: 1 - reduction / 100m);
        Assert.Equal(expected, Assert.Single(events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == Lead).Amount);
        if (artifact == "efk13" && area)
        {
            Assert.Equal(expected, Assert.Single(events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == Helper).Amount);
            Assert.Single(events, e => e.Kind == BattleFlowEventKind.SoulChanged && e.SourceId == Lead);
        }
    }

    // artifact 为 string 神器，rate 和 boost 为 int 攻击倍率与期望拉条，target 为 string 目标。返回 void。
    [Theory]
    [InlineData("efh03", 20000, 2000, Lead)]
    [InlineData("efh07", 10000, 2000, Lead)]
    [InlineData("efw02", 10000, 800, Lead)]
    [InlineData("efw02", 20000, 1600, Lead)]
    [InlineData("efw19", 10000, 1600, Lead)]
    [InlineData("efk05", 10000, 1000, Helper)]
    public void ReadinessAndTextComeFromHolder(string artifact, int rate, int boost, string target)
    {
        int before = 0;
        var result = Hit(artifact, rate, ally: target, prepare: m => before = m.Snapshot.GetUnit(Lead).ReadinessBp);
        var change = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged);
        Assert.Equal(Lead, change.SourceId);
        Assert.Equal(Lead, change.TargetId);
        Assert.Equal(before + boost, change.Amount);
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered && e.SourceId == Lead);
        if (artifact == "efh03") Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.Healing);
    }

    // 无参数，返回 void。核对受伤阈值、单体门槛、群体回复和护盾。
    [Fact]
    public void TriggerRestrictionsAndHealingUseActualRecipients()
    {
        Assert.DoesNotContain(Hit("efh03").Events, e => e.Kind == BattleFlowEventKind.Healing);
        Assert.DoesNotContain(Hit("efh03", 20000, prepare: b => Seed(b, Lead, BattleStatusKind.Barrier, 2, 9999)).Events,
            e => e.Kind == BattleFlowEventKind.Healing);
        Assert.DoesNotContain(Hit("efk05", area: true).Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged);
        Assert.Equal(2, Hit("efh11", area: true).Events.Count(e => e.Kind == BattleFlowEventKind.Healing));
        Assert.Contains(Hit("efm07", 50000).Events, e => e.Kind == BattleFlowEventKind.StatusApplied && e.StatusKind == BattleStatusKind.Barrier);
    }

    // 无参数，返回 void。验证死亡神器触发记录、复活优先级及死亡后队友强化。
    [Fact]
    public void FatalDamageRespectsRevivePriorityAndKeepsArtifactEvents()
    {
        var result = Hit("efk01", 80000);
        var hero = result.Snapshot.GetUnit(Lead);
        Assert.InRange(hero.CurrentHealth, hero.Stats.MaxHealth / 4, hero.Stats.MaxHealth / 4 + 1);
        Assert.True(hero.Barrier > 0);
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered && e.SourceId == Lead);
        var prior = Hit("efk01", 80000, prepare: b => Seed(b, Lead, BattleStatusKind.ReviveBuff, 2, 3000));
        Assert.Equal(0, prior.Snapshot.GetUnit(Lead).Barrier);
        Assert.DoesNotContain(prior.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered && e.SourceId == Lead);
        var seed = Hit("efm20", 80000);
        Assert.Single(seed.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered && e.SourceId == Lead);
        Assert.Contains(seed.Events, e => e.Kind == BattleFlowEventKind.StatusApplied && e.SourceId == Lead && e.TargetId == Helper);
    }

    // 无参数，返回 void。两次暴击对应两层暗夜指挥者，敌人死亡时香袋拉动全队。
    [Fact]
    public void TeamCriticalsAndEnemyDeathsCountAffectedEnemies()
    {
        var crit = Duel(artifact:"efr12", artifactLevel:30, area:true, edit:data =>
        {
            data.skills.Single(s => s.id == "lead.s1").alwaysCritical = true;
            data.effects = data.effects.Where(e => e.operation != "normal_hit_only").ToArray();
        });
        var hits = Cast(crit, "lead.s1", Target);
        Assert.Single(hits.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered);
        var team = Duel(artifact:"efr04", artifactLevel:30, helper:[],
            edit:data => data.skills.Single(s => s.id == "lead.s1").attackRateBp = 80000);
        int helperBefore = team.Snapshot.GetUnit(Helper).ReadinessBp;
        var result = Cast(team, "lead.s1", Target);
        Assert.Equal(2, result.Events.Count(e => e.Kind == BattleFlowEventKind.ReadinessChanged));
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == Lead && e.Amount == 1600);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == Helper && e.Amount == helperBefore + 1600);
    }

    // artifact 为 string 神器标识。返回 void。连续七击覆盖减伤达上限后和自己行动后的状态。
    [Theory]
    [InlineData("ef501")]
    [InlineData("efw12")]
    public void ReductionStacksOnlyOncePerStrikeAndResetsAsSpecified(string artifact)
    {
        var battle = Duel(artifact: artifact, artifactLevel: 30, edit: data =>
        {
            data.growthPresets.Single(p => p.id == "lead").speedMilli = 40000;
            data.growthPresets.Single(p => p.id == "target").speedMilli = 300000;
            data.skills.Single(s => s.id == "target.s1").attackRateBp = 5000;
        });
        int[] rates = artifact == "ef501" ? [30, 27, 24, 21, 18, 15, 15, 15] : [8, 16, 24, 24, 24, 24, 24, 8];
        for (int i = 0; i < rates.Length; i++)
        {
            if (i == 7) Cast(battle, "lead.s1", Target);
            var attack = Cast(battle, "target.s1", Lead);
            int expected = EpicSevenCombatMath.Damage(2000, 300, 10000, 5000, 10000, 0, 0, 0,
                BattleHitKind.Normal, 15000, damageMultiplier: 1 - rates[i] / 100m);
            Assert.Equal(expected, Assert.Single(attack.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
        }
    }

    // 无参数，返回 void。神圣牺牲在阵亡与复活之间发出一次提示，第二次阵亡不再触发。
    [Fact]
    public void SacrificeCanOnlyReviveOnce()
    {
        var battle = Duel(helper: [], artifact: "efk01", artifactLevel: 30, edit: data =>
        {
            data.growthPresets.Single(p => p.id == "target").speedMilli = 580000;
            data.skills.Single(s => s.id == "target.s1").attackRateBp = 80000;
        });
        var first = Cast(battle, "target.s1", Lead);
        Assert.True(first.Snapshot.GetUnit(Lead).IsAlive);
        var defeated = Assert.Single(first.Events, e => e.Kind == BattleFlowEventKind.UnitDefeated && e.TargetId == Lead);
        var artifact = Assert.Single(first.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered && e.SourceId == Lead);
        var revived = Assert.Single(first.Events, e => e.Kind == BattleFlowEventKind.UnitRevived && e.TargetId == Lead);
        Assert.Equal("efk01", artifact.SkillId);
        Assert.True(defeated.Sequence < artifact.Sequence && artifact.Sequence < revived.Sequence);
        var second = Cast(battle, "target.s1", Lead);
        Assert.False(second.Snapshot.GetUnit(Lead).IsAlive);
        Assert.DoesNotContain(second.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered && e.SourceId == Lead);
    }

    // artifact 为 string 神器，remaining 为 int 减伤后百分比。返回 void。精英和首领生效，小怪不生效。
    [Theory]
    [InlineData("efk08", 70)]
    [InlineData("efk10", 80)]
    public void DungeonReductionRequiresAnEliteOrBoss(string artifact, int remaining)
    {
        var form = new BattleUnitForm("preview", "slime", [BattlePreviewFactory.SlimeSkillId]);
        var slime = new MonsterDefinition("preview.slime", "battle.preview.slime", BattleElement.Dark, form);
        var item = AstralOath.Server.Battle.ArtifactCatalogReader.Load().Get(artifact);
        var hero = new BattleOwnedHero("c1001", 60, 6, 0, item, 30);
        // rank 为 MonsterRank 敌人级别，返回 int 受到的伤害量。
        int Damage(MonsterRank rank)
        {
            var monster = BattleUnit.CreateMonster(Target, slime, new BattleSlot(BattleSide.Enemy, 1),
                60, rank, new BattleStats(2000, 50000, 300, 420, 0));
            var battle = BattlePreviewFactory.CreateOwnedEncounter("defense", 17, BattleBatch02Tests.Catalog(),
                [hero], [monster]);
            return Assert.Single(Cast(battle, BattlePreviewFactory.SlimeSkillId, Lead).Events,
                e => e.Kind == BattleFlowEventKind.Damage).Amount;
        }
        int baseline = Damage(MonsterRank.Normal);
        int elite = Damage(MonsterRank.Elite);
        Assert.InRange(Math.Abs(elite - baseline * remaining / 100m), 0m, 1m);
        Assert.Equal(elite, Damage(MonsterRank.Boss));
    }

    // 无参数，返回 void。三轮双目标暴击叠满六层，后续暴击不再提高伤害。
    [Fact]
    public void NoctisCountsEachCriticalAndCapsAtSix()
    {
        var battle = Duel(artifact: "efr12", artifactLevel: 30, area: true, edit: data =>
        {
            data.growthPresets.Single(p => p.id == "target").speedMilli = 30000;
            var s1 = data.skills.Single(s => s.id == "lead.s1");
            s1.alwaysCritical = true;
            s1.attackRateBp = 3000;
            data.effects = data.effects.Where(e => e.operation != "normal_hit_only").ToArray();
        });
        int last = 0;
        for (int i = 0; i < 5; i++)
        {
            var result = Cast(battle, "lead.s1", Target);
            int amount = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == Target).Amount;
            if (i < 4) Assert.True(amount > last);
            else Assert.Equal(last, amount);
            last = amount;
        }
    }

    // artifact 为 string 神器，返回 void。固定种子集合覆盖掷骰触发和未触发时的实际结果，预计算阶段不能重复掷骰。
    [Theory]
    [InlineData("efm15")]
    [InlineData("efh09")]
    [InlineData("efa16")]
    public void RollsOnlyForEligibleHits(string artifact)
    {
        var outcomes = new HashSet<bool>();
        for (ulong seed = 1; seed <= 48 && outcomes.Count < 2; seed++)
        {
            var result = Hit(artifact, seed:seed, prepare: m =>
            {
                if (artifact == "efa16") Seed(m, Lead, BattleStatusKind.EvasionUp, 2, 10000);
                if (artifact == "efh09") Seed(m, Helper, BattleStatusKind.AttackDown, 2, 5000);
            });
            bool triggered = result.Events.Any(e => e.Kind == BattleFlowEventKind.ArtifactTriggered && e.SourceId == Lead);
            outcomes.Add(triggered);
            if (artifact == "efm15")
            {
                Assert.Equal(triggered ? 936 : 1871, Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
                if (triggered)
                    Assert.Equal("artifact.impact", Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered).PresentationId);
            }
            if (artifact == "efh09")
                Assert.Equal(triggered, result.Snapshot.GetUnit(Helper).GetStatus(BattleStatusKind.AttackDown) == null);
            if (artifact == "efa16")
                Assert.Equal(triggered, result.Events.Any(e => e.Kind == BattleFlowEventKind.Action &&
                    e.SourceId == Lead && e.Origin == BattleActionOrigin.Counter));
        }
        Assert.Equal(2, outcomes.Count);
    }
}
