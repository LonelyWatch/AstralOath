using AstralOath.Shared.Battle;
using Xunit;

// Independent pack15r4262 Source.json literals, SHA e3599e474e8249b592d56fc1309314d80a6c8fc9c0f97c0a54948d4656da83f9.
// Formal130 catalog is a prerequisite; missing roster is never treated as a mechanics RED.
public sealed class BattleBatch06CatalogTests
{
    private static readonly string[] Heroes=["c3061", "c3062", "c3063", "c3064", "c3065", "c3071", "c3072", "c3073", "c3074", "c3075"];
    private static readonly int[][] RankCounts=[[6,7,2],[6,7,2],[7,6,2],[6,7,2],[6,3,6],[5,5,5],[5,5,5],[6,3,6],[6,3,6],[5,5,5]];
    private static readonly object[][] Coefficients=[["c3061",1,10000,9500,3500,0,0,0],["c3061",2,10000,8000,5000,17000,500,850],["c3062",1,10000,8000,5000,0,0,0],["c3062",2,13000,9500,3500,13000,0,0],["c3063",1,10000,9000,4000,0,0,0],["c3063",2,7000,10000,3000,7000,0,0],["c3064",1,10000,10000,3000,0,0,0],["c3064",2,10000,9000,4000,12500,0,0],["c3065",1,9000,9500,3500,0,0,0],["c3065",3,18000,9000,4000,18000,0,0],["c3071",1,10000,10000,3000,0,0,0],["c3071",2,15000,10500,2500,0,0,0],["c3071",3,15000,9500,3500,15000,0,0],["c3072",1,10000,10000,3000,0,0,0],["c3072",2,13000,10500,2500,0,0,0],["c3072",3,15000,10000,3000,22000,0,0],["c3073",1,10000,10000,3000,0,0,0],["c3073",2,6000,10000,0,0,0,0],["c3073",3,15000,9000,4000,15000,0,0],["c3074",1,10000,9500,3500,0,0,0],["c3074",3,7000,10000,3000,9500,0,0],["c3075",1,10000,10000,3000,0,0,0],["c3075",3,18000,10000,3000,27000,0,0]];
    public static IEnumerable<object[]> PublicSlots()=>Heroes.SelectMany(h=>Enumerable.Range(1,3).SelectMany(s=>new[]{0,3}.SelectMany(a=>new[]{0,99}.Select(r=>new object[]{h,s,a,r}))));
    public static IEnumerable<object[]> EnhancementSteps()=>Heroes.SelectMany((h,i)=>Enumerable.Range(1,3).SelectMany(s=>Enumerable.Range(1,RankCounts[i][s-1]).Select(r=>new object[]{h,s,r})));
    public static IEnumerable<object[]> DamageInputs()
    {
        foreach(var row in Coefficients)foreach(int awakening in new[]{0,3})foreach(int rank in new[]{0,99})
        foreach(bool burn in (int)row[5]>0?new[]{false,true}:new[]{false})yield return row.Concat(new object[]{awakening,rank,burn}).ToArray();
    }
    [Fact]
    public void BatchOwnsThirtyPublicSkillsAndExactlyIts150LiteralEnhancementSteps()
    {
        var data=BattleBatch02Tests.Catalog();
        for(int i=0;i<Heroes.Length;i++)
        {
            string hero=Heroes[i];Assert.Equal("standard",Assert.Single(data.heroes,h=>h.id==hero).variant);
            Assert.Equal(new[]{1,2,3},data.skills.Where(s=>s.heroId==hero&&!s.hidden).Select(s=>s.slot).Order());
            Assert.DoesNotContain(data.skills,s=>s.heroId==hero&&s.hidden);Assert.Equal(6,data.awakeningSteps.Count(s=>s.heroId==hero));
            for(int slot=1;slot<=3;slot++)Assert.Equal(Enumerable.Range(1,RankCounts[i][slot-1]),data.enhancements.Where(e=>e.skillId==hero+".s"+slot).Select(e=>e.step).Order());
        }
        Assert.Equal(150,EnhancementSteps().Count());
    }
    [Theory][MemberData(nameof(PublicSlots))]
    public void EveryPublicSlotExecutesItsOwnedAwakeningAndEnhancementEndpoints(string hero,int slot,int awakening,int rank)=>UsePublic(hero,slot,awakening,rank);
    [Theory][MemberData(nameof(EnhancementSteps))]
    public void EverySourceEnhancementStepHasAnActualOwnedProgram(string hero,int slot,int rank)=>UsePublic(hero,slot,3,rank);
    private static void UsePublic(string hero,int slot,int awakening,int rank)
    {
        var row=BattleBatch02Tests.Catalog().skills.Single(s=>s.id==hero+".s"+slot);var match=Encounter(hero,awakening,rank);
        string? target=row.target=="one_enemy"?"enemy-1":row.target=="one_other_ally"?"ally-2":row.target=="one_ally"?"ally-1":null;
        var result=BattleBatch04CatalogTests.Submit(match,row.id,target);
        if(row.target=="passive"){Assert.Equal(BattleCommandStatus.InvalidAction,result.Status);Assert.Empty(result.Events);return;}
        Assert.Equal(BattleCommandStatus.Accepted,result.Status);
        var action=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Action&&e.Origin==BattleActionOrigin.Primary);
        Assert.Equal(row.presentationId,action.PresentationId);
        bool attack=Coefficients.Any(x=>(string)x[0]==hero&&(int)x[1]==slot);
        Assert.Equal(attack,result.Events.Any(e=>e.Kind==BattleFlowEventKind.Damage&&e.SourceId=="ally-1"));
    }
    [Theory][MemberData(nameof(DamageInputs))]
    public void AllNativeDamageCoefficientsAndBurnBranchesResolveNumerically(string hero,int slot,int attack,int power,int enhancement,int burnAttack,int hpBonus,int burnHpBonus,int awakening,int rank,bool burn)
    {
        var match=Encounter(hero,awakening,rank,prepare:burn);var actor=match.Snapshot.GetUnit("ally-1");var target=match.Snapshot.GetUnit("enemy-1");
        var row=BattleBatch02Tests.Catalog().skills.Single(s=>s.id==hero+".s"+slot);
        var result=BattleBatch04CatalogTests.Use(match,row.id,row.target=="one_enemy"?"enemy-1":null,burn);
        var damage=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage&&e.SourceId=="ally-1"&&e.TargetId=="enemy-1"&&e.HitKind!=BattleHitKind.None);
        int targeted=target.GetStatus(BattleStatusKind.Targeted)?.Strength??0;
        decimal multiplier=1m+targeted/10000m;if(hero=="c3065"&&slot==1&&targeted>0)multiplier*=1.35m;
        int expected=EpicSevenCombatMath.Damage(actor.Stats.Attack,target.Stats.Defense,actor.MaximumHealth,burn?burnAttack:attack,power,0,rank==0?0:enhancement,
            EpicSevenCombatMath.ElementRelation(actor.Element,target.Element),damage.HitKind,actor.Stats.CritDamageBp,
            additionalBaseDamage:target.MaximumHealth*(decimal)(burn?burnHpBonus:hpBonus)/10000m,damageMultiplier:multiplier);
        Assert.Equal(expected,damage.Amount);
    }
    [Theory][InlineData(2,false,true)][InlineData(3,true,false)]
    public void KirisThirdSkillReplacesReadinessWithExtraTurnAndKeepsFocus(int awakening,bool extra,bool readiness)
    {
        var match=Encounter("c3063",awakening,99);var result=BattleBatch04CatalogTests.Use(match,"c3063.s3");
        Assert.Equal(extra,result.Events.Any(e=>e.Kind==BattleFlowEventKind.ExtraTurnGranted));Assert.Equal(readiness,result.Events.Any(e=>e.Kind==BattleFlowEventKind.ReadinessChanged&&e.SourceId=="ally-1"));
        Assert.Equal(1,Assert.Single(result.Snapshot.GetUnit("ally-1").Statuses,s=>s.Kind.ToString()=="KirisFocus").RemainingTurns);
        if(extra)
        {
            var target=result.Snapshot.GetUnit("enemy-1");var actor=result.Snapshot.GetUnit("ally-1");var cast=BattleBatch04CatalogTests.Use(match,"c3063.s1","enemy-1");
            var damage=Assert.Single(cast.Events,e=>e.Kind==BattleFlowEventKind.Damage&&e.SourceId=="ally-1");
            Assert.Equal(EpicSevenCombatMath.Damage(actor.Stats.Attack,target.Stats.Defense,actor.MaximumHealth,10000,10000,0,4000,EpicSevenCombatMath.ElementRelation(actor.Element,target.Element),damage.HitKind,actor.Stats.CritDamageBp),damage.Amount);
            Assert.DoesNotContain(cast.Snapshot.GetUnit("ally-1").Statuses,s=>s.Kind.ToString()=="KirisFocus");
        }
    }
    [Theory][InlineData(0,3500)][InlineData(99,5500)]
    public void CarmaineroseBothSourceReadinessStepsAreTenPoints(int rank,int reduction)
    {
        for(ulong seed=1;seed<=16;seed++)
        {
            var match=Encounter("c3071",3,rank,prepare:true,seed:seed);int before=match.Snapshot.GetUnit("enemy-1").ReadinessBp;
            var result=BattleBatch04CatalogTests.Use(match,"c3071.s2","enemy-1");
            var drain=result.Events.FirstOrDefault(e=>e.Kind==BattleFlowEventKind.ReadinessChanged&&e.TargetId=="enemy-1");
            if(drain==null)continue;
            Assert.Equal(Math.Max(0,before-reduction),drain.Amount);
            Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied&&e.TargetId=="ally-1"&&e.StatusKind==BattleStatusKind.SpeedUp);return;
        }
        Assert.Fail("No seeded resistance success reached the readiness assertion.");
    }
    [Theory][InlineData(0,500)][InlineData(1,550)][InlineData(2,600)][InlineData(3,700)][InlineData(4,800)][InlineData(5,1000)]
    public void RequiemroarRealPassiveUsesNonuniformHealingRanks(int passiveRank,int rate)
    {
        var match=Encounter("c3075",3,0,prepare:true,spendBp:5000,passiveRank:passiveRank);var result=BattleBatch04CatalogTests.Use(match,"c3075.s1","enemy-1");
        int damage=result.Events.Where(e=>e.Kind==BattleFlowEventKind.Damage&&e.SourceId=="ally-1").Sum(e=>e.Amount);
        int expected=(int)Math.Round(damage*rate/10000m,MidpointRounding.AwayFromZero);
        Assert.Equal(expected,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Healing&&e.TargetId=="ally-1").Amount);
    }
    private static BattleMatch Encounter(string hero,int awakening=3,int rank=0,bool prepare=false,int spendBp=0,int? passiveRank=null,ulong seed=17)
    {
        var data=BattleBatch02Tests.Catalog();var source=data.heroes.Single(h=>h.id==hero);var original=data.growthPresets.Single(p=>p.id==source.growthPresetId);
        data.growthPresets=data.growthPresets.Concat(new[]{new BattleCatalogData.GrowthRow{id="b06-fixture-actor",nativeStars=3,attackCoefficientMilli=original.attackCoefficientMilli,healthCoefficientMilli=original.healthCoefficientMilli,defenseCoefficientMilli=original.defenseCoefficientMilli,speedMilli=500000},
            new BattleCatalogData.GrowthRow{id="b06-fixture-enemy",nativeStars=3,attackCoefficientMilli=1000,healthCoefficientMilli=100000000,defenseCoefficientMilli=60000,speedMilli=1000}}).ToArray();
        source.growthPresetId="b06-fixture-actor";data.heroes.Single(h=>h.id=="c1001").growthPresetId="b06-fixture-enemy";
        if(prepare)
        {
            string id=hero+".fixture.prepare";data.skills=data.skills.Append(BattleBatch05PrimitivesTests.S(id,5,"self")).ToArray();
            data.effects=data.effects.Concat(new[]{BattleBatch05PrimitivesTests.E(id,1,"impact","grant_soul","self",50),BattleBatch05PrimitivesTests.E(id,2,"impact","spend_current_health","self",spendBp),
                BattleBatch05PrimitivesTests.E(id,3,"impact","readiness","enemies",10000),BattleBatch05PrimitivesTests.E(id,4,"after_attack","grant_extra_turn","self")}).ToArray();
        }
        var ranks=data.skills.Where(s=>s.heroId==hero&&!s.hidden&&s.slot<=3).ToDictionary(s=>s.id,s=>Math.Min(s.slot==2&&passiveRank.HasValue?passiveRank.Value:rank,data.enhancements.Count(e=>e.skillId==s.id)));
        var match=BattlePreviewFactory.CreateOwnedDuel("b06-catalog",seed,data,[new BattleOwnedHero(hero,60,6,awakening,null,0,null,ranks),new BattleOwnedHero("c1002",60,6,0)],[new BattleOwnedHero("c1001",60,6,0)]);
        Assert.Equal("ally-1",match.Snapshot.CurrentActorId);if(prepare)BattleBatch04CatalogTests.Use(match,hero+".fixture.prepare");return match;
    }
}
