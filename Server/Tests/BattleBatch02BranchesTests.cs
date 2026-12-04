using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch02Tests;

public sealed class BattleBatch02BranchesTests
{
    [Theory] [InlineData(false,3)] [InlineData(true,1)]
    public void ShootingStarAchatesUsesTheTargetsPreReviveAliveState(bool dead,int turns)
    {
        var match=Encounter("c2017",allySetup:dead?u=>u.ApplyDamage(u.CurrentHealth):null);
        var result=Use(match,"c2017.s2","ally",burn:true);
        var ally=result.Snapshot.GetUnit("ally");
        Assert.True(ally.IsAlive);Assert.Equal(ally.MaximumHealth,ally.CurrentHealth);
        Assert.Equal(turns,ally.GetStatus(BattleStatusKind.AttackUp).RemainingTurns);
        Assert.Equal(turns,ally.GetStatus(BattleStatusKind.Immortality).RemainingTurns);
        Assert.Equal(dead,result.Events.Any(e=>e.Kind==BattleFlowEventKind.UnitRevived && e.TargetId=="ally"));
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.ExtraTurnGranted && e.SourceId=="hero");
    }

    [Theory]
    [InlineData(0,540)] [InlineData(1,567)] [InlineData(2,594)] [InlineData(3,621)] [InlineData(4,648)] [InlineData(5,702)]
    public void ChallengerDominielsRealPassiveEnhancementsOnlyScaleEachCriticalCharge(int rank,int rate)
    {
        var match=Encounter("c2037",rank:rank,allySpeed:1000,tune:d=>
        {var skill=d.skills.Single(s=>s.id=="c1001.s1");skill.alwaysCritical=true;skill.target="all_enemies";});
        Assert.Equal("ally",match.Snapshot.CurrentActorId);
        var result=Use(match,"c1001.s1");
        var charge=result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.CriticalCharge);
        Assert.Equal(rate*2,charge.Strength);Assert.Equal(99,charge.RemainingTurns);
        Assert.Equal(3000,Catalog().effects.Single(e=>e.skillId=="c2037.s2" && e.operation=="passive_critical_chance_fixed").value);
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.SourceId=="hero");
    }

    [Theory] [InlineData(2,false)] [InlineData(3,true)]
    public void ChallengerDominielsReadinessOnAlliedCriticalIsTheAwakenedAddition(int awakening,bool push)
    {
        var match=Encounter("c2037",awakening,allySpeed:1000,tune:d=>d.skills.Single(s=>s.id=="c1001.s1").alwaysCritical=true);
        int before=match.Snapshot.GetUnit("hero").ReadinessBp;
        var result=Use(match,"c1001.s1","enemy1");
        Assert.Equal(push,result.Events.Any(e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.SourceId=="hero"));
        if(push)Assert.Equal(before+1000,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.SourceId=="hero").Amount);
    }

    [Theory] [InlineData(0,1500)] [InlineData(5,2500)]
    public void ChallengerDominielsThirdSkillBoostsCriticalDamageReadinessAndGrantsAnExtraTurn(int rank,int boost)
    {
        var match=Encounter("c2037",rank:rank);int allyReadiness=match.Snapshot.GetUnit("ally").ReadinessBp;
        var result=Use(match,"c2037.s3");
        Assert.Equal(boost,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.TargetId=="hero").Amount);
        Assert.Equal(allyReadiness+boost,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.TargetId=="ally").Amount);
        Assert.Equal(5000,result.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.CriticalDamageUp).Strength);
        Assert.Equal(3,result.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.CriticalDamageUp).RemainingTurns);
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.ExtraTurnGranted && e.SourceId=="hero");
    }

    [Fact]
    public void SpecterTenebriasBasicAddsARandomSecondEnemyOnlyWhileTheThirdSkillCools()
    {
        var match=Encounter("c2050");
        var first=Use(match,"c2050.s1","enemy1");
        Assert.Single(first.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId=="hero");
        Use(match,"c2050.s3","enemy1");
        Assert.True(match.Snapshot.GetUnit("hero").GetCooldown("c2050.s3")>0);
        var second=Use(match,"c2050.s1","enemy1",burn:true);
        var damage=second.Events.Where(e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId=="hero").ToArray();
        Assert.Equal(new[]{"enemy1","enemy2"},damage.Select(e=>e.TargetId));
        Assert.Contains(second.Events,e=>e.Kind==BattleFlowEventKind.ExtraTurnGranted && e.SourceId=="hero");
    }

    [Fact]
    public void IntrinsicPhantomSurvivesOwnTurnsAndDoesNotBecomeStealth()
    {
        var match=Encounter("c2050");
        for(int turn=0;turn<3;turn++)
        {
            var result=Use(match,"c2050.s1","enemy1");
            Assert.NotNull(result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Phantom));
            Assert.Null(result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Stealth));
        }
    }
}
