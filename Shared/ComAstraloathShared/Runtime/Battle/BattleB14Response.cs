using System;
using System.Collections.Generic;
using System.Linq;
using static AstralOath.Shared.Battle.EpicSevenCombatMath;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver
    {
        private sealed partial class Execution
        {
            private static bool Taunted(Unit target) =>
                target.Has(BattleStatusKind.Provoke) || target.Has(BattleStatusKind.RedirectedProvoke);

            // Index potential aura owners once. Life and seal may change between nested casts.
            private Unit[] counterAuraOwners;

            private bool CanCounter(Unit actor)
            {
                if (!CanReact(actor) || !CanActivateOffTurn(actor)) return false;
                if (!actor.Source.IsHero) return true;
                counterAuraOwners ??= units.Where(holder => KnownPrograms(holder).Any(program =>
                    program.Row.target == "passive" &&
                    program.Effects.Any(row => row.operation == "suppress_other_hero_counters"))).ToArray();
                foreach (var holder in counterAuraOwners)
                    if (holder != actor && holder.Alive && !holder.Has(BattleStatusKind.Seal)) return false;
                return true;
            }

            // Each incoming action gets one check, even when it attacked several allies.
            private void ResolveTeamAttackResponses(Unit attacker, BattleActionOrigin origin,
                HashSet<string> attacked, bool suppressed, ref HashSet<string> countered)
            {
                if (attacked.Count == 0) return;
                foreach (var holder in units)
                {
                    if (holder.Side == attacker.Side || !CanReact(holder) || !CanActivateOffTurn(holder)) continue;
                    foreach (var passive in Passives(holder))
                    foreach (var effect in passive.Effects)
                    {
                        if (effect.phase != "on_ally_attacked") continue;
                        if (effect.operation == "trigger_taunted_attack")
                        {
                            if (Taunted(attacker) && units.Any(unit => unit.Alive && unit.Side == attacker.Side))
                                CastReadyResponse(holder, passive, effect, BattleActionOrigin.ExtraAttack);
                            continue;
                        }
                        if (effect.operation != "counter_any_ally" || suppressed || !attacker.Alive ||
                            (origin != BattleActionOrigin.Primary && origin != BattleActionOrigin.DualAttack) ||
                            countered?.Contains(holder.Id) == true || !CanCounter(holder) ||
                            !Roll(random, effect.chanceBp)) continue;
                        countered ??= new HashSet<string>(StringComparer.Ordinal);
                        countered.Add(holder.Id);
                        CastBasic(holder, attacker, BattleActionOrigin.Counter);
                    }
                }
            }

            private void ResolveAfterCounter(Unit holder)
            {
                if (!CanReact(holder) || !CanActivateOffTurn(holder)) return;
                foreach (var passive in Passives(holder))
                foreach (var effect in passive.Effects)
                    if (effect.phase == "after_counter" && effect.operation == "trigger_hidden")
                        CastReadyResponse(holder, passive, effect, BattleActionOrigin.ExtraAttack);
            }

            private void CastReadyResponse(Unit holder, Program passive, BattleCatalogData.EffectRow trigger,
                BattleActionOrigin origin)
            {
                if (holder.Cooldowns.GetValueOrDefault(passive.Row.id) > 0) return;
                var response = FindProgram(holder, trigger.value);
                int cooldown = EffectiveMaximumCooldown(holder, passive, owner.ModifiersFor(holder, passive));
                // Reserve the cooldown before entering the nested action.
                ChangeCooldown(holder, holder, passive.Row.id, cooldown);
                Cast(holder, response, null, false, origin);
            }
        }
    }
}
