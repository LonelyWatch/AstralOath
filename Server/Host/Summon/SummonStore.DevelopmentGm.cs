using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using AstralOath.Server.Entry;
using AstralOath.Server.ArenaTower;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using MySqlConnector;

namespace AstralOath.Server.Summon;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record DevelopmentGmAction(string? RequestId, string? Action, string? Key, [property: JsonRequired] int Value,
    GmForgeInput? Forge = null);
internal sealed record DevelopmentGmResource(string Key, int Value, string Name = "", string Icon = "", int Rarity = 0);
internal sealed record DevelopmentGmOwned(string Kind, string Key, int Count);
internal sealed record DevelopmentGmState(string PlayerId, string RealmId, DevelopmentGmResource[] Resources,
    string[] Heroes, string[] Artifacts, string[] Equipment, ForgeRules ForgeRules, int TowerStage, int TowerMaxStage,
    DevelopmentGmOwned[] Owned);

internal sealed partial class SummonStore
{
    private static readonly IReadOnlyDictionary<string, (string Name, string Icon)> GmBasePresentation = ReadGmBasePresentation();

    private static IReadOnlyDictionary<string, (string Name, string Icon)> ReadGmBasePresentation()
    {
        using var stream = typeof(SummonStore).Assembly.GetManifestResourceStream("AstralOath.MailCatalog")
            ?? throw new InvalidDataException("Missing shared resource presentation catalog.");
        using var source = JsonDocument.Parse(stream);
        return source.RootElement.GetProperty("resources").EnumerateArray()
            .Where(row => row.GetProperty("kind").GetString() is "currency" or "material" or "energy")
            .ToDictionary(row => row.GetProperty("key").GetString()!, row =>
                (row.GetProperty("name").GetString()!, row.GetProperty("icon").GetString()!), StringComparer.Ordinal);
    }

    private static readonly string[] GmMaterials = new[] { "gold", "lesserCharm", "greaterCharm", "epicCharm", "bottle", "powder", "energy", "voucher" }
        .Concat(EquipmentEnhancementCatalog.Rules.Materials.Select(material => material.Id)).ToArray();
    private static readonly Dictionary<string, string> GmWalletColumns = new(StringComparer.Ordinal)
    {
        ["bookmarks"] = "bookmarks", ["epicBookmarks"] = "epic_bookmarks", ["goldTransmitStones"] = "gold_transmit_stones",
        ["galaxyBookmarks"] = "galaxy_bookmarks", ["mysticMedals"] = "mystic_medals", ["skystones"] = "skystones"
    };

    internal async Task<DevelopmentGmState> DevelopmentGm(string player, DevelopmentGmAction? input,
        InventoryStore inventory, CancellationToken ct)
    {
        if (!development) throw new EntryProblem(404, "not_found");
        string? request = null;
        EquipmentGrant? equipment = null;
        if (input != null)
        {
            request = ParsedId(input.RequestId);
            if (input.Action != "forgeEquipment" && input.Forge != null) throw new EntryProblem(400, "invalid_gm_forge");
            bool allowed = input.Action switch
            {
                "set" => input.Key is { Length: > 0 and <= 24 }
                    && input.Value is >= 0 and <= 1_000_000_000,
                "hero" => input.Key != null && catalog.HeroGrades.ContainsKey(input.Key) && input.Value is >= 1 and <= 10,
                "artifact" => input.Key != null && catalog.ArtifactGrades.ContainsKey(input.Key) && input.Value is >= 1 and <= 10,
                "equipment" => InventoryStore.DevelopmentEquipmentIds.Contains(input.Key) && input.Value is >= 1 and <= 10,
                "forgeEquipment" => input.Value is >= 1 and <= 10,
                "towerSkip" => input.Key == "stage" && input.Value >= 1 && input.Value <= GmTowerProgress.MaxStage,
                _ => false
            };
            if (!allowed) throw new EntryProblem(400, "invalid_gm_action");
            equipment = input.Action switch
            {
                "equipment" => InventoryStore.GetTrainingGrant(input.Key!),
                "forgeEquipment" => DevelopmentEquipmentForge.Create(input.Key, input.Forge),
                _ => null
            };
            // Initialize the normal header and its configured starter grant before issuing additional equipment.
            if (equipment != null) await inventory.ReadEquipment(player, ct);
        }

        await using var connection = await Open(ct);
        await using var tx = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await InventoryStore.LockInventoryOwner(connection, tx, player, ct);
        await InventoryStore.EnsureStarters(connection, tx, player, ct);
        await InventoryStore.GrantDevelopmentMaterialsOnce(connection, tx, player, ct);
        var energy = await RankEnergy.Read(connection, tx, player, ct);
        var wallet = await ReadWallet(connection, tx, player, ct);
        var materials = await InventoryStore.ReadMaterialBalances(connection, tx, player, ct);
        var resources = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["bookmarks"] = wallet.Bookmarks, ["epicBookmarks"] = wallet.EpicBookmarks,
            ["goldTransmitStones"] = wallet.GoldTransmitStones, ["galaxyBookmarks"] = wallet.GalaxyBookmarks,
            ["mysticMedals"] = wallet.MysticMedals, ["skystones"] = wallet.Skystones
        };
        var resourceInfo = GmBasePresentation.ToDictionary(pair => pair.Key,
            pair => (pair.Value.Name, pair.Value.Icon, Rarity: 0), StringComparer.Ordinal);
        using (var query = new MySqlCommand("SELECT item_id,display_name,icon,rarity FROM hero_growth_item_config ORDER BY sort_order,item_id",connection,tx))
        await using (var reader = await query.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct))
            {
                string key = reader.GetString(0);
                resourceInfo[key] = (reader.GetString(1), reader.GetString(2), reader.GetInt32(3));
                if (!GmWalletColumns.ContainsKey(key)) resources[key] = materials.GetValueOrDefault(key);
            }
        foreach (string key in GmMaterials) resources[key] = materials.GetValueOrDefault(key);
        resources["energy"] = energy.Balance;
        if (input?.Action == "set" && !resources.ContainsKey(input.Key!))
            throw new EntryProblem(400, "invalid_gm_action");
        if (input != null)
        {
            // Keep pre-forge request digests valid across a server upgrade.
            var fingerprint = input.Forge == null
                ? JsonSerializer.SerializeToUtf8Bytes(new { kind = "development.gm", input.Action, input.Key, input.Value })
                : JsonSerializer.SerializeToUtf8Bytes(new { kind = "development.gm", input.Action, input.Key, input.Value, input.Forge });
            var digest = SHA256.HashData(fingerprint);
            if (!await InventoryStore.BeginOperation(connection, tx, player, request!, digest, ct))
            {
                string key = input.Key!;
                if (input.Action == "hero" && !HeroLaunchPolicy.Current.Allows(key))
                    throw new EntryProblem(400, "invalid_gm_action");
                if (input.Action == "towerSkip")
                    await GmTowerProgress.Unlock(connection, tx, player, input.Value, ct);
                else if (input.Action == "set")
                {
                    if (key == "energy" && input.Value > energy.AbsoluteCap)
                        throw new EntryProblem(409, "resource_overflow");
                    int delta = input.Value - resources[key];
                    if (delta != 0)
                    {
                        if (key == "energy")
                            await energy.Change(delta, request!, ct);
                        else if (GmWalletColumns.TryGetValue(key, out var column))
                            await SetGmCurrency(connection, tx, player, request!, column, input.Value, delta, ct);
                        else await InventoryStore.PostMaterial(connection, tx, player, request!, key, delta, ct);
                    }
                    resources[key] = input.Value;
                }
                else if (equipment != null)
                    await InventoryStore.GrantGmEquipment(connection, tx, player, equipment, input.Value, request!, ct);
                else
                {
                    var room = await ReadRoom(connection, tx, player, ct);
                    bool hero = input.Action == "hero";
                    if (input.Value > (hero ? room.Heroes : room.Artifacts)) throw new EntryProblem(409, "gm_inventory_full");
                    int stars = (hero ? catalog.HeroGrades : catalog.ArtifactGrades)[key];
                    await SaveCollection(connection, tx, player, new SummonEntry(input.Action!, key, stars, 0, 0m, false), ct);
                    for (int i = 0; i < input.Value; i++)
                        await Grant(connection, tx, player, input.Action!, key, stars, Guid.NewGuid().ToString("N"), ct, "development-gm");
                }
                await OperationAudit.Record(connection, tx, "development.gm." + input.Action, "arena_player", player,
                    input.Action == "towerSkip" ? "arena_tower_stage" : "gm_operation",
                    input.Action == "towerSkip" ? input.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : request, null, ct);
            }
        }
        var owned = new List<DevelopmentGmOwned>();
        foreach (var (kind, table) in new[] { ("hero", "inventory_hero"), ("artifact", "inventory_artifact"), ("equipment", "inventory_equipment") })
        {
            // Table names are a closed server-side list. The player and realm remain parameters
            // under the same owner lock/transaction as the grant and its idempotent audit.
            using var query = Command(connection, tx, player,
                $"SELECT template_id,COUNT(*) FROM {table} WHERE player_id=@player AND realm_id=@realm GROUP BY template_id");
            await using var reader = await query.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                owned.Add(new DevelopmentGmOwned(kind, reader.GetString(0), checked((int)reader.GetInt64(1))));
        }
        int towerStage = await GmTowerProgress.Current(connection, tx, player, ct);
        await tx.CommitAsync(ct);
        return new DevelopmentGmState(player, EntryEndpoints.RealmId, resources.Select(pair => resourceInfo.TryGetValue(pair.Key, out var info)
                ? new DevelopmentGmResource(pair.Key, pair.Value, info.Name, info.Icon, info.Rarity)
                : new DevelopmentGmResource(pair.Key, pair.Value)).ToArray(),
            catalog.HeroGrades.Keys.Where(HeroLaunchPolicy.Current.Allows).Order(StringComparer.Ordinal).ToArray(),
            catalog.ArtifactGrades.Keys.Order(StringComparer.Ordinal).ToArray(),
            InventoryStore.DevelopmentEquipmentIds, DevelopmentEquipmentForge.Rules, towerStage, GmTowerProgress.MaxStage, owned.ToArray());
    }

    private static async Task SetGmCurrency(MySqlConnection connection, MySqlTransaction tx, string player, string request,
        string column, int balance, int delta, CancellationToken ct) =>
        await SetCurrencyBalance(connection,tx,player,"gm-"+request,column,balance,delta,ct);

    private static async Task SetCurrencyBalance(MySqlConnection connection, MySqlTransaction tx, string player, string operation,
        string column, int balance, int delta, CancellationToken ct)
    {
        // Wallet column names must be fixed even when the payment originated in a draw request.
        if (!GmWalletColumns.ContainsValue(column)) throw new InvalidOperationException("Unknown wallet column.");
        string sql = column is "bookmarks" or "epic_bookmarks"
            ? $"UPDATE summon_wallet SET {column}=@balance WHERE player_id=@player AND realm_id=@realm"
            : $"INSERT INTO summon_wallet_materials (player_id,realm_id,{column}) VALUES (@player,@realm,@balance) ON DUPLICATE KEY UPDATE {column}=@balance";
        using var update = Command(connection, tx, player, sql, ("@balance", balance));
        await update.ExecuteNonQueryAsync(ct);
        await WalletLedger(connection, tx, player, operation, column, delta, balance, ct);
    }
}
