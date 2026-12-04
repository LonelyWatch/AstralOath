using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch02Tests;

public sealed class BattleBatch02ConfirmedRulesTests
{
    [Theory]
    [InlineData(true,false,false)][InlineData(true,true,false)][InlineData(true,false,true)][InlineData(true,true,true)]
    [InlineData(false,false,false)][InlineData(false,true,false)][InlineData(false,false,true)][InlineData(false,true,true)]
    public void SourceAchatesBalancesThroughUnhealableAndOnlyRejectsTheSeparateHealing(bool selfLower,bool blockSelf,bool blockAlly)
    {
        var (match,data)=Achates(selfLower,blockSelf,blockAlly,false);
        VerifyAchates(match,data,blockSelf,blockAlly);
    }

    [Fact]
    public void SourceAchatesBalancesUsingInjuredEffectiveMaximumHealthEvenThroughUnhealable()
    {
        var (match,data)=Achates(true,true,true,true);
        Assert.True(match.Snapshot.GetUnit("hero").InjuryAmount>0);
        VerifyAchates(match,data,true,true);
    }

    private static void VerifyAchates(BattleMatch match,BattleCatalogData data,bool blockSelf,bool blockAlly)
    {
        var before=match.Snapshot;var self=before.GetUnit("hero");var ally=before.GetUnit("ally");
        Assert.Equal(blockSelf,self.GetStatus(BattleStatusKind.Unhealable)!=null);
        Assert.Equal(blockAlly,ally.GetStatus(BattleStatusKind.Unhealable)!=null);
        bool selfLower=(long)self.CurrentHealth*ally.MaximumHealth<(long)ally.CurrentHealth*self.MaximumHealth;
        int balancedSelf=selfLower?Scale((decimal)self.MaximumHealth*ally.CurrentHealth/ally.MaximumHealth):self.CurrentHealth;
        int balancedAlly=selfLower?ally.CurrentHealth:Scale((decimal)ally.MaximumHealth*self.CurrentHealth/self.MaximumHealth);
        var result=Use(match,"c2017.s3","ally");
        int expectedSelf=Math.Min(self.MaximumHealth,balancedSelf+(blockSelf?0:Scale(self.MaximumHealth*.15m)));
        int expectedAlly=Math.Min(ally.MaximumHealth,balancedAlly+(blockAlly?0:Scale(ally.MaximumHealth*.15m)));
        Assert.Equal(expectedSelf,result.Snapshot.GetUnit("hero").CurrentHealth);
        Assert.Equal(expectedAlly,result.Snapshot.GetUnit("ally").CurrentHealth);
        var balance=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.HealthBalanced);
        Assert.Equal(selfLower?"hero":"ally",balance.TargetId);
        Assert.Equal(selfLower?balancedSelf:balancedAlly,balance.RemainingHealth);
        Assert.Equal(selfLower?self.MaximumHealth:ally.MaximumHealth,balance.MaximumHealth);
        var prevented=result.Events.Where(e=>e.Kind==BattleFlowEventKind.EffectRejected && e.EffectRejection==BattleEffectRejection.HealingPrevented).ToArray();
        Assert.Equal((blockSelf?1:0)+(blockAlly?1:0),prevented.Length);
        Assert.Equal((blockSelf?0:1)+(blockAlly?0:1),result.Events.Count(e=>e.Kind==BattleFlowEventKind.Healing));
        Assert.All(result.Events.Where(e=>e.Kind==BattleFlowEventKind.Healing || e.EffectRejection==BattleEffectRejection.HealingPrevented),e=>Assert.True(balance.Sequence<e.Sequence));
        Assert.Equal("balance_health",data.effects.Single(e=>e.skillId=="c2017.s3" && e.operation=="balance_health").operation);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void SourceSpecterDoubleTargetBasicKeepsOldAttackUntilItsLastTargetEvenWhenTheFirstRevives(bool reviveFirst)
    {
        var data=Catalog();var hero=Hero(data,"c2050","hero",BattleSide.Ally,1,500);
        var seed=Monster("seed",BattleSide.Enemy,1,1,1);var fragile=reviveFirst?Hero(data,"c2007","fragile",BattleSide.Enemy,2,1):Monster("fragile",BattleSide.Enemy,2,1,1);
        if(reviveFirst)fragile.ApplyDamage(fragile.CurrentHealth-1);
        var durable=Monster("durable",BattleSide.Enemy,3,500000,1);
        var match=Match(data,new[]{hero,seed,fragile,durable});
        Use(match,"c2050.s3","seed");
        var before=match.Snapshot.GetUnit("hero");Assert.Equal(700,before.GetStatus(BattleStatusKind.DeathGrowth).Strength);
        Assert.True(before.GetCooldown("c2050.s3")>0);
        var result=Use(match,"c2050.s1","fragile");
        var damage=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="durable");
        Assert.Equal(Damage(before,300,data.skills.Single(s=>s.id=="c2050.s1"),damage,700),damage.Amount);
        Assert.Equal(1400,result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.DeathGrowth).Strength);
        var grown=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied && e.Status?.Kind==BattleStatusKind.DeathGrowth);
        Assert.True(damage.Sequence<grown.Sequence);
        Assert.Equal(reviveFirst,result.Events.Any(e=>e.Kind==BattleFlowEventKind.UnitRevived && e.TargetId=="fragile"));
    }

    [Fact]
    public void SourceSpecterKeepsOldDefenseForTheWholeAreaAttackAndUsesNewDefenseOnTheNextAttack()
    {
        var (match,data)=DefendingSpecter(false);var before=match.Snapshot.GetUnit("stene");
        var first=Use(match,"fixture.area");
        var damage=Assert.Single(first.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="stene");
        Assert.Equal(EpicSevenCombatMath.Damage(1000,before.Stats.Defense,500000,10000,10000,0,0,0,damage.HitKind,15000),damage.Amount);
        Assert.Equal(700,first.Snapshot.GetUnit("stene").GetStatus(BattleStatusKind.DeathGrowth).Strength);
        Assert.True(damage.Sequence<Assert.Single(first.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied && e.Status?.Kind==BattleStatusKind.DeathGrowth).Sequence);
        var second=Use(match,"fixture.area");var next=Assert.Single(second.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="stene");
        Assert.Equal(EpicSevenCombatMath.Damage(1000,before.Stats.Defense*1.07m,500000,10000,10000,0,0,0,next.HitKind,15000),next.Amount);
    }

    [Fact]
    public void ACounterIsANewAttackAndAlreadyUsesTheDeathGrowthEarnedFromTheIncomingAreaAttack()
    {
        var (match,data)=DefendingSpecter(true);var before=match.Snapshot.GetUnit("stene");
        var result=Use(match,"fixture.area");
        var counter=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Action && e.Origin==BattleActionOrigin.Counter);
        // Submit also advances to the attacker's next turn, where source S1 poison can tick.
        var damage=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId=="stene" && e.HitKind!=BattleHitKind.None);
        Assert.Equal(Damage(before,300,data.skills.Single(s=>s.id=="c2050.s1"),damage,700),damage.Amount);
        Assert.True(Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied && e.Status?.Kind==BattleStatusKind.DeathGrowth).Sequence<counter.Sequence);
    }

    [Fact]
    public void AnExtraAttackIsANewAttackAndUsesGrowthBeforeTheNextTurn()
    {
        var data=Catalog();Add(data,"fixture.area","all_enemies",true,new[]{E("fixture.area",1,"impact","damage"),E("fixture.area",2,"after_attack","trigger_skill","self",1)});
        var hero=Hero(data,"c2050","hero",BattleSide.Ally,1,500,extra:new[]{"fixture.area"});var beforeMax=hero.CurrentHealth;
        var match=Match(data,new[]{hero,Monster("fragile",BattleSide.Enemy,1,1,1),Monster("durable",BattleSide.Enemy,2,500000,1)});
        var before=match.Snapshot.GetUnit("hero");var result=Use(match,"fixture.area");
        var follow=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Action && e.Origin==BattleActionOrigin.ExtraAttack);
        var damage=result.Events.Where(e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="durable").Last();
        Assert.Equal(Damage(before,300,data.skills.Single(s=>s.id=="c2050.s1"),damage,700),damage.Amount);
        Assert.True(Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied && e.Status?.Kind==BattleStatusKind.DeathGrowth).Sequence<follow.Sequence);
    }

    [Fact]
    public void MultipleActualDeathsCountOnceEachEvenIfOneVictimImmediatelyRevives()
    {
        var data=Catalog();Add(data,"fixture.area","all_enemies",true,new[]{E("fixture.area",1,"impact","damage")});
        var hero=Hero(data,"c2050","hero",BattleSide.Ally,1,500,extra:new[]{"fixture.area"});
        var arbiter=Hero(data,"c2007","arbiter",BattleSide.Enemy,1,1);arbiter.ApplyDamage(arbiter.CurrentHealth-1);
        var match=Match(data,new[]{hero,arbiter,Monster("fragile",BattleSide.Enemy,2,1,1),Monster("durable",BattleSide.Enemy,3,500000,1)});
        var result=Use(match,"fixture.area");
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.UnitRevived && e.TargetId=="arbiter");
        Assert.Equal(1400,result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.DeathGrowth).Strength);
        ulong lastDamage=result.Events.Where(e=>e.Kind==BattleFlowEventKind.Damage).Max(e=>e.Sequence);
        Assert.All(result.Events.Where(e=>e.Kind==BattleFlowEventKind.StatusApplied && e.Status?.Kind==BattleStatusKind.DeathGrowth),e=>Assert.True(lastDamage<e.Sequence));
    }

    [Fact]
    public void FinalTeamWipeStillPublishesGrowthAfterTheLastActualDeath()
    {
        var data=Catalog();Add(data,"fixture.area","all_enemies",true,new[]{E("fixture.area",1,"impact","damage")});
        var hero=Hero(data,"c2050","hero",BattleSide.Ally,1,500,extra:new[]{"fixture.area"});
        var result=Use(Match(data,new[]{hero,Monster("one",BattleSide.Enemy,1,1,1),Monster("two",BattleSide.Enemy,2,1,1)}),"fixture.area");
        Assert.Equal(BattleOutcome.AllyVictory,result.Snapshot.Outcome);
        Assert.Equal(1400,result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.DeathGrowth).Strength);
        Assert.True(result.Events.Last(e=>e.Kind==BattleFlowEventKind.Damage).Sequence<result.Events.First(e=>e.Kind==BattleFlowEventKind.StatusApplied && e.Status?.Kind==BattleStatusKind.DeathGrowth).Sequence);
    }

    [Fact]
    public void RealDeathThenRueleReviveRestoresPhantomAndNormalAllyProtection()
    {
        var data=Catalog();Add(data,"fixture.area","all_enemies",true,new[]{E("fixture.area",1,"impact","damage")});
        var stene=Hero(data,"c2050","stene",BattleSide.Ally,2,1);stene.ApplyDamage(stene.CurrentHealth-1);
        var ruele=Hero(data,"c1022","ruele",BattleSide.Ally,1,500);
        var attacker=Monster("attacker",BattleSide.Enemy,1,500000,600,new[]{"fixture.area","c1006.s1"});
        var match=Match(data,new[]{ruele,stene,attacker});Assert.NotNull(match.Snapshot.GetUnit("stene").GetStatus(BattleStatusKind.Phantom));
        var lethal=Use(match,"fixture.area");Assert.False(lethal.Snapshot.GetUnit("stene").IsAlive);Assert.Equal("ruele",match.Snapshot.CurrentActorId);
        var revive=Use(match,"c1022.s3","stene");
        Assert.True(revive.Snapshot.GetUnit("stene").IsAlive);Assert.NotNull(revive.Snapshot.GetUnit("stene").GetStatus(BattleStatusKind.Phantom));
        var born=Assert.Single(revive.Events,e=>e.Kind==BattleFlowEventKind.UnitRevived && e.TargetId=="stene");
        Assert.True(born.Sequence<Assert.Single(revive.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied && e.TargetId=="stene" && e.Status?.Kind==BattleStatusKind.Phantom).Sequence);
        Assert.Equal("attacker",match.Snapshot.CurrentActorId);
        var s=match.Snapshot;Assert.Equal(BattleCommandStatus.InvalidAction,match.Submit(new BattleSkillCommand(s.BattleId,s.RulesVersion,s.LastCommandSequence+1,"protected","attacker","c1006.s1","stene")).Status);
    }

    [Theory] [InlineData("provoker",BattleCommandStatus.Accepted)] [InlineData("normal",BattleCommandStatus.InvalidAction)]
    public void ProvokeKeepsPriorityOverPhantomProtection(string target,BattleCommandStatus expected)
    {
        var data=Catalog();Add(data,"fixture.provoke","one_enemy",false,new[]{E("fixture.provoke",1,"impact","apply_status",status:"Provoke",turns:2)});
        var provoker=Hero(data,"c2050","provoker",BattleSide.Ally,1,600,extra:new[]{"fixture.provoke"});
        var attacker=Monster("attacker",BattleSide.Enemy,1,500000,500,new[]{"c1006.s1"});
        var match=Match(data,new[]{provoker,Monster("normal",BattleSide.Ally,2,500000,1),attacker});
        Use(match,"fixture.provoke","attacker",burn:true);
        Assert.Equal("attacker",match.Snapshot.CurrentActorId);Assert.Equal("provoker",match.Snapshot.GetUnit("attacker").GetStatus(BattleStatusKind.Provoke).SourceId);
        var s=match.Snapshot;Assert.Equal(expected,match.Submit(new BattleSkillCommand(s.BattleId,s.RulesVersion,s.LastCommandSequence+1,"forced","attacker","c1006.s1",target)).Status);
    }

    private static (BattleMatch,BattleCatalogData) Achates(bool selfLower,bool blockSelf,bool blockAlly,bool injured)
    {
        var d=Catalog();var effects=new List<BattleCatalogData.EffectRow>();
        if(blockSelf)effects.Add(E("fixture.prepare",effects.Count+1,"impact","apply_status","self",status:"Unhealable",turns:3));
        if(blockAlly)effects.Add(E("fixture.prepare",effects.Count+1,"impact","apply_status",status:"Unhealable",turns:3));
        effects.Add(E("fixture.prepare",effects.Count+1,"after_attack","grant_extra_turn","self"));Add(d,"fixture.prepare","one_ally",false,effects.ToArray());
        var hero=Hero(d,"c2017","hero",BattleSide.Ally,1,500,2,new[]{"fixture.prepare"});hero.ApplyDamage(hero.CurrentHealth-hero.CurrentHealth*(selfLower?2:8)/10);
        var ally=Monster("ally",BattleSide.Ally,2,20000,1);ally.ApplyDamage(20000-(selfLower?16000:4000));
        var attacker=Monster("enemy",BattleSide.Enemy,1,500000,injured?600:1);
        if(injured)
        {
            Add(d,"fixture.injury","one_enemy",true,new[]{E("fixture.injury",1,"impact","damage"),E("fixture.injury",2,"after_hit","injury",value:2000)});
            attacker=Monster("enemy",BattleSide.Enemy,1,500000,600,new[]{"fixture.injury"});
        }
        var match=Match(d,new[]{hero,ally,attacker});
        if(injured)Use(match,"fixture.injury","hero");
        Assert.Equal("hero",match.Snapshot.CurrentActorId);Use(match,"fixture.prepare","ally",burn:true);return(match,d);
    }
    private static (BattleMatch,BattleCatalogData) DefendingSpecter(bool counter)
    {
        var d=Catalog();Add(d,"fixture.area","all_enemies",true,new[]{E("fixture.area",1,"impact","damage")});
        var extras=Array.Empty<string>();
        if(counter){Add(d,"fixture.counter","passive",false,new[]{E("fixture.counter",1,"battle_start","apply_status","self",10000,"Counter",3)});extras=new[]{"fixture.counter"};}
        return(Match(d,new[]{Monster("attacker",BattleSide.Ally,1,500000,500,new[]{"fixture.area"}),Monster("fragile",BattleSide.Enemy,1,1,1),Hero(d,"c2050","stene",BattleSide.Enemy,2,1,extra:extras)}),d);
    }
    private static BattleUnit Hero(BattleCatalogData data,string hero,string id,BattleSide side,int slot,int speed,int awakening=3,string[]? extra=null)
    {
        var skills=data.skills.Where(s=>s.heroId==hero).OrderBy(s=>s.slot).Select(s=>s.id).Concat(extra??Array.Empty<string>()).ToArray();
        return BattleUnit.CreateHero(id,new HeroDefinition(hero,hero,BattleElement.Dark,"mage","cancer",new BattleUnitForm("normal",hero,skills),
            new HeroGrowthPreset("fixture",5,60000,900000,60000,speed*1000),Enumerable.Range(1,6).Select(n=>new HeroAwakeningStep(n,0,0))),new BattleSlot(side,slot),60,6,awakening);
    }
    private static BattleUnit Monster(string id,BattleSide side,int slot,int hp,int speed,string[]? skills=null)=>BattleUnit.CreateMonster(id,
        new MonsterDefinition(id,id,BattleElement.Dark,new BattleUnitForm("normal",id,skills??new[]{"c1001.s1"})),new BattleSlot(side,slot),60,MonsterRank.Normal,new BattleStats(1000,hp,300,speed,0,15000));
    private static BattleMatch Match(BattleCatalogData d,BattleUnit[] units)=>new("confirmed",BattlePreviewFactory.RulesVersion,17,new BattleFormation(units),new BattleSkillResolver(d,randomDualChanceBp:0),new BattleFlowRules(openingReadinessMaxBp:0,initialAllySoul:50));
    private static int Scale(decimal value)=>(int)Math.Round(value,MidpointRounding.AwayFromZero);
    private static int Damage(BattleUnitSnapshot actor,decimal defense,BattleCatalogData.SkillRow skill,BattleFlowEvent damage,int growth)=>EpicSevenCombatMath.Damage(
        actor.Stats.Attack*(1+growth/10000m),defense,actor.MaximumHealth,skill.attackRateBp!.Value,skill.powerBp!.Value,0,0,0,damage.HitKind,actor.Stats.CritDamageBp);
    private static BattleCatalogData.EffectRow E(string skill,int order,string phase,string operation,string recipient="targets",int value=0,string status="none",int turns=0)=>new(){id=skill+"."+order,skillId=skill,order=order,phase=phase,operation=operation,recipient=recipient,value=value,status=status,turns=turns,chanceBp=10000,condition="none",chanceBonusStatus="none"};
    private static void Add(BattleCatalogData d,string id,string target,bool damage,BattleCatalogData.EffectRow[] effects)
    {
        d.skills=d.skills.Append(new BattleCatalogData.SkillRow{id=id,slot=4,target=target,attackRateBp=damage?10000:null,powerBp=damage?10000:null,soulBurnCost=damage?0:1,soulBurnKind=damage?"none":"ignore_resistance"}).ToArray();
        d.effects=d.effects.Concat(effects).ToArray();
    }
}