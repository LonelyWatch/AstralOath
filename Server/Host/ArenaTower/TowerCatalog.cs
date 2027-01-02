using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Shared.Battle;

namespace AstralOath.Server.ArenaTower;

internal sealed record TowerRank(string RankId, int Division, int RequiredScore, int Skystones,
    int WeeklySkystones, int WeeklyMedals)
{
    internal const string ClaimPrefix = "tower-rank-";
    internal string ClaimKey => $"{ClaimPrefix}{RankId}-{Division}";
}
internal sealed record TowerDefender(string HeroId, int Stars, int Awakenings, EquipmentPiece[] Equipment,
    IReadOnlyDictionary<string, int>? SkillRanks = null, int ItemLevel = 0, string? Grade = null, int Enhance = 0,
    string? ArtifactId = null, int ArtifactLevel = 0);
internal sealed record TowerStage(int Stage, int Level, int Reward, TowerDefender[] Defenders)
{
    public string[] HeroIds => Defenders.Select(d => d.HeroId).ToArray();
}

internal sealed record TowerHero(string InstanceId, string HeroId, int Slot, int Level, int Stars,
    int Awakenings, string? ArtifactId, int ArtifactLevel, IReadOnlyList<EquipmentPiece> Equipment, IReadOnlyDictionary<string,int>? SkillRanks = null, BattleImprint? Imprint = null)
{
    internal static TowerHero Freeze(string id, int slot, BattleOwnedHero hero) =>
        new(id, hero.HeroId, slot, hero.Level, hero.Stars, hero.Awakenings, hero.Artifact?.Id, hero.ArtifactLevel, hero.Equipment, hero.SkillRanks, hero.Imprint);
}

internal sealed class TowerCatalog
{
    private sealed record Table(TowerRank[] Ranks, StageRow[] Stages, BuildRow[] Builds);
    private sealed record StageRow(int Stage, int Level, int Reward, DefenderRow[] Defenders);
    private sealed record DefenderRow(int Slot, string HeroId, int Stars, int Awakenings, string BuildId,
        string? ArtifactId, int ArtifactLevel);
    private sealed record BuildRow(string Id, int ItemLevel, string Grade, int Enhance, PieceRow[] Equipment);
    private sealed record PieceRow(string Slot, string SetId, EquipmentStat MainStat, EquipmentStat[] Substats);
    private readonly BattleCatalogData battle;
    private readonly BattleAiPolicy ai;
    private readonly ArtifactCatalog artifacts;
    internal const int ScorePerClear = 10;
    internal IReadOnlyList<TowerRank> Ranks { get; }
    private readonly Dictionary<string, int> nativeStars;
    private readonly Dictionary<string, Dictionary<string, int>> fullRanks;
    internal readonly string BattleHash, RulesHash;
    private readonly Dictionary<string, uint> currentTargetingRules;
    private readonly string previousRulesHash, previousTargetingHash, legacyTargetingHash;
    internal readonly TowerStage[] Stages;
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>无参构造函数，无返回值。验证目录恰好包含第 1 至 200 关，并登记可恢复的历史战斗规则摘要。</summary>
    public TowerCatalog()
    {
        (battle, BattleHash) = ArenaBattleCatalog.ReadEmbeddedCatalog();
        artifacts = ArtifactCatalogReader.Load();
        ai = new BattleAiPolicy(battle);
        var presets = battle.growthPresets.ToDictionary(x => x.id, x => x.nativeStars);
        nativeStars = battle.heroes.ToDictionary(h => h.id, h => presets[h.growthPresetId]);
        var maxRanks = battle.enhancements.GroupBy(row => row.skillId)
            .ToDictionary(group => group.Key, group => group.Max(row => row.step));
        fullRanks = battle.skills.Where(skill => maxRanks.ContainsKey(skill.id)).GroupBy(skill => skill.heroId)
            .ToDictionary(group => group.Key, group => group.ToDictionary(skill => skill.id, skill => maxRanks[skill.id]));
        using var stream = typeof(TowerCatalog).Assembly.GetManifestResourceStream("AstralOath.ArenaTower")
            ?? throw new InvalidDataException("Missing tower configuration.");
        var table = JsonSerializer.Deserialize<Table>(stream, Json) ?? throw new InvalidDataException("Empty tower configuration.");
        var builds = table.Builds.ToDictionary(row => row.Id, ReadBuild, StringComparer.Ordinal);
        Stages = table.Stages.Select(row => ReadStage(row, builds)).ToArray();
        Ranks = table.Ranks;
        const int stageCount = 200;
        if (Stages.Length != stageCount || !Stages.Select(s => s.Stage).SequenceEqual(Enumerable.Range(1, stageCount)) ||
            Ranks is not { Count: > 0 } || Ranks[0] is not { RankId: "bronze", Division: 5, RequiredScore: 0, Skystones: 0 } ||
            Ranks.Any(r => r.WeeklySkystones is < 1 or > 1_000_000 || r.WeeklyMedals is < 1 or > 1_000_000) ||
            Ranks.Skip(1).Any(r => r.RankId is not { Length: > 0 and <= 28 } || !r.RankId.All(char.IsAsciiLetterLower) ||
                r.Division is < 1 or > 6 || r.Skystones is < 1 or > 1_000_000) ||
            Ranks.Select(r => r.ClaimKey).Distinct().Count() != Ranks.Count ||
            !Ranks.Select(r => r.RequiredScore).SequenceEqual(Ranks.Select(r => r.RequiredScore).Distinct().Order()))
            throw new InvalidDataException("Invalid tower stages or rank thresholds.");
        using var artifact = typeof(TowerCatalog).Assembly.GetManifestResourceStream("AstralOath.ArtifactCatalog")!;
        var artifactHash = Convert.ToHexString(SHA256.HashData(artifact));
        RulesHash = HashRules(BattlePreviewFactory.RulesVersion, BattleAiPolicy.TargetingVersion);
        // 这些版本共用选敌策略，按原局摘要恢复各自的自动选技、挑衅、限伤与复活规则。
        currentTargetingRules = new[]
        {
            BattlePreviewFactory.RulesVersion, BattlePreviewFactory.CappedImmortalRulesVersion,
            BattlePreviewFactory.ModeBarrierRulesVersion,
            BattlePreviewFactory.LegacyReactionRulesVersion,
            BattlePreviewFactory.ResetRevivalReadinessRulesVersion,
            BattlePreviewFactory.SlotFirstRulesVersion, BattlePreviewFactory.RetainedProvokeRulesVersion,
            BattlePreviewFactory.SharedDamageLimitRulesVersion, BattlePreviewFactory.ImmediateRevivalRulesVersion
        }.ToDictionary(version => HashRules(version, BattleAiPolicy.TargetingVersion), StringComparer.Ordinal);
        previousTargetingHash = HashRules(BattlePreviewFactory.ImmediateRevivalRulesVersion, BattleAiPolicy.PreviousTargetingVersion);
        legacyTargetingHash = HashRules(BattlePreviewFactory.ImmediateRevivalRulesVersion, BattleAiPolicy.LegacyTargetingVersion);
        previousRulesHash = HashRules(BattlePreviewFactory.PreviousRulesVersion, BattleAiPolicy.LegacyTargetingVersion);

        // version（uint）为战斗规则版本，targeting（string）为选敌策略标识。返回 string 类型的规则摘要。
        // 关卡和配装已在开战时冻结，扩关不改变旧对局的摘要。
        string HashRules(uint version, string targeting)
        {
            string replayRules = string.Join("|", "tower.v2", BattleHash, version, targeting,
                EquipmentStatCalculator.RulesVersion, artifactHash);
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(replayRules)));
        }
    }

    private static (BuildRow Row, EquipmentPiece[] Pieces) ReadBuild(BuildRow row)
    {
        if (row.ItemLevel is < 1 or > 85 || row.Grade is not ("normal" or "good" or "rare" or "heroic" or "epic") ||
            row.Enhance != 15 || row.Equipment is not { Length: 6 } || row.Equipment.Any(p =>
                p.Substats.Length != 4 || p.Substats.Any(s => s.Kind == p.MainStat.Kind) ||
                p.Substats.Select(s => s.Kind).Distinct().Count() != 4 ||
                p.Slot is not ("weapon" or "helmet" or "armor" or "necklace" or "ring" or "boots")) ||
            row.Equipment.Select(p => p.Slot).Distinct().Count() != row.Equipment.Length)
            throw new InvalidDataException($"Invalid equipment slots in tower build {row.Id}.");
        var pieces = row.Equipment.Select(p => new EquipmentPiece(p.SetId, p.MainStat, p.Substats)).ToArray();
        if (EquipmentStatCalculator.ActiveSets(pieces).Sum(set => set.Value * EquipmentSets.Pieces(set.Key)) != 6)
            throw new InvalidDataException($"Incomplete equipment sets in tower build {row.Id}.");
        return (row, pieces);
    }

    private TowerStage ReadStage(StageRow row, Dictionary<string, (BuildRow Row, EquipmentPiece[] Pieces)> builds)
    {
        if (row.Defenders is not { Length: 4 } || row.Level is < 1 or > 60 ||
            row.Reward is < 1 or > 1000000 || row.Defenders.Select(d => d.HeroId).Distinct().Count() != row.Defenders.Length ||
            !row.Defenders.Select(d => d.Slot).SequenceEqual(Enumerable.Range(1, row.Defenders.Length)))
            throw new InvalidDataException($"Invalid formation at stage {row.Stage}.");
        var defenders = row.Defenders.Select(d =>
        {
            string heroId = HeroLaunchPolicy.Current.TowerDefender(d.HeroId);
            if (!nativeStars.TryGetValue(d.HeroId, out int native) || !nativeStars.TryGetValue(heroId, out int replacementStars) ||
                d.Stars < Math.Max(native, replacementStars) || d.Stars > 6 ||
                row.Level > d.Stars * 10 || d.Awakenings < 0 || d.Awakenings > row.Level / 10 ||
                !builds.TryGetValue(d.BuildId, out var gear))
                throw new InvalidDataException($"Invalid defender at stage {row.Stage}, slot {d.Slot}.");
            if (d.ArtifactId == null ? d.ArtifactLevel != 0 :
                d.ArtifactLevel is < 1 or > 30 || !artifacts.TryGet(d.ArtifactId, out var artifact) ||
                string.IsNullOrEmpty(artifact.Effect) || artifact.HeroClass != battle.heroes.Single(h => h.id == heroId).heroClass)
                throw new InvalidDataException($"Invalid defensive artifact at stage {row.Stage}, slot {d.Slot}.");
            return new TowerDefender(heroId, d.Stars, d.Awakenings, gear.Pieces,
                fullRanks.GetValueOrDefault(heroId), gear.Row.ItemLevel, gear.Row.Grade, gear.Row.Enhance,
                d.ArtifactId, d.ArtifactLevel);
        }).ToArray();
        if (defenders.Select(d => d.HeroId).Distinct().Count() != defenders.Length)
            throw new InvalidDataException($"Repeated available defender at stage {row.Stage}.");
        return new TowerStage(row.Stage, row.Level, row.Reward, defenders);
    }

    internal TowerStage Stage(int stage) => stage >= 1 && stage <= Stages.Length ? Stages[stage - 1] :
        throw new EntryProblem(404, "tower_stage_not_found");
    internal TowerRank RankAt(int score) => Ranks.Last(r => r.RequiredScore <= score);

    /// <summary>比对存档摘要 hash，返回本服能否按原规则重建战斗。</summary>
    internal bool SupportsRules(string? hash) => hash != null && (currentTargetingRules.ContainsKey(hash) ||
        hash == previousTargetingHash || hash == legacyTargetingHash || hash == previousRulesHash);

    /// <summary>按战斗编号、种子、队伍和关卡创建房间，只有恢复旧局时才由服务端传入存档摘要。</summary>
    internal BattlePreviewRoom CreateRoom(string id, ulong seed, TowerHero[] allies, TowerStage stage, string? restoredRulesHash = null,
        List<BattlePreviewUpdate>? openingSteps = null)
    {
        var hash = restoredRulesHash ?? RulesHash;
        if (!SupportsRules(hash)) throw new EntryProblem(409, "battle_content_mismatch");
        var currentPolicy = currentTargetingRules.TryGetValue(hash, out var version);
        if (!currentPolicy)
            version = hash == previousRulesHash ? BattlePreviewFactory.PreviousRulesVersion : BattlePreviewFactory.ImmediateRevivalRulesVersion;
        // Restore only the equipment and artifacts frozen at challenge time, including older unarmed snapshots.
        ArtifactTemplate? FrozenArtifact(string? artifactId)
        {
            if (artifactId == null) return null;
            return artifacts.TryGet(artifactId, out var artifact) ? artifact : throw new InvalidDataException("Missing frozen artifact.");
        }
        var defenders = stage.Defenders.Select(d => new BattleOwnedHero(d.HeroId, stage.Level, d.Stars,
            d.Awakenings, FrozenArtifact(d.ArtifactId), d.ArtifactLevel, d.Equipment, d.SkillRanks)).ToArray();
        var attackers = allies.Select(h => new BattleOwnedHero(h.HeroId, h.Level, h.Stars,
            h.Awakenings, FrozenArtifact(h.ArtifactId), h.ArtifactLevel, h.Equipment, h.SkillRanks, h.Imprint)).ToArray();
        var match = BattlePreviewFactory.CreateOwnedDuel(id, seed, battle, attackers, defenders, allies.Select(h=>h.Slot).ToArray(),
            mode: BattleMode.Pve, rulesVersion: version);
        var policy = currentPolicy ? ai : new BattleAiPolicy(battle, legacyRevival: hash != previousTargetingHash, legacyReset: true);
        return new BattlePreviewRoom(match, "", "", DateTimeOffset.MaxValue, hash, policy, automaticEnemy: true, openingSteps: openingSteps);
    }
}
