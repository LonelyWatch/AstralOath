using System;
using static AstralOath.Shared.Battle.EpicSevenCombatMath;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver
    {
        private sealed partial class Execution
        {
            private int ResistReadinessReduction(Unit target, int delta)
            {
                int strongest = 0;
                foreach (var program in Passives(target))
                foreach (var effect in program.Effects)
                {
                    if (effect.phase != "passive" || effect.operation != "readiness_reduction_resistance") continue;
                    long rate = (long)effect.value + owner.ModifiersFor(target, program).PassiveStatBp;
                    strongest = Math.Max(strongest, (int)Math.Clamp(rate, 0L, Basis));
                }
                return (int)((long)delta * (Basis - strongest) / Basis);
            }
        }
    }
}
