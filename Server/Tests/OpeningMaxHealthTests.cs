using System.Reflection;
using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;

public sealed class OpeningMaxHealthTests
{
    private const string Operation = "opening_max_health";
    private const string Event = "OpeningMaxHealthApplied";

    private static BattleCatalogData Catalog(int? bp, params BattleCatalogData.EffectRow[] more)
    {
        var effects = new List<BattleCatalogData.EffectRow> { E("hero.s1",1,"impact","readiness","self"),
            E("enemy.s1",1,"impact","fixed_damage",value:20000) };
        if (bp.HasValue) effects.Add(E("hero.s2",1,"battle_start",Operation,"self",bp.Value));
        effects.AddRange(more);
        return D([S("hero.s1",1,"self"), S("hero.s2",2,"passive"), S("enemy.s1",1,"one_enemy")], effects.ToArray());
    }

    [Theory]
    [InlineData(0,10000,12000,12000)]
    [InlineData(1,4001,12500,5001)]
    public void EnhancementAndOpeningHealthFractionAreAppliedOnce(int rank,int initial,int maximum,int current)
    {
        var data=Catalog(2000);
        data.enhancements=[new(){skillId="hero.s2",step=1,kind="passive_stat_bp",value=500}];
        var match=Match(data,health:initial,rank:rank);
        var before=match.Snapshot.GetUnit("hero");
        Assert.Equal(maximum,before.Stats.MaxHealth);
        Assert.Equal(current,before.CurrentHealth);
        var applied=Assert.Single(match.OpeningEvents, e=>e.Kind.ToString()==Event);
        Assert.Equal(current,applied.RemainingHealth);
        Assert.Equal(maximum,applied.MaximumHealth);
        var result=Use(match,"hero.s1");
        Assert.DoesNotContain(result.Events,e=>e.Kind.ToString()==Event);
        Assert.Equal(maximum,result.Snapshot.GetUnit("hero").MaximumHealth);
    }

    [Theory]
    [InlineData(null)] [InlineData(0)] [InlineData(1)]
    public void ZeroOrAbsentBonusKeepsPanelAndHasNoRedundantEvent(int? bp)
    {
        var match=Match(Catalog(bp),health:3000);
        int bonus=bp??0;
        Assert.Equal(10000+bonus,match.Snapshot.GetUnit("hero").Stats.MaxHealth);
        Assert.Equal(3000,match.Snapshot.GetUnit("hero").CurrentHealth);
        Assert.Equal(bonus>0?1:0,match.OpeningEvents.Count(e=>e.Kind.ToString()==Event));
    }

    [Fact]
    public void ASecondBattleOnTheSameInputUsesTheOriginalPanelAndMaxHealthSaturates()
    {
        BattleUnit Unit(string id,BattleSide side,int health,params string[] ids) => BattleUnit.CreateMonster(id,
            new MonsterDefinition(id,id,BattleElement.Fire,new BattleUnitForm("base",id,ids)),new BattleSlot(side,1),
            60,MonsterRank.Normal,new BattleStats(10,health,10,1000));
        var hero=Unit("hero",BattleSide.Ally,2000000000,"hero.s1","hero.s2");
        hero.ApplyDamage(1000000000);
        var formation=new BattleFormation(new[]{hero,Unit("enemy",BattleSide.Enemy,10000,"enemy.s1")});
        for(int i=0;i<2;i++)
        {
            var match=new BattleMatch("repeat",1,1,formation,new BattleSkillResolver(Catalog(int.MaxValue)));
            Assert.Equal(int.MaxValue,match.Snapshot.GetUnit("hero").Stats.MaxHealth);
            Assert.Equal(int.MaxValue/2,match.Snapshot.GetUnit("hero").CurrentHealth);
            Assert.Equal(2000000000,hero.Stats.MaxHealth);
            Assert.Equal(1000000000,hero.CurrentHealth);
        }
    }

    [Fact]
    public void NegativeConfiguredBonusIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(()=>Match(Catalog(-1)));
    }

    [Fact]
    public void TheEntireOpeningPassSeesTheIncreasedHealthEvenWhenTheConsumerIsListedFirst()
    {
        var data=Catalog(null,E("hero.s2",1,"battle_start","opening_attack_from_health","self",1000),
            E("hero.s2",2,"battle_start",Operation,"self",1000),E("hero.s2",3,"battle_start",Operation,"self",1000));
        var match=Match(data);
        Assert.Single(match.OpeningEvents,e=>e.Kind.ToString()==Event);
        Assert.Equal(1200,match.Snapshot.GetUnit("hero").OpeningAttackBonus);
        Assert.Equal(12000,match.Snapshot.GetUnit("hero").MaximumHealth);
    }

    [Fact]
    public void OpeningBarrierAndFirstHealingTickUseTheProjectedHealth()
    {
        var data=Catalog(null,E("hero.s2",1,"battle_start","apply_status","self",0,"Barrier",2),
            E("hero.s2",2,"battle_start","apply_status","self",1000,"ContinuousHealing",2),
            E("hero.s2",3,"battle_start",Operation,"self",2000));
        data.skills.Single(skill=>skill.id=="hero.s2").casterHealthBarrierBp=2500;
        var match=Match(data,health:5000);
        var hero=match.Snapshot.GetUnit("hero");
        Assert.Equal(3000,hero.GetStatus(BattleStatusKind.Barrier)!.Strength);
        Assert.Equal(1200,Assert.Single(match.OpeningEvents,e=>e.Kind==BattleFlowEventKind.Healing).Amount);
        Assert.Equal(7200,hero.CurrentHealth);
        var wire=BattlePresentationWire.Unit("hero",new BattleCatalogData.HeroRow{id="hero",nameKey="hero"},hero.Level,
            hero.Element,hero.Slot,hero.Form,hero.Stats,hero.CurrentHealth,hero.ReadinessBp,new(),[],0,0,0,false,false);
        Assert.Equal(12000,wire.MaximumHealth);
        Assert.Equal(7200,wire.CurrentHealth);
    }

    [Fact]
    public void RevivingUsesTheNewMaximumWithoutReapplyingTheOpeningBonus()
    {
        var match=Match(Catalog(2000,E("hero.s2",2,"on_defeated","self_revive","self",5000)),incoming:true);
        var result=Use(match,"enemy.s1","hero");
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.UnitDefeated);
        Assert.Equal(6000,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.UnitRevived).RemainingHealth);
        Assert.DoesNotContain(result.Events,e=>e.Kind.ToString()==Event);
        Assert.Equal(12000,result.Snapshot.GetUnit("hero").Stats.MaxHealth);
    }

    [Fact]
    public void FrenzyUsesTheRaisedPermanentHealthAndKeepsThePriorSnapshot()
    {
        var frenzy=new BattleFrenzyRules("test",[new BattleFrenzyStage(1,1,0,0,2500,0,0)]);
        var match=Match(Catalog(2000),rules:new BattleFlowRules(frenzy:frenzy));
        var before=match.Snapshot.GetUnit("hero");
        var after=Use(match,"hero.s1").Snapshot.GetUnit("hero");
        Assert.Equal(12000,before.MaximumHealth);
        Assert.Equal(12000,after.Stats.MaxHealth);
        Assert.Equal(9000,after.MaximumHealth);
    }

    private sealed class InjectOpeningChange : IBattleActionResolver
    {
        public bool TryResolve(BattleActionContext context,BattleSkillCommand command,BattleRandom random,out BattleActionResolution resolution)
        {
            var factory=typeof(BattleChange).GetMethod("OpeningMaxHealth",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.NotNull(factory);
            var change=(BattleChange)factory!.Invoke(null,[command.ActorId,12000])!;
            resolution=new BattleActionResolution([change]);
            return true;
        }
    }

    [Fact]
    public void ARegularActionCannotSupplyAnOpeningChange()
    {
        BattleUnit Unit(string id,BattleSide side)=>BattleUnit.CreateMonster(id,new MonsterDefinition(id,id,BattleElement.Fire,
            new BattleUnitForm("base",id,["step"])),new BattleSlot(side,1),1,MonsterRank.Normal,new BattleStats(10,10000,10,100));
        var match=new BattleMatch("guard",1,2,new BattleFormation([Unit("a",BattleSide.Ally),Unit("b",BattleSide.Enemy)]),new InjectOpeningChange());
        var s=match.Snapshot;
        var result=match.Submit(new BattleSkillCommand(s.BattleId,1,1,"once",s.CurrentActorId,"step",s.CurrentActorId));
        Assert.Equal(BattleCommandStatus.InvalidResolution,result.Status);
        Assert.Same(s,match.Snapshot);
        Assert.Equal(10000,s.GetUnit(s.CurrentActorId).MaximumHealth);
    }

    [Fact]
    public void InjuryCanTakeHalfOfTheRaisedPermanentHealth()
    {
        var strike=S("hero.s1",1,"one_enemy",true);
        var data=D([strike,S("enemy.s1",1,"self"),S("enemy.s2",2,"passive")],
            [E("hero.s1",1,"impact","damage"),E("hero.s1",2,"after_hit","injury",value:5000),
             E("enemy.s1",1,"impact","readiness","self"),E("enemy.s2",1,"battle_start",Operation,"self",2000)]);
        var baseline=D(data.skills,data.effects.Where(e=>e.operation!=Operation).ToArray());
        int initial=Match(baseline,enemyHero:true).Snapshot.GetUnit("enemy").Stats.MaxHealth;
        strike.attackRateBp=50000;
        var match=Match(data,enemyHero:true);
        var result=Use(match,"hero.s1","enemy");
        int boosted=initial+(int)((long)initial*2000/10000);
        Assert.Equal(boosted,match.Snapshot.GetUnit("enemy").Stats.MaxHealth);
        Assert.Equal(boosted/2,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.InjuryApplied).Amount);
    }
}
