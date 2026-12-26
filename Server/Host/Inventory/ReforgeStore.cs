using AstralOath.Server.Entry;
using MySqlConnector;

namespace AstralOath.Server.Inventory;

internal sealed partial class InventoryStore
{
    /// <summary>connection 和 tx 已持有 playerId 的库存锁。request 和 digest 复用装备幂等回执和材料流水，ct 负责取消。
    /// 返回成功变更标记。原地更新装备及副属性，版本、审计和提交由调用方统一处理。</summary>
    private static async Task<bool> ApplyReforge(MySqlConnection connection, MySqlTransaction tx, string playerId,
        EquipmentMutation request, byte[] digest, CancellationToken ct)
    {
        var items = await ReadEquipmentItems(connection, tx, playerId, null, ct, request.InstanceId);
        var item = items.SingleOrDefault() ?? throw new EntryProblem(404, "equipment_not_found");
        if (request.Slot != null && request.Slot != item.Slot) throw new EntryProblem(400, "equipment_slot_mismatch");
        var quote = EquipmentReforge.Preview(item) ?? throw new EntryProblem(409, "equipment_reforge_unavailable");
        var wallet = await ReadMaterialBalances(connection, tx, playerId, ct);
        if (wallet.GetValueOrDefault("gold") < EquipmentReforge.Gold)
            throw new EntryProblem(409, "equipment_gold_insufficient");
        if (wallet.GetValueOrDefault(EquipmentReforge.Material) < EquipmentReforge.Cost)
            throw new EntryProblem(409, "equipment_material_insufficient");
        if (await BeginOperation(connection, tx, playerId, request.RequestId!, digest, ct))
            throw new EntryProblem(409, "request_conflict");
        await PostMaterial(connection, tx, playerId, request.RequestId!, "gold", -EquipmentReforge.Gold, ct);
        await PostMaterial(connection, tx, playerId, request.RequestId!, EquipmentReforge.Material, -EquipmentReforge.Cost, ct);

        using var change = Command(connection, tx, """
            UPDATE inventory_equipment SET item_level=90, main_value=@main, enhancement_profile_id=@profile
            WHERE player_id=@player AND realm_id=@realm AND instance_id=@item AND item_level=85 AND enhance_level=15;
            """, playerId);
        change.Parameters.AddWithValue("@main", quote.MainValue);
        change.Parameters.AddWithValue("@profile", EquipmentReforge.Destination(item)!.Id);
        change.Parameters.AddWithValue("@item", item.InstanceId);
        if (await change.ExecuteNonQueryAsync(ct) != 1) throw new EntryProblem(409, "equipment_version_conflict");

        // 仅对原实例操作，保留 position。将从历史完整恢复的次数一并落库，零次强化的速度数值可保持不变。
        for (int i = 0; i < quote.Values.Length; i++)
        {
            var stat = item.Substats[i];
            using var row = new MySqlCommand("""
                UPDATE inventory_equipment_substat SET stat_value=@value, enhancement_count=@count
                WHERE instance_id=@item AND kind=@kind;
                """, connection, tx);
            row.Parameters.AddWithValue("@item", item.InstanceId);
            row.Parameters.AddWithValue("@kind", stat.Kind);
            row.Parameters.AddWithValue("@value", quote.Values[i]);
            row.Parameters.AddWithValue("@count", stat.EnhancementCount);
            if (await row.ExecuteNonQueryAsync(ct) != 1 && stat.Value != quote.Values[i])
                throw new EntryProblem(409, "equipment_version_conflict");
        }
        return true;
    }
}
