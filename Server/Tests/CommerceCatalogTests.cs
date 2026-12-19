using AstralOath.Server.Shop;
using Xunit;

namespace AstralOath.Server.Tests;

public sealed class CommerceCatalogTests
{
    [Fact]
    public void MonthlyLimitResetsAtShanghaiMidnight()
    {
        var end = DateTimeOffset.Parse("2026-12-31T15:59:59Z");
        Assert.Equal("2026-12", ShopCatalog.PeriodKey("month", end));
        Assert.Equal("2027-01", ShopCatalog.PeriodKey("month", end.AddSeconds(1)));
    }

    [Fact]
    public void VoucherDirectoryContainsAllSixReferenceTiersInNativeColumnOrder()
    {
        var items = CommerceCatalog.Get("skystones").Items;
        Assert.Equal(new[] { 60, 155, 320, 990, 1800, 3800 }, items.Select(item => item.Quantity));
        Assert.Equal(new[] { 6, 18, 30, 98, 168, 328 }, items.Select(item => item.Price));
        Assert.All(items, item =>
        {
            Assert.Equal("exchange", item.Payment);
            Assert.Equal("voucher", item.Currency);
            Assert.Equal(item.Quantity, item.BonusQuantity);
        });
    }

    [Fact]
    public void EveryVoucherOfferResolvesToTheSameCatalogIdentity()
    {
        var catalog = CommerceCatalog.Get("skystones");
        Assert.Equal(6, catalog.Items.Length);
        foreach (var item in catalog.Items)
        {
            var resolved = CommerceCatalog.Offer(item.Id);
            Assert.Same(catalog, resolved.Quote);
            Assert.Same(item, resolved.Item);
            Assert.Equal("exchange", resolved.Item.Payment);
            Assert.Equal("skystones", resolved.Item.Material);
        }
    }
}
