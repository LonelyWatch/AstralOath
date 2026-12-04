using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch03PrimitivesTests
{
    [Fact]
    public void HiddenSkillMetadataIsExcludedFromPublicFormAndCannotBeSubmitted()
    {
        var data = BattleBatch02Tests.Catalog();
        var hidden = Hidden(Skill("c1001.s4", 4, "one_enemy", true));
        data.skills = data.skills.Append(hidden).ToArray();
        data.effects = data.effects.Append(E(hidden.id,1,"impact","damage")).ToArray();
        var owned = new[] { new BattleOwnedHero("c1001",60,6,3) };
        var match = BattlePreviewFactory.CreateOwnedDuel("hidden-form",17,data,owned,owned);
        Assert.All(match.Snapshot.Units, unit => Assert.Equal(3,unit.Form.SkillIds.Count));
        var state = match.Snapshot;
        var result = match.Submit(new BattleSkillCommand(state.BattleId,state.RulesVersion,1,"hidden-direct",state.CurrentActorId,hidden.id,
            state.Units.First(u=>u.Slot.Side!=state.GetUnit(state.CurrentActorId).Slot.Side).InstanceId));
        Assert.Equal(BattleCommandStatus.UnknownSkill,result.Status);
    }

    [Fact]
    public void HiddenFlagRejectsDirectSelectionEvenWhenCallerBuildsALegacyPublicForm()
    {
        var hidden = Hidden(Skill("hero.s4",4,"one_enemy",true));
        var match = Match(Data(new[]{hidden},new[]{E(hidden.id,1,"impact","damage")}));
        Assert.Equal(BattleCommandStatus.InvalidAction,Submit(match,hidden.id,"enemy").Status);
    }

    [Fact]
    public void OwnTurnFollowupUsesItsProbabilityAndDoesNotSpendOnFailure()
    {
        var primary=Skill("hero.s1",1,"one_enemy",true);var follow=Skill("hero.s4",4,"one_enemy",true);
        var trigger=E(primary.id,2,"after_attack","trigger_skill_own_turn","self",4);trigger.chanceBp=1;
        var result=Use(Match(Data(new[]{primary,follow},new[]{E(primary.id,1,"impact","damage"),trigger,E(follow.id,1,"impact","damage")})),primary.id,"enemy");
        Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.Action && e.Origin==BattleActionOrigin.ExtraAttack);
        Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.TurnEffectTriggered);
    }

    [Theory]
    [InlineData(false,0)][InlineData(true,1)]
    public void CriticalOwnTurnFollowupReceivesTheActualLogicalAttackCritical(bool critical,int expected)
    {
        var primary=Skill("hero.s1",1,"one_enemy",true);primary.alwaysCritical=critical;
        var follow=Skill("hero.s4",4,"one_enemy",true);follow.soulGain=1;
        var trigger=E(primary.id,2,"after_attack","trigger_skill_own_turn","self",4);trigger.condition="attack_critical";
        var result=Use(Match(Data(new[]{primary,follow},new[]{E(primary.id,1,"impact","damage"),trigger,E(follow.id,1,"impact","damage")})),primary.id,"enemy");
        Assert.Equal(expected,result.Events.Count(e=>e.Kind==BattleFlowEventKind.Action && e.SkillId==follow.id && e.Origin==BattleActionOrigin.ExtraAttack));
        Assert.Equal(expected,result.Events.Count(e=>e.Kind==BattleFlowEventKind.SoulChanged && e.Amount==1));
    }

    [Fact]
    public void OwnTurnFollowupFiresOnceWhenTheBasicRepeatsWithinTheSameAction()
    {
        var primary=Skill("hero.s1",1,"one_enemy",true);primary.alwaysCritical=true;
        var follow=Skill("hero.s4",4,"one_enemy",true);follow.soulGain=1;
        var trigger=E(primary.id,2,"after_attack","trigger_skill_own_turn","self",4);trigger.condition="attack_critical";
        var repeat=E(primary.id,3,"after_attack","trigger_skill","self",1);
        var result=Use(Match(Data(new[]{primary,follow},new[]{E(primary.id,1,"impact","damage"),trigger,repeat,E(follow.id,1,"impact","damage")})),primary.id,"enemy");
        Assert.Equal(2,result.Events.Count(e=>e.Kind==BattleFlowEventKind.Action && e.SkillId==primary.id));
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Action && e.SkillId==follow.id && e.Origin==BattleActionOrigin.ExtraAttack);
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.SoulChanged && e.Amount==1);
    }

    [Theory]
    [InlineData(4999,1)][InlineData(5000,0)][InlineData(5001,0)]
    public void LowHealthOwnTurnFollowupUsesStrictlyBelowHalf(int health,int expected)
    {
        var primary=Skill("hero.s1",1,"one_enemy",true);var follow=Skill("hero.s4",4,"one_enemy",true);
        var trigger=E(primary.id,2,"after_attack","trigger_skill_own_turn","self",4);trigger.condition="caster_health_below_half";
        var result=Use(Match(Data(new[]{primary,follow},new[]{E(primary.id,1,"impact","damage"),trigger,E(follow.id,1,"impact","damage")}),health:health),primary.id,"enemy");
        Assert.Equal(expected,result.Events.Count(e=>e.Kind==BattleFlowEventKind.Action && e.SkillId==follow.id));
    }

    [Theory]
    [InlineData(true)][InlineData(false)]
    public void EvasionAloneReducesThirdCooldownAndGrantsSpeedAfterTheHit(bool evaded)
    {
        var primary=Skill("hero.s1",1,"one_enemy",true);var passive=Skill("hero.s2",2,"passive");
        var third=Skill("hero.s3",3,"one_enemy",true);third.cooldownTurns=5;
        var incoming=Skill("enemy.s1",1,"one_enemy",true);
        var data=Data(new[]{primary,passive,third,incoming},new[]{E(primary.id,1,"impact","damage"),E(incoming.id,1,"impact","damage"),
            E(passive.id,1,"passive","passive_evasion","self",evaded?10000:0),E(third.id,1,"battle_start","opening_max_cooldown","self"),
            E(passive.id,2,"on_evasion","reduce_third_cooldown","self",1),E(passive.id,3,"on_evasion","apply_status","self",3000,"SpeedUp",2)});
        var match=Match(data,incoming:true);
        var result=Use(match,incoming.id,"hero");
        Assert.Equal(evaded,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage).HitKind==BattleHitKind.Miss);
        var reactions=result.Events.TakeWhile(e=>e.Kind!=BattleFlowEventKind.TurnStarted).Where(e=>e.SourceId=="hero" && e.Kind==BattleFlowEventKind.CooldownChanged && e.SkillId==third.id).ToArray();
        Assert.Equal(evaded?1:0,reactions.Length);
        if(evaded) Assert.Equal(4,reactions[0].Amount);
        Assert.Equal(evaded,result.Events.Any(e=>e.Kind==BattleFlowEventKind.StatusApplied && e.StatusKind==BattleStatusKind.SpeedUp));
        Assert.Equal(evaded?4:5,result.Snapshot.GetUnit("hero").GetCooldown(third.id));
    }

    [Fact]
    public void PassiveEvasionIncludesItsActualSkillEnhancement()
    {
        // Probe the exact +1500 threshold with paired deterministic commands, not aggregate win rate.
        var attack=Skill("enemy.s1",1,"one_enemy",true);var passive=Skill("hero.s2",2,"passive");
        var data=Data(new[]{attack,passive},new[]{E(attack.id,1,"impact","damage"),E(passive.id,1,"passive","passive_evasion","self",3500)});
        data.enhancements=new[]{new BattleCatalogData.EnhancementRow{skillId=passive.id,step=1,kind="passive_stat_bp",value=1500}};
        bool crossed=false;
        for(ulong seed=1;seed<=32;seed++)
        {
            var plain=Use(Match(data,incoming:true,seed:seed),attack.id,"hero");
            var enhanced=Use(Match(data,incoming:true,seed:seed,rank:1),attack.id,"hero");
            var a=Assert.Single(plain.Events,e=>e.Kind==BattleFlowEventKind.Damage).HitKind;
            var b=Assert.Single(enhanced.Events,e=>e.Kind==BattleFlowEventKind.Damage).HitKind;
            if(a!=BattleHitKind.Miss && b==BattleHitKind.Miss)crossed=true;
            Assert.False(a==BattleHitKind.Miss && b!=BattleHitKind.Miss);
        }
        Assert.True(crossed,"The source passive's +1500bp enhancement never affected evasion.");
    }

    [Theory]
    [InlineData(0,670)][InlineData(1,730)][InlineData(2,800)][InlineData(3,870)][InlineData(4,930)][InlineData(5,1000)]
    public void DefenseGrowthAppliesAfterTheAttackCapsAtThreeAndEveryFourthAttackProtectsTheTeam(int rank,int rate)
    {
        var match=Pyllis(rank:rank);
        for(int number=1;number<=8;number++)
        {
            var before=match.Snapshot.GetUnit("hero");
            int stacks=Math.Min(number-1,3)*rate;
            int defenseUp=before.GetStatus(BattleStatusKind.DefenseUp)?.Strength??0;
            var result=Use(match,"enemy.s1","hero");
            var damage=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="hero");
            Assert.Equal(EpicSevenCombatMath.Damage(1000,300*(1+(stacks+defenseUp)/10000m),10000,10000,10000,0,0,0,damage.HitKind,15000),damage.Amount);
            var growth=Assert.Single(result.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="DefenseGrowth");
            var counter=Assert.Single(result.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="GuardHitCount");
            Assert.Equal(Math.Min(number,3)*rate,growth.Strength);
            Assert.Equal(number%4,counter.Strength);
            Assert.Equal(number%4==0,result.Events.Any(e=>e.Kind==BattleFlowEventKind.StatusApplied && e.StatusKind==BattleStatusKind.DefenseUp));
            if(number%4==0) { var buff=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied && e.StatusKind==BattleStatusKind.DefenseUp).Status!; Assert.Equal(2,buff.RemainingTurns); Assert.Equal(6000,buff.Strength); }
            if(number<8)Use(match,"hero.s1");
        }
    }

    [Fact]
    public void DefenseGrowthIsReadyBeforeAnIndependentImmediateExtraAttack()
    {
        var result=Use(Pyllis(repeat:true),"enemy.s1","hero");
        var hits=result.Events.Where(e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="hero").ToArray();
        Assert.Equal(2,hits.Length);
        Assert.Equal(EpicSevenCombatMath.Damage(1000,300,10000,10000,10000,0,0,0,hits[0].HitKind,15000),hits[0].Amount);
        Assert.Equal(EpicSevenCombatMath.Damage(1000,320.1m,10000,10000,10000,0,0,0,hits[1].HitKind,15000),hits[1].Amount);
        Assert.Equal(1340,Assert.Single(result.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="DefenseGrowth").Strength);
        Assert.Equal(2,Assert.Single(result.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="GuardHitCount").Strength);
    }

    [Theory]
    [InlineData(true,false,1)][InlineData(false,true,0)]
    public void DefenseHitCountIncludesMissedAttacksButExcludesNonAttackDamage(bool evaded,bool fixedDamage,int expected)
    {
        var result=Use(Pyllis(evaded:evaded,fixedDamage:fixedDamage),"enemy.s1","hero");
        var status=result.Snapshot.GetUnit("hero").Statuses.SingleOrDefault(s=>s.Kind.ToString()=="GuardHitCount");
        Assert.Equal(expected,status?.Strength??0);
        if(evaded) Assert.Equal(BattleHitKind.Miss,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage).HitKind);
    }

    [Theory]
    [InlineData(0,5500)][InlineData(6,6000)]
    public void TurnStartPassiveHealingUsesItsNativeAdditiveRank(int rank,int expected)
    {
        var wait=Skill("hero.s1",1,"self");var passive=Skill("hero.s2",2,"passive");
        var data=Data(new[]{wait,passive},new[]{E(wait.id,1,"impact","readiness","self"),E(passive.id,1,"turn_start","heal_target_health","self",500)});
        data.enhancements=new[]{50,50,100,100,100,100}.Select((v,i)=>new BattleCatalogData.EnhancementRow{skillId=passive.id,step=i+1,kind="passive_stat_bp",value=v}).ToArray();
        var match=Match(data,rank:rank,health:5000);
        Assert.Equal(expected,match.Snapshot.GetUnit("hero").CurrentHealth);
    }

    [Fact]
    public void AttackedStatusPassiveCooldownPreventsTheSameProcOnAnImmediateSecondAttack()
    {
        var wait=Skill("hero.s1",1,"self");var passive=Skill("hero.s2",2,"passive");passive.cooldownTurns=1;
        var attack=Skill("enemy.s1",1,"one_enemy",true);var second=Skill("enemy.s2",2,"one_enemy",true);
        var data=Data(new[]{wait,passive,attack,second},new[]{E(wait.id,1,"impact","readiness","self"),E(passive.id,1,"on_attacked","attacked_status_proc","self",status:"Stealth",turns:1),
            E(attack.id,1,"impact","damage"),E(attack.id,2,"after_attack","trigger_skill","self",2),E(second.id,1,"impact","damage")});
        var result=Use(Match(data,incoming:true),attack.id,"hero");
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied && e.StatusKind==BattleStatusKind.Stealth);
        Assert.Equal(1,result.Snapshot.GetUnit("hero").GetCooldown(passive.id));
        Assert.Null(result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Stealth));
    }

    private static BattleMatch Pyllis(int rank=0,bool repeat=false,bool evaded=false,bool fixedDamage=false)
    {
        var passive=Skill("hero.s2",2,"passive");var wait=Skill("hero.s1",1,"self");
        var attack=Skill("enemy.s1",1,"one_enemy",true);var extra=Skill("enemy.s2",2,"one_enemy",true);
        var effects=new List<BattleCatalogData.EffectRow>{E(wait.id,1,"impact","readiness","self"),E(passive.id,1,"on_attacked","defense_on_attacked","self",670,turns:3),
            E(passive.id,2,"on_attacked","defense_every_hits","self",4,"DefenseUp",2),E(attack.id,1,"impact",fixedDamage?"fixed_damage":"damage",value:fixedDamage?100:0),E(extra.id,1,"impact","damage")};
        if(repeat)effects.Add(E(attack.id,2,"after_attack","trigger_skill","self",2));
        if(evaded)effects.Add(E(passive.id,3,"passive","passive_evasion","self",10000));
        var data=Data(new[]{wait,passive,attack,extra},effects.ToArray());
        data.enhancements=new[]{60,70,70,60,70}.Select((v,i)=>new BattleCatalogData.EnhancementRow{skillId=passive.id,step=i+1,kind="passive_stat_bp",value=v}).ToArray();
        return Match(data,incoming:true,rank:rank);
    }

    private static BattleCatalogData.SkillRow Hidden(BattleCatalogData.SkillRow row)
    {
        var options=new JsonSerializerOptions{IncludeFields=true};
        var node=System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(row,options))!;
        node["hidden"]=true;
        return node.Deserialize<BattleCatalogData.SkillRow>(options)!;
    }
    private static BattleCatalogData.SkillRow Skill(string id,int slot,string target,bool damage=false)=>new(){id=id,heroId=id.Split('.')[0],slot=slot,target=target,
        soulBurnKind="none",attackRateBp=damage?10000:null,powerBp=damage?10000:null,presentationId=id+".graph"};
    private static BattleCatalogData.EffectRow E(string id,int order,string phase,string op,string who="targets",int value=0,string status="none",int turns=0)=>
        new(){id=id+"."+order,skillId=id,order=order,phase=phase,operation=op,recipient=who,value=value,status=status,turns=turns,chanceBp=10000,condition="none",chanceBonusStatus="none"};
    private static BattleCatalogData Data(BattleCatalogData.SkillRow[] skills,BattleCatalogData.EffectRow[] effects)=>
        new(){schemaVersion=2,skills=skills,effects=effects,enhancements=Array.Empty<BattleCatalogData.EnhancementRow>()};
    private static BattleMatch Match(BattleCatalogData data,bool incoming=false,ulong seed=17,int rank=0,int health=10000)
    {
        BattleUnit Unit(string id,BattleSide side,int speed,int hp)
        {
            var ids=data.skills.Where(s=>s.heroId==id).OrderBy(s=>s.slot).Select(s=>s.id).ToArray();
            if(ids.Length==0)ids=new[]{data.skills.First().id};
            var unit=BattleUnit.CreateMonster(id,new MonsterDefinition(id,id,BattleElement.Dark,new BattleUnitForm("normal",id,ids)),new BattleSlot(side,1),60,MonsterRank.Normal,new BattleStats(1000,hp,300,speed,0,15000));
            if(id=="hero")unit.ApplyDamage(10000-health);
            return unit;
        }
        return new BattleMatch("batch03-primitives",BattlePreviewFactory.RulesVersion,seed,
            new BattleFormation(new[]{Unit("hero",BattleSide.Ally,incoming?499:500,10000),Unit("enemy",BattleSide.Enemy,incoming?500:1,5000000)}),
            new BattleSkillResolver(data,enhancementRank:(_,skill)=>Math.Min(rank,data.enhancements.Count(e=>e.skillId==skill)),randomDualChanceBp:0),new BattleFlowRules(openingReadinessMaxBp:0));
    }
    private static BattleCommandResult Submit(BattleMatch match,string skill,string? target=null)
    {
        var s=match.Snapshot;ulong n=s.LastCommandSequence+1;
        return match.Submit(new BattleSkillCommand(s.BattleId,s.RulesVersion,n,"batch03-"+n,s.CurrentActorId,skill,target!));
    }
    private static BattleCommandResult Use(BattleMatch match,string skill,string? target=null)
    {
        var result=Submit(match,skill,target);Assert.Equal(BattleCommandStatus.Accepted,result.Status);return result;
    }
}
