using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.ArenaTower;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

[Collection("Rank energy settings")]
public sealed class RankEnergyTests
{
    private const string SummaryPath = "/api/mail/summary";
    private const string TowerPath = "/api/arena/tower";
    private static string Database => Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;

    [MySqlFact]
    public async Task NewAccountStartsAtRankOneCapAndRetriedReadsDoNotGrantAgain()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, player) = await fixture.Guest();
        using var client = account;
        await using var db = new MySqlConnection(Database);
        await db.OpenAsync();

        var energy = await Energy(client);

        Assert.Equal(150, Balance(energy));
        Assert.Equal(150, energy.GetProperty("naturalCap").GetInt32());
        Assert.Equal(1_000_000_000, energy.GetProperty("absoluteCap").GetInt32());
        Assert.True(await RecoveryPaused(db, player));
        var retry = await Energy(client);
        Assert.Equal(150, Balance(retry));
        Assert.Equal(Revision(energy), Revision(retry));
    }

    [MySqlFact]
    public async Task LiveRankOneCapSetsNewStartingEnergyAndPreservesExistingBalance()
    {
        await using var fixture = await SocialFixture.Create();
        var (existingAccount, _) = await fixture.Guest();
        using var existing = existingAccount;
        await using var db = new MySqlConnection(Database);
        await db.OpenAsync();
        var initial = await Energy(existing);
        int formerCap = initial.GetProperty("naturalCap").GetInt32();

        try
        {
            await Execute(db, "UPDATE player_rank_level_config SET energy_cap=35 WHERE `rank`=1");
            var (newAccount, player) = await fixture.Guest();
            using var newcomer = newAccount;
            var after = await Energy(newcomer);
            Assert.Equal(35, after.GetProperty("naturalCap").GetInt32());
            Assert.Equal(35, Balance(after));
            Assert.True(await RecoveryPaused(db, player));

            var existingAfter = await Energy(existing);
            Assert.Equal(35, existingAfter.GetProperty("naturalCap").GetInt32());
            Assert.Equal(Balance(initial), Balance(existingAfter));
        }
        finally
        {
            await Execute(db, "UPDATE player_rank_level_config SET energy_cap=@cap WHERE `rank`=1", ("@cap", formerCap));
        }
    }

    [MySqlFact]
    public async Task ParallelReadsSettleOnlyCompleteRecoveryIntervalsOnce()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, player) = await fixture.Guest();
        using var client = account;
        await using var db = new MySqlConnection(Database);
        await db.OpenAsync();
        await SetEnergy(client, 75);
        var initial = await Energy(client);

        await BackdateRecovery(db, player, 180);
        var beforeTick = await Energy(client);
        Assert.Equal(75, Balance(beforeTick));
        Assert.Equal(Revision(initial), Revision(beforeTick));

        await BackdateRecovery(db, player, 480);
        var snapshots = await Task.WhenAll(Energy(client), Energy(client));
        Assert.All(snapshots, snapshot => Assert.Equal(77, Balance(snapshot)));
        Assert.True(Revision(snapshots[0]) > Revision(initial));
        Assert.Equal(Revision(snapshots[0]), Revision(snapshots[1]));
        Assert.Equal(77, Balance(await Energy(client)));
    }

    [MySqlFact]
    public async Task RestartSettlesDowntimeFromSavedClockAndPreservesPartialIntervals()
    {
        foreach (var (starting, downtime, expected) in new[]
        {
            (75, 180, 75),
            (75, 10_830, 120),
            (148, 10_830, 150),
            (761, 10_830, 761)
        })
        {
            await using var fixture = await SocialFixture.Create();
            var (client, player) = await fixture.Guest();
            await SetEnergy(client, starting);
            var authorization = client.DefaultRequestHeaders.Authorization;
            client.Dispose();
            await fixture.Factory.DisposeAsync();

            await using var db = new MySqlConnection(Database);
            await db.OpenAsync();
            using var anchor = new MySqlCommand(
                "SELECT recovery_at FROM player_energy_clock WHERE player_id=@player AND realm_id='undying-memory'", db);
            anchor.Parameters.AddWithValue("@player", player);
            if (starting < 150) await BackdateRecovery(db, player, downtime);
            object? saved = await anchor.ExecuteScalarAsync();

            await using var restarted = fixture.Restart();
            using var returned = restarted.CreateBattleClient();
            returned.DefaultRequestHeaders.Authorization = authorization;
            var snapshots = await Task.WhenAll(Energy(returned), Energy(returned));
            Assert.All(snapshots, energy => Assert.Equal(expected, Balance(energy)));
            Assert.Equal(Revision(snapshots[0]), Revision(snapshots[1]));
            Assert.Equal(expected, Balance(await Energy(returned)));

            object? after = await anchor.ExecuteScalarAsync();
            if (expected >= 150)
                Assert.Equal(DBNull.Value, after);
            else
                Assert.Equal(Assert.IsType<DateTime>(saved).AddSeconds(downtime / 240 * 240), after);
        }
    }

    [MySqlFact]
    public async Task NaturalRecoveryStopsAtCapButMailCanOverflowAndGmRestartsTheClock()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, player) = await fixture.Guest();
        using var client = account;
        await using var db = new MySqlConnection(Database);
        await db.OpenAsync();

        await SetEnergy(client, 148);
        await BackdateRecovery(db, player, 720);
        Assert.Equal(150, Balance(await Energy(client)));
        Assert.True(await RecoveryPaused(db, player));

        await SetEnergy(client, 149);
        string delivery = await MailTransactionTests.Send(client, "standard", default,
            new[] { new { kind = "energy", key = "energy", quantity = 2 } });
        var claim = new { requestId = SocialFixture.Id(), deliveryId = delivery };
        await SocialFixture.Post(client, "/api/mail/claim", claim);
        await SocialFixture.Post(client, "/api/mail/claim", claim);
        Assert.Equal(151, Balance(await Energy(client)));
        Assert.True(await RecoveryPaused(db, player));

        await SetEnergy(client, 140);
        Assert.Equal(140, Balance(await Energy(client)));
        Assert.False(await RecoveryPaused(db, player));
        await BackdateRecovery(db, player, 240);
        Assert.Equal(141, Balance(await Energy(client)));
    }

    [MySqlFact]
    public async Task LiveCapAndIntervalApplyWithoutPayingOldTimeAtTheNewRate()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, player) = await fixture.Guest();
        using var client = account;
        await using var db = new MySqlConnection(Database);
        await db.OpenAsync();
        await SetEnergy(client, 75);
        var initial = await Energy(client);
        var oldInterval = await ReadNumber(db, "SELECT recovery_seconds FROM player_rank_rule WHERE id=1");
        var oldCap = initial.GetProperty("naturalCap").GetInt32();
        Assert.Equal(240, oldInterval);
        Assert.Equal(150, oldCap);

        try
        {
            await BackdateRecovery(db, player, 500);
            await WriteLiveConfig(db, interval: 120, cap: 149);
            var updated = await Energy(client);
            Assert.Equal(77, Balance(updated));
            Assert.Equal(149, updated.GetProperty("naturalCap").GetInt32());
            Assert.True(Revision(updated) > Revision(initial));

            await BackdateRecovery(db, player, 120);
            Assert.Equal(78, Balance(await Energy(client)));
        }
        finally
        {
            await WriteLiveConfig(db, oldInterval, oldCap);
        }
    }

    [MySqlFact]
    public async Task CapOnlyReloadKeepsAStartedRecoveryPeriod()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, player) = await fixture.Guest();
        using var client = account;
        await using var db = new MySqlConnection(Database);
        await db.OpenAsync();
        await SetEnergy(client, 75);
        var initial = await Energy(client);
        int oldCap = initial.GetProperty("naturalCap").GetInt32();
        await BackdateRecovery(db, player, 180);
        using var anchor = new MySqlCommand(
            "SELECT recovery_at FROM player_energy_clock WHERE player_id=@player", db);
        anchor.Parameters.AddWithValue("@player", player);
        var started = await anchor.ExecuteScalarAsync();
        try
        {
            await Execute(db, "UPDATE player_rank_level_config SET energy_cap=@cap WHERE `rank`=1",
                ("@cap", oldCap - 1));
            var changed = await Energy(client);
            Assert.Equal(oldCap - 1, changed.GetProperty("naturalCap").GetInt32());
            Assert.Equal(Balance(initial), Balance(changed));
            Assert.Equal(started, await anchor.ExecuteScalarAsync());
        }
        finally
        {
            await Execute(db, "UPDATE player_rank_level_config SET energy_cap=@cap WHERE `rank`=1", ("@cap", oldCap));
        }
    }

    [MySqlFact]
    public async Task ArenaVictoriesGrantTenExperienceAtEveryStageWithoutAFirstClearBonus()
    {
        await using var fixture = await SocialFixture.Create();
        await using var db = new MySqlConnection(Database);
        await db.OpenAsync();
        var rules = await PlayerRank.Read(db, null, default);

        Assert.All(new TowerCatalog().Stages, stage =>
        {
            Assert.Equal(10L, rules.VictoryExperience(stage.Stage, true));
            Assert.Equal(10L, rules.VictoryExperience(stage.Stage, false));
        });
    }

    [MySqlFact]
    public async Task ValidLiveArenaCoefficientsCanProduceAwardsLargerThanInt32()
    {
        await using var fixture = await SocialFixture.Create();
        await using var db = new MySqlConnection(Database);
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        using var seed = new MySqlCommand("""
            UPDATE player_rank_rule SET victory_base=300, victory_per_stage=2147483647,
                first_clear_base=600, first_clear_stage_squared=100 WHERE id=1
            """, db, tx);
        await seed.ExecuteNonQueryAsync();
        var config = await PlayerRank.Read(db, tx, default);
        Assert.Equal(2_147_484_647L, config.VictoryExperience(1, true));
        await tx.RollbackAsync();
    }

    [MySqlFact]
    public async Task ArenaSettlementPaysHalfOfEachCrossedCapOnceAndKeepsExperienceAboveMaximumRank()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, player) = await fixture.Guest();
        using var client = account;
        await using var db = new MySqlConnection(Database);
        await db.OpenAsync();
        var heroIds = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        await Execute(db, "UPDATE inventory_hero SET stars=6,level=60 WHERE player_id=@player", ("@player", player));
        var oldVictoryBase = await ReadNumber(db, "SELECT victory_base FROM player_rank_rule WHERE id=1");
        Assert.Equal(150, Balance(await Energy(client)));

        try
        {
            await Execute(db, "UPDATE player_rank_rule SET victory_base=3800 WHERE id=1");
            string crossingBattle = await WinStageOneAndReplayFinalCommand(client, heroIds);
            await AssertRankUpReceipt(client, crossingBattle, 1, 5, 150, 161, 306);
            var rankFive = await ProfileRank(client);
            Assert.Equal(5, rankFive.GetProperty("value").GetInt32());
            Assert.Equal(3800, rankFive.GetProperty("experience").GetInt64());
            var crossing = await Energy(client);
            Assert.Equal(161, crossing.GetProperty("naturalCap").GetInt32());
            Assert.Equal(456, Balance(crossing));
            Assert.True(await RecoveryPaused(db, player));

            await Execute(db, "UPDATE player_rank_level_config SET experience=3801 WHERE `rank`=5");
            Assert.Equal(4, (await ProfileRank(client)).GetProperty("value").GetInt32());
            await AssertRankUpReceipt(client, crossingBattle, 1, 5, 150, 161, 306);
            await Execute(db, "UPDATE player_rank_level_config SET experience=3800 WHERE `rank`=5");
            Assert.Equal(5, (await ProfileRank(client)).GetProperty("value").GetInt32());
            Assert.Equal(Balance(crossing), Balance(await Energy(client)));

            await Execute(db, "UPDATE player_rank_progress SET experience=70499999 WHERE player_id=@player", ("@player", player));
            string maximumBattle = await WinStageOneAndReplayFinalCommand(client, heroIds);
            await AssertRankUpReceipt(client, maximumBattle, 69, 70, 300, 312, 156);
            var maximum = await ProfileRank(client);
            Assert.Equal(70, maximum.GetProperty("value").GetInt32());
            Assert.Equal(70_499_999L + 3_800, maximum.GetProperty("experience").GetInt64());
            var maximumEnergy = await Energy(client);
            Assert.Equal(312, maximumEnergy.GetProperty("naturalCap").GetInt32());
            Assert.Equal(612, Balance(maximumEnergy));
        }
        finally
        {
            await Execute(db, "UPDATE player_rank_rule SET victory_base=@base WHERE id=1", ("@base", oldVictoryBase));
            await Execute(db, "UPDATE player_rank_level_config SET experience=3800 WHERE `rank`=5");
        }
    }

    [MySqlFact]
    public async Task RankUpReceiptIsBoundToItsOwnerAndKeepsTheActualCappedCredit()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, player) = await fixture.Guest();
        var (otherAccount, _) = await fixture.Guest();
        using var client = account;
        using var other = otherAccount;
        await using var db = new MySqlConnection(Database);
        await db.OpenAsync();
        var heroIds = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        await Execute(db, "UPDATE inventory_hero SET stars=6,level=60 WHERE player_id=@player", ("@player", player));
        await SetEnergy(client, 999_999_970);
        await Execute(db, """
            INSERT INTO player_rank_progress(player_id, realm_id, experience) VALUES (@player, @realm, 890)
            """, ("@player", player), ("@realm", EntryEndpoints.RealmId));

        string battle = await WinStageOneAndReplayFinalCommand(client, heroIds);
        Assert.Equal(900L, (await ProfileRank(client)).GetProperty("experience").GetInt64());
        await AssertRankUpReceipt(client, battle, 1, 2, 150, 150, 30);
        Assert.Equal(1_000_000_000, Balance(await Energy(client)));

        await SetEnergy(client, 15);
        await AssertRankUpReceipt(client, battle, 1, 2, 150, 150, 30);
        using var denied = await other.GetAsync($"{TowerPath}/battles/{battle}/rank-up");
        Assert.Equal(System.Net.HttpStatusCode.NotFound, denied.StatusCode);
    }

    private static async Task AssertRankUpReceipt(HttpClient client, string battle, int previousRank, int currentRank,
        int previousCap, int currentCap, int energyCredit)
    {
        var receipt = await SocialFixture.Get(client, $"{TowerPath}/battles/{battle}/rank-up");
        Assert.Equal(previousRank, receipt.GetProperty("previousRank").GetInt32());
        Assert.Equal(currentRank, receipt.GetProperty("currentRank").GetInt32());
        Assert.Equal(previousCap, receipt.GetProperty("previousCap").GetInt32());
        Assert.Equal(currentCap, receipt.GetProperty("currentCap").GetInt32());
        Assert.Equal(energyCredit, receipt.GetProperty("energyCredit").GetInt32());
    }

    private static async Task<JsonElement> Energy(HttpClient client) =>
        (await SocialFixture.Get(client, SummaryPath)).GetProperty("energy");

    private static async Task<JsonElement> ProfileRank(HttpClient client) =>
        (await SocialFixture.Get(client, "/api/profile/me")).GetProperty("rank");

    private static int Balance(JsonElement energy) => energy.GetProperty("balance").GetInt32();
    private static long Revision(JsonElement energy) => energy.GetProperty("revision").GetInt64();

    private static async Task SetEnergy(HttpClient client, int amount) =>
        await SocialFixture.Post(client, "/api/development/gm/actions",
            new { requestId = SocialFixture.Id(), action = "set", key = "energy", value = amount });

    private static async Task BackdateRecovery(MySqlConnection db, string player, int seconds) =>
        Assert.Equal(1, await Execute(db, """
            UPDATE player_energy_clock SET recovery_at=TIMESTAMPADD(SECOND,@offset,UTC_TIMESTAMP(6)) WHERE player_id=@player
            """, ("@offset", -seconds), ("@player", player)));

    private static async Task<bool> RecoveryPaused(MySqlConnection db, string player) =>
        await ReadNumber(db, "SELECT recovery_at IS NULL FROM player_energy_clock WHERE player_id=@player", ("@player", player)) == 1;

    private static async Task WriteLiveConfig(MySqlConnection db, int interval, int cap)
    {
        await using var tx = await db.BeginTransactionAsync();
        await using var settings = new MySqlCommand("UPDATE player_rank_rule SET recovery_seconds=@value WHERE id=1", db, tx);
        settings.Parameters.AddWithValue("@value", interval);
        await settings.ExecuteNonQueryAsync();
        await using var level = new MySqlCommand("UPDATE player_rank_level_config SET energy_cap=@value WHERE `rank`=1", db, tx);
        level.Parameters.AddWithValue("@value", cap);
        await level.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    private static async Task<int> Execute(MySqlConnection db, string sql, params (string Name, object Value)[] parameters)
    {
        using var query = new MySqlCommand(sql, db);
        foreach (var (name, value) in parameters)
            query.Parameters.AddWithValue(name, value);
        return await query.ExecuteNonQueryAsync();
    }

    private static async Task<int> ReadNumber(MySqlConnection db, string sql, params (string Name, object Value)[] parameters)
    {
        using var query = new MySqlCommand(sql, db);
        foreach (var (name, value) in parameters)
            query.Parameters.AddWithValue(name, value);
        return Convert.ToInt32(await query.ExecuteScalarAsync());
    }

    private static async Task<string> WinStageOneAndReplayFinalCommand(HttpClient client, string[] heroIds)
    {
        var invitation = await SocialFixture.Post(client, TowerPath + "/stages/1/challenge",
            new { requestId = SocialFixture.Id(), heroInstanceIds = heroIds });
        string battleId = invitation.GetProperty("roomId").GetString()!;
        string path = $"{TowerPath}/battles/{battleId}/commands";
        var snapshot = invitation.GetProperty("opening").GetProperty("snapshot");
        for (int turn = 0; turn < 40; turn++)
        {
            Assert.Equal((int)BattleOutcome.InProgress, snapshot.GetProperty("outcome").GetInt32());
            string actorId = snapshot.GetProperty("currentActorId").GetString()!;
            var actors = snapshot.GetProperty("units").EnumerateArray().ToArray();
            var actor = actors.Single(unit => unit.GetProperty("instanceId").GetString() == actorId);
            var enemy = actors.First(unit => unit.GetProperty("isAlive").GetBoolean() &&
                unit.GetProperty("slot").GetProperty("side").GetInt32() == (int)BattleSide.Enemy);
            var command = new
            {
                battleId, rulesVersion = BattlePreviewFactory.RulesVersion,
                sequence = 1 + snapshot.GetProperty("lastCommandSequence").GetUInt64(), commandId = SocialFixture.Id(), actorId,
                skillId = actor.GetProperty("form").GetProperty("skillIds")[0].GetString(),
                targetId = enemy.GetProperty("instanceId").GetString(),
                contentHash = invitation.GetProperty("contentHash").GetString()
            };
            var result = await SocialFixture.Post(client, path, command);
            Assert.Equal((int)BattleCommandStatus.Accepted, result.GetProperty("status").GetInt32());
            snapshot = result.GetProperty("snapshot");
            if (snapshot.GetProperty("outcome").GetInt32() == (int)BattleOutcome.AllyVictory)
            {
                var replay = await SocialFixture.Post(client, path, command);
                Assert.Equal((int)BattleOutcome.AllyVictory, replay.GetProperty("snapshot").GetProperty("outcome").GetInt32());
                return battleId;
            }
        }
        throw new InvalidOperationException("The fully leveled starter formation did not complete stage one.");
    }
}

[CollectionDefinition("Rank energy settings", DisableParallelization = true)]
public sealed class RankEnergySettingsCollection;
