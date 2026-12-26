using System.Text.Json;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;
using Xunit.Abstractions;

public sealed class AccountHeaderWalletTests(ITestOutputHelper output)
{
    private const string Tower = "/api/arena/tower";
    private const string Shop = "/api/shop/arena";

    [MySqlFact]
    public async Task HeaderTracksTheAuthenticatedWalletAcrossChallengesFirstClearsAndExchanges()
    {
        await using var fixture = await SocialFixture.Create();
        var (activeClient, id) = await fixture.Guest();
        using var active = activeClient;
        var (otherClient, _) = await fixture.Guest();
        using var other = otherClient;
        var starters = InventoryTests.AssertStarters(await InventoryTests.Read(active, default));
        var growth = await SocialFixture.Get(active, "/api/inventory/heroes/" + starters[0] + "/growth");
        Assert.Equal(BattleSkillResolver.DefaultRandomDualChanceBp, growth.GetProperty("baseDualAttackChanceBp").GetInt32());
        await using (var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")))
        {
            await db.OpenAsync();
            using var seed = new MySqlCommand("""
                UPDATE inventory_hero SET stars=6,level=60 WHERE player_id=@player;
                INSERT INTO arena_tower_wallet(player_id,realm_id,currency_id,balance)
                VALUES(@player,'undying-memory','conquest_point',100);
                """, db);
            seed.Parameters.AddWithValue("@player", id);
            await seed.ExecuteNonQueryAsync();
        }

        long initial = await CheckWallet(active, "initial", 5, 100);
        long separate = await CheckWallet(other, "other player", 5, 0);
        var request = new { requestId = SocialFixture.Id(), heroInstanceIds = starters };
        string challenge = Tower + "/stages/1/challenge";
        var opening = await SocialFixture.Post(active, challenge, request);
        long charged = await CheckWallet(active, "challenge", 4, 100);
        Assert.True(charged > initial, "A committed flag debit must advance the wallet revision.");
        await SocialFixture.Post(active, challenge, request);
        Assert.Equal(charged, await CheckWallet(active, "challenge retry", 4, 100));

        await Win(active, opening);
        var tower = await SocialFixture.Get(active, Tower);
        long total = 100 + tower.GetProperty("stages")[0].GetProperty("reward").GetInt64();
        long credited = await CheckWallet(active, "first clear", 4, total);
        Assert.True(credited > charged, "First-clear conquest points must advance the wallet revision.");

        var shop = await SocialFixture.Get(active, Shop);
        long price = shop.GetProperty("offers").EnumerateArray().Single(offer =>
            offer.GetProperty("id").GetString() == "energy").GetProperty("price").GetInt64();
        var purchase = new { offerId = "energy", requestId = SocialFixture.Id(), quantity = 1,
            revision = shop.GetProperty("revision").GetString() };
        var receipt = await SocialFixture.Post(active, "/api/shop/exchanges", purchase);
        Assert.Equal(total - price, receipt.GetProperty("page").GetProperty("balance").GetInt64());
        long spent = await CheckWallet(active, "exchange", 4, total - price);
        Assert.True(spent > credited);
        await SocialFixture.Post(active, "/api/shop/exchanges", purchase);
        Assert.Equal(spent, await CheckWallet(active, "exchange retry", 4, total - price));
        Assert.Equal(separate, await CheckWallet(other, "other player after exchange", 5, 0));
    }

    // 无参数，返回 Task。跨完整周期后保留未满一轮的时间，未满、满额和溢出都使用服务端时钟。
    [MySqlFact]
    public async Task HeaderReportsTheNextEnergyAndFlagTicksFromTheSameSnapshot()
    {
        await using var f = await SocialFixture.Create();
        var (session, player) = await f.Guest();
        using var client = session;
        const string path = "/api/mail/summary";
        var full = await SocialFixture.Get(client, path);
        var energy = full.GetProperty("energy");
        var wallet = full.GetProperty("balances");
        int seconds = energy.GetProperty("recoverySeconds").GetInt32();
        int amount = energy.GetProperty("recoveryAmount").GetInt32();
        Assert.True(seconds > 90 && amount > 0);
        Assert.Equal(3600, wallet.GetProperty("flagRecoverySeconds").GetInt32());
        Assert.False(wallet.TryGetProperty("nextFlagUtc", out var flag) && flag.ValueKind != JsonValueKind.Null);
        Assert.False(energy.TryGetProperty("nextRecoveryUtc", out var date) && date.ValueKind != JsonValueKind.Null);

        await SocialFixture.Post(client, "/api/development/gm/actions",
            new { requestId = SocialFixture.Id(), action = "set", key = "energy", value = 7 });
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var seed = new MySqlCommand("""
            UPDATE player_energy_clock SET recovery_at=TIMESTAMPADD(SECOND,-(recovery_seconds+90),UTC_TIMESTAMP(6))
            WHERE player_id=@p;
            INSERT INTO arena_tower_player(player_id,realm_id,flags,flag_clock)
            VALUES (@p,'undying-memory',1,UTC_TIMESTAMP(6)-INTERVAL 80 MINUTE)
            ON DUPLICATE KEY UPDATE flags=1,flag_clock=UTC_TIMESTAMP(6)-INTERVAL 80 MINUTE;
            """,db);
        seed.Parameters.AddWithValue("@p",player);
        await seed.ExecuteNonQueryAsync();
        var partial = await SocialFixture.Get(client, path);
        var now = partial.GetProperty("serverUtc").GetDateTimeOffset();
        wallet = partial.GetProperty("balances");
        energy = partial.GetProperty("energy");
        Assert.Equal(2, wallet.GetProperty("flags").GetInt32());
        Assert.Equal(7 + amount, energy.GetProperty("balance").GetInt32());
        Assert.InRange((wallet.GetProperty("nextFlagUtc").GetDateTimeOffset() - now).TotalSeconds, 2395d, 2401d);
        Assert.InRange((energy.GetProperty("nextRecoveryUtc").GetDateTimeOffset() - now).TotalSeconds, seconds - 95d, seconds - 89d);
        var next = await SocialFixture.Get(client, path);
        Assert.Equal(wallet.GetProperty("nextFlagUtc").GetString(), next.GetProperty("balances").GetProperty("nextFlagUtc").GetString());
        Assert.Equal(energy.GetProperty("nextRecoveryUtc").GetString(), next.GetProperty("energy").GetProperty("nextRecoveryUtc").GetString());

        await SocialFixture.Post(client, "/api/development/gm/actions",
            new { requestId = SocialFixture.Id(), action = "set", key = "energy", value = 700 });
        using var fill = new MySqlCommand("UPDATE arena_tower_player SET flags=7 WHERE player_id=@p", db);
        fill.Parameters.AddWithValue("@p", player);
        await fill.ExecuteNonQueryAsync();
        var capped = await SocialFixture.Get(client, path);
        Assert.False(capped.GetProperty("balances").TryGetProperty("nextFlagUtc", out flag) && flag.ValueKind != JsonValueKind.Null);
        Assert.False(capped.GetProperty("energy").TryGetProperty("nextRecoveryUtc", out date) && date.ValueKind != JsonValueKind.Null);
    }

    private async Task<long> CheckWallet(HttpClient player, string step, int flags, long conquest)
    {
        var wallet = (await SocialFixture.Get(player, "/api/mail/summary")).GetProperty("balances");
        var tower = await SocialFixture.Get(player, Tower);
        var shop = await SocialFixture.Get(player, Shop);
        Assert.Equal(flags, wallet.GetProperty("flags").GetInt32());
        Assert.Equal(conquest, wallet.GetProperty("conquestPoints").GetInt64());
        Assert.Equal(flags, tower.GetProperty("flags").GetInt32());
        Assert.Equal(conquest, tower.GetProperty("conquestPoints").GetInt64());
        Assert.Equal(conquest, shop.GetProperty("balance").GetInt64());
        foreach (var currency in new[] { "gold", "crystals" })
            Assert.Equal(tower.GetProperty(currency).GetInt64(), wallet.GetProperty(currency).GetInt64());
        long revision = wallet.GetProperty("revision").GetInt64();
        output.WriteLine($"{step}: flags={flags}, conquest={conquest}, wallet revision={revision}");
        return revision;
    }

    private static async Task Win(HttpClient player, JsonElement opening)
    {
        var room = opening.GetProperty("roomId").GetString();
        var state = opening.GetProperty("opening").GetProperty("snapshot");
        for (int i = 0; i < 60 && state.GetProperty("outcome").GetInt32() == 0; i++)
        {
            var units = state.GetProperty("units").EnumerateArray().ToArray();
            var actor = state.GetProperty("currentActorId").GetString();
            var attacker = units.Single(unit => unit.GetProperty("instanceId").GetString() == actor);
            var defender = units.First(unit => unit.GetProperty("isAlive").GetBoolean()
                && unit.GetProperty("slot").GetProperty("side").GetInt32() == (int)BattleSide.Enemy);
            var reply = await SocialFixture.Post(player, Tower + "/battles/" + room + "/commands", new {
                battleId = room, rulesVersion = BattlePreviewFactory.RulesVersion, commandId = SocialFixture.Id(),
                sequence = state.GetProperty("lastCommandSequence").GetUInt64() + 1, actorId = actor,
                skillId = attacker.GetProperty("form").GetProperty("skillIds")[0].GetString(),
                targetId = defender.GetProperty("instanceId").GetString(),
                contentHash = opening.GetProperty("contentHash").GetString()
            });
            Assert.Equal((int)BattleCommandStatus.Accepted, reply.GetProperty("status").GetInt32());
            state = reply.GetProperty("snapshot");
        }
        Assert.Equal((int)BattleOutcome.AllyVictory, state.GetProperty("outcome").GetInt32());
    }
}
