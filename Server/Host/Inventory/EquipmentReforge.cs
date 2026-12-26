namespace AstralOath.Server.Inventory;

internal sealed record ReforgePreview(string InstanceId, int MainValue, int[] Values);
internal sealed record ReforgeCatalog(string Kind, int Quantity, int GoldCost, long Available, ReforgePreview[] Previews);

internal static class EquipmentReforge
{
    internal const string Material = "reforge_crystal";
    internal const int Cost = 200;
    internal const int Gold = 350000;
    // 以服务器强化次数为索引，不把初始词条当作一次强化。百分比单位为基点。
    private static readonly int[] Percentage = [100, 300, 400, 500, 700, 800];
    private static readonly int[] CriticalDamage = [100, 200, 300, 400, 600, 700];
    private static readonly int[] Speed = [0, 1, 2, 3, 4, 4];
    private static readonly Dictionary<(int, string, string, string), EquipmentEnhancementProfile> Profiles =
        EquipmentEnhancementCatalog.Rules.Profiles.Where(p => p.ItemLevel is 85 or 90)
            .ToDictionary(p => (p.ItemLevel, p.Grade, p.Slot, p.MainKind));

    /// <summary>kind 是词条键，count 是实际强化次数。返回对应增量，未知词条拒绝处理。</summary>
    internal static int Increment(string kind, int count) => kind switch
    {
        "attack" => 11 * (count + 1),
        "defense" => 9 * (count + 1),
        "health" => 56 * (count + 1),
        "speed" => Speed[count],
        "critChanceBp" => 100 * (count + 1),
        "critDamageBp" => CriticalDamage[count],
        "attackPct" or "healthPct" or "defensePct" or "effectivenessBp" or "resistanceBp" => Percentage[count],
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    /// <summary>item 是装备快照。返回同部位、品质和主属性的 90 级曲线，找不到时返回空。</summary>
    internal static EquipmentEnhancementProfile? Destination(OwnedEquipment item) =>
        Profiles.GetValueOrDefault((90, item.Grade, item.Slot, item.MainStat.Kind));

    /// <summary>item 是当前玩家的装备。返回按原有词条顺序计算的确定性预览。缺少可信历史的旧装备不推测强化次数。</summary>
    internal static ReforgePreview? Preview(OwnedEquipment item)
    {
        if (item.ItemLevel != 85 || item.EnhanceLevel != 15 || !item.EnhancementSupported || item.Substats.Count != 4 ||
            !Profiles.TryGetValue((85, item.Grade, item.Slot, item.MainStat.Kind), out var source) ||
            source.MainValues[15] != item.MainStat.Value || Destination(item) is not { } target)
            return null;
        var quality = EquipmentEnhancementCatalog.Qualities.Single(q => q.Grade == item.Grade);
        var legal = EquipmentEnhancementEngine.LegalSubstats(item.Slot, item.MainStat.Kind).ToHashSet(StringComparer.Ordinal);
        int remaining = 5 - quality.AddMilestones.Length;
        var values = new int[4];
        for (int index = 0; index < values.Length; index++)
        {
            var stat = item.Substats[index];
            if (!legal.Remove(stat.Kind) || stat.EnhancementCount is not { } count || count < 0 || count > remaining ||
                stat.Value <= 0) return null;
            remaining -= count;
            int gain = Increment(stat.Kind, count);
            if (stat.Value > int.MaxValue - gain) return null;
            values[index] = stat.Value + gain;
        }
        return remaining == 0 ? new(item.InstanceId, target.MainValues[15], values) : null;
    }

    /// <summary>items 是装备快照，available 是玩家现有熔晶数。返回本版费用和可重铸实例的逐条报价。</summary>
    internal static ReforgeCatalog Quotes(IReadOnlyList<OwnedEquipment> items, long available) =>
        new(Material, Cost, Gold, available, items.Select(Preview).OfType<ReforgePreview>().ToArray());
}
