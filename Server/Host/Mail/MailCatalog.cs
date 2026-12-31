using System.Text.Json;
using System.Text.RegularExpressions;
using AstralOath.Server.Entry;
using AstralOath.Server.Inventory;
using AstralOath.Server.Summon;
using AstralOath.Server.Battle;

namespace AstralOath.Server.Mail;
internal sealed partial class MailCatalog
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly MailConfiguration config;
    private readonly SummonCatalog rewards;
    internal DateOnly ServiceDay(DateTimeOffset now) => DateOnly.FromDateTime(rewards.LastReset(now).UtcDateTime);
    private readonly MailBundle[] availableBundles;
    private readonly MailTemplate[] availableTemplates;
    internal static MailCatalog Load() => new(ReadEmbedded(), SummonCatalog.Load(ArtifactCatalogReader.Load()));
    private static string ReadEmbedded()
    {
        using var input = typeof(MailCatalog).Assembly.GetManifestResourceStream("AstralOath.MailCatalog") ?? throw new InvalidDataException("Missing mail catalog.");
        return new StreamReader(input).ReadToEnd();
    }

    // string source 为邮件目录 JSON，SummonCatalog rewards 为可用奖励目录。构造函数校验资源和模板，无返回值。
    internal MailCatalog(string source, SummonCatalog rewards)
    {
        this.rewards = rewards;
        config = JsonSerializer.Deserialize<MailConfiguration>(source, Json) ?? throw new InvalidDataException("Invalid mail catalog.");
        if (config.Senders is not { Length: > 0 and <= 100 } || config.Senders.Any(x => x == null) || config.Resources == null || config.Resources.Any(x => x == null) || config.Bundles == null || config.Bundles.Any(x => x == null) || config.Templates == null || config.Templates.Any(x => x == null) || config.LetterTypes == null || config.LetterTypes.Any(x => x == null))
            throw new InvalidDataException("Invalid mail catalog fields.");
        if (config.SchemaVersion != 1 || config.RulesVersion < 1 || config.LetterTypes.Length != 2 || !config.LetterTypes.Any(x => x.Id == "standard" && x.BulkEligible) || !config.LetterTypes.Any(x => x.Id == "gm" && !x.BulkEligible))
            throw new InvalidDataException("Invalid mail rules.");
        if (config.Senders.Any(x => string.IsNullOrWhiteSpace(x.Name) || x.Name.Length > 64 || x.Name.Any(char.IsControl) || !PresentationId(x.Icon)) || config.Resources.Any(x => string.IsNullOrWhiteSpace(x.Name) || x.Name.Length > 120 || x.Stars is < 0 or > 6 || !PresentationId(x.Icon)) || config.Bundles.Any(x => x.Attachments == null || x.Attachments.Any(x => x == null) || !PresentationId(x.Icon) || (!string.IsNullOrEmpty(x.Cover) && !PresentationId(x.Cover))))
            throw new InvalidDataException("Invalid mail presentation.");
        foreach (var ids in new[]
        {
            config.Senders.Select(x => x.Id),
            config.Resources.Select(x => x.Kind + "." + x.Key),
            config.Bundles.Select(x => x.Id),
            config.Templates.Select(x => x.Id)
        }

        )
            if (ids.Any(x => !Regex.IsMatch(x, "^[A-Za-z0-9_.-]{1,64}$")) || ids.Distinct().Count() != ids.Count())
                throw new InvalidDataException("Invalid mail IDs.");
        try
        {
            availableBundles = config.Bundles.Where(bundle => CanIssue(
                Flatten(FreezeAttachment(new("bundle", bundle.Id, 1), new HashSet<string>(), 0)))).ToArray();
            foreach (var resource in config.Resources)
                FreezeAttachment(new(resource.Kind, resource.Key, 1), new HashSet<string>(), 0);
            availableTemplates = config.Templates.Where(template =>
                CanIssue(FreezeCore(new(TemplateId: template.Id)).Rewards)).ToArray();
        }
        catch (Exception error) when (error is EntryProblem or OverflowException)
        {
            throw new InvalidDataException("Invalid mail references or rewards.");
        }
    }

    // 无参数，返回 object，包含可发放资源、显示星级、发件人、模板与管理端输入约束。
    internal object SafeCatalog() => new
    {
        config.RulesVersion,
        config.LetterTypes,
        config.Senders,
        resources = config.Resources.Where(x => CanIssue(x.Kind, x.Key))
            .Select(x => new { x.Kind, x.Key, x.Name, x.Icon, x.Stars, maxQuantity = IsInstance(x.Kind) ? 10 : 1_000_000 }),
        bundles = availableBundles,
        templates = availableTemplates,
        limits = new
        {
            maxAttachments = 20,
            maxQuantity = 1_000_000,
            maxTitleLength = 120,
            maxBodyLength = 8000,
            maxExpiryDays = 90
        }
    };
    /// <summary>MailDraft input 为信件草稿，registry 为可选的运营奖励字典。返回 MailFrozen，数量和可发性按当前规则检查。</summary>
    internal MailFrozen Freeze(MailDraft input, IReadOnlyDictionary<(string Kind,string Key),MailReward>? registry = null)
    {
        try
        {
            var frozen = FreezeCore(input, registry);
            RequireAvailable(frozen);
            return frozen;
        }
        catch (OverflowException)
        {
            throw Invalid();
        }
    }

    /// <summary>MailDraft input 为信件草稿，registry 为可选的运营奖励字典。返回 MailFrozen，将实例、附件和汇总数量冻结，只有受信的管理目录允许定制装备。</summary>
    private MailFrozen FreezeCore(MailDraft input, IReadOnlyDictionary<(string Kind,string Key),MailReward>? registry = null)
    {
        var template = input.TemplateId == null ? null : config.Templates.FirstOrDefault(x => x.Id == input.TemplateId) ?? throw Invalid();
        string type = input.LetterType ?? template?.LetterType ?? "standard";
        var letter = config.LetterTypes.FirstOrDefault(x => x.Id == type) ?? throw Invalid();
        string senderId = input.SenderId ?? template?.SenderId ?? config.Senders[0].Id;
        var sender = config.Senders.FirstOrDefault(x => x.Id == senderId) ?? throw Invalid();
        string title = input.Title ?? template?.Title ?? "", body = input.Body ?? template?.Body ?? "";
        int days = input.ExpiresInDays ?? template?.ExpiresInDays ?? 7;
        if (title.Length is < 1 or > 120 || body.Length > 8000 || days is < 1 or > 90 || title.Any(char.IsControl) || body.Any(x => char.IsControl(x) && x != '\r' && x != '\n' && x != '\t'))
            throw Invalid();
        var attachments = input.Attachments ?? template?.Attachments ?? [];
        if (attachments.Length > 20)
            throw Invalid();
        var outer = attachments.Select(x =>
        {
            if (x?.Equipment != null || x is { Kind: "equipment", Key: "custom" })
            {
                if (registry == null || x is not { Kind: "equipment", Key: "custom", Quantity: >= 1 and <= 10, Equipment: { } gear })
                    throw Invalid();
                return FreezeEquipment(gear, x.Quantity);
            }
            if (registry == null || x?.Kind == "bundle")
                return FreezeAttachment(x!, new HashSet<string>(), 0);
            if (x?.Kind == null || x.Key == null || x.Quantity is < 1 or > 1_000_000 ||
                (IsInstance(x.Kind) && x.Quantity > 10) || !registry.TryGetValue((x.Kind, x.Key), out var reward))
                throw Invalid();
            return reward with { Quantity = x.Quantity };
        }).ToArray();
        var flattened = Merge(outer.SelectMany(Flatten));
        if (flattened.Sum(x => (long)x.Quantity) > 10_000_000 || flattened.Where(x => IsInstance(x.Kind)).Sum(x => x.Quantity) > 100)
            throw Invalid();
        string presentation = outer.Any(x => x.Presentation == "gmGift") ? "gmGift" : outer.Any(x => x.Kind == "bundle") ? "bundle" : "item";
        return new(config.RulesVersion, template?.Id ?? "custom", type, sender.Id, sender.Name, sender.Icon, title, body, days, letter.BulkEligible, outer, flattened, presentation, outer.FirstOrDefault(x => x.Presentation == presentation)?.Cover ?? "");
    }

    // MailAttachmentInput input 为附件，HashSet<string> stack 追踪礼包循环，int depth 为嵌套层数。
    // 返回 MailReward，冻结业务键、显示信息与数量，英雄和神器的星级仍以实际模板为准。
    private MailReward FreezeAttachment(MailAttachmentInput input, HashSet<string> stack, int depth)
    {
        if (input == null || input.Equipment != null || input.Quantity is < 1 or > 1_000_000 || input.Kind == null || input.Key == null || depth > 8)
            throw Invalid();
        if (input.Kind == "bundle")
        {
            var b = config.Bundles.FirstOrDefault(x => x.Id == input.Key) ?? throw Invalid();
            if (!stack.Add(b.Id) || b.Attachments.Length > 20 || b.Presentation is not ("bundle" or "gmGift"))
                throw Invalid();
            var children = b.Attachments.Select(x => FreezeAttachment(x with { Quantity = checked(x.Quantity * input.Quantity) }, stack, depth + 1)).ToArray();
            stack.Remove(b.Id);
            return new("bundle", b.Id, input.Quantity, b.Name, b.Icon, children, b.Presentation, b.Cover);
        }

        var resource = config.Resources.FirstOrDefault(x => x.Kind == input.Kind && x.Key == input.Key) ?? throw Invalid();
        int stars = resource.Stars;
        EquipmentGrant? equipment = null;
        bool valid = input.Kind switch
        {
            "currency" => SummonStore.MailCurrencyKeys.Contains(input.Key),
            "material" => SummonStore.MailMaterialKeys.Contains(input.Key),
            "energy" => input.Key == "energy",
            "hero" => rewards.HeroGrades.TryGetValue(input.Key, out stars),
            "artifact" => rewards.ArtifactGrades.TryGetValue(input.Key, out stars),
            "equipment" => InventoryStore.DevelopmentEquipmentIds.Contains(input.Key),
            _ => false
        };
        if (!valid || (IsInstance(input.Kind) && input.Quantity > 10))
            throw Invalid();
        if (input.Kind == "equipment")
            equipment = InventoryStore.GetTrainingGrant(input.Key);
        return new(input.Kind, input.Key, input.Quantity, resource.Name, resource.Icon, [], Stars: stars, Equipment: equipment);
    }

    internal static MailReward[] Merge(IEnumerable<MailReward> source) => source.GroupBy(x => (x.Kind, x.Key)).Select(g => g.First()with { Quantity = checked(g.Sum(x => x.Quantity)) }).OrderBy(x => x.Kind).ThenBy(x => x.Key).ToArray();
    private static IEnumerable<MailReward> Flatten(MailReward value) => value.Kind == "bundle" ? value.Children.SelectMany(Flatten) : [value];
    private static bool CanIssue(IEnumerable<MailReward> rewards) => rewards.All(x => CanIssue(x.Kind, x.Key));
    private static bool CanIssue(string kind, string key) => kind != "hero" || HeroLaunchPolicy.Current.Allows(key);
    internal static void RequireAvailable(MailFrozen mail)
    {
        if (!CanIssue(mail.Rewards)) throw Invalid();
    }

    private static bool IsInstance(string kind) => kind is "hero" or "artifact" or "equipment";
    private static EntryProblem Invalid() => new(400, "invalid_mail_spec");
    private static bool PresentationId(string? id) => id != null && Regex.IsMatch(id, "^[A-Za-z0-9_.-]{1,64}$");
}

internal sealed record MailConfiguration(int SchemaVersion, int RulesVersion, MailLetterType[] LetterTypes, MailSender[] Senders, MailResource[] Resources, MailBundle[] Bundles, MailTemplate[] Templates);
internal sealed record MailLetterType(string Id, bool BulkEligible);
internal sealed record MailSender(string Id, string Name, string Icon);
internal sealed record MailResource(string Kind, string Key, string Name, string Icon, int Stars = 0);
internal sealed record MailBundle(string Id, string Name, string Icon, string Presentation, string Cover, MailAttachmentInput[] Attachments);
internal sealed record MailTemplate(string Id, string Purpose, string LetterType, string SenderId, string Title, string Body, int ExpiresInDays, MailAttachmentInput[] Attachments);
