using System.Text.Json;
using AstralOath.Server.ArenaTower;
using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch02Tests;

public sealed class BattleReviveTests
{
    // awakening 是 int 实例觉醒数，rank 是 int 技能强化级。返回 void，核对手动复活的门槛和生命，治疗强化不改变复活比例。
    [Theory]
    [InlineData(0, 6)]
    [InlineData(2, 0)]
    [InlineData(3, 0)]
    [InlineData(6, 6)]
    public void DestinaManualRevivalUsesEachFallenUnitsHealth(int awakening, int rank)
    {
        var match = Encounter("c2022", awakening, rank, actorSetup: u => u.ApplyDamage(100),
            allySetup: u => u.ApplyDamage(u.Stats.MaxHealth));
        var result = Use(match, "c2022.s3", "hero");
        var hero = result.Snapshot.GetUnit("hero");
        Assert.Equal(hero.MaximumHealth, hero.CurrentHealth);
        Assert.Equal(awakening >= 3 ? 1500000 : 0, result.Snapshot.GetUnit("ally").CurrentHealth);
        Assert.DoesNotContain(result.Events, e => e.TargetId == "ally" && e.Kind == BattleFlowEventKind.Healing);
        Assert.Equal(awakening >= 3 ? 1 : 0, hero.Contribution.Revives);
    }

    // heroId 为 string 技能持有者，awakening 为 int 实例觉醒数，expected 为 string 应选技能。返回 void，验证满血幸存者场景下的自动决策与真实指令。
    [Theory]
    [InlineData("c2022", 2, "c2022.s1")]
    [InlineData("c2022", 3, "c2022.s3")]
    [InlineData("c2022", 6, "c2022.s3")]
    [InlineData("c2049", 0, "c2049.s3")]
    [InlineData("c1022", 3, "c1022.s3")]
    [InlineData("c2017", 3, "c2017.s2")]
    public void HealthySurvivorsDoNotHideAnAvailableRevive(string heroId, int awakening, string expected)
    {
        var match = Encounter(heroId, awakening, allySetup: u => u.ApplyDamage(u.Stats.MaxHealth));
        var ai = new BattleAiPolicy(Catalog());
        var choice = ai.ChooseAction(match.Snapshot);
        Assert.Equal(expected, choice.SkillId);
        Assert.True(ai.CanSelectTarget(match.Snapshot, choice.SkillId, choice.TargetId));
        var result = Use(match, choice.SkillId, choice.TargetId);
        Assert.Equal(expected != "c2022.s1", result.Snapshot.GetUnit("ally").IsAlive);
    }

    // awakening 是 int 真实觉醒数。返回 void，验证同一模板的双方实例经过实际对战序列化后仍能分辨三觉门槛。
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(6)]
    public void OnlineSnapshotContainsInstanceAwakening(int awakening)
    {
        var match = BattlePreviewFactory.CreateOwnedDuel("destina", 7, Catalog(),
            [new BattleOwnedHero("c2022", 60, 6, awakening)], [new BattleOwnedHero("c2022", 60, 6, 6 - awakening)],
            mode: BattleMode.Pvp);
        var units = JsonSerializer.SerializeToElement(match.Snapshot, TowerCatalog.Json).GetProperty("units");
        Assert.Equal(awakening, units[0].GetProperty("awakenings").GetInt32());
        Assert.Equal(6 - awakening, units[1].GetProperty("awakenings").GetInt32());
    }

    // 无参数，返回 void。经历实际击杀、换波、自动决策和出手后，原阵亡成员能重新获得行动回合。
    [Fact]
    public void FallenHeroFromFirstWaveReturnsToTheTurnOrder()
    {
        var data = Catalog();
        var first = new BattleWaveDefinition("first", [Slime("one", 1, 125)], false);
        var final = new BattleWaveDefinition("final", [Slime("two", 100000, 1)], true);
        var match = BattlePreviewFactory.CreateOwnedEncounter("waves", 5, data,
            [new BattleOwnedHero("c2022", 60, 6, 3), new BattleOwnedHero("c1001", 1, 3, 0)],
            first.Enemies, waves: [first, final]);
        Use(match, BattlePreviewFactory.SlimeSkillId, "ally-2");
        Assert.False(match.Snapshot.GetUnit("ally-2").IsAlive);
        Use(match, "c2022.s1", "one");
        Assert.NotNull(match.Snapshot.GetUnit("two"));
        Assert.False(match.Snapshot.GetUnit("ally-2").IsAlive);
        var ai = new BattleAiPolicy(data);
        var choice = ai.ChooseAction(match.Snapshot);
        Assert.Equal("c2022.s3", choice.SkillId);
        var cast = Use(match, choice.SkillId, choice.TargetId);
        var ally = cast.Snapshot.GetUnit("ally-2");
        var revived = Assert.Single(cast.Events, e => e.Kind == BattleFlowEventKind.UnitRevived);
        Assert.Equal(ally.InstanceId, revived.TargetId);
        Assert.Equal(RevivalHealth(ally), ally.CurrentHealth);
        Assert.Equal(ally.CurrentHealth, revived.Amount);
        if (match.Snapshot.CurrentActorId == "ally-1") Use(match, "c2022.s1", "two");
        Assert.Equal("ally-2", match.Snapshot.CurrentActorId);
        Use(match, "c1001.s1", "two");

        static BattleUnit Slime(string id, int health, int speed) => BattleUnit.CreateMonster(id,
            new MonsterDefinition("preview.slime", "battle.preview.slime", BattleElement.Fire,
                new BattleUnitForm("preview", "slime", [BattlePreviewFactory.SlimeSkillId])),
            new BattleSlot(BattleSide.Enemy, 1), 60, MonsterRank.Normal, new BattleStats(100000, health, 0, speed));
    }

    // defending 指示防守方，blocker 为对方被动持有者，seal 指示封印，blocked 为预期禁复活结果。返回 void。
    [Theory]
    [InlineData(false, "c1001", false, false)]
    [InlineData(true, "c1001", false, false)]
    [InlineData(false, "c2062", false, true)]
    [InlineData(false, "c2024", false, true)]
    [InlineData(false, "c2062", true, false)]
    [InlineData(true, "c2024", true, false)]
    public void ArenaPartyReviveRespectsLivingBlockers(bool defending, string blocker, bool seal, bool blocked)
    {
        var data = Catalog();
        // 固定出手先后，让攻击方先击杀两名低级英雄，戴丝蒂娜紧接着行动。
        var guard = data.heroes.Single(h => h.id == blocker);
        data.growthPresets.Single(p => p.id == guard.growthPresetId).speedMilli = 50000;
        BattleOwnedHero[] party = [new("c2022", 60, 6, 6), new("c1001", 1, 3, 0), new("c1018", 1, 3, 0)];
        BattleOwnedHero[] attackers = [new("c1007", 60, 6, 6), new(blocker, 60, 6, 0)];
        var match = BattlePreviewFactory.CreateOwnedDuel("party", 17, data, defending ? attackers : party,
            defending ? party : attackers, mode: BattleMode.Pvp);
        string side = defending ? "enemy-" : "ally-";
        Use(match, "c1007.s3", side + "2");
        Assert.Equal(side + "1", match.Snapshot.CurrentActorId);
        if (seal) BattleB08RulesTests.Seed(match, defending ? "ally-2" : "enemy-2", BattleStatusKind.Seal, 1);
        var fallen = match.Snapshot.Units.Where(u => !u.IsAlive).ToArray();
        Assert.Equal(2, fallen.Length);
        var legacy = new BattleAiPolicy(data, legacyRevival: true);
        Assert.Equal("c2022.s1", legacy.ChooseAction(match.Snapshot).SkillId);
        var choice = new BattleAiPolicy(data).ChooseAction(match.Snapshot);
        Assert.Equal(blocked ? "c2022.s1" : "c2022.s3", choice.SkillId);
        var cast = Use(match, "c2022.s3", side + "1");
        Assert.Equal(blocked ? 0 : 2, cast.Events.Count(e => e.Kind == BattleFlowEventKind.UnitRevived));
        Assert.All(fallen, unit => Assert.Equal(blocked ? 0 : RevivalHealth(unit),
            cast.Snapshot.GetUnit(unit.InstanceId).CurrentHealth));
    }

    // hero 为复活技能持有者，defending 为我方是否在防守阵营。用真实击杀验证禁复活只持续到罪戾的安洁莉卡阵亡。
    [Theory]
    [InlineData("c2022", false)]
    [InlineData("c2022", true)]
    [InlineData("c1022", false)]
    [InlineData("c1022", true)]
    public void FallenWhileBlockedCanBeRevivedAfterAngelicaDies(string hero, bool defending)
    {
        var data = Catalog();
        var match = AngelicaDuel(data, "c2019", hero, defending);
        string side = defending ? "enemy-" : "ally-";
        string blocker = defending ? "ally-2" : "enemy-2";
        var kill = Use(match, "c2019.s1", blocker);
        Assert.False(kill.Snapshot.GetUnit(blocker).IsAlive);
        Assert.False(kill.Snapshot.GetUnit(side + "2").IsAlive);
        Assert.Equal(side + "3", match.Snapshot.CurrentActorId);
        var choice = new BattleAiPolicy(data).ChooseAction(match.Snapshot);
        Assert.Equal(hero + ".s3", choice.SkillId);
        if (hero == "c1022") Assert.Equal(side + "2", choice.TargetId);
        var cast = Use(match, choice.SkillId, choice.TargetId);
        Assert.Equal(side + "2", Assert.Single(cast.Events, e => e.Kind == BattleFlowEventKind.UnitRevived).TargetId);
        Assert.True(cast.Snapshot.GetUnit(side + "2").IsAlive);
    }

    // hero 为击杀后复活队友的英雄。击杀禁复活持有者的同一技能即可复活此前倒下的队友。
    [Theory]
    [InlineData("c2019")]
    [InlineData("c2039")]
    public void KillingAngelicaAllowsRevivalInTheSameAttack(string hero)
    {
        var match = AngelicaDuel(Catalog(), hero, "c2022", false);
        var cast = Use(match, hero + ".s3", "enemy-2");
        Assert.False(cast.Snapshot.GetUnit("enemy-2").IsAlive);
        Assert.Equal("ally-2", Assert.Single(cast.Events, e => e.Kind == BattleFlowEventKind.UnitRevived).TargetId);
        Assert.True(cast.Snapshot.GetUnit("ally-2").IsAlive);
    }

    // 只调整速度固定出手顺序。席可先击倒执行官维德瑞，罪戾的安洁莉卡在场阻止其自复活，但不能写入灭亡。
    private static BattleMatch AngelicaDuel(BattleCatalogData data, string attacker, string healer, bool defending)
    {
        void Speed(string heroId, int speed)
        {
            var preset = data.heroes.Single(hero => hero.id == heroId).growthPresetId;
            data.growthPresets.Single(row => row.id == preset).speedMilli = speed * 1000;
        }
        Speed("c1004", 155);
        Speed(attacker, 130);
        Speed("c2007", 50);
        Speed("c2062", 50);
        BattleOwnedHero[] party = [new(attacker, 60, 6, 6), new("c2007", 1, 5, 0), new(healer, 60, 6, 6)];
        BattleOwnedHero[] others = [new("c1004", 60, 6, 6), new("c2062", 1, 4, 0)];
        var match = BattlePreviewFactory.CreateOwnedDuel("angelica", 17, data, defending ? others : party,
            defending ? party : others, mode: BattleMode.Pvp);
        string fallen = defending ? "enemy-2" : "ally-2";
        var first = Use(match, "c1004.s1", fallen);
        Assert.False(first.Snapshot.GetUnit(fallen).IsAlive);
        Assert.False(first.Snapshot.GetUnit(fallen).IsExtinct);
        Assert.DoesNotContain(first.Events, e => e.Kind == BattleFlowEventKind.UnitRevived);
        Assert.Equal(defending ? "enemy-1" : "ally-1", match.Snapshot.CurrentActorId);
        return match;
    }


    // 无参数，返回 void。沉默与冷却依旧禁止自动释放复活技。
    [Fact]
    public void SilenceAndCooldownStillRestrictPartyRevival()
    {
        var ai = new BattleAiPolicy(Catalog());
        var silenced = Encounter("c2022", 3, allySetup: u => u.ApplyDamage(u.Stats.MaxHealth));
        BattleB08RulesTests.Seed(silenced, "hero", BattleStatusKind.Silence, 1);
        Assert.Equal("c2022.s1", ai.ChooseAction(silenced.Snapshot).SkillId);
        var data = Catalog();
        var match = BattlePreviewFactory.CreateOwnedDuel("cooldown", 5, data,
            [new BattleOwnedHero("c2022", 60, 6, 6), new BattleOwnedHero("c1001", 1, 3, 0)],
            [new BattleOwnedHero("c1004", 60, 6, 6)], mode: BattleMode.Pvp);
        Use(match, "c1004.s1", "ally-2");
        Use(match, "c2022.s3", "ally-1");
        // 拉斯复活后保留阵亡时的位置，在席可下一次出手前先行动。
        Assert.Equal("ally-2", match.Snapshot.CurrentActorId);
        Use(match, "c1001.s1", "enemy-1");
        Use(match, "c1004.s1", "ally-2");
        Assert.False(match.Snapshot.GetUnit("ally-2").IsAlive);
        Assert.True(match.Snapshot.GetUnit("ally-1").GetCooldown("c2022.s3") > 0);
        Assert.Equal("c2022.s1", ai.ChooseAction(match.Snapshot).SkillId);
    }

    // 无参数，返回 void。灭亡目标不会触发复活优先级，手动释放也不能绕过限制。
    [Fact]
    public void ExtinctionStillForbidsRevival()
    {
        var data = Catalog();
        var match = BattlePreviewFactory.CreateOwnedDuel("extinct", 9, data,
            [new BattleOwnedHero("c2022", 60, 6, 6), new BattleOwnedHero("c1001", 1, 3, 0)],
            [new BattleOwnedHero("c1038", 60, 6, 6)], mode: BattleMode.Pvp);
        Use(match, "c1038.s3", "ally-2");
        Assert.True(match.Snapshot.GetUnit("ally-2").IsExtinct);
        Assert.Equal("c2022.s1", new BattleAiPolicy(data).ChooseAction(match.Snapshot).SkillId);
        var cast = Use(match, "c2022.s3", "ally-1");
        Assert.False(cast.Snapshot.GetUnit("ally-2").IsAlive);
        Assert.DoesNotContain(cast.Events, e => e.Kind == BattleFlowEventKind.UnitRevived);
    }

    // unit 是阵亡英雄快照，按通用生命值四舍五入规则返回复活的整数生命值。
    private static int RevivalHealth(BattleUnitSnapshot unit) => (unit.MaximumHealth * 3 + 5) / 10;
}
