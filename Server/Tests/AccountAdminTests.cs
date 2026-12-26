using AstralOath.Server.Arena;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Mail;
using MySqlConnector;
using Xunit;

[Collection("Daily quest accounts")]
public sealed class AccountAdminTests
{
    // 无参数，返回 Task。以真实注册、登录和入区验证换档、会话失效、级联、复用及旁人保护。
    [MySqlFact]
    public async Task ResetThenDeleteKeepsOnlyLoginIdentityUntilDeletion()
    {
        string connection = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await DatabaseMigrator.ApplyAsync(connection, ct);
        await using var db = new MySqlConnection(connection);
        await db.OpenAsync(ct);
        var entry = new EntryStore(connection, new MailStore(connection, MailCatalog.Load()));
        using var catalog = new ArenaBattleCatalog();
        var arena = new ArenaStore(connection, new ArenaRoomEvents(), catalog, false);
        string name = "op" + Guid.NewGuid().ToString("N")[..12], email = name + "@example.test";
        string password = Guid.NewGuid().ToString("N");
        string other = Guid.NewGuid().ToString("N");
        // 无参数，返回 Task<EntrySession>，在隔离库内模拟完成注册验证码。
        async Task<EntrySession> Register()
        {
            var (code, digest) = await entry.ReserveCode(email, ct);
            await entry.EnableCode(email, digest, ct);
            return await entry.Register(name, email, password, code, ct);
        }
        var login = await Register();
        var active = await entry.SelectRealm("Bearer " + login.Token, ct);
        Assert.NotNull(await arena.Authenticate("Bearer " + active.Token, ct));
        var id = active.Player.Id;
        // sql 为 string 测试语句，返回 MySqlCommand，绑定当前测试玩家和对照玩家。
        MySqlCommand Query(string sql)
        {
            var command = new MySqlCommand(sql, db);
            command.Parameters.AddWithValue("@p", id);
            command.Parameters.AddWithValue("@other", other);
            command.Parameters.AddWithValue("@email", email);
            return command;
        }
        // sql 为 string 标量查询，返回 Task<string>，用于断言测试库中业务状态。
        async Task<string> Read(string sql)
        {
            using var command = Query(sql);
            return Convert.ToString(await command.ExecuteScalarAsync(ct))!;
        }
        try
        {
            const string uidSql = "SELECT CAST(uid AS CHAR) FROM player_public_identity WHERE player_id=@p";
            string uid = await Read(uidSql);
            string created = await Read("SELECT CAST(created_at AS CHAR) FROM entry_account WHERE player_id=@p");
            using (var setup = Query("""
                INSERT INTO arena_player VALUES(@other,RANDOM_BYTES(32),'other','c1001',UTC_TIMESTAMP(6));
                INSERT INTO player_rank_progress VALUES(@p,'undying-memory',999),(@other,'undying-memory',888)
                    ON DUPLICATE KEY UPDATE experience=999;
                INSERT INTO player_friend VALUES('undying-memory',LEAST(@p,@other),GREATEST(@p,@other),TRUE,@p,
                    UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
                INSERT INTO dungeon_progress VALUES(@p,'undying-memory','test',3,TRUE);
                INSERT INTO dungeon_squad(player_id,realm_id,number) VALUES(@p,'undying-memory',8);
                INSERT INTO dungeon_squad_member SELECT player_id,realm_id,8,1,instance_id
                    FROM inventory_hero WHERE player_id=@p LIMIT 1;
                INSERT INTO inventory_equipment_capacity(player_id,realm_id)
                    VALUES(@p,'undying-memory') ON DUPLICATE KEY UPDATE capacity=500;
                INSERT INTO inventory_equipment(instance_id,player_id,realm_id,template_id,slot,set_id,item_level,
                    enhance_level,grade,main_kind,main_value,source_ref,source_index)
                    VALUES(@p,@p,'undying-memory','test','weapon','speed',85,0,'epic','attack',10,'test',0);
                INSERT INTO inventory_artifact(instance_id,player_id,realm_id,template_id,source)
                    VALUES(@p,@p,'undying-memory','test','test');
                INSERT INTO inventory_artifact_loadout SELECT instance_id,@p,player_id,realm_id
                    FROM inventory_hero WHERE player_id=@p LIMIT 1;
                INSERT INTO summon_wallet(player_id,realm_id,bookmarks) VALUES(@p,'undying-memory',123)
                    ON DUPLICATE KEY UPDATE bookmarks=123;
                INSERT INTO arena_room(id,host_id,name,allow_chat,rule,created_at)
                    VALUES(@p,@p,'test',1,'default',UTC_TIMESTAMP(6));
                INSERT INTO battle_record(source_id,realm_id,mode,ally_id,metadata,initial_snapshot,started_at)
                    VALUES(@p,'undying-memory','tower',@p,'{}','{}',UTC_TIMESTAMP(6));
                INSERT INTO battle_replay_step(record_id,step_index,frame) VALUES(LAST_INSERT_ID(),0,'{}');
                """)) await setup.ExecuteNonQueryAsync(ct);
            Assert.NotEqual("0", await Read("SELECT COUNT(*) FROM inventory_hero WHERE player_id=@p"));
            Assert.NotEqual("0", await Read("SELECT COUNT(*) FROM mail_delivery WHERE player_id=@p"));
            var reset = new AccountChange(id, uid, name, "reset");
            await Assert.ThrowsAsync<EntryProblem>(() => AccountAdmin.Apply(connection, reset, ct));
            using (var leave = Query("DELETE FROM arena_room WHERE host_id=@p")) await leave.ExecuteNonQueryAsync(ct);
            foreach (var wrong in new[] {reset with { Uid = "0000000000" }, reset with { Name = name+"a" },
                reset with { PlayerId = other }, reset with { Action = "all" }})
                await Assert.ThrowsAsync<EntryProblem>(() => AccountAdmin.Apply(connection, wrong, ct));
            Assert.Equal("999", await Read("SELECT experience FROM player_rank_progress WHERE player_id=@p"));
            string next = (await AccountAdmin.Apply(connection, reset, ct))!;
            Assert.NotEqual(id, next);
            await Assert.ThrowsAsync<EntryProblem>(() => AccountAdmin.Apply(connection, reset, ct));
            await Assert.ThrowsAsync<EntryProblem>(() => entry.SelectRealm("Bearer " + login.Token, ct));
            Assert.Null(await arena.Authenticate("Bearer " + active.Token, ct));
            foreach (string table in new[] {"entry_account","inventory_capacity","inventory_hero","player_rank_progress",
                         "dungeon_progress","dungeon_squad_member","inventory_equipment","inventory_artifact",
                         "inventory_artifact_loadout","summon_wallet",
                         "mailbox","mail_delivery","mail_outbox","player_public_identity","player_realm_membership"})
                Assert.Equal("0", await Read($"SELECT COUNT(*) FROM {table} WHERE player_id=@p"));
            Assert.Equal("0", await Read("SELECT COUNT(*) FROM player_friend WHERE relation_id=@p"));
            Assert.Equal("0", await Read("SELECT COUNT(*) FROM battle_record WHERE ally_id=@p"));
            Assert.Equal("0", await Read("SELECT COUNT(*) FROM arena_player WHERE id=@p"));
            Assert.Equal("1", await Read("SELECT COUNT(*) FROM game_operation_audit WHERE operation='admin.account.reset' AND subject_id=@p"));
            id = next;
            Assert.Equal(uid, await Read(uidSql));
            Assert.Equal(created, await Read("SELECT CAST(created_at AS CHAR) FROM entry_account WHERE player_id=@p"));
            Assert.Equal("0", await Read("SELECT COUNT(*) FROM inventory_capacity WHERE player_id=@p"));
            var again = await entry.Login(email, true, password, ct);
            var fresh = await entry.SelectRealm("Bearer " + again.Token, ct);
            Assert.Equal(id, fresh.Player.Id);
            Assert.Equal(name, fresh.Player.DisplayName);
            Assert.NotEqual("0", await Read("SELECT COUNT(*) FROM inventory_hero WHERE player_id=@p"));
            Assert.Equal("0", await Read("SELECT COUNT(*) FROM player_rank_progress WHERE player_id=@p AND experience>0"));
            var delete = reset with { Action = "delete", PlayerId = id };
            Assert.Null(await AccountAdmin.Apply(connection, delete, ct));
            Assert.Null(await arena.Authenticate("Bearer " + fresh.Token, ct));
            Assert.Equal("1", await Read("SELECT COUNT(*) FROM game_operation_audit WHERE operation='admin.account.delete' AND subject_id=@p"));
            Assert.Equal("888", await Read("SELECT experience FROM player_rank_progress WHERE player_id=@other"));
            Assert.False(await entry.IsRegistered(email, ct));
            await Assert.ThrowsAsync<EntryProblem>(() => entry.Login(name, false, password, ct));
            await Register();
            Assert.True(await entry.IsRegistered(email, ct));
        }
        finally
        {
            using var cleanup = Query("""
                DELETE FROM arena_room WHERE host_id=@p;
                DELETE s FROM battle_replay_step s JOIN battle_record b ON b.id=s.record_id WHERE b.ally_id=@p;
                DELETE FROM battle_record WHERE ally_id=@p;
                DELETE FROM arena_player WHERE id=@other;
                """);
            await cleanup.ExecuteNonQueryAsync(ct);
            string leftover = await Read("SELECT player_id FROM entry_account WHERE email=@email");
            if (leftover.Length > 0)
            {
                id = leftover;
                using var remove = Query("DELETE FROM entry_account WHERE player_id=@p; DELETE FROM arena_player WHERE id=@p;");
                await remove.ExecuteNonQueryAsync(ct);
            }
        }
    }
}
