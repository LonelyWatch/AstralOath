using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AstralOath.Server.Entry;

namespace AstralOath.Server.Shop;

internal sealed record CommerceItem(string Id, string Name, string Material, int Quantity, int Price,
    string Period, int Limit, string Currency = "conquest_point", string Description = "", string Icon = "",
    string Payment = "exchange", string DisplayPrice = "", int BonusQuantity = 0, string[]? Entries = null);
internal sealed record CommerceQuote(string Category, string Revision, CommerceItem[] Items);
internal sealed record CommerceBuy(string RequestId, string OfferId, int Quantity, string Revision);
internal sealed record CommerceCurrency(string Id, long Balance, long Revision, int NaturalCap = 0);
internal sealed record CommerceLine(string Id, string Name, string Material, int Quantity, int Price, string Period,
    int Limit, int Remaining, int Owned, string[]? Entries, string Currency, string Description, string Icon,
    string Payment, string DisplayPrice, int MaxQuantity, int BonusQuantity);
internal sealed record CommercePage(long Balance, string Revision, string Category, CommerceCurrency[] Currencies, CommerceLine[] Offers);
internal sealed record CommerceReceipt(string RequestId, string OfferId, int Quantity, CommercePage Page);

internal static class CommerceCatalog
{
    internal const int BalanceLimit = 1_000_000_000;
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    static readonly CommerceQuote[] Quotes = LoadAll();

    static CommerceQuote[] LoadAll()
    {
        CommerceQuote[] quotes = [Load("arena", "AstralOath.ArenaShop"), Load("wallet", "AstralOath.WalletShop"),
            Load("normal", "AstralOath.NormalShop"), Load("skystones", "AstralOath.SkystonesShop")];
        // Header shortcuts and normal-shop entries are the same product, with one quota and receipt identity.
        quotes[2] = quotes[2] with { Items = quotes[2].Items.Concat(quotes[1].Items.Where(item =>
            item.Id is "energy.leaf" or "flags.friendship")).ToArray() };
        string revision = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', quotes.Select(quote => quote.Revision)))));
        return quotes.Select(quote => quote with { Revision = revision }).ToArray();
    }

    internal static CommerceQuote Get(string category) => Quotes.FirstOrDefault(quote => quote.Category == category)
        ?? throw new EntryProblem(400, "invalid_shop_category");

    internal static (CommerceQuote Quote, CommerceItem Item) Offer(string id)
    {
        foreach (var quote in Quotes)
        {
            var item = quote.Items.FirstOrDefault(item => item.Id == id);
            if (item is not null) return (quote, item);
        }
        throw new EntryProblem(400, "invalid_shop_offer");
    }

    static CommerceQuote Load(string category, string resource)
    {
        using var stream = typeof(CommerceCatalog).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidDataException("Missing commerce catalog " + category);
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var data = bytes.ToArray();
        var items = JsonSerializer.Deserialize<CommerceItem[]>(data, Json)
            ?? throw new InvalidDataException("Missing commerce rows " + category);
        items = items.Select(item => item.Period == "directory" ? item with { Payment = "directory" } : item).ToArray();
        if (items.Length == 0 || items.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != items.Length ||
            items.Any(item => string.IsNullOrWhiteSpace(item.Id) || item.Id.Length > 48 || string.IsNullOrWhiteSpace(item.Name) ||
                item.Period is not ("day" or "week" or "none" or "directory") ||
                item.Payment is not ("exchange" or "cash" or "directory") || item.Limit < 0 ||
                (item.Period is "day" or "week" ? item.Limit < 1 : item.Limit != 0) ||
                (item.Payment != "directory" && (item.Price < 1 || item.Quantity < 1 || string.IsNullOrWhiteSpace(item.Material))) ||
                (item.Payment == "exchange" && item.Currency is not ("conquest_point" or "friendship" or "leaf" or "skystones")) ||
                item.BonusQuantity < 0))
            throw new InvalidDataException("Invalid commerce catalog " + category);
        return new CommerceQuote(category, Convert.ToHexStringLower(SHA256.HashData(data)), items);
    }
}
