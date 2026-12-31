using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Entry;
using AstralOath.Server.Mail;
using Xunit;

public sealed partial class DungeonHttpTests
{
    /// <summary>无参数，返回 Task。命令必须显式预览，禁止在无摘要时执行。预览不能入账或发信。</summary>
    [MySqlFact]
    public async Task GoldMakeupRequiresPreviewAndCannotApplyWithoutHash()
    {
        await using var f = await Fixture.Create();
        var connection = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST");
        var deliveries = await f.Count("SELECT COUNT(*) FROM mail_delivery");
        Assert.Equal(0, await MailCli.Run(["mail", "gold-makeup", "preview"], connection, default));
        Assert.Equal(2, await MailCli.Run(["mail", "gold-makeup", "apply"], connection, default));
        Assert.Equal(2, await MailCli.Run(["mail", "gold-makeup", "apply", "no"], connection, default));
        Assert.Equal(deliveries, await f.Count("SELECT COUNT(*) FROM mail_delivery"));
    }

    /// <summary>无参数，返回 Task。开服时未打完的旧单倍关卡在结算时补足，不能落在脚本扫描之后漏补。</summary>
    [MySqlFact]
    public async Task GoldMakeupAppliesToPendingOldFightAtSettlement()
    {
        await using var f = await Fixture.Create();
        var (client, player, heroes) = await f.Player();
        using var account = client;
        var before = await f.Balance(player, "gold");
        var old = BeforeArtifactCatalog(f.Catalog);
        await f.Execute("UPDATE dungeon_config SET catalog=@old WHERE realm_id=@realm", ("@old", old.ToJsonString()));
        var invite = await PostWithBody(client, Api + "/stages/gold_1/start",
            new { requestId = SocialFixture.Id(), heroInstanceIds = heroes });
        string id = invite.GetProperty("roomId").GetString()!;
        await f.Execute("""
            UPDATE dungeon_battle b JOIN dungeon_gold_rollout r USING(realm_id)
            SET b.config_revision=r.first_double_revision-1 WHERE b.id=@id AND b.player_id=@p
            """, ("@id", id), ("@p", player));
        await f.Execute("UPDATE dungeon_config SET catalog=@new WHERE realm_id=@realm", ("@new", f.Catalog));
        await Win(client, id, invite.GetProperty("contentHash").GetString()!, invite.GetProperty("opening").GetProperty("snapshot"));
        Assert.Equal(before + 10000, await f.Balance(player, "gold"));
        var result = await SocialFixture.Get(client, Api + "/battles/" + id + "/result");
        Assert.Equal(10000, result.GetProperty("rewards").GetProperty("materials")[0].GetProperty("quantity").GetInt32());
        Assert.Equal(0, (await GoldStore().GoldMakeup(null, "test", default)).Players);
    }

    // 无参数，返回 MailStore。只连接 MySqlFact 隔离实例。
    private static MailStore GoldStore() => new(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"), MailCatalog.Load());

    // client 为已鉴权的测试玩家，返回 Task<JsonElement[]>，在真实邮箱接口读取未领补发。
    private static async Task<JsonElement[]> GoldInbox(HttpClient client) =>
        (await SocialFixture.Get(client, "/api/mail/inbox?limit=100")).GetProperty("items").EnumerateArray()
            .Where(x => x.GetProperty("templateId").GetString() == "dungeonGoldMakeup").ToArray();

    // f 为隔离库，owner 为测试档案。返回 Task，仅将该档案测试时已结算的单倍回执还原为切换前版本。
    private static async Task HistoricalGold(Fixture f, string owner)
    {
        await f.Execute("""
            UPDATE dungeon_battle b JOIN dungeon_gold_rollout r USING(realm_id)
            SET b.config_revision=r.first_double_revision-1 WHERE b.realm_id=@realm AND b.player_id=@player;
            UPDATE dungeon_sweep s JOIN dungeon_gold_rollout r USING(realm_id)
            SET s.receipt=JSON_SET(s.receipt,'$.revision',r.first_double_revision-1)
            WHERE s.realm_id=@realm AND s.player_id=@player
            """, ("@player", owner));
    }

    /// <summary>无参数，返回 Task。按已入账的手动胜利、扫荡合计及加成补发，忽略放弃、其他副本、重试、新倍率和其他玩家。</summary>
    [MySqlFact]
    public async Task GoldMakeupUsesCreditedReceiptsAndOneClaimPerPlayer()
    {
        await using var f = await Fixture.Create();
        var (client, player, heroes) = await f.Player();
        var (other, _, _) = await f.Player();
        using var account = client;
        using var spectator = other;
        var store = GoldStore();
        await f.Execute("UPDATE dungeon_config SET catalog=@old WHERE realm_id=@realm",
            ("@old", BeforeArtifactCatalog(f.Catalog).ToJsonString()));
        await SweepAttempt(client, heroes, "gold_1", abandon: true);
        await SweepAttempt(client, heroes, "equipment_starter");
        long initial = await f.Balance(player, "gold");
        await SweepAttempt(client, heroes);
        await f.Execute("""
            INSERT INTO daily_gold_boost(player_id,realm_id,expires_at)
            VALUES(@player,@realm,UTC_TIMESTAMP(6)+INTERVAL 1 HOUR)
            """, ("@player", player));
        var page = await SocialFixture.Get(client, Api);
        var sweep = new { requestId = SocialFixture.Id(), count = 2, revision = page.GetProperty("revision").GetUInt64() };
        var receipt = await PostWithBody(client, SweepGold, sweep);
        Assert.True(JsonElement.DeepEquals(receipt, await PostWithBody(client, SweepGold, sweep)));
        Assert.Equal(initial + 16000, await f.Balance(player, "gold"));
        await HistoricalGold(f, player);
        await f.Execute("UPDATE dungeon_config SET catalog=@new,revision=revision+1 WHERE realm_id=@realm", ("@new", f.Catalog));
        await SweepAttempt(client, heroes);
        await PostWithBody(client, SweepGold, new { requestId = SocialFixture.Id(), count = 1, revision = sweep.revision + 1 });
        long balance = await f.Balance(player, "gold");
        Assert.Equal(initial + 38000, balance);
        var preview = await store.GoldMakeup(null, "test", default);
        Assert.Equal((1,1L,1L,2L), (preview.Players, preview.Battles, preview.Sweeps, preview.SweepRuns));
        Assert.Equal(("16000", "16000", "0"), (preview.TotalGold, preview.RemainingGold, preview.IssuedGold));
        Assert.Empty(await GoldInbox(client));
        var stale = await Assert.ThrowsAsync<EntryProblem>(() => store.GoldMakeup(new string('0',64), "test", default));
        Assert.Equal("gold_makeup_changed", stale.Code);
        Assert.Empty(await GoldInbox(client));
        var applied = await store.GoldMakeup(preview.PreviewHash, "test", default);
        Assert.Equal((1, "16000", "0"), (applied.IssuedPlayers, applied.IssuedGold, applied.RemainingGold));
        var again = await store.GoldMakeup(null, "test", default);
        Assert.Equal("0", again.RemainingGold);
        Assert.Equal(0, (await store.GoldMakeup(again.PreviewHash, "test", default)).IssuedPlayers);
        Assert.Empty(await GoldInbox(other));
        Assert.Equal(balance, await f.Balance(player, "gold"));
        var mail = Assert.Single(await GoldInbox(client));
        Assert.Equal(16000, mail.GetProperty("attachments")[0].GetProperty("quantity").GetInt32());
        var claim = new { requestId = SocialFixture.Id(), deliveryId = mail.GetProperty("deliveryId").GetString() };
        var first = await PostWithBody(client, "/api/mail/claim", claim);
        Assert.True(JsonElement.DeepEquals(first, await PostWithBody(client, "/api/mail/claim", claim)));
        Assert.Equal(balance + 16000, await f.Balance(player, "gold"));
        Assert.Equal(0, await f.Count("SELECT unclaimed_gold FROM dungeon_gold_makeup WHERE player_id=@p", ("@p", player)));
        Assert.Empty(await GoldInbox(client));
        Assert.Equal("0", (await store.GoldMakeup(null, "test", default)).RemainingGold);
    }

    // f 是隔离库，player 为测试档案，rows 为旧版扫荡回执数，qty 为单笔总额。返回 Task，构造不同请求号的归档回执。
    private static async Task ArchivedSweeps(Fixture f, string player, int rows, int qty)
    {
        await f.Execute("""
            INSERT INTO dungeon_sweep(player_id,realm_id,request_id,receipt,created_at)
            WITH RECURSIVE copies(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM copies WHERE n<@rows)
            SELECT @player,@realm,REPLACE(UUID(),'-',''),JSON_OBJECT('stageId','gold_60',
                'count',100,'revision',first_double_revision-1,'rewards',JSON_OBJECT(
                    'materials',JSON_ARRAY(JSON_OBJECT('id','gold','quantity',@qty)))),
                UTC_TIMESTAMP(6)
            FROM copies JOIN dungeon_gold_rollout WHERE realm_id=@realm
            """, ("@player", player), ("@rows", rows), ("@qty", qty));
    }

    /// <summary>无参数，返回 Task。单账号超过 int 上限，邮箱仅用一个格；全部领取、超额、过期重寄和余款不丢失。</summary>
    [MySqlFact]
    public async Task GoldMakeupKeepsHugeUnclaimedBalanceOutsideTheWallet()
    {
        await using var f = await Fixture.Create();
        var (client, player, _) = await f.Player();
        using var account = client;
        await ArchivedSweeps(f, player, 501, 4_800_000);
        var store = GoldStore();
        var preview = await store.GoldMakeup(null, "test", default);
        Assert.Equal("2404800000", preview.TotalGold);
        Assert.Equal(50100, preview.SweepRuns);
        const string wallet = """
            INSERT INTO inventory_artifact_material(player_id,realm_id,material_id,balance)
            VALUES(@p,@realm,'gold',@gold) ON DUPLICATE KEY UPDATE balance=@gold
            """;
        await f.Execute(wallet, ("@p", player), ("@gold", 999999123));
        Assert.Equal(999_999_123, await f.Balance(player, "gold"));
        var run = await store.GoldMakeup(preview.PreviewHash, "test", default);
        Assert.Equal("2404800000", run.IssuedGold);
        var mail = Assert.Single(await GoldInbox(client));
        Assert.Equal(877, mail.GetProperty("rewards")[0].GetProperty("quantity").GetInt32());
        var request = new { requestId = SocialFixture.Id(), deliveryIds = new[] { mail.GetProperty("deliveryId").GetString() } };
        await PostWithBody(client, "/api/mail/claim-all", request);
        await PostWithBody(client, "/api/mail/claim-all", request);
        Assert.Equal(1_000_000_000, await f.Balance(player, "gold"));
        var next = Assert.Single(await GoldInbox(client));
        var id = next.GetProperty("deliveryId").GetString();
        Assert.NotEqual(request.deliveryIds[0], id);
        Assert.Equal(50_000_000, next.GetProperty("rewards")[0].GetProperty("quantity").GetInt32());
        using var over = await client.PostAsJsonAsync("/api/mail/claim", new { requestId = SocialFixture.Id(), deliveryId = id });
        Assert.Equal(HttpStatusCode.Conflict, over.StatusCode);
        Assert.Equal("resource_overflow", (await over.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        const string remaining = "SELECT unclaimed_gold FROM dungeon_gold_makeup WHERE player_id=@p";
        Assert.Equal(2404800000L - 877, await f.Count(remaining, ("@p", player)));
        await f.Execute("UPDATE mail_delivery SET delivered_at=UTC_TIMESTAMP(6)-INTERVAL 91 DAY, expires_at=UTC_TIMESTAMP(6)-INTERVAL 1 SECOND WHERE delivery_id=@id", ("@id", id!));
        await f.Execute(wallet, ("@p", player), ("@gold", 0));
        var renewed = Assert.Single(await GoldInbox(client));
        Assert.NotEqual(id, renewed.GetProperty("deliveryId").GetString());
        await PostWithBody(client, "/api/mail/claim", new { requestId = SocialFixture.Id(),
            deliveryId = renewed.GetProperty("deliveryId").GetString() });
        Assert.Equal(50_000_000, await f.Balance(player, "gold"));
        Assert.Equal(2404800000L - 877 - 50000000, await f.Count(remaining, ("@p", player)));
        long credited = 50_000_877;
        int letters = 2;
        while (credited < 2_404_800_000L && letters < 51)
        {
            await f.Execute(wallet, ("@p", player), ("@gold", 0));
            var part = Assert.Single(await GoldInbox(client));
            var amount = part.GetProperty("rewards")[0].GetProperty("quantity").GetInt32();
            Assert.Equal(Math.Min(50_000_000, 2_404_800_000L - credited), amount);
            await PostWithBody(client, "/api/mail/claim", new { requestId = SocialFixture.Id(),
                deliveryId = part.GetProperty("deliveryId").GetString() });
            credited += await f.Balance(player, "gold");
            letters++;
            Assert.Equal(2_404_800_000L - credited, await f.Count(remaining, ("@p", player)));
        }
        Assert.Equal(2_404_800_000L, credited);
        Assert.Equal(50, letters);
        Assert.Empty(await GoldInbox(client));
        Assert.Equal("0", (await store.GoldMakeup(null, "test", default)).RemainingGold);
    }

    /// <summary>无参数，返回 Task。两次并发执行、满箱延迟、补发中断续办及跨玩家汇总均只寄送一次。</summary>
    [MySqlFact]
    public async Task GoldMakeupResumesAndWaitsForSpaceOnConcurrentApply()
    {
        await using var f = await Fixture.Create();
        var (first, p, _) = await f.Player();
        using var one = first;
        var (second, q, _) = await f.Player();
        using var two = second;
        var store = GoldStore();
        await ArchivedSweeps(f, p, 3, 2500);
        var preview = await store.GoldMakeup(null, "test", default);

        // 无参数，返回 Task<int>。若并发者已登记，本次使用的旧摘要应失效，或跳过已登记玩家。
        async Task<int> ApplyOnce()
        {
            try { return (await store.GoldMakeup(preview.PreviewHash, "test", default)).IssuedPlayers; }
            catch (EntryProblem e) when (e.Code == "gold_makeup_changed") { return 0; }
        }

        var runs = await Task.WhenAll(ApplyOnce(), ApplyOnce());
        Assert.Equal(1, runs.Sum());
        var original = Assert.Single(await GoldInbox(first));
        Assert.Equal(7500, original.GetProperty("rewards")[0].GetProperty("quantity").GetInt32());
        var normal = MailCatalog.Load().Freeze(new MailDraft(SenderId:"courier", Title:"普通奖励", Body:"领取奖励。",
            ExpiresInDays:30, Attachments:[new("material","gold",1)]));
        Assert.Equal(100, await f.Execute("""
            INSERT INTO mail_delivery(delivery_id,realm_id,player_id,batch_id,delivered_at,expires_at,frozen)
            WITH RECURSIVE copies(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM copies WHERE n<100)
            SELECT REPLACE(UUID(),'-',''),@realm,@p,REPLACE(UUID(),'-',''),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 30 DAY,@letter
            FROM copies
            """, ("@p", q), ("@letter", JsonSerializer.Serialize(normal, MailCatalog.Json))));
        await ArchivedSweeps(f, q, 1, 9000);
        var resume = await store.GoldMakeup(null, "test", default);
        Assert.Equal((2,"16500","9000"), (resume.Players, resume.TotalGold, resume.RemainingGold));
        var connection = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST");
        Assert.Equal(2, await MailCli.Run(["mail","gold-makeup","apply",preview.PreviewHash], connection, default));
        Assert.Equal(0, await MailCli.Run(["mail","gold-makeup","apply",resume.PreviewHash], connection, default));
        Assert.Equal("0", (await store.GoldMakeup(null, "test", default)).RemainingGold);
        Assert.Empty(await GoldInbox(second));
        Assert.Equal(9000, await f.Count("""
            SELECT unclaimed_gold FROM dungeon_gold_makeup WHERE player_id=@p AND delivery_id IS NULL
            """, ("@p", q)));
        var id = await f.Text("SELECT delivery_id FROM mail_delivery WHERE player_id=@p LIMIT 1", ("@p", q));
        await PostWithBody(second, "/api/mail/claim", new { requestId = SocialFixture.Id(), deliveryId = id });
        var replacement = Assert.Single(await GoldInbox(second));
        Assert.Equal(9000, replacement.GetProperty("rewards")[0].GetProperty("quantity").GetInt32());
        Assert.Equal(original.GetProperty("deliveryId").GetString(),
            Assert.Single(await GoldInbox(first)).GetProperty("deliveryId").GetString());
        Assert.Equal(2, await f.Count("SELECT COUNT(*) FROM dungeon_gold_makeup WHERE player_id IN (@p,@q)",
            ("@p", p), ("@q", q)));
    }
}
