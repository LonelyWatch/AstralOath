using System.Data;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using MySqlConnector;

namespace AstralOath.Admin;

internal static partial class AdminQueries
{
    // EntryEndpoints supports one realm. Legacy developer guests have no membership row.
    private const string Realm = "undying-memory";
    private sealed record Column(string Key, string Label);
    private sealed record Grid(string Title, Column[] Columns, List<Dictionary<string,object?>> Rows);
    private sealed record Listing(string Title, string Select, string Labels, string From, string Sort,
        string Search = "", string Owner = "p.id = @id", string Restriction = "1=1");

    internal static void Map(WebApplication app, string connectionString)
    {
        app.MapGet("/api/overview", (string? realm, CancellationToken ct) => WithinScope(connectionString,realm,Overview,ct));
        app.MapGet("/api/list/{kind}", (string kind, int? page, int? size, string? q, string? realm, CancellationToken ct) =>
        {
            if (!Lists.TryGetValue(kind,out var list))
                return Task.FromResult<IResult>(Results.NotFound());
            if (page is < 1 or > 1000000 || size is < 1 or > 100 || q?.Length > 128 || q?.Any(char.IsControl) == true)
                return Task.FromResult<IResult>(Results.BadRequest(new { error = "页码、每页条数或关键词无效。" }));
            return WithinScope(connectionString,realm,
                (tx,token) => Page(tx,list,page ?? 1,size ?? 20,q?.Trim() ?? "",token),ct);
        });
        app.MapGet("/api/players/{id}", (string id, string? realm, CancellationToken ct) =>
        {
            if (!Guid.TryParseExact(id,"N",out var parsed))
                return Task.FromResult<IResult>(Results.BadRequest(new { error = "玩家编号无效。" }));
            return WithinScope(connectionString,realm,(tx,token) => Player(tx,parsed.ToString("N"),token),ct);
        });
    }

    private static async Task<IResult> WithinScope(string connection, string? realm,
        Func<MySqlTransaction,CancellationToken,Task<IResult>> query, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(realm) && realm != Realm)
            return Results.BadRequest(new { error = "请选择有效区服。" });
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            await using var db = new MySqlConnection(connection);
            await db.OpenAsync(limit.Token);
            await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead,true,limit.Token);
            var response = await query(tx,limit.Token);
            await tx.CommitAsync(limit.Token);
            return response;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Results.Json(new { error = "查询超时，请缩小范围后重试。" },statusCode:504);
        }
    }

    private static MySqlCommand Query(MySqlTransaction tx, string sql)
    {
        var command = new MySqlCommand(sql,tx.Connection,tx) { CommandTimeout = 8 };
        command.Parameters.AddWithValue("@realm",Realm);
        return command;
    }

    // MySqlDataReader reader 是当前结果集，CancellationToken ct 控制取消。
    // 返回 Task<List<Dictionary<string,object?>>>，完成时提供与白名单列一一对应的页面数据，快照仅输出可读摘要。
    private static async Task<List<Dictionary<string,object?>>> Rows(MySqlDataReader reader,CancellationToken ct)
    {
        var result = new List<Dictionary<string,object?>>();
        while (await reader.ReadAsync(ct))
        {
            var row = new Dictionary<string,object?>();
            for (int i = 0; i < reader.FieldCount; ++i)
            {
                var key = reader.GetName(i);
                var value = reader.GetValue(i);
                row.Add(key,value switch
                {
                    _ when key == "detail" => Describe((string)row["operation"]!, value as string),
                    _ when key == "rewards" => SummonNames(value as string),
                    string id when key is "hero" or "wearer" or "artifact" => CatalogName(id),
                    DBNull => null,
                    DateTime time => DateTime.SpecifyKind(time,DateTimeKind.Utc),
                    _ when key == "registered" => Convert.ToBoolean(value,CultureInfo.InvariantCulture),
                    _ => value
                });
            }
            result.Add(row);
        }
        return result;
    }

    // MySqlTransaction tx 为只读事务，Listing list 限定投影和排序，int page、size 指定分页。string search、string? id
    // 为搜索和玩家筛选，CancellationToken ct 处理取消。返回 Task<(Grid,long)>，完成时给出表格及符合条件的总数。
    // 仅拼接固定报表片段，用户输入一律参数化。
    private static async Task<(Grid Grid,long Total)> Load(MySqlTransaction tx,Listing list,
        int page,int size,string search,string? id,CancellationToken ct)
    {
        bool hasResult = list == Lists["audit"] && await HasAuditResult(tx, ct);
        string projection = list == Lists["audit"] && !hasResult
            ? list.Select.Replace("x.result_json", "NULL", StringComparison.Ordinal) : list.Select;
        var (filter, ids) = NameFilter(list, search, hasResult);
        var where = $"FROM {list.From} WHERE {list.Restriction}";
        if (id != null) where += " AND (" + list.Owner + ")";
        if (search.Length != 0)
            where += " AND (p.id=@key OR LOCATE(@q,p.display_name)>0 OR EXISTS " +
                "(SELECT 1 FROM player_public_identity ident WHERE ident.player_id=p.id AND ident.uid=@uid)" +
                (list.Search == "" ? "" : " OR " + list.Search) + filter + ")";
        string count = id == null ? $"SELECT COUNT(*) {where};" : "";
        using var command = Query(tx,$"""
            {count}
            SELECT p.display_name AS name,{projection},p.id AS playerId,@realm AS realm
            {where} ORDER BY {list.Sort} LIMIT @size OFFSET @offset;
            """);
        command.Parameters.AddWithValue("@id",id);
        command.Parameters.AddWithValue("@q",search);
        if (ids != null) command.Parameters.AddWithValue("@catalog",ids);
        // IDs and catalog keys use ASCII binary. Preserve Unicode only for human-readable names.
        command.Parameters.AddWithValue("@key",search.All(char.IsAscii) ? search : DBNull.Value);
        command.Parameters.AddWithValue("@uid",ulong.TryParse(search,NumberStyles.None,CultureInfo.InvariantCulture,out var uid) ? uid : DBNull.Value);
        command.Parameters.AddWithValue("@size",size);
        command.Parameters.AddWithValue("@offset",(page-1)*size);
        await using var reader = await command.ExecuteReaderAsync(ct);
        long total = 0;
        if (id == null)
        {
            await reader.ReadAsync(ct);
            total = reader.GetInt64(0);
            await reader.NextResultAsync(ct);
        }
        var labels = ("玩家昵称|" + list.Labels + "|玩家编号|区服").Split('|');
        if (labels.Length != reader.FieldCount) throw new InvalidOperationException("Admin column mismatch.");
        var columns = labels.Select((label,i) => new Column(reader.GetName(i),label)).ToArray();
        var rows = await Rows(reader,ct);
        return (new Grid(list.Title,columns,rows),total);
    }

    private static async Task<IResult> Page(MySqlTransaction tx,Listing list,int page,int size,string q,CancellationToken ct)
    {
        var (grid,total) = await Load(tx,list,page,size,q,null,ct);
        return Results.Ok(new { grid.Columns, grid.Rows, page, size, total });
    }

    // bool presence 表示旧库是否已有在线时间表。返回 string，只返回固定 SQL 子句，旧库按可核实的进服和在线证据去重。
    private static string LegacyActivity(bool presence)
    {
        string online = presence
            ? "UNION ALL SELECT player_id,last_seen_at FROM player_presence WHERE realm_id=@realm"
            : "";
        return $"""
            SELECT DATE(seen.at_utc + INTERVAL 8 HOUR),COUNT(DISTINCT seen.player_id)
            FROM (
                SELECT actor_id AS player_id,occurred_at AS at_utc FROM game_operation_audit
                WHERE operation='entry.realm.select' AND actor_type='account' AND subject_type='realm'
                    AND subject_id=@realm AND occurred_at>=@start
                UNION ALL SELECT player_id,first_entered_at FROM player_realm_membership WHERE realm_id=@realm
                UNION ALL SELECT player_id,last_entered_at FROM player_realm_membership WHERE realm_id=@realm
                {online}
            ) seen
            JOIN entry_account a ON a.player_id=seen.player_id
            JOIN player_realm_membership m ON m.realm_id=@realm AND m.player_id=seen.player_id AND m.registered
            WHERE seen.at_utc>=@start AND seen.at_utc<=@now GROUP BY 1
            """;
    }

    // MySqlTransaction tx 是只读事务，CancellationToken ct 控制取消。返回 Task<IResult>，完成时提供总览及最近记录。
    private static async Task<IResult> Overview(MySqlTransaction tx,CancellationToken ct)
    {
        // 对齐游戏服的数据库时钟。管理端单独升级时，迁移 104 之前也可安全查询。
        DateTime now;
        string activeSql;
        using (var check = Query(tx,"""
            SELECT UTC_TIMESTAMP(6),
                EXISTS(SELECT 1 FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='player_daily_activity'),
                EXISTS(SELECT 1 FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='player_presence')
            """))
        await using (var schema = await check.ExecuteReaderAsync(ct))
        {
            await schema.ReadAsync(ct);
            now = DateTime.SpecifyKind(schema.GetDateTime(0),DateTimeKind.Utc);
            activeSql = schema.GetBoolean(1) ? """
                SELECT active_day,COUNT(*) FROM player_daily_activity
                WHERE realm_id=@realm AND active_day BETWEEN DATE(@start + INTERVAL 8 HOUR) AND DATE(@now + INTERVAL 8 HOUR)
                GROUP BY active_day
                """ : LegacyActivity(schema.GetBoolean(2));
        }
        var midnight = now.AddHours(8).Date.AddHours(-8);
        string detail = await HasAuditResult(tx, ct) ? "a.result_json" : "NULL";
        using var command = Query(tx,$"""
            SELECT (SELECT COUNT(*) FROM arena_player),
                (SELECT COUNT(*) FROM mail_delivery WHERE realm_id=@realm AND outcome='active' AND expires_at>@now),
                (SELECT COUNT(*) FROM battle_record WHERE realm_id=@realm AND started_at>=@today)
                    + (SELECT COUNT(*) FROM dungeon_battle WHERE realm_id=@realm AND created_at>=@today),
                (SELECT COUNT(*) FROM game_operation_audit WHERE occurred_at>=@today);
            {activeSql};
            SELECT DATE(created_at + INTERVAL 8 HOUR),COUNT(*)
            FROM arena_player WHERE created_at>=@start GROUP BY 1;
            SELECT a.occurred_at AS at,a.operation,{detail} AS detail,p.id AS playerId,p.display_name AS name,
                CONCAT_WS(' / ',a.subject_type,a.subject_id) AS subject
            FROM game_operation_audit a LEFT JOIN arena_player p ON a.actor_type IN ('arena_player','account') AND a.actor_id=p.id
            ORDER BY a.id DESC LIMIT 12;
            """);
        command.Parameters.AddWithValue("@now",now);
        command.Parameters.AddWithValue("@today",midnight);
        command.Parameters.AddWithValue("@start",midnight.AddDays(-6));
        await using var reader = await command.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        long players = reader.GetInt64(0), pending = reader.GetInt64(1), battles = reader.GetInt64(2), actions = reader.GetInt64(3);
        async Task<Dictionary<DateTime,long>> Dates()
        {
            var counts = new Dictionary<DateTime,long>();
            await reader.NextResultAsync(ct);
            while (await reader.ReadAsync(ct)) counts.Add(reader.GetDateTime(0),reader.GetInt64(1));
            return counts;
        }
        var active = await Dates();
        var created = await Dates();
        var today = midnight.AddHours(8);
        var trend = Enumerable.Range(-6,7).Select(n => today.AddDays(n))
            .Select(day => new { date = day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
                active = active.GetValueOrDefault(day), created = created.GetValueOrDefault(day) }).ToArray();
        await reader.NextResultAsync(ct);
        var recent = await Rows(reader,ct);
        var metrics = new[]
        {
            new { label="玩家总数", value=players, unit="人", hint="含开发游客" },
            new { label="今日活跃", value=trend[^1].active, unit="人", hint="本服成功进服或保持有效连接的去重玩家" },
            new { label="今日新增", value=trend[^1].created, unit="人", hint="今日创建的玩家" },
            new { label="待领取邮件", value=pending, unit="封", hint="未过期且未领取" },
            new { label="今日战斗", value=battles, unit="场", hint="竞技场及副本开战数" },
            new { label="今日操作", value=actions, unit="次", hint="含系统及运营审计" }
        };
        return Results.Ok(new { metrics, trend, recent, realms = new[]{Realm}, asOf=now });
    }
}
