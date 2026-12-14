using System;
using System.Collections.Generic;
using System.Linq;
using static AstralOath.Shared.Battle.EpicSevenCombatMath;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver
    {
        internal const string OncePerBattlePrefix = "battle-effect:";

        private sealed partial class Execution
        {
            private void ProtectBackRow(Unit target)
            {
                foreach (var holder in Allies(target))
                {
                    if (!CanActivateOffTurn(holder)) continue;
                    foreach (var program in EquippedPrograms(holder))
                    foreach (var row in program.Effects)
                    {
                        if (row.phase != "on_back_row_attacked" || row.operation != "back_row_barrier_once" ||
                            !ConditionMet(row, holder, target, false)) continue;
                        string key = OncePerBattlePrefix + row.id;
                        if (!holder.TriggeredTurnEffects.Add(key)) continue;
                        Changes.Add(BattleChange.MarkTurnEffect(holder.Id, key));
                        ApplyStatus(holder, target, BattleStatusKind.Barrier, row.turns, ScaleHealth(holder.MaximumHealth, row.value));
                    }
                }
            }

            // Attacked is the per-action set of direct recipients. Shared damage, reflected damage
            // and additional damage rows must not multiply the size of the team response.
            private void ReactToFollowUp(Unit attacker, BattleActionOrigin origin, HashSet<string> attacked)
            {
                if (attacked.Count == 0 || (origin != BattleActionOrigin.Counter &&
                    origin != BattleActionOrigin.ExtraAttack && origin != BattleActionOrigin.DualAttack)) return;
                foreach (var holder in units)
                {
                    if (!holder.Alive || holder.Side == attacker.Side || !CanActivateOffTurn(holder)) continue;
                    foreach (var passive in Passives(holder))
                    foreach (var row in passive.Effects)
                    {
                        if (row.phase != "after_team_attacked") continue;
                        if (row.operation == "reaction_team_heal")
                        {
                            int bonus = owner.ModifiersFor(holder, passive).HealingBp;
                            foreach (var ally in Allies(holder))
                                Heal(holder, ally, holder.MaximumHealth, row.value * attacked.Count, bonus);
                        }
                        else if (row.operation == "reaction_team_readiness")
                            foreach (var ally in Allies(holder))
                                ChangeReadiness(holder, ally, row.value * attacked.Count);
                    }
                }
            }

            private bool ReviveBlocked(Unit target) =>
                (currentAttackAuras?.BlocksAllRevives ?? units.Any(holder => holder.Alive && holder.Bonuses.BlocksAllRevives)) ||
                units.Any(holder => holder.Alive && holder.Side != target.Side && holder.Bonuses.BlocksEnemyRevives);

            private void ReviveFallenTeam(Unit actor, BattleCatalogData.EffectRow effect)
            {
                if (!actor.Alive || ReviveBlocked(actor)) return;
                var protection = ParseStatus(effect.status);
                foreach (var ally in units)
                {
                    if (ally.Side != actor.Side || ally.Alive || ally.Extinct) continue;
                    Revive(actor, ally, effect.value);
                    if (ally.Alive) ApplyStatus(actor, ally, protection, effect.turns, 0);
                }
            }

            private void HealOnEnemyDefeat(Unit holder, Unit defeated, Program passive, BattleCatalogData.EffectRow effect)
            {
                if (holder.Side == defeated.Side || !CanActivateOffTurn(holder) ||
                    holder.Cooldowns.GetValueOrDefault(passive.Row.id) > 0) return;
                string key = AnyDefeatCooldownPrefix + passive.Row.id;
                if (!holder.TriggeredTurnEffects.Add(key)) return;
                Changes.Add(BattleChange.MarkTurnEffect(holder.Id, key));
                ChangeCooldown(holder, holder, passive.Row.id, passive.Row.cooldownTurns);
                int bonus = owner.ModifiersFor(holder, passive).HealingBp;
                foreach (var ally in Allies(holder)) Heal(holder, ally, ally.MaximumHealth, effect.value, bonus);
            }

            // Do not shield later targets of the same attack. Capture the death before automatic
            // revival and resolve these rows together once the attack has finished dealing damage.
            private List<(Unit Holder, Program Passive, int ChangeIndex)> pendingAllyDefeats;

            private void QueueAllyDefeat(Unit holder, Unit defeated, Program passive)
            {
                if (holder.Side != defeated.Side || !CanActivateOffTurn(holder) ||
                    holder.Cooldowns.GetValueOrDefault(passive.Row.id) > 0 ||
                    !passive.Effects.Any(row => row.phase == "after_ally_defeated")) return;
                if (pendingDeathGrowth == null) ApplyAllyDefeat(holder, passive);
                else
                {
                    pendingAllyDefeats ??= new List<(Unit, Program, int)>();
                    pendingAllyDefeats.Add((holder, passive, Changes.Count));
                }
            }

            private void FlushAllyDefeats()
            {
                if (pendingAllyDefeats == null) return;
                foreach (var item in pendingAllyDefeats)
                {
                    var holder = item.Holder;
                    if (!holder.Alive || holder.Cooldowns.GetValueOrDefault(item.Passive.Row.id) > 0 ||
                        Changes.Skip(item.ChangeIndex).Any(change => change.Kind == BattleFlowEventKind.UnitRevived &&
                            change.TargetId == holder.Id)) continue;
                    ApplyAllyDefeat(holder, item.Passive);
                }
                pendingAllyDefeats = null;
            }

            private void ApplyAllyDefeat(Unit holder, Program passive)
            {
                ChangeCooldown(holder, holder, passive.Row.id, passive.Row.cooldownTurns);
                var modifiers = owner.ModifiersFor(holder, passive);
                foreach (var row in passive.Effects)
                {
                    if (row.phase != "after_ally_defeated") continue;
                    foreach (var target in Recipients(row.recipient, holder, Array.Empty<Unit>()))
                        ApplyEffect(holder, target, passive.Row, row, modifiers, false, BattleHitKind.None, null, false);
                }
            }
        }
    }
}
