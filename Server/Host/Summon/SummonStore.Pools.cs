using System.Data;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using MySqlConnector;

namespace AstralOath.Server.Summon;

internal sealed partial class SummonStore
{
    internal async Task<SummonState> SaveSelection(string player, SummonSelection input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.BannerId) || input.BannerId.Length > 48 ||
            input.Revision?.Length != 64 || string.IsNullOrWhiteSpace(input.HeroId))
            throw new EntryProblem(400, "invalid_selection");

        await using var db = await Open(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await InventoryStore.LockInventoryOwner(db, tx, player, ct);
        var now = clock.GetUtcNow();
        var schedule = await catalog.Scheduled(db, tx, ct);
        var banner = schedule.Active(now).SingleOrDefault(x => x.Id == input.BannerId)
            ?? throw new EntryProblem(409, "banner_unavailable");
        if (!banner.SelectByStars) throw new EntryProblem(400, "invalid_selection");
        var wallet = await ReadWallet(db, tx, player, ct);
        var progress = await ReadProgress(db, tx, player, banner, ct);
        var picks = progress.Picks;
        if (input.Revision != schedule.Revision(banner, wallet.Wishlist, picks))
            throw new EntryProblem(409, "banner_changed");

        var target = banner.FeaturedHeroes!.SingleOrDefault(x => x.HeroId == input.HeroId)
            ?? throw new EntryProblem(400, "invalid_selection");
        var next = target.Stars == 4
            ? picks with { Four = target.HeroId, Stars = 4 }
            : picks with { Five = target.HeroId, Stars = 5 };
        if (next != picks)
        {
            // A switch back to the original pair must not make an old quote valid again.
            next = next with { Version = checked(picks.Version + 1) };
            await WriteProgress(db, tx, player, banner, progress with { Picks = next }, ct);
            await OperationAudit.Record(db, tx, "summon.selection.changed", "arena_player", player,
                "summon_hero", target.HeroId, null, ct);
        }
        var state = await State(db, tx, player, wallet, now, ct);
        await tx.CommitAsync(ct);
        return state;
    }

    private readonly record struct BannerProgress(int BaseMisses, int FourMisses, int BonusProgress, SummonPicks Picks)
    {
        internal int Misses => Picks.Stars == 4 ? FourMisses : BaseMisses;
        internal int Available(SummonBanner banner) => banner.BonusAfter > 0 && BonusProgress >= banner.BonusAfter ? 1 : 0;

        internal BannerProgress AfterDraw(SummonBanner banner, SummonRequest request, int misses)
        {
            if (banner.BonusAfter > 0)
                return this with { BonusProgress = request.Payment == SummonPayment.GalaxyBonus ? 0 : BonusProgress + request.Count };
            return Picks.Stars == 4 ? this with { FourMisses = misses } : this with { BaseMisses = misses };
        }
    }

    private static async Task<BannerProgress> ReadProgress(MySqlConnection db, MySqlTransaction tx,
        string player, SummonBanner banner, CancellationToken ct)
    {
        if (banner.PityMisses == 0 && banner.BonusAfter == 0) return default;
        using var read = Command(db, tx, player, """
            SELECT misses, four_misses, bonus_progress, selected_five, selected_four, guarantee_stars, selection_version
            FROM summon_pity WHERE player_id = @player AND realm_id = @realm AND banner_id = @banner;
            """, ("@banner", PityKey(banner)));
        await using var row = await read.ExecuteReaderAsync(ct);
        if (!await row.ReadAsync(ct)) return new(0, 0, 0, banner.Resolve(default));
        var saved = new SummonPicks(row.IsDBNull(3) ? null : row.GetString(3), row.IsDBNull(4) ? null : row.GetString(4),
            row.GetInt32(5), row.GetInt64(6));
        return new(Math.Min(banner.PityMisses, row.GetInt32(0)), Math.Min(banner.FourPityMisses, row.GetInt32(1)),
            Math.Min(banner.BonusAfter, row.GetInt32(2)), banner.Resolve(saved));
    }

    private static async Task WriteProgress(MySqlConnection db, MySqlTransaction tx, string player, SummonBanner banner,
        BannerProgress progress, CancellationToken ct)
    {
        var picks = progress.Picks;
        using var write = Command(db, tx, player, """
            INSERT INTO summon_pity (player_id, realm_id, banner_id, misses, four_misses, bonus_progress,
                                     selected_five, selected_four, guarantee_stars, selection_version)
            VALUES (@player, @realm, @banner, @misses, @fourMisses, @progress, @five, @four, @stars, @version)
            ON DUPLICATE KEY UPDATE misses = @misses, four_misses = @fourMisses, bonus_progress = @progress,
                                    selected_five = @five, selected_four = @four, guarantee_stars = @stars,
                                    selection_version = @version;
            """, ("@banner", PityKey(banner)), ("@misses", progress.BaseMisses), ("@fourMisses", progress.FourMisses),
            ("@progress", progress.BonusProgress), ("@five", picks.Five), ("@four", picks.Four),
            ("@stars", picks.Stars == 4 ? 4 : 5), ("@version", picks.Version));
        await write.ExecuteNonQueryAsync(ct);
    }
}

internal sealed record SummonSelection(string? BannerId, string? Revision, string? HeroId);
