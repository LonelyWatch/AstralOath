using System.Data;
using System.Security.Cryptography;
using System.Text;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using MySqlConnector;

namespace AstralOath.Server.Summon;

internal sealed record SummonSettings(int AutoMask);
internal sealed record StoneClaim(long Ordinal);
internal sealed record StoneBalance(long DrawTotal, long StoneClaimed, int GoldTransmitStones);

internal sealed partial class SummonStore
{
    // player 为玩家，mask 依次存放三星、四星英雄五属性和两星级神器的开关，ct 为取消令牌。
    // 返回 Task<SummonSettings>，只更新自动处理设置，不覆盖领取和抽数。
    internal async Task<SummonSettings> SaveSettings(string player, int mask, CancellationToken ct)
    {
        if (mask is < 0 or >= 4096) throw new EntryProblem(400, "invalid_summon_settings");
        await using var db = await Open(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await InventoryStore.LockInventoryOwner(db, tx, player, ct);
        await ReadWallet(db, tx, player, ct);
        using var save = Command(db, tx, player, """
            INSERT INTO summon_preferences(player_id,realm_id,auto_mask) VALUES(@player,@realm,@mask)
            ON DUPLICATE KEY UPDATE auto_mask=@mask;
            """, ("@mask", mask));
        await save.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return new SummonSettings(mask);
    }

    // player 为玩家，ordinal 为从 1 开始的二十抽奖励序号，ct 控制取消。返回 Task<StoneBalance>。
    // 玩家锁串行化抽卡与发奖。重试已领期次只返回余额，不会自动领取下一期。
    internal async Task<StoneBalance> ClaimStone(string player, long ordinal, CancellationToken ct)
    {
        if (ordinal < 1) throw new EntryProblem(400, "invalid_stone_claim");
        await using var db = await Open(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await InventoryStore.LockInventoryOwner(db, tx, player, ct);
        var wallet = await ReadWallet(db, tx, player, ct);
        if (ordinal > wallet.StoneClaimed)
        {
            if (ordinal != wallet.StoneClaimed + 1 || ordinal > wallet.DrawTotal / 20)
                throw new EntryProblem(409, "stone_unavailable");
            if (wallet.GoldTransmitStones >= 1_000_000_000) throw new EntryProblem(409, "resource_overflow");
            using var update = Command(db, tx, player, """
                UPDATE summon_preferences SET stone_claimed=@ordinal WHERE player_id=@player AND realm_id=@realm;
                """, ("@ordinal", ordinal));
            await update.ExecuteNonQueryAsync(ct);
            wallet = wallet with { StoneClaimed = ordinal, GoldTransmitStones = wallet.GoldTransmitStones + 1 };
            string operation = $"summon-stone-{ordinal}";
            await SetCurrencyBalance(db, tx, player, operation, "gold_transmit_stones", wallet.GoldTransmitStones, 1, ct);
            await OperationAudit.Record(db, tx, "summon.stone.claimed", "arena_player", player, "summon_reward", operation, null, ct);
        }
        await tx.CommitAsync(ct);
        return new StoneBalance(wallet.DrawTotal, wallet.StoneClaimed, wallet.GoldTransmitStones);
    }

    // db/tx 为抽卡连接和事务，player/request 为玩家和请求号，entry/id 为本次抽中的模板和新实例号，
    // mask 为确认时的设置，rewards 汇总材料，ct 控制取消。返回 Task<bool> 指示该新副本是否已折算。
    // 仅在背包中仍有同名物品时生效，不删除已有实例，不以历史图鉴或保管箱代替持有校验。
    private async Task<bool> ConvertDuplicate(MySqlConnection db, MySqlTransaction tx, string player, string request,
        SummonEntry entry, string id, int mask, Dictionary<string, int> rewards, CancellationToken ct)
    {
        bool hero = entry.Kind == "hero";
        int bit = hero ? catalog.HeroElements[entry.TemplateId] switch
        {
            "fire" => 0, "ice" => 1, "wind" => 2, "light" => 3, "dark" => 4, _ => -1
        } : 10;
        if (bit < 0 || (mask & (1 << (bit + (entry.Stars - 3) * (hero ? 5 : 1)))) == 0) return false;
        using var held = Command(db, tx, player, hero
            ? "SELECT 1 FROM inventory_hero WHERE player_id=@player AND realm_id=@realm AND template_id=@template LIMIT 1"
            : "SELECT 1 FROM inventory_artifact WHERE player_id=@player AND realm_id=@realm AND template_id=@template LIMIT 1",
            ("@template", entry.TemplateId));
        if (await held.ExecuteScalarAsync(ct) == null) return false;

        // 同一十连只记一笔材料操作，所有收益随抽卡事务一起提交。
        if (rewards.Count == 0)
            await InventoryStore.BeginOperation(db, tx, player, request,
                SHA256.HashData(Encoding.UTF8.GetBytes("summon-duplicate:" + request)), ct);

        // key 为材料编号，value 为正数量。返回 void，在发货前按编号合并收益。
        void Add(string key, int value) => rewards[key] = checked(rewards.GetValueOrDefault(key) + value);
        if (hero)
        {
            using var query = Command(db, tx, player,
                "SELECT base_gold,stones,flower_id,flowers FROM hero_transfer_config WHERE stars=@stars", ("@stars", entry.Stars));
            await using (var row = await query.ExecuteReaderAsync(ct))
            {
                if (!await row.ReadAsync(ct)) throw new EntryProblem(409, "hero_transfer_blocked");
                Add("gold", row.GetInt32(0));
                Add("silverTransmitStones", row.GetInt32(1));
                Add(row.GetString(2), row.GetInt32(3));
            }
            using var record = Command(db, tx, player, """
                INSERT INTO inventory_hero_transfer(player_id,realm_id,request_id,instance_id,template_id,level,stars)
                VALUES(@player,@realm,@request,@id,@template,1,@stars);
                """, ("@request", request), ("@id", id), ("@template", entry.TemplateId), ("@stars", entry.Stars));
            await record.ExecuteNonQueryAsync(ct);
        }
        else
        {
            var template = catalog.Artifacts.Get(entry.TemplateId);
            Add("gold", template.SellGold);
            Add("powder", template.SellPowder);
        }
        return true;
    }
}
