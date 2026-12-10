using System.Data;
using System.Globalization;
using System.Text.Json;
using AstralOath.Server.Arena;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Shared.Battle;
using MySqlConnector;

namespace AstralOath.Server.BattleRecords;

internal sealed record RecordSeat(string Name, string AvatarId);
internal sealed record ReplayFrame(int Index, int? Side, long DecisionMilliseconds, long TotalWaitMilliseconds,
    bool ServerTimeout, BattlePreviewCommand? Command, BattlePreviewUpdate Update);

/// <summary>Durable immutable event tape. All writes use the caller's battle lock and settlement transaction.</summary>
internal sealed class BattleRecordStore(IConfiguration config)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { IncludeFields = true };

    internal static JsonElement Metadata(ulong seed, string contentHash, uint rules, RecordSeat ally, RecordSeat enemy,
        object formation, string archiveId = "", JsonElement? frenzy = null)
    {
        var (catalog, catalogHash) = ArenaBattleCatalog.ReadEmbeddedCatalog();
        using var artifactStream=typeof(BattleRecordStore).Assembly.GetManifestResourceStream("AstralOath.ArtifactCatalog")
            ?? throw new InvalidDataException("Missing frozen artifact rules.");
        using var artifacts=JsonDocument.Parse(artifactStream);
        return JsonSerializer.SerializeToElement(new
        {
            seed = seed.ToString(CultureInfo.InvariantCulture), contentHash, rulesVersion = rules, ally, enemy,
            replayVersion = 1,
            configuration = new { catalog, formation, artifacts=artifacts.RootElement,
                equipmentRulesVersion=EquipmentStatCalculator.RulesVersion, frenzy },
            // Archive identity is supplied by the signed-release deployment, never a guessed current asset version.
            presentation = new { catalogHash, archiveId }
        }, Json);
    }

    internal static async Task<bool> Exists(MySqlConnection db, MySqlTransaction tx, string source, CancellationToken ct)
        => await Id(db, tx, source, ct) is not null;

    internal static async Task Begin(MySqlConnection db, MySqlTransaction tx, string source, string realm, string mode,
        string ally, string? enemy, JsonElement metadata, BattlePreviewUpdate opening, CancellationToken ct)
    {
        if (await Id(db, tx, source, ct) is not null) return;
        using var add = Sql(db, tx, """
            INSERT INTO battle_record(source_id,realm_id,mode,ally_id,enemy_id,metadata,initial_snapshot,started_at)
            VALUES(@source,@realm,@mode,@ally,@enemy,@meta,@initial,UTC_TIMESTAMP(6))
            """, ("@source",source),("@realm",realm),("@mode",mode),("@ally",ally),("@enemy",enemy),
            ("@meta",metadata.GetRawText()),("@initial",Encode(opening.OpeningSnapshot ?? opening.Snapshot)));
        await add.ExecuteNonQueryAsync(ct);
        await Append(db, tx, source, null, null, 0, 0, false, opening, ct);
    }

    internal static async Task Append(MySqlConnection db, MySqlTransaction tx, string source, BattleSide? side,
        BattlePreviewCommand? command, long decision, long total, bool timeout, BattlePreviewUpdate update, CancellationToken ct)
    {
        var id = await Id(db, tx, source, ct);
        // A battle already in progress before this feature has no complete timing tape. Do not invent one.
        if (id is null) return;
        using var previous = Sql(db,tx,"""
            SELECT step_index,CAST(JSON_UNQUOTE(JSON_EXTRACT(frame,'$.update.snapshot.lastEventSequence')) AS UNSIGNED)
            FROM battle_replay_step WHERE record_id=@id ORDER BY step_index DESC LIMIT 1
            """,("@id",id.Value));
        int index = 0; ulong eventCursor = 0;
        await using(var row=await previous.ExecuteReaderAsync(ct))
            if(await row.ReadAsync(ct)){index=checked(row.GetInt32(0)+1);eventCursor=row.GetUInt64(1);}
        ValidateEvents(update, eventCursor);
        if(decision<0 || total<decision)throw new InvalidDataException("Invalid replay decision timing.");
        var frame=new ReplayFrame(index,side is null?null:(int)side.Value,decision,total,timeout,command,update);
        using var insert=Sql(db,tx,"INSERT INTO battle_replay_step(record_id,step_index,frame) VALUES(@id,@index,@frame)",
            ("@id",id.Value),("@index",index),("@frame",Encode(frame)));
        await insert.ExecuteNonQueryAsync(ct);
        await Complete(db,tx,source,update.Snapshot,ct);
    }

    internal static void ValidateEvents(BattlePreviewUpdate update, ulong cursor)
    {
        if(update.SnapshotReset)throw new InvalidDataException("A reset is not a complete replay tape.");
        foreach(var item in update.Events)
            if(item.Sequence!=checked(++cursor))throw new InvalidDataException("Replay events are missing, duplicated or reordered.");
        if(cursor!=update.Snapshot.LastEventSequence)throw new InvalidDataException("Replay events do not reach the saved snapshot.");
    }

    private static async Task Complete(MySqlConnection db,MySqlTransaction tx,string source,BattleSnapshot snapshot,CancellationToken ct)
    {
        if(snapshot.Outcome==BattleOutcome.InProgress)return;
        using var finish=Sql(db,tx,"""
            UPDATE battle_record SET final_snapshot=@snapshot,outcome=@outcome,turns=@turns,completed_at=UTC_TIMESTAMP(6)
            WHERE source_id=@source AND completed_at IS NULL
            """,("@snapshot",Encode(snapshot)),("@outcome",(int)snapshot.Outcome),("@turns",snapshot.TurnNumber),("@source",source));
        if(await finish.ExecuteNonQueryAsync(ct)==1)
            await OperationAudit.Record(db,tx,"battle.record.complete","server","battle","battle_record",source,null,ct);
    }

    internal static async Task Abandon(MySqlConnection db,MySqlTransaction tx,string source,BattleSnapshot snapshot,CancellationToken ct)
    {
        if(snapshot.BattleId!=source || snapshot.Outcome!=BattleOutcome.InProgress)
            throw new InvalidDataException("Only the actual in-progress dungeon snapshot can be abandoned.");
        using var finish=Sql(db,tx,"""
            UPDATE battle_record SET final_snapshot=@snapshot,outcome=@outcome,turns=@turns,
                metadata=JSON_SET(metadata,'$.terminalReason','abandoned'),completed_at=UTC_TIMESTAMP(6)
            WHERE source_id=@source AND mode='dungeon' AND completed_at IS NULL
            """,("@snapshot",Encode(snapshot)),("@outcome",(int)snapshot.Outcome),("@turns",snapshot.TurnNumber),("@source",source));
        if(await finish.ExecuteNonQueryAsync(ct)==1)
            await OperationAudit.Record(db,tx,"battle.record.abandon","server","battle","battle_record",source,null,ct);
    }

    private static async Task<ulong?> Id(MySqlConnection db,MySqlTransaction tx,string source,CancellationToken ct)
    {
        using var q=Sql(db,tx,"SELECT id FROM battle_record WHERE source_id=@source",("@source",source));
        var result=await q.ExecuteScalarAsync(ct);
        return result is null or DBNull?null:Convert.ToUInt64(result,CultureInfo.InvariantCulture);
    }

    internal async Task<object> List(string owner,string scope,string? before,int? limit,CancellationToken ct)
    {
        if(scope is not("mine" or "all"))throw new EntryProblem(400,"invalid_record_scope");
        int size;ulong? cursor;
        try{size=BattleRecordRules.Limit(limit);cursor=BattleRecordRules.Cursor(before);}
        catch(ArgumentException){throw new EntryProblem(400,"invalid_record_page");}
        await using var db=await Open(owner,ct);
        using var q=Sql(db,null,"""
            SELECT id,mode,JSON_OBJECT('ally',JSON_EXTRACT(metadata,'$.ally'),'enemy',JSON_EXTRACT(metadata,'$.enemy'),
                'contentHash',JSON_EXTRACT(metadata,'$.contentHash'),'rulesVersion',JSON_EXTRACT(metadata,'$.rulesVersion'),
                'presentation',JSON_EXTRACT(metadata,'$.presentation'),'terminalReason',JSON_EXTRACT(metadata,'$.terminalReason')),
                outcome,turns,started_at,completed_at FROM battle_record
            WHERE realm_id=@realm AND completed_at IS NOT NULL
            AND (@all=1 OR ally_id=@owner OR enemy_id=@owner) AND (@cursor IS NULL OR id<@cursor)
            ORDER BY id DESC LIMIT @limit
            """,("@realm",EntryEndpoints.RealmId),("@owner",owner),("@all",scope=="all"),
            ("@cursor",cursor),("@limit",size+1));
        var records=new List<object>();var ids=new List<ulong>();
        await using var rows=await q.ExecuteReaderAsync(ct);
        while(await rows.ReadAsync(ct)){ids.Add(rows.GetUInt64(0));records.Add(Summary(rows));}
        bool more=records.Count>size;if(more){records.RemoveAt(size);ids.RemoveAt(size);}
        return new { records,nextCursor=more?ids[^1].ToString(CultureInfo.InvariantCulture):null };
    }

    internal async Task<object> Detail(string owner,ulong id,CancellationToken ct)
    {
        await using var db=await Open(owner,ct);
        using var q=Sql(db,null,"""
            SELECT id,mode,metadata,outcome,turns,started_at,completed_at,initial_snapshot,final_snapshot
            FROM battle_record WHERE id=@id AND realm_id=@realm AND completed_at IS NOT NULL
            """,("@id",id),("@realm",EntryEndpoints.RealmId));
        await using var row=await q.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct))throw new EntryProblem(404,"battle_record_not_found");
        var meta=Parse(row.GetString(2));
        return new {record=Summary(row),initial=Parse(row.GetString(7)),result=Parse(row.GetString(8)),
            seed=meta.GetProperty("seed"),configuration=meta.GetProperty("configuration"),presentation=meta.GetProperty("presentation")};
    }

    internal async Task<object> Replay(string owner,ulong id,int after,int? limit,CancellationToken ct)
    {
        if(after< -1)throw new EntryProblem(400,"invalid_replay_cursor");
        int size;try{size=BattleRecordRules.Limit(limit);}catch(ArgumentException){throw new EntryProblem(400,"invalid_record_page");}
        await using var db=await Open(owner,ct);
        using(var exists=Sql(db,null,"SELECT id FROM battle_record WHERE id=@id AND realm_id=@realm AND completed_at IS NOT NULL",
            ("@id",id),("@realm",EntryEndpoints.RealmId)))
            if(await exists.ExecuteScalarAsync(ct)is null)throw new EntryProblem(404,"battle_record_not_found");
        using var q=Sql(db,null,"SELECT step_index,frame FROM battle_replay_step WHERE record_id=@id AND step_index>@after ORDER BY step_index LIMIT @limit",
            ("@id",id),("@after",after),("@limit",size+1));
        var steps=new List<JsonElement>();var indices=new List<int>();
        await using var rows=await q.ExecuteReaderAsync(ct);
        while(await rows.ReadAsync(ct)){indices.Add(rows.GetInt32(0));steps.Add(Parse(rows.GetString(1)));}
        bool more=steps.Count>size;if(more){steps.RemoveAt(size);indices.RemoveAt(size);}
        return new{steps,nextCursor=more?(int?)indices[^1]:null};
    }

    private async Task<MySqlConnection> Open(string owner,CancellationToken ct)
    {
        var db=new MySqlConnection(config.GetConnectionString("MySql"));
        try{await db.OpenAsync(ct);if(!await PlayerNicknameRegistry.InRealm(db,owner,ct))throw new EntryProblem(403,"invalid_realm");return db;}
        catch{await db.DisposeAsync();throw;}
    }
    private static object Summary(MySqlDataReader row)
    {
        var meta=Parse(row.GetString(2));ulong id=row.GetUInt64(0);
        return new{id=id.ToString(CultureInfo.InvariantCulture),number=BattleRecordRules.Number(id),mode=row.GetString(1),
            ally=meta.GetProperty("ally"),enemy=meta.GetProperty("enemy"),contentHash=meta.GetProperty("contentHash"),
            rulesVersion=meta.GetProperty("rulesVersion"),replayVersion=1,outcome=row.GetInt32(3),turns=row.GetInt32(4),
            terminalReason=meta.TryGetProperty("terminalReason",out var reason)?reason.GetString():null,
            replayAvailable=meta.GetProperty("presentation").GetProperty("archiveId").GetString() is {Length:32},
            replayUnavailableReason=meta.GetProperty("presentation").GetProperty("archiveId").GetString() is {Length:32}?null:"presentation_archive_unknown",
            startedAt=DateTime.SpecifyKind(row.GetDateTime(5),DateTimeKind.Utc),completedAt=DateTime.SpecifyKind(row.GetDateTime(6),DateTimeKind.Utc)};
    }
    private static JsonElement Parse(string json){using var doc=JsonDocument.Parse(json);return doc.RootElement.Clone();}
    private static string Encode<T>(T value)=>JsonSerializer.Serialize(value,Json);
    private static MySqlCommand Sql(MySqlConnection db,MySqlTransaction? tx,string sql,params(string Name,object? Value)[] values)
    {
        var q=new MySqlCommand(sql,db,tx);foreach(var(name,value)in values)q.Parameters.AddWithValue(name,value??DBNull.Value);return q;
    }
}
