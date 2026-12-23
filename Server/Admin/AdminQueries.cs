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

    // All fragments come from the private inventory of read models. User input stays in parameters.
    private static async Task<(Grid Grid,long Total)> Load(MySqlTransaction tx,Listing list,
        int page,int size,string search,string? id,CancellationToken ct)
    {
        var where = $"FROM {list.From} WHERE {list.Restriction}";
        if (id != null) where += " AND (" + list.Owner + ")";
        if (search.Length != 0)
            where += " AND (p.id=@key OR LOCATE(@q,p.display_name)>0 OR EXISTS " +
                "(SELECT 1 FROM player_public_identity ident WHERE ident.player_id=p.id AND ident.uid=@uid)" +
                (list.Search == "" ? "" : " OR " + list.Search) + ")";
        string count = id == null ? $"SELECT COUNT(*) {where};" : "";
        using var command = Query(tx,$"""
            {count}
            SELECT p.display_name AS name,{list.Select},p.id AS playerId,@realm AS realm
            {where} ORDER BY {list.Sort} LIMIT @size OFFSET @offset;
            """);
        command.Parameters.AddWithValue("@id",id);
        command.Parameters.AddWithValue("@q",search);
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

    private static async Task<IResult> Overview(MySqlTransaction tx,CancellationToken ct)
    {
        DateTime now = DateTime.UtcNow;
        var midnight = now.AddHours(8).Date.AddHours(-8);
        using var command = Query(tx,"""
            SELECT (SELECT COUNT(*) FROM arena_player),
                (SELECT COUNT(*) FROM mail_delivery WHERE realm_id=@realm AND outcome='active' AND expires_at>@now),
                (SELECT COUNT(*) FROM battle_record WHERE realm_id=@realm AND started_at>=@today)
                    + (SELECT COUNT(*) FROM dungeon_battle WHERE realm_id=@realm AND created_at>=@today),
                (SELECT COUNT(*) FROM game_operation_audit WHERE occurred_at>=@today);
            SELECT DATE(occurred_at + INTERVAL 8 HOUR),COUNT(DISTINCT actor_id)
            FROM game_operation_audit WHERE occurred_at>=@start AND actor_type IN ('arena_player','account') GROUP BY 1;
            SELECT DATE(created_at + INTERVAL 8 HOUR),COUNT(*)
            FROM arena_player WHERE created_at>=@start GROUP BY 1;
            SELECT a.occurred_at AS at,a.operation,p.id AS playerId,p.display_name AS name,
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
            new { label="今日活跃", value=trend[^1].active, unit="人", hint="有操作记录的去重玩家" },
            new { label="今日新增", value=trend[^1].created, unit="人", hint="今日创建的玩家" },
            new { label="待领取邮件", value=pending, unit="封", hint="未过期且未领取" },
            new { label="今日战斗", value=battles, unit="场", hint="竞技场及副本开战数" },
            new { label="今日操作", value=actions, unit="次", hint="含系统及运营审计" }
        };
        return Results.Ok(new { metrics, trend, recent, realms = new[]{Realm}, asOf=now });
    }
}
