using System;

namespace AstralOath.Shared.Battle
{
    public sealed class HeroSpecialtyStats
    {
        public HeroSpecialtyStats(int attackPercentBp, int healthPercentBp, int defensePercentBp, int speedFlat)
        {
            AttackPercentBp = Bounded(attackPercentBp, 10000, nameof(attackPercentBp));
            HealthPercentBp = Bounded(healthPercentBp, 10000, nameof(healthPercentBp));
            DefensePercentBp = Bounded(defensePercentBp, 10000, nameof(defensePercentBp));
            SpeedFlat = Bounded(speedFlat, 1000, nameof(speedFlat));
        }

        public int AttackPercentBp { get; }
        public int HealthPercentBp { get; }
        public int DefensePercentBp { get; }
        public int SpeedFlat { get; }

        private static int Bounded(int value, int maximum, string name)
        {
            if (value < 0 || value > maximum) throw new ArgumentOutOfRangeException(name);
            return value;
        }
    }
}
