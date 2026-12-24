using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using AstralOath.Server.Summon;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

[CollectionDefinition("Summon live configuration", DisableParallelization = true)]
public sealed class BannerLiveCollection { }

[Collection("Summon live configuration")]
public sealed class BannerLiveTests
{
    private static string Database => Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;

    // 从子进程调用正式卡池命令。string action 为操作，BannerRequest input 为排期，int expected 为期望退出码。
    // CancellationToken ct 限制命令耗时，返回 Task<JsonElement>，结果为排期快照或业务错误。
    private static async Task<JsonElement> Publish(string action, BannerRequest input, int expected, CancellationToken ct)
    {
        var dotnet = Path.Combine(Environment.GetEnvironmentVariable("DOTNET_ROOT") ?? "",
            OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        var start = new ProcessStartInfo(dotnet)
        {
            ArgumentList = { typeof(BannerPlan).Assembly.Location, "banners", action },
            CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        start.Environment["ConnectionStrings__MySql"] = Database;
        using var process = Process.Start(start)!;
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(ct);
            var error = process.StandardError.ReadToEndAsync(ct);
            // 模拟网页直传中文 UTF-8，避免默认的 ASCII 转义掩盖 Windows 控制台编码差异。
            var json = new JsonSerializerOptions(SummonCatalog.JsonOptions)
            {
                Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.CjkUnifiedIdeographs)
            };
            await process.StandardInput.WriteAsync(JsonSerializer.Serialize(input, json).AsMemory(), ct);
            process.StandardInput.Close();
            await process.WaitForExitAsync(ct);
            Assert.Equal(expected, process.ExitCode);
            return JsonSerializer.Deserialize<JsonElement>(expected == 0 ? await output : await error);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
    }

    // 无参数，返回 Task。验证一次真实发布对已登录的玩家即时生效，旧报价不扣款，双档保底沿用并按新人选开奖。
    [MySqlFact]
    public async Task LiveMysticRosterInvalidatesQuotesAndRetainsBothCounters()
    {
        await using var fixture = await SocialFixture.Create();
        var (guest, player) = await fixture.Guest();
        using var http = guest;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        await using var db = new MySqlConnection(Database);
        await db.OpenAsync(ct);
        using var check = new MySqlCommand("SELECT version_no=0 AND config_json IS NULL FROM summon_plan WHERE id=1", db);
        Assert.Equal(1, Convert.ToInt32(await check.ExecuteScalarAsync(ct)));
        var store = fixture.Factory.Services.GetRequiredService<SummonStore>();
        await store.DevelopmentGm(player, new(SocialFixture.Id(), "set", "mysticMedals", 100), new(Database), ct);
        var plan = BannerPlan.Load(null);
        var banner = plan.Banners.Single(b => b.Kind == "mystic");
        var update = new BannerRequest(0, banner with { Title = "测试新排期", Heroes = ["c2019", "c2011"] }, false);
        using var seed = new MySqlCommand("""
            INSERT INTO summon_pity(player_id,realm_id,banner_id,misses,four_misses,selected_five,selected_four)
            VALUES (@p,'undying-memory',@key,200,110,'c2049','c2036')
            """, db);
        seed.Parameters.AddWithValue("@p", player);
        seed.Parameters.AddWithValue("@key", SummonStore.PityKey(plan.Catalog.Active(DateTimeOffset.UtcNow).Single(x => x.Id == banner.Id)));
        await seed.ExecuteNonQueryAsync(ct);

        // 无参数，返回 Task<SummonBannerView>，获取同一会话中的最新神秘池报价。
        async Task<SummonBannerView> Read() =>
            (await http.GetFromJsonAsync<SummonState>("/api/summon", ct))!.Banners.Single(x => x.Id == banner.Id);

        var before = await Read();
        Assert.Equal(("c2049", "c2036", 200, 110), (before.SelectedFive, before.SelectedFour, before.FiveMisses, before.FourMisses));
        try
        {
            var preview = await Publish("preview", update, 0, ct);
            Assert.Equal(0, preview.GetProperty("version").GetInt64());
            Assert.Equal(before.Revision, (await Read()).Revision);
            var saved = await Publish("save", update, 0, ct);
            Assert.Equal(1, saved.GetProperty("version").GetInt64());
            Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM summon_plan_log WHERE version_no=1 AND banner_id=@p", banner.Id));
            Assert.True((await Publish("save", update, 2, ct)).TryGetProperty("error", out _));

            var request = new SummonRequest(SocialFixture.Id(), banner.Id, before.Revision, 1, before.Payment);
            using var rejected = await http.PostAsJsonAsync("/api/summon/draw", request, ct);
            Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
            Assert.Equal("banner_changed", (await rejected.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("code").GetString());
            var after = await Read();
            Assert.NotEqual(before.Revision, after.Revision);
            Assert.Equal(update.Banner.Title, after.Title);
            Assert.Equal(("c2019", "c2011", 200, 110), (after.SelectedFive, after.SelectedFour, after.FiveMisses, after.FourMisses));
            using var draw = await http.PostAsJsonAsync("/api/summon/draw", request with { Revision = after.Revision }, ct);
            draw.EnsureSuccessStatusCode();
            var receipt = (await draw.Content.ReadFromJsonAsync<SummonReceipt>(ct))!;
            Assert.Equal("c2019", Assert.Single(receipt.Results).TemplateId);
            Assert.Equal((50, 0, 110), (receipt.MysticMedals, receipt.FiveMisses, receipt.FourMisses));
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await using var tx = await db.BeginTransactionAsync(cleanup.Token);
            using var restore = new MySqlCommand("""
                UPDATE summon_plan p JOIN summon_plan_log l ON l.version_no=p.version_no
                SET p.version_no=0,p.config_json=NULL WHERE p.id=1 AND p.version_no=1 AND l.banner_id=@id;
                DELETE FROM summon_plan_log WHERE version_no=1 AND banner_id=@id AND ROW_COUNT()=1;
                """, db, tx);
            restore.Parameters.AddWithValue("@id", banner.Id);
            await restore.ExecuteNonQueryAsync(cleanup.Token);
            await tx.CommitAsync(cleanup.Token);
        }
        Assert.Equal(before.Revision, (await Read()).Revision);
    }
}
