using Microsoft.AspNetCore.Http;
using MySqlConnector;

namespace AstralOath.Admin;

internal static partial class AdminQueries
{
    // tx 为 MySqlTransaction 只读快照，id 为 string 玩家编号，ct 为 CancellationToken 超时。
    // 返回 Task<IResult>，仅在已授权的单人档案提供注册邮箱。列表、导出和操作预览不读取邮箱。
    private static async Task<IResult> Player(MySqlTransaction tx,string id,CancellationToken ct)
    {
        var (head,_) = await Load(tx,Lists["players"],1,1,"",id,ct);
        if (head.Rows.Count == 0) return Results.NotFound(new { error = "未找到该玩家。" });
        var player = head.Rows[0];
        string? registrationEmail;
        var summary = head.Columns.Skip(2).Take(6).Select(c => new { label=c.Label,value=player[c.Key] }).ToList();
        using (var cmd = Query(tx,"""
            SELECT COALESCE(g.balance,0),COALESCE(e.balance,0),COALESCE(m.skystones,0),COALESCE(m.mystic_medals,0),
                COALESCE(m.gold_transmit_stones,0),COALESCE(m.galaxy_bookmarks,0),COALESCE(s.bookmarks,0),
                COALESCE(s.epic_bookmarks,0),
                (SELECT COUNT(*) FROM inventory_hero WHERE player_id=@id AND realm_id=@realm),
                (SELECT COUNT(*) FROM inventory_equipment WHERE player_id=@id AND realm_id=@realm),
                (SELECT COUNT(*) FROM inventory_artifact WHERE player_id=@id AND realm_id=@realm),
                (SELECT COUNT(*) FROM summon_storage WHERE player_id=@id AND realm_id=@realm),
                a.email AS registrationEmail
            FROM arena_player p
            LEFT JOIN entry_account a ON a.player_id=p.id
            LEFT JOIN inventory_artifact_material g ON g.player_id=p.id AND g.realm_id=@realm AND g.material_id='gold'
            LEFT JOIN inventory_artifact_material e ON e.player_id=p.id AND e.realm_id=@realm AND e.material_id='energy'
            LEFT JOIN summon_wallet_materials m ON m.player_id=p.id AND m.realm_id=@realm
            LEFT JOIN summon_wallet s ON s.player_id=p.id AND s.realm_id=@realm WHERE p.id=@id
            """))
        {
            cmd.Parameters.AddWithValue("@id",id);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            await reader.ReadAsync(ct);
            int emailColumn = reader.GetOrdinal("registrationEmail");
            registrationEmail = reader.IsDBNull(emailColumn) ? null : reader.GetString(emailColumn);
            string[] labels = ["金币","行动力记录值","天空石","神秘奖牌","金光传承石","银河书签","誓约书签","史诗书签",
                "英雄","装备","神器","召唤暂存"];
            for (int i=0;i<labels.Length;++i)
                summary.Add(new { label=labels[i],value=(object?)reader.GetValue(i) });
        }
        var materials = new Listing("物品余额","x.material_id AS material,x.balance AS balance","物品编号|余额",
            "inventory_artifact_material x JOIN arena_player p ON p.id=x.player_id AND x.realm_id=@realm",
            "x.balance DESC,x.material_id");
        var progress = new Listing("副本解锁","x.stage_id AS stage,IF(x.unlocked,'已解锁','未解锁') AS status,x.streak AS streak",
            "关卡|状态|连胜","dungeon_progress x JOIN arena_player p ON p.id=x.player_id AND x.realm_id=@realm",
            "x.unlocked DESC,x.stage_id");
        var sections = new List<Grid>();
        foreach (var list in new[] { Lists["arena"], Lists["heroes"], Lists["equipment"], Lists["artifacts"],
            materials, Lists["mail"], Lists["summons"], Lists["shop"], Lists["wallet"], progress, Lists["dungeons"],
            Lists["battles"], Lists["audit"] })
        {
            var (grid,_) = await Load(tx,list,1,20,"",id,ct);
            sections.Add(grid with { Columns=grid.Columns.Where(c => c.Key is not ("playerId" or "realm" or "name")).ToArray() });
        }
        return Results.Ok(new { playerId=id, name=player["name"], realm=Realm, uid=player["uid"], registered=player["registered"],
            hasAccount=registrationEmail is not null, registrationEmail, summary, sections });
    }
}
