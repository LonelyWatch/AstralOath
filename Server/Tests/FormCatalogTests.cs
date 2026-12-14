using AstralOath.Server.Battle;
using AstralOath.Server.Inventory;
using Xunit;

public sealed class FormCatalogTests
{
    [Fact]
    public void EachPlayableSpecialtyHasOneReversiblePair()
    {
        var data = ArenaBattleCatalog.ReadEmbeddedCatalog().Catalog;
        SpecialtyCatalog.Validate(data);
        Assert.True(SpecialtyCatalog.Cost > 0);
        foreach (var row in data.specialties)
        {
            Assert.True(SpecialtyCatalog.TryTarget(row.heroId, out var source, out var alternate));
            Assert.True(alternate);
            Assert.True(SpecialtyCatalog.TryTarget(source, out var target, out alternate));
            Assert.False(alternate);
            Assert.Equal(row.heroId, target);
        }
        Assert.False(SpecialtyCatalog.TryTarget("c1005", out _, out _));
    }

    [Theory]
    [InlineData(0, "c1001", "c5001")]
    [InlineData(-1, "c1001", "c5001")]
    [InlineData(1000, "c1001", "c1001")]
    [InlineData(1000, "c1001", "c4001")]
    [InlineData(1000, "c0000", "c5001")]
    public void RejectBadPairOrCost(int cost, string from, string to)
    {
        var data = ArenaBattleCatalog.ReadEmbeddedCatalog().Catalog;
        Assert.Throws<InvalidDataException>(() =>
            SpecialtyCatalog.Validate(data, cost, [new(from, to)]));
    }
}
