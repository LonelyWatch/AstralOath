using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Server.Dungeons;
using AstralOath.Server.Entry;
using AstralOath.Server.Inventory;
using AstralOath.Shared.Battle;

// Isolated calibration fixture. No inventory, account, or battle RNG is consumed.
internal static class DungeonParty
{
    private static readonly Lazy<DungeonCatalog> Drops = new(() => DungeonCatalog.Parse(Read("Catalog.json")));
    internal static string Read(string file)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "Config", "Dungeons", file);
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        throw new InvalidDataException($"Missing Config/Dungeons/{file}.");
    }

    // InventoryStore.StarterRoster plus covenant 3-star Alexa. Order is stable for player input policies.
    private static readonly string[] Roster = ["c1001", "c1005", "c1062", "c3012"];
    private static readonly string[] Slots = ["weapon", "helmet", "armor", "boots", "necklace", "ring"];
    private static readonly Lazy<Dictionary<(int, bool), EquipmentPiece[]>> Kits = new(() =>
        Drops.Value.Stages.Where(s => s.TypeId == "equipment").SelectMany(stage =>
            new[] { (stage.Difficulty, false), (stage.Difficulty, true) })
            .ToDictionary(key => key, key => Gear(key.Difficulty, key.Item2).Select(piece =>
                new EquipmentPiece(piece.SetId, new EquipmentStat(piece.MainStat.Kind, piece.MainStat.Value),
                    piece.Substats.Select(stat => new EquipmentStat(stat.Kind, stat.Value)).ToArray())).ToArray()));

    internal static BattleOwnedHero[] Build(int tier, BattleCatalogData catalog) =>
        Build(tier, catalog, Math.Min(60, tier * 10), Roster);

    internal static BattleOwnedHero[] Build(int tier, BattleCatalogData catalog, int level, params string[] roster)
    {
        if (level is < 1 or > 60) throw new ArgumentOutOfRangeException(nameof(level));
        if (roster.Length == 0) roster = Roster;
        if (roster.Length != 4 || roster.Distinct().Count() != 4) throw new InvalidDataException("Expected four heroes.");
        return roster.Select(id =>
        {
            if (!HeroLaunchPolicy.Current.Allows(id)) throw new InvalidDataException("Locked hero: " + id);
            var hero = catalog.heroes.Single(h => h.id == id);
            var native = catalog.growthPresets.Single(g => g.id == hero.growthPresetId).nativeStars;
            var skills = catalog.skills.Where(s => s.heroId == id && !s.hidden && s.slot is >= 1 and <= 3)
                .ToDictionary(s => s.id, _ => 0, StringComparer.Ordinal);
            var kit = Kits.Value[(tier, hero.heroClass is "knight" or "soul_weaver")];
            return new BattleOwnedHero(id, level, Math.Max(native, (level + 9) / 10), 0, null, 0, kit, skills);
        }).ToArray();
    }

    // Equipment + accessories use their own live drop tables. Expose the complete items for audit.
    internal static OwnedEquipment[] Gear(int tier, bool sustain) => Slots.Select((slot, index) =>
    {
        var catalog = Drops.Value;
        var type = catalog.Types.Single(t => t.Id == (slot is "ring" or "necklace" ? "accessory" : "equipment"));
        var stage = catalog.Stages.Single(s => s.TypeId == type.Id && s.Difficulty == tier);
        var set = type.Id == "equipment" ? "speed" : "critical";
        var selection = type.EquipmentSelection!;
        if (!selection.Slots.Any(s => s.Id == slot && s.WeightBp > 0) || !selection.Sets.Any(s => s.Id == set && s.WeightBp > 0))
            throw new InvalidDataException($"Unavailable combination: {stage.Id}/{slot}/{set}");
        var drop = catalog.EquipmentDropTables.Single(t => t.Id == stage.EquipmentDropTableId).Rows
            .Where(row => row.ProbabilityBp > 0).OrderByDescending(row => row.ProbabilityBp).First();
        var main = slot switch
        {
            "weapon" => "attack", "helmet" => "health", "armor" => "defense", "boots" => "speed",
            "necklace" => sustain ? "healthPct" : "critDamageBp",
            "ring" => sustain ? "defensePct" : "attackPct", _ => throw new InvalidDataException(slot)
        };
        return Enhance(drop, slot, set, main, index, sustain);
    }).ToArray();

    private static OwnedEquipment Enhance(DungeonDrop drop, string slot, string set, string main, int index, bool sustain)
    {
        var rules = EquipmentEnhancementCatalog.Rules;
        var profiles = rules.Profiles.Where(p => p.ItemLevel == drop.ItemLevel && p.Grade == drop.Grade &&
            p.Slot == slot && p.Supported).OrderBy(p => p.MainKind, StringComparer.Ordinal).ToArray();
        var profile = profiles.Single(p => p.MainKind == main);
        var quality = EquipmentEnhancementCatalog.Qualities.Single(q => q.Grade == drop.Grade);
        var pool = EquipmentEnhancementEngine.LegalSubstats(slot, main).ToList();
        string[] priority = sustain ? ["healthPct", "speed", "defensePct", "resistanceBp", "health", "effectivenessBp"]
            : ["critChanceBp", "attackPct", "speed", "critDamageBp", "effectivenessBp", "healthPct"];
        // Two role-specific substats, two ordinary legal rolls. Spread upgrades across the available stats.
        var draws = new Queue<int>();
        void AddStat()
        {
            int count = EquipmentEnhancementEngine.LegalSubstats(slot, main).Length - pool.Count;
            int pick = count < 2 ? pool.IndexOf(priority.First(pool.Contains)) : (index + count * 2) % pool.Count;
            draws.Enqueue(pick);
            pool.RemoveAt(pick);
            draws.Enqueue(-1);
        }
        int Draw(int bound)
        {
            int value = draws.Dequeue();
            if (value == -1) return (bound - 1) / 2; // Middle of the configured weighted distribution.
            return value >= 0 && value < bound ? value : throw new InvalidDataException("Invalid equipment draw.");
        }
        draws.Enqueue(profiles.TakeWhile(p => p.MainKind != main).Sum(p => EquipmentEnhancementSource.MainWeight(p.MainKind)));
        for (int i = 0; i < quality.InitialSubstats; i++) AddStat();
        var grant = DungeonEquipFactory.Make(drop.ItemLevel, drop.Grade, slot, set, Draw);
        var item = new OwnedEquipment(slot, grant.TemplateId, slot, set, grant.ItemLevel, 0, grant.Grade,
            grant.MainStat, grant.Substats, null, EnhancementSupported: true);
        var material = rules.Materials.Where(m => m.Slots.Contains(slot)).OrderByDescending(m => m.Experience).First();
        int quantity = checked((int)((profile.XpThresholds[15] + material.Experience - 1) / material.Experience));
        draws.Enqueue(rules.Successes.TakeWhile(s => s.ExperienceMultiplierBp != 10000).Sum(s => s.ProbabilityBp));
        int existing = quality.InitialSubstats, upgrades = 0;
        for (int milestone = 3; milestone <= 15; milestone += 3)
        {
            if (quality.AddMilestones.Contains(milestone)) { AddStat(); existing++; }
            else { draws.Enqueue((index + upgrades++) % existing); draws.Enqueue(-1); }
        }
        var result = EquipmentEnhancementEngine.Calculate(item, [new EquipmentEnhancementMaterial(material.Id, quantity)], Draw).After;
        if (draws.Count != 0 || result.EnhanceLevel != 15 || result.Substats.Count != 4 || result.MainStat.Kind != main)
            throw new InvalidDataException($"Unexpected enhancement result: {slot}/{drop}");
        return result;
    }
}
