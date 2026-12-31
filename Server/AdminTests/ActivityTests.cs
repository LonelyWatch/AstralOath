using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Admin;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using Xunit;

namespace AstralOath.Admin.Tests;

public sealed class ActivityTests
{
    private sealed class ActivityDbFactAttribute : FactAttribute
    {
        // 无参数，构造隔离库测试标记，无输出。常规后台测试库不自动运行造数用例。
        public ActivityDbFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASTRAL_ACTIVITY_QA_DB")))
                Skip = "Requires an isolated migrated ASTRAL_ACTIVITY_QA_DB.";
        }
    }

    // 无参数，返回 Task。覆盖新旧库、跨服、系统发奖和结算、仅密码校验、频繁进服与北京时间零点去重。
    [ActivityDbFact]
    public async Task OverviewUsesRealPlayersInTheSelectedRealm()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var ct = timeout.Token;
        var connection = Environment.GetEnvironmentVariable("ASTRAL_ACTIVITY_QA_DB")!;
        var target = new MySqlConnectionStringBuilder(connection);
        Assert.Contains(target.Server,new[] { "localhost","127.0.0.1","::1" });
        Assert.Equal("ao_activity_test",target.Database);
        await using var db = new MySqlConnection(connection);
        await db.OpenAsync(ct);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        AdminQueries.Map(app,connection);
        await app.StartAsync(ct);
        using var http = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var ids = Enumerable.Range(0,5).Select(_ => Guid.NewGuid().ToString("N")).ToArray();

        // 无参数，返回 Task<int[]>，按日期读取七日活跃，并确认今日卡片与最后一天同值。
        async Task<int[]> Counts()
        {
            var data = await http.GetFromJsonAsync<JsonElement>("/api/overview?realm=undying-memory",ct);
            int[] counts = data.GetProperty("trend").EnumerateArray().Select(day => day.GetProperty("active").GetInt32()).ToArray();
            Assert.Equal(7,counts.Length);
            Assert.Equal(counts[^1],data.GetProperty("metrics")[1].GetProperty("value").GetInt32());
            return counts;
        }

        using var check = new MySqlCommand("""
            SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='player_daily_activity'
            """,db);
        bool current = Convert.ToInt32(await check.ExecuteScalarAsync(ct)) != 0;
        var before = await Counts();
        try
        {
            using var setup = new MySqlCommand("""
                INSERT INTO arena_player(id,token_hash,display_name,avatar_id,created_at)
                    VALUES (@p,RANDOM_BYTES(32),LEFT(@p,12),'c1001',UTC_TIMESTAMP(6)-INTERVAL 15 DAY);
                INSERT INTO entry_account(player_id,user_key,email,password_salt,password_hash,password_iterations,
                    entry_hash,entry_expires_at,created_at)
                    SELECT @p,LEFT(@p,20),CONCAT(@p,'@example.test'),RANDOM_BYTES(16),RANDOM_BYTES(32),100000,
                           RANDOM_BYTES(32),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)-INTERVAL 15 DAY WHERE @human;
                INSERT INTO player_realm_membership(realm_id,player_id,first_entered_at,last_entered_at,registered)
                    VALUES (@r,@p,UTC_TIMESTAMP(6)-INTERVAL 15 DAY,UTC_TIMESTAMP(6)-INTERVAL 14 DAY,TRUE);
                INSERT INTO game_operation_audit(operation,actor_type,actor_id,subject_type,subject_id,occurred_at)
                    VALUES (@op,@actor,@p,'realm',@r,UTC_TIMESTAMP(6));
                """,db);
            string[] operations = ["entry.realm.select","mail.delivery","entry.realm.select","entry.account.login","arena.weekly.settle"];
            for (int n=0; n<ids.Length; n++)
            {
                setup.Parameters.Clear();
                setup.Parameters.AddWithValue("@p",ids[n]);
                setup.Parameters.AddWithValue("@r",n==2 ? "foreign" : "undying-memory");
                setup.Parameters.AddWithValue("@human",n!=4);
                setup.Parameters.AddWithValue("@actor",n is 1 or 4 ? "arena_player" : "account");
                setup.Parameters.AddWithValue("@op",operations[n]);
                await setup.ExecuteNonQueryAsync(ct);
            }
            using var mark = new MySqlCommand("""
                INSERT INTO game_operation_audit(operation,actor_type,actor_id,subject_type,subject_id,occurred_at) VALUES
                    ('entry.realm.select','account',@p,'realm','undying-memory',DATE(UTC_TIMESTAMP()+INTERVAL 8 HOUR)-INTERVAL 8 HOUR),
                    ('entry.realm.select','account',@p,'realm','undying-memory',DATE(UTC_TIMESTAMP()+INTERVAL 8 HOUR)-INTERVAL 8 HOUR-INTERVAL 1 MICROSECOND);
                """ + (current ? """
                INSERT INTO player_daily_activity(realm_id,active_day,player_id) VALUES
                    ('undying-memory',DATE(UTC_TIMESTAMP()+INTERVAL 8 HOUR),@p),
                    ('undying-memory',DATE(UTC_TIMESTAMP()+INTERVAL 8 HOUR)-INTERVAL 1 DAY,@p),
                    ('foreign',DATE(UTC_TIMESTAMP()+INTERVAL 8 HOUR),@foreign);
                """ : ""),db);
            mark.Parameters.AddWithValue("@p",ids[0]);
            mark.Parameters.AddWithValue("@foreign",ids[2]);
            await mark.ExecuteNonQueryAsync(ct);
            var after = await Counts();
            for(int n=0; n<7; n++) Assert.Equal(before[n] + (n>=5 ? 1 : 0),after[n]);
        }
        finally
        {
            using var cleanup = new MySqlCommand("""
                DELETE FROM game_operation_audit WHERE actor_id=@p;
                DELETE FROM entry_account WHERE player_id=@p;
                DELETE FROM arena_player WHERE id=@p;
                """,db);
            foreach (string id in ids)
            {
                cleanup.Parameters.Clear();
                cleanup.Parameters.AddWithValue("@p",id);
                await cleanup.ExecuteNonQueryAsync(ct);
            }
        }
        Assert.Equal(before,await Counts());
    }
}
