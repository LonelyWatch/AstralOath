using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Shared.Battle;
using MySqlConnector;

namespace AstralOath.Server.Inventory;

internal sealed record GrowthMaterial(string ItemId, int Quantity);
internal sealed record GrowthCommand(string RequestId, string Action, string? ItemId, int Quantity, string? SkillId,
    GrowthMaterial[]? Materials, string? ExpectedHeroId, string? TargetHeroId, int? ExpectedCost,
    string[]? SourceInstanceIds = null, int? ExpectedImprintRank = null, bool? ImprintSelf = null);
internal sealed record GrowthItem(string ItemId, string Category, string Action, string Name, string Description,
    string Icon, int Rarity, int Quantity, int Value, int Gold, string Subcategory, string TypeLabel);
internal sealed record GrowthBag(GrowthItem[] Items, int Gold, [property: JsonIgnore] int SkyStones);
internal sealed record GrowthLevel(int Level, int Xp);
internal sealed record GrowthPromotion(string ItemId, int Quantity, int Gold);
internal sealed record GrowthSkillStep(int Rank, int Gold, int Mola);
internal sealed record GrowthSkill(string SkillId, int Rank, int MaxRank, int Gold, int Mola, string MaterialId, GrowthSkillStep[] Steps);
internal sealed record GrowthAwakening(int Rank, int AttackFlat, int HealthFlat, int AttackPercentBp, int HealthPercentBp,
    int DefensePercentBp, int SpeedFlat, int CritChanceBp, int CritDamageBp, int EffectivenessBp, int EffectResistanceBp,
    string? SkillId, string Description);
internal sealed record GrowthState(string InstanceId, string HeroId, int Level, int Stars, int Awakenings, int Xp,
    int LevelCap, int[] StarLevelCaps, int Gold, GrowthLevel[] Levels, GrowthPromotion? Promotion, GrowthSkill[] Skills, GrowthItem[] Items,
    GrowthAwakening[] AwakeningSteps, int BaseDualAttackChanceBp,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SpecialtyQuote? Specialty,
    int ImprintRank, bool ImprintUnlocked, bool ImprintSelf, int ImprintSourceGold,
    [property: JsonIgnore] OwnedHero[] ImprintCandidates)
{
    public string[] ImprintSources => Array.ConvertAll(ImprintCandidates, copy => copy.InstanceId);
}

internal sealed partial class InventoryStore
{
    internal Task<GrowthBag> ReadGrowthBag(string player, CancellationToken ct) =>
        InGrowthTransaction(player, (db, tx) => GrowthBagFor(db, tx, player, ct), ct);

    private async Task<T> InGrowthTransaction<T>(string player, Func<MySqlConnection, MySqlTransaction, Task<T>> work, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) throw new EntryProblem(503, "database_unavailable");
        await using var db = new MySqlConnection(connectionString);
        await db.OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await LockInventoryOwner(db, tx, player, ct);
        await EnsureStarters(db, tx, player, ct);
        if (development) await GrantDevelopmentMaterialsOnce(db, tx, player, ct);
        var result = await work(db, tx);
        await tx.CommitAsync(ct);
        return result;
    }

    internal static async Task<GrowthBag> GrowthBagFor(MySqlConnection db, MySqlTransaction tx, string player, CancellationToken ct)
    {
        var balances = await ReadMaterialBalances(db, tx, player, ct);
        using (var wallet = Command(db, tx, """
            SELECT w.bookmarks,w.epic_bookmarks,COALESCE(m.gold_transmit_stones,0),COALESCE(m.galaxy_bookmarks,0),
                COALESCE(m.mystic_medals,0),COALESCE(m.skystones,0)
            FROM summon_wallet w LEFT JOIN summon_wallet_materials m ON w.player_id=m.player_id AND w.realm_id=m.realm_id
            WHERE w.player_id=@player AND w.realm_id=@realm
            """, player))
        await using (var currencies = await wallet.ExecuteReaderAsync(ct))
            if (await currencies.ReadAsync(ct))
            {
                string[] keys = ["bookmarks","epicBookmarks","goldTransmitStones","galaxyBookmarks","mysticMedals","skystones"];
                for (int i = 0; i < keys.Length; i++) balances[keys[i]] = currencies.GetInt32(i);
            }
        var items = new List<GrowthItem>();
        using var query = Command(db, tx, """
            SELECT item_id,category,action_id,display_name,description,icon,rarity,effect_value,gold_cost,subcategory,type_label
            FROM hero_growth_item_config ORDER BY sort_order,item_id;
            """, player);
        await using var reader = await query.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            string id = reader.GetString(0);
            items.Add(new(id, reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4),
                reader.GetString(5), reader.GetInt32(6), balances.GetValueOrDefault(id), reader.GetInt32(7), reader.GetInt32(8),
                reader.GetString(9), reader.GetString(10)));
        }
        return new(items.ToArray(), balances.GetValueOrDefault("gold"), balances.GetValueOrDefault("skystones"));
    }

    // string player、instanceId 是玩家与英雄实例编号。GrowthCommand? request 为空时仅读取，CancellationToken ct 控制取消。
    // 返回 Task<GrowthState>，完成时给出已提交或幂等重放的成长快照。
    internal Task<GrowthState> HeroGrowth(string player, string instanceId, GrowthCommand? request, CancellationToken ct)
    {
        instanceId = CanonicalId(instanceId);
        return InGrowthTransaction(player, async (db, tx) =>
        {
            var state = await ReadHeroGrowth(db, tx, player, instanceId, ct);
            if (request == null) return state;
            string operation = CanonicalId(request.RequestId);
            if (operation == DevelopmentGrantId || request.Materials is { Length: > 3 })
                throw new EntryProblem(400, "invalid_growth_request");
            // 原有转职和养成回执沿用各自的旧指纹，刻印的素材实例、报价和方向全部参与幂等校验。
            bool imprint = request.Action is "imprint" or "imprintUnlock" or "imprintSwitch";
            object payload = imprint ? request : request.Action == "specialty" ? new
            {
                request.RequestId, request.Action, request.ItemId, request.Quantity, request.SkillId, request.Materials,
                request.ExpectedHeroId, request.TargetHeroId, request.ExpectedCost
            } : new
            {
                request.RequestId, request.Action, request.ItemId, request.Quantity, request.SkillId, request.Materials
            };
            byte[] digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { kind = "hero.growth", instanceId, request = payload }));
            if (await BeginOperation(db, tx, player, operation, digest, ct)) return state;
            var after = imprint ? await ApplyImprint(db, tx, player, operation, request, state, ct)
                : request.Action == "specialty" ? await SwitchSpecialty(db, tx, player, operation, request, state, ct)
                : await ApplyGrowth(db, tx, player, operation, request, state, ct);
            await OperationAudit.Record(db, tx, "inventory.hero." + request.Action, "arena_player", player,
                "inventory_hero", instanceId, null, ct, GrowthResult(state, after, request.Action));
            return after;
        }, ct);
    }

    private async Task<GrowthState> ReadHeroGrowth(MySqlConnection db, MySqlTransaction tx, string player, string instance, CancellationToken ct)
    {
        string heroId;
        bool unlocked, imprintUnlocked, imprintSelf;
        int level, stars, xp, awakenings, imprintRank;
        using (var q = Command(db, tx, """
            SELECT h.template_id,h.level,h.stars,COALESCE(g.experience,0),COALESCE(g.awakenings,0),
                   u.instance_id IS NOT NULL,COALESCE(g.imprint_rank,0),
                   COALESCE(g.imprint_unlocked,FALSE),COALESCE(g.imprint_self,FALSE)
            FROM inventory_hero h LEFT JOIN inventory_hero_growth g ON g.instance_id=h.instance_id
            LEFT JOIN inventory_hero_specialty u ON u.instance_id=h.instance_id
            WHERE h.instance_id=@id AND h.player_id=@player AND h.realm_id=@realm;
            """, player))
        {
            q.Parameters.AddWithValue("@id", instance);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct) || !HeroLaunchPolicy.Current.Allows(r.GetString(0)))
                throw new EntryProblem(404, "hero_not_found");
            heroId = r.GetString(0); level = r.GetInt32(1); stars = r.GetInt32(2);
            xp = r.GetInt32(3); awakenings = r.GetInt32(4);
            unlocked = r.GetBoolean(5);
            imprintRank = r.GetInt32(6); imprintUnlocked = r.GetBoolean(7); imprintSelf = r.GetBoolean(8);
        }

        var catalog = heroes?.GrowthCatalog ?? throw new EntryProblem(503, "growth_catalog_unavailable");
        var hero = Array.Find(catalog.heroes, h => h.id == heroId) ?? throw new EntryProblem(503, "growth_catalog_unavailable");
        var preset = catalog.growthPresets.Single(p => p.id == hero.growthPresetId);
        var bag = await GrowthBagFor(db, tx, player, ct);
        var levels = new List<GrowthLevel>();
        using (var q = new MySqlCommand("SELECT level,next_xp FROM hero_growth_level_config WHERE native_stars=@stars ORDER BY level", db, tx))
        {
            q.Parameters.AddWithValue("@stars", preset.nativeStars);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) levels.Add(new(r.GetInt32(0), r.GetInt32(1)));
        }
        GrowthPromotion? promotion = null;
        using (var q = new MySqlCommand("SELECT item_id,quantity,gold_cost FROM hero_growth_promotion_config WHERE from_stars=@stars",db,tx))
        {
            q.Parameters.AddWithValue("@stars", stars);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) promotion = new(r.GetString(0), r.GetInt32(1), r.GetInt32(2));
        }
        var skillIds = catalog.skills.Where(s => s.heroId == heroId && !s.hidden).OrderBy(s => s.slot).Select(s => s.id).ToArray();
        var costs = new List<(string Skill, int Current, GrowthSkillStep Price, string Material)>();
        using (var q = new MySqlCommand("""
            SELECT c.skill_id, COALESCE(s.skill_rank,0), c.step,c.gold_cost,c.mola_count,c.material_id
            FROM hero_growth_skill_cost_config c LEFT JOIN inventory_hero_skill s ON s.instance_id=@instance AND c.skill_id=s.skill_id
            WHERE c.skill_id LIKE @prefix ORDER BY c.skill_id,c.step
            """, db, tx))
        {
            q.Parameters.AddWithValue("@instance", instance); q.Parameters.AddWithValue("@prefix", heroId + ".%");
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                costs.Add((r.GetString(0),r.GetInt32(1), new(r.GetInt32(2),r.GetInt32(3),r.GetInt32(4)),r.GetString(5)));
        }
        var skills = skillIds.Select(id =>
        {
            var rows = costs.Where(c => c.Skill == id).ToArray();
            if (rows.Length == 0) return new GrowthSkill(id,0,0,0,0,"",[]);
            var last = rows[^1];
            if (last.Price.Rank != rows.Length || last.Current > rows.Length ||
                rows.Length > catalog.enhancements.Count(e => e.skillId == id))
                throw new EntryProblem(503,"growth_config_incomplete");
            var next = rows.FirstOrDefault(c => c.Price.Rank == last.Current + 1);
            return new GrowthSkill(id,last.Current,last.Price.Rank,next.Price?.Gold ?? 0,next.Price?.Mola ?? 0,
                next.Material ?? last.Material,rows.Select(c => c.Price).ToArray());
        }).ToArray();
        var steps = new List<GrowthAwakening>();
        var stats = catalog.awakeningSteps.Where(s => s.heroId == heroId).ToDictionary(s => s.rank);
        using (var q = new MySqlCommand("SELECT `rank`,skill_id,description FROM hero_growth_awakening_config WHERE hero_id=@id ORDER BY `rank`",db,tx))
        {
            q.Parameters.AddWithValue("@id", heroId);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var s = stats[r.GetInt32(0)];
                steps.Add(new(s.rank,s.attackFlat,s.healthFlat,s.attackPercentBp,s.healthPercentBp,s.defensePercentBp,
                    s.speedFlat,s.critChanceBp,s.critDamageBp,s.effectivenessBp,s.effectResistanceBp,r.IsDBNull(1)?null:r.GetString(1),r.GetString(2)));
            }
        }
        var caps = new List<int>(6);
        using (var q = new MySqlCommand("SELECT stars,level_cap FROM hero_growth_star_limit_config ORDER BY stars", db, tx))
        await using (var reader = await q.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                int cap = reader.GetInt32(1);
                if (reader.GetInt32(0) != caps.Count + 1 || (caps.Count > 0 && cap < caps[^1]))
                    throw new EntryProblem(503, "growth_config_incomplete");
                caps.Add(cap);
            }
        }
        if (caps.Count != 6 || stars < 1 || stars > caps.Count)
            throw new EntryProblem(503, "growth_config_incomplete");
        var candidates = await QuoteImprint(db, tx, player, instance, catalog, hero, preset.nativeStars,
            imprintRank, imprintUnlocked, bag.Items, ct);
        int sourceGold = preset.nativeStars switch { 3 => 600, 4 => 900, 5 => 1200, _ => 0 };
        return new(instance,heroId,level,stars,awakenings,xp,caps[stars - 1],caps.ToArray(),bag.Gold,levels.ToArray(),
            promotion,skills,bag.Items,steps.ToArray(),BattleSkillResolver.DefaultRandomDualChanceBp,
            QuoteSpecialty(heroId, unlocked, bag.SkyStones), imprintRank, imprintUnlocked, imprintSelf, sourceGold, candidates);
    }
}
