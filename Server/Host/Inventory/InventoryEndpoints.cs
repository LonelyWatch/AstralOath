using AstralOath.Server.Arena;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Summon;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using static AstralOath.Server.Entry.AuthenticatedPlayerRequest;

namespace AstralOath.Server.Inventory;

internal static class InventoryEndpoints
{
    /// <summary>services 为宿主服务集合。返回 void，注册库存服务并将开发材料和训练装备限定在本机开发服。</summary>
    internal static void AddInventory(this IServiceCollection services)
    {
        services.AddSingleton(_ => ArtifactCatalogReader.Load());
        services.AddSingleton(provider =>
        {
            var heroes = provider.GetRequiredService<ArenaBattleCatalog>();
            SpecialtyCatalog.Validate(heroes.GrowthCatalog);
            var config = provider.GetRequiredService<IConfiguration>();
            bool development = provider.GetRequiredService<DevelopmentAccess>().Enabled;
            return new InventoryStore(config.GetConnectionString("MySql"),
                provider.GetRequiredService<AstralOath.Shared.Battle.ArtifactCatalog>(), heroes,
                development, development && config.GetValue<bool>("Inventory:DevelopmentEquipmentGrant"),
                provider.GetRequiredService<SummonStore>(), provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<Mail.MailStore>());
        });
    }

    /// <summary>app（WebApplication）是服务宿主。返回 void，注册库存、装备锁回执协商和商店接口。</summary>
    internal static void MapInventory(this WebApplication app)
    {
        var inventory = app.MapGroup("/api/inventory");
        var shop = app.MapGroup("/api/shop");
        shop.WithRequestTimeout(TimeSpan.FromSeconds(10));
        shop.MapGet("/arena", (HttpContext http, ArenaStore sessions, InventoryStore store, CancellationToken ct) =>
            Handle(app, http, sessions, id => store.ReadShop(id, "arena", ct), ct));
        shop.MapGet("/catalog", (string category, HttpContext http, ArenaStore sessions, InventoryStore store, CancellationToken ct) =>
            Handle(app, http, sessions, id => store.ReadShop(id, category, ct), ct));
        shop.MapPost("/exchanges", (AstralOath.Server.Shop.CommerceBuy input, HttpContext http, ArenaStore sessions, InventoryStore store, CancellationToken ct) =>
            Handle(app, http, sessions, id => store.Exchange(id, input, false, ct), ct))
            .WithMetadata(new RequestSizeLimitAttribute(2048));
        var wallet = app.MapGroup("/api/wallet/exchanges");
        wallet.WithRequestTimeout(TimeSpan.FromSeconds(10));
        wallet.MapGet("", (HttpContext http, ArenaStore sessions, InventoryStore store, CancellationToken ct) =>
            Handle(app, http, sessions, id => store.ReadShop(id, "wallet", ct), ct));
        wallet.MapPost("", (AstralOath.Server.Shop.CommerceBuy input, HttpContext http, ArenaStore sessions, InventoryStore store, CancellationToken ct) =>
            Handle(app, http, sessions, id => store.Exchange(id, input, true, ct), ct))
            .WithMetadata(new RequestSizeLimitAttribute(2048));
        inventory.WithRequestTimeout(TimeSpan.FromSeconds(10));
        inventory.MapGet("/heroes", (HttpContext http, ArenaStore sessions, InventoryStore store,
            CancellationToken cancellation) => Handle(app, http, sessions,
                id => store.ReadHeroes(id, cancellation), cancellation));
        inventory.MapGet("/growth", (HttpContext http, ArenaStore sessions, InventoryStore store, CancellationToken ct) =>
            Handle(app, http, sessions, id => store.ReadGrowthBag(id, ct), ct));
        inventory.MapGet("/choices/{itemId}", (HttpContext http, string itemId, ArenaStore sessions,
            InventoryStore store, SummonCatalog catalog, CancellationToken ct) =>
            Handle(app, http, sessions, id => store.ReadChoice(id, itemId, catalog, ct), ct));
        inventory.MapPost("/choices/{itemId}", (HttpContext http, string itemId, RookieChoiceRequest input,
            ArenaStore sessions, InventoryStore store, SummonCatalog catalog, SummonStore summon, CancellationToken ct) =>
            Handle(app, http, sessions, id => store.RedeemChoice(id, itemId, input, catalog, summon, ct), ct))
            .WithMetadata(new RequestSizeLimitAttribute(2048));
        inventory.MapPost("/heroes/actions", (HttpContext http, HeroOperation input, ArenaStore sessions,
            InventoryStore store, CancellationToken ct) => Handle(app, http, sessions, id => store.HeroAction(id, input, ct), ct))
            .WithMetadata(new RequestSizeLimitAttribute(2048));
        inventory.MapGet("/heroes/{instanceId}/growth", (HttpContext http, string instanceId, ArenaStore sessions, InventoryStore store, CancellationToken ct) =>
            Handle(app, http, sessions, id => store.HeroGrowth(id, instanceId, null, ct), ct));
        inventory.MapPost("/heroes/{instanceId}/growth", (HttpContext http, string instanceId, GrowthCommand input, ArenaStore sessions, InventoryStore store, CancellationToken ct) =>
            Handle(app, http, sessions, id => store.HeroGrowth(id, instanceId, input, ct), ct))
            .WithMetadata(new RequestSizeLimitAttribute(4096));
        inventory.MapGet("/artifacts", (HttpContext http, ArenaStore sessions, InventoryStore store,
            CancellationToken cancellation) => Handle(app, http, sessions,
                id => store.ReadArtifacts(id, cancellation), cancellation));
        inventory.MapGet("/equipment", (HttpContext http, ArenaStore sessions, InventoryStore store,
            CancellationToken cancellation) => Handle(app, http, sessions,
                id => store.ReadEquipment(id, cancellation), cancellation));
        inventory.MapGet("/equipment/enhancement-rules", (HttpContext http, ArenaStore sessions,
            CancellationToken cancellation) => Handle(app, http, sessions,
                _ => Task.FromResult(EquipmentEnhancementCatalog.Rules), cancellation));
        inventory.MapPost("/equipment/{instanceId}/enhance", (HttpContext http, string instanceId,
            EquipmentEnhancementRequest request, ArenaStore sessions, InventoryStore store, CancellationToken cancellation) =>
            Handle(app, http, sessions, id => store.EnhanceEquipment(id, instanceId, request, cancellation), cancellation))
            .WithMetadata(new RequestSizeLimitAttribute(4096));
        inventory.MapMethods("/equipment", [HttpMethods.Head], (HttpContext http, ArenaStore sessions, InventoryStore store,
            CancellationToken cancellation) => Handle(app, http, sessions, id => store.ReadEquipmentVersion(id, cancellation),
                cancellation, version => EquipmentVersionResponse(http, version)));
        inventory.MapPost("/equipment/actions", (HttpContext http, EquipmentMutation request, ArenaStore sessions,
            InventoryStore store, CancellationToken cancellation) =>
            (request.Action is "lock" or "unlock") && http.Request.Headers["X-Equipment-Lock-Delta"] == "1"
                ? Handle(app, http, sessions, id => store.ChangeEquipmentLock(id, request, cancellation), cancellation)
                : Handle(app, http, sessions, id => store.ChangeEquipment(id, request, cancellation), cancellation))
            // 一次提交所有勾选的部位和实例号，按 2000 格全选预留请求空间。
            .WithMetadata(new RequestSizeLimitAttribute(256 * 1024));
        inventory.MapPost("/artifacts/sell", (HttpContext http, ArtifactSale request, ArenaStore sessions,
            InventoryStore store, CancellationToken cancellation) => Handle(app, http, sessions,
                id => store.SellArtifacts(id, request, cancellation), cancellation))
            .WithMetadata(new RequestSizeLimitAttribute(32 * 1024));
        inventory.MapPost("/artifacts/{instanceId}/{action}", (HttpContext http, string instanceId, string action,
            ArtifactMutation request, ArenaStore sessions, InventoryStore store, CancellationToken cancellation) =>
            Handle(app, http, sessions, id => store.ChangeArtifact(id, instanceId, action, request, cancellation), cancellation))
            .WithMetadata(new RequestSizeLimitAttribute(16 * 1024));
    }

    internal static void MapDevelopmentGm(this WebApplication app)
    {
        var gm = app.MapGroup("/api/development/gm");
        gm.WithRequestTimeout(TimeSpan.FromSeconds(10));
        gm.WithMetadata(new RequestSizeLimitAttribute(4096));
        gm.MapGet("", (HttpContext http, ArenaStore auth, SummonStore store, InventoryStore inventory, CancellationToken ct) =>
            Handle(app, http, auth, id => store.DevelopmentGm(id, null, inventory, ct), ct));
        gm.MapPost("/actions", (DevelopmentGmAction action, HttpContext http, ArenaStore auth, SummonStore store,
            InventoryStore inventory, CancellationToken ct) =>
            Handle(app, http, auth, id => store.DevelopmentGm(id, action, inventory, ct), ct));
    }

    private static IResult EquipmentVersionResponse(HttpContext http, long version)
    {
        var tag = new EntityTagHeaderValue(FormattableString.Invariant($"\"{version}\""));
        http.Response.GetTypedHeaders().ETag = tag;
        bool unchanged = http.Request.GetTypedHeaders().IfNoneMatch?.Any(known =>
            known == EntityTagHeaderValue.Any || tag.Compare(known, useStrongComparison: false)) == true;
        return Results.StatusCode(unchanged ? StatusCodes.Status304NotModified : StatusCodes.Status200OK);
    }
}
