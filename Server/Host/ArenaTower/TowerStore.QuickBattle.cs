using System.Data;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;
using MySqlConnector;

namespace AstralOath.Server.ArenaTower;

internal sealed record TowerQuickReceipt(string BattleId, int Stage, BattleOutcome Outcome, bool FirstClear, int Reward);

internal sealed partial class TowerStore
{
    internal async Task<TowerQuickReceipt> QuickBattle(string owner, int stage, TowerChallenge input, CancellationToken ct)
    {
        await using var db = await Open(owner, ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var (attempt, room) = await LoadChallenge(db, tx, owner, stage, input, true, ct);
        var commands = ResolveQuickTurns(tower, room, ct);
        if (commands.Count > 0)
        {
            using var add = Sql(db, tx, owner,
                "INSERT INTO arena_tower_command(battle_id,sequence,payload) VALUES(@id,@seq,@cmd)", ("@id", attempt.Id));
            var sequence = add.Parameters.Add("@seq", MySqlDbType.UInt64);
            var payload = add.Parameters.Add("@cmd", MySqlDbType.LongText);
            foreach (var command in commands)
            {
                sequence.Value = command.Sequence;
                payload.Value = Encode(command);
                await add.ExecuteNonQueryAsync(ct);
            }
            using var revise = Sql(db, tx, owner, "UPDATE arena_tower_battle SET revision=revision+@count WHERE id=@id",
                ("@id", attempt.Id), ("@count", commands.Count));
            await revise.ExecuteNonQueryAsync(ct);
        }
        var outcome = room.Read(ulong.MaxValue).Snapshot.Outcome;
        await Finish(db, tx, owner, attempt, outcome, ct);
        using var lookup = Sql(db, tx, owner,
            "SELECT credited_points FROM arena_tower_clear WHERE first_battle_id=@id AND " + Owner, ("@id", attempt.Id));
        var credit = await lookup.ExecuteScalarAsync(ct);
        var receipt = new TowerQuickReceipt(attempt.Id, stage, outcome, credit != null, credit == null ? 0 : Convert.ToInt32(credit));
        await tx.CommitAsync(ct);
        cache.RememberBattle(attempt.Id, attempt.Revision + (ulong)commands.Count, room);
        return receipt;
    }

    internal static List<BattlePreviewCommand> ResolveQuickTurns(TowerCatalog tower, BattlePreviewRoom room, CancellationToken ct)
    {
        var commands = new List<BattlePreviewCommand>();
        var snapshot = room.Read(ulong.MaxValue).Snapshot;
        while (snapshot.Outcome == BattleOutcome.InProgress)
        {
            ct.ThrowIfCancellationRequested();
            var action = tower.ChooseAction(snapshot) ?? throw new InvalidDataException("Missing automatic tower battle action.");
            ulong next = snapshot.LastCommandSequence + 1;
            var command = new BattlePreviewCommand(snapshot.RulesVersion, next, $"quick-{next}", snapshot.CurrentActorId,
                action.SkillId, action.TargetId, action.UseSoulBurn, tower.RulesHash) { BattleId = snapshot.BattleId };
            var reply = room.Submit(BattleSide.Ally, command);
            if (reply?.Status != BattleCommandStatus.Accepted)
                throw new InvalidDataException("Automatic tower battle action was rejected.");
            commands.Add(command);
            snapshot = reply.Snapshot;
        }
        return commands;
    }
}
