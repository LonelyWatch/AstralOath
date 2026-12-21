using AstralOath.Server.Shop;
using Xunit;

namespace AstralOath.Server.Tests;

public sealed class ShopRulesTests
{
    [Fact]
    public void ArenaCatalogKeepsRegularAndSeasonGoodsDistinct()
    {
        var goods = ShopCatalog.Arena;
        Assert.Equal(12, goods.Count);
        Assert.Equal(new[] { "molagora", "energy", "gear1", "gear2", "jewel1", "jewel2" }, goods.Take(6).Select(x => x.Id));
        Assert.Equal(150, goods.Single(x => x.Id == "molagora").Price);
        Assert.Equal(40, goods.Single(x => x.Id == "energy").Quantity);
        Assert.Equal(3, goods.Single(x => x.Id == "energy").Limit);
        Assert.Equal("whanrb".Select(slot => $"s1_speed_{slot}"), goods.Skip(6).Select(x => x.Id));
        Assert.Equal(goods.Select(x => x.Id), CommerceCatalog.Get("arena").Items.Select(x => x.Id));
        Assert.All(goods.Skip(6), item =>
        {
            Assert.Equal("eah31" + item.Id[^1], item.Material);
            Assert.Equal(1800, item.ListPrice);
            Assert.Equal(item.ListPrice, item.Price);
            Assert.False(ShopCatalog.ValidArenaOffer(item with { Price = 1620 }));
            Assert.Equal(1, item.Quantity);
            Assert.Equal(1, item.Limit);
            Assert.Equal("once", item.Period);
        });
        Assert.Equal("all", ShopCatalog.PeriodKey("once", DateTimeOffset.Parse("2026-12-31T23:59:59Z")));
    }

    [Fact]
    public void WeeklyQuotaTurnsOverMondayAtRealmMidnight()
    {
        Assert.Equal("2026-11-23", ShopCatalog.PeriodKey("week", DateTimeOffset.Parse("2026-11-29T15:59:59Z")));
        Assert.Equal("2026-11-30", ShopCatalog.PeriodKey("week", DateTimeOffset.Parse("2026-11-29T16:00:00Z")));
    }
}
