using AstralOath.Shared.Battle;
using Xunit;
using static AstralOath.Shared.Battle.BattleElement;
using static AstralOath.Shared.Battle.BattleSide;

public sealed class BattleAiPolicyTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper output;
    public BattleAiPolicyTests(Xunit.Abstractions.ITestOutputHelper output) => this.output = output;

    // targetRule 为 string 敌方目标类型。返回 void，同一命令多次查询一致，不同对局的同权目标均可入选。
    [Theory]
    [InlineData("one_enemy")]
    [InlineData("two_enemies")]
    [InlineData("all_enemies")]
    public void EquallyRankedTargetsDoNotFavorTheFirstSlot(string targetRule)
    {
        var catalog = Catalog(s3: targetRule);
        var policy = new BattleAiPolicy(catalog);
        var hits = new int[4];
        var formation = new BattleFormation(new[] { Unit("actor", "hero", Enemy, 1, Fire, speed: 10000),
            Unit("front", "target", Ally, 1, Wind), Unit("top", "target", Ally, 2, Wind),
            Unit("bottom", "target", Ally, 3, Wind), Unit("back", "target", Ally, 4, Wind) });
        for (int i = 0; i < 512; i++)
        {
            var state = new BattleMatch($"tower-{i}", BattlePreviewFactory.RulesVersion, 17, formation,
                new BattleSkillResolver(catalog, randomDualChanceBp: 0)).Snapshot;
            var choice = policy.ChooseAction(state);
            Assert.Equal(choice.TargetId, policy.ChooseTarget(state, "hero.s3").TargetId);
            hits[state.GetUnit(choice.TargetId).Slot.Position - 1]++;
        }
        output.WriteLine(targetRule + " " + string.Join("/", hits));
        Assert.All(hits, total => Assert.InRange(total, 85, 171));
    }

    // 无参数，返回 void。怪物单攻在可选克制目标中抽签，前排加权不能越过属性、无敌和隐身约束。
    [Fact]
    public void DungeonAdvantagePrecedesFormationWhenNotForced()
    {
        var catalog = Catalog(s3: "one_enemy");
        var state = new BattleMatch("dungeon", BattlePreviewFactory.RulesVersion, 17, new BattleFormation(new[] {
            Unit("actor", "hero", Enemy, 1, Fire, speed: 10000), Unit("front", "target", Ally, 1, Dark, health: 1),
            Unit("top", "target", Ally, 2, Ice), Unit("rear", "target", Ally, 4, Wind) }),
            new BattleSkillResolver(catalog, randomDualChanceBp: 0)).Snapshot;
        for (ulong seed = 0; seed < 50; seed++)
            Assert.Equal("rear", new BattleAiPolicy(catalog, seed).ChooseAction(state).TargetId);
    }

    // 无参数，返回 void。副本怪物面对同属性同血量目标时，单攻前排两票，群攻主目标各一票。
    [Fact]
    public void OnlySingleTargetDungeonMonstersWeightTheFront()
    {
        var catalog = Catalog(s3: "all_enemies");
        var state = new BattleMatch("weights", BattlePreviewFactory.RulesVersion, 17, new BattleFormation(new[] {
            Unit("actor", "hero", Enemy, 1, Fire, speed: 10000), Unit("front", "target", Ally, 1, Wind),
            Unit("top", "target", Ally, 2, Wind), Unit("bottom", "target", Ally, 3, Wind), Unit("back", "target", Ally, 4, Wind) }),
            new BattleSkillResolver(catalog, randomDualChanceBp: 0)).Snapshot;
        int single = 0, area = 0;
        for (ulong seed = 0; seed < 1024; seed++)
        {
            var ai = new BattleAiPolicy(catalog, seed);
            if (ai.ChooseTarget(state, "hero.s1").TargetId == "front") single++;
            if (ai.ChooseTarget(state, "hero.s3").TargetId == "front") area++;
        }
        output.WriteLine($"single={single}, area={area}");
        Assert.InRange(single, 350, 470);
        Assert.InRange(area, 200, 310);
    }

    [Fact]
    public void OffensiveAutoUsesHighestLegalSkillAndFavorsElementBeforeHealth()
    {
        var catalog = Catalog();
        var actor = Unit("actor", "hero", Ally, 1, Fire, speed: 10000);
        var match = Match(catalog, actor, Unit("weak", "target", Enemy, 1, Ice, health: 1),
            Unit("higher-slot", "target", Enemy, 3, Wind, health: 80),
            Unit("lower-slot", "target", Enemy, 2, Wind, health: 80),
            Unit("healthier", "target", Enemy, 4, Wind, health: 100));
        var policy = new BattleAiPolicy(catalog);

        var choice = policy.ChooseAction(match.Snapshot);
        Assert.Equal(("hero.s3", "lower-slot", false), (choice.SkillId, choice.TargetId, choice.UseSoulBurn));
        var result = Submit(match, choice);
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);

        Assert.False(policy.IsSkillAvailable(result.Snapshot, "hero.s3"));
        Assert.Equal("hero.s2", policy.ChooseAction(result.Snapshot).SkillId);
        Assert.Equal(BattleCommandStatus.Accepted, Submit(match, policy.ChooseAction(result.Snapshot)).Status);
        Assert.Equal("hero.s1", policy.ChooseAction(match.Snapshot).SkillId);
    }

    [Fact]
    public void WithoutAdvantageTargetsUseHealthRatioAndExcludeDefeatedUnits()
    {
        var catalog = Catalog();
        var snapshot = Match(catalog, Unit("actor", "hero", Ally, 1, Fire, speed: 10000),
            Unit("neutral", "target", Enemy, 1, Dark, health: 35),
            Unit("disadvantaged", "target", Enemy, 2, Ice, health: 50, maximum: 200),
            Unit("dead", "target", Enemy, 3, Wind, health: 0)).Snapshot;
        Assert.Equal("disadvantaged", new BattleAiPolicy(catalog).ChooseAction(snapshot).TargetId);
    }

    [Theory]
    [InlineData("one_enemy")]
    [InlineData("two_enemies")]
    [InlineData("all_enemies")]
    public void EnemyChoiceDefersInvincibleUntilEveryLegalTargetIsInvincible(string rule)
    {
        var catalog = Catalog(s3: rule);
        var policy = new BattleAiPolicy(catalog);
        var match = Match(catalog, Unit("actor", "hero", Ally, 1, Fire, speed: 10000),
            Unit("favored", "target", Enemy, 1, Wind, health: 1),
            Unit("other", "target", Enemy, 2, Ice));
        BattleB08RulesTests.Seed(match, "favored", BattleStatusKind.Invincible, 2);
        Assert.True(policy.CanSelectTarget(match.Snapshot, "hero.s3", "favored"));
        Assert.Equal("other", policy.ChooseTarget(match.Snapshot, "hero.s3").TargetId);
        Assert.Equal("other", policy.ChooseAction(match.Snapshot).TargetId);

        BattleB08RulesTests.Seed(match, "other", BattleStatusKind.Invincible, 2);
        Assert.Equal("favored", policy.ChooseAction(match.Snapshot).TargetId);
    }

    [Fact]
    public void EqualHealthFractionsPreferNeutralOverDisadvantageEvenAtAHigherSlot()
    {
        var catalog = Catalog();
        var match = Match(catalog, Unit("actor", "hero", Ally, 1, Fire, speed: 10000),
            Unit("disadvantaged", "target", Enemy, 1, Ice, health: 20),
            Unit("neutral", "target", Enemy, 2, Dark, health: 40, maximum: 200));
        var policy = new BattleAiPolicy(catalog);
        Assert.Equal("neutral", policy.ChooseAction(match.Snapshot).TargetId);
        BattleB08RulesTests.Seed(match, "neutral", BattleStatusKind.Stealth, 2);
        Assert.Equal("disadvantaged", policy.ChooseTarget(match.Snapshot, "hero.s1").TargetId);
    }

    [Fact]
    public void ForcedAttackStillTargetsInvincibleProvoker()
    {
        var catalog = Catalog();
        var match = Match(catalog, Unit("actor", "hero", Ally, 1, Fire, speed: 10000),
            Unit("favored", "target", Enemy, 1, Wind, health: 1),
            Unit("provoker", "target", Enemy, 2, Ice, health: 200, maximum: 200));
        BattleB08RulesTests.Seed(match, "provoker", BattleStatusKind.Invincible, 2);
        BattleB08RulesTests.Seed(match, "actor", BattleStatusKind.RedirectedProvoke, 2);
        Assert.Equal("provoker", new BattleAiPolicy(catalog).ChooseAction(match.Snapshot).TargetId);
    }

    /// <summary>参数 protection 表示前排保护状态，缺省时前排已阵亡。返回 void，断言不能选前排时其他站位等权。</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(BattleStatusKind.Stealth)]
    [InlineData(BattleStatusKind.Phantom)]
    public void DungeonSingleAttackFallsBackWhenFrontIsUnavailable(BattleStatusKind? protection)
    {
        var catalog = Catalog(s3: "one_enemy");
        var match = Match(catalog, Unit("monster", "hero", Enemy, 1, Fire, speed: 10000),
            Unit("front", "target", Ally, 1, Wind, health: protection.HasValue ? 50 : 0),
            Unit("lower", "target", Ally, 2, Ice), Unit("rear", "target", Ally, 4, Wind));
        if (protection.HasValue) BattleB08RulesTests.Seed(match, "front", protection.Value, 2);
        var snapshot = match.Snapshot;
        var hits = new int[4];
        for (ulong seed = 0; seed < 1000; seed++)
        {
            var policy = new BattleAiPolicy(catalog, dungeonSeed: seed);
            var target = policy.ChooseAction(snapshot).TargetId;
            hits[snapshot.GetUnit(target).Slot.Position - 1]++;
        }
        Assert.Equal(0, hits[0]);
        Assert.InRange(hits[1], 440, 560);
        Assert.InRange(hits[3], 440, 560);
    }

    /// <summary>无参数。返回 void，断言副本挑衅指向后排时仍强制使用普攻攻击挑衅目标。</summary>
    [Fact]
    public void DungeonForcedAttackStillFollowsProvoker()
    {
        var catalog = Catalog(s3: "one_enemy");
        var match = Match(catalog, Unit("monster", "hero", Enemy, 1, Fire, speed: 10000),
            Unit("front", "target", Ally, 1, Wind), Unit("rear", "target", Ally, 4, Ice, health: 200, maximum: 200));
        BattleB08RulesTests.Seed(match, "monster", BattleStatusKind.RedirectedProvoke, 2);
        var choice = new BattleAiPolicy(catalog, dungeonSeed: 5).ChooseAction(match.Snapshot);
        Assert.Equal(("hero.s1", "rear"), (choice.SkillId, choice.TargetId));
    }

    /// <summary>side 为行动方，monster 为怪物身份。返回 void，验证敌方英雄、我方自动英雄、我方怪物即使传入副本种子也不参与前排加权。</summary>
    [Theory]
    [InlineData(Enemy, false)]
    [InlineData(Ally, false)]
    [InlineData(Ally, true)]
    public void HeroesAndAlliedMonstersIgnoreDungeonWeights(BattleSide side, bool monster)
    {
        var catalog = Catalog(s3: "one_enemy");
        var opposing = side == Ally ? Enemy : Ally;
        var actor = monster ? Unit("actor", "hero", side, 1, Fire, speed: 1000) :
            BattleUnit.CreateHero("actor", new HeroDefinition("hero", "hero", Fire, "knight", "leo",
                new BattleUnitForm("normal", "hero", ["hero.s1", "hero.s2", "hero.s3"]),
                new HeroGrowthPreset("test", 5, 60000, 60000, 60000, 1000000),
                Enumerable.Range(1, 6).Select(n => new HeroAwakeningStep(n, 0, 0))), new BattleSlot(side, 1), 60, 6, 0);
        var snapshot = Match(catalog, actor, Unit("front", "target", opposing, 1, Ice),
            Unit("rear", "target", opposing, 4, Wind, health: 1)).Snapshot;
        Assert.Equal("actor", snapshot.CurrentActorId);
        Assert.Equal(monster, snapshot.GetUnit("actor").MonsterRank.HasValue);
        Assert.Equal("rear", new BattleAiPolicy(catalog).ChooseAction(snapshot).TargetId);
        for (ulong seed = 0; seed < 64; seed++)
        {
            var ai = new BattleAiPolicy(catalog, dungeonSeed: seed);
            Assert.Equal("rear", ai.ChooseAction(snapshot).TargetId);
            Assert.Equal("rear", ai.ChooseTarget(snapshot, "hero.s1").TargetId);
        }
    }

    /// <summary>参数 invincibleFront 表示前排无敌，invincibleOthers 表示其余目标无敌。返回 void，断言副本怪物单攻不受属性和残血干扰，前排双倍权重且可复算。</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DungeonMonsterWeightsLegalSlotsAcrossElementsAndHealthAndRepeatsTheSameDecision(bool invincibleFront, bool invincibleOthers)
    {
        var catalog = Catalog(s3: "one_enemy");
        var match = Match(catalog, Unit("monster", "hero", Enemy, 1, Fire, speed: 10000),
            Unit("rear", "target", Ally, 4, Wind, health: 1), Unit("front", "target", Ally, 1, Ice),
            Unit("top", "target", Ally, 3, Dark), Unit("bottom", "target", Ally, 2, Wind, health: 75));
        if (invincibleFront) BattleB08RulesTests.Seed(match, "front", BattleStatusKind.Invincible, 2);
        if (invincibleOthers)
            foreach (var id in new[] { "top", "bottom", "rear" }) BattleB08RulesTests.Seed(match, id, BattleStatusKind.Invincible, 2);
        var snapshot = match.Snapshot;
        Assert.Equal("rear", new BattleAiPolicy(catalog).ChooseAction(snapshot).TargetId);
        int[] hits = new int[4];
        for (ulong seed = 0; seed < 5000; seed++)
        {
            var policy = new BattleAiPolicy(catalog, dungeonSeed: seed);
            var target = policy.ChooseAction(snapshot).TargetId;
            Assert.Equal(target, policy.ChooseTarget(snapshot, "hero.s3").TargetId);
            hits[snapshot.GetUnit(target).Slot.Position - 1]++;
        }
        output.WriteLine("Slot 1/2/3/4 selections: " + string.Join("/", hits));
        bool skipFront = invincibleFront && !invincibleOthers;
        if (skipFront) Assert.Equal(0, hits[0]);
        else Assert.InRange(hits[0], 1850, 2150);
        foreach (int count in hits.Skip(1))
            Assert.InRange(count, skipFront ? 1517 : 850, skipFront ? 1817 : 1150);
    }

    /// <summary>参数 targetRule 为多目标规则。返回 void，断言双目标和群攻主目标仍按属性、血量选取。</summary>
    [Theory]
    [InlineData("two_enemies")]
    [InlineData("all_enemies")]
    public void DungeonMultipleTargetsKeepElementAndHealthPriority(string targetRule)
    {
        var catalog = Catalog(s3: targetRule);
        var match = Match(catalog, Unit("monster", "hero", Enemy, 1, Fire, speed: 10000),
            Unit("front", "target", Ally, 1, Dark, health: 1),
            Unit("healthy", "target", Ally, 2, Wind),
            Unit("hurt", "target", Ally, 3, Wind, health: 75));
        for (ulong seed = 0; seed < 20; seed++)
            Assert.Equal("hurt", new BattleAiPolicy(catalog, dungeonSeed: seed).ChooseAction(match.Snapshot).TargetId);
    }

    [Theory]
    [InlineData(49, "hero.s3", "wounded")]
    [InlineData(50, "hero.s1", "enemy")]
    public void SoulWeaverSupportUsesStrictlyBelowHalfHealth(int health, string skill, string target)
    {
        var catalog = Catalog("soul_weaver", "one_ally", "all_allies");
        var snapshot = Match(catalog, Unit("actor", "hero", Ally, 1, Fire, speed: 10000),
            Unit("wounded", "target", Ally, 2, Ice, health),
            Unit("enemy", "target", Enemy, 1, Wind)).Snapshot;

        var policy = new BattleAiPolicy(catalog);
        var automatic = policy.ChooseAction(snapshot);
        Assert.Equal((skill, target), (automatic.SkillId, automatic.TargetId));
        var explicitHeal = policy.ChooseTarget(snapshot, "hero.s2");
        Assert.Equal(("hero.s2", "wounded"), (explicitHeal.SkillId, explicitHeal.TargetId));
    }

    [Theory]
    [InlineData(false, 40)]
    [InlineData(true, 90)]
    public void SelfTargetedSupportKeepsCasterAsTargetWhenAllyNeedsHelp(bool cleanse, int health)
    {
        var catalog = Catalog("soul_weaver", "all_allies", "self");
        var effect = catalog.effects.Single(row => row.skillId == "hero.s3");
        effect.operation = cleanse ? "cleanse_all" : "heal";
        effect.recipient = cleanse ? "allies" : "self";
        var match = new BattleMatch("ai", 1, 0, new BattleFormation(new[]
        {
            Unit("actor", "hero", Ally, 2, Fire, speed: 100),
            Unit("wounded", "target", Ally, 1, Wind, health),
            Unit("enemy", "target", Enemy, 1, Wind, speed: 101)
        }), new ApplyDebuffThenResolve(new BattleSkillResolver(catalog)));
        Assert.Equal(BattleCommandStatus.Accepted,
            match.Submit(new BattleSkillCommand("ai", 1, 1, "debuff", "enemy", "target.s1", "wounded")).Status);

        var policy = new BattleAiPolicy(catalog);
        var choice = policy.ChooseAction(match.Snapshot);
        Assert.Equal(("hero.s3", "actor"), (choice.SkillId, choice.TargetId));
        Assert.True(policy.CanSelectTarget(match.Snapshot, choice.SkillId, choice.TargetId));
        var result = Submit(match, choice);
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        if (cleanse) Assert.Null(result.Snapshot.GetUnit("wounded").GetStatus(BattleStatusKind.DefenseDown));
    }

    [Fact]
    public void RelevantCleansePrecedesHealAndCanTargetAHealthyAlly()
    {
        var catalog = Catalog("soul_weaver", "one_ally", "all_allies", cleanse: true);
        var match = new BattleMatch("ai", 1, 0, new BattleFormation(new[]
        {
            Unit("actor", "hero", Ally, 1, Fire, speed: 100),
            Unit("wounded", "target", Ally, 2, Wind, health: 40),
            Unit("afflicted", "target", Ally, 3, Fire),
            Unit("enemy", "target", Enemy, 1, Wind, speed: 101)
        }), new ApplyDebuffThenResolve(new BattleSkillResolver(catalog)));

        Assert.Equal(BattleCommandStatus.Accepted,
            match.Submit(new BattleSkillCommand("ai", 1, 1, "debuff", "enemy", "target.s1", "afflicted")).Status);
        var policy = new BattleAiPolicy(catalog);
        var choice = policy.ChooseAction(match.Snapshot);
        Assert.Equal(("hero.s2", "afflicted"), (choice.SkillId, choice.TargetId));
        var result = Submit(match, choice);
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        Assert.Null(result.Snapshot.GetUnit("afflicted").GetStatus(BattleStatusKind.DefenseDown));
    }

    [Fact]
    public void SelectedBurnHonorsSoulAndSkillCostAndAutoNeverSpendsSoul()
    {
        var catalog = Catalog();
        var skill = catalog.skills.Single(row => row.slot == 2);
        skill.soulBurnKind = "increase_damage";
        skill.soulBurnCost = 10;
        catalog.skills.Single(row => row.slot == 3).resourceCost = 100;
        var actor = Unit("actor", "hero", Ally, 1, Fire, speed: 10000);
        var foe = Unit("foe", "target", Enemy, 1, Wind);
        var policy = new BattleAiPolicy(catalog);
        var empty = Match(catalog, actor, foe).Snapshot;
        Assert.False(policy.IsSkillAvailable(empty, "hero.s3"));
        Assert.Null(policy.ChooseTarget(empty, "hero.s2", useSoulBurn: true));
        Assert.Null(policy.ChooseTarget(empty, "target.s1"));
        Assert.False(policy.ChooseAction(empty).UseSoulBurn);

        var match = new BattleMatch("ai", 1, 0, new BattleFormation(new[] { actor, foe }),
            new BattleSkillResolver(catalog), new BattleFlowRules(initialAllySoul: 10));
        Assert.True(policy.IsSkillAvailable(match.Snapshot, "hero.s2", useSoulBurn: true));
        var burn = policy.ChooseTarget(match.Snapshot, "hero.s2", useSoulBurn: true);
        Assert.True(burn.UseSoulBurn);
        Assert.Equal(BattleCommandStatus.Accepted, Submit(match, burn).Status);
        Assert.Equal(0, match.Snapshot.AllySoul);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ElenaOpensWithTeamInvincibilityAtFullHealthUnlessSilenced(bool silenced)
    {
        var data = BattleBatch02Tests.Catalog();
        var actor = Unit("actor", "c1091", Ally, 1, Ice, speed: 500);
        var enemy = Unit("enemy", "c1071", Enemy, 1, Wind, health: 10000, maximum: 10000);
        var match = Match(data, actor, enemy);
        if (silenced) BattleB08RulesTests.Seed(match, "actor", BattleStatusKind.Silence, 1);
        var policy = new BattleAiPolicy(data);
        var action = policy.ChooseAction(match.Snapshot);
        Assert.Equal(silenced ? "c1091.s1" : "c1091.s3", action.SkillId);
        Assert.Equal(BattleCommandStatus.Accepted, Submit(match, action).Status);
        if (!silenced)
        {
            Assert.True(match.Snapshot.GetUnit("actor").GetCooldown("c1091.s3") > 0);
            Assert.Equal("c1091.s1", policy.ChooseAction(match.Snapshot).SkillId);
        }
    }

    // 验证群盾与苏醒独立于治疗。awakening（int）为觉醒等级，healthPercent（int）为队友血量百分比，unhealable（bool）指禁疗。返回 void。
    [Theory]
    [InlineData(0, 100, false)]
    [InlineData(3, 100, false)]
    [InlineData(3, 50, false)]
    [InlineData(3, 30, true)]
    public void RoanaProtectsLivingAlliesWithoutWaitingForHealing(int awakening, int healthPercent, bool unhealable)
    {
        var match = BattleBatch02Tests.Encounter("c1102", awakening,
            allySetup: unit => unit.ApplyDamage(unit.CurrentHealth * (100 - healthPercent) / 100));
        if (unhealable) BattleB08RulesTests.Seed(match, "ally", BattleStatusKind.Unhealable, 2);
        var policy = new BattleAiPolicy(BattleBatch02Tests.Catalog());
        var action = policy.ChooseAction(match.Snapshot);
        Assert.Equal("c1102.s3", action.SkillId);
        var result = Submit(match, action);
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        var ally = result.Snapshot.GetUnit("ally");
        Assert.NotNull(ally.GetStatus(BattleStatusKind.Barrier));
        Assert.NotNull(ally.GetStatus(BattleStatusKind.ReviveBuff));
        Assert.Equal("c1102.s1", policy.ChooseAction(result.Snapshot).SkillId);
    }

    // 验证全队无法强化时的选技。hero（string）为施法者，awakening（int）为觉醒等级，wounded（bool）指有残血队友，slot（int）为预期技能位。返回 void。
    [Theory]
    [InlineData("c1102", 0, true, 1)]
    [InlineData("c1102", 3, false, 1)]
    [InlineData("c1102", 3, true, 3)]
    [InlineData("c2049", 3, false, 3)]
    public void BlockedTeamBuffNeedsEffectiveHealingOrCleanse(string hero, int awakening, bool wounded, int slot)
    {
        var match = BattleBatch02Tests.Encounter(hero, awakening,
            allySetup: unit => unit.ApplyDamage(wounded ? unit.CurrentHealth * 3 / 4 : 0));
        foreach (var id in new[] { "hero", "ally" })
            BattleB08RulesTests.Seed(match, id, BattleStatusKind.Unbuffable, 2);
        var action = new BattleAiPolicy(BattleBatch02Tests.Catalog()).ChooseAction(match.Snapshot);
        Assert.Equal($"{hero}.s{slot}", action.SkillId);
        if (hero == "c2049")
        {
            var ally = Submit(match, action).Snapshot.GetUnit("ally");
            Assert.Null(ally.GetStatus(BattleStatusKind.Unbuffable));
            Assert.NotNull(ally.GetStatus(BattleStatusKind.ReviveBuff));
        }
    }

    // 验证满血开场。hero（string）为精灵师，slot（int）为预期技能位，enemyTarget（bool）为是否对敌施放。返回 void。
    [Theory]
    [InlineData("c2049", 3, false)]
    [InlineData("c1076", 3, false)]
    [InlineData("c1054", 3, false)]
    [InlineData("c3044", 2, false)]
    [InlineData("c1018", 3, false)]
    [InlineData("c1060", 3, true)]
    [InlineData("c3053", 3, true)]
    [InlineData("c3075", 3, true)]
    [InlineData("c2039", 3, true)]
    [InlineData("c3105", 3, true)]
    [InlineData("c1091", 3, true)]
    [InlineData("c2021", 2, true)]
    [InlineData("c3042", 1, true)]
    [InlineData("c2022", 1, true)]
    public void WeaverOpensWithLegalTeamSupportOrOffense(string hero, int slot, bool enemyTarget)
    {
        var data = BattleBatch02Tests.Catalog();
        var policy = new BattleAiPolicy(data);
        var state = new BattleMatch("ai", BattlePreviewFactory.RulesVersion, 0,
            new BattleFormation(new[] { Unit("actor", hero, Enemy, 1, Ice, speed: 500),
                Unit("foe", "c1001", Ally, 1, Fire) }), new BattleSkillResolver(data)).Snapshot;
        var choice = policy.ChooseAction(state);
        Assert.Equal(($"{hero}.s{slot}", enemyTarget ? "foe" : "actor"), (choice.SkillId, choice.TargetId));
        Assert.True(policy.CanSelectTarget(state, choice.SkillId, choice.TargetId));
    }

    // 开场变身冷却中应保留普通治疗，变身后可直接开群体攻击强化。无参数，返回 void。
    [Fact]
    public void TamarinneWaitsForTransformationThenUsesIdolBuffAtFullHealth()
    {
        var match = BattleBatch02Tests.Encounter("c1067");
        var policy = new BattleAiPolicy(BattleBatch02Tests.Catalog());
        int remaining = match.Snapshot.GetUnit("hero").GetCooldown("c1067.s3");
        Assert.True(remaining > 0);
        for (int i = 0; i < remaining && match.Snapshot.GetUnit("hero").GetCooldown("c1067.s3") > 0; i++)
        {
            var action = policy.ChooseAction(match.Snapshot);
            Assert.Equal("c1067.s1", action.SkillId);
            Assert.Equal(BattleCommandStatus.Accepted, Submit(match, action).Status);
        }
        var show = policy.ChooseAction(match.Snapshot);
        Assert.Equal("c1067.s3", show.SkillId);
        var transformed = Submit(match, show);
        Assert.NotNull(transformed.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Idol));
        var song = policy.ChooseAction(transformed.Snapshot);
        Assert.Equal("c1067.s2", song.SkillId);
        Assert.NotNull(Submit(match, song).Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.AttackUp));
    }

    // 新策略保留合法性检查与旧战局选技。status（BattleStatusKind）为限制行动的状态，返回 void。
    [Theory]
    [InlineData(BattleStatusKind.Silence)]
    [InlineData(BattleStatusKind.Provoke)]
    public void ProactiveBuffStillRespectsRestrictionsAndLegacyRules(BattleStatusKind status)
    {
        var data = BattleBatch02Tests.Catalog();
        var policy = new BattleAiPolicy(data);
        var legacy = new BattleMatch("ai", BattlePreviewFactory.RetainedProvokeRulesVersion, 0,
            new BattleFormation(new[] { Unit("actor", "c1102", Ally, 1, Ice, speed: 500),
                Unit("foe", "c1001", Enemy, 1, Fire) }), new BattleSkillResolver(data));
        Assert.Equal("c1102.s1", policy.ChooseAction(legacy.Snapshot).SkillId);
        var match = BattleBatch02Tests.Encounter("c1102");
        BattleB08RulesTests.Seed(match, "hero", status, 2, source: "enemy2");
        var action = policy.ChooseAction(match.Snapshot);
        Assert.Equal("c1102.s1", action.SkillId);
        if (status == BattleStatusKind.Provoke) Assert.Equal("enemy2", action.TargetId);
    }

    // 无参数，返回 void。使用实表执行尤贝乌斯两次自动决策，验证全队获得暴击强化后本人立即接大招。
    [Fact]
    public void FuriousOpensWithCritBuffThenUsesUltimateOnTheGrantedTurn()
    {
        var match = BattleBatch02Tests.Encounter("c1087", awakening: 3);
        var policy = new BattleAiPolicy(BattleBatch02Tests.Catalog());
        Assert.True(policy.CanSelectTarget(match.Snapshot, "c1087.s3", "enemy1"));
        var first = policy.ChooseAction(match.Snapshot);
        Assert.Equal("c1087.s2", first.SkillId);
        Assert.False(first.UseSoulBurn);
        var result = Submit(match, first);
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.ExtraTurnGranted);
        Assert.Equal("hero", result.Snapshot.CurrentActorId);
        Assert.NotNull(result.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.CriticalChanceUp));
        Assert.False(policy.IsSkillAvailable(result.Snapshot, "c1087.s2"));
        var next = policy.ChooseAction(result.Snapshot);
        Assert.Equal("c1087.s3", next.SkillId);
        Assert.Equal(BattleCommandStatus.Accepted, Submit(match, next).Status);
    }

    // hero 是英雄模板，awakening 是已觉醒次数，slot 是预期首发技能位。返回 void。
    [Theory]
    [InlineData("c1087", 2, 3)]
    [InlineData("c1087", 6, 2)]
    [InlineData("c2046", 2, 3)]
    [InlineData("c2046", 3, 2)]
    [InlineData("c1074", 0, 2)]
    [InlineData("c1079", 0, 2)]
    [InlineData("c2003", 0, 2)]
    [InlineData("c2082", 0, 2)]
    [InlineData("c3102", 0, 2)]
    [InlineData("c2072", 6, 3)]
    [InlineData("c1024", 6, 3)]
    public void OnlyAvailableExtraTurnsOverrideNormalSkillOrder(string hero, int awakening, int slot)
    {
        var data = BattleBatch02Tests.Catalog();
        var side = new[] { new BattleOwnedHero(hero, 60, 6, awakening) };
        var match = BattlePreviewFactory.CreateOwnedDuel("opener", 73, data, side, side);
        var policy = new BattleAiPolicy(data);
        Assert.True(policy.IsSkillAvailable(match.Snapshot, hero + ".s3"));
        Assert.Equal($"{hero}.s{slot}", policy.ChooseAction(match.Snapshot).SkillId);
    }

    // status 是限制施法的减益。返回 void，确保优先级不会使额外回合技能越过施法限制。
    [Theory]
    [InlineData(BattleStatusKind.Silence)]
    [InlineData(BattleStatusKind.Provoke)]
    public void FuriousCannotBypassForcedBasics(BattleStatusKind status)
    {
        var match = BattleBatch02Tests.Encounter("c1087", 6);
        BattleB08RulesTests.Seed(match, "hero", status, 2, source: "enemy2");
        var action = new BattleAiPolicy(BattleBatch02Tests.Catalog()).ChooseAction(match.Snapshot);
        Assert.Equal("c1087.s1", action.SkillId);
        if (status == BattleStatusKind.Provoke) Assert.Equal("enemy2", action.TargetId);
    }

    // 无参数，返回 void。旧对局按规则 43 复用原指令顺序，避免恢复时改变行动者。
    [Fact]
    public void PreviousBattleKeepsItsSlotFirstOpening()
    {
        var data = BattleBatch02Tests.Catalog();
        var side = new[] { new BattleOwnedHero("c1087", 60, 6, 3) };
        var match = BattlePreviewFactory.CreateOwnedDuel("slot", 73, data, side, side, rulesVersion: 43u);
        Assert.Equal("c1087.s3", new BattleAiPolicy(data).ChooseAction(match.Snapshot).SkillId);
    }

    // 验证卡琳先破甲、克劳乌半血以下才用大招，保留手动施法、光暗变体和旧规则。
    // hero（string）为英雄，health（int）为生命百分比，first、next（int）为两次行动的预期技能位。返回 void。
    [Theory]
    [InlineData("c1011", 100, 2, 3)]
    [InlineData("c1070", 100, 2, 1)]
    [InlineData("c1070", 50, 2, 1)]
    [InlineData("c1070", 49, 3, 2)]
    [InlineData("c2011", 100, 3, 1)]
    [InlineData("c2070", 100, 3, 1)]
    public void KarinAndKrauUseTheirOwnOpeningPriorities(string hero, int health, int first, int next)
    {
        var data = BattleBatch02Tests.Catalog();
        var policy = new BattleAiPolicy(data);
        // rules（uint）为规则版本，返回 BattleMatch，双方技能与属性固定。
        BattleMatch Duel(uint rules) => new("ai", rules, 0, new BattleFormation(new[]
        {
            Unit("actor", hero, Ally, 1, Ice, health, speed: 500),
            Unit("foe", "c1001", Enemy, 1, Fire, health: 100000, maximum: 100000)
        }), new BattleSkillResolver(data));
        Assert.Equal(hero + ".s3", policy.ChooseAction(Duel(BattlePreviewFactory.RetainedProvokeRulesVersion).Snapshot).SkillId);
        var match = Duel(BattlePreviewFactory.RulesVersion);
        Assert.True(policy.CanSelectTarget(match.Snapshot, hero + ".s3", "foe"));
        var action = policy.ChooseAction(match.Snapshot);
        Assert.Equal(($"{hero}.s{first}", "foe"), (action.SkillId, action.TargetId));
        Assert.Equal(BattleCommandStatus.Accepted, Submit(match, action).Status);
        Assert.Equal($"{hero}.s{next}", policy.ChooseAction(match.Snapshot).SkillId);
    }

    // 验证非群增益的普通治疗严格低于半血才使用。health（int）为队友生命百分比，slot（int）为预期技能位，返回 void。
    [Theory]
    [InlineData(49, 3)]
    [InlineData(50, 1)]
    public void CurrentWeaverStillSavesOrdinaryHealing(int health, int slot)
    {
        var match = BattleBatch02Tests.Encounter("c1017",
            allySetup: unit => unit.ApplyDamage(unit.CurrentHealth * (100 - health) / 100));
        var choice = new BattleAiPolicy(BattleBatch02Tests.Catalog()).ChooseAction(match.Snapshot);
        Assert.Equal($"c1017.s{slot}", choice.SkillId);
    }

    [Fact]
    public void PreviewSlimeAndPassiveOrSilencedActionsHaveUsableFallbacks()
    {
        var catalog = Catalog();
        var passive = catalog.skills.Single(row => row.slot == 2);
        passive.target = "passive";
        catalog.effects = catalog.effects.Where(row => row.skillId != passive.id).ToArray();
        var actor = Unit("actor", "hero", Ally, 1, Fire, speed: 100);
        var enemy = Unit("enemy", "target", Enemy, 1, Ice, speed: 101);
        var match = new BattleMatch("ai", 1, 0, new BattleFormation(new[] { actor, enemy }),
            new ApplyDebuffThenResolve(new BattleSkillResolver(catalog), BattleStatusKind.Silence));

        Assert.Equal(BattleCommandStatus.Accepted,
            match.Submit(new BattleSkillCommand("ai", 1, 1, "debuff", "enemy", "target.s1", "actor")).Status);
        var policy = new BattleAiPolicy(catalog);
        Assert.False(policy.IsSkillAvailable(match.Snapshot, "hero.s2"));
        Assert.False(policy.IsSkillAvailable(match.Snapshot, "hero.s3"));
        Assert.Equal("hero.s1", policy.ChooseAction(match.Snapshot).SkillId);

        var slime = Unit("slime", "preview.slime", Enemy, 1, Ice, speed: 1000,
            skills: new[] { BattlePreviewFactory.SlimeSkillId });
        var preview = new BattleMatch("ai", 1, 0, new BattleFormation(new[] { actor, slime }),
            new BattleSkillResolver(catalog, includePreviewSlime: true));
        Assert.Equal(BattlePreviewFactory.SlimeSkillId, policy.ChooseAction(preview.Snapshot).SkillId);
        Assert.Equal(BattleCommandStatus.Accepted, Submit(preview, policy.ChooseAction(preview.Snapshot)).Status);
    }

    private static BattleMatch Match(BattleCatalogData catalog, params BattleUnit[] units) =>
        new("ai", 1, 0, new BattleFormation(units), new BattleSkillResolver(catalog, randomDualChanceBp: 0));

    private static BattleUnit Unit(string id, string hero, BattleSide side, int position, BattleElement element,
        int health = 100, int maximum = 100, int speed = 1, string[]? skills = null)
    {
        skills ??= Enumerable.Range(1, 3).Select(slot => $"{hero}.s{slot}").ToArray();
        var definition = new MonsterDefinition(hero, hero, element, new BattleUnitForm("standard", hero, skills));
        var unit = BattleUnit.CreateMonster(id, definition, new BattleSlot(side, position), 60,
            MonsterRank.Normal, new BattleStats(10, maximum, 500, speed));
        unit.ApplyDamage(maximum - health);
        return unit;
    }

    private static BattleCatalogData Catalog(string heroClass = "knight", string s2 = "one_enemy",
        string s3 = "all_enemies", bool cleanse = false)
    {
        var skills = new[] { "one_enemy", s2, s3 }.Select((target, index) => new BattleCatalogData.SkillRow
        {
            id = $"hero.s{index + 1}", heroId = "hero", target = target, slot = index + 1,
            cooldownTurns = index == 0 ? 0 : 3, attackRateBp = 10000, powerBp = 10000, casterHealthHealBp = 1500
        }).ToArray();
        return new BattleCatalogData
        {
            schemaVersion = 2,
            heroes = new[] { new BattleCatalogData.HeroRow { id = "hero", heroClass = heroClass } },
            skills = skills,
            effects = skills.Select(row => new BattleCatalogData.EffectRow
            {
                skillId = row.id, order = 1, phase = "impact", recipient = "targets", chanceBp = 10000,
                operation = row.slot == 2 && cleanse ? "cleanse" : row.target.EndsWith("ally") ||
                    row.target == "all_allies" ? "heal" : "damage",
                status = "none", condition = "none", value = cleanse ? 1 : 0
            }).ToArray(),
            enhancements = Array.Empty<BattleCatalogData.EnhancementRow>()
        };
    }

    private static BattleCommandResult Submit(BattleMatch match, BattleAiChoice choice)
    {
        var snapshot = match.Snapshot;
        var sequence = snapshot.LastCommandSequence + 1;
        return match.Submit(new BattleSkillCommand(snapshot.BattleId, snapshot.RulesVersion, sequence,
            $"action-{sequence}", snapshot.CurrentActorId, choice.SkillId, choice.TargetId, choice.UseSoulBurn));
    }

    private sealed class ApplyDebuffThenResolve : IBattleActionResolver
    {
        private readonly BattleSkillResolver resolver;
        private readonly BattleStatusKind debuff;
        internal ApplyDebuffThenResolve(BattleSkillResolver resolver, BattleStatusKind debuff = BattleStatusKind.DefenseDown)
        {
            this.resolver = resolver;
            this.debuff = debuff;
        }

        public bool TryResolve(BattleActionContext context, BattleSkillCommand command, BattleRandom random,
            out BattleActionResolution resolution)
        {
            if (command.Sequence != 1) return resolver.TryResolve(context, command, random, out resolution);
            resolution = new BattleActionResolution(new[] { BattleChange.ApplyStatus(command.ActorId, command.TargetId, debuff, 2) });
            return true;
        }
    }
}
