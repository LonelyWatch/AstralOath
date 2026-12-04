using System.Text.Json;
using AstralOath.Server.ArenaTower;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleHostModeTests
{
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
        var wire = JsonSerializer.SerializeToElement(update, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal((int)BattleMode.Pvp, wire.GetProperty("snapshot").GetProperty("mode").GetInt32());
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
