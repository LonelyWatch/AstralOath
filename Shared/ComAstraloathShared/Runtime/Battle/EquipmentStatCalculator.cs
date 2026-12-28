using System;
using System.Collections.Generic;
using System.Linq;

namespace AstralOath.Shared.Battle
{
    public sealed class EquipmentStat
    {
        public EquipmentStat(string kind, int value)
        {
            switch (kind)
            {
                case "attack": case "health": case "defense": case "speed":
                case "attackPct": case "healthPct": case "defensePct":
                case "critChanceBp": case "critDamageBp": case "effectivenessBp": case "resistanceBp":
                    break;
                default: throw new ArgumentException("Unknown equipment stat.", nameof(kind));
            }
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            Kind = kind;
            Value = value;
        }

        public string Kind { get; }
        public int Value { get; }
    }

    public sealed class EquipmentPiece
    {
        public EquipmentPiece(string setId, EquipmentStat mainStat, IReadOnlyList<EquipmentStat> substats)
        {
            if (!EquipmentSets.Contains(setId)) throw new ArgumentException("Unknown equipment set.", nameof(setId));
            if (substats == null || substats.Count > 4 || substats.Any(stat => stat == null))
                throw new ArgumentException("At most four substats can be equipped on a piece.", nameof(substats));
            SetId = setId;
            MainStat = mainStat ?? throw new ArgumentNullException(nameof(mainStat));
            Substats = Array.AsReadOnly(substats.ToArray());
        }

        public string SetId { get; }
        public EquipmentStat MainStat { get; }
        public IReadOnlyList<EquipmentStat> Substats { get; }
    }

    public static class EquipmentStatCalculator
    {
        // Included in owned-trial content identity. Advance it when arithmetic or set rules change.
        public const string RulesVersion = "equipment.stats.v2";

        public static IReadOnlyDictionary<string, int> ActiveSets(IReadOnlyList<EquipmentPiece> equipment)
        {
            if (equipment == null) throw new ArgumentNullException(nameof(equipment));
            if (equipment.Count > 6) throw new ArgumentException("A hero can equip six pieces.", nameof(equipment));
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var piece in equipment)
            {
                if (piece == null) throw new ArgumentException("Missing equipment piece.", nameof(equipment));
                counts.TryGetValue(piece.SetId, out int count);
                counts[piece.SetId] = count + 1;
            }
            var sets = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var id in EquipmentSets.Ids)
                if (counts.TryGetValue(id, out int count) && count >= EquipmentSets.Pieces(id))
                    sets.Add(id, count / EquipmentSets.Pieces(id));
            return sets;
        }

        public static BattleStats Calculate(BattleStats baseStats, IReadOnlyList<EquipmentPiece> equipment) =>
            Calculate(baseStats, equipment, null);

        public static BattleStats Calculate(BattleStats baseStats, IReadOnlyList<EquipmentPiece> equipment,
            IReadOnlyList<BattleImprint> imprints)
        {
            if (baseStats == null) throw new ArgumentNullException(nameof(baseStats));
            var sets = ActiveSets(equipment);
            if (equipment.Count == 0 && (imprints == null || imprints.Count == 0)) return baseStats;
            int Count(string id) => sets.TryGetValue(id, out int value) ? value : 0;
            int speed = Count("speed") * 2500 + Count("revenge") * 1200 +
                (Count("revenant") + Count("weak")) * 1500;
            int health = (Count("health") + Count("opener")) * 2000 - Count("torrent") * 1000;

            var totals = new Dictionary<string, long>(StringComparer.Ordinal);
            if (imprints != null)
                foreach (var mark in imprints)
                    if (mark.Kind != "dualChanceBp") Add(new EquipmentStat(mark.Kind, mark.Value));
            foreach (var piece in equipment)
            {
                Add(piece.MainStat);
                foreach (var substat in piece.Substats) Add(substat);
            }
            return new BattleStats(
                Scaled(baseStats.Attack, Total("attackPct") + Count("attack") * 4500, Total("attack")),
                Math.Max(1, Scaled(baseStats.MaxHealth, Total("healthPct") + health, Total("health"))),
                Scaled(baseStats.Defense, Total("defensePct") + Count("defense") * 2000, Total("defense")),
                Scaled(baseStats.Speed, speed, Total("speed")),
                checked((int)(baseStats.CritChanceBp + Total("critChanceBp") + Count("critical") * 1200)),
                checked((int)(baseStats.CritDamageBp + Total("critDamageBp") + Count("destruction") * 6000)),
                checked((int)(baseStats.EffectivenessBp + Total("effectivenessBp") + Count("hit") * 2000)),
                checked((int)(baseStats.EffectResistanceBp + Total("resistanceBp") + Count("resistance") * 2000)));

            long Total(string kind) => totals.TryGetValue(kind, out long value) ? value : 0;
            void Add(EquipmentStat stat) => totals[stat.Kind] = Total(stat.Kind) + stat.Value;
        }

        private static int Scaled(int basis, long percentBp, long flat) =>
            checked((int)((long)basis * (10000 + percentBp) / 10000 + flat));
    }
}
