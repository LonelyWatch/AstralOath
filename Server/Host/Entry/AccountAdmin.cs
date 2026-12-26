using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Server.Foundation;
using MySqlConnector;

namespace AstralOath.Server.Entry;

internal sealed record AccountChange(string PlayerId, string Uid, string Name, string Action);

internal static class AccountAdmin
{
    // 本机后台专用命令。connection 为 string 数据库连接，ct 为 CancellationToken 期限。
    // 返回 Task<int>，0 表示提交，2 表示业务拒绝，1 表示状态需核实。只从标准输入读取已确认的目标。
    internal static async Task<int> Run(string connection, CancellationToken ct)
    {
        try
        {
            var change = await JsonSerializer.DeserializeAsync<AccountChange>(Console.OpenStandardInput(), cancellationToken: ct);
            if (change is null) throw new EntryProblem(400, "invalid_account_action");
            await Apply(connection, change, ct);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                playerId = change.PlayerId, action = change.Action,
                message = change.Action == "reset" ? "进度已重置，请重新登录游戏。" : "账号已删除。"
            }));
            return 0;
        }
        catch (EntryProblem error)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { error = error.Code }));
            return 2;
        }
        catch (Exception error) when (error is JsonException or MySqlException or OperationCanceledException)
        {
            Console.Error.WriteLine("account_operation_unconfirmed");
            return 1;
        }
    }

    // connection 为 string 数据库连接，change 为 AccountChange 预览锁定的身份及动作，ct 为 CancellationToken 期限。
    // 返回 Task<string?>，重置后返回新档内部编号，删除返回 null。旧档、会话失效及审计在同一事务提交。
    internal static async Task<string?> Apply(string connection, AccountChange change, CancellationToken ct)
    {
        if (change.Action is not ("reset" or "delete") ||
            !Guid.TryParseExact(change.PlayerId, "N", out var key) || key.ToString("N") != change.PlayerId ||
            change.Uid is not { Length: 10 } || !change.Uid.All(char.IsAsciiDigit) || string.IsNullOrEmpty(change.Name))
            throw new EntryProblem(400, "invalid_account_action");

        await using var db = new MySqlConnection(connection);
        await db.OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        string? next = change.Action == "reset" ? Guid.NewGuid().ToString("N") : null;
        // sql 为 string 固定模板。返回 MySqlCommand，绑定本次操作的新旧编号及当前事务。
        MySqlCommand Query(string sql)
        {
            var cmd = new MySqlCommand(sql, db, tx);
            cmd.Parameters.AddWithValue("@old", change.PlayerId);
            cmd.Parameters.AddWithValue("@new", next);
            return cmd;
        }
        using (var check = Query("""
            SELECT CAST(u.uid AS CHAR), p.display_name FROM entry_account a
            JOIN arena_player p ON p.id=a.player_id JOIN player_public_identity u ON u.player_id=p.id
            WHERE a.player_id=@old FOR UPDATE
            """))
        await using (var player = await check.ExecuteReaderAsync(ct))
        {
            if (!await player.ReadAsync(ct) || player.GetString(0) != change.Uid || player.GetString(1) != change.Name)
                throw new EntryProblem(409, "account_changed");
        }
        using (var blocked = Query("""
            SELECT EXISTS(SELECT 1 FROM arena_room WHERE host_id=@old)
                OR EXISTS(SELECT 1 FROM arena_room_member WHERE player_id=@old)
            """))
            if (Convert.ToBoolean(await blocked.ExecuteScalarAsync(ct)))
                throw new EntryProblem(409, "account_in_room");

        // 重置时保留注册时间、登录凭证、昵称及公开 UID，旧请求的内部编号无法写入新档。
        if (next != null)
        {
            using var reset = Query("""
                INSERT INTO arena_player(id,token_hash,display_name,avatar_id,created_at)
                    SELECT @new,@session,display_name,'c1001',created_at FROM arena_player WHERE id=@old;
                UPDATE entry_account SET player_id=@new, entry_hash=@entry, entry_expires_at=UTC_TIMESTAMP(6),
                    arena_expires_at=NULL WHERE player_id=@old;
                UPDATE player_public_identity SET player_id=@new WHERE player_id=@old;
                UPDATE entry_nickname_key SET owner_player_id=@new WHERE owner_player_id=@old;
                """);
            reset.Parameters.AddWithValue("@session", RandomNumberGenerator.GetBytes(32));
            reset.Parameters.AddWithValue("@entry", RandomNumberGenerator.GetBytes(32));
            await reset.ExecuteNonQueryAsync(ct);
        }
        else
        {
            using var remove = Query("""
                DELETE c FROM entry_email_challenge c JOIN entry_account a ON a.email=c.email WHERE a.player_id=@old;
                UPDATE entry_nickname_key SET claimed=FALSE,owner_player_id=NULL WHERE owner_player_id=@old;
                DELETE FROM entry_account WHERE player_id=@old;
                """);
            await remove.ExecuteNonQueryAsync(ct);
        }

        // 玩家外键级联负责背包、钱包、签到、好友及邮件等。单人录像与旧通知没有此外键。
        // 保留双方共享的模拟战历史和投递批次凭证，旧收件编号永不映射到新档。
        using (var orphan = Query("""
            DELETE FROM arena_room_message WHERE player_id=@old;
            DELETE FROM mail_outbox WHERE player_id=@old;
            UPDATE mail_batch_target SET outcome='failed',error_code='recipient_unavailable'
                WHERE player_id=@old AND (outcome='pending' OR error_code='mailbox_full');
            DELETE s FROM battle_replay_step s JOIN battle_record b ON b.id=s.record_id
                WHERE b.ally_id=@old AND b.mode IN ('tower','dungeon');
            DELETE FROM battle_record WHERE ally_id=@old AND mode IN ('tower','dungeon');
            """)) await orphan.ExecuteNonQueryAsync(ct);
        using (var remove = Query("DELETE FROM arena_player WHERE id=@old;"))
            if (await remove.ExecuteNonQueryAsync(ct) != 1) throw new EntryProblem(409, "account_changed");
        await OperationAudit.Record(db, tx, "admin.account." + change.Action, "admin", "local", "account",
            change.PlayerId, null, ct);
        await tx.CommitAsync(ct);
        return next;
    }
}
