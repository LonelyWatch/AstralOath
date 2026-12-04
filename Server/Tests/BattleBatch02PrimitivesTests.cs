using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch02PrimitivesTests
{
    [Theory]
    [InlineData(2000,16000,9500,19000)]
    [InlineData(8000,4000,9500,19000)]
    public void HealthRatioBalanceRaisesOnlyTheLowerRatioBeforeSeparateHealing(int health,int allyHealth,int expectedSelf,int expectedAlly)
    {
        var row=Skill("hero.s3",3,"one_ally"); 
        var data=Data(new[]{row},new[]{E(row.id,1,"impact","balance_health"),E(row.id,2,"impact","heal_target_health","self",1500),E(row.id,3,"impact","heal_target_health",value:1500)});
        var match=Match(data,health:health,allyHealth:allyHealth);
        var result=Use(match,"hero.s3","ally");
        Assert.Equal(expectedSelf,result.Snapshot.GetUnit("hero").CurrentHealth);
        Assert.Equal(expectedAlly,result.Snapshot.GetUnit("ally").CurrentHealth);
        var balanced=Assert.Single(result.Events,e=>e.Kind.ToString()=="HealthBalanced");
        Assert.Equal(health<8000 ? "hero" : "ally",balanced.TargetId);
        Assert.Equal(health<8000 ? 6000 : 12000,balanced.Amount);
        Assert.Equal(balanced.TargetId=="hero"?8000:16000,balanced.RemainingHealth);
        Assert.Equal(balanced.TargetId=="hero"?10000:20000,balanced.MaximumHealth);
        Assert.True(Array.IndexOf(result.Events.ToArray(),balanced)<Array.FindIndex(result.Events.ToArray(),e=>e.Kind==BattleFlowEventKind.Healing));
        Assert.Equal(2,result.Events.Count(e=>e.Kind==BattleFlowEventKind.Healing));
    }

    [Fact]
    public void WeaknessExploitIsADamageMultiplierConsumedAfterExactlyOneAttack()
    {
        var attack=Skill("hero.s1",1,"one_enemy",damage:true);
        BattleCatalogData Catalog(bool buff) => Data(new[]{attack,Skill("hero.s2",2,"passive")},
            new[]{E(attack.id,1,"impact","damage")}.Concat(buff?new[]{E("hero.s2",1,"battle_start","apply_status","self",2000,"WeaknessExploit",1)}:Array.Empty<BattleCatalogData.EffectRow>()).ToArray());
        BattleFlowEvent Damage(BattleCommandResult result)=>Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage);
        var plain=Use(Match(Catalog(false)),attack.id,"enemy1");
        var match=Match(Catalog(true));
        var first=Use(match,attack.id,"enemy1");
        Assert.Equal(EpicSevenCombatMath.Damage(1000,300,10000,10000,10000,0,0,0,Damage(first).HitKind,15000,damageMultiplier:1.2m),Damage(first).Amount);
        Assert.DoesNotContain(first.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="WeaknessExploit");
        var second=Damage(Use(match,attack.id,"enemy1"));
        Assert.Equal(EpicSevenCombatMath.Damage(1000,300,10000,10000,10000,0,0,0,second.HitKind,15000),second.Amount);
    }

    [Theory]
    [InlineData(1,540,1000)]
    [InlineData(2,1080,2000)]
    public void AlliedLogicalCriticalTargetsChargeAttackAndReadinessOncePerVictim(int targets,int attackBp,int readinessBp)
    {
        var wait=Skill("hero.s3",3,"self");
        var attack=Skill("hero.s1",1,"one_enemy",damage:true);
        var passive=Skill("hero.s2",2,"passive");
        var ally=Skill("ally.s1",1,targets==1?"one_enemy":"all_enemies",damage:true);ally.alwaysCritical=true;
        var data=Data(new[]{wait,attack,passive,ally},new[]{E(wait.id,1,"impact","readiness","self",1),E(attack.id,1,"impact","damage"),E(attack.id,2,"after_attack","remove_status","self",status:"CriticalCharge"),
            E(passive.id,1,"after_ally_critical","critical_charge","self",540,turns:99),
            E(passive.id,2,"after_ally_critical","readiness_fixed","self",1000),E(ally.id,1,"impact","damage")});
        var match=Match(data,allySpeed:499);
        Use(match,wait.id);
        Assert.Equal("ally",match.Snapshot.CurrentActorId);
        int before=match.Snapshot.GetUnit("hero").ReadinessBp;
        var result=Use(match,ally.id,targets==1?"enemy1":null);
        var charged=Assert.Single(result.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="CriticalCharge");
        Assert.Equal(attackBp,charged.Strength);
        Assert.Equal(before+readinessBp,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.SourceId=="hero").Amount);
        Assert.Equal("hero",result.Snapshot.CurrentActorId);
        var spent=Use(match,attack.id,"enemy1");
        Assert.DoesNotContain(spent.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="CriticalCharge");
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void PhantomIsProtectedOnlyWhileAnUnprotectedAllyLives(bool stealthAlly)
    {
        var attack=Skill("hero.s1",1,"one_enemy",damage:true);var phantom=Skill("enemy1.s2",2,"passive");var other=Skill("enemy2.s2",2,"passive");
        var effects=new List<BattleCatalogData.EffectRow>{E(attack.id,1,"impact","damage"),E(phantom.id,1,"battle_start","apply_status","self",status:"Phantom",turns:1)};
        if(stealthAlly)effects.Add(E(other.id,1,"battle_start","apply_status","self",status:"Stealth",turns:2));
        else effects.Add(E(other.id,1,"passive","passive_critical_chance","self",1));
        var match=Match(Data(new[]{attack,phantom,other},effects.ToArray()));
        var state=match.Snapshot;
        var result=match.Submit(new BattleSkillCommand(state.BattleId,state.RulesVersion,1,"blocked","hero",attack.id,"enemy1"));
        Assert.Equal(stealthAlly ? BattleCommandStatus.Accepted : BattleCommandStatus.InvalidAction,result.Status);
    }

    [Fact]
    public void BurnCanOverrideBothAttackCoefficientAndPowerWithoutChangingNormalPower()
    {
        var attack=Skill("hero.s1",1,"one_enemy",damage:true);attack.powerBp=9000;attack.soulBurnKind="increase_damage";attack.soulBurnCost=20;attack.burnAttackRateBp=25000;
        var data=Data(new[]{attack},new[]{E(attack.id,1,"impact","damage"),E(attack.id,2,"impact","burn_power_override","self",10000)});
        var normal=Assert.Single(Use(Match(data),attack.id,"enemy1").Events,e=>e.Kind==BattleFlowEventKind.Damage);
        var burnt=Assert.Single(Use(Match(data),attack.id,"enemy1",true).Events,e=>e.Kind==BattleFlowEventKind.Damage);
        Assert.Equal(EpicSevenCombatMath.Damage(1000,300,10000,10000,9000,0,0,0,normal.HitKind,15000),normal.Amount);
        Assert.Equal(EpicSevenCombatMath.Damage(1000,300,10000,25000,10000,0,0,0,burnt.HitKind,15000),burnt.Amount);
    }

    [Theory]
    [InlineData(700)] [InlineData(1000)]
    public void ActualDeathGrowsBothAttackAndDefenseBeforeAFollowingAction(int rate)
    {
        var attack=Skill("hero.s1",1,"one_enemy",damage:true);
        var passive=Skill("hero.s2",2,"passive");
        var data=Data(new[]{attack,passive},new[]{E(attack.id,1,"impact","damage"),E(passive.id,1,"after_unit_defeated","death_growth","self",rate,turns:5)});
        var match=Match(data,enemyHealth:1);
        var killed=Use(match,attack.id,"enemy1");
        var growth=Assert.Single(killed.Snapshot.GetUnit("hero").Statuses,s=>s.Kind.ToString()=="DeathGrowth");
        Assert.Equal(rate,growth.Strength);
        var follow=Assert.Single(Use(match,attack.id,"enemy2").Events,e=>e.Kind==BattleFlowEventKind.Damage);
        int expected=EpicSevenCombatMath.Damage(1000*(1+rate/10000m),300,10000,10000,10000,0,0,0,follow.HitKind,15000);
        Assert.Equal(expected,follow.Amount);
    }

        [Fact]
    public void AreaSkillWithOnlyOneLivingTargetUsesTheConfirmedSingleDeathPath()
    {
        var attack=Skill("hero.s1",1,"all_enemies",damage:true);var passive=Skill("hero.s2",2,"passive");
        var data=Data(new[]{attack,passive},new[]{E(attack.id,1,"impact","damage"),E(passive.id,1,"after_unit_defeated","death_growth","self",700,turns:5)});
        var result=Use(Match(data,enemyHealth:1,deadSecondEnemy:true),attack.id);
        Assert.Equal(700,result.Snapshot.GetUnit("hero").Statuses.Single(s=>s.Kind==BattleStatusKind.DeathGrowth).Strength);
    }

    [Fact]
    public void UnhealableDoesNotBlockBalanceAndOnlyBlocksTheSeparateHeal()
    {
        var skill=Skill("hero.s3",3,"one_ally");skill.soulBurnKind="ignore_resistance";skill.soulBurnCost=1;
        var data=Data(new[]{skill},new[]{E(skill.id,1,"impact","apply_status","self",status:"Unhealable",turns:2),E(skill.id,2,"impact","balance_health"),E(skill.id,3,"impact","heal_target_health","self",1500)});
        var result=Use(Match(data,health:1000,allyHealth:16000),skill.id,"ally",true);
        Assert.Equal(8000,result.Snapshot.GetUnit("hero").CurrentHealth);
        Assert.Equal(7000,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.HealthBalanced).Amount);
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.EffectRejected && e.EffectRejection==BattleEffectRejection.HealingPrevented);
        Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.Healing);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void SameAttackDeathGrowthAppliesAfterAllDamageForOffenseAndDefense(bool defensiveHolder)
    {
        var attack=Skill("hero.s1",1,"all_enemies",damage:true);
        var passive=Skill(defensiveHolder?"enemy2.s2":"hero.s2",2,"passive");
        var data=Data(new[]{attack,passive},new[]{E(attack.id,1,"impact","damage"),E(passive.id,1,"after_unit_defeated","death_growth","self",700,turns:5)});
        var result=Use(Match(data,enemyHealth:1),attack.id);
        var growth=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied && e.Status?.Kind==BattleStatusKind.DeathGrowth);
        var second=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="enemy2");
        Assert.Equal(EpicSevenCombatMath.Damage(1000,300,10000,10000,10000,0,0,0,second.HitKind,15000),second.Amount);
        Assert.True(second.Sequence<growth.Sequence);
        Assert.Equal(700,result.Snapshot.GetUnit(defensiveHolder?"enemy2":"hero").GetStatus(BattleStatusKind.DeathGrowth).Strength);
    }

    private static BattleCatalogData.SkillRow Skill(string id,int slot,string target,bool damage=false)=>new(){id=id,heroId=id.Split('.')[0],slot=slot,target=target,
        soulBurnKind="none",attackRateBp=damage?10000:null,powerBp=damage?10000:null};
    private static BattleCatalogData.EffectRow E(string id,int order,string phase,string op,string who="targets",int value=0,string status="none",int turns=0)=>
        new(){id=id+"."+order,skillId=id,order=order,phase=phase,operation=op,recipient=who,value=value,status=status,turns=turns,chanceBp=10000,condition="none",chanceBonusStatus="none"};
    private static BattleCatalogData Data(BattleCatalogData.SkillRow[] skills,BattleCatalogData.EffectRow[] effects)=>
        new(){schemaVersion=2,skills=skills,effects=effects,enhancements=Array.Empty<BattleCatalogData.EnhancementRow>()};
    private static BattleMatch Match(BattleCatalogData data,int health=10000,int allyHealth=20000,int allySpeed=1,int enemyHealth=5000000,bool deadSecondEnemy=false)
    {
        BattleUnit Unit(string id,BattleSide side,int slot,int hp,int speed)
        {
            var ids=data.skills.Where(s=>s.heroId==id).OrderBy(s=>s.slot).Select(s=>s.id).ToArray();
            if(ids.Length==0)ids=new[]{"hero.s1"};
            return BattleUnit.CreateMonster(id,new MonsterDefinition(id,id,BattleElement.Dark,new BattleUnitForm("normal",id,ids)),new BattleSlot(side,slot),60,MonsterRank.Normal,new BattleStats(1000,hp,300,speed,0,15000));
        }
        var hero=Unit("hero",BattleSide.Ally,1,10000,500);hero.ApplyDamage(10000-health);
        var ally=Unit("ally",BattleSide.Ally,2,20000,allySpeed);ally.ApplyDamage(20000-allyHealth);
        var second=Unit("enemy2",BattleSide.Enemy,2,5000000,1);if(deadSecondEnemy)second.ApplyDamage(second.CurrentHealth);
        return new BattleMatch("primitives",BattlePreviewFactory.RulesVersion,17,new BattleFormation(new[]{hero,ally,Unit("enemy1",BattleSide.Enemy,1,enemyHealth,1),second}),
            new BattleSkillResolver(data,randomDualChanceBp:0),new BattleFlowRules(openingReadinessMaxBp:0,initialAllySoul:50));
    }
    private static BattleCommandResult Use(BattleMatch match,string skill,string? target=null,bool burn=false)
    {
        var s=match.Snapshot;var n=s.LastCommandSequence+1;
        var result=match.Submit(new BattleSkillCommand(s.BattleId,s.RulesVersion,n,"p"+n,s.CurrentActorId,skill,target,burn));
        Assert.Equal(BattleCommandStatus.Accepted,result.Status);return result;
    }
}
