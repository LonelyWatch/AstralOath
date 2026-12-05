using System;

namespace AstralOath.Shared.Battle
{
    // Project rule: scale the existing final permanent HP, and final in-battle attack.
    // These ordering and injury policies are explicit; they are not certified original-game formulae.
    internal static class BattleFrenzyMath
    {
        internal static int MaximumHealth(int permanentHealth, int injury, BattleFrenzyStage stage) =>
            stage == null ? permanentHealth - injury :
            Math.Max(1, Reduce(permanentHealth, stage.MaximumHealthReductionBp) - injury);

        internal static decimal Attack(decimal effectiveAttack, BattleFrenzyStage stage) => stage == null ? effectiveAttack :
            effectiveAttack * (10000m + stage.AttackBonusBp) / 10000m;

        internal static int Effectiveness(int effectiveness, BattleFrenzyStage stage) => stage == null ? effectiveness :
            (int)Math.Min(int.MaxValue, (long)effectiveness + stage.EffectivenessBonusBp);

        internal static int Healing(int requested, BattleFrenzyStage stage) =>
            stage == null ? requested : Reduce(requested, stage.HealingReductionBp);

        internal static int Barrier(int requested, BattleFrenzyStage stage) =>
            stage == null ? requested : Reduce(requested, stage.BarrierReductionBp);

        private static int Reduce(int value, int reductionBp) => (int)((long)value * (10000 - reductionBp) / 10000);
    }
}
