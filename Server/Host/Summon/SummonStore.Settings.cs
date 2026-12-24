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
internal sealed record StoneBalance(long DrawTotal, long StoneClaimed, int GoldTransmitStones, int Granted);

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

    // string player 是玩家编号，long ordinal 是首个未领的二十抽奖励序号（从 1 开始），CancellationToken ct 控制取消。
    // 返回 Task<StoneBalance>，在玩家锁内一次发放全部已完成期次，提交后返回累计进度、余额及本次实发数量。
    // 重试已领期次时 Granted 为 0，即使又完成了新期次也不代领。
    internal async Task<StoneBalance> ClaimStone(string player, long ordinal, CancellationToken ct)
    {
        if (ordinal < 1) throw new EntryProblem(400, "invalid_stone_claim");
        await using var db = await Open(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await InventoryStore.LockInventoryOwner(db, tx, player, ct);
        var wallet = await ReadWallet(db, tx, player, ct);
        int granted = 0;
        if (ordinal > wallet.StoneClaimed)
        {
            long completed = wallet.DrawTotal / 20;
            if (ordinal != wallet.StoneClaimed + 1 || ordinal > completed)
                throw new EntryProblem(409, "stone_unavailable");
            long pending = completed - wallet.StoneClaimed;
            if (pending > 1_000_000_000L - wallet.GoldTransmitStones) throw new EntryProblem(409, "resource_overflow");
            granted = checked((int)pending);
            using var update = Command(db, tx, player, """
                UPDATE summon_preferences SET stone_claimed=@completed WHERE player_id=@player AND realm_id=@realm;
                """, ("@completed", completed));
            await update.ExecuteNonQueryAsync(ct);
            wallet = wallet with { StoneClaimed = completed, GoldTransmitStones = wallet.GoldTransmitStones + granted };
            string operation = $"summon-stone-{ordinal}";
            await SetCurrencyBalance(db, tx, player, operation, "gold_transmit_stones", wallet.GoldTransmitStones, granted, ct);
            await OperationAudit.Record(db, tx, "summon.stone.claimed", "arena_player", player, "summon_reward", operation, null, ct);
        }
        await tx.CommitAsync(ct);
        return new StoneBalance(wallet.DrawTotal, wallet.StoneClaimed, wallet.GoldTransmitStones, granted);
    }

    // db/tx 为抽卡连接和事务，player/request 为玩家和请求号，entry/id 为本次抽中的模板和新实例号，
    // mask 为确认时的设置，rewards 汇总材料，ct 控制取消。返回 Task<SummonConversion?>，保留副本时返回空，折算时返回该卡实际收益。
    // 仅在背包中仍有同名物品时生效，不删除已有实例，不以历史图鉴或保管箱代替持有校验。
    private async Task<SummonConversion?> ConvertDuplicate(MySqlConnection db, MySqlTransaction tx, string player, string request,
        SummonEntry entry, string id, int mask, Dictionary<string, int> rewards, CancellationToken ct)
    {
        bool hero = entry.Kind == "hero";
        int bit = hero ? catalog.HeroElements[entry.TemplateId] switch
        {
            "fire" => 0, "ice" => 1, "wind" => 2, "light" => 3, "dark" => 4, _ => -1
        } : 10;
        if (bit < 0 || (mask & (1 << (bit + (entry.Stars - 3) * (hero ? 5 : 1)))) == 0) return null;
        using var held = Command(db, tx, player, hero
            ? "SELECT 1 FROM inventory_hero WHERE player_id=@player AND realm_id=@realm AND template_id=@template LIMIT 1"
            : "SELECT 1 FROM inventory_artifact WHERE player_id=@player AND realm_id=@realm AND template_id=@template LIMIT 1",
            ("@template", entry.TemplateId));
        if (await held.ExecuteScalarAsync(ct) == null) return null;

        // 同一十连只记一笔材料操作，所有收益随抽卡事务一起提交。
        if (rewards.Count == 0)
            await InventoryStore.BeginOperation(db, tx, player, request,
                SHA256.HashData(Encoding.UTF8.GetBytes("summon-duplicate:" + request)), ct);

        SummonConversion conversion;
        if (hero)
        {
            using var query = Command(db, tx, player,
                "SELECT base_gold,stones,flower_id,flowers FROM hero_transfer_config WHERE stars=@stars", ("@stars", entry.Stars));
            await using (var row = await query.ExecuteReaderAsync(ct))
            {
                if (!await row.ReadAsync(ct)) throw new EntryProblem(409, "hero_transfer_blocked");
                conversion = new SummonConversion(row.GetInt32(0), row.GetInt32(1), row.GetString(2), row.GetInt32(3));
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
            conversion = new SummonConversion(template.SellGold, Powder: template.SellPowder);
        }
        // 结算和显示共用同一份明细，重试时从原回执恢复，不按当前配置重算。
        Add("gold", conversion.Gold);
        Add("silverTransmitStones", conversion.SilverTransmitStones);
        Add(conversion.FlowerId, conversion.Flowers);
        Add("powder", conversion.Powder);
        return conversion;

        // key 是可选材料编号，value 是该张卡的数量。返回 void，仅将实发的正数量计入整单。
        void Add(string? key, int value)
        {
            if (key != null && value > 0) rewards[key] = checked(rewards.GetValueOrDefault(key) + value);
        }
    }
}
