using System.Globalization;
using AstralOath.Server.Inventory;

namespace AstralOath.Server.Shop;

internal static class ShopCatalog
{
    internal static IReadOnlyList<CommerceItem> Arena => CommerceCatalog.Get("arena").Items;

    internal static OwnedEquipment? Preview(EquipmentGrant? gear)
    {
        if (gear is null) return null;
        // ValidArenaOffer requires a supported +0 profile. Only a purchase allocates an instance ID.
        return new("", gear.TemplateId, gear.Slot, gear.SetId, gear.ItemLevel, gear.EnhanceLevel, gear.Grade,
            gear.MainStat, gear.Substats, null, EnhancementSupported: true);
    }

    internal static bool ValidArenaOffer(CommerceItem item)
    {
        if (item.Payment != "exchange" || item.Currency != "conquest_point") return false;
        if (item.Equipment is not { } gear)
            return item.Period is "none" or "week" or "day" && item.ListPrice == 0;
        if (item.Period != "once" || item.Limit != 1 || item.Quantity != 1 || item.BonusQuantity != 0 ||
            item.ExtraRewards is { Length: > 0 } || item.ListPrice != item.Price ||
            gear.TemplateId != item.Material || gear.ItemLevel != 88 || gear.Grade != "epic" ||
            gear.SetId != "speed" || gear.EnhanceLevel != 0 || gear.MainStat is not { EnhancementCount: null } ||
            gear.Substats is not { Length: 4 } || gear.Substats.Any(s => s is not { Value: > 0, EnhancementCount: 0 }) ||
            gear.Substats.Select(s => s.Kind).Distinct().Count() != 4)
            return false;
        var profile = EquipmentEnhancementCatalog.Rules.Profiles.SingleOrDefault(p => p.Id == gear.EnhancementProfileId);
        return profile is { Supported: true } && profile.Slot == gear.Slot && profile.ItemLevel == gear.ItemLevel &&
            profile.Grade == gear.Grade && profile.MainKind == gear.MainStat.Kind && profile.MainValues[0] == gear.MainStat.Value &&
            gear.Substats.All(s => EquipmentEnhancementEngine.LegalSubstats(gear.Slot, gear.MainStat.Kind).Contains(s.Kind));
    }

    internal static string PeriodKey(string period, DateTimeOffset instant)
    {
        var date = instant.ToOffset(TimeSpan.FromHours(8)).Date;
        if (period == "month") return date.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        if (period == "week") date = date.AddDays(-((int)date.DayOfWeek + 6) % 7);
        return period is "day" or "week" ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "all";
    }
}
