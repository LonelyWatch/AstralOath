using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Shop;
using AstralOath.Server.Mail;
using AstralOath.Server.Summon;
using MySqlConnector;

namespace AstralOath.Server.Inventory;

internal sealed partial class InventoryStore
{
    TimeProvider ShopTime => commerceClock ?? TimeProvider.System;

    internal Task<CommercePage> ReadShop(string player, string category, CancellationToken ct)
    {
        var source = CommerceCatalog.Get(category);
        return CommerceTransaction(player, async (db, tx) =>
        {
            var now = ShopTime.GetUtcNow();
            var energy = await RankEnergy.Read(db, tx, player, ct);
            var active = await ActiveShop(db, tx, player, source, energy.CurrentRank, now, ct);
            return await CommercePageFor(db, tx, player, active, energy, now, ct);
        }, ct);
    }

    async Task<CommerceQuote> ActiveShop(MySqlConnection db, MySqlTransaction tx, string player, CommerceQuote source,
        int rank, DateTimeOffset now, CancellationToken ct)
    {
        Dictionary<int, DateTimeOffset>? milestones = null;
        if (source.Category == "packs")
        {
            milestones = new();
            // A rank-up audit records the final rank. One XP award can cross several thresholds.
            // Accounts predating the audit use account creation time, never the opening of the shop.
            using var query = Command(db, tx, """
                SELECT levels.`rank`, COALESCE(MIN(a.occurred_at),p.created_at)
                FROM arena_player p CROSS JOIN player_rank_level_config levels
                LEFT JOIN game_operation_audit a ON a.actor_type='arena_player' AND a.actor_id=p.id
                  AND a.operation='account.rank_up' AND a.subject_type='account_rank'
                  AND CAST(a.subject_id AS UNSIGNED)>=levels.`rank`
                WHERE p.id=@player AND levels.`rank`<=@rank
                GROUP BY levels.`rank`,p.created_at
                """, player);
            query.Parameters.AddWithValue("@rank", rank);
            await using var reader = await query.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                milestones[reader.GetInt32(0)] = new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime(1), DateTimeKind.Utc));
        }
        var banners = source.Items.Any(item => item.Pickup) ? await commerceSummon!.CurrentBanners(db, tx, now, ct) : [];
        return CommerceCatalog.Active(source, now, Catalog, banners, rank, milestones);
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
            var source = CommerceCatalog.Offer(command.OfferId).Quote;
            if (walletOnly && source.Category != "wallet") throw new EntryProblem(400, "invalid_shop_offer");
            if (source.Category == "arena")
            {
                // Older arena orders have no request fingerprint or receipt to replay.
                using var legacy = Command(db, tx, """
                    SELECT 1 FROM shop_exchange WHERE player_id=@player AND realm_id=@realm AND request_id=@id;
                    """, player);
                legacy.Parameters.AddWithValue("@id", id);
                if (await legacy.ExecuteScalarAsync(ct) != null) throw new EntryProblem(409, "request_conflict");
            }
            var energy = await RankEnergy.Read(db, tx, player, ct);
            var now = ShopTime.GetUtcNow();
            var quote = await ActiveShop(db, tx, player, source, energy.CurrentRank, now, ct);
            if (quote.Revision != command.Revision) throw new EntryProblem(409, "quote_changed");
            var item = quote.Items.FirstOrDefault(x => x.Id == command.OfferId) ?? throw new EntryProblem(409, "quote_changed");
            if (item.Payment != "exchange") throw new EntryProblem(400, "invalid_shop_offer");
            if (item.RankLocked) throw new EntryProblem(409, "shop_rank_locked");
            string period = item.PeriodKey ?? ShopCatalog.PeriodKey(item.Period, now);
            var bought = await CommerceBought(db, tx, player, quote.Category, [item], now, ct);
            int used = bought.GetValueOrDefault(item.Id);
            if (item.Limit > 0 && command.Quantity > item.Limit - used) throw new EntryProblem(409, "shop_limit");
            long totalPrice = (long)item.Price * command.Quantity;
            long totalGrant = (long)item.Quantity * command.Quantity + (used == 0 ? item.BonusQuantity : 0);
            if (totalPrice > CommerceCatalog.BalanceLimit || totalGrant > CommerceCatalog.BalanceLimit)
                throw new EntryProblem(409, "resource_overflow");
            var currencies = await CommerceCurrencies(db, tx, player, energy, ct);
            if (currencies.GetValueOrDefault(item.Currency) < totalPrice) throw new EntryProblem(409, "insufficient_currency");
            var rewards = new List<CommerceReward> { new(item.Material, (int)totalGrant) };
            foreach (var extra in item.ExtraRewards ?? [])
            {
                long extraCount = (long)command.Quantity * extra.Quantity;
                if (extraCount > CommerceCatalog.BalanceLimit) throw new EntryProblem(409, "resource_overflow");
                rewards.Add(new(extra.Id, (int)extraCount));
            }
            string operation = Guid.NewGuid().ToString("N");
            await BeginOperation(db, tx, player, operation, digest, ct);
            if (totalPrice > 0) await CommerceDebit(db, tx, player, item.Currency, (int)totalPrice, operation, ct);
            string? deliveryId = null;
            if (quote.Category == "packs")
            {
                var items = (await GrowthBagFor(db, tx, player, ct)).Items.ToDictionary(row => row.ItemId);
                var attachments = rewards.Select(reward =>
                {
                    var info = items.GetValueOrDefault(reward.Id) ?? throw new EntryProblem(503, "shop_config_invalid");
                    return new MailReward(RewardKind(reward.Id), reward.Id, reward.Quantity, info.Name, info.Icon, []);
                }).ToArray();
                deliveryId = await commerceMail!.DeliverShopRewards(db, tx, player, item.Name, attachments, ct);
            }
            else
            {
                var attachments = new List<MailReward>();
                foreach (var reward in rewards)
                {
                    if (reward.Id == "energy")
                    {
                        if (energy.Balance + (long)reward.Quantity > energy.AbsoluteCap) throw new EntryProblem(409, "resource_overflow");
                        await energy.Change(reward.Quantity, operation, ct);
                    }
                    else if (reward.Id == "flags") await PlayerFlags.Change(db, tx, player, reward.Quantity, ct);
                    else if (item.Equipment is { } equipment)
                        attachments.Add(new("equipment", reward.Id, reward.Quantity, item.Name, item.Icon, [], Equipment: equipment));
                    else
                    {
                        bool artifact = Catalog.TryGet(reward.Id, out var template);
                        attachments.Add(new(artifact ? "artifact" : RewardKind(reward.Id), reward.Id, reward.Quantity,
                            template?.Name ?? "", template?.Icon ?? "", [], Stars: template?.Stars ?? 0));
                    }
                }
                if (attachments.Count != 0)
                    await GrantRewards(db, tx, player, attachments.ToArray(), "shop-" + operation, commerceSummon!, ct);
            }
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
            var receipt = new CommerceReceipt(id, item.Id, command.Quantity,
                await CommercePageFor(db, tx, player, quote, energy, now, ct), rewards.ToArray(), deliveryId);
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

    static async Task<CommercePage> CommercePageFor(MySqlConnection db, MySqlTransaction tx, string player, CommerceQuote quote,
        RankEnergy energy, DateTimeOffset now, CancellationToken ct)
    {
        var materials = await ReadMaterialBalances(db, tx, player, ct);
        var currencies = await CommerceCurrencies(db, tx, player, energy, ct, materials);
        long revision;
        using (var count = Command(db, tx, """
            SELECT (SELECT COUNT(*) FROM commerce_exchange WHERE player_id=@player AND realm_id=@realm)
                 + (SELECT COUNT(*) FROM inventory_artifact_material_entry WHERE player_id=@player AND realm_id=@realm)
                 + (SELECT COUNT(*) FROM summon_wallet_entry WHERE player_id=@player AND realm_id=@realm)
                 + (SELECT COUNT(*) FROM arena_tower_battle WHERE player_id=@player AND realm_id=@realm)
                 + (SELECT COUNT(*) FROM arena_tower_clear WHERE player_id=@player AND realm_id=@realm)
                 + (SELECT COUNT(*) FROM shop_exchange WHERE player_id=@player AND realm_id=@realm);
            """, player)) revision = Convert.ToInt64(await count.ExecuteScalarAsync(ct));
        var ownedArtifacts = new Dictionary<string, int>(StringComparer.Ordinal);
        if (quote.Items.Any(item => item.ArtifactId != null))
        {
            using var inventory = Command(db, tx, """
                SELECT template_id, COUNT(*) FROM inventory_artifact
                WHERE player_id=@player AND realm_id=@realm GROUP BY template_id;
                """, player);
            await using var reader = await inventory.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) ownedArtifacts[reader.GetString(0)] = reader.GetInt32(1);
        }
        var ownedEquipment = new Dictionary<string, int>(StringComparer.Ordinal);
        // An empty or not-yet-initialized bag always fits one single-purchase piece.
        int equipmentCapacity = 1;
        if (quote.Items.Any(item => item.Equipment != null))
        {
            using var inventory = Command(db, tx, """
                SELECT e.template_id, COUNT(*), c.capacity FROM inventory_equipment e
                JOIN inventory_equipment_capacity c ON c.player_id=e.player_id AND c.realm_id=e.realm_id
                WHERE e.player_id=@player AND e.realm_id=@realm GROUP BY e.template_id,c.capacity;
                """, player);
            await using var reader = await inventory.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                ownedEquipment[reader.GetString(0)] = reader.GetInt32(1);
                equipmentCapacity = reader.GetInt32(2);
            }
        }
        var bought = await CommerceBought(db, tx, player, quote.Category, quote.Items, now, ct);
        int artifactRoom = ArtifactCapacity - ownedArtifacts.Values.Sum();
        int equipmentRoom = equipmentCapacity - ownedEquipment.Values.Sum();
        var rows = new List<CommerceLine>();
        foreach (var item in quote.Items)
        {
            int used = bought.GetValueOrDefault(item.Id);
            int remaining = item.Limit > 0 ? Math.Max(0, item.Limit - used) : 0;
            int bonus = used == 0 ? item.BonusQuantity : 0;
            int owned = item.ArtifactId != null ? ownedArtifacts.GetValueOrDefault(item.ArtifactId)
                : item.Equipment != null ? ownedEquipment.GetValueOrDefault(item.Material)
                : (int)currencies.GetValueOrDefault(item.Material, materials.GetValueOrDefault(item.Material));
            long max = 0;
            if (item.Payment == "exchange" && !item.RankLocked)
            {
                int ceiling = item.Material == "energy" ? energy.AbsoluteCap : CommerceCatalog.BalanceLimit;
                long room = item.ArtifactId != null ? artifactRoom :
                    item.Equipment != null ? equipmentRoom :
                    quote.Category == "packs" ? CommerceCatalog.BalanceLimit : ceiling - (long)owned;
                max = Math.Min(item.Price == 0 ? item.Limit : currencies.GetValueOrDefault(item.Currency) / item.Price,
                    Math.Max(0, room - bonus) / item.Quantity);
                if (item.Limit > 0) max = Math.Min(max, remaining);
            }
            rows.Add(new(item.Id, item.Name, item.Material, item.Quantity, item.Price, item.Period, item.Limit, remaining,
                owned, item.Entries, item.Currency, item.Description, item.Icon, item.Payment, item.DisplayPrice, (int)max, bonus,
                item.ArtifactId, item.EndsAtUtc, item.ExtraRewards, item.RequiredRank, item.DurationDays, item.RankLocked, item.ListPrice,
                ShopCatalog.Preview(item.Equipment)));
        }
        return new(currencies["conquest_point"], quote.Revision, quote.Category,
            currencies.Select(row => new CommerceCurrency(row.Key, row.Value,
                row.Key == "energy" ? checked(revision + energy.Revision) : revision,
                row.Key == "flags" ? PlayerFlags.NaturalCap : row.Key == "energy" ? energy.NaturalCap : 0)).ToArray(), rows.ToArray(), now, energy.CurrentRank);
    }

    static async Task<Dictionary<string, long>> CommerceCurrencies(MySqlConnection db, MySqlTransaction tx,
        string player, RankEnergy energy, CancellationToken ct, Dictionary<string, int>? materials = null)
    {
        materials ??= await ReadMaterialBalances(db, tx, player, ct);
        var balances = new Dictionary<string, long>(StringComparer.Ordinal)
        {
            ["friendship"] = materials.GetValueOrDefault("friendship"),
            ["leaf"] = materials.GetValueOrDefault("leif"),
            ["voucher"] = materials.GetValueOrDefault("voucher"),
            ["powder"] = materials.GetValueOrDefault("powder"),
            ["silverTransmitStones"] = materials.GetValueOrDefault("silverTransmitStones"),
            ["gold"] = materials.GetValueOrDefault("gold"),
            ["energy"] = energy.Balance,
            ["flags"] = await PlayerFlags.Read(db, tx, player, ct)
        };
        using var query = Command(db, tx, """
            SELECT COALESCE(s.skystones,0),COALESCE(s.gold_transmit_stones,0),COALESCE(s.galaxy_bookmarks,0),
                   COALESCE(s.mystic_medals,0),COALESCE(w.bookmarks,0),COALESCE(w.epic_bookmarks,0),
                   COALESCE(a.balance,0)
            FROM arena_player p
            LEFT JOIN summon_wallet w ON w.player_id=p.id AND w.realm_id=@realm
            LEFT JOIN summon_wallet_materials s ON s.player_id=p.id AND s.realm_id=@realm
            LEFT JOIN arena_tower_wallet a ON a.player_id=p.id AND a.realm_id=@realm AND a.currency_id='conquest_point'
            WHERE p.id=@player;
            """, player);
        await using var row = await query.ExecuteReaderAsync(ct);
        await row.ReadAsync(ct);
        string[] wallet = ["skystones", "goldTransmitStones", "galaxyBookmarks", "mysticMedals", "bookmarks", "epicBookmarks", "conquest_point"];
        for (int i = 0; i < wallet.Length; i++) balances[wallet[i]] = row.GetInt64(i);
        return balances;
    }

    static string RewardKind(string id) => SummonStore.MailCurrencyKeys.Contains(id) ? "currency" : "material";

    async Task CommerceDebit(MySqlConnection db, MySqlTransaction tx, string player, string currency, int amount, string operation, CancellationToken ct)
    {
        if (currency is "friendship" or "leaf" or "gold" or "silverTransmitStones" or "powder" or "voucher")
        {
            await PostMaterial(db, tx, player, operation, currency == "leaf" ? "leif" : currency, -amount, ct);
            return;
        }
        if (currency == "goldTransmitStones")
        {
            await commerceSummon!.DebitTransmitStones(db, tx, player, amount, "shop-" + operation, ct);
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

    // One indexed quota query for the entire page, including purchases made via the old arena endpoint.
    static async Task<Dictionary<string, int>> CommerceBought(MySqlConnection db, MySqlTransaction tx,
        string player, string category, CommerceItem[] items, DateTimeOffset now, CancellationToken ct)
    {
        var bought = new Dictionary<string, int>(StringComparer.Ordinal);
        var tracked = items.Where(item => item.Limit > 0 || item.BonusQuantity > 0).ToArray();
        if (tracked.Length == 0) return bought;
        var keys = string.Join(",", tracked.Select((_, i) => $"(@offer{i},@period{i})"));
        var sql = $"""
            SELECT offer_id,SUM(purchase_quantity) FROM commerce_exchange
            WHERE player_id=@player AND realm_id=@realm AND (offer_id,period_key) IN ({keys})
            GROUP BY offer_id
            """;
        if (category == "arena")
            sql += $"""

                UNION ALL
                SELECT offer_id,COUNT(*) FROM shop_exchange
                WHERE player_id=@player AND realm_id=@realm AND shop_id='arena' AND (offer_id,period_key) IN ({keys})
                GROUP BY offer_id
                """;
        using var query = Command(db, tx, sql, player);
        for (int i = 0; i < tracked.Length; i++)
        {
            query.Parameters.AddWithValue("@offer" + i, tracked[i].Id);
            query.Parameters.AddWithValue("@period" + i, tracked[i].PeriodKey ?? ShopCatalog.PeriodKey(tracked[i].Period, now));
        }
        using var rows = await query.ExecuteReaderAsync(ct);
        while (await rows.ReadAsync(ct))
        {
            var id = rows.GetString(0);
            bought[id] = (int)Math.Min(int.MaxValue, rows.GetInt64(1) + bought.GetValueOrDefault(id));
        }
        return bought;
    }
}
