using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch03CatalogTests;

public sealed class BattleBatch03FidelityTests
{
    [Fact]
    public void AlexaCriticalFollowupUsesFiftyPercentBeforeAwakeningAndEveryCriticalAfterAwakening()
    {
        int normal=0;
        for(ulong seed=1;seed<=24;seed++)
        {
            var unawakened=Use(Encounter("c3012",awakening:0,seed:seed,forceCritical:true),"c3012.s1","enemy-1");
            var awakened=Use(Encounter("c3012",awakening:3,seed:seed,forceCritical:true),"c3012.s1","enemy-1");
            int first=unawakened.Events.Count(e=>e.Kind==BattleFlowEventKind.Action && e.SkillId=="c3012.s4");
            Assert.InRange(first,0,1);normal+=first;
            var extra=Assert.Single(awakened.Events,e=>e.Kind==BattleFlowEventKind.Action && e.SkillId=="c3012.s4");
            Assert.Equal(BattleActionOrigin.ExtraAttack,extra.Origin);
            Assert.Equal("c_doublesword_ice_skill_02",extra.PresentationId);
            Assert.Equal(2,awakened.Snapshot.GetSoul(BattleSide.Ally));
            Assert.Equal(3,awakened.Snapshot.GetUnit("ally-1").Form.SkillIds.Count);
        }
        Assert.InRange(normal,1,23);
    }

    [Theory]
    [InlineData(4000,false)][InlineData(6000,true)]
    public void SvenUsesTheNativeDarkSecondGraphOnlyBelowHalfOnHisOwnBasic(int spend,bool expected)
    {
        var match=Encounter("c3015",prepare:true,spendBp:spend);
        Assert.Equal(expected,2L*match.Snapshot.GetUnit("ally-1").CurrentHealth<match.Snapshot.GetUnit("ally-1").MaximumHealth);
        var result=Use(match,"c3015.s1","enemy-1");
        var extra=result.Events.Where(e=>e.Kind==BattleFlowEventKind.Action && e.SkillId=="c3015.s4").ToArray();
        Assert.Equal(expected?1:0,extra.Length);
        if(expected)Assert.Equal("c_doublesword_dark_skill_02",extra[0].PresentationId);
    }

    [Theory]
    [InlineData(0,true)][InlineData(2,true)][InlineData(3,false)][InlineData(6,false)]
    public void SvenCurrentHealthCostIsCompletelyRemovedBySkillAwakening(int awakening,bool spends)
    {
        var match=Encounter("c3015",awakening:awakening,prepare:true,spendBp:4000);
        int before=match.Snapshot.GetUnit("ally-1").CurrentHealth;
        var result=Use(match,"c3015.s3");
        var costs=result.Events.Where(e=>e.Kind==BattleFlowEventKind.HealthSpent).ToArray();
        Assert.Equal(spends?1:0,costs.Length);
        if(spends)Assert.Equal((int)Math.Round(before*.15m,MidpointRounding.AwayFromZero),costs[0].Amount);
    }

    [Theory]
    [InlineData(0,5000)][InlineData(1,4500)][InlineData(2,4000)][InlineData(3,3500)]
    public void ButcherNativePassiveCapsAnOrdinaryIncomingAttackAtEachRank(int rank,int cap)
    {
        var match=Encounter("c3001",rank:rank,enemyFirst:true,enemyAttackCoefficientMilli:10000000);
        var before=match.Snapshot.GetUnit("ally-1");
        var result=Use(match,"c1001.s1","ally-1");
        int maximum=(int)Math.Round(before.MaximumHealth*cap/10000m,MidpointRounding.AwayFromZero);
        Assert.Equal(maximum,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="ally-1").Amount);
        Assert.Equal(before.CurrentHealth-maximum,result.Snapshot.GetUnit("ally-1").CurrentHealth);
    }

    [Theory]
    [InlineData(false,0)][InlineData(true,0)][InlineData(false,4000)][InlineData(true,4000)]
    public void SvenUnawakenedUltimateSpendsHealthBeforeSamplingTheConfirmedLostHealthDamage(bool burn,int initialSpend)
    {
        var match=Encounter("c3015",awakening:0,prepare:true,spendBp:initialSpend);
        var actor=match.Snapshot.GetUnit("ally-1");var target=match.Snapshot.GetUnit("enemy-1");
        var result=Use(match,"c3015.s3",burn:burn);
        var spent=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.HealthSpent);
        var hit=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="enemy-1");
        Assert.True(spent.Sequence<hit.Sequence);
        decimal multiplier=1+(1-(actor.CurrentHealth-spent.Amount)/(decimal)actor.MaximumHealth)*.5m;
        Assert.Equal(EpicSevenCombatMath.Damage(actor.Stats.Attack,target.Stats.Defense,actor.MaximumHealth,burn?10000:8000,8000,0,0,
            EpicSevenCombatMath.ElementRelation(actor.Element,target.Element),hit.HitKind,actor.Stats.CritDamageBp,damageMultiplier:multiplier),hit.Amount);
    }

    [Fact]
    public void JudithNativeStealthSkillsetEnablesStunWhileItsUnstealthedBranchCannotStun()
    {
        int stuns=0;
        for(ulong seed=1;seed<=16;seed++)
        {
            var visible=Use(Encounter("c3011",rank:99,seed:seed,forceCritical:true),"c3011.s1","enemy-1");
            Assert.DoesNotContain(visible.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied && e.StatusKind==BattleStatusKind.Stun);
            var match=Encounter("c3011",rank:99,seed:seed,forceCritical:true);
            Use(match,"c3011.s3");
            Assert.NotNull(match.Snapshot.GetUnit("ally-1").GetStatus(BattleStatusKind.Stealth));
            Assert.Equal("ally-1",match.Snapshot.CurrentActorId);
            var hidden=Use(match,"c3011.s1","enemy-1");
            stuns+=hidden.Events.Count(e=>e.Kind==BattleFlowEventKind.StatusApplied && e.StatusKind==BattleStatusKind.Stun);
        }
        Assert.True(stuns>0,"The native Stealth branch never applied Stun across fixed seeds.");
    }

    [Theory]
    [InlineData(0,8)][InlineData(4,4)]
    public void SvenNativeLethalProtectionUsesRankCooldownAndGrantsBothNativeBuffs(int rank,int cooldown)
    {
        var match=Encounter("c3015",rank:rank,enemyFirst:true,enemyAttackCoefficientMilli:10000000);
        int maximum=match.Snapshot.GetUnit("ally-1").MaximumHealth;
        var result=Use(match,"c1001.s1","ally-1");
        var survivor=result.Snapshot.GetUnit("ally-1");
        Assert.Equal((int)Math.Round(maximum*.01m,MidpointRounding.AwayFromZero),survivor.CurrentHealth);
        Assert.Equal(cooldown,survivor.GetCooldown("c3015.s2"));
        Assert.Equal(1,survivor.GetStatus(BattleStatusKind.Immortality)!.RemainingTurns);
        Assert.Equal(2,survivor.GetStatus(BattleStatusKind.AttackUp)!.RemainingTurns);
        Assert.Equal(5000,survivor.GetStatus(BattleStatusKind.AttackUp)!.Strength);
        Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.UnitDefeated && e.TargetId=="ally-1");
    }

    [Theory]
    [InlineData(0)][InlineData(3)]
    public void MirsaNativeEvasionDrivesOnlyTheThirdCooldownAndNativeSpeedBuff(int rank)
    {
        int misses=0,hits=0;
        for(ulong seed=1;seed<=24;seed++)
        {
            var match=Encounter("c3014",rank:rank,seed:seed,enemyFirst:true,coolingThird:true,enemyHealthCoefficientMilli:100000);
            int before=match.Snapshot.GetUnit("ally-1").GetCooldown("c3014.s3");
            var result=Use(match,"c1001.s1","ally-1");
            bool missed=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage).HitKind==BattleHitKind.Miss;
            if(missed)misses++;else hits++;
            var actor=result.Snapshot.GetUnit("ally-1");
            Assert.True(actor.IsAlive,"Incoming evasion probe must leave Mirsa alive to observe her passive.");
            Assert.True(before-(missed?1:0)==actor.GetCooldown("c3014.s3"),$"seed={seed};rank={rank};before={before};after={actor.GetCooldown("c3014.s3")};missed={missed};events="+string.Join(" | ",result.Events.Select(e=>$"{e.Kind}:{e.SkillId}:{e.TargetId}:{e.Amount}:{e.StatusKind}:{e.HitKind}")));
            Assert.Equal(0,actor.GetCooldown("c3014.s1"));Assert.Equal(0,actor.GetCooldown("c3014.s2"));
            Assert.Equal(missed,actor.GetStatus(BattleStatusKind.SpeedUp)!=null);
            if(missed)Assert.Equal(2,actor.GetStatus(BattleStatusKind.SpeedUp)!.RemainingTurns);
        }
        Assert.True(misses>0 && hits>0);
    }

    public static IEnumerable<object[]> Burns()
    {
        yield return new object[]{"c3001",3,10,2};yield return new object[]{"c3002",3,10,2};yield return new object[]{"c3003",3,20,4};
        yield return new object[]{"c3004",1,10,0};yield return new object[]{"c3005",3,10,0};yield return new object[]{"c3011",3,20,2};
        yield return new object[]{"c3012",2,20,2};yield return new object[]{"c3013",2,10,2};yield return new object[]{"c3014",3,10,3};yield return new object[]{"c3015",3,10,2};
    }

    [Theory]
    [MemberData(nameof(Burns))]
    public void EachNativeSoulBurnUsesItsCorrectCostAndFullyEnhancedCooldown(string hero,int slot,int cost,int cooldown)
    {
        var match=Encounter(hero,rank:99,prepare:true);
        int before=match.Snapshot.GetSoul(BattleSide.Ally);
        var result=Use(match,hero+".s"+slot,hero is "c3011" or "c3015"?null:"enemy-1",true);
        var spend=result.Events.First(e=>e.Kind==BattleFlowEventKind.SoulChanged);
        Assert.Equal(before-cost,spend.Amount);
        Assert.Equal(cooldown,result.Snapshot.GetUnit("ally-1").GetCooldown(hero+".s"+slot));
        if(hero=="c3003")
        {
            Assert.NotNull(result.Snapshot.GetUnit("enemy-1").GetStatus(BattleStatusKind.Provoke));
            Assert.NotNull(result.Snapshot.GetUnit("enemy-1").GetStatus(BattleStatusKind.DefenseDown));
        }
        if(hero=="c3012")Assert.Equal(2,result.Snapshot.GetUnit("enemy-1").Statuses.Count(s=>s.Kind==BattleStatusKind.Poison));
        if(hero=="c3011")Assert.Equal("ally-1",result.Snapshot.CurrentActorId);
    }

    [Theory]
    [InlineData("c3004",0,false)][InlineData("c3004",3,true)]
    [InlineData("c3005",0,true)][InlineData("c3005",3,true)]
    public void NativeDefenseBarriersUseTheCorrectAwakeningGateAndScaling(string hero,int awakening,bool hasBarrier)
    {
        var match=Encounter(hero,awakening:awakening);
        var before=match.Snapshot.GetUnit("ally-1");
        var result=Use(match,hero+".s3","enemy-1");
        var barrier=result.Snapshot.GetUnit("ally-1").GetStatus(BattleStatusKind.Barrier);
        Assert.Equal(hasBarrier,barrier!=null);
        if(barrier!=null)Assert.Equal(hero=="c3004"?(int)Math.Round(before.MaximumHealth*.2m,MidpointRounding.AwayFromZero):
            (int)Math.Round(before.Stats.Defense*.6m,MidpointRounding.AwayFromZero),barrier.Strength);
        if(hero=="c3004")Assert.Equal(6000,result.Snapshot.GetUnit("ally-1").GetStatus(BattleStatusKind.DefenseUp)!.Strength);
    }

    [Theory]
    [InlineData("c3011","Stealth",1)][InlineData("c3013","SpeedUp",3)]
    public void SupportUltimateAppliesItsOwnAwakenedStatusWithoutProducingAHit(string hero,string status,int turns)
    {
        var result=Use(Encounter(hero),hero+".s3");
        Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.Damage);
        var applied=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied && e.StatusKind?.ToString()==status);
        Assert.Equal(turns,applied.Status!.RemainingTurns);
    }
}
