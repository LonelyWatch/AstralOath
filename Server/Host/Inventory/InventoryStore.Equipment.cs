using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using MySqlConnector;

namespace AstralOath.Server.Inventory;

internal sealed partial class InventoryStore
{
    private static readonly Lazy<IReadOnlyList<TrainingEquipment>> TrainingItems = new(TrainingEquipment.Read);
    internal static string[] DevelopmentEquipmentIds => TrainingItems.Value.Select(item => item.TemplateId).Distinct().ToArray();

    internal Task<EquipmentInventory> ReadEquipment(string playerId, CancellationToken cancellation) =>
        EquipmentTransaction(playerId, null, cancellation);

    internal async Task<long> ReadEquipmentVersion(string playerId, CancellationToken cancellation)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new EntryProblem(503, "database_unavailable");
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(cancellation);
        using var query = Command(connection, null, """
            SELECT revision FROM inventory_equipment_capacity WHERE player_id = @player AND realm_id = @realm;
            """, playerId);
        return Convert.ToInt64(await query.ExecuteScalarAsync(cancellation));
    }

    /// <summary>校验并规范化背包变更。playerId（string）为玩家，request（EquipmentMutation）为操作内容，
    /// cancellation（CancellationToken）控制取消。返回 Task&lt;EquipmentInventory&gt;，完成时提供已提交的背包快照。</summary>
    internal Task<EquipmentInventory> ChangeEquipment(string playerId, EquipmentMutation request, CancellationToken cancellation)
    {
        if (request.ExpectedVersion is null or < 0)
            throw new EntryProblem(400, "invalid_equipment_operation");
        if (request.Action == "unequipAll")
        {
            if (!string.IsNullOrEmpty(request.InstanceId) || !string.IsNullOrEmpty(request.Slot) || request.Changes is { Length: > 0 })
                throw new EntryProblem(400, "invalid_equipment_operation");
            return EquipmentTransaction(playerId, request with
            {
                RequestId = CanonicalId(request.RequestId), HeroInstanceId = CanonicalId(request.HeroInstanceId),
                InstanceId = null, Slot = null, Changes = null
            }, cancellation);
        }
        if (request.Action is "loadout" or "sellBatch")
        {
            bool sale = request.Action == "sellBatch";
            if (request.Changes is not { Length: > 0 } rows ||
                (sale ? !string.IsNullOrEmpty(request.HeroInstanceId) : rows.Length > 6) ||
                !string.IsNullOrEmpty(request.InstanceId) || !string.IsNullOrEmpty(request.Slot))
                throw new EntryProblem(400, "invalid_equipment_operation");
            var slots = new HashSet<string>(StringComparer.Ordinal);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var changes = new List<EquipmentChange>(rows.Length);
            foreach (var row in rows)
            {
                if (row == null || string.IsNullOrEmpty(row.Slot) || (!sale && !slots.Add(row.Slot)))
                    throw new EntryProblem(400, "invalid_equipment_operation");
                var id = CanonicalId(row.InstanceId);
                if (!ids.Add(id)) throw new EntryProblem(400, "invalid_equipment_operation");
                changes.Add(new EquipmentChange(row.Slot, id));
            }
            // 出售允许多件同部位装备，按实例排序。换装沿用部位排序，保证重排勾选顺序也能重放回执。
            return EquipmentTransaction(playerId, request with
            {
                RequestId = CanonicalId(request.RequestId), HeroInstanceId = sale ? null : CanonicalId(request.HeroInstanceId),
                InstanceId = null, Slot = null,
                Changes = changes.OrderBy(c => sale ? c.InstanceId : c.Slot, StringComparer.Ordinal).ToArray()
            }, cancellation);
        }
        return EquipmentTransaction(playerId, NormalizeSingleEquipment(request), cancellation);
    }

    /// <summary>request（EquipmentMutation）是单件装备变更。返回 EquipmentMutation，统一两种回执下的参数检查和实例编号。</summary>
    private static EquipmentMutation NormalizeSingleEquipment(EquipmentMutation request)
    {
        if (request.Action is not ("equip" or "unequip" or "lock" or "unlock" or "sell" or "reforge") || request.Changes is { Length: > 0 })
            throw new EntryProblem(400, "invalid_equipment_operation");
        return request with
        {
            RequestId = CanonicalId(request.RequestId),
            InstanceId = CanonicalId(request.InstanceId), Changes = null,
            HeroInstanceId = request.Action is "lock" or "unlock" or "sell" or "reforge" ? null : CanonicalId(request.HeroInstanceId)
        };
    }

    /// <summary>在玩家库存锁内读取或更新装备。playerId（string）为玩家，request（EquipmentMutation?）为空时仅读取，
    /// cancellation（CancellationToken）控制取消。返回 Task&lt;EquipmentInventory&gt;，完成时提供快照或同请求的已存回执。</summary>
    private Task<EquipmentInventory> EquipmentTransaction(string playerId, EquipmentMutation? request,
        CancellationToken cancellation) =>
        EquipmentTransaction(playerId, request, cancellation, async (connection, tx, capacity, version) =>
        {
            var items = await ReadEquipmentItems(connection, tx, playerId, null, cancellation);
            return new EquipmentInventory(capacity, items.Count, version, items,
                await ReadEquipmentEnhancementBalances(connection, tx, playerId, items, cancellation));
        });

    /// <summary>playerId（string）为玩家，request（EquipmentMutation）为上锁或解锁动作，cancellation（CancellationToken）控制取消。
    /// 返回 Task&lt;EquipmentLockDelta&gt;，完成时仅提供已提交的单件保护状态与版本，无需读取整份背包。</summary>
    internal Task<EquipmentLockDelta> ChangeEquipmentLock(string playerId, EquipmentMutation request, CancellationToken cancellation)
    {
        if (request.Action is not ("lock" or "unlock") || request.ExpectedVersion is not long previous || previous < 0)
            throw new EntryProblem(400, "invalid_equipment_operation");
        var normalized = NormalizeSingleEquipment(request);
        return EquipmentTransaction(playerId, normalized, cancellation, (_, _, _, version) =>
            Task.FromResult(new EquipmentLockDelta(request.Action, normalized.InstanceId!, normalized.RequestId!, previous, version)));
    }

    /// <summary>在同一事务校验版本、更新和保存幂等回执。playerId（string）是玩家，request（EquipmentMutation?）为空表示仅读取，
    /// cancellation（CancellationToken）控制取消，receipt（Func）根据连接、事务、容量与提交版本构造结果。
    /// 返回 Task&lt;T&gt;，完成时提供本次或已保存的同类型回执。</summary>
    private async Task<T> EquipmentTransaction<T>(string playerId, EquipmentMutation? request, CancellationToken cancellation,
        Func<MySqlConnection, MySqlTransaction, int, long, Task<T>> receipt) where T : class
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new EntryProblem(503, "database_unavailable");
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(cancellation);
        await using var tx = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellation);
        await LockInventoryOwner(connection, tx, playerId, cancellation);
        await EnsureStarters(connection, tx, playerId, cancellation);
        using (var header = Command(connection, tx, """
            INSERT INTO inventory_equipment_capacity (player_id, realm_id) VALUES (@player, @realm)
            ON DUPLICATE KEY UPDATE player_id = @player;
            """, playerId))
            await header.ExecuteNonQueryAsync(cancellation);
        int capacity;
        long version;
        bool granted;
        using (var header = Command(connection, tx, """
            SELECT capacity, revision, training_granted FROM inventory_equipment_capacity
            WHERE player_id = @player AND realm_id = @realm;
            """, playerId))
        await using (var reader = await header.ExecuteReaderAsync(cancellation))
        {
            if (!await reader.ReadAsync(cancellation)) throw new InvalidDataException("Missing equipment header.");
            capacity = reader.GetInt32(0);
            version = reader.GetInt64(1);
            granted = reader.GetBoolean(2);
        }

        if (development && grantTrainingEquipment && !granted)
        {
            await GrantTrainingEquipment(connection, tx, playerId, capacity, cancellation);
            version++;
        }
        byte[]? digest = null;
        if (request != null)
        {
            // 保留完整快照请求原有指纹。增量模式单独标识，跨模式复用请求号必须在读回执时拒绝。
            digest = SHA256.HashData(typeof(T) == typeof(EquipmentLockDelta)
                ? JsonSerializer.SerializeToUtf8Bytes(new { LockDelta = 1, Request = request })
                : JsonSerializer.SerializeToUtf8Bytes(request));
            var saved = await ReadEquipmentReceipt<T>(connection, tx, playerId, request.RequestId!, digest, cancellation);
            if (saved != null)
            {
                await tx.CommitAsync(cancellation);
                return saved;
            }
            if (request.ExpectedVersion != version) throw new EntryProblem(409, "equipment_version_conflict");
            if (request.Action == "sellBatch" && request.Changes!.Length > capacity)
                throw new EntryProblem(400, "invalid_equipment_operation");
            if (await ApplyEquipmentAction(connection, tx, playerId, request, digest, cancellation))
            {
                using var bump = Command(connection, tx, """
                    UPDATE inventory_equipment_capacity SET revision = revision + 1
                    WHERE player_id = @player AND realm_id = @realm;
                    """, playerId);
                await bump.ExecuteNonQueryAsync(cancellation);
                version++;
                var (operation, subject, id) = request.Action switch
                {
                    "sellBatch" => ("sell_batch", "inventory_request", request.RequestId),
                    "loadout" => ("loadout", "inventory_hero", request.HeroInstanceId),
                    "unequipAll" => ("unequip_all", "inventory_hero", request.HeroInstanceId),
                    _ => (request.Action, "inventory_equipment", request.InstanceId)
                };
                // 此处只处理已生效的变更。重铸的 SQL 仅允许 85 级升到 90 级，部位与佩戴者均已通过归属校验。
                var detail = new AuditResult(
                    Hero: await WearerTemplate(connection, tx, playerId, request.HeroInstanceId, cancellation),
                    Slot: request.Slot, Count: request.Changes?.Length,
                    Level: operation == "reforge" ? new(85, 90) : null,
                    GoldSpent: operation == "reforge" ? EquipmentReforge.Gold : null);
                await OperationAudit.Record(connection, tx, "inventory.equipment." + operation, "arena_player",
                    playerId, subject, id, null, cancellation, detail);
            }
        }

        var result = await receipt(connection, tx, capacity, version);
        if (request != null)
        {
            using var save = Command(connection, tx, """
                INSERT INTO inventory_equipment_operation (player_id, realm_id, request_id, fingerprint, receipt)
                VALUES (@player, @realm, @request, @digest, @receipt);
                """, playerId);
            save.Parameters.AddWithValue("@request", request.RequestId);
            save.Parameters.AddWithValue("@digest", digest);
            save.Parameters.AddWithValue("@receipt", JsonSerializer.Serialize(result));
            await save.ExecuteNonQueryAsync(cancellation);
        }
        await tx.CommitAsync(cancellation);
        return result;
    }

    /// <summary>connection（MySqlConnection）与 tx（MySqlTransaction）是当前事务，playerId、requestId（string）标识请求，
    /// digest（byte[]）是请求指纹，ct（CancellationToken）控制取消。返回 Task&lt;T?&gt;，首次请求为空，否则复用相同格式的回执。</summary>
    private static async Task<T?> ReadEquipmentReceipt<T>(MySqlConnection connection, MySqlTransaction tx,
        string playerId, string requestId, byte[] digest, CancellationToken ct) where T : class
    {
        using var query = Command(connection, tx, """
            SELECT fingerprint, receipt FROM inventory_equipment_operation
            WHERE player_id = @player AND realm_id = @realm AND request_id = @request;
            """, playerId);
        query.Parameters.AddWithValue("@request", requestId);
        await using var reader = await query.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        if (!reader.GetFieldValue<byte[]>(0).AsSpan().SequenceEqual(digest))
            throw new EntryProblem(409, "request_conflict");
        return JsonSerializer.Deserialize<T>(reader.GetString(1))
            ?? throw new InvalidDataException("Invalid equipment receipt.");
    }

    private static async Task<ulong> EquipmentHeroOrder(MySqlConnection connection, MySqlTransaction tx,
        string playerId, string heroId, CancellationToken ct)
    {
        using var hero = Command(connection, tx, """
            SELECT acquisition_order FROM inventory_hero WHERE player_id = @player AND realm_id = @realm AND instance_id = @hero;
            """, playerId);
        hero.Parameters.AddWithValue("@hero", heroId);
        return Convert.ToUInt64(await hero.ExecuteScalarAsync(ct) ?? throw new EntryProblem(404, "equipment_hero_not_found"));
    }

    private static async Task<bool> ApplyLoadout(MySqlConnection connection, MySqlTransaction tx, string playerId,
        string heroId, EquipmentChange[] changes, CancellationToken ct)
    {
        var order = await EquipmentHeroOrder(connection, tx, playerId, heroId, ct);
        var selected = changes.ToDictionary(c => c.InstanceId!, c => c.Slot, StringComparer.Ordinal);
        using var command = Command(connection, tx, "", playerId);
        var items = string.Join(",", changes.Select((_, i) => "@item" + i));
        var slots = string.Join(",", changes.Select((_, i) => "@slot" + i));
        for (int i = 0; i < changes.Length; i++)
            command.Parameters.AddWithValue("@item" + i, changes[i].InstanceId);
        // Verify every item under the owner lock before detaching any existing assignment.
        command.CommandText = $"""
            SELECT e.instance_id, e.slot, l.hero_order FROM inventory_equipment e
            LEFT JOIN inventory_equipment_loadout l ON l.instance_id = e.instance_id
            WHERE e.player_id = @player AND e.realm_id = @realm AND e.instance_id IN ({items});
            """;
        bool changed = false;
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                if (!selected.Remove(reader.GetString(0), out var slot) || reader.GetString(1) != slot)
                    throw new EntryProblem(400, "equipment_slot_mismatch");
                changed |= reader.IsDBNull(2) || reader.GetUInt64(2) != order;
            }
        }
        if (selected.Count != 0) throw new EntryProblem(404, "equipment_not_found");
        if (!changed) return false;
        command.Parameters.AddWithValue("@order", order);
        for (int i = 0; i < changes.Length; i++)
            command.Parameters.AddWithValue("@slot" + i, changes[i].Slot);
        command.CommandText = $"""
            DELETE FROM inventory_equipment_loadout WHERE player_id = @player AND realm_id = @realm
                AND (instance_id IN ({items}) OR (hero_order = @order AND slot IN ({slots})));
            INSERT INTO inventory_equipment_loadout (player_id,realm_id,hero_order,slot,instance_id)
            SELECT player_id,realm_id,@order,slot,instance_id FROM inventory_equipment
            WHERE player_id = @player AND realm_id = @realm AND instance_id IN ({items});
            """;
        await command.ExecuteNonQueryAsync(ct);
        return true;
    }

    /// <summary>在持有玩家库存锁时执行装备变更。connection（MySqlConnection）和 tx（MySqlTransaction）为连接与事务，
    /// playerId（string）为库存所有者，request（EquipmentMutation）为已校验请求，digest（byte[]）为请求指纹，
    /// ct（CancellationToken）控制取消。返回 Task&lt;bool&gt;，完成时指示是否需要更新版本并记录审计。</summary>
    private static async Task<bool> ApplyEquipmentAction(MySqlConnection connection, MySqlTransaction tx, string playerId,
        EquipmentMutation request, byte[] digest, CancellationToken ct)
    {
        if (request.Action == "reforge")
            return await ApplyReforge(connection, tx, playerId, request, digest, ct);
        if (request.Action == "loadout")
            return await ApplyLoadout(connection, tx, playerId, request.HeroInstanceId!, request.Changes!, ct);
        if (request.Action == "unequipAll")
        {
            var target = await EquipmentHeroOrder(connection, tx, playerId, request.HeroInstanceId!, ct);
            using var detach = Command(connection, tx, """
                DELETE FROM inventory_equipment_loadout
                WHERE player_id = @player AND realm_id = @realm AND hero_order = @order;
                """, playerId);
            detach.Parameters.AddWithValue("@order", target);
            return await detach.ExecuteNonQueryAsync(ct) > 0;
        }
        if (request.Action is "sell" or "sellBatch")
        {
            EquipmentChange[] items = request.Changes ?? [new(request.Slot, request.InstanceId)];
            var pending = items.ToDictionary(c => c.InstanceId!, c => c.Slot, StringComparer.Ordinal);
            var proceeds = new Dictionary<string, long>(StringComparer.Ordinal);
            // SQL 中只拼接参数序号，真实实例号一律参数化。所有勾选项验证完成后才允许删除。
            string ids = string.Join(",", items.Select((_, i) => "@id" + i));
            using var command = Command(connection, tx, $"""
                SELECT e.instance_id, e.slot, e.item_level, e.grade, e.experience, p.instance_id, l.instance_id
                FROM inventory_equipment e
                LEFT JOIN inventory_equipment_lock p ON p.instance_id = e.instance_id
                LEFT JOIN inventory_equipment_loadout l ON l.instance_id = e.instance_id
                WHERE e.player_id = @player AND e.realm_id = @realm AND e.instance_id IN ({ids});
                """, playerId);
            for (int i = 0; i < items.Length; i++)
                command.Parameters.AddWithValue("@id" + i, items[i].InstanceId);
            await using (var reader = await command.ExecuteReaderAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                {
                    string slotName = reader.GetString(1);
                    if (!pending.Remove(reader.GetString(0), out var expected) || (expected != null && expected != slotName))
                        throw new EntryProblem(400, "equipment_slot_mismatch");
                    if (!reader.IsDBNull(5)) throw new EntryProblem(409, "equipment_locked");
                    if (!reader.IsDBNull(6)) throw new EntryProblem(409, "equipment_in_use");
                    var sale = OwnedEquipment.QuoteSale(reader.GetInt32(2), reader.GetString(3), slotName, reader.GetInt64(4));
                    if (sale.Gold <= 0 || sale.Powder <= 0) throw new EntryProblem(409, "equipment_sale_unavailable");
                    proceeds["gold"] = proceeds.GetValueOrDefault("gold") + sale.Gold;
                    proceeds[sale.Kind] = proceeds.GetValueOrDefault(sale.Kind) + sale.Powder;
                }
            }
            if (pending.Count != 0) throw new EntryProblem(404, "equipment_not_found");
            if (await BeginOperation(connection, tx, playerId, request.RequestId!, digest, ct))
                throw new EntryProblem(409, "request_conflict");
            var wallet = await ReadMaterialBalances(connection, tx, playerId, ct);
            if (proceeds.Any(p => p.Value > int.MaxValue - wallet.GetValueOrDefault(p.Key)))
                throw new EntryProblem(409, "material_balance_overflow");
            command.CommandText = $"""
                DELETE FROM inventory_equipment WHERE player_id = @player AND realm_id = @realm AND instance_id IN ({ids});
                """;
            if (await command.ExecuteNonQueryAsync(ct) != items.Length)
                throw new EntryProblem(409, "equipment_version_conflict");
            foreach (var (kind, quantity) in proceeds)
                await PostMaterial(connection, tx, playerId, request.RequestId!, kind, (int)quantity, ct);
            return true;
        }
        string slot;
        string? wearer;
        using (var query = Command(connection, tx, """
            SELECT e.slot, h.instance_id FROM inventory_equipment e
            LEFT JOIN inventory_equipment_loadout l ON l.instance_id = e.instance_id
            LEFT JOIN inventory_hero h ON h.acquisition_order = l.hero_order
            WHERE e.player_id = @player AND e.realm_id = @realm AND e.instance_id = @item;
            """, playerId))
        {
            query.Parameters.AddWithValue("@item", request.InstanceId);
            await using var reader = await query.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new EntryProblem(404, "equipment_not_found");
            slot = reader.GetString(0);
            wearer = reader.IsDBNull(1) ? null : reader.GetString(1);
        }
        if (request.Slot != null && request.Slot != slot) throw new EntryProblem(400, "equipment_slot_mismatch");
        if (request.Action is "lock" or "unlock")
        {
            // Ownership was checked above while holding this player's inventory lock.
            // A repeated target state is a no-op, including revision and audit.
            using var protection = new MySqlCommand(request.Action == "lock"
                ? """
                  INSERT INTO inventory_equipment_lock (instance_id)
                  SELECT @item WHERE NOT EXISTS (SELECT 1 FROM inventory_equipment_lock WHERE instance_id = @item);
                  """
                : "DELETE FROM inventory_equipment_lock WHERE instance_id = @item;", connection, tx);
            protection.Parameters.AddWithValue("@item", request.InstanceId);
            return await protection.ExecuteNonQueryAsync(ct) == 1;
        }
        var heroOrder = await EquipmentHeroOrder(connection, tx, playerId, request.HeroInstanceId!, ct);
        if (request.Action == "unequip")
        {
            if (wearer != request.HeroInstanceId) throw new EntryProblem(409, "equipment_wearer_changed");
            using var remove = Command(connection, tx, """
                DELETE FROM inventory_equipment_loadout WHERE player_id = @player AND realm_id = @realm AND instance_id = @item;
                """, playerId);
            remove.Parameters.AddWithValue("@item", request.InstanceId);
            await remove.ExecuteNonQueryAsync(ct);
            return true;
        }
        if (wearer == request.HeroInstanceId) return false;
        using var equip = Command(connection, tx, """
            DELETE FROM inventory_equipment_loadout WHERE player_id = @player AND realm_id = @realm
                AND (instance_id = @item OR (hero_order = @order AND slot = @slot));
            INSERT INTO inventory_equipment_loadout (player_id,realm_id,hero_order,slot,instance_id)
            VALUES (@player,@realm,@order,@slot,@item);
            """, playerId);
        equip.Parameters.AddWithValue("@order", heroOrder);
        equip.Parameters.AddWithValue("@slot", slot);
        equip.Parameters.AddWithValue("@item", request.InstanceId);
        await equip.ExecuteNonQueryAsync(ct);
        return true;
    }

    private static async Task GrantTrainingEquipment(MySqlConnection connection, MySqlTransaction tx, string playerId,
        int capacity, CancellationToken ct)
    {
        await InsertEquipment(connection, tx, playerId, capacity, TrainingItems.Value.Select(item => item.ToGrant()).ToArray(),
            "development-training-v1", ct);
        using var issued = Command(connection, tx, """
            UPDATE inventory_equipment_capacity SET revision = revision + 1, training_granted = TRUE
            WHERE player_id = @player AND realm_id = @realm;
            """, playerId);
        await issued.ExecuteNonQueryAsync(ct);
        await OperationAudit.Record(connection, tx, "inventory.equipment.development_grant", "arena_player",
            playerId, "realm", EntryEndpoints.RealmId, null, ct);
    }

    internal static EquipmentGrant GetTrainingGrant(string template) =>
        TrainingItems.Value.FirstOrDefault(row => row.TemplateId == template)?.ToGrant()
        ?? throw new EntryProblem(400, "invalid_gm_template");

    internal static async Task GrantGmEquipment(MySqlConnection connection, MySqlTransaction tx, string playerId,
        EquipmentGrant item, int quantity, string requestId, CancellationToken ct)
    {
        using var header = Command(connection, tx, """
            SELECT capacity FROM inventory_equipment_capacity WHERE player_id = @player AND realm_id = @realm;
            """, playerId);
        int capacity = Convert.ToInt32(await header.ExecuteScalarAsync(ct));
        await InsertEquipment(connection, tx, playerId, capacity, Enumerable.Repeat(item, quantity).ToArray(), "gm-" + requestId, ct);
        using var revision = Command(connection, tx, """
            UPDATE inventory_equipment_capacity SET revision = revision + 1 WHERE player_id = @player AND realm_id = @realm;
            """, playerId);
        await revision.ExecuteNonQueryAsync(ct);
    }

    internal static async Task RequireEquipmentRoom(MySqlConnection connection, MySqlTransaction tx, string playerId,
        int capacity, int required, CancellationToken ct)
    {
        using var count = Command(connection, tx, """
            SELECT COUNT(*) FROM inventory_equipment WHERE player_id = @player AND realm_id = @realm;
            """, playerId);
        if (Convert.ToInt32(await count.ExecuteScalarAsync(ct)) + required > capacity)
            throw new EntryProblem(409, "equipment_inventory_full");
    }

    /// <summary>MySqlConnection connection 与 MySqlTransaction tx 为调用方事务，string playerId 为玩家，int capacity 为容量，
    /// IReadOnlyList&lt;EquipmentGrant&gt; items 为服务端核定附件，string source 为来源，CancellationToken ct 控制取消。
    /// 返回 Task&lt;string[]&gt;，完成后按输入顺序给出实例编号，定制外观与属性同事务入库。</summary>
    internal static async Task<string[]> InsertEquipment(MySqlConnection connection, MySqlTransaction tx, string playerId,
        int capacity, IReadOnlyList<EquipmentGrant> items, string source, CancellationToken ct)
    {
        await RequireEquipmentRoom(connection, tx, playerId, capacity, items.Count, ct);
        var identities = new string[items.Count];
        for (int index = 0; index < items.Count; index++)
        {
            var item = items[index];
            string instance = Guid.NewGuid().ToString("N");
            identities[index] = instance;
            using var add = Command(connection, tx, """
                INSERT INTO inventory_equipment (instance_id,player_id,realm_id,template_id,slot,set_id,item_level,
                    enhance_level,grade,main_kind,main_value,source_ref,source_index,experience,enhancement_profile_id)
                VALUES (@id,@player,@realm,@template,@slot,@set,@level,@enhance,@grade,@kind,@value,@source,@index,@xp,@profile);
                """, playerId);
            add.Parameters.AddWithValue("@id", instance);
            add.Parameters.AddWithValue("@template", item.TemplateId);
            add.Parameters.AddWithValue("@slot", item.Slot);
            add.Parameters.AddWithValue("@set", item.SetId);
            add.Parameters.AddWithValue("@grade", item.Grade);
            add.Parameters.AddWithValue("@level", item.ItemLevel);
            add.Parameters.AddWithValue("@enhance", item.EnhanceLevel);
            add.Parameters.AddWithValue("@kind", item.MainStat.Kind);
            add.Parameters.AddWithValue("@value", item.MainStat.Value);
            add.Parameters.AddWithValue("@index", index);
            add.Parameters.AddWithValue("@source", source);
            var profile = EquipmentEnhancementCatalog.Rules.Profiles.FirstOrDefault(p => p.Id == item.EnhancementProfileId);
            add.Parameters.AddWithValue("@profile", item.EnhancementProfileId);
            add.Parameters.AddWithValue("@xp", profile?.XpThresholds[item.EnhanceLevel] ?? 0L);
            await add.ExecuteNonQueryAsync(ct);
            if (item.DisplayName != null || item.DisplayDescription != null || item.DisplayIcon != null)
            {
                using var display = new MySqlCommand("""
                    INSERT INTO inventory_equipment_display (instance_id,display_name,display_description,display_icon)
                    VALUES (@id,@name,@description,@icon);
                    """, connection, tx);
                display.Parameters.AddWithValue("@id", instance);
                display.Parameters.AddWithValue("@name", item.DisplayName);
                display.Parameters.AddWithValue("@description", item.DisplayDescription);
                display.Parameters.AddWithValue("@icon", item.DisplayIcon);
                await display.ExecuteNonQueryAsync(ct);
            }
            for (int i = 0; i < item.Substats.Length; i++)
            {
                using var sub = new MySqlCommand("""
                    INSERT INTO inventory_equipment_substat (instance_id,position,kind,stat_value,enhancement_count)
                    VALUES (@id,@pos,@kind,@value,@count);
                    """, connection, tx);
                sub.Parameters.AddWithValue("@id", instance);
                sub.Parameters.AddWithValue("@pos", i);
                sub.Parameters.AddWithValue("@kind", item.Substats[i].Kind);
                sub.Parameters.AddWithValue("@value", item.Substats[i].Value);
                sub.Parameters.AddWithValue("@count", item.Substats[i].EnhancementCount);
                await sub.ExecuteNonQueryAsync(ct);
            }
        }
        return identities;
    }

    internal static Task<IReadOnlyList<OwnedEquipment>> ReadEquippedItems(MySqlConnection connection, MySqlTransaction transaction,
        string playerId, IReadOnlyList<string> heroInstanceIds, CancellationToken cancellation) =>
        ReadEquipmentItems(connection, transaction, playerId, heroInstanceIds, cancellation);

    /// <summary>MySqlConnection connection、MySqlTransaction transaction 为调用方事务，string playerId 为玩家，
    /// IReadOnlyList&lt;string&gt;? heroInstanceIds 和 string? instanceId 为可选筛选条件，CancellationToken cancellation 控制取消。
    /// 返回 Task&lt;IReadOnlyList&lt;OwnedEquipment&gt;&gt;，读取实例、强化记录和选填的外观。未定制时保留客户端默认展示。</summary>
    private static async Task<IReadOnlyList<OwnedEquipment>> ReadEquipmentItems(MySqlConnection connection, MySqlTransaction transaction,
        string playerId, IReadOnlyList<string>? heroInstanceIds, CancellationToken cancellation, string? instanceId = null)
    {
        if (heroInstanceIds is { Count: 0 }) return [];
        using var query = Command(connection, transaction, """
            SELECT e.instance_id,e.template_id,e.slot,e.set_id,e.item_level,e.enhance_level,e.grade,e.main_kind,e.main_value,
                   h.instance_id,s.kind,s.stat_value,e.experience,e.enhancement_profile_id,s.enhancement_count,p.instance_id,
                   d.display_name,d.display_description,d.display_icon
            FROM inventory_equipment e
            LEFT JOIN inventory_equipment_loadout l ON l.instance_id = e.instance_id
            LEFT JOIN inventory_hero h ON h.acquisition_order = l.hero_order
            LEFT JOIN inventory_equipment_substat s ON s.instance_id = e.instance_id
            LEFT JOIN inventory_equipment_lock p ON p.instance_id = e.instance_id
            LEFT JOIN inventory_equipment_display d ON d.instance_id = e.instance_id
            WHERE e.player_id = @player AND e.realm_id = @realm
            """, playerId);
        if (heroInstanceIds != null)
        {
            var parameters = new string[heroInstanceIds.Count];
            for (int i = 0; i < parameters.Length; i++)
            {
                parameters[i] = "@hero" + i;
                query.Parameters.AddWithValue(parameters[i], heroInstanceIds[i]);
            }
            query.CommandText += " AND h.instance_id IN (" + string.Join(", ", parameters) + ")";
        }
        if (instanceId != null)
        {
            query.CommandText += " AND e.instance_id = @instance";
            query.Parameters.AddWithValue("@instance", instanceId);
        }
        query.CommandText += " ORDER BY e.acquisition_order, s.position;";
        var items = new List<OwnedEquipment>();
        List<OwnedEquipmentStat>? substats = null;
        await using var reader = await query.ExecuteReaderAsync(cancellation);
        while (await reader.ReadAsync(cancellation))
        {
            var id = reader.GetString(0);
            if (items.Count == 0 || items[^1].InstanceId != id)
            {
                substats = new List<OwnedEquipmentStat>();
                var profile = reader.IsDBNull(13) ? null : EquipmentEnhancementCatalog.Rules.Profiles
                    .FirstOrDefault(p => p.Id == reader.GetString(13));
                bool supported = profile is { Supported: true } && profile.ItemLevel == reader.GetInt32(4) &&
                    profile.Grade == reader.GetString(6) && profile.Slot == reader.GetString(2) &&
                    profile.MainKind == reader.GetString(7) && profile.MainValues[reader.GetInt32(5)] == reader.GetInt32(8);
                items.Add(new OwnedEquipment(id, reader.GetString(1), reader.GetString(2), reader.GetString(3),
                    reader.GetInt32(4), reader.GetInt32(5), reader.GetString(6),
                    new OwnedEquipmentStat(reader.GetString(7), reader.GetInt32(8)), substats,
                    reader.IsDBNull(9) ? null : reader.GetString(9), reader.GetInt64(12), supported,
                    supported ? null : profile?.BlockReason ?? "equipment_profile_unsupported", !reader.IsDBNull(15))
                {
                    DisplayName = reader.IsDBNull(16) ? null : reader.GetString(16),
                    DisplayDescription = reader.IsDBNull(17) ? null : reader.GetString(17),
                    DisplayIcon = reader.IsDBNull(18) ? null : reader.GetString(18)
                });
            }
            if (!reader.IsDBNull(10)) substats!.Add(new OwnedEquipmentStat(reader.GetString(10), reader.GetInt32(11),
                reader.IsDBNull(14) ? null : reader.GetInt32(14)));
        }
        await reader.DisposeAsync();
        if (items.All(item => item.Substats.All(stat => stat.EnhancementCount.HasValue))) return items;
        using var rolls = Command(connection, transaction, """
            SELECT instance_id,milestone,kind,before_value,after_value,added FROM inventory_equipment_enhancement_roll
            WHERE player_id=@player AND realm_id=@realm ORDER BY instance_id,milestone;
            """, playerId);
        var history = new Dictionary<string, List<EquipmentEnhancementStep>>(StringComparer.Ordinal);
        await using var events = await rolls.ExecuteReaderAsync(cancellation);
        while (await events.ReadAsync(cancellation))
        {
            string id = events.GetString(0);
            if (!history.TryGetValue(id, out var steps)) history[id] = steps = [];
            steps.Add(new(events.GetInt32(1), events.GetString(2), events.GetInt32(3), events.GetInt32(4), events.GetBoolean(5)));
        }
        for (int i = 0; i < items.Count; i++)
            items[i] = EquipmentEnhancementEngine.RecoverEnhancementCounts(items[i], history.GetValueOrDefault(items[i].InstanceId) ?? []);
        return items;
    }
}
