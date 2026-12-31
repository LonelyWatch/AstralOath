using AstralOath.Server.Battle;
using AstralOath.Server.Dungeons;
using AstralOath.Server.Inventory;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class DungeonBalanceTests
{
    /// <summary>无参数，返回 void。逐一实战验证新账号首发英雄单独出战、无装备无神器也能通过所有入门副本。</summary>
    [Fact]
    public void UnarmedLevelOneRasClearsEveryStarterStage()
    {
        var battle = new DungeonBattle();
        var formations = battle.ParseEnemies(DungeonParty.Read("Enemies.json"));
        var catalog = DungeonCatalog.Parse(DungeonParty.Read("Catalog.json"));
        var starters = catalog.Available(1).Where(s => s.Difficulty == 0).ToArray();
        Assert.Equal(8, starters.Length);
        Assert.Contains(starters, s => s.Id == "artifact_stone_starter");
        var ai = new BattleAiPolicy(battle.Catalog);
        var skills = battle.Catalog.skills.Where(s => s.heroId == "c1001" && !s.hidden && s.slot is >= 1 and <= 3)
            .ToDictionary(s => s.id, _ => 0, StringComparer.Ordinal);
        var ras = battle.Freeze("ally-1", 1, new("c1001", 1, 3, 0, null, 0, [], skills));
        foreach (var stage in starters)
        {
            var formation = formations.Single(f => f.Id == stage.EnemyRef);
            var result = Fight(battle, ai, [ras], formation, 43, false);
            Assert.True(result.Won && result.Health >= 0.80, $"{stage.Id}: remaining HP {result.Health:P1}");
        }
    }

    /// <summary>无参数，返回 void。用首发三人和三星输出、真实入门掉落及每件三颗基础强化石，实战通过原装备难度 1。</summary>
    [Fact]
    [Trait("Category", "DungeonBalance")]
    public void EnhancedStarterDropsCanClearOriginalEquipmentOne()
    {
        var battle = new DungeonBattle();
        var ai = new BattleAiPolicy(battle.Catalog);
        var formation = battle.ParseEnemies(DungeonParty.Read("Enemies.json")).Single(f=>f.Id=="equipment_1");
        var catalog = DungeonCatalog.Parse(DungeonParty.Read("Catalog.json"));
        var grants = new[] {"equipment_starter","accessory_starter"}
            .SelectMany(stage=>Enumerable.Range(0,stage=="equipment_starter"?24:10).SelectMany(seed=>DungeonStore.FreezeEquipment(catalog,catalog.Stage(stage),(ulong)seed)))
            .OrderByDescending(g=>g.SetId=="speed").GroupBy(g=>g.Slot).ToArray();
        var party = new[] { "c1001","c1005","c1062","c3012" }.Select((id,index) =>
        {
            var skills = battle.Catalog.skills.Where(s=>s.heroId==id && !s.hidden && s.slot is >=1 and <=3)
                .ToDictionary(s=>s.id,_=>0,StringComparer.Ordinal);
            var pieces = grants.SelectMany(g=>g.Skip(index).Take(1)).Select(g=>
            {
                var item = new OwnedEquipment(g.Slot,g.TemplateId,g.Slot,g.SetId,g.ItemLevel,0,g.Grade,g.MainStat,g.Substats,null,
                    EnhancementSupported:true);
                var stone = g.Slot is "ring" or "necklace" ? "ma_est2j" : "ma_est2e";
                var upgraded = EquipmentEnhancementEngine.Calculate(item,[new(stone,3)],_=>0).After;
                Assert.InRange(upgraded.EnhanceLevel, 1, 7);
                return new EquipmentPiece(upgraded.SetId,new EquipmentStat(upgraded.MainStat.Kind,upgraded.MainStat.Value),
                    upgraded.Substats.Select(s=>new EquipmentStat(s.Kind,s.Value)).ToArray());
            }).ToArray();
            int stars = index is 0 or 3 ? 3 : 4;
            return battle.Freeze("ally-"+index,index+1,new(id,stars*10,stars,0,null,0,pieces,skills));
        }).ToArray();
        Assert.True(Fight(battle, ai, party, formation, 43, true).Won);
    }

    /// <summary>无参数，返回 void。逐档实战检查神器强化石七个正式关，固定队伍和种子，避免因某档过难而无法通关。</summary>
    [Fact]
    [Trait("Category", "DungeonBalance")]
    public void ArtifactStonePartyCanClearEveryTierWithTactics()
    {
        var battle = new DungeonBattle();
        var ai = new BattleAiPolicy(battle.Catalog);
        var formations = battle.ParseEnemies(DungeonParty.Read("Enemies.json")).ToDictionary(f => f.Id);
        var stages = DungeonCatalog.Parse(DungeonParty.Read("Catalog.json")).Stages
            .Where(s => s.TypeId == "artifact_stone" && s.Difficulty > 0).OrderBy(s => s.Difficulty).ToArray();
        Assert.Equal(Enumerable.Range(1, 7), stages.Select(s => s.Difficulty));
        foreach (var stage in stages)
        {
            var squad = DungeonParty.Build(stage.Difficulty, battle.Catalog)
                .Select((hero, i) => battle.Freeze("ally-" + i, i + 1, hero)).ToArray();
            Assert.Equal(stage.Id, stage.EnemyRef);
            var formation = formations[stage.Id];
            int wins = 0;
            foreach (int seed in new[] { 43, 117, 241, 577 })
                if (Fight(battle, ai, squad, formation, seed, true).Won) wins++;
            Console.WriteLine($"{stage.Id} tactical {wins}/4");
            Assert.True(wins > 0, $"{stage.Id} failed all four tactical runs");
        }
    }

    /// <summary>无参数，返回 void。以原普通装备队伍和两条固定种子序列检验历史 49 个正式关的难度区间。</summary>
    [Fact]
    [Trait("Category", "DungeonBalance")]
    public void FullyEnhancedOrdinaryPartyNeedsTacticsAcrossTheUnlockCurve()
    {
        var battle = new DungeonBattle();
        var formations = battle.ParseEnemies(DungeonParty.Read("Enemies.json"));
        var stages = DungeonCatalog.Parse(DungeonParty.Read("Catalog.json")).Stages
            .Where(s => s.Difficulty > 0 && s.TypeId != "artifact_stone").ToArray();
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

    /// <summary>参数 snapshot 是战斗快照，返回 double 表示己方实际参战人数的平均剩余生命比例。</summary>
    private static double Health(BattleSnapshot snapshot) => snapshot.Units.Where(u => u.Slot.Side == BattleSide.Ally)
        .Average(u => (double)u.CurrentHealth / u.MaximumHealth);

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
        bool boss = snapshot.Wave?.IsBoss == true;
        switch (actor.DefinitionId)
        {
            case "c1062": // Emergency heal first. Save immunity for the boss if the party is healthy.
                if (weak.CurrentHealth * 2 < weak.MaximumHealth && Pick(2, friends)) break;
                if ((boss || Health(snapshot) < 0.84) && Pick(3, friends)) break;
                if (weak.CurrentHealth * 4 < weak.MaximumHealth * 3 && Pick(2, friends)) break;
                Pick(1, enemies);
                break;
            case "c3012": // 中间守卫波保留毒与终结技，真正的首领波再放。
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
