using AstralOath.Server.Entry;
using AstralOath.Shared.Battle;
using MySqlConnector;

namespace AstralOath.Server.Inventory;

internal sealed partial class InventoryStore
{
    private const string FocusShard = "potentialShard";

    // 从战斗目录的稳定角色键识别同名月光、转职和限定形态，不按显示名模糊匹配。
    // 魔神的暗影独立刻印，不和玫勒赛德丝共享素材。
    private static string ImprintFamily(BattleCatalogData.HeroRow hero)
    {
        if (hero.id == "c5004") return hero.id;
        foreach (string suffix in new[] { "_m.name", "_c.name", "_a01.name" })
            if (hero.nameKey.EndsWith(suffix, StringComparison.Ordinal))
                return hero.nameKey[..^suffix.Length] + ".name";
        return hero.nameKey;
    }

    // 根据本次请求的角色和原始星级生成可用素材与单价，普通背包不暴露通用使用入口。
    private static async Task<OwnedHero[]> QuoteImprint(MySqlConnection db, MySqlTransaction tx, string player,
        string instance, BattleCatalogData catalog, BattleCatalogData.HeroRow hero, int nativeStars,
        int rank, bool unlocked, GrowthItem[] items, CancellationToken ct)
    {
        int maximum = HeroImprints.MaxRank(hero.id);
        if (maximum == 0) return [];
        string family = ImprintFamily(hero);
        string? material = hero.id switch
        {
            "c1001" or "c5001" => "imprintIlyos",
            "c1005" or "c2005" => "imprintWorld",
            _ when nativeStars == 5 => "imprintSlate",
            _ => null
        };
        for (int i = 0; i < items.Length; ++i)
        {
            if (items[i].ItemId == FocusShard && !unlocked && rank > 0)
                items[i] = items[i] with { Action = "imprintUnlock" };
            if (items[i].ItemId == material && rank < maximum)
                items[i] = items[i] with { Action = "imprint" };
        }
        if (rank >= maximum) return [];

        string[] group = catalog.heroes.Where(row => ImprintFamily(row) == family).Select(row => row.id).ToArray();
        var copies = await ReadRoster(db, tx, player, ct, imprintGroup: group);
        return copies.Where(copy => copy.InstanceId != instance && copy.CanTransfer && copy.ImprintRank == 0 &&
            copy.Awakenings == 0 && copy.SkillPlus == 0).ToArray();
    }

    // 在持有账号锁的成长事务内复核所见角色、档位和总价，操作回执与背包扣款一并提交。
    private async Task<GrowthState> ApplyImprint(MySqlConnection db, MySqlTransaction tx, string player,
        string operation, GrowthCommand request, GrowthState state, CancellationToken ct)
    {
        int rank = state.ImprintRank, maximum = HeroImprints.MaxRank(state.HeroId);
        bool unlocked = state.ImprintUnlocked, self = state.ImprintSelf;
        if (maximum == 0 || request.ExpectedHeroId != state.HeroId || request.ExpectedImprintRank != rank)
            throw new EntryProblem(409, "imprint_quote_changed");
        string[] ids = request.SourceInstanceIds ?? [];
        if (request.Materials is { Length: > 0 } || ids.Length > 7 || request.Quantity is < 0 or > 7)
            throw new EntryProblem(400, "invalid_imprint_materials");

        if (request.Action == "imprint")
        {
            bool usingHeroes = ids.Length != 0;
            if (usingHeroes ? !string.IsNullOrEmpty(request.ItemId) || request.Quantity != 0 :
                string.IsNullOrEmpty(request.ItemId) || request.Quantity == 0)
                throw new EntryProblem(400, "invalid_imprint_materials");
            int amount = usingHeroes ? ids.Length : request.Quantity;
            if (rank + amount > maximum) throw new EntryProblem(409, "imprint_rank_cap");
            var item = usingHeroes ? null : Array.Find(state.Items, i => i.ItemId == request.ItemId && i.Action == "imprint");
            if (!usingHeroes && item == null) throw new EntryProblem(409, "imprint_material_invalid");
            long cost = (long)(item?.Gold ?? state.ImprintSourceGold) * amount;
            if (cost <= 0 || request.ExpectedCost != cost) throw new EntryProblem(409, "imprint_quote_changed");
            if (state.Gold < cost || item != null && item.Quantity < amount)
                throw new EntryProblem(409, "growth_material_insufficient");

            if (usingHeroes)
            {
                var wanted = ids.Select(CanonicalId).ToHashSet(StringComparer.Ordinal);
                if (wanted.Count != ids.Length || wanted.Contains(state.InstanceId))
                    throw new EntryProblem(400, "invalid_imprint_materials");
                var consumed = state.ImprintCandidates.Where(copy => wanted.Contains(copy.InstanceId)).ToArray();
                if (consumed.Length != wanted.Count) throw new EntryProblem(409, "imprint_source_blocked");
                foreach (var flowers in consumed.GroupBy(copy => copy.TransferFlower))
                {
                    var held = Array.Find(state.Items, i => i.ItemId == flowers.Key)?.Quantity ?? 0;
                    if ((long)held + flowers.Sum(copy => copy.TransferFlowers) > int.MaxValue)
                        throw new EntryProblem(409, "resource_overflow");
                }
                await ConsumeHeroCopies(db, tx, player, operation, consumed, ct, imprint: true);
            }
            else await PostMaterial(db, tx, player, operation, item!.ItemId, -amount, ct);
            await PostMaterial(db, tx, player, operation, "gold", -(int)cost, ct);
            rank += amount;
        }
        else
        {
            bool unlock = request.Action == "imprintUnlock";
            if (ids.Length != 0 || request.ExpectedCost is not (null or 0) ||
                (!string.IsNullOrEmpty(request.ItemId) && (!unlock || request.ItemId != FocusShard)) ||
                request.Quantity > (unlock ? 1 : 0))
                throw new EntryProblem(400, "invalid_imprint_materials");
            if (rank == 0 || (unlock ? unlocked : !unlocked) || !unlock && request.ImprintSelf == null)
                throw new EntryProblem(409, "imprint_quote_changed");
            if (unlock)
            {
                if (!state.Items.Any(i => i.ItemId == FocusShard && i.Quantity > 0))
                    throw new EntryProblem(409, "growth_material_insufficient");
                await PostMaterial(db, tx, player, operation, FocusShard, -1, ct);
                unlocked = true;
            }
            self = unlock || request.ImprintSelf == true;
        }
        await RunArtifactSql(db, tx, player, """
            INSERT INTO inventory_hero_growth(instance_id,imprint_rank,imprint_unlocked,imprint_self)
            VALUES(@instance,@rank,@unlocked,@self)
            ON DUPLICATE KEY UPDATE imprint_rank=@rank,imprint_unlocked=@unlocked,imprint_self=@self;
            """, ct, ("@instance", state.InstanceId), ("@rank", rank), ("@unlocked", unlocked), ("@self", self));
        return await ReadHeroGrowth(db, tx, player, state.InstanceId, ct);
    }
}
