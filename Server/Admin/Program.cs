using AstralOath.Admin;
using MySqlConnector;
using System.Net;

var port = int.Parse(Environment.GetEnvironmentVariable("ASTRAL_ADMIN_PORT") ?? "7729");
if (port is < 1024 or > 65535) throw new InvalidOperationException("Invalid local admin port.");
var db = new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ASTRAL_ADMIN_DB") ?? "")
{
    ConnectionTimeout = 5, DefaultCommandTimeout = 15, MaximumPoolSize = 12
};
if (db.Server != "127.0.0.1" || string.IsNullOrEmpty(db.Database) || string.IsNullOrEmpty(db.Password))
    throw new InvalidOperationException("The local development database is required.");
var privateRoot = Environment.GetEnvironmentVariable("ASTRAL_ADMIN_PRIVATE")
    ?? throw new InvalidOperationException("Missing admin private directory.");
var password = File.ReadAllText(Path.Combine(privateRoot,"Access.txt")).Trim();

var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions {ContentRootPath = AppContext.BaseDirectory});
builder.Configuration.Sources.Clear();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Listen(IPAddress.Loopback,port);
    options.Limits.MaxRequestBodySize = 64 * 1024;
    options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
});
await using var app = builder.Build();
AdminSession.Install(app,port,password);
string Asset(string file) => Path.Combine(AppContext.BaseDirectory,"wwwroot",file);
app.MapGet("/", () => Results.File(Asset("Index.html"),"text/html; charset=utf-8"));
app.MapGet("/Panel.css", () => Results.File(Asset("Panel.css"),"text/css; charset=utf-8"));
app.MapGet("/Panel.js", () => Results.File(Asset("Panel.js"),"text/javascript; charset=utf-8"));
app.MapGet("/Banner.css", () => Results.File(Asset("Banner.css"),"text/css; charset=utf-8"));
app.MapGet("/Banner.js", () => Results.File(Asset("Banner.js"),"text/javascript; charset=utf-8"));
app.MapGet("/Gear.js", () => Results.Stream(
    typeof(AdminMail).Assembly.GetManifestResourceStream("AstralOath.Admin.Gear.js")!, "text/javascript; charset=utf-8"));
EquipmentPictures.Map(app);
BannerApi.Map(app, db.ConnectionString);
app.MapGet("/favicon.ico", () => Results.NoContent());
AdminQueries.Map(app,db.ConnectionString);
AccountApi.Map(app,db.ConnectionString);
AdminMail.Map(app,db.ConnectionString);
MailCampaignApi.Map(app,db.ConnectionString);
await app.RunAsync();
