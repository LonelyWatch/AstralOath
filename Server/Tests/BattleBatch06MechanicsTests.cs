using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch05PrimitivesTests;
using static BattleBatch06PrimitivesTests;

public sealed class BattleBatch06MechanicsTests
{
    [Theory][InlineData(false,1684)][InlineData(true,1871)]
    public void KirisUsesCapturedFocusForEffectivePowerAndConsumesOnce(bool focus,int expected)
    {
        var skill=S("hero.s1",1,"one_enemy",true);skill.powerBp=9000;
        var power=E(skill.id,3,"impact","power_override","self",10000);power.condition="caster_started_kiris_focus";
        var consume=E(skill.id,4,"after_attack","consume_cast_status","self",status:"KirisFocus");consume.condition="caster_started_kiris_focus";
        var data=D([skill],[E(skill.id,1,"impact","damage"),E(skill.id,2,"impact","normal_hit_only","self",1),power,consume]);
        if(focus)Opening(data,"hero","KirisFocus",1);
        var result=Act(F(data),skill.id,"enemy");
        Assert.Equal(expected,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage).Amount);
        Assert.Equal(focus?1:0,result.Events.Count(e=>e.Kind==BattleFlowEventKind.StatusRemoved&&e.StatusKind.ToString()=="KirisFocus"));
        Assert.DoesNotContain(result.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="KirisFocus");
    }
    [Fact]
    public void KirisNewOneTurnFocusSurvivesGrantedExtraTurn()
    {
        var skill=S("hero.s1",1,"self");
        var data=D([skill],[E(skill.id,1,"impact","apply_status","self",status:"KirisFocus",turns:1),E(skill.id,2,"after_attack","grant_extra_turn","self")]);
        var match=F(data);var result=Act(match,skill.id);
        Assert.Equal("hero",result.Snapshot.CurrentActorId);
        Assert.Equal(1,Assert.Single(result.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="KirisFocus").RemainingTurns);
    }
    [Theory][InlineData(1000,2000)][InlineData(2000,4000)]
    public void PearlhorizonPreservesSleepBeforeNormalDamageWakesTarget(int rate,int expected)
    {
        var skill=S("hero.s1",1,"one_enemy",true);var extra=E(skill.id,3,"after_attack","target_max_health_damage","targets",rate);extra.condition="recipient_started_asleep";
        var data=D([skill],[E(skill.id,1,"impact","damage"),E(skill.id,2,"impact","normal_hit_only","self",1),extra]);Opening(data,"enemy","Sleep",1);
        var result=Act(F(data),skill.id,"enemy");
        var damage=result.Events.Where(e=>e.Kind==BattleFlowEventKind.Damage).ToArray();Assert.Equal(2,damage.Length);Assert.Equal(expected,damage[1].Amount);
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.StatusRemoved&&e.StatusKind==BattleStatusKind.Sleep);
    }
    [Theory][InlineData(7999,3)][InlineData(8000,0)][InlineData(8001,0)]
    public void CelesteUsesInclusiveLiveEightyPercentForOnlyOwnCooldown(int hp,int expected)
    {
        var skill=S("hero.s1",1,"self");skill.cooldownTurns=4;
        var cd=E(skill.id,2,"after_attack","reduce_own_cooldown","self",4);cd.condition="caster_health_at_least_eighty_percent";
        var result=Act(F(D([skill],[E(skill.id,1,"impact","readiness","self"),cd]),heroHealth:hp),skill.id);
        Assert.Equal(expected,result.Snapshot.GetUnit("hero").GetCooldown(skill.id));
    }
    [Theory][InlineData(7900,200,0)][InlineData(8100,-200,3)]
    public void CelesteChecksAfterEarlierEffectsRatherThanCastStart(int hp,int delta,int expected)
    {
        var skill=S("hero.s1",1,"self");skill.cooldownTurns=4;
        var change=delta>0?E(skill.id,1,"impact","heal_target_health","self",200):E(skill.id,1,"impact","spend_current_health","self",247);
        var cd=E(skill.id,2,"after_attack","reduce_own_cooldown","self",4);cd.condition="caster_health_at_least_eighty_percent";
        var result=Act(F(D([skill],[change,cd]),heroHealth:hp),skill.id);Assert.Equal(expected,result.Snapshot.GetUnit("hero").GetCooldown(skill.id));
    }
    [Fact]
    public void MistychainTimedReviveBuffRestoresThirtyPercentWithoutSpiritlordReadiness()
    {
        var attack=S("enemy.s1",1,"one_enemy",true);var data=D([attack],[E(attack.id,1,"impact","damage")]);Opening(data,"hero","ReviveBuff",2,3000);
        var result=Act(F(data,heroHealth:100,first:"enemy"),attack.id,"hero");
        Assert.Equal(3000,result.Snapshot.GetUnit("hero").CurrentHealth);
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.UnitRevived&&e.TargetId=="hero");
        Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.ReadinessChanged&&e.SourceId=="hero");
    }
    [Fact]
    public void MistychainReviveBuffIsOrdinaryDispellableAndExpires()
    {
        var wait=S("hero.s1",1,"self");var data=D([wait],[E(wait.id,1,"impact","readiness","self")]);Opening(data,"hero","ReviveBuff",1,3000);
        var result=Act(F(data),wait.id);Assert.DoesNotContain(result.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="ReviveBuff");
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.StatusRemoved&&e.StatusKind.ToString()=="ReviveBuff");
    }
    [Fact]
    public void GloomyrainTransfersSameCapturedDebuffsToEveryTargetThenCleanses()
    {
        var skill=S("hero.s1",1,"all_enemies",true);
        var data=D([skill],[E(skill.id,1,"impact","damage"),E(skill.id,2,"impact","ignore_resistance","self",1),
            E(skill.id,3,"after_attack","transfer_debuff_all","targets",10),E(skill.id,4,"after_attack","cleanse_all","self",10)]);
        Opening(data,"hero","AttackDown",3,500);Opening(data,"hero","HitChanceDown",2,0);
        var result=Act(F(data,otherEnemies:1,seed:2),skill.id);
        foreach(var id in new[]{"enemy","other0"})
        {
            var statuses=result.Snapshot.GetUnit(id).Statuses;Assert.Contains(statuses,s=>s.Kind==BattleStatusKind.AttackDown&&s.Strength==500&&s.RemainingTurns==3&&s.SourceId=="hero");
            Assert.Contains(statuses,s=>s.Kind==BattleStatusKind.HitChanceDown&&s.Strength==0&&s.RemainingTurns==2&&s.SourceId=="hero");
        }
        Assert.DoesNotContain(result.Snapshot.GetUnit("hero").Statuses,s=>s.Kind==BattleStatusKind.AttackDown||s.Kind==BattleStatusKind.HitChanceDown);
    }
    [Theory][InlineData(0,2000)][InlineData(1,2500)][InlineData(2,3000)][InlineData(3,4000)]
    public void GloomyrainAttackBonusFollowsCurrentDebuffsAndExactPassiveVector(int rank,int attack)
    {
        BattleCommandResult Run(bool cleansed)
        {
            var skill=S("hero.s1",1,"one_enemy",true);var passive=S("hero.s2",2,"passive");
            var effects=new List<BattleCatalogData.EffectRow>{E(skill.id,1,"impact",cleansed?"cleanse_all":"readiness","self",10),E(skill.id,2,"impact","damage"),E(skill.id,3,"impact","normal_hit_only","self",1),
                E(passive.id,1,"passive","debuff_attack","self",2000),E(passive.id,2,"passive","debuff_speed","self",1000)};
            var data=D([skill,passive],effects.ToArray());data.enhancements=new[]{500,500,1000}.Select((v,i)=>new BattleCatalogData.EnhancementRow{skillId=passive.id,step=i+1,kind="passive_stat_bp",value=v}).ToArray();
            Opening(data,"hero","HitChanceDown",2,0);return Act(F(data,rank:rank),skill.id,"enemy");
        }
        Assert.Equal((int)Math.Round(1871m*(1+attack/10000m),MidpointRounding.AwayFromZero),Assert.Single(Run(false).Events,e=>e.Kind==BattleFlowEventKind.Damage).Amount);
        Assert.Equal(1871,Assert.Single(Run(true).Events,e=>e.Kind==BattleFlowEventKind.Damage).Amount);
    }
    [Theory][InlineData(500,94)][InlineData(1000,187)]
    public void RequiemroarOutgoingAuraHealsAttackerFromActualDamage(int rate,int expected)
    {
        var skill=S("hero.s1",1,"one_enemy",true);var passive=S("ally0.s2",2,"passive");
        var data=D([skill,passive],[E(skill.id,1,"impact","damage"),E(skill.id,2,"impact","normal_hit_only","self",1),E(passive.id,1,"passive","outgoing_lifesteal","allies",rate)]);
        var result=Act(F(data,heroHealth:5000,allies:1),skill.id,"enemy");
        Assert.Equal(expected,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Healing&&e.TargetId=="hero").Amount);
    }
    [Fact]
    public void RequiemroarTwoDeathGroupsTriggerOnceForSameAoeAndPersistUntilOwnTurn()
    {
        var skill=S("hero.s1",1,"all_enemies",true);var passive=S("hero.s2",2,"passive");
        var data=D([skill,passive],[E(skill.id,1,"impact","damage"),E(passive.id,1,"after_unit_defeated","death_team_heal","allies",2000),E(passive.id,2,"after_unit_defeated","death_readiness","self",1000)]);
        var result=Act(F(data,heroHealth:5000,enemyMaximum:100,otherEnemies:1),skill.id);
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Healing&&e.TargetId=="hero");
        Assert.Equal(2000,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Healing).Amount);
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.ReadinessChanged&&e.SourceId=="hero");
    }
    [Theory][InlineData(false,1871)][InlineData(true,2905)]
    public void TargetedGenericReceivedDamageMultipliesSeparatelyFromSkillBonus(bool targeted,int expected)
    {
        var skill=S("hero.s1",1,"one_enemy",true);var data=D([skill],[E(skill.id,1,"impact","damage"),E(skill.id,2,"impact","normal_hit_only","self",1),E(skill.id,3,"impact","targeted_damage_multiplier","self",3500)]);
        if(targeted)Opening(data,"enemy","Targeted",2,1500);
        var result=Act(F(data),skill.id,"enemy");Assert.Equal(expected,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage).Amount);
    }
    internal static void Opening(BattleCatalogData data,string actor,string status,int turns,int value=0)
    {
        string id=actor+".opening";if(!data.skills.Any(s=>s.id==id))data.skills=data.skills.Append(S(id,4,"passive")).ToArray();
        int order=data.effects.Count(e=>e.skillId==id)+1;data.effects=data.effects.Append(E(id,order,"battle_start","apply_status","self",value,status,turns)).ToArray();
    }
}
