using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;
using static AstralOath.Server.Tests.GearBattleTests;

namespace AstralOath.Server.Tests;

public sealed class ArtifactTurnsTests
{
    // version 为 uint 规则号，marker 为 string 命中时提示标记，旧规则为空。返回 void，白日梦小丑每次攻击只提示一次。
    [Theory]
    [InlineData(45u, null)]
    [InlineData(BattlePreviewFactory.RulesVersion, "artifact.impact")]
    public void DamageArtifactAnnouncesAtImpact(uint version, string? marker)
    {
        var battle = Duel(artifact: "ef317", area: true, rulesVersion: version);
        var result = Cast(battle, "lead.s1", Target);
        var cue = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered);
        Assert.Equal(marker, cue.PresentationId);
    }

    // 无参数，返回 void。一次群攻命中两名敌人时，暗夜指挥者一次提示两层。
    [Fact]
    public void NoctisShowsTheCombinedCriticalStacks()
    {
        var battle = Duel(artifact: "efr12", artifactLevel: 30, area: true, edit: data =>
        {
            data.effects = data.effects.Where(e => e.skillId != "lead.s1" || e.operation != "normal_hit_only").ToArray();
            data.skills[0].alwaysCritical = true;
        });
        var result = Cast(battle, "lead.s1", Target);
        Assert.Equal(2, result.Events.Count(e => e.Kind == BattleFlowEventKind.Damage && e.HitKind == BattleHitKind.Critical));
        var cue = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered && e.SkillId == "efr12");
        Assert.Equal(2, cue.Amount);
    }

    // 无参数，返回 void。旧规则历史记录仍不携带层数或回合末表现标记。
    [Fact]
    public void PreviousArtifactEventsKeepTheirOriginalPayload()
    {
        foreach (string template in new[] { "efk07", "efa08" })
        {
            var battle = Duel(artifact: template, artifactLevel: 30, rulesVersion: 45, edit: PrepareLoop);
            var result = Cast(battle, "lead.s3");
            var cue = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered);
            Assert.Equal(0, cue.Amount);
            Assert.Null(cue.PresentationId);
        }
    }

    // 无参数，返回 void。回合结束神器带独立的表现标识。
    [Fact]
    public void JusticeForAllGrantsOneRandomTwoTurnBuffToTheHolderAtTurnEnd()
    {
        var observed = new HashSet<BattleStatusKind>();
        for (ulong seed = 1; seed <= 96 && observed.Count < 8; seed++)
        {
            var battle = Duel(artifact: "efk07", artifactLevel: 30, seed: seed, helper: []);
            Assert.Empty(battle.Snapshot.GetUnit(Lead).Statuses);
            var result = Cast(battle, "lead.s1", Target);
            var buff = Assert.Single(result.Snapshot.GetUnit(Lead).Statuses);
            Assert.Equal(2, buff.RemainingTurns);
            Assert.Empty(result.Snapshot.GetUnit(Helper).Statuses);
            var cue = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered);
            Assert.Equal("artifact.turn_end", cue.PresentationId);
            Assert.Equal(0, cue.Amount);
            observed.Add(buff.Kind);
        }
        Assert.True(observed.SetEquals([BattleStatusKind.AttackUp, BattleStatusKind.DefenseUp,
            BattleStatusKind.SpeedUp, BattleStatusKind.CriticalChanceUp, BattleStatusKind.Barrier,
            BattleStatusKind.Immunity, BattleStatusKind.ContinuousHealing, BattleStatusKind.CriticalResistanceUp]));
    }

    private const string Lead = "ally-1", Helper = "ally-2", Target = "enemy-1";

    // string artifact 为佩戴的叠层神器，int triggerCount 为开局后新增触发次数。返回 void，核对每次增长的绝对层数，达到上限后不再弹字。
    [Theory]
    [InlineData("efw07", 3)]
    [InlineData("efa08", 2)]
    [InlineData("efw04", 9)]
    [InlineData("ef312", 4)]
    public void StackingArtifactsEmitCurrentCountOnlyOnGain(string artifact, int triggerCount)
    {
        var battle = Duel(artifact: artifact, artifactLevel: 30, edit: PrepareLoop);
        for (int cast = 0; cast <= triggerCount; cast++)
        {
            var result = Cast(battle, "lead.s3");
            var cues = result.Events.Where(evt => evt.Kind == BattleFlowEventKind.ArtifactTriggered).ToArray();
            if (cast == triggerCount) Assert.Empty(cues);
            else
            {
                var cue = Assert.Single(cues);
                Assert.Equal(artifact, cue.SkillId);
                Assert.Equal(cast + (artifact == "efw07" ? 1 : 2), cue.Amount);
            }
        }
    }

    // 无参数，返回 void。开局已在冷却的技能能在回合开始时触发权杖，且减至多一回合。
    [Fact]
    public void EticaOnlyReducesActiveCooldownsByOne()
    {
        // BattleCatalogData data 为对战配置。返回 void，添加开局冷却。
        static void Cooldown(BattleCatalogData data)
        {
            Prepare(data);
            data.effects = [.. data.effects, E("lead.s3", 2, "battle_start", "opening_max_cooldown", "self")];
        }
        int initial = Duel(edit: Cooldown).Snapshot.GetUnit(Lead).GetCooldown("lead.s3");
        var turns = Enumerable.Range(1, 20).Select(i => Duel(artifact: "efm02", artifactLevel: 30,
            edit: Cooldown, seed: (ulong)i).Snapshot.GetUnit(Lead).GetCooldown("lead.s3")).Distinct().Order().ToArray();
        Assert.Equal(new[] {initial - 1, initial}, turns);
    }

    // 无参数，返回 void。连续非攻击额外回合中，急救包第四次才重新就绪。
    [Fact]
    public void DoctorBagRequiresThreeOwnTurnsBetweenProcs()
    {
        var battle = Duel(artifact: "efh12", artifactLevel: 30, edit: PrepareLoop);
        for (int i = 0; i < 4; i++)
            Assert.Equal(i is 0 or 3, Cast(battle, "lead.s3").Events.Any(evt => evt.Kind == BattleFlowEventKind.ArtifactTriggered));
    }

    // 无参数，返回 void。塞弗克鲁姆在第二次受击后回到自己的回合，后续伤害重新使用一层减伤。
    [Fact]
    public void SepulcrumResetsWhenItsOwnerStartsATurn()
    {
        var battle = Duel(artifact: "efw12", artifactLevel: 30, edit: data =>
        {
            data.growthPresets.Single(p => p.id == "target").speedMilli = 480000;
            data.skills.Single(s => s.id == "target.s1").attackRateBp = 3000;
        });
        // 无参数，返回 int，记录一次敌方普攻打出的生命伤害。
        int Hit() => Assert.Single(Cast(battle, "target.s1", Lead).Events,
            evt => evt.Kind == BattleFlowEventKind.Damage && evt.TargetId == Lead).Amount;
        int first = Hit();
        Assert.True(Hit() < first);
        Cast(battle, "lead.s1", Target);
        Assert.Equal(first, Hit());
    }

    // BattleCatalogData data 为本次测试配置。返回 void，令半血技能无冷却并赋予额外回合。
    private static void PrepareLoop(BattleCatalogData data)
    {
        Prepare(data);
        data.skills.Last().cooldownTurns = 0;
        data.effects = [.. data.effects, E("lead.s3", 2, "after_attack", "grant_extra_turn", "self")];
    }

    // 无参数，返回 void。跨波减过生命后，饼干按目标最大生命值恢复，满血队友不产生空事件。
    [Fact]
    public void CookiesHealTheTeamAsTheNextWaveStarts()
    {
        var form = new BattleUnitForm("preview", "slime", [BattlePreviewFactory.SlimeSkillId]);
        var slime = new MonsterDefinition("preview.slime", "battle.preview.slime", BattleElement.Dark, form);
        // string id 是波次唯一怪物实例，返回 BattleUnit，第一波先出手造成伤害。
        BattleUnit Enemy(string id) => BattleUnit.CreateMonster(id, slime, new BattleSlot(BattleSide.Enemy, 1),
            1, MonsterRank.Normal, new BattleStats(2000, 1, 0, id == "first" ? 140 : 10, 0));
        BattleWaveDefinition[] waves = [new("one", [Enemy("first")], false), new("two", [Enemy("last")], true)];
        var item = AstralOath.Server.Battle.ArtifactCatalogReader.Load().Get("ef410");
        var battle = BattlePreviewFactory.CreateOwnedEncounter("cookie-waves", 17, BattleBatch02Tests.Catalog(),
            [new BattleOwnedHero("c1001", 60, 6, 0, item, 30)], waves[0].Enemies, waves: waves);
        var hurt = Cast(battle, BattlePreviewFactory.SlimeSkillId, Lead).Snapshot.GetUnit(Lead);
        Assert.True(hurt.CurrentHealth < hurt.MaximumHealth);
        var wave = Cast(battle, "c1001.s1", "first");
        Assert.Contains(wave.Events, evt => evt.Kind == BattleFlowEventKind.WaveStarted);
        Assert.Contains(wave.Events, evt => evt.Kind == BattleFlowEventKind.ArtifactTriggered && evt.SkillId == "ef410");
        Assert.Equal(Math.Min(hurt.MaximumHealth, hurt.CurrentHealth + (int)Math.Round(hurt.MaximumHealth * .1m, MidpointRounding.AwayFromZero)),
            wave.Snapshot.GetUnit(Lead).CurrentHealth);
    }

    // string artifact 为响应神器，bool debuff 为是否附带减益，int amount 是额外速攻基点。返回 void。
    [Theory]
    [InlineData("efh08", true, 1400)]
    [InlineData("efh08", false, 0)]
    [InlineData("efa14", false, 2400)]
    public void EnemyTurnEffectsTriggerForAnUnequippedCaster(string artifact, bool debuff, int amount)
    {
        var battle = Duel(artifact: artifact, artifactLevel: 30, edit: data =>
        {
            data.growthPresets.Single(p => p.id == "target").speedMilli = 310000;
            data.skills = [.. data.skills, S("target.s3", 3, "self")];
            data.effects = [.. data.effects, E("target.s3", 1, "impact", "readiness", "self", 100)];
            if (debuff) data.effects = [.. data.effects, E("lead.s1", 3, "battle_start", "apply_status", "self", 5000, "AttackDown", 2)];
        });
        var battleBefore = battle.Snapshot.GetUnit(Lead).ReadinessBp;
        var result = Cast(battle, "target.s3");
        var events = result.Events.Where(evt => evt.Kind == BattleFlowEventKind.ReadinessChanged && evt.TargetId == Lead);
        if (amount == 0) Assert.Empty(events);
        else Assert.Equal(amount + battleBefore, Assert.Single(events).Amount);
        if (artifact == "efa14") Assert.NotNull(result.Snapshot.GetUnit(Lead).GetStatus(BattleStatusKind.AttackUp));
    }

    // 无参数，返回 void。结束时受禁强影响的隐身仅被拒绝，战斗继续。
    [Fact]
    public void UnbuffableBlocksStealthWithoutRejectingTheEntireEndPhase()
    {
        var battle = Duel(artifact: "efr15", artifactLevel: 30, edit: data =>
        {
            Prepare(data);
            data.effects = [.. data.effects, E("lead.s3", 2, "impact", "apply_status", "self", 0, "Unbuffable", 2)];
        });
        var result = Cast(battle, "lead.s3");
        Assert.NotNull(result.Snapshot.GetUnit(Lead).GetStatus(BattleStatusKind.Unbuffable));
        Assert.Null(result.Snapshot.GetUnit(Lead).GetStatus(BattleStatusKind.Stealth));
        Assert.Contains(result.Events, evt => evt.Kind == BattleFlowEventKind.EffectRejected);
    }

    // 整个回合由实际 Submit 驱动，非攻击技能扣除当前生命的一半以检测治疗量。
    private static void Prepare(BattleCatalogData data)
    {
        var skill = S("lead.s3", 3, "self");
        skill.cooldownTurns = 4;
        data.skills = [.. data.skills, skill];
        data.effects = [.. data.effects, E(skill.id, 1, "impact", "spend_current_health", "self", 5000)];
    }

    [Fact]
    public void OpeningImmunityAndBarrierOnlyProtectOwnerAndRear()
    {
        var state = Duel(artifact: "efk09", artifactLevel: 30, helper: []).Snapshot;
        var owner = state.GetUnit(Lead);
        foreach (var id in new[] { Lead, Helper, Target })
        {
            var ally = state.GetUnit(id);
            bool eligible = id == Lead || id == Helper && ally.Slot.Position == 4;
            Assert.Equal(eligible ? owner.MaximumHealth * 3 / 10 : 0, ally.Barrier);
            Assert.Equal(eligible, ally.GetStatus(BattleStatusKind.Immunity) != null);
        }
    }

    [Fact]
    public void ChattyAndGuidingLightStartWithDifferentStatuses()
    {
        var shield = Duel(artifact: "efm07").Snapshot.GetUnit(Lead);
        Assert.True(shield.Barrier > 0);
        Assert.Equal(2, shield.GetStatus(BattleStatusKind.Barrier)!.RemainingTurns);
        var stealth = Duel(artifact: "efr13").Snapshot.GetUnit(Lead);
        Assert.Equal(1, stealth.GetStatus(BattleStatusKind.Stealth)!.RemainingTurns);
    }

    [Fact]
    public void MonarchExcludesSelfEvenAtHalfHealth()
    {
        var state = Cast(Duel(artifact: "efk12", artifactLevel: 30, helper: [], edit: Prepare), "lead.s3").Snapshot;
        var owner = state.GetUnit(Lead);
        Assert.Equal(0, owner.Barrier);
        Assert.Equal(owner.MaximumHealth * 16 / 100, state.GetUnit(Helper).Barrier);
    }

    [Fact]
    public void OrderWallGrantsStealthAtEndEvenWhenEnemiesHaveNoBuffs()
    {
        var duel = Duel(artifact: "efr15", artifactLevel: 30);
        Assert.Null(duel.Snapshot.GetUnit(Lead).GetStatus(BattleStatusKind.GreaterAttackUp));
        Assert.NotNull(Cast(duel, "lead.s1", Target).Snapshot.GetUnit(Lead).GetStatus(BattleStatusKind.Stealth));
    }

    [Theory]
    [InlineData("efm11")]
    [InlineData("efk14")]
    public void NonAttackReducesCooldownIncludingTheSkillJustUsed(string artifact)
    {
        var result = Cast(Duel(artifact: artifact, artifactLevel: 30, edit: Prepare), "lead.s3");
        var actor = result.Snapshot.GetUnit(Lead);
        var baseline = Cast(Duel(edit: Prepare), "lead.s3").Snapshot.GetUnit(Lead);
        Assert.Equal(baseline.GetCooldown("lead.s3") - 1, actor.GetCooldown("lead.s3"));
        if (artifact == "efk14") Assert.NotNull(actor.GetStatus(BattleStatusKind.CriticalDamageUp));
        Assert.Single(result.Events, evt => evt.Kind == BattleFlowEventKind.ArtifactTriggered);
    }

    [Fact]
    public void SilverRainOnlyBuffsAnotherAlly()
    {
        var state = Cast(Duel(artifact: "efa11", artifactLevel: 30, helper: [], edit: Prepare), "lead.s3").Snapshot;
        Assert.Null(state.GetUnit(Lead).GetStatus(BattleStatusKind.AttackUp));
        Assert.NotNull(state.GetUnit(Helper).GetStatus(BattleStatusKind.AttackUp));
    }

    [Fact]
    public void DoctorBagHealsAfterPayingHealthAndMemoriesWaitsForNextTurn()
    {
        var actor = Cast(Duel(artifact: "efh12", artifactLevel: 30, edit: Prepare), "lead.s3").Snapshot.GetUnit(Lead);
        Assert.Equal(actor.MaximumHealth - actor.MaximumHealth / 2 + actor.MaximumHealth * 14 / 100, actor.CurrentHealth);
        var duel = Duel(artifact: "efh10", artifactLevel: 30, edit: data =>
        {
            Prepare(data);
            data.effects = [.. data.effects, E("lead.s3", 2, "after_attack", "grant_extra_turn", "self")];
        });
        var next = Cast(duel, "lead.s3");
        var start = Assert.Single(next.Events, e => e.Kind == BattleFlowEventKind.TurnStarted);
        var cue = Assert.Single(next.Events, e => e.Kind == BattleFlowEventKind.ArtifactTriggered && e.SkillId == "efh10");
        Assert.Equal(0, cue.Amount);
        Assert.Null(cue.PresentationId);
        Assert.True(start.Sequence < cue.Sequence);
        var ally = next.Snapshot.GetUnit(Lead);
        Assert.Equal(ally.MaximumHealth - ally.MaximumHealth / 2 + ally.MaximumHealth * 8 / 100, ally.CurrentHealth);
    }

    [Fact]
    public void DignusUsesAttackAndObserverOnlyGivesSoulsOnce()
    {
        var shield = Cast(Duel(artifact: "efm13", artifactLevel: 30, edit: Prepare), "lead.s3").Snapshot.GetUnit(Lead);
        Assert.Equal((int)Math.Round(shield.Stats.Attack * 1.2m), shield.Barrier);
        var battle = Duel(artifact: "efr16", artifactLevel: 30, edit: PrepareLoop);
        var start = battle.Snapshot.AllySoul;
        Assert.Equal(start + 10, Cast(battle, "lead.s3").Snapshot.AllySoul);
        Assert.Equal(start + 10, Cast(battle, "lead.s3").Snapshot.AllySoul);
    }
}
