using System.Text.Json;

namespace AstralOath.Server.Mail;

internal sealed partial class MailStore
{
    private sealed record DailyItem(string Key, int Quantity, string Name, string Icon);
    private sealed record DailyLetter(string Title, string Body, int ExpiresInDays, DailyItem[] Rewards);
    private readonly Lazy<MailFrozen> dailyQuest = new(() => ReadDailyLetter(catalog));

    /// <summary>参数 catalog 是服务端邮件目录，返回 MailFrozen，供未覆盖内容的每日活动冻结新奖励。</summary>
    internal static MailFrozen ReadDailyLetter(MailCatalog catalog)
    {
        using var input = typeof(MailStore).Assembly.GetManifestResourceStream("AstralOath.DailyQuest")
            ?? throw new InvalidDataException("Missing daily quest rewards.");
        var source = JsonSerializer.Deserialize<DailyLetter>(input, MailCatalog.Json);
        if (source?.Rewards is not { Length: 6 } || source.Rewards.Any(r => r == null ||
            r.Quantity is < 1 or > 1_000_000 || string.IsNullOrWhiteSpace(r.Icon) || string.IsNullOrWhiteSpace(r.Name)) ||
            source.Rewards.Select(r => r.Key).Distinct(StringComparer.Ordinal).Count() != source.Rewards.Length)
            throw new InvalidDataException("Invalid daily quest rewards.");
        var items = source.Rewards.Select(r => new MailReward(r.Key switch
        {
            "gold" or "friendship" or "silverTransmitStones" => "material",
            "bookmarks" or "skystones" or "goldTransmitStones" => "currency",
            _ => throw new InvalidDataException("Unsupported daily quest reward.")
        }, r.Key, r.Quantity, r.Name, r.Icon, [])).ToArray();
        var contents = string.Join("\n", items.Select(r => $"{r.Name} ×{r.Quantity}"));
        return catalog.Freeze(new MailDraft(SenderId: "courier", Title: source.Title,
            Body: source.Body + "\n" + contents, ExpiresInDays: source.ExpiresInDays)) with
        {
            TemplateId = "dailyQuest", Attachments = items, Rewards = MailCatalog.Merge(items)
        };
    }

}
