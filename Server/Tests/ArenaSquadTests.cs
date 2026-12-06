using System.Net;
using System.Net.Http.Json;
using AstralOath.Server.Entry;
using MySqlConnector;
using Xunit;

public sealed class ArenaSquadTests
{
    private const string Path = "/api/arena/tower/squads";

    [MySqlFact]
    public async Task RankBoundariesIncludeExactThresholdAndCap()
    {
        await using var fixture = await SocialFixture.Create();
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        var rank = await PlayerRank.Read(db, null, default);
        Assert.Equal(1,rank.Level(0));
        for(int level=2;level<=70;level++)
        {
            long threshold=rank.ExperienceAtRank[level-1];
            Assert.Equal(level-1,rank.Level(threshold-1));
            Assert.Equal(level,rank.Level(threshold));
        }
        Assert.Equal(70,rank.Level(long.MaxValue));
        Assert.Equal(150, rank.NaturalEnergyCap(4));
        Assert.Equal(161, rank.NaturalEnergyCap(5));
        Assert.Equal(312, rank.NaturalEnergyCap(70));
        Assert.Equal(0L, rank.RankEnergyGrant(5, 5));
        Assert.Equal(75L, rank.RankEnergyGrant(1, 2));
        Assert.Equal(81L, rank.RankEnergyGrant(4, 5));
        Assert.Equal(312L, rank.RankEnergyGrant(2, 6));
    }

    [MySqlFact]
    public async Task RankLimitFollowsTheConfiguredLevelRows()
    {
        await using var fixture = await SocialFixture.Create();
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        using var addRank = new MySqlCommand("""
            INSERT INTO player_rank_level_config (`rank`, experience, energy_cap) VALUES (71, 77000000, 320)
            """, db, tx);
        await addRank.ExecuteNonQueryAsync();

        var rank = await PlayerRank.Read(db, tx, default);
        Assert.Equal(77_000_000L, rank.Maximum);
        Assert.Equal(71, rank.Level(long.MaxValue));
        Assert.Equal(320, rank.NaturalEnergyCap(71));
        Assert.Equal(316L, rank.RankEnergyGrant(69, 71));
        await tx.RollbackAsync();
    }

    [MySqlFact]
    public async Task RenameAcceptsSixteenAsciiOrFourteenMixedCharactersAndKeepsLastValidName()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, _) = await fixture.Guest();
        using var client = account;
        foreach (var (name, tooLong) in new[]
        {
            (new string('A', 16), new string('A', 17)),
            (new string('队', 14), new string('队', 15)),
            ("队" + new string('A', 13), "队" + new string('A', 14)),
            (new string('队', 13) + "🌟", new string('队', 14) + "🌟"),
            (new string('队', 12) + "x\u0308", new string('队', 13) + "x\u0308")
        })
        {
            using var accepted = await Rename(name);
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
            using var refused = await Rename(tooLong);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            var roster = await SocialFixture.Get(client, Path);
            Assert.Equal(name, roster.GetProperty("squads")[0].GetProperty("name").GetString());
        }

        Task<HttpResponseMessage> Rename(string name) => client.PutAsJsonAsync(Path + "/1",
            new { number = 1, name, heroInstanceIds = new[] { "", "", "", "" } });
    }

    [MySqlFact]
    public async Task OwnedSquadsPreserveEmptySlotsNamesAndSelectionAcrossRestart()
    {
        await using var fixture = await SocialFixture.Create();
        var (a, _) = await fixture.Guest(); using var owner = a;
        var (b, _) = await fixture.Guest(); using var stranger = b;
        var initial = await SocialFixture.Get(owner, Path);
        Assert.Equal(1, initial.GetProperty("selectedSquad").GetInt32());
        var squads = initial.GetProperty("squads").EnumerateArray().ToArray();
        Assert.Equal(10, squads.Length);
        for (int i = 0; i < squads.Length; i++)
        {
            Assert.Equal($"默认队伍{i + 1}", squads[i].GetProperty("name").GetString());
            Assert.All(squads[i].GetProperty("heroInstanceIds").EnumerateArray(), s => Assert.Equal("", s.GetString()));
        }
        var hero = InventoryTests.AssertStarters(await InventoryTests.Read(owner, default))[0];
        var edit = new { number = 10, name = "新手二队", heroInstanceIds = new[] { "", "", hero, "" } };
        Assert.True((await owner.PutAsJsonAsync(Path + "/10", edit)).IsSuccessStatusCode);
        Assert.True((await owner.PutAsJsonAsync(Path + "/selected/10", new {})).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PutAsJsonAsync(Path + "/10", edit)).StatusCode);
        await using var reboot = fixture.Restart();
        using var reopened = reboot.CreateClient();
        reopened.DefaultRequestHeaders.Authorization = owner.DefaultRequestHeaders.Authorization;
        var saved = await SocialFixture.Get(reopened, Path);
        Assert.Equal(10, saved.GetProperty("selectedSquad").GetInt32());
        Assert.Equal("新手二队", saved.GetProperty("squads")[9].GetProperty("name").GetString());
        Assert.Equal(hero, saved.GetProperty("squads")[9].GetProperty("heroInstanceIds")[2].GetString());
        var add = await SocialFixture.Post(owner, Path, new { number = 11 });
        Assert.Equal(11, add.GetProperty("squads").GetArrayLength());
        var retry = await SocialFixture.Post(owner, Path, new { number = 11 });
        Assert.Equal(11, retry.GetProperty("squads").GetArrayLength());
        Assert.Equal(10, (await SocialFixture.Get(stranger, Path)).GetProperty("squads").GetArrayLength());
        var challenge = new { requestId = SocialFixture.Id(), heroInstanceIds = edit.heroInstanceIds };
        var invitation = await SocialFixture.Post(owner, "/api/arena/tower/stages/1/challenge", challenge);
        var allies = invitation.GetProperty("opening").GetProperty("snapshot").GetProperty("units").EnumerateArray();
        var ally = Assert.Single(allies, u => u.GetProperty("slot").GetProperty("side").GetInt32() == 0);
        Assert.Equal(3,ally.GetProperty("slot").GetProperty("position").GetInt32());
        var page = await SocialFixture.Get(owner, "/api/arena/tower");
        Assert.Equal(4, page.GetProperty("flags").GetInt32());
        Assert.Equal(1, page.GetProperty("playerRank").GetInt32());
        await SocialFixture.Post(owner, "/api/arena/tower/stages/1/challenge", challenge);
        Assert.Equal(4, (await SocialFixture.Get(owner, "/api/arena/tower")).GetProperty("flags").GetInt32());
    }
}
