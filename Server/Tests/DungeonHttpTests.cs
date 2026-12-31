using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

[Collection("Dungeon configuration")]
public sealed partial class DungeonHttpTests
{
    private const string Api="/api/dungeons";
    private const string Realm="undying-memory";

    // 参数 text 是当前目录 JSON。返回 JsonNode，恢复 080–096 迁移当时的奖励与关卡，避免拿后来加的关卡反测旧迁移。
    private static JsonNode BeforeArtifactCatalog(string text)
    {
        var source = JsonNode.Parse(text)!;
        foreach (var field in new[] { "types", "stages", "rewardIdentities" })
        {
            var rows = source[field]!.AsArray();
            foreach (var item in rows.ToArray())
                if ((string?)item!["id"] == "artifact_stone" || (string?)item["typeId"] == "artifact_stone" ||
                    (string?)item["family"] is "artifact_stone" or "reforge")
                    rows.Remove(item);
        }
        foreach (var stage in source["stages"]!.AsArray())
        {
            if ((string?)stage!["typeId"] == "gold")
                stage["fixedRewards"]![0]!["quantity"] = (int)stage["fixedRewards"]![0]!["quantity"]! / 2;
            if ((string?)stage["typeId"] is "equipment" or "accessory")
                stage["fixedRewards"] = new JsonArray();
        }
        Assert.Equal(56, source["stages"]!.AsArray().Count);
        return source;
    }

    /// <summary>无参数，返回 Task。用首发英雄和正式怪物表检查 080、091、092、096 顺序升级、独立进度和培养闭环。</summary>
    [MySqlFact]
    public async Task StarterDataSurvivesRetryAndFreshPlayersCanEarnAndEnhanceGear()
    {
        await using var f = await Fixture.Create();
        var catalog = BeforeArtifactCatalog(f.Catalog);
        var enemies = BeforeArtifactTrial();
        using var bossScript = new StreamReader(typeof(AstralOath.Server.Foundation.DatabaseMigrator).Assembly
            .GetManifestResourceStream("AstralOath.Server.Foundation.Migrations.092DungeonBoss.sql")!);
        var bossSql = await bossScript.ReadToEndAsync();
        // 升级从真实的旧敌阵和怪物定义开始，保留运营调过的费用、防御和首领攻击力。
        var baseline = System.Text.RegularExpressions.Regex.Matches(bossSql, @"CONVERT\(0x([0-9A-F]+) USING utf8mb4\)")
            .Take(2).Select(m=>JsonNode.Parse(Convert.FromHexString(m.Groups[1].Value))!).ToArray();
        catalog["stages"]![0]!["energyCost"] = 11;
        enemies["templates"]![0]!["stats"]!["defense"] = 197;
        enemies["templates"]![1]!["stats"]!["attack"] = 1900;
        // 080 只追加七个旧入门关。先按当时的八档默认经验还原完整目录，再移除尚未安装的入门数据。
        int[] oldExperience = [700, 1400, 1500, 6500, 17000, 21000, 25000, 29000];
        var legacy = catalog.DeepClone();
        foreach (var stage in legacy["stages"]!.AsArray())
            stage!["accountExperience"] = oldExperience[stage!["difficulty"]!.GetValue<int>()];
        var previous = legacy.DeepClone();
        var waves = baseline[0];
        waves["templates"]![0]!["stats"]!["defense"] = 197;
        waves["templates"]![1]!["stats"]!["attack"] = 1900;
        foreach (var rows in new[] {previous["stages"], previous["equipmentDropTables"], waves["formations"], waves["templates"]})
        {
            var array = rows!.AsArray();
            foreach (var row in array.ToArray())
            {
                var key = row!["id"]!.GetValue<string>();
                if (key.EndsWith("_starter", StringComparison.Ordinal) || key.StartsWith("tier_0_", StringComparison.Ordinal))
                    array.Remove(row);
            }
        }
        await f.Execute("UPDATE dungeon_config SET catalog=@catalog,enemies=@enemies,monsters=@monsters WHERE realm_id=@realm",
            ("@catalog",previous.ToJsonString()), ("@enemies",waves.ToJsonString()), ("@monsters",baseline[1].ToJsonString()));
        using var script = new StreamReader(typeof(AstralOath.Server.Foundation.DatabaseMigrator).Assembly
            .GetManifestResourceStream("AstralOath.Server.Foundation.Migrations.080DungeonStarter.sql")!);
        string sql = await script.ReadToEndAsync();
        Assert.Equal(1, await f.Execute(sql));
        Assert.Equal(0, await f.Execute(sql));
        Assert.True(JsonNode.DeepEquals(legacy, JsonNode.Parse(await f.Text("SELECT CAST(catalog AS CHAR) FROM dungeon_config WHERE realm_id=@realm"))));
        await AssertXpMigration(f, catalog);
        const string revision = "SELECT revision FROM dungeon_config WHERE realm_id=@realm";
        long before = await f.Count(revision);
        Assert.Equal(1, await f.Execute(bossSql));
        Assert.Equal(0, await f.Execute(bossSql));
        Assert.Equal(before+1, await f.Count(revision));
        string statsSql = DungeonMigration("096DungeonStats");
        Assert.Equal(1, await f.Execute(statsSql));
        Assert.Equal(0, await f.Execute(statsSql));
        Assert.Equal(before+2, await f.Count(revision));
        Assert.True(JsonNode.DeepEquals(catalog, JsonNode.Parse(await f.Text("SELECT CAST(catalog AS CHAR) FROM dungeon_config WHERE realm_id=@realm"))));
        Assert.True(JsonNode.DeepEquals(DungeonSummons(),
            JsonNode.Parse(await f.Text("SELECT CAST(monsters AS CHAR) FROM dungeon_config WHERE realm_id=@realm"))));
        Assert.True(JsonNode.DeepEquals(enemies, JsonNode.Parse(await f.Text("SELECT CAST(enemies AS CHAR) FROM dungeon_config WHERE realm_id=@realm"))));

        var (client,owner) = await f.Social.Guest();
        using var account = client;
        var heroes = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        var page = await SocialFixture.Get(client, Api);
        Assert.Equal(1, page.GetProperty("rank").GetInt32());
        var stages = page.GetProperty("stages").EnumerateArray().Where(s=>s.GetProperty("difficulty").GetInt32()==0).ToArray();
        Assert.Equal(7, stages.Length);
        long starterXp = catalog["stages"]!.AsArray().First(s => s!["difficulty"]!.GetValue<int>() == 0)!["accountExperience"]!.GetValue<long>();
        Assert.All(stages, s => Assert.Equal(starterXp, s.GetProperty("accountExperience").GetInt64()));
        Assert.All(stages, s => Assert.True(s.GetProperty("unlocked").GetBoolean() && s.GetProperty("battleAvailable").GetBoolean()));
        var inventory = await SocialFixture.Get(client, "/api/inventory/equipment");
        Assert.Empty(inventory.GetProperty("items").EnumerateArray());
        foreach (var stage in stages.Select(s=>s.GetProperty("id").GetString()).Concat(Enumerable.Repeat("gold_starter",4)))
        {
            var invitation = await SocialFixture.Post(client,Api+"/stages/"+stage+"/start",new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});
            var id = invitation.GetProperty("roomId").GetString()!;
            await Win(client,id,invitation.GetProperty("contentHash").GetString()!,invitation.GetProperty("opening").GetProperty("snapshot"));
            var result = await SocialFixture.Get(client,Api+"/battles/"+id+"/result");
            Assert.Equal(starterXp, result.GetProperty("accountExperience").GetInt64());
            if (stage == "equipment_starter") AssertGearDrops(result.GetProperty("rewards").GetProperty("equipment"));
        }
        var updated = await SocialFixture.Get(client, Api);
        Assert.All(updated.GetProperty("stages").EnumerateArray(), s =>
            Assert.Equal(s.GetProperty("difficulty").GetInt32() == 0, s.GetProperty("cleared").GetBoolean()));
        foreach (var kind in new[] {"ma_est2e","ma_est2j","ma_m8011","ma_elemental_1"})
            Assert.True(await f.Balance(owner,kind)>0, kind);
        inventory = await SocialFixture.Get(client, "/api/inventory/equipment");
        var items = inventory.GetProperty("items").EnumerateArray().ToArray();
        Assert.InRange(items.Length, 3, 4);
        Assert.All(items,item => Assert.Equal(30, CardKey(item).Level));
        Assert.Single(items,item => CardKey(item).Slot is "ring" or "necklace");
        var gear = items.First(item => CardKey(item).Set == "speed" && CardKey(item).Slot is not ("ring" or "necklace"));
        var gearId = gear.GetProperty("instanceId").GetString();
        var upgraded = await SocialFixture.Post(client,"/api/inventory/equipment/"+gearId+"/enhance",
            new {requestId=SocialFixture.Id(),expectedVersion=inventory.GetProperty("version").GetInt64(),
                materials=new[]{new{kind="ma_est2e",quantity=1}}});
        var enhanced = upgraded.GetProperty("inventory").GetProperty("items").EnumerateArray()
            .Single(i=>i.GetProperty("instanceId").GetString()==gearId);
        Assert.True(enhanced.GetProperty("enhanceLevel").GetInt32()>0);
        await SocialFixture.Post(client,"/api/inventory/equipment/actions", new
        {
            requestId=SocialFixture.Id(), action="equip", heroInstanceId=heroes[0],
            slot=CardKey(enhanced).Slot, instanceId=gearId,
            expectedVersion=upgraded.GetProperty("inventory").GetProperty("version").GetInt64()
        });
        var challenge = await SocialFixture.Post(client, Api+"/stages/equipment_1/start",
            new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync(Api+"/battles/"+challenge.GetProperty("roomId").GetString()+"/abandon",new{})).StatusCode);
    }

    /// <summary>无参数，返回 Task。验证低档材料迁移仅命中同关旧奖励，保留运营调值、消耗及顺序，反复执行不累加。</summary>
    [MySqlFact]
    public async Task StarterRewardMigrationPreservesTunedMaterialsAndStageOrder()
    {
        await using var f = await Fixture.Create();
        var expected = JsonNode.Parse(f.Catalog)!;
        var stages = expected["stages"]!.AsArray();
        var custom = stages.Single(s => s!["id"]!.GetValue<string>() == "equipment_stone_1")!;
        custom["fixedRewards"]![0]!["quantity"] = 7;
        var moved = stages.Single(s => s!["id"]!.GetValue<string>() == "penguin_1")!;
        Assert.Equal(2, moved["fixedRewards"]![0]!["quantity"]!.GetValue<int>());
        moved["energyCost"] = 11;
        stages.Remove(moved);
        stages.Insert(0, moved);
        var prior = expected.DeepClone();
        prior["stages"]![0]!["fixedRewards"]![0]!["quantity"] = 1;
        await f.Execute("UPDATE dungeon_config SET catalog=@catalog WHERE realm_id=@realm", ("@catalog", prior.ToJsonString()));
        using var script = new StreamReader(typeof(AstralOath.Server.Foundation.DatabaseMigrator).Assembly
            .GetManifestResourceStream("AstralOath.Server.Foundation.Migrations.094DungeonRewards.sql")!);
        var sql = await script.ReadToEndAsync();
        const string revision = "SELECT revision FROM dungeon_config WHERE realm_id=@realm";
        var before = await f.Count(revision);
        for (int run = 0; run < 2; run++)
        {
            await f.Execute(sql);
            Assert.Equal(before + 1, await f.Count(revision));
            var saved = await f.Text("SELECT CAST(catalog AS CHAR) FROM dungeon_config WHERE realm_id=@realm");
            Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(saved)));
        }
    }

    /// <summary>参数 f 为隔离的副本配置，expected 为升级后的完整目录。返回 Task，检查两次执行 091 只改一次版本且目录顺序不变。</summary>
    private static async Task AssertXpMigration(Fixture f, JsonNode expected)
    {
        const string revision = "SELECT revision FROM dungeon_config WHERE realm_id=@realm";
        const string catalog = "SELECT CAST(catalog AS CHAR) FROM dungeon_config WHERE realm_id=@realm";
        using var script = new StreamReader(typeof(AstralOath.Server.Foundation.DatabaseMigrator).Assembly
            .GetManifestResourceStream("AstralOath.Server.Foundation.Migrations.091DungeonXp.sql")!);
        string sql = await script.ReadToEndAsync();
        long before = await f.Count(revision);
        for (int run = 0; run < 2; run++)
        {
            await f.Execute(sql);
            Assert.Equal(before + 1, await f.Count(revision));
            Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(await f.Text(catalog))));
        }
    }

    /// <summary>无参数，返回 Task。只更新指定关卡的原始经验，保留跨档调值、自定义关卡、运营奖励和数组顺序。</summary>
    [MySqlFact]
    public async Task DungeonXpMigrationMatchesOriginalValueByStageIdAndPreservesLocalTuning()
    {
        await using var f = await Fixture.Create();
        var expected = JsonNode.Parse(f.Catalog)!;
        var stages = expected["stages"]!.AsArray();
        var tuned = stages.Single(s => s!["id"]!.GetValue<string>() == "gold_1")!;
        tuned["accountExperience"] = 1500; // 是另一档的旧默认值，但不属于 gold_1。
        var custom = stages.Single(s => s!["id"]!.GetValue<string>() == "equipment_10")!;
        custom["id"] = "custom_equipment";
        custom["accountExperience"] = 1500;
        var target = stages.Single(s => s!["id"]!.GetValue<string>() == "gold_60")!;
        target["energyCost"] = 13;
        target["fixedRewards"]![0]!["quantity"] = 123456;
        stages.Remove(target);
        stages.Insert(0, target);
        var previous = expected.DeepClone();
        previous["stages"]![0]!["accountExperience"] = 29000;
        await f.Execute("UPDATE dungeon_config SET catalog=@catalog WHERE realm_id=@realm", ("@catalog", previous.ToJsonString()));
        await AssertXpMigration(f, expected);
    }

    // 无参数。返回 Task，验证迁移保留本服配置且只增加一次修订号。
    [MySqlFact]
    public async Task DungeonLevelMigrationPreservesLocalTuningAndOnlyIncrementsRevisionOnce()
    {
        await using var f=await Fixture.Create();
        var expected=BeforeArtifactTrial();
        var templates=expected["templates"]!.AsArray();
        // 066 只作用于当时的 98 份模板，入门模板由后续的 080 增量安装。
        foreach(var item in templates.Where(t=>t!["id"]!.GetValue<string>().StartsWith("tier_0_",StringComparison.Ordinal)).ToArray())
            templates.Remove(item);
        templates[0]!["stats"]!["defense"]=197;
        var original=expected.DeepClone();
        foreach(var template in original["templates"]!.AsArray())template!["level"]=1;
        await f.Execute("UPDATE dungeon_config SET enemies=@enemies WHERE realm_id=@realm",("@enemies",original.ToJsonString()));
        var assembly=typeof(AstralOath.Server.Foundation.DatabaseMigrator).Assembly;
        using var script=new StreamReader(assembly.GetManifestResourceStream(
            "AstralOath.Server.Foundation.Migrations.066DungeonLevels.sql")!);
        string sql=await script.ReadToEndAsync();
        const string revision="SELECT revision FROM dungeon_config WHERE realm_id=@realm";
        long before=await f.Count(revision);
        await f.Execute(sql);await f.Execute(sql);
        Assert.Equal(before+1,await f.Count(revision));
        var after=JsonNode.Parse(await f.Text("SELECT CAST(enemies AS CHAR) FROM dungeon_config WHERE realm_id=@realm"));
        Assert.True(JsonNode.DeepEquals(expected,after));
    }

    [MySqlFact]
    public async Task EquipmentRewardReceiptKeepsTheExactGrantedInventoryInstanceAcrossRereads()
    {
        await using var f=await Fixture.Create();var (client,owner,heroes)=await f.Player();using var account=client;
        var invitation=await SocialFixture.Post(client,Api+"/stages/equipment_1/start",new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});
        string id=invitation.GetProperty("roomId").GetString()!;
        await Win(client,id,invitation.GetProperty("contentHash").GetString()!,invitation.GetProperty("opening").GetProperty("snapshot"));
        var result=await SocialFixture.Get(client,Api+"/battles/"+id+"/result");
        var rewards=result.GetProperty("rewards").GetProperty("equipment");
        AssertGearDrops(rewards);
        var inventory=await SocialFixture.Get(client,"/api/inventory/equipment");
        var identities=new HashSet<string>();
        for(int i=0;i<rewards.GetArrayLength();i++)
        {
            string instance=rewards[i].GetProperty("instanceId").GetString()!;
            Assert.True(Guid.TryParseExact(instance,"N",out _));
            Assert.True(identities.Add(instance));
            Assert.Equal(instance,await f.Text("""
                SELECT instance_id FROM inventory_equipment
                WHERE player_id=@player AND realm_id=@realm AND source_ref=@source AND source_index=@idx
                """,("@player",owner),("@source","dungeon:"+id),("@idx",i)));
            var saved=Assert.Single(inventory.GetProperty("items").EnumerateArray(),item=>item.GetProperty("instanceId").GetString()==instance);
            AssertSameGear(rewards[i],saved);
        }
        var reread=await SocialFixture.Get(client,Api+"/battles/"+id+"/result");
        Assert.True(JsonElement.DeepEquals(rewards,reread.GetProperty("rewards").GetProperty("equipment")));
    }

    [MySqlFact]
    public async Task EquipmentStartWithOneFreeSlotRejectsBeforeCreatingBattleOrChargingEnergy()
    {
        await using var f=await Fixture.Create();
        var (client,owner,heroes)=await f.Player();using var account=client;
        var inventory=await SocialFixture.Get(client,"/api/inventory/equipment");
        int used=inventory.GetProperty("used").GetInt32();
        Assert.Equal(1,await f.Execute("""
            UPDATE inventory_equipment_capacity SET capacity=@size WHERE player_id=@player AND realm_id=@realm
            """,("@size",used+1),("@player",owner)));
        long energy=(await SocialFixture.Get(client,Api)).GetProperty("energy").GetInt64();

        using var denied=await client.PostAsJsonAsync(Api+"/stages/equipment_1/start",
            new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});

        Assert.Equal(HttpStatusCode.Conflict,denied.StatusCode);
        Assert.Equal("equipment_inventory_full",(await denied.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(energy,await f.Balance(owner,"energy"));
        Assert.Equal(0,await f.Count("SELECT COUNT(*) FROM dungeon_battle WHERE player_id=@player AND realm_id=@realm",("@player",owner)));
    }

    [MySqlFact]
    public async Task FullBagRejectsTheEntireFrozenDropAndRetryUsesTheSameItems()
    {
        await using var f=await Fixture.Create();await f.UseWaves();
        var (client,owner,heroes)=await f.Player();using var account=client;
        var inventory=await SocialFixture.Get(client,"/api/inventory/equipment");
        int used=inventory.GetProperty("used").GetInt32();
        var invite=await SocialFixture.Post(client,Api+"/stages/equipment_1/start",new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});
        string id=invite.GetProperty("roomId").GetString()!,hash=invite.GetProperty("contentHash").GetString()!;
        string path=Api+"/battles/"+id;
        using var frozen=JsonDocument.Parse(await f.Text("SELECT CAST(frozen AS CHAR) FROM dungeon_battle WHERE id=@id",("@id",id)));
        var planned=frozen.RootElement.GetProperty("equipment");
        AssertGearDrops(planned);
        const string capacity="UPDATE inventory_equipment_capacity SET capacity=@size WHERE player_id=@player AND realm_id=@realm";
        int exact=used+planned.GetArrayLength();
        await f.Execute(capacity,("@size",exact-1),("@player",owner));
        var first=Command(id,hash,invite.GetProperty("opening").GetProperty("snapshot"));
        var boss=(await SocialFixture.Post(client,path+"/commands",first)).GetProperty("snapshot");
        var last=Command(id,hash,boss);
        using var denied=await client.PostAsJsonAsync(path+"/commands",last);
        Assert.Equal(HttpStatusCode.Conflict,denied.StatusCode);
        Assert.Equal("equipment_inventory_full",(await denied.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.False((await SocialFixture.Get(client,path+"/result")).GetProperty("finished").GetBoolean());
        Assert.Equal(used,(await SocialFixture.Get(client,"/api/inventory/equipment")).GetProperty("used").GetInt32());

        await f.Execute(capacity,("@size",exact),("@player",owner));
        var accepted=await PostWithBody(client,path+"/commands",last);
        Assert.Equal((int)BattleCommandStatus.Accepted,accepted.GetProperty("status").GetInt32());
        var retry=await PostWithBody(client,path+"/commands",last);
        Assert.Equal((int)BattleCommandStatus.Duplicate,retry.GetProperty("status").GetInt32());
        var granted=(await SocialFixture.Get(client,path+"/result")).GetProperty("rewards").GetProperty("equipment");
        Assert.Equal(planned.GetArrayLength(),granted.GetArrayLength());
        for(int i=0;i<planned.GetArrayLength();i++) AssertSameGear(planned[i],granted[i]);
        Assert.Equal(exact,(await SocialFixture.Get(client,"/api/inventory/equipment")).GetProperty("used").GetInt32());
    }

    [MySqlFact]
    public async Task EquipmentDropsAreFrozenAtStartAndAwardedOnceAfterVictory()
    {
        await using var f=await Fixture.Create();var (client,owner,heroes)=await f.Player();using var account=client;
        var request=new{requestId=SocialFixture.Id(),heroInstanceIds=heroes};
        var first=await SocialFixture.Post(client,Api+"/stages/equipment_1/start",request);
        string id=first.GetProperty("roomId").GetString()!;
        string frozen=await f.Text("SELECT CAST(frozen AS CHAR) FROM dungeon_battle WHERE id=@id",("@id",id));
        using var snapshot=JsonDocument.Parse(frozen);
        var loot=snapshot.RootElement.GetProperty("equipment");
        AssertGearDrops(loot);
        var retry=await SocialFixture.Post(client,Api+"/stages/equipment_1/start",request);
        Assert.Equal(id,retry.GetProperty("roomId").GetString());
        Assert.Equal(frozen,await f.Text("SELECT CAST(frozen AS CHAR) FROM dungeon_battle WHERE id=@id",("@id",id)));
        await f.Execute("UPDATE dungeon_config SET catalog=JSON_OBJECT() WHERE realm_id=@realm");
        var command=await Win(client,id,first.GetProperty("contentHash").GetString()!,first.GetProperty("opening").GetProperty("snapshot"));
        await SocialFixture.Post(client,Api+"/battles/"+id+"/commands",command);
        Assert.Equal(loot.GetArrayLength(),await f.Count("SELECT COUNT(*) FROM inventory_equipment WHERE player_id=@player AND source_ref=@source",("@player",owner),("@source","dungeon:"+id)));
        var result=await SocialFixture.Get(client,Api+"/battles/"+id+"/result");
        var granted=result.GetProperty("rewards").GetProperty("equipment");
        Assert.Equal(loot.GetArrayLength(),granted.GetArrayLength());
        for(int i=0;i<loot.GetArrayLength();i++) AssertSameGear(loot[i],granted[i]);
    }

    [MySqlFact]
    public async Task StageInspectionUsesCurrentServerConfigurationWithoutStartingOrCharging()
    {
        await using var f=await Fixture.Create();var (client,owner,_)=await f.Player();using var account=client;
        long energy=await f.Balance(owner,"energy");
        var page=await SocialFixture.Get(client,Api+"/stages/gold_1");
        Assert.Equal("gold_1",page.GetProperty("stage").GetProperty("id").GetString());
        var enemies=page.GetProperty("enemies");Assert.Equal(3,enemies.GetArrayLength());
        Assert.All(enemies.EnumerateArray(),enemy=>
        {
            Assert.Equal("preview.slime",enemy.GetProperty("definitionId").GetString());
            Assert.Equal("battle.preview.slime",enemy.GetProperty("nameKey").GetString());
            Assert.Single(enemy.GetProperty("skillIds").EnumerateArray());
        });
        Assert.Equal(energy,await f.Balance(owner,"energy"));
        Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync(Api+"/stages/missing_stage")).StatusCode);
    }

    /// <summary>无参数，返回 Task。验证跨进程重启后仅最后一局可按冻结配置继续，被替代局始终保持放弃状态。</summary>
    [MySqlFact]
    public async Task FrozenAttemptsSurviveDeletedOrMalformedCurrentConfigurationAcrossRestart()
    {
        foreach(bool delete in new[]{true,false})
        {
            await using var f=await Fixture.Create();var (client,owner,heroes)=await f.Player();using var account=client;
            var request=new{requestId=SocialFixture.Id(),heroInstanceIds=heroes};
            var first=await SocialFixture.Post(client,Api+"/stages/gold_1/start",new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});
            var second=await SocialFixture.Post(client,Api+"/stages/gold_1/start",request);
            string id=second.GetProperty("roomId").GetString()!,abandon=first.GetProperty("roomId").GetString()!;
            long energy=await f.Balance(owner,"energy"),gold=await f.Balance(owner,"gold");
            await f.Execute(delete?"DELETE FROM dungeon_config WHERE realm_id=@realm":"UPDATE dungeon_config SET catalog=JSON_OBJECT(),enemies=JSON_OBJECT(),revision=revision+1 WHERE realm_id=@realm");
            await using var restarted=f.Social.Restart();using var returned=restarted.CreateBattleClient();
            returned.DefaultRequestHeaders.Authorization=client.DefaultRequestHeaders.Authorization;
            Assert.Equal(HttpStatusCode.ServiceUnavailable,(await returned.GetAsync(Api)).StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable,(await returned.PostAsJsonAsync(Api+"/stages/gold_1/start",new{requestId=SocialFixture.Id(),heroInstanceIds=heroes})).StatusCode);
            Assert.Equal(energy,await f.Balance(owner,"energy"));
            var retry=await SocialFixture.Post(returned,Api+"/stages/gold_1/start",request);
            Assert.Equal(id,retry.GetProperty("roomId").GetString());
            Assert.Equal(energy,await f.Balance(owner,"energy"));
            Assert.False((await SocialFixture.Get(returned,Api+"/battles/"+id+"/result")).GetProperty("finished").GetBoolean());
            var current=await SocialFixture.Get(returned,Api+"/battles/"+id);
            await Win(returned,id,retry.GetProperty("contentHash").GetString()!,current.GetProperty("snapshot"));
            var result=await SocialFixture.Get(returned,Api+"/battles/"+id+"/result");
            Assert.Equal((int)BattleOutcome.AllyVictory,result.GetProperty("outcome").GetInt32());
            Assert.Equal(gold+10000,await f.Balance(owner,"gold"));
            Assert.Equal(HttpStatusCode.NoContent,(await returned.PostAsJsonAsync(Api+"/battles/"+abandon+"/abandon",new{})).StatusCode);
            Assert.True((await SocialFixture.Get(returned,Api+"/battles/"+abandon+"/result")).GetProperty("abandoned").GetBoolean());
            Assert.Equal(HttpStatusCode.Conflict,(await returned.GetAsync(Api+"/battles/"+abandon)).StatusCode);
            Assert.Equal(gold+10000,await f.Balance(owner,"gold"));
        }
    }

    /// <summary>无参数，返回 Task。并发重试只扣一次体力、结算一次金币和账号经验，验证首场胜利到达的等级。</summary>
    [MySqlFact]
    public async Task ConcurrentStartAndTerminalRetriesDebitAndAwardExactlyOnce()
    {
        await using var f=await Fixture.Create();var (client,owner,heroes)=await f.Player();using var account=client;
        var before=await SocialFixture.Get(client,Api);long gold=await f.Balance(owner,"gold");
        var request=new{requestId=SocialFixture.Id(),heroInstanceIds=heroes};
        var attempts=await Task.WhenAll(Enumerable.Range(0,2).Select(_=>SocialFixture.Post(client,Api+"/stages/gold_1/start",request)));
        string id=attempts[0].GetProperty("roomId").GetString()!;
        Assert.All(attempts,a=>Assert.Equal(id,a.GetProperty("roomId").GetString()));
        Assert.Equal(before.GetProperty("energy").GetInt64()-8,await f.Balance(owner,"energy"));
        Assert.Equal(1,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='dungeon.start' AND subject_id=@id",("@id",id)));
        var terminal=await Win(client,id,attempts[0].GetProperty("contentHash").GetString()!,attempts[0].GetProperty("opening").GetProperty("snapshot"));
        await Task.WhenAll(Enumerable.Range(0,2).Select(_=>SocialFixture.Post(client,Api+"/battles/"+id+"/commands",terminal)));
        Assert.Equal(gold+10000,await f.Balance(owner,"gold"));
        Assert.Equal(1,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='dungeon.reward' AND subject_id=@id",("@id",id)));
        var result=await SocialFixture.Get(client,Api+"/battles/"+id+"/result");
        long experience=JsonNode.Parse(f.Catalog)!["stages"]!.AsArray().Single(s=>s!["id"]!.GetValue<string>()=="gold_1")!["accountExperience"]!.GetValue<long>();
        Assert.Equal(experience,result.GetProperty("accountExperience").GetInt64());
        Assert.Equal(2,result.GetProperty("rank").GetInt32());
        Assert.Equal(experience,await f.Count("SELECT experience FROM player_rank_progress WHERE player_id=@player AND realm_id=@realm",("@player",owner)));
        await AssertNoReplay(f,id);
    }

    /// <summary>无参数，返回 Task。运营调整后仅新开场使用新奖励和经验，旧战斗按冻结配置结算。</summary>
    [MySqlFact]
    public async Task ChangedConfigurationAffectsNewAttemptButNeverAlreadyFrozenReward()
    {
        await using var f=await Fixture.Create();var (client,owner,heroes)=await f.Player();using var account=client;
        long gold=await f.Balance(owner,"gold");
        var first=await SocialFixture.Post(client,Api+"/stages/gold_1/start",new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});
        var catalog=JsonNode.Parse(f.Catalog)!;
        var stage=catalog["stages"]!.AsArray().Single(s=>s!["id"]!.GetValue<string>()=="gold_1")!;
        long originalXp=stage["accountExperience"]!.GetValue<long>();
        stage["fixedRewards"]![0]!["quantity"]=12345;stage["accountExperience"]=originalXp+1;
        await f.Execute("UPDATE dungeon_config SET catalog=@catalog,revision=revision+1 WHERE realm_id=@realm",("@catalog",catalog.ToJsonString()));
        await Win(client,first.GetProperty("roomId").GetString()!,first.GetProperty("contentHash").GetString()!,first.GetProperty("opening").GetProperty("snapshot"));
        var second=await SocialFixture.Post(client,Api+"/stages/gold_1/start",new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});
        await Win(client,second.GetProperty("roomId").GetString()!,second.GetProperty("contentHash").GetString()!,second.GetProperty("opening").GetProperty("snapshot"));
        Assert.Equal(gold+10000+12345,await f.Balance(owner,"gold"));
        var firstResult=await SocialFixture.Get(client,Api+"/battles/"+first.GetProperty("roomId").GetString()+"/result");
        Assert.Equal(10000,firstResult.GetProperty("rewards").GetProperty("materials")[0].GetProperty("quantity").GetInt32());
        Assert.Equal(originalXp,firstResult.GetProperty("accountExperience").GetInt64());
        Assert.Equal(originalXp*2+1,await f.Count("SELECT experience FROM player_rank_progress WHERE player_id=@player AND realm_id=@realm",("@player",owner)));
    }

    [MySqlFact]
    public async Task OwnerRealmIllegalCommandsAndAbandonNeverGrantRewards()
    {
        await using var f=await Fixture.Create();var (client,owner,heroes)=await f.Player();using var account=client;
        var (other,_,_)=await f.Player();using var stranger=other;long gold=await f.Balance(owner,"gold");
        var request=new{requestId=SocialFixture.Id(),heroInstanceIds=heroes};
        var invitation=await SocialFixture.Post(client,Api+"/stages/gold_1/start",request);
        string id=invitation.GetProperty("roomId").GetString()!,path=Api+"/battles/"+id;
        Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync(Api+"/stages/penguin_1/start",request)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync(path+"/result")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await other.PostAsJsonAsync(path+"/abandon",new{})).StatusCode);
        await f.Execute("UPDATE dungeon_battle SET realm_id='foreign-test' WHERE id=@id",("@id",id));
        Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync(path)).StatusCode);
        await f.Execute("UPDATE dungeon_battle SET realm_id=@realm WHERE id=@id",("@id",id));
        var command=Command(id,invitation.GetProperty("contentHash").GetString()!,invitation.GetProperty("opening").GetProperty("snapshot"));
        command["skillId"]="not_owned_skill";
        var rejected=await SocialFixture.Post(client,path+"/commands",command);
        Assert.NotEqual((int)BattleCommandStatus.Accepted,rejected.GetProperty("status").GetInt32());
        Assert.Equal(0,await f.Count("SELECT COUNT(*) FROM dungeon_command WHERE battle_id=@id",("@id",id)));
        Assert.Equal(HttpStatusCode.MethodNotAllowed,(await client.PostAsJsonAsync(path+"/result",new{won=true,quantity=999999})).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await client.PostAsJsonAsync(path+"/abandon",new{})).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await client.PostAsJsonAsync(path+"/abandon",new{})).StatusCode);
        Assert.Equal(gold,await f.Balance(owner,"gold"));
        Assert.Equal(0,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='dungeon.reward' AND subject_id=@id",("@id",id)));
        Assert.Equal(1,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='dungeon.abandon' AND subject_id=@id",("@id",id)));
        Assert.True((await SocialFixture.Get(client,path+"/result")).GetProperty("abandoned").GetBoolean());
    }

    // 无参数。返回 Task，验证奖励溢出时结算与审计一并回滚，并可重试原请求。
    [MySqlFact]
    public async Task TerminalRewardOverflowRollsBackCommandOutcomeAndAuditThenRetriesOriginalInput()
    {
        await using var f=await Fixture.Create();var (client,owner,heroes)=await f.Player();using var account=client;
        await f.Execute("INSERT INTO inventory_artifact_material(player_id,realm_id,material_id,balance) VALUES(@player,@realm,'gold',1000000000) ON DUPLICATE KEY UPDATE balance=1000000000",("@player",owner));
        var invite=await SocialFixture.Post(client,Api+"/stages/gold_1/start",new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});
        string id=invite.GetProperty("roomId").GetString()!,path=Api+"/battles/"+id;
        var snapshot=invite.GetProperty("opening").GetProperty("snapshot");
        JsonObject? failed=null;
        for(int turn=0;turn<80;turn++)
        {
            var command=Command(id,invite.GetProperty("contentHash").GetString()!,snapshot);
            long commands=await f.Count("SELECT COUNT(*) FROM dungeon_command WHERE battle_id=@id",("@id",id));
            using var response=await client.PostAsJsonAsync(path+"/commands",command);
            if(response.StatusCode==HttpStatusCode.Conflict)
            {
                Assert.Equal("resource_overflow",(await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());failed=command;
                Assert.Equal(commands,await f.Count("SELECT COUNT(*) FROM dungeon_command WHERE battle_id=@id",("@id",id)));
                await AssertNoReplay(f,id);
                Assert.Equal(0,await f.Count("SELECT outcome FROM dungeon_battle WHERE id=@id",("@id",id)));break;
            }
            Assert.Equal(HttpStatusCode.OK,response.StatusCode);
            snapshot=(await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("snapshot");
        }
        Assert.NotNull(failed);
        Assert.Equal(0,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation IN ('dungeon.finish','dungeon.reward') AND subject_id=@id",("@id",id)));
        await f.Execute("UPDATE inventory_artifact_material SET balance=0 WHERE player_id=@player AND realm_id=@realm AND material_id='gold'",("@player",owner));
        var final=await SocialFixture.Post(client,path+"/commands",failed);
        Assert.Equal((int)BattleOutcome.AllyVictory,final.GetProperty("snapshot").GetProperty("outcome").GetInt32());
        Assert.Equal(10000,await f.Balance(owner,"gold"));
    }

    private static async Task AssertNoReplay(Fixture f,string id)
    {
        Assert.Equal(0,await f.Count("SELECT COUNT(*) FROM battle_record WHERE source_id=@id",("@id",id)));
        Assert.Equal(0,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation LIKE 'battle.record.%' AND subject_id=@id",("@id",id)));
    }

    [MySqlFact]
    public async Task FrozenPresentationIsCheckedWithoutPublishingDungeonHistory()
    {
        await using var f=await Fixture.Create();var (client,_,heroes)=await f.Player();using var account=client;
        var request=new{requestId=SocialFixture.Id(),heroInstanceIds=heroes};
        var invite=await SocialFixture.Post(client,Api+"/stages/gold_1/start",request);
        string id=invite.GetProperty("roomId").GetString()!,path=Api+"/battles/"+id;
        await AssertNoReplay(f,id);
        Assert.Equal(PresentationFixture.Archive,await f.Text("SELECT frozen->>'$.presentationArchiveId' FROM dungeon_battle WHERE id=@id",("@id",id)));
        var command=Command(id,invite.GetProperty("contentHash").GetString()!,invite.GetProperty("opening").GetProperty("snapshot"));
        await f.Execute("UPDATE dungeon_battle SET frozen=JSON_SET(frozen,'$.presentationArchiveId',@other) WHERE id=@id",("@id",id),("@other",new string('b',32)));
        using var retry=await client.PostAsJsonAsync(Api+"/stages/gold_1/start",request);
        using var read=await client.GetAsync(path);
        using var submit=await client.PostAsJsonAsync(path+"/commands",command);
        foreach(var failed in new[]{retry,read,submit})
        {
            Assert.Equal(HttpStatusCode.Conflict,failed.StatusCode);
            Assert.Equal("battle_presentation_changed",(await failed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }
        Assert.Equal(0,await f.Count("SELECT COUNT(*) FROM dungeon_command WHERE battle_id=@id",("@id",id)));
        // A pre-change battle does not carry a frozen presentation ID. Never relabel it with today's assets.
        await f.Execute("UPDATE dungeon_battle SET frozen=JSON_REMOVE(frozen,'$.presentationArchiveId') WHERE id=@id",("@id",id));
        using var old=await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Conflict,old.StatusCode);
        Assert.False((await SocialFixture.Get(client,path+"/result")).GetProperty("finished").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent,(await client.PostAsJsonAsync(path+"/abandon",new{})).StatusCode);
        await AssertNoReplay(f,id);
    }

    [MySqlFact]
    public async Task AbandonedBattleRemainsPrivateWithoutInventingAnEngineOutcome()
    {
        await using var f=await Fixture.Create();var (client,owner,heroes)=await f.Player();using var account=client;
        var invite=await SocialFixture.Post(client,Api+"/stages/gold_1/start",new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});
        string id=invite.GetProperty("roomId").GetString()!;
        var last=invite.GetProperty("opening").GetProperty("snapshot");
        Assert.Equal((int)BattleOutcome.InProgress,last.GetProperty("outcome").GetInt32());
        long gold=await f.Balance(owner,"gold");
        await AssertNoReplay(f,id);
        for(int retry=0;retry<2;retry++)
            Assert.Equal(HttpStatusCode.NoContent,(await client.PostAsJsonAsync(Api+"/battles/"+id+"/abandon",new{})).StatusCode);
        await f.Social.Factory.DisposeAsync();
        using var restarted=f.Social.Restart();using var second=restarted.CreateBattleClient();
        second.DefaultRequestHeaders.Authorization=client.DefaultRequestHeaders.Authorization;
        var result=await SocialFixture.Get(second,Api+"/battles/"+id+"/result");
        Assert.True(result.GetProperty("abandoned").GetBoolean());
        Assert.Equal((int)BattleOutcome.InProgress,result.GetProperty("outcome").GetInt32());
        await AssertNoReplay(f,id);
        Assert.Equal(gold,await f.Balance(owner,"gold"));
        Assert.Equal(0,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='dungeon.reward' AND subject_id=@id",("@id",id)));
        Assert.Equal(1,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='dungeon.abandon' AND subject_id=@id",("@id",id)));
    }

    // 无参数。返回 Task，验证波次间重启后不重复扣费、重播或提前发奖。
    [MySqlFact]
    public async Task IntermediateWaveSurvivesRestartWithoutReplayEarlyRewardOrSecondCharge()
    {
        await using var f=await Fixture.Create();await f.UseWaves();
        var (client,owner,heroes)=await f.Player();using var account=client;
        // The normal page read creates the rank-dependent initial energy row before a debit baseline exists.
        var summary=await SocialFixture.Get(client,Api);
        long energy=summary.GetProperty("energy").GetInt64(),gold=await f.Balance(owner,"gold");
        Assert.Equal(energy,await f.Balance(owner,"energy"));
        var request=new{requestId=SocialFixture.Id(),heroInstanceIds=heroes};
        var invite=await PostWithBody(client,Api+"/stages/gold_1/start",request);
        string id=invite.GetProperty("roomId").GetString()!,hash=invite.GetProperty("contentHash").GetString()!;
        string path=Api+"/battles/"+id;
        Assert.Equal(energy-8,await f.Balance(owner,"energy"));
        var opening=invite.GetProperty("opening").GetProperty("snapshot");
        Assert.Equal(1,opening.GetProperty("wave").GetProperty("index").GetInt32());
        var firstCommand=Command(id,hash,opening);
        var first=await SocialFixture.Post(client,path+"/commands",firstCommand);
        var current=first.GetProperty("snapshot");
        Assert.Equal(2,current.GetProperty("wave").GetProperty("index").GetInt32());
        Assert.Equal((int)BattleOutcome.InProgress,current.GetProperty("outcome").GetInt32());
        Assert.Contains(first.GetProperty("events").EnumerateArray(),e=>e.GetProperty("kind").GetInt32()==(int)BattleFlowEventKind.WaveStarted);
        Assert.DoesNotContain(first.GetProperty("events").EnumerateArray(),e=>e.GetProperty("kind").GetInt32()==(int)BattleFlowEventKind.BattleEnded);
        Assert.Equal(gold,await f.Balance(owner,"gold"));
        Assert.Equal(0,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='dungeon.reward' AND subject_id=@id",("@id",id)));
        Assert.False((await SocialFixture.Get(client,path+"/result")).GetProperty("finished").GetBoolean());
        await AssertNoReplay(f,id);
        await f.Execute("DELETE FROM dungeon_config WHERE realm_id=@realm");
        await using var restarted=f.Social.Restart();using var second=restarted.CreateBattleClient();
        second.DefaultRequestHeaders.Authorization=client.DefaultRequestHeaders.Authorization;
        var resumed=await SocialFixture.Get(second,path);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(current.GetRawText()),JsonNode.Parse(resumed.GetProperty("snapshot").GetRawText())));
        var repeated=await SocialFixture.Post(second,Api+"/stages/gold_1/start",request);
        Assert.Equal(id,repeated.GetProperty("roomId").GetString());
        Assert.Equal(energy-8,await f.Balance(owner,"energy"));
        var duplicate=await SocialFixture.Post(second,path+"/commands",firstCommand);
        Assert.Equal((int)BattleCommandStatus.Duplicate,duplicate.GetProperty("status").GetInt32());
        var last=await Win(second,id,hash,resumed.GetProperty("snapshot"));
        await SocialFixture.Post(second,path+"/commands",last);
        Assert.Equal(gold+10000,await f.Balance(owner,"gold"));
        Assert.Equal(energy-8,await f.Balance(owner,"energy"));
        Assert.Equal(1,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='dungeon.reward' AND subject_id=@id",("@id",id)));
        var end=(await SocialFixture.Get(second,path)).GetProperty("snapshot");
        Assert.Equal(2,end.GetProperty("wave").GetProperty("index").GetInt32());
        Assert.Equal((int)BattleOutcome.AllyVictory,end.GetProperty("outcome").GetInt32());
        await AssertNoReplay(f,id);
        Assert.Equal(1,await f.Count("SELECT COUNT(*) FROM dungeon_battle WHERE id=@id",("@id",id)));
    }

    [MySqlFact]
    public async Task AbandoningInTheSecondWaveKeepsPrivateCommandsAndNeverAwardsLoot()
    {
        await using var f=await Fixture.Create();await f.UseWaves();
        var (client,owner,heroes)=await f.Player();using var account=client;
        long gold=await f.Balance(owner,"gold");
        var invite=await PostWithBody(client,Api+"/stages/gold_1/start",new{requestId=SocialFixture.Id(),heroInstanceIds=heroes});
        string id=invite.GetProperty("roomId").GetString()!,path=Api+"/battles/"+id;
        var first=await SocialFixture.Post(client,path+"/commands",Command(id,invite.GetProperty("contentHash").GetString()!,invite.GetProperty("opening").GetProperty("snapshot")));
        Assert.Equal(2,first.GetProperty("snapshot").GetProperty("wave").GetProperty("index").GetInt32());
        for(int n=0;n<2;n++)Assert.Equal(HttpStatusCode.NoContent,(await client.PostAsJsonAsync(path+"/abandon",new{})).StatusCode);
        await AssertNoReplay(f,id);
        Assert.Equal(1,await f.Count("SELECT COUNT(*) FROM dungeon_command WHERE battle_id=@id",("@id",id)));
        var result=await SocialFixture.Get(client,path+"/result");
        Assert.True(result.GetProperty("abandoned").GetBoolean());
        Assert.Equal((int)BattleOutcome.InProgress,result.GetProperty("outcome").GetInt32());
        Assert.Equal(gold,await f.Balance(owner,"gold"));
        Assert.Equal(0,await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='dungeon.reward' AND subject_id=@id",("@id",id)));
    }

    private static JsonObject Command(string id,string hash,JsonElement snapshot)
    {
        string actor=snapshot.GetProperty("currentActorId").GetString()!;
        var units=snapshot.GetProperty("units").EnumerateArray().ToArray();
        var own=units.Single(u=>u.GetProperty("instanceId").GetString()==actor);
        var target=units.First(u=>u.GetProperty("slot").GetProperty("side").GetInt32()==(int)BattleSide.Enemy && u.GetProperty("isAlive").GetBoolean());
        return new(){["battleId"]=id,["rulesVersion"]=BattlePreviewFactory.RulesVersion,["sequence"]=snapshot.GetProperty("lastCommandSequence").GetUInt64()+1,
            ["commandId"]=SocialFixture.Id(),["actorId"]=actor,["skillId"]=own.GetProperty("form").GetProperty("skillIds")[0].GetString(),
            ["targetId"]=target.GetProperty("instanceId").GetString(),["contentHash"]=hash,["useSoulBurn"]=false};
    }

    private static async Task<JsonObject> Win(HttpClient client,string id,string hash,JsonElement snapshot)
    {
        Assert.Equal((int)BattleOutcome.InProgress,snapshot.GetProperty("outcome").GetInt32());
        for(int n=0;n<80;n++)
        {
            var command=Command(id,hash,snapshot);var reply=await SocialFixture.Post(client,Api+"/battles/"+id+"/commands",command);
            Assert.Equal((int)BattleCommandStatus.Accepted,reply.GetProperty("status").GetInt32());snapshot=reply.GetProperty("snapshot");
            if(snapshot.GetProperty("outcome").GetInt32()==(int)BattleOutcome.AllyVictory)return command;
            Assert.Equal((int)BattleOutcome.InProgress,snapshot.GetProperty("outcome").GetInt32());
        }
        throw new InvalidOperationException("Real legal starter commands did not finish the configured encounter.");
    }

    private static async Task<JsonElement> PostWithBody(HttpClient client,string path,object body)
    {
        using var response=await client.PostAsJsonAsync(path,body);
        string json=await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode==HttpStatusCode.OK,
            $"POST {path}: expected 200, actual {(int)response.StatusCode}. Response body: {json}");
        using var document=JsonDocument.Parse(json);return document.RootElement.Clone();
    }

    private sealed class Fixture : IAsyncDisposable
    {
        internal SocialFixture Social {get;private init;}=null!;
        internal MySqlConnection Db {get;private init;}=null!;
        internal string Catalog {get;private init;}="";
        private (ulong Revision,string Catalog,string Enemies,string Monsters)? saved;
        internal static async Task<Fixture> Create()
        {
            var social=await SocialFixture.Create();var db=new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));await db.OpenAsync();
            var f=new Fixture{Social=social,Db=db,Catalog=Source("Catalog.json")};
            using(var read=new MySqlCommand("SELECT revision,catalog,enemies,monsters FROM dungeon_config WHERE realm_id=@realm",db))
            {
                read.Parameters.AddWithValue("@realm",Realm);await using var row=await read.ExecuteReaderAsync();
                if(await row.ReadAsync())f.saved=(row.GetUInt64(0),row.GetString(1),row.GetString(2),row.GetString(3));
            }
            await f.Execute("INSERT INTO dungeon_config(realm_id,revision,catalog,enemies,monsters) VALUES(@realm,1,@catalog,@enemies,@monsters) ON DUPLICATE KEY UPDATE revision=revision+1,catalog=@catalog,enemies=@enemies,monsters=@monsters",
                ("@catalog",f.Catalog),("@enemies",FixtureEnemies(f.Catalog,false)),("@monsters",FixtureMonsters()));
            return f;
        }
        // Explicit isolation data, not the product encounter table. Product NPC identity and wave
        // composition are covered by the source-catalog contracts, while these tests own HP/turn timing.
        private static string FixtureEnemies(string catalog,bool waves)
        {
            var source=JsonNode.Parse(catalog)!;
            var references=source["stages"]!.AsArray().Select(s=>s!["enemyRef"]!.GetValue<string>()).Distinct().ToArray();
            object Unit(int slot,string template)=>new{slot,definitionRef="fixture_slime",templateRef=template};
            object[] forms=references.Select(id=>waves
                ? (object)new{id,waves=new[]{new{id="guards",isBoss=false,units=new[]{Unit(1,"normal")}},new{id="boss",isBoss=true,units=new[]{Unit(1,"boss")}}}}
                : new{id,units=new[]{Unit(1,"normal"),Unit(2,"boss"),Unit(3,"normal")}}).ToArray();
            object Stats(int health)=>new{attack=1,maxHealth=health,defense=0,speed=1,critChanceBp=0,critDamageBp=15000,effectivenessBp=0,effectResistanceBp=0};
            return JsonSerializer.Serialize(new{schema=waves?2:1,
                definitions=new[]{new{id="fixture_slime",definitionId="preview.slime",nameKey="battle.preview.slime",formId="preview",presentationId="slime",element="Dark",skillIds=new[]{BattlePreviewFactory.SlimeSkillId}}},
                templates=new[]{new{id="normal",level=1,rank="Normal",stats=Stats(waves?1:180)},new{id="boss",level=1,rank="Boss",stats=Stats(waves?1:480)}},
                formations=forms});
        }
        internal Task<int> UseWaves()
        {
            var catalog=JsonNode.Parse(Catalog)!;
            // Keep the fixture within the real positive-XP contract, below the first rank threshold.
            // This test measures the debit itself; rank-up energy credit is covered independently.
            catalog["stages"]!.AsArray().Single(s=>s!["id"]!.GetValue<string>()=="gold_1")!["accountExperience"]=1;
            return Execute("UPDATE dungeon_config SET enemies=@enemies,catalog=@catalog,revision=revision+1 WHERE realm_id=@realm",
                ("@enemies",FixtureEnemies(Catalog,true)),("@catalog",catalog.ToJsonString()));
        }
        private static string FixtureMonsters()=>JsonSerializer.Serialize(new
        {
            schemaVersion=1,
            definitions=new[]{new{id="test.registered",nameKey="test.registered.name",formId="ordinary",presentationId="test-body",element="Dark",skillIds=new[]{"test.registered.s1"}}},
            skills=new[]{new{id="test.registered.s1",heroId="test.registered",slot=1,target="one_enemy",cooldownTurns=0,attackRateBp=10000,powerBp=10000}},
            effects=new[]{new{skillId="test.registered.s1",order=1,phase="impact",operation="damage",recipient="targets",status="none",chanceBp=10000}},summons=Array.Empty<object>()
        });
        internal async Task<(HttpClient Client,string Owner,string[] Heroes)> Player()
        {
            var (client,owner)=await Social.Guest();
            var ids=InventoryTests.AssertStarters(await InventoryTests.Read(client,default));
            await Execute("UPDATE inventory_hero SET level=60,stars=6 WHERE player_id=@player AND realm_id=@realm",("@player",owner));
            return(client,owner,ids);
        }
        internal async Task<int> Execute(string sql,params (string,object)[] args)
        {using var q=Query(sql,args);return await q.ExecuteNonQueryAsync();}
        internal async Task<long> Count(string sql,params (string,object)[] args)
        {using var q=Query(sql,args);return Convert.ToInt64(await q.ExecuteScalarAsync());}
        internal async Task<string> Text(string sql,params (string,object)[] args)
        {using var q=Query(sql,args);return (string)(await q.ExecuteScalarAsync()??throw new InvalidOperationException("Scalar text is missing."));}
        internal Task<long> Balance(string owner,string material)=>Count("SELECT COALESCE((SELECT balance FROM inventory_artifact_material WHERE player_id=@player AND realm_id=@realm AND material_id=@material),0)",("@player",owner),("@material",material));
        private MySqlCommand Query(string sql,(string,object)[] args)
        {var q=new MySqlCommand(sql,Db);q.Parameters.AddWithValue("@realm",Realm);foreach(var (key,value) in args)q.Parameters.AddWithValue(key,value);return q;}
        internal static string Source(string file)
        {
            var folder=new DirectoryInfo(AppContext.BaseDirectory);
            while(folder!=null && !Directory.Exists(Path.Combine(folder.FullName,"Config","Dungeons")))folder=folder.Parent;
            return File.ReadAllText(Path.Combine(folder?.FullName??throw new InvalidOperationException("Repository source missing."),"Config","Dungeons",file));
        }
        public async ValueTask DisposeAsync()
        {
            try
            {
                if(saved is {} old)await Execute("INSERT INTO dungeon_config(realm_id,revision,catalog,enemies,monsters) VALUES(@realm,@revision,@catalog,@enemies,@monsters) ON DUPLICATE KEY UPDATE revision=@revision,catalog=@catalog,enemies=@enemies,monsters=@monsters",("@revision",old.Revision),("@catalog",old.Catalog),("@enemies",old.Enemies),("@monsters",old.Monsters));
                else await Execute("DELETE FROM dungeon_config WHERE realm_id=@realm");
            }
            finally {await Db.DisposeAsync();await Social.DisposeAsync();}
        }
    }
}

[CollectionDefinition("Dungeon configuration",DisableParallelization=true)]
public sealed class DungeonConfigCollection;
