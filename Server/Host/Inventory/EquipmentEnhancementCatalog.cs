namespace AstralOath.Server.Inventory;

internal sealed record EquipmentQualityRule(string Grade, int InitialSubstats, int[] AddMilestones);

internal static class EquipmentEnhancementCatalog
{
    // Official STOVE probability notice 7902683: one mutually exclusive result per operation.
    internal static EquipmentEnhancementRules Rules { get; } = new(EquipmentEnhancementSource.RulesVersion,
        EquipmentEnhancementSource.Materials(), EquipmentEnhancementSource.Profiles(),
        EquipmentEnhancementSource.Successes(), EquipmentEnhancementSource.EconomyScope);

    internal static EquipmentQualityRule[] Qualities { get; } = EquipmentEnhancementSource.Qualities();
}
