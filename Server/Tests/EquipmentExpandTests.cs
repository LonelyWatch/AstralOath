using System.Text.Json;
using AstralOath.Shared.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Inventory;
using Xunit;

public sealed class EquipmentExpandTests
{
    private static readonly int[] Levels = [30,44,58,70,75,78,85];
    private static readonly string[] Grades = ["normal","good","rare","heroic","epic"];
    private static readonly string[] Slots = ["weapon","helmet","armor","boots","necklace","ring"];

    public static IEnumerable<object[]> Cells() => from level in Levels from grade in Grades select new object[] {level,grade};

    [Theory]
    [MemberData(nameof(Cells))]
    public void EveryCellGeneratesLegalEnhanceableEquipmentInAllSlots(int level,string grade)
    {
        foreach (string set in EquipmentSets.Ids)
        foreach (string slot in Slots)
        {
            Assert.True(DungeonEquipFactory.CanGenerate(level,grade,slot,set));
            var grant=DungeonEquipFactory.Make(level,grade,slot,set,_=>0);
            Assert.Equal(0,grant.EnhanceLevel);
            Assert.Equal(level,grant.ItemLevel);
            Assert.Equal(grade,grant.Grade);
            var profile=Assert.Single(EquipmentEnhancementCatalog.Rules.Profiles,p=>p.Id==grant.EnhancementProfileId);
            Assert.True(profile.Supported);
            Assert.Equal(profile.MainValues[0],grant.MainStat.Value);
            Assert.Equal(Array.IndexOf(Grades,grade),grant.Substats.Length);
            Assert.Equal(grant.Substats.Length,grant.Substats.Select(s=>s.Kind).Distinct().Count());
            Assert.All(grant.Substats,s=>
            {
                Assert.Contains(s.Kind,EquipmentEnhancementEngine.LegalSubstats(slot,grant.MainStat.Kind));
                Assert.True(s.Value>0);
                Assert.Equal(0,s.EnhancementCount);
            });
            var item=Owned(grant);
            var plan=EquipmentEnhancementEngine.Calculate(item,[new(slot is "necklace" or "ring"?"ma_est6j":"ma_est6e",7)],_=>0);
            Assert.Equal(set,plan.After.SetId);
            Assert.Equal(grant.TemplateId,plan.After.TemplateId);
            Assert.Equal(15,plan.After.EnhanceLevel);
            Assert.Equal(profile.XpThresholds[15],plan.After.Xp);
            Assert.Equal(profile.MainValues[15],plan.After.MainStat.Value);
            Assert.Equal(4,plan.After.Substats.Count);
            Assert.Equal(5,plan.Steps.Length);
            Assert.Equal(4,plan.After.Substats.Select(s=>s.Kind).Distinct().Count());
        }
    }

    [Theory]
    [InlineData("normal",new int[]{3,6,9,12})]
    [InlineData("good",new int[]{6,9,12})]
    [InlineData("rare",new int[]{9,12})]
    [InlineData("heroic",new int[]{12})]
    [InlineData("epic",new int[]{})]
    public void EachQualityAddsStatsAtItsConfiguredMilestones(string grade,int[] milestones)
    {
        var grant=DungeonEquipFactory.Make(30,grade,"weapon","critical",_=>0);
        var plan=EquipmentEnhancementEngine.Calculate(Owned(grant),[new("ma_est6e",7)],_=>0);
        Assert.Equal(milestones,plan.Steps.Where(step=>step.Added).Select(step=>step.Milestone));
    }

    [Fact]
    public void InvalidCellsRejectBeforeConsumingRandomAndReferenceNinetyRemainsClosed()
    {
        int calls=0;
        int Random(int bound){calls++;return 0;}
        foreach(var cell in new[]{(29,"epic","weapon","speed"),(90,"epic","weapon","speed"),
            (85,"unknown","weapon","speed"),(85,"epic","weapon","unknown"),(85,"epic","necklace","Rage"),(85,"epic","hat","speed")})
        {
            Assert.False(DungeonEquipFactory.CanGenerate(cell.Item1,cell.Item2,cell.Item3,cell.Item4));
            Assert.Throws<EntryProblem>(()=>DungeonEquipFactory.Make(cell.Item1,cell.Item2,cell.Item3,cell.Item4,Random));
        }
        Assert.Equal(0,calls);
    }

    [Fact]
    public void CallerSeedReproducesAllRollsAndDifferentSeedsUseConfiguredChoices()
    {
        string Draw(int seed)
        {
            var rng=new Random(seed);
            return JsonSerializer.Serialize(DungeonEquipFactory.Make(85,"epic","boots","speed",rng.Next));
        }
        Assert.Equal(Draw(901),Draw(901));
        Assert.True(Enumerable.Range(0,20).Select(Draw).Distinct().Count()>1);
    }

    [Theory]
    [InlineData(0,14)]
    [InlineData(8900,22)]
    [InlineData(9900,29)]
    public void OverflowIncludesTheSingleSuccessMultiplier(int successRoll,int powder)
    {
        var profile=Assert.Single(EquipmentEnhancementCatalog.Rules.Profiles,p=>p.ItemLevel==85&&p.Grade=="epic"&&p.Slot=="weapon"&&p.MainKind=="attack");
        var item=new OwnedEquipment("item","fixture","weapon","speed",85,14,"epic",new("attack",profile.MainValues[14]),
            [new("healthPct",400,0),new("speed",2,0),new("critChanceBp",300,0),new("critDamageBp",400,0)],null,
            profile.XpThresholds[15]-50,true);
        int call=0;
        var plan=EquipmentEnhancementEngine.Calculate(item,[new("ma_est2e",1)],limit=>call++==0?successRoll:0);
        Assert.Equal(powder,plan.Result.ReturnedPowderQuantity);
        Assert.Equal("ma_est1e",plan.Result.ReturnedPowderKind);
    }

    [Theory]
    [InlineData(3001,0)]
    [InlineData(2950,0)]
    [InlineData(2900,1)]
    [InlineData(2000,10)]
    public void BonusOnlyOverflowUsesWholePowderAndTheAccessoryFamily(int remaining,int expected)
    {
        var profile=Assert.Single(EquipmentEnhancementCatalog.Rules.Profiles,p=>p.ItemLevel==85&&p.Grade=="epic"&&p.Slot=="ring"&&p.MainKind=="attackPct");
        var item=new OwnedEquipment("item","fixture","ring","speed",85,14,"epic",new("attackPct",profile.MainValues[14]),
            [new("healthPct",400,0),new("speed",2,0),new("critChanceBp",300,0),new("critDamageBp",400,0)],null,
            profile.XpThresholds[15]-remaining,true);
        int call=0;
        var plan=EquipmentEnhancementEngine.Calculate(item,[new("ma_est2j",1)],limit=>call++==0?9999:0);
        Assert.Equal(expected,plan.Result.ReturnedPowderQuantity);
        Assert.Equal(expected==0?null:"ma_est1j",plan.Result.ReturnedPowderKind);
    }

    private static OwnedEquipment Owned(EquipmentGrant grant)=>new("item",grant.TemplateId,grant.Slot,grant.SetId,grant.ItemLevel,
        0,grant.Grade,grant.MainStat,grant.Substats,null,0,true);
}
