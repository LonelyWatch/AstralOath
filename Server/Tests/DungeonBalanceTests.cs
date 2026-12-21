using AstralOath.Server.Battle;
using AstralOath.Server.Dungeons;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class DungeonBalanceTests
{
    [Fact]
    public void FullyEnhancedOrdinaryPartyNeedsTacticsAcrossTheUnlockCurve()
    {
        var battle = new DungeonBattle();
        var formations = battle.ParseEnemies(DungeonParty.Read("Enemies.json"));
        var stages = DungeonCatalog.Parse(DungeonParty.Read("Catalog.json")).Stages;
        Assert.Equal(49, stages.Length);
        var ai = new BattleAiPolicy(battle.Catalog);
        int manual = 0, automatic = 0, unarmed = 0;
        double health = 0;
        var parties = stages.Select(s => s.Difficulty).Distinct().ToDictionary(t => t, t =>
            DungeonParty.Build(t, battle.Catalog).Select((hero, i) => battle.Freeze("ally-" + i, i + 1, hero)).ToArray());
        // Reusing the very same two seeds in every stage repeats the opening target rolls.
        // Keep two reproducible streams and pair each encounter across all three play styles.
        var streams = new[] { new BattleRandom(43), new BattleRandom(117) };
        foreach (var stage in stages)
        {
            var formation = formations.Single(f => f.Id == stage.EnemyRef);
            var squad = parties[stage.Difficulty];
            var naked = squad.Select(h => h with { Equipment = [] }).ToArray();
            foreach (var stream in streams)
            {
                int seed = (int)(stream.NextUInt64() & int.MaxValue);
                var result = Fight(battle, ai, squad, formation, seed, true);
                if (result.Won) { manual++; health += result.Health; }
                if (Fight(battle, ai, squad, formation, seed, false).Won) automatic++;
                if (Fight(battle, ai, naked, formation, seed, true).Won) unarmed++;
            }
        }
        // Broad regression guard only. See the independent multi-seed report for individual encounters.
        Console.WriteLine($"Tactical {manual}, automatic {automatic}, unarmed {unarmed}, winning health {health / manual:P2}");
        Assert.InRange(manual, 40, 90);
        Assert.True(manual > automatic + 8, $"tactical {manual}, automatic {automatic}");
        Assert.InRange(health / manual, 0.10, 0.64);
        Assert.InRange(unarmed, 0, 3);
    }

    private static (bool Won, double Health) Fight(DungeonBattle battle, BattleAiPolicy ai, DungeonHero[] party,
        DungeonFormation formation, int seed, bool tactical)
    {
        var room = battle.Create("benchmark", (ulong)seed, party, formation);
        var snapshot = room.Read(0).Snapshot;
        for (int turn = 0; turn < 120 && snapshot.Outcome == BattleOutcome.InProgress; turn++)
        {
            var choice = ai.ChooseAction(snapshot) ?? throw new InvalidDataException(formation.Id);
            var (skill, target, burn) = tactical && !ai.IsForcedAction(snapshot)
                ? Decide(ai, snapshot, choice) : (choice.SkillId, choice.TargetId, choice.UseSoulBurn);
            var command = new BattlePreviewCommand(snapshot.RulesVersion, snapshot.LastCommandSequence + 1,
                "wave-" + turn, snapshot.CurrentActorId, skill, target, burn, battle.RulesHash) { BattleId = snapshot.BattleId };
            var reply = room.Submit(BattleSide.Ally, command)!;
            Assert.Equal(BattleCommandStatus.Accepted, reply.Status);
            snapshot = reply.Snapshot;
        }
        return (snapshot.Outcome == BattleOutcome.AllyVictory, Health(snapshot));
    }

    private static double Health(BattleSnapshot snapshot) => snapshot.Units.Where(u => u.Slot.Side == BattleSide.Ally)
        .Sum(u => u.CurrentHealth * 0.25 / u.MaximumHealth);

    // No future choices or RNG access. Focus a weakened enemy, or the boss while summons are active.
    private static (string, string, bool) Decide(BattleAiPolicy ai, BattleSnapshot snapshot, BattleAiChoice fallback)
    {
        var actor = snapshot.Units.First(u => u.InstanceId == snapshot.CurrentActorId);
        var alive = snapshot.Units.Where(u => u.IsAlive);
        var friends = alive.Where(u => u.Slot.Side == BattleSide.Ally)
            .OrderBy(u => (double)u.CurrentHealth / u.MaximumHealth).ToArray();
        var enemies = alive.Where(u => u.Slot.Side != BattleSide.Ally)
            .OrderByDescending(u => u.MonsterRank == MonsterRank.Boss).ThenBy(u => u.CurrentHealth).ToArray();
        var selected = (fallback.SkillId, fallback.TargetId, fallback.UseSoulBurn);
        bool Pick(int slot, BattleUnitSnapshot[] targets)
        {
            var skill = actor.Form.SkillIds[slot - 1];
            foreach (var target in targets)
            {
                var burn = ai.CanSelectTarget(snapshot, skill, target.InstanceId, true);
                if (!burn && !ai.CanSelectTarget(snapshot, skill, target.InstanceId)) continue;
                selected = (skill, target.InstanceId, burn);
                return true;
            }
            return false;
        }
        var weak = friends[0];
        bool boss = snapshot.Wave?.Index == 2;
        switch (actor.DefinitionId)
        {
            case "c1062": // Emergency heal first. Save immunity for the boss if the party is healthy.
                if (weak.CurrentHealth * 2 < weak.MaximumHealth && Pick(2, friends)) break;
                if ((boss || Health(snapshot) < 0.84) && Pick(3, friends)) break;
                if (weak.CurrentHealth * 4 < weak.MaximumHealth * 3 && Pick(2, friends)) break;
                Pick(1, enemies);
                break;
            case "c3012": // Reserve poison and finisher for the second wave.
                if (boss && (Pick(2, enemies) || Pick(3, enemies))) break;
                Pick(1, enemies);
                break;
            default:
                if (!Pick(3, enemies) && !Pick(2, enemies)) Pick(1, enemies);
                break;
        }
        return selected;
    }
}
