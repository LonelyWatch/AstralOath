using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Foundation;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

public sealed partial class DungeonHttpTests
{
    private const string SweepGold=Api+"/stages/gold_1/sweep";
    private const string SweepGear=Api+"/stages/equipment_1/sweep";

    /// <summary>无参数。模拟旧库的空奖励和旧保底，验证增量迁移、掉落冻结和扫荡重试，返回异步任务。</summary>
    [MySqlFact]
    public async Task ReforgeChanceMigratesOnceAndReceiptsNeverRollTwice()
    {
        await using var f = await Fixture.Create();
        await f.UseWaves();
        var legacy = JsonNode.Parse(f.Catalog)!;
        var stages = legacy["stages"]!.AsArray();
        JsonNode Stage(string id) => stages.Single(s => (string?)s!["id"] == id)!;
        Stage("equipment_50").AsObject().Remove("chanceRewards");
        Stage("equipment_60").AsObject().Remove("chanceRewards");
        Stage("equipment_60")["fixedRewards"] = JsonNode.Parse("""[{"id":"reforge_crystal","quantity":8}]""");
        var ids = legacy["rewardIdentities"]!.AsArray();
        ids.Remove(ids.Single(x => (string?)x!["id"] == "reforge_crystal"));
        await f.Execute("UPDATE dungeon_config SET catalog=@old WHERE realm_id=@realm", ("@old",legacy.ToJsonString()));
        var migration = DungeonMigration("107ReforgeChance");
        Assert.Equal(1, await f.Execute(migration));
        Assert.Equal(0, await f.Execute(migration));
        var result = JsonNode.Parse(await f.Text("SELECT CAST(catalog AS CHAR) FROM dungeon_config WHERE realm_id=@realm"))!;
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(f.Catalog)!["stages"], result["stages"]));
        Assert.Single(result["rewardIdentities"]!.AsArray(), x => (string?)x!["id"]=="reforge_crystal");

        var (client, owner, heroes) = await f.Player();
        using var account = client;
        await SetRankTen(f,owner);
        await f.Execute("UPDATE player_rank_progress SET experience=(SELECT experience FROM player_rank_level_config WHERE `rank`=60) WHERE player_id=@player AND realm_id=@realm", ("@player",owner));
        const string item = "reforge_crystal";
        foreach (var (id,bp,qty) in new[] { ("equipment_50",2000,3), ("equipment_60",3000,4) })
        {
            var page = await SocialFixture.Get(client, Api);
            var stage = page.GetProperty("stages").EnumerateArray().Single(s=>s.GetProperty("id").GetString()==id);
            var path = Api+"/stages/"+id;
            Assert.Equal(bp, stage.GetProperty("chanceRewards")[0].GetProperty("probabilityBp").GetInt32());
            var detail = (await SocialFixture.Get(client, path)).GetProperty("stage");
            Assert.Equal(qty, detail.GetProperty("chanceRewards")[0].GetProperty("quantity").GetInt32());
            Assert.Empty(detail.GetProperty("fixedRewards").EnumerateArray());
            long before = await f.Balance(owner,item);
            var start = new { requestId=SocialFixture.Id(), heroInstanceIds=heroes };
            var invite = await SocialFixture.Post(client,path+"/start",start);
            string battle = invite.GetProperty("roomId").GetString()!;
            var frozen = JsonSerializer.Deserialize<JsonElement>(await f.Text(
                "SELECT CAST(frozen AS CHAR) FROM dungeon_battle WHERE id=@id",("@id",battle))).GetProperty("rewards");
            Assert.Equal(battle, (await SocialFixture.Post(client,path+"/start",start)).GetProperty("roomId").GetString());
            var command = await Win(client,battle,invite.GetProperty("contentHash").GetString()!,invite.GetProperty("opening").GetProperty("snapshot"));
            await SocialFixture.Post(client,Api+"/battles/"+battle+"/commands",command);
            var loot = (await SocialFixture.Get(client,Api+"/battles/"+battle+"/result")).GetProperty("rewards");
            Assert.True(JsonElement.DeepEquals(frozen,loot.GetProperty("materials")));
            Assert.InRange(frozen.GetArrayLength(),0,1);
            Assert.Equal(before+qty*frozen.GetArrayLength(),await f.Balance(owner,item));
            before = await f.Balance(owner,item);
            var sweep = new { requestId=SocialFixture.Id(), count=6, revision=page.GetProperty("revision").GetUInt64() };
            var receipt = await PostWithBody(client,path+"/sweep",sweep);
            Assert.True(JsonElement.DeepEquals(receipt,await PostWithBody(client,path+"/sweep",sweep)));
            var rewards = receipt.GetProperty("rewards");
            var materials = rewards.GetProperty("materials");
            Assert.InRange(materials.GetArrayLength(),0,1);
            int total = materials.GetArrayLength()==0 ? 0 : materials[0].GetProperty("quantity").GetInt32();
            Assert.InRange(total,0,qty*sweep.count);
            Assert.Equal(0,total%qty);
            Assert.Equal(before+total,await f.Balance(owner,item));
            AssertGearDrops(rewards.GetProperty("equipment"),sweep.count);
        }
    }

    /// <summary>无参数，返回 Task。验证同关重开或换关会中断旧战斗，仅清该关连胜，重复开局和迟到的旧指令不会另发奖励。</summary>
    [MySqlFact]
    public async Task SweepNewBattleInterruptsOnlyTheUnfinishedStage()
    {
        await using var f=await Fixture.Create();await f.UseWaves();
        foreach(string next in new[]{"gold_1","equipment_1"})
        {
            var (client,owner,heroes)=await f.Player();using var account=client;
            await SweepAttempt(client,heroes,"equipment_1");
            await SweepAttempt(client,heroes);
            await SweepAttempt(client,heroes);
            var oldRequest=new{requestId=SocialFixture.Id(),heroInstanceIds=heroes};
            var old=await PostWithBody(client,Api+"/stages/gold_1/start",oldRequest);
            string id=old.GetProperty("roomId").GetString()!,hash=old.GetProperty("contentHash").GetString()!;
            string path=Api+"/battles/"+id;
            var wave=await PostWithBody(client,path+"/commands",Command(id,hash,old.GetProperty("opening").GetProperty("snapshot")));
            var last=Command(id,hash,wave.GetProperty("snapshot"));
            long energy=await f.Balance(owner,"energy"),gold=await f.Balance(owner,"gold");
            var request=oldRequest with{requestId=SocialFixture.Id()};
            string start=Api+"/stages/"+next+"/start";
            const string setEnergy="UPDATE inventory_artifact_material SET balance=@energy WHERE player_id=@player AND realm_id=@realm AND material_id='energy'";
            await f.Execute(setEnergy,("@energy",0),("@player",owner));
            await RejectSweep(client,start,request,"energy_insufficient");
            Assert.False((await SocialFixture.Get(client,path+"/result")).GetProperty("finished").GetBoolean());
            AssertProgress(await SocialFixture.Get(client,Api),"gold_1",2,true,true);
            await f.Execute(setEnergy,("@energy",energy),("@player",owner));
            var starts=await Task.WhenAll(PostWithBody(client,start,request),PostWithBody(client,start,request));
            string current=starts[0].GetProperty("roomId").GetString()!;
            Assert.Equal(current,starts[1].GetProperty("roomId").GetString());
            var page=await SocialFixture.Get(client,Api);
            AssertProgress(page,"gold_1",0,true,true);
            AssertProgress(page,"equipment_1",1,true,true);
            Assert.Equal(energy-8,await f.Balance(owner,"energy"));
            var result=await SocialFixture.Get(client,path+"/result");
            Assert.True(result.GetProperty("abandoned").GetBoolean());
            Assert.Equal(0,result.GetProperty("outcome").GetInt32());
            Assert.Empty(result.GetProperty("rewards").GetProperty("materials").EnumerateArray());
            Assert.Equal(HttpStatusCode.Conflict,(await client.GetAsync(path)).StatusCode);
            await RejectSweep(client,path+"/commands",last,"dungeon_abandoned");
            await RejectSweep(client,Api+"/stages/gold_1/start",oldRequest,"dungeon_abandoned");
            Assert.Equal(gold,await f.Balance(owner,"gold"));
            await AssertNoReplay(f,id);
            await Win(client,current,starts[0].GetProperty("contentHash").GetString()!,starts[0].GetProperty("opening").GetProperty("snapshot"));
            Assert.Equal(HttpStatusCode.NoContent,(await client.PostAsJsonAsync(path+"/abandon",new{})).StatusCode);
            AssertProgress(await SocialFixture.Get(client,Api),next,next=="gold_1"?1:2,true,true);
            Assert.Equal(1,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='dungeon.abandon' AND subject_id=@id",("@id",id)));
        }
    }

    /// <summary>无参数，返回 Task。模拟旧版同一玩家同时挂起多个关卡。并发新开两局后仅留最后一局，其他玩家不受影响。</summary>
    [MySqlFact]
    public async Task SweepConcurrentNewRequestsCloseAllLegacyAttemptsOfOnlyTheCurrentPlayer()
    {
        await using var f=await Fixture.Create();await f.UseWaves();
        var (client,owner,heroes)=await f.Player();using var account=client;
        var (other,_,otherHeroes)=await f.Player();using var spectator=other;
        const string start=Api+"/stages/gold_1/start";
        var foreign=await PostWithBody(other,start,new{requestId=SocialFixture.Id(),heroInstanceIds=otherHeroes});
        await SweepAttempt(client,heroes,"equipment_1");await SweepAttempt(client,heroes);
        var previous=await PostWithBody(client,start,new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});
        string legacy=SocialFixture.Id();
        Assert.Equal(1,await f.Execute("""
            INSERT INTO dungeon_battle(id,player_id,realm_id,request_id,request_hash,stage_id,config_revision,seed,rules_hash,frozen,created_at)
            SELECT @legacy,player_id,realm_id,@legacy,request_hash,stage_id,config_revision,seed,rules_hash,frozen,UTC_TIMESTAMP(6)
            FROM dungeon_battle WHERE player_id=@player AND realm_id=@realm AND stage_id='equipment_1' AND outcome=1
            """,("@legacy",legacy),("@player",owner)));
        var starts=await Task.WhenAll(Enumerable.Range(0,2).Select(_=>PostWithBody(client,start,
            new{requestId=SocialFixture.Id(),heroInstanceIds=heroes})));
        string active=await f.Text("SELECT id FROM dungeon_battle WHERE player_id=@player AND realm_id=@realm AND outcome=0 AND abandoned=0",("@player",owner));
        Assert.Equal(1,await f.Count("SELECT COUNT(*) FROM dungeon_battle WHERE player_id=@player AND realm_id=@realm AND outcome=0 AND abandoned=0",("@player",owner)));
        Assert.Contains(starts,row=>row.GetProperty("roomId").GetString()==active);
        foreach(var id in new[]{legacy,previous.GetProperty("roomId").GetString()!})
        {
            Assert.True((await SocialFixture.Get(client,Api+"/battles/"+id+"/result")).GetProperty("abandoned").GetBoolean());
            Assert.Equal(1,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='dungeon.abandon' AND subject_id=@id",("@id",id)));
        }
        var page=await SocialFixture.Get(client,Api);
        AssertProgress(page,"gold_1",0,true,true);
        AssertProgress(page,"equipment_1",0,true,true);
        var untouched=await SocialFixture.Get(other,Api+"/battles/"+foreign.GetProperty("roomId").GetString()+"/result");
        Assert.False(untouched.GetProperty("finished").GetBoolean());
    }

    /// <summary>无参数，返回 Task。断线重连并重发同一开战请求保留两连胜，另开一局仅重置连胜统计。</summary>
    [MySqlFact]
    public async Task SweepResumePreservesStreakAndLaterInterruptionKeepsPermanentUnlock()
    {
        await using var f=await Fixture.Create();await f.UseWaves();
        var (client,owner,heroes)=await f.Player();using var account=client;
        await SweepAttempt(client,heroes);await SweepAttempt(client,heroes);
        var request=new{requestId=SocialFixture.Id(),heroInstanceIds=heroes};
        string start=Api+"/stages/gold_1/start";
        var invite=await PostWithBody(client,start,request);
        string id=invite.GetProperty("roomId").GetString()!,hash=invite.GetProperty("contentHash").GetString()!;
        await PostWithBody(client,Api+"/battles/"+id+"/commands",Command(id,hash,invite.GetProperty("opening").GetProperty("snapshot")));
        long energy=await f.Balance(owner,"energy");
        await using var restarted=f.Social.Restart();using var resumed=restarted.CreateBattleClient();
        resumed.DefaultRequestHeaders.Authorization=client.DefaultRequestHeaders.Authorization;
        var retry=await PostWithBody(resumed,start,request);
        Assert.Equal(id,retry.GetProperty("roomId").GetString());
        Assert.Equal(energy,await f.Balance(owner,"energy"));
        AssertProgress(await SocialFixture.Get(resumed,Api),"gold_1",2,true,true);
        await Win(resumed,id,hash,retry.GetProperty("opening").GetProperty("snapshot"));
        AssertProgress(await SocialFixture.Get(resumed,Api),"gold_1",3,true,true);
        await PostWithBody(resumed,start,request with{requestId=SocialFixture.Id()});
        await PostWithBody(resumed,start,request with{requestId=SocialFixture.Id()});
        AssertProgress(await SocialFixture.Get(resumed,Api),"gold_1",0,true,true);
    }

    /// <summary>参数 f（Fixture）为隔离数据库，owner（string）为玩家 ID。返回 Task，完成后玩家处于 10 级，用于验证高等级玩家首通条件及升级奖励。</summary>
    private static async Task SetRankTen(Fixture f,string owner)
    {
        long experience=await f.Count("SELECT experience FROM player_rank_level_config WHERE `rank`=10");
        await f.Execute("""
            INSERT INTO player_rank_progress(player_id,realm_id,experience) VALUES(@player,@realm,@xp)
            ON DUPLICATE KEY UPDATE experience=@xp
            """,("@player",owner),("@xp",experience));
    }

    /// <summary>参数 client（HttpClient）为玩家连接，heroes（string[]）为出战实例，stage（string）为关卡，abandon（bool）为是否放弃。返回 Task，完成一次实战并复发胜利指令或放弃战斗。</summary>
    private static async Task SweepAttempt(HttpClient client,string[] heroes,string stage="gold_1",bool abandon=false)
    {
        var invite=await PostWithBody(client,Api+"/stages/"+stage+"/start",new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});
        string id=invite.GetProperty("roomId").GetString()!;
        if(abandon)
        {
            using var response=await client.PostAsJsonAsync(Api+"/battles/"+id+"/abandon",new{});
            Assert.Equal(HttpStatusCode.NoContent,response.StatusCode);
            return;
        }
        var command=await Win(client,id,invite.GetProperty("contentHash").GetString()!,invite.GetProperty("opening").GetProperty("snapshot"));
        var retry=await SocialFixture.Post(client,Api+"/battles/"+id+"/commands",command);
        Assert.Equal((int)BattleCommandStatus.Duplicate,retry.GetProperty("status").GetInt32());
    }

    private static async Task RejectSweep(HttpClient client,string path,object input,string code,HttpStatusCode status=HttpStatusCode.Conflict)
    {
        using var response=await client.PostAsJsonAsync(path,input);
        Assert.Equal(status,response.StatusCode);
        Assert.Equal(code,(await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    private static void AssertProgress(JsonElement page,string stage,int streak,bool unlocked,bool cleared)
    {
        var item=page.GetProperty("stages").EnumerateArray().Single(s=>s.GetProperty("id").GetString()==stage);
        Assert.Equal(cleared,item.GetProperty("cleared").GetBoolean());
        Assert.Equal(streak,item.GetProperty("sweepStreak").GetInt32());
        Assert.Equal(unlocked,item.GetProperty("sweepUnlocked").GetBoolean());
    }

    /// <summary>无参数，返回 Task。检查 1 级账号首通即可扫荡，放弃不撤销资格，其他关卡仍须分别开放和通关。</summary>
    [MySqlFact]
    public async Task SweepUnlocksOnFirstClearOfEachStageEvenAtRankOne()
    {
        await using var f=await Fixture.Create();await f.UseWaves();
        var (client,owner,heroes)=await f.Player();using var account=client;
        var page=await SocialFixture.Get(client,Api);
        Assert.Equal(1,page.GetProperty("sweepRank").GetInt32());
        Assert.Equal(1,page.GetProperty("sweepRequiredWins").GetInt32());
        Assert.Equal(100,page.GetProperty("sweepLimit").GetInt32());
        AssertProgress(page,"gold_1",0,false,false);
        var input=new{requestId=SocialFixture.Id(),count=1,revision=page.GetProperty("revision").GetUInt64()};
        await RejectSweep(client,SweepGold,input,"dungeon_sweep_locked");
        await RejectSweep(client,Api+"/stages/gold_10/sweep",input,"dungeon_stage_locked");
        await SweepAttempt(client,heroes);
        var firstClear=await SocialFixture.Get(client,Api);
        Assert.Equal(1,firstClear.GetProperty("rank").GetInt32());
        AssertProgress(firstClear,"gold_1",1,true,true);
        AssertProgress(firstClear,"equipment_1",0,false,false);
        await PostWithBody(client,SweepGold,input);
        long energy=await f.Balance(owner,"energy");
        await SweepAttempt(client,heroes,abandon:true);
        Assert.Equal(energy-8,await f.Balance(owner,"energy"));
        await SweepAttempt(client,heroes,"equipment_1",abandon:true);
        var afterAbandon=await SocialFixture.Get(client,Api);
        AssertProgress(afterAbandon,"equipment_1",0,false,false);
        AssertProgress(afterAbandon,"gold_1",0,true,true);
        await RejectSweep(client,SweepGear,input with {requestId=SocialFixture.Id()},"dungeon_sweep_locked");
        await SweepAttempt(client,heroes,"equipment_1");
        AssertProgress(await SocialFixture.Get(client,Api),"equipment_1",1,true,true);
        await PostWithBody(client,SweepGear,input with {requestId=SocialFixture.Id()});
        await PostWithBody(client,SweepGold,input with {requestId=SocialFixture.Id()});
        AssertProgress(await SocialFixture.Get(client,Api),"gold_1",0,true,true);
    }

    /// <summary>无参数，返回 Task。重建旧扫荡进度后重复迁移，检查断连胜的首通关卡、未通关关卡及旧回执。</summary>
    [MySqlFact]
    public async Task SweepUpgradeRecomputesFromBattleHistoryWithoutRegrantingOldReceipts()
    {
        await using var f=await Fixture.Create();await f.UseWaves();
        var (client,owner,heroes)=await f.Player();using var account=client;
        await SetRankTen(f,owner);
        await SweepAttempt(client,heroes);
        await SweepAttempt(client,heroes,abandon:true);
        for(int run=0;run<3;run++)
        {
            await SweepAttempt(client,heroes,"equipment_1");
            if(run<2)await SweepAttempt(client,heroes);
        }
        await SweepAttempt(client,heroes,"equipment_1",abandon:true);
        var pending=await PostWithBody(client,Api+"/stages/gold_1/start",new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});
        var (other,_,otherHeroes)=await f.Player();using var second=other;
        await SweepAttempt(other,otherHeroes);
        await SweepAttempt(other,otherHeroes,abandon:true);
        await SweepAttempt(other,otherHeroes,"equipment_1",abandon:true);
        await f.Execute("DELETE FROM dungeon_progress WHERE player_id=@player AND realm_id=@realm",("@player",owner));
        using var previous=new StreamReader(typeof(DatabaseMigrator).Assembly.GetManifestResourceStream(
            "AstralOath.Server.Foundation.Migrations.065DungeonSweep.sql")!);
        await f.Execute(await previous.ReadToEndAsync());
        var page=await SocialFixture.Get(client,Api);
        AssertProgress(page,"gold_1",2,true,true);
        var input=new{requestId=SocialFixture.Id(),count=1,revision=page.GetProperty("revision").GetUInt64()};
        var receipt=await PostWithBody(client,SweepGold,input);
        long energy=await f.Balance(owner,"energy"),gold=await f.Balance(owner,"gold");

        using var script=new StreamReader(typeof(DatabaseMigrator).Assembly.GetManifestResourceStream(
            "AstralOath.Server.Foundation.Migrations.093DungeonSweep.sql")!);
        string sql=await script.ReadToEndAsync();
        var settings=new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!){AllowUserVariables=true};
        await using var db=new MySqlConnection(settings.ConnectionString);
        await db.OpenAsync();
        using var upgrade=new MySqlCommand(sql,db);
        await upgrade.ExecuteNonQueryAsync();
        AssertProgress(await SocialFixture.Get(client,Api),"gold_1",2,false,true);
        AssertProgress(await SocialFixture.Get(other,Api),"gold_1",0,false,true);
        string firstClear=DungeonMigration("097DungeonSweep");
        for(int pass=0;pass<2;pass++)
        {
            await f.Execute(firstClear);
            var migrated=await SocialFixture.Get(client,Api);
            AssertProgress(migrated,"gold_1",2,true,true);
            AssertProgress(migrated,"equipment_1",0,true,true);
            var otherPage=await SocialFixture.Get(other,Api);
            AssertProgress(otherPage,"gold_1",0,true,true);
            AssertProgress(otherPage,"equipment_1",0,false,false);
        }
        Assert.True(JsonElement.DeepEquals(receipt,await PostWithBody(client,SweepGold,input)));
        await PostWithBody(other,SweepGold,input with {requestId=SocialFixture.Id()});
        Assert.Equal(energy,await f.Balance(owner,"energy"));
        Assert.Equal(gold,await f.Balance(owner,"gold"));
        await Win(client,pending.GetProperty("roomId").GetString()!,pending.GetProperty("contentHash").GetString()!,
            pending.GetProperty("opening").GetProperty("snapshot"));
        AssertProgress(await SocialFixture.Get(client,Api),"gold_1",3,true,true);
    }

    /// <summary>无参数，返回 Task。高等级玩家首通后并发扫荡重试只扣一次资源，并校验次数及配置版本。</summary>
    [MySqlFact]
    public async Task SweepChargesAndGrantsOnceAcrossConcurrentRetriesAndRejectsStaleOrOversizedRequests()
    {
        await using var f=await Fixture.Create();await f.UseWaves();
        var (client,owner,heroes)=await f.Player();using var account=client;
        await SetRankTen(f,owner);
        var page=await SocialFixture.Get(client,Api);
        ulong revision=page.GetProperty("revision").GetUInt64();
        var input=new{requestId=SocialFixture.Id(),count=3,revision};
        await RejectSweep(client,SweepGold,input,"dungeon_sweep_locked");
        await SweepAttempt(client,heroes);
        long energy=await f.Balance(owner,"energy"),gold=await f.Balance(owner,"gold");
        const string xp="SELECT experience FROM player_rank_progress WHERE player_id=@player AND realm_id=@realm";
        long before=await f.Count(xp,("@player",owner));
        foreach(int count in new[]{0,101})
            await RejectSweep(client,SweepGold,input with {count=count},"invalid_dungeon_sweep",HttpStatusCode.BadRequest);
        await RejectSweep(client,SweepGold,input with {count=100},"energy_insufficient");
        await RejectSweep(client,SweepGold,input with {revision=revision+1},"dungeon_config_changed");
        var results=await Task.WhenAll(PostWithBody(client,SweepGold,input),PostWithBody(client,SweepGold,input));
        Assert.True(JsonElement.DeepEquals(results[0],results[1]));
        var result=results[0];
        Assert.Equal(3,result.GetProperty("count").GetInt32());
        Assert.Equal(24,result.GetProperty("energyCost").GetInt32());
        Assert.Equal(energy-24,result.GetProperty("energy").GetInt64());
        Assert.Equal(3,result.GetProperty("accountExperience").GetInt32());
        Assert.Equal(30000,Assert.Single(result.GetProperty("rewards").GetProperty("materials").EnumerateArray()).GetProperty("quantity").GetInt32());
        await RejectSweep(client,SweepGold,input with {count=2},"request_conflict");
        await RejectSweep(client,SweepGear,input,"request_conflict");
        await f.Execute("UPDATE dungeon_config SET revision=revision+1 WHERE realm_id=@realm");
        Assert.True(JsonElement.DeepEquals(result,await PostWithBody(client,SweepGold,input)));
        Assert.Equal(energy-24,await f.Balance(owner,"energy"));
        Assert.Equal(gold+30000,await f.Balance(owner,"gold"));
        Assert.Equal(before+3,await f.Count(xp,("@player",owner)));
        Assert.Equal(1,await f.Count("SELECT COUNT(*) FROM dungeon_battle WHERE player_id=@player",("@player",owner)));
    }

    /// <summary>无参数，返回 Task。验证装备扫荡逐场发奖、背包满时不扣体力和不加经验，重试只按本次扫荡场数结算一次。</summary>
    [MySqlFact]
    public async Task SweepEquipmentRollsPerRunAndFullInventoryRollsBackEntireOperation()
    {
        await using var f=await Fixture.Create();await f.UseWaves();
        var (client,owner,heroes)=await f.Player();using var account=client;
        await SetRankTen(f,owner);
        for(int run=0;run<3;run++)await SweepAttempt(client,heroes,"equipment_1");
        var page=await SocialFixture.Get(client,Api);
        var input=new{requestId=SocialFixture.Id(),count=3,revision=page.GetProperty("revision").GetUInt64()};
        const string capacity="UPDATE inventory_equipment_capacity SET capacity=@size WHERE player_id=@player AND realm_id=@realm";
        const string items="SELECT COUNT(*) FROM inventory_equipment WHERE player_id=@player AND realm_id=@realm";
        const string xp="SELECT experience FROM player_rank_progress WHERE player_id=@player AND realm_id=@realm";
        long beforeXp=await f.Count(xp,("@player",owner));
        long perRun=JsonNode.Parse(f.Catalog)!["stages"]!.AsArray().Single(s=>s!["id"]!.GetValue<string>()=="equipment_1")!["accountExperience"]!.GetValue<long>();
        long before=await f.Count(items,("@player",owner)),energy=await f.Balance(owner,"energy");
        await f.Execute(capacity,("@size",before+2*input.count-1),("@player",owner));
        await RejectSweep(client,SweepGear,input,"equipment_inventory_full");
        Assert.Equal(energy,await f.Balance(owner,"energy"));
        Assert.Equal(before,await f.Count(items,("@player",owner)));
        Assert.Equal(beforeXp,await f.Count(xp,("@player",owner)));
        await f.Execute(capacity,("@size",before+3*input.count),("@player",owner));
        var attempts=await Task.WhenAll(PostWithBody(client,SweepGear,input),PostWithBody(client,SweepGear,input));
        var result=attempts[0];
        Assert.True(JsonElement.DeepEquals(result,attempts[1]));
        Assert.Equal(perRun*input.count,result.GetProperty("accountExperience").GetInt64());
        var drops=result.GetProperty("rewards").GetProperty("equipment");
        AssertGearDrops(drops,input.count);
        Assert.Equal(drops.GetArrayLength(),drops.EnumerateArray().Select(d=>d.GetProperty("instanceId").GetString()).Distinct().Count());
        Assert.True(JsonElement.DeepEquals(result,await PostWithBody(client,SweepGear,input)));
        Assert.Equal(before+drops.GetArrayLength(),await f.Count(items,("@player",owner)));
        Assert.Equal(energy-24,await f.Balance(owner,"energy"));
        Assert.Equal(beforeXp+perRun*input.count,await f.Count(xp,("@player",owner)));
    }

    /// <summary>无参数，返回 Task。验证最大次数扫荡逐件保存史诗装备和收据。</summary>
    [MySqlFact]
    public async Task MaximumEquipmentSweepKeepsEveryEpicRollInTheReceiptAndInventory()
    {
        await using var f=await Fixture.Create();await f.UseWaves();
        var (client,owner,heroes)=await f.Player();using var account=client;
        await SetRankTen(f,owner);
        for(int run=0;run<3;run++)await SweepAttempt(client,heroes,"equipment_1");

        // Guarantee four initial substats on every item, including the guaranteed speed sets.
        var catalog=JsonNode.Parse(f.Catalog)!;
        var stage=catalog["stages"]!.AsArray().Single(s=>s!["id"]!.GetValue<string>()=="equipment_1")!;
        var tableId=stage["equipmentDropTableId"]!.GetValue<string>();
        var table=catalog["equipmentDropTables"]!.AsArray().Single(t=>t!["id"]!.GetValue<string>()==tableId)!;
        table["rows"]=JsonNode.Parse("""[{"itemLevel":85,"grade":"epic","probabilityBp":10000}]""");
        await f.Execute("UPDATE dungeon_config SET catalog=@catalog,revision=revision+1 WHERE realm_id=@realm",("@catalog",catalog.ToJsonString()));
        await f.Execute("UPDATE inventory_artifact_material SET balance=800 WHERE player_id=@player AND realm_id=@realm AND material_id='energy'",("@player",owner));
        var page=await SocialFixture.Get(client,Api);
        var input=new{requestId=SocialFixture.Id(),count=100,revision=page.GetProperty("revision").GetUInt64()};
        var result=await PostWithBody(client,SweepGear,input);
        var drops=result.GetProperty("rewards").GetProperty("equipment");
        AssertGearDrops(drops,input.count);
        Assert.True(JsonElement.DeepEquals(result,await PostWithBody(client,SweepGear,input)));
        var items=(await SocialFixture.Get(client,"/api/inventory/equipment")).GetProperty("items")
            .EnumerateArray().ToDictionary(item=>item.GetProperty("instanceId").GetString()!);
        var seen=new HashSet<string>();
        foreach(var drop in drops.EnumerateArray())
        {
            string id=drop.GetProperty("instanceId").GetString()!;
            Assert.True(seen.Add(id));
            Assert.Equal("epic",CardKey(drop).Grade);
            Assert.Equal(4,drop.GetProperty("substats").GetArrayLength());
            AssertSameGear(drop,items[id]);
        }
        Assert.Equal(seen.Count,await f.Count("""
            SELECT COUNT(*) FROM inventory_equipment WHERE player_id=@player AND realm_id=@realm AND source_ref=@source
            """,("@player",owner),("@source","dungeon:sweep:"+input.requestId)));
    }

    /// <summary>无参数，返回 Task。验证并发扫荡不能透支，溢出时回滚且不发放升级奖励。</summary>
    [MySqlFact]
    public async Task SweepCompetingRequestsCannotOverspendAndOverflowRollsBackBeforeRankCredit()
    {
        await using var f=await Fixture.Create();await f.UseWaves();
        var (client,owner,heroes)=await f.Player();using var account=client;
        await SetRankTen(f,owner);
        for(int run=0;run<3;run++)await SweepAttempt(client,heroes);
        var page=await SocialFixture.Get(client,Api);
        ulong revision=page.GetProperty("revision").GetUInt64();
        const string setBalance="UPDATE inventory_artifact_material SET balance=@balance WHERE player_id=@player AND realm_id=@realm AND material_id=@item";
        await f.Execute(setBalance,("@balance",8),("@item","energy"),("@player",owner));
        long gold=await f.Balance(owner,"gold");
        var input=new{requestId=SocialFixture.Id(),count=1,revision};
        var attempts=await Task.WhenAll(client.PostAsJsonAsync(SweepGold,input),
            client.PostAsJsonAsync(SweepGold,input with{requestId=SocialFixture.Id()}));
        using var success=Assert.Single(attempts,r=>r.StatusCode==HttpStatusCode.OK);
        using var failure=Assert.Single(attempts,r=>r.StatusCode==HttpStatusCode.Conflict);
        Assert.Equal("energy_insufficient",(await failure.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(gold+10000,await f.Balance(owner,"gold"));
        Assert.Equal(0,await f.Balance(owner,"energy"));

        await f.Execute(setBalance,("@balance",8),("@item","energy"),("@player",owner));
        await f.Execute(setBalance,("@balance",999999999),("@item","gold"),("@player",owner));
        await f.Execute("UPDATE player_rank_progress SET experience=(SELECT experience-1 FROM player_rank_level_config WHERE `rank`=11) WHERE player_id=@player AND realm_id=@realm",("@player",owner));
        var next=input with{requestId=SocialFixture.Id()};
        await RejectSweep(client,SweepGold,next,"resource_overflow");
        Assert.Equal(8,await f.Balance(owner,"energy"));
        Assert.Equal(999999999,await f.Balance(owner,"gold"));
        await f.Execute(setBalance,("@balance",gold),("@item","gold"),("@player",owner));
        var result=await PostWithBody(client,SweepGold,next);
        Assert.Equal(11,result.GetProperty("rank").GetInt32());
        int credit=result.GetProperty("rankUp").GetProperty("energyCredit").GetInt32();
        Assert.True(credit>0);
        Assert.Equal(credit,result.GetProperty("energy").GetInt32());
        Assert.Equal(credit,await f.Balance(owner,"energy"));
    }

    [MySqlFact]
    public async Task SweepUnlockSurvivesDefeatAndFrozenOddCostRefundIsCreditedOnlyOnce()
    {
        await using var f=await Fixture.Create();await f.UseWaves();
        var (client,owner,heroes)=await f.Player();using var account=client;
        await SweepAttempt(client,heroes);
        long energy=await f.Balance(owner,"energy"),gold=await f.Balance(owner,"gold");
        var catalog=JsonNode.Parse(f.Catalog)!;
        catalog["stages"]!.AsArray().Single(s=>s!["id"]!.GetValue<string>()=="gold_1")!["energyCost"]=9;
        await f.Execute("""
            UPDATE dungeon_config SET revision=revision+1,catalog=@catalog,
              enemies=JSON_SET(enemies,'$.templates[0].stats.attack',1000000,
                '$.templates[0].stats.speed',50,'$.templates[0].stats.maxHealth',10000000) WHERE realm_id=@realm
            """,("@catalog",catalog.ToJsonString()));
        var input=new{requestId=SocialFixture.Id(),heroInstanceIds=new[]{heroes[0]}};
        var invite=await PostWithBody(client,Api+"/stages/gold_1/start",input);
        string id=invite.GetProperty("roomId").GetString()!,path=Api+"/battles/"+id;
        Assert.Equal(energy-9,await f.Balance(owner,"energy"));
        await f.UseWaves();
        var snapshot=invite.GetProperty("opening").GetProperty("snapshot");
        JsonObject? command=null;
        for(int n=0;n<10&&snapshot.GetProperty("outcome").GetInt32()==0;n++)
        {
            command=Command(id,invite.GetProperty("contentHash").GetString()!,snapshot);
            var reply=await PostWithBody(client,path+"/commands",command);
            snapshot=reply.GetProperty("snapshot");
        }
        Assert.Equal((int)BattleOutcome.EnemyVictory,snapshot.GetProperty("outcome").GetInt32());
        Assert.NotNull(command);await PostWithBody(client,path+"/commands",command);
        for(int n=0;n<2;n++)
        {
            var result=await SocialFixture.Get(client,path+"/result");
            Assert.Equal(4,result.GetProperty("energyRefund").GetInt32());
            Assert.Empty(result.GetProperty("rewards").GetProperty("materials").EnumerateArray());
        }
        Assert.Equal(energy-5,await f.Balance(owner,"energy"));
        await AssertNoReplay(f,id);
        Assert.Equal(1,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='dungeon.refund' AND subject_id=@id",("@id",id)));
        Assert.Equal(1,await f.Count("SELECT COUNT(*) FROM inventory_artifact_material_entry WHERE player_id=@player AND material_id='energy' AND delta=4",("@player",owner)));
        Assert.Equal(gold,await f.Balance(owner,"gold"));
        AssertProgress(await SocialFixture.Get(client,Api),"gold_1",0,true,true);
    }
}
