using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Dungeons;
using Xunit;

public sealed partial class DungeonHttpTests
{
    /// <summary>无参数，返回 void。核对八档金币、神器专用材料、独立关卡编号及奖励类型白名单。</summary>
    [Fact]
    public void ArtifactTrialAndDoubleGoldUseSeparateRewardFamilies()
    {
        var raw = JsonNode.Parse(Fixture.Source("Catalog.json"))!;
        var catalog = DungeonCatalog.Parse(raw.ToJsonString());
        var gold = catalog.Stages.Where(s => s.TypeId == "gold");
        Assert.Equal([6000, 10000, 16000, 24000, 36000, 52000, 72000, 96000],
            gold.Select(s => Assert.Single(s.FixedRewards).Quantity));
        var stages = catalog.Stages.Where(s => s.TypeId == "artifact_stone").ToArray();
        Assert.Equal([1, 1, 10, 20, 30, 40, 50, 60], stages.Select(s => s.UnlockRank));
        Assert.All(stages, s =>
        {
            Assert.Equal(s.Id, s.EnemyRef);
            Assert.Equal(8, s.EnergyCost);
            Assert.Null(s.EquipmentDropTableId);
        });
        var xp = new Dictionary<string, int> { ["lesserCharm"] = 1800, ["greaterCharm"] = 5400, ["epicCharm"] = 16200 };
        Assert.Equal([1800, 3600, 5400, 7200, 9000, 10800, 14400, 18000],
            stages.Select(s => s.FixedRewards.Sum(r => xp[r.Id] * r.Quantity)));
        var material = raw["stages"]!.AsArray().Single(s => (string?)s!["id"] == "artifact_stone_starter")!;
        foreach (var wrong in new[] { "ma_est2e", "ma_est2j", "gold", "lessercharm" })
        {
            material["fixedRewards"]![0]!["id"] = wrong;
            Assert.Throws<InvalidDataException>(() => DungeonCatalog.Parse(raw.ToJsonString()));
        }
    }

    /// <summary>无参数，返回 Task。迁移一次性切换倍率，原有自调金币按原值加倍，其他配置、顺序和已结算回执不改动。</summary>
    [MySqlFact]
    public async Task ArtifactTrialMigrationAppendsOnceAndRecordsTheGoldCutover()
    {
        await using var f = await Fixture.Create();
        var old = BeforeArtifactCatalog(f.Catalog);
        var gold = old["stages"]!.AsArray().Single(s => (string?)s!["id"] == "gold_20")!;
        gold["fixedRewards"]![0]!["quantity"] = 15200;
        gold["energyCost"] = 13;
        var lifted = gold.DeepClone();
        old["stages"]!.AsArray().Remove(gold);
        old["stages"]!.AsArray().Insert(0, lifted);
        var oldEnemies = BeforeArtifactTrial();
        oldEnemies["templates"]![0]!["stats"]!["defense"] = 211;
        const string revision = "SELECT revision FROM dungeon_config WHERE realm_id=@realm";
        const string cut = "SELECT first_double_revision FROM dungeon_gold_rollout WHERE realm_id=@realm";
        long live = await f.Count(cut);
        string ids = await f.Text("SELECT CAST(stage_ids AS CHAR) FROM dungeon_gold_rollout WHERE realm_id=@realm");
        long first = await f.Count(revision) + 1;
        try
        {
            await f.Execute("UPDATE dungeon_config SET catalog=@catalog,enemies=@enemies WHERE realm_id=@realm",
                ("@catalog", old.ToJsonString()), ("@enemies", oldEnemies.ToJsonString()));
            await f.Execute("UPDATE dungeon_gold_rollout SET first_double_revision=0,stage_ids=JSON_ARRAY() WHERE realm_id=@realm");
            for (int pass = 0; pass < 2; pass++)
            {
                await f.Execute(DungeonMigration("105ArtifactGold"));
                Assert.Equal(first, await f.Count(cut));
                Assert.Equal(first, await f.Count(revision));
                var table = JsonNode.Parse(await f.Text("SELECT CAST(catalog AS CHAR) FROM dungeon_config WHERE realm_id=@realm"))!;
                var result = DungeonCatalog.Parse(table.ToJsonString());
                Assert.Equal(64, result.Stages.Length);
                Assert.Equal("gold_20", (string?)table["stages"]![0]!["id"]);
                Assert.Equal(30400, Assert.Single(result.Stage("gold_20").FixedRewards).Quantity);
                Assert.Equal(13, result.Stage("gold_20").EnergyCost);
                Assert.Equal(96000, Assert.Single(result.Stage("gold_60").FixedRewards).Quantity);
                var enemy = JsonNode.Parse(await f.Text("SELECT CAST(enemies AS CHAR) FROM dungeon_config WHERE realm_id=@realm"))!;
                Assert.Equal(116, enemy["templates"]!.AsArray().Count);
                Assert.Equal(211, (int)enemy["templates"]![0]!["stats"]!["defense"]!);
                Assert.Equal(64, enemy["formations"]!.AsArray().Count);
                Assert.Equal(8, result.Stages.Count(s => s.TypeId == "artifact_stone"));
            }
        }
        finally
        {
            await f.Execute("UPDATE dungeon_gold_rollout SET first_double_revision=@live,stage_ids=@ids WHERE realm_id=@realm", ("@live", live), ("@ids", ids));
        }
    }

    /// <summary>无参数，返回 Task。以新账号获胜并连续扫荡，确认同一奖励只到账一次且不占用装备格。</summary>
    [MySqlFact]
    public async Task ArtifactTrialChargesEnergyAndDeliversCharmOnceForVictoryAndSweep()
    {
        await using var f = await Fixture.Create();
        await f.Execute("UPDATE dungeon_config SET enemies=@enemies,monsters=@monsters WHERE realm_id=@realm",
            ("@enemies", Fixture.Source("Enemies.json")), ("@monsters", DungeonSummons().ToJsonString()));
        var (client, owner) = await f.Social.Guest();
        using var account = client;
        var heroes = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        const string stage = "artifact_stone_starter";
        const string path = Api + "/stages/" + stage + "/sweep";
        var page = await SocialFixture.Get(client, Api);
        var input = new { requestId = SocialFixture.Id(), revision = page.GetProperty("revision").GetUInt64(), count = 2 };
        await RejectSweep(client, path, input, "dungeon_sweep_locked");
        var before = await f.Balance(owner, "lesserCharm");
        var armor = await f.Balance(owner, "ma_est2e");
        var gold = await f.Balance(owner, "gold");
        await SweepAttempt(client, heroes, stage);
        Assert.Equal(before + 1, await f.Balance(owner, "lesserCharm"));
        var energy = await f.Balance(owner, "energy");
        var result = await PostWithBody(client, path, input);
        Assert.True(JsonElement.DeepEquals(result, await PostWithBody(client, path, input)));
        var loot = result.GetProperty("rewards");
        var reward = Assert.Single(loot.GetProperty("materials").EnumerateArray());
        Assert.Equal("lesserCharm", reward.GetProperty("id").GetString());
        Assert.Equal(2, reward.GetProperty("quantity").GetInt32());
        Assert.Empty(loot.GetProperty("equipment").EnumerateArray());
        Assert.Equal(before + 3, await f.Balance(owner, "lesserCharm"));
        Assert.Equal(armor, await f.Balance(owner, "ma_est2e"));
        Assert.Equal(gold, await f.Balance(owner, "gold"));
        Assert.Equal(16, result.GetProperty("energyCost").GetInt32());
        var credit = result.GetProperty("rankUp").GetProperty("energyCredit").GetInt32();
        Assert.Equal(75, credit);
        Assert.Equal(energy - 16 + credit, result.GetProperty("energy").GetInt64());
        Assert.Equal(energy - 16 + credit, await f.Balance(owner, "energy"));
    }

    /// <summary>无参数，返回 Task。最高难度两次材料本加五次金币本，从空背包把零破五星神器升至 +15。</summary>
    [MySqlFact]
    public async Task ArtifactTrialAndGoldAtRankSixtyFundLevelFifteenFromActualReceipts()
    {
        await using var f = await Fixture.Create();
        var (client, owner, heroes) = await f.Player();
        using var account = client;
        const string artifacts = "/api/inventory/artifacts";
        await SocialFixture.Get(client, artifacts);
        string template = AstralOath.Server.Battle.ArtifactCatalogReader.Load().Templates.First(x => x.CanUseBottle).Id;
        string id = SocialFixture.Id();
        await f.Execute("""
            INSERT INTO inventory_artifact(instance_id,player_id,realm_id,template_id,experience,limit_breaks,source)
                VALUES(@id,@player,@realm,@template,0,0,'test');
            INSERT INTO player_rank_progress(player_id,realm_id,experience)
                SELECT @player,@realm,experience FROM player_rank_level_config WHERE `rank`=60
                ON DUPLICATE KEY UPDATE experience=(SELECT experience FROM player_rank_level_config WHERE `rank`=60);
            UPDATE inventory_artifact_material SET balance=0 WHERE player_id=@player AND realm_id=@realm
                AND material_id IN ('gold','lesserCharm','epicCharm')
            """, ("@id", id), ("@player", owner), ("@template", template));
        var page = await SocialFixture.Get(client, Api);
        var energy = page.GetProperty("energy").GetInt64();
        foreach (var (stage, count) in new[] { ("artifact_stone_60", 1), ("gold_60", 4) })
        {
            await SweepAttempt(client, heroes, stage);
            await PostWithBody(client, Api + "/stages/" + stage + "/sweep", new {
                requestId = SocialFixture.Id(), revision = page.GetProperty("revision").GetUInt64(), count });
        }
        Assert.Equal(energy - 56, await f.Balance(owner, "energy"));
        Assert.Equal(480000, await f.Balance(owner, "gold"));
        Assert.Equal(2, await f.Balance(owner, "lesserCharm"));
        Assert.Equal(2, await f.Balance(owner, "epicCharm"));
        var enhance = new { requestId = SocialFixture.Id(), materials = new[] {
            new { kind = "lesserCharm", quantity = 2 }, new { kind = "epicCharm", quantity = 2 } } };
        var result = await PostWithBody(client, artifacts + "/" + id + "/enhance", enhance);
        var item = Assert.Single(result.GetProperty("artifacts").EnumerateArray(), x => x.GetProperty("instanceId").GetString() == id);
        Assert.Equal(15, item.GetProperty("level").GetInt32());
        Assert.Equal(36000, item.GetProperty("experience").GetInt32());
        Assert.Equal(84000, await f.Balance(owner, "gold"));
        Assert.Equal(0, await f.Balance(owner, "lesserCharm"));
        Assert.Equal(0, await f.Balance(owner, "epicCharm"));
    }
}
