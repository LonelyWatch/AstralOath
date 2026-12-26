using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Shared.Battle;

namespace AstralOath.Client.Home
{
    // 按套装分组，用六位掩码表示已占用的部位。每组只合并一次，最多保留 64 个方案。
    public sealed class GearAdvisor
    {
        private static readonly string[] Slots = EquipmentInventoryBinder.Slots;
        private readonly BattleStats basis;
        private readonly int artifactAttack, artifactHealth;
        private readonly double offense, health, defense, speed, hit, resist;
        private readonly bool support, debuffs;
        private readonly Dictionary<string, Gain> bonuses = new Dictionary<string, Gain>(StringComparer.Ordinal);

        // basis（BattleStats）为成长面板，profile（Hero）提供职业和技能，两个 int 为神器固定攻、血。构造方法无返回值。
        private GearAdvisor(BattleStats basis, HomeHeroArt.Hero profile, int artifactAttack, int artifactHealth)
        {
            this.basis = basis;
            this.artifactAttack = artifactAttack;
            this.artifactHealth = artifactHealth;
            string role = profile?.heroClass;
            support = role == "knight" || role == "soul_weaver";
            debuffs = profile?.skills?.Any(s => s?.effects?.Any(e => e?.debuff == true) == true) == true;
            offense = support ? .25 : role == "warrior" ? .85 : 1;
            health = support ? 1 : role == "warrior" ? .8 : .4;
            defense = health * .85;
            speed = role == "knight" ? 1.1 : role == "ranger" || role == "soul_weaver" ? 1.6 : 1.35;
            hit = debuffs ? .85 : .12;
            resist = support ? .85 : .2;
        }

        // basis 为基础面板，profile 为英雄资料，artifactAttack、artifactHealth（int）为神器加成。
        // inventory 是库存，worn、pending 为按部位排列的穿戴和手选数组。只返回建议提交的空闲装备，不改动输入。
        public static EquipmentInventoryItem[] Recommend(BattleStats basis, HomeHeroArt.Hero profile,
            int artifactAttack, int artifactHealth, EquipmentInventoryItem[] inventory,
            EquipmentInventoryItem[] worn, EquipmentInventoryItem[] pending)
        {
            if (basis == null || inventory == null || inventory.Length == 0) return Array.Empty<EquipmentInventoryItem>();
            return new GearAdvisor(basis, profile, artifactAttack, artifactHealth).Select(inventory, worn, pending);
        }

        // 暴击率与暴伤单独累计，避免跨部位或套装溢出后仍计分。其余属性按基础面板归一化。
        private struct Gain
        {
            public double Other;
            public int Chance, Damage;

            // 合并 a、b（Gain）两份增益，返回新的 Gain。
            public static Gain operator +(Gain a, Gain b) => new Gain
            {
                Other = a.Other + b.Other, Chance = a.Chance + b.Chance, Damage = a.Damage + b.Damage
            };
        }

        // stats（BattleStats）为已计算面板，返回相对初始值的 Gain，神器固定值只进入比较基数。
        private Gain Delta(BattleStats stats) => new Gain
        {
            Other = offense * (stats.Attack - basis.Attack) / Math.Max(1, basis.Attack + artifactAttack)
                + health * (stats.MaxHealth - basis.MaxHealth) / (basis.MaxHealth + artifactHealth)
                + defense * (stats.Defense - basis.Defense) / Math.Max(1, basis.Defense)
                + speed * (stats.Speed - basis.Speed) / Math.Max(1, basis.Speed)
                + hit * (stats.EffectivenessBp - basis.EffectivenessBp) / 10000
                + resist * (stats.EffectResistanceBp - basis.EffectResistanceBp) / 10000,
            Chance = stats.CritChanceBp - basis.CritChanceBp,
            Damage = stats.CritDamageBp - basis.CritDamageBp
        };

        // gain（Gain）为候选总增益，返回按职业及有效暴击上限估算的 double 分值。
        private double Score(Gain gain) => gain.Other + offense * (
            1.5 * Math.Min(gain.Chance, Math.Max(0, 10000 - basis.CritChanceBp)) +
            .8 * Math.Min(gain.Damage, Math.Max(0, 35000 - basis.CritDamageBp))) / 10000;

        // id（string）为完整套装名。仅给常驻面板之外的战斗效果估值，返回 double，不改变战斗属性。
        private double CombatValue(string id) => id switch
        {
            "immunity" => support ? .18 : .13,
            "protection" => support ? .32 : .16,
            "lifesteal" or "counter" or "riposte" => support ? .14 : .28,
            "rage" or "injury" => .27 * offense,
            "penetration" or "torrent" or "chase" or "might" => .16 * offense,
            "unity" => .08,
            "weak" => debuffs ? .12 : .03,
            "revenge" or "revenant" or "opener" => .1,
            _ => 0
        };

        // id（string）为套装，count（int）是同套累计件数。返回刚加入一件时新增的 Gain。
        // 零属性装备交由共享规则计算面板，免疫、穿透等只判断是否激活的效果不重复加分。
        private Gain SetBonus(string id, int count)
        {
            int size = EquipmentSets.Pieces(id);
            if (count % size != 0 || (count > size && SingleEffect(id))) return default;
            if (bonuses.TryGetValue(id, out var cached)) return cached;
            var blank = new EquipmentPiece(id, new EquipmentStat("attack", 0), Array.Empty<EquipmentStat>());
            var value = Delta(EquipmentStatCalculator.Calculate(basis, Enumerable.Repeat(blank, size).ToArray()));
            value.Other += CombatValue(id);
            return bonuses[id] = value;
        }

        // id（string）是套装名，返回其战斗效果是否只触发一份（bool）。
        private static bool SingleEffect(string id) => id is "immunity" or "penetration" or "chase" or "might";

        // gear（装备数组）为完整方案。按实际面板复核百分比取整和重复成套，返回 double 分值。
        private double Total(EquipmentInventoryItem[] gear)
        {
            var pieces = gear.Where(item => item != null).Select(item => item.ToPiece()).ToArray();
            return Score(Delta(EquipmentStatCalculator.Calculate(basis, pieces))) +
                EquipmentStatCalculator.ActiveSets(pieces).Sum(pair => CombatValue(pair.Key) * (SingleEffect(pair.Key) ? 1 : pair.Value));
        }

        private struct Candidate
        {
            public EquipmentInventoryItem Item;
            public Gain Value;
        }

        // inventory、worn、pending（装备数组）分别为库存、当前穿戴和固定手选。返回按槽位排序的变更数组。
        private EquipmentInventoryItem[] Select(EquipmentInventoryItem[] inventory,
            EquipmentInventoryItem[] worn, EquipmentInventoryItem[] pending)
        {
            var baseline = new EquipmentInventoryItem[Slots.Length];
            var groups = new Dictionary<string, Candidate[]>(StringComparer.Ordinal);
            var options = new List<Candidate>[Slots.Length];
            int target = 0;
            bool hasFree = false;
            for (int i = 0; i < Slots.Length; i++)
            {
                baseline[i] = pending?[i] ?? worn?[i];
                if (baseline[i] != null) Add(i, baseline[i]);
            }
            foreach (var item in inventory)
            {
                if (!string.IsNullOrEmpty(item.equippedHeroId)) continue;
                int i = Array.IndexOf(Slots, item.slot);
                if (i >= 0 && pending?[i] == null && item != baseline[i])
                {
                    Add(i, item);
                    hasFree = true;
                }
            }
            if (!hasFree) return Array.Empty<EquipmentInventoryItem>();

            var plan = Combine(groups, baseline, target);
            var best = Refine(plan, options, baseline);
            if (Total(best) <= Total(baseline) + 1e-9) return Array.Empty<EquipmentInventoryItem>();
            return best.Where((item, i) => item != null && item != baseline[i]).ToArray();

            // i（int）为部位，item 为候选装备，按套装和部位保留代表件。无返回值。
            void Add(int i, EquipmentInventoryItem item)
            {
                target |= 1 << i;
                if (!groups.TryGetValue(item.setId, out var group)) groups.Add(item.setId, group = new Candidate[Slots.Length]);
                var candidate = new Candidate { Item = item, Value = Delta(EquipmentStatCalculator.Calculate(basis, new[] { item.ToPiece() })) };
                (options[i] ??= new List<Candidate>()).Add(candidate);
                double diff = Score(candidate.Value) - Score(group[i].Value);
                if (group[i].Item == null || diff > 1e-9 || Math.Abs(diff) <= 1e-9 && Prefer(item, group[i].Item, baseline[i]))
                    group[i] = candidate;
            }
        }

        // groups 为套装到部位候选的映射，baseline 为原装备数组，target（int）为可用掩码。
        // 返回兼顾当前穿戴和成套收益的 Candidate 数组。
        private Candidate[] Combine(Dictionary<string, Candidate[]> groups, EquipmentInventoryItem[] baseline, int target)
        {
            var states = new Candidate[1 << Slots.Length][];
            var values = new Gain[states.Length];
            var changes = new int[states.Length];
            states[0] = new Candidate[Slots.Length];
            foreach (string id in EquipmentSets.Ids)
            {
                if (!groups.TryGetValue(id, out var group)) continue;
                int available = 0;
                for (int i = 0; i < group.Length; i++)
                    if (group[i].Item != null) available |= 1 << i;
                var extra = new Gain[Slots.Length + 1];
                for (int n = 1; n <= Slots.Length; n++) extra[n] = SetBonus(id, n);
                // 倒序更新，每次只加入一个集合的一种部位组合，不能分两次重复累加该套加成。
                for (int mask = target; mask >= 0; mask--)
                {
                    if (states[mask] == null) continue;
                    int free = available & ~mask;
                    for (int sub = free; sub != 0; sub = (sub - 1) & free)
                    {
                        int next = mask | sub, swaps = changes[mask], count = 0;
                        var value = values[mask];
                        for (int i = 0; i < group.Length; i++)
                        {
                            if ((sub & (1 << i)) == 0) continue;
                            value += group[i].Value;
                            value += extra[++count];
                            if (group[i].Item != baseline[i]) swaps++;
                        }
                        double delta = Score(value) - Score(values[next]);
                        if (states[next] != null && (delta < -1e-9 || Math.Abs(delta) <= 1e-9 && swaps >= changes[next])) continue;
                        values[next] = value;
                        changes[next] = swaps;
                        states[next] ??= new Candidate[Slots.Length];
                        for (int i = 0; i < group.Length; i++)
                            states[next][i] = (sub & (1 << i)) != 0 ? group[i] : states[mask][i];
                    }
                }
            }
            return states[target];
        }

        // plan 是六部位组合，options 为各槽位候选列表，baseline 为原装备数组。返回复核后的装备数组。
        // 同部位先选的代表件可能在整套中溢出，固定其余五件后再比较所有候选，连同被拆掉的套装一起计分。
        private EquipmentInventoryItem[] Refine(Candidate[] plan, List<Candidate>[] options, EquipmentInventoryItem[] baseline)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < Slots.Length; i++)
            {
                if (options[i] == null || options[i].Count < 2) continue;
                counts.Clear();
                var remaining = new Gain();
                for (int j = 0; j < Slots.Length; j++)
                {
                    if (j == i || plan[j].Item == null) continue;
                    var id = plan[j].Item.setId;
                    counts.TryGetValue(id, out int n);
                    counts[id] = n + 1;
                    remaining += plan[j].Value + SetBonus(id, n + 1);
                }
                double best = double.NegativeInfinity;
                foreach (var candidate in options[i])
                {
                    var id = candidate.Item.setId;
                    counts.TryGetValue(id, out int n);
                    double score = Score(remaining + candidate.Value + SetBonus(id, n + 1));
                    if (score > best + 1e-9 || Math.Abs(score - best) <= 1e-9 && Prefer(candidate.Item, plan[i].Item, baseline[i]))
                    {
                        plan[i] = candidate;
                        best = score;
                    }
                }
            }
            return plan.Select(c => c.Item).ToArray();
        }

        // a、b、current 为候选及原装备。分数相同时优先原装备，再按实例编号稳定排序，返回 bool。
        private static bool Prefer(EquipmentInventoryItem a, EquipmentInventoryItem b, EquipmentInventoryItem current) =>
            a == current || b != current && string.CompareOrdinal(a.instanceId, b.instanceId) < 0;
    }
}
