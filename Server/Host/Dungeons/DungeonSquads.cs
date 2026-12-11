using System.Data;
using System.Globalization;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using MySqlConnector;

namespace AstralOath.Server.Dungeons;

internal sealed record DungeonSquadInput(string?[] HeroInstanceIds,string? Name=null,int? Number=null);
internal sealed record DungeonSquadNumber(int Number);
internal sealed record DungeonSquad(int Number, string Name, string[] HeroInstanceIds);
internal sealed record DungeonSquadList(int SelectedSquad, DungeonSquad[] Squads,int MaximumSquads);

internal sealed class DungeonSquads(IConfiguration config, InventoryStore inventory)
{
    private const string Owner = "player_id=@player AND realm_id=@realm";
    private sealed record Rule(int Count, int Maximum, string Pattern);
    private sealed record PlayerState(int Count, int Selected);

    internal async Task<DungeonSquadList> Read(string owner, CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await Lock(db, tx, owner, ct);
        var rule = await Rules(db, tx, ct);
        var state=await EnsureState(db,tx,owner,rule,ct);
        var result = await ReadList(db, tx, owner, rule, state, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    internal async Task<DungeonSquadList> Save(string owner, int number, DungeonSquadInput input, CancellationToken ct)
    {
        var slots = Canonical(input);
        if(input.Number.HasValue && input.Number.Value!=number)throw new EntryProblem(400,"invalid_dungeon_squad");
        string? name=input.Name==null?null:SquadInput.Name(input.Name,"invalid_dungeon_squad");
        await using var db = await Open(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await Lock(db, tx, owner, ct);
        var rule = await Rules(db, tx, ct);
        var state=await EnsureState(db,tx,owner,rule,ct);
        RequireNumber(number, state);
        var ids = slots.Where(id => id.Length != 0).ToArray();
        if (ids.Length != 0)
        {
            var heroes = await inventory.ReadLockedFormation(db, tx, owner, ids, ct);
            if (heroes.Any(hero => !HeroLaunchPolicy.Current.Allows(hero.HeroId)))
                throw new EntryProblem(409, "hero_not_available");
        }
        var old = await RawSlots(db, tx, owner, number, ct);
        string? oldName=await RawName(db,tx,owner,number,ct);
        if (!slots.SequenceEqual(old, StringComparer.Ordinal) || name!=null && !string.Equals(name,oldName,StringComparison.Ordinal))
        {
            using (var ensure = Sql(db, tx, owner, "INSERT INTO dungeon_squad(player_id,realm_id,number,name) VALUES(@player,@realm,@number,@name) ON DUPLICATE KEY UPDATE name=COALESCE(@name,name)", ("@number", number),("@name",name is null?DBNull.Value:name)))
                await ensure.ExecuteNonQueryAsync(ct);
            using (var clear = Sql(db, tx, owner, "DELETE FROM dungeon_squad_member WHERE " + Owner + " AND number=@number", ("@number", number)))
                await clear.ExecuteNonQueryAsync(ct);
            for (int i = 0; i < slots.Length; i++)
            {
                using var insert = Sql(db, tx, owner, "INSERT INTO dungeon_squad_member(player_id,realm_id,number,slot,instance_id) VALUES(@player,@realm,@number,@slot,@hero)",
                    ("@number", number), ("@slot", i + 1), ("@hero", slots[i].Length == 0 ? DBNull.Value : slots[i]));
                await insert.ExecuteNonQueryAsync(ct);
            }
            await Audit(db, tx, owner, "save", number, ct);
        }
        var result = await ReadList(db, tx, owner, rule, state, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    internal async Task<DungeonSquadList> Select(string owner, int number, CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await Lock(db, tx, owner, ct);
        var rule = await Rules(db, tx, ct);
        var state=await EnsureState(db,tx,owner,rule,ct);
        RequireNumber(number, state);
        if (state.Selected != number)
        {
            await WriteSelected(db, tx, owner, number, ct);
            state=state with{Selected=number};
        }
        var result = await ReadList(db, tx, owner, rule, state, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    internal async Task<DungeonSquadList> Add(string owner,int number,CancellationToken ct)
    {
        await using var db=await Open(ct);
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct);
        await Lock(db,tx,owner,ct);
        var rule=await Rules(db,tx,ct);
        var state=await EnsureState(db,tx,owner,rule,ct);
        if(number<1 || number>state.Count+1)throw new EntryProblem(409,"invalid_dungeon_squad_number");
        if(number==state.Count+1)
        {
            if(number>rule.Maximum)throw new EntryProblem(409,"invalid_dungeon_squad_number");
            using var add=Sql(db,tx,owner,"UPDATE dungeon_squad_selected SET squad_count=@number,number=@number WHERE "+Owner,("@number",number));
            await add.ExecuteNonQueryAsync(ct);
            await Audit(db,tx,owner,"add",number,ct);
            state=new(number,number);
        }
        var result=await ReadList(db,tx,owner,rule,state,ct);
        await tx.CommitAsync(ct);return result;
    }

    private async Task<MySqlConnection> Open(CancellationToken ct)
    {
        string? connection = config.GetConnectionString("MySql");
        if (string.IsNullOrWhiteSpace(connection)) throw new EntryProblem(503, "database_unavailable");
        var db = new MySqlConnection(connection);
        try { await db.OpenAsync(ct); return db; }
        catch { await db.DisposeAsync(); throw; }
    }

    private static async Task Lock(MySqlConnection db, MySqlTransaction tx, string owner, CancellationToken ct)
    {
        await InventoryStore.LockInventoryOwner(db, tx, owner, ct);
        if (!await PlayerNicknameRegistry.InRealm(db, owner, ct, tx)) throw new EntryProblem(403, "invalid_realm");
    }

    private static string[] Canonical(DungeonSquadInput? input)
    {
        if (input?.HeroInstanceIds is not { Length: <= 4 }) throw new EntryProblem(400, "invalid_dungeon_squad");
        var slots = new[] { "", "", "", "" };
        var distinct = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < input.HeroInstanceIds.Length; i++)
        {
            string? value = input.HeroInstanceIds[i];
            if (string.IsNullOrEmpty(value)) continue;
            if (!Guid.TryParseExact(value, "N", out var id) || id == Guid.Empty || !distinct.Add(id.ToString("N")))
                throw new EntryProblem(400, "invalid_dungeon_squad");
            slots[i] = id.ToString("N");
        }
        return slots;
    }

    private static void RequireNumber(int number, PlayerState state)
    {
        if (number < 1 || number > state.Count) throw new EntryProblem(400, "invalid_dungeon_squad_number");
    }

    private static async Task<Rule> Rules(MySqlConnection db, MySqlTransaction tx, CancellationToken ct)
    {
        using var query = Sql(db, tx, null, "SELECT squad_count,max_count,name_pattern FROM dungeon_squad_rule WHERE realm_id=@realm FOR SHARE");
        await using var row = await query.ExecuteReaderAsync(ct);
        if (!await row.ReadAsync(ct)) throw new EntryProblem(503, "dungeon_squad_rules_unavailable");
        int count = row.GetInt32(0), maximum=row.GetInt32(1); string pattern = row.GetString(2);
        string remainder = pattern.Replace("{number}", "", StringComparison.Ordinal);
        if (count < 1 || count > ushort.MaxValue || maximum<count || maximum>ushort.MaxValue || pattern.Length is 0 or > 96 || !pattern.Contains("{number}", StringComparison.Ordinal) ||
            remainder.Any(c => char.IsControl(c) || c is '{' or '}' or '<' or '>'))
            throw new EntryProblem(503, "dungeon_squad_rules_invalid");
        return new(count, maximum, pattern);
    }

    private static async Task<PlayerState> EnsureState(MySqlConnection db,MySqlTransaction tx,string owner,Rule rule,CancellationToken ct)
    {
        using(var create=Sql(db,tx,owner,"INSERT INTO dungeon_squad_selected(player_id,realm_id,number,squad_count) VALUES(@player,@realm,1,@count) ON DUPLICATE KEY UPDATE player_id=@player",("@count",rule.Count)))
            await create.ExecuteNonQueryAsync(ct);
        using var query=Sql(db,tx,owner,"SELECT squad_count,number FROM dungeon_squad_selected WHERE "+Owner);
        await using var row=await query.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct))throw new EntryProblem(503,"dungeon_squad_invalid");
        int count=row.GetInt32(0),selected=row.GetInt32(1);
        if(count<1 || count>ushort.MaxValue || selected<1 || selected>count)throw new EntryProblem(503,"dungeon_squad_invalid");
        return new(count,selected);
    }

    private static async Task<DungeonSquadList> ReadList(MySqlConnection db, MySqlTransaction tx, string owner, Rule rule, PlayerState state,CancellationToken ct)
    {
        var squads = Enumerable.Range(1, state.Count).Select(number => new DungeonSquad(number,
            rule.Pattern.Replace("{number}", number.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal), ["", "", "", ""])).ToArray();
        using var query = Sql(db, tx, owner, """
            SELECT s.number,s.name,m.slot,m.instance_id,h.template_id FROM dungeon_squad s
            LEFT JOIN dungeon_squad_member m ON m.player_id=s.player_id AND m.realm_id=s.realm_id AND m.number=s.number
            LEFT JOIN inventory_hero h ON h.instance_id=m.instance_id AND h.player_id=s.player_id AND h.realm_id=s.realm_id
            WHERE s.player_id=@player AND s.realm_id=@realm AND s.number BETWEEN 1 AND @count
            """, ("@count", state.Count));
        await using var row = await query.ExecuteReaderAsync(ct);
        while (await row.ReadAsync(ct))
        {
            int number = row.GetInt32(0);
            if(!row.IsDBNull(1))squads[number-1]=squads[number-1] with{Name=row.GetString(1)};
            if(row.IsDBNull(2))continue;
            int slot = row.GetInt32(2);
            if (slot is < 1 or > 4) throw new EntryProblem(503, "dungeon_squad_invalid");
            if (!row.IsDBNull(4) && HeroLaunchPolicy.Current.Allows(row.GetString(4)))
                squads[number - 1].HeroInstanceIds[slot - 1] = row.GetString(3);
        }
        return new(state.Selected, squads,rule.Maximum);
    }

    private static async Task<string[]> RawSlots(MySqlConnection db, MySqlTransaction tx, string owner, int number, CancellationToken ct)
    {
        var slots = new[] { "", "", "", "" };
        using var query = Sql(db, tx, owner, "SELECT slot,instance_id FROM dungeon_squad_member WHERE " + Owner + " AND number=@number", ("@number", number));
        await using var row = await query.ExecuteReaderAsync(ct);
        while (await row.ReadAsync(ct))
        {
            int slot = row.GetInt32(0);
            if (slot is < 1 or > 4) throw new EntryProblem(503, "dungeon_squad_invalid");
            if (!row.IsDBNull(1)) slots[slot - 1] = row.GetString(1);
        }
        return slots;
    }

    private static async Task<string?> RawName(MySqlConnection db, MySqlTransaction tx, string owner,int number, CancellationToken ct)
    {
        using var query=Sql(db,tx,owner,"SELECT name FROM dungeon_squad WHERE "+Owner+" AND number=@number",("@number",number));
        return await query.ExecuteScalarAsync(ct) as string;
    }

    private static async Task WriteSelected(MySqlConnection db, MySqlTransaction tx, string owner, int number, CancellationToken ct)
    {
        using var write = Sql(db, tx, owner, "UPDATE dungeon_squad_selected SET number=@number WHERE "+Owner, ("@number", number));
        await write.ExecuteNonQueryAsync(ct);
        await Audit(db, tx, owner, "select", number, ct);
    }

    private static Task Audit(MySqlConnection db, MySqlTransaction tx, string owner, string action, int number, CancellationToken ct) =>
        OperationAudit.Record(db, tx, "dungeon.squad." + action, "arena_player", owner, "dungeon_squad", number.ToString(CultureInfo.InvariantCulture), null, ct);

    private static MySqlCommand Sql(MySqlConnection db, MySqlTransaction tx, string? owner, string text, params (string Key, object Value)[] parameters)
    {
        var query = new MySqlCommand(text, db, tx);
        query.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        if (owner != null) query.Parameters.AddWithValue("@player", owner);
        foreach (var (key, value) in parameters) query.Parameters.AddWithValue(key, value);
        return query;
    }
}
