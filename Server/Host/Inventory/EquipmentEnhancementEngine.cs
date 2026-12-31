using AstralOath.Server.Entry;

namespace AstralOath.Server.Inventory;

internal sealed record EquipmentEnhancementStep(int Milestone, string Kind, int Before, int After, bool Added);
internal sealed record EquipmentEnhancementPlan(EquipmentEnhancementResult Result, OwnedEquipment After,
    EquipmentEnhancementMaterial[] Materials, EquipmentEnhancementStep[] Steps);

internal static class EquipmentEnhancementEngine
{
    internal static EquipmentEnhancementPlan Calculate(OwnedEquipment item, EquipmentEnhancementMaterial?[]? materials,
        Func<int, int> random)
    {
        if (item.EnhanceLevel >= 15) throw new EntryProblem(409, "equipment_enhancement_cap");
        var profile = Profile(item);
        var quality = EquipmentEnhancementCatalog.Qualities.FirstOrDefault(rule => rule.Grade == item.Grade);
        if (!item.EnhancementSupported || profile is not { Supported: true } ||
            quality == null || item.Substats.Count != quality.InitialSubstats + quality.AddMilestones.Count(level => level <= item.EnhanceLevel) ||
            item.EnhanceLevel < 0 || item.MainStat.Value != profile.MainValues[item.EnhanceLevel] ||
            item.Xp < profile.XpThresholds[item.EnhanceLevel] || item.Xp >= profile.XpThresholds[item.EnhanceLevel + 1])
            throw new EntryProblem(409, "equipment_profile_unsupported");
        if (materials is not { Length: >= 1 and <= 32 }) throw InvalidMaterial();
        var consumed = new List<EquipmentEnhancementMaterial>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        long experience = 0, gold = 0;
        foreach (var selection in materials)
        {
            var known = EquipmentEnhancementCatalog.Rules.Materials.FirstOrDefault(m => m.Id == selection?.Kind);
            if (selection is not { Quantity: >= 1 and <= 999 } || known == null ||
                !known.Slots.Contains(item.Slot) || !used.Add(known.Id)) throw InvalidMaterial();
            consumed.Add(selection);
            experience += (long)known.Experience * selection.Quantity;
            gold += (long)known.GoldPerUnit * selection.Quantity;
        }
        if (consumed.Sum(m => m.Quantity) > 1000 || gold > int.MaxValue) throw InvalidMaterial();
        int roll = random(10000);
        var success = EquipmentEnhancementCatalog.Rules.Successes.First(tier => (roll -= tier.ProbabilityBp) < 0);
        long granted = experience * success.ExperienceMultiplierBp / 10000;
        // Official 2023-11-09 notice: +15 overflow includes Good/Great Success EXP.
        string powderFamily = item.Slot is "necklace" or "ring" ? "ma_est1j" : "ma_est1e";
        int powderExperience = EquipmentEnhancementCatalog.Rules.Materials.Single(row => row.Id == powderFamily).Experience;
        int returnedPowder = checked((int)(Math.Max(0, granted - (profile.XpThresholds[15] - item.Xp)) / powderExperience));
        string? powderKind = returnedPowder == 0 ? null : powderFamily;
        long afterXp = Math.Min(profile.XpThresholds[15], checked(item.Xp + granted));
        int afterLevel = item.EnhanceLevel;
        while (afterLevel < 15 && afterXp >= profile.XpThresholds[afterLevel + 1]) afterLevel++;
        var substats = item.Substats.ToList();
        var steps = new List<EquipmentEnhancementStep>();
        int[] unlocks = quality.AddMilestones;
        for (int level = item.EnhanceLevel + 1; level <= afterLevel; level++)
        {
            if (level % 3 != 0) continue;
            if (unlocks.Contains(level))
            {
                string[] available = LegalSubstats(item.Slot, item.MainStat.Kind).Except(substats.Select(s => s.Kind)).ToArray();
                string kind = available[random(available.Length)];
                int value = RollValue(item.ItemLevel, item.Grade, kind, random, enhancing: true);
                substats.Add(new(kind, value, 0));
                steps.Add(new(level, kind, 0, value, true));
            }
            else
            {
                int index = random(substats.Count);
                var stat = substats[index];
                int value = checked(stat.Value + RollValue(item.ItemLevel, item.Grade, stat.Kind, random, enhancing: true));
                substats[index] = stat with { Value = value, EnhancementCount = stat.EnhancementCount + 1 };
                steps.Add(new(level, stat.Kind, stat.Value, value, false));
            }
        }
        var after = item with { EnhanceLevel = afterLevel, Xp = afterXp,
            MainStat = item.MainStat with { Value = profile.MainValues[afterLevel] }, Substats = substats };
        var changes = new List<EquipmentEnhancementChange>();
        if (after.MainStat.Value != item.MainStat.Value)
            changes.Add(new(item.MainStat.Kind, item.MainStat.Value, after.MainStat.Value, false));
        foreach (var stat in substats)
        {
            var before = item.Substats.FirstOrDefault(s => s.Kind == stat.Kind);
            if (before == null || before.Value != stat.Value)
                changes.Add(new(stat.Kind, before?.Value ?? 0, stat.Value, before == null));
        }
        var result = new EquipmentEnhancementResult(item.InstanceId, item.EnhanceLevel, afterLevel, item.Xp, afterXp,
            granted, gold, success.Tier, changes.ToArray(), powderKind, returnedPowder);
        return new(result, after, consumed.OrderBy(m => m.Kind, StringComparer.Ordinal).ToArray(), steps.ToArray());
    }

    internal static EquipmentEnhancementProfile? Profile(OwnedEquipment item) =>
        EquipmentEnhancementCatalog.Rules.Profiles.FirstOrDefault(p => p.ItemLevel == item.ItemLevel && p.Grade == item.Grade &&
            p.Slot == item.Slot && p.MainKind == item.MainStat.Kind);

    // Legacy forged items did not retain their initial roll allocation. Only a complete
    // milestone history, or a witnessed unlock followed by complete history, proves a count.
    internal static OwnedEquipment RecoverEnhancementCounts(OwnedEquipment item, IReadOnlyList<EquipmentEnhancementStep> history)
    {
        if (history.Any(step => step.Milestone < 3 || step.Milestone > item.EnhanceLevel || step.Milestone % 3 != 0)) return item;
        var milestones = history.GroupBy(step => step.Milestone).ToDictionary(group => group.Key, group => group.ToArray());
        bool CompleteFrom(int first) => Enumerable.Range(first / 3, item.EnhanceLevel / 3 - first / 3 + 1)
            .All(index => milestones.TryGetValue(index * 3, out var steps) && steps.Length == 1);
        bool complete = history.Count == item.EnhanceLevel / 3 && CompleteFrom(3);
        return item with { Substats = item.Substats.Select(stat =>
        {
            if (stat.EnhancementCount.HasValue) return stat;
            var additions = history.Where(step => step.Kind == stat.Kind && step.Added).ToArray();
            bool witnessedUnlock = additions.Length == 1 && additions[0].Milestone <= item.EnhanceLevel &&
                CompleteFrom(additions[0].Milestone);
            return complete || witnessedUnlock
                ? stat with { EnhancementCount = history.Count(step => step.Kind == stat.Kind && !step.Added) }
                : stat;
        }).ToArray() };
    }

    internal static string[] LegalSubstats(string slot, string mainKind)
    {
        string[] all = ["attack", "health", "defense", "speed", "attackPct", "healthPct", "defensePct",
            "critChanceBp", "critDamageBp", "effectivenessBp", "resistanceBp"];
        string[] excluded = slot switch
        {
            "weapon" => ["attack", "defense", "defensePct"],
            "armor" => ["defense", "attack", "attackPct"], "helmet" => ["health"], _ => []
        };
        return all.Except(excluded).Where(k => k != mainKind).ToArray();
    }

    private static readonly EquipmentEnhancementRoll[] Rolls = EquipmentEnhancementSource.Rolls();
    internal static EquipmentEnhancementRoll[] Distribution(int level, string grade, string kind)
    {
        string family = kind switch
        {
            "attack" or "health" or "defense" or "speed" => kind,
            "critChanceBp" => "crit_chance_percent", "critDamageBp" => "crit_damage_percent", _ => "percent"
        };
        return Rolls.Where(r => r.ItemLevel == level && r.Grade == grade && r.Family == family).ToArray();
    }

    internal static int RollValue(int level, string grade, string kind, Func<int, int> random,
        int minimumPercentOfMax = 0, bool enhancing = false)
    {
        var choices = Distribution(level, grade, kind);
        if (minimumPercentOfMax is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(minimumPercentOfMax));
        if (minimumPercentOfMax > 0)
        {
            // Round down to a legal tier before converting percent stats to basis points.
            int threshold = choices.Max(c => c.Value) * minimumPercentOfMax / 100;
            int floor = choices.Where(c => c.Value <= threshold).Select(c => c.Value)
                .DefaultIfEmpty(choices.Min(c => c.Value)).Max();
            choices = choices.Where(c => c.Value >= floor).ToArray();
        }
        // 仅强化时调整副属性取值。初始掉落和单档取值保留原权重与随机上界。
        int min = enhancing ? choices.Min(c => c.Value) : 0;
        int max = enhancing ? choices.Max(c => c.Value) : 0;
        // 按原权重乘相对系数：最低档 8，其余不高于中点的档位 10，高于中点 11。
        // 按新总权重只抽取一次，保留速度等稀有高档的原始权重差异。
        int Weight(EquipmentEnhancementRoll row) => min == max ? row.Weight :
            checked(row.Weight * (row.Value == min ? 8 : row.Value * 2 > min + max ? 11 : 10));
        int number = random(choices.Sum(Weight));
        foreach (var choice in choices)
        {
            number -= Weight(choice);
            if (number < 0) return choice.Value * (kind is "attack" or "health" or "defense" or "speed" ? 1 : 100);
        }
        throw new InvalidDataException("Invalid enhancement probability distribution.");
    }

    private static EntryProblem InvalidMaterial() => new(400, "invalid_equipment_material");
}
