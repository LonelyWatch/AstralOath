using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Summon;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleB10ReleaseTests
{
    private static readonly string[] Pool = ["c3093", "c3094", "c3095", "c2036", "c1096", "c2046", "c1091", "c2043", "c1100"];

    [Fact]
    public void NineTemplatesJoinExistingCovenantGroupsAndSpecialtyStaysOut()
    {
        var data = BattleBatch02Tests.Catalog();
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        using var stream = typeof(SummonCatalog).Assembly.GetManifestResourceStream("AstralOath.SummonBanners")!;
        var config = JsonSerializer.Deserialize<SummonConfiguration>(stream, SummonCatalog.JsonOptions)!;
        Assert.Equal(Pool, config.Heroes.SkipWhile(id => id != Pool[0]).Take(Pool.Length));
        Assert.DoesNotContain("c4065", config.Heroes);
        Assert.Contains(data.specialties, row => row.heroId == "c4065");
        Assert.True(HeroLaunchPolicy.Current.Allows("c4065"));
        Assert.Equal(3, catalog.HeroGrades["c4065"]);
        var banner = catalog.Active(DateTimeOffset.UtcNow).Single(b => b.Id == "covenant");
        string[] wishHeroes = ["c1096", "c1091", "c1100"];
        var wish = catalog.DefaultWishlist();
        wish = catalog.ValidateWishlist(wish with {
            Heroes = wishHeroes.Concat(wish.Heroes!).Distinct().Take(config.WishlistSize).ToArray()
        });
        var entries = catalog.Entries(banner, wish);
        var heroes = data.heroes.ToDictionary(h => h.id);
        foreach (var id in Pool)
        {
            var entry = Assert.Single(entries, e => e.Kind == "hero" && e.TemplateId == id);
            Assert.True(entry.Weight > 0);
            Assert.Equal(wishHeroes.Contains(id), catalog.WishHeroCandidates.Contains(id));
        }
        Assert.DoesNotContain(entries, e => e.TemplateId == "c4065");
        Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(e => e.Weight));
        var expected = new Dictionary<(int Stars, bool Moonlight), int>
        {
            [(3, false)] = 4100, [(3, true)] = 435, [(4, false)] = 450,
            [(4, true)] = 50, [(5, false)] = 125, [(5, true)] = 15
        };
        foreach (var (group, basisPoints) in expected)
        {
            var weights = entries.Where(e => e.Kind == "hero" && e.Stars == group.Stars &&
                (heroes[e.TemplateId].element is "light" or "dark") == group.Moonlight).Select(e => e.Weight).ToArray();
            Assert.Equal(basisPoints * (SummonCatalog.TotalWeight / 10000), weights.Sum());
            Assert.InRange(weights.Max() - weights.Min(), 0, 1);
        }
    }

    [MySqlFact]
    public async Task DevelopmentGrantsTheSpecialtyIndependentlyOfTheBaseForm()
    {
        await using var fixture = await SocialFixture.Create();
        var (http, playerId) = await fixture.Guest();
        using var player = http;
        JsonElement state = default;
        string[] forms = ["c3065", "c4065"];
        foreach (string id in forms)
        {
            state = await SocialFixture.Post(player, "/api/development/gm/actions",
                new { requestId = SocialFixture.Id(), action = "hero", key = id, value = 1 });
        }
        Assert.Equal(2, await fixture.Count("""
            SELECT COUNT(DISTINCT template_id) FROM summon_collection
            WHERE player_id=@p AND kind='hero' AND template_id IN ('c3065','c4065')
            """, playerId));
        Assert.Equal(6, await fixture.Count("SELECT COUNT(*) FROM hero_growth_awakening_config WHERE hero_id=@p", "c4065"));
        foreach (string id in forms)
        {
            Assert.Contains(state.GetProperty("heroes").EnumerateArray(), item => item.GetString() == id);
            Assert.Contains(state.GetProperty("owned").EnumerateArray(), item =>
                item.GetProperty("kind").GetString() == "hero" && item.GetProperty("key").GetString() == id &&
                item.GetProperty("count").GetInt32() == 1);
        }
    }

    [Theory]
    [InlineData("c3093")] [InlineData("c3094")] [InlineData("c3095")] [InlineData("c2036")] [InlineData("c1096")]
    [InlineData("c2046")] [InlineData("c1091")] [InlineData("c4065")] [InlineData("c2043")] [InlineData("c1100")]
    public void OwnedActorsExposeTheThreePublicSlotsAndRejectHiddenCommands(string hero)
    {
        var data = BattleBatch02Tests.Catalog();
        var skills = data.skills.Where(s => s.heroId == hero).ToArray();
        Assert.Equal(new[] { 1, 2, 3 }, skills.Where(s => !s.hidden).Select(s => s.slot).Order());
        var ranks = skills.Where(s => !s.hidden).ToDictionary(s => s.id, s => data.enhancements.Count(e => e.skillId == s.id));
        Assert.Equal(15, ranks.Values.Sum());
        var gear = new EquipmentPiece("speed", new EquipmentStat("health", 100000), [new EquipmentStat("speed", 500)]);
        var actor = new BattleOwnedHero(hero, 60, 6, 6, null, 0, [gear], ranks);
        var other = new BattleOwnedHero("c1001", 60, 6, 6);
        foreach (var skill in skills)
        {
            var match = BattlePreviewFactory.CreateOwnedDuel("b10-owned", 17, data,
                [actor, other, other, other], [other, other, other, other]);
            var before = match.Snapshot;
            Assert.Equal("ally-1", before.CurrentActorId);
            string? target = skill.target switch { "one_enemy" => "enemy-1", "one_ally" => "ally-2", _ => null };
            var result = match.Submit(new BattleSkillCommand(before.BattleId, before.RulesVersion, 1, "b10-owned-1", "ally-1", skill.id, target));
            if (skill.hidden || skill.target == "passive")
            {
                Assert.NotEqual(BattleCommandStatus.Accepted, result.Status);
                continue;
            }
            Assert.Equal(BattleCommandStatus.Accepted, result.Status);
            var action = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Action &&
                e.Origin == BattleActionOrigin.Primary && e.SourceId == "ally-1" && e.SkillId == skill.id);
            if (skill.id == "c3093.s1")
                Assert.Contains(action.PresentationId, new[] { skill.presentationId, skill.alternatePresentationId });
            else
                Assert.Equal(skill.presentationId, action.PresentationId);
        }
    }
}
