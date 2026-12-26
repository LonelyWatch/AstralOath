using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Shared.Battle;
using static AstralOath.Server.Summon.SummonPayment;

[assembly: InternalsVisibleTo("AstralOath.Server.Tests")]

namespace AstralOath.Server.Summon;

internal sealed partial class SummonCatalog
{
    internal const int TotalWeight = 10_000_000;
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { IncludeFields = true };

    private readonly SummonConfiguration config;
    private readonly SummonCandidate[] candidates;
    internal readonly IReadOnlyDictionary<string, string> HeroElements;
    internal readonly ArtifactCatalog Artifacts;
    private readonly string revision;

    internal static SummonCatalog Load(ArtifactCatalog artifacts) =>
        new(ReadResource("AstralOath.SummonBanners"), ReadResource("AstralOath.BattleCatalog"), artifacts);

    // 校验召唤排期与候选资源。参数 configuration、heroes 为卡池及战斗配置 JSON，artifacts 为神器目录。构造函数无返回值。
    internal SummonCatalog(string configuration, string heroes, ArtifactCatalog artifacts)
    {
        config = JsonSerializer.Deserialize<SummonConfiguration>(configuration, JsonOptions)
            ?? throw new InvalidDataException("Missing summon banner configuration.");
        if (config.SchemaVersion != 1 || config.WishlistSize != 7 || config.ResetHourUtc is < 0 or > 23 ||
            config.DailyFreeCount is < 0 or > 1_000_000 || config.StorageCapacity < 10 || config.DevelopmentBooks < 0 || config.Banners.Length == 0 ||
            config.Heroes.Distinct(StringComparer.Ordinal).Count() != config.Heroes.Length ||
            config.Banners.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != config.Banners.Length)
            throw new InvalidDataException("Invalid summon banner configuration.");
        var heroCatalog = JsonSerializer.Deserialize<HeroSource>(heroes, JsonOptions)
            ?? throw new InvalidDataException("Missing hero catalog.");
        HeroGrades = heroCatalog.Heroes.ToDictionary(hero => hero.Id, hero => hero.BaseStars, StringComparer.Ordinal);
        HeroElements = heroCatalog.Heroes.ToDictionary(hero => hero.Id, hero => hero.Element, StringComparer.Ordinal);
        Artifacts = artifacts;
        ArtifactGrades = artifacts.Templates.ToDictionary(item => item.Id, item => item.Stars, StringComparer.Ordinal);
        var configuredHeroes = heroCatalog.Heroes.Where(hero => config.Heroes.Contains(hero.Id, StringComparer.Ordinal)).ToArray();
        if (configuredHeroes.Length != config.Heroes.Length)
            throw new InvalidDataException("An eligible summon hero is missing from the battle catalog.");
        var limited = (config.LimitedHeroes ?? []).ToHashSet(StringComparer.Ordinal);
        if (limited.Count != (config.LimitedHeroes?.Length ?? 0) || !limited.IsSubsetOf(HeroGrades.Keys))
            throw new InvalidDataException("Limited heroes must be unique members of the battle catalog.");
        var excluded = (config.CovenantExcludedHeroes ?? []).ToHashSet(StringComparer.Ordinal);
        if (excluded.Count != (config.CovenantExcludedHeroes?.Length ?? 0) || !excluded.IsSubsetOf(config.Heroes))
            throw new InvalidDataException("Covenant exclusions must be unique configured heroes.");
        // 誓约排除名单只参与愿望单和对应卡池的计算，保留召唤券等共用候选。
        candidates = configuredHeroes.Where(hero => !limited.Contains(hero.Id) && HeroLaunchPolicy.Current.Allows(hero.Id))
            .Select(hero => new SummonCandidate("hero", hero.Id, hero.BaseStars, hero.Element is "light" or "dark"))
            .Concat(artifacts.Templates.Where(item => item.CanSummon)
                .Select(item => new SummonCandidate("artifact", item.Id, item.Stars, false)))
            .OrderBy(item => item.TemplateId, StringComparer.Ordinal).ToArray();
        WishHeroCandidates = candidates.Where(x => x.Kind == "hero" && x.Stars == 5 && !x.Moonlight && !excluded.Contains(x.TemplateId))
            .Select(x => x.TemplateId).ToArray();
        WishArtifactCandidates = candidates.Where(x => x.Kind == "artifact" && x.Stars == 5)
            .Select(x => x.TemplateId).ToArray();
        PickupArtifacts = new HashSet<string>(WishArtifactCandidates, StringComparer.Ordinal);
        foreach (var id in config.LimitedArtifacts ?? [])
            if (!artifacts.TryGet(id, out var limitedItem) || limitedItem.Stars != 5 ||
                limitedItem.CanSummon || !PickupArtifacts.Add(id))
                throw new InvalidDataException("Invalid limited artifact: " + id);
        if (WishHeroCandidates.Length < config.WishlistSize || WishArtifactCandidates.Length < config.WishlistSize)
            throw new InvalidDataException("Summon wishlist has too few eligible five-star candidates.");
        revision = Digest(configuration + "\n" + JsonSerializer.Serialize(candidates, JsonOptions));

        var skills = heroCatalog.Skills.ToDictionary(skill => skill.Id, StringComparer.Ordinal);
        var moonlight = heroCatalog.Heroes.Where(x => x.Element is "light" or "dark")
            .Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        // 首期月光羁绊按展示顺序固定。后续扩充月光召唤或调整 UP 均不会扩大自选箱的范围。
        MoonlightChoiceCandidates = new[] { "c2007", "c2012", "c2047", "c1022", "c2006", "c2050" }
            .Where(id => moonlight.Contains(id) && HeroGrades[id] == 5 && HeroLaunchPolicy.Current.Allows(id)).ToArray();
        for (int i = 0; i < config.Banners.Length; i++)
        {
            var source = config.Banners[i];
            if (string.IsNullOrWhiteSpace(source.Id) || source.Id.Length > 48 || source.BookmarksPerDraw is <= 0 or > int.MaxValue / 10 ||
                source.Payment is not (Bookmarks or MysticMedals or GalaxyBookmarks) ||
                source.Payment != Bookmarks && (source.DailyFree || source.AllowsEpicBookmarks || source.UsesWishlist) ||
                source.PityMisses < 0 || source.Groups is not { Length: > 0 } ||
                source.StartUtc is { } start && source.EndUtc is { } end && start >= end ||
                source.FeaturedHero != null && source.FeaturedHeroes != null)
                throw new InvalidDataException("Invalid summon banner: " + source.Id);
            // Accept legacy single pickups. Use one ordered set for draws, previews, pity and schedule.
            var pickups = source.FeaturedHeroes ?? (source.FeaturedHero == null ? [] : [new SummonFeature(source.FeaturedHero)]);
            if (source.PityMisses > 0 && pickups.Length == 0 || pickups.Any(x => x == null) ||
                pickups.DistinctBy(x => x.HeroId, StringComparer.Ordinal).Count() != pickups.Length)
                throw new InvalidDataException("Invalid pickup list in " + source.Id);
            for (int j = 0; j < pickups.Length; j++)
            {
                var target = pickups[j];
                string skillId = target.SkillId ?? target.HeroId + ".s3";
                if (string.IsNullOrWhiteSpace(target.HeroId) || !HeroGrades.ContainsKey(target.HeroId) ||
                    !skills.TryGetValue(skillId, out var skill) || skill.HeroId != target.HeroId || skill.Hidden ||
                    skill.Target == "passive" || string.IsNullOrWhiteSpace(skill.PresentationId) ||
                    target.Background is not ("forest" or "arena" or "garden") ||
                    target.Poster is not ("hero" or "iseria" or "ravi"))
                    throw new InvalidDataException($"Invalid pickup or preview in {source.Id}: {target.HeroId}/{skillId}.");
                pickups[j] = target with { SkillId = skillId, Stars = HeroGrades[target.HeroId] };
            }
            if (source.SelectByStars
                ? source.Payment != MysticMedals || source.PityMisses <= 0 || source.FourPityMisses <= 0 ||
                  !pickups.Any(x => x.Stars == 4) || !pickups.Any(x => x.Stars == 5) ||
                  pickups.Any(x => x.Stars is not (4 or 5) || !moonlight.Contains(x.HeroId)) ||
                  source.Groups.Any(x => x is { Kind: "hero", Selection: "featured", Stars: not (4 or 5) })
                : source.FourPityMisses != 0)
                throw new InvalidDataException("Invalid selectable moonlight pickups in " + source.Id);
            if (source.Payment == GalaxyBookmarks
                ? source.BonusAfter <= 0 || source.PityMisses != 0 || pickups.Length != 0 || source.FeaturedArtifact != null ||
                  !MoonlightGroups(source.Groups, 3, 4, 5) || !MoonlightGroups(source.BonusGroups, 4, 5)
                : source.BonusAfter != 0 || source.BonusGroups != null)
                throw new InvalidDataException("Invalid galaxy summon groups in " + source.Id);
            var banner = source with { FeaturedHeroes = pickups, FeaturedHero = pickups.FirstOrDefault()?.HeroId };
            if (source.GroupCandidates is { } pairs)
            {
                if (source.StartUtc == null || source.EndUtc == null || source.EndUtc > DateTimeOffset.MaxValue.AddDays(-21) ||
                    source.Payment != Bookmarks || source.DailyFree || source.AllowsEpicBookmarks || source.UsesWishlist ||
                    source.PityMisses != 0 || pickups.Length != 0 || source.FeaturedArtifact != null ||
                    pairs.Length < 3 || pairs.Any(x => x == null || string.IsNullOrWhiteSpace(x.HeroId) ||
                        !HeroLaunchPolicy.Current.Allows(x.HeroId) || HeroGrades.GetValueOrDefault(x.HeroId) != 5 ||
                        moonlight.Contains(x.HeroId) || !PickupArtifacts.Contains(x.ArtifactId)) ||
                    pairs.DistinctBy(x => x.HeroId).Count() != pairs.Length ||
                    pairs.DistinctBy(x => x.ArtifactId).Count() != pairs.Length)
                    throw new InvalidDataException("Invalid custom group summon candidates in " + source.Id);
                banner = banner with { GroupCandidates = pairs.Select(x => x with { Limited = limited.Contains(x.HeroId) }).ToArray() };
            }
            config.Banners[i] = banner;
            if (FeaturedHeroAvailable(banner))
            {
                _ = Entries(banner, DefaultWishlist(), targets: banner.GroupCandidates?[..3]);
                _ = BonusEntries(banner, DefaultWishlist());
            }
        }

        static bool MoonlightGroups(SummonGroup[]? groups, params int[] grades) =>
            groups != null && groups.All(x => x is { Kind: "hero", Selection: "moonlight" }) &&
            groups.Select(x => x.Stars).Order().SequenceEqual(grades);
    }

    internal int DailyFreeCount => config.DailyFreeCount;
    internal int DevelopmentBooks => config.DevelopmentBooks;
    internal IReadOnlyDictionary<string, int> HeroGrades { get; }
    internal IReadOnlyDictionary<string, int> ArtifactGrades { get; }
    internal int StorageCapacity => config.StorageCapacity;
    internal string[] MoonlightChoiceCandidates { get; }
    internal string[] WishHeroCandidates { get; }
    internal string[] WishArtifactCandidates { get; }
    internal HashSet<string> PickupArtifacts { get; }

    internal string[] HeroTicketCandidates() => candidates.Where(x =>
        x.Kind == "hero" && x.Stars is 4 or 5 && !x.Moonlight)
        .Select(x => x.TemplateId).ToArray();

    // 参数 now 为服务器时间，includeGroupTail 表示是否查询可能仍在个人抽取或兑换期内的活动。返回待按玩家进度筛选的 SummonBanner 数组。
    internal SummonBanner[] Active(DateTimeOffset now, bool includeGroupTail = false) => config.Banners
        .Where(x => FeaturedHeroAvailable(x) && (x.StartUtc == null || x.StartUtc <= now) &&
            (x.EndUtc == null || now < x.EndUtc || includeGroupTail && x.GroupCandidates != null &&
                now < x.EndUtc.Value.AddDays(GroupProgress.DrawDays + GroupProgress.ShopDays))).ToArray();

    // 参数 now 为服务器时间。返回 DateTimeOffset? 表示下一次全局排期变动，组合池的结束日由 State 按个人激活进度计算。
    internal DateTimeOffset? NextBannerChangeUtc(DateTimeOffset now) => config.Banners
        .Where(FeaturedHeroAvailable).SelectMany(x => new[] { x.StartUtc, x.GroupCandidates == null ? x.EndUtc : null })
        .Where(boundary => boundary > now).Min()?.ToUniversalTime();

    private static bool FeaturedHeroAvailable(SummonBanner banner) =>
        banner.FeaturedHeroes!.All(x => HeroLaunchPolicy.Current.Allows(x.HeroId));

    internal DateTimeOffset LastReset(DateTimeOffset now)
    {
        var reset = new DateTimeOffset(now.UtcDateTime.Date.AddHours(config.ResetHourUtc), TimeSpan.Zero);
        return now < reset ? reset.AddDays(-1) : reset;
    }

    internal SummonWishlist DefaultWishlist() =>
        new(WishHeroCandidates.Take(config.WishlistSize).ToArray(),
            WishArtifactCandidates.Take(config.WishlistSize).ToArray());

    internal SummonWishlist ValidateWishlist(SummonWishlist input)
    {
        if (!Valid(input.Heroes, WishHeroCandidates) || !Valid(input.Artifacts, WishArtifactCandidates))
            throw new EntryProblem(400, "invalid_wishlist");
        return new(input.Heroes!.Order(StringComparer.Ordinal).ToArray(), input.Artifacts!.Order(StringComparer.Ordinal).ToArray());

        bool Valid(string[]? proposed, string[] choices) =>
            proposed?.Length == config.WishlistSize && proposed.Distinct(StringComparer.Ordinal).Count() == config.WishlistSize &&
            proposed.All(id => choices.Contains(id, StringComparer.Ordinal));
    }

    internal SummonWishlist RestoreWishlist(SummonWishlist? input)
    {
        if (input == null) return DefaultWishlist();
        // Preserve surviving picks when the pool changes, then fill vacated slots with eligible IDs.
        return new(KeepEligible(input.Heroes, WishHeroCandidates), KeepEligible(input.Artifacts, WishArtifactCandidates));

        string[] KeepEligible(string[]? prior, string[] choices) =>
            (prior ?? []).Where(id => choices.Contains(id, StringComparer.Ordinal)).Concat(choices)
                .Distinct(StringComparer.Ordinal).Take(config.WishlistSize).Order(StringComparer.Ordinal).ToArray();
    }

    // 根据 banner 排期、wishlist 愿望单、picks 神秘选择和 group 组合名单生成 string 版本号。名单改回原样也会更新版本。
    internal string Revision(SummonBanner banner, SummonWishlist wishlist, SummonPicks picks = default, GroupProgress? group = null)
    {
        if (group != null)
            return Digest($"{revision}\n{banner.Id}\n{group.Version}\n{string.Join(",", group.Selected.Select(x => x.HeroId))}");
        if (banner.SelectByStars)
            return Digest(revision + "\n" + banner.Id + "\n" + JsonSerializer.Serialize(banner.Resolve(picks), JsonOptions));
        if (!banner.UsesWishlist) return revision;
        return Digest(revision + "\n" + string.Join(",", wishlist.Heroes!) + "\n" + string.Join(",", wishlist.Artifacts!));
    }

    internal SummonEntry[] BonusEntries(SummonBanner banner, SummonWishlist wishes) =>
        banner.BonusGroups == null ? [] : Entries(banner with { Groups = banner.BonusGroups }, wishes);

    // 将 banner 排期、wishes 愿望单、picks 神秘选择与 targets 组合目标展开为 SummonEntry 概率表，未选组合时返回空数组。
    internal SummonEntry[] Entries(SummonBanner banner, SummonWishlist wishes, SummonPicks picks = default, GroupCandidate[]? targets = null)
    {
        if (banner.GroupCandidates != null && targets is not { Length: 3 }) return [];
        var entries = new List<SummonEntry>();
        picks = banner.Resolve(picks);
        var featuredArtifacts = targets?.Select(x => x.ArtifactId).ToArray() ?? (banner.FeaturedArtifact == null ? [] : [banner.FeaturedArtifact]);
        // 限定神器只能占自己配对的 UP 权重。未选中的限定、活动和骑士团神器不参与常驻或陪跑。
        var artifactPool = candidates;
        if (featuredArtifacts.Length > 0)
        {
            if (featuredArtifacts.Any(id => !PickupArtifacts.Contains(id) &&
                !candidates.Any(c => c.Kind == "artifact" && c.TemplateId == id)))
                throw new InvalidDataException("Unknown pickup artifact in " + banner.Id);
            artifactPool = candidates.Concat(featuredArtifacts.Where(id => !Artifacts.Get(id).CanSummon)
                .Select(id => new SummonCandidate("artifact", id, 5, false))).ToArray();
        }
        var featuredHeroes = targets?.Select(x => new SummonCandidate("hero", x.HeroId, 5, false)).ToArray() ?? banner.FeaturedHeroes!
            .Where(x => !banner.SelectByStars || x.HeroId == picks.Five || x.HeroId == picks.Four)
            .Select(x => new SummonCandidate("hero", x.HeroId, HeroGrades[x.HeroId], false)).ToArray();
        var ids = banner.FeaturedHeroes!.Select(x => x.HeroId).ToHashSet(StringComparer.Ordinal);
        if (banner.UsesWishlist) ids.UnionWith(config.CovenantExcludedHeroes ?? []);
        foreach (var group in banner.Groups)
        {
            if (group.BasisPoints is <= 0 or > 10_000)
                throw new InvalidDataException("Invalid probability group in " + banner.Id);
            // A featured group can share one rate across grades or assign one rate per grade.
            // Never also give its members the ordinary elemental or moonlight probability.
            var selected = group is { Kind: "hero", Selection: "featured" }
                ? featuredHeroes.Where(x => group.Stars == 0 || x.Stars == group.Stars).ToArray()
                : (group is { Kind: "artifact", Selection: "featured" } ? artifactPool : candidates)
                    .Where(item => item.Kind == group.Kind && item.Stars == group.Stars &&
                    (item.Kind != "hero" || !ids.Contains(item.TemplateId)) &&
                    (group.Selection switch
                    {
                        "all" => true,
                        "elemental" => !item.Moonlight,
                        "moonlight" => item.Moonlight,
                        "featured" => featuredArtifacts.Contains(item.TemplateId),
                        "other" => !featuredArtifacts.Contains(item.TemplateId),
                        "wish" => (item.Kind == "hero" ? wishes.Heroes! : wishes.Artifacts!).Contains(item.TemplateId),
                        _ => throw new InvalidDataException("Unknown summon group selection: " + group.Selection)
                    })).ToArray();

            decimal rawWeight = group.BasisPoints * (TotalWeight / 10_000);
            if (rawWeight != decimal.Truncate(rawWeight))
                throw new InvalidDataException("Summon probability is finer than the draw weight in " + banner.Id);
            int groupWeight = (int)rawWeight;
            if (selected.Length == 0 || selected.Length > groupWeight)
                throw new InvalidDataException($"Banner {banner.Id} has no valid candidates in {group.Kind}/{group.Stars}/{group.Selection}.");
            for (int index = 0; index < selected.Length; index++)
            {
                var item = selected[index];
                int weight = groupWeight / selected.Length + (index < groupWeight % selected.Length ? 1 : 0);
                entries.Add(new SummonEntry(item.Kind, item.TemplateId, item.Stars, weight,
                    weight * 100m / TotalWeight, group.Selection == "featured"));
            }
        }
        if (entries.Sum(x => x.Weight) != TotalWeight ||
            entries.Count != entries.Select(x => x.TemplateId).Distinct(StringComparer.Ordinal).Count() ||
            entries.Count(x => x.Kind == "hero" && x.Featured) != featuredHeroes.Length)
            throw new InvalidDataException("Invalid total, duplicate candidate or pity target in summon banner " + banner.Id);
        return entries.ToArray();
    }

    internal static SummonEntry Select(SummonEntry[] entries, SummonBanner banner, ref int misses, Func<int, int> draw,
        int guaranteeStars = 5)
    {
        bool Target(SummonEntry item) => item.Kind == "hero" && item.Featured &&
            (!banner.SelectByStars || item.Stars == guaranteeStars);
        int threshold = banner.GuaranteeAfter(guaranteeStars);
        bool guaranteed = threshold > 0 && misses >= threshold;
        if (guaranteed)
            entries = entries.Where(Target).ToArray();
        int limit = guaranteed ? entries.Sum(x => x.Weight) : TotalWeight;
        int remaining = guaranteed && entries.Length == 1 ? 0 : draw(limit);
        if (remaining < 0 || remaining >= limit)
            throw new ArgumentOutOfRangeException(nameof(draw));
        var entry = entries.First(item => (remaining -= item.Weight) < 0);
        if (threshold > 0)
            misses = Target(entry) ? 0 : misses + 1;
        return entry;
    }

    internal static string ReadResource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidDataException("Missing server resource " + name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string Digest(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private sealed record HeroSource(HeroSourceRow[] Heroes, HeroSkill[] Skills);
    private sealed record HeroSkill(string Id, string HeroId, string Target, string PresentationId, bool Hidden);
    private sealed record HeroSourceRow(string Id, string Element, int BaseStars);
}

internal static class SummonPayment
{
    internal const string Free = "free";
    internal const string Bookmarks = "bookmarks";
    internal const string EpicBookmarks = "epic_bookmarks";
    internal const string MysticMedals = "mystic_medals";
    internal const string GalaxyBookmarks = "galaxy_bookmarks";
    internal const string GalaxyBonus = "galaxy_bonus";
}

internal sealed record SummonConfiguration(int SchemaVersion, int ResetHourUtc, int DevelopmentBooks, int StorageCapacity,
    int WishlistSize, string[] Heroes, SummonBanner[] Banners, int DailyFreeCount = 1, string[]? LimitedHeroes = null,
    string[]? CovenantExcludedHeroes = null, string[]? LimitedArtifacts = null);
internal sealed record SummonBanner(string Id, string Title, string? FeaturedHero, string? FeaturedArtifact,
    int BookmarksPerDraw, bool DailyFree, bool AllowsEpicBookmarks, bool UsesWishlist, int PityMisses,
    DateTimeOffset? StartUtc, DateTimeOffset? EndUtc, SummonGroup[] Groups, SummonFeature[]? FeaturedHeroes = null,
    string Payment = Bookmarks, bool SelectByStars = false, int FourPityMisses = 0, int BonusAfter = 0,
    SummonGroup[]? BonusGroups = null, GroupCandidate[]? GroupCandidates = null)
{
    internal int GuaranteeAfter(int stars) => SelectByStars && stars == 4 ? FourPityMisses : PityMisses;

    internal SummonPicks Resolve(SummonPicks picks)
    {
        if (!SelectByStars) return default;
        string Current(int stars, string? saved) =>
            FeaturedHeroes!.FirstOrDefault(x => x.Stars == stars && x.HeroId == saved)?.HeroId ??
            FeaturedHeroes!.First(x => x.Stars == stars).HeroId;
        return new(Current(5, picks.Five), Current(4, picks.Four), picks.Stars == 4 ? 4 : 5, picks.Version);
    }
}
internal readonly record struct SummonPicks(string? Five, string? Four, int Stars, long Version);
internal sealed record SummonFeature(string HeroId, string? SkillId = null, string Background = "forest", string Poster = "hero")
{
    public int Stars { get; init; }
}
internal sealed record GroupCandidate(string HeroId, string ArtifactId, bool Limited = false);
internal sealed record SummonGroup(string Kind, int Stars, string Selection, decimal BasisPoints);
internal sealed record SummonCandidate(string Kind, string TemplateId, int Stars, bool Moonlight);
internal sealed record SummonEntry(string Kind, string TemplateId, int Stars, int Weight, decimal Probability, bool Featured);
internal sealed record SummonWishlist(string[]? Heroes, string[]? Artifacts);
