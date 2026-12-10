using AstralOath.Server.Entry;

namespace AstralOath.Server.Inventory;

internal static class DungeonEquipFactory
{
    private static readonly string[] Sets = EquipmentEnhancementSource.AllowedSets();

    internal static bool CanGenerate(int itemLevel, string grade, string slot, string setId) =>
        Sets.Contains(setId) && EquipmentEnhancementCatalog.Qualities.Any(rule => rule.Grade == grade) &&
        EquipmentEnhancementCatalog.Rules.Profiles.Any(profile => profile.Supported && profile.ItemLevel == itemLevel &&
            profile.Grade == grade && profile.Slot == slot);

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
        var profiles=EquipmentEnhancementCatalog.Rules.Profiles.Where(profile=>profile.Supported &&
            profile.ItemLevel==itemLevel && profile.Grade==grade && profile.Slot==slot)
            .OrderBy(profile=>profile.MainKind,StringComparer.Ordinal).ToArray();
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
