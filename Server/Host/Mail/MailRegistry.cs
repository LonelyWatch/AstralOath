using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Inventory;
using AstralOath.Server.Shop;
using AstralOath.Server.Summon;
using MySqlConnector;

namespace AstralOath.Server.Mail;

// 仅用于操作员命令。不改变开发菜单的目录，也不在玩家读取旧邮件时重新解析当前模板。
internal sealed partial class MailCatalog
{
    /// <summary>从运营请求所属的 MySqlConnection db、MySqlTransaction tx 读取登记的背包物品，CancellationToken ct 控制取消。
    /// 返回 Task&lt;Dictionary&gt;，按种类、业务键保存可直接冻结的单份奖励，服务端覆盖所有实例属性。</summary>
    internal async Task<Dictionary<(string Kind, string Key), MailReward>> Registered(
        MySqlConnection db, MySqlTransaction tx, CancellationToken ct)
    {
        var items = new Dictionary<(string Kind, string Key), MailReward>();
        // MailReward entry 为单个已核准的注册项。返回 void，已配置的同一奖励优先沿用原展示信息。
        void Add(MailReward entry)
        {
            if (!PresentationId(entry.Key) || !PresentationId(entry.Icon) || string.IsNullOrWhiteSpace(entry.Name) ||
                entry.Name.Length > 120 || entry.Name.Any(char.IsControl))
                throw new InvalidDataException("Invalid mail item presentation.");
            items.TryAdd((entry.Kind, entry.Key), entry);
        }

        foreach (var row in config.Resources.Where(x => CanIssue(x.Kind, x.Key)))
            Add(FreezeAttachment(new(row.Kind, row.Key, 1), new HashSet<string>(), 0));
        Add(new("currency","flags",1,"挑战旗帜","token_pvpkey",[]));
        Add(new("currency","conquest",1,"征服点数","token_pvpgold",[]));
        var reserved = items.Values.Where(x => x.Kind is "currency" or "energy").Select(x => x.Key).ToHashSet();
        using var command = new MySqlCommand("""
            SELECT item_id,display_name,icon FROM hero_growth_item_config ORDER BY sort_order,item_id
            """, db, tx);
        await using (var rows = await command.ExecuteReaderAsync(ct))
        {
            while (await rows.ReadAsync(ct))
            {
                var key = rows.GetString(0);
                if (!reserved.Contains(key))
                    Add(new("material",key,1,rows.GetString(1),rows.GetString(2),[]));
            }
        }
        foreach (var row in EquipmentEnhancementCatalog.Rules.Materials)
            Add(EnhancementItem(row.Id));
        using var names = JsonDocument.Parse(SummonCatalog.ReadResource("AstralOath.HeroRelease"));
        foreach (var hero in names.RootElement.GetProperty("heroes").EnumerateArray())
        {
            var key = hero.GetProperty("id").GetString()!;
            if (HeroLaunchPolicy.Current.Allows(key) && rewards.HeroGrades.TryGetValue(key, out int stars))
                Add(new("hero",key,1,hero.GetProperty("nameZh").GetString()!,key+"_s",[],Stars: stars));
        }
        foreach (var relic in rewards.Artifacts.Templates)
            Add(new("artifact",relic.Id,1,relic.Name,relic.Icon,[],Stars: relic.Stars));
        foreach (var key in InventoryStore.DevelopmentEquipmentIds)
        {
            var gear = InventoryStore.GetTrainingGrant(key);
            string set = gear.SetId switch { "speed" => "速度", "critical" => "暴击", _ => gear.SetId };
            Add(new("equipment",key,1,"训练用"+set+SlotName(gear.Slot),gear.Slot,[],Equipment: gear));
        }
        foreach (var offer in ShopCatalog.Arena)
            if (offer.Equipment is { } gear)
                Add(new("equipment",gear.TemplateId,1,offer.Name,offer.Icon,[],Equipment: gear));
        return items;
    }

    /// <summary>string slot 为装备表部位。返回 string 中文标签，未知部位保留原键。</summary>
    private static string SlotName(string slot) => slot switch
    {
        "weapon" => "武器", "helmet" => "头盔", "armor" => "铠甲", "boots" => "鞋子",
        "necklace" => "项链", "ring" => "戒指", _ => slot
    };

    /// <summary>string id 为强化材料表已登记的物品键。返回 MailReward，按适用部位和档位对应强化页的名称与图标。</summary>
    private static MailReward EnhancementItem(string id)
    {
        string slot = id[^1] switch
        {
            'w' => "weapon", 'h' => "helmet", 'a' => "armor", 'b' => "boots", 'n' => "necklace",
            'r' => "ring", 'j' => "饰品", 'e' => "装备", _ => throw new InvalidDataException(id)
        };
        string family = slot is "necklace" or "ring" or "饰品" ? "acce" : "equip";
        int grade = "1246".IndexOf(id[^2]);
        string prefix = grade switch
        {
            0 => "", 1 => "下级", 2 => "上级", 3 => "传说", _ => throw new InvalidDataException(id)
        };
        return new("material", id, 1, prefix + SlotName(slot) + (grade == 0 ? "强化粉末" : "强化石"),
            $"icon_eq_stone_{family}_{grade}", []);
    }

    /// <summary>参数 registry 为按种类和物品键索引的只读奖励目录。返回 object，提供固定附件、模板和定制装备的合法参数。</summary>
    internal object OperatorView(IReadOnlyDictionary<(string Kind,string Key), MailReward> registry) => new
    {
        realmId = EntryEndpoints.RealmId, config.LetterTypes, config.Senders, templates = availableTemplates,
        resources = registry.Values.Select(x => new { x.Kind, x.Key,
            Name = x.Kind == "material" && x.Key.StartsWith("ma_est",StringComparison.Ordinal) && x.Key[^1] is not ('e' or 'j')
                ? x.Name + "（部位专用，当前强化页未展示）" : x.Name,
            maxQuantity = IsInstance(x.Kind) ? 10 : 1_000_000 })
            .Concat(availableBundles.Select(x => new { Kind = "bundle", Key = x.Id, x.Name, maxQuantity = 1_000_000 }))
            .Append(new { Kind = "equipment", Key = "custom", Name = "定制装备", maxQuantity = 10 }),
        equipmentRules = EquipmentChoices.Directory
    };
}

internal sealed partial class MailStore
{
    /// <summary>CancellationToken ct 控制数据库访问和取消。返回 Task&lt;object&gt;，只读地构建本服管理页当前可投递目录。</summary>
    internal async Task<object> OperatorCatalog(CancellationToken ct)
    {
        await using var db = await Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var view = catalog.OperatorView(await catalog.Registered(db, tx, ct));
        await tx.CommitAsync(ct);
        return view;
    }
}
