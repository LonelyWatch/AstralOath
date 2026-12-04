using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch02CounterTests
{
    [Theory] [InlineData(0)] [InlineData(3)]
    public void KenSelfCriticalCounterUsesItsOwnPowerPenetrationEnhancementAndMissingHealth(int rank)
    {
        var match=Encounter(rank:rank);var before=match.Snapshot.GetUnit("hero");
        Assert.Equal(3000,before.GetStatus(BattleStatusKind.Vigor).Strength);
        var result=Use(match,"hero");
        var received=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="hero");
        Assert.Equal(BattleHitKind.Critical,received.HitKind);
        var counter=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Action && e.Origin==BattleActionOrigin.Counter);
        Assert.Equal("c2047.s2",counter.SkillId);Assert.Equal("c_ken_m_skill_02",counter.PresentationId);
        var damage=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId=="hero");
        decimal bonus=(1-(decimal)received.RemainingHealth!.Value/before.MaximumHealth)*.4m;
        int expected=EpicSevenCombatMath.Damage(before.Stats.Attack*1.3m,150,before.MaximumHealth,9500,10000,0,rank==3?3000:0,0,BattleHitKind.Critical,before.Stats.CritDamageBp,damageMultiplier:1+bonus);
        Assert.Equal(expected,damage.Amount);Assert.Equal(BattleHitKind.Critical,damage.HitKind);
        Assert.True(received.Sequence<counter.Sequence && counter.Sequence<damage.Sequence);
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.SoulChanged && e.SourceId=="hero");
    }

    [Fact]
    public void KenOtherAllyCriticalUsesTheBasicSkillInsteadOfTheEnhancedCounter()
    {
        var result=Use(Encounter(),"ally");
        var counter=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Action && e.Origin==BattleActionOrigin.Counter);
        Assert.Equal("c2047.s1",counter.SkillId);Assert.Equal("c_ken_m_skill_01_01",counter.PresentationId);
        Assert.Equal(BattleHitKind.Critical,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId=="hero").HitKind);
    }

    [Fact]
    public void KenDoesNotCounterANonCriticalAttackOnEitherHimselfOrAnotherAlly()
    {
        foreach(string target in new[]{"hero","ally"})
            Assert.DoesNotContain(Use(Encounter(critical:false),target).Events,e=>e.Kind==BattleFlowEventKind.Action && e.Origin==BattleActionOrigin.Counter);
    }

    [Fact]
    public void SimultaneousSelfAndAllyCriticalUsesExactlyOneEnhancedCounter()
    {
        var result=Use(Encounter(aoe:true),null!);
        var incoming=result.Events.Where(e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId=="enemy").ToArray();
        Assert.Equal(2,incoming.Length);Assert.All(incoming,e=>Assert.Equal(BattleHitKind.Critical,e.HitKind));
        var counter=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Action && e.Origin==BattleActionOrigin.Counter);
        Assert.Equal("c2047.s2",counter.SkillId);
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId=="hero");
        Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.Action && e.SkillId=="c2047.s1");
        Assert.All(incoming,e=>Assert.True(e.Sequence<counter.Sequence));
    }

    private static BattleMatch Encounter(int rank=0,bool critical=true,bool aoe=false)
    {
        using var input=typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        var data=JsonSerializer.Deserialize<BattleCatalogData>(input,new JsonSerializerOptions {IncludeFields=true})!;
        data.skills=data.skills.Append(new BattleCatalogData.SkillRow{id="probe",heroId="probe",slot=1,target=aoe?"all_enemies":"one_enemy",attackRateBp=10000,powerBp=10000,alwaysCritical=critical,soulBurnKind="none"}).ToArray();
        data.effects=data.effects.Append(new BattleCatalogData.EffectRow{id="probe.1",skillId="probe",order=1,phase="impact",operation="damage",recipient="targets",status="none",chanceBp=10000,condition="none"}).ToArray();
        var form=new BattleUnitForm("normal","c2047",new[]{"c2047.s1","c2047.s2","c2047.s3"});
        var hero=BattleUnit.CreateHero("hero",new HeroDefinition("c2047","c2047",BattleElement.Dark,"warrior","leo",form,new HeroGrowthPreset("fixture",5,60000,900000,60000,100000),Enumerable.Range(1,6).Select(n=>new HeroAwakeningStep(n,0,0))),new BattleSlot(BattleSide.Ally,1),60,6,3);
        BattleUnit Other(string id,BattleSide side,int slot,int speed)=>BattleUnit.CreateMonster(id,new MonsterDefinition(id,id,BattleElement.Dark,new BattleUnitForm("normal",id,new[]{"probe"})),new BattleSlot(side,slot),60,MonsterRank.Normal,new BattleStats(1000,500000,300,speed,0,15000));
        return new BattleMatch("ken",BattlePreviewFactory.RulesVersion,17,new BattleFormation(new[]{hero,Other("ally",BattleSide.Ally,2,1),Other("enemy",BattleSide.Enemy,1,500)}),new BattleSkillResolver(data,enhancementRank:(_,id)=>id=="c2047.s2"?rank:0,randomDualChanceBp:0),new BattleFlowRules(openingReadinessMaxBp:0));
    }
    private static BattleCommandResult Use(BattleMatch match,string target)
    {
        var s=match.Snapshot;var result=match.Submit(new BattleSkillCommand(s.BattleId,s.RulesVersion,1,"probe",s.CurrentActorId,"probe",target));Assert.Equal(BattleCommandStatus.Accepted,result.Status);return result;
    }
}
