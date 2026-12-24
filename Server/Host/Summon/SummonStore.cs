using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Social;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using MySqlConnector;
using static AstralOath.Server.Summon.SummonPayment;

namespace AstralOath.Server.Summon;

internal sealed partial class SummonStore(string? connectionString, SummonCatalog catalog, bool development,
    TimeProvider clock, ChannelChatEvents? chatEvents = null)
{
    private const string Covenant = "covenant";

    // The caller holds the player row lock and includes the credit in its own transaction.
    internal async Task CreditSkystones(MySqlConnection db, MySqlTransaction tx, string player, string operation, int amount, CancellationToken ct)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        var wallet = await ReadWallet(db, tx, player, ct);
        if ((long)wallet.Skystones + amount > 1_000_000_000)
            throw new EntryProblem(409, "resource_overflow");
        await SetCurrencyBalance(db, tx, player, operation, "skystones", wallet.Skystones + amount, amount, ct);
    }

    internal async Task<SummonState> Read(string player, CancellationToken ct)
    {
        await using var connection = await Open(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await InventoryStore.LockInventoryOwner(connection, transaction, player, ct);
        var wallet = await ReadWallet(connection, transaction, player, ct);
        var state = await State(connection, transaction, player, wallet, clock.GetUtcNow(), ct);
        await transaction.CommitAsync(ct);
        return state;
    }

    internal async Task<SummonState> SaveWishlist(string player, SummonWishlist input, CancellationToken ct)
    {
        var wishlist = catalog.ValidateWishlist(input);
        await using var connection = await Open(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await InventoryStore.LockInventoryOwner(connection, transaction, player, ct);
        var wallet = await ReadWallet(connection, transaction, player, ct);
        using var update = Command(connection, transaction, player, """
            UPDATE summon_wallet SET wishlist = @wish WHERE player_id = @player AND realm_id = @realm;
            """, ("@wish", JsonSerializer.Serialize(wishlist, SummonCatalog.JsonOptions)));
        await update.ExecuteNonQueryAsync(ct);
        var state = await State(connection, transaction, player, wallet with { Wishlist = wishlist }, clock.GetUtcNow(), ct);
        await transaction.CommitAsync(ct);
        return state;
    }

    // player 为登录玩家，input 为版本、支付、抽数及请求号，ct 取消等待。返回 Task<SummonReceipt>，扣款、发货、首抽锁定和硬币在同一事务内完成。
    internal async Task<SummonReceipt> Draw(string player, SummonRequest input, CancellationToken ct)
    {
        string requestId = ParsedId(input.RequestId);
        if (input.Channel is < 1 or > 9999 || input.Count is < 1 or > 10 ||
            input.Count is not (1 or 10) && input.Payment != GalaxyBookmarks ||
            string.IsNullOrWhiteSpace(input.BannerId) || input.BannerId.Length > 48 ||
            input.Revision?.Length != 64 || input.Payment is not (Free or Bookmarks or EpicBookmarks or MysticMedals or GalaxyBookmarks or GalaxyBonus))
            throw new EntryProblem(400, "invalid_summon_request");

        await using var connection = await Open(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await InventoryStore.LockInventoryOwner(connection, transaction, player, ct);
        var now = clock.GetUtcNow();
        var existing = await ReadReceipt(connection, transaction, player, requestId, ct);
        if (existing != null)
        {
            if (existing.BannerId != input.BannerId || existing.Revision != input.Revision ||
                existing.Count != input.Count || existing.Payment != input.Payment || existing.Channel != input.Channel)
                throw new EntryProblem(409, "summon_request_conflict");
            await transaction.CommitAsync(ct);
            return existing;
        }

        var schedule = await catalog.Scheduled(connection, transaction, ct);
        var banner = schedule.Active(now, includeGroupTail: true).SingleOrDefault(x => x.Id == input.BannerId)
            ?? throw new EntryProblem(409, "banner_unavailable");
        var wallet = await ReadWallet(connection, transaction, player, ct);
        if (input.AutoMask != wallet.AutoMask) throw new EntryProblem(409, "summon_settings_changed");
        var progress = await ReadProgress(connection, transaction, player, banner, ct);
        var picks = progress.Picks;
        var group = await ReadGroup(connection, transaction, player, banner, ct);
        if (group != null && now >= group.DrawEndUtc) throw new EntryProblem(409, "banner_unavailable");
        if (group is { Selected.Length: 0 }) throw new EntryProblem(409, "group_selection_required");
        var revision = schedule.Revision(banner, wallet.Wishlist, picks, group);
        if (!string.Equals(revision, input.Revision, StringComparison.Ordinal))
            throw new EntryProblem(409, "banner_changed");

        DateOnly period = DateOnly.FromDateTime(catalog.LastReset(now).UtcDateTime);
        var quota = wallet.Quota.ForPeriod(period);
        int cost = Pay(banner, input, wallet, quota.Remaining(catalog.DailyFreeCount), progress);
        var entries = input.Payment == GalaxyBonus ? schedule.BonusEntries(banner, wallet.Wishlist) :
            schedule.Entries(banner, wallet.Wishlist, picks, group?.Selected);
        var room = await ReadRoom(connection, transaction, player, ct);
        bool hasHeroes = entries.Any(entry => entry.Kind == "hero");
        bool hasArtifacts = entries.Any(entry => entry.Kind == "artifact");
        int worstCaseRoom = Math.Min(hasHeroes ? room.Heroes : input.Count, hasArtifacts ? room.Artifacts : input.Count);
        if (Math.Min(room.Storage, input.Count) + Math.Min(worstCaseRoom, input.Count) < input.Count)
            throw new EntryProblem(409, "summon_storage_full");

        int misses = progress.Misses;
        var drawn = new List<SummonResult>(input.Count);
        var materials = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int position = 1; position <= input.Count; ++position)
        {
            var item = SummonCatalog.Select(entries, banner, ref misses, RandomNumberGenerator.GetInt32, picks.Stars);
            string id = Guid.NewGuid().ToString("N");
            bool isNew = await RecordCollection(connection, transaction, player, item, ct);
            if (!isNew && wallet.AutoMask != 0 && item.Stars is 3 or 4 &&
                await ConvertDuplicate(connection, transaction, player, requestId, item, id, wallet.AutoMask, materials, ct) is { } conversion)
            {
                drawn.Add(new SummonResult(position, item.Kind, item.TemplateId, item.Stars, id, false, false, true, conversion));
                continue;
            }
            bool inStorage = item.Kind == "hero" ? room.Heroes == 0 : room.Artifacts == 0;
            if (!inStorage)
            {
                await Grant(connection, transaction, player, item.Kind, item.TemplateId, item.Stars, id, ct);
                room = item.Kind == "hero" ? room with { Heroes = room.Heroes - 1 }
                    : room with { Artifacts = room.Artifacts - 1 };
            }
            drawn.Add(new SummonResult(position, item.Kind, item.TemplateId, item.Stars, id, isNew, inStorage));
        }

        if (materials.Count > 0)
        {
            var balances = await InventoryStore.ReadMaterialBalances(connection, transaction, player, ct);
            foreach (var (material, amount) in materials)
            {
                if (amount <= 0) continue;
                if ((long)balances.GetValueOrDefault(material) + amount > int.MaxValue)
                    throw new EntryProblem(409, "resource_overflow");
                await InventoryStore.PostMaterial(connection, transaction, player, requestId, material, amount, ct);
            }
        }

        if (input.Payment == Free)
        {
            quota = quota with { Used = quota.Used + 1 };
            await WriteQuota(connection, transaction, player, quota, requestId, -1, ct);
        }
        else if (input.Payment != GalaxyBonus)
        {
            int balance = Balance(wallet, input.Payment) - cost;
            wallet = input.Payment switch
            {
                Bookmarks => wallet with { Bookmarks = balance },
                EpicBookmarks => wallet with { EpicBookmarks = balance },
                MysticMedals => wallet with { MysticMedals = balance },
                GalaxyBookmarks => wallet with { GalaxyBookmarks = balance },
                _ => throw new EntryProblem(400, "invalid_payment")
            };
            await SetCurrencyBalance(connection, transaction, player, requestId, input.Payment, balance, -cost, ct);
        }

        if (banner.PityMisses > 0 || banner.BonusAfter > 0)
        {
            int previous = progress.Available(banner);
            progress = progress.AfterDraw(banner, input, misses);
            await WriteProgress(connection, transaction, player, banner, progress, ct);
            int available = progress.Available(banner);
            if (available != previous)
                await WalletLedger(connection, transaction, player, requestId, GalaxyBonus, available - previous, available, ct);
        }
        int remaining = quota.Remaining(catalog.DailyFreeCount);
        using (var add = Command(connection, transaction, player, """
            INSERT INTO summon_preferences(player_id,realm_id,draw_total) VALUES(@player,@realm,@count)
            ON DUPLICATE KEY UPDATE draw_total=draw_total+@count;
            """, ("@count", input.Count)))
            await add.ExecuteNonQueryAsync(ct);
        var groupView = group == null ? null :
            await CreditGroupDraw(connection, transaction, player, banner, group, requestId, input.Count, now, ct);
        var receipt = new SummonReceipt(requestId, banner.Id, revision, input.Count, input.Payment!, cost, wallet.Bookmarks,
            wallet.EpicBookmarks, remaining > 0, misses, drawn.ToArray(), input.Channel, wallet.MysticMedals, remaining,
            wallet.GalaxyBookmarks, progress.BonusProgress, progress.Available(banner), picks.Five, picks.Four, picks.Stars,
            banner.SelectByStars ? progress.BaseMisses : 0, progress.FourMisses, groupView, wallet.DrawTotal + input.Count,
            wallet.StoneClaimed, materials.Count == 0 ? null : materials);
        using (var save = Command(connection, transaction, player, """
            INSERT INTO summon_receipt (player_id, realm_id, request_id, receipt)
            VALUES (@player, @realm, @request, @receipt);
            """, ("@request", requestId), ("@receipt", JsonSerializer.Serialize(receipt, SummonCatalog.JsonOptions))))
            await save.ExecuteNonQueryAsync(ct);

        foreach (var result in drawn.Where(x => x.InStorage))
        {
            using var insert = Command(connection, transaction, player, """
                INSERT INTO summon_storage (instance_id, player_id, realm_id, request_id, draw_position, kind, template_id, stars)
                VALUES (@instance, @player, @realm, @request, @position, @kind, @template, @stars);
                """, ("@instance", result.InstanceId), ("@request", requestId), ("@position", result.Position),
                ("@kind", result.Kind), ("@template", result.TemplateId), ("@stars", result.Stars));
            await insert.ExecuteNonQueryAsync(ct);
        }
        await OperationAudit.Record(connection, transaction, "summon.draw.committed", "arena_player", player,
            "summon_request", requestId, null, ct);
        var broadcasts = drawn.Where(result => result.Stars == 5).ToArray();
        if (broadcasts.Length != 0)
        {
            await ChannelChatStore.LockOrder(connection, transaction, input.Channel, ct);
            foreach (var reward in broadcasts)
            {
                using var announcement = Command(connection, transaction, player, """
                    INSERT INTO channel_chat_message(realm_id,channel_no,player_id,kind,template_id,created_at)
                    VALUES (@realm,@channel,@player,@kind,@template,UTC_TIMESTAMP(6))
                    """, ("@channel", input.Channel), ("@kind", reward.Kind == "hero" ? "hero5" : "artifact5"),
                    ("@template", reward.TemplateId));
                await announcement.ExecuteNonQueryAsync(ct);
            }
        }
        await transaction.CommitAsync(ct);
        if (broadcasts.Length != 0) chatEvents?.Publish(EntryEndpoints.RealmId, input.Channel);
        return receipt;
    }

    internal async Task<SummonReceipt> Recover(string player, string? requestId, CancellationToken ct)
    {
        await using var connection = await Open(ct);
        return await ReadReceipt(connection, null, player, requestId == null ? null : ParsedId(requestId), ct)
            ?? throw new EntryProblem(404, "summon_receipt_missing");
    }

    // 汇总当前玩家可见的卡池。connection、transaction 为数据库连接和事务，player 为玩家编号，wallet 为钱包，
    // now 为服务器时间，ct 取消等待。返回 Task<SummonState>，包含个人抽取或兑换期内最近的状态切换时间。
    private async Task<SummonState> State(MySqlConnection connection, MySqlTransaction transaction, string player,
        Wallet wallet, DateTimeOffset now, CancellationToken ct)
    {
        var banners = new List<SummonBannerView>();
        var schedule = await catalog.Scheduled(connection, transaction, ct);
        var nextChange = schedule.NextBannerChangeUtc(now);
        foreach (var banner in schedule.Active(now, includeGroupTail: true))
        {
            var group = await ReadGroup(connection, transaction, player, banner, ct);
            GroupView? detail = null;
            var featured = banner.FeaturedHeroes!;
            if (group != null)
            {
                var end = group.ShopEndUtc ?? group.DrawEndUtc;
                if (now >= end) continue;
                var next = now < group.DrawEndUtc ? group.DrawEndUtc : end;
                if (nextChange == null || next < nextChange) nextChange = next;
                detail = await GroupDetail(connection, transaction, player, banner, group, now, ct);
                featured = group.Selected.Select(x => new SummonFeature(x.HeroId, x.HeroId + ".s3") { Stars = 5 }).ToArray();
            }
            var progress = await ReadProgress(connection, transaction, player, banner, ct);
            var picks = progress.Picks;
            banners.Add(new SummonBannerView(banner.Id, schedule.Revision(banner, wallet.Wishlist, picks, group), banner.Title,
                picks.Five ?? featured.FirstOrDefault()?.HeroId, banner.FeaturedArtifact, progress.Misses,
                banner.GuaranteeAfter(picks.Stars), banner.BookmarksPerDraw, banner.DailyFree, banner.AllowsEpicBookmarks, banner.UsesWishlist,
                banner.StartUtc, group?.DrawEndUtc ?? banner.EndUtc, schedule.Entries(banner, wallet.Wishlist, picks, group?.Selected), featured, banner.Payment,
                picks.Five, picks.Four, picks.Stars, banner.SelectByStars ? progress.BaseMisses : 0, progress.FourMisses,
                banner.SelectByStars ? banner.PityMisses : 0, banner.FourPityMisses, progress.BonusProgress,
                banner.BonusAfter, progress.Available(banner), schedule.BonusEntries(banner, wallet.Wishlist), detail));
        }
        var reset = catalog.LastReset(now);
        var wishes = await ReadWishCandidates(connection, transaction, player, banners, ct);
        int remaining = wallet.Quota.ForPeriod(DateOnly.FromDateTime(reset.UtcDateTime)).Remaining(catalog.DailyFreeCount);
        return new SummonState(now, remaining > 0, reset.AddDays(1),
            wallet.Bookmarks, wallet.EpicBookmarks, wallet.GoldTransmitStones, wallet.GalaxyBookmarks,
            wallet.MysticMedals, wallet.Skystones, wallet.Wishlist.Heroes!, wallet.Wishlist.Artifacts!,
            catalog.WishHeroCandidates, catalog.WishArtifactCandidates,
            wishes.Owned, wishes.Acquired, banners.ToArray(), nextChange, remaining, wallet.DrawTotal,
            wallet.StoneClaimed, wallet.AutoMask);
    }

    // Both draws and mail claims hold the inventory owner lock through commit. Never accrue unused days.
    private readonly record struct DailyQuota(DateOnly Period, int Used, int Bonus)
    {
        internal DailyQuota ForPeriod(DateOnly period) => Period == period ? this : new(period, 0, 0);
        internal int Remaining(int allowance) => Math.Max(0, checked(allowance + Bonus - Used));
    }

    private async Task WriteQuota(MySqlConnection db, MySqlTransaction tx, string player, DailyQuota quota,
        string operation, int delta, CancellationToken ct)
    {
        using var update = Command(db, tx, player, """
            UPDATE summon_wallet SET free_period = @period, free_used = @used, free_bonus = @bonus
            WHERE player_id = @player AND realm_id = @realm;
            """, ("@period", quota.Period), ("@used", quota.Used), ("@bonus", quota.Bonus));
        await update.ExecuteNonQueryAsync(ct);
        await WalletLedger(db, tx, player, operation, Free, delta, quota.Remaining(catalog.DailyFreeCount), ct);
    }

    private static int Balance(Wallet wallet, string? payment) => payment switch
    {
        Bookmarks => wallet.Bookmarks,
        EpicBookmarks => wallet.EpicBookmarks,
        MysticMedals => wallet.MysticMedals,
        GalaxyBookmarks => wallet.GalaxyBookmarks,
        _ => throw new EntryProblem(400, "invalid_payment")
    };

    private static int Pay(SummonBanner banner, SummonRequest request, Wallet wallet, int remaining, BannerProgress progress)
    {
        if (request.Payment == GalaxyBonus)
        {
            if (banner.Payment != GalaxyBookmarks || request.Count != 1) throw new EntryProblem(400, "invalid_payment");
            if (progress.Available(banner) == 0) throw new EntryProblem(409, "galaxy_bonus_unavailable");
            return 0;
        }
        if (request.Payment == Free)
        {
            if (banner.Id != Covenant || !banner.DailyFree || request.Count != 1)
                throw new EntryProblem(400, "invalid_payment");
            if (remaining == 0) throw new EntryProblem(409, "daily_summon_used");
            return 0;
        }
        if (request.Payment != banner.Payment && !(request.Payment == EpicBookmarks && banner.AllowsEpicBookmarks))
            throw new EntryProblem(400, "invalid_payment");
        if (request.Payment == GalaxyBookmarks && request.Count > banner.BonusAfter - progress.BonusProgress)
            throw new EntryProblem(409, "galaxy_bonus_available");
        // A stale paid quote must never consume bookmarks after a reset or a simultaneous mail claim.
        if (banner.Id == Covenant && banner.DailyFree && request.Count == 1 && remaining > 0)
            throw new EntryProblem(409, "daily_summon_available");
        int amount = checked(request.Count * banner.BookmarksPerDraw);
        if (Balance(wallet, request.Payment) < amount)
            throw new EntryProblem(409, "insufficient_bookmarks");
        return amount;
    }

    private static async Task<SummonReceipt?> ReadReceipt(MySqlConnection connection, MySqlTransaction? transaction,
        string player, string? request, CancellationToken ct)
    {
        const string owner = "SELECT receipt FROM summon_receipt WHERE player_id = @player AND realm_id = @realm ";
        using var read = request == null
            ? Command(connection, transaction, player, owner + "ORDER BY issue_order DESC LIMIT 1;")
            : Command(connection, transaction, player, owner + "AND request_id = @request;", ("@request", request));
        return await read.ExecuteScalarAsync(ct) is string json
            ? JsonSerializer.Deserialize<SummonReceipt>(json, SummonCatalog.JsonOptions)
            : null;
    }

    internal static string PityKey(SummonBanner banner)
    {
        // Selectable offers retain both counters even when their roster changes (migration 078).
        string heroes = banner.SelectByStars ? "" :
            string.Join(',', banner.FeaturedHeroes!.Select(x => x.HeroId).Order(StringComparer.Ordinal));
        return Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            string.Join('|', banner.Id, heroes, banner.StartUtc?.ToUniversalTime().ToString("O")))))[..48];
    }

    private async Task<Wallet> ReadWallet(MySqlConnection connection, MySqlTransaction transaction, string player,
        CancellationToken ct)
    {
        const string select = """
            SELECT bookmarks, epic_bookmarks, free_period, wishlist,
                   COALESCE(gold_transmit_stones, 0), COALESCE(galaxy_bookmarks, 0),
                   COALESCE(mystic_medals, 0), COALESCE(skystones, 0), free_used, free_bonus,
                   COALESCE(draw_total, 0), COALESCE(stone_claimed, 0), COALESCE(auto_mask, 0)
            FROM summon_wallet LEFT JOIN summon_wallet_materials USING (player_id, realm_id)
            LEFT JOIN summon_preferences USING (player_id, realm_id)
            WHERE player_id = @player AND realm_id = @realm;
            """;
        using (var current = Command(connection, transaction, player, select))
        {
            await using var reader = await current.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
                return new Wallet(reader.GetInt32(0), reader.GetInt32(1),
                    new DailyQuota(reader.IsDBNull(2) ? default : DateOnly.FromDateTime(reader.GetDateTime(2)),
                        reader.GetInt32(8), reader.GetInt32(9)),
                    catalog.RestoreWishlist(reader.IsDBNull(3) ? null :
                        JsonSerializer.Deserialize<SummonWishlist>(reader.GetString(3), SummonCatalog.JsonOptions)),
                    reader.GetInt32(4), reader.GetInt32(5), reader.GetInt32(6), reader.GetInt32(7),
                    reader.GetInt64(10), reader.GetInt64(11), reader.GetInt32(12));
        }

        int starter = 0;
        if (development)
        {
            using var account = Command(connection, transaction, player, "SELECT player_id FROM entry_account WHERE player_id = @player;");
            if (await account.ExecuteScalarAsync(ct) == null) starter = catalog.DevelopmentBooks;
        }
        using (var create = Command(connection, transaction, player, """
            INSERT INTO summon_wallet (player_id, realm_id, bookmarks) VALUES (@player, @realm, @books);
            """, ("@books", starter)))
            await create.ExecuteNonQueryAsync(ct);
        if (starter > 0)
            await WalletLedger(connection, transaction, player, "development-starter", Bookmarks, starter, starter, ct);
        return new Wallet(starter, 0, default, catalog.DefaultWishlist(), 0, 0, 0, 0);
    }

    private static async Task WalletLedger(MySqlConnection connection, MySqlTransaction transaction, string player,
        string operationId, string currency, int amount, int balance, CancellationToken ct)
    {
        using var entry = Command(connection, transaction, player, """
            INSERT INTO summon_wallet_entry (player_id, realm_id, operation_id, currency, amount, balance_after)
            VALUES (@player, @realm, @operation, @currency, @amount, @balance);
            """, ("@operation", operationId), ("@currency", currency), ("@amount", amount), ("@balance", balance));
        await entry.ExecuteNonQueryAsync(ct);
    }

    private async Task<MySqlConnection> Open(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) throw new EntryProblem(503, "database_unavailable");
        var connection = new MySqlConnection(connectionString);
        try { await connection.OpenAsync(ct); return connection; }
        catch { await connection.DisposeAsync(); throw; }
    }

    private static string ParsedId(string? id) => Guid.TryParseExact(id, "N", out Guid value) && value != Guid.Empty
        ? value.ToString("N") : throw new EntryProblem(400, "invalid_request_id");

    private static MySqlCommand Command(MySqlConnection connection, MySqlTransaction? transaction, string player,
        string sql, params (string Name, object? Value)[] args)
    {
        var command = new MySqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@player", player);
        command.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        foreach (var arg in args) command.Parameters.AddWithValue(arg.Name, arg.Value);
        return command;
    }

    private sealed record Wallet(int Bookmarks, int EpicBookmarks, DailyQuota Quota, SummonWishlist Wishlist,
        int GoldTransmitStones, int GalaxyBookmarks, int MysticMedals, int Skystones,
        long DrawTotal = 0, long StoneClaimed = 0, int AutoMask = 0);
}

internal sealed record SummonRequest(string? RequestId, string? BannerId, string? Revision, int Count, string? Payment, int Channel = 1, int AutoMask = 0);
internal sealed record SummonBannerView(string Id, string Revision, string Title, string? FeaturedHero, string? FeaturedArtifact,
    int Misses, int GuaranteeAfter, int BookmarksPerDraw, bool DailyFree, bool AllowsEpicBookmarks, bool UsesWishlist,
    DateTimeOffset? StartUtc, DateTimeOffset? EndUtc, SummonEntry[] Entries, SummonFeature[] FeaturedHeroes, string Payment,
    string? SelectedFive, string? SelectedFour, int GuaranteeStars, int FiveMisses, int FourMisses, int FiveGuaranteeAfter,
    int FourGuaranteeAfter, int BonusProgress, int BonusAfter, int BonusAvailable, SummonEntry[] BonusEntries, GroupView? Group = null);
internal sealed record SummonState(DateTimeOffset ServerTimeUtc, bool FreeAvailable, DateTimeOffset FreeResetUtc,
    int Bookmarks, int EpicBookmarks, int GoldTransmitStones, int GalaxyBookmarks, int MysticMedals, int Skystones,
    string[] WishHeroes, string[] WishArtifacts, string[] WishHeroCandidates,
    string[] WishArtifactCandidates, string[] OwnedWishIds, string[] AcquiredWishIds, SummonBannerView[] Banners, DateTimeOffset? NextBannerChangeUtc, int FreeRemaining,
    long DrawTotal = 0, long StoneClaimed = 0, int AutoMask = 0);
internal sealed record SummonReceipt(string RequestId, string BannerId, string Revision, int Count, string Payment,
    int Cost, int Bookmarks, int EpicBookmarks, bool FreeAvailable, int Misses, SummonResult[] Results, int Channel = 1,
    int MysticMedals = 0, int FreeRemaining = 0, int GalaxyBookmarks = 0, int BonusProgress = 0, int BonusAvailable = 0,
    string? SelectedFive = null, string? SelectedFour = null, int GuaranteeStars = 0, int FiveMisses = 0, int FourMisses = 0, GroupView? Group = null,
    long DrawTotal = 0, long StoneClaimed = 0, Dictionary<string, int>? ConvertedMaterials = null);
internal sealed record SummonResult(int Position, string Kind, string TemplateId, int Stars, string InstanceId,
    bool IsNew, bool InStorage, bool Converted = false, SummonConversion? Conversion = null);
// 保存成交时的明细。旧回执保留 Converted 和整单合计，缺失的单卡明细保持为空。
internal sealed record SummonConversion(int Gold, int SilverTransmitStones = 0, string? FlowerId = null, int Flowers = 0, int Powder = 0);
