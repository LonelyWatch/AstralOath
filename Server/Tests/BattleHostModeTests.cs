using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AstralOath.Server.ArenaTower;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleHostModeTests
{
    // seed 是 ulong 战斗种子。返回 void，核对竞技场与模拟战的快照模式及可恢复版本。
    [Theory]
    [InlineData(0UL)]
    [InlineData(17UL)]
    public void ArenaAndMockRoomsExplicitlyExposePvpInTheLiveAndWireSnapshot(ulong seed)
    {
        // MockArena uses /api/arena/rooms/{id}/battle, the same ArenaBattleCatalog.Start.
        // The private baseline has no Frenzy profile: mode must come from this host caller.
        using var catalog = new ArenaBattleCatalog();
        string[] formation = ["c1001", "c1005", "c1062", "c1008"];
        var update = catalog.Start("mode-arena-" + seed, seed, formation, formation).Read(0);
        Assert.Equal(BattleMode.Pvp, update.Snapshot.Mode);
        Assert.Equal(BattlePreviewFactory.RulesVersion, update.Snapshot.RulesVersion);
        Assert.Equal(39u, catalog.Start("previous", seed, formation, formation, 39u).Read(0).Snapshot.RulesVersion);
        Assert.Equal(40u, catalog.Start("immediate", seed, formation, formation, 40u).Read(0).Snapshot.RulesVersion);
        Assert.Equal(41u, catalog.Start("sharedBudget", seed, formation, formation, 41u).Read(0).Snapshot.RulesVersion);
        Assert.Equal(42u, catalog.Start("retainedProvoke", seed, formation, formation, 42u).Read(0).Snapshot.RulesVersion);
        Assert.Equal(43u, catalog.Start("slotFirst", seed, formation, formation, 43u).Read(0).Snapshot.RulesVersion);
        Assert.Equal(44u, catalog.Start("resetReadiness", seed, formation, formation, 44u).Read(0).Snapshot.RulesVersion);
        Assert.Throws<ArgumentOutOfRangeException>(() => catalog.Start("invalid", seed, formation, formation, 38u));
        var wire = JsonSerializer.SerializeToElement(update, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal((int)BattleMode.Pvp, wire.GetProperty("snapshot").GetProperty("mode").GetInt32());
    }

    // version 为 uint 战斗规则号，targeting 为 string 自动选技版本。返回 void，核对旧局恢复和新局摘要。
    [Theory]
    [InlineData(39u, "targeting.v3")]
    [InlineData(40u, "targeting.v3")]
    [InlineData(40u, "targeting.v4")]
    [InlineData(40u, "targeting.v5")]
    [InlineData(41u, "targeting.v5")]
    [InlineData(42u, "targeting.v5")]
    [InlineData(43u, "targeting.v5")]
    [InlineData(44u, "targeting.v5")]
    [InlineData(45u, "targeting.v5")]
    [InlineData(46u, "targeting.v5")]
    [InlineData(47u, "targeting.v5")]
    public void TowerRestoresLegacyTargetingAndStartsNewRoomsWithHeroBarrierRules(uint version, string targeting)
    {
        var tower = new TowerCatalog();
        using var artifact = typeof(TowerCatalog).Assembly.GetManifestResourceStream("AstralOath.ArtifactCatalog")!;
        var rules = string.Join("|", "tower.v2", tower.BattleHash, version, targeting,
            EquipmentStatCalculator.RulesVersion, Convert.ToHexString(SHA256.HashData(artifact)));
        var oldHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rules)));
        Assert.NotEqual(oldHash, tower.RulesHash);
        TowerHero[] allies = [new("starter", "c1001", 1, 60, 6, 6, null, 0, [])];
        Assert.Equal(48u, tower.CreateRoom("new", 42, allies, tower.Stage(1)).Read(0).Snapshot.RulesVersion);
        var old = tower.CreateRoom("old", 42, allies, tower.Stage(1), oldHash).Read(0);
        Assert.Equal(oldHash, old.ContentHash);
        Assert.Equal(version, old.Snapshot.RulesVersion);
        var error = Assert.Throws<EntryProblem>(() => tower.CreateRoom("bad", 42, allies, tower.Stage(1), "unknown"));
        Assert.Equal("battle_content_mismatch", error.Code);
    }

    [Fact]
    public void TowerOwnedDuelStaysPveAndKeepsTheSelectedFormationSlot()
    {
        var tower = new TowerCatalog();
        var allies = new[] { new TowerHero("mode-owned", "c1001", 3, 60, 6, 0, null, 0, []) };
        var update = tower.CreateRoom("mode-tower", 19, allies, tower.Stage(1)).Read(0);
        Assert.Equal(BattleMode.Pve, update.Snapshot.Mode);
        Assert.Equal(3, Assert.Single(update.Snapshot.Units, unit => unit.Slot.Side == BattleSide.Ally).Slot.Position);
        if (update.OpeningSnapshot != null) Assert.Equal(BattleMode.Pve, update.OpeningSnapshot.Mode);
        var wire = JsonSerializer.SerializeToElement(update, TowerCatalog.Json);
        Assert.Equal((int)BattleMode.Pve, wire.GetProperty("snapshot").GetProperty("mode").GetInt32());
    }
}
