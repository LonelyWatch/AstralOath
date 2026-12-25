using AstralOath.Shared.Battle;
using Xunit;
using static AstralOath.Shared.Battle.BattleElement;
using static AstralOath.Shared.Battle.BattleSide;

public sealed class BattleAiPolicyTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper output;
    public BattleAiPolicyTests(Xunit.Abstractions.ITestOutputHelper output) => this.output = output;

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
