using System;

namespace AstralOath.Shared.Battle
{
    public sealed class BattleFrenzyStage
    {
        internal static BattleFrenzyStage Inactive { get; } = new BattleFrenzyStage();

        private BattleFrenzyStage() { }

        public BattleFrenzyStage(int stage, int completedTurnThreshold, int attackBonusBp,
            int effectivenessBonusBp, int maximumHealthReductionBp, int healingReductionBp, int barrierReductionBp)
        {
            if (stage < 1) throw new ArgumentOutOfRangeException(nameof(stage));
            if (completedTurnThreshold < 1) throw new ArgumentOutOfRangeException(nameof(completedTurnThreshold));
            if (attackBonusBp < 0) throw new ArgumentOutOfRangeException(nameof(attackBonusBp));
            if (effectivenessBonusBp < 0) throw new ArgumentOutOfRangeException(nameof(effectivenessBonusBp));
            Stage = stage;
            CompletedTurnThreshold = completedTurnThreshold;
            AttackBonusBp = attackBonusBp;
            EffectivenessBonusBp = effectivenessBonusBp;
            MaximumHealthReductionBp = Reduction(maximumHealthReductionBp, nameof(maximumHealthReductionBp));
            HealingReductionBp = Reduction(healingReductionBp, nameof(healingReductionBp));
            BarrierReductionBp = Reduction(barrierReductionBp, nameof(barrierReductionBp));
        }

        public int Stage { get; }
        public int CompletedTurnThreshold { get; }
        public int AttackBonusBp { get; }
        public int EffectivenessBonusBp { get; }
        public int MaximumHealthReductionBp { get; }
        public int HealingReductionBp { get; }
        public int BarrierReductionBp { get; }

        private static int Reduction(int value, string parameter)
        {
            if (value < 0 || value > 10000) throw new ArgumentOutOfRangeException(parameter);
            return value;
        }
    }
}
