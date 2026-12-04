using System.Reflection;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch04PrimitivesTests
{
    [Theory]
    [InlineData(0,10000,1500)][InlineData(0,4000,1500)]
    [InlineData(5,10000,1750)][InlineData(5,4000,1750)]
    public void ConstantAttackPassiveHasNoHalfHealthGateAndUsesItsOwnRank(int rank,int health,int attack)
    {
        var hit=S("hero.s1",1,"one_enemy",true);var passive=S("hero.s2",2,"passive");
        var data=D([hit,passive], [E(hit.id,1,"impact","damage"),E(passive.id,1,"passive","passive_attack_fixed","self",5000)]);
        data.enhancements=Enumerable.Range(1,5).Select(i=>new BattleCatalogData.EnhancementRow{skillId=passive.id,step=i,kind="passive_stat_bp",value=500}).ToArray();
        var result=Use(Match(data,rank:rank,health:health),hit.id,"enemy");
        var damage=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage);
        Assert.Equal(EpicSevenCombatMath.Damage(attack,300,10000,10000,10000,0,0,0,damage.HitKind,15000),damage.Amount);
    }

    [Fact]
    public void FixedCriticalResistanceDoesNotReadTheAttackEnhancementChannel()
    {
        var wait=S("hero.s1",1,"self");var passive=S("hero.s2",2,"passive");var attack=S("enemy.s1",1,"one_enemy",true);
        BattleCatalogData Data(bool reference)
        {
            var effect=E(passive.id,1,reference?"battle_start":"passive",reference?"apply_status":"passive_critical_resistance_fixed","self",7000,reference?"CriticalResistanceUp":"none",reference?5:0);
            var data=D([wait,passive,attack],[E(wait.id,1,"impact","readiness","self"),effect,E(passive.id,2,"passive","passive_attack_fixed","self",5000),E(attack.id,1,"impact","damage")]);
            data.enhancements=Enumerable.Range(1,5).Select(i=>new BattleCatalogData.EnhancementRow{skillId=passive.id,step=i,kind="passive_stat_bp",value=500}).ToArray();return data;
        }
        bool sawNonCritical=false;
        for(ulong seed=1;seed<=32;seed++)
        {
            var expected=Use(Match(Data(true),incoming:true,seed:seed,rank:5,enemyCritical:10000),attack.id,"hero");
            var actual=Use(Match(Data(false),incoming:true,seed:seed,rank:5,enemyCritical:10000),attack.id,"hero");
            var a=Assert.Single(expected.Events,e=>e.Kind==BattleFlowEventKind.Damage).HitKind;
            var b=Assert.Single(actual.Events,e=>e.Kind==BattleFlowEventKind.Damage).HitKind;
            sawNonCritical|=a!=BattleHitKind.Critical;Assert.Equal(a,b);
        }
        Assert.True(sawNonCritical,"Control must actually exercise the fixed70% critical resistance.");
    }

    [Theory]
    [InlineData(true,false)][InlineData(false,false)][InlineData(true,true)]
    public void ExistingNormalOnlyModifierSuppressesBothCriticalAndCrushingButKeepsMiss(bool guaranteedCritical,bool evasion)
    {
        var attack=S("hero.s1",1,"one_enemy",true);attack.alwaysCritical=guaranteedCritical;
        var passive=S("enemy.s2",2,"passive");
        var data=D([attack,passive],[E(attack.id,1,"impact","damage"),E(attack.id,2,"impact","normal_hit_only","self",1),E(passive.id,1,"passive","passive_evasion","self",evasion?10000:0)]);
        for(ulong seed=1;seed<=8;seed++)
        {
            var result=Use(Match(data,seed:seed),attack.id,"enemy");
            Assert.Equal(evasion?BattleHitKind.Miss:BattleHitKind.Normal,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage).HitKind);
        }
    }

    [Theory]
    [InlineData(false,0,1000)][InlineData(false,4,1500)][InlineData(true,0,0)][InlineData(true,4,0)]
    public void CasterHitPassivePushesOnlyOtherAlliesAndReadsItsReadinessRank(bool missed,int rank,int expected)
    {
        var attack=S("hero.s1",1,"one_enemy",true);var passive=S("hero.s2",2,"passive");var enemyPassive=S("enemy.s2",2,"passive");var wait=S("ally.s1",1,"self");
        var proc=E(passive.id,1,"after_caster_attack","readiness","other_allies",1000);proc.condition="attack_hit";
        var data=D([attack,passive,enemyPassive,wait],[E(attack.id,1,"impact","damage"),proc,E(enemyPassive.id,1,"passive","passive_evasion","self",missed?10000:0),E(wait.id,1,"impact","readiness","self")]);
        data.enhancements=new[]{100,100,100,200}.Select((v,i)=>new BattleCatalogData.EnhancementRow{skillId=passive.id,step=i+1,kind="readiness_bp",value=v}).ToArray();
        var match=Match(data,rank:rank,withAlly:true);int before=match.Snapshot.GetUnit("ally").ReadinessBp;
        var result=Use(match,attack.id,"enemy");
        var changes=result.Events.Where(e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.SourceId=="hero").ToArray();
        if(expected==0)Assert.Empty(changes);
        else{var push=Assert.Single(changes);Assert.Equal("ally",push.TargetId);Assert.Equal(before+expected,push.Amount);}
    }

    [Fact]
    public void NativeDualBonusSelectsTheHelperAndItsDualOnlyPassiveRunsThroughARealDualAction()
    {
        var lead=S("hero.s1",1,"one_enemy",true);var basic=S("ally.s1",1,"one_enemy",true);var passive=S("ally.s2",2,"passive");
        var push=E(passive.id,2,"after_caster_attack","readiness","allies",2500);push.condition="dual_attack";
        var data=D([lead,basic,passive],[E(lead.id,1,"impact","damage"),E(basic.id,1,"impact","damage"),E(passive.id,1,"passive","passive_dual_chance","self",10000),push]);
        var result=Use(Match(data,withAlly:true),lead.id,"enemy");
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Action && e.SourceId=="ally" && e.Origin==BattleActionOrigin.DualAttack);
        Assert.Equal(new[]{"ally","hero"},result.Events.Where(e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.SourceId=="ally").Select(e=>e.TargetId).OrderBy(x=>x));
        Assert.Equal(2,result.Events.Count(e=>e.Kind==BattleFlowEventKind.Damage));
    }

    [Theory]
    [InlineData("Pve",false)][InlineData("Pvp",true)]
    public void InjuryLocationUsesExplicitSnapshotModeWithPveAsTheDefault(string mode,bool expected)
    {
        var modeProperty=typeof(BattleFlowRules).GetProperty("Mode");
        Assert.NotNull(modeProperty);Assert.Equal("Pve",modeProperty!.GetValue(new BattleFlowRules())!.ToString());
        var ctor=typeof(BattleFlowRules).GetConstructors().Single(c=>c.GetParameters().Any(p=>p.Name=="mode"));
        var values=ctor.GetParameters().Select(p=>p.Name=="mode"?Enum.Parse(p.ParameterType,mode):p.DefaultValue).ToArray();
        var rules=(BattleFlowRules)ctor.Invoke(values);
        var attack=S("hero.s1",1,"one_enemy",true);var wait=S("enemy.s1",1,"self");
        var injury=E(attack.id,2,"after_attack","injury",value:1000);injury.condition="battle_pvp";
        var data=D([attack,wait],[E(attack.id,1,"impact","damage"),injury,E(wait.id,1,"impact","readiness","self")]);
        var match=Match(data,rules:rules,enemyHero:true);var result=Use(match,attack.id,"enemy");
        Assert.Equal(mode,typeof(BattleSnapshot).GetProperty("Mode")!.GetValue(result.Snapshot)!.ToString());
        Assert.Equal(expected,result.Events.Any(e=>e.Kind==BattleFlowEventKind.InjuryApplied));
        Assert.Equal(expected,result.Snapshot.GetUnit("enemy").InjuryAmount>0);
    }

    internal static BattleCatalogData.SkillRow S(string id,int slot,string target,bool damage=false)=>new(){id=id,heroId=id.Split('.')[0],slot=slot,target=target,soulBurnKind="none",attackRateBp=damage?10000:null,powerBp=damage?10000:null,presentationId=id+".graph"};
    internal static BattleCatalogData.EffectRow E(string id,int order,string phase,string operation,string recipient="targets",int value=0,string status="none",int turns=0)=>new(){id=id+"."+order,skillId=id,order=order,phase=phase,operation=operation,recipient=recipient,value=value,status=status,turns=turns,chanceBp=10000,condition="none",chanceBonusStatus="none"};
    internal static BattleCatalogData D(BattleCatalogData.SkillRow[] skills,BattleCatalogData.EffectRow[] effects)=>new(){schemaVersion=2,skills=skills,effects=effects,enhancements=[]};
    internal static BattleMatch Match(BattleCatalogData data,bool incoming=false,ulong seed=17,int rank=0,int health=10000,int enemyCritical=0,bool withAlly=false,BattleFlowRules? rules=null,bool enemyHero=false)
    {
        BattleUnit Unit(string id,BattleSide side,int position,int speed,int hp)
        {
            var ids=data.skills.Where(s=>s.heroId==id).OrderBy(s=>s.slot).Select(s=>s.id).ToArray();if(ids.Length==0)ids=[data.skills[0].id];
            var form=new BattleUnitForm("normal",id,ids);
            if(id=="enemy" && enemyHero)return BattleUnit.CreateHero(id,new HeroDefinition(id,id,BattleElement.Dark,"warrior","leo",form,new HeroGrowthPreset("fixture.enemy",3,100000,100000,100000,10000),Array.Empty<HeroAwakeningStep>()),new BattleSlot(side,position),60,6,0);
            var unit=BattleUnit.CreateMonster(id,new MonsterDefinition(id,id,BattleElement.Dark,form),new BattleSlot(side,position),60,MonsterRank.Normal,new BattleStats(1000,hp,300,speed,id=="enemy"?enemyCritical:0,15000));
            if(id=="hero")unit.ApplyDamage(10000-health);return unit;
        }
        var units=new List<BattleUnit>{Unit("hero",BattleSide.Ally,1,incoming?500:501,10000),Unit("enemy",BattleSide.Enemy,1,incoming?501:1,5000000)};
        if(withAlly)units.Add(Unit("ally",BattleSide.Ally,2,1,10000));
        return new BattleMatch("batch04-primitives",BattlePreviewFactory.RulesVersion,seed,new BattleFormation(units),new BattleSkillResolver(data,enhancementRank:(_,skill)=>Math.Min(rank,data.enhancements.Count(e=>e.skillId==skill)),randomDualChanceBp:0),rules??new BattleFlowRules(openingReadinessMaxBp:0));
    }
    internal static BattleCommandResult Use(BattleMatch match,string skill,string? target=null)
    {
        var s=match.Snapshot;ulong sequence=s.LastCommandSequence+1;var r=match.Submit(new BattleSkillCommand(s.BattleId,s.RulesVersion,sequence,"b04-"+sequence,s.CurrentActorId,skill,target!));Assert.Equal(BattleCommandStatus.Accepted,r.Status);return r;
    }
}