using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch03PersistenceTests
{
    [Fact]
    public void NativeDefenseAndHitCountPersistThroughOneHundredOwnerTurnsWithoutAnotherIncomingAttack()
    {
        var match = Encounter(withReviver: false);
        Use(match, "fixture.enemy.poke", "pyllis");
        var initial = match.Snapshot.GetUnit("pyllis");
        Assert.Equal(670, initial.GetStatus(BattleStatusKind.DefenseGrowth)!.Strength);
        Assert.Equal(1, initial.GetStatus(BattleStatusKind.GuardHitCount)!.Strength);
        int ownTurns = 0, commands = 0;
        while (ownTurns < 100 && commands++ < 500)
        {
            Assert.Equal(BattleOutcome.InProgress, match.Snapshot.Outcome);
            string actor = match.Snapshot.CurrentActorId;
            if (actor == "pyllis")
            {
                var result = Use(match, "c3005.s1", "enemy");
                Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.TurnEnded && e.SourceId == "pyllis");
                ownTurns++;
            }
            else
            {
                var result = Use(match, "fixture.enemy.wait");
                Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.Damage);
            }
            var state = match.Snapshot.GetUnit("pyllis");
            Assert.True(state.IsAlive);
            Assert.Equal(670, state.GetStatus(BattleStatusKind.DefenseGrowth)!.Strength);
            Assert.Equal(1, state.GetStatus(BattleStatusKind.GuardHitCount)!.Strength);
        }
        Assert.Equal(100, ownTurns);
        Assert.Equal(BattleOutcome.InProgress, match.Snapshot.Outcome);
    }

    [Fact]
    public void ActualDefeatImmediatelyClearsBothIntrinsicGuardStates()
    {
        var match = Encounter(withReviver: true);
        Use(match, "fixture.enemy.poke", "pyllis");
        Assert.NotNull(match.Snapshot.GetUnit("pyllis").GetStatus(BattleStatusKind.DefenseGrowth));
        Assert.NotNull(match.Snapshot.GetUnit("pyllis").GetStatus(BattleStatusKind.GuardHitCount));
        AdvanceTo(match, "enemy");
        var defeated = Use(match, "fixture.enemy.kill", "pyllis");
        Assert.Contains(defeated.Events, e => e.Kind == BattleFlowEventKind.UnitDefeated && e.TargetId == "pyllis");
        Assert.False(defeated.Snapshot.GetUnit("pyllis").IsAlive);
        var death = Assert.Single(defeated.Events, e => e.Kind == BattleFlowEventKind.UnitDefeated && e.TargetId == "pyllis");
        var removed = defeated.Events.Where(e => e.Kind == BattleFlowEventKind.StatusRemoved && e.TargetId == "pyllis" &&
            (e.StatusKind == BattleStatusKind.DefenseGrowth || e.StatusKind == BattleStatusKind.GuardHitCount)).ToArray();
        Assert.Equal(2, removed.Length);
        Assert.All(removed, e => Assert.True(e.Sequence > death.Sequence));
        Assert.Null(defeated.Snapshot.GetUnit("pyllis").GetStatus(BattleStatusKind.DefenseGrowth));
        Assert.Null(defeated.Snapshot.GetUnit("pyllis").GetStatus(BattleStatusKind.GuardHitCount));
        Assert.Equal(BattleOutcome.InProgress, defeated.Snapshot.Outcome);
    }

    [Fact]
    public void RealRuellRevivalClearsOldStacksAndTheNextOrdinaryAttackStartsCountingFromOne()
    {
        var match = Encounter(withReviver: true);
        Use(match, "fixture.enemy.poke", "pyllis");
        AdvanceTo(match, "enemy");
        Use(match, "fixture.enemy.kill", "pyllis");
        Assert.False(match.Snapshot.GetUnit("pyllis").IsAlive);
        AdvanceTo(match, "reviver");
        var revived = Use(match, "c2022.s3");
        Assert.Contains(revived.Events, e => e.Kind == BattleFlowEventKind.UnitRevived && e.TargetId == "pyllis");
        var fresh = revived.Snapshot.GetUnit("pyllis");
        Assert.True(fresh.IsAlive);
        Assert.Null(fresh.GetStatus(BattleStatusKind.DefenseGrowth));
        Assert.Null(fresh.GetStatus(BattleStatusKind.GuardHitCount));
        AdvanceTo(match, "enemy");
        var attacked = Use(match, "fixture.enemy.poke", "pyllis");
        Assert.Equal(670, attacked.Snapshot.GetUnit("pyllis").GetStatus(BattleStatusKind.DefenseGrowth)!.Strength);
        Assert.Equal(1, attacked.Snapshot.GetUnit("pyllis").GetStatus(BattleStatusKind.GuardHitCount)!.Strength);
    }

    private static BattleMatch Encounter(bool withReviver)
    {
        var catalog = BattleBatch02Tests.Catalog();
        var native = catalog.skills.Where(s => s.heroId == "c3005" && !s.hidden).OrderBy(s => s.slot).ToArray();
        Assert.Equal(new[] { 1, 2, 3 }, native.Select(s => s.slot));
        var probe = new[] {
            new BattleCatalogData.SkillRow { id="fixture.enemy.poke",heroId="fixture.enemy",slot=1,target="one_enemy",attackRateBp=10000,powerBp=10000,soulBurnKind="none" },
            new BattleCatalogData.SkillRow { id="fixture.enemy.wait",heroId="fixture.enemy",slot=2,target="self",soulBurnKind="none" },
            new BattleCatalogData.SkillRow { id="fixture.enemy.kill",heroId="fixture.enemy",slot=3,target="one_enemy",soulBurnKind="none" }
        };
        catalog.skills = catalog.skills.Concat(probe).ToArray();
        catalog.effects = catalog.effects.Concat(new[] {
            Effect(probe[0].id,"damage"),Effect(probe[1].id,"readiness","self"),Effect(probe[2].id,"fixed_damage",value:1000000)
        }).ToArray();
        var units = new List<BattleUnit> {
            Hero("pyllis","c3005",1,100000),
            BattleUnit.CreateMonster("enemy",new MonsterDefinition("fixture.enemy","fixture.enemy",BattleElement.Fire,
                new BattleUnitForm("normal","fixture.enemy",probe.Select(p=>p.id))),new BattleSlot(BattleSide.Enemy,1),60,MonsterRank.Normal,
                new BattleStats(1,1000000000,300,200,0,15000,0,1000000))
        };
        if(withReviver) units.Add(Hero("reviver","c2022",2,50000));
        var match = new BattleMatch("batch03-permanent",BattlePreviewFactory.RulesVersion,17,new BattleFormation(units),
            new BattleSkillResolver(catalog,randomDualChanceBp:0),new BattleFlowRules(openingReadinessMaxBp:0,maxTurns:1000));
        Assert.Equal("enemy",match.Snapshot.CurrentActorId);
        return match;

        BattleUnit Hero(string instance,string id,int position,int speed)
        {
            var row = Assert.Single(catalog.heroes,h=>h.id==id);
            var source = Assert.Single(catalog.growthPresets,p=>p.id==row.growthPresetId);
            var form = new BattleUnitForm("standard",id,catalog.skills.Where(s=>s.heroId==id && !s.hidden).OrderBy(s=>s.slot).Select(s=>s.id));
            var preset = new HeroGrowthPreset("fixture."+id,source.nativeStars,source.attackCoefficientMilli,source.healthCoefficientMilli,source.defenseCoefficientMilli,speed);
            var steps = catalog.awakeningSteps.Where(a=>a.heroId==id).OrderBy(a=>a.rank).Select(a=>new HeroAwakeningStep(a.rank,a.attackFlat,a.healthFlat,a.attackPercentBp,a.healthPercentBp,a.defensePercentBp,a.speedFlat,a.critChanceBp,a.critDamageBp,a.effectivenessBp,a.effectResistanceBp));
            return BattleUnit.CreateHero(instance,new HeroDefinition(id,row.nameKey,Enum.Parse<BattleElement>(row.element,true),row.heroClass,row.zodiac,form,preset,steps),
                new BattleSlot(BattleSide.Ally,position),60,6,3);
        }
    }
    private static BattleCatalogData.EffectRow Effect(string skill,string operation,string recipient="targets",int value=0)=>
        new(){id=skill+".1",skillId=skill,order=1,phase="impact",operation=operation,recipient=recipient,status="none",chanceBp=10000,value=value,condition="none"};
    private static void AdvanceTo(BattleMatch match,string actor)
    {
        for(int attempt=0;attempt<20 && match.Snapshot.CurrentActorId!=actor;attempt++)
        {
            string active = match.Snapshot.CurrentActorId;
            if(active=="enemy")Use(match,"fixture.enemy.wait");
            else if(active=="pyllis")Use(match,"c3005.s1","enemy");
            else Use(match,"c2022.s1","enemy");
        }
        Assert.Equal(actor,match.Snapshot.CurrentActorId);
    }
    private static BattleCommandResult Use(BattleMatch match,string skill,string? target=null)
    {
        var snapshot=match.Snapshot;ulong next=snapshot.LastCommandSequence+1;
        var result=match.Submit(new BattleSkillCommand(snapshot.BattleId,snapshot.RulesVersion,next,"persist-"+next,snapshot.CurrentActorId,skill,target!));
        Assert.Equal(BattleCommandStatus.Accepted,result.Status);
        return result;
    }
}
