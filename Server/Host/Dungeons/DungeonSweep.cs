using System.Data;
using System.Security.Cryptography;
using System.Text;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using MySqlConnector;

namespace AstralOath.Server.Dungeons;

internal sealed record DungeonSweep(string RequestId,int Count,ulong Revision);

internal sealed partial class DungeonStore
{
    private const int SweepRequiredWins=1;
    // 保留原有的管理页连胜统计及 093 的数据库上限。该统计不参与扫荡准入。
    private const int StreakLimit=3;
    private const int SweepLimit=100;
    private sealed record SweepReceipt(string RequestId,string StageId,ulong Revision,int Count,int EnergyCost,
        int Energy,int NaturalEnergyCap,int Rank,long AccountExperience,RankEnergy.RankUpReceipt? RankUp,DungeonLoot Rewards);

    private static async Task<Dictionary<string,(int Streak,bool Unlocked)>> Progress(
        MySqlConnection db,MySqlTransaction tx,string owner,CancellationToken ct)
    {
        using var query=Sql(db,tx,owner,"SELECT stage_id,streak,unlocked FROM dungeon_progress WHERE "+Scope);
        await using var rows=await query.ExecuteReaderAsync(ct);
        var result=new Dictionary<string,(int,bool)>(StringComparer.Ordinal);
        while(await rows.ReadAsync(ct))result.Add(rows.GetString(0),(rows.GetInt32(1),rows.GetBoolean(2)));
        return result;
    }

    /// <summary>实战首次胜利永久解锁该关扫荡，后续失败和放弃仅重置连胜统计。
    /// 参数 db（MySqlConnection）为连接，tx（MySqlTransaction）为已锁定玩家的结算事务，owner（string）为玩家 ID，
    /// stage（string）为关卡 ID，won（bool）表示胜利，ct（CancellationToken）用于取消。返回 Task，完成后进度已写入当前事务。</summary>
    private static async Task RecordProgress(MySqlConnection db,MySqlTransaction tx,string owner,string stage,
        bool won,CancellationToken ct)
    {
        using var update=Sql(db,tx,owner,"""
            INSERT INTO dungeon_progress(player_id,realm_id,stage_id,streak,unlocked)
            VALUES(@player,@realm,@stage,@won,@won)
            ON DUPLICATE KEY UPDATE unlocked=unlocked OR @won,
                streak=IF(@won,LEAST(@limit,streak+1),0)
            """,("@stage",stage),("@won",won),("@limit",StreakLimit));
        await update.ExecuteNonQueryAsync(ct);
    }

    /// <summary>校验关卡、扫荡资格和资源后结算，重复请求重放原收据。
    /// 参数 owner（string）为玩家 ID，stageId（string）为关卡 ID，input（DungeonSweep）含请求号、次数和配置版本，
    /// ct（CancellationToken）用于取消。返回 Task&lt;object&gt;，完成后取得扣费、奖励与等级收据。</summary>
    internal async Task<object> Sweep(string owner,string stageId,DungeonSweep input,CancellationToken ct)
    {
        if(!DungeonCatalog.Key(stageId))throw new EntryProblem(400,"invalid_dungeon_stage");
        if(!Guid.TryParseExact(input.RequestId,"N",out var guid) || guid==Guid.Empty ||
            input.Count is <1 or >SweepLimit || input.Revision==0)
            throw new EntryProblem(400,"invalid_dungeon_sweep");
        string request=guid.ToString("N");
        await using var db=await Open(owner,ct);
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct);
        await InventoryStore.LockInventoryOwner(db,tx,owner,ct);
        using var previous=Sql(db,tx,owner,"SELECT receipt FROM dungeon_sweep WHERE "+Scope+" AND request_id=@request",("@request",request));
        if(await previous.ExecuteScalarAsync(ct) is string json)
        {
            var saved=Decode<SweepReceipt>(json);
            if(saved.StageId!=stageId || saved.Count!=input.Count || saved.Revision!=input.Revision)
                throw new EntryProblem(409,"request_conflict");
            await tx.CommitAsync(ct);return saved;
        }

        var current=await Load(db,tx,ct);
        if(input.Revision!=current.Revision)throw new EntryProblem(409,"dungeon_config_changed");
        var stage=current.Catalog.Stage(stageId);
        int rank=await Rank(db,tx,owner,ct);
        if(rank<stage.UnlockRank)throw new EntryProblem(409,"dungeon_stage_locked");
        if(!(await Progress(db,tx,owner,ct)).GetValueOrDefault(stageId).Unlocked)
            throw new EntryProblem(409,"dungeon_sweep_locked");
        if(!current.Enemies.Any(e=>e.Id==stage.EnemyRef))throw new EntryProblem(503,"dungeon_battle_unavailable");
        if(!CanDropEquipment(current.Catalog,stage))throw new EntryProblem(503,"dungeon_equipment_unavailable");

        var energy=await RankEnergy.Read(db,tx,owner,ct);
        int cost=checked(stage.EnergyCost*input.Count);
        if(energy.Balance<cost)throw new EntryProblem(409,"energy_insufficient");
        long experience=checked(stage.AccountExperience*input.Count);
        var rewards=stage.FixedRewards.Select(r=>
        {
            long quantity=(long)r.Quantity*input.Count;
            if(quantity>1000000000)throw new EntryProblem(409,"resource_overflow");
            return r with{Quantity=(int)quantity};
        }).ToArray();
        var equipment=Enumerable.Range(0,input.Count)
            .SelectMany(_=>RollEquipment(current.Catalog,stage,ArenaBattleCatalog.NewSeed())).ToArray();

        string operation=Guid.NewGuid().ToString("N");
        await InventoryStore.BeginOperation(db,tx,owner,operation,SHA256.HashData(Encoding.UTF8.GetBytes("dungeon:sweep:"+request)),ct);
        await energy.Change(-cost,operation,ct);
        var (loot,up)=await Grant(db,tx,owner,"sweep:"+request,rewards,equipment,experience,ct);
        energy=await RankEnergy.Read(db,tx,owner,ct);
        var result=new SweepReceipt(request,stageId,current.Revision,input.Count,cost,energy.Balance,energy.NaturalCap,
            up?.CurrentRank??rank,experience,up,loot);
        using var insert=Sql(db,tx,owner,"""
            INSERT INTO dungeon_sweep(player_id,realm_id,request_id,receipt,created_at)
            VALUES(@player,@realm,@request,@receipt,UTC_TIMESTAMP(6))
            """,("@request",request),("@receipt",Encode(result)));
        await insert.ExecuteNonQueryAsync(ct);
        await OperationAudit.Record(db,tx,"dungeon.sweep","arena_player",owner,"dungeon_sweep",request,null,ct);
        await tx.CommitAsync(ct);return result;
    }
}
