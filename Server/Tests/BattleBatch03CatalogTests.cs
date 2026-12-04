using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch03CatalogTests
{
    private static readonly string[] Heroes={"c3001","c3002","c3003","c3004","c3005","c3011","c3012","c3013","c3014","c3015"};
    public static IEnumerable<object[]> PublicSlots()=>Heroes.SelectMany(h=>Enumerable.Range(1,3).Select(s=>new object[]{h,s}));

    [Fact]
    public void ProductionCatalogAddsTenOrdinaryHeroesThirtyPublicSkillsAndTwoInternalFollowups()
    {
        var data=BattleBatch02Tests.Catalog();
        string[] original100 = ["c1001","c1002","c1003","c1004","c1005","c1006","c1007","c1008","c1009","c1010","c1011","c1012","c1062","c1013","c1014","c1015","c1016","c1017","c1018","c1019","c1020","c1021","c1022","c1023","c1024","c1027","c1028","c1029","c1030","c1031","c1032","c1033","c1034","c1035","c1036","c1037","c1038","c1039","c1040","c1042","c1043","c1044","c1046","c1047","c1048","c1049","c1050","c1053","c1054","c1055","c1060","c1065","c1066","c1067","c1069","c1070","c1071","c1072","c1073","c1074","c1076","c1079","c1080","c1081","c1082","c1083","c1085","c1086","c1087","c1088","c2022","c2003","c2004","c2005","c2006","c2007","c2008","c2011","c2012","c2013","c2017","c2018","c2020","c2031","c2032","c2033","c2035","c2037","c2047","c2050","c3001","c3002","c3003","c3004","c3005","c3011","c3012","c3013","c3014","c3015"];
        Assert.Equal(original100,data.heroes.Take(original100.Length).Select(h=>h.id));
        Assert.Equal(300,data.skills.Count(s=>original100.Contains(s.heroId) && !s.hidden));
        Assert.Equal(new[]{"c3012.s4","c3015.s4"},data.skills.Where(s=>Heroes.Contains(s.heroId) && s.hidden).Select(s=>s.id).Order().ToArray());
        foreach(var hero in Heroes)
        {
            Assert.Equal("standard",Assert.Single(data.heroes,h=>h.id==hero).variant);
            Assert.Equal(new[]{1,2,3},data.skills.Where(s=>s.heroId==hero && !s.hidden).Select(s=>s.slot).Order().ToArray());
            Assert.Equal(15,data.enhancements.Count(s=>s.skillId.StartsWith(hero+".",StringComparison.Ordinal)));
            Assert.Equal(6,data.awakeningSteps.Count(s=>s.heroId==hero));
        }
        Assert.NotEqual(data.heroes.Single(h=>h.id=="c3011").growthPresetId,data.heroes.Single(h=>h.id=="c3014").growthPresetId);
        Assert.Equal(data.heroes.Single(h=>h.id=="c3012").growthPresetId,data.heroes.Single(h=>h.id=="c3013").growthPresetId);
    }

    [Theory]
    [MemberData(nameof(PublicSlots))]
    public void AllThirtySlotsResolveTheirRealProgramsOrRejectPassiveCommands(string hero,int slot)
    {
        var match=Encounter(hero);
        string skill=hero+".s"+slot;
        var data=BattleBatch02Tests.Catalog();var row=Assert.Single(data.skills,s=>s.id==skill);
        var result=Submit(match,skill,row.target=="one_enemy"?"enemy-1":null);
        if(row.target=="passive")Assert.Equal(BattleCommandStatus.InvalidAction,result.Status);
        else
        {
            Assert.Equal(BattleCommandStatus.Accepted,result.Status);
            var primary=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Action && e.Origin==BattleActionOrigin.Primary);
            Assert.Equal(skill,primary.SkillId);
            if(row.target is "self" or "all_allies" || hero=="c3003" && slot==3)
                Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId=="ally-1");
        }
    }

    public static IEnumerable<object[]> DamageInputs()
    {
        // atk,pow,maxHP coefficient,DEF coefficient,speed ppm: independent fixed r4262 literals.
        yield return new object[]{"c3001",1,10000,10000,0,0,0};yield return new object[]{"c3001",3,15000,8500,0,0,0};
        yield return new object[]{"c3002",1,8000,10000,250,0,0};yield return new object[]{"c3002",3,15000,9500,500,0,0};
        yield return new object[]{"c3003",1,5000,9000,0,7000,0};
        yield return new object[]{"c3004",1,7000,9500,500,0,0};yield return new object[]{"c3004",3,7000,9500,1500,0,0};
        yield return new object[]{"c3005",1,7000,10000,0,5000,0};yield return new object[]{"c3005",3,13000,9500,0,7000,0};
        yield return new object[]{"c3011",1,10000,10000,0,0,0};yield return new object[]{"c3012",1,10000,10000,0,0,0};
        yield return new object[]{"c3012",2,10000,10000,0,0,0};yield return new object[]{"c3012",3,15000,9000,0,0,0};
        yield return new object[]{"c3013",1,9000,10000,0,0,750};yield return new object[]{"c3013",2,16000,10000,0,0,1500};
        yield return new object[]{"c3014",1,9000,10000,0,0,750};yield return new object[]{"c3014",3,18000,8500,0,0,1500};
        yield return new object[]{"c3015",1,10000,9500,0,0,0};yield return new object[]{"c3015",3,8000,8000,0,0,0};
    }

    [Theory]
    [MemberData(nameof(DamageInputs))]
    public void NativeAttackCoefficientsUseSnapshotStatsThroughOrdinarySubmit(string hero,int slot,int attack,int power,int health,int defense,int speed)
    {
        var match=Encounter(hero);var before=match.Snapshot;
        var actor=before.GetUnit("ally-1");var target=before.GetUnit("enemy-1");
        var result=Use(match,hero+".s"+slot,hero=="c3015" && slot==3?null:"enemy-1");
        var hit=result.Events.First(e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId==actor.InstanceId && e.HitKind!=BattleHitKind.None);
        int expected=EpicSevenCombatMath.Damage(actor.Stats.Attack,target.Stats.Defense,actor.MaximumHealth,attack,power,health,0,
            EpicSevenCombatMath.ElementRelation(actor.Element,target.Element),hit.HitKind,actor.Stats.CritDamageBp,
            additionalBaseDamage:actor.Stats.Defense*defense/10000m,damageMultiplier:1+actor.Stats.Speed*speed/1000000m);
        Assert.Equal(expected,hit.Amount);
    }

    internal static BattleMatch Encounter(string hero,int awakening=3,int rank=0,ulong seed=17,bool prepare=false,int spendBp=0,bool forceCritical=false,bool enemyFirst=false,int enemyAttackCoefficientMilli=10000,bool coolingThird=false,int enemyHealthCoefficientMilli=100000000)
    {
        var data=BattleBatch02Tests.Catalog();
        var source=Assert.Single(data.heroes,h=>h.id==hero);
        var preset=Assert.Single(data.growthPresets,p=>p.id==source.growthPresetId);
        var heroPreset=new BattleCatalogData.GrowthRow{id="b03-fixture-hero",nativeStars=3,attackCoefficientMilli=preset.attackCoefficientMilli,
            healthCoefficientMilli=preset.healthCoefficientMilli,defenseCoefficientMilli=preset.defenseCoefficientMilli,speedMilli=enemyFirst?499000:500000};
        source.growthPresetId=heroPreset.id;
        var defender=Assert.Single(data.heroes,h=>h.id=="c1001");
        var enemyPreset=new BattleCatalogData.GrowthRow{id="b03-fixture-enemy",nativeStars=3,attackCoefficientMilli=enemyAttackCoefficientMilli,healthCoefficientMilli=enemyHealthCoefficientMilli,defenseCoefficientMilli=60000,speedMilli=enemyFirst?1000000:1000};
        defender.growthPresetId=enemyPreset.id;data.growthPresets=data.growthPresets.Concat(new[]{heroPreset,enemyPreset}).ToArray();
        if(coolingThird)
        {
            string third=hero+".s3";
            data.effects=data.effects.Append(new BattleCatalogData.EffectRow{id=third+".fixture.cooling",skillId=third,
                order=1+data.effects.Count(e=>e.skillId==third),phase="battle_start",operation="opening_max_cooldown",recipient="self",status="none",chanceBp=10000,condition="none"}).ToArray();
        }
        if(forceCritical) Assert.Single(data.skills,s=>s.id==hero+".s1").alwaysCritical=true;
        if(prepare)
        {
            string id=hero+".fixture.prepare";
            data.skills=data.skills.Append(new BattleCatalogData.SkillRow{id=id,heroId=hero,slot=5,target="self",soulBurnKind="none"}).ToArray();
            data.effects=data.effects.Concat(new[]{new BattleCatalogData.EffectRow{id=id+".1",skillId=id,order=1,phase="impact",operation="grant_soul",recipient="self",status="none",chanceBp=10000,value=50,condition="none"},
                new BattleCatalogData.EffectRow{id=id+".2",skillId=id,order=2,phase="impact",operation="spend_current_health",recipient="self",status="none",chanceBp=10000,value=spendBp,condition="none"},
                new BattleCatalogData.EffectRow{id=id+".3",skillId=id,order=3,phase="after_attack",operation="grant_extra_turn",recipient="self",status="none",chanceBp=10000,condition="none"}}).ToArray();
        }
        var ranks=data.skills.Where(s=>s.heroId==hero && !s.hidden && s.slot<=3).ToDictionary(s=>s.id,s=>Math.Min(rank,data.enhancements.Count(e=>e.skillId==s.id)));
        var owner=new BattleOwnedHero(hero,60,6,awakening,null,0,null,ranks);
        var match=BattlePreviewFactory.CreateOwnedDuel("batch03-catalog",seed,data,new[]{owner},new[]{new BattleOwnedHero("c1001",60,6,0)});
        Assert.Equal(enemyFirst?"enemy-1":"ally-1",match.Snapshot.CurrentActorId);
        if(prepare)Use(match,hero+".fixture.prepare");
        return match;
    }

    internal static BattleCommandResult Submit(BattleMatch match,string skill,string? target=null,bool burn=false)
    {
        var snapshot=match.Snapshot;ulong next=snapshot.LastCommandSequence+1;
        return match.Submit(new BattleSkillCommand(snapshot.BattleId,snapshot.RulesVersion,next,"b03-catalog-"+next,snapshot.CurrentActorId,skill,target!,burn));
    }
    internal static BattleCommandResult Use(BattleMatch match,string skill,string? target=null,bool burn=false)
    {
        var result=Submit(match,skill,target,burn);Assert.Equal(BattleCommandStatus.Accepted,result.Status);return result;
    }
}
