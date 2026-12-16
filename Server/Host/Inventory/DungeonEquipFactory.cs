using System.Collections.Frozen;
using AstralOath.Server.Entry;

namespace AstralOath.Server.Inventory;

internal static class DungeonEquipFactory
{
    private static readonly FrozenSet<string> Sets = EquipmentEnhancementSource.AllowedSets().ToFrozenSet(StringComparer.Ordinal);
    // Sets affect neither legal main stats nor their order. Index the immutable source once for stage preflight and draws.
    private static readonly FrozenDictionary<(int Level, string Grade, string Slot), EquipmentEnhancementProfile[]> Profiles =
        EquipmentEnhancementCatalog.Rules.Profiles
            .Where(p => p.Supported && EquipmentEnhancementCatalog.Qualities.Any(q => q.Grade == p.Grade))
            .GroupBy(p => (p.ItemLevel, p.Grade, p.Slot))
            .ToFrozenDictionary(g => g.Key, g => g.OrderBy(p => p.MainKind, StringComparer.Ordinal).ToArray());

    internal static bool CanGenerate(int itemLevel, string grade, string slot, string setId) =>
        Sets.Contains(setId) && Profiles.ContainsKey((itemLevel, grade, slot));

    internal static EquipmentGrant Make(int itemLevel, string grade, string slot, string setId, Func<int, int> random)
    {
        if (!CanGenerate(itemLevel,grade,slot,setId)) throw new EntryProblem(409,"dungeon_equipment_unsupported");
        ArgumentNullException.ThrowIfNull(random);
        int Draw(int bound)
        {
            int value=random(bound);
            if (value<0 || value>=bound) throw new InvalidDataException("Equipment random result outside requested range.");
            return value;
        }
        var profiles=Profiles[(itemLevel, grade, slot)];
        int selection=Draw(profiles.Sum(profile=>EquipmentEnhancementSource.MainWeight(profile.MainKind)));
        var chosen=profiles.First(profile=>(selection-=EquipmentEnhancementSource.MainWeight(profile.MainKind))<0);
        var quality=EquipmentEnhancementCatalog.Qualities.Single(rule=>rule.Grade==grade);
        var pool=EquipmentEnhancementEngine.LegalSubstats(slot,chosen.MainKind).ToList();
        var substats=new List<OwnedEquipmentStat>();
        for(int index=0;index<quality.InitialSubstats;index++)
        {
            int selected=Draw(pool.Count); string kind=pool[selected]; pool.RemoveAt(selected);
            // Original initial-roll weights are unrecovered; reuse the explicitly
            // configured increment distribution rather than guessing a new range.
            int value=EquipmentEnhancementEngine.RollValue(itemLevel,grade,kind,Draw);
            substats.Add(new(kind,value,0));
        }
        return new("dungeon_"+itemLevel+"_"+grade+"_"+slot+"_"+setId,slot,setId,itemLevel,0,grade,
            new(chosen.MainKind,chosen.MainValues[0]),substats.ToArray(),chosen.Id);
    }
}
