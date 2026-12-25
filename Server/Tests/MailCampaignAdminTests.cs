using AstralOath.Server.Entry;
using AstralOath.Server.Mail;
using System.Text.Json;
using MySqlConnector;
using Xunit;

[Collection("Daily quest accounts")]
public sealed class MailCampaignAdminTests
{
    private static string Database => Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;

    // 无参数，返回 Task。确认内置礼包使用通用活动，编辑、受众预览、投递与实际服务日规则一致。
    [MySqlFact]
    public async Task WelcomeMailAndEditableRegistrationWindowMatchEligibleAudience()
    {
        await using var fixture = await SocialFixture.Create();
        using var client = fixture.Factory.CreateBattleClient();
        await using var account = await DailyQuestTests.Register(fixture.Factory, client);
        await DailyQuestTests.Enter(client);
        await using var db = new MySqlConnection(Database);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await db.OpenAsync(ct);
        var catalog = MailCatalog.Load();
        var store = new MailStore(Database, catalog);
        // action 为活动操作，参数 payload 为请求体，返回 Task<MailCampaignView> 对比保存前后字段。
        async Task<MailCampaignView> Run(string action, object payload) =>
            Assert.IsType<MailCampaignView>(await store.Campaign(action, JsonSerializer.Serialize(payload, MailCatalog.Json), "test", ct));

        var welcome = await Run("detail", new { id = "8a43249b43a7404f8e289781593ac163" });
        Assert.True(welcome.Enabled);
        Assert.Equal("periodicLogin", welcome.Trigger);
        Assert.Equal(3, welcome.RegistrationDays);
        Assert.Equal(new DateTimeOffset(2026,12,25,16,0,0,TimeSpan.Zero), welcome.RegistrationFromUtc);
        Assert.Equal(JsonSerializer.Serialize(catalog.Freeze(welcome.Draft)), JsonSerializer.Serialize(welcome.Frozen));
        using var read = new MySqlCommand("SELECT created_at FROM entry_account WHERE player_id=@p", db);
        read.Parameters.AddWithValue("@p", account.Id);
        var registered = new DateTimeOffset(DateTime.SpecifyKind((DateTime)(await read.ExecuteScalarAsync(ct))!, DateTimeKind.Utc));
        var id = SocialFixture.Id();
        var input = new MailCampaignEdit(id, 0, "注册欢迎测试", welcome.Trigger, registered.AddMinutes(-1), null,
            false, welcome.Draft, RegistrationDays: 3, RegistrationFromUtc: registered);
        var preview = await Run("preview", input);
        var excluded = await Run("preview", input with { RegistrationFromUtc = registered.AddTicks(10) });
        Assert.Equal(excluded.EligibleCount + 1, preview.EligibleCount);
        foreach (var invalid in new[] { input with { RegistrationDays = null }, input with { RegistrationDays = 0 },
            input with { Trigger = "daily" }, input with { EndUtc = registered } })
            Assert.Equal("invalid_mail_campaign", (await Assert.ThrowsAsync<EntryProblem>(() => Run("save", invalid))).Code);
        try
        {
            var created = await Run("save", input);
            Assert.Equal(preview.EligibleCount, created.EligibleCount);
            Assert.Equal(registered, created.RegistrationFromUtc);
            var edited = await Run("save", input with { Version = created.Version, RegistrationDays = 2, RegistrationFromUtc = null });
            Assert.Equal(2, edited.RegistrationDays);
            Assert.Null(edited.RegistrationFromUtc);
        }
        finally
        {
            using var cleanup = new MySqlCommand("DELETE FROM mail_campaign WHERE id=@id", db);
            cleanup.Parameters.AddWithValue("@id", id);
            await cleanup.ExecuteNonQueryAsync(ct);
        }
    }

    // 验证全新数据库已安装内置每日登录活动。无参数，返回 Task，在完成迁移及只读检查后结束。
    [MySqlFact]
    public async Task MigrationRegistersTheDailyLoginSchedule()
    {
        await using var fixture = await SocialFixture.Create();
        Assert.Equal(1, await fixture.Count("""
            SELECT COUNT(*) FROM mail_campaign WHERE realm_id=@p AND id='dailyQuest'
              AND trigger_kind='periodicLogin' AND enabled=TRUE AND start_utc='2000-01-01 19:00:00' AND end_utc IS NULL
            """, EntryEndpoints.RealmId));
    }

    // 无参数，返回 Task。验证正式账号的严格注册时间边界、预览无写入、版本冲突以及停启不重置已发记录。
    [MySqlFact]
    public async Task PreviewMatchesRealAccountsAndNeverReopensAnExecutedSchedule()
    {
        await using var fixture = await SocialFixture.Create();
        using var client = fixture.Factory.CreateBattleClient();
        await using var account = await DailyQuestTests.Register(fixture.Factory, client);
        await DailyQuestTests.Enter(client);
        await using var db = new MySqlConnection(Database);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await db.OpenAsync(ct);
        var id = SocialFixture.Id();
        var store = new MailStore(Database, MailCatalog.Load());
        using var read = new MySqlCommand("SELECT created_at FROM entry_account WHERE player_id=@p", db);
        read.Parameters.AddWithValue("@p", account.Id);
        var registered = new DateTimeOffset(DateTime.SpecifyKind((DateTime)(await read.ExecuteScalarAsync(ct))!, DateTimeKind.Utc));
        var draft = new MailDraft(TemplateId: "maintenance");
        var input = new MailCampaignEdit(id, 0, "登录补偿", "registeredLogin", registered, registered.AddDays(1), false, draft);
        // string action 为管理指令，object payload 为请求体。返回 Task<MailCampaignView> 以便核对活动快照。
        async Task<MailCampaignView> Run(string action, object payload) =>
            Assert.IsType<MailCampaignView>(await store.Campaign(action, System.Text.Json.JsonSerializer.Serialize(payload, MailCatalog.Json), "test", ct));

        var preview = await Run("preview", input);
        var matching = input with { StartUtc = null, EndUtc = null, RegisteredBeforeUtc = registered.AddTicks(10) };
        var exact = await Run("preview", matching with { RegisteredBeforeUtc = registered });
        var inclusive = await Run("preview", matching);
        Assert.Equal(exact.EligibleCount + 1, inclusive.EligibleCount);
        var oneTickEarlier = await Run("preview", input with { StartUtc = registered.AddTicks(-10) });
        Assert.Equal(preview.EligibleCount + 1, oneTickEarlier.EligibleCount);
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM mail_campaign WHERE id=@p", id));
        Assert.Equal("invalid_mail_spec", (await Assert.ThrowsAsync<EntryProblem>(() =>
            Run("save", matching with { Draft = new(Title: "非法奖励", Attachments: [new("currency","bad",1)]) }))).Code);
        try
        {
            var created = await Run("save", matching);
            Assert.Equal(1, created.Version);
            Assert.NotEmpty(created.Frozen.Rewards);
            Assert.Equal("mail_campaign_conflict", (await Assert.ThrowsAsync<EntryProblem>(() => Run("save", matching))).Code);
            var scheduled = matching with { Trigger = "once", StartUtc = registered.AddMinutes(30), RegisteredBeforeUtc = null, Version = 1 };
            var edit = await Run("save", scheduled);
            Assert.Equal(scheduled.StartUtc, edit.NextRunUtc);
            using var finish = new MySqlCommand("UPDATE mail_campaign SET next_run_utc=NULL WHERE id=@id", db);
            finish.Parameters.AddWithValue("@id", id);
            await finish.ExecuteNonQueryAsync(ct);
            var enabled = await Run("toggle", new { id, version = edit.Version, enabled = true });
            Assert.True(enabled.TriggerLocked);
            Assert.Null(enabled.NextRunUtc);
            var changed = scheduled with { Version = enabled.Version, StartUtc = scheduled.StartUtc!.Value.AddDays(1) };
            Assert.Equal("mail_campaign_locked", (await Assert.ThrowsAsync<EntryProblem>(() => Run("save", changed))).Code);
            var detail = await Run("detail", new { id });
            Assert.Equal(enabled.Version, detail.Version);
            Assert.Equal(3, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE subject_id=@p AND operation LIKE 'mail.campaign.%'", id));
        }
        finally
        {
            using var cleanup = new MySqlCommand("DELETE FROM mail_campaign WHERE id=@id", db);
            cleanup.Parameters.AddWithValue("@id", id);
            await cleanup.ExecuteNonQueryAsync(ct);
        }
    }

    // 无参数，返回 Task。核对默认六项奖励能完整回填并预览，额外资源不开放给普通运营邮件。
    [MySqlFact]
    public async Task DailyRewardsRoundTripWithoutExposingSpecialItems()
    {
        await using var fixture = await SocialFixture.Create();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var store = new MailStore(Database, MailCatalog.Load());
        var daily = Assert.IsType<MailCampaignView>(await store.Campaign("detail", """{"id":"dailyQuest"}""", "test", timeout.Token));
        Assert.Equal(new[] { 200, 300000, 100, 10, 10, 1 }, daily.Draft.Attachments!.Select(x => x.Quantity));
        var edit = new MailCampaignEdit(daily.Id, daily.Version, daily.Name, daily.Trigger, daily.StartUtc, daily.EndUtc, true, daily.Draft);
        var preview = Assert.IsType<MailCampaignView>(await store.Campaign("preview",
            System.Text.Json.JsonSerializer.Serialize(edit, MailCatalog.Json), "test", timeout.Token));
        Assert.Equal(daily.Frozen.Attachments.Select(x => x.Key), preview.Frozen.Attachments.Select(x => x.Key));
        Assert.Throws<EntryProblem>(() => MailCatalog.Load().Freeze(daily.Draft));
    }
}
