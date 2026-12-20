using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Server.Summon;
using AstralOath.Server.Entry;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleB09ReleaseTests
{
    [Fact]
    public void ReleaseIncludesSevenRegularHeroesOneLimitedAndTwoDevelopmentSpecialties()
    {
        var data = BattleBatch02Tests.Catalog();
        Assert.Equal(BattleBatch02Tests.ExpectedRosterSize, data.heroes.Length);
        var match = BattlePreviewFactory.CreateOwnedDuel("b09-current-catalog", 1, data,
            [new BattleOwnedHero("c1001", 60, 6, 6)], [new BattleOwnedHero("c1001", 60, 6, 6)]);
        Assert.Equal(BattlePreviewFactory.RulesVersion, match.Snapshot.RulesVersion);
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        using var stream = typeof(SummonCatalog).Assembly.GetManifestResourceStream("AstralOath.SummonBanners")!;
        var config = JsonSerializer.Deserialize<SummonConfiguration>(stream, SummonCatalog.JsonOptions)!;
        string[] roster = ["c1095","c5071","c2019","c2029","c1089","c2053","c3091","c3092"];
        Assert.Equal(roster, config.Heroes.SkipWhile(id => id != "c1095").Take(8));
        var banner = catalog.Active(DateTimeOffset.UtcNow).Single(b => b.Id == "covenant");
        Assert.Contains("c5071", config.LimitedHeroes!);
        Assert.DoesNotContain("c5071", catalog.WishHeroCandidates);
        foreach (var hero in roster.Except(config.LimitedHeroes!))
        {
            Assert.True(catalog.HeroGrades.ContainsKey(hero));
            var wish = catalog.DefaultWishlist();
            if (catalog.WishHeroCandidates.Contains(hero)) wish = catalog.ValidateWishlist(wish with { Heroes = wish.Heroes!.Prepend(hero).Distinct().Take(wish.Heroes!.Length).ToArray() });
            Assert.Contains(catalog.Entries(banner, wish), entry => entry.Kind == "hero" && entry.TemplateId == hero && entry.Weight > 0);
        }
        foreach (var specialty in new[] { "c4001", "c4051" })
        {
            Assert.True(HeroLaunchPolicy.Current.Allows(specialty));
            Assert.Equal(3, catalog.HeroGrades[specialty]);
            Assert.DoesNotContain(specialty, config.Heroes);
            Assert.Contains(data.specialties, row => row.heroId == specialty);
        }
    }

    [MySqlFact]
    public async Task BothSpecialtyTemplatesCanBeGrantedFromTheDevelopmentAccountPanel()
    {
        await using var fixture = await SocialFixture.Create();
        var (http, _) = await fixture.Guest();
        using var player = http;
        foreach (string hero in new[] { "c4001", "c4051" })
        {
            var state = await SocialFixture.Post(player, "/api/development/gm/actions",
                new { requestId = SocialFixture.Id(), action = "hero", key = hero, value = 1 });
            Assert.Contains(state.GetProperty("heroes").EnumerateArray(), item => item.GetString() == hero);
            Assert.Contains(state.GetProperty("owned").EnumerateArray(), item =>
                item.GetProperty("kind").GetString() == "hero" && item.GetProperty("key").GetString() == hero &&
                item.GetProperty("count").GetInt32() == 1);
        }
    }

    [Theory]
    [InlineData("c1095")] [InlineData("c4001")] [InlineData("c5071")] [InlineData("c2019")] [InlineData("c2029")]
    [InlineData("c4051")] [InlineData("c1089")] [InlineData("c2053")] [InlineData("c3091")] [InlineData("c3092")]
    public void OwnedCatalogActorsExposeOnlyPublicCommandsAndRunEveryActiveSlot(string hero)
    {
        var data = BattleBatch02Tests.Catalog();
        var skills = data.skills.Where(s => s.heroId == hero).ToArray();
        Assert.Equal(new[] { 1, 2, 3 }, skills.Where(s => !s.hidden).Select(s => s.slot).Order());
        var ranks = skills.Where(s => !s.hidden).ToDictionary(s => s.id,
            s => data.enhancements.Count(e => e.skillId == s.id));
        Assert.Equal(15, ranks.Values.Sum());
        var gear = new EquipmentPiece("speed", new EquipmentStat("health", 100000), [new EquipmentStat("speed", 500)]);
        var actor = new BattleOwnedHero(hero, 60, 6, 6, null, 0, [gear], ranks);
        var other = new BattleOwnedHero("c1001", 60, 6, 6);
        foreach (var skill in skills)
        {
            var match = BattlePreviewFactory.CreateOwnedDuel("b09-owned", 17, data,
                [actor, other, other, other], [other, other, other, other]);
            var before = match.Snapshot;
            Assert.Equal("ally-1", before.CurrentActorId);
            string? target = skill.target switch
            {
                "one_enemy" or "two_enemies" => "enemy-1",
                "one_ally" or "one_other_ally" => "ally-2",
                _ => null
            };
            var command = new BattleSkillCommand(before.BattleId, before.RulesVersion, 1, "b09-owned-1", "ally-1", skill.id, target);
            var result = match.Submit(command);
            if (skill.hidden || skill.target == "passive")
            {
                Assert.NotEqual(BattleCommandStatus.Accepted, result.Status);
                continue;
            }
            Assert.Equal(BattleCommandStatus.Accepted, result.Status);
            Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.Action && e.Origin == BattleActionOrigin.Primary &&
                e.SourceId == "ally-1" && e.SkillId == skill.id && e.PresentationId == skill.presentationId);
        }
    }
}
