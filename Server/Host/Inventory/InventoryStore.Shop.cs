using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Shop;
using MySqlConnector;

namespace AstralOath.Server.Inventory;

internal sealed partial class InventoryStore
{
    internal Task<CommercePage> ReadShop(string player, string category, CancellationToken ct)
    {
        var quote = CommerceCatalog.Get(category);
        return CommerceTransaction(player, (db, tx) => CommercePageFor(db, tx, player, quote, ct), ct);
    }

    internal async Task<CommerceReceipt> Exchange(string player, CommerceBuy input, bool walletOnly, CancellationToken ct)
    {
        string id = CanonicalId(input.RequestId);
        if (input.Quantity < 1) throw new EntryProblem(400, "invalid_quantity");
        if (string.IsNullOrWhiteSpace(input.OfferId) || string.IsNullOrWhiteSpace(input.Revision))
            throw new EntryProblem(400, "invalid_shop_offer");
        var command = input with { RequestId = id };
        byte[] digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(command, CommerceCatalog.Json));
        return await CommerceTransaction(player, async (db, tx) =>
        {
            using (var prior = Command(db, tx, "SELECT fingerprint,receipt FROM commerce_exchange WHERE player_id=@player AND realm_id=@realm AND request_id=@id;", player))
            {
                prior.Parameters.AddWithValue("@id", id);
                await using var row = await prior.ExecuteReaderAsync(ct);
                if (await row.ReadAsync(ct))
                {
                    if (!CryptographicOperations.FixedTimeEquals(row.GetFieldValue<byte[]>(0), digest))
                        throw new EntryProblem(409, "request_conflict");
                    return JsonSerializer.Deserialize<CommerceReceipt>(row.GetString(1), CommerceCatalog.Json)
                        ?? throw new InvalidDataException("Invalid commerce receipt.");
                }
            }
            var (quote, item) = CommerceCatalog.Offer(command.OfferId);
            if (walletOnly && quote.Category != "wallet") throw new EntryProblem(400, "invalid_shop_offer");
            if (item.Payment == "cash") throw new EntryProblem(409, "cash_payment_unavailable");
            if (item.Payment != "exchange") throw new EntryProblem(400, "invalid_shop_offer");
            if (quote.Revision != command.Revision) throw new EntryProblem(409, "quote_changed");
            string period = ShopCatalog.PeriodKey(item.Period, DateTimeOffset.UtcNow);
            int used = await CommerceBought(db, tx, player, quote.Category, item, period, ct);
            if (item.Limit > 0 && command.Quantity > item.Limit - used) throw new EntryProblem(409, "shop_limit");
            long totalPrice = (long)item.Price * command.Quantity;
            long totalGrant = (long)item.Quantity * command.Quantity;
            if (totalPrice > CommerceCatalog.BalanceLimit || totalGrant > CommerceCatalog.BalanceLimit)
                throw new EntryProblem(409, "resource_overflow");
            var energy = await RankEnergy.Read(db, tx, player, ct);
            var currencies = await CommerceCurrencies(db, tx, player, energy, ct);
            long owned = item.Material == "energy" ? energy.Balance : item.Material == "flags"
                ? currencies["flags"] : (await ReadMaterialBalances(db, tx, player, ct)).GetValueOrDefault(item.Material);
            int ceiling = item.Material == "energy" ? energy.AbsoluteCap : CommerceCatalog.BalanceLimit;
            if (owned + totalGrant > ceiling) throw new EntryProblem(409, "resource_overflow");
            if (currencies.GetValueOrDefault(item.Currency) < totalPrice) throw new EntryProblem(409, "insufficient_currency");
            string operation = Guid.NewGuid().ToString("N");
            await BeginOperation(db, tx, player, operation, digest, ct);
            await CommerceDebit(db, tx, player, item.Currency, (int)totalPrice, operation, ct);
            if (item.Material == "energy") await energy.Change((int)totalGrant, operation, ct);
            else if (item.Material == "flags") await PlayerFlags.Change(db, tx, player, (int)totalGrant, ct);
            else await PostMaterial(db, tx, player, operation, item.Material, (int)totalGrant, ct);
            using (var insert = Command(db, tx, """
                INSERT INTO commerce_exchange(player_id,realm_id,request_id,category,offer_id,period_key,purchase_quantity,
                    cost_currency,cost_quantity,grant_resource,grant_quantity,fingerprint,receipt)
                VALUES(@player,@realm,@id,@category,@offer,@period,@quantity,@currency,@cost,@material,@grant,@digest,'{}');
                """, player))
            {
                insert.Parameters.AddWithValue("@id", id); insert.Parameters.AddWithValue("@category", quote.Category);
                insert.Parameters.AddWithValue("@offer", item.Id); insert.Parameters.AddWithValue("@period", period);
                insert.Parameters.AddWithValue("@quantity", command.Quantity); insert.Parameters.AddWithValue("@currency", item.Currency);
                insert.Parameters.AddWithValue("@cost", totalPrice); insert.Parameters.AddWithValue("@material", item.Material);
                insert.Parameters.AddWithValue("@grant", totalGrant); insert.Parameters.AddWithValue("@digest", digest);
                await insert.ExecuteNonQueryAsync(ct);
            }
            var receipt = new CommerceReceipt(id, item.Id, command.Quantity, await CommercePageFor(db, tx, player, quote, ct));
            using (var save = Command(db, tx, "UPDATE commerce_exchange SET receipt=@receipt WHERE player_id=@player AND realm_id=@realm AND request_id=@id;", player))
            {
                save.Parameters.AddWithValue("@id", id);
                save.Parameters.AddWithValue("@receipt", JsonSerializer.Serialize(receipt, CommerceCatalog.Json));
                await save.ExecuteNonQueryAsync(ct);
            }
            await OperationAudit.Record(db, tx, "shop.exchange", "arena_player", player, "shop_offer", item.Id, null, ct);
            return receipt;
        }, ct);
    }

    async Task<T> CommerceTransaction<T>(string player, Func<MySqlConnection, MySqlTransaction, Task<T>> work, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) throw new EntryProblem(503, "database_unavailable");
        await using var db = new MySqlConnection(connectionString);
        await db.OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await LockInventoryOwner(db, tx, player, ct);
        if (!await PlayerNicknameRegistry.InRealm(db, player, ct, tx)) throw new EntryProblem(403, "invalid_realm");
        await EnsureStarters(db, tx, player, ct);
        var result = await work(db, tx);
        await tx.CommitAsync(ct);
        return result;
    }

    static async Task<CommercePage> CommercePageFor(MySqlConnection db, MySqlTransaction tx, string player, CommerceQuote quote, CancellationToken ct)
    {
        var energy = await RankEnergy.Read(db, tx, player, ct);
        var currencies = await CommerceCurrencies(db, tx, player, energy, ct);
        var materials = await ReadMaterialBalances(db, tx, player, ct);
        long revision;
        using (var count = Command(db, tx, """
            SELECT (SELECT COUNT(*) FROM commerce_exchange WHERE player_id=@player AND realm_id=@realm)
                 + (SELECT COUNT(*) FROM inventory_artifact_material_entry WHERE player_id=@player AND realm_id=@realm)
                 + (SELECT COUNT(*) FROM summon_wallet_entry WHERE player_id=@player AND realm_id=@realm)
                 + (SELECT COUNT(*) FROM arena_tower_battle WHERE player_id=@player AND realm_id=@realm)
                 + (SELECT COUNT(*) FROM arena_tower_clear WHERE player_id=@player AND realm_id=@realm)
                 + (SELECT COUNT(*) FROM shop_exchange WHERE player_id=@player AND realm_id=@realm);
            """, player)) revision = Convert.ToInt64(await count.ExecuteScalarAsync(ct));
        var rows = new List<CommerceLine>();
        foreach (var item in quote.Items)
        {
            string period = ShopCatalog.PeriodKey(item.Period, DateTimeOffset.UtcNow);
            int used = item.Limit > 0 ? await CommerceBought(db, tx, player, quote.Category, item, period, ct) : 0;
            int remaining = item.Limit > 0 ? Math.Max(0, item.Limit - used) : 0;
            int owned = item.Material == "energy" ? energy.Balance : item.Material == "flags" ? (int)currencies["flags"]
                : item.Material == "skystones" ? (int)currencies["skystones"] : materials.GetValueOrDefault(item.Material);
            long max = 0;
            if (item.Payment == "exchange")
            {
                int ceiling = item.Material == "energy" ? energy.AbsoluteCap : CommerceCatalog.BalanceLimit;
                max = Math.Min(currencies.GetValueOrDefault(item.Currency) / item.Price,
                    Math.Max(0, ceiling - (long)owned) / item.Quantity);
                if (item.Limit > 0) max = Math.Min(max, remaining);
            }
            rows.Add(new(item.Id, item.Name, item.Material, item.Quantity, item.Price, item.Period, item.Limit, remaining,
                owned, item.Entries, item.Currency, item.Description, item.Icon, item.Payment, item.DisplayPrice, (int)max, item.BonusQuantity));
        }
        return new(currencies["conquest_point"], quote.Revision, quote.Category,
            currencies.Select(row => new CommerceCurrency(row.Key, row.Value,
                row.Key == "energy" ? checked(revision + energy.Revision) : revision,
                row.Key == "flags" ? PlayerFlags.NaturalCap : row.Key == "energy" ? energy.NaturalCap : 0)).ToArray(), rows.ToArray());
    }

    static async Task<Dictionary<string, long>> CommerceCurrencies(MySqlConnection db, MySqlTransaction tx, string player, RankEnergy energy, CancellationToken ct)
    {
        var materials = await ReadMaterialBalances(db, tx, player, ct);
        var balances = new Dictionary<string, long>(StringComparer.Ordinal)
        {
            ["friendship"] = materials.GetValueOrDefault("friendship"), ["leaf"] = materials.GetValueOrDefault("leif"),
            ["gold"] = materials.GetValueOrDefault("gold"), ["energy"] = energy.Balance,
            ["flags"] = await PlayerFlags.Read(db, tx, player, ct)
        };
        using var query = Command(db, tx, """
            SELECT COALESCE((SELECT skystones FROM summon_wallet_materials WHERE player_id=@player AND realm_id=@realm),0),
                   COALESCE((SELECT balance FROM arena_tower_wallet WHERE player_id=@player AND realm_id=@realm AND currency_id='conquest_point'),0);
            """, player);
        await using var row = await query.ExecuteReaderAsync(ct);
        await row.ReadAsync(ct);
        balances["skystones"] = row.GetInt32(0); balances["conquest_point"] = row.GetInt64(1);
        return balances;
    }

    static async Task CommerceDebit(MySqlConnection db, MySqlTransaction tx, string player, string currency, int amount, string operation, CancellationToken ct)
    {
        if (currency is "friendship" or "leaf")
        {
            await PostMaterial(db, tx, player, operation, currency == "leaf" ? "leif" : currency, -amount, ct);
            return;
        }
        if (currency == "skystones")
        {
            await DebitSkyStones(db, tx, player, amount, "shop-" + operation, ct);
            return;
        }
        using var debit = Command(db, tx, """
            UPDATE arena_tower_wallet SET balance=balance-@cost
            WHERE player_id=@player AND realm_id=@realm AND currency_id='conquest_point' AND balance>=@cost;
            """, player);
        debit.Parameters.AddWithValue("@cost", amount);
        if (await debit.ExecuteNonQueryAsync(ct) != 1) throw new EntryProblem(409, "insufficient_currency");
    }

    private static async Task DebitSkyStones(MySqlConnection db, MySqlTransaction tx, string player, int amount,
        string ledgerId, CancellationToken ct)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        using var debit = Command(db, tx, """
            UPDATE summon_wallet_materials SET skystones=skystones-@cost
            WHERE player_id=@player AND realm_id=@realm AND skystones>=@cost;
            """, player);
        debit.Parameters.AddWithValue("@cost", amount);
        if (await debit.ExecuteNonQueryAsync(ct) != 1) throw new EntryProblem(409, "insufficient_currency");
        await RunArtifactSql(db, tx, player, """
            INSERT INTO summon_wallet_entry(player_id,realm_id,operation_id,currency,amount,balance_after)
            SELECT @player,@realm,@operation,'skystones',-@cost,skystones FROM summon_wallet_materials
            WHERE player_id=@player AND realm_id=@realm;
            """, ct, ("@operation", ledgerId), ("@cost", amount));
    }

    static async Task<int> CommerceBought(MySqlConnection db, MySqlTransaction tx, string player, string category, CommerceItem item, string period, CancellationToken ct)
    {
        using var count = Command(db, tx, """
            SELECT COALESCE(SUM(purchase_quantity),0) +
              (SELECT COUNT(*) FROM shop_exchange WHERE player_id=@player AND realm_id=@realm AND @category='arena'
                AND shop_id='arena' AND offer_id=@offer AND period_key=@period)
            FROM commerce_exchange WHERE player_id=@player AND realm_id=@realm AND offer_id=@offer AND period_key=@period;
            """, player);
        count.Parameters.AddWithValue("@category", category); count.Parameters.AddWithValue("@offer", item.Id);
        count.Parameters.AddWithValue("@period", period);
        return Convert.ToInt32(await count.ExecuteScalarAsync(ct));
    }
}
