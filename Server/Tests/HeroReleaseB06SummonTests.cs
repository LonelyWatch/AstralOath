// Prior79 whitelist is the verified 0d2 baseline; all nine probability groups retain their original values.
using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Server.Summon;
using Xunit;

public sealed class HeroReleaseB06SummonTests
{
    private static readonly string[] Heroes = ["c3061", "c3062", "c3063", "c3064", "c3065", "c3071", "c3072", "c3073", "c3074", "c3075"];
    private static readonly string[] Previous = ["c1001", "c1002", "c1003", "c1004", "c1005", "c1006", "c1007", "c1008", "c1009", "c1010", "c1011", "c1012", "c1013", "c1014", "c1015", "c1016", "c1017", "c1018", "c1019", "c1020", "c1021", "c1022", "c1023", "c1024", "c1027", "c1028", "c1029", "c1031", "c1062", "c2022", "c2003", "c2004", "c2005", "c2006", "c2007", "c2008", "c2011", "c2012", "c2013", "c2017", "c2018", "c2020", "c2031", "c2032", "c2033", "c2035", "c2037", "c2047", "c2050", "c3001", "c3002", "c3003", "c3004", "c3005", "c3011", "c3012", "c3013", "c3014", "c3015", "c3021", "c3022", "c3023", "c3024", "c3025", "c3031", "c3032", "c3033", "c3034", "c3035", "c3041", "c3042", "c3043", "c3044", "c3045", "c3051", "c3052", "c3053", "c3054", "c3055"];

    [Fact]
    public void Batch06AppendsTenTemplatesWithoutReplacingExistingSummonEntries()
    {
        var config = Configuration();
        Assert.Equal(79, Previous.Length);
        // Later releases may append; this release still owns its exact original prefix.
        int releaseCount = Previous.Length + Heroes.Length;
        Assert.True(config.Heroes.Length >= releaseCount);
        Assert.Equal(Previous.Concat(Heroes), config.Heroes.Take(releaseCount));
        Assert.Equal(config.Heroes.Length, config.Heroes.Distinct(StringComparer.Ordinal).Count());
        var banner = config.Banners.Single(b => b.Id == "covenant");
        Assert.Equal(new (string, int, string, decimal)[]
        {
            ("hero",3,"elemental",4100), ("hero",3,"moonlight",435),
            ("hero",4,"elemental",450), ("hero",4,"moonlight",50),
            ("hero",5,"wish",125), ("hero",5,"moonlight",15),
            ("artifact",3,"all",4000), ("artifact",4,"all",650), ("artifact",5,"wish",175)
        }, banner.Groups.Select(g => (g.Kind,g.Stars,g.Selection,g.BasisPoints)));
    }

    [Theory]
    [InlineData("c3061")]
    [InlineData("c3062")]
    [InlineData("c3063")]
    [InlineData("c3064")]
    [InlineData("c3065")]
    [InlineData("c3071")]
    [InlineData("c3072")]
    [InlineData("c3073")]
    [InlineData("c3074")]
    [InlineData("c3075")]
    public void EveryNewTemplateHasSelectablePositiveCovenantWeight(string hero)
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        Assert.Equal(3,catalog.HeroGrades[hero]);
        var banner = catalog.Active(DateTimeOffset.UtcNow).Single(b => b.Id == "covenant");
        var entries = catalog.Entries(banner,catalog.DefaultWishlist());
        var entry = Assert.Single(entries,e => e.Kind == "hero" && e.TemplateId == hero);
        Assert.True(entry.Weight > 0);
        int beginning = entries.TakeWhile(e => e.TemplateId != hero).Sum(e => e.Weight);
        foreach (int value in new[] { beginning,beginning+entry.Weight-1 })
        {
            int misses=0;
            Assert.Equal(hero,SummonCatalog.Select(entries,banner,ref misses,_ => value).TemplateId);
        }
        Assert.DoesNotContain(hero,catalog.WishHeroCandidates);
        Assert.Equal(SummonCatalog.TotalWeight,entries.Sum(e => e.Weight));
    }

    [MySqlFact]
    public async Task NewTemplatesPersistDistinctInstancesAndReplayOneRewardReceipt()
    {
        await using var fixture = await SocialFixture.Create();
        var (session,playerId)=await fixture.Guest();
        using var player=session;
        var config=Configuration();
        var baseline=config.Banners.Single(b => b.Id == "covenant");
        foreach (string hero in Heroes.Concat(new[] { Heroes[0] }))
        {
            var certain=baseline with { Id="b06-release-fixture",FeaturedHero=hero,UsesWishlist=false,
                Groups=[new("hero",3,"featured",10000)] };
            var catalog=new SummonCatalog(JsonSerializer.Serialize(config with { Banners=[certain] }),Resource("AstralOath.BattleCatalog"),ArtifactCatalogReader.Load());
            var store=new SummonStore(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"),catalog,true,TimeProvider.System);
            var state=await store.Read(playerId,default);
            var banner=Assert.Single(state.Banners);
            var request=new SummonRequest(SocialFixture.Id(),banner.Id,banner.Revision,1,"bookmarks");
            var receipt=await store.Draw(playerId,request,default);
            Assert.Equal(hero,Assert.Single(receipt.Results).TemplateId);
            var replay=await store.Draw(playerId,request,default);
            Assert.Equal(receipt.RequestId,replay.RequestId);
            Assert.Equal(receipt.Results,replay.Results);
        }
        var inventory=await InventoryTests.Read(player,default);
        var heroes=inventory.GetProperty("heroes").EnumerateArray().Where(h => Heroes.Contains(h.GetProperty("templateId").GetString()!)).ToArray();
        Assert.Equal(11,heroes.Length);
        Assert.Equal(11,heroes.Select(h => h.GetProperty("instanceId").GetString()).Distinct().Count());
        Assert.Equal(2,heroes.Count(h => h.GetProperty("templateId").GetString()==Heroes[0]));
        Assert.Equal(11L,await fixture.Count("SELECT COUNT(*) FROM summon_receipt WHERE player_id=@p",playerId));
        Assert.Equal(11L,await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='summon.draw.committed'",playerId));
    }

    private static SummonConfiguration Configuration() => JsonSerializer.Deserialize<SummonConfiguration>(Resource("AstralOath.SummonBanners"),SummonCatalog.JsonOptions)!;
    private static string Resource(string name)
    {
        using var stream=typeof(SummonCatalog).Assembly.GetManifestResourceStream(name)!;
        using var reader=new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
