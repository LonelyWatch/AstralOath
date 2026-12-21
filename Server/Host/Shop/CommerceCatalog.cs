using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Inventory;
using AstralOath.Server.Summon;
using AstralOath.Shared.Battle;

namespace AstralOath.Server.Shop;

internal sealed record CommerceReward(string Id, int Quantity);
internal sealed record CommerceItem(string Id, string Name, string Material, int Quantity, int Price,
    string Period, int Limit, string Currency = "conquest_point", string Description = "", string Icon = "",
    string Payment = "exchange", string DisplayPrice = "", int BonusQuantity = 0, string[]? Entries = null,
    CommerceReward[]? ExtraRewards = null, DateTimeOffset? StartsAtUtc = null, DateTimeOffset? EndsAtUtc = null,
    bool Pickup = false, string[]? Rotation = null, int RotationDays = 0, DateTimeOffset? RotationStartUtc = null,
    int RequiredRank = 0, int DurationDays = 0, int ListPrice = 0, EquipmentGrant? Equipment = null)
{
    // Generated only from the active schedule, never taken from a purchase request.
    internal string? PeriodKey { get; init; }
    internal string? ArtifactId { get; init; }
    internal bool RankLocked { get; init; }
}
internal sealed record CommerceQuote(string Category, string Revision, CommerceItem[] Items);
internal sealed record CommerceBuy(string RequestId, string OfferId, int Quantity, string Revision);
internal sealed record CommerceCurrency(string Id, long Balance, long Revision, int NaturalCap = 0);
internal sealed record CommerceLine(string Id, string Name, string Material, int Quantity, int Price, string Period,
    int Limit, int Remaining, int Owned, string[]? Entries, string Currency, string Description, string Icon,
    string Payment, string DisplayPrice, int MaxQuantity, int BonusQuantity, string? ArtifactId = null,
    DateTimeOffset? EndsAtUtc = null, CommerceReward[]? ExtraRewards = null, int RequiredRank = 0, int DurationDays = 0,
    bool RankLocked = false, int ListPrice = 0, OwnedEquipment? Equipment = null);
internal sealed record CommercePage(long Balance, string Revision, string Category, CommerceCurrency[] Currencies,
    CommerceLine[] Offers, DateTimeOffset ServerTimeUtc = default, int Rank = 0);
internal sealed record CommerceReceipt(string RequestId, string OfferId, int Quantity, CommercePage Page,
    CommerceReward[]? Rewards = null, string? DeliveryId = null);

internal static class CommerceCatalog
{
    internal const int BalanceLimit = 1_000_000_000;
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    static readonly CommerceQuote[] Quotes = LoadAll();

    static CommerceQuote[] LoadAll()
    {
        CommerceQuote[] quotes = [Load("arena", "Arena"), Load("wallet", "Wallet"), Load("normal", "Normal"),
            Load("sky", "Sky"), Load("transmit", "Transmit"), Load("powder", "Powder"), Load("packs", "Packs"),
            Load("skystones", "Skystones")];
        // Wallet shortcuts have the same ID, debit and quota as their corresponding shop rows.
        foreach (var group in quotes.SelectMany(q => q.Items.Select(item => (q.Category, item))).GroupBy(x => x.item.Id))
        {
            if (group.Count() == 1) continue;
            var first = group.First().item;
            if (group.Count() != 2 || group.First().Category != "wallet" || group.Last().Category is not ("normal" or "sky") ||
                group.Any(x => x.item.Material != first.Material || x.item.Quantity != first.Quantity || x.item.Price != first.Price ||
                    x.item.Currency != first.Currency || x.item.Period != first.Period || x.item.Limit != first.Limit ||
                    x.item.BonusQuantity != 0 || x.item.ExtraRewards is { Length: > 0 } || x.item.StartsAtUtc != null || x.item.EndsAtUtc != null))
                throw new InvalidDataException("Conflicting commerce ID: " + first.Id);
        }
        string revision = Digest(string.Join('|', quotes.Select(quote => quote.Revision)));
        return quotes.Select(quote => quote with { Revision = revision }).ToArray();
    }

    static string Digest(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    internal static CommerceQuote Get(string category) => Quotes.FirstOrDefault(quote => quote.Category == category)
        ?? throw new EntryProblem(400, "invalid_shop_category");

    internal static (CommerceQuote Quote, CommerceItem Item) Offer(string id)
    {
        foreach (var quote in Quotes)
        {
            var item = quote.Items.FirstOrDefault(item => item.Id == id ||
                item.Pickup && id.StartsWith(item.Id + ".", StringComparison.Ordinal));
            if (item is not null) return (quote, item);
        }
        throw new EntryProblem(400, "invalid_shop_offer");
    }

    internal static CommerceQuote Active(CommerceQuote quote, DateTimeOffset now, ArtifactCatalog artifacts,
        SummonBanner[] banners, int rank, IReadOnlyDictionary<int, DateTimeOffset>? milestones)
    {
        if (quote.Items.All(x => x.StartsAtUtc == null && x.EndsAtUtc == null && !x.Pickup && x.Rotation == null && x.RequiredRank == 0))
            return quote;
        var rows = new List<CommerceItem>();
        foreach (var item in quote.Items)
        {
            if (item.StartsAtUtc > now || item.EndsAtUtc <= now) continue;
            if (item.Pickup)
            {
                foreach (var banner in banners.Where(b => b.FeaturedHero != null && b.FeaturedArtifact != null))
                {
                    string key = Digest($"{banner.Id}|{banner.FeaturedArtifact}|{banner.StartUtc:O}")[..12];
                    rows.Add(Artifact(item with { Id = item.Id + "." + key }, banner.FeaturedArtifact!, key, banner.EndUtc));
                }
            }
            else if (item.Rotation is { } pool)
            {
                var start = item.RotationStartUtc!.Value;
                if (now < start) continue;
                int cycle = (int)((now - start).TotalDays / item.RotationDays);
                var period = start.AddDays(cycle * item.RotationDays);
                rows.Add(Artifact(item, pool[cycle % pool.Length], period.ToUnixTimeSeconds().ToString(
                    System.Globalization.CultureInfo.InvariantCulture), period.AddDays(item.RotationDays)));
            }
            else if (item.RequiredRank > 0)
            {
                if (rank < item.RequiredRank) { rows.Add(item with { RankLocked = true }); continue; }
                if (milestones == null || !milestones.TryGetValue(item.RequiredRank, out var reached))
                    throw new EntryProblem(503, "shop_rank_unavailable");
                var end = Earlier(item.EndsAtUtc, reached.AddDays(item.DurationDays));
                if (now < end) rows.Add(item with { EndsAtUtc = end });
            }
            else rows.Add(item);
        }
        // A quoted slot cannot silently change its reward, even after a full rotation of the same pool.
        var schedule = rows.Select(x => new { x.Id, x.Material, x.PeriodKey, x.EndsAtUtc, x.RankLocked });
        return quote with { Items = rows.ToArray(), Revision = Digest(quote.Revision + JsonSerializer.Serialize(schedule, Json)) };

        CommerceItem Artifact(CommerceItem item, string id, string period, DateTimeOffset? end)
        {
            if (!artifacts.TryGet(id, out var template) || template.Stars is not (4 or 5))
                throw new InvalidDataException("Unknown shop artifact " + id);
            return item with
            {
                Material = id,
                ArtifactId = id,
                Name = template.Name,
                Description = template.Description,
                Icon = id,
                EndsAtUtc = Earlier(item.EndsAtUtc, end),
                PeriodKey = period
            };
        }

        static DateTimeOffset? Earlier(DateTimeOffset? a, DateTimeOffset? b) => a == null || b < a ? b : a;
    }

    static CommerceQuote Load(string category, string resource)
    {
        using var stream = typeof(CommerceCatalog).Assembly.GetManifestResourceStream($"AstralOath.{resource}Shop")
            ?? throw new InvalidDataException("Missing commerce catalog " + category);
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var data = bytes.ToArray();
        var items = JsonSerializer.Deserialize<CommerceItem[]>(data, Json)
            ?? throw new InvalidDataException("Missing commerce rows " + category);
        items = items.Select(item => item.Period == "directory" ? item with { Payment = "directory" } : item).ToArray();
        if (items.Length == 0 || items.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != items.Length)
            throw new InvalidDataException("Invalid commerce catalog " + category);
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || item.Id.Length > (item.Pickup ? 35 : 48) || string.IsNullOrWhiteSpace(item.Name) ||
                item.Period is not ("day" or "week" or "month" or "once" or "banner" or "rotation" or "none" or "directory") ||
                item.Payment is not ("exchange" or "directory") || item.Limit < 0 ||
                (item.Period is "none" or "directory" ? item.Limit != 0 : item.Period is not ("rotation" or "banner") && item.Limit < 1) ||
                item.StartsAtUtc >= item.EndsAtUtc || item.BonusQuantity < 0 || item.BonusQuantity > BalanceLimit ||
                item.Currency is not ("conquest_point" or "friendship" or "leaf" or "skystones" or "voucher" or "gold" or
                    "goldTransmitStones" or "silverTransmitStones" or "powder" or "free") ||
                (category == "skystones") != (item.Currency == "voucher") ||
                (category == "arena" ? !ShopCatalog.ValidArenaOffer(item) : item.Equipment != null || item.ListPrice != 0) ||
                item.Payment == "exchange" && (item.Quantity is < 1 or > BalanceLimit || string.IsNullOrWhiteSpace(item.Material) ||
                    item.Material.Length > 24 || (item.Currency == "free" ? item.Limit == 0 || item.Price != 0 : item.Price <= 0)) ||
                item.ExtraRewards?.Any(x => string.IsNullOrWhiteSpace(x.Id) || x.Id.Length > 24 || x.Quantity is < 1 or > BalanceLimit) == true ||
                item.Pickup != (item.Period == "banner") || (item.Rotation != null) != (item.Period == "rotation") ||
                item.Rotation != null && (item.RotationDays is < 1 or > 365 || item.RotationStartUtc == null || item.Rotation.Length == 0 ||
                    item.Rotation.Any(string.IsNullOrWhiteSpace)) ||
                (category == "packs" ? item.RequiredRank is < 1 or > 70 || item.DurationDays is < 1 or > 365 ||
                    item.Limit != 1 || item.Period != "once" || item.Currency != "free" : item.RequiredRank != 0))
                throw new InvalidDataException($"Invalid commerce row {category}/{item.Id}.");
        }
        return new CommerceQuote(category, Convert.ToHexStringLower(SHA256.HashData(data)), items);
    }
}
