using System;

namespace AstralOath.Shared.Battle
{
    public sealed class HeroSpecialtyStats
    {
        public HeroSpecialtyStats(int attackPercentBp, int healthPercentBp, int defensePercentBp, int speedFlat)
            : this(attackPercentBp, healthPercentBp, defensePercentBp, speedFlat, 0, 0, 0) { }

        public HeroSpecialtyStats(int attackPercentBp, int healthPercentBp, int defensePercentBp, int speedFlat,
            int critChanceBp = 0, int effectivenessBp = 0, int effectResistanceBp = 0)
            : this(attackPercentBp, healthPercentBp, defensePercentBp, speedFlat, critChanceBp, effectivenessBp,
                effectResistanceBp, 0) { }

        public HeroSpecialtyStats(int attackPercentBp, int healthPercentBp, int defensePercentBp, int speedFlat,
            int critChanceBp, int effectivenessBp, int effectResistanceBp, int critDamageBp)
        {
            CritDamageBp = Bounded(critDamageBp, 35000, nameof(critDamageBp));
            AttackPercentBp = Bounded(attackPercentBp, 10000, nameof(attackPercentBp));
            HealthPercentBp = Bounded(healthPercentBp, 10000, nameof(healthPercentBp));
            DefensePercentBp = Bounded(defensePercentBp, 10000, nameof(defensePercentBp));
            SpeedFlat = Bounded(speedFlat, 1000, nameof(speedFlat));
            CritChanceBp = Bounded(critChanceBp, 10000, nameof(critChanceBp));
            EffectivenessBp = Bounded(effectivenessBp, 100000, nameof(effectivenessBp));
            EffectResistanceBp = Bounded(effectResistanceBp, 100000, nameof(effectResistanceBp));
        }

        public int AttackPercentBp { get; }
        public int HealthPercentBp { get; }
        public int DefensePercentBp { get; }
        public int SpeedFlat { get; }
        public int CritChanceBp { get; }
        public int CritDamageBp { get; }
        public int EffectivenessBp { get; }
        public int EffectResistanceBp { get; }

        private static int Bounded(int value, int maximum, string name)
        {
            if (value < 0 || value > maximum) throw new ArgumentOutOfRangeException(name);
            return value;
        }
    }
}
