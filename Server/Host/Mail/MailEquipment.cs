using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Server.Inventory;

namespace AstralOath.Server.Mail;

internal sealed partial class MailCatalog
{
    // 仅在读取管理目录或实际定制装备时初始化。前端选项和服务端校验共享同一份强化、重铸及美术登记。
    private static class EquipmentChoices
    {
        internal sealed record Roll(int ItemLevel, string Grade, string Kind, int[] Values, int[] Reforge);
        internal static readonly string[] Sets = EquipmentEnhancementSource.AllowedSets();
        internal static readonly EquipmentEnhancementProfile[] Profiles = EquipmentEnhancementCatalog.Rules.Profiles
            .Where(p => p.Supported && EquipmentEnhancementSource.IsDungeonLevel(p.ItemLevel) ||
                p.ItemLevel == 90 && EquipmentEnhancementCatalog.Rules.Profiles.Any(source => source.ItemLevel == 85 &&
                    source.Supported && source.Grade == p.Grade && source.Slot == p.Slot && source.MainKind == p.MainKind))
            .ToArray();
        internal static readonly FrozenDictionary<(int Level,string Grade,string Slot,string Main),EquipmentEnhancementProfile> ByKey =
            Profiles.ToFrozenDictionary(p => (p.ItemLevel,p.Grade,p.Slot,p.MainKind));
        private static readonly string[] Slots = Profiles.Select(p => p.Slot).Distinct().ToArray();
        internal static readonly FrozenSet<(string Slot,string Icon)> Icons = ReadIcons();
        internal static readonly FrozenDictionary<(int Level,string Grade,string Kind),Roll> Rolls = Profiles
            .Select(p => (p.ItemLevel,p.Grade)).Distinct()
            .SelectMany(key => EquipmentEnhancementEngine.LegalSubstats("", "")
                .Select(kind => RollFor(key.ItemLevel,key.Grade,kind)))
            .ToFrozenDictionary(r => (r.ItemLevel,r.Grade,r.Kind));
        internal static readonly object Directory = new
        {
            sets = Sets,
            grades = EquipmentEnhancementCatalog.Qualities,
            slots = Slots.Select(slot => new { slot, subKinds = EquipmentEnhancementEngine.LegalSubstats(slot,"") }).ToArray(),
            profiles = Profiles.Select(p => new
            {
                p.ItemLevel, p.Slot, p.Grade, p.MainKind, p.MainValues, minEnhance = p.ItemLevel == 90 ? 15 : 0, maxEnhance = 15
            }).ToArray(),
            rolls = Rolls.Values.OrderBy(r => r.ItemLevel).ThenBy(r => r.Grade,StringComparer.Ordinal)
                .ThenBy(r => r.Kind,StringComparer.Ordinal).ToArray(),
            icons = Icons.OrderBy(k => k.Slot,StringComparer.Ordinal).ThenBy(k => k.Icon,StringComparer.Ordinal)
                .Select(k => new { k.Slot, k.Icon }).ToArray()
        };

        /// <summary>无参数，返回 FrozenSet&lt;(string Slot,string Icon)&gt;。从客户端装备卡目录提取合法的部位和精灵键。</summary>
        private static FrozenSet<(string Slot,string Icon)> ReadIcons()
        {
            using var input = typeof(MailCatalog).Assembly.GetManifestResourceStream("AstralOath.MailGearArt")
                ?? throw new InvalidDataException("Missing equipment art catalog.");
            using var json = JsonDocument.Parse(input);
            var art = json.RootElement;
            if (art.GetProperty("schema").GetInt32() != 1) throw new InvalidDataException("Unsupported equipment art catalog.");
            var keys = new HashSet<(string Slot,string Icon)>();
            foreach (var group in art.GetProperty("groups").EnumerateArray())
                foreach (string slot in Slots)
                    keys.Add((slot,group.GetProperty("slots").GetProperty(slot).GetString()!));
            foreach (var row in art.GetProperty("templates").EnumerateArray().Concat(art.GetProperty("overrides").EnumerateArray()))
                if (row.TryGetProperty("icon",out var icon))
                    keys.Add((row.GetProperty("slot").GetString()!,icon.GetString()!));
            if (keys.Count == 0 || keys.Any(k => !Slots.Contains(k.Slot) || !PresentationId(k.Icon)))
                throw new InvalidDataException("Invalid equipment art catalog.");
            return keys.ToFrozenSet();
        }

        /// <summary>int level 为成品等级，string grade 为品质，string kind 为副属性键。
        /// 返回 Roll，单次取值按实际存储单位列出，90 级另附从 85 级重铸的增量。</summary>
        private static Roll RollFor(int level, string grade, string kind)
        {
            int unit = kind is "attack" or "health" or "defense" or "speed" ? 1 : 100;
            var values = EquipmentEnhancementEngine.Distribution(level == 90 ? 85 : level,grade,kind)
                .Where(r => r.Weight > 0).Select(r => r.Value * unit).Distinct().Order().ToArray();
            if (values.Length == 0) throw new InvalidDataException("Missing equipment roll values.");
            return new(level,grade,kind,values,level == 90
                ? Enumerable.Range(0,6).Select(count => EquipmentReforge.Increment(kind,count)).ToArray() : []);
        }

        /// <summary>Roll roll 为合法取值，int count 为强化次数，int value 为成品数值。
        /// 返回 bool，检查扣除重铸增量后能否由一次初始值及指定次数的实际强化组成。</summary>
        internal static bool Reachable(Roll roll, int count, int value)
        {
            if (value <= 0) return false;
            int target = value - (roll.Reforge.Length == 0 ? 0 : roll.Reforge[count]);
            int[] values = roll.Values;
            int min = values[0] * (count + 1);
            if (target < min || target > values[^1] * (count + 1)) return false;
            if (values.Length == 1) return true;
            // 连续等差档位可直接判断。若后续配表有缺档，精确计算可达和，不能只验上下界。
            int step = values[1] - values[0];
            if (values[^1] - values[0] == step * (values.Length - 1) &&
                values.All(v => (v - values[0]) % step == 0))
                return (target - min) % step == 0;
            HashSet<int> sums = [0];
            for (int n = 0; n <= count; n++)
                sums = sums.SelectMany(sum => values.Select(v => sum + v)).Where(v => v <= target).ToHashSet();
            return sums.Contains(target);
        }
    }

    /// <summary>MailEquipmentInput input 为管理端指定的最终装备，int quantity 为已校验的数量。
    /// 返回 MailReward，只冻结服务端可生成的主副属性和登记的外观，保证领取不会再次随机。</summary>
    private static MailReward FreezeEquipment(MailEquipmentInput input, int quantity)
    {
        if (input.Slot == null || input.SetId == null || input.Grade == null || input.MainKind == null ||
            input.Substats == null || input.EnhanceLevel is < 0 or > 15 || input.ItemLevel == 90 && input.EnhanceLevel != 15 ||
            !EquipmentChoices.Sets.Contains(input.SetId) || !EquipmentChoices.ByKey.TryGetValue(
                (input.ItemLevel,input.Grade,input.Slot,input.MainKind),out var profile))
            throw Invalid();

        // string? value 为选填展示文本，int limit 为长度上限。返回 string?，空白沿用装备默认文案，禁止富文本。
        static string? Plain(string? value, int limit)
        {
            if (value == null) return null;
            if (value.Length > limit || value.Any(c => char.IsControl(c) || c is '<' or '>')) throw Invalid();
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        string? name = Plain(input.Name,40), description = Plain(input.Description,240), icon = Plain(input.Icon,64);
        if (icon != null && !EquipmentChoices.Icons.Contains((input.Slot,icon))) throw Invalid();
        var quality = EquipmentEnhancementCatalog.Qualities.Single(q => q.Grade == input.Grade);
        int level = input.EnhanceLevel;
        int additions = quality.AddMilestones.Count(m => m <= level);
        if (input.Substats.Length != quality.InitialSubstats + additions) throw Invalid();
        var legal = EquipmentEnhancementEngine.LegalSubstats(input.Slot,input.MainKind).ToHashSet(StringComparer.Ordinal);
        var stats = new OwnedEquipmentStat[input.Substats.Length];
        // 从最后新增的词条向前分配可用的强化档位。+3/+6/+9/+12 新增时不能同时强化，且不能占用解锁前的档位。
        int spent = 0;
        for (int index = stats.Length - 1; index >= 0; index--)
        {
            var stat = input.Substats[index];
            int unlocked = index < quality.InitialSubstats ? 0 : quality.AddMilestones[index - quality.InitialSubstats];
            int remaining = (level - unlocked) / 3 - quality.AddMilestones.Count(m => m > unlocked && m <= level) - spent;
            if (stat?.Kind == null || !legal.Remove(stat.Kind) || stat.EnhancementCount < 0 || stat.EnhancementCount > remaining ||
                !EquipmentChoices.Reachable(EquipmentChoices.Rolls[(input.ItemLevel,input.Grade,stat.Kind)],stat.EnhancementCount,stat.Value))
                throw Invalid();
            stats[index] = new(stat.Kind,stat.Value,stat.EnhancementCount);
            spent += stat.EnhancementCount;
        }
        if (spent != level / 3 - additions) throw Invalid();

        var grant = new EquipmentGrant("",input.Slot,input.SetId,input.ItemLevel,level,input.Grade,
            new(input.MainKind,profile.MainValues[level]),stats,profile.Id)
        {
            DisplayName = name, DisplayDescription = description, DisplayIcon = icon
        };
        // 邮件汇总按 Kind + Key 合并，键须覆盖属性与外观，数量不参与计算。
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(grant,Json));
        string key = "mail_" + Convert.ToHexStringLower(hash.AsSpan(0,16));
        return new("equipment",key,quantity,name ?? $"{input.ItemLevel}级{SlotName(input.Slot)}",icon ?? input.Slot,[],
            Equipment: grant with { TemplateId = key });
    }
}
