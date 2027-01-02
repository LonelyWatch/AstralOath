using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using Xunit;

public sealed class EquipmentInventoryTests
{
    /// <summary>按等级和品质验证金币与粉末报价。level 是装备等级，grade 是品质，slot 是部位，xp 是累计经验，
    /// gold 和 powder 是预期数量，kind 是粉末种类。返回 void，断言失败表示报价有偏差。</summary>
    [Theory]
    [InlineData(15, "normal", "boots", 0, 700, 2, "ma_est1e")]
    [InlineData(85, "rare", "necklace", 0, 10210, 5, "ma_est1j")]
    [InlineData(85, "heroic", "helmet", 0, 15315, 5, "ma_est1e")]
    [InlineData(85, "epic", "weapon", 0, 25525, 5, "ma_est1e")]
    [InlineData(85, "epic", "ring", 82032, 25525, 396, "ma_est1j")]
    public void SaleQuoteMatchesPriceBandsAndPowderFamily(int level, string grade, string slot, long xp,
        int gold, int powder, string kind)
    {
        var item = new OwnedEquipment("id", "gear", slot, "speed", level, xp == 0 ? 0 : 15, grade,
            new OwnedEquipmentStat("health", 100), [], null, xp);
        Assert.Equal(gold, item.SaleGold);
        Assert.Equal(powder, item.SalePowder);
        Assert.Equal(kind, item.SalePowderKind);
    }

    /// <summary>无需参数。返回测试任务，验证穿戴中上锁装备重铸的报价、原子扣费、同请求重放与越权拒绝。</summary>
    [MySqlFact]
    public async Task ReforgeChargesOnceAndPreservesEquippedInstance()
    {
        string database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(50));
        var ct = timeout.Token;
        await DatabaseMigrator.ApplyAsync(database, ct);
        using var factory = new WebApplicationFactory<Program>();
        using var app = Configure(factory, database, false);
        using var client = app.CreateClient();
        using var stranger = app.CreateClient();
        string owner = await InventoryTests.OpenGuest(client, "rf_" + Id()[..12], ct);
        string other = await InventoryTests.OpenGuest(stranger, "rf_" + Id()[..12], ct);
        try
        {
            // 无参数，返回该测试账号在开发 GM 中的重铸材料余额，核对零库存目录及设置后的值。
            async Task<int> CrystalBalance()
            {
                var snapshot = await client.GetFromJsonAsync<JsonElement>("/api/development/gm", ct);
                var item = Assert.Single(snapshot.GetProperty("resources").EnumerateArray(), x => x.GetProperty("key").GetString() == "reforge_crystal");
                Assert.Equal("星辉熔晶", item.GetProperty("name").GetString());
                Assert.Equal("reforge_crystal", item.GetProperty("icon").GetString());
                Assert.Equal(5, item.GetProperty("rarity").GetInt32());
                return item.GetProperty("value").GetInt32();
            }

            async Task Give(string key, int value)
            {
                using var response = await client.PostAsJsonAsync("/api/development/gm/actions",
                    new { requestId = Id(), action = "set", key, value }, ct);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
            string hero = InventoryTests.AssertStarters(await InventoryTests.Read(client, ct))[0];
            using var forged = await client.PostAsJsonAsync("/api/development/gm/actions", new
            {
                requestId = Id(), action = "forgeEquipment", key = "weapon", value = 1,
                forge = new { itemLevel = 85, enhanceLevel = 15, grade = "epic", setId = "speed", mainKind = "attack",
                    rulesVersion = EquipmentEnhancementCatalog.Rules.RulesVersion,
                    substats = new[] { new {kind="attackPct",value=2200,rolls=4}, new {kind="effectivenessBp",value=700,rolls=1},
                        new {kind="healthPct",value=1000,rolls=2}, new {kind="speed",value=6,rolls=2} } }
            }, ct);
            Assert.Equal(HttpStatusCode.OK, forged.StatusCode);
            var stock = await Read(client, ct);
            var weapon = Assert.Single(stock.GetProperty("items").EnumerateArray());
            var equip = Action(weapon, hero, Version(stock));
            var equipped = await Send(client, equip, HttpStatusCode.OK, ct);
            var locked = await Send(client, equip with { RequestId = Id(), Action = "lock", HeroInstanceId = "",
                ExpectedVersion = Version(equipped) }, HttpStatusCode.OK, ct);
            var request = equip with { RequestId = Id(), Action = "reforge", HeroInstanceId = "", ExpectedVersion = Version(locked) };
            await Give("gold", 350000);
            await Send(client, request, HttpStatusCode.Conflict, ct);
            Assert.Equal(0, await CrystalBalance());
            await Give("reforge_crystal", 200);
            Assert.Equal(200, await CrystalBalance());
            async Task CheckBag(int expected)
            {
                var bag = await client.GetFromJsonAsync<JsonElement>("/api/inventory/growth", ct);
                var row = bag.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("itemId").GetString() == "reforge_crystal");
                Assert.Equal("craft", row.GetProperty("subcategory").GetString());
                Assert.Equal(expected, row.GetProperty("quantity").GetInt32());
            }
            await CheckBag(200);
            await Give("gold", 349999);
            await Send(client, request, HttpStatusCode.Conflict, ct);
            await Give("gold", 350000);
            var before = await Read(client, ct);
            Assert.Equal(request.ExpectedVersion, Version(before));
            var quote = before.GetProperty("materials").GetProperty("reforge");
            Assert.Equal(200, quote.GetProperty("available").GetInt64());
            Assert.Equal(350000, quote.GetProperty("goldCost").GetInt32());
            Assert.Equal(200, quote.GetProperty("quantity").GetInt32());
            var preview = Assert.Single(quote.GetProperty("previews").EnumerateArray());
            Assert.Equal(equip.InstanceId, preview.GetProperty("instanceId").GetString());
            Assert.Equal(525, preview.GetProperty("mainValue").GetInt32());
            int[] expected = [2700, 800, 1300, 7];
            Assert.Equal(expected, preview.GetProperty("values").EnumerateArray().Select(s => s.GetInt32()));
            await Send(stranger, request with { ExpectedVersion = Version(await Read(stranger, ct)) }, HttpStatusCode.NotFound, ct);
            var replies = await Task.WhenAll(Send(client, request, HttpStatusCode.OK, ct), Send(client, request, HttpStatusCode.OK, ct));
            Assert.Equal(replies[0].ToString(), replies[1].ToString());
            var after = await Read(client, ct);
            Assert.Equal(Version(before) + 1, Version(after));
            Assert.Equal(hero, Owner(after, weapon));
            var result = Assert.Single(after.GetProperty("items").EnumerateArray());
            Assert.True(result.GetProperty("locked").GetBoolean());
            Assert.Equal(90, result.GetProperty("itemLevel").GetInt32());
            Assert.Equal(15, result.GetProperty("enhanceLevel").GetInt32());
            Assert.Equal(525, result.GetProperty("mainStat").GetProperty("value").GetInt32());
            Assert.Equal(expected, result.GetProperty("substats").EnumerateArray().Select(s => s.GetProperty("value").GetInt32()));
            Assert.Equal(new[] {3,0,1,1}, result.GetProperty("substats").EnumerateArray().Select(s => s.GetProperty("enhancementCount").GetInt32()));
            Assert.Equal(weapon.GetProperty("xp").GetInt64(), result.GetProperty("xp").GetInt64());
            Assert.Equal(0, after.GetProperty("materials").GetProperty("gold").GetInt64());
            var fresh = after.GetProperty("materials").GetProperty("reforge");
            Assert.Equal(0, fresh.GetProperty("available").GetInt64());
            Assert.Empty(fresh.GetProperty("previews").EnumerateArray());
            await CheckBag(0);
            await Give("reforge_crystal", 200);
            await Give("gold", 350000);
            await Send(client, request with { RequestId = Id() }, HttpStatusCode.Conflict, ct);
            await Send(client, request with { RequestId = Id(), ExpectedVersion = Version(after) }, HttpStatusCode.Conflict, ct);
            Assert.Equal(350000, (await Read(client, ct)).GetProperty("materials").GetProperty("gold").GetInt64());
        }
        finally
        {
            await using var db = new MySqlConnection(database);
            await db.OpenAsync(CancellationToken.None);
            using var clean = new MySqlCommand("DELETE FROM arena_player WHERE id IN (@a,@b)", db);
            clean.Parameters.AddWithValue("@a", owner); clean.Parameters.AddWithValue("@b", other);
            await clean.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private const string Equipment = "/api/inventory/equipment";

    [MySqlFact]
    public async Task ALoadoutCommitsSixSlotsOnceAndNeverPartiallyReplacesAnOutfit()
    {
        string database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(50));
        var ct = timeout.Token;
        await DatabaseMigrator.ApplyAsync(database, ct);
        using var factory = new WebApplicationFactory<Program>();
        using var app = Configure(factory, database, true);
        using var client = app.CreateClient();
        using var stranger = app.CreateClient();
        string player = await InventoryTests.OpenGuest(client, "eq_" + Id()[..12], ct);
        string other = await InventoryTests.OpenGuest(stranger, "eq_" + Id()[..12], ct);
        await using var db = new MySqlConnection(database);
        await db.OpenAsync(ct);
        try
        {
            var heroes = InventoryTests.AssertStarters(await InventoryTests.Read(client, ct));
            string hero = heroes[0];
            string foreignHero = InventoryTests.AssertStarters(await InventoryTests.Read(stranger, ct))[0];
            var foreignItems = (await Read(stranger, ct)).GetProperty("items").EnumerateArray().ToArray();
            var items = (await Read(client, ct)).GetProperty("items").EnumerateArray().ToArray();
            var picked = items.DistinctBy(i => i.GetProperty("slot").GetString()).ToArray();
            var spare = items.Last(i => i.GetProperty("slot").GetString() == "weapon");
            var foreignWeapon = foreignItems.First(i => i.GetProperty("slot").GetString() == "weapon");
            var armor = picked.Single(i => i.GetProperty("slot").GetString() == "armor");
            var boots = picked.Single(i => i.GetProperty("slot").GetString() == "boots");
            var weapon = picked.Single(i => i.GetProperty("slot").GetString() == "weapon");
            var single = Action(spare, hero, 1);
            var state = await Send(client, single, HttpStatusCode.OK, ct);
            var singleWithEmptyArray = new
            {
                single.RequestId, single.Action, single.InstanceId, single.HeroInstanceId, single.Slot,
                single.ExpectedVersion, changes = Array.Empty<Change>()
            };
            Assert.Equal(state.ToString(), (await Send(client, singleWithEmptyArray, HttpStatusCode.OK, ct)).ToString());
            state = await Send(client, Action(armor, heroes[1], Version(state)), HttpStatusCode.OK, ct);
            state = await Send(client, Action(boots, heroes[2], Version(state)), HttpStatusCode.OK, ct);
            var version = Version(state);
            static Change Select(JsonElement i) => new(i.GetProperty("slot").GetString()!, i.GetProperty("instanceId").GetString()!);
            var changes = picked.Select(Select).ToArray();
            var intent = new { requestId = Id(), action = "loadout", heroInstanceId = hero, expectedVersion = version, changes };
            Assert.Equal(6, changes.Length);
            // A failure in the last sorted slot must not transfer the earlier equipped items.
            await Send(client, intent with { changes = [Select(armor), Select(boots), Select(foreignWeapon)] }, HttpStatusCode.NotFound, ct);
            await Send(client, intent with { heroInstanceId = foreignHero }, HttpStatusCode.NotFound, ct);
            await Send(client, intent with { changes = [Select(armor), Select(boots) with { Slot = "ring" }] }, HttpStatusCode.BadRequest, ct);
            await Send(client, intent with { changes = [Select(weapon), Select(spare)] }, HttpStatusCode.BadRequest, ct);
            await Send(client, intent with { changes = [Select(armor), Select(armor) with { Slot = "boots" }] }, HttpStatusCode.BadRequest, ct);
            await Send(client, intent with { changes = [] }, HttpStatusCode.BadRequest, ct);
            await Send(client, singleWithEmptyArray with { changes = changes }, HttpStatusCode.BadRequest, ct);
            await Send(client, singleWithEmptyArray with { Action = "loadout", changes = changes }, HttpStatusCode.BadRequest, ct);
            await Send(client, intent with { changes = [null!] }, HttpStatusCode.BadRequest, ct);
            await Send(client, intent with { changes = [new Change("weapon", "")] }, HttpStatusCode.BadRequest, ct);
            await Send(client, intent with { changes = [..changes, Select(spare)] }, HttpStatusCode.BadRequest, ct);
            Assert.Equal(state.ToString(), (await Read(client, ct)).ToString());

            // The same request racing a retry in a different order must still produce one write.
            var duplicate = new
            {
                intent.requestId, intent.action, intent.heroInstanceId, intent.expectedVersion, slot = "", instanceId = "",
                changes = changes.Reverse().Select(row => row with { InstanceId = row.InstanceId.ToUpperInvariant() }).ToArray()
            };
            var results = await Task.WhenAll(Send(client, intent, HttpStatusCode.OK, ct),
                Send(client, duplicate, HttpStatusCode.OK, ct));
            var committed = results[0];
            Assert.Equal(committed.ToString(), results[1].ToString());
            Assert.Equal(version + 1, Version(committed));
            Assert.All(picked, item => Assert.Equal(hero, Owner(committed, item)));
            Assert.Null(Owner(committed, spare));
            await CheckVersion(client, null, version + 1, HttpStatusCode.OK, ct);
            var noop = intent with { requestId = Id(), expectedVersion = version + 1 };
            Assert.Equal(version + 1, Version(await Send(client, noop, HttpStatusCode.OK, ct)));
            var conflict = await Send(client, intent with { changes = [Select(spare)] }, HttpStatusCode.Conflict, ct);
            Assert.Equal("request_conflict", conflict.GetProperty("code").GetString());
            var stale = await Send(client, intent with { requestId = Id(), changes = [Select(spare)] }, HttpStatusCode.Conflict, ct);
            Assert.Equal("equipment_version_conflict", stale.GetProperty("code").GetString());
            var partial = await Send(client, noop with { requestId = Id(), changes = [Select(boots), Select(spare)] }, HttpStatusCode.OK, ct);
            Assert.Equal(version + 2, Version(partial));
            Assert.Null(Owner(partial, weapon));
            Assert.Equal(hero, Owner(partial, spare));
            Assert.All(picked.Where(i => i.GetProperty("slot").GetString() != "weapon"), item => Assert.Equal(hero, Owner(partial, item)));
            Assert.Equal(committed.ToString(), (await Send(client, duplicate, HttpStatusCode.OK, ct)).ToString());
            Assert.Equal(partial.ToString(), (await Read(client, ct)).ToString());
            using var audit = new MySqlCommand("""
                SELECT COUNT(*) FROM game_operation_audit
                WHERE actor_id = @player AND operation = 'inventory.equipment.loadout' AND subject_id = @hero;
                """, db);
            audit.Parameters.AddWithValue("@player", player);
            audit.Parameters.AddWithValue("@hero", hero);
            Assert.Equal(2, Convert.ToInt64(await audit.ExecuteScalarAsync(ct)));

            // Different heroes competing for the same pieces must never split a set.
            var swap = intent with { requestId = Id(), heroInstanceId = heroes[1], expectedVersion = Version(partial) };
            var otherSwap = swap with { requestId = Id(), heroInstanceId = heroes[2] };
            var left = client.PostAsJsonAsync(Equipment + "/actions", swap, ct);
            var right = client.PostAsJsonAsync(Equipment + "/actions", otherSwap, ct);
            var race = await Task.WhenAll(left, right);
            try
            {
                Assert.Single(race, reply => reply.StatusCode == HttpStatusCode.OK);
                Assert.Single(race, reply => reply.StatusCode == HttpStatusCode.Conflict);
                var winner = race[0].IsSuccessStatusCode ? swap.heroInstanceId : otherSwap.heroInstanceId;
                var final = await Read(client, ct);
                Assert.Equal(Version(partial) + 1, Version(final));
                Assert.All(picked, item => Assert.Equal(winner, Owner(final, item)));
                Assert.Equal(hero, Owner(final, spare));
            }
            finally { foreach (var response in race) response.Dispose(); }
        }
        finally
        {
            using var clean = new MySqlCommand("DELETE FROM arena_player WHERE id IN (@a,@b);", db);
            clean.Parameters.AddWithValue("@a", player);
            clean.Parameters.AddWithValue("@b", other);
            await clean.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private sealed record Change(string Slot, string InstanceId);

    /// <summary>无参数，返回 Task。核验全部解除只清指定英雄的六件普通装备，保留神器、锁和其他英雄的穿戴关系，重试只记一次账。</summary>
    [MySqlFact]
    public async Task UnequipAllDetachesGearOnceForOnlyTheSelectedHero()
    {
        string database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(50));
        var ct = timeout.Token;
        await DatabaseMigrator.ApplyAsync(database, ct);
        using var factory = new WebApplicationFactory<Program>();
        using var app = Configure(factory, database, true);
        using var client = app.CreateClient();
        using var stranger = app.CreateClient();
        string player = await InventoryTests.OpenGuest(client, "eq_" + Id()[..12], ct);
        string other = await InventoryTests.OpenGuest(stranger, "eq_" + Id()[..12], ct);
        await using var db = new MySqlConnection(database);
        await db.OpenAsync(ct);
        try
        {
            var heroes = InventoryTests.AssertStarters(await InventoryTests.Read(client, ct));
            string hero = heroes[0];
            string foreignHero = InventoryTests.AssertStarters(await InventoryTests.Read(stranger, ct))[0];
            string artifact = Id();
            using var seed = new MySqlCommand("""
                INSERT INTO inventory_artifact (instance_id, player_id, realm_id, template_id, experience, source)
                VALUES (@instance, @player, 'undying-memory', 'ef317', 0, 'test');
                """, db);
            seed.Parameters.AddWithValue("@instance", artifact);
            seed.Parameters.AddWithValue("@player", player);
            await seed.ExecuteNonQueryAsync(ct);
            const string artifacts = "/api/inventory/artifacts";
            using var attached = await client.PostAsJsonAsync($"{artifacts}/{artifact}/equip",
                new { requestId = Id(), heroInstanceId = hero }, ct);
            attached.EnsureSuccessStatusCode();
            var artifactState = await client.GetStringAsync(artifacts, ct);

            var initial = await Read(client, ct);
            var items = initial.GetProperty("items").EnumerateArray().ToArray();
            var picked = items.DistinctBy(i => i.GetProperty("slot").GetString()).ToArray();
            var spare = items.Last(i => i.GetProperty("slot").GetString() == "weapon");
            var changes = picked.Select(i => new Change(i.GetProperty("slot").GetString()!, i.GetProperty("instanceId").GetString()!)).ToArray();
            Assert.Equal(6, changes.Length);
            var outfit = new { requestId = Id(), action = "loadout", heroInstanceId = hero, expectedVersion = Version(initial), changes };
            var equipped = await Send(client, outfit, HttpStatusCode.OK, ct);
            equipped = await Send(client, Action(spare, heroes[1], Version(equipped)), HttpStatusCode.OK, ct);
            var before = await Send(client, Action(picked[0], "", Version(equipped)) with { Action = "lock" }, HttpStatusCode.OK, ct);
            Assert.All(picked, item => Assert.Equal(hero, Owner(before, item)));
            var clear = new { requestId = Id(), action = "unequipAll", heroInstanceId = hero, expectedVersion = Version(before) };
            var retry = new { clear.requestId, clear.action, clear.heroInstanceId, clear.expectedVersion,
                instanceId = "", slot = "", changes = Array.Empty<Change>() };
            await Send(client, retry with { instanceId = changes[0].InstanceId }, HttpStatusCode.BadRequest, ct);
            await Send(client, retry with { slot = changes[0].Slot }, HttpStatusCode.BadRequest, ct);
            await Send(client, retry with { changes = changes }, HttpStatusCode.BadRequest, ct);
            await Send(client, clear with { heroInstanceId = "" }, HttpStatusCode.BadRequest, ct);
            await Send(client, clear with { heroInstanceId = foreignHero }, HttpStatusCode.NotFound, ct);
            await Send(client, clear with { expectedVersion = Version(equipped) }, HttpStatusCode.Conflict, ct);
            Assert.Equal(before.ToString(), (await Read(client, ct)).ToString());

            var results = await Task.WhenAll(Send(client, clear, HttpStatusCode.OK, ct), Send(client, retry, HttpStatusCode.OK, ct));
            var after = results[0];
            Assert.Equal(after.ToString(), results[1].ToString());
            Assert.Equal(Version(before) + 1, Version(after));
            Assert.Equal(items.Length, after.GetProperty("items").GetArrayLength());
            Assert.All(picked, item => Assert.Null(Owner(after, item)));
            Assert.Equal(heroes[1], Owner(after, spare));
            Assert.True(after.GetProperty("items").EnumerateArray()
                .Single(i => i.GetProperty("instanceId").GetString() == changes[0].InstanceId).GetProperty("locked").GetBoolean());
            Assert.Equal(artifactState, await client.GetStringAsync(artifacts, ct));
            var noop = clear with { requestId = Id(), expectedVersion = Version(after) };
            Assert.Equal(after.ToString(), (await Send(client, noop, HttpStatusCode.OK, ct)).ToString());
            await Send(client, clear with { heroInstanceId = heroes[1] }, HttpStatusCode.Conflict, ct);
            var restored = await Send(client, Action(picked[0], hero, Version(after)), HttpStatusCode.OK, ct);
            Assert.Equal(after.ToString(), (await Send(client, retry, HttpStatusCode.OK, ct)).ToString());
            Assert.Equal(restored.ToString(), (await Read(client, ct)).ToString());
            using var audit = new MySqlCommand("""
                SELECT COUNT(*) FROM game_operation_audit
                WHERE actor_id = @player AND operation = 'inventory.equipment.unequip_all' AND subject_id = @hero;
                """, db);
            audit.Parameters.AddWithValue("@player", player);
            audit.Parameters.AddWithValue("@hero", hero);
            Assert.Equal(1, Convert.ToInt64(await audit.ExecuteScalarAsync(ct)));
        }
        finally
        {
            using var clean = new MySqlCommand("DELETE FROM arena_player WHERE id IN (@a,@b);", db);
            clean.Parameters.AddWithValue("@a", player);
            clean.Parameters.AddWithValue("@b", other);
            await clean.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    /// <summary>无参数，返回 Task。经 HTTP 核验多选出售的整批保护、跨部位合并和重复确认只入账一次。</summary>
    [MySqlFact]
    public async Task BatchSaleChecksEveryItemBeforeCreditingBothPowdersOnce()
    {
        string database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await DatabaseMigrator.ApplyAsync(database, ct);
        using var factory = new WebApplicationFactory<Program>();
        using var app = Configure(factory, database, true);
        using var client = app.CreateClient();
        using var stranger = app.CreateClient();
        string player = await InventoryTests.OpenGuest(client, "eq_" + Id()[..12], ct);
        string other = await InventoryTests.OpenGuest(stranger, "eq_" + Id()[..12], ct);
        await using var db = new MySqlConnection(database);
        await db.OpenAsync(ct);
        try
        {
            var hero = InventoryTests.AssertStarters(await InventoryTests.Read(client, ct))[0];
            var initial = await Read(client, ct);
            var protectedItem = initial.GetProperty("items")[0];
            var wornItem = initial.GetProperty("items")[1];
            var foreign = (await Read(stranger, ct)).GetProperty("items")[0];
            await using (var tx = await db.BeginTransactionAsync(ct))
            {
                foreach (string slot in new[] { "weapon", "ring" })
                    await InventoryStore.GrantGmEquipment(db, tx, player,
                        DungeonEquipFactory.Make(85, "epic", slot, "speed", _ => 0), 54, Id(), ct);
                await tx.CommitAsync(ct);
            }
            var before = await Read(client, ct);
            var locked = await Send(client, Action(protectedItem, "", Version(before)) with { Action = "lock" }, HttpStatusCode.OK, ct);
            var quote = await Send(client, Action(wornItem, hero, Version(locked)), HttpStatusCode.OK, ct);
            // item 是 JsonElement 装备实例，返回 Change，保留勾选项的真实部位和编号。
            static Change Row(JsonElement item) => new(item.GetProperty("slot").GetString()!, item.GetProperty("instanceId").GetString()!);
            var selection = quote.GetProperty("items").EnumerateArray().Where(v => v.GetProperty("itemLevel").GetInt32() == 85)
                .Select(Row).ToArray();
            Assert.Equal(108, selection.Length);
            var intent = new { requestId = Id(), action = "sellBatch", expectedVersion = Version(quote), changes = selection };
            await Send(client, intent with { changes = [] }, HttpStatusCode.BadRequest, ct);
            await Send(client, intent with { changes = [selection[0], null!] }, HttpStatusCode.BadRequest, ct);
            await Send(client, intent with { changes = [selection[0], selection[0]] }, HttpStatusCode.BadRequest, ct);
            await Send(client, intent with { changes = [selection[0] with { Slot = "boots" }] }, HttpStatusCode.BadRequest, ct);
            await Send(client, intent with { changes = [selection[0], Row(foreign)] }, HttpStatusCode.NotFound, ct);
            await Send(client, intent with { expectedVersion = Version(locked) }, HttpStatusCode.Conflict, ct);
            Assert.Equal("equipment_locked", (await Send(client, intent with { changes = [selection[0], Row(protectedItem)] },
                HttpStatusCode.Conflict, ct)).GetProperty("code").GetString());
            Assert.Equal("equipment_in_use", (await Send(client, intent with { changes = [selection[0], Row(wornItem)] },
                HttpStatusCode.Conflict, ct)).GetProperty("code").GetString());
            Assert.Equal(quote.ToString(), (await Read(client, ct)).ToString());

            var retry = intent with { changes = selection.Reverse().ToArray() };
            var result = await Task.WhenAll(Send(client, intent, HttpStatusCode.OK, ct), Send(client, retry, HttpStatusCode.OK, ct));
            Assert.Equal(result[0].ToString(), result[1].ToString());
            var after = await Read(client, ct);
            Assert.Equal(result[0].ToString(), after.ToString());
            Assert.Equal(Version(quote) + 1, Version(after));
            Assert.Equal(initial.GetProperty("used").GetInt32(), after.GetProperty("used").GetInt32());
            Assert.DoesNotContain(after.GetProperty("items").EnumerateArray(), v => v.GetProperty("itemLevel").GetInt32() == 85);
            var oldWallet = quote.GetProperty("materials");
            var wallet = after.GetProperty("materials");
            Assert.Equal(oldWallet.GetProperty("gold").GetInt64() + 108 * 25525, wallet.GetProperty("gold").GetInt64());
            foreach (string powder in new[] { "ma_est1e", "ma_est1j" })
            {
                // materials 是 JsonElement 钱包，返回 long 表示当前循环中的粉末余额。
                long Amount(JsonElement materials) => materials.GetProperty("items").EnumerateArray()
                    .Single(v => v.GetProperty("kind").GetString() == powder).GetProperty("quantity").GetInt64();
                Assert.Equal(Amount(oldWallet) + 54 * 5, Amount(wallet));
            }
            Assert.Equal("request_conflict", (await Send(client, intent with { changes = [selection[0]] },
                HttpStatusCode.Conflict, ct)).GetProperty("code").GetString());
            using var audit = new MySqlCommand("""
                SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@player
                 AND operation='inventory.equipment.sell_batch' AND subject_id=@request;
                """, db);
            audit.Parameters.AddWithValue("@player", player);
            audit.Parameters.AddWithValue("@request", intent.requestId);
            Assert.Equal(1, Convert.ToInt32(await audit.ExecuteScalarAsync(ct)));
        }
        finally
        {
            using var clean = new MySqlCommand("DELETE FROM arena_player WHERE id IN (@a,@b);", db);
            clean.Parameters.AddWithValue("@a", player);
            clean.Parameters.AddWithValue("@b", other);
            await clean.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    [MySqlFact]
    public async Task SixSlotsReplaceMoveUnequipAndReplayStayScopedToOwnerAndHeroInstance()
    {
        string database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(50));
        var ct = timeout.Token;
        await DatabaseMigrator.ApplyAsync(database, ct);
        using var factory = new WebApplicationFactory<Program>();
        using var app = Configure(factory, database, true);
        using var first = app.CreateClient();
        using var second = app.CreateClient();
        using var stranger = app.CreateClient();
        using (var anonymous = await first.GetAsync(Equipment, ct))
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using (var probe = new HttpRequestMessage(HttpMethod.Head, Equipment))
        using (var response = await first.SendAsync(probe, ct))
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        string player = await InventoryTests.OpenGuest(first, "eq_" + Id()[..12], ct);
        string other = await InventoryTests.OpenGuest(stranger, "eq_" + Id()[..12], ct);
        second.DefaultRequestHeaders.Authorization = first.DefaultRequestHeaders.Authorization;
        await using var db = new MySqlConnection(database);
        await db.OpenAsync(ct);
        try
        {
            await CheckVersion(first, null, 0, HttpStatusCode.OK, ct);
            string hero = InventoryTests.AssertStarters(await InventoryTests.Read(first, ct))[0];
            string foreignHero = InventoryTests.AssertStarters(await InventoryTests.Read(stranger, ct))[0];
            string twin = Id();
            using (var insert = new MySqlCommand("""
                INSERT INTO inventory_hero(instance_id,player_id,realm_id,template_id,level,stars)
                SELECT @twin,player_id,realm_id,template_id,level,stars FROM inventory_hero WHERE instance_id=@hero;
                """, db))
            {
                insert.Parameters.AddWithValue("@hero", hero);
                insert.Parameters.AddWithValue("@twin", twin);
                Assert.Equal(1, await insert.ExecuteNonQueryAsync(ct));
            }
            var reads = await Task.WhenAll(Read(first, ct), Read(second, ct));
            Assert.Equal(1, Version(reads[0]));
            Assert.Equal(reads[0].ToString(), reads[1].ToString());
            var items = reads[0].GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(7, items.Length);
            Assert.Equal(7, reads[0].GetProperty("used").GetInt32());
            Assert.All(items, i => Assert.Equal(JsonValueKind.Null, i.GetProperty("equippedHeroId").ValueKind));
            JsonElement[] slots = items.GroupBy(i => i.GetProperty("slot").GetString()).Select(g => g.First()).ToArray();
            Assert.Equal(6, slots.Length);
            var weapon = items.First(i => i.GetProperty("slot").GetString() == "weapon");
            var spare = items.Last(i => i.GetProperty("slot").GetString() == "weapon");
            var badSlot = Action(weapon, hero, 1) with { Slot = "boots" };
            Assert.Equal("equipment_slot_mismatch", (await Send(first, badSlot, HttpStatusCode.BadRequest, ct)).GetProperty("code").GetString());
            await Send(first, Action(weapon, foreignHero, 1), HttpStatusCode.NotFound, ct);
            await Read(stranger, ct);
            await Send(stranger, Action(weapon, foreignHero, 1), HttpStatusCode.NotFound, ct);
            var request = Action(weapon, hero, 1);
            var competing = Action(weapon, twin, 1);
            var race = await Task.WhenAll(first.PostAsJsonAsync(Equipment + "/actions", request, ct),
                second.PostAsJsonAsync(Equipment + "/actions", competing, ct));
            try
            {
                Assert.Single(race, r => r.StatusCode == HttpStatusCode.OK);
                var conflict = Assert.Single(race, r => r.StatusCode == HttpStatusCode.Conflict);
                Assert.Equal("equipment_version_conflict",
                    (await conflict.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("code").GetString());
                if (!race[0].IsSuccessStatusCode)
                    (hero, twin, request) = (twin, hero, competing);
            }
            finally { foreach (var response in race) response.Dispose(); }
            var original = await Send(first, request, HttpStatusCode.OK, ct);
            Assert.Equal(2, Version(original));
            Assert.Equal(hero, Owner(original, weapon));
            var current = original;
            await CheckVersion(second, "\"1\"", 2, HttpStatusCode.OK, ct);
            await CheckVersion(second, "W/\"2\"", 2, HttpStatusCode.NotModified, ct);
            await CheckVersion(second, "*", 2, HttpStatusCode.NotModified, ct);
            await CheckVersion(stranger, "\"2\"", 1, HttpStatusCode.OK, ct);
            foreach (var item in slots.Where(i => i.GetProperty("slot").GetString() != "weapon"))
                current = await Send(first, Action(item, hero, Version(current)), HttpStatusCode.OK, ct);
            Assert.Equal(6, current.GetProperty("items").EnumerateArray().Count(i => i.GetProperty("equippedHeroId").GetString() == hero));
            current = await Send(second, Action(spare, hero, Version(current)), HttpStatusCode.OK, ct);
            Assert.Null(Owner(current, weapon));
            Assert.Equal(hero, Owner(current, spare));
            current = await Send(second, Action(spare, twin, Version(current)), HttpStatusCode.OK, ct);
            Assert.Equal(twin, Owner(current, spare));
            await Send(first, Action(spare, hero, Version(current)) with { Action = "unequip" }, HttpStatusCode.Conflict, ct);
            current = await Send(first, Action(spare, twin, Version(current)) with { Action = "unequip" }, HttpStatusCode.OK, ct);
            Assert.Null(Owner(current, spare));
            var replay = await Send(second, request, HttpStatusCode.OK, ct);
            Assert.Equal(original.ToString(), replay.ToString());
            Assert.Equal("request_conflict", (await Send(second, request with { HeroInstanceId = twin }, HttpStatusCode.Conflict, ct)).GetProperty("code").GetString());
            Assert.Equal(Version(current), Version(await Read(first, ct)));

            bool Locked(JsonElement snapshot) => snapshot.GetProperty("items").EnumerateArray()
                .Single(i => i.GetProperty("instanceId").GetString() == spare.GetProperty("instanceId").GetString())
                .GetProperty("locked").GetBoolean();
            var protect = Action(spare, "", Version(current)) with { Action = "lock" };
            await Send(stranger, protect with { ExpectedVersion = 1 }, HttpStatusCode.NotFound, ct);
            current = await Send(first, protect, HttpStatusCode.OK, ct);
            Assert.True(Locked(current));
            Assert.True(Locked(await Read(second, ct)));
            var sale = Action(spare, "", Version(current)) with { Action = "sell" };
            await Send(first, sale, HttpStatusCode.Conflict, ct);
            await Send(stranger, sale with { ExpectedVersion = 1 }, HttpStatusCode.NotFound, ct);
            Assert.Equal(Version(current), Version(await Send(second, protect, HttpStatusCode.OK, ct)));
            Assert.Equal(Version(current), Version(await Send(first, protect with
                { RequestId = Id(), ExpectedVersion = Version(current) }, HttpStatusCode.OK, ct)));
            await Send(first, protect with { Action = "unlock" }, HttpStatusCode.Conflict, ct);
            await Send(first, protect with { RequestId = Id(), Action = "unlock" }, HttpStatusCode.Conflict, ct);
            current = await Send(first, Action(spare, hero, Version(current)), HttpStatusCode.OK, ct);
            Assert.True(Locked(current));
            current = await Send(second, protect with { RequestId = Id(), Action = "unlock", ExpectedVersion = Version(current) },
                HttpStatusCode.OK, ct);
            Assert.False(Locked(await Read(first, ct)));
            Assert.Equal(hero, Owner(current, spare));
            using var audit = new MySqlCommand("""
                SELECT COUNT(*) FROM game_operation_audit
                WHERE actor_id = @player AND operation IN ('inventory.equipment.development_grant',
                    'inventory.equipment.equip','inventory.equipment.unequip','inventory.equipment.lock','inventory.equipment.unlock');
                """, db);
            audit.Parameters.AddWithValue("@player", player);
            Assert.Equal(Version(current), Convert.ToInt64(await audit.ExecuteScalarAsync(ct)));
            // 先验证穿戴保护与过期报价，再让两个会话用同一请求确认，核查实际余额和剩余实例。
            await Send(second, sale with { ExpectedVersion = Version(current) }, HttpStatusCode.Conflict, ct);
            current = await Send(first, Action(spare, hero, Version(current)) with { Action = "unequip" }, HttpStatusCode.OK, ct);
            await Send(first, sale, HttpStatusCode.Conflict, ct);
            var quoted = current.GetProperty("items").EnumerateArray().Single(row =>
                row.GetProperty("instanceId").GetString() == sale.InstanceId);
            Assert.True(quoted.GetProperty("saleGold").GetInt32() > 0);
            var receipt = sale with { ExpectedVersion = Version(current) };
            var replies = await Task.WhenAll(Send(first, receipt, HttpStatusCode.OK, ct), Send(second, receipt, HttpStatusCode.OK, ct));
            Assert.Equal(replies[0].ToString(), replies[1].ToString());
            var after = await Read(first, ct);
            Assert.Equal(Version(current) + 1, Version(after));
            Assert.Equal(current.GetProperty("used").GetInt32()-1, after.GetProperty("used").GetInt32());
            Assert.DoesNotContain(after.GetProperty("items").EnumerateArray(), row => row.GetProperty("instanceId").GetString() == sale.InstanceId);
            var beforeWallet = current.GetProperty("materials");
            var wallet = after.GetProperty("materials");
            Assert.Equal(beforeWallet.GetProperty("gold").GetInt64()+quoted.GetProperty("saleGold").GetInt32(),wallet.GetProperty("gold").GetInt64());
            var powder = quoted.GetProperty("salePowderKind").GetString();
            Assert.Equal("ma_est1e", powder);
            Assert.Equal(beforeWallet.GetProperty("items").EnumerateArray().Single(m=>m.GetProperty("kind").GetString()==powder).GetProperty("quantity").GetInt64()
                + quoted.GetProperty("salePowder").GetInt32(),
                wallet.GetProperty("items").EnumerateArray().Single(m=>m.GetProperty("kind").GetString()==powder).GetProperty("quantity").GetInt64());
            await Send(second, receipt with { RequestId = Id(), ExpectedVersion = Version(after) }, HttpStatusCode.NotFound, ct);
        }
        finally
        {
            using var clean = new MySqlCommand("DELETE FROM arena_player WHERE id IN (@a,@b);", db);
            clean.Parameters.AddWithValue("@a", player);
            clean.Parameters.AddWithValue("@b", other);
            await clean.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    /// <summary>无参数。返回 Task，验证装备锁增量回执、旧客户端兼容、越权与过期拒绝、事务幂等及审计。</summary>
    [MySqlFact]
    public async Task EquipmentLockDeltaIsSmallAndIdempotent()
    {
        string database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var ct = timeout.Token;
        await DatabaseMigrator.ApplyAsync(database, ct);
        using var factory = new WebApplicationFactory<Program>();
        using var app = Configure(factory, database, true);
        using var client = app.CreateClient();
        using var legacy = app.CreateClient();
        using var stranger = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Equipment-Lock-Delta", "1");
        stranger.DefaultRequestHeaders.Add("X-Equipment-Lock-Delta", "1");
        string player = await InventoryTests.OpenGuest(client, "delta_" + Id()[..10], ct);
        string other = await InventoryTests.OpenGuest(stranger, "delta_" + Id()[..10], ct);
        legacy.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;
        await using var db = new MySqlConnection(database);
        await db.OpenAsync(ct);
        try
        {
            var initial = await Read(client, ct);
            var item = initial.GetProperty("items")[0];
            var protect = Action(item, "", Version(initial)) with { Action = "lock" };
            await Send(stranger, protect with { ExpectedVersion = Version(await Read(stranger, ct)) }, HttpStatusCode.NotFound, ct);
            var replies = await Task.WhenAll(Send(client, protect, HttpStatusCode.OK, ct), Send(client, protect, HttpStatusCode.OK, ct));
            var locked = replies[0];
            Assert.Equal(5, locked.EnumerateObject().Count());
            Assert.Equal(protect.Action, locked.GetProperty("lockAction").GetString());
            Assert.Equal(protect.InstanceId, locked.GetProperty("instanceId").GetString());
            Assert.Equal(protect.RequestId, locked.GetProperty("requestId").GetString());
            Assert.Equal(Version(initial), locked.GetProperty("baseVersion").GetInt64());
            Assert.Equal(Version(initial) + 1, Version(locked));
            Assert.Equal(locked.ToString(), replies[1].ToString());
            Assert.True((await Read(client, ct)).GetProperty("items")[0].GetProperty("locked").GetBoolean());
            Assert.Equal("request_conflict", (await Send(legacy, protect, HttpStatusCode.Conflict, ct)).GetProperty("code").GetString());
            Assert.Equal("equipment_version_conflict", (await Send(client, protect with { RequestId = Id() },
                HttpStatusCode.Conflict, ct)).GetProperty("code").GetString());
            var same = protect with { RequestId = Id(), ExpectedVersion = Version(locked) };
            Assert.Equal(Version(locked), Version(await Send(client, same, HttpStatusCode.OK, ct)));
            var unlock = same with { RequestId = Id(), Action = "unlock" };
            var unlocked = await Send(client, unlock, HttpStatusCode.OK, ct);
            Assert.Equal("unlock", unlocked.GetProperty("lockAction").GetString());
            Assert.Equal(Version(locked) + 1, Version(unlocked));
            Assert.Equal(locked.ToString(), (await Send(client, protect, HttpStatusCode.OK, ct)).ToString());
            Assert.False((await Read(client, ct)).GetProperty("items")[0].GetProperty("locked").GetBoolean());
            using var verify = new MySqlCommand("""
                SELECT MAX(OCTET_LENGTH(receipt)),
                    (SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@player AND
                        operation IN ('inventory.equipment.lock','inventory.equipment.unlock'))
                FROM inventory_equipment_operation WHERE player_id=@player;
                """, db);
            verify.Parameters.AddWithValue("@player", player);
            await using (var reader = await verify.ExecuteReaderAsync(ct))
            {
                Assert.True(await reader.ReadAsync(ct));
                Assert.InRange(reader.GetInt64(0), 1L, 300L);
                Assert.Equal(2L, reader.GetInt64(1));
            }
            var old = protect with { RequestId = Id(), ExpectedVersion = Version(unlocked) };
            var full = await Send(legacy, old, HttpStatusCode.OK, ct);
            Assert.True(full.GetProperty("items")[0].GetProperty("locked").GetBoolean());
            Assert.Equal("request_conflict", (await Send(client, old, HttpStatusCode.Conflict, ct)).GetProperty("code").GetString());
            string hero = InventoryTests.AssertStarters(await InventoryTests.Read(client, ct))[0];
            Assert.Equal(hero, Owner(await Send(client, Action(item, hero, Version(full)), HttpStatusCode.OK, ct), item));
        }
        finally
        {
            using var clean = new MySqlCommand("DELETE FROM arena_player WHERE id IN (@a,@b);", db);
            clean.Parameters.AddWithValue("@a", player);
            clean.Parameters.AddWithValue("@b", other);
            await clean.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    [MySqlFact]
    public async Task DevelopmentGrantRequiresExplicitOptIn()
    {
        string database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await DatabaseMigrator.ApplyAsync(database, ct);
        using var factory = new WebApplicationFactory<Program>();
        using var app = Configure(factory, database, false);
        using var client = app.CreateClient();
        string player = await InventoryTests.OpenGuest(client, "eq_" + Id()[..12], ct);
        try
        {
            var snapshot = await Read(client, ct);
            Assert.Equal(0, Version(snapshot));
            Assert.Empty(snapshot.GetProperty("items").EnumerateArray());
            var releaseStore = new InventoryStore(database, development: false, grantTrainingEquipment: true);
            var releaseSnapshot = await releaseStore.ReadEquipment(player, ct);
            Assert.Empty(releaseSnapshot.Items);
            Assert.Equal(0, releaseSnapshot.Version);
        }
        finally
        {
            await using var db = new MySqlConnection(database);
            await db.OpenAsync(CancellationToken.None);
            using var clean = new MySqlCommand("DELETE FROM arena_player WHERE id = @id", db);
            clean.Parameters.AddWithValue("@id", player);
            await clean.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    /// <summary>无参数。仅在当前连接的临时表上重放扩容，检查默认值、旧版本号和更高容量。</summary>
    [MySqlFact]
    public async Task EquipmentCapacityUpgradeIsIdempotent()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = timeout.Token;
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!);
        await db.OpenAsync(ct);
        using var setup = new MySqlCommand("""
            CREATE TEMPORARY TABLE inventory_equipment_capacity (
                capacity SMALLINT UNSIGNED NOT NULL DEFAULT 500,
                revision BIGINT NOT NULL DEFAULT 0
            );
            INSERT INTO inventory_equipment_capacity VALUES (500, 8), (2000, 10), (2500, 11);
            """, db);
        await setup.ExecuteNonQueryAsync(ct);
        using var resource = typeof(DatabaseMigrator).Assembly.GetManifestResourceStream(
            "AstralOath.Server.Foundation.Migrations.101EquipmentCapacity.sql");
        Assert.NotNull(resource);
        using var reader = new StreamReader(resource);
        using var migrate = new MySqlCommand(await reader.ReadToEndAsync(ct), db);
        await migrate.ExecuteNonQueryAsync(ct);
        await migrate.ExecuteNonQueryAsync(ct);
        using var verify = new MySqlCommand("""
            INSERT INTO inventory_equipment_capacity () VALUES ();
            SELECT GROUP_CONCAT(CONCAT(capacity, ':', revision) ORDER BY capacity, revision)
            FROM inventory_equipment_capacity;
            """, db);
        Assert.Equal("2000:0,2000:9,2000:10,2500:11", await verify.ExecuteScalarAsync(ct));
    }

    /// <summary>无参数。真实账号填满最后一格，验证满仓保护、客户端读取上限和全选出售。</summary>
    [MySqlFact]
    public async Task EquipmentCapacitySupportsTwoThousandItemsAndBatchSale()
    {
        string database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = timeout.Token;
        await DatabaseMigrator.ApplyAsync(database, ct);
        using var factory = new WebApplicationFactory<Program>();
        using var app = Configure(factory, database, false);
        using var client = app.CreateClient();
        await using var db = new MySqlConnection(database);
        await db.OpenAsync(ct);
        string player = await InventoryTests.OpenGuest(client, "eq_" + Id()[..12], ct);
        try
        {
            var fresh = await Read(client, ct);
            Assert.Equal(2000, fresh.GetProperty("capacity").GetInt32());
            // 用较长的部位名和四条副属性覆盖满仓请求、响应的大小边界。
            using var seed = new MySqlCommand("""
                INSERT INTO inventory_equipment
                    (instance_id,player_id,realm_id,template_id,slot,set_id,item_level,enhance_level,
                     grade,main_kind,main_value,source_ref,source_index)
                WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM n WHERE i<1999)
                SELECT /*+ SET_VAR(cte_max_recursion_depth=2100) */ REPLACE(UUID(),'-',''),@p,
                    'undying-memory','test','necklace','speed',85,0,'epic','attackPct',1200,'capacity',i FROM n;
                INSERT INTO inventory_equipment_substat(instance_id,position,kind,stat_value,enhancement_count)
                SELECT e.instance_id,s.pos,s.kind,s.v,0 FROM inventory_equipment e CROSS JOIN
                    (SELECT 0 AS pos,'critChanceBp' AS kind,500 AS v UNION ALL SELECT 1,'critDamageBp',700
                     UNION ALL SELECT 2,'healthPct',800 UNION ALL SELECT 3,'speed',4) s
                WHERE e.player_id=@p;
                """, db);
            seed.Parameters.AddWithValue("@p", player);
            await seed.ExecuteNonQueryAsync(ct);
            var forge = new { itemLevel = 85, enhanceLevel = 3, grade = "good", setId = "critical", mainKind = "speed",
                substats = new[] { new { kind = "attackPct", value = 500, rolls = 1 }, new { kind = "healthPct", value = 500, rolls = 1 } } };
            var grant = new { requestId = Id(), action = "forgeEquipment", key = "boots", value = 1, forge };
            const string gm = "/api/development/gm/actions";
            using var last = await client.PostAsJsonAsync(gm, grant, ct);
            Assert.Equal(HttpStatusCode.OK, last.StatusCode);
            using var extra = await client.PostAsJsonAsync(gm, grant with { requestId = Id() }, ct);
            Assert.Equal(HttpStatusCode.Conflict, extra.StatusCode);

            var bytes = await client.GetByteArrayAsync(Equipment, ct);
            Assert.InRange(bytes.Length, 512 * 1024 + 1, 2 * 1024 * 1024);
            var full = JsonSerializer.Deserialize<JsonElement>(bytes);
            var changes = full.GetProperty("items").EnumerateArray()
                .Select(item => new Change(item.GetProperty("slot").GetString()!, item.GetProperty("instanceId").GetString()!))
                .ToArray();
            Assert.Equal(2000, changes.Length);
            var sale = new { requestId = Id(), action = "sellBatch", expectedVersion = Version(full), changes };
            // TestServer 不执行 Kestrel 的请求上限，另核对挂在真实路由上的限制。
            var endpoint = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
                .Single(e => e.RoutePattern.RawText == Equipment + "/actions");
            var limit = endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize;
            Assert.NotNull(limit);
            Assert.InRange(JsonSerializer.SerializeToUtf8Bytes(sale).LongLength, 128 * 1024 + 1, limit.Value);
            var after = await Send(client, sale, HttpStatusCode.OK, ct);
            Assert.Equal(0, after.GetProperty("used").GetInt32());
        }
        finally
        {
            using var clean = new MySqlCommand("DELETE FROM arena_player WHERE id = @id", db);
            clean.Parameters.AddWithValue("@id", player);
            await clean.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static WebApplicationFactory<Program> Configure(WebApplicationFactory<Program> factory, string database, bool grant) =>
        factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development").ConfigureAppConfiguration((_, settings) =>
            settings.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:MySql"] = database,
                ["Entry:AllowLegacyArenaGuests"] = "true", ["Inventory:DevelopmentEquipmentGrant"] = grant.ToString() })));
    private sealed record Mutation(string RequestId, string Action, string InstanceId, string HeroInstanceId, string Slot, long ExpectedVersion);
    private static string Id() => Guid.NewGuid().ToString("N");
    private static long Version(JsonElement snapshot) => snapshot.GetProperty("version").GetInt64();
    private static Mutation Action(JsonElement item, string hero, long version) => new(Id(), "equip",
        item.GetProperty("instanceId").GetString()!, hero, item.GetProperty("slot").GetString()!, version);
    private static string? Owner(JsonElement snapshot, JsonElement item) => snapshot.GetProperty("items").EnumerateArray()
        .Single(i => i.GetProperty("instanceId").GetString() == item.GetProperty("instanceId").GetString()).GetProperty("equippedHeroId").GetString();

    private static async Task<JsonElement> Read(HttpClient client, CancellationToken ct)
    {
        using var response = await client.GetAsync(Equipment, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    private static async Task CheckVersion(HttpClient client, string? known, long version, HttpStatusCode status, CancellationToken ct)
    {
        using var probe = new HttpRequestMessage(HttpMethod.Head, Equipment);
        if (known != null) probe.Headers.IfNoneMatch.ParseAdd(known);
        using var reply = await client.SendAsync(probe, ct);
        Assert.Equal(status, reply.StatusCode);
        Assert.True(reply.Headers.CacheControl?.NoStore);
        Assert.Equal($"\"{version}\"", reply.Headers.ETag?.ToString());
        Assert.Empty(await reply.Content.ReadAsByteArrayAsync(ct));
    }

    private static async Task<JsonElement> Send(HttpClient client, object request, HttpStatusCode status, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync(Equipment + "/actions", request, ct);
        Assert.Equal(status, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }
}
