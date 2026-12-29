using AstralOath.Shared.Battle;
using Xunit;
using static BattleB11ReactionTests;

public sealed class FlanCelineTests
{
    /// <summary>校验芙兰两项非攻击技能均触发瑟琳净化和闪光，且被动只消耗自身触发冷却。</summary>
    /// <param name="skill">string，芙兰的技能编号。</param>
    /// <param name="awakening">int，芙兰的觉醒阶数。</param>
    /// <returns>void，核对权威事件顺序与目标。</returns>
    [Theory]
    [InlineData("c1110.s2", 6)]
    [InlineData("c1110.s3", 2)]
    [InlineData("c1110.s3", 6)]
    public void CelineReactsToBothFlanNonAttacks(string skill, int awakening)
    {
        var events = CastFlan(skill, awakening, BattlePreviewFactory.RulesVersion);
        Assert.DoesNotContain(events, e => e.Kind == BattleFlowEventKind.Damage && e.SourceId == "ally-1");
        Assert.DoesNotContain(events, e => e.Kind == BattleFlowEventKind.CooldownChanged &&
            e.SourceId == "ally-1" && e.SkillId == "c1103.s2");
        var flash = Assert.Single(events, e => e.Kind == BattleFlowEventKind.Action &&
            e.SourceId == "enemy-1" && e.SkillId == "c1103.s4");
        Assert.Equal(BattleActionOrigin.ExtraAttack, flash.Origin);
        Assert.Contains(events, e => e.Kind == BattleFlowEventKind.CooldownChanged &&
            e.SourceId == "enemy-1" && e.SkillId == "c1103.s2" && e.Amount == 2);
        Assert.Contains(events, e => e.Kind == BattleFlowEventKind.Damage &&
            e.SourceId == "enemy-1" && e.TargetId == flash.TargetId);
        if (skill == "c1110.s3" && awakening >= 3)
            Assert.Contains(events, e => e.Kind == BattleFlowEventKind.StatusRemoved &&
                e.TargetId == "enemy-1" && e.StatusKind == BattleStatusKind.DefenseDown && e.Sequence < flash.Sequence);
    }

    /// <summary>无参数。验证规则 42 的旧对局仍会先延长被动冷却。</summary>
    /// <returns>void，核对旧版事件及未触发的闪光。</returns>
    [Fact]
    public void Rule42KeepsTheOriginalDelayOfCelinesPassive()
    {
        var events = CastFlan("c1110.s3", 6, 42);
        Assert.Contains(events, e => e.Kind == BattleFlowEventKind.CooldownChanged &&
            e.SourceId == "ally-1" && e.SkillId == "c1103.s2" && e.Amount == 1);
        Assert.DoesNotContain(events, e => e.Kind == BattleFlowEventKind.Action && e.SkillId == "c1103.s4");
    }

    /// <summary>使用正式目录创建双方各两人的切磋，取符合检验条件的首场事件。</summary>
    /// <param name="skill">string，芙兰首回合使用的技能编号。</param>
    /// <param name="awakening">int，芙兰的觉醒阶数。</param>
    /// <param name="rulesVersion">uint，战斗规则版本号。</param>
    /// <returns>IReadOnlyList&lt;BattleFlowEvent&gt;，本次技能及派生反应的事件序列。</returns>
    private static IReadOnlyList<BattleFlowEvent> CastFlan(string skill, int awakening, uint rulesVersion)
    {
        var data = BattleBatch02Tests.Catalog();
        var boots = new EquipmentPiece("speed", new EquipmentStat("health", 100000), [new EquipmentStat("speed", 500)]);
        var flan = new BattleOwnedHero("c1110", 60, 6, awakening, null, 0, [boots]);
        var ally = new BattleOwnedHero("c1001", 60, 6, 6);
        var celine = new BattleOwnedHero("c1103", 60, 6, 6);
        // 三觉后只取增冷、破防、退条全部生效的实战样本，避免把抵抗误判为触发正常。
        for (ulong seed = 1; seed <= 16; seed++)
        {
            var match = BattlePreviewFactory.CreateOwnedDuel("flan-celine", seed, data, [flan, ally],
                [celine, ally], mode: BattleMode.Pvp, rulesVersion: rulesVersion);
            Assert.Equal("ally-1", match.Snapshot.CurrentActorId);
            var events = Cast(match, skill, skill == "c1110.s2" ? "ally-2" : null).Events;
            if (skill == "c1110.s2" || awakening < 3 ||
                events.Any(e => e.Kind == BattleFlowEventKind.CooldownChanged && e.SourceId == "ally-1" &&
                    e.SkillId == "c1103.s3" && e.Amount == 1) &&
                events.Any(e => e.Kind == BattleFlowEventKind.StatusApplied && e.TargetId == "enemy-1" &&
                    e.StatusKind == BattleStatusKind.DefenseDown) &&
                events.Any(e => e.Kind == BattleFlowEventKind.ReadinessChanged &&
                    e.SourceId == "ally-1" && e.TargetId == "enemy-1"))
                return events;
        }
        throw new InvalidOperationException("未命中芙兰三技能的三项效果。");
    }
}
