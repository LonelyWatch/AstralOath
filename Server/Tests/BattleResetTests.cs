using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04CatalogTests;

public sealed class BattleResetTests
{
    // 无参数。返回 void，实际施放拉斯两个技能并检查伊赛利亚只清除指定队友的冷却。
    [Fact]
    public void OathResetsBothActiveSkillsAndKeepsTheCastersCooldown()
    {
        var data = BattleBatch02Tests.Catalog();
        var match = CreateParty(data, 500000, 210000);
        Use(match, "c1001.s3", "enemy-1");
        Use(match, "c1001.s2", "enemy-1");
        Assert.Equal("ally-2", match.Snapshot.CurrentActorId);
        var before = match.Snapshot.GetUnit("ally-1");
        Assert.True(before.GetCooldown("c1001.s2") > 0);
        Assert.True(before.GetCooldown("c1001.s3") > 0);
        var song = match.Snapshot.GetUnit("ally-3").GetCooldown("c1067.s3");
        Assert.True(song > 0);

        var oath = Use(match, "c1024.s2", "ally-1");
        foreach (var skill in new[] { "c1001.s2", "c1001.s3" })
        {
            Assert.Equal(0, oath.Snapshot.GetUnit("ally-1").GetCooldown(skill));
            var reset = Assert.Single(oath.Events, e => e.Kind == BattleFlowEventKind.CooldownChanged &&
                e.TargetId == "ally-1" && e.SkillId == skill);
            Assert.Equal(before.GetCooldown(skill), reset.CooldownReduction);
        }
        Assert.Equal(song, oath.Snapshot.GetUnit("ally-3").GetCooldown("c1067.s3"));
        Assert.True(oath.Snapshot.GetUnit("ally-2").GetCooldown("c1024.s2") > 0);
        Use(match, "c1024.s1", "enemy-1");
        Use(match, "c1001.s3", "enemy-1");
    }

    // 无参数。返回 void，双击或自动应选开场大招正在冷却的塔玛林尔，跳过前排已就绪的拉斯。
    [Fact]
    public void QuickCastAndAutoUseOathOnTheCoolingAlly()
    {
        var data = BattleBatch02Tests.Catalog();
        var match = CreateParty(data, 50000, 500000);
        var ai = new BattleAiPolicy(data);
        Assert.Equal("ally-2", match.Snapshot.CurrentActorId);
        Assert.True(match.Snapshot.GetUnit("ally-3").GetCooldown("c1067.s3") > 0);
        var previous = new BattleAiPolicy(data, legacyReset: true);
        Assert.Equal("ally-1", previous.ChooseTarget(match.Snapshot, "c1024.s2").TargetId);
        Assert.Equal("c1024.s3", previous.ChooseAction(match.Snapshot).SkillId);
        Assert.Equal("ally-3", ai.ChooseTarget(match.Snapshot, "c1024.s2").TargetId);
        var choice = ai.ChooseAction(match.Snapshot);
        Assert.Equal("c1024.s2", choice.SkillId);
        Assert.Equal("ally-3", choice.TargetId);
        var oath = Use(match, choice.SkillId, choice.TargetId);
        Assert.Equal(0, oath.Snapshot.GetUnit("ally-3").GetCooldown("c1067.s3"));
        Assert.NotNull(oath.Snapshot.GetUnit("ally-3").GetStatus(BattleStatusKind.GreaterAttackUp));
        Assert.Equal("c1024.s3", ai.ChooseAction(oath.Snapshot).SkillId);
    }

    // 无参数。返回 void，无可重置技能时自动保留誓言之剑，手动仍能选择增益目标。
    [Fact]
    public void AutoSavesOathWhenNoAllyNeedsIt()
    {
        var data = BattleBatch02Tests.Catalog();
        var match = CreateParty(data, 50000, 500000, "c1002");
        var ai = new BattleAiPolicy(data);
        Assert.Equal("c1024.s3", ai.ChooseAction(match.Snapshot).SkillId);
        Use(match, "c1024.s3", "enemy-1");
        Assert.Equal("c1024.s1", ai.ChooseAction(match.Snapshot).SkillId);
        Assert.True(ai.CanSelectTarget(match.Snapshot, "c1024.s2", "ally-1"));
        Assert.NotNull(Use(match, "c1024.s2", "ally-1").Snapshot.GetUnit("ally-1")
            .GetStatus(BattleStatusKind.GreaterAttackUp));
    }

    // 无参数。返回 void，零冷却主动大招必须有资源门槛，卡威利在斗志不足时不能继续施放。
    [Fact]
    public void ReusableUltimatesSpendResourcesAndKawerikStopsAtTenSpirit()
    {
        var data = BattleBatch02Tests.Catalog();
        Assert.DoesNotContain(data.skills, skill => !skill.hidden && skill.slot == 3 &&
            skill.target != "passive" && skill.cooldownTurns == 0 && skill.resourceCost == 0);
        var match = CreateParty(data, 50000, 50000, "c1073");
        var ai = new BattleAiPolicy(data);
        foreach (int remaining in new[] { 70, 40, 10 })
        {
            var choice = ai.ChooseAction(match.Snapshot);
            Assert.Equal("c1073.s3", choice.SkillId);
            var unit = Use(match, choice.SkillId, choice.TargetId).Snapshot.GetUnit("ally-3");
            Assert.Equal(remaining, unit.Resource.Amount);
            Assert.Equal(0, unit.GetCooldown("c1073.s3"));
        }
        Assert.Equal("ally-3", match.Snapshot.CurrentActorId);
        Assert.False(ai.IsSkillAvailable(match.Snapshot, "c1073.s3"));
        Assert.Equal(BattleCommandStatus.InvalidAction, Submit(match, "c1073.s3", "enemy-1").Status);
        var next = ai.ChooseAction(match.Snapshot);
        Assert.Equal("c1073.s2", next.SkillId);
        Use(match, next.SkillId, next.TargetId);
    }

    // ras、iseria 是 int 千分速度，用于固定出手顺序。data 为 BattleCatalogData 测试目录，third 为第三位英雄 ID（string）。
    // 返回 BattleMatch，双方使用正式技能、职业与初始资源，高生命值避免误杀中断测试。
    private static BattleMatch CreateParty(BattleCatalogData data, int ras, int iseria, string third = "c1067")
    {
        foreach (var (id, speed) in new[] { ("c1001", ras), ("c1024", iseria),
            (third, third == "c1073" ? 500000 : 60000), ("c1004", 50000) })
        {
            var row = data.heroes.Single(h => h.id == id);
            var native = data.growthPresets.Single(g => g.id == row.growthPresetId);
            var preset = new BattleCatalogData.GrowthRow
            {
                id = "speed-" + id, nativeStars = native.nativeStars, speedMilli = speed,
                attackCoefficientMilli = 1000, healthCoefficientMilli = 100000000, defenseCoefficientMilli = 60000
            };
            data.growthPresets = data.growthPresets.Append(preset).ToArray();
            row.growthPresetId = preset.id;
        }
        return BattlePreviewFactory.CreateOwnedDuel("ally-reset", 17, data,
            [new("c1001", 60, 6, 6), new("c1024", 60, 6, 6), new(third, 60, 6, 6)], [new("c1004", 60, 6, 6)]);
    }
}
