using System.Net;
using System.Net.Http.Json;
using MySqlConnector;
using Xunit;

public sealed class HeroGrowthTests
{
    [MySqlFact]
    public async Task CraftShellHasItsOwnConfiguredTypeAndNoStartingBalance()
    {
        await using var fixture = await SocialFixture.Create();
        var (client, _) = await fixture.Guest();
        using var player = client;
        var items = (await SocialFixture.Get(player, "/api/inventory/growth")).GetProperty("items");
        var shell = Assert.Single(items.EnumerateArray(), item => item.GetProperty("itemId").GetString() == "ma_que006");
        Assert.Equal("craft", shell.GetProperty("subcategory").GetString());
        Assert.Equal("外壳", shell.GetProperty("typeLabel").GetString());
        Assert.Equal("ma_que006", shell.GetProperty("icon").GetString());
        Assert.Equal(0, shell.GetProperty("quantity").GetInt32());
    }

    [MySqlFact]
    public async Task GrowthBagListsPenguinsAndBloomsFromHighestGradeFirst()
    {
        await using var fixture = await SocialFixture.Create();
        var (client, _) = await fixture.Guest();
        using var player = client;
        var bag = await SocialFixture.Get(player, "/api/inventory/growth");
        var values = bag.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("itemId").GetString()).ToList();
        string[] expected = ["ma_m8031", "ma_m8021", "ma_m8011", "ma_elemental_3", "ma_elemental_2", "ma_elemental_1"];
        Assert.Equal(expected, values.Where(id => expected.Contains(id)));
    }

    [MySqlFact]
    public async Task GrowthIsOwnedPricedByTheServerAndDebitedOnce()
    {
        await using var f = await SocialFixture.Create();
        var (account, playerId) = await f.Guest();
        var (stranger, _) = await f.Guest();
        using var player = account;
        using var other = stranger;
        var ids = InventoryTests.AssertStarters(await InventoryTests.Read(player, default));
        string path = "/api/inventory/heroes/" + ids[0] + "/growth";
        var before = await SocialFixture.Get(player, path);
        Assert.Equal(3, before.GetProperty("stars").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(path)).StatusCode);
        const string potion = "ma_gradejump_1";
        var request = new { requestId = SocialFixture.Id(), action = "ascend", itemId = potion, quantity = 1 };
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsJsonAsync(path, request)).StatusCode);
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var add = new MySqlCommand("""
            INSERT INTO inventory_artifact_material(player_id,realm_id,material_id,balance)
            SELECT player_id,realm_id,@item,1 FROM inventory_hero WHERE instance_id=@hero
            ON DUPLICATE KEY UPDATE balance=1;
            """, db);
        add.Parameters.AddWithValue("@item", potion);
        add.Parameters.AddWithValue("@hero", ids[0]);
        await add.ExecuteNonQueryAsync();
        var replies = await Task.WhenAll(SocialFixture.Post(player, path, request), SocialFixture.Post(player, path, request));
        Assert.All(replies, r => Assert.Equal(6, r.GetProperty("stars").GetInt32()));
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='ma_gradejump_1' AND delta=-1", playerId));
        Assert.Equal(1, replies[0].GetProperty("level").GetInt32());
    }
    [MySqlFact]
    public async Task FeedingPromotionAwakeningAndSkillsChangeOnlyTheSelectedInstance()
    {
        await using var f = await SocialFixture.Create();
        var (client, playerId) = await f.Guest();
        using var player = client;
        var ids = InventoryTests.AssertStarters(await InventoryTests.Read(player, default));
        string path = "/api/inventory/heroes/" + ids[0] + "/growth";
        var before = await SocialFixture.Get(player, path);
        var items = before.GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("itemId").GetString()!);
        Assert.Equal(3, items.Values.Count(i => i.GetProperty("action").GetString() == "level"));
        Assert.Equal(3, items.Values.Count(i => i.GetProperty("action").GetString() == "promote"));
        Assert.Equal(6, before.GetProperty("awakeningSteps").GetArrayLength());
        Assert.Contains(before.GetProperty("awakeningSteps").EnumerateArray(), step =>
            step.GetProperty("rank").GetInt32() == 3 && !string.IsNullOrEmpty(step.GetProperty("skillId").GetString()));
        var promotion = before.GetProperty("promotion");
        async Task Grant(string key, int value) => await SocialFixture.Post(player, "/api/development/gm/actions",
            new { requestId = SocialFixture.Id(), action = "set", key, value });
        const string penguin = "ma_m8011", awaken = "ma_awakenjump_1", ascend = "ma_gradejump_1", mola = "ma_moragora1";
        await Grant("gold", 1000000);
        await Grant(penguin, 100);
        await Grant(promotion.GetProperty("itemId").GetString()!, promotion.GetProperty("quantity").GetInt32());
        await Grant(awaken, 1);
        await Grant(ascend, 1);
        await Grant(mola, 100);
        object action(string kind, string? item = null) => new { requestId = SocialFixture.Id(), action = kind, itemId = item, quantity = 1 };
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsJsonAsync(path,action("promote"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsJsonAsync(path,action("awaken", awaken))).StatusCode);
        int cap = before.GetProperty("levelCap").GetInt32();
        int xpToCap = before.GetProperty("levels").EnumerateArray().Where(l => l.GetProperty("level").GetInt32() < cap)
            .Sum(l => l.GetProperty("xp").GetInt32());
        int value = items[penguin].GetProperty("value").GetInt32();
        int quantity = (xpToCap + value - 1) / value;
        var maxLevel = await SocialFixture.Post(player,path,new { requestId = SocialFixture.Id(), action = "level",
            materials = new[] { new { itemId = penguin, quantity } } });
        Assert.Equal(cap, maxLevel.GetProperty("level").GetInt32());
        Assert.Equal(0, maxLevel.GetProperty("xp").GetInt32());
        Assert.Equal(1000000 - quantity * items[penguin].GetProperty("gold").GetInt32(), maxLevel.GetProperty("gold").GetInt32());
        var promoted = await SocialFixture.Post(player,path,action("promote"));
        Assert.Equal(4, promoted.GetProperty("stars").GetInt32());
        Assert.Equal(cap, promoted.GetProperty("level").GetInt32());
        Assert.Equal(maxLevel.GetProperty("gold").GetInt32() - promotion.GetProperty("gold").GetInt32(), promoted.GetProperty("gold").GetInt32());
        var ascended = await SocialFixture.Post(player,path,action("ascend",ascend));
        Assert.Equal(6, ascended.GetProperty("stars").GetInt32());
        var awakened = await SocialFixture.Post(player,path,action("awaken",awaken));
        Assert.Equal(6, awakened.GetProperty("awakenings").GetInt32());
        var skill = awakened.GetProperty("skills")[0];
        Assert.True(skill.GetProperty("steps").GetArrayLength() > 0);
        var enhanced = await SocialFixture.Post(player,path,new { requestId=SocialFixture.Id(),action="skill",
            skillId=skill.GetProperty("skillId").GetString() });
        Assert.Equal(1, enhanced.GetProperty("skills")[0].GetProperty("rank").GetInt32());
        Assert.Equal(awakened.GetProperty("gold").GetInt32()-skill.GetProperty("gold").GetInt32(),enhanced.GetProperty("gold").GetInt32());
        Assert.Equal(100-skill.GetProperty("mola").GetInt32(),enhanced.GetProperty("items").EnumerateArray()
            .Single(i=>i.GetProperty("itemId").GetString()==mola).GetProperty("quantity").GetInt32());
        var unchanged = await SocialFixture.Get(player,"/api/inventory/heroes/"+ids[1]+"/growth");
        Assert.Equal(1, unchanged.GetProperty("level").GetInt32());
        Assert.Equal(0, unchanged.GetProperty("awakenings").GetInt32());
        var battle = await SocialFixture.Post(player,"/api/arena/tower/stages/1/challenge",
            new { requestId=SocialFixture.Id(),heroInstanceIds=new[]{ids[0]} });
        var actor = battle.GetProperty("opening").GetProperty("snapshot").GetProperty("units").EnumerateArray()
            .Single(u=>u.GetProperty("slot").GetProperty("side").GetInt32()==0);
        var shared = AstralOath.Server.Battle.ArenaBattleCatalog.ReadEmbeddedCatalog().Item1;
        var rows = shared.heroes.Single(h => h.id == "c1001");
        var preset = shared.growthPresets.Single(p => p.id == rows.growthPresetId);
        var growth = new AstralOath.Shared.Battle.HeroGrowthPreset(preset.id, preset.nativeStars, preset.attackCoefficientMilli,
            preset.healthCoefficientMilli, preset.defenseCoefficientMilli, preset.speedMilli);
        var steps = shared.awakeningSteps.Where(s => s.heroId == rows.id).OrderBy(s => s.rank)
            .Select(s => new AstralOath.Shared.Battle.HeroAwakeningStep(s.rank,s.attackFlat,s.healthFlat,s.attackPercentBp,s.healthPercentBp,
                s.defensePercentBp,s.speedFlat,s.critChanceBp,s.critDamageBp,s.effectivenessBp,s.effectResistanceBp)).ToArray();
        var stats = AstralOath.Shared.Battle.HeroStatCalculator.Calculate(growth,cap,6,6,steps);
        Assert.Equal(stats.MaxHealth,actor.GetProperty("stats").GetProperty("maxHealth").GetInt32());
        Assert.Equal(stats.Attack,actor.GetProperty("stats").GetProperty("attack").GetInt32());
        await using var frozenDb = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await frozenDb.OpenAsync();
        using var read = new MySqlCommand("SELECT allies FROM arena_tower_battle WHERE id=@id AND player_id=@p",frozenDb);
        read.Parameters.AddWithValue("@id",battle.GetProperty("roomId").GetString());
        read.Parameters.AddWithValue("@p",playerId);
        using var frozen = System.Text.Json.JsonDocument.Parse((string)(await read.ExecuteScalarAsync())!);
        Assert.Equal(1,frozen.RootElement[0].GetProperty("skillRanks").GetProperty(skill.GetProperty("skillId").GetString()!).GetInt32());
        Assert.Equal(cap, actor.GetProperty("level").GetInt32());
    }

    [MySqlFact]
    public async Task ChangesToAnItemRowApplyToAnExistingAccountWithoutRestart()
    {
        await using var f = await SocialFixture.Create();
        var (client, _) = await f.Guest();
        using var player = client;
        string id = "qa_" + SocialFixture.Id()[..18];
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        async Task Run(string sql)
        {
            using var q = new MySqlCommand(sql, db);
            q.Parameters.AddWithValue("@id", id);
            await q.ExecuteNonQueryAsync();
        }
        await Run("""
            INSERT INTO hero_growth_item_config(item_id,category,action_id,display_name,description,icon,rarity,effect_value,gold_cost,sort_order)
            VALUES(@id,'material','level','QA','QA','icon_ma_m8011',2,150,12,999)
            """);
        try
        {
            string hero = InventoryTests.AssertStarters(await InventoryTests.Read(player,default))[0];
            string path = "/api/inventory/heroes/"+hero+"/growth";
            var initial = await SocialFixture.Get(player,path);
            int threshold = initial.GetProperty("levels")[0].GetProperty("xp").GetInt32();
            var item = initial.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("itemId").GetString()==id);
            Assert.Equal(12,item.GetProperty("gold").GetInt32());
            await SocialFixture.Post(player,"/api/development/gm/actions",new {requestId=SocialFixture.Id(),action="set",key=id,value=1});
            await Run("UPDATE hero_growth_item_config SET effect_value="+threshold+",gold_cost=7 WHERE item_id=@id");
            var after = await SocialFixture.Post(player,path,new {requestId=SocialFixture.Id(),action="level",itemId=id,quantity=1});
            Assert.Equal(2,after.GetProperty("level").GetInt32());
            Assert.Equal(0,after.GetProperty("xp").GetInt32());
            Assert.Equal(initial.GetProperty("gold").GetInt32()-7,after.GetProperty("gold").GetInt32());
        }
        finally { await Run("DELETE FROM hero_growth_item_config WHERE item_id=@id"); }
    }
}
