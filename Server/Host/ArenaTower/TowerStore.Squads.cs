using System.Data;
using System.Text;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using MySqlConnector;

namespace AstralOath.Server.ArenaTower;

internal sealed record TowerSquad(int Number, string Name, string[] HeroInstanceIds);
internal sealed record SquadNumber(int Number);
internal sealed record TowerSquads(int SelectedSquad, TowerSquad[] Squads);

internal sealed partial class TowerStore
{
    private static async Task SpendFlag(MySqlConnection db, MySqlTransaction tx, string owner, CancellationToken ct)
    {
        // Carry fractional hours below cap. The first spend from a full stock starts a fresh clock.
        using var get = Sql(db,tx,owner,"SELECT flags,flag_clock,UTC_TIMESTAMP(6) FROM arena_tower_player WHERE "+Owner+" FOR UPDATE");
        int flags;
        DateTime clock,now;
        await using (var row=await get.ExecuteReaderAsync(ct))
        {
            await row.ReadAsync(ct);
            flags=row.GetInt32(0); clock=row.GetDateTime(1); now=row.GetDateTime(2);
        }
        int recovered=Math.Max(0,(int)(now-clock).TotalHours);
        flags=Math.Min(5,flags+recovered);
        if(flags<1) throw new EntryProblem(409,"tower_flags_empty");
        using var update=Sql(db,tx,owner,"UPDATE arena_tower_player SET flags=@flags,flag_clock=@clock WHERE "+Owner,
            ("@flags",flags-1),("@clock",flags==5 ? now : clock.AddHours(recovered)));
        await update.ExecuteNonQueryAsync(ct);
    }

    private static async Task EnsureTowerPlayer(MySqlConnection db, MySqlTransaction tx, string owner, CancellationToken ct)
    {
        using var q = Sql(db,tx,owner,"""
            INSERT INTO arena_tower_player(player_id,realm_id,flag_clock) VALUES(@player,@realm,UTC_TIMESTAMP(6))
            ON DUPLICATE KEY UPDATE player_id=@player
            """);
        await q.ExecuteNonQueryAsync(ct);
    }

    internal async Task<TowerSquads> Squads(string owner, CancellationToken ct)
    {
        await using var db = await Open(owner,ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var result = await ReadSquads(db,tx,owner,ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private static async Task<TowerSquads> ReadSquads(MySqlConnection db, MySqlTransaction tx, string owner, CancellationToken ct)
    {
        int count = 10, selected = 1;
        using (var q = Sql(db,tx,owner,"SELECT squad_count,selected_squad FROM arena_tower_player WHERE "+Owner))
        await using (var rows = await q.ExecuteReaderAsync(ct))
            if (await rows.ReadAsync(ct)) (count,selected) = (rows.GetInt32(0),rows.GetInt32(1));
        var squads = Enumerable.Range(1,count).Select(i => new TowerSquad(i,"默认队伍"+i,["","","",""])).ToArray();
        using var query = Sql(db,tx,owner,"""
            SELECT s.number,s.name,m.slot,m.instance_id,h.template_id FROM arena_tower_squad s
            LEFT JOIN arena_tower_squad_member m USING(player_id,realm_id,number)
            LEFT JOIN inventory_hero h ON h.instance_id=m.instance_id AND h.player_id=s.player_id AND h.realm_id=s.realm_id
            WHERE s.player_id=@player AND s.realm_id=@realm
            """);
        await using var reader = await query.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            int index = reader.GetInt32(0)-1;
            squads[index] = squads[index] with { Name = reader.GetString(1) };
            if (!reader.IsDBNull(4) && HeroLaunchPolicy.Current.Allows(reader.GetString(4)))
                squads[index].HeroInstanceIds[reader.GetInt32(2)-1] = reader.GetString(3);
        }
        return new(selected,squads);
    }

    internal async Task<TowerSquads> AddSquad(string owner, int number, CancellationToken ct)
    {
        await using var db = await Open(owner,ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct);
        await Lock(db,tx,owner,ct);
        await EnsureTowerPlayer(db,tx,owner,ct);
        using var count = Sql(db,tx,owner,"SELECT squad_count FROM arena_tower_player WHERE "+Owner);
        int current = Convert.ToInt32(await count.ExecuteScalarAsync(ct));
        if (number < 11 || number > current+1 || number > ushort.MaxValue) throw new EntryProblem(409,"invalid_squad_number");
        if (number == current+1)
        {
            using var add = Sql(db,tx,owner,"UPDATE arena_tower_player SET squad_count=@n,selected_squad=@n WHERE "+Owner,("@n",number));
            await add.ExecuteNonQueryAsync(ct);
            await OperationAudit.Record(db,tx,"arena.squad.add","arena_player",owner,"squad",number.ToString(),null,ct);
        }
        var result = await ReadSquads(db,tx,owner,ct);
        await tx.CommitAsync(ct);
        return result;
    }

    internal async Task<object> UpdateSquad(string owner, int number, TowerSquad? edit, CancellationToken ct)
    {
        string name = edit?.Name?.Trim() ?? "";
        int nameLimit = name.All(c => c <= 127) ? 16 : 14;
        if (edit != null && (edit.Number != number || name.Length == 0 || name.EnumerateRunes().Count() > nameLimit ||
            name.Any(c => char.IsControl(c) || c is '<' or '>') ||
            edit.HeroInstanceIds is not { Length: 4 } || edit.HeroInstanceIds.Any(id => id == null)))
            throw new EntryProblem(400,"invalid_squad");
        await using var db = await Open(owner,ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct);
        await Lock(db,tx,owner,ct);
        await EnsureTowerPlayer(db,tx,owner,ct);
        using var count = Sql(db,tx,owner,"SELECT squad_count FROM arena_tower_player WHERE "+Owner);
        if (number < 1 || number > Convert.ToInt32(await count.ExecuteScalarAsync(ct))) throw new EntryProblem(400,"invalid_squad_number");
        if (edit == null)
        {
            using var q = Sql(db,tx,owner,"UPDATE arena_tower_player SET selected_squad=@n WHERE "+Owner,("@n",number));
            await q.ExecuteNonQueryAsync(ct);
        }
        else
        {
            var ids = edit.HeroInstanceIds.Where(s=>s.Length!=0).ToArray();
            if (ids.Length > 0)
            {
                var heroes = await inventory.ReadLockedFormation(db, tx, owner, ids, ct);
                if (heroes.Any(hero => !HeroLaunchPolicy.Current.Allows(hero.HeroId)))
                    throw new EntryProblem(409, "hero_not_available");
            }
            using var upsert = Sql(db,tx,owner,"""
                INSERT INTO arena_tower_squad VALUES(@player,@realm,@n,@name) ON DUPLICATE KEY UPDATE name=@name
                """,("@n",number),("@name",name));
            await upsert.ExecuteNonQueryAsync(ct);
            using var clear = Sql(db,tx,owner,"DELETE FROM arena_tower_squad_member WHERE "+Owner+" AND number=@n",("@n",number));
            await clear.ExecuteNonQueryAsync(ct);
            for (int i=0; i<4; i++)
            {
                string id = edit.HeroInstanceIds[i];
                if (id.Length == 0) continue;
                using var insert = Sql(db,tx,owner,"INSERT INTO arena_tower_squad_member VALUES(@player,@realm,@n,@slot,@id)",
                    ("@n",number),("@slot",i+1),("@id",id.ToLowerInvariant()));
                await insert.ExecuteNonQueryAsync(ct);
            }
            await OperationAudit.Record(db,tx,"arena.squad.save","arena_player",owner,"squad",number.ToString(),null,ct);
        }
        await tx.CommitAsync(ct);
        return new { number };
    }
}
