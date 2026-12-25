using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Mail;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

[Collection("Daily quest accounts")]
public sealed class MailDeliveryTests : IAsyncLifetime
{
    private const string WelcomeId = "8a43249b43a7404f8e289781593ac163";

    /// <summary>无参数，返回 Task。验证新人礼包以北京时间零点为注册下界，凌晨三点换日，登录、心跳和重复领取均不重复发奖。</summary>
    [MySqlFact]
    public async Task WelcomeMailUsesRegistrationBoundaryAndThreeServiceDays()
    {
        await using var f = await SocialFixture.Create();
        var registration = new DateTimeOffset(2026, 12, 25, 16, 0, 0, TimeSpan.Zero);
        var clock = new Clock(registration);
        await using var host = f.Factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        using var client = host.CreateClient();
        await using var account = await DailyQuestTests.Register(host, client);
        await Query("UPDATE entry_account SET created_at=@created WHERE player_id=@p",
            ("@created",registration.UtcDateTime),("@p",account.Id));
        await DailyQuestTests.Enter(client);
        var store = host.Services.GetRequiredService<MailStore>();
        await store.ReadSummary(account.Id,default);
        Assert.Equal(1,await Delivered(account.Id,WelcomeId));
        var letter = Assert.Single((await store.ReadPage(account.Id,false,null,100,default)).Items,
            item => item.Title == "新人欢迎礼包");
        Assert.Equal("standard",letter.LetterType);
        Assert.True(letter.BulkEligible);
        Assert.Equal(new[] { ("bookmarks",150), ("epicBookmarks",50) },letter.Attachments.Select(item => (item.Key,item.Quantity)));
        var before = await SocialFixture.Get(client,"/api/summon");
        var input = new { requestId=SocialFixture.Id(), deliveryId=letter.DeliveryId };
        await SocialFixture.Post(client,"/api/mail/claim",input);
        await SocialFixture.Post(client,"/api/mail/claim",input);
        var after = await SocialFixture.Get(client,"/api/summon");
        Assert.Equal(150,after.GetProperty("bookmarks").GetInt32()-before.GetProperty("bookmarks").GetInt32());
        Assert.Equal(50,after.GetProperty("epicBookmarks").GetInt32()-before.GetProperty("epicBookmarks").GetInt32());

        clock.Now = registration.AddHours(3).AddTicks(-10);
        await store.ReadSummary(account.Id,default);
        Assert.Equal(1,await Delivered(account.Id,WelcomeId));
        for (int day = 0; day < 3; day++)
        {
            clock.Now = registration.AddHours(3).AddDays(day);
            await Task.WhenAll(store.ReadSummary(account.Id,default),store.ReadSummary(account.Id,default));
            Assert.Equal(Math.Min(day+2,3),await Delivered(account.Id,WelcomeId));
        }
    }

    /// <summary>无参数，返回 Task。验证注册下界之前的账号及第四个服务日首次登录的账号不发礼包，跳过的服务日不补寄。</summary>
    [MySqlFact]
    public async Task WelcomeMailSkipsOlderAccountsAndMissedServiceDays()
    {
        await using var f = await SocialFixture.Create();
        var registration = new DateTimeOffset(2026, 12, 25, 16, 0, 0, TimeSpan.Zero);
        var clock = new Clock(registration);
        await using var host = f.Factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        foreach (var (created,firstEntry,expected) in new[]
        {
            (registration.AddTicks(-10),registration,0),
            (registration,registration.AddDays(2).AddHours(3),0),
            (registration.AddDays(14),registration.AddDays(15).AddHours(3),1)
        })
        {
            using var client = host.CreateClient();
            await using var account = await DailyQuestTests.Register(host,client);
            await Query("UPDATE entry_account SET created_at=@created WHERE player_id=@p",
                ("@created",created.UtcDateTime),("@p",account.Id));
            clock.Now=firstEntry;
            await DailyQuestTests.Enter(client);
            Assert.Equal(expected,await Delivered(account.Id,WelcomeId));
        }
    }

    private readonly List<string> campaigns = [];
    private static string Database => Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        internal DateTimeOffset Now = now;
        /// <summary>无参数。返回 DateTimeOffset，代表测试指定的服务器时间。</summary>
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>参数 sql 为测试语句，args 为具名参数和值。返回 Task&lt;long&gt;，表示首列数字或写入后的零。</summary>
    private static async Task<long> Query(string sql, params (string Key,object? Value)[] args)
    {
        await using var db = new MySqlConnection(Database);
        await db.OpenAsync();
        using var q = new MySqlCommand(sql, db);
        q.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        foreach (var (name,value) in args) q.Parameters.AddWithValue(name, value);
        return Convert.ToInt64(await q.ExecuteScalarAsync());
    }

    /// <summary>参数 trigger 为发放类型，start 为开始时间，end 为排他的截止时间，before 为注册上界，attachments 为附件。返回 Task&lt;string&gt;，即测试活动编号。</summary>
    private async Task<string> Add(string trigger, DateTimeOffset start, DateTimeOffset? end = null,
        DateTimeOffset? before = null, MailAttachmentInput[]? attachments = null)
    {
        string id = SocialFixture.Id();
        campaigns.Add(id);
        var draft = new MailDraft(SenderId:"courier", Title:id, Body:"回归测试", ExpiresInDays:3,
            Attachments:attachments ?? [new("currency","bookmarks",1)]);
        var frozen = MailCatalog.Load().Freeze(draft);
        await Query("""
            INSERT INTO mail_campaign(id,realm_id,name,version,enabled,trigger_kind,start_utc,end_utc,registered_before_utc,next_run_utc,draft,frozen,updated_utc)
            VALUES(@id,@realm,@id,1,TRUE,@trigger,@start,@end,@before,@next,@draft,@frozen,UTC_TIMESTAMP(6))
            """, ("@id",id), ("@trigger",trigger), ("@start",start.UtcDateTime), ("@end",end?.UtcDateTime),
            ("@before",before?.UtcDateTime), ("@next",trigger is "once" or "daily" or "weekly" ? start.UtcDateTime : null),
            ("@draft",JsonSerializer.Serialize(draft,MailCatalog.Json)), ("@frozen",JsonSerializer.Serialize(frozen,MailCatalog.Json)));
        return id;
    }

    /// <summary>参数 player 是账号 ID，campaign 是活动 ID。返回 Task&lt;long&gt;，统计该账号实际收到且可追溯的信件。</summary>
    private static Task<long> Delivered(string player, string campaign) => Query("""
        SELECT COUNT(*) FROM mail_campaign_delivery t JOIN mail_delivery d
          ON d.delivery_id=t.delivery_id AND d.player_id=t.player_id AND d.realm_id=t.realm_id
        WHERE t.realm_id=@realm AND t.player_id=@p AND t.campaign_id=@id
        """, ("@p",player), ("@id",campaign));

    /// <summary>无参数。返回 Task，验证未来新注册账号、严格注册边界和登录截止，重复登录不重发，心跳不算登录。</summary>
    [MySqlFact]
    public async Task RegistrationWindowRequiresRealmEntryAndStrictRegistrationBoundary()
    {
        await using var f = await SocialFixture.Create();
        var now = DateTimeOffset.UtcNow;
        string eligible = await Add("registeredLogin", now.AddHours(-1), now.AddHours(1));
        using var client = f.Factory.CreateClient();
        await using var account = await DailyQuestTests.Register(f.Factory, client);
        string authorization = client.DefaultRequestHeaders.Authorization!.ToString();
        string equal = await Add("registeredLogin", now.AddMinutes(-1), now.AddHours(1));
        await Query("UPDATE mail_campaign SET start_utc=(SELECT created_at FROM entry_account WHERE player_id=@p) WHERE id=@id",
            ("@p",account.Id), ("@id",equal));
        string expired = await Add("registeredLogin", now.AddHours(-1), now.AddSeconds(-1));
        await DailyQuestTests.Enter(client);
        Assert.Equal(1, await Delivered(account.Id,eligible));
        Assert.Equal(0, await Delivered(account.Id,equal));
        Assert.Equal(0, await Delivered(account.Id,expired));
        string createdWhileOnline = await Add("registeredLogin",now.AddHours(-2),now.AddHours(2));
        var store = f.Factory.Services.GetRequiredService<MailStore>();
        await store.ReadSummary(account.Id, default);
        Assert.Equal(0,await Delivered(account.Id,createdWhileOnline));
        var entry = f.Factory.Services.GetRequiredService<EntryStore>();
        await Task.WhenAll(entry.SelectRealm(authorization, default),entry.SelectRealm(authorization, default));
        Assert.Equal(1,await Delivered(account.Id,createdWhileOnline));
        Assert.Equal(1,await Delivered(account.Id,eligible));
        Assert.Equal(1,await Delivered(account.Id,"dailyQuest"));
    }

    /// <summary>无参数。返回 Task。验证可配置的在线日界、暂停恢复不补发往期，且并发刷新只发一次。</summary>
    [MySqlFact]
    public async Task OnlineCampaignsHonorCustomDayBoundaryAndDoNotReplayDisabledPeriods()
    {
        await using var f = await SocialFixture.Create();
        using var client = f.Factory.CreateClient();
        await using var account = await DailyQuestTests.Register(f.Factory, client);
        await DailyQuestTests.Enter(client);
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1).AddHours(15).AddMinutes(5));
        var campaign = await Add("periodicLogin", start);
        var clock = new Clock(start.AddMilliseconds(-1));
        var store = new MailStore(Database, MailCatalog.Load(), clock);
        await store.ReadSummary(account.Id, default);
        Assert.Equal(0, await Delivered(account.Id, campaign));
        clock.Now = start;
        await Task.WhenAll(store.ReadSummary(account.Id, default), store.ReadSummary(account.Id, default));
        Assert.Equal(1, await Delivered(account.Id, campaign));
        await Query("UPDATE mail_campaign SET enabled=0 WHERE id=@id", ("@id", campaign));
        clock.Now = start.AddDays(1);
        await store.ReadSummary(account.Id, default);
        Assert.Equal(1, await Delivered(account.Id, campaign));
        clock.Now = start.AddDays(2);
        await Query("UPDATE mail_campaign SET enabled=1 WHERE id=@id", ("@id", campaign));
        await store.ReadSummary(account.Id, default);
        Assert.Equal(2, await Delivered(account.Id, campaign));
    }

    /// <summary>无参数。返回 Task，覆盖只设注册上界、相等排除、开服礼包五项领取与同请求重试。</summary>
    [MySqlFact]
    public async Task LaunchGiftExcludesBoundaryAndCreditsAllFiveItemsOnce()
    {
        await using var f = await SocialFixture.Create();
        using var client = f.Factory.CreateClient();
        await using var account = await DailyQuestTests.Register(f.Factory, client);
        var lower = DateTimeOffset.UnixEpoch;
        var cutoff = DateTimeOffset.UtcNow.AddDays(1);
        var campaign = await Add("registeredLogin",lower,null,cutoff,
            [new("currency","bookmarks",100),new("currency","galaxyBookmarks",50),new("currency","mysticMedals",500),
             new("energy","energy",888),new("material","voucher",6)]);
        var equal = await Add("registeredLogin",lower,null,cutoff);
        await Query("UPDATE mail_campaign SET registered_before_utc=(SELECT created_at FROM entry_account WHERE player_id=@p) WHERE id=@id",
            ("@p",account.Id),("@id",equal));
        await DailyQuestTests.Enter(client);
        Assert.Equal(0,await Delivered(account.Id,equal));
        var letter = (await SocialFixture.Get(client,"/api/mail/inbox")).GetProperty("items").EnumerateArray()
            .Single(item=>item.GetProperty("title").GetString()==campaign);
        var input = new {requestId=SocialFixture.Id(),deliveryId=letter.GetProperty("deliveryId").GetString()};
        var wallet = await client.GetFromJsonAsync<JsonElement>("/api/summon");
        var energy = (await SocialFixture.Get(client,"/api/mail/summary")).GetProperty("energy").GetProperty("balance").GetInt32();
        const string vouchers = "SELECT COALESCE(SUM(balance),0) FROM inventory_artifact_material WHERE player_id=@p AND material_id='voucher'";
        long before = await f.Count(vouchers,account.Id);
        await SocialFixture.Post(client,"/api/mail/claim",input);
        await SocialFixture.Post(client,"/api/mail/claim",input);
        var after = await client.GetFromJsonAsync<JsonElement>("/api/summon");
        foreach(var (kind,quantity) in new[] {("bookmarks",100),("galaxyBookmarks",50),("mysticMedals",500)})
            Assert.Equal(quantity,after.GetProperty(kind).GetInt32()-wallet.GetProperty(kind).GetInt32());
        Assert.Equal(energy+888,(await SocialFixture.Get(client,"/api/mail/summary")).GetProperty("energy").GetProperty("balance").GetInt32());
        Assert.Equal(before+6,await f.Count(vouchers,account.Id));
    }

    /// <summary>无参数。返回 Task，验证重启时离线玩家按期补收，过期活动停止，两个调度器并发不会重复发放。</summary>
    [MySqlFact]
    public async Task OfflineTimersCatchUpWithinWindowExactlyOncePerDuePeriod()
    {
        await using var f = await SocialFixture.Create();
        using var client = f.Factory.CreateClient();
        await using var account = await DailyQuestTests.Register(f.Factory, client);
        await DailyQuestTests.Enter(client);
        await Query("UPDATE entry_account SET arena_expires_at=NULL WHERE player_id=@p",("@p",account.Id));
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(2).AddHours(6));
        var clock = new Clock(start.AddSeconds(-1));
        var first = new MailStore(Database, MailCatalog.Load(),clock);
        var second = new MailStore(Database, MailCatalog.Load(),clock);
        var once = await Add("once",start);
        var daily = await Add("daily",start);
        var weekly = await Add("weekly",start);
        var stopped = await Add("daily",start,start.AddDays(1));
        await first.ProcessPending(default);
        Assert.Equal(0,await Delivered(account.Id,once));
        clock.Now = start.AddDays(7);
        await Task.WhenAll(first.ProcessPending(default),second.ProcessPending(default));
        await second.ProcessPending(default);
        Assert.Equal(1,await Delivered(account.Id,once));
        Assert.Equal(8,await Delivered(account.Id,daily));
        Assert.Equal(2,await Delivered(account.Id,weekly));
        Assert.Equal(0,await Delivered(account.Id,stopped));
        Assert.Equal(1,await Delivered(account.Id,"dailyQuest"));
        Assert.Equal(12+await Delivered(account.Id,WelcomeId),
            await f.Count("SELECT COUNT(*) FROM mail_delivery WHERE player_id=@p",account.Id));
    }

    /// <summary>无参数。返回 Task。活动在测试内按需创建，初始化不触碰数据库。</summary>
    public Task InitializeAsync() => Task.CompletedTask;

    /// <summary>无参数。返回 Task，只清理本测试创建的活动和发放记录。</summary>
    public async Task DisposeAsync()
    {
        foreach(var id in campaigns)
            await Query("DELETE FROM mail_campaign_delivery WHERE campaign_id=@id; DELETE FROM mail_campaign WHERE id=@id",("@id",id));
    }
}
