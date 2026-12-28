using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;
using static SocialFixture;

[Collection("Dungeon squads")]
public sealed class HeroImprintTests
{
    private static string Path(string instance) => "/api/inventory/heroes/" + instance + "/growth";
    private static Task<JsonElement> Grant(HttpClient client, string key, int value, string action = "set") =>
        Post(client, "/api/development/gm/actions", new { requestId = Id(), action, key, value });
    private static async Task<string[]> Copies(HttpClient client, string template) =>
        (await InventoryTests.Read(client, default)).GetProperty("heroes").EnumerateArray()
            .Where(h => h.GetProperty("templateId").GetString() == template)
            .Select(h => h.GetProperty("instanceId").GetString()!).ToArray();

    private static void Check(JsonElement row, int rank, bool unlocked = false, bool self = false)
    {
        Assert.Equal(rank, row.GetProperty("imprintRank").GetInt32());
        Assert.Equal(unlocked, row.GetProperty("imprintUnlocked").GetBoolean());
        Assert.Equal(self, row.GetProperty("imprintSelf").GetBoolean());
    }

    private static JsonElement Item(JsonElement state, string id) =>
        Assert.Single(state.GetProperty("items").EnumerateArray(), item => item.GetProperty("itemId").GetString() == id);
    private static int Stock(JsonElement state, string id) => Item(state, id).GetProperty("quantity").GetInt32();
    private static async Task Rejected(HttpClient player, string path, object body, HttpStatusCode status = HttpStatusCode.Conflict)
    {
        using var response = await player.PostAsJsonAsync(path, body);
        Assert.Equal(status, response.StatusCode);
    }

    // 并发重试只消耗一次，返还对应花，解锁和切换都只影响指定的英雄实例。
    [MySqlFact]
    public async Task CopiesRefundFlowersOnceAndFocusStaysOnTheTarget()
    {
        await using var f = await Create();
        var (session, owner) = await f.Guest();
        using var player = session;
        var target = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[2];
        await Grant(player, "c1062", 2, "hero");
        await Grant(player, "c2062", 1, "hero");
        await Grant(player, "gold", 1800);
        await Grant(player, "potentialShard", 1);
        var copies = await Copies(player, "c1062");
        string alt = Assert.Single(await Copies(player, "c2062"));
        string path = Path(target);
        var initial = await Get(player, path);
        Check(initial, 0);
        Assert.Equal(900, initial.GetProperty("imprintSourceGold").GetInt32());
        Assert.Equal(3, initial.GetProperty("imprintSources").GetArrayLength());
        int flowers = Stock(initial, "ma_elemental_2");
        var command = new { requestId = Id(), action = "imprint", expectedHeroId = "c1062", expectedImprintRank = 0,
            sourceInstanceIds = new[] { copies[1], alt }, expectedCost = 1800 };
        var results = await Task.WhenAll(Post(player, path, command), Post(player, path, command));
        foreach (var state in results)
        {
            Check(state, 2);
            Assert.Equal(0, state.GetProperty("gold").GetInt32());
            Assert.Equal(flowers + 8, Stock(state, "ma_elemental_2"));
            Assert.Equal("imprintUnlock", Item(state, "potentialShard").GetProperty("action").GetString());
        }
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='inventory.hero.imprint'", owner));
        Assert.Empty(await Copies(player, "c2062"));
        Assert.Equal(new[] { target, copies[2] }, await Copies(player, "c1062"));
        await Rejected(player, path, command with { sourceInstanceIds = new[] { copies[2] } });
        await Rejected(player, path, command with { requestId = Id() });

        var unlock = new { requestId = Id(), action = "imprintUnlock", expectedHeroId = "c1062", expectedImprintRank = 2 };
        var change = new { requestId = Id(), action = "imprintSwitch", expectedHeroId = "c1062", expectedImprintRank = 2, imprintSelf = false };
        await Rejected(player, path, change);
        Check(await Post(player, path, unlock), 2, true, true);
        Check(await Post(player, path, unlock), 2, true, true);
        await Rejected(player, path, unlock with { requestId = Id() });
        var switched = await Post(player, path, change);
        Check(switched, 2, true);
        Assert.Equal(0, Stock(switched, "potentialShard"));
        Check(await Post(player, path, change with { requestId = Id(), imprintSelf = true }), 2, true, true);
        var roster = (await InventoryTests.Read(player, default)).GetProperty("heroes").EnumerateArray();
        Check(Assert.Single(roster, h => h.GetProperty("instanceId").GetString() == target), 2, true, true);
        Check(await Get(player, Path(copies[2])), 0);
    }

    // 任何候选失效都必须整批回滚，不能用自己、受保护、异主、重复、跨组或已部署的英雄。
    [MySqlFact]
    public async Task InvalidCopiesAndStalePricesRollBackTheWholeBatch()
    {
        await using var f = await Create();
        var (session, _) = await f.Guest();
        using var player = session;
        var (second, _) = await f.Guest();
        using var other = second;
        var starters = InventoryTests.AssertStarters(await InventoryTests.Read(player, default));
        string foreign = InventoryTests.AssertStarters(await InventoryTests.Read(other, default))[0];
        await Grant(player, "c1001", 2, "hero");
        await Grant(player, "gold", 1200);
        var copies = await Copies(player, "c1001");
        string path = Path(copies[0]);
        var command = new { requestId = Id(), action = "imprint", expectedHeroId = "c1001", expectedImprintRank = 0,
            sourceInstanceIds = new[] { copies[1], copies[2] }, expectedCost = 1200 };
        foreach (string invalid in new[] { copies[0], copies[1] })
            await Rejected(player, path, command with { sourceInstanceIds = new[] { copies[1], invalid } }, HttpStatusCode.BadRequest);
        foreach (string invalid in new[] { starters[1], foreign })
            await Rejected(player, path, command with { sourceInstanceIds = new[] { copies[1], invalid } });
        await Rejected(player, path, command with { expectedCost = 600 });
        await Rejected(player, path, command with { expectedHeroId = "c1062" });
        await Rejected(player, path, command with { expectedImprintRank = 1 });
        await Rejected(player, path, new { requestId = Id(), action = "imprintUnlock", expectedHeroId = "c1001", expectedImprintRank = 0 });
        foreach (var kind in new[] { "lock", "favorite", "representative" })
        {
            foreach (bool mark in new[] { true, false })
            {
                bool representative = kind == "representative";
                var id = !mark && representative ? copies[0] : copies[2];
                await Post(player, "/api/inventory/heroes/actions", new { requestId = Id(), kind,
                    enabled = mark || representative, instanceIds = new[] { id } });
                if (mark) await Rejected(player, path, command);
            }
        }
        using var save = await player.PutAsJsonAsync("/api/arena/tower/squads/1",
            new { number = 1, name = "测试", heroInstanceIds = new[] { copies[2], "", "", "" } });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        await Rejected(player, path, command);
        Assert.Equal(copies, await Copies(player, "c1001"));
        var state = await Get(player, path);
        Check(state, 0);
        Assert.Equal(1200, state.GetProperty("gold").GetInt32());
        Assert.Equal(copies[1], Assert.Single(state.GetProperty("imprintSources").EnumerateArray()).GetString());
    }

    // 专属材料按原始星级和英雄校验，满级、错误材料和金币不足时不得扣费。
    [MySqlFact]
    public async Task DedicatedMaterialsChargeOnceAndCannotExceedSss()
    {
        await using var f = await Create();
        var (session, _) = await f.Guest();
        using var player = session;
        var starters = InventoryTests.AssertStarters(await InventoryTests.Read(player, default));
        await Grant(player, "c1002", 1, "hero");
        await Grant(player, "imprintSlate", 6);
        await Grant(player, "imprintIlyos", 7);
        await Grant(player, "imprintWorld", 6);
        await Grant(player, "gold", 2999);
        string path = Path(Assert.Single(await Copies(player, "c1002")));
        Assert.Equal("imprint", Item(await Get(player, Path(starters[0])), "imprintIlyos").GetProperty("action").GetString());
        Assert.Equal("imprint", Item(await Get(player, Path(starters[1])), "imprintWorld").GetProperty("action").GetString());
        var before = await Get(player, path);
        Assert.Equal(1200, before.GetProperty("imprintSourceGold").GetInt32());
        Assert.Equal(600, Item(before, "imprintSlate").GetProperty("gold").GetInt32());
        var command = new { requestId = Id(), action = "imprint", expectedHeroId = "c1002", expectedImprintRank = 0,
            itemId = "imprintSlate", quantity = 5, expectedCost = 3000 };
        await Rejected(player, path, command);
        await Grant(player, "gold", 4200);
        await Rejected(player, path, command with { itemId = "imprintWorld" });
        await Rejected(player, path, command with { quantity = 6, expectedCost = 3600 });
        var state = await Post(player, path, command);
        Check(state, 5);
        Assert.Equal(1, Stock(state, "imprintSlate"));
        Assert.Equal(1200, state.GetProperty("gold").GetInt32());
        Check(await Post(player, path, command), 5);
        await Rejected(player, path, command with { requestId = Id(), expectedImprintRank = 5, quantity = 1, expectedCost = 600 });
        Assert.Equal(1, Stock(await Get(player, path), "imprintSlate"));
    }
}
