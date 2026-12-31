using System.Data;
using AstralOath.Server.Entry;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;
using AstralOath.Server.Foundation;
using MySqlConnector;

namespace AstralOath.Server.Inventory;

internal sealed partial class InventoryStore(string? connectionString, ArtifactCatalog? artifactCatalog = null,
    ArenaBattleCatalog? heroes = null, bool development = false, bool grantTrainingEquipment = false,
    Summon.SummonStore? commerceSummon = null, TimeProvider? commerceClock = null, Mail.MailStore? commerceMail = null)
{
    internal const int DefaultCapacity = 1000;

    private static readonly (string TemplateId, byte Level, byte Stars)[] StarterRoster =
    [
        ("c1001", 1, 3),
        ("c1005", 1, 4),
        ("c1062", 1, 4)
    ];

    public async Task<HeroInventory> ReadHeroes(string playerId, CancellationToken cancellation)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new EntryProblem(503, "database_unavailable");
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(cancellation);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellation);
        int capacity = await EnsureStarters(connection, transaction, playerId, cancellation);
        var visible = await ReadRoster(connection, transaction, playerId, cancellation, capacity);
        await transaction.CommitAsync(cancellation);
        return new HeroInventory(capacity, visible.Length, visible);
    }

    private static async Task<OwnedHero[]> ReadRoster(MySqlConnection connection, MySqlTransaction transaction, string playerId,
        CancellationToken cancellation, int capacity = DefaultCapacity, string[]? imprintGroup = null)
    {
        var heroes = new List<OwnedHero>();
        // 刻印报价只读取同组的英雄，并排除已有转职权益的实例。与传送共用编队、穿戴及保护检查。
        string filter = imprintGroup == null ? "" :
            " AND h.template_id IN (" + string.Join(",", imprintGroup.Select((_, i) => "@form" + i)) +
            ") AND NOT EXISTS (SELECT 1 FROM inventory_hero_specialty x WHERE x.instance_id=h.instance_id)";
        using (var read = Command(connection, transaction, $"""
            SELECT h.instance_id, h.template_id, h.level, h.stars, COALESCE(g.awakenings,0),
                COALESCE(f.protected_hero,FALSE), COALESCE(f.favorite,FALSE), COALESCE(f.representative,FALSE),
                COALESCE((SELECT SUM(skill_rank) FROM inventory_hero_skill s WHERE s.instance_id=h.instance_id),0),
                c.stars IS NOT NULL AND NOT EXISTS(SELECT 1 FROM arena_tower_squad_member a WHERE a.instance_id=h.instance_id)
                  AND NOT EXISTS(SELECT 1 FROM dungeon_squad_member d WHERE d.instance_id=h.instance_id)
                  AND NOT EXISTS(SELECT 1 FROM inventory_artifact_loadout l WHERE l.hero_id=h.instance_id)
                  AND NOT EXISTS(SELECT 1 FROM inventory_equipment_loadout e WHERE e.player_id=h.player_id AND e.realm_id=h.realm_id AND e.hero_order=h.acquisition_order),
                COALESCE(c.base_gold + (h.level-1)*c.gold_per_level,0),COALESCE(c.stones,0),
                COALESCE(c.flower_id,''),COALESCE(c.flowers,0),
                COALESCE(g.imprint_rank,0),COALESCE(g.imprint_unlocked,FALSE),COALESCE(g.imprint_self,FALSE)
            FROM inventory_hero h
            LEFT JOIN inventory_hero_growth g ON g.instance_id=h.instance_id
            LEFT JOIN inventory_hero_flags f ON f.instance_id=h.instance_id
            LEFT JOIN hero_transfer_config c ON c.stars=h.stars
            WHERE h.player_id = @player AND h.realm_id = @realm{filter} ORDER BY acquisition_order LIMIT 1001;
            """, playerId))
        {
            if (imprintGroup != null)
                for (int i = 0; i < imprintGroup.Length; i++) read.Parameters.AddWithValue("@form" + i, imprintGroup[i]);
            await using var result = await read.ExecuteReaderAsync(cancellation);
            while (await result.ReadAsync(cancellation))
            {
                bool locked = result.GetBoolean(5), favorite = result.GetBoolean(6), representative = result.GetBoolean(7);
                heroes.Add(new OwnedHero(result.GetString(0), result.GetString(1), result.GetInt32(2), result.GetInt32(3), result.GetInt32(4),
                    locked, favorite, representative, result.GetInt32(8), result.GetBoolean(9) && !locked && !favorite && !representative,
                    result.GetInt32(10), result.GetInt32(11), result.GetString(12), result.GetInt32(13),
                    result.GetInt32(14), result.GetBoolean(15), result.GetBoolean(16)));
            }
        }
        if (heroes.Count > capacity)
            throw new EntryProblem(503, "inventory_unavailable");
        return heroes.Where(hero => HeroLaunchPolicy.Current.Allows(hero.TemplateId)).ToArray();
    }

    // MySqlConnection connection 与 MySqlTransaction transaction 为库存连接和事务，string playerId 指定玩家，
    // CancellationToken cancellation 控制取消。返回 Task<int>，完成时给出初始化后的背包容量。
    internal static async Task<int> EnsureStarters(MySqlConnection connection, MySqlTransaction transaction,
        string playerId, CancellationToken cancellation)
    {
        const string grantedCapacity = """
            SELECT capacity FROM inventory_capacity
            WHERE player_id = @player AND realm_id = @realm AND starter_granted = TRUE
            """;
        using (var existing = Command(connection, transaction, grantedCapacity + ";", playerId))
        {
            var value = await existing.ExecuteScalarAsync(cancellation);
            if (value is not null) return Convert.ToInt32(value);
        }

        // Start with the player lock, matching the order of realm selection.
        using (var owner = Command(connection, transaction, """
            SELECT id FROM arena_player WHERE id = @player FOR UPDATE;
            """, playerId))
        {
            if (await owner.ExecuteScalarAsync(cancellation) is null)
                throw new EntryProblem(401, "unauthorized");
        }
        using (var existing = Command(connection, transaction, grantedCapacity + " FOR UPDATE;", playerId))
        {
            var value = await existing.ExecuteScalarAsync(cancellation);
            if (value is not null) return Convert.ToInt32(value);
        }
        using (var create = Command(connection, transaction, """
            INSERT INTO inventory_capacity (player_id, realm_id, capacity, starter_granted)
            VALUES (@player, @realm, @capacity, TRUE)
            ON DUPLICATE KEY UPDATE starter_granted = TRUE;
            """, playerId))
        {
            create.Parameters.AddWithValue("@capacity", DefaultCapacity);
            await create.ExecuteNonQueryAsync(cancellation);
        }

        using (var grant = Command(connection, transaction, """
            INSERT INTO inventory_hero (instance_id, player_id, realm_id, template_id, level, stars)
            VALUES (@instance, @player, @realm, @template, @level, @stars);
            """, playerId))
        {
            var instance = grant.Parameters.Add("@instance", MySqlDbType.String);
            var template = grant.Parameters.Add("@template", MySqlDbType.String);
            var level = grant.Parameters.Add("@level", MySqlDbType.UByte);
            var stars = grant.Parameters.Add("@stars", MySqlDbType.UByte);
            foreach (var starter in StarterRoster)
            {
                instance.Value = Guid.NewGuid().ToString("N");
                template.Value = starter.TemplateId;
                level.Value = starter.Level;
                stars.Value = starter.Stars;
                await grant.ExecuteNonQueryAsync(cancellation);
            }
        }
        await OperationAudit.Record(connection, transaction, "inventory.hero.starter_granted", "arena_player", playerId,
            "realm", EntryEndpoints.RealmId, null, cancellation,
            new AuditResult(Heroes: StarterRoster.Select(h => h.TemplateId).ToArray(), Count: StarterRoster.Length));
        using var capacity = Command(connection, transaction, grantedCapacity + ";", playerId);
        return Convert.ToInt32(await capacity.ExecuteScalarAsync(cancellation));
    }

    private static MySqlCommand Command(MySqlConnection connection, MySqlTransaction? transaction, string sql, string playerId)
    {
        var command = new MySqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("@player", playerId);
        command.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        return command;
    }
}

internal sealed record HeroInventory(int Capacity, int Used, IReadOnlyList<OwnedHero> Heroes);
internal sealed record OwnedHero(string InstanceId, string TemplateId, int Level, int Stars, int Awakenings = 0,
    bool Locked = false, bool Favorite = false, bool Representative = false, int SkillPlus = 0, bool CanTransfer = false,
    int TransferGold = 0, int TransferStones = 0, string TransferFlower = "", int TransferFlowers = 0,
    int ImprintRank = 0, bool ImprintUnlocked = false, bool ImprintSelf = false);
