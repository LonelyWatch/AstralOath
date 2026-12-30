using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Foundation;
using AstralOath.Server.Battle;
using AstralOath.Server.Arena;
using AstralOath.Shared.Battle;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using Xunit;

public sealed class ArenaDraftTests
{
    [Fact]
    public void BasicRosterRanksCopiesByFocusedImprintAndAppliesReleaseOnlyAfterPlacement()
    {
        using var catalog = new ArenaBattleCatalog();
        const string id = "c1006";
        var seat = new ArenaDraftSeat { Player = new(SocialFixture.Id(), "Host", id), Formation = [id] };
        var gear = new EquipmentPiece("speed", new EquipmentStat("attack", 320),
            [new EquipmentStat("attackPct", 1600), new EquipmentStat("speed", 8)]);
        BattleOwnedHero Copy(int rank, bool self) => new(id, 60, 6, 6, null, 0, [gear], null,
            AstralOath.Server.Inventory.HeroImprints.Read(id, rank, self));
        var plain = Copy(0, false);
        var release = Copy(1, false);
        var focused = Copy(1, true);
        var baseline = ArenaDraftBuild.Freeze(catalog.GrowthCatalog, plain).Info;
        Assert.Equal(baseline, ArenaDraftBuild.Freeze(catalog.GrowthCatalog, release).Info);
        seat.FreezeRoster(catalog, [(plain, false), (release, false), (focused, true)]);
        var winner = seat.Roster![id];
        Assert.True(winner.Info.Power > baseline.Power);
        Assert.True(winner.Imprint!.Self);

        var others = new[] { "c1001", "c1002", "c1003" }
            .Select(hero => new BattleOwnedHero(hero, 60, 6, 6)).ToArray();
        BattleSnapshot Start(BattleOwnedHero first) => catalog.StartOwned(SocialFixture.Id(), 17,
            [first, .. others], [plain, .. others], BattlePreviewFactory.RulesVersion).Read(0).Snapshot;
        var restored = JsonSerializer.Deserialize<ArenaDraftSeat>(JsonSerializer.Serialize(seat))!;
        var actual = Start(Assert.Single(restored.Restore(catalog))).GetUnit("ally-1").Stats;
        Assert.Equal(actual.Attack, winner.Info.Attack);
        Assert.Equal(CombatPowerCalculator.Calculate(actual, 0, 0, 0m, 0m, 0m), winner.Info.Power);

        var team = Start(release);
        for (int slot = 1; slot <= 4; ++slot)
        {
            var unmarked = team.GetUnit("enemy-" + slot).Stats.Attack;
            // c1006 的 HeroDediP23 标出下侧和上侧，在实际战斗中是阵位 2 和 3。
            var expected = slot is 2 or 3 ? unmarked * 105 / 100 : unmarked;
            Assert.Equal(expected, team.GetUnit("ally-" + slot).Stats.Attack);
        }
    }

    // 无参数，返回 void。按真实响应格式检查冻结刻印及保护状态，确保对方和观战者看不到私人标记。
    [Fact]
    public void OnlyTheOwnerSeesImprintRanksOfFrozenDraftHeroes()
    {
        using var catalog = new ArenaBattleCatalog();
        const string id = "c1006";
        var draft = new ArenaDraft
        {
            Id = SocialFixture.Id(), RoomId = SocialFixture.Id(), StartRequestId = SocialFixture.Id(),
            FirstPick = "host", BanProtection = false, PrebanCount = 1, ContentHash = catalog.ContentHash,
            Host = new() { Player = new(SocialFixture.Id(), "Host", id) },
            Guest = new() { Player = new(SocialFixture.Id(), "Guest", id) }
        };
        Assert.Null(draft.View(draft.Host.Player, catalog).OwnedHeroes);
        var release = new BattleOwnedHero(id, 60, 6, 6, null, 0, [], null,
            AstralOath.Server.Inventory.HeroImprints.Read(id, 3, false));
        var focus = new BattleOwnedHero(id, 60, 6, 6, null, 0, [], null,
            AstralOath.Server.Inventory.HeroImprints.Read(id, 1, true));
        draft.Host.FreezeRoster(catalog, [(release, true), (new BattleOwnedHero("c1001", 60, 6, 6), false)]);
        draft.Guest.FreezeRoster(catalog, [(release, true), (focus, false)]);
        draft.Host.Picks.Add(id);

        var saved = JsonSerializer.Serialize(draft, JsonSerializerOptions.Web);
        Assert.DoesNotContain("imprintRank", saved);
        var restored = JsonSerializer.Deserialize<ArenaDraft>(saved, JsonSerializerOptions.Web)!;
        var host = JsonSerializer.SerializeToElement(restored.View(restored.Host.Player, catalog), JsonSerializerOptions.Web);
        var guest = JsonSerializer.SerializeToElement(restored.View(restored.Guest.Player, catalog), JsonSerializerOptions.Web);
        var cards = host.GetProperty("ownedHeroes").EnumerateArray().ToDictionary(row => row.GetProperty("heroId").GetString()!);
        Assert.True(cards[id].GetProperty("locked").GetBoolean());
        Assert.DoesNotContain("\"locked\"", guest.GetRawText());
        Assert.DoesNotContain("\"locked\"", JsonSerializer.Serialize(restored.SpectatorView(catalog), JsonSerializerOptions.Web));
        Assert.Equal(3, cards[id].GetProperty("imprintRank").GetInt32());
        Assert.False(cards["c1001"].TryGetProperty("imprintRank", out _));
        Assert.Equal(1, guest.GetProperty("ownedHeroes")[0].GetProperty("imprintRank").GetInt32());
        Assert.False(guest.GetProperty("host").GetProperty("pickedHeroes")[0].TryGetProperty("imprintRank", out _));
        Assert.DoesNotContain("imprintRank", JsonSerializer.Serialize(restored.SpectatorView(catalog), JsonSerializerOptions.Web));
    }

    [Fact]
    public void BasicTimeoutKeepsBuildsPrivateAndRestoresGearSkillsArtifactsAndImprints()
    {
        using var catalog = new ArenaBattleCatalog();
        var first = catalog.EligibleHeroIds.Skip(1).Take(12).ToArray();
        var other = catalog.EligibleHeroIds.Skip(13).Take(12).ToArray();
        var draft = new ArenaDraft
        {
            Id = SocialFixture.Id(), RoomId = SocialFixture.Id(), StartRequestId = SocialFixture.Id(),
            FirstPick = "host", BanProtection = false, PrebanCount = 1, ContentHash = catalog.ContentHash,
            Host = new() { Player = new(SocialFixture.Id(), "Host", first[0]) },
            Guest = new() { Player = new(SocialFixture.Id(), "Guest", other[0]) }
        };
        BattleOwnedHero Basic(string hero) => new(hero, 30, 6, 1);
        var artifact = catalog.Artifacts.Templates.First();
        var main = new EquipmentPiece("speed", new EquipmentStat("attack", 320), [new EquipmentStat("speed", 12)]);
        var equipped = new BattleOwnedHero(first[1], 40, 6, 3, artifact, 10, [main],
            new Dictionary<string, int> { [first[1] + ".s1"] = 2 }, new BattleImprint(2, true, "1234", "attackPct", 300));
        draft.Host.FreezeRoster(catalog, first.Select(Basic).Append(equipped).Select(hero => (hero, false)));
        draft.Guest.FreezeRoster(catalog, other.Select(Basic).Select(hero => (hero, false)));
        Assert.Empty(draft.SpectatorView(catalog).EligibleHeroIds);
        Assert.Null(draft.SpectatorView(catalog).OwnedHeroes);
        Assert.DoesNotContain(draft.View(draft.Guest.Player, catalog).OwnedHeroes!, h => h.HeroId == first[1]);
        Assert.Throws<ArenaProblem>(() => draft.Apply(draft.Host.Player,
            new(SocialFixture.Id(), draft.Id, 1, "preban", [other[0]]), catalog, DateTimeOffset.UtcNow));
        var now = DateTimeOffset.UtcNow;
        draft.DeadlineAt = now;
        Assert.Equal(2, draft.AdvanceExpired(catalog, now));
        Assert.Equal(first[0], Assert.Single(draft.Host.Prebans));
        Assert.Equal(other[0], Assert.Single(draft.Guest.Prebans));
        draft.AdvanceExpired(catalog, now.AddMinutes(1));
        Assert.Equal(first[1], Assert.Single(draft.Host.Picks));
        Assert.DoesNotContain("speed", JsonSerializer.Serialize(draft.SpectatorView(catalog)), StringComparison.OrdinalIgnoreCase);

        var restored = JsonSerializer.Deserialize<ArenaDraft>(JsonSerializer.Serialize(draft))!;
        var hero = restored.Host.Roster![first[1]].Restore(catalog.Artifacts);
        Assert.Equal(40, hero.Level);
        Assert.Equal(3, hero.Awakenings);
        Assert.Equal(artifact.Id, hero.Artifact.Id);
        Assert.Equal(10, hero.ArtifactLevel);
        Assert.Equal(2, hero.Imprint.Rank);
        Assert.Equal(2, hero.SkillRanks[first[1] + ".s1"]);
        Assert.Equal(320, Assert.Single(hero.Equipment).MainStat.Value);
        Assert.Equal(12, Assert.Single(hero.Equipment[0].Substats).Value);
    }

    // 无参数，返回 Task。验证同模板只取最高战力实例的保护标记，选人开始后保留快照，其他玩家不可见。
    [MySqlFact]
    public async Task BasicDraftOnlyUsesOwnedHeroesAndFreezesBothPlayersAtStart()
    {
        await using var fixture = await SocialFixture.Create();
        var (a, first) = await fixture.Guest();
        var (b, second) = await fixture.Guest();
        using var host = a;
        using var guest = b;
        await ArenaAdmissionTests.Qualify(fixture, first, noise: true);
        await ArenaAdmissionTests.Qualify(fixture, second);
        var ids = fixture.Factory.Services.GetRequiredService<ArenaBattleCatalog>().EligibleHeroIds;
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var seed = new MySqlCommand("""
            UPDATE inventory_hero SET stars=6,level=IF(player_id=@host,23,39) WHERE player_id IN (@host,@guest);
            UPDATE inventory_hero SET template_id=@other WHERE player_id=@guest AND template_id=@first;
            UPDATE inventory_hero SET level=1 WHERE player_id=@host AND template_id=@first ORDER BY acquisition_order LIMIT 1;
            INSERT INTO inventory_hero_flags(instance_id,protected_hero)
                SELECT instance_id,TRUE FROM inventory_hero WHERE player_id=@host AND (level=1 OR template_id=@locked);
            """, db);
        seed.Parameters.AddWithValue("@host", first);
        seed.Parameters.AddWithValue("@guest", second);
        seed.Parameters.AddWithValue("@first", ids[0]);
        seed.Parameters.AddWithValue("@other", ids[10]);
        seed.Parameters.AddWithValue("@locked", ids[2]);
        await seed.ExecuteNonQueryAsync();
        var created = await SocialFixture.Post(host, "/api/arena/rooms",
            new { name = "持有英雄", rule = "basic", firstPick = "host", prebanCount = 2, banProtection = false });
        string room = "/api/arena/rooms/" + created.GetProperty("room").GetProperty("id").GetString();
        try
        {
            await SocialFixture.Post(guest, room + "/join", new { });
            await SocialFixture.Post(guest, room + "/draft/ready", new { ready = true });
            var state = await SocialFixture.Post(host, room + "/draft/start", new { requestId = SocialFixture.Id(), requireReady = true });
            string[] Heroes(JsonElement data) => data.GetProperty("eligibleHeroIds").EnumerateArray().Select(x => x.GetString()!).ToArray();
            Assert.Equal(ids[..10], Heroes(state));
            var visitor = await SocialFixture.Get(guest, room + "/draft");
            Assert.Equal(ids[1..11], Heroes(visitor));
            var cards = state.GetProperty("ownedHeroes").EnumerateArray().ToDictionary(card => card.GetProperty("heroId").GetString()!);
            Assert.False(cards[ids[0]].TryGetProperty("locked", out _));
            Assert.True(cards[ids[2]].TryGetProperty("locked", out var mark) && mark.GetBoolean());
            Assert.DoesNotContain("\"locked\"", visitor.GetRawText());
            Assert.Equal(0, state.GetProperty("prebanCount").GetInt32());
            var draftId = state.GetProperty("id").GetString();
            int Version() => state.GetProperty("version").GetInt32();
            object Request(string kind, string[] heroIds) => new { requestId = SocialFixture.Id(), draftId, version = Version(), kind, heroIds };
            using var preview = await host.PostAsJsonAsync(room + "/draft/preview",
                new { draftId, version = Version(), sequence = 1, heroId = ids[10] });
            Assert.Equal(HttpStatusCode.Conflict, preview.StatusCode);
            using var forged = await host.PostAsJsonAsync(room + "/draft/actions", Request("pick", [ids[10]]));
            Assert.Equal(HttpStatusCode.Conflict, forged.StatusCode);
            using var mutate = new MySqlCommand("""
                UPDATE inventory_hero SET level=60 WHERE player_id IN (@a,@b);
                UPDATE inventory_hero_flags f JOIN inventory_hero h ON f.instance_id=h.instance_id
                SET f.protected_hero=FALSE WHERE h.player_id=@a;
                """, db);
            mutate.Parameters.AddWithValue("@a", first);
            mutate.Parameters.AddWithValue("@b", second);
            await mutate.ExecuteNonQueryAsync();
            var resumed = await SocialFixture.Get(host, room + "/draft");
            Assert.True(resumed.GetProperty("ownedHeroes").EnumerateArray()
                .Single(card => card.GetProperty("heroId").GetString() == ids[2]).GetProperty("locked").GetBoolean());
            async Task Submit(HttpClient client, string kind, params string[] heroes) =>
                state = await SocialFixture.Post(client, room + "/draft/actions", Request(kind, heroes));
            for (int index=0; index<10; index++)
                await Submit(state.GetProperty("activeSide").GetString()=="host" ? host : guest,"pick",ids[index]);
            Assert.DoesNotContain("\"locked\"", (await SocialFixture.Get(guest, room + "/draft")).GetRawText());
            string[] Picks(string side) => state.GetProperty(side).GetProperty("picks").EnumerateArray().Select(x => x.GetString()!).ToArray();
            var allies = Picks("host");
            var foes = Picks("guest");
            await Submit(host, "ban", foes[0]);
            await Submit(guest, "ban", allies[0]);
            await Submit(host, "formation", allies[1..]);
            await Submit(guest, "formation", foes[1..]);
            var battle = await SocialFixture.Get(host, room + "/battle");
            var units = battle.GetProperty("snapshot").GetProperty("units");
            Assert.Equal(8, units.GetArrayLength());
            foreach (var unit in units.EnumerateArray())
                Assert.Equal(unit.GetProperty("slot").GetProperty("side").GetInt32() == 0 ? 23 : 39, unit.GetProperty("level").GetInt32());
        }
        finally
        {
            using var guestRelease = await guest.PostAsJsonAsync(room + "/leave", new { });
            using var hostRelease = await host.PostAsJsonAsync(room + "/leave", new { });
        }
    }

    /// <summary>无参数。返回 Task，异步核对两席选禁隐私和重启后的战斗命令恢复。</summary>
    [MySqlFact]
    public async Task TwoSeatsDraftPrivatelyAndBattleRetainsCommandsAcrossRestart()
    {
        var connection = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var ct = timeout.Token;
        await DatabaseMigrator.ApplyAsync(connection, ct);
        await using var source = new WebApplicationFactory<Program>();
        await using var factory = Configure(source, connection);
        using var host = factory.CreateBattleClient();
        using var guest = factory.CreateBattleClient();
        using var spectator = factory.CreateBattleClient();
        await ArenaAdmissionTests.Authorize(factory, host, "测试主办", ct);
        await ArenaAdmissionTests.Authorize(factory, guest, "测试对手", ct);
        await ArenaAdmissionTests.Authorize(factory, spectator, "测试观众", ct);

        var room = await Send(host, "rooms", new { name = "选禁集成测试", rule = "draft", allowChat = true, prebanCount = 2, firstPick = "host" });
        string roomPath = "rooms/" + room.GetProperty("room").GetProperty("id").GetString();
        string draftPath = roomPath + "/draft";
        string battlePath = roomPath + "/battle";
        var start = new { requestId = RequestId() };
        try
        {
            using (var notReady = await host.PostAsJsonAsync(Api(draftPath + "/start"), start, ct))
                Assert.Equal(HttpStatusCode.Conflict, notReady.StatusCode);

            await Send(guest, roomPath + "/join", new { });
            await Send(spectator, roomPath + "/join", new { });
            using (var notOwner = await guest.PostAsJsonAsync(Api(draftPath + "/start"), start, ct))
                Assert.Equal(HttpStatusCode.Forbidden, notOwner.StatusCode);

            var initial = await Send(host, draftPath + "/start", start);
            string draftId = initial.GetProperty("id").GetString()!;
            int version = Version(initial);
            Assert.Equal("preban", Phase(initial));
            Assert.Equal("guest", (await Read(guest, draftPath)).GetProperty("mySide").GetString());
            using (var spectatorBlocked = await spectator.GetAsync(Api(draftPath), ct))
                Assert.Equal(HttpStatusCode.Forbidden, spectatorBlocked.StatusCode);

            var eligible = initial.GetProperty("eligibleHeroIds").EnumerateArray().Select(x => x.GetString()!).ToArray();
            var firstPreban = new { requestId = RequestId(), draftId, version, kind = "preban", heroIds = eligible[..2] };
            await Send(host, draftPath + "/actions", firstPreban);
            var observer = await Read(guest, draftPath);
            Assert.Empty(observer.GetProperty("host").GetProperty("prebans").EnumerateArray());
            Assert.True(observer.GetProperty("host").GetProperty("submitted").GetBoolean());
            await Action(guest, draftId, version, "preban", eligible[2], eligible[3]);
            var replay = await Send(host, draftPath + "/actions", firstPreban);
            Assert.Equal("pick", Phase(replay));

            var picks = eligible.Skip(4).Take(10).ToArray();
            HttpClient[] order = [host, guest, guest, host, host, guest, guest, host, host, guest];
            using (var wrongTurn = await guest.PostAsJsonAsync(Api(draftPath + "/actions"),
                       new { requestId = RequestId(), draftId, version = Version(replay), kind = "pick", heroIds = new[] { picks[0] } }, ct))
                Assert.Equal(HttpStatusCode.Conflict, wrongTurn.StatusCode);
            int pickVersion = Version(replay);
            string previewPath = draftPath + "/preview";
            var firstPreview = new { draftId, version = pickVersion, heroId = picks[0], sequence = 1 };
            using (var wrongPreviewSeat = await guest.PostAsJsonAsync(Api(previewPath), firstPreview, ct))
                Assert.Equal(HttpStatusCode.Conflict, wrongPreviewSeat.StatusCode);
            using (var spectatorPreview = await spectator.PostAsJsonAsync(Api(previewPath), firstPreview, ct))
                Assert.Equal(HttpStatusCode.Forbidden, spectatorPreview.StatusCode);
            using (var bannedPreview = await host.PostAsJsonAsync(Api(previewPath), firstPreview with { heroId = eligible[0] }, ct))
                Assert.Equal(HttpStatusCode.Conflict, bannedPreview.StatusCode);

            var deadline = replay.GetProperty("deadlineAt").GetDateTimeOffset();
            var preview = await Send(host, previewPath, firstPreview);
            Assert.Equal(pickVersion, Version(preview));
            Assert.Equal(deadline, preview.GetProperty("deadlineAt").GetDateTimeOffset());
            Assert.Equal(picks[0], preview.GetProperty("previewHeroId").GetString());
            Assert.Empty(preview.GetProperty("host").GetProperty("picks").EnumerateArray());
            preview = await Send(host, previewPath, firstPreview with { heroId = picks[1], sequence = 3 });
            Assert.Equal(picks[1], preview.GetProperty("previewHeroId").GetString());
            preview = await Send(host, previewPath, firstPreview with { sequence = 2 });
            Assert.Equal(3, preview.GetProperty("previewSequence").GetInt32());
            observer = await Read(guest, draftPath);
            Assert.Equal(3, observer.GetProperty("previewSequence").GetInt32());
            Assert.Equal(picks[1], observer.GetProperty("previewHeroId").GetString());

            preview = await Send(host, previewPath, new { draftId, version = pickVersion, sequence = 4 });
            Assert.Equal(JsonValueKind.Null, preview.GetProperty("previewHeroId").ValueKind);
            Assert.Equal(4, preview.GetProperty("previewSequence").GetInt32());
            await Send(host, previewPath, firstPreview with { sequence = 5 });
            var requests = new[] { RequestId(), RequestId() }.Select(requestId => host.PostAsJsonAsync(
                Api(draftPath + "/actions"), new { requestId, draftId, version = pickVersion, kind = "pick", heroIds = new[] { picks[0] } }, ct));
            var replies = await Task.WhenAll(requests);
            try
            {
                Assert.Single(replies, reply => reply.StatusCode == HttpStatusCode.OK);
                Assert.Single(replies, reply => reply.StatusCode == HttpStatusCode.Conflict);
            }
            finally { foreach (var reply in replies) reply.Dispose(); }
            replay = await Read(host, draftPath);
            Assert.Equal(JsonValueKind.Null, replay.GetProperty("previewHeroId").ValueKind);
            Assert.Equal(0, replay.GetProperty("previewSequence").GetInt32());
            using (var latePreview = await host.PostAsJsonAsync(Api(previewPath), firstPreview with { sequence = 6 }, ct))
                Assert.Equal(HttpStatusCode.Conflict, latePreview.StatusCode);
            Assert.Equal(2, replay.GetProperty("picksRemainingInWindow").GetInt32());
            var pairDeadline = replay.GetProperty("deadlineAt").GetDateTimeOffset();
            await Send(guest, previewPath, firstPreview with { version = Version(replay), heroId = picks[1] });
            replay = await Action(guest, draftId, Version(replay), "pick", picks[1]);
            Assert.Equal(1, replay.GetProperty("picksRemainingInWindow").GetInt32());
            Assert.Equal(pairDeadline, replay.GetProperty("deadlineAt").GetDateTimeOffset());
            Assert.Equal(JsonValueKind.Null, replay.GetProperty("previewHeroId").ValueKind);
            Assert.Equal(0, replay.GetProperty("previewSequence").GetInt32());
            for (int i = 2; i < order.Length; i++)
                replay = await Action(order[i], draftId, Version(replay), "pick", picks[i]);
            Assert.Equal("ban", Phase(replay));
            Assert.Equal(picks[4], replay.GetProperty("host").GetProperty("protectedHeroId").GetString());
            Assert.Equal(picks[5], replay.GetProperty("guest").GetProperty("protectedHeroId").GetString());
            using (var protectedPick = await host.PostAsJsonAsync(Api(draftPath + "/actions"),
                new { requestId = RequestId(), draftId, version = Version(replay), kind = "ban", heroIds = new[] { picks[5] } }, ct))
                Assert.Equal(HttpStatusCode.BadRequest, protectedPick.StatusCode);

            version = Version(replay);
            await Action(host, draftId, version, "ban", picks[1]);
            observer = await Read(guest, draftPath);
            Assert.Equal(JsonValueKind.Null, observer.GetProperty("host").GetProperty("ban").ValueKind);
            var bothBans = await Action(guest, draftId, version, "ban", picks[0]);
            Assert.Equal("formation", Phase(bothBans));
            Assert.Equal(picks[1], bothBans.GetProperty("host").GetProperty("ban").GetString());

            version = Version(bothBans);
            var hostFormation = new[] { picks[8], picks[7], picks[4], picks[3] };
            var guestFormation = new[] { picks[9], picks[6], picks[5], picks[2] };
            await Action(host, draftId, version, "formation", hostFormation);
            observer = await Read(guest, draftPath);
            Assert.Empty(observer.GetProperty("host").GetProperty("formation").EnumerateArray());
            var ready = await Action(guest, draftId, version, "formation", guestFormation);
            Assert.Equal("battle", Phase(ready));

            var opening = (await Read(guest, battlePath)).GetProperty("snapshot");
            string activeActorId = opening.GetProperty("currentActorId").GetString()!;
            var activeActor = opening.GetProperty("units").EnumerateArray().Single(unit => unit.GetProperty("instanceId").GetString() == activeActorId);
            string skill = activeActor.GetProperty("form").GetProperty("skillIds")[0].GetString()!;
            bool hostTurn = activeActorId.StartsWith("ally-", StringComparison.Ordinal);
            var command = new
            {
                battleId = draftId, rulesVersion = opening.GetProperty("rulesVersion").GetInt32(), sequence = 1, commandId = RequestId(),
                actorId = activeActorId, skillId = skill, targetId = (hostTurn ? "enemy-" : "ally-") + 1,
                useSoulBurn = false, contentHash = ready.GetProperty("contentHash").GetString()
            };
            var presented = new { battleId = draftId, commandSequence = 0UL,
                eventSequence = opening.GetProperty("lastEventSequence").GetUInt64(), actorId = activeActorId };
            await Send(host, battlePath + "/ready", presented);
            await Send(guest, battlePath + "/ready", presented);
            using (var wrongSeat = await (hostTurn ? guest : host).PostAsJsonAsync(Api(battlePath + "/commands"), command, ct))
                Assert.Equal(HttpStatusCode.Forbidden, wrongSeat.StatusCode);
            var accepted = await Send(hostTurn ? host : guest, battlePath + "/commands", command);
            Assert.Equal(0, accepted.GetProperty("status").GetInt32());

            await using var restart = Configure(source, connection);
            using var resumed = restart.CreateBattleClient();
            resumed.DefaultRequestHeaders.Authorization = (hostTurn ? host : guest).DefaultRequestHeaders.Authorization;
            var snapshot = (await Read(resumed, battlePath)).GetProperty("snapshot");
            Assert.Equal(1UL, snapshot.GetProperty("lastCommandSequence").GetUInt64());
            var duplicate = await Send(resumed, battlePath + "/commands", command);
            Assert.Equal(1, duplicate.GetProperty("status").GetInt32());
            var otherSeat = (await Read(hostTurn ? guest : host, battlePath)).GetProperty("snapshot");
            var actionEvents = accepted.GetProperty("events").EnumerateArray().ToArray();
            foreach (var unit in snapshot.GetProperty("units").EnumerateArray())
            {
                string id = unit.GetProperty("instanceId").GetString()!;
                JsonElement Stats(JsonElement battle) => battle.GetProperty("units").EnumerateArray()
                    .Single(u => u.GetProperty("instanceId").GetString() == id).GetProperty("contribution");
                var after = unit.GetProperty("contribution");
                Assert.Equal(Stats(accepted.GetProperty("snapshot")).GetRawText(), after.GetRawText());
                Assert.Equal(after.GetRawText(), Stats(otherSeat).GetRawText());
                Assert.Equal(after.GetRawText(), Stats(duplicate.GetProperty("snapshot")).GetRawText());
                var hits = actionEvents.Where(e => e.GetProperty("kind").GetInt32() == (int)AstralOath.Shared.Battle.BattleFlowEventKind.Damage);
                long taken = hits.Where(e => e.GetProperty("targetId").GetString() == id).Sum(e => e.GetProperty("amount").GetInt64());
                Assert.Equal(Stats(opening).GetProperty("damageTaken").GetInt64() + taken, after.GetProperty("damageTaken").GetInt64());
            }

            using var guestLeaves = await guest.PostAsync(Api(roomPath + "/leave"), null, ct);
            Assert.Equal(HttpStatusCode.NoContent, guestLeaves.StatusCode);
            Assert.Equal("cancelled", Phase(await Read(host, draftPath)));
            var waiting = await Read(host, roomPath);
            Assert.Equal("", waiting.GetProperty("seats").GetProperty("right").GetString());
            await Send(host, roomPath + "/seats", new
            {
                left = waiting.GetProperty("room").GetProperty("host").GetProperty("id").GetString(),
                right = waiting.GetProperty("members")[1].GetProperty("id").GetString()
            });
            var next = await Send(host, draftPath + "/start", new { requestId = RequestId() });
            Assert.NotEqual(draftId, next.GetProperty("id").GetString());
            Assert.Equal("preban", Phase(next));
            using (var oldAction = await host.PostAsJsonAsync(Api(draftPath + "/actions"), firstPreban, ct))
                Assert.Equal(HttpStatusCode.Conflict, oldAction.StatusCode);

            // Use a past persisted deadline to exercise server time without sleeping thirty seconds.
            await using var sql = new MySqlConnection(connection);
            await sql.OpenAsync(ct);
            using var expire = new MySqlCommand("""
                UPDATE arena_room_draft SET state = JSON_SET(state, '$.DeadlineAt', @deadline)
                WHERE draft_id = @draft;
                """, sql);
            expire.Parameters.AddWithValue("@deadline", DateTimeOffset.UtcNow.AddSeconds(-1).ToString("O"));
            expire.Parameters.AddWithValue("@draft", next.GetProperty("id").GetString());
            Assert.Equal(1, await expire.ExecuteNonQueryAsync(ct));
            var advanced = await Read(host, draftPath);
            Assert.Equal("pick", Phase(advanced));
            Assert.Equal(2, advanced.GetProperty("host").GetProperty("prebans").GetArrayLength());
            Assert.Equal(2, advanced.GetProperty("guest").GetProperty("prebans").GetArrayLength());
        }
        finally
        {
            foreach (var member in new[] { guest, host, spectator })
            {
                using var leave = await member.PostAsync(Api(roomPath + "/leave"), null, ct);
            }
        }

        async Task<JsonElement> Action(HttpClient actor, string draftId, int version, string kind, params string[] heroIds) =>
            await Send(actor, draftPath + "/actions", new { requestId = RequestId(), draftId, version, kind, heroIds });
        async Task<JsonElement> Send(HttpClient client, string route, object body)
        {
            using var response = await client.PostAsJsonAsync(Api(route), body, ct);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        }
        async Task<JsonElement> Read(HttpClient client, string route)
        {
            using var response = await client.GetAsync(Api(route), ct);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        }
    }

    /// <summary>无参数。返回 Task，异步核对房主在选禁开始前原子修改房间设置。</summary>
    [MySqlFact]
    public async Task HostChangesRoomDraftSettingsAtomicallyBeforeDraftStarts()
    {
        var connection = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var ct = timeout.Token;
        await DatabaseMigrator.ApplyAsync(connection, ct);
        await using var source = new WebApplicationFactory<Program>();
        await using var factory = Configure(source, connection);
        using var host = factory.CreateBattleClient();
        using var guest = factory.CreateBattleClient();
        using var outsider = factory.CreateBattleClient();

        await ArenaAdmissionTests.Authorize(factory, host, "设置房主", ct);
        await ArenaAdmissionTests.Authorize(factory, guest, "设置对手", ct);
        await ArenaAdmissionTests.Authorize(factory, outsider, "房外访客", ct);
        var room = (await Send(host, "rooms", new { name = "房间选禁设置", rule = "draft" })).GetProperty("room");
        string roomPath = "rooms/" + room.GetProperty("id").GetString();
        string settings = roomPath + "/draft/settings";
        string? otherRoomPath = null;
        try
        {
            AssertSettings(room, 2, "host", true);
            await Send(guest, roomPath + "/join", new { });
            await ExpectFailure(guest, settings, new { prebanCount = 1 }, HttpStatusCode.Forbidden, "draft_host_only");
            await ExpectFailure(outsider, settings, new { banProtection = false }, HttpStatusCode.Forbidden, "not_in_room");
            await ExpectFailure(host, settings, new { }, HttpStatusCode.BadRequest, "invalid_draft_settings");
            await ExpectFailure(host, settings, new { prebanCount = 4 }, HttpStatusCode.BadRequest, "invalid_draft_settings");
            await ExpectFailure(host, settings, new { firstPick = "unknown" }, HttpStatusCode.BadRequest, "invalid_draft_settings");

            var initialReady = await Send(guest, roomPath + "/draft/ready", new { ready = true });
            Assert.True(initialReady.GetProperty("supportsDraftReady").GetBoolean());
            Assert.Single(initialReady.GetProperty("readyPlayerIds").EnumerateArray());
            await Send(host, roomPath + "/draft/ready", new { ready = true });
            var unchanged = await Send(host, settings, new { firstPick = "host" });
            Assert.Equal(2, unchanged.GetProperty("readyPlayerIds").GetArrayLength());
            var quiet = await guest.GetFromJsonAsync<JsonElement>(Api(roomPath + "/messages"), ct);
            Assert.Equal(0, quiet.GetProperty("messages").GetArrayLength());

            // Concurrent updates to different fields must preserve both settings.
            await Task.WhenAll(Send(host, settings, new { prebanCount = 3 }),
                Send(host, settings, new { firstPick = "guest" }));
            var updated = (await Send(host, settings, new { banProtection = false })).GetProperty("room");
            AssertSettings(updated, 3, "guest", false);
            var guestRoom = (await guest.GetFromJsonAsync<JsonElement>(Api(roomPath), ct)).GetProperty("room");
            AssertSettings(guestRoom, 3, "guest", false);
            Assert.Equal(0, (await Send(host, settings, new { firstPick = "guest" })).GetProperty("readyPlayerIds").GetArrayLength());
            var notices = (await guest.GetFromJsonAsync<JsonElement>(Api(roomPath + "/messages"), ct)).GetProperty("messages");
            Assert.All(notices.EnumerateArray(), notice => Assert.Equal("system", notice.GetProperty("kind").GetString()));
            var byCode = notices.EnumerateArray().ToDictionary(notice => notice.GetProperty("systemCode").GetString()!);
            Assert.Equal(3, byCode.Count);
            Assert.Equal("2", byCode["first_pick_changed"].GetProperty("text").GetString());
            Assert.Equal("3", byCode["preban_count_changed"].GetProperty("text").GetString());
            Assert.Contains("ban_protection_disabled", byCode.Keys);
            await ExpectFailure(host, roomPath + "/draft/start", new { requestId = RequestId(), requireReady = true },
                HttpStatusCode.Conflict, "draft_guest_not_ready");
            await Send(guest, roomPath + "/draft/ready", new { ready = true });

            var draft = await Send(host, roomPath + "/draft/start", new { requestId = RequestId(), requireReady = true });
            Assert.Equal("preban", Phase(draft));
            AssertSettings(draft, 3, "guest", false);
            var eligible = draft.GetProperty("eligibleHeroIds").EnumerateArray().Select(row => row.GetString()!).ToArray();
            Assert.True(eligible.Length >= 16);
            var id = draft.GetProperty("id").GetString();
            int version = Version(draft);
            await Send(host, roomPath + "/draft/actions",
                new { requestId = RequestId(), draftId = id, version, kind = "preban", heroIds = eligible[..3] });
            var pick = await Send(guest, roomPath + "/draft/actions",
                new { requestId = RequestId(), draftId = id, version, kind = "preban", heroIds = eligible[3..6] });
            Assert.Equal("pick", Phase(pick));
            Assert.Equal("guest", pick.GetProperty("activeSide").GetString());
            await ExpectFailure(host, settings, new { prebanCount = 0 }, HttpStatusCode.Conflict, "draft_already_started");
            guestRoom = (await guest.GetFromJsonAsync<JsonElement>(Api(roomPath), ct)).GetProperty("room");
            AssertSettings(guestRoom, 3, "guest", false);

            var otherRoom = (await Send(outsider, "rooms", new { name = "其他规则设置", rule = "round" })).GetProperty("room");
            otherRoomPath = "rooms/" + otherRoom.GetProperty("id").GetString();
            await ExpectFailure(outsider, otherRoomPath + "/draft/settings", new { prebanCount = 1 },
                HttpStatusCode.Conflict, "draft_rule_unsupported");
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await guest.PostAsJsonAsync(Api(roomPath + "/leave"), new { }, cleanup.Token);
            await host.PostAsJsonAsync(Api(roomPath + "/leave"), new { }, cleanup.Token);
            if (otherRoomPath != null)
                await outsider.PostAsJsonAsync(Api(otherRoomPath + "/leave"), new { }, cleanup.Token);
        }

        static void AssertSettings(JsonElement target, int count, string first, bool protection)
        {
            Assert.Equal(count, target.GetProperty("prebanCount").GetInt32());
            Assert.Equal(first, target.GetProperty("firstPick").GetString());
            Assert.Equal(protection, target.GetProperty("banProtection").GetBoolean());
        }

        async Task<JsonElement> Send(HttpClient client, string route, object body)
        {
            using var response = await client.PostAsJsonAsync(Api(route), body, ct);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        }

        async Task ExpectFailure(HttpClient client, string route, object body, HttpStatusCode status, string code)
        {
            using var response = await client.PostAsJsonAsync(Api(route), body, ct);
            Assert.Equal(status, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            Assert.Equal(code, error.GetProperty("code").GetString());
        }
    }

    private static WebApplicationFactory<Program> Configure(WebApplicationFactory<Program> factory, string connection) =>
        factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development").ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["BattleReplay:PresentationArchiveId"] = PresentationFixture.Archive,
                ["ConnectionStrings:MySql"] = connection, ["Entry:AllowLegacyArenaGuests"] = "true" })));
    private static string Api(string route) => "/api/arena/" + route;
    private static int Version(JsonElement snapshot) => snapshot.GetProperty("version").GetInt32();
    private static string? Phase(JsonElement snapshot) => snapshot.GetProperty("phase").GetString();
    private static string RequestId() => Guid.NewGuid().ToString("N");
}
