using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch05CatalogTests
{
    private static readonly string[] Heroes=["c3041","c3042","c3043","c3044","c3045","c3051","c3052","c3053","c3054","c3055"];
    private static readonly int[][] RankCounts=[[4,4,7],[5,5,5],[5,5,5],[5,5,5],[5,5,5],[6,2,7],[4,4,7],[4,4,7],[6,7,2],[6,3,6]];
    public static IEnumerable<object[]> PublicSlots()=>Heroes.SelectMany(h=>Enumerable.Range(1,3).SelectMany(s=>new[]{0,3}.SelectMany(a=>new[]{0,99}.Select(r=>new object[]{h,s,a,r}))));
    public static IEnumerable<object[]> EnhancementSteps()=>Heroes.SelectMany((h,i)=>Enumerable.Range(1,3).SelectMany(s=>Enumerable.Range(1,RankCounts[i][s-1]).Select(r=>new object[]{h,s,r})));

    [Fact]
    public void BatchHasThirtyOrdinaryPublicSkillsAndEverySourceEnhancementStep()
    {
        var data=BattleBatch02Tests.Catalog();
        for(int i=0;i<Heroes.Length;i++)
        {
            string hero=Heroes[i];Assert.Equal("standard",Assert.Single(data.heroes,h=>h.id==hero).variant);
            Assert.Equal(new[]{1,2,3},data.skills.Where(s=>s.heroId==hero&&!s.hidden).Select(s=>s.slot).Order());
            Assert.DoesNotContain(data.skills,s=>s.heroId==hero&&s.hidden);
            Assert.Equal(6,data.awakeningSteps.Count(s=>s.heroId==hero));
            for(int slot=1;slot<=3;slot++)Assert.Equal(Enumerable.Range(1,RankCounts[i][slot-1]),data.enhancements.Where(e=>e.skillId==hero+".s"+slot).Select(e=>e.step).Order());
        }
        Assert.Equal(150,EnhancementSteps().Count());
    }

    [Theory][MemberData(nameof(PublicSlots))]
    public void AllPublicSkillsUseOwnedAwakeningAndBothEndpointEnhancementRanks(string hero,int slot,int awakening,int rank)=>
        SubmitRealProgram(hero,slot,awakening,rank);

    [Theory][MemberData(nameof(EnhancementSteps))]
    public void EveryOneOfThe150SourceStepsBuildsAndRunsItsOwnedProgram(string hero,int slot,int rank)=>
        SubmitRealProgram(hero,slot,3,rank);

    private static void SubmitRealProgram(string hero,int slot,int awakening,int rank)
    {
        var data=BattleBatch02Tests.Catalog();var row=Assert.Single(data.skills,s=>s.id==hero+".s"+slot);
        var match=BattleBatch04CatalogTests.Encounter(hero,awakening:awakening,rank:rank);
        string? target=row.target=="one_enemy"?"enemy-1":row.target=="one_ally"?"ally-1":null;
        var result=BattleBatch04CatalogTests.Submit(match,row.id,target);
        if(row.target=="passive")
        {
            Assert.Equal(BattleCommandStatus.InvalidAction,result.Status);Assert.Empty(result.Events);return;
        }
        Assert.Equal(BattleCommandStatus.Accepted,result.Status);
        var action=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Action&&e.Origin==BattleActionOrigin.Primary);
        Assert.Equal(row.id,action.SkillId);Assert.Equal(row.presentationId,action.PresentationId);
        bool attack=data.effects.Any(e=>e.skillId==row.id&&e.operation=="damage");
        Assert.Equal(attack,result.Events.Any(e=>e.Kind==BattleFlowEventKind.Damage&&e.SourceId=="ally-1"));
    }

    public static IEnumerable<object[]> DamageInputs()
    {
        object[][] inputs=[
            ["c3041",1,10000,10500,2500],["c3042",1,10000,10000,3000],["c3043",1,10000,10000,3000],["c3043",3,10000,10000,3000],
            ["c3044",1,10000,10000,3000],["c3045",1,10000,10000,3000],["c3045",3,18000,10000,2500],["c3051",1,10000,9500,3500],
            ["c3051",3,11000,10000,3000],["c3052",1,10000,9500,3500],["c3052",3,8500,9500,3500],["c3053",1,10000,10500,2500],
            ["c3053",3,9000,9000,4000],["c3054",1,9000,10000,3000],["c3054",2,7000,9000,4000],["c3055",1,10000,9000,3500],["c3055",3,9000,10000,3000]];
        foreach(var input in inputs)foreach(int awakening in new[]{0,3})foreach(int rank in new[]{0,99})yield return input.Concat(new object[]{awakening,rank}).ToArray();
    }
    [Theory][MemberData(nameof(DamageInputs))]
    public void AllSeventeenDamageSkillsRetainIndependentNativeCoefficientsAndFullDamageRanks(string hero,int slot,int attack,int power,int enhancement,int awakening,int rank)
    {
        var match=BattleBatch04CatalogTests.Encounter(hero,awakening:awakening,rank:rank);
        var actor=match.Snapshot.GetUnit("ally-1");var target=match.Snapshot.GetUnit("enemy-1");
        string id=hero+".s"+slot;var row=BattleBatch02Tests.Catalog().skills.Single(s=>s.id==id);
        var result=BattleBatch04CatalogTests.Use(match,id,row.target=="one_enemy"?"enemy-1":null);
        var damage=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage&&e.SourceId=="ally-1"&&e.TargetId=="enemy-1"&&e.StatusKind==null);
        int expected=EpicSevenCombatMath.Damage(actor.Stats.Attack,target.Stats.Defense,actor.MaximumHealth,attack,power,0,rank==0?0:enhancement,
            EpicSevenCombatMath.ElementRelation(actor.Element,target.Element),damage.HitKind,actor.Stats.CritDamageBp);
        Assert.Equal(expected,damage.Amount);
    }

    public static IEnumerable<object[]> SoulInputs()=>new[]{
        ("c3041",3,10,"extend_granted_buffs"),("c3042",3,20,"enhance_effect"),("c3043",3,20,"ignore_resistance"),
        ("c3044",2,10,"extend_granted_buffs"),("c3045",3,10,"reduce_cooldown"),("c3051",3,20,"extra_turn"),
        ("c3052",2,20,"extra_turn"),("c3053",3,10,"extend_granted_buffs"),("c3054",3,10,"extend_granted_buffs"),("c3055",3,20,"extra_turn")
        }.SelectMany(x=>new[]{0,3}.Select(a=>new object[]{x.Item1,x.Item2,a,x.Item3,x.Item4}));
    [Theory][MemberData(nameof(SoulInputs))]
    public void NativeSoulBurnRoutesConsumeTheirSourceCostAndRetainTheirOwnAction(string hero,int slot,int awakening,int expectedCost,string expectedKind)
    {
        var row=BattleBatch02Tests.Catalog().skills.Single(s=>s.id==hero+".s"+slot);
        Assert.Equal(expectedCost,row.soulBurnCost);Assert.Equal(expectedKind,row.soulBurnKind);
        var match=BattleBatch04CatalogTests.Encounter(hero,awakening:awakening,rank:99,prepare:true,spendBp:5000);
        var result=BattleBatch04CatalogTests.Use(match,row.id,row.target=="one_enemy"?"enemy-1":row.target=="one_ally"?"ally-1":null,true);
        var primary=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Action&&e.Origin==BattleActionOrigin.Primary);
        Assert.True(primary.UseSoulBurn);Assert.Equal(row.presentationId,primary.PresentationId);
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.SoulChanged&&e.Amount==50-expectedCost);
        if(expectedKind=="extra_turn")Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.ExtraTurnGranted);
    }

    [Theory][InlineData(0,0)][InlineData(99,4000)]
    public void ActualHazelSkillDoublesBothPrecastLowHealthComponentsWithIndependentHealRanks(int rank,int enhancement)
    {
        var match=BattleBatch04CatalogTests.Encounter("c3041",rank:rank,prepare:true,spendBp:6000);
        var actor=match.Snapshot.GetUnit("ally-1");Assert.True(2L*actor.CurrentHealth<actor.MaximumHealth);
        int amount(decimal basis,int rate)=>(int)Math.Round(basis*rate/10000m*(1m+enhancement/10000m),MidpointRounding.AwayFromZero);
        int expected=2*(amount(actor.MaximumHealth,1500)+amount(actor.Stats.Attack,3000));
        var result=BattleBatch04CatalogTests.Use(match,"c3041.s2","ally-1");
        Assert.Equal(expected,result.Events.Where(e=>e.Kind==BattleFlowEventKind.Healing&&e.TargetId=="ally-1").Sum(e=>e.Amount));
    }
}