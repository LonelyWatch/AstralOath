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
            private void HealLowestByCaster(Unit actor, Program passive, BattleCatalogData.EffectRow effect)
            {
                foreach (var ally in Recipients(effect.recipient, actor, Array.Empty<Unit>()))
                    Heal(actor, ally, actor.MaximumHealth, effect.value, owner.ModifiersFor(actor, passive).HealingBp);
            }

            // Aura snapshots compute both hit types. Roll only once, for the actual incoming hit.
            private int RollDamageGuard(Unit defender, int reduction)
            {
                foreach (var program in EquippedPrograms(defender))
                foreach (var effect in program.Effects)
                    if (effect.phase == "damage_guard" && effect.operation == "chance_damage_reduction" &&
                        reduction < effect.value && Roll(random, effect.chanceBp))
                        reduction = effect.value;
                return reduction;
            }

            private void ExtendNewSleep(Unit actor, Unit target, int firstChange, BattleCatalogData.EffectRow effect)
            {
                var sleep = target.Statuses.FirstOrDefault(s => s.Kind == BattleStatusKind.Sleep);
                if (sleep != null && Changes.Skip(firstChange).Any(change =>
                    change.Kind == BattleFlowEventKind.StatusApplied && change.Status == BattleStatusKind.Sleep &&
                    change.SourceId == actor.Id && change.TargetId == target.Id) && Roll(random, effect.chanceBp))
                    UpdateStatusDuration(actor, target, sleep, effect.turns);
            }

            // attacker 为 Unit 攻击者，targets 为 Unit[] 目标，attacked 为 HashSet<string> 受击者，origin 为 BattleActionOrigin 行动来源。
            // suppressed 为 bool 禁反标志，countered 是 ref HashSet<string> 已反击者。返回 void，处理冷却时的援护反击。
            private void ResolveCoolingCounter(Unit attacker, Unit[] targets, HashSet<string> attacked,
                BattleActionOrigin origin, bool suppressed, ref HashSet<string> countered)
            {
                if (!IsCounterSource(origin) || suppressed || attacked.Count == 0) return;
                foreach (var holder in units)
                {
                    if (!attacker.Alive) return;
                    if (holder.Side == attacker.Side || !CanCounter(holder) ||
                        countered?.Contains(holder.Id) == true) continue;
                    foreach (var program in EquippedPrograms(holder))
                    {
                        if (holder.Cooldowns.GetValueOrDefault(program.Row.id) <= 0) continue;
                        var trigger = program.Effects.FirstOrDefault(effect => effect.phase == "on_other_ally_attacked" &&
                            effect.operation == "counter_while_cooling");
                        // Multiple allies give separate chances but at most one counter per incoming attack.
                        if (trigger == null || !targets.Any(ally => ally != holder && ally.Side == holder.Side &&
                            attacked.Contains(ally.Id) && Roll(random, trigger.chanceBp))) continue;
                        countered ??= new HashSet<string>(StringComparer.Ordinal);
                        countered.Add(holder.Id);
                        CastBasic(holder, attacker, BattleActionOrigin.Counter);
                        break;
                    }
                }
            }
        }
    }
}
