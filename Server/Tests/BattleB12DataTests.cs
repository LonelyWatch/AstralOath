using AstralOath.Shared.Battle;
using Xunit;
using static BattleB11ReactionTests;

public sealed class BattleB12DataTests
{
    public static IEnumerable<object[]> PublicActions()
    {
        string[] heroes = ["c1107", "c3026", "c1103", "c2074", "c5016", "c2024", "c4073", "c1101", "c2070", "c1109"];
        foreach (var hero in heroes)
        foreach (int slot in new[] { 1, 2, 3 })
            if (slot != 2 || hero is "c3026" or "c4073" or "c1101")
                yield return [hero, slot];
    }

    [Theory]
    [MemberData(nameof(PublicActions))]
    public void EveryPublicActionAcceptsAnOwnedEightHeroCommandFromTheFormalCatalog(string hero, int slot) =>
        VerifyOwnedAction(hero, slot);

    internal static void VerifyOwnedAction(string hero, int slot, bool fullResource = false)
    {
        var data = BattleBatch02Tests.Catalog();
        var skill = Assert.Single(data.skills, row => row.id == $"{hero}.s{slot}");
        Assert.False(skill.hidden);
        Assert.NotEqual("passive", skill.target);
        if (fullResource)
        {
            var row = Assert.Single(data.heroes, h => h.id == hero);
            Assert.True(row.resourceMaximum > 0);
            row.resourceOpeningGain = row.resourceMaximum;
        }
        var match = Roster(data, hero);
        string? target = skill.target switch
        {
            "one_enemy" or "two_enemies" => "enemy-1",
            "one_ally" or "one_other_ally" => "ally-2",
            _ => null
        };

        var result = Cast(match, skill.id, target);
        var action = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Action &&
            e.Origin == BattleActionOrigin.Primary);
        Assert.Equal(skill.id, action.SkillId);
        string graph = skill.id switch
        {
            "c5016.s1" => "c_yupine_a01_skill_02",
            "c1109.s3" => "c_landy_skill_02",
            _ => skill.presentationId
        };
        Assert.Equal(graph, action.PresentationId);
        Assert.Equal("ally-1", action.SourceId);
        Assert.Equal(8, result.Snapshot.Units.Count);
        Assert.Equal(data.effects.Any(row => row.skillId == skill.id && row.operation == "damage"),
            result.Events.Any(e => e.Kind == BattleFlowEventKind.Damage && e.SourceId == "ally-1"));
        Assert.All(result.Snapshot.Units, unit => Assert.InRange(unit.CurrentHealth, 0, unit.MaximumHealth));
    }

    private static BattleMatch Roster(BattleCatalogData data, string hero)
    {
        BattleOwnedHero Owned(string id, bool first)
        {
            var ranks = data.skills.Where(row => row.heroId == id && !row.hidden).ToDictionary(row => row.id,
                row => data.enhancements.Count(enhancement => enhancement.skillId == row.id));
            var gear = new EquipmentPiece("speed", new EquipmentStat("health", 100000),
                first ? [new EquipmentStat("speed", 500)] : Array.Empty<EquipmentStat>());
            return new BattleOwnedHero(id, 60, 6, 6, null, 0, [gear], ranks);
        }
        var ally = Owned("c1001", false);
        return BattlePreviewFactory.CreateOwnedDuel("b12-owned", 17, data,
            [Owned(hero, true), ally, ally, ally], [ally, ally, ally, ally]);
    }
}
