using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Data;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using AstralOath.Shared.Battle;
using MySqlConnector;

namespace AstralOath.Server.Dungeons;

internal sealed record DungeonStart(string RequestId,string[] HeroInstanceIds);
internal sealed record DungeonFrozen(DungeonStage Stage,DungeonHero[] Allies,DungeonFormation Enemy,
    DungeonReward[] Rewards,EquipmentGrant[] Equipment,JsonElement? Monsters,string? PresentationArchiveId);
internal sealed record DungeonLoot(DungeonReward[] Materials,DungeonEquipmentReward[] Equipment);
internal sealed record DungeonEquipmentReward(string InstanceId,string TemplateId,string Slot,string SetId,int ItemLevel,
    int EnhanceLevel,string Grade,OwnedEquipmentStat MainStat,OwnedEquipmentStat[] Substats,string? EnhancementProfileId)
{
    internal static DungeonEquipmentReward From(string identity,EquipmentGrant item)=>new(identity,item.TemplateId,item.Slot,
        item.SetId,item.ItemLevel,item.EnhanceLevel,item.Grade,item.MainStat,item.Substats,item.EnhancementProfileId);
}

// 构造副本仓储，无返回值。config 为 IConfiguration 服务配置，inventory 为 InventoryStore 背包，battle 为 DungeonBattle 战斗服务，cache 为 ArenaBattleCatalog 共享战斗目录。
internal sealed partial class DungeonStore(IConfiguration config,InventoryStore inventory,DungeonBattle battle,ArenaBattleCatalog cache)
{
    private sealed record Current(ulong Revision,DungeonCatalog Catalog,DungeonFormation[] Enemies,BattleMonsterCatalog Monsters);
    private sealed record DungeonReceipt(DungeonReward[] Materials,DungeonEquipmentReward[] Equipment,int EnergyRefund=0);
    private sealed record Attempt(string Id,ulong Seed,string RulesHash,DungeonFrozen Frozen,ulong Revision,
        int Outcome,bool Abandoned,byte[] RequestHash,string? Loot,string? RankUp,ulong ConfigRevision);
    private const string Scope="player_id=@player AND realm_id=@realm";
    private const string Fields="id,seed,rules_hash,frozen,revision,outcome,abandoned,request_hash,reward_receipt,rank_up_receipt,config_revision";

    internal static DungeonStart Canonical(DungeonStart? input)
    {
        static string Id(string? value)=>Guid.TryParseExact(value,"N",out var id) && id!=Guid.Empty ? id.ToString("N") :
            throw new EntryProblem(400,"invalid_dungeon_start");
        if(input?.HeroInstanceIds is not {Length:>=1 and <=4} || input.HeroInstanceIds.Any(s=>s==null) ||
            input.HeroInstanceIds.All(s=>s=="")) throw new EntryProblem(400,"invalid_dungeon_start");
        string request=Id(input.RequestId);
        var heroes=input.HeroInstanceIds.Select(s=>s.Length==0?"":Id(s)).ToArray();
        if(heroes.Where(s=>s!="").Distinct(StringComparer.Ordinal).Count()!=heroes.Count(s=>s!=""))
            throw new EntryProblem(400,"invalid_dungeon_start");
        return new(request,heroes);
    }

    internal static byte[] RequestHash(string stage,DungeonStart input)
    {
        if(!DungeonCatalog.Key(stage))throw new EntryProblem(400,"invalid_dungeon_stage");
        var canonical=Canonical(input);
        return SHA256.HashData(Encoding.UTF8.GetBytes(Encode(new{stage,heroInstanceIds=canonical.HeroInstanceIds})));
    }

    private async Task<MySqlConnection> Open(string owner,CancellationToken ct)
    {
        var settings=config.GetConnectionString("MySql");
        if(string.IsNullOrWhiteSpace(settings))throw new EntryProblem(503,"database_unavailable");
        var db=new MySqlConnection(settings);
        try {await db.OpenAsync(ct);if(!await PlayerNicknameRegistry.InRealm(db,owner,ct))throw new EntryProblem(403,"invalid_realm");return db;}
        catch {await db.DisposeAsync();throw;}
    }

    private async Task<Current> Load(MySqlConnection db,MySqlTransaction tx,CancellationToken ct)
    {
        using var query=Sql(db,tx,null,"SELECT revision,catalog,enemies,monsters FROM dungeon_config WHERE realm_id=@realm");
        await using var row=await query.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct))throw new EntryProblem(503,"dungeon_config_unavailable");
        try
        {
            var monsters=DungeonBattle.ParseMonsters(row.GetString(3));
            return new(row.GetUInt64(0),DungeonCatalog.Parse(row.GetString(1)),battle.ParseEnemies(row.GetString(2),monsters),monsters);
        }
        catch(InvalidDataException){throw new EntryProblem(503,"dungeon_config_invalid");}
    }

    private static async Task<int> Rank(MySqlConnection db,MySqlTransaction tx,string owner,CancellationToken ct)
    {
        var rules=await PlayerRank.Read(db,tx,ct);
        using var q=Sql(db,tx,owner,"SELECT COALESCE((SELECT experience FROM player_rank_progress WHERE "+Scope+"),0)");
        return rules.Level(Convert.ToInt64(await q.ExecuteScalarAsync(ct)));
    }

    /// <summary>db（MySqlConnection）和 tx（MySqlTransaction）提供同一读快照，owner（string）是玩家编号，
    /// stages（DungeonStage[]）为当前关卡目录，ct（CancellationToken）控制取消。
    /// 返回 Task，完成时提供已首通关卡集合与各副本类型的最近挑战关卡集合。</summary>
    private static async Task<(HashSet<string> Cleared, HashSet<string> Recent)> StageHistory(
        MySqlConnection db, MySqlTransaction tx, string owner, DungeonStage[] stages, CancellationToken ct)
    {
        // 只比较实际开局与扫荡的写入时间。结束、放弃、查询回执和幂等重试均不刷新时间。
        using var query = Sql(db, tx, owner, $"""
            SELECT stage_id, MAX(created_at), MAX(outcome=@victory AND abandoned=0)
            FROM dungeon_battle WHERE {Scope} GROUP BY stage_id;
            SELECT receipt->>'$.stageId' AS stage_id, MAX(created_at), 0
            FROM dungeon_sweep WHERE {Scope} GROUP BY stage_id;
            """, ("@victory", (int)BattleOutcome.AllyVictory));
        await using var rows = await query.ExecuteReaderAsync(ct);
        var cleared = new HashSet<string>(StringComparer.Ordinal);
        var latest = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        do
        {
            while (await rows.ReadAsync(ct))
            {
                if (rows.IsDBNull(0)) continue;
                string id = rows.GetString(0);
                if (rows.GetBoolean(2)) cleared.Add(id);
                DateTime time = rows.GetDateTime(1);
                if (time > latest.GetValueOrDefault(id)) latest[id] = time;
            }
        } while (await rows.NextResultAsync(ct));

        // 先匹配当前目录再分组，避免已经移除的关卡挤掉仍可用的入口。时间完全相同时采用稳定的目录顺序。
        var recent = stages.Where(stage => latest.ContainsKey(stage.Id))
            .GroupBy(stage => stage.TypeId, StringComparer.Ordinal)
            .Select(group => group.MaxBy(stage => latest[stage.Id])!.Id).ToHashSet(StringComparer.Ordinal);
        return (cleared, recent);
    }

    /// <summary>读取玩家副本目录、最近挑战、关卡开放条件及扫荡进度。参数 owner（string）为玩家 ID，ct（CancellationToken）用于取消。
    /// 返回 Task&lt;object&gt;，完成后取得同一事务中的副本列表和资源快照。</summary>
    internal async Task<object> List(string owner,CancellationToken ct)
    {
        await using var db=await Open(owner,ct);
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        await InventoryStore.LockInventoryOwner(db,tx,owner,ct);
        var current=await Load(db,tx,ct);
        var energy=await RankEnergy.Read(db,tx,owner,ct);
        int rank=await Rank(db,tx,owner,ct);
        var progress=await Progress(db,tx,owner,ct);
        var (clearedStages,recent)=await StageHistory(db,tx,owner,current.Catalog.Stages,ct);
        var result=new{current.Revision,rank,energy=energy.Balance,naturalEnergyCap=energy.NaturalCap,
            // 旧客户端仍会比较 sweepRank，最低账号等级代表无额外门槛。
            sweepRank=1,sweepRequiredWins=SweepRequiredWins,sweepLimit=SweepLimit,
            types=current.Catalog.Types,stages=current.Catalog.Stages.Select(s=>new{s.Id,s.TypeId,s.Difficulty,s.DisplayName,
                s.UnlockRank,s.EnergyCost,s.AccountExperience,s.FixedRewards,s.ChanceRewards,s.EquipmentDropTableId,
                unlocked=s.UnlockRank<=rank,battleAvailable=s.EnemyRef!=null && current.Enemies.Any(e=>e.Id==s.EnemyRef),
                cleared=clearedStages.Contains(s.Id),recent=recent.Contains(s.Id),
                sweepUnlocked=progress.GetValueOrDefault(s.Id).Unlocked,sweepStreak=progress.GetValueOrDefault(s.Id).Streak,
                equipmentAvailable=CanDropEquipment(current.Catalog,s)})};
        await tx.CommitAsync(ct);return result;
    }

    internal async Task<object> Inspect(string owner,string stageId,CancellationToken ct)
    {
        await using var db=await Open(owner,ct);
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var current=await Load(db,tx,ct);
        var stage=current.Catalog.Stage(stageId);
        var formation=current.Enemies.FirstOrDefault(e=>e.Id==stage.EnemyRef)
            ?? throw new EntryProblem(503,"dungeon_battle_unavailable");
        var waves=formation.Waves??[new DungeonWave(formation.Id,formation.Units.Any(u=>u.Monster?.Rank=="Boss"),formation.Units)];
        object[] Enemies(DungeonWave wave,int waveIndex)=>wave.Units.Select(unit=>
        {
            var monster=unit.Monster ?? throw new EntryProblem(503,"dungeon_battle_unavailable");
            return (object)new{unit.Slot,monster.DefinitionId,monster.NameKey,monster.FormId,monster.PresentationId,
                monster.Element,monster.Level,monster.Rank,monster.SkillIds,waveIndex};
        }).ToArray();
        var result=new{current.Revision,stage,waveCount=waves.Length,
            waves=waves.Select((wave,index)=>new{index=index+1,wave.Id,wave.IsBoss,enemies=Enemies(wave,index+1)}).ToArray(),
            enemies=waves.SelectMany((wave,index)=>Enemies(wave,index+1)).ToArray()};
        await tx.CommitAsync(ct);return result;
    }

    /// <summary>参数 owner 为玩家，stageId 为关卡，input 为请求号和出战阵容，ct 为取消令牌。
    /// 返回 Task&lt;BattlePreviewInvitation&gt;，新开局在扣费事务内结束未打完的旧局，重复请求仅恢复原局。</summary>
    internal async Task<BattlePreviewInvitation> Start(string owner,string stageId,DungeonStart input,CancellationToken ct)
    {
        input=Canonical(input);byte[] fingerprint=RequestHash(stageId,input);
        await using var db=await Open(owner,ct);
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct);
        await InventoryStore.LockInventoryOwner(db,tx,owner,ct);
        using var previous=Sql(db,tx,owner,$"SELECT {Fields} FROM dungeon_battle WHERE {Scope} AND request_id=@request",("@request",input.RequestId));
        var attempt=await ReadAttempt(previous,ct);
        BattlePreviewRoom room;
        if(attempt!=null)
        {
            if(!CryptographicOperations.FixedTimeEquals(attempt.RequestHash,fingerprint))throw new EntryProblem(409,"request_conflict");
            if(attempt.Abandoned)throw new EntryProblem(409,"dungeon_abandoned");
            RequirePresentation(attempt);
            room=await Restore(db,tx,attempt,ct);
        }
        else
        {
            var current=await Load(db,tx,ct);
            var stage=current.Catalog.Stage(stageId);
            if(stage.UnlockRank>await Rank(db,tx,owner,ct))throw new EntryProblem(409,"dungeon_stage_locked");
            var enemies=current.Enemies.FirstOrDefault(e=>e.Id==stage.EnemyRef) ?? throw new EntryProblem(503,"dungeon_battle_unavailable");
            var slots=input.HeroInstanceIds.Select((id,index)=>(id,slot:index+1)).Where(s=>s.id!="").ToArray();
            var ids=slots.Select(s=>s.id).ToArray();
            var owned=await inventory.ReadLockedFormation(db,tx,owner,ids,ct);
            if(owned.Any(h=>!HeroLaunchPolicy.Current.Allows(h.HeroId)))throw new EntryProblem(409,"hero_not_available");
            var allies=owned.Select((h,index)=>battle.Freeze(ids[index],slots[index].slot,h)).ToArray();
            ulong seed=ArenaBattleCatalog.NewSeed();
            var drops=FreezeEquipment(current.Catalog,stage,seed);
            if(stage.TypeId=="equipment")
            {
                int capacity=await EquipmentCapacity(db,tx,owner,ct);
                await InventoryStore.RequireEquipmentRoom(db,tx,owner,capacity,drops.Length,ct);
            }
            var rewards=RollMaterials(stage,1,RandomNumberGenerator.GetInt32);
            var frozen=new DungeonFrozen(stage,allies,enemies,rewards,drops,
                battle.FreezeMonsters(current.Monsters),cache.PresentationArchiveId);
            attempt=new(Guid.NewGuid().ToString("N"),seed,battle.RulesHash,frozen,0,0,false,fingerprint,null,null,current.Revision);
            room=battle.Create(attempt.Id,attempt.Seed,allies,enemies,frozen.Monsters);
            var energy=await RankEnergy.Read(db,tx,owner,ct);
            string operation=Guid.NewGuid().ToString("N");
            await InventoryStore.BeginOperation(db,tx,owner,operation,SHA256.HashData(Encoding.UTF8.GetBytes("dungeon:start:"+attempt.Id)),ct);
            await energy.Change(-stage.EnergyCost,operation,ct);
            // 旧服允许同一玩家挂起多局。持有玩家锁时一次读出全部未结算局，避免旧局稍后再次结算。
            var unfinished=new List<(string Id,string Stage)>();
            using(var pending=Sql(db,tx,owner,"SELECT id,stage_id FROM dungeon_battle WHERE "+Scope+" AND outcome=0 AND abandoned=0"))
            await using(var rows=await pending.ExecuteReaderAsync(ct))
                while(await rows.ReadAsync(ct))unfinished.Add((rows.GetString(0),rows.GetString(1)));
            foreach(var old in unfinished)
                await AbandonPending(db,tx,owner,old.Id,old.Stage,ct);
            using var insert=Sql(db,tx,owner,"""
                INSERT INTO dungeon_battle(id,player_id,realm_id,request_id,request_hash,stage_id,config_revision,seed,rules_hash,frozen,created_at)
                VALUES(@id,@player,@realm,@request,@requestHash,@stage,@config,@seed,@rules,@frozen,UTC_TIMESTAMP(6))
                """,("@id",attempt.Id),("@request",input.RequestId),("@requestHash",fingerprint),("@stage",stageId),
                ("@config",current.Revision),("@seed",attempt.Seed),("@rules",attempt.RulesHash),("@frozen",Encode(frozen)));
            await insert.ExecuteNonQueryAsync(ct);
            await OperationAudit.Record(db,tx,"dungeon.start","arena_player",owner,"dungeon_battle",attempt.Id,null,ct);
            await Finish(db,tx,owner,attempt,room.Read(0).Snapshot.Outcome,ct);
        }
        await tx.CommitAsync(ct);cache.RememberBattle(attempt.Id,attempt.Revision,room);
        return new(attempt.Id,"","",DateTimeOffset.MaxValue,attempt.RulesHash,room.Read(0)){BattleContentHash=battle.BattleHash};
    }

    internal static bool CanDropEquipment(DungeonCatalog catalog,DungeonStage stage)
    {
        if(stage.TypeId is not("equipment" or "accessory"))return true;
        var type=catalog.Types.Single(t=>t.Id==stage.TypeId);
        var table=catalog.EquipmentDropTables.Single(t=>t.Id==stage.EquipmentDropTableId);
        return table.Rows.All(row=>type.EquipmentSelection!.Slots.All(slot=>type.EquipmentSelection.Sets.All(set=>
            DungeonEquipFactory.CanGenerate(row.ItemLevel,row.Grade,slot.Id,set.Id))));
    }

    /// <summary>stage 为已校验关卡，count 为实际挑战次数，draw 按给定上界生成独立的随机整数。
    /// 返回可直接冻结或入账的材料。未命中不生成零数量条目，也不消耗装备和战斗的随机序列。</summary>
    internal static DungeonReward[] RollMaterials(DungeonStage stage, int count, Func<int,int> draw)
    {
        if (stage.ChanceRewards is [var bonus])
        {
            int hits = 0;
            for (int i = 0; i < count; i++)
                if (draw(10000) < bonus.ProbabilityBp) hits++;
            return hits == 0 ? [] : [new DungeonReward(bonus.Id, checked(hits * bonus.Quantity))];
        }
        if (count == 1) return stage.FixedRewards;
        return stage.FixedRewards.Select(r =>
        {
            long quantity = (long)r.Quantity * count;
            if (quantity > 1000000000) throw new EntryProblem(409,"resource_overflow");
            return r with { Quantity = (int)quantity };
        }).ToArray();
    }

    internal static EquipmentGrant[] FreezeEquipment(DungeonCatalog catalog,DungeonStage stage,ulong seed)
    {
        if(!CanDropEquipment(catalog,stage))throw new EntryProblem(503,"dungeon_equipment_unavailable");
        return RollEquipment(catalog,stage,seed);
    }

    private static EquipmentGrant[] RollEquipment(DungeonCatalog catalog,DungeonStage stage,ulong seed)
    {
        if(stage.TypeId is not("equipment" or "accessory"))return [];
        // A separate SplitMix stream never consumes combat RNG. Freeze the whole batch before charging energy.
        var random=new BattleRandom(seed^0xA37F516BD4092E63UL);
        int Draw(int bound)
        {
            if(bound<=0)throw new ArgumentOutOfRangeException(nameof(bound));
            ulong limit=ulong.MaxValue-ulong.MaxValue%(ulong)bound,value;
            do{value=random.NextUInt64();}while(value>=limit);
            return (int)(value%(ulong)bound);
        }
        var selection=catalog.Types.Single(t=>t.Id==stage.TypeId).EquipmentSelection!;
        var table=catalog.EquipmentDropTables.Single(t=>t.Id==stage.EquipmentDropTableId);
        bool equipment=stage.TypeId=="equipment";
        var items=new EquipmentGrant[equipment ? 2+Draw(2) : 1];
        for(int i=0;i<items.Length;i++)
        {
            int roll=Draw(10000);
            var drop=table.Rows.First(row=>(roll-=row.ProbabilityBp)<0);
            string slot=selection.Slots[DungeonCatalog.Roll(selection.Slots,Draw)].Id;
            // Only the guaranteed slot bypasses the set pool. Extra speed pieces remain possible.
            string set=equipment && i==0 ? "speed" : selection.Sets[DungeonCatalog.Roll(selection.Sets,Draw)].Id;
            items[i]=DungeonEquipFactory.Make(drop.ItemLevel,drop.Grade,slot,set,Draw,
                minimumInitialPercent:equipment ? 80 : 0);
        }
        return items;
    }

    internal async Task<BattlePreviewUpdate> Read(string owner,string id,ulong after,CancellationToken ct)
    {
        await using var db=await Open(owner,ct);
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var attempt=await Owned(db,tx,owner,id,ct);
        if(attempt.Abandoned)throw new EntryProblem(409,"dungeon_abandoned");
        RequirePresentation(attempt);
        var room=cache.FindBattle(id,attempt.Revision) ?? await Restore(db,tx,attempt,ct);
        var update=room.Read(after);
        await tx.CommitAsync(ct);cache.RememberBattle(id,attempt.Revision,room);return update;
    }

    /// <summary>参数 owner 为玩家，id 为副本战斗编号，command 为玩家指令，ct 为取消令牌。按该局冻结摘要校验并返回 Task&lt;BattlePreviewCommandReply&gt; 执行回执。</summary>
    internal async Task<BattlePreviewCommandReply> Submit(string owner,string id,BattlePreviewCommand command,CancellationToken ct)
    {
        if(!command.IsValid() || command.BattleId!=id || !battle.SupportsRules(command.ContentHash))
            throw new EntryProblem(400,"invalid_dungeon_command");
        await using var db=await Open(owner,ct);
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct);
        await InventoryStore.LockInventoryOwner(db,tx,owner,ct);
        var attempt=await Owned(db,tx,owner,id,ct);
        if(command.ContentHash!=attempt.RulesHash)throw new EntryProblem(400,"invalid_dungeon_command");
        if(attempt.Abandoned)throw new EntryProblem(409,"dungeon_abandoned");
        RequirePresentation(attempt);
        // A rejected or rolled-back command must never mutate a shared committed room.
        var room=await Restore(db,tx,attempt,ct);
        var result=room.Submit(BattleSide.Ally,command) ?? throw new EntryProblem(403,"dungeon_wrong_side");
        if(result.Status==BattleCommandStatus.Accepted)
        {
            using var add=Sql(db,tx,owner,"INSERT INTO dungeon_command(battle_id,sequence,payload) VALUES(@id,@sequence,@payload)",
                ("@id",id),("@sequence",command.Sequence),("@payload",Encode(command)));
            await add.ExecuteNonQueryAsync(ct);
            using var revision=Sql(db,tx,owner,"UPDATE dungeon_battle SET revision=revision+1 WHERE "+Scope+" AND id=@id",("@id",id));
            await revision.ExecuteNonQueryAsync(ct);
            await Finish(db,tx,owner,attempt,result.Snapshot.Outcome,ct);
            attempt=attempt with{Revision=attempt.Revision+1};
        }
        await tx.CommitAsync(ct);cache.RememberBattle(id,attempt.Revision,room);return result;
    }

    internal async Task<object> Result(string owner,string id,CancellationToken ct)
    {
        await using var db=await Open(owner,ct);
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var attempt=await Owned(db,tx,owner,id,ct);
        int rank=await Rank(db,tx,owner,ct);
        var receipt=attempt.Loot==null?new DungeonReceipt([],[]):Decode<DungeonReceipt>(attempt.Loot);
        var result=new{id=attempt.Id,finished=attempt.Outcome!=0 || attempt.Abandoned,attempt.Abandoned,
            outcome=attempt.Outcome,rewards=new DungeonLoot(receipt.Materials,receipt.Equipment),receipt.EnergyRefund,
            stageId=attempt.Frozen.Stage.Id,allies=attempt.Frozen.Allies,rank,
            accountExperience=attempt.Outcome==(int)BattleOutcome.AllyVictory?attempt.Frozen.Stage.AccountExperience:0,
            rankUp=attempt.RankUp==null?null:Decode<RankEnergy.RankUpReceipt>(attempt.RankUp)};
        await tx.CommitAsync(ct);return result;
    }

    /// <summary>参数 owner 为玩家，id 为副本战斗编号，ct 为取消令牌。返回 Task，完成主动放弃或重新挑战前的弃局。</summary>
    internal async Task Abandon(string owner,string id,CancellationToken ct)
    {
        await using var db=await Open(owner,ct);
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct);
        await InventoryStore.LockInventoryOwner(db,tx,owner,ct);
        var attempt=await Owned(db,tx,owner,id,ct);
        if(!attempt.Abandoned && attempt.Outcome==0)
            await AbandonPending(db,tx,owner,id,attempt.Frozen.Stage.Id,ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>参数 db 为数据库连接，tx 为已锁定玩家的事务，owner 为玩家，id 为旧局编号，stage 为旧局所属关卡，ct 为取消令牌。
    /// 返回 Task，仅首次中断未结算战斗时清空对应关卡的当前连胜，保留永久扫荡资格。</summary>
    private static async Task AbandonPending(MySqlConnection db,MySqlTransaction tx,string owner,string id,string stage,CancellationToken ct)
    {
        using var update=Sql(db,tx,owner,"UPDATE dungeon_battle SET abandoned=1,completed_at=UTC_TIMESTAMP(6) WHERE "+
            Scope+" AND id=@id AND outcome=0 AND abandoned=0",("@id",id));
        if(await update.ExecuteNonQueryAsync(ct)!=1)return;
        await RecordProgress(db,tx,owner,stage,false,ct);
        await OperationAudit.Record(db,tx,"dungeon.abandon","arena_player",owner,"dungeon_battle",id,null,ct);
    }

    // 结算副本并冻结奖励回执。db 为 MySqlConnection 连接，tx 为 MySqlTransaction 本局事务，owner 为 string 玩家编号。
    // attempt 为 Attempt 对局，outcome 为 BattleOutcome 结果，ct 为 CancellationToken 取消信号。返回 Task，完成时本事务已保存结算。
    private static async Task Finish(MySqlConnection db,MySqlTransaction tx,string owner,Attempt attempt,BattleOutcome outcome,CancellationToken ct)
    {
        if(outcome==BattleOutcome.InProgress)return;
        using var finish=Sql(db,tx,owner,"UPDATE dungeon_battle SET outcome=@outcome,completed_at=UTC_TIMESTAMP(6) WHERE "+
            Scope+" AND id=@id AND outcome=0 AND abandoned=0",("@outcome",(int)outcome),("@id",attempt.Id));
        if(await finish.ExecuteNonQueryAsync(ct)!=1)return;
        await OperationAudit.Record(db,tx,"dungeon.finish","arena_player",owner,"dungeon_battle",attempt.Id,null,ct);
        var stage=attempt.Frozen.Stage;
        await RecordProgress(db,tx,owner,stage.Id,outcome==BattleOutcome.AllyVictory,ct);
        if(outcome==BattleOutcome.EnemyVictory)
        {
            var energy=await RankEnergy.Read(db,tx,owner,ct);
            int refund=Math.Min(stage.EnergyCost/2,Math.Max(0,energy.AbsoluteCap-energy.Balance));
            if(refund==0)return;
            string operation=Guid.NewGuid().ToString("N");
            await InventoryStore.BeginOperation(db,tx,owner,operation,SHA256.HashData(Encoding.UTF8.GetBytes("dungeon:refund:"+attempt.Id)),ct);
            await energy.Change(refund,operation,ct);
            using var save=Sql(db,tx,owner,"UPDATE dungeon_battle SET reward_receipt=@receipt WHERE "+Scope+" AND id=@id",
                ("@receipt",Encode(new DungeonReceipt([],[],refund))),("@id",attempt.Id));
            await save.ExecuteNonQueryAsync(ct);
            await OperationAudit.Record(db,tx,"dungeon.refund","arena_player",owner,"dungeon_battle",attempt.Id,null,ct);
            return;
        }
        if(outcome!=BattleOutcome.AllyVictory)return;
        // 跨版本未完成的旧金币局保留原始战斗快照，结算时按原奖励加倍，并在回执标记已补足。
        var rewards=attempt.Frozen.Rewards;
        bool upgraded=false;
        if(stage.TypeId=="gold")
        {
            using var query=Sql(db,tx,null,"SELECT first_double_revision FROM dungeon_gold_rollout WHERE realm_id=@realm");
            upgraded=attempt.ConfigRevision<Convert.ToUInt64(await query.ExecuteScalarAsync(ct));
            if(upgraded)
                rewards=rewards.Select(r=>r.Id=="gold" ? r with {Quantity=checked(r.Quantity*2)} : r).ToArray();
        }
        var (loot,rank)=await Grant(db,tx,owner,attempt.Id,rewards,attempt.Frozen.Equipment,stage.AccountExperience,ct);
        string frozenLoot=upgraded ? Encode(new {loot.Materials,loot.Equipment,goldAdjusted=true}) : Encode(loot);
        using var receipt=Sql(db,tx,owner,"UPDATE dungeon_battle SET reward_receipt=@loot,rank_up_receipt=@rank WHERE "+Scope+" AND id=@id",
            ("@loot",frozenLoot),("@rank",rank==null?null:Encode(rank)),("@id",attempt.Id));
        await receipt.ExecuteNonQueryAsync(ct);
        await OperationAudit.Record(db,tx,"dungeon.reward","arena_player",owner,"dungeon_battle",attempt.Id,null,ct);
    }

    private static async Task<int> EquipmentCapacity(MySqlConnection db,MySqlTransaction tx,string owner,CancellationToken ct)
    {
        using(var ensure=Sql(db,tx,owner,"INSERT INTO inventory_equipment_capacity(player_id,realm_id) VALUES(@player,@realm) ON DUPLICATE KEY UPDATE player_id=@player"))
            await ensure.ExecuteNonQueryAsync(ct);
        using var capacity=Sql(db,tx,owner,"SELECT capacity FROM inventory_equipment_capacity WHERE "+Scope);
        return Convert.ToInt32(await capacity.ExecuteScalarAsync(ct));
    }

    private static async Task<(DungeonLoot Loot,RankEnergy.RankUpReceipt? Rank)> Grant(MySqlConnection db,
        MySqlTransaction tx,string owner,string source,DungeonReward[] rewards,EquipmentGrant[] equipment,
        long experience,CancellationToken ct)
    {
        await InventoryStore.EnsureStarters(db,tx,owner,ct);
        // This path runs once at settlement for both battle wins and sweeps. Retries read the saved receipt.
        if(rewards.Any(r=>r.Id=="gold"))
        {
            using var boost=Sql(db,tx,owner,"SELECT 1 FROM daily_gold_boost WHERE "+Scope+" AND expires_at>UTC_TIMESTAMP(6)");
            if(await boost.ExecuteScalarAsync(ct)!=null)
                rewards=rewards.Select(r=>r.Id=="gold" ? r with{Quantity=checked(r.Quantity+r.Quantity/10)} : r).ToArray();
        }
        var balances=await InventoryStore.ReadMaterialBalances(db,tx,owner,ct);
        if(rewards.Any(r=>balances.GetValueOrDefault(r.Id)+(long)r.Quantity>1000000000))
            throw new EntryProblem(409,"resource_overflow");
        string operation=Guid.NewGuid().ToString("N");
        await InventoryStore.BeginOperation(db,tx,owner,operation,SHA256.HashData(Encoding.UTF8.GetBytes("dungeon:reward:"+source)),ct);
        foreach(var reward in rewards)
            await InventoryStore.PostMaterial(db,tx,owner,operation,reward.Id,reward.Quantity,ct);
        DungeonEquipmentReward[] grantedEquipment=[];
        if(equipment.Length>0)
        {
            int room=await EquipmentCapacity(db,tx,owner,ct);
            var identities=await InventoryStore.InsertEquipment(db,tx,owner,room,equipment,"dungeon:"+source,ct);
            grantedEquipment=equipment.Select((item,index)=>DungeonEquipmentReward.From(identities[index],item)).ToArray();
            using var revision=Sql(db,tx,owner,"UPDATE inventory_equipment_capacity SET revision=revision+1 WHERE "+Scope);
            await revision.ExecuteNonQueryAsync(ct);
        }
        var rank=await RankEnergy.AwardExperience(db,tx,owner,"dungeon:"+source,experience,ct);
        return (new DungeonLoot(rewards,grantedEquipment),rank);
    }

    private async Task<Attempt> Owned(MySqlConnection db,MySqlTransaction tx,string owner,string id,CancellationToken ct)
    {
        using var query=Sql(db,tx,owner,$"SELECT {Fields} FROM dungeon_battle WHERE {Scope} AND id=@id",("@id",id));
        return await ReadAttempt(query,ct) ?? throw new EntryProblem(404,"dungeon_battle_not_found");
    }

    // query 是 MySqlCommand 对局查询，ct 是 CancellationToken 取消信号。返回 Task<Attempt?>，完成时得到含开局配置版本的对局或空值。
    private static async Task<Attempt?> ReadAttempt(MySqlCommand query,CancellationToken ct)
    {
        await using var row=await query.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct))return null;
        return new(row.GetString(0),row.GetUInt64(1),row.GetString(2),Decode<DungeonFrozen>(row.GetString(3)),row.GetUInt64(4),
            row.GetInt32(5),row.GetBoolean(6),(byte[])row[7],row.IsDBNull(8)?null:row.GetString(8),row.IsDBNull(9)?null:row.GetString(9),row.GetUInt64(10));
    }

    /// <summary>参数 db 为连接，tx 为读取事务，attempt 为存档，ct 为取消令牌。返回 Task&lt;BattlePreviewRoom&gt;，按开战时的选敌规则重放玩家指令。</summary>
    private async Task<BattlePreviewRoom> Restore(MySqlConnection db,MySqlTransaction tx,Attempt attempt,CancellationToken ct)
    {
        var room=battle.Create(attempt.Id,attempt.Seed,attempt.Frozen.Allies,attempt.Frozen.Enemy,attempt.Frozen.Monsters,attempt.RulesHash);
        using var query=Sql(db,tx,null,"SELECT payload FROM dungeon_command WHERE battle_id=@id ORDER BY sequence",("@id",attempt.Id));
        await using var rows=await query.ExecuteReaderAsync(ct);
        while(await rows.ReadAsync(ct))
            if(room.Submit(BattleSide.Ally,Decode<BattlePreviewCommand>(rows.GetString(0)))?.Status!=BattleCommandStatus.Accepted)
                throw new InvalidDataException("Dungeon command history diverged.");
        if(attempt.Outcome!=0 && (int)room.Read(0).Snapshot.Outcome!=attempt.Outcome)
            throw new InvalidDataException("Dungeon outcome diverged.");
        return room;
    }

    private void RequirePresentation(Attempt attempt) =>
        PresentationGate.RequireClient(cache.PresentationArchiveId,attempt.Frozen.PresentationArchiveId);

    private static MySqlCommand Sql(MySqlConnection db,MySqlTransaction? tx,string? owner,string sql,
        params (string Name,object? Value)[] values)
    {
        var query=new MySqlCommand(sql,db,tx);query.Parameters.AddWithValue("@player",owner??"");
        query.Parameters.AddWithValue("@realm",EntryEndpoints.RealmId);
        foreach(var (name,value) in values)query.Parameters.AddWithValue(name,value);
        return query;
    }

    private static string Encode<T>(T value)=>JsonSerializer.Serialize(value,DungeonCatalog.Json);
    private static T Decode<T>(string value)=>JsonSerializer.Deserialize<T>(value,DungeonCatalog.Json) ?? throw new InvalidDataException("Invalid frozen dungeon battle.");
}
