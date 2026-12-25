using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using MySqlConnector;
using AstralOath.Server.Inventory;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

[Collection("Dungeon squads")]
public sealed class HeroFormTests
{
    private const string Base = "c1001";
    private const string Specialty = "c5001";

    private static int Price => SpecialtyCatalog.Cost;
    private static string Path(string instance) => $"/api/inventory/heroes/{instance}/growth";

    private static Task<JsonElement> Grant(HttpClient player, string key, int value, string action = "set") =>
        SocialFixture.Post(player, "/api/development/gm/actions", new { requestId = SocialFixture.Id(), action, key, value });

    private static object Switch(string from = Base, string to = Specialty, int? cost = null, string? id = null) =>
        new { requestId = id ?? SocialFixture.Id(), action = "specialty", expectedHeroId = from, targetHeroId = to, expectedCost = cost ?? Price };

    private static void Check(JsonElement state, string instance, string hero, string target, bool unlocked, int stones)
    {
        Assert.Equal(instance, state.GetProperty("instanceId").GetString());
        Assert.Equal(hero, state.GetProperty("heroId").GetString());
        var quote = state.GetProperty("specialty");
        Assert.Equal(target, quote.GetProperty("targetHeroId").GetString());
        Assert.Equal(unlocked, quote.GetProperty("unlocked").GetBoolean());
        Assert.Equal(hero == Specialty, quote.GetProperty("specialized").GetBoolean());
        Assert.Equal(unlocked ? 0 : Price, quote.GetProperty("cost").GetInt32());
        Assert.Equal(stones, quote.GetProperty("skyStones").GetInt32());
    }

    private static async Task Rejected(HttpClient player, string instance, object request, HttpStatusCode expected)
    {
        using var response = await player.PostAsJsonAsync(Path(instance), request);
        Assert.Equal(expected, response.StatusCode);
    }

    [MySqlFact]
    public async Task AllSpecialtiesRoundTripOnTheirOwnInstance()
    {
        await using var f = await SocialFixture.Create();
        var (session, _) = await f.Guest();
        using var player = session;
        var catalog = AstralOath.Server.Battle.ArenaBattleCatalog.ReadEmbeddedCatalog().Catalog;
        foreach (var row in catalog.specialties)
        {
            Assert.True(SpecialtyCatalog.TryTarget(row.heroId, out var original, out var specialized));
            Assert.True(specialized);
            if (original != Base) await Grant(player, original, 1, "hero");
            string id = await Instance(player, original);
            await Grant(player, "skystones", Price);
            var changed = await SocialFixture.Post(player, Path(id), Switch(original, row.heroId));
            Assert.Equal(row.heroId, changed.GetProperty("heroId").GetString());
            Assert.True(changed.GetProperty("specialty").GetProperty("specialized").GetBoolean());
            Assert.Equal(0, changed.GetProperty("specialty").GetProperty("skyStones").GetInt32());
            var returned = await SocialFixture.Post(player, Path(id), Switch(row.heroId, original, 0));
            Assert.Equal(original, returned.GetProperty("heroId").GetString());
            Assert.Equal(id, returned.GetProperty("instanceId").GetString());
            Assert.True(returned.GetProperty("specialty").GetProperty("unlocked").GetBoolean());
            Assert.Equal(0, returned.GetProperty("specialty").GetProperty("cost").GetInt32());
        }
    }

    [MySqlFact]
    public async Task DuplicateRasPaysOncePerInstanceAndRepeatedOperationNeverToggles()
    {
        await using var f = await SocialFixture.Create();
        var (session, owner) = await f.Guest();
        using var player = session;
        string first = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        await Grant(player, Base, 1, "hero");
        await Grant(player, "skystones", 2 * Price);
        var heroes = (await InventoryTests.Read(player, default)).GetProperty("heroes");
        string second = Assert.Single(heroes.EnumerateArray(), h => h.GetProperty("templateId").GetString() == Base &&
            h.GetProperty("instanceId").GetString() != first).GetProperty("instanceId").GetString()!;
        Check(await SocialFixture.Get(player, Path(first)), first, Base, Specialty, false, 2 * Price);
        var operation = Switch();
        var replies = await Task.WhenAll(SocialFixture.Post(player, Path(first), operation),
            SocialFixture.Post(player, Path(first), operation));
        Assert.All(replies, state => Check(state, first, Specialty, Base, true, Price));
        Check(await SocialFixture.Get(player, Path(second)), second, Base, Specialty, false, Price);
        Check(await SocialFixture.Post(player, Path(first), Switch(Specialty, Base, 0)), first, Base, Specialty, true, Price);
        Check(await SocialFixture.Post(player, Path(first), operation), first, Base, Specialty, true, Price);
        Check(await SocialFixture.Post(player, Path(second), Switch()), second, Specialty, Base, true, 0);
        Check(await SocialFixture.Post(player, Path(first), Switch(cost: 0)), first, Specialty, Base, true, 0);
        Assert.Equal(2, await f.Count($"SELECT COUNT(*) FROM summon_wallet_entry WHERE player_id=@p AND currency='skystones' AND amount=-{Price}", owner));
        Assert.Equal(4, await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='inventory.hero.specialty'", owner));
        foreach (string id in new[] { first, second })
            Assert.Equal(1, await f.Count($"SELECT COUNT(*) FROM inventory_hero_specialty WHERE instance_id=@p AND skystones_paid={Price}", id));
        var after = (await InventoryTests.Read(player, default)).GetProperty("heroes");
        Assert.Equal(4, after.GetArrayLength());
        Assert.Equal(2, after.EnumerateArray().Count(h => h.GetProperty("templateId").GetString() == Specialty));
    }

    // 无参数。返回 Task，确认余额不足、旧报价或越权请求均不改变英雄和余额。
    [MySqlFact]
    public async Task UnderfundedStaleUnpricedOrForeignRequestsCannotChangeShapeOrDebit()
    {
        await using var f = await SocialFixture.Create();
        var (session, owner) = await f.Guest();
        var (foreign, _) = await f.Guest();
        using var player = session;
        using var other = foreign;
        var ids = InventoryTests.AssertStarters(await InventoryTests.Read(player, default));
        await Grant(player, "skystones", 119);
        Check(await SocialFixture.Get(player, Path(ids[0])), ids[0], Base, Specialty, false, 119);
        await Rejected(player, ids[0], Switch(), HttpStatusCode.Conflict);
        await Grant(player, "skystones", 1000);
        await Rejected(player, ids[0], Switch(cost: 1000), HttpStatusCode.Conflict);
        await Rejected(other, ids[0], Switch(), HttpStatusCode.NotFound);
        await Rejected(player, ids[0], Switch(cost: 0), HttpStatusCode.Conflict);
        await Rejected(player, ids[0], new { requestId = SocialFixture.Id(), action = "specialty", expectedHeroId = Base, targetHeroId = Specialty }, HttpStatusCode.Conflict);
        await Rejected(player, ids[0], Switch(to: "c4071"), HttpStatusCode.Conflict);
        await Rejected(player, ids[0], Switch(Specialty, Base, 0), HttpStatusCode.Conflict);
        var ordinary = await SocialFixture.Get(player, Path(ids[1]));
        Assert.False(ordinary.TryGetProperty("specialty", out var quote) && quote.ValueKind != JsonValueKind.Null);
        await Rejected(player, ids[1], Switch("c1005"), HttpStatusCode.Conflict);
        Check(await SocialFixture.Get(player, Path(ids[0])), ids[0], Base, Specialty, false, 1000);
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM summon_wallet_entry WHERE player_id=@p AND currency='skystones' AND amount<0", owner));
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='inventory.hero.specialty'", owner));
    }

    [MySqlFact]
    public async Task OnlyOneOfTwoMatchingQuotesCanSpendAndEachIdBindsTheCompleteQuote()
    {
        await using var f = await SocialFixture.Create();
        var (session, owner) = await f.Guest();
        using var player = session;
        string first = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        await Grant(player, "skystones", 2 * Price);
        string[] keys = [SocialFixture.Id(), SocialFixture.Id()];
        var replies = await Task.WhenAll(keys.Select(id => player.PostAsJsonAsync(Path(first), Switch(id: id))));
        using var success = Assert.Single(replies, r => r.StatusCode == HttpStatusCode.OK);
        using var rejected = Assert.Single(replies, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal("specialty_quote_changed", (await rejected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        string winner = keys[Array.IndexOf(replies, success)];
        await Rejected(player, first, Switch(Specialty, Base, 0, winner), HttpStatusCode.Conflict);
        Check(await SocialFixture.Get(player, Path(first)), first, Specialty, Base, true, Price);
        Assert.Equal(1, await f.Count($"SELECT COUNT(*) FROM summon_wallet_entry WHERE player_id=@p AND currency='skystones' AND amount=-{Price}", owner));
        Assert.Equal(2, await f.Count("SELECT COUNT(*) FROM summon_collection WHERE player_id=@p AND kind='hero' AND template_id IN ('c1001','c5001')", owner));
    }

    [MySqlFact]
    public async Task ExistingSpecialtyCanReturnWithoutBuyingButNeverUnlocksTheStarter()
    {
        await using var f = await SocialFixture.Create();
        var (session, owner) = await f.Guest();
        using var player = session;
        string starter = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        await Grant(player, Specialty, 1, "hero");
        await Grant(player, "skystones", 15);
        var id = await Instance(player, Specialty);
        Check(await SocialFixture.Get(player, Path(id)), id, Specialty, Base, true, 15);
        Check(await SocialFixture.Post(player, Path(id), Switch(Specialty, Base, 0)), id, Base, Specialty, true, 15);
        Check(await SocialFixture.Get(player, Path(starter)), starter, Base, Specialty, false, 15);
        Check(await SocialFixture.Post(player, Path(id), Switch(cost: 0)), id, Specialty, Base, true, 15);
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM inventory_hero_specialty WHERE instance_id=@p AND skystones_paid=0", id));
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM summon_wallet_entry WHERE player_id=@p AND currency='skystones' AND amount<0", owner));
    }

    [MySqlFact]
    public async Task SwitchRefreshesEverySavedSquadAndOnlyVacatesTheConflictingSlot()
    {
        await using var f = await SocialFixture.Create();
        var (session, _) = await f.Guest();
        using var player = session;
        var starters = InventoryTests.AssertStarters(await InventoryTests.Read(player, default));
        string starter = starters[0], ally = starters[1];
        await Grant(player, Specialty, 1, "hero");
        var other = await Instance(player, Specialty);
        string[] modes = ["/api/arena/tower/squads", "/api/dungeons/squads"];
        string[][] teams = [[starter, "", other, ally], [other, "", ally, starter], ["", other, "", ally]];
        foreach (string mode in modes)
        for (int i = 0; i < teams.Length; i++)
        {
            using var saved = await player.PutAsJsonAsync(mode + "/" + (i + 1),
                new { number = i + 1, name = "转职", heroInstanceIds = teams[i] });
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }
        async Task Verify(bool refreshed)
        {
            foreach (string mode in modes)
            {
                var list = (await SocialFixture.Get(player, mode)).GetProperty("squads");
                for (int i = 0; i < teams.Length; i++)
                {
                    var expected = teams[i].Select(id => refreshed && i < 2 && id == other ? "" : id).ToArray();
                    Assert.Equal(expected, list[i].GetProperty("heroInstanceIds").Deserialize<string[]>());
                }
            }
        }
        using var failed = await player.PostAsJsonAsync(Path(starter), Switch());
        Assert.Equal(HttpStatusCode.Conflict, failed.StatusCode);
        await Verify(false);
        await Grant(player, "skystones", Price);
        var operation = Switch();
        Check(await SocialFixture.Post(player, Path(starter), operation), starter, Specialty, Base, true, 0);
        await Verify(true);
        Check(await SocialFixture.Get(player, Path(other)), other, Specialty, Base, true, 0);
        Check(await SocialFixture.Post(player, Path(starter), Switch(Specialty, Base, 0)), starter, Base, Specialty, true, 0);
        await Verify(true);
    }

    private static async Task<string> Instance(HttpClient player, string hero)
    {
        var list = (await InventoryTests.Read(player, default)).GetProperty("heroes");
        return Assert.Single(list.EnumerateArray(), entry => entry.GetProperty("templateId").GetString() == hero)
            .GetProperty("instanceId").GetString()!;
    }

    [MySqlFact]
    public async Task GrowthAndRanksStayOnOriginalInstanceAndTrialSeesOnlyCurrentSlots()
    {
        await using var f = await SocialFixture.Create();
        var (session, owner) = await f.Guest();
        using var player = session;
        string id = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        await Grant(player, "skystones", Price);
        var gm = await Grant(player, "ef317", 1, "artifact");
        var artifacts = await SocialFixture.Get(player, "/api/inventory/artifacts");
        string artifactId = artifacts.GetProperty("artifacts")[0].GetProperty("instanceId").GetString()!;
        await SocialFixture.Post(player, "/api/inventory/artifacts/" + artifactId + "/equip",
            new { requestId = SocialFixture.Id(), heroInstanceId = id });
        await Grant(player, gm.GetProperty("equipment")[0].GetString()!, 1, "equipment");
        var gear = await SocialFixture.Get(player, "/api/inventory/equipment");
        var piece = gear.GetProperty("items")[0];
        await SocialFixture.Post(player, "/api/inventory/equipment/actions", new
        {
            requestId = SocialFixture.Id(), action = "equip", heroInstanceId = id, slot = piece.GetProperty("slot").GetString(),
            instanceId = piece.GetProperty("instanceId").GetString(), expectedVersion = gear.GetProperty("version").GetInt64()
        });
        await Grant(player, "gold", 2000000);
        await Grant(player, "ma_moragora1", 100);
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var setup = new MySqlCommand("""
            UPDATE inventory_hero SET level=24,stars=5 WHERE instance_id=@id;
            INSERT INTO inventory_hero_growth(instance_id,experience,awakenings) VALUES(@id,17,3);
            INSERT INTO inventory_hero_skill(instance_id,skill_id,skill_rank)
                VALUES(@id,'c1001.s1',1),(@id,'c1001.s2',2),(@id,'c1001.s3',3);
            """, db);
        setup.Parameters.AddWithValue("@id", id);
        await setup.ExecuteNonQueryAsync();
        var inventory = f.Factory.Services.GetRequiredService<InventoryStore>();
        async Task Verify(string template, int[] ranks)
        {
            var state = await SocialFixture.Get(player, Path(id));
            Assert.Equal(17, state.GetProperty("xp").GetInt32());
            var trial = Assert.Single(await inventory.ReadTrialFormation(owner, [id], default));
            Assert.Equal(template, trial.HeroId);
            Assert.Equal(24, trial.Level);
            Assert.Equal(5, trial.Stars);
            Assert.Equal(3, trial.Awakenings);
            Assert.NotNull(trial.Artifact);
            Assert.Single(trial.Equipment);
            Assert.Equal(3, trial.SkillRanks.Count);
            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(ranks[i], state.GetProperty("skills")[i].GetProperty("rank").GetInt32());
                Assert.Equal(ranks[i], trial.SkillRanks[template + ".s" + (i + 1)]);
            }
        }
        await SocialFixture.Post(player, Path(id), Switch());
        await Verify(Specialty, [1, 2, 3]);
        var rank = new { requestId = SocialFixture.Id(), action = "skill", skillId = Specialty + ".s1" };
        await SocialFixture.Post(player, Path(id), rank);
        await SocialFixture.Post(player, Path(id), Switch(Specialty, Base, 0));
        await Verify(Base, [2, 2, 3]);
    }

    [MySqlFact]
    public async Task RankMismatchRollsBackWalletUnlockTemplateAndOperationBeforeRetry()
    {
        await using var f = await SocialFixture.Create();
        var (session, owner) = await f.Guest();
        using var player = session;
        string hero = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        await Grant(player, "skystones", Price);
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        // Introduce an inconsistent inactive rank on this test instance, detected by the final
        // growth read after the debit, form change, unlock and collection inserts.
        using var stale = new MySqlCommand("""
            INSERT INTO inventory_hero_skill(instance_id,skill_id,skill_rank) VALUES(@id,'c5001.s1',1)
            """, db);
        stale.Parameters.AddWithValue("@id", hero);
        await stale.ExecuteNonQueryAsync();
        string key = SocialFixture.Id();
        var request = Switch(id: key);
        await Rejected(player, hero, request, HttpStatusCode.ServiceUnavailable);
        Check(await SocialFixture.Get(player, Path(hero)), hero, Base, Specialty, false, Price);
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM inventory_hero_specialty WHERE instance_id=@p", hero));
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM inventory_artifact_operation WHERE request_id=@p", key));
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM summon_wallet_entry WHERE player_id=@p AND amount<0", owner));
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM summon_collection WHERE player_id=@p AND template_id='c5001'", owner));
        stale.CommandText = "DELETE FROM inventory_hero_skill WHERE instance_id=@id AND skill_id='c5001.s1'";
        await stale.ExecuteNonQueryAsync();
        Check(await SocialFixture.Post(player, Path(hero), request), hero, Specialty, Base, true, 0);
    }

    [MySqlFact]
    public async Task ExistingGrowthReceiptStillMatchesWhenClientSendsDefaultSpecialtyFields()
    {
        await using var f = await SocialFixture.Create();
        var (session, owner) = await f.Guest();
        using var player = session;
        string instanceId = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        var request = new
        {
            RequestId = SocialFixture.Id(), Action = "skill", ItemId = (string?)null, Quantity = 0,
            SkillId = "c1001.s1", Materials = (object?)null
        };
        byte[] digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { kind = "hero.growth", instanceId, request }));
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var seed = new MySqlCommand("""
            INSERT INTO inventory_artifact_operation(player_id,realm_id,request_id,fingerprint,created_at)
            VALUES(@owner,'undying-memory',@key,@digest,UTC_TIMESTAMP(6));
            """, db);
        seed.Parameters.AddWithValue("@key", request.RequestId);
        seed.Parameters.AddWithValue("@owner", owner);
        seed.Parameters.AddWithValue("@digest", digest);
        await seed.ExecuteNonQueryAsync();
        var retry = await SocialFixture.Post(player, Path(instanceId), new
        {
            request.RequestId, request.Action, request.SkillId, expectedHeroId = "", targetHeroId = "", expectedCost = 0
        });
        Assert.Equal(0, retry.GetProperty("skills")[0].GetProperty("rank").GetInt32());
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='inventory.hero.skill'", owner));
    }
}
