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
                foreach (var ally in Allies(target))
                foreach (var program in Passives(ally))
                foreach (var effect in program.Effects)
                {
                    if (effect.phase != "passive" || (effect.operation != "team_readiness_reduction_resistance" &&
                        (ally != target || effect.operation != "readiness_reduction_resistance"))) continue;
                    long rate = (long)effect.value + owner.ModifiersFor(ally, program).PassiveStatBp;
                    strongest = Math.Max(strongest, (int)Math.Clamp(rate, 0L, Basis));
                }
                return (int)((long)delta * (Basis - strongest) / Basis);
            }
        }
    }
}
