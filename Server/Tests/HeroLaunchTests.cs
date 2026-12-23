using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Arena;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Mail;
using AstralOath.Server.Summon;
using Xunit;

public sealed class HeroLaunchTests
{
    private const string ClosedHero = "c1034";

    [Fact]
    public void NewDraftChoicesExcludeLaterHeroesButKeepHistoricalCatalog()
    {
        using var catalog = new ArenaBattleCatalog();
        Assert.True(catalog.Contains(ClosedHero));
        Assert.Contains("c1001", catalog.EligibleHeroIds);
        foreach (string hero in new[] { ClosedHero, "c1055", "c1060" })
            Assert.DoesNotContain(hero, catalog.EligibleHeroIds);
    }

    [Fact]
    public void LaterHeroCannotBeNewlySelectedButOldPickCanBeBannedPlacedAndReplayed()
    {
        using var catalog = new ArenaBattleCatalog();
        var draft = CreateDraft(catalog);
        var host = draft.Host.Player;
        var guest = draft.Guest.Player;
        var now = DateTimeOffset.UtcNow;
        var pick = new ArenaDraftActionRequest(NewId(), draft.Id, draft.Version, "pick", [ClosedHero]);

        draft.Phase = "preban";
        Assert.Throws<ArenaProblem>(() =>
            draft.Apply(host, new(NewId(), draft.Id, draft.Version, "preban", [ClosedHero]), catalog, now));
        draft.Phase = "pick";
        Assert.Throws<ArenaProblem>(() =>
            draft.SetPreview(host, new(draft.Id, draft.Version, ClosedHero, 1), catalog));
        Assert.Throws<ArenaProblem>(() => draft.Apply(host, pick, catalog, now));

        draft.Host.Picks.AddRange([ClosedHero, "c1001", "c1002", "c1003", "c1004"]);
        draft.Receipts.Add(new(host.Id, pick.RequestId!, pick.Version, "pick", [ClosedHero]));
        draft.Phase = "ban";
        Assert.False(draft.Apply(host, pick, catalog, now));
        Assert.True(draft.Apply(guest, new(NewId(), draft.Id, draft.Version, "ban", [ClosedHero]), catalog, now));
        Assert.Equal(ClosedHero, draft.Guest.Ban);

        draft.Phase = "formation";
        draft.Guest.Ban = "c1004";
        Assert.True(draft.Apply(host, new(NewId(), draft.Id, draft.Version, "formation",
            [ClosedHero, "c1001", "c1002", "c1003"]), catalog, now));
        Assert.Contains(ClosedHero, draft.Host.Formation);
    }

    [Fact]
    public void LaterHeroCannotEnterACovenantPoolOrKeepAFeaturedBannerOpen()
    {
        var banners = JsonNode.Parse(Resource("AstralOath.SummonBanners"))!;
        banners["heroes"]!.AsArray().Add(ClosedHero);
        banners["banners"]![1]!["featuredHeroes"]![0] = new JsonObject { ["heroId"] = ClosedHero };
        var catalog = new SummonCatalog(banners.ToJsonString(), Resource("AstralOath.BattleCatalog"), ArtifactCatalogReader.Load());
        Assert.True(catalog.HeroGrades.ContainsKey(ClosedHero));
        var active = catalog.Active(new(2026, 11, 20, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(new[] { "covenant", "galaxy" }, active.Select(x => x.Id).Order());
        Assert.All(active, banner =>
            Assert.DoesNotContain(catalog.Entries(banner, catalog.DefaultWishlist()), item => item.TemplateId == ClosedHero));

        banners["banners"]![1]!["featuredHeroes"]![0] = new JsonObject { ["heroId"] = "unknown" };
        Assert.Throws<InvalidDataException>(() =>
            new SummonCatalog(banners.ToJsonString(), Resource("AstralOath.BattleCatalog"), ArtifactCatalogReader.Load()));
    }

    [Fact]
    public void NewMailCannotIssueALaterHeroEvenWhenTheOperatorCatalogListsIt()
    {
        var source = MailCatalogTests.Source();
        source["resources"]!.AsArray().Add(new JsonObject
        {
            ["kind"] = "hero", ["key"] = ClosedHero, ["name"] = "Straze", ["icon"] = ClosedHero
        });
        source["bundles"]![0]!["attachments"]!.AsArray().Add(new JsonObject
        {
            ["kind"] = "hero", ["key"] = ClosedHero, ["quantity"] = 1
        });
        var catalog = MailCatalogTests.Catalog(source);
        var safe = JsonSerializer.SerializeToElement(catalog.SafeCatalog(), MailCatalog.Json);
        Assert.DoesNotContain(safe.GetProperty("resources").EnumerateArray(),
            row => row.GetProperty("key").GetString() == ClosedHero);
        Assert.DoesNotContain(safe.GetProperty("bundles").EnumerateArray(),
            row => row.GetProperty("id").GetString() == "gm_gift");
        Assert.DoesNotContain(safe.GetProperty("templates").EnumerateArray(),
            row => row.GetProperty("id").GetString() == "gm_gift");
        Assert.Throws<EntryProblem>(() =>
            catalog.Freeze(new(TemplateId: "maintenance", Attachments: [new("hero", ClosedHero, 1)])));
        Assert.Throws<EntryProblem>(() => catalog.Freeze(new(TemplateId: "gm_gift")));
        var allowed = catalog.Freeze(new(TemplateId: "maintenance", Attachments: [new("hero", "c1001", 1)]));
        Assert.Equal("c1001", Assert.Single(allowed.Rewards).Key);
    }

    private static ArenaDraft CreateDraft(ArenaBattleCatalog catalog) => new()
    {
        Id = NewId(), StartRequestId = NewId(), RoomId = NewId(), FirstPick = "host",
        PrebanCount = 1, BanProtection = false, Phase = "pick", ContentHash = catalog.ContentHash,
        Host = new() { Player = new(NewId(), "Host", "c1001") },
        Guest = new() { Player = new(NewId(), "Guest", "c1001") }
    };

    private static string NewId() => Guid.NewGuid().ToString("N");

    private static string Resource(string name)
    {
        using var reader = new StreamReader(typeof(SummonCatalog).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }
}
