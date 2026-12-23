using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch05PrimitivesTests;

public sealed class BattleBatch05PrimitivesTests
{
    [Theory]
    [InlineData("all_enemies",0,2500,1)][InlineData("all_enemies",1,3000,2)]
    [InlineData("all_enemies",2,2550,3)][InlineData("two_enemies",1,3000,0)]
    [InlineData("one_enemy",0,3000,0)][InlineData("converted",1,3000,2)]
    public void AllTargetReductionUsesActualWholeEnemyTargetRuleRatherThanTargetCount(string targeting,int others,int rate,int reducedTargets)
    {
        BattleCatalogData Data(bool guarded)
        {
            var attack=S("hero.s1",1,targeting=="converted"?"one_enemy":targeting,true);
            attack.aoeWhenBuffed=targeting=="converted";
            var passive=S("enemy.s2",2,"passive");
            var guard=E(passive.id,1,"damage_guard","damage_reduction","allies",guarded?rate:0);guard.condition=guarded?"all_target_attack":"none";
            var data=D([attack,passive],[E(attack.id,1,"impact","damage"),guard]);
            if(targeting=="converted")
            {
                var opening=S("hero.s2",2,"passive");data.skills=data.skills.Append(opening).ToArray();
                data.effects=data.effects.Append(E(opening.id,1,"battle_start","apply_status","self",6000,"DefenseUp",3)).ToArray();
            }
            return data;
        }
        var baseline=Use(M(Data(false),otherEnemies:others),"hero.s1","enemy").Events.Where(e=>e.Kind==BattleFlowEventKind.Damage).ToArray();
        var result=Use(M(Data(true),otherEnemies:others),"hero.s1","enemy").Events.Where(e=>e.Kind==BattleFlowEventKind.Damage).ToArray();
        Assert.Equal(baseline.Length,result.Length);
        Assert.Equal(reducedTargets,result.Count(e=>e.Amount<baseline.Single(b=>b.TargetId==e.TargetId).Amount));
        foreach(var damage in result)
        {
            int raw=baseline.Single(e=>e.TargetId==damage.TargetId).Amount;
            Assert.Equal(reducedTargets>0?EpicSevenCombatMath.Damage(1000,300,10000,10000,10000,0,0,0,damage.HitKind,15000,damageMultiplier:1m-rate/10000m):raw,damage.Amount);
        }
    }

    [Theory]
    [InlineData("heal",3500,650)][InlineData("heal",4000,600)]
    [InlineData("heal_target_health",4500,550)][InlineData("heal_caster_attack",5000,500)]
    public void SingleLivingEnemyHealingAuraReducesEveryDirectHealAtTheReceiver(string operation,int reduction,int expected)
    {
        var heal=S("hero.s1",1,"self");heal.casterHealthHealBp=1000;
        var passive=S("enemy.s2",2,"passive");
        var e=E(heal.id,1,"impact",operation,"self",operation=="heal_caster_attack"?10000:1000);
        var data=D([heal,passive],[e,E(passive.id,1,"passive","healing_received_reduction","enemies",reduction)]);
        var match=M(data,heroHealth:5000);var result=Use(match,heal.id);
        Assert.Equal(5000+expected,result.Snapshot.GetUnit("hero").CurrentHealth);
        Assert.Equal(expected,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Healing && e.TargetId=="hero").Amount);
    }

    [Theory]
    [InlineData(5000,3500,975)][InlineData(9900,5000,100)]
    public void ContinuousHealingUsesTheSameReductionBeforeMissingHealthCap(int initialHealth,int reduction,int expected)
    {
        var setup=S("hero.s1",1,"self");var passive=S("enemy.s2",2,"passive");
        var data=D([setup,passive],[E(setup.id,1,"impact","apply_status","self",1500,"ContinuousHealing",2),
            E(setup.id,2,"after_attack","grant_extra_turn","self"),E(passive.id,1,"passive","healing_received_reduction","enemies",reduction)]);
        var result=Use(M(data,heroHealth:initialHealth),setup.id);
        Assert.Equal(initialHealth+expected,result.Snapshot.GetUnit("hero").CurrentHealth);
        Assert.Equal(expected,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Healing && e.TargetId=="hero").Amount);
    }

    /// <summary>验证受击被动先提高攻击力再生成护盾，且不单独产生主动行动。</summary>
    /// <param name="rank">int，被动技能强化等级。</param>
    /// <param name="expected">int，计入攻击力提升和强化加成后的预期护盾值。</param>
    /// <returns>void，无返回值，由断言验证状态顺序、护盾值、冷却和行动事件。</returns>
    [Theory]
    [InlineData(0,900)][InlineData(1,1035)][InlineData(2,1170)]
    public void ReadyAttackedEffectsApplyAttackUpThenAttackScaledBarrierWithoutAnActiveAction(int rank,int expected)
    {
        var attack=S("enemy.s1",1,"one_enemy",true);var passive=S("hero.s2",2,"passive");passive.cooldownTurns=1;passive.casterAttackBarrierBp=6000;
        var data=D([attack,passive],[E(attack.id,1,"impact","damage"),
            E(passive.id,1,"on_attacked_ready","apply_status","self",5000,"AttackUp",1),
            E(passive.id,2,"on_attacked_ready","apply_status","self",0,"Barrier",1)]);
        data.enhancements=Enumerable.Range(1,2).Select(i=>new BattleCatalogData.EnhancementRow{skillId=passive.id,step=i,kind="barrier_bp",value=900}).ToArray();
        var result=Use(M(data,incoming:true,rank:rank),attack.id,"hero");
        var actor=result.Snapshot.GetUnit("hero");var shield=actor.GetStatus(BattleStatusKind.Barrier);
        Assert.NotNull(shield);Assert.Equal(expected,shield!.Strength);Assert.Equal(1,actor.GetCooldown(passive.id));
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.Action && e.SkillId == passive.id);
        var applied=result.Events.Where(e=>e.Kind==BattleFlowEventKind.StatusApplied && e.TargetId=="hero").ToArray();
        Assert.Equal(new[]{BattleStatusKind.AttackUp,BattleStatusKind.Barrier},applied.Select(e=>e.StatusKind!.Value));
    }

    internal static BattleCatalogData.SkillRow S(string id,int slot,string target,bool damage=false)=>new(){id=id,heroId=id.Split('.')[0],slot=slot,target=target,soulBurnKind="none",attackRateBp=damage?10000:null,powerBp=damage?10000:null,presentationId=id+".graph"};
    internal static BattleCatalogData.EffectRow E(string id,int order,string phase,string op,string recipient="targets",int value=0,string status="none",int turns=0)=>new(){id=id+"."+order,skillId=id,order=order,phase=phase,operation=op,recipient=recipient,value=value,status=status,turns=turns,chanceBp=10000,condition="none",chanceBonusStatus="none"};
    internal static BattleCatalogData D(BattleCatalogData.SkillRow[] skills,BattleCatalogData.EffectRow[] effects)=>new(){schemaVersion=2,skills=skills,effects=effects,enhancements=[]};
    internal static BattleMatch M(BattleCatalogData data,bool incoming=false,int otherEnemies=0,int heroHealth=10000,int rank=0,ulong seed=17)
    {
        BattleUnit Unit(string id,BattleSide side,int slot,int speed)
        {
            var ids=data.skills.Where(s=>s.heroId==id).Select(s=>s.id).ToArray();
            if(ids.Length==0)ids=[data.skills[0].id];
            var unit=BattleUnit.CreateMonster(id,new MonsterDefinition(id,id,BattleElement.Dark,new BattleUnitForm("normal",id,ids)),
                new BattleSlot(side,slot),60,MonsterRank.Normal,new BattleStats(1000,10000,300,speed,0,15000));
            if(id=="hero")unit.ApplyDamage(10000-heroHealth);return unit;
        }
        var units=new List<BattleUnit>{Unit("hero",BattleSide.Ally,1,incoming?500:501),Unit("enemy",BattleSide.Enemy,1,incoming?501:1)};
        for(int i=0;i<otherEnemies;i++)units.Add(Unit("other"+i,BattleSide.Enemy,i+2,1));
        return new BattleMatch("b05-primitives",BattlePreviewFactory.RulesVersion,seed,new BattleFormation(units),
            new BattleSkillResolver(data,enhancementRank:(_,skill)=>Math.Min(rank,data.enhancements.Count(e=>e.skillId==skill)),randomDualChanceBp:0),new BattleFlowRules(openingReadinessMaxBp:0));
    }
    internal static BattleCommandResult Use(BattleMatch match,string skill,string? target=null)
    {
        var s=match.Snapshot;ulong q=s.LastCommandSequence+1;
        var r=match.Submit(new BattleSkillCommand(s.BattleId,s.RulesVersion,q,"b05-"+q,s.CurrentActorId,skill,target!));Assert.Equal(BattleCommandStatus.Accepted,r.Status);return r;
    }
}
