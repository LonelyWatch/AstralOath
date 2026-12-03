using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleRelease71Tests
{
    [Theory]
    [InlineData("c2022")][InlineData("c2003")][InlineData("c2004")][InlineData("c2005")][InlineData("c2006")]
    [InlineData("c2007")][InlineData("c2008")][InlineData("c2011")][InlineData("c2012")][InlineData("c2013")]
    public void BatchHeroesHaveThreePlayableSlotsAndSourceEffects(string id)
    {
        using var stream=typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        var data=JsonSerializer.Deserialize<BattleCatalogData>(stream,new JsonSerializerOptions {IncludeFields=true})!;
        Assert.Contains(data.heroes,h=>h.id==id);
        var skills=data.skills.Where(s=>s.heroId==id).OrderBy(s=>s.slot).ToArray();
        Assert.Equal(new[]{1,2,3},skills.Select(s=>s.slot));
        foreach(var skill in skills) Assert.Contains(data.effects,e=>e.skillId==skill.id);
    }

    [Theory]
    [InlineData("c2022")][InlineData("c2003")][InlineData("c2004")][InlineData("c2005")][InlineData("c2006")]
    [InlineData("c2007")][InlineData("c2008")][InlineData("c2011")][InlineData("c2012")][InlineData("c2013")]
    public void AllActiveSkillsSettleThroughTheAuthoritativeCommandEntry(string hero)
    {
        foreach (var skill in Catalog().skills.Where(s=>s.heroId==hero && s.target!="passive"))
        {
            var match=Encounter(hero);
            while(match.Snapshot.GetUnit("hero").GetCooldown(skill.id)>0) Use(match,hero+".s1","enemy1");
            string? target=skill.target=="one_enemy" || skill.target=="two_enemies" ? "enemy1" : skill.target=="one_ally" ? "ally" : null;
            var result=Use(match,skill.id,target);
            Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.Action && !string.IsNullOrEmpty(e.PresentationId));
        }
    }

    [Fact]
    public void WandererSilkGetsALevelScaledBarrierAndSuppressesOneTargetsReadiness()
    {
        var result=Use(Encounter("c2004"),"c2004.s3","enemy1",burn:true);
        Assert.Equal(4500,result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Barrier).Strength);
        Assert.NotNull(result.Snapshot.GetUnit("enemy1").GetStatus(BattleStatusKind.Silence));
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.TargetId=="enemy1" && e.Amount==0);
    }

    [Fact]
    public void ArbiterVildredUsesTheFullFocusGraphAndSpendsAllFocusOnlyWhenFull()
    {
        var match=Encounter("c2007");
        var low=Use(match,"c2007.s3");
        Assert.Contains(low.Events,e=>e.Kind==BattleFlowEventKind.Action && e.PresentationId=="c_wilderd_m_skill_02");
        Assert.Equal(3,low.Snapshot.GetUnit("hero").Resource.Amount);
        Use(match,"c2007.s1","enemy1");
        Use(match,"c2007.s1","enemy1");
        Assert.Equal(0,match.Snapshot.GetUnit("hero").GetCooldown("c2007.s3"));
        var full=Use(match,"c2007.s3");
        Assert.Contains(full.Events,e=>e.Kind==BattleFlowEventKind.Action && e.PresentationId=="c_wilderd_m_skill_03");
        Assert.Equal(0,full.Snapshot.GetUnit("hero").Resource.Amount);
    }

    [Theory]
    [InlineData(0,7000)][InlineData(3,10000)]
    public void ArbiterVildredRevivesAtTheSourceRankAndGainsFullFocus(int rank,int healBp)
    {
        var match=Encounter("c2007",incoming:true,lethalIncoming:true,rank:rank);
        var result=Use(match,"probe.s1","hero");
        var actor=result.Snapshot.GetUnit("hero");
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.UnitRevived && e.TargetId=="hero");
        Assert.Equal((int)Math.Round(actor.MaximumHealth*healBp/10000m,MidpointRounding.AwayFromZero),actor.CurrentHealth);
        Assert.Equal(5,actor.Resource.Amount);
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.TargetId=="hero" && e.Amount>=10000);
    }

    [Theory]
    [InlineData(2,false)][InlineData(3,true)]
    public void CrimsonArminGrantsAwakenedInvincibilityAndSoulBurnReducesCooldown(int awakening,bool invincible)
    {
        var result=Use(Encounter("c2008",awakening),"c2008.s3",burn:true);
        Assert.NotNull(result.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.Immunity));
        Assert.Equal(invincible,result.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.Invincible)!=null);
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.CooldownChanged && e.SkillId=="c2008.s3" && e.Amount==4);
        Assert.Equal(3,result.Snapshot.GetUnit("hero").GetCooldown("c2008.s3"));
    }

    [Fact]
    public void BloodBladeKarinPaysCurrentHealthBeforeDamageAndStartsImmortal()
    {
        var match=Encounter("c2011");
        int health=match.Snapshot.GetUnit("hero").CurrentHealth;
        Assert.NotNull(match.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Immortality));
        var result=Use(match,"c2011.s3");
        Assert.Equal(health-(int)Math.Round(health*.2m,MidpointRounding.AwayFromZero),result.Snapshot.GetUnit("hero").CurrentHealth);
        Assert.NotNull(result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp));
    }

    [Fact]
    public void DarkCorvusOpensOnCooldownAndHisBurnAddsHealthScaling()
    {
        int Damage(bool burn)
        {
            var match=Encounter("c2012");
            Assert.Equal(8,match.Snapshot.GetUnit("hero").GetCooldown("c2012.s3"));
            while(match.Snapshot.GetUnit("hero").GetCooldown("c2012.s3")>0) Use(match,"c2012.s1","enemy1");
            var result=Use(match,"c2012.s3","enemy1",burn);
            var damage=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="enemy1");
            Assert.NotEqual(BattleHitKind.Critical,damage.HitKind);
            Assert.NotEqual(BattleHitKind.Crushing,damage.HitKind);
            return damage.Amount;
        }
        Assert.True(Damage(true)>Damage(false));
    }

    [Fact]
    public void DestinaStartsWithUndispellableThreeTurnSpiritBlessing()
    {
        var actor=Encounter("c2022").Snapshot.GetUnit("hero");
        var blessing=actor.GetStatus(BattleStatusKind.SpiritBlessing);
        Assert.NotNull(blessing);
        Assert.Equal(3,blessing.RemainingTurns);
        Assert.Equal(6000,blessing.Strength);
    }


    [Fact]
    public void BloodBladeKarinsLostHealthBonusesAffectDamageAndTheTurnClock()
    {
        var full=Encounter("c2011",incoming:true,incomingSpeed:130);
        var wounded=Encounter("c2011",incoming:true,incomingSpeed:130,halfHealth:true);
        Assert.Equal("enemy1",full.Snapshot.CurrentActorId);
        Assert.Equal("hero",wounded.Snapshot.CurrentActorId);
        int Damage(bool half)
        {
            var match=Encounter("c2011",halfHealth:half);
            return Use(match,"c2011.s1","enemy1").Events.Single(e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="enemy1").Amount;
        }
        Assert.True(Damage(true)>Damage(false));
    }

    [Theory]
    [InlineData(10000,10000,0,2400)]
    [InlineData(10000,5000,0,3600)]
    [InlineData(5100,5000,0,3000)]
    [InlineData(5100,2500,0,3300)]
    [InlineData(5100,1,0,3620)]
    [InlineData(5100,5000,5,3300)]
    [InlineData(5100,1,5,4220)]
    public void MissingHealthSpeedUsesBasisPointsInTheReadinessClock(int bonusBp,int health,int rank,int readiness)
    {
        var data=Catalog();
        data.effects.Single(e=>e.skillId=="c2011.s2" && e.operation=="missing_health_stats").value=bonusBp;
        var form=new BattleUnitForm("normal","c2011",new[]{"c2011.s1","c2011.s2","c2011.s3"});
        var unit=BattleUnit.CreateMonster("hero",new MonsterDefinition("c2011","c2011",BattleElement.Dark,form),
            new BattleSlot(BattleSide.Ally,1),60,MonsterRank.Normal,new BattleStats(1000,10000,500,120));
        unit.ApplyDamage(10000-health);
        var enemy=BattleUnit.CreateMonster("enemy",new MonsterDefinition("enemy","enemy",BattleElement.Fire,
            new BattleUnitForm("normal","enemy",new[]{"c1001.s1"})),new BattleSlot(BattleSide.Enemy,1),60,
            MonsterRank.Normal,new BattleStats(1000,10000,500,500));
        var resolver=new BattleSkillResolver(data,enhancementRank:(_,skill)=>skill=="c2011.s2"?rank:0,randomDualChanceBp:0);
        var match=new BattleMatch("speed",BattlePreviewFactory.RulesVersion,17,new BattleFormation(new[]{unit,enemy}),
            resolver,new BattleFlowRules(openingReadinessMaxBp:0));
        // The 500-speed enemy advances exactly 20 ticks. A 120-speed unit at half health
        // with a 10000bp passive has speed 180 and gains 3600 readiness, not an extra lap.
        Assert.Equal(readiness,match.Snapshot.GetUnit("hero").ReadinessBp);
        Assert.Equal(10000,match.Snapshot.GetUnit("enemy").ReadinessBp);
        Assert.Equal("enemy",match.Snapshot.CurrentActorId);
    }
    [Fact]
    public void BloodBladeKarinsHealthCostBypassesInvincibility()
    {
        var match=Encounter("c2011",actorOpeningStatus:"Invincible");
        var result=Use(match,"c2011.s3");
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.HealthSpent && e.TargetId=="hero" && e.Amount>0);
        Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="hero");
        Assert.True(result.Snapshot.GetUnit("hero").CurrentHealth<result.Snapshot.GetUnit("hero").MaximumHealth);
    }

    [Fact]
    public void AssassinCartujasEvasionAndReadinessAreSeparateSourceAmounts()
    {
        int missed=0;
        for(ulong seed=1;seed<=40;seed++)
        {
            var normal=Use(Encounter("c2013",incoming:true,seed:seed),"probe.s1","hero");
            bool evaded=normal.Events.Any(e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="hero" && e.HitKind==BattleHitKind.Miss);
            Assert.Equal(evaded,normal.Events.Any(e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.TargetId=="hero"));
            if(!evaded) continue;
            missed++;
            var maxed=Use(Encounter("c2013",incoming:true,seed:seed,rank:5),"probe.s1","hero");
            int first=normal.Events.Single(e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.TargetId=="hero").Amount;
            int second=maxed.Events.Single(e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.TargetId=="hero").Amount;
            Assert.Equal(500,second-first);
        }
        Assert.InRange(missed,1,39);
    }


    [Theory]
    [InlineData(2,false)][InlineData(3,true)]
    public void WandererSilkAndAssassinCartujaGateTheirExtraDebuffsAtAwakening(int awakening,bool extra)
    {
        var silk=Use(Encounter("c2004",awakening),"c2004.s3","enemy1",burn:true);
        Assert.Equal(extra,silk.Snapshot.GetUnit("enemy1").GetStatus(BattleStatusKind.AttackDown)!=null);
        var cartuja=Use(Encounter("c2013",awakening),"c2013.s3","enemy1",burn:true);
        Assert.Equal(extra,cartuja.Snapshot.GetUnit("enemy1").GetStatus(BattleStatusKind.DefenseDown)!=null);
        Assert.NotNull(cartuja.Snapshot.GetUnit("enemy1").GetStatus(BattleStatusKind.Stun));
    }

    [Theory]
    [InlineData(2,false)][InlineData(3,true)]
    public void CelestialMercedesGrantsAttackOnlyAfterAwakening(int awakening,bool attackUp)
    {
        var result=Use(Encounter("c2005",awakening),"c2005.s3");
        Assert.Equal(attackUp,result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp)!=null);
    }

    [Theory]
    [InlineData(2,false)][InlineData(3,true)]
    public void BloodBladeKarinReplacesHerKillReadinessWithAnExtraTurnAfterAwakening(int awakening,bool extra)
    {
        var result=Use(Encounter("c2011",awakening,enemyHealth:new[]{1,500000}),"c2011.s3");
        Assert.Equal(extra,result.Events.Any(e=>e.Kind==BattleFlowEventKind.ExtraTurnGranted));
        Assert.Equal(!extra,result.Events.Any(e=>e.Kind==BattleFlowEventKind.ReadinessChanged && e.TargetId=="hero"));
    }

    [Theory]
    [InlineData(2,false)][InlineData(3,true)]
    public void DarkCorvusLifestealsOnlyAfterAwakening(int awakening,bool heals)
    {
        var match=Encounter("c2012",awakening,halfHealth:true);
        while(match.Snapshot.GetUnit("hero").GetCooldown("c2012.s3")>0) Use(match,"c2012.s1","enemy1");
        var result=Use(match,"c2012.s3","enemy1");
        Assert.Equal(heals,result.Events.Any(e=>e.Kind==BattleFlowEventKind.Healing && e.TargetId=="hero"));
    }


    [Theory]
    [InlineData("c2007")][InlineData("c2008")][InlineData("c2011")][InlineData("c2012")][InlineData("c2013")]
    public void ARegisteredPassiveGraphStillCannotBeCastAsAnActiveSkill(string hero)
    {
        var match=Encounter(hero);
        var state=match.Snapshot;
        var result=match.Submit(new BattleSkillCommand(state.BattleId,state.RulesVersion,1,"passive",state.CurrentActorId,hero+".s2",null));
        Assert.NotEqual(BattleCommandStatus.Accepted,result.Status);
        Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.Action);
    }


    [Theory]
    [InlineData("c2011")][InlineData("c2007")]
    public void KillingARevivingUnitStillTriggersTheAttackersKillEffect(string hero)
    {
        var result=Use(Encounter(hero,revivalEnemy:true),hero+".s3");
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.UnitRevived && e.TargetId=="enemy1");
        if(hero=="c2011") Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.ExtraTurnGranted);
        else Assert.Equal(0,result.Snapshot.GetUnit("hero").GetCooldown("c2007.s3"));
    }


    [Theory]
    [InlineData("fixed_damage")][InlineData("attacker_scaled_damage")]
    public void NonstandardDamageAlsoPreservesAKillBeforeSelfRevival(string operation)
    {
        var result=Use(Encounter("c2011",revivalEnemy:true,damageOperation:operation),"c2011.s3");
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.UnitRevived && e.TargetId=="enemy1");
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.ExtraTurnGranted);
    }


    [Theory]
    [InlineData(0,1)][InlineData(10000,2)]
    public void DarkCorvusReducesCooldownOnceForAHitAndAgainForACriticalHit(int critical,int reduction)
    {
        var match=Encounter("c2012",incoming:true,incomingCritical:critical,rank:3);
        int before=match.Snapshot.GetUnit("hero").GetCooldown("c2012.s3");
        var result=Use(match,"probe.s1","hero");
        Assert.Equal(before-reduction,result.Snapshot.GetUnit("hero").GetCooldown("c2012.s3"));
    }

    [Theory]
    [InlineData("Stun")][InlineData("Sleep")]
    public void DarkCorvusRejectsImmobilizingDebuffsBeforeResistance(string status)
    {
        var result=Use(Encounter("c2012",incoming:true,incomingStatus:status),"probe.s1","hero");
        Assert.DoesNotContain(result.Snapshot.GetUnit("hero").Statuses,e=>e.Kind.ToString()==status);
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.EffectRejected && e.StatusKind.ToString()==status && e.EffectRejection==BattleEffectRejection.Blocked);
    }

    private static BattleCatalogData Catalog()
    {
        using var stream=typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        return JsonSerializer.Deserialize<BattleCatalogData>(stream,new JsonSerializerOptions { IncludeFields=true })!;
    }

    private static BattleMatch Encounter(string kit, int awakening=3, ulong seed=17, bool incoming=false,
        bool guard=false, MonsterRank enemyRank=MonsterRank.Normal, int[]? enemyHealth=null, bool heroTarget=false,
        string? openingStatus=null, int enemyResistance=0, int rank=0, string? actorOpeningStatus=null, bool allyAttacksFirst=false,
        bool reduceIncoming=false, bool duplicateDamage=false, bool lethalIncoming=false, bool halfHealth=false, int incomingSpeed=500, bool revivalEnemy=false, string? damageOperation=null, int incomingCritical=0, string incomingStatus="Unhealable")
    {
        var data=Catalog();
        var ids=data.skills.Where(s=>s.heroId==kit).OrderBy(s=>s.slot).Select(s=>s.id).ToArray();
        Assert.NotEmpty(ids);
        var form=new BattleUnitForm("normal",kit,ids);
        var actor=BattleUnit.CreateHero("hero",new HeroDefinition(kit,kit,BattleElement.Fire,"warrior","lion",form,
            new HeroGrowthPreset("fixture",5,60000,300000,60000,120000),
            Enumerable.Range(1,6).Select(n=>new HeroAwakeningStep(n,0,0)),
            kit=="c2007" ? new BattleResourceDefinition(BattleResourceKind.Focus,5) : null),new BattleSlot(BattleSide.Ally,1),60,6,awakening);
        if(halfHealth) actor.ApplyDamage(actor.Stats.MaxHealth/2);
        const string basic="probe.s1";
        data.skills=data.skills.Append(new BattleCatalogData.SkillRow { id=basic,slot=1,target="one_enemy",attackRateBp=5000,powerBp=10000 }).ToArray();
        var rows=new List<BattleCatalogData.EffectRow>
        {
            new() { id=basic+".1",skillId=basic,order=1,phase="impact",operation="damage",recipient="targets",chanceBp=10000 }
        };
        if (actorOpeningStatus!=null)
        {
            var opener=ids[0];
            rows.Add(new() { id=opener+".fixture",skillId=opener,order=data.effects.Count(e=>e.skillId==opener)+1,
                phase="battle_start",operation="apply_status",recipient="self",status=actorOpeningStatus,chanceBp=10000,turns=4,value=2000 });
        }
        if (incoming)
        {
            rows.Add(new() { id=basic+".2",skillId=basic,order=2,phase="impact",operation="ignore_resistance",recipient="self",chanceBp=10000,value=1 });
            rows.Add(new() { id=basic+".3",skillId=basic,order=3,phase="after_hit",operation="apply_status",recipient="targets",
                status=incomingStatus,chanceBp=10000,turns=2 });
        }
        var defenderSkills=new List<string> { basic };
        if (duplicateDamage)
        {
            var first=data.effects.Single(e=>e.skillId==ids[0] && e.operation=="damage");
            foreach (var e in data.effects.Where(e=>e.skillId==ids[0] && e.order>first.order)) e.order++;
            rows.Add(new() { id=first.id+".repeat",skillId=ids[0],order=first.order+1,phase=first.phase,
                operation="damage",recipient="targets",chanceBp=10000 });
        }
        if (openingStatus!=null || reduceIncoming)
        {
            const string setup="probe.setup";
            defenderSkills.Add(setup);
            data.skills=data.skills.Append(new BattleCatalogData.SkillRow { id=setup,slot=2,target="passive" }).ToArray();
            if (openingStatus!=null)
                rows.Add(new() { id=setup+".1",skillId=setup,order=1,phase="battle_start",operation="apply_status",
                    recipient="self",status=openingStatus,turns=9,value=openingStatus=="Rupture"?1200:5000,chanceBp=10000 });
            if (reduceIncoming)
                rows.Add(new() { id=setup+".guard",skillId=setup,order=openingStatus==null?1:2,phase="damage_guard",
                    operation="damage_reduction",recipient="self",value=3000,chanceBp=10000 });
        }
        if(damageOperation!=null)
        {
            var replacement=data.effects.Single(e=>e.skillId==kit+".s3" && e.operation=="damage");
            replacement.operation=damageOperation;
            replacement.value=100;
        }
        data.effects=data.effects.Concat(rows).ToArray();
        BattleUnit Other(string id, BattleSide side, int slot, int hp)
        {
            var skills=side==BattleSide.Enemy && slot==1 ? defenderSkills.ToArray() : new[]{ basic };
            if (side==BattleSide.Enemy && slot==2 && guard) skills=new[]{"c1070.s1","c1070.s2","c1070.s3"};
            var otherForm=new BattleUnitForm("normal",id,skills);
            var position=new BattleSlot(side,slot);
            if (side==BattleSide.Enemy && slot==1 && revivalEnemy)
            {
                var reviveForm=new BattleUnitForm("normal","c2007",new[]{"c2007.s1","c2007.s2","c2007.s3"});
                var revived=BattleUnit.CreateHero(id,new HeroDefinition("c2007","c2007",BattleElement.Dark,"thief","leo",reviveForm,
                    new HeroGrowthPreset("defender",5,60000,900000,60000,1000),
                    Enumerable.Range(1,6).Select(n=>new HeroAwakeningStep(n,0,0)),new BattleResourceDefinition(BattleResourceKind.Focus,5)),position,60,6,6);
                revived.ApplyDamage(revived.Stats.MaxHealth-1);
                return revived;
            }
            if (side==BattleSide.Enemy && slot==1 && heroTarget)
                return BattleUnit.CreateHero(id,new HeroDefinition(id,id,BattleElement.Dark,"warrior","lion",otherForm,
                    new HeroGrowthPreset("defender",5,60000,900000,60000,1000),
                    Enumerable.Range(1,6).Select(n=>new HeroAwakeningStep(n,0,0,effectResistanceBp:n==1?enemyResistance:0))),position,60,6,6);
            return BattleUnit.CreateMonster(id,new MonsterDefinition(id,id,BattleElement.Dark,otherForm),
                position,60,enemyRank,new BattleStats(lethalIncoming ? 1000000 : 200,hp,300,
                    (incoming && side==BattleSide.Enemy && slot==1) ? incomingSpeed : (allyAttacksFirst && side==BattleSide.Ally) ? 500 : 1,incomingCritical));
        }
        var units=new List<BattleUnit> { actor,Other("ally",BattleSide.Ally,2,500000) };
        var health=enemyHealth??new[]{500000,500000};
        for (int i=0; i<health.Length; i++) units.Add(Other("enemy"+(i+1),BattleSide.Enemy,i+1,health[i]));
        var formation=new BattleFormation(units);
        return new BattleMatch("roster",BattlePreviewFactory.RulesVersion,seed,formation,
            new BattleSkillResolver(data,enhancementRank: (_,skill)=>Math.Min(rank,data.enhancements.Count(e=>e.skillId==skill)),
                randomDualChanceBp:0),new BattleFlowRules(initialAllySoul:50,openingReadinessMaxBp:0));
    }

    private static BattleCommandResult Use(BattleMatch match,string skill,string? target=null,bool burn=false)
    {
        var state=match.Snapshot;
        var seq=state.LastCommandSequence+1;
        var result=match.Submit(new BattleSkillCommand(state.BattleId,state.RulesVersion,seq,"cmd"+seq,state.CurrentActorId,skill,target,burn));
        Assert.Equal(BattleCommandStatus.Accepted,result.Status);
        return result;
    }
}
