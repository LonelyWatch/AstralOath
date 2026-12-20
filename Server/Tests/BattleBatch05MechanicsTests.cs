using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch05PrimitivesTests;
public sealed class BattleBatch05MechanicsTests
{
    [Theory][InlineData(4500,0,8100)][InlineData(4500,4000,9540)][InlineData(5000,0,6800)]
    public void HazelBothHealingBonusesUseHealthBeforeFirstComponent(int initial,int enhancement,int expected)
    {
        var skill=S("hero.s1",1,"one_ally");
        var effects=new[]{E(skill.id,1,"impact","heal_target_health","targets",1500),E(skill.id,2,"impact","heal_caster_attack","targets",3000),
            E(skill.id,3,"impact","heal_target_health","targets",1500),E(skill.id,4,"impact","heal_caster_attack","targets",3000)};
        effects[2].condition=effects[3].condition="recipient_started_below_half";
        var data=D([skill],effects);
        if(enhancement>0)data.enhancements=[new(){skillId=skill.id,step=1,kind="healing_bp",value=enhancement}];
        var result=Use(M(data,heroHealth:initial,rank:enhancement>0?1:0),skill.id,"hero");
        Assert.Equal(expected,result.Snapshot.GetUnit("hero").CurrentHealth);
    }
    [Theory][InlineData(true,5700)][InlineData(false,5000)]
    public void MontmorancyRemembersDebuffBeforeCleanse(bool debuffed,int expected)
    {
        var skill=S("hero.s1",1,"self");var setup=S("hero.s2",2,"passive");
        var heal=E(skill.id,2,"impact","heal_target_health","targets",700);heal.condition="recipient_started_debuffed";
        var effects=new List<BattleCatalogData.EffectRow>{E(skill.id,1,"impact","cleanse","targets",1),heal};
        if(debuffed)effects.Add(E(setup.id,1,"battle_start","apply_status","self",5000,"AttackDown",2));
        var result=Use(M(D([skill,setup],effects.ToArray()),heroHealth:5000,seed:17),skill.id);
        Assert.Equal(expected,result.Snapshot.GetUnit("hero").CurrentHealth);
        Assert.Null(result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackDown));
    }
    [Theory][InlineData(0,0)][InlineData(1,900)][InlineData(2,1800)][InlineData(3,2700)]
    public void AdlayGainsReadinessForEachOtherAllyAttacked(int others,int expected)
    {
        var attack=S("enemy.s1",1,"all_enemies",true);var passive=S("hero.s2",2,"passive");
        var data=D([attack,passive],[E(attack.id,1,"impact","damage"),E(passive.id,1,"after_ally_damaged","readiness_other_ally_attacked","self",900)]);
        var match=Form(data,"enemy",others);int before=match.Snapshot.GetUnit("hero").ReadinessBp;
        var result=Use(match,attack.id,"hero");
        var changes=result.Events.Where(e=>e.Kind==BattleFlowEventKind.ReadinessChanged&&e.TargetId=="hero").ToArray();
        Assert.Equal(others,changes.Length);
        Assert.Equal(expected,changes.Length==0?0:changes.Last().Amount-before);
    }
    [Theory][InlineData(false,0)][InlineData(true,2000)]
    public void HuradoTriggersOnceForEnemyNonAttackCastRatherThanEveryEffect(bool nonAttack,int expected)
    {
        var cast=S("enemy.s1",1,nonAttack?"self":"one_enemy",!nonAttack);var passive=S("hero.s2",2,"passive");
        var data=D([cast,passive],nonAttack?[E(cast.id,1,"impact","heal_target_health","self",1000),E(cast.id,2,"impact","readiness","self",1),E(passive.id,1,"after_enemy_non_attack","readiness","self",2000)]
            :[E(cast.id,1,"impact","damage"),E(passive.id,1,"after_enemy_non_attack","readiness","self",2000)]);
        var match=Form(data,"enemy");int before=match.Snapshot.GetUnit("hero").ReadinessBp;
        var result=Use(match,cast.id,nonAttack?null:"hero");
        var changes=result.Events.Where(e=>e.Kind==BattleFlowEventKind.ReadinessChanged&&e.TargetId=="hero").ToArray();
        Assert.Equal(nonAttack?1:0,changes.Length);
        Assert.Equal(expected,changes.Length==0?0:changes.Last().Amount-before);
    }
    [Fact]
    public void HuradoKilledByAttackStillReducesThatAttacksEndLifesteal()
    {
        var skill=S("hero.s1",1,"one_enemy",true);var passive=S("enemy.s2",2,"passive");
        var data=D([skill,passive],[E(skill.id,1,"impact","damage"),E(skill.id,2,"after_attack","lifesteal","self",10000),E(passive.id,1,"passive","healing_received_reduction","enemies",3500)]);
        var result=Use(Form(data,"hero",heroHealth:1000,enemyHealth:500),skill.id,"enemy");
        var amount=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage&&e.TargetId=="enemy").Amount;
        Assert.True(amount > 500); // The hit exceeds remaining HP. Lifesteal still uses only the 500 HP lost.
        Assert.Equal(325,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Healing).Amount);
    }
    [Fact]
    public void HuradoAlsoTriggersForActualExtraNonAttackCast()
    {
        var cast=S("enemy.s1",1,"one_enemy",true);var extra=S("enemy.s3",3,"self");var passive=S("hero.s2",2,"passive");
        var data=D([cast,extra,passive],[E(cast.id,1,"impact","damage"),E(cast.id,2,"after_attack","trigger_skill","self",3),E(extra.id,1,"impact","heal_target_health","self",1000),E(passive.id,1,"after_enemy_non_attack","readiness","self",2000)]);
        var match=Form(data,"enemy");int before=match.Snapshot.GetUnit("hero").ReadinessBp;
        var result=Use(match,cast.id,"hero");
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.Action&&e.SkillId==extra.id&&e.Origin==BattleActionOrigin.ExtraAttack);
        Assert.Equal(2000,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.ReadinessChanged&&e.TargetId=="hero").Amount-before);
    }
    [Theory][InlineData(0,0)][InlineData(3,5)]
    public void AdlayAllyActualDeathReducesCooldownOnlyAfterAwakening(int awakening,int reduction)
    {
        var attack=S("enemy.s1",1,"one_enemy",true);var passive=S("hero.s2",2,"passive");var prepare=S("hero.s3",3,"self");prepare.cooldownTurns=5;
        var death=E(passive.id,1,"after_unit_defeated","reduce_cooldown_ally_death","self",5);death.condition="other_ally_defeated";
        var data=D([attack,passive,prepare],[E(attack.id,1,"impact","damage"),death,E(prepare.id,1,"battle_start","opening_max_cooldown","self"),E(prepare.id,2,"impact","readiness","self")]);
        var result=Use(Form(data,"enemy",1,allyHealth:1,awakening:awakening),attack.id,"ally1");
        Assert.Equal(5-reduction,result.Snapshot.GetUnit("hero").GetCooldown(prepare.id));
    }
    [Theory][InlineData(8000)][InlineData(10000)]
    public void JechtTurnStartCleanseHasOneProcRollAndRandomSingleDebuffedAlly(int chance)
    {
        var passive=S("hero.s2",2,"passive");var ally=S("ally1.s1",1,"self");var enemy=S("enemy.s1",1,"self");
        var proc=E(passive.id,1,"turn_start","cleanse_debuffed_ally_group","allies",1);proc.chanceBp=chance;
        var data=D([passive,ally,enemy],[proc,E(ally.id,1,"impact","readiness","self"),E(enemy.id,1,"impact","readiness","self")]);
        var initial=Form(data,"hero",1).Snapshot;
        var units=initial.Units.Select(u=>BattlePresentationWire.Unit(u.InstanceId,
            new BattleCatalogData.HeroRow{id=u.DefinitionId,nameKey=u.NameKey},u.Level,u.Element,u.Slot,u.Form,u.Stats,u.CurrentHealth,u.ReadinessBp,
            u.Cooldowns.ToDictionary(kv=>kv.Key,kv=>kv.Value),u.InstanceId is "hero" or "ally1"?
                [BattlePresentationWire.Status(BattleStatusKind.AttackDown,2,5000,"hero",1)]:[],0,0,0,false)).ToArray();
        var snapshot=BattlePresentationWire.Snapshot(initial.BattleId,initial.RulesVersion,0,0,1,"hero",BattleOutcome.InProgress,0,0,units);
        var targets=new HashSet<string>();bool sawFailedProc=false;
        var resolver=new BattleSkillResolver(data,randomDualChanceBp:0);
        var lifecycle=typeof(BattleSkillResolver).Assembly.GetType("AstralOath.Shared.Battle.IBattleLifecycleResolver")!.GetMethod("StartOfTurn")!;
        object Value(object change,string name)=>change.GetType().GetProperty(name,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(change)!;
        for(ulong seed=0;seed<40;seed++)
        {
            var random=new BattleRandom(seed);var expectedRandom=new BattleRandom(seed);
            bool activated=chance==10000||expectedRandom.NextUInt64()%10000<(ulong)chance;
            string? expectedTarget=activated?new[]{"hero","ally1"}[expectedRandom.NextUInt64()%2]:null;
            var changes=((System.Collections.IEnumerable)lifecycle.Invoke(resolver,[snapshot,"hero",random])!).Cast<object>();
            Assert.Equal(expectedRandom.NextUInt64(),random.NextUInt64());
            var removed=changes.Where(e=>(BattleFlowEventKind)Value(e,"Kind")==BattleFlowEventKind.StatusRemoved&&(BattleStatusKind?)Value(e,"Status")==BattleStatusKind.AttackDown).ToArray();
            Assert.Equal(activated?1:0,removed.Length);
            if(activated)Assert.Equal(expectedTarget,(string)Value(removed[0],"TargetId"));
            var emptyRandom=new BattleRandom(seed);var untouched=new BattleRandom(seed);
            var empty=((System.Collections.IEnumerable)lifecycle.Invoke(resolver,[initial,"hero",emptyRandom])!).Cast<object>().ToArray();
            Assert.Empty(empty);Assert.Equal(untouched.NextUInt64(),emptyRandom.NextUInt64());
            if(chance==10000)Assert.Single(removed);
            if(removed.Length==0)sawFailedProc=true;
            foreach(var e in removed){Assert.Contains((string)Value(e,"TargetId"),new[]{"hero","ally1"});targets.Add((string)Value(e,"TargetId"));}
        }
        Assert.Contains("hero",targets);Assert.Contains("ally1",targets);
        if(chance==8000)Assert.True(sawFailedProc);
    }
    [Theory][InlineData(0,5)][InlineData(3,4)]
    public void JechtActiveSkillAwakeningReducesItsInitialCooldown(int awakening,int expected)
    {
        var skill=S("hero.s3",3,"self");skill.cooldownTurns=5;
        var data=D([skill],[E(skill.id,1,"impact","awakened_cooldown_reduction","self",1),E(skill.id,2,"impact","readiness","self")]);
        var result=Use(Form(data,"hero",awakening:awakening),skill.id);
        Assert.Equal(expected,result.Events.First(e=>e.Kind==BattleFlowEventKind.CooldownChanged&&e.SkillId==skill.id).Amount);
    }
    [Fact]
    public void NestedNonAttackCastRestoresOuterPrecastHealthFacts()
    {
        var main=S("hero.s1",1,"self");var extra=S("hero.s3",3,"self");
        var nested=E(extra.id,1,"impact","heal_target_health","self",1000);nested.condition="recipient_started_below_half";
        var second=E(main.id,3,"after_attack","heal_target_health","self",1000);second.condition="recipient_started_below_half";
        var data=D([main,extra],[E(main.id,1,"impact","heal_target_health","self",1000),E(main.id,2,"after_attack","trigger_skill","self",3),second,nested]);
        var result=Use(Form(data,"hero",heroHealth:4500),main.id);
        Assert.Equal(6500,result.Snapshot.GetUnit("hero").CurrentHealth);
        Assert.Equal(2,result.Events.Count(e=>e.Kind==BattleFlowEventKind.Healing&&e.TargetId=="hero"));
    }
    [Fact]
    public void HighestHealingAuraWinsRatherThanStackingAcrossHolders()
    {
        var heal=S("hero.s1",1,"self");var first=S("enemy.s2",2,"passive");var second=S("reserve.s2",2,"passive");
        var data=D([heal,first,second],[E(heal.id,1,"impact","heal_target_health","self",1000),E(first.id,1,"passive","healing_received_reduction","enemies",3500),E(second.id,1,"passive","healing_received_reduction","enemies",5000)]);
        var result=Use(Form(data,"hero",heroHealth:5000),heal.id);
        Assert.Equal(500,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Healing).Amount);
    }
    [Fact]
    public void NestedCastSamplesLivingAurasThenRestoresOuterAttackHealingSnapshot()
    {
        var main=S("hero.s1",1,"one_enemy",true);var extra=S("hero.s3",3,"self");var aura=S("enemy.s2",2,"passive");
        var data=D([main,extra,aura],[E(main.id,1,"impact","damage"),E(main.id,2,"after_attack","trigger_skill","self",3),E(main.id,3,"after_attack","lifesteal","self",10000),
            E(extra.id,1,"impact","heal_target_health","self",1000),E(aura.id,1,"passive","healing_received_reduction","enemies",3500)]);
        var result=Use(Form(data,"hero",heroHealth:1000,enemyHealth:500),main.id,"enemy");
        Assert.Equal(new[]{1000,325},result.Events.Where(e=>e.Kind==BattleFlowEventKind.Healing).Select(e=>e.Amount));
    }
    [Fact]
    public void AdlayReceivesActualDeathBeforeImmediateAllyRevival()
    {
        var attack=S("enemy.s1",1,"one_enemy",true);var passive=S("hero.s2",2,"passive");var prepare=S("hero.s3",3,"self");prepare.cooldownTurns=5;
        var revival=S("ally1.s2",2,"passive");revival.cooldownTurns=9;
        var death=E(passive.id,1,"after_unit_defeated","reduce_cooldown_ally_death","self",5);death.condition="other_ally_defeated";
        var data=D([attack,passive,prepare,revival],[E(attack.id,1,"impact","damage"),death,E(prepare.id,1,"battle_start","opening_max_cooldown","self"),E(prepare.id,2,"impact","readiness","self"),E(revival.id,1,"on_defeated","self_revive","self",5000)]);
        var result=Use(Form(data,"enemy",1,allyHealth:1,awakening:3),attack.id,"ally1");
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.UnitRevived&&e.TargetId=="ally1");
        Assert.Equal(0,result.Snapshot.GetUnit("hero").GetCooldown(prepare.id));
    }
    [Fact]
    public void CarrotAttackerBurnIsIndependentOfShieldGroupCooldownAndEnhancement()
    {
        var attack=S("enemy.s1",1,"one_enemy",true);var extra=S("enemy.s3",3,"one_enemy",true);var passive=S("hero.s2",2,"passive");passive.cooldownTurns=1;passive.casterAttackBarrierBp=6000;
        var data=D([attack,extra,passive],[E(attack.id,1,"impact","damage"),E(attack.id,2,"after_attack","trigger_skill","targets",3),E(extra.id,1,"impact","damage"),
            E(passive.id,1,"on_attacked_ready","apply_status","self",5000,"AttackUp",1),E(passive.id,2,"on_attacked_ready","apply_status","self",0,"Barrier",1),E(passive.id,3,"on_attacked","apply_status","attacker",7000,"Burn",1)]);
        var result=Use(Form(data,"enemy",seed:17),attack.id,"hero");
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied&&e.StatusKind==BattleStatusKind.Barrier);
        var burns=result.Events.Where(e=>e.Kind==BattleFlowEventKind.StatusApplied&&e.StatusKind==BattleStatusKind.Burn).ToArray();
        Assert.Equal(2,burns.Length+result.Events.Count(e=>e.Kind==BattleFlowEventKind.EffectRejected&&e.StatusKind==BattleStatusKind.Burn&&e.TargetId=="enemy"));Assert.NotEmpty(burns);Assert.All(burns,e=>{Assert.Equal("enemy",e.TargetId);Assert.Equal(1050,e.Status!.Strength);});
    }
    [Fact]
    public void CarrotDoesNotApplyOrRollAnAttackerBurnAfterReflectionHasKilledTheAttacker()
    {
        BattleCatalogData Data(bool burn)
        {
            var attack=S("enemy.s1",1,"one_enemy",true);attack.alwaysCritical=true;var passive=S("hero.s2",2,"passive");
            var effects=new List<BattleCatalogData.EffectRow>{E(attack.id,1,"impact","damage"),E(passive.id,1,"passive","reflect_on_critical","self",10000)};
            if(burn)effects.Add(E(passive.id,2,"on_attacked","apply_status","attacker",7000,"Burn",1));
            return D([attack,passive],effects.ToArray());
        }
        ulong Run(bool burn)
        {
            var data=Data(burn);var snapshot=Form(data,"enemy",enemyHealth:1).Snapshot;
            var context=(BattleActionContext)Activator.CreateInstance(typeof(BattleActionContext),System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic,null,[snapshot],null)!;
            var command=new BattleSkillCommand(snapshot.BattleId,snapshot.RulesVersion,1,"dead-attacker",snapshot.CurrentActorId,"enemy.s1","hero");
            var random=new BattleRandom(17);Assert.True(new BattleSkillResolver(data,randomDualChanceBp:0).TryResolve(context,command,random,out var resolution));
            object Value(object change,string name)=>change.GetType().GetProperty(name,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(change)!;
            Assert.DoesNotContain(resolution.Changes,c=>(BattleFlowEventKind)Value(c,"Kind")==BattleFlowEventKind.StatusApplied&&(BattleStatusKind?)Value(c,"Status")==BattleStatusKind.Burn);
            return random.NextUInt64();
        }
        Assert.Equal(Run(false),Run(true));
    }
    private static BattleMatch Form(BattleCatalogData data,string first,int others=0,int heroHealth=10000,int enemyHealth=10000,int allyHealth=10000,int? awakening=null,ulong seed=17)
    {
        BattleUnit U(string id,BattleSide side,int slot,int health)
        {
            var ids=data.skills.Where(s=>s.heroId==id).Select(s=>s.id).ToArray();if(ids.Length==0)ids=[data.skills[0].id];
            var form=new BattleUnitForm("normal",id,ids);BattleUnit unit;
            if(id=="hero"&&awakening.HasValue)unit=BattleUnit.CreateHero(id,new HeroDefinition(id,id,BattleElement.Dark,"warrior","aries",form,new HeroGrowthPreset("fixture",3,60000,900000,60000,1000),Enumerable.Range(1,6).Select(i=>new HeroAwakeningStep(i,0,0))),new BattleSlot(side,slot),60,6,awakening.Value);
            else unit=BattleUnit.CreateMonster(id,new MonsterDefinition(id,id,BattleElement.Dark,form),new BattleSlot(side,slot),60,MonsterRank.Normal,new BattleStats(1000,10000,300,id==first?501:1,0,15000));
            unit.ApplyDamage(unit.Stats.MaxHealth-Math.Min(health,unit.Stats.MaxHealth));return unit;
        }
        var units=new List<BattleUnit>{U("hero",BattleSide.Ally,1,heroHealth),U("enemy",BattleSide.Enemy,1,enemyHealth),U("reserve",BattleSide.Enemy,2,10000)};
        for(int i=1;i<=others;i++)units.Add(U("ally"+i,BattleSide.Ally,i+1,allyHealth));
        return new BattleMatch("b05-mechanics",BattlePreviewFactory.RulesVersion,seed,new BattleFormation(units),new BattleSkillResolver(data,randomDualChanceBp:0),new BattleFlowRules(openingReadinessMaxBp:0));
    }
}
