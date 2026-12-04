using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04CatalogTests;

// Draft only: no compilation claim until Formal110 is stable and the SDK window is returned.
public sealed class BattleBatch04FidelityTests
{
    public static IEnumerable<object[]> Burns()
    {
        yield return new object[]{"c3021",3,20,3};yield return new object[]{"c3022",3,10,2};
        yield return new object[]{"c3023",3,10,3};yield return new object[]{"c3024",3,10,2};
        yield return new object[]{"c3025",3,10,2};yield return new object[]{"c3031",2,20,3};
        yield return new object[]{"c3032",3,10,1};yield return new object[]{"c3033",3,20,3};
        yield return new object[]{"c3034",2,10,3};yield return new object[]{"c3035",3,20,2};
    }

    [Theory]
    [MemberData(nameof(Burns))]
    public void EveryNativeBurnSpendsItsOwnCostAndUsesItsEnhancedCooldownAndBehavior(string hero,int slot,int cost,int cooldown)
    {
        var match=Encounter(hero,rank:99,prepare:true);int soul=match.Snapshot.GetSoul(BattleSide.Ally);
        var result=Use(match,hero+".s"+slot,IsSingleEnemy(hero,slot)?"enemy-1":null,true);
        Assert.Equal(soul-cost,result.Events.First(e=>e.Kind==BattleFlowEventKind.SoulChanged).Amount);
        Assert.Equal(cooldown,result.Snapshot.GetUnit("ally-1").GetCooldown(hero+".s"+slot));
        if(hero is "c3021" or "c3033" or "c3035")Assert.Equal("ally-1",result.Snapshot.CurrentActorId);
        if(hero is "c3022" or "c3023" or "c3034")
        {
            var kind=hero=="c3034"?BattleStatusKind.SpeedUp:BattleStatusKind.AttackUp;
            Assert.Equal(3,result.Snapshot.GetUnit("ally-1").GetStatus(kind)!.RemainingTurns);
            if(hero=="c3022")Assert.Equal(3,result.Snapshot.GetUnit("ally-1").GetStatus(BattleStatusKind.CriticalChanceUp)!.RemainingTurns);
        }
        if(hero=="c3031")
        {
            Assert.Equal(2,result.Snapshot.GetUnit("enemy-1").GetStatus(BattleStatusKind.Provoke)!.RemainingTurns);
            Assert.Equal(2,result.Snapshot.GetUnit("enemy-1").GetStatus(BattleStatusKind.Unhealable)!.RemainingTurns);
            Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.EffectRejected && e.EffectRejection==BattleEffectRejection.Resisted);
        }
    }

    [Theory]
    [InlineData("c3024",29000,0,9500,3500)][InlineData("c3025",14000,3000,9000,4000)]
    public void DamageBurnsUseTheOriginalAttackAndHealthCoefficientsTogether(string hero,int attack,int health,int power,int enhancement)
    {
        var match=Encounter(hero,rank:99,prepare:true,enemyHealthCoefficientMilli:1000000);
        var actor=match.Snapshot.GetUnit("ally-1");var target=match.Snapshot.GetUnit("enemy-1");var result=Use(match,hero+".s3","enemy-1",true);
        var hit=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="enemy-1");
        Assert.Equal(EpicSevenCombatMath.Damage(actor.Stats.Attack*(hero=="c3024"?1.75m:1m),target.Stats.Defense,actor.MaximumHealth,attack,power,health,enhancement,
            EpicSevenCombatMath.ElementRelation(actor.Element,target.Element),hit.HitKind,actor.Stats.CritDamageBp),hit.Amount);
    }

    [Theory]
    [InlineData("c3033",0,100)][InlineData("c3033",1,110)][InlineData("c3033",2,130)][InlineData("c3033",3,150)][InlineData("c3033",4,170)][InlineData("c3033",5,200)]
    [InlineData("c3035",0,1000)][InlineData("c3035",1,1100)][InlineData("c3035",2,1200)][InlineData("c3035",3,1300)][InlineData("c3035",4,1400)][InlineData("c3035",5,1500)]
    public void NativeMomentumUsesEachReferencedCspRankAfterTheAttackAndCapsAtFiveLayers(string hero,int rank,int increment)
    {
        var match=Encounter(hero,awakening:0,passiveRank:rank);var actor=match.Snapshot.GetUnit("ally-1");
        var target=match.Snapshot.GetUnit("enemy-1");string kind=hero=="c3033"?"SpeedMomentum":"AttackMomentum";
        for(int attack=1;attack<=7;attack++)
        {
            Assert.Equal("ally-1",match.Snapshot.CurrentActorId);
            int previous=Math.Min(attack-1,5)*increment;var result=Use(match,hero+".s1","enemy-1");
            var hit=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId=="ally-1" && e.TargetId=="enemy-1");
            decimal actualAttack=actor.Stats.Attack*(hero=="c3035"?1+previous/10000m:1);
            decimal actualSpeed=actor.Stats.Speed*(hero=="c3033"?1+previous/10000m:1);
            Assert.Equal(EpicSevenCombatMath.Damage(actualAttack,target.Stats.Defense,actor.MaximumHealth,hero=="c3033"?9000:10000,hero=="c3033"?10000:9000,0,0,
                EpicSevenCombatMath.ElementRelation(actor.Element,target.Element),hit.HitKind,actor.Stats.CritDamageBp,
                additionalBaseDamage:hero=="c3035"?target.MaximumHealth*.02m:0m,damageMultiplier:hero=="c3033"?1+actualSpeed*.00075m:1),hit.Amount);
            var layer=Assert.Single(result.Snapshot.GetUnit("ally-1").Statuses,s=>s.Kind.ToString()==kind);Assert.Equal(Math.Min(attack,5)*increment,layer.Strength);
            var changes=result.Events.Where(e=>e.Kind==BattleFlowEventKind.StatusApplied && e.StatusKind!.ToString()==kind).ToArray();
            if(attack<=5)Assert.True(Assert.Single(changes).Sequence>hit.Sequence);else Assert.Empty(changes);
            Assert.Equal(1,layer.RemainingTurns); // storage sentinel; intrinsic lifetime never decrements it.
        }
    }

    [Theory]
    [InlineData(0,15000)][InlineData(1,15500)][InlineData(2,16000)][InlineData(3,16500)][InlineData(4,17000)][InlineData(5,17500)]
    public void NativeGuntherConstantAttackUsesItsOwnRankAtFullAndLowHealth(int rank,int attackMultiplier)
    {
        foreach(int spend in new[]{0,6000})
        {
            var match=Encounter("c3024",awakening:0,passiveRank:rank,prepare:true,spendBp:spend);var actor=match.Snapshot.GetUnit("ally-1");var target=match.Snapshot.GetUnit("enemy-1");
            var result=Use(match,"c3024.s1","enemy-1");var hit=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage);
            Assert.True(hit.HitKind is BattleHitKind.Normal or BattleHitKind.Miss);
            Assert.Equal(EpicSevenCombatMath.Damage(actor.Stats.Attack*attackMultiplier/10000m,target.Stats.Defense,actor.MaximumHealth,10000,8500,0,0,
                EpicSevenCombatMath.ElementRelation(actor.Element,target.Element),hit.HitKind,actor.Stats.CritDamageBp),hit.Amount);
        }
    }

    [Theory]
    [InlineData(0,0)][InlineData(1,1000)][InlineData(2,1000)][InlineData(3,2500)][InlineData(4,2500)][InlineData(5,4000)]
    public void NativeAzaleaBasicHealsElevenPercentWithTheIndependentHealingEnhancement(int rank,int bonus)
    {
        var match=Encounter("c3031",rank:rank,prepare:true,spendBp:6000);var actor=match.Snapshot.GetUnit("ally-1");
        var result=Use(match,"c3031.s1","enemy-1");var heal=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Healing && e.TargetId=="ally-1");
        int expected=(int)Math.Round(actor.MaximumHealth*.11m*(1+bonus/10000m),MidpointRounding.AwayFromZero);
        Assert.Equal(expected,heal.Amount);Assert.Equal(actor.CurrentHealth+expected,result.Snapshot.GetUnit("ally-1").CurrentHealth);
        Assert.True(Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage).Sequence<heal.Sequence);
    }

    [Theory]
    [InlineData(0,false)][InlineData(2,false)][InlineData(3,true)][InlineData(6,true)]
    public void NativeAxeAwakeningHealsAfterHisAreaAttackEvenWhenEveryTargetDodges(int awakening,bool expected)
    {
        var match=Encounter("c3025",awakening:awakening,prepare:true,spendBp:6000,configure:MakeEnemyDodge);
        int maximum=match.Snapshot.GetUnit("ally-1").MaximumHealth;var result=Use(match,"c3025.s2");
        Assert.Equal(BattleHitKind.Miss,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage).HitKind);
        var heals=result.Events.Where(e=>e.Kind==BattleFlowEventKind.Healing && e.TargetId=="ally-1").ToArray();Assert.Equal(expected?1:0,heals.Length);
        if(expected)Assert.Equal((int)Math.Round(maximum*.25m,MidpointRounding.AwayFromZero),heals[0].Amount);
    }

    [Theory]
    [InlineData(BattleMode.Pve,1,1000)][InlineData(BattleMode.Pvp,1,1000)]
    [InlineData(BattleMode.Pve,2,1500)][InlineData(BattleMode.Pvp,2,1500)]
    public void NativeAxeInjuryIsRestrictedToTheExplicitPvpMode(BattleMode mode,int slot,int cap)
    {
        var match=Encounter("c3025",mode:mode,enemyHealthCoefficientMilli:1000000);var before=match.Snapshot.GetUnit("enemy-1");
        var result=Use(match,"c3025.s"+slot,slot==1?"enemy-1":null);var hit=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="enemy-1");
        if(mode==BattleMode.Pve){Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.InjuryApplied);Assert.Equal(0,result.Snapshot.GetUnit("enemy-1").InjuryAmount);}
        else
        {
            var injury=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.InjuryApplied && e.TargetId=="enemy-1");
            Assert.Equal(Math.Min(hit.Amount,(int)((long)before.MaximumHealth*cap/10000)),injury.Amount);
            Assert.True(hit.Sequence<injury.Sequence);Assert.Equal(before.MaximumHealth-injury.Amount,result.Snapshot.GetUnit("enemy-1").MaximumHealth);
        }
    }

    [Theory]
    [InlineData(0)][InlineData(5)]
    public void NativeLorinaAlwaysHasFiftyPercentResistanceWithoutScalingItFromAttackRanks(int rank)
    {
        bool rejected=false,applied=false;var diagnostics=new List<string>();
        for(ulong seed=1;seed<=32;seed++)
        {
            BattleMatch Build(bool control)=>Encounter("c3035",seed:seed,passiveRank:rank,enemyFirst:true,enemyHealthCoefficientMilli:1000,configure:data=>
            {
                if(control)
                {
                    data.effects=data.effects.Where(e=>e.skillId!="c3035.s2" || e.operation!="passive_effect_resistance_fixed").ToArray();
                    var remaining=data.effects.Where(e=>e.skillId=="c3035.s2").OrderBy(e=>e.order).ToArray();for(int i=0;i<remaining.Length;i++){remaining[i].order=i+1;remaining[i].id="c3035.s2."+(i+1);}
                    data.awakeningSteps.Single(s=>s.heroId=="c3035" && s.rank==1).effectResistanceBp+=5000;
                }
                int order=1+data.effects.Count(e=>e.skillId=="c1001.s1");data.effects=data.effects.Append(new BattleCatalogData.EffectRow{id="c1001.s1.fixture.debuff",skillId="c1001.s1",order=order,phase="after_hit",operation="apply_status",recipient="targets",status="AttackDown",value=5000,turns=2,chanceBp=10000,condition="none"}).ToArray();
            });
            var native=Use(Build(false),"c1001.s1","ally-1");var control=Use(Build(true),"c1001.s1","ally-1");
            Assert.True(native.Snapshot.GetUnit("ally-1").IsAlive && control.Snapshot.GetUnit("ally-1").IsAlive,"The actual Ras S1 health scaling must not kill the resistance target.");
            bool a=native.Snapshot.GetUnit("ally-1").GetStatus(BattleStatusKind.AttackDown)!=null,b=control.Snapshot.GetUnit("ally-1").GetStatus(BattleStatusKind.AttackDown)!=null;
            Assert.Equal(b,a);applied|=a;rejected|=!a;diagnostics.Add($"seed={seed}:"+string.Join("|",native.Events.Select(e=>$"{e.Kind}:{e.SourceId}:{e.TargetId}:{e.StatusKind}:{e.EffectRejection}:{e.Amount}:{e.HitKind}")));
        }
        Assert.True(applied && rejected,"Fixed seeds must exercise both successful and resisted actual hostile debuffs. "+string.Join(";",diagnostics));
    }

    [Theory]
    [InlineData(0,500)][InlineData(1,600)][InlineData(2,700)][InlineData(3,800)][InlineData(4,900)][InlineData(5,1000)]
    public void NativeTaranorDualChanceHasTheExactRankAndItsOwnDualPushNeverScalesFromThatRank(int rank,int nativeChance)
    {
        int seen=0;
        foreach(int awakening in new[]{0,3})for(ulong seed=1;seed<=128;seed++)
        {
            var match=NativeParty("c1001","c3032",rank,awakening,seed,pureLead:true);
            var before=match.Snapshot;var result=Use(match,"c1001.s1","enemy-1");
            // The pure, always-critical fixture lead consumes no hit/chance RNG before dual selection.
            var random=new BattleRandom(unchecked(seed^0x9E3779B97F4A7C15UL));bool expected=random.NextUInt64()%10000<(ulong)(300+nativeChance);
            var actions=result.Events.Where(e=>e.Kind==BattleFlowEventKind.Action && e.SourceId=="ally-2" && e.Origin==BattleActionOrigin.DualAttack).ToArray();
            Assert.Equal(expected?1:0,actions.Length);
            var pushes=result.Events.Where(e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.SourceId=="ally-2").ToArray();
            if(expected)
            {
                seen++;Assert.Equal("c3032.s1",actions[0].SkillId);Assert.Equal("c_spear_ice_skill_01",actions[0].PresentationId);
                Assert.Equal(new[]{"ally-1","ally-2"},pushes.Select(e=>e.TargetId).Order().ToArray());
                foreach(var push in pushes)Assert.Equal((push.TargetId=="ally-1"?0:before.GetUnit(push.TargetId).ReadinessBp)+2500,push.Amount);
                Assert.Equal(awakening>=3,result.Snapshot.GetUnit("ally-2").GetStatus(BattleStatusKind.AttackUp)!=null);
                if(awakening>=3)Assert.Equal(1,result.Snapshot.GetUnit("ally-2").GetStatus(BattleStatusKind.AttackUp)!.RemainingTurns);
            }
            else{Assert.Empty(pushes);Assert.Null(result.Snapshot.GetUnit("ally-2").GetStatus(BattleStatusKind.AttackUp));}
        }
        Assert.True(seen>0,"The fixed source-rate seeds must produce real dual actions.");
        var primary=Use(Encounter("c3032",passiveRank:rank),"c3032.s1","enemy-1");
        Assert.DoesNotContain(primary.Events,e=>e.Kind==BattleFlowEventKind.ReadinessChanged || e.StatusKind==BattleStatusKind.AttackUp);
    }

    [Theory]
    [InlineData(0,1000)][InlineData(1,1100)][InlineData(2,1200)][InlineData(3,1300)][InlineData(4,1500)]
    public void NativeTieriaHitPushesOnlyTheOtherAllyAtEachRankAndNeverOnMiss(int rank,int amount)
    {
        foreach(bool miss in new[]{false,true})
        {
            var match=NativeParty("c3021","c1001",rank,3,17,enemyDodge:miss);var before=match.Snapshot;
            var result=Use(match,"c3021.s1","enemy-1");var hit=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId=="ally-1");
            Assert.Equal(miss,hit.HitKind==BattleHitKind.Miss);
            var pushes=result.Events.Where(e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.SourceId=="ally-1").ToArray();
            if(miss)Assert.Empty(pushes);else{var push=Assert.Single(pushes);Assert.Equal("ally-2",push.TargetId);Assert.Equal(before.GetUnit("ally-2").ReadinessBp+amount,push.Amount);Assert.True(hit.Sequence<push.Sequence);}
        }
    }

    internal static BattleMatch NativeParty(string lead,string helper,int passiveRank,int awakening,ulong seed,bool pureLead=false,bool enemyDodge=false,int basicRank=0,bool forceHelperCritical=false)
    {
        var data=BattleBatch02Tests.Catalog();
        foreach(var pair in new[]{(lead,500000),(helper,1000),("c1002",1000)})
        {
            var row=data.heroes.Single(h=>h.id==pair.Item1);var original=data.growthPresets.Single(p=>p.id==row.growthPresetId);string id="b04-party-"+pair.Item1;
            data.growthPresets=data.growthPresets.Append(new BattleCatalogData.GrowthRow{id=id,nativeStars=original.nativeStars,attackCoefficientMilli=original.attackCoefficientMilli,
                healthCoefficientMilli=pair.Item1=="c1002"?100000000:original.healthCoefficientMilli,defenseCoefficientMilli=original.defenseCoefficientMilli,speedMilli=pair.Item2}).ToArray();row.growthPresetId=id;
        }
        if(pureLead)
        {
            var row=data.skills.Single(s=>s.id==lead+".s1");row.alwaysCritical=true;
            data.effects=data.effects.Where(e=>e.skillId!=row.id || e.operation=="damage").ToArray();var damage=data.effects.Single(e=>e.skillId==row.id);damage.order=1;damage.id=row.id+".1";
        }
        if(forceHelperCritical)data.skills.Single(s=>s.id==helper+".s1").alwaysCritical=true;
        if(enemyDodge)
        {
            const string id="c1002.fixture.evasion";data.skills=data.skills.Append(new BattleCatalogData.SkillRow{id=id,heroId="c1002",slot=5,target="passive",soulBurnKind="none"}).ToArray();
            data.effects=data.effects.Append(new BattleCatalogData.EffectRow{id=id+".1",skillId=id,order=1,phase="passive",operation="passive_evasion",recipient="self",status="none",value=10000,chanceBp=10000,condition="none"}).ToArray();
        }
        BattleOwnedHero Own(string hero)=>new(hero,60,6,awakening,null,0,null,new Dictionary<string,int>{{hero+".s1",Math.Min(basicRank,data.enhancements.Count(e=>e.skillId==hero+".s1"))},{hero+".s2",Math.Min(passiveRank,data.enhancements.Count(e=>e.skillId==hero+".s2"))}});
        var match=BattlePreviewFactory.CreateOwnedDuel("batch04-native-party",seed,data,[Own(lead),Own(helper)],[new BattleOwnedHero("c1002",60,6,0)]);
        Assert.Equal("ally-1",match.Snapshot.CurrentActorId);return match;
    }
    private static void MakeEnemyDodge(BattleCatalogData data)
    {
        const string id="c1001.fixture.evasion";data.skills=data.skills.Append(new BattleCatalogData.SkillRow{id=id,heroId="c1001",slot=5,target="passive",soulBurnKind="none"}).ToArray();
        data.effects=data.effects.Append(new BattleCatalogData.EffectRow{id=id+".1",skillId=id,order=1,phase="passive",operation="passive_evasion",recipient="self",status="none",value=10000,chanceBp=10000,condition="none"}).ToArray();
    }
}





