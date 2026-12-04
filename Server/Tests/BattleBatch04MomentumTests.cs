using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;

public sealed class BattleBatch04MomentumTests
{
    [Fact]
    public void MultipleDamageRowsCountAsOneAttackAndOnlyLaterAttacksReadTheCappedGrowth()
    {
        var skill=S("hero.s1",1,"one_enemy",true);var passive=S("hero.s2",2,"passive");var wait=S("enemy.s1",1,"self");
        var data=D([skill,passive,wait],[E(skill.id,1,"impact","damage"),E(skill.id,2,"impact","damage"),E(passive.id,1,"after_caster_attack","stack_attack_momentum","self",1000,"AttackMomentum",5),E(wait.id,1,"impact","readiness","self")]);
        var match=Fixture(data);
        for(int attack=1;attack<=7;attack++)
        {
            var result=Use(match,skill.id,"enemy");var hits=result.Events.Where(e=>e.Kind==BattleFlowEventKind.Damage).ToArray();Assert.Equal(2,hits.Length);
            foreach(var hit in hits)Assert.Equal(Damage(1000m*(1+Math.Min(5,attack-1)/10m),hit.HitKind),hit.Amount);
            var changes=result.Events.Where(e=>e.Kind==BattleFlowEventKind.StatusApplied && e.StatusKind!.ToString()=="AttackMomentum").ToArray();
            if(attack<=5){var gain=Assert.Single(changes);Assert.True(gain.Sequence>hits[^1].Sequence);Assert.Equal(attack*1000,gain.Status!.Strength);}else Assert.Empty(changes);
            Assert.Equal(Math.Min(5,attack)*1000,Assert.Single(result.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="AttackMomentum").Strength);
        }
    }

    [Fact]
    public void AnImmediateExtraAttackReadsTheParentLayerAndAddsExactlyOneIndependentLayer()
    {
        var primary=S("hero.s1",1,"one_enemy",true);var passive=S("hero.s2",2,"passive");var extra=S("hero.s3",3,"one_enemy",true);var wait=S("enemy.s1",1,"self");
        var data=D([primary,passive,extra,wait],[E(primary.id,1,"impact","damage"),E(primary.id,2,"after_attack","trigger_skill","self",3),E(extra.id,1,"impact","damage"),E(passive.id,1,"after_caster_attack","stack_attack_momentum","self",1000,"AttackMomentum",5),E(wait.id,1,"impact","readiness","self")]);
        var result=Use(Fixture(data),primary.id,"enemy");var hits=result.Events.Where(e=>e.Kind==BattleFlowEventKind.Damage).ToArray();Assert.Equal(2,hits.Length);
        Assert.Equal(Damage(1000,hits[0].HitKind),hits[0].Amount);Assert.Equal(Damage(1100,hits[1].HitKind),hits[1].Amount);
        var gains=result.Events.Where(e=>e.Kind==BattleFlowEventKind.StatusApplied && e.StatusKind!.ToString()=="AttackMomentum").ToArray();Assert.Equal(2,gains.Length);
        Assert.Equal(new[]{1000,2000},gains.Select(e=>e.Status!.Strength));Assert.True(hits[0].Sequence<gains[0].Sequence && gains[0].Sequence<hits[1].Sequence && hits[1].Sequence<gains[1].Sequence);
    }

    [Fact]
    public void SpeedGrowthChangesBothRealReadinessProgressAndTheFollowingSpeedScaledDamage()
    {
        BattleMatch Build(bool control)
        {
            var attack=S("hero.s1",1,"one_enemy",true);attack.casterSpeedDamagePpm=1000;var passive=S("hero.s2",2,"passive");var wait=S("enemy.s1",1,"self");
            var growth=control?E(attack.id,2,"after_attack","apply_status","self",1000,"SpeedUp",20):E(passive.id,1,"after_caster_attack","stack_speed_momentum","self",1000,"SpeedMomentum",5);
            return Fixture(D([attack,passive,wait],[E(attack.id,1,"impact","damage"),growth,E(wait.id,1,"impact","readiness","self")]),balanced:true);
        }
        var native=Build(false);var reference=Build(true);
        Use(native,"hero.s1","enemy");Use(reference,"hero.s1","enemy");
        Assert.Equal(reference.Snapshot.CurrentActorId,native.Snapshot.CurrentActorId);
        Assert.Equal(reference.Snapshot.Units.Select(u=>u.ReadinessBp),native.Snapshot.Units.Select(u=>u.ReadinessBp));
        for(int attempt=0;attempt<4 && native.Snapshot.CurrentActorId!="hero";attempt++)
        {
            Use(native,"enemy.s1");Use(reference,"enemy.s1");Assert.Equal(reference.Snapshot.CurrentActorId,native.Snapshot.CurrentActorId);
            Assert.Equal(reference.Snapshot.Units.Select(u=>u.ReadinessBp),native.Snapshot.Units.Select(u=>u.ReadinessBp));
        }
        Assert.Equal("hero",native.Snapshot.CurrentActorId);
        var a=Use(native,"hero.s1","enemy");var b=Use(reference,"hero.s1","enemy");
        Assert.Equal(Assert.Single(b.Events,e=>e.Kind==BattleFlowEventKind.Damage).Amount,Assert.Single(a.Events,e=>e.Kind==BattleFlowEventKind.Damage).Amount);
        Assert.Equal(2000,Assert.Single(a.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="SpeedMomentum").Strength);
    }

    [Fact]
    public void ActualDeathClearsNewMomentumImmediatelyAndARealReviveStartsFresh()
    {
        var attack=S("hero.s1",1,"one_enemy",true);var passive=S("hero.s2",2,"passive");var kill=S("enemy.s1",1,"one_enemy");var wait=S("enemy.s2",2,"self");var revive=S("ally.s1",1,"one_ally_including_dead");
        var data=D([attack,passive,kill,wait,revive],[E(attack.id,1,"impact","damage"),E(passive.id,1,"after_caster_attack","stack_attack_momentum","self",1000,"AttackMomentum",5),E(passive.id,2,"after_caster_attack","stack_speed_momentum","self",100,"SpeedMomentum",5),E(kill.id,1,"impact","fixed_damage",value:100000),E(wait.id,1,"impact","readiness","self"),E(revive.id,1,"impact","revive",value:10000)]);
        var match=Fixture(data,balanced:true,withReviver:true);Use(match,attack.id,"enemy");Assert.Equal("enemy",match.Snapshot.CurrentActorId);
        var death=Use(match,kill.id,"hero");Assert.False(death.Snapshot.GetUnit("hero").IsAlive);
        Assert.DoesNotContain(death.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString() is "AttackMomentum" or "SpeedMomentum");
        var defeated=Assert.Single(death.Events,e=>e.Kind==BattleFlowEventKind.UnitDefeated && e.TargetId=="hero");
        Assert.Equal(2,death.Events.Count(e=>e.Kind==BattleFlowEventKind.StatusRemoved && e.TargetId=="hero" && e.Sequence>defeated.Sequence && e.StatusKind!.ToString() is "AttackMomentum" or "SpeedMomentum"));
        for(int attempt=0;attempt<8 && match.Snapshot.CurrentActorId!="ally";attempt++)Use(match,wait.id);
        Assert.Equal("ally",match.Snapshot.CurrentActorId);var fresh=Use(match,revive.id,"hero");Assert.True(fresh.Snapshot.GetUnit("hero").IsAlive);
        Assert.DoesNotContain(fresh.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString() is "AttackMomentum" or "SpeedMomentum");
    }

    [Fact]
    public void CounterAndDualAttacksEachApplyOneLayerToTheirActualAttacker()
    {
        var own=S("hero.s1",1,"one_enemy",true);var passive=S("hero.s2",2,"passive");var incoming=S("enemy.s1",1,"one_enemy",true);
        var counter=D([own,passive,incoming],[E(own.id,1,"impact","damage"),E(passive.id,1,"battle_start","apply_status","self",10000,"Counter",5),E(passive.id,2,"after_caster_attack","stack_attack_momentum","self",1000,"AttackMomentum",5),E(incoming.id,1,"impact","damage")]);
        var response=Use(Fixture(counter,incoming:true),incoming.id,"hero");
        Assert.Single(response.Events,e=>e.Kind==BattleFlowEventKind.Action && e.SourceId=="hero" && e.Origin==BattleActionOrigin.Counter);
        Assert.Equal(1000,Assert.Single(response.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="AttackMomentum").Strength);
        var lead=S("hero.s1",1,"one_enemy",true);var helper=S("ally.s1",1,"one_enemy",true);var helperPassive=S("ally.s2",2,"passive");var wait=S("enemy.s1",1,"self");
        var dual=D([lead,helper,helperPassive,wait],[E(lead.id,1,"impact","damage"),E(helper.id,1,"impact","damage"),E(helperPassive.id,1,"passive","passive_dual_chance","self",10000),E(helperPassive.id,2,"after_caster_attack","stack_attack_momentum","self",1000,"AttackMomentum",5),E(wait.id,1,"impact","readiness","self")]);
        var together=Use(Fixture(dual,withReviver:true),lead.id,"enemy");
        Assert.Single(together.Events,e=>e.Kind==BattleFlowEventKind.Action && e.SourceId=="ally" && e.Origin==BattleActionOrigin.DualAttack);
        Assert.Equal(1000,Assert.Single(together.Snapshot.GetUnit("ally").Statuses,s=>s.Kind.ToString()=="AttackMomentum").Strength);
        Assert.DoesNotContain(together.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="AttackMomentum");
    }

    [Fact]
    public void BothMomentumStatesRemainForOneHundredNonAttackingOwnerTurns()
    {
        var hit=S("hero.s1",1,"one_enemy",true);var passive=S("hero.s2",2,"passive");var wait=S("hero.s3",3,"self");var other=S("enemy.s1",1,"self");
        var data=D([hit,passive,wait,other],[E(hit.id,1,"impact","damage"),E(passive.id,1,"after_caster_attack","stack_attack_momentum","self",1000,"AttackMomentum",5),E(passive.id,2,"after_caster_attack","stack_speed_momentum","self",100,"SpeedMomentum",5),E(wait.id,1,"impact","readiness","self"),E(other.id,1,"impact","readiness","self")]);
        var match=Fixture(data);Use(match,hit.id,"enemy");
        for(int turn=0;turn<100;turn++)
        {
            Assert.Equal("hero",match.Snapshot.CurrentActorId);Use(match,wait.id);
            Assert.Equal(1000,Assert.Single(match.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="AttackMomentum").Strength);
            Assert.Equal(100,Assert.Single(match.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="SpeedMomentum").Strength);
        }
    }

    private static int Damage(decimal attack,BattleHitKind kind)=>EpicSevenCombatMath.Damage(attack,300,10000,10000,10000,0,0,0,kind,15000);
    private static BattleMatch Fixture(BattleCatalogData data,bool balanced=false,bool withReviver=false,bool incoming=false)
    {
        BattleUnit Unit(string id,BattleSide side,int position,int speed)=>BattleUnit.CreateMonster(id,new MonsterDefinition(id,id,BattleElement.Dark,new BattleUnitForm("normal",id,data.skills.Where(s=>s.heroId==id).Select(s=>s.id))),new BattleSlot(side,position),60,MonsterRank.Normal,new BattleStats(1000,id=="enemy"?5000000:10000,300,speed,0,15000));
        var units=new List<BattleUnit>{Unit("hero",BattleSide.Ally,1,incoming?500:501),Unit("enemy",BattleSide.Enemy,1,incoming?501:balanced?500:1)};if(withReviver)units.Add(Unit("ally",BattleSide.Ally,2,499));
        return new BattleMatch("batch04-momentum",BattlePreviewFactory.RulesVersion,17,new BattleFormation(units),new BattleSkillResolver(data,randomDualChanceBp:0),new BattleFlowRules(openingReadinessMaxBp:0));
    }
}