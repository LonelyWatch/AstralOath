using AstralOath.Server.ArenaTower;
using AstralOath.Server.Battle;
using Xunit;

public sealed class HeroTimelineTests
{
    [Fact]
    public void NewTowerStagesUseEarlierHeroesAndKeepHistoricalDefinitions()
    {
        using var battle = new ArenaBattleCatalog();
        var tower = new TowerCatalog();
        Assert.All(new[] { "c1034", "c1055", "c1060" }, id => Assert.True(battle.Contains(id)));
        foreach (int stage in new[] { 44, 69, 80, 86, 95 })
        {
            Assert.DoesNotContain("c1034", tower.Stage(stage).HeroIds);
            Assert.Contains("c1079", tower.Stage(stage).HeroIds);
        }
        foreach (int stage in new[] { 67, 77 })
        {
            Assert.DoesNotContain("c1055", tower.Stage(stage).HeroIds);
            Assert.Contains("c1023", tower.Stage(stage).HeroIds);
        }
    }
}
