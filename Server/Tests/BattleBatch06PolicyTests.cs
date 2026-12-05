using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch05PrimitivesTests;
using static BattleBatch06PrimitivesTests;
using static BattleBatch06MechanicsTests;

public sealed class BattleBatch06PolicyTests
{
    [Theory][InlineData(false,"hero")][InlineData(true,"other0")]
    public void GloomyrainSpeedTracksCurrentDebuffsIncludingSameActionCleanse(bool cleanse,string expected)
    {
        var wait=S("enemy.s1",1,cleanse?"one_enemy":"self");var passive=S("hero.s2",2,"passive");
        var data=D([wait,passive],[E(wait.id,1,"impact",cleanse?"cleanse_all":"readiness",cleanse?"targets":"self",cleanse?10:0),E(passive.id,1,"passive","debuff_speed","self",3000)]);
        Opening(data,"hero","HitChanceDown",2);
        var match=F(data,first:"enemy",otherEnemies:1,heroSpeed:100,enemySpeed:200,otherSpeed:120);
        Assert.Equal("enemy",match.Snapshot.CurrentActorId);
        var result=Act(match,wait.id,cleanse?"hero":null);Assert.Equal(expected,result.Snapshot.CurrentActorId);
    }
    [Theory][InlineData(2,false,0,1000)][InlineData(2,true,0,1000)][InlineData(3,false,0,1000)]
    [InlineData(3,true,0,2000)][InlineData(3,false,2,1500)][InlineData(3,true,2,3000)]
    public void GloomyrainExtraTurnUsesOneRollAndKeepsBothNativeEnhancementChannels(int awakening,bool debuffed,int rank,int chance)
    {
        int wins=0;
        for(ulong seed=1;seed<=64;seed++)
        {
            var skill=S("hero.s1",1,"self");var effects=new List<BattleCatalogData.EffectRow>{E(skill.id,1,"impact","ignore_resistance","self",1)};
            if(debuffed)effects.Add(E(skill.id,2,"before_attack","apply_status","self",status:"HitChanceDown",turns:2));
            var turn=E(skill.id,effects.Count+1,"after_attack","debuff_extra_turn","self");turn.chanceBp=1000;effects.Add(turn);
            var data=D([skill],effects.ToArray());data.enhancements=new[]{200,300}.Select((v,i)=>new BattleCatalogData.EnhancementRow{skillId=skill.id,step=i+1,kind="effect_chance_bp",value=v}).ToArray();
            var result=Act(F(data,awakening:awakening,seed:seed,rank:rank),skill.id);
            bool expected=EpicSevenCombatMath.Roll(new BattleRandom(seed^0x9E3779B97F4A7C15UL),chance);
            Assert.Equal(expected,result.Events.Any(e=>e.Kind==BattleFlowEventKind.ExtraTurnGranted));
            if(expected)wins++;
        }
        Assert.InRange(wins,1,63);
    }
    [Theory][InlineData("Stun")][InlineData("Sleep")][InlineData("Silence")]
    public void GloomyrainExactControlImmunityIncludesSilence(string status)
    {
        var skill=S("enemy.s1",1,"one_enemy");var passive=S("hero.s2",2,"passive");
        var data=D([skill,passive],[E(skill.id,1,"after_attack","apply_status","targets",status:status,turns:2),E(passive.id,1,"passive","control_immunity","self")]);
        var result=Act(F(data,first:"enemy"),skill.id,"hero");
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.EffectRejected&&e.EffectRejection==BattleEffectRejection.Blocked&&e.StatusKind.ToString()==status);
        Assert.DoesNotContain(result.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()==status);
    }
    [Theory][InlineData(0,8000)][InlineData(1,8500)][InlineData(2,9000)][InlineData(3,10000)]
    public void WandaMarksOneRandomLivingEnemyWithExactProcThenResistanceStream(int rank,int chance)
    {
        var seen=new HashSet<string>();
        for(ulong seed=1;seed<=48;seed++)
        {
            var wait=S("hero.s1",1,"self");var passive=S("hero.s2",2,"passive");var mark=E(passive.id,1,"turn_start","random_enemy_status","self",1500,"Targeted",2);mark.chanceBp=8000;
            var data=D([wait,passive],[E(wait.id,1,"impact","readiness","self"),mark]);data.enhancements=new[]{500,500,1000}.Select((v,i)=>new BattleCatalogData.EnhancementRow{skillId=passive.id,step=i+1,kind="effect_chance_bp",value=v}).ToArray();
            var match=F(data,seed:seed,rank:rank,otherEnemies:2);
            var reference=new BattleRandom(unchecked(seed^4UL*0xD1B54A32D192ED03UL));bool proc=EpicSevenCombatMath.Roll(reference,chance);string? target=null;
            if(proc){int index=(int)(reference.NextUInt64()%3);if(EpicSevenCombatMath.Roll(reference,8500))target=new[]{"enemy","other0","other1"}[index];}
            var applied=match.OpeningEvents.Where(e=>e.Kind==BattleFlowEventKind.StatusApplied&&e.StatusKind==BattleStatusKind.Targeted).ToArray();
            Assert.Equal(target==null?0:1,applied.Length);if(target!=null){Assert.Equal(target,applied[0].TargetId);seen.Add(target);}
            Assert.DoesNotContain(match.OpeningEvents,e=>e.Kind==BattleFlowEventKind.Action&&e.SkillId==passive.id);
        }
        Assert.Equal(3,seen.Count);
    }
    [Fact]
    public void RequiemroarDeathCooldownSurvivesOtherActorsAndResetsOnlyOnOwnTurnStart()
    {
        var attack=S("ally0.s1",1,"one_enemy",true);var rally=S("ally0.s2",2,"self");var wait=S("hero.s1",1,"self");var passive=S("hero.s2",2,"passive");
        var data=D([attack,rally,wait,passive],[E(attack.id,1,"impact","damage"),E(attack.id,2,"after_attack","grant_extra_turn","self"),
            E(rally.id,1,"impact","readiness","allies",10000),E(wait.id,1,"impact","readiness","self"),
            E(passive.id,1,"after_unit_defeated","death_team_heal","allies",2000),E(passive.id,2,"after_unit_defeated","death_readiness","self",1000)]);
        var match=F(data,first:"ally0",allies:1,otherEnemies:2,enemyMaximum:100,heroHealth:5000);
        var first=Act(match,attack.id,"enemy");Assert.Single(first.Events,e=>e.Kind==BattleFlowEventKind.Healing&&e.TargetId=="hero");
        var second=Act(match,attack.id,"other0");Assert.DoesNotContain(second.Events,e=>e.Kind==BattleFlowEventKind.Healing&&e.TargetId=="hero");
        Assert.DoesNotContain(second.Events,e=>e.Kind==BattleFlowEventKind.ReadinessChanged&&e.SourceId=="hero");
        Act(match,rally.id);Assert.Equal("hero",match.Snapshot.CurrentActorId);Act(match,wait.id);
        var third=Act(match,attack.id,"other1");Assert.Single(third.Events,e=>e.Kind==BattleFlowEventKind.Healing&&e.TargetId=="hero");
        Assert.Equal(9000,third.Snapshot.GetUnit("hero").CurrentHealth);
    }
    [Theory][InlineData(true)][InlineData(false)]
    public void KirisAlwaysConsumesAcceptedEnhancedCastWhenDebuffsFail(bool miss)
    {
        var skill=S("hero.s1",1,"one_enemy",true);var consume=E(skill.id,3,"after_attack","consume_cast_status","self",status:"KirisFocus");consume.condition="caster_started_kiris_focus";
        var data=D([skill],[E(skill.id,1,"impact","damage"),E(skill.id,2,"after_hit","apply_status","targets",500,"Poison",2),consume]);
        Opening(data,"hero","KirisFocus",1);if(miss)Opening(data,"hero","HitChanceDown",2,10000);else Opening(data,"enemy","Immunity",2);
        var result=Act(F(data,seed:2),skill.id,"enemy");Assert.DoesNotContain(result.Snapshot.GetUnit("enemy").Statuses,s=>s.Kind==BattleStatusKind.Poison);
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.StatusRemoved&&e.StatusKind.ToString()=="KirisFocus");
    }
    [Fact]
    public void NestedCastConsumesLiveFocusButOuterPowerRetainsItsStartFact()
    {
        var main=S("hero.s1",1,"one_enemy",true);main.powerBp=9000;var extra=S("hero.s3",3,"self");
        var power=E(main.id,4,"impact","power_override","self",10000);power.condition="caster_started_kiris_focus";
        var data=D([main,extra],[E(main.id,1,"before_attack","trigger_skill","self",3),E(main.id,2,"impact","damage"),E(main.id,3,"impact","normal_hit_only","self",1),power,
            E(extra.id,1,"impact","consume_cast_status","self",status:"KirisFocus")]);Opening(data,"hero","KirisFocus",1);
        var result=Act(F(data),main.id,"enemy");Assert.Equal(1871,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage).Amount);
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.StatusRemoved&&e.StatusKind.ToString()=="KirisFocus");
    }

    [Fact]
    public void CapturedTransferPreservesOriginalStatusOwnerSeparatelyFromNewApplier()
    {
        var inflict=S("enemy.s1",1,"one_enemy");var transfer=S("hero.s1",1,"all_enemies");
        var data=D([inflict,transfer],[E(inflict.id,1,"impact","ignore_resistance","self",1),E(inflict.id,2,"impact","apply_status","targets",5000,"AttackDown",2),
            E(inflict.id,3,"after_attack","readiness","targets",10000),E(transfer.id,1,"impact","ignore_resistance","self",1),
            E(transfer.id,2,"after_attack","transfer_debuff_all","targets",10),E(transfer.id,3,"after_attack","cleanse_all","self")]);
        var match=F(data,first:"enemy",otherEnemies:1);Act(match,inflict.id,"hero");Assert.Equal("hero",match.Snapshot.CurrentActorId);
        var result=Act(match,transfer.id);
        foreach(var id in new[]{"enemy","other0"})
        {
            var status=result.Snapshot.GetUnit(id).GetStatus(BattleStatusKind.AttackDown);Assert.NotNull(status);Assert.Equal("enemy",status!.SourceId);
            var applied=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied&&e.TargetId==id);
            Assert.Equal("hero",applied.SourceId);Assert.Equal("enemy",applied.Status.SourceId);
        }
    }
    [Fact]
    public void PercentHealthFollowupKillPreservesActualKillForLaterEffects()
    {
        var skill=S("hero.s1",1,"one_enemy",true);var turn=E(skill.id,4,"after_attack","grant_extra_turn","self");turn.condition="defeated_target";
        var data=D([skill],[E(skill.id,1,"impact","damage"),E(skill.id,2,"impact","normal_hit_only","self",1),E(skill.id,3,"after_attack","target_max_health_damage","targets",1000),turn]);
        var result=Act(F(data,enemyHealth:2500,otherEnemies:1),skill.id,"enemy");
        Assert.Equal(0,result.Snapshot.GetUnit("enemy").CurrentHealth);Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.ExtraTurnGranted);
    }
    [Fact]
    public void KirisOffTurnDualUsesSameCapturedFocusProgram()
    {
        var lead=S("ally0.s1",1,"one_enemy",true);var main=S("hero.s1",1,"one_enemy",true);main.powerBp=9000;
        var power=E(main.id,3,"impact","power_override","self",10000);power.condition="caster_started_kiris_focus";
        var data=D([lead,main],[E(lead.id,1,"impact","damage"),E(lead.id,2,"after_attack","dual_attack","self"),
            E(main.id,1,"impact","damage"),E(main.id,2,"impact","normal_hit_only","self",1),power,E(main.id,4,"after_attack","consume_cast_status","self",status:"KirisFocus")]);
        Opening(data,"hero","KirisFocus",1);var result=Act(F(data,first:"ally0",allies:1),lead.id,"enemy");
        Assert.Equal(1871,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage&&e.SourceId=="hero").Amount);
        Assert.DoesNotContain(result.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="KirisFocus");
    }
    [Fact]
    public void MistychainChoosesLowestRatioAfterHealIncludingOwnAndStableFormationTie()
    {
        var skill=S("hero.s1",1,"one_enemy",true);var buff=E(skill.id,4,"after_attack","apply_status","lowest_health_ally",3000,"ReviveBuff",2);buff.condition="defeated_target";
        var data=D([skill],[E(skill.id,1,"impact","damage"),E(skill.id,2,"impact","normal_hit_only","self",1),E(skill.id,3,"after_attack","team_lifesteal","allies",2138),buff]);
        BattleUnit U(string id,BattleSide side,int slot,int max,int hp,int speed)
        {
            var unit=BattleUnit.CreateMonster(id,new MonsterDefinition(id,id,BattleElement.Dark,new BattleUnitForm("normal",id,[skill.id])),new BattleSlot(side,slot),60,MonsterRank.Normal,new BattleStats(1000,max,0,speed,0,15000));unit.ApplyDamage(max-hp);return unit;
        }
        var match=new BattleMatch("b06-afterheal",BattlePreviewFactory.RulesVersion,17,new BattleFormation([
            U("ally0",BattleSide.Ally,2,2000,300,1),U("hero",BattleSide.Ally,1,1000,100,501),U("enemy",BattleSide.Enemy,1,20000,1871,1),U("reserve",BattleSide.Enemy,2,20000,20000,1)]),new BattleSkillResolver(data,randomDualChanceBp:0),new BattleFlowRules(openingReadinessMaxBp:0));
        var result=Act(match,skill.id,"enemy");Assert.Equal(500,result.Snapshot.GetUnit("hero").CurrentHealth);Assert.Equal(700,result.Snapshot.GetUnit("ally0").CurrentHealth);
        Assert.Null(result.Snapshot.GetUnit("hero").Statuses.FirstOrDefault(s=>s.Kind.ToString()=="ReviveBuff"));Assert.Contains(result.Snapshot.GetUnit("ally0").Statuses,s=>s.Kind.ToString()=="ReviveBuff");
    }

    [Fact]
    public void HiddenFocusDoesNotAuthorizeUntargetedAoeWhenBuffedCommand()
    {
        var skill=S("hero.s1",1,"one_enemy",true);skill.aoeWhenBuffed=true;
        var data=D([skill],[E(skill.id,1,"impact","damage")]);Opening(data,"hero","KirisFocus",1);
        var match=F(data,otherEnemies:1);var snap=match.Snapshot;BattleCommandResult? result=null;
        var error=Record.Exception(()=>result=match.Submit(new BattleSkillCommand(snap.BattleId,snap.RulesVersion,1,"focus-target",snap.CurrentActorId,skill.id,null!)));
        Assert.Null(error);Assert.NotNull(result);Assert.Equal(BattleCommandStatus.InvalidAction,result!.Status);Assert.Empty(result.Events);
    }
    [Fact]
    public void HiddenFocusDoesNotCountTowardThreeOrdinaryBuffThreshold()
    {
        var skill=S("hero.s1",1,"self");var enough=E(skill.id,1,"impact","readiness","self",1000);enough.condition="caster_at_least_three_buffs";
        var fewer=E(skill.id,2,"impact","readiness","self",2000);fewer.condition="caster_fewer_than_three_buffs";
        var data=D([skill],[enough,fewer]);Opening(data,"hero","KirisFocus",1);Opening(data,"hero","AttackUp",2,5000);Opening(data,"hero","DefenseUp",2,6000);
        var result=Act(F(data),skill.id);Assert.Equal(2000,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.ReadinessChanged&&e.SourceId=="hero").Amount);
    }
    [Fact]
    public void HiddenFocusExpiresNormallyAndIsNeverExtendedAsABuff()
    {
        var skill=S("hero.s1",1,"self");var data=D([skill],[E(skill.id,1,"impact","extend_buffs","self",1)]);
        Opening(data,"hero","KirisFocus",1);Opening(data,"hero","AttackUp",2,5000);
        var result=Act(F(data),skill.id);
        Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.StatusDurationChanged&&e.StatusKind.ToString()=="KirisFocus");
        Assert.DoesNotContain(result.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="KirisFocus");Assert.Equal(2,result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp).RemainingTurns);
    }
    [Fact]
    public void HiddenFocusDoesNotIncrementOrdinaryBuffContribution()
    {
        var skill=S("hero.s1",1,"self");var data=D([skill],[E(skill.id,1,"impact","readiness","self")]);Opening(data,"hero","KirisFocus",1);Opening(data,"hero","AttackUp",2,5000);
        var match=F(data);Assert.Equal(1,match.Snapshot.GetUnit("hero").Contribution.Buffs);
    }

    [Theory][InlineData(0,"enemy")][InlineData(3000,"hero")]
    public void GloomyrainSpeedBonusCancelsSlowBeforeTheSchedulersSingleRounding(int rate,string expected)
    {
        var wait=S("hero.s1",1,"self");var passive=S("hero.s2",2,"passive");
        var data=D([wait,passive],[E(wait.id,1,"impact","readiness","self"),E(passive.id,1,"passive","debuff_speed","self",rate)]);
        Opening(data,"hero","SpeedDown",2,3000);
        var match=F(data,heroSpeed:107,enemySpeed:107,seed:2);
        Assert.Equal(expected,match.Snapshot.CurrentActorId);
    }
}
