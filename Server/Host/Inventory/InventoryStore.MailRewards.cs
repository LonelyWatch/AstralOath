using System.Security.Cryptography;
using System.Text;
using AstralOath.Server.Entry;
using AstralOath.Server.Mail;
using AstralOath.Server.Summon;
using MySqlConnector;

namespace AstralOath.Server.Inventory;
internal sealed partial class InventoryStore
{
    /// <summary>MySqlConnection connection、MySqlTransaction tx 持有玩家锁，string player 是玩家编号，MailReward[] rewards 是冻结奖励，
    /// string source 是领取来源，SummonStore summon 维护召唤钱包，CancellationToken ct 控制取消。返回 Task，同一事务入账或整体失败。</summary>
    internal static async Task GrantRewards(MySqlConnection connection, MySqlTransaction tx, string player, MailReward[] rewards, string source, SummonStore summon, CancellationToken ct)
    {
        await EnsureStarters(connection, tx, player, ct);
        var items = MailCatalog.Merge(rewards);
        // 两种竞技场货币分别归玩家旗帜时钟和竞技场钱包，不能写入通用材料或召唤钱包。
        if (items.Any(x => x.Kind == "currency" && x.Key is "flags" or "conquest"))
        {
            foreach (var reward in items.Where(x => x.Kind == "currency" && x.Key is "flags" or "conquest"))
            {
                if (reward.Key == "flags")
                    await PlayerFlags.Change(connection, tx, player, reward.Quantity, ct);
                else
                {
                    using var award = Command(connection, tx, """
                        INSERT INTO arena_tower_wallet(player_id,realm_id,currency_id,balance)
                        VALUES(@player,@realm,'conquest_point',@amount)
                        ON DUPLICATE KEY UPDATE balance=balance+@amount
                        """, player);
                    award.Parameters.AddWithValue("@amount", reward.Quantity);
                    await award.ExecuteNonQueryAsync(ct);
                    using var balance = Command(connection, tx, """
                        SELECT balance FROM arena_tower_wallet
                        WHERE player_id=@player AND realm_id=@realm AND currency_id='conquest_point'
                        """, player);
                    if (Convert.ToInt64(await balance.ExecuteScalarAsync(ct)) > 1_000_000_000)
                        throw new EntryProblem(409, "resource_overflow");
                }
            }
            items = items.Where(x => x.Kind != "currency" || x.Key is not ("flags" or "conquest")).ToArray();
        }
        await summon.CheckMailRewards(connection, tx, player, items, ct);
        var materials = items.Where(x => x.Kind == "material" && x.Key != "energy").ToArray();
        int energyQuantity = items.Where(x => (x.Kind is "material" or "energy") && x.Key == "energy").Sum(x => x.Quantity);
        var energy = energyQuantity > 0 ? await RankEnergy.Read(connection, tx, player, ct) : null;
        if (energy != null && energy.Balance + (long)energyQuantity > energy.AbsoluteCap)
            throw new EntryProblem(409, "resource_overflow");
        var balances = await ReadMaterialBalances(connection, tx, player, ct);
        foreach (var item in materials)
            if (balances.GetValueOrDefault(item.Key) + (long)item.Quantity > 1_000_000_000)
                throw new EntryProblem(409, "resource_overflow");
        var equipment = items.Where(x => x.Kind == "equipment").SelectMany(x => Enumerable.Repeat(x.Equipment ?? throw new InvalidDataException("Missing frozen equipment."), x.Quantity)).ToArray();
        int capacity = 0;
        if (equipment.Length > 0)
        {
            using (var create = Command(connection, tx, "INSERT INTO inventory_equipment_capacity(player_id,realm_id) VALUES(@player,@realm) ON DUPLICATE KEY UPDATE player_id=@player;", player))
                await create.ExecuteNonQueryAsync(ct);
            using var query = Command(connection, tx, "SELECT capacity-(SELECT COUNT(*) FROM inventory_equipment WHERE player_id=@player AND realm_id=@realm),capacity FROM inventory_equipment_capacity WHERE player_id=@player AND realm_id=@realm;", player);
            await using var reader = await query.ExecuteReaderAsync(ct);
            await reader.ReadAsync(ct);
            if (reader.GetInt32(0) < equipment.Length)
                throw new EntryProblem(409, "equipment_inventory_full");
            capacity = reader.GetInt32(1);
        }

        string operation = Guid.NewGuid().ToString("N");
        await BeginOperation(connection, tx, player, operation, SHA256.HashData(Encoding.UTF8.GetBytes(source)), ct);
        if (energy != null)
            await energy.Change(energyQuantity, operation, ct);
        foreach (var item in materials)
            await PostMaterial(connection, tx, player, operation, item.Key, item.Quantity, ct);
        foreach (var buff in items.Where(item => item.Kind == "buff"))
        {
            if (buff.Key != "dailyGoldBoost" || buff.Quantity != 1)
                throw new InvalidDataException("Invalid daily quest boost.");
            // A second letter adds time to a running effect. Its multiplier never stacks.
            using var boost = Command(connection, tx, """
                INSERT INTO daily_gold_boost(player_id,realm_id,expires_at)
                VALUES(@player,@realm,UTC_TIMESTAMP(6) + INTERVAL 1 HOUR)
                ON DUPLICATE KEY UPDATE expires_at=GREATEST(expires_at,UTC_TIMESTAMP(6)) + INTERVAL 1 HOUR
                """, player);
            await boost.ExecuteNonQueryAsync(ct);
        }
        await summon.PostMailRewards(connection, tx, player, items, operation, source, ct);
        if (equipment.Length > 0)
        {
            // One combined insertion gives every equipment piece a unique source_index across attachments.
            await InsertEquipment(connection, tx, player, capacity, equipment, source, ct);
            using var bump = Command(connection, tx, "UPDATE inventory_equipment_capacity SET revision=revision+1 WHERE player_id=@player AND realm_id=@realm;", player);
            await bump.ExecuteNonQueryAsync(ct);
        }
    }
}
