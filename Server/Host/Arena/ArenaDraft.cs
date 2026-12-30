using System.Text.Json.Serialization;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;

namespace AstralOath.Server.Arena;

internal sealed record ArenaDraftStartRequest(string? RequestId, bool RequireReady = false);
internal sealed record ArenaDraftActionRequest(string? RequestId, string? DraftId, int Version, string? Kind, string[]? HeroIds);

internal sealed record ArenaDraftSeatView(ArenaPlayer Player, string[] Prebans, string[] Picks,
    string? Ban, string[] Formation, bool Submitted, string? ProtectedHeroId, ArenaPickedHero[]? PickedHeroes = null);
internal sealed record ArenaDraftView(string Id, string RoomId, string Phase, int Version, int PrebanCount,
    string FirstPick, string? ActiveSide, string MySide, string[] EligibleHeroIds, ArenaDraftSeatView Host, ArenaDraftSeatView Guest,
    string? BattleId, string ContentHash, DateTimeOffset? DeadlineAt, bool BanProtection, int PicksRemainingInWindow,
    string? PreviewHeroId, int PreviewSequence, ArenaDraftHeroInfo[]? OwnedHeroes = null);

internal sealed class ArenaDraft
{
    private static readonly bool[] Snake = [true, false, false, true, true, false, false, true, true, false];

    public string PresentationArchiveId { get; init; } = "";
    public required string Id { get; init; }
    public required string StartRequestId { get; init; }
    public string? StartedBy { get; init; }
    public required string RoomId { get; init; }
    public required string FirstPick { get; init; }
    public required int PrebanCount { get; init; }
    public required bool BanProtection { get; init; }
    public DateTimeOffset? DeadlineAt { get; set; }
    public ArenaBattleTurnClock? BattleClock { get; set; }
    public required string ContentHash { get; init; }
    public uint BattleRulesVersion { get; init; }
    public required ArenaDraftSeat Host { get; init; }
    public required ArenaDraftSeat Guest { get; init; }
    public string Phase { get; set; } = "preban";
    public int Version { get; set; } = 1;
    public int PhaseVersion { get; set; } = 1;
    public string? PreviewHeroId { get; set; }
    public int PreviewSequence { get; set; }
    public ulong Seed { get; init; }
    public List<ArenaDraftReceipt> Receipts { get; init; } = [];
    public string? BattleId => Phase == "battle" ? Id : null;
    public string? ActiveSide => Phase == "pick" ? SideForPick() : null;
    public int PicksRemainingInWindow
    {
        get
        {
            if (Phase != "pick") return 0;
            int current = Host.Picks.Count + Guest.Picks.Count;
            return current + 1 < Snake.Length && Snake[current] == Snake[current + 1] ? 2 : 1;
        }
    }

    public string SideOf(ArenaPlayer player) => player.Id == Host.Player.Id ? "host" :
        player.Id == Guest.Player.Id ? "guest" : throw new ArenaProblem(403, "draft_not_seated");

    public bool SetPreview(ArenaPlayer player, ArenaDraftPreviewRequest request, ArenaBattleCatalog catalog)
    {
        string side = SideOf(player);
        if (request.DraftId != Id) throw new ArenaProblem(409, "draft_changed");
        if (Phase != "pick" || request.Version != Version)
            throw new ArenaProblem(409, "draft_version");
        if (side != ActiveSide) throw new ArenaProblem(409, "draft_turn");
        if (!string.Equals(catalog.ContentHash, ContentHash, StringComparison.Ordinal))
            throw new ArenaProblem(409, "battle_content_mismatch");
        if (request.Sequence <= PreviewSequence) return false;
        if (request.HeroId is { } hero && (!(side == "host" ? Host : Guest).Allows(hero, catalog) || !CanPick(hero)))
            throw new ArenaProblem(409, "draft_hero_unavailable");
        PreviewHeroId = request.HeroId;
        PreviewSequence = request.Sequence;
        return true;
    }

    public bool Apply(ArenaPlayer player, ArenaDraftActionRequest body, ArenaBattleCatalog catalog, DateTimeOffset now)
    {
        string side = SideOf(player);
        string id = NormalizeRequestId(body.RequestId);
        if (body.DraftId != Id) throw new ArenaProblem(409, "draft_changed");
        if (body.Kind is not ("preban" or "pick" or "ban" or "formation") ||
            body.HeroIds is not { Length: <= 5 } heroes || heroes.Any(hero => !catalog.Contains(hero)) ||
            heroes.Distinct(StringComparer.Ordinal).Count() != heroes.Length)
            throw new ArenaProblem(400, "invalid_draft_action");
        var receipt = Receipts.Find(item => item.PlayerId == player.Id && item.RequestId == id);
        if (receipt is not null)
        {
            if (receipt.Kind != body.Kind || receipt.Version != body.Version || !receipt.HeroIds.SequenceEqual(heroes))
                throw new ArenaProblem(409, "draft_request_conflict");
            return false;
        }
        if (!string.Equals(catalog.ContentHash, ContentHash, StringComparison.Ordinal))
            throw new ArenaProblem(409, "battle_content_mismatch");
        if (Phase != body.Kind || body.Version < PhaseVersion || body.Version > Version)
            throw new ArenaProblem(409, "draft_version");
        var own = side == "host" ? Host : Guest;
        var opponent = side == "host" ? Guest : Host;
        if (own.Submitted)
            throw new ArenaProblem(409, "draft_already_submitted");
        switch (body.Kind)
        {
            case "preban":
                Require(heroes.Length == PrebanCount);
                if (heroes.Any(hero => !own.Allows(hero, catalog)))
                    throw new ArenaProblem(409, "draft_hero_unavailable");
                own.Prebans = heroes;
                own.Submitted = true;
                break;
            case "pick":
                if (body.Version != Version || side != ActiveSide)
                    throw new ArenaProblem(409, "draft_turn");
                Require(heroes.Length == 1);
                if (!own.Allows(heroes[0], catalog) || !CanPick(heroes[0]))
                    throw new ArenaProblem(409, "draft_hero_unavailable");
                own.Picks.Add(heroes[0]);
                break;
            case "ban":
                Require(heroes.Length == 1 && CanBan(opponent, heroes[0]));
                own.Ban = heroes[0];
                own.Submitted = true;
                break;
            case "formation":
                Require(heroes.Length == 4 && heroes.All(hero => own.Picks.Contains(hero) && hero != opponent.Ban));
                own.Formation = heroes;
                own.Submitted = true;
                break;
        }
        ClearPreview();
        Version++;
        Receipts.Add(new ArenaDraftReceipt(player.Id, id, body.Version, body.Kind, heroes));
        if (Phase == "pick")
        {
            int next = Host.Picks.Count + Guest.Picks.Count;
            if (next == Snake.Length) Advance("ban", now);
            else if (Snake[next - 1] != Snake[next]) ResetDeadline(now);
        }
        else if (Host.Submitted && Guest.Submitted)
            Advance(Phase switch { "preban" => "pick", "ban" => "formation", "formation" => "battle", _ => Phase }, now);
        return true;
    }

    public bool Cancel()
    {
        if (Phase == "cancelled") return false;
        ClearPreview();
        Version++;
        Advance("cancelled", DateTimeOffset.UtcNow);
        return true;
    }

    public ArenaDraftView StartView(ArenaPlayer player, ArenaBattleCatalog catalog) =>
        player.Id == Host.Player.Id || player.Id == Guest.Player.Id ? View(player, catalog) : SpectatorView(catalog);

    public ArenaDraftView SpectatorView(ArenaBattleCatalog catalog) =>
        View(Host.Player, catalog) with
        {
            MySide = "spectator", Host = SeatView(Host, false), OwnedHeroes = null,
            EligibleHeroIds = Host.Roster == null ? catalog.EligibleHeroIds : []
        };

    // player（ArenaPlayer）为查看方，catalog（ArenaBattleCatalog）提供可选范围。返回 ArenaDraftView，仅向本人投影冻结阵容的刻印档位。
    public ArenaDraftView View(ArenaPlayer player, ArenaBattleCatalog catalog)
    {
        string side = SideOf(player);
        var seat = side == "host" ? Host : Guest;
        return new ArenaDraftView(Id, RoomId, Phase, Version, PrebanCount, FirstPick, ActiveSide, side,
            seat.Eligible(catalog), SeatView(Host, side == "host"), SeatView(Guest, side == "guest"),
            BattleId, ContentHash, DeadlineAt, BanProtection, PicksRemainingInWindow, PreviewHeroId, PreviewSequence,
            seat.Roster?.Values.Select(hero => hero.Imprint is { Rank: > 0 } imprint
                ? hero.Info with { ImprintRank = imprint.Rank } : hero.Info).ToArray());
    }

    public BattlePreviewRoom StartBattle(ArenaBattleCatalog catalog)
    {
        if (Host.Roster == null && Guest.Roster == null)
            return catalog.Start(Id, Seed, Host.Formation, Guest.Formation, BattleRulesVersion);
        return catalog.StartOwned(Id, Seed, Host.Restore(catalog), Guest.Restore(catalog), BattleRulesVersion);
    }

    public static string NormalizeRequestId(string? id) => Guid.TryParseExact(id, "N", out var parsed) && parsed != Guid.Empty
        ? parsed.ToString("N") : throw new ArenaProblem(400, "invalid_draft_request");

    private ArenaDraftSeatView SeatView(ArenaDraftSeat seat, bool own)
    {
        bool revealPreban = Phase is "pick" or "ban" or "formation" or "battle";
        bool revealBan = Phase is "formation" or "battle";
        return new ArenaDraftSeatView(seat.Player, own || revealPreban ? seat.Prebans : [], seat.Picks.ToArray(),
            own || revealBan ? seat.Ban : null, own || Phase == "battle" ? seat.Formation : [], seat.Submitted, ProtectedHero(seat),
            seat.Roster == null ? null : seat.Picks.Select(id => seat.Roster[id].Info.PublicView()).ToArray());
    }

    private string SideForPick()
    {
        bool firstPicks = Snake[Host.Picks.Count + Guest.Picks.Count];
        return firstPicks ? FirstPick : FirstPick == "host" ? "guest" : "host";
    }

    private void Advance(string phase, DateTimeOffset now)
    {
        Phase = phase;
        if (phase is "battle" or "cancelled")
        {
            Host.KeepPickedHeroes();
            Guest.KeepPickedHeroes();
        }
        PhaseVersion = Version;
        Host.Submitted = Guest.Submitted = false;
        ResetDeadline(now);
    }

    public int AdvanceExpired(ArenaBattleCatalog catalog, DateTimeOffset now)
    {
        if (DeadlineAt is null || DeadlineAt > now) return 0;
        if (catalog.ContentHash != ContentHash) return Cancel() ? 1 : 0;
        var phase = Phase;
        int count = 0;
        while (Phase == phase && DeadlineAt <= now)
        {
            var seat = Phase == "pick"
                ? (ActiveSide == "host" ? Host : Guest)
                : (Host.Submitted ? Guest : Host);
            var opponent = seat == Host ? Guest : Host;
            var heroes = phase switch
            {
                "preban" => seat.Eligible(catalog).Except(opponent.Prebans).Take(PrebanCount).ToArray(),
                "pick" => [seat.Eligible(catalog).First(CanPick)],
                "ban" => [opponent.Picks.First(hero => CanBan(opponent, hero))],
                "formation" => seat.Picks.Where(hero => hero != opponent.Ban).ToArray(),
                _ => throw new InvalidOperationException("A terminal draft has a deadline.")
            };
            Apply(seat.Player, new ArenaDraftActionRequest(Guid.NewGuid().ToString("N"), Id, Version, phase, heroes), catalog, now);
            ++count;
        }
        return count;
    }

    public void ResetDeadline(DateTimeOffset now)
    {
        int picks = Host.Picks.Count + Guest.Picks.Count;
        DeadlineAt = Phase switch
        {
            "battle" or "cancelled" => null,
            "pick" when picks > 0 && picks < Snake.Length - 1 => now.AddSeconds(60),
            _ => now.AddSeconds(30)
        };
    }

    private string? ProtectedHero(ArenaDraftSeat seat) => BanProtection && seat.Picks.Count >= 3 ? seat.Picks[2] : null;

    private bool CanBan(ArenaDraftSeat opponent, string id) => opponent.Picks.Contains(id) && ProtectedHero(opponent) != id;

    private void ClearPreview()
    {
        PreviewHeroId = null;
        PreviewSequence = 0;
    }

    private bool CanPick(string id) => !Host.Prebans.Contains(id) && !Guest.Prebans.Contains(id) &&
        !Host.Picks.Contains(id) && !Guest.Picks.Contains(id);

    private static void Require(bool valid)
    {
        if (!valid) throw new ArenaProblem(400, "invalid_draft_action");
    }
}

internal sealed class ArenaDraftSeat
{
    public required ArenaPlayer Player { get; init; }
    public string[] Prebans { get; set; } = [];
    public List<string> Picks { get; init; } = [];
    public string? Ban { get; set; }
    public string[] Formation { get; set; } = [];
    public bool Submitted { get; set; }

    // Null is reserved for the unrestricted draft rule and persisted pre-upgrade drafts.
    public Dictionary<string, ArenaDraftBuild>? Roster { get; set; }

    internal bool Allows(string id, ArenaBattleCatalog catalog) =>
        catalog.IsSelectable(id) && (Roster == null || Roster.ContainsKey(id));

    internal string[] Eligible(ArenaBattleCatalog catalog) =>
        Roster == null ? catalog.EligibleHeroIds : catalog.EligibleHeroIds.Where(Roster.ContainsKey).ToArray();

    // catalog（ArenaBattleCatalog）提供面板配置，heroes 为英雄实例及其保护状态的序列。返回 void，同模板保留战力最高的整份实例。
    internal void FreezeRoster(ArenaBattleCatalog catalog, IEnumerable<(BattleOwnedHero Hero, bool Locked)> heroes)
    {
        Roster = heroes.Select(row => ArenaDraftBuild.Freeze(catalog.GrowthCatalog, row.Hero, row.Locked))
            .GroupBy(build => build.Info.HeroId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.MaxBy(build => build.Info.Power)!, StringComparer.Ordinal);
    }

    internal void KeepPickedHeroes()
    {
        if (Roster != null) Roster = Picks.ToDictionary(id => id, id => Roster[id], StringComparer.Ordinal);
    }

    internal ArenaDraftBuild[]? SelectedBuilds() =>
        Roster == null ? null : Formation.Select(id => Roster[id]).ToArray();

    internal BattleOwnedHero[] Restore(ArenaBattleCatalog catalog) =>
        SelectedBuilds()?.Select(build => build.Restore(catalog.Artifacts)).ToArray()
            ?? throw new ArenaProblem(409, "battle_content_mismatch");
}

internal sealed record ArenaPickedHero(string HeroId, int Level, int Stars, int Awakenings);

internal sealed record ArenaDraftHeroInfo(string HeroId, int Level, int Stars, int Awakenings, int Attack,
    int Defense, int Health, int Speed, int Power)
{
    // 仅在本人可选英雄列表的副本上填写，存档继续只从 ArenaDraftBuild.Imprint 读取。
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ImprintRank { get; init; }

    // 基本规则在开局冻结持有实例。旧快照没有此字段，公开卡槽仍只使用 PublicView。
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Locked { get; init; }

    internal ArenaPickedHero PublicView() => new(HeroId, Level, Stars, Awakenings);
}

internal sealed record ArenaDraftBuild(ArenaDraftHeroInfo Info, string? ArtifactId, int ArtifactLevel,
    IReadOnlyList<EquipmentPiece> Equipment, IReadOnlyDictionary<string, int>? SkillRanks, BattleImprint? Imprint)
{
    // data（BattleCatalogData）与 hero（BattleOwnedHero）用于计算面板，locked（bool）只标记本人名册。返回 ArenaDraftBuild。
    internal static ArenaDraftBuild Freeze(BattleCatalogData data, BattleOwnedHero hero, bool locked = false)
    {
        var row = data.heroes.First(h => h.id == hero.HeroId);
        var p = data.growthPresets.First(g => g.id == row.growthPresetId);
        var preset = new HeroGrowthPreset(p.id, p.nativeStars, p.attackCoefficientMilli,
            p.healthCoefficientMilli, p.defenseCoefficientMilli, p.speedMilli);
        var steps = data.awakeningSteps.Where(s => s.heroId == hero.HeroId).OrderBy(s => s.rank)
            .Select(s => new HeroAwakeningStep(s.rank, s.attackFlat, s.healthFlat, s.attackPercentBp, s.healthPercentBp,
                s.defensePercentBp, s.speedFlat, s.critChanceBp, s.critDamageBp, s.effectivenessBp, s.effectResistanceBp)).ToArray();
        var growth = HeroStatCalculator.Calculate(preset, hero.Level, hero.Stars, hero.Awakenings, steps,
            data.specialties?.FirstOrDefault(s => s.heroId == hero.HeroId)?.ToStats());
        // 选人阶段尚未定阵位。自身刻印与装备共用基础面板，队伍刻印留到实际布阵时计算。
        var equipped = EquipmentStatCalculator.Calculate(growth, hero.Equipment,
            hero.Imprint is { Self: true } focus ? [focus] : null);
        var panel = new BattleStats(equipped.Attack + (hero.Artifact?.AttackAt(hero.ArtifactLevel) ?? 0),
            equipped.MaxHealth + (hero.Artifact?.HealthAt(hero.ArtifactLevel) ?? 0), equipped.Defense, equipped.Speed,
            equipped.CritChanceBp, equipped.CritDamageBp, equipped.EffectivenessBp, equipped.EffectResistanceBp);
        int power = CombatPowerCalculator.Calculate(panel, hero.Artifact?.Stars ?? 0, hero.ArtifactLevel, 0m, 0m, 0m);
        var info = new ArenaDraftHeroInfo(hero.HeroId, hero.Level, hero.Stars, hero.Awakenings, panel.Attack,
            panel.Defense, panel.MaxHealth, panel.Speed, power) { Locked = locked };
        return new ArenaDraftBuild(info, hero.Artifact?.Id, hero.ArtifactLevel, hero.Equipment, hero.SkillRanks, hero.Imprint);
    }

    internal BattleOwnedHero Restore(ArtifactCatalog catalog)
    {
        ArtifactTemplate? artifact = null;
        if (ArtifactId != null && !catalog.TryGet(ArtifactId, out artifact))
            throw new ArenaProblem(409, "battle_content_mismatch");
        return new BattleOwnedHero(Info.HeroId, Info.Level, Info.Stars, Info.Awakenings, artifact,
            ArtifactLevel, Equipment, SkillRanks, Imprint);
    }
}

internal sealed record ArenaDraftReceipt(string PlayerId, string RequestId, int Version, string Kind, string[] HeroIds);
