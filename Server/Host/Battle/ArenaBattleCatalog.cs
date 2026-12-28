using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Shared.Battle;
using Microsoft.Extensions.Caching.Memory;

namespace AstralOath.Server.Battle;

internal sealed class ArenaBattleCatalog : IDisposable
{
    private readonly BattleCatalogData catalog;
    private readonly HashSet<string> heroes;
    private readonly BattleAiPolicy ai;
    private readonly MemoryCache battleReads = new(new MemoryCacheOptions { SizeLimit = 32 });
    public string ContentHash { get; }
    public string CatalogHash { get; }
    internal FrenzyCatalog FrozenFrenzy { get; }
    public int TurnSeconds { get; }
    public int PresentationWaitSeconds { get; }
    public string PresentationArchiveId { get; }

    public ArenaBattleCatalog(IConfiguration? configuration = null)
    {
        TurnSeconds = configuration?.GetValue<int?>("Arena:BattleTurnSeconds") ?? 15;
        PresentationWaitSeconds = configuration?.GetValue<int?>("Arena:BattlePresentationWaitSeconds") ?? 30;
        PresentationArchiveId = configuration?["BattleReplay:PresentationArchiveId"] ?? "";
        if(PresentationArchiveId.Length != 0 &&
            (PresentationArchiveId.Length != 32 || PresentationArchiveId.Any(c => c is not (>= '0' and <= '9') and not (>= 'a' and <= 'f'))))
            throw new InvalidOperationException("Battle replay presentation archive must be the signed build's 32 lowercase hex identity.");
        if (TurnSeconds is < 5 or > 120 || PresentationWaitSeconds is < 5 or > 120)
            throw new InvalidOperationException("Arena battle clock durations must be between 5 and 120 seconds.");
        string catalogHash;
        (catalog, catalogHash) = ReadEmbeddedCatalog();
        CatalogHash = catalogHash;
        FrozenFrenzy = FrenzyCatalog.ReadEmbedded();
        ContentHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(catalogHash + "\n" + FrozenFrenzy.Hash)));
        heroes = new HashSet<string>(catalog.heroes.Select(row => row.id), StringComparer.Ordinal);
        EligibleHeroIds = heroes.Where(HeroLaunchPolicy.Current.Allows).Order(StringComparer.Ordinal).ToArray();

        ai = new BattleAiPolicy(catalog);
    }

    internal static (BattleCatalogData Catalog, string Hash) ReadEmbeddedCatalog()
    {
        using var stream = typeof(ArenaBattleCatalog).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")
            ?? throw new InvalidOperationException("The generated battle catalog is missing from the server build.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var canonical = reader.ReadToEnd().TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal);
        var catalog = JsonSerializer.Deserialize<BattleCatalogData>(canonical, new JsonSerializerOptions { IncludeFields = true })
            ?? throw new InvalidOperationException("The battle catalog could not be read.");
        return (catalog, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))));
    }

    internal ArtifactCatalog Artifacts { get; } = ArtifactCatalogReader.Load();
    internal BattleCatalogData GrowthCatalog => catalog;
    public string[] EligibleHeroIds { get; }
    public bool Contains(string? id) => id != null && heroes.Contains(id);
    internal bool IsSelectable(string? id) => Contains(id) && HeroLaunchPolicy.Current.Allows(id);
    internal string? HeroClassFor(string id) => Array.Find(catalog.heroes, row => row.id == id)?.heroClass;
    public BattleAiChoice? ChooseTimeoutAction(BattleSnapshot snapshot) => ai.ChooseAction(snapshot);
    public static ulong NewSeed() => BinaryPrimitives.ReadUInt64LittleEndian(RandomNumberGenerator.GetBytes(sizeof(ulong)));

    public BattlePreviewRoom? FindBattle(string id, ulong revision) =>
        battleReads.TryGetValue<BattleRead>(id, out var cached) && cached?.Revision == revision ? cached.Room : null;

    public void RememberBattle(string id, ulong revision, BattlePreviewRoom room) =>
        battleReads.Set(id, new BattleRead(revision, room), new MemoryCacheEntryOptions
        {
            Size = 1,
            SlidingExpiration = TimeSpan.FromMinutes(10)
        });

    public void Dispose() => battleReads.Dispose();

    private sealed record BattleRead(ulong Revision, BattlePreviewRoom Room);

    internal BattlePreviewRoom StartOwned(string id, ulong seed, BattleOwnedHero[] host, BattleOwnedHero[] guest,
        uint rulesVersion)
    {
        var match = BattlePreviewFactory.CreateOwnedDuel(id, seed, catalog, host, guest,
            frenzy: FrozenFrenzy.Rules, mode: BattleMode.Pvp, rulesVersion: rulesVersion);
        return new BattlePreviewRoom(match, "", "", DateTimeOffset.MaxValue, ContentHash, ai);
    }

    public BattlePreviewRoom Start(string id, ulong seed, string[] hostFormation, string[] guestFormation,
        uint rulesVersion = BattlePreviewFactory.RulesVersion)
    {
        if (!BattlePreviewFactory.SupportsRules(rulesVersion)) throw new ArgumentOutOfRangeException(nameof(rulesVersion));
        var match = BattlePreviewFactory.Create(id, seed, catalog, hostFormation, guestFormation, duel: true,
            frenzy: FrozenFrenzy.Rules, mode: BattleMode.Pvp, rulesVersion: rulesVersion);
        return new BattlePreviewRoom(match, "", "", DateTimeOffset.MaxValue, ContentHash, ai);
    }
}
