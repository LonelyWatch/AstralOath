using System.Net;
using AstralOath.Server.Arena;
using AstralOath.Server.ArenaTower;
using AstralOath.Server.Attendance;
using AstralOath.Server.Battle;
using AstralOath.Server.BattleRecords;
using AstralOath.Server.Content;
using AstralOath.Server.Foundation;
using AstralOath.Server.Entry;
using AstralOath.Server.Dungeons;
using AstralOath.Server.Inventory;
using AstralOath.Server.Summon;
using AstralOath.Server.Mail;
using AstralOath.Server.Social;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting.WindowsServices;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null
});
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();
builder.Host.UseWindowsService(options => options.ServiceName = "AstralOath");
var connectionString = builder.Configuration.GetConnectionString("MySql");

if (args is ["migrate"])
{
    if (string.IsNullOrWhiteSpace(connectionString))
        throw new InvalidOperationException("ConnectionStrings:MySql is required to migrate.");

    using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
    Console.CancelKeyPress += (_, signal) =>
    {
        signal.Cancel = true;
        deadline.Cancel();
    };
    await DatabaseMigrator.ApplyAsync(connectionString, deadline.Token);
    Console.WriteLine("MySQL migrations applied.");
    return;
}

if (args is ["banners", var action])
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    Environment.ExitCode = await BannerPlan.Run(action,connectionString!,timeout.Token);
    return;
}

if (args is ["account-admin"])
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    Environment.ExitCode = await AccountAdmin.Run(connectionString!, timeout.Token);
    return;
}

if (args.FirstOrDefault() == "mail")
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(args is ["mail", "gold-makeup", ..] ? 30 : 2));
    Console.CancelKeyPress += (_, signal) => { signal.Cancel = true; deadline.Cancel(); };
    Environment.ExitCode = await MailCli.Run(args, connectionString, deadline.Token);
    return;
}

var settings = builder.Configuration.GetSection("Server");
var isDevelopment = builder.Environment.IsDevelopment();
var bindAddress = IPAddress.Parse(settings["BindAddress"] ?? "127.0.0.1");
var developmentAccess = new DevelopmentAccess(isDevelopment && IPAddress.IsLoopback(bindAddress));
builder.Services.AddSingleton(developmentAccess);
var port = settings.GetValue("Port", 7728);
var certificatePath = settings["CertificatePath"];
var useHttps = !isDevelopment || settings.GetValue<bool>("UseHttps") || !string.IsNullOrWhiteSpace(certificatePath);
if (!isDevelopment && string.IsNullOrWhiteSpace(certificatePath))
    throw new InvalidOperationException("Server:CertificatePath is required outside Development.");
if (!useHttps && !IPAddress.IsLoopback(bindAddress))
    throw new InvalidOperationException("Cleartext development endpoints require a loopback address.");
var certificatePassword = settings["CertificatePassword"];
var address = settings["CertificateIp"];
var directory = settings["AcmeDirectory"];
bool issueOnly = args is ["renew-ip"];
if (issueOnly && string.IsNullOrWhiteSpace(directory))
    throw new InvalidOperationException("renew-ip 需要 Server:AcmeDirectory。");
if (!string.IsNullOrWhiteSpace(address) || !string.IsNullOrWhiteSpace(directory))
{
    if (!IPAddress.TryParse(address, out var ip) || ip.ToString() != address ||
        string.IsNullOrWhiteSpace(certificatePath) || !Path.IsPathFullyQualified(certificatePath))
        throw new InvalidOperationException("请为 IP 证书配置标准 IP 地址和绝对证书路径。");
    if (!string.IsNullOrWhiteSpace(directory))
    {
        if (port == 80) throw new InvalidOperationException("TCP 80 必须留给 IP 验证。");
        var accepted = settings.GetValue<bool>("AcceptAcmeTerms");
        var publicRoot = builder.Configuration["Content:Root"];
        var hostRoot = builder.Environment.ContentRootPath;
        // log 接收脱敏日志，返回使用同一固定 IP 和独立状态路径的 IpRenewal 任务。
        IpRenewal CreateIssuer(ILogger<IpRenewal> log) =>
            new(directory, certificatePath, certificatePassword ?? "", ip, accepted, hostRoot, publicRoot, log);
        bool bootstrap = issueOnly;
        if (!bootstrap)
        {
            try
            {
                using var existing = new CertificateFile(CertificateFile.Read(certificatePath), certificatePassword, ip);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or System.Security.Cryptography.CryptographicException)
            {
                bootstrap = true;
            }
        }
        if (bootstrap)
        {
            using var logs = LoggerFactory.Create(logging => logging.AddJsonConsole());
            using var issuer = CreateIssuer(logs.CreateLogger<IpRenewal>());
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(16));
            ConsoleCancelEventHandler cancel = (_, signal) => { signal.Cancel = true; deadline.Cancel(); };
            Console.CancelKeyPress += cancel;
            try
            {
                if (!await issuer.RenewAsync(deadline.Token)) Environment.ExitCode = 1;
            }
            finally { Console.CancelKeyPress -= cancel; }
            if (issueOnly || Environment.ExitCode != 0) return;
        }
        builder.Services.AddHostedService(services => CreateIssuer(services.GetRequiredService<ILogger<IpRenewal>>()));
    }
    builder.Services.AddSingleton(services => new LiveCertificate(certificatePath, certificatePassword, ip,
        services.GetRequiredService<ILogger<LiveCertificate>>()));
    builder.Services.AddHostedService(services => services.GetRequiredService<LiveCertificate>());
}
builder.WebHost.ConfigureKestrel(kestrel =>
{
    // The fixed listener below owns the address and TLS settings. Ignore
    // Kestrel's default endpoint loader, including config changes after startup.
    kestrel.Configure(new ConfigurationBuilder().Build(), reloadOnChange: false);
    kestrel.Listen(bindAddress, port, listener =>
    {
        if (!string.IsNullOrWhiteSpace(address))
            listener.UseHttps(kestrel.ApplicationServices.GetRequiredService<LiveCertificate>().Configure);
        else if (!string.IsNullOrWhiteSpace(certificatePath))
            listener.UseHttps(certificatePath, certificatePassword);
        else if (useHttps)
            listener.UseHttps();
    });
});
builder.Services.AddSingleton(services => new EchoStore(services.GetRequiredService<IConfiguration>().GetConnectionString("MySql")));
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>(
    "foundation_database", failureStatus: HealthStatus.Unhealthy, tags: ["ready"], timeout: TimeSpan.FromSeconds(3));
builder.Services.AddRequestTimeouts();
builder.Services.AddSingleton<OnlineContent>();
builder.Services.AddHostedService(services => services.GetRequiredService<OnlineContent>());
builder.Services.AddArena();
builder.Services.AddSingleton<TowerCatalog>();
builder.Services.AddSingleton<TowerStore>();
builder.Services.AddHostedService<TowerWeekly>();
builder.Services.AddSingleton(_ => new DungeonBattle());
builder.Services.AddSingleton<DungeonStore>();
builder.Services.AddSingleton<DungeonSquads>();
builder.Services.AddSingleton<BattleRecordStore>();
builder.Services.AddEntry();
builder.Services.AddInventory();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<MerurinStore>();
builder.Services.AddSingleton<RookieStore>();
builder.Services.AddSummon();
builder.Services.AddMail();
builder.Services.AddSocial();

var app = builder.Build();
if (app.Configuration.GetValue<bool>(WebHostDefaults.PreferHostingUrlsKey)
    || app.Configuration.GetSection("Kestrel:Endpoints").Exists())
    throw new InvalidOperationException("Configure the listener under Server. preferHostingUrls and Kestrel:Endpoints are unsupported.");
app.UseRequestTimeouts();
app.UseRateLimiter();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
app.MapFoundationEcho(developmentAccess.Enabled);
app.MapContentDelivery();
app.MapArena();
app.MapArenaTower();
app.MapDungeons();
app.MapBattleRecords();
app.MapEntry();
app.MapInventory();
app.MapAttendance();
app.MapSummon();
app.MapMail();
app.MapSocial();
if (developmentAccess.Enabled)
{
    app.MapDevelopmentGm();
    app.MapDevelopmentMail();
}
if (app.Configuration.GetValue<bool>("BattlePreview:Enabled"))
{
    if (!developmentAccess.Enabled)
        throw new InvalidOperationException("The battle preview room is available only in loopback Development.");
    app.MapBattlePreview();
}
app.Run();

public partial class Program { }
