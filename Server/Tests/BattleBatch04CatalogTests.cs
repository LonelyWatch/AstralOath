using AstralOath.Shared.Battle;
using Xunit;

// Draft only: copied into the private test glob only after the Formal110 SDK handoff.
public sealed class BattleBatch04CatalogTests
{
    internal static readonly string[] Heroes=["c3021","c3022","c3023","c3024","c3025","c3031","c3032","c3033","c3034","c3035"];
    public static IEnumerable<object[]> PublicSlots()=>Heroes.SelectMany(h=>Enumerable.Range(1,3).Select(s=>new object[]{h,s}));

    [Fact]
    public void ThisBatchRetainsTenOrdinaryHeroesThreePublicSlotsAndTheirOwnGrowthRecords()
    {
        var data=BattleBatch02Tests.Catalog();
        foreach(string hero in Heroes)
        {
            Assert.Equal("standard",Assert.Single(data.heroes,h=>h.id==hero).variant);
            Assert.Equal(new[]{1,2,3},data.skills.Where(s=>s.heroId==hero && !s.hidden).Select(s=>s.slot).Order().ToArray());
            Assert.DoesNotContain(data.skills,s=>s.heroId==hero && s.hidden);
            Assert.Equal(15,data.enhancements.Count(s=>s.skillId.StartsWith(hero+".",StringComparison.Ordinal)));
            Assert.Equal(6,data.awakeningSteps.Count(s=>s.heroId==hero));
        }
        Assert.Equal(5,Heroes.Select(h=>data.heroes.Single(r=>r.id==h).growthPresetId).Distinct().Count());
        Assert.Equal(data.heroes.Single(h=>h.id=="c3022").growthPresetId,data.heroes.Single(h=>h.id=="c3031").growthPresetId);
        Assert.Equal(data.heroes.Single(h=>h.id=="c3023").growthPresetId,data.heroes.Single(h=>h.id=="c3033").growthPresetId);
        Assert.Equal(data.heroes.Single(h=>h.id=="c3024").growthPresetId,data.heroes.Single(h=>h.id=="c3032").growthPresetId);
        Assert.Equal(data.heroes.Single(h=>h.id=="c3024").growthPresetId,data.heroes.Single(h=>h.id=="c3034").growthPresetId);
        Assert.Equal(data.heroes.Single(h=>h.id=="c3025").growthPresetId,data.heroes.Single(h=>h.id=="c3035").growthPresetId);
    }

    [Theory]
    [MemberData(nameof(PublicSlots))]
    public void EveryNativePublicSlotSubmitsItsRealActionOrRejectsItsPassive(string hero,int slot)
    {
        var row=BattleBatch02Tests.Catalog().skills.Single(s=>s.id==hero+".s"+slot);
        var result=Submit(Encounter(hero),row.id,row.target=="one_enemy"?"enemy-1":null);
        if(row.target=="passive")
        {
            Assert.Equal(BattleCommandStatus.InvalidAction,result.Status);
            Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.Action);
        }
        else
        {
            Assert.Equal(BattleCommandStatus.Accepted,result.Status);
            var action=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Action && e.Origin==BattleActionOrigin.Primary);
            Assert.Equal(row.id,action.SkillId);Assert.Equal(row.presentationId,action.PresentationId);
            if(row.target is "self" or "all_allies")Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.Damage);
            else Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId=="ally-1");
            Assert.Equal(new[]{hero+".s1",hero+".s2",hero+".s3"},result.Snapshot.GetUnit("ally-1").Form.SkillIds);
        }
    }

    public static IEnumerable<object[]> DamageInputs()
    {
        // Independent r4262 literals: atk,pow,selfMaxHP,targetMaxHP,speed ppm,full damage enhancement.
        object[][] skills=[
            ["c3021",1,10000,10500,0,0,0,2500],["c3021",3,12000,9000,0,400,0,4000],
            ["c3022",1,10000,10000,0,0,0,3000],["c3022",2,15000,10500,0,0,0,2500],
            ["c3023",1,10000,10000,0,0,0,3000],["c3023",2,15500,9500,0,0,0,3500],
            ["c3024",1,10000,8500,0,0,0,4500],["c3024",3,22000,9500,0,0,0,3500],
            ["c3025",1,7000,9500,600,0,0,3500],["c3025",2,7000,9500,800,0,0,3500],["c3025",3,10000,9000,2000,0,0,4000],
            ["c3031",1,10000,10500,0,0,0,2500],["c3031",2,15000,10500,0,0,0,2500],["c3031",3,9000,10000,0,0,0,3000],
            ["c3032",1,10000,10000,0,0,0,3000],["c3032",3,18000,10000,0,0,0,3000],
            ["c3033",1,9000,10000,0,0,750,3000],["c3033",3,15000,10000,0,0,750,3000],
            ["c3034",1,10000,10000,0,0,0,3000],["c3034",3,9000,10000,0,0,0,3000],
            ["c3035",1,10000,9000,0,200,0,4000],["c3035",3,15000,9500,0,300,0,3500]];
        foreach(var skill in skills)foreach(int awakening in new[]{0,3})foreach(int rank in new[]{0,99})yield return skill.Concat(new object[]{awakening,rank}).ToArray();
    }

    [Theory]
    [MemberData(nameof(DamageInputs))]
    public void NativeDamageCoefficientsAwakeningAndFullEnhancementResolveThroughOwnedHeroCommands(string hero,int slot,int attack,int power,int health,int targetHealth,int speed,int maximumEnhancement,int awakening,int rank)
    {
        var match=Encounter(hero,awakening:awakening,rank:rank,enemyHealthCoefficientMilli:1000000);
        var actor=match.Snapshot.GetUnit("ally-1");var target=match.Snapshot.GetUnit("enemy-1");
        if(hero=="c3021" && slot==3 && awakening>=3){attack=18000;targetHealth=600;}
        decimal actualAttack=actor.Stats.Attack*(hero=="c3024"?(rank==0?1.5m:1.75m):1m);
        var result=Use(match,hero+".s"+slot,IsSingleEnemy(hero,slot)?"enemy-1":null);
        var hit=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId=="ally-1" && e.TargetId=="enemy-1");
        int expected=EpicSevenCombatMath.Damage(actualAttack,target.Stats.Defense,actor.MaximumHealth,attack,power,health,rank==0?0:maximumEnhancement,
            EpicSevenCombatMath.ElementRelation(actor.Element,target.Element),hit.HitKind,actor.Stats.CritDamageBp,
            additionalBaseDamage:target.MaximumHealth*targetHealth/10000m,damageMultiplier:1+actor.Stats.Speed*speed/1000000m);
        Assert.Equal(expected,hit.Amount);
        if(hero=="c3024")Assert.True(hit.HitKind is BattleHitKind.Normal or BattleHitKind.Miss);
    }

    internal static bool IsSingleEnemy(string hero,int slot)=>BattleBatch02Tests.Catalog().skills.Single(s=>s.id==hero+".s"+slot).target=="one_enemy";
    internal static BattleMatch Encounter(string hero,int awakening=3,int rank=0,ulong seed=17,bool prepare=false,int spendBp=0,
        BattleMode mode=BattleMode.Pve,int enemyHealthCoefficientMilli=100000000,int? passiveRank=null,Action<BattleCatalogData>? configure=null,bool enemyFirst=false)
    {
        var data=BattleBatch02Tests.Catalog();var source=data.heroes.Single(h=>h.id==hero);var original=data.growthPresets.Single(p=>p.id==source.growthPresetId);
        var actorPreset=new BattleCatalogData.GrowthRow{id="b04-fixture-actor",nativeStars=3,attackCoefficientMilli=original.attackCoefficientMilli,healthCoefficientMilli=original.healthCoefficientMilli,defenseCoefficientMilli=original.defenseCoefficientMilli,speedMilli=enemyFirst?1000:500000};
        source.growthPresetId=actorPreset.id;
        var enemyPreset=new BattleCatalogData.GrowthRow{id="b04-fixture-enemy",nativeStars=3,attackCoefficientMilli=1000,healthCoefficientMilli=enemyHealthCoefficientMilli,defenseCoefficientMilli=60000,speedMilli=enemyFirst?500000:1000};
        data.heroes.Single(h=>h.id=="c1001").growthPresetId=enemyPreset.id;data.growthPresets=data.growthPresets.Concat(new[]{actorPreset,enemyPreset}).ToArray();
        if(prepare)
        {
            string id=hero+".fixture.prepare";data.skills=data.skills.Append(new BattleCatalogData.SkillRow{id=id,heroId=hero,slot=5,target="self",soulBurnKind="none"}).ToArray();
            data.effects=data.effects.Concat(new[]{new BattleCatalogData.EffectRow{id=id+".1",skillId=id,order=1,phase="impact",operation="grant_soul",recipient="self",status="none",chanceBp=10000,value=50,condition="none"},
                new BattleCatalogData.EffectRow{id=id+".2",skillId=id,order=2,phase="impact",operation="spend_current_health",recipient="self",status="none",chanceBp=10000,value=spendBp,condition="none"},
                new BattleCatalogData.EffectRow{id=id+".3",skillId=id,order=3,phase="after_attack",operation="grant_extra_turn",recipient="self",status="none",chanceBp=10000,condition="none"}}).ToArray();
        }
        configure?.Invoke(data);
        var ranks=data.skills.Where(s=>s.heroId==hero && !s.hidden && s.slot<=3).ToDictionary(s=>s.id,s=>Math.Min(s.slot==2 && passiveRank.HasValue?passiveRank.Value:rank,data.enhancements.Count(e=>e.skillId==s.id)));
        var match=BattlePreviewFactory.CreateOwnedDuel("batch04-catalog",seed,data,[new BattleOwnedHero(hero,60,6,awakening,null,0,null,ranks)],[new BattleOwnedHero("c1001",60,6,0)],mode:mode);
        Assert.Equal(enemyFirst?"enemy-1":"ally-1",match.Snapshot.CurrentActorId);if(prepare)Use(match,hero+".fixture.prepare");return match;
    }

    internal static BattleCommandResult Submit(BattleMatch match,string skill,string? target=null,bool burn=false)
    {
        var s=match.Snapshot;ulong next=s.LastCommandSequence+1;return match.Submit(new BattleSkillCommand(s.BattleId,s.RulesVersion,next,"b04-catalog-"+next,s.CurrentActorId,skill,target!,burn));
    }
    internal static BattleCommandResult Use(BattleMatch match,string skill,string? target=null,bool burn=false)
    {
        var result=Submit(match,skill,target,burn);Assert.Equal(BattleCommandStatus.Accepted,result.Status);return result;
    }
}

