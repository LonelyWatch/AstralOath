using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using MySqlConnector;

namespace AstralOath.Server.Summon;

internal sealed record GroupSelection(string? BannerId, string? Revision, string[]? HeroIds);
internal sealed record GroupExchange(string? BannerId, string? Revision, string? RequestId, string? OfferId, int Quantity = 1);
internal sealed record GroupOffer(string Id, string Kind, string TemplateId, int Quantity, string Currency, int Price,
    int Limit, int Purchased = 0);
internal sealed record GroupView(GroupCandidate[] Candidates, string[] HeroIds, bool Locked, bool ShopOnly,
    int Coins, int Powder, DateTimeOffset DrawEndUtc, DateTimeOffset? ShopEndUtc, GroupOffer[] Offers);

internal sealed record GroupProgress(GroupCandidate[] Selected, long Version, int Coins, DateTimeOffset? FirstDrawUtc,
    DateTimeOffset ActivationEndUtc)
{
    internal const int DrawDays = 14;
    internal const int ShopDays = 7;
    internal DateTimeOffset DrawEndUtc => FirstDrawUtc?.AddDays(DrawDays) ?? ActivationEndUtc;
    internal DateTimeOffset? ShopEndUtc => FirstDrawUtc?.AddDays(DrawDays + ShopDays);
}

internal sealed partial class SummonStore
{
    // 读取个人排期。db、tx 为已锁定玩家的连接和事务，player 为玩家编号，banner 为活动，ct 取消等待。
    // 返回 Task<GroupProgress?>，非组合池不访问数据库，未选择的组合池返回空名单。
    private static async Task<GroupProgress?> ReadGroup(MySqlConnection db, MySqlTransaction tx, string player,
        SummonBanner banner, CancellationToken ct)
    {
        if (banner.GroupCandidates == null) return null;
        var end = banner.EndUtc!.Value;
        using var query = Command(db, tx, player, """
            SELECT heroes, selection_version, coins, first_draw_utc FROM summon_group_progress
            WHERE player_id = @player AND realm_id = @realm AND period_id = @period;
            """, ("@period", PityKey(banner)));
        await using var row = await query.ExecuteReaderAsync(ct);
        if (!await row.ReadAsync(ct)) return new([], 0, 0, null, end);
        var selected = JsonSerializer.Deserialize<GroupCandidate[]>(row.GetString(0), SummonCatalog.JsonOptions)!;
        DateTimeOffset? firstDraw = row.IsDBNull(3) ? null : new DateTimeOffset(DateTime.SpecifyKind(row.GetDateTime(3), DateTimeKind.Utc));
        // 选人后若运营改了配对，未首抽者需要重新确认。已锁定者保留抽取当时的三对目标。
        if (firstDraw == null && selected.Except(banner.GroupCandidates).Any()) selected = [];
        return new(selected, row.GetInt64(1), row.GetInt32(2), firstDraw, end);
    }

    // 构建商品和限购信息。db、tx 为连接与事务，player 为玩家编号，banner 为排期，progress 为选择及余额，
    // now 为服务器时间，ct 取消等待。返回 Task<GroupView>，仅在首抽成功后开放兑换，粉末兑换随个人召唤结束。
    private static async Task<GroupView> GroupDetail(MySqlConnection db, MySqlTransaction tx, string player,
        SummonBanner banner, GroupProgress progress, DateTimeOffset now, CancellationToken ct)
    {
        var offers = new List<GroupOffer>();
        bool locked = progress.FirstDrawUtc != null;
        bool shopOnly = now >= progress.DrawEndUtc;
        if (locked)
        {
            var bought = new Dictionary<string, int>(StringComparer.Ordinal);
            using var query = Command(db, tx, player, """
                SELECT offer_id, SUM(quantity) FROM summon_group_purchase
                WHERE player_id = @player AND realm_id = @realm AND period_id = @period GROUP BY offer_id;
                """, ("@period", PityKey(banner)));
            await using (var rows = await query.ExecuteReaderAsync(ct))
                while (await rows.ReadAsync(ct)) bought.Add(rows.GetString(0), rows.GetInt32(1));
            foreach (var pair in progress.Selected) Add("hero", pair.HeroId, 1, 120, 0);
            foreach (var pair in progress.Selected) Add("artifact", pair.ArtifactId, 1, 100, 1);
            Add("material", "ma_est6e", 1, 20, 5);
            Add("material", "ma_est6j", 1, 25, 5);
            Add("material", "leaf", 2, 10, 5);
            Add("material", "gold", 12000, 1, 0);
            if (!shopOnly)
                foreach (var pair in progress.Selected) Add("artifact", pair.ArtifactId, 1, 240, 1, "powder");

            // 按币种单独统计限购。kind、template 为物品类型和编号，quantity 为每份数量，price 为单价，limit 为份数上限，currency 为支付货币。返回 void。
            void Add(string kind, string template, int quantity, int price, int limit, string currency = "coins")
            {
                string id = $"{currency}:{template}";
                offers.Add(new(id, kind, template, quantity, currency, price, limit, bought.GetValueOrDefault(id)));
            }
        }
        var balances = await InventoryStore.ReadMaterialBalances(db, tx, player, ct);
        // 客户端按英雄编号查配对。锁定后必须展示首抽时的快照，包括已退出后续排期的英雄。
        var candidates = banner.GroupCandidates!;
        if (locked)
        {
            var current = candidates;
            candidates = current.Select(x => progress.Selected.FirstOrDefault(p => p.HeroId == x.HeroId) ?? x)
                .Concat(progress.Selected.Where(p => !current.Any(x => x.HeroId == p.HeroId))).ToArray();
        }
        return new(candidates, progress.Selected.Select(x => x.HeroId).ToArray(), locked, shopOnly,
            progress.Coins, balances.GetValueOrDefault("powder"), progress.DrawEndUtc, progress.ShopEndUtc, offers.ToArray());
    }

    // 保存有序的三人组合。player 为登录玩家编号，input 包含排期、版本与英雄编号，ct 取消等待。
    // 返回 Task<SummonState>，含按最新组合计算的概率及版本。首抽后禁止改选。
    internal async Task<SummonState> SaveGroup(string player, GroupSelection input, CancellationToken ct)
    {
        if (input.HeroIds is not { Length: 3 } ids || ids.Distinct().Count() != 3)
            throw new EntryProblem(400, "invalid_group_selection");
        await using var db = await Open(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await InventoryStore.LockInventoryOwner(db, tx, player, ct);
        var now = clock.GetUtcNow();
        var schedule = await catalog.Scheduled(db, tx, ct);
        var banner = schedule.Active(now).SingleOrDefault(x => x.Id == input.BannerId && x.GroupCandidates != null)
            ?? throw new EntryProblem(409, "banner_unavailable");
        var wallet = await ReadWallet(db, tx, player, ct);
        var progress = (await ReadGroup(db, tx, player, banner, ct))!;
        if (progress.FirstDrawUtc != null) throw new EntryProblem(409, "group_locked");
        if (input.Revision != schedule.Revision(banner, wallet.Wishlist, group: progress))
            throw new EntryProblem(409, "banner_changed");
        var selected = ids.Select(id => banner.GroupCandidates!.SingleOrDefault(x => x.HeroId == id)
            ?? throw new EntryProblem(400, "invalid_group_selection")).ToArray();
        if (!selected.SequenceEqual(progress.Selected))
        {
            using var save = Command(db, tx, player, """
                INSERT INTO summon_group_progress (player_id, realm_id, period_id, heroes, selection_version)
                VALUES (@player, @realm, @period, @heroes, 1)
                ON DUPLICATE KEY UPDATE heroes = @heroes, selection_version = selection_version + 1;
                """, ("@period", PityKey(banner)), ("@heroes", JsonSerializer.Serialize(selected, SummonCatalog.JsonOptions)));
            await save.ExecuteNonQueryAsync(ct);
            await OperationAudit.Record(db, tx, "summon.group.selected", "arena_player", player, "summon_banner", banner.Id, null, ct);
        }
        var state = await State(db, tx, player, wallet, now, ct);
        await tx.CommitAsync(ct);
        return state;
    }

    // 在扣款事务里激活并增加硬币。db、tx 为连接与事务，player 为玩家编号，banner 为排期，progress 为原进度，
    // request 为抽取幂等号，count 为抽数，now 为服务器时间，ct 取消等待。返回 Task<GroupView> 供回执重放。
    private static async Task<GroupView> CreditGroupDraw(MySqlConnection db, MySqlTransaction tx, string player,
        SummonBanner banner, GroupProgress progress, string request, int count, DateTimeOffset now, CancellationToken ct)
    {
        if (progress.Coins > int.MaxValue - count) throw new EntryProblem(409, "resource_overflow");
        // 与 DATETIME(6) 对齐，确保重读和回执的截止时间严格一致。
        var first = progress.FirstDrawUtc ?? now.AddTicks(-(now.Ticks % 10));
        int coins = progress.Coins + count;
        using var save = Command(db, tx, player, """
            UPDATE summon_group_progress SET first_draw_utc = @first, coins = @coins
            WHERE player_id = @player AND realm_id = @realm AND period_id = @period;
            """, ("@first", first.UtcDateTime), ("@coins", coins), ("@period", PityKey(banner)));
        if (await save.ExecuteNonQueryAsync(ct) != 1) throw new EntryProblem(409, "group_selection_required");
        await WalletLedger(db, tx, player, request, "group_coins", count, coins, ct);
        return await GroupDetail(db, tx, player, banner, progress with { Coins = coins, FirstDrawUtc = first }, now, ct);
    }

    // 受理兑换。player 为登录玩家，input 含排期、版本、幂等号、商品和份数，ct 取消等待。
    // 返回 Task<SummonState> 表示提交后的最新余额和限购状态。重试同一请求只刷新状态，不再扣款发货。
    internal async Task<SummonState> ExchangeGroup(string player, GroupExchange input, CancellationToken ct)
    {
        string request = ParsedId(input.RequestId);
        if (input.Quantity is < 1 or > 1000 || input.Revision?.Length != 64 ||
            string.IsNullOrWhiteSpace(input.OfferId) || input.OfferId.Length > 48 ||
            string.IsNullOrWhiteSpace(input.BannerId) || input.BannerId.Length > 48)
            throw new EntryProblem(400, "invalid_summon_request");
        await using var db = await Open(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await InventoryStore.LockInventoryOwner(db, tx, player, ct);
        var now = clock.GetUtcNow();
        var wallet = await ReadWallet(db, tx, player, ct);
        var room = await ReadRoom(db, tx, player, ct);
        var digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            kind = "summon.group.exchange", input.BannerId, input.Revision, input.OfferId, input.Quantity
        }));
        bool replay;
        try { replay = await InventoryStore.BeginOperation(db, tx, player, request, digest, ct); }
        catch (EntryProblem problem) when (problem.Code == "request_conflict")
        {
            throw new EntryProblem(409, "group_request_conflict");
        }
        if (!replay)
        {
            var schedule = await catalog.Scheduled(db, tx, ct);
            var banner = schedule.Active(now, true).SingleOrDefault(x => x.Id == input.BannerId && x.GroupCandidates != null)
                ?? throw new EntryProblem(409, "group_shop_closed");
            var progress = (await ReadGroup(db, tx, player, banner, ct))!;
            if (progress.ShopEndUtc == null || now >= progress.ShopEndUtc) throw new EntryProblem(409, "group_shop_closed");
            if (input.Revision != schedule.Revision(banner, wallet.Wishlist, group: progress))
                throw new EntryProblem(409, "banner_changed");
            var group = await GroupDetail(db, tx, player, banner, progress, now, ct);
            var offer = group.Offers.SingleOrDefault(x => x.Id == input.OfferId)
                ?? throw new EntryProblem(409, "group_offer_unavailable");
            if (offer.Limit > 0 && input.Quantity > offer.Limit - offer.Purchased)
                throw new EntryProblem(409, "group_limit_reached");
            int cost = checked(offer.Price * input.Quantity);
            int amount = checked(offer.Quantity * input.Quantity);
            if (offer.Currency == "coins")
            {
                if (cost > group.Coins) throw new EntryProblem(409, "insufficient_group_coins");
                using var debit = Command(db, tx, player, """
                    UPDATE summon_group_progress SET coins = coins - @cost
                    WHERE player_id = @player AND realm_id = @realm AND period_id = @period;
                    """, ("@period", PityKey(banner)), ("@cost", cost));
                await debit.ExecuteNonQueryAsync(ct);
                await WalletLedger(db, tx, player, "group-" + request, "group_coins", -cost, group.Coins - cost, ct);
            }
            else
            {
                if (cost > group.Powder) throw new EntryProblem(409, "insufficient_powder");
                await InventoryStore.PostMaterial(db, tx, player, request, "powder", -cost, ct);
            }

            if (offer.Kind == "material")
            {
                string material = offer.TemplateId == "leaf" ? "leif" : offer.TemplateId;
                var materials = await InventoryStore.ReadMaterialBalances(db, tx, player, ct);
                if (materials.GetValueOrDefault(material) > int.MaxValue - amount)
                    throw new EntryProblem(409, "resource_overflow");
                await InventoryStore.PostMaterial(db, tx, player, request, material, amount, ct);
            }
            else
            {
                if (amount > (offer.Kind == "hero" ? room.Heroes : room.Artifacts))
                    throw new EntryProblem(409, "inventory_full");
                await RecordCollection(db, tx, player, new(offer.Kind, offer.TemplateId, 5, 0, 0, true), ct);
                for (int i = 0; i < amount; i++)
                    await Grant(db, tx, player, offer.Kind, offer.TemplateId, 5, Guid.NewGuid().ToString("N"), ct, "group");
            }
            using var purchase = Command(db, tx, player, """
                INSERT INTO summon_group_purchase
                    (player_id, realm_id, period_id, request_id, offer_id, quantity, cost, currency, purchased_utc)
                VALUES (@player, @realm, @period, @request, @offer, @quantity, @cost, @currency, @now);
                """, ("@period", PityKey(banner)), ("@request", request), ("@offer", offer.Id),
                ("@quantity", input.Quantity), ("@cost", cost), ("@currency", offer.Currency), ("@now", now.UtcDateTime));
            await purchase.ExecuteNonQueryAsync(ct);
            await OperationAudit.Record(db, tx, "summon.group.exchanged", "arena_player", player, "summon_request", request, null, ct);
        }
        var state = await State(db, tx, player, wallet, now, ct);
        await tx.CommitAsync(ct);
        return state;
    }
}
