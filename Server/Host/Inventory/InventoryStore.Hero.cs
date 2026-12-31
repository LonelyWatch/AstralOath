using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using MySqlConnector;

namespace AstralOath.Server.Inventory;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record HeroOperation(string RequestId, string Kind, bool Enabled, string[] InstanceIds);
internal sealed record HeroActionReceipt(string RequestId, GrowthMaterial[] Rewards);

internal sealed partial class InventoryStore
{
    // string player 为玩家编号，HeroOperation input 指定英雄实例及操作，CancellationToken ct 控制取消。
    // 返回 Task<HeroActionReceipt>，完成时给出已提交或幂等重放的英雄操作回执。
    internal Task<HeroActionReceipt> HeroAction(string player, HeroOperation input, CancellationToken ct)
    {
        var request = CanonicalId(input.RequestId);
        if (request == DevelopmentGrantId || request == Guid.Empty.ToString("N") ||
            input.InstanceIds is not { Length: >= 1 and <= 12 } ||
            input.Kind is not ("lock" or "favorite" or "representative" or "transfer") ||
            input.Kind != "transfer" && input.InstanceIds.Length != 1 ||
            input.Kind == "transfer" && input.Enabled || input.Kind == "representative" && !input.Enabled)
            throw new EntryProblem(400, "invalid_hero_action");
        var ids = input.InstanceIds.Select(CanonicalId).ToHashSet(StringComparer.Ordinal);
        if (ids.Count != input.InstanceIds.Length)
            throw new EntryProblem(400, "duplicate_hero");
        byte[] digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { action = "hero.action", input }));
        return InGrowthTransaction(player, async (db, tx) =>
        {
            if (!await BeginOperation(db, tx, player, request, digest, ct))
            {
                var roster = await ReadRoster(db, tx, player, ct);
                var selected = roster.Where(h => ids.Contains(h.InstanceId)).ToArray();
                if (selected.Length != ids.Count) throw new EntryProblem(404, "hero_not_found");
                if (input.Kind == "transfer")
                {
                    if (selected.Length >= roster.Length || selected.Any(h => !h.CanTransfer))
                        throw new EntryProblem(409, "hero_transfer_blocked");
                    await ConsumeHeroCopies(db, tx, player, request, selected, ct, imprint: false);
                }
                else await SetHeroFlag(db, tx, player, selected[0], input, ct);

                await OperationAudit.Record(db, tx, "inventory.hero." + input.Kind, "arena_player", player,
                    "inventory_hero", selected[0].InstanceId, null, ct,
                    input.Kind == "transfer"
                        ? new AuditResult(Heroes: selected.Select(h => h.TemplateId).ToArray(), Count: selected.Length)
                        : new AuditResult(Hero: selected[0].TemplateId, Enabled: input.Enabled));
            }

            // Replay a completed transfer even when the heroes are gone or prices have changed.
            var rewards = new List<GrowthMaterial>();
            using var query = Command(db, tx, """
                SELECT material_id,delta FROM inventory_artifact_material_entry
                WHERE player_id=@player AND realm_id=@realm AND request_id=@request
                ORDER BY material_id='gold',material_id='silverTransmitStones',material_id;
                """, player);
            query.Parameters.AddWithValue("@request", request);
            await using var rows = await query.ExecuteReaderAsync(ct);
            while (await rows.ReadAsync(ct)) rewards.Add(new(rows.GetString(0), rows.GetInt32(1)));
            return new HeroActionReceipt(request, rewards.ToArray());
        }, ct);
    }

    private static async Task SetHeroFlag(MySqlConnection db, MySqlTransaction tx, string player, OwnedHero hero,
        HeroOperation action, CancellationToken ct)
    {
        if (action.Kind == "representative")
            await RunArtifactSql(db, tx, player, """
                UPDATE inventory_hero_flags f JOIN inventory_hero h ON h.instance_id=f.instance_id
                SET f.representative=FALSE WHERE h.player_id=@player AND h.realm_id=@realm AND f.representative=TRUE;
                UPDATE arena_player SET avatar_id=@avatar WHERE id=@player;
                INSERT INTO player_profile(player_id,realm_id,revision,updated_at)
                VALUES(@player,@realm,1,UTC_TIMESTAMP(6)) ON DUPLICATE KEY UPDATE revision=revision+1,updated_at=UTC_TIMESTAMP(6);
                """, ct, ("@avatar", hero.TemplateId));
        string column = action.Kind switch
        {
            "favorite" => "favorite", "lock" => "protected_hero", "representative" => "representative",
            _ => throw new EntryProblem(400, "invalid_hero_action")
        };
        await RunArtifactSql(db, tx, player, $"""
            INSERT INTO inventory_hero_flags(instance_id,{column}) VALUES(@id,@enabled)
            ON DUPLICATE KEY UPDATE {column}=@enabled;
            """, ct, ("@id",hero.InstanceId), ("@enabled",action.Enabled));
    }

    // selected 是已校验可消耗的英雄实例。传送和刻印均保留已获取记录、返还花，只有传送发放金币及银光传承石。
    private static async Task ConsumeHeroCopies(MySqlConnection db, MySqlTransaction tx, string player,
        string request, OwnedHero[] selected, CancellationToken ct, bool imprint)
    {
        var rewards = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var hero in selected)
        {
            if (!imprint)
            {
                rewards["gold"] = checked(rewards.GetValueOrDefault("gold") + hero.TransferGold);
                const string stone = "silverTransmitStones";
                rewards[stone] = checked(rewards.GetValueOrDefault(stone) + hero.TransferStones);
            }
            rewards[hero.TransferFlower] = checked(rewards.GetValueOrDefault(hero.TransferFlower) + hero.TransferFlowers);
            using var remove = Command(db, tx, """
                DELETE FROM inventory_hero WHERE player_id=@player AND realm_id=@realm AND instance_id=@id;
                """, player);
            remove.Parameters.AddWithValue("@id",hero.InstanceId);
            if (await remove.ExecuteNonQueryAsync(ct) != 1) throw new EntryProblem(409, "hero_transfer_blocked");
            await RunArtifactSql(db, tx, player, """
                INSERT INTO summon_collection(player_id,realm_id,kind,template_id)
                SELECT player_id,realm_id,'hero',@hero FROM summon_wallet
                WHERE player_id=@player AND realm_id=@realm
                ON DUPLICATE KEY UPDATE kind='hero';
                INSERT INTO inventory_hero_transfer(player_id,realm_id,request_id,instance_id,template_id,level,stars)
                VALUES(@player,@realm,@request,@id,@hero,@level,@stars);
                """, ct, ("@request",request), ("@id",hero.InstanceId), ("@hero",hero.TemplateId), ("@level",hero.Level), ("@stars",hero.Stars));
        }
        foreach (var (item, count) in rewards)
            if (count > 0) await PostMaterial(db, tx, player, request, item, count, ct);
    }
}
