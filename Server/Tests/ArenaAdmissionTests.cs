using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

public sealed class ArenaAdmissionTests
{
    /// <summary>
    /// 参数 fixture 为隔离服、player 为测试账号，rank 为账号等级，count 为可选模板数，noise 为是否附带重复和未开放英雄。
    /// 返回 Task，按实际等级曲线及当前选禁目录准备名册，不跳过模拟战入口。
    /// </summary>
    internal static async Task Qualify(SocialFixture fixture, string player, int rank = 40, int count = 10, bool noise = false)
    {
        var catalog = fixture.Factory.Services.GetRequiredService<ArenaBattleCatalog>();
        var ids = catalog.EligibleHeroIds.Take(count).ToList();
        Assert.Equal(count, ids.Count);
        if (noise)
        {
            Assert.False(catalog.IsSelectable("c1034"));
            ids.Add(ids[0]);
            ids.Add("c1034");
        }
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var seed = new MySqlCommand("""
            INSERT INTO player_rank_progress(player_id,realm_id,experience)
            SELECT @player,@realm,experience FROM player_rank_level_config WHERE `rank`=@rank;
            INSERT INTO inventory_capacity(player_id,realm_id,starter_granted) VALUES(@player,@realm,TRUE);
            INSERT INTO inventory_hero(instance_id,player_id,realm_id,template_id,level,stars)
            SELECT REPLACE(UUID(),'-',''),@player,@realm,j.id,1,3 FROM JSON_TABLE(@ids,'$[*]' COLUMNS(id CHAR(5) PATH '$')) j;
            """, db);
        seed.Parameters.AddWithValue("@player", player);
        seed.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        seed.Parameters.AddWithValue("@rank", rank);
        seed.Parameters.AddWithValue("@ids", JsonSerializer.Serialize(ids));
        await seed.ExecuteNonQueryAsync();
    }

    /// <summary>无参数。返回 Task，检查 39 级且角色达标、40 级但角色不足两条拒绝路径。</summary>
    [MySqlFact]
    public async Task AdmissionRefusesUnderLevelOrTooFewDistinctAvailableHeroes()
    {
        await CheckRequirements(39, 10);
        await CheckRequirements(40, 9);
    }

    /// <summary>参数 rank 为账号等级、count 为可选模板数。返回 Task，验证门槛同时约束目录、恢复、创建及加入，普通竞技场保持开放。</summary>
    private static async Task CheckRequirements(int rank, int count)
    {
        await using var fixture = await SocialFixture.Create();
        var (client, player) = await fixture.Guest();
        using var guest = client;
        await Qualify(fixture, player, rank, count, true);
        var tower = await SocialFixture.Get(guest, "/api/arena/tower");
        Assert.Equal(rank, tower.GetProperty("playerRank").GetInt32());
        const string rooms = "/api/arena/rooms";
        var (second, owner) = await fixture.Guest();
        using var host = second;
        await Qualify(fixture, owner);
        var create = new {name = "准入测试", rule = "basic"};
        var created = await SocialFixture.Post(host, rooms, create);
        var id = created.GetProperty("room").GetProperty("id").GetString();
        try
        {
            foreach (var path in new[] { rooms, rooms + "/current", $"{rooms}/{id}/join", rooms + "/create" })
            {
                using var response = path.EndsWith("/create", StringComparison.Ordinal) ? await guest.PostAsJsonAsync(rooms,create)
                    : path.EndsWith("/join", StringComparison.Ordinal) ? await guest.PostAsJsonAsync(path,new {}) : await guest.GetAsync(path);
                Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
                Assert.Equal("simulation_locked", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
            }
            Assert.Equal(count, tower.GetProperty("simulationHeroCount").GetInt32());
            var allowed = await SocialFixture.Get(host,"/api/arena/tower");
            Assert.Equal(40, allowed.GetProperty("playerRank").GetInt32());
            Assert.Equal(10, allowed.GetProperty("simulationHeroCount").GetInt32());
            await SocialFixture.Get(host, rooms);
            await SocialFixture.Get(host, rooms + "/current");
        }
        finally
        {
            using var leave = await host.PostAsJsonAsync($"{rooms}/{id}/leave",new {});
        }
    }
}
