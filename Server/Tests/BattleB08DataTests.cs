using System.Reflection;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleB08DataTests
{
    private static readonly string[] Heroes =
        ["c2048", "c4034", "c1092", "c1093", "c2015", "c2054", "c1094", "c4042", "c2002", "c2010"];

    public static IEnumerable<object[]> PublicActions()
    {
        foreach (string hero in Heroes)
        foreach (int slot in new[] { 1, 2, 3 })
            if (slot != 2 || hero is not ("c2048" or "c1092" or "c2002" or "c2010"))
                yield return new object[] { hero, slot };
    }

    [Theory]
    [MemberData(nameof(PublicActions))]
    public void EveryPublicActionAcceptsAnOwnedEightHeroCommandFromTheFormalCatalog(string hero, int slot)
    {
        var data = FormalCatalog();
        var skill = Assert.Single(data.skills, row => row.id == $"{hero}.s{slot}");
        Assert.False(skill.hidden);
        Assert.NotEqual("passive", skill.target);
        var match = Encounter(data, hero);
        string? target = skill.target switch
        {
            "one_enemy" or "two_enemies" => "enemy-1",
            "one_ally" or "one_other_ally" => "ally-2",
            _ => null
        };

        var result = Submit(match, skill.id, target);
        var action = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Action &&
            e.Origin == BattleActionOrigin.Primary);
        Assert.Equal(skill.id, action.SkillId);
        Assert.Equal(skill.presentationId, action.PresentationId);
        Assert.Equal("ally-1", action.SourceId);
        Assert.Equal(8, result.Snapshot.Units.Count);
        Assert.Equal(data.effects.Any(row => row.skillId == skill.id && row.operation == "damage"),
            result.Events.Any(e => e.Kind == BattleFlowEventKind.Damage && e.SourceId == "ally-1"));
        Assert.All(result.Snapshot.Units, unit => Assert.InRange(unit.CurrentHealth, 0, unit.MaximumHealth));
    }

    [Fact]
    public void MontmorancyPublicSoulBurnChangesOnlyTheChosenAllyToAllFourAllies()
    {
        foreach (bool burn in new[] { false, true })
        {
            var data = FormalCatalog();
            var skill = Assert.Single(data.skills, row => row.id == "c4042.s3");
            Assert.Equal("one_ally", skill.target);
            Assert.Equal("all_allies", skill.soulBurnKind);
            Assert.Equal(20, skill.soulBurnCost);
            var match = Encounter(data, "c4042");
            SeedSouls(match, 50);
            var result = Submit(match, skill.id, "ally-2", burn);
            string[] recipients = result.Events.Where(e => e.Kind == BattleFlowEventKind.StatusApplied &&
                e.StatusKind == BattleStatusKind.Immunity && e.SourceId == "ally-1")
                .Select(e => e.TargetId).Order().ToArray();
            Assert.Equal(burn ? new[] { "ally-1", "ally-2", "ally-3", "ally-4" } : new[] { "ally-2" }, recipients);
            Assert.All(result.Snapshot.Units.Where(unit => recipients.Contains(unit.InstanceId)),
                unit => Assert.NotNull(unit.GetStatus(BattleStatusKind.Immunity)));
            Assert.Equal(50 - (burn ? 20 : 0) + skill.soulGain, result.Snapshot.AllySoul);
        }
    }

    [Fact]
    public void SolRealAoeResponseUsesThePublicS2RanksAndItsOwnHiddenCooldown()
    {
        foreach (int rank in new[] { 0, 5 })
        {
            var data = FormalCatalog();
            Assert.Equal(new[] { 500, 500, 500, 500, 1000 }, data.enhancements
                .Where(row => row.skillId == "c1092.s2").OrderBy(row => row.step).Select(row => row.value));
            Assert.All(data.enhancements.Where(row => row.skillId == "c1092.s2"), row => Assert.Equal("damage_bp", row.kind));
            var match = Encounter(data, "c1092", enemyFirst: true, solPassiveRank: rank);
            var sol = match.Snapshot.GetUnit("ally-1");
            var attacker = match.Snapshot.GetUnit("enemy-1");
            var result = Submit(match, "c4034.s3");
            var response = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Action &&
                e.SourceId == "ally-1" && e.SkillId == "c1092.s4");
            Assert.Equal(BattleActionOrigin.ExtraAttack, response.Origin);
            Assert.Equal(Assert.Single(data.skills, row => row.id == "c1092.s4").presentationId, response.PresentationId);
            var damage = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage &&
                e.SourceId == "ally-1" && e.TargetId == "enemy-1");
            int expected = EpicSevenCombatMath.Damage(sol.Stats.Attack, attacker.Stats.Defense, sol.MaximumHealth,
                7000, 10000, 0, rank == 0 ? 0 : 3000,
                EpicSevenCombatMath.ElementRelation(sol.Element, attacker.Element), damage.HitKind,
                sol.Stats.CritDamageBp, additionalBaseDamage: attacker.MaximumHealth * 400m / 10000);
            Assert.Equal(expected, damage.Amount);
            Assert.Equal(2, result.Snapshot.GetUnit("ally-1").GetCooldown("c1092.s5"));
            Assert.Equal(0, result.Snapshot.GetUnit("ally-1").GetCooldown("c1092.s6"));
        }
    }

    private static BattleCatalogData FormalCatalog()
    {
        // Loads the real Host embedded output of formal Generate, through the existing project reader.
        var data = BattleBatch02Tests.Catalog();
        Assert.Equal(BattleBatch02Tests.ExpectedRosterSize, data.heroes.Length);
        foreach (string hero in Heroes) Assert.Single(data.heroes, row => row.id == hero);
        return data;
    }

    private static BattleMatch Encounter(BattleCatalogData data, string hero, bool enemyFirst = false, int? solPassiveRank = null)
    {
        // Explicit legal equipment preconditions: +100000 HP keeps eight targets alive, +500 speed fixes the first actor.
        // Programs, growth, awakenings and every effect remain exactly as loaded from the formal catalog.
        BattleOwnedHero Owned(string id, bool first, bool actor = false)
        {
            var ranks = data.skills.Where(row => row.heroId == id && !row.hidden).ToDictionary(row => row.id,
                row => actor && row.id == "c1092.s2" && solPassiveRank.HasValue ? solPassiveRank.Value :
                    data.enhancements.Count(enhancement => enhancement.skillId == row.id));
            var gear = new EquipmentPiece("speed", new EquipmentStat("health", 100000),
                first ? new[] { new EquipmentStat("speed", 500) } : Array.Empty<EquipmentStat>());
            return new BattleOwnedHero(id, 60, 6, 6, null, 0, new[] { gear }, ranks);
        }
        var companion = Owned("c1001", false);
        var match = BattlePreviewFactory.CreateOwnedDuel("b08-formal-catalog", 17, data,
            [Owned(hero, !enemyFirst, actor: true), companion, companion, companion],
            [Owned(enemyFirst ? "c4034" : "c1001", enemyFirst), companion, companion, companion]);
        Assert.Equal(BattlePreviewFactory.RulesVersion, match.Snapshot.RulesVersion);
        Assert.Equal(enemyFirst ? "enemy-1" : "ally-1", match.Snapshot.CurrentActorId);
        Assert.Equal(8, match.Snapshot.Units.Count);
        return match;
    }

    private static BattleCommandResult Submit(BattleMatch match, string skillId, string? target = null, bool burn = false)
    {
        var before = match.Snapshot;
        ulong sequence = before.LastCommandSequence + 1;
        var result = match.Submit(new BattleSkillCommand(before.BattleId, before.RulesVersion, sequence,
            "b08-formal-" + sequence, before.CurrentActorId, skillId, target!, burn));
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        return result;
    }

    private static void SeedSouls(BattleMatch match, int amount)
    {
        // Legal initial soul fixture; refresh the authoritative snapshot before issuing the real command.
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var souls = (int[])typeof(BattleMatch).GetField("soul", flags)!.GetValue(match)!;
        souls[0] = amount;
        var snapshot = typeof(BattleMatch).GetMethod("Capture", flags)!.Invoke(match, null);
        typeof(BattleMatch).GetProperty(nameof(BattleMatch.Snapshot))!.SetValue(match, snapshot);
        Assert.Equal(amount, match.Snapshot.AllySoul);
    }
}
