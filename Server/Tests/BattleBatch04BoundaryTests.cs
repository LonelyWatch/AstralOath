using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04CatalogTests;

public sealed class BattleBatch04BoundaryTests
{
    [Theory]
    [InlineData(0,false,3500)][InlineData(0,true,6000)]
    [InlineData(99,false,5000)][InlineData(99,true,7500)]
    public void RikorisNativeBasicChoosesOnlyItsApplicableSpeedChanceAtFixedSourceBoundaries(int rank,bool speed,int chance)
    {
        // Independently derived SplitMix tickets on command2: 590,4189,5679,7001,7729.
        ulong[] seeds=[1,8,0,3,7];int[] tickets=[590,4189,5679,7001,7729];
        for(int i=0;i<seeds.Length;i++)
        {
            var match=Encounter("c3034",rank:rank,seed:seeds[i],prepare:true,configure:data=>
            {
                data.skills.Single(s=>s.id=="c3034.s1").alwaysCritical=true;
                if(speed)Append(data,"c3034.fixture.prepare","impact","apply_status","self",3000,"SpeedUp",3);
            });
            Assert.Equal(speed,match.Snapshot.GetUnit("ally-1").GetStatus(BattleStatusKind.SpeedUp)!=null);
            var result=Use(match,"c3034.s1","enemy-1");Assert.Equal(BattleHitKind.Critical,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage).HitKind);
            var applications=result.Events.Where(e=>e.Kind==BattleFlowEventKind.StatusApplied && e.TargetId=="enemy-1" && e.StatusKind==BattleStatusKind.DefenseDown).ToArray();
            // Every selected seed's subsequent resistance roll is below8500; failure here is the chance branch.
            Assert.Equal(tickets[i]<chance?1:0,applications.Length);
            Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.EffectRejected && e.StatusKind==BattleStatusKind.DefenseDown);
            if(applications.Length==1){Assert.Equal(2,applications[0].Status!.RemainingTurns);Assert.Equal(7000,applications[0].Status!.Strength);}
        }
    }

    [Theory]
    [InlineData(0,false,5000)][InlineData(99,false,7500)]
    [InlineData(0,true,3500)][InlineData(99,true,6000)]
    public void TaranorNativeDefenseBreakUsesTheIndependentPrimaryOrActualDualChance(int rank,bool dual,int chance)
    {
        // Dual tickets follow real selection gate+ticket, not the primary skill's first roll.
        ulong[] seeds=dual?[85,168,268,25,2]:[2,14,0,5,1];
        int[] tickets=dual?[1231,4222,5724,6468,9236]:[226,3833,5700,6904,8969];
        for(int i=0;i<seeds.Length;i++)
        {
            var match=dual?BattleBatch04FidelityTests.NativeParty("c1001","c3032",0,3,seeds[i],pureLead:true,basicRank:rank,forceHelperCritical:true):
                Encounter("c3032",rank:rank,passiveRank:0,seed:seeds[i],configure:data=>data.skills.Single(s=>s.id=="c3032.s1").alwaysCritical=true);
            var result=Use(match,dual?"c1001.s1":"c3032.s1","enemy-1");string source=dual?"ally-2":"ally-1";
            var sourceAction=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Action && e.SourceId==source && e.SkillId=="c3032.s1");
            Assert.Equal(dual?BattleActionOrigin.DualAttack:BattleActionOrigin.Primary,sourceAction.Origin);
            Assert.Equal(BattleHitKind.Critical,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId==source).HitKind);
            var applications=result.Events.Where(e=>e.Kind==BattleFlowEventKind.StatusApplied && e.SourceId==source && e.TargetId=="enemy-1" && e.StatusKind==BattleStatusKind.DefenseDown).ToArray();
            Assert.Equal(tickets[i]<chance?1:0,applications.Length);
            Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.EffectRejected && e.SourceId==source && e.StatusKind==BattleStatusKind.DefenseDown);
            if(applications.Length==1){Assert.Equal(1,applications[0].Status!.RemainingTurns);Assert.Equal(7000,applications[0].Status!.Strength);}
        }
    }

    [Theory]
    [InlineData(BattleMode.Pve,false)][InlineData(BattleMode.Pve,true)]
    [InlineData(BattleMode.Pvp,false)][InlineData(BattleMode.Pvp,true)]
    public void UnhealableBlocksOnlyAxeAreaHealingAndCannotDisableHisPvpInjury(BattleMode mode,bool prevented)
    {
        var match=Encounter("c3025",mode:mode,prepare:true,spendBp:6000,enemyHealthCoefficientMilli:1000000,configure:data=>
        {
            if(prevented)
            {
                Append(data,"c3025.fixture.prepare","impact","ignore_resistance","self",10000);
                Append(data,"c3025.fixture.prepare","impact","apply_status","self",0,"Unhealable",3);
            }
        });
        var actor=match.Snapshot.GetUnit("ally-1");var target=match.Snapshot.GetUnit("enemy-1");Assert.Equal(prevented,actor.GetStatus(BattleStatusKind.Unhealable)!=null);
        var result=Use(match,"c3025.s2");var hit=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="enemy-1");
        var healing=result.Events.Where(e=>e.Kind==BattleFlowEventKind.Healing && e.TargetId=="ally-1").ToArray();
        Assert.Equal(prevented?0:1,healing.Length);
        if(prevented)
        {
            Assert.Equal(actor.CurrentHealth,result.Snapshot.GetUnit("ally-1").CurrentHealth);
            Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.EffectRejected && e.TargetId=="ally-1" && e.EffectRejection==BattleEffectRejection.HealingPrevented);
        }
        else Assert.Equal((int)Math.Round(actor.MaximumHealth*.25m,MidpointRounding.AwayFromZero),healing[0].Amount);
        var injuries=result.Events.Where(e=>e.Kind==BattleFlowEventKind.InjuryApplied && e.TargetId=="enemy-1").ToArray();
        Assert.Equal(mode==BattleMode.Pvp?1:0,injuries.Length);
        if(mode==BattleMode.Pvp)Assert.Equal(Math.Min(hit.Amount,(int)((long)target.MaximumHealth*1500/10000)),injuries[0].Amount);
    }

    private static void Append(BattleCatalogData data,string skill,string phase,string operation,string recipient,int value,string status="none",int turns=0)
    {
        int order=1+data.effects.Count(e=>e.skillId==skill);data.effects=data.effects.Append(new BattleCatalogData.EffectRow{id=skill+".fixture."+order,skillId=skill,order=order,phase=phase,operation=operation,recipient=recipient,value=value,status=status,turns=turns,chanceBp=10000,condition="none"}).ToArray();
    }
}
