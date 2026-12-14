using System;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver
    {
        private sealed partial class Execution
        {
            private int IntrinsicShareStrength(Unit holder, Unit recipient)
            {
                int best = 0;
                foreach (var program in Passives(holder))
                foreach (var effect in program.Effects)
                {
                    if (effect.phase != "passive" || effect.operation != "passive_damage_share") continue;
                    if (effect.condition != "none" &&
                        !(effect.condition == "recipient_back_row" && recipient.Source.Slot.Position == 4)) continue;
                    int bonus = owner.ModifiersFor(holder, program).PassiveStatBp;
                    best = Math.Max(best, (int)Math.Clamp((long)effect.value + bonus, 0L, EpicSevenCombatMath.Basis));
                }
                return best;
            }
        }
    }
}
