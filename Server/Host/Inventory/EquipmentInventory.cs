using System.Text.Json;
using System.Text.Json.Serialization;

namespace AstralOath.Server.Inventory;

internal sealed record EquipmentInventory(int Capacity, int Used, long Version, IReadOnlyList<OwnedEquipment> Items,
    EquipmentEnhancementBalances? Materials = null);
internal sealed record OwnedEquipment(string InstanceId, string TemplateId, string Slot, string SetId, int ItemLevel,
    int EnhanceLevel, string Grade, OwnedEquipmentStat MainStat, IReadOnlyList<OwnedEquipmentStat> Substats, string? EquippedHeroId,
    long Xp = 0, bool EnhancementSupported = false, string? EnhancementBlockReason = null, bool Locked = false)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DisplayName { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DisplayDescription { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DisplayIcon { get; init; }
    public int SaleGold => QuoteSale(ItemLevel, Grade, Slot, Xp).Gold;
    public int SalePowder => QuoteSale(ItemLevel, Grade, Slot, Xp).Powder;
    public string SalePowderKind => QuoteSale(ItemLevel, Grade, Slot, Xp).Kind;

    /// <summary>统一背包报价和实际回收。level 为装备等级，grade 为品质，slot 为部位，xp 为累计强化经验。
    /// 返回 (int Gold, int Powder, string Kind)，依次是金币数、粉末数和粉末材料键。无有效报价时禁止出售。</summary>
    internal static (int Gold, int Powder, string Kind) QuoteSale(int level, string grade, string slot, long xp)
    {
        int price = level switch
        {
            < 1 or > 100 => 0,
            <= 14 => 370 + (level - 1) * 10,
            <= 28 => 700 + (level - 15) * 10,
            <= 42 => 1030 + (level - 29) * 15,
            <= 57 => 1425 + (level - 43) * 20,
            <= 72 => 2205 + (level - 58) * 30,
            <= 85 => 4625 + (level - 73) * 40,
            _ => 7105 + (level - 86) * 200
        };
        int twiceRate = grade switch { "normal" => 2, "good" => 3, "rare" => 4, "heroic" => 6, "epic" => 10, _ => 0 };
        // 公告仅给出等级与累计经验两个因素。项目以 85 级传说 +0 的 5 份、+15 的 396 份为锚点估算。
        if (price == 0 || twiceRate == 0 || xp is < 0 or > int.MaxValue) return (0, 0, "");
        int powder = (239 + level * 6) * 7 / 1000 + (int)(xp * 391 / 82032);
        return (price * twiceRate / 2, powder, slot is "necklace" or "ring" ? "ma_est1j" : "ma_est1e");
    }
}
internal sealed record OwnedEquipmentStat(string Kind, int Value,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? EnhancementCount = null)
{
    public bool EnhancementCountKnown => EnhancementCount.HasValue;
}
internal sealed record EquipmentGrant(string TemplateId, string Slot, string SetId, int ItemLevel, int EnhanceLevel,
    string Grade, OwnedEquipmentStat MainStat, OwnedEquipmentStat[] Substats, string? EnhancementProfileId = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DisplayName { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DisplayDescription { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DisplayIcon { get; init; }
}
internal sealed record EquipmentMutation(string? RequestId, string? Action, string? InstanceId,
    string? HeroInstanceId, string? Slot, long? ExpectedVersion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EquipmentChange[]? Changes = null);
internal sealed record EquipmentChange(string? Slot, string? InstanceId);
internal sealed record EquipmentLockDelta(string LockAction, string InstanceId, string RequestId, long BaseVersion, long Version);

internal sealed record EquipmentEnhancementBalances(long Gold, EquipmentEnhancementBalance[] Items, ReforgeCatalog? Reforge = null);
internal sealed record EquipmentEnhancementBalance(string Kind, long Quantity);
internal sealed record EquipmentEnhancementRequest(string? RequestId, long? ExpectedVersion,
    EquipmentEnhancementMaterial?[]? Materials);
internal sealed record EquipmentEnhancementMaterial(string? Kind, int Quantity);
internal sealed record EquipmentEnhancementReceipt(EquipmentInventory Inventory, EquipmentEnhancementResult Result);
internal sealed record EquipmentEnhancementResult(string InstanceId, int BeforeLevel, int AfterLevel, long BeforeXp,
    long AfterXp, long GrantedXp, long ConsumedGold, string SuccessTier, EquipmentEnhancementChange[] Changes,
    string? ReturnedPowderKind = null, int ReturnedPowderQuantity = 0);
internal sealed record EquipmentEnhancementChange(string Kind, int Before, int After, bool Added);
internal sealed record EquipmentEnhancementRules(string RulesVersion, EquipmentEnhancementMaterialRule[] Materials,
    EquipmentEnhancementProfile[] Profiles, EquipmentEnhancementSuccess[] Successes,
    string EconomyScope = "recorded-economy-v1");
internal sealed record EquipmentEnhancementMaterialRule(string Id, string[] Slots, int Experience, int GoldPerUnit);
internal sealed record EquipmentEnhancementProfile(string Id, int ItemLevel, string Grade, string Slot, string MainKind,
    int[] MainValues, long[] XpThresholds, bool Supported, string? BlockReason);
internal sealed record EquipmentEnhancementSuccess(string Tier, int ProbabilityBp, int ExperienceMultiplierBp);
internal sealed record EquipmentEnhancementRoll(int ItemLevel, string Grade, string Family, int Value, int Weight);

internal sealed record TrainingEquipment(string TemplateId, string Slot, string SetId, OwnedEquipmentStat MainStat,
    OwnedEquipmentStat[] Substats)
{
    internal EquipmentGrant ToGrant() =>
        new(TemplateId, Slot, SetId, 15, 0, Substats.Length == 0 ? "normal" : "good", MainStat, Substats);

    internal static IReadOnlyList<TrainingEquipment> Read()
    {
        using var resource = typeof(TrainingEquipment).Assembly.GetManifestResourceStream("AstralOath.TrainingEquipment")
            ?? throw new InvalidDataException("The training equipment resource is missing.");
        return JsonSerializer.Deserialize<TrainingEquipment[]>(resource, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("The training equipment resource is empty.");
    }
}
