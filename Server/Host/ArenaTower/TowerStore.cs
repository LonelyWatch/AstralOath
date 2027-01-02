using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using AstralOath.Server.Battle;
using AstralOath.Server.BattleRecords;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using AstralOath.Server.Summon;
using AstralOath.Shared.Battle;
using MySqlConnector;

namespace AstralOath.Server.ArenaTower;

internal sealed record TowerChallenge(string RequestId, string[] HeroInstanceIds);
internal sealed record TowerReward(int Stage, int BasePoints, int StreakBonus, int WinStreak,
    int ScoreBefore = 0, int ScoreAfter = 0, string RankId = "", int Division = 0, int RankSkystones = 0)
{
    public int CreditedPoints => BasePoints + StreakBonus;
    public int ScoreGain => ScoreAfter - ScoreBefore;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Surrendered { get; init; }
}

/// <summary>创建竞技场仓库。config 提供数据库配置，tower 为关卡目录，inventory 管理阵容，cache 为战斗目录，
/// summon 负责钱包入账，developmentAccess 决定能否读取开发跳关记录。</summary>
internal sealed partial class TowerStore(IConfiguration config, TowerCatalog tower, InventoryStore inventory,
    ArenaBattleCatalog cache, SummonStore summon, DevelopmentAccess developmentAccess)
{
    private sealed record Attempt(string Id, ulong Seed, string Hash, TowerHero[] Heroes, TowerStage Stage, ulong Revision,
        BattleOutcome Outcome = BattleOutcome.InProgress, bool Surrendered = false);
    private const string Fields = "id,seed,rules_hash,allies,defense,revision,outcome," +
        "COALESCE(JSON_UNQUOTE(JSON_EXTRACT(reward_receipt,'$.surrendered'))='true',0)";
    private const string Owner = "player_id=@player AND realm_id=@realm";

    private static int NextWinBonus(int streak) => Math.Min(streak, 5);

    private async Task<MySqlConnection> Open(string owner, CancellationToken ct)
    {
        var settings = config.GetConnectionString("MySql");
        if (string.IsNullOrWhiteSpace(settings)) throw new EntryProblem(503, "database_unavailable");
        var db = new MySqlConnection(settings);
        try
        {
            await db.OpenAsync(ct);
            if (!await PlayerNicknameRegistry.InRealm(db, owner, ct)) throw new EntryProblem(403, "invalid_realm");
            return db;
        }
        catch { await db.DisposeAsync(); throw; }
    }

    private static MySqlCommand Sql(MySqlConnection db, MySqlTransaction? tx, string player, string sql,
        params (string Name, object Value)[] values)
    {
        var command = new MySqlCommand(sql, db, tx);
        command.Parameters.AddWithValue("@player", player);
        command.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value);
        return command;
    }

    private static async Task Lock(MySqlConnection db, MySqlTransaction tx, string owner, CancellationToken ct)
    {
        using var q = Sql(db, tx, owner, "SELECT id FROM arena_player WHERE id=@player FOR UPDATE");
        if (await q.ExecuteScalarAsync(ct) == null) throw new EntryProblem(401, "unauthorized");
    }

    private static async Task<int> Highest(MySqlConnection db, MySqlTransaction? tx, string owner, CancellationToken ct)
    {
        using var q = Sql(db, tx, owner, "SELECT COALESCE(MAX(stage),0) FROM arena_tower_clear WHERE " + Owner);
        return Convert.ToInt32(await q.ExecuteScalarAsync(ct));
    }

    // The unique stage rows are authoritative for both historic and new progress. GM unlocks may leave holes.
    private static async Task<HashSet<int>> Clears(MySqlConnection db, MySqlTransaction tx, string owner, CancellationToken ct)
    {
        using var q = Sql(db, tx, owner, "SELECT stage FROM arena_tower_clear WHERE " + Owner);
        await using var rows = await q.ExecuteReaderAsync(ct);
        var stages = new HashSet<int>();
        while (await rows.ReadAsync(ct)) stages.Add(rows.GetInt32(0));
        return stages;
    }

    private static async Task<HashSet<string>> Claims(MySqlConnection db, MySqlTransaction tx, string owner, CancellationToken ct)
    {
        using var q = Sql(db, tx, owner, $"""
            SELECT operation_id FROM summon_wallet_entry
            WHERE {Owner} AND operation_id LIKE @prefix AND currency='skystones'
            """, ("@prefix", TowerRank.ClaimPrefix + "%"));
        await using var rows = await q.ExecuteReaderAsync(ct);
        var claims = new HashSet<string>(StringComparer.Ordinal);
        while (await rows.ReadAsync(ct)) claims.Add(rows.GetString(0));
        return claims;
    }

    internal Task<object> List(string owner, CancellationToken ct) => Page(owner, null, ct);

    internal Task<object> ClaimRank(string owner, string rankId, int division, CancellationToken ct)
    {
        var rank = tower.Ranks.SingleOrDefault(r => r.RankId == rankId && r.Division == division)
            ?? throw new EntryProblem(404, "tower_rank_not_found");
        return Page(owner, rank, ct);
    }

    /// <summary>db 和 tx 为当前连接与事务，owner 为玩家，highest 是最高真实通关关卡，ct 控制取消。
    /// 返回 Task&lt;int&gt; 表示可挑战的关卡上界，非本机开发服完全跳过 GM 记录。</summary>
    private async Task<int> UnlockedStage(MySqlConnection db, MySqlTransaction tx, string owner, int highest, CancellationToken ct) =>
        developmentAccess.Enabled ? Math.Max(highest + 1, await GmTowerProgress.Read(db, tx, owner, ct)) : highest + 1;

    /// <summary>owner 为玩家，claim 是可选段位领奖请求，ct 控制取消。返回 Task&lt;object&gt;，包含玩家进度、段位与关卡列表。</summary>
    private async Task<object> Page(string owner, TowerRank? claim, CancellationToken ct)
    {
        await using var db = await Open(owner, ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        // Take the same owner lock as settlement and wallet writes before opening the read snapshot.
        if (claim != null) await Lock(db, tx, owner, ct);
        var clears = await Clears(db, tx, owner, ct);
        int highest = clears.Count == 0 ? 0 : clears.Max();
        int score = clears.Count * TowerCatalog.ScorePerClear;
        var current = tower.RankAt(score);
        var claims = await Claims(db, tx, owner, ct);
        if (claim != null)
        {
            if (claim.Skystones == 0 || score < claim.RequiredScore) throw new EntryProblem(409, "tower_rank_unavailable");
            if (claims.Add(claim.ClaimKey))
            {
                await summon.CreditSkystones(db, tx, owner, claim.ClaimKey, claim.Skystones, ct);
                await OperationAudit.Record(db, tx, "arena.tower.claim_rank", "arena_player", owner, "tower_rank", claim.ClaimKey, null, ct);
            }
        }
        int unlocked = await UnlockedStage(db, tx, owner, highest, ct);
        var rank = await PlayerRank.Read(db, tx, ct);
        int simulationHeroCount = await Arena.ArenaStore.SimulationHeroCount(db, tx, owner, cache, false, ct);
        using var q = Sql(db,tx,owner,"""
            SELECT p.display_name,COALESCE(r.experience,0),COALESCE(t.win_streak,0),
                COALESCE(CASE WHEN t.flags>=5 THEN t.flags ELSE LEAST(5,t.flags+GREATEST(0,TIMESTAMPDIFF(HOUR,t.flag_clock,UTC_TIMESTAMP(6)))) END,5),
                COALESCE(w.balance,0),COALESCE(g.balance,0),COALESCE(m.skystones,0)
            FROM arena_player p
            LEFT JOIN player_rank_progress r ON r.player_id=p.id AND r.realm_id=@realm
            LEFT JOIN arena_tower_player t ON t.player_id=p.id AND t.realm_id=@realm
            LEFT JOIN arena_tower_wallet w ON w.player_id=p.id AND w.realm_id=@realm AND w.currency_id='conquest_point'
            LEFT JOIN inventory_artifact_material g ON g.player_id=p.id AND g.realm_id=@realm AND g.material_id='gold'
            LEFT JOIN summon_wallet_materials m ON m.player_id=p.id AND m.realm_id=@realm WHERE p.id=@player
            """);
        await using var row = await q.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct)) throw new EntryProblem(401,"unauthorized");
        int winStreak = row.GetInt32(2);
        var result = new { playerName=row.GetString(0),playerRank=rank.Level(row.GetInt64(1)),opponentRank=rank.ExperienceAtRank.Length,
            simulationHeroCount,winStreak,nextWinBonus=NextWinBonus(winStreak),flags=row.GetInt32(3),conquestPoints=row.GetInt64(4),gold=row.GetInt64(5),crystals=row.GetInt64(6),
            highestCleared = highest, currentStage = Math.Min(tower.Stages.Length, unlocked),
            score, scorePerClear = TowerCatalog.ScorePerClear, current.RankId, current.Division,
            ranks = tower.Ranks.Select(r => new { r.RankId, r.Division, r.RequiredScore, r.Skystones,
                r.WeeklySkystones, r.WeeklyMedals, claimed = claims.Contains(r.ClaimKey) }),
            stages = tower.Stages.Select(s => new { s.Stage, s.HeroIds, heroStars = s.Defenders.Select(d => d.Stars), heroAwakenings = s.Defenders.Select(d => d.Awakenings), s.Level, s.Reward, cleared = clears.Contains(s.Stage), unlocked = s.Stage <= unlocked }) };
        await row.DisposeAsync();
        await tx.CommitAsync(ct);
        return result;
    }

    internal async Task<object> ClearTeam(string owner, int stage, CancellationToken ct)
    {
        tower.Stage(stage);
        await using var db = await Open(owner, ct);
        using var q = Sql(db, null, owner, """
            SELECT b.allies,b.defense FROM arena_tower_clear c JOIN arena_tower_battle b ON b.id=c.first_battle_id
            WHERE c.player_id=@player AND c.realm_id=@realm AND c.stage=@stage
            """, ("@stage", stage));
        await using var rows = await q.ExecuteReaderAsync(ct);
        if (!await rows.ReadAsync(ct)) throw new EntryProblem(404, "tower_not_cleared");
        var heroes = Decode<TowerHero[]>(rows.GetString(0));
        using var defense = JsonDocument.Parse(rows.GetString(1));
        return new { stage, defenderHeroIds = defense.RootElement.GetProperty("heroIds").Deserialize<string[]>(),
            heroes = heroes.Select(h => new { h.InstanceId, h.HeroId, h.Level, h.Stars, h.Awakenings, h.Slot }) };
    }

    /// <summary>owner 为玩家，stage 为目标关卡，input 携带阵容和请求号，ct 控制取消。
    /// 返回 Task&lt;BattlePreviewInvitation&gt;，新挑战校验关卡开放条件，已受理请求复用原战斗。</summary>
    internal async Task<BattlePreviewInvitation> Challenge(string owner, int stage, TowerChallenge input, CancellationToken ct)
    {
        await using var db = await Open(owner, ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var defense = tower.Stage(stage);
        if (!Guid.TryParseExact(input.RequestId, "N", out var key) || key == Guid.Empty ||
            input.HeroInstanceIds is not { Length: >= 1 and <= 4 } || input.HeroInstanceIds.All(string.IsNullOrEmpty) ||
            input.HeroInstanceIds.Any(i => i == null || (i.Length != 0 && !Guid.TryParseExact(i, "N", out _))))
            throw new EntryProblem(400, "invalid_tower_challenge");
        var slots = input.HeroInstanceIds.Select((id,i)=>(id,slot:i+1)).Where(s=>s.id.Length!=0).ToArray();
        var ids = slots.Select(s => s.id.ToLowerInvariant()).ToArray();
        await Lock(db, tx, owner, ct);
        using var lookup = Sql(db, tx, owner, $"SELECT {Fields} FROM arena_tower_battle WHERE {Owner} AND request_id=@req", ("@req", key.ToString("N")));
        var attempt = await ReadAttempt(lookup, ct);
        BattlePreviewRoom room;
        if (attempt != null)
        {
            await RequirePresentation(db,tx,attempt.Id,ct);
            if (attempt.Stage.Stage != stage || !attempt.Heroes.Select(h => h.InstanceId).SequenceEqual(ids) ||
                !attempt.Heroes.Select(h=>h.Slot).SequenceEqual(slots.Select(s=>s.slot))) throw new EntryProblem(409, "request_conflict");
            room = await Restore(db, tx, owner, attempt, ct);
        }
        else
        {
            int unlocked = await UnlockedStage(db, tx, owner, await Highest(db, tx, owner, ct), ct);
            if (stage > unlocked) throw new EntryProblem(409, "tower_stage_locked");
            var owned = await inventory.ReadLockedFormation(db, tx, owner, ids, ct);
            if (owned.Any(hero => !HeroLaunchPolicy.Current.Allows(hero.HeroId)))
                throw new EntryProblem(409, "hero_not_available");
            await EnsureTowerPlayer(db,tx,owner,ct);
            await SpendFlag(db,tx,owner,ct);
            var team = owned.Select((h, i) => TowerHero.Freeze(ids[i], slots[i].slot, h)).ToArray();
            attempt = new Attempt("tower-" + Guid.NewGuid().ToString("N"), ArenaBattleCatalog.NewSeed(), tower.RulesHash, team, defense, 0);
            var openingSteps = new List<BattlePreviewUpdate>();
            room = tower.CreateRoom(attempt.Id, attempt.Seed, team, defense, openingSteps: openingSteps);
            using var insert = Sql(db, tx, owner, """
                INSERT INTO arena_tower_battle(id,player_id,realm_id,request_id,stage,seed,rules_hash,allies,defense,created_at)
                VALUES(@id,@player,@realm,@req,@stage,@seed,@hash,@team,@defense,UTC_TIMESTAMP(6))
                """, ("@id", attempt.Id), ("@req", key.ToString("N")), ("@stage", stage), ("@seed", attempt.Seed), ("@hash", attempt.Hash),
                ("@team", Encode(team)), ("@defense", Encode(defense)));
            await insert.ExecuteNonQueryAsync(ct);
            await BeginRecord(db, tx, owner, attempt, openingSteps, ct);
            await OperationAudit.Record(db, tx, "arena.tower.challenge", "arena_player", owner, "tower_battle", attempt.Id, null, ct);
            await Finish(db, tx, owner, attempt, room.Read(0).Snapshot.Outcome, ct);
        }
        await tx.CommitAsync(ct);
        cache.RememberBattle(attempt.Id, attempt.Revision, room);
        return new BattlePreviewInvitation(attempt.Id, "", "", DateTimeOffset.MaxValue, attempt.Hash, ReadUpdate(room, attempt, 0))
            { BattleContentHash = tower.BattleHash };
    }

    /// <summary>owner 为玩家，id 为战斗编号，after 为客户端事件游标，ct 控制取消。返回含投降终局在内的已提交战斗更新。</summary>
    internal async Task<BattlePreviewUpdate> Read(string owner, string id, ulong after, CancellationToken ct)
    {
        await using var db = await Open(owner, ct);
        // Attempt revision and the command cursor must describe the same committed snapshot.
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var attempt = await Owned(db, tx, owner, id, ct);
        await RequirePresentation(db,tx,id,ct);
        var room = cache.FindBattle(id, attempt.Revision);
        if (room == null)
        {
            room = await Restore(db, tx, owner, attempt, ct);
            cache.RememberBattle(id, attempt.Revision, room);
        }
        await tx.CommitAsync(ct);
        return ReadUpdate(room, attempt, after);
    }

    /// <summary>owner 为玩家，id 为战斗编号，ct 控制取消。返回 Task，按战斗编号幂等记录投降并在同一事务内结算败局。</summary>
    internal async Task Surrender(string owner, string id, CancellationToken ct)
    {
        await using var db = await Open(owner, ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await Lock(db, tx, owner, ct);
        var attempt = await Owned(db, tx, owner, id, ct);
        await RequirePresentation(db, tx, id, ct);
        if (!attempt.Surrendered)
        {
            if (attempt.Outcome != BattleOutcome.InProgress) throw new EntryProblem(409, "tower_battle_finished");
            var room = await Restore(db, tx, owner, attempt, ct);
            var snapshot = room.Read(0).Snapshot;
            if (snapshot.Outcome != BattleOutcome.InProgress) throw new EntryProblem(409, "tower_battle_finished");
            // 投降是服务端终局，没有技能、伤害或额外行动。私有出招历史和已缓存的模拟房均保持原样。
            var surrendered = attempt with { Surrendered = true };
            var update = ReadUpdate(room, surrendered, snapshot.LastEventSequence);
            await BattleRecordStore.Append(db, tx, id, BattleSide.Ally, null, 0, 0, false, update, ct);
            await Finish(db, tx, owner, surrendered, update.Snapshot.Outcome, ct);
            await OperationAudit.Record(db, tx, "arena.tower.surrender", "arena_player", owner, "tower_battle", id, null, ct);
        }
        await tx.CommitAsync(ct);
    }

    /// <summary>room 为按技能指令重建的房间，attempt 带有已结算投降标记，after 为事件游标。返回与战报一致的战斗更新。</summary>
    private static BattlePreviewUpdate ReadUpdate(BattlePreviewRoom room, Attempt attempt, ulong after)
    {
        var previous = room.Read(after);
        if (!attempt.Surrendered) return previous;
        var original = previous.Snapshot;
        ulong end = checked(original.LastEventSequence + 1);
        var snapshot = BattlePresentationWire.Snapshot(original.BattleId, original.RulesVersion, original.LastCommandSequence,
            end, original.TurnNumber, null!, BattleOutcome.EnemyVictory, original.AllySoul, original.EnemySoul,
            original.Units.ToArray(), original.Frenzy, original.Mode, original.Wave);
        if (after >= end) return new BattlePreviewUpdate(attempt.Hash, snapshot, after > end, []);
        var terminal = BattlePresentationWire.Event(end, original.TurnNumber, BattleFlowEventKind.BattleEnded,
            null!, null!, 0, null!, null!, BattleActionOrigin.Primary, null, null!, BattleSide.Ally,
            BattleOutcome.EnemyVictory, BattleHitKind.None, null, false, null, null);
        return previous with { Snapshot = snapshot, Events = previous.SnapshotReset ? [] : [.. previous.Events, terminal] };
    }

    /// <summary>owner 为玩家，id 为战斗编号，command 为出招请求，ct 控制取消。返回权威指令回执，已投降战斗拒绝后续出招。</summary>
    internal async Task<BattlePreviewCommandReply> Submit(string owner, string id, BattlePreviewCommand command, CancellationToken ct)
    {
        if (!command.IsValid() || command.BattleId != id)
            throw new EntryProblem(400, "invalid_tower_command");
        await using var db = await Open(owner, ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await Lock(db, tx, owner, ct);
        var attempt = await Owned(db, tx, owner, id, ct);
        await RequirePresentation(db,tx,id,ct);
        if (command.ContentHash != attempt.Hash) throw new EntryProblem(400, "invalid_tower_command");
        if (attempt.Surrendered) throw new EntryProblem(409, "tower_surrendered");
        // Never mutate the shared read cache before our command transaction commits.
        var openingSteps = attempt.Revision == 0 && !await BattleRecordStore.Exists(db, tx, id, ct)
            ? new List<BattlePreviewUpdate>() : null;
        var room = await Restore(db, tx, owner, attempt, ct, openingSteps);
        if (openingSteps != null) await BeginRecord(db, tx, owner, attempt, openingSteps, ct);
        var steps = new List<BattlePreviewUpdate>();
        var result = room.SubmitRecorded(BattleSide.Ally, command, steps) ?? throw new EntryProblem(403, "tower_wrong_side");
        if (result.Status == BattleCommandStatus.Accepted)
        {
            await AppendActions(db, tx, id, steps, command, ct);
            using var add = Sql(db, tx, owner, "INSERT INTO arena_tower_command(battle_id,sequence,payload) VALUES(@id,@seq,@cmd)",
                ("@id", id), ("@seq", command.Sequence), ("@cmd", Encode(command)));
            await add.ExecuteNonQueryAsync(ct);
            using var update = Sql(db, tx, owner, "UPDATE arena_tower_battle SET revision=revision+1 WHERE id=@id", ("@id", id));
            await update.ExecuteNonQueryAsync(ct);
            await Finish(db, tx, owner, attempt, result.Snapshot.Outcome, ct);
            attempt = attempt with { Revision = attempt.Revision + 1 };
        }
        await tx.CommitAsync(ct);
        cache.RememberBattle(id, attempt.Revision, room);
        return result;
    }

    internal async Task<RankEnergy.RankUpReceipt?> RankUp(string owner, string id, CancellationToken ct)
    {
        await using var db = await Open(owner, ct);
        using var query = Sql(db, null, owner,
            $"SELECT rank_up_receipt FROM arena_tower_battle WHERE {Owner} AND id=@id", ("@id", id));
        return await query.ExecuteScalarAsync(ct) is string json ? Decode<RankEnergy.RankUpReceipt>(json) : null;
    }

    internal async Task<TowerReward?> Reward(string owner, string id, CancellationToken ct)
    {
        await using var db = await Open(owner, ct);
        using var query = Sql(db, null, owner,
            $"SELECT reward_receipt FROM arena_tower_battle WHERE {Owner} AND id=@id", ("@id", id));
        return await query.ExecuteScalarAsync(ct) is string json ? Decode<TowerReward>(json) : null;
    }

    /// <summary>db 和 tx 为玩家锁所属事务，owner 为玩家，a 为对局，outcome 为结局，ct 控制取消。返回 Task，写入唯一结算与连胜变更。</summary>
    private async Task Finish(MySqlConnection db, MySqlTransaction tx, string owner, Attempt a, BattleOutcome outcome, CancellationToken ct)
    {
        if (outcome == BattleOutcome.InProgress) return;
        bool won = outcome == BattleOutcome.AllyVictory;
        // 所有结算入口都持有同一玩家锁，连胜按结算顺序计算。
        using var read = Sql(db, tx, owner, "SELECT win_streak FROM arena_tower_player WHERE " + Owner);
        int previous = won ? Convert.ToInt32(await read.ExecuteScalarAsync(ct)) : 0;
        var clears = await Clears(db, tx, owner, ct);
        bool first = won && !clears.Contains(a.Stage.Stage);
        int before = clears.Count * TowerCatalog.ScorePerClear;
        int after = first ? before + TowerCatalog.ScorePerClear : before;
        var rank = tower.RankAt(after);
        var payout = new TowerReward(a.Stage.Stage, won ? a.Stage.Reward : 0, NextWinBonus(previous), won ? checked(previous + 1) : 0,
            before, after, rank.RankId, rank.Division, rank.RequiredScore > before ? rank.Skystones : 0)
            { Surrendered = a.Surrendered };
        using var finish = Sql(db, tx, owner, """
            UPDATE arena_tower_battle SET outcome=@outcome,reward_receipt=@receipt WHERE id=@id AND outcome=0
            """, ("@outcome", (int)outcome), ("@receipt", Encode(payout)), ("@id", a.Id));
        if (await finish.ExecuteNonQueryAsync(ct) != 1) return;
        await OperationAudit.Record(db, tx, "arena.tower.finish", "arena_player", owner, "tower_battle", a.Id, null, ct);
        using var streak = Sql(db,tx,owner,"UPDATE arena_tower_player SET win_streak=@streak WHERE "+Owner,("@streak",payout.WinStreak));
        await streak.ExecuteNonQueryAsync(ct);
        if (!won) return;
        using var reward = Sql(db, tx, owner, """
            INSERT INTO arena_tower_wallet(player_id,realm_id,currency_id,balance) VALUES(@player,@realm,'conquest_point',@amount)
            ON DUPLICATE KEY UPDATE balance=balance+@amount
            """, ("@amount", payout.CreditedPoints));
        await reward.ExecuteNonQueryAsync(ct);
        var rankUp = await RankEnergy.AwardArena(db, tx, owner, a.Id, a.Stage.Stage, first, ct);
        if (rankUp is not null)
        {
            using var receipt = Sql(db, tx, owner,
                $"UPDATE arena_tower_battle SET rank_up_receipt=@receipt WHERE {Owner} AND id=@id",
                ("@receipt", Encode(rankUp)), ("@id", a.Id));
            await receipt.ExecuteNonQueryAsync(ct);
        }
        if (!first) return;
        using var clear = Sql(db, tx, owner, """
            INSERT INTO arena_tower_clear(player_id,realm_id,stage,first_battle_id,credited_points,cleared_at)
            VALUES(@player,@realm,@stage,@id,@reward,UTC_TIMESTAMP(6))
            """, ("@stage", a.Stage.Stage), ("@id", a.Id), ("@reward", payout.CreditedPoints));
        await clear.ExecuteNonQueryAsync(ct);
        await OperationAudit.Record(db, tx, "arena.tower.first_clear", "arena_player", owner, "tower_battle", a.Id, null, ct);
    }

    private async Task RequirePresentation(MySqlConnection db,MySqlTransaction tx,string id,CancellationToken ct)
    {
        using var q = new MySqlCommand("SELECT JSON_UNQUOTE(JSON_EXTRACT(metadata,'$.presentation.archiveId')) FROM battle_record WHERE source_id=@id",db,tx);
        q.Parameters.AddWithValue("@id",id);
        PresentationGate.RequireClient(cache.PresentationArchiveId, await q.ExecuteScalarAsync(ct) as string);
    }

    private async Task BeginRecord(MySqlConnection db,MySqlTransaction tx,string owner,Attempt a,List<BattlePreviewUpdate> steps,CancellationToken ct)
    {
        using var q=Sql(db,tx,owner,"SELECT display_name,avatar_id FROM arena_player WHERE id=@player");
        RecordSeat ally;
        await using(var row=await q.ExecuteReaderAsync(ct))
        {if(!await row.ReadAsync(ct))throw new EntryProblem(401,"unauthorized");ally=new RecordSeat(row.GetString(0),row.GetString(1));}
        var initial=steps[0];
        var meta=BattleRecordStore.Metadata(a.Seed,a.Hash,initial.Snapshot.RulesVersion,ally,
            new RecordSeat("第 "+a.Stage.Stage+" 关",a.Stage.HeroIds[0]),
            new{allies=a.Heroes,defense=a.Stage},cache.PresentationArchiveId);
        await BattleRecordStore.Begin(db,tx,a.Id,EntryEndpoints.RealmId,"tower",owner,null,meta,initial,ct);
        await AppendActions(db, tx, a.Id, steps, null, ct);
    }

    // db（MySqlConnection）和 tx（MySqlTransaction）沿用本局事务，id（string）为战斗编号。
    // steps（List<BattlePreviewUpdate>）是逐指令权威状态，command（BattlePreviewCommand）为空时首帧已由 Begin 保存。
    // ct（CancellationToken）控制取消。返回 Task，人机或强制出招仅记录像，不进入玩家指令表。
    private static async Task AppendActions(MySqlConnection db, MySqlTransaction tx, string id, List<BattlePreviewUpdate> steps,
        BattlePreviewCommand? command, CancellationToken ct)
    {
        for (int i = command == null ? 1 : 0; i < steps.Count; i++)
        {
            var side = BattleSide.Ally;
            if (i > 0)
            {
                var before = steps[i - 1].Snapshot;
                side = before.GetUnit(before.CurrentActorId).Slot.Side;
            }
            await BattleRecordStore.Append(db, tx, id, side, i == 0 ? command : null, 0, 0, false, steps[i], ct);
        }
    }

    private async Task<Attempt> Owned(MySqlConnection db, MySqlTransaction tx, string owner, string id, CancellationToken ct)
    {
        using var q = Sql(db, tx, owner, $"SELECT {Fields} FROM arena_tower_battle WHERE {Owner} AND id=@id", ("@id", id));
        return await ReadAttempt(q, ct) ?? throw new EntryProblem(404, "tower_battle_not_found");
    }

    /// <summary>query 为按玩家筛选的对局查询，ct 控制取消。返回已验证摘要及终局状态的战斗记录，查无记录时返回空。</summary>
    private async Task<Attempt?> ReadAttempt(MySqlCommand query, CancellationToken ct)
    {
        await using var r = await query.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string hash = r.GetString(2);
        if (!tower.SupportsRules(hash)) throw new EntryProblem(409, "battle_content_mismatch");
        return new Attempt(r.GetString(0), r.GetUInt64(1), hash, Decode<TowerHero[]>(r.GetString(3)),
            Decode<TowerStage>(r.GetString(4)), r.GetUInt64(5), (BattleOutcome)r.GetInt32(6), r.GetBoolean(7));
    }

    private async Task<BattlePreviewRoom> Restore(MySqlConnection db, MySqlTransaction tx, string owner, Attempt a, CancellationToken ct,
        List<BattlePreviewUpdate>? openingSteps = null)
    {
        var room = tower.CreateRoom(a.Id, a.Seed, a.Heroes, a.Stage, a.Hash, openingSteps);
        using var q = Sql(db, tx, owner, "SELECT payload FROM arena_tower_command WHERE battle_id=@id ORDER BY sequence", ("@id", a.Id));
        await using var rows = await q.ExecuteReaderAsync(ct);
        while (await rows.ReadAsync(ct))
            if (room.Submit(BattleSide.Ally, Decode<BattlePreviewCommand>(rows.GetString(0)))?.Status != BattleCommandStatus.Accepted)
                throw new InvalidDataException("Tower command history diverged from the stored battle.");
        return room;
    }

    private static string Encode<T>(T value) => JsonSerializer.Serialize(value, TowerCatalog.Json);
    private static T Decode<T>(string value) => JsonSerializer.Deserialize<T>(value, TowerCatalog.Json) ?? throw new InvalidDataException("Invalid tower snapshot.");
}
