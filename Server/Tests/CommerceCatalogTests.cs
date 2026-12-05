using AstralOath.Server.Shop;
using Xunit;

namespace AstralOath.Server.Tests;

public sealed class CommerceCatalogTests
{
    [Fact]
    public void CashDirectoryContainsAllSevenReferenceTiersInNativeColumnOrder()
    {
        var items = CommerceCatalog.Get("skystones").Items;
        Assert.Equal(new[] { 30, 60, 155, 320, 990, 1800, 3800 }, items.Select(item => item.Quantity));
        Assert.Equal(new[] { 600, 1200, 3000, 6800, 19800, 32800, 64800 }, items.Select(item => item.Price));
        Assert.All(items, item =>
        {
            Assert.Equal("cash", item.Payment);
            Assert.Equal("CNY", item.Currency);
            Assert.Equal(item.Quantity, item.BonusQuantity);
        });
    }

    [Fact]
    public void EveryCashOfferResolvesToTheSameReadOnlyCatalogIdentity()
    {
        var catalog = CommerceCatalog.Get("skystones");
        Assert.Equal(7, catalog.Items.Length);
        foreach (var item in catalog.Items)
        {
            var resolved = CommerceCatalog.Offer(item.Id);
            Assert.Same(catalog, resolved.Quote);
            Assert.Same(item, resolved.Item);
            Assert.Equal("cash", resolved.Item.Payment);
            Assert.Equal("skystones", resolved.Item.Material);
        }
    }
}
