using AstralOath.Server.Entry;
using AstralOath.Server.Mail;
using AstralOath.Server.Inventory;
using MySqlConnector;

namespace AstralOath.Server.Summon;
internal sealed partial class SummonStore
{
    // db、tx 是商店事务，now 为当前时间，ct 控制取消。返回 Task<SummonBanner[]>，与召唤共用当期排期。
    internal async Task<SummonBanner[]> CurrentBanners(MySqlConnection db, MySqlTransaction tx,
        DateTimeOffset now, CancellationToken ct) => (await catalog.Scheduled(db, tx, ct)).Active(now);

    internal async Task DebitTransmitStones(MySqlConnection db, MySqlTransaction tx, string player, int amount,
        string operation, CancellationToken ct)
    {
        var wallet = await ReadWallet(db, tx, player, ct);
        if (amount <= 0 || wallet.GoldTransmitStones < amount) throw new EntryProblem(409, "insufficient_currency");
        await SetCurrencyBalance(db, tx, player, operation, "gold_transmit_stones", wallet.GoldTransmitStones - amount, -amount, ct);
    }

    private const string FreeCovenant = "freeCovenant";
    internal static string[] MailCurrencyKeys => GmWalletColumns.Keys.Append(FreeCovenant).ToArray();
    internal static string[] MailMaterialKeys => GmMaterials.Where(x => x != "energy").Append(InventoryStore.MoonlightChoiceBook).ToArray();

    internal async Task CheckMailRewards(MySqlConnection connection, MySqlTransaction tx, string player, MailReward[] items, CancellationToken ct)
    {
        var room = await ReadRoom(connection, tx, player, ct);
        if (items.Where(x => x.Kind == "hero").Sum(x => x.Quantity) > room.Heroes)
            throw new EntryProblem(409, "hero_inventory_full");
        if (items.Where(x => x.Kind == "artifact").Sum(x => x.Quantity) > room.Artifacts)
            throw new EntryProblem(409, "artifact_inventory_full");
        // ReadWallet initializes the real shared wallet in this caller-owned transaction; mail uses development=false.
        var w = await ReadWallet(connection, tx, player, ct);
        var balances = new Dictionary<string, int>
        {
            {
                "bookmarks",
                w.Bookmarks
            },
            {
                "epicBookmarks",
                w.EpicBookmarks
            },
            {
                "skystones",
                w.Skystones
            },
            {
                "goldTransmitStones",
                w.GoldTransmitStones
            },
            {
                "galaxyBookmarks",
                w.GalaxyBookmarks
            },
            {
                "mysticMedals",
                w.MysticMedals
            }
        };
        foreach (var reward in items.Where(x => x.Kind == "currency" && x.Key != FreeCovenant))
            if (!GmWalletColumns.ContainsKey(reward.Key) || balances[reward.Key] + (long)reward.Quantity > 1_000_000_000)
                throw new EntryProblem(409, "resource_overflow");
    }

    internal async Task PostMailRewards(MySqlConnection connection, MySqlTransaction tx, string player, MailReward[] items, string operation, string source, CancellationToken ct)
    {
        var w = await ReadWallet(connection, tx, player, ct);
        var balances = new Dictionary<string, int>
        {
            {
                "bookmarks",
                w.Bookmarks
            },
            {
                "epicBookmarks",
                w.EpicBookmarks
            },
            {
                "skystones",
                w.Skystones
            },
            {
                "goldTransmitStones",
                w.GoldTransmitStones
            },
            {
                "galaxyBookmarks",
                w.GalaxyBookmarks
            },
            {
                "mysticMedals",
                w.MysticMedals
            }
        };
        foreach (var item in items.Where(x => x.Kind == "currency" && x.Key != FreeCovenant))
            await SetCurrencyBalance(connection, tx, player, source, GmWalletColumns[item.Key], checked(balances[item.Key] + item.Quantity), item.Quantity, ct);
        if (items.SingleOrDefault(x => x.Kind == "currency" && x.Key == FreeCovenant) is { } extra)
        {
            var period = DateOnly.FromDateTime(catalog.LastReset(clock.GetUtcNow()).UtcDateTime);
            var quota = w.Quota.ForPeriod(period);
            if (extra.Quantity <= 0 || quota.Bonus + (long)extra.Quantity > 1_000_000_000)
                throw new EntryProblem(409, "resource_overflow");
            await WriteQuota(connection, tx, player, quota with { Bonus = quota.Bonus + extra.Quantity },
                source, extra.Quantity, ct);
        }
        foreach (var item in items.Where(x => x.Kind is "hero" or "artifact"))
        {
            await SaveCollection(connection, tx, player, new SummonEntry(item.Kind, item.Key, item.Stars, 0, 0m, false), ct);
            for (int i = 0; i < item.Quantity; i++)
                await Grant(connection, tx, player, item.Kind, item.Key, item.Stars, Guid.NewGuid().ToString("N"), ct, source);
        }
    }
}
