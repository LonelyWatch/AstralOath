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
            private bool HasNamedImmunity(Unit target, BattleStatusKind kind) =>
                Passives(target).Any(program => program.Effects.Any(row => row.phase == "passive" &&
                    row.operation == "status_immunity" && ParseStatus(row.status) == kind));

            private void TransferAfterAttackDebuffs(Unit actor, Unit target, int chance, bool ignoresResistance)
            {
                foreach (var status in actor.Statuses.Where(row => IsHarmful(row.Kind)).ToArray())
                    if (CheckEffect(actor, target, status.Kind, chance, BattleHitKind.None, true, true, ignoresResistance))
                        ApplyStatus(actor, target, status.Kind, status.RemainingTurns, status.Strength, status.SourceId, preserveSource: true);
            }

            private void TransferSharedDebuffs(Unit actor, Program program, BattleCatalogData.EffectRow effect,
                Unit[] targets, Dictionary<string, BattleHitKind> hits, bool soulBurn, bool allTargets)
            {
                var captured = castFacts[actor.Id].Debuffs.Take(effect.value).ToArray();
                var accepted = new HashSet<BattleStatusSnapshot>();
                var modifiers = owner.ModifiersFor(actor, program);
                int chance = Math.Min(Basis, effect.chanceBp + modifiers.ChanceBp + modifiers.DebuffChanceBp);
                foreach (var target in Recipients(effect.recipient, actor, targets))
                {
                    if (!target.Alive || !ConditionMet(effect, actor, target, allTargets)) continue;
                    bool ignores = soulBurn && program.Row.soulBurnKind == "ignore_resistance" ||
                        SkillModifier(program, "ignore_resistance", actor, target, allTargets) > 0;
                    var hit = effect.phase == "after_attack" ? BattleHitKind.None : hits.GetValueOrDefault(target.Id);
                    foreach (var status in captured)
                    {
                        if (!CheckEffect(actor, target, status.Kind, chance, hit, true, true, ignores)) continue;
                        int first = Changes.Count;
                        ApplyStatus(actor, target, status.Kind, status.RemainingTurns, status.Strength, status.SourceId, preserveSource: true);
                        if (Changes.Skip(first).Any(change => change.Kind == BattleFlowEventKind.StatusApplied)) accepted.Add(status);
                    }
                }
                foreach (var status in captured)
                    if (accepted.Contains(status) && actor.Statuses.Remove(status))
                        Changes.Add(BattleChange.RemoveStatus(actor.Id, actor.Id, status));
            }

            private void ResolveOtherTurnEnded(Unit ending)
            {
                foreach (var holder in units.Where(unit => unit.Alive && unit != ending && CanActivateOffTurn(unit)))
                foreach (var program in EquippedPrograms(holder))
                {
                    string phase = holder.Side == ending.Side ? "other_ally_turn_end" : "enemy_turn_end";
                    bool triggered = false;
                    foreach (var effect in program.Effects)
                    {
                        if (effect.phase != phase) continue;
                        if (effect.condition == "own_skill_ready")
                        {
                            if (holder.Cooldowns.GetValueOrDefault(program.Row.id) > 0) continue;
                        }
                        else if (effect.condition == "caster_health_at_most_seventy")
                        {
                            // Snapshot eligibility before the cleanse. Start cooldown after all four effects.
                            if (!triggered && (holder.Cooldowns.GetValueOrDefault(program.Row.id) > 0 ||
                                !ConditionMet(effect, holder, holder, false))) break;
                            triggered = true;
                        }
                        else if (!ConditionMet(effect, holder, holder, false)) continue;
                        ApplyEffect(holder, holder, program.Row, effect, owner.ModifiersFor(holder, program), false,
                            BattleHitKind.None, null, false);
                    }
                    if (triggered && program.Row.cooldownTurns > 0)
                        ChangeCooldown(holder, holder, program.Row.id, program.Row.cooldownTurns);
                }
            }

            private void ResolveReadyNonAttack(Unit enemy)
            {
                foreach (var holder in units.Where(unit => unit.Alive && unit.Side != enemy.Side && CanActivateOffTurn(unit)))
                foreach (var program in Passives(holder))
                {
                    var group = program.Effects.Where(row => row.phase == "after_enemy_non_attack_ready").ToArray();
                    if (group.Length == 0 || holder.Cooldowns.GetValueOrDefault(program.Row.id) > 0) continue;
                    ChangeCooldown(holder, holder, program.Row.id, program.Row.cooldownTurns);
                    foreach (var effect in group)
                        ApplyEffect(holder, holder, program.Row, effect, owner.ModifiersFor(holder, program), false,
                            BattleHitKind.None, null, false);
                }
            }

            private void ResolveReceivedAoe(Unit attacker, HashSet<string> attacked, bool allEnemyTargets, BattleActionOrigin origin)
            {
                if (!allEnemyTargets || origin != BattleActionOrigin.Primary || !attacker.Alive) return;
                foreach (var holder in units.Where(unit => attacked.Contains(unit.Id) && unit.Side != attacker.Side && CanReact(unit) && CanActivateOffTurn(unit)))
                foreach (var program in Passives(holder))
                {
                    var effect = program.Effects.FirstOrDefault(row => row.phase == "after_received_aoe" && row.operation == "trigger_skill");
                    if (effect == null || holder.Cooldowns.GetValueOrDefault(program.Row.id) > 0 || !attacker.Alive) continue;
                    ChangeCooldown(holder, holder, program.Row.id, program.Row.cooldownTurns);
                    TriggerSkill(holder, effect, attacker);
                }
            }

            private void RomanticCancel(Unit actor, Program program, BattleActionOrigin origin)
            {
                if (origin == BattleActionOrigin.Counter || !CanReact(actor) || !CanActivateOffTurn(actor) ||
                    actor.Source.Resource == null || actor.ResourceAmount < actor.Source.Resource.Maximum ||
                    !program.Effects.Any(row => row.operation == "romantic_cancel") ||
                    !units.Any(unit => unit.Alive && unit.Side != actor.Side)) return;
                ChangeResource(actor, actor, -actor.ResourceAmount);
                var extension = new BattleCatalogData.EffectRow { operation = "extend_buffs", chanceBp = Basis, value = 1 };
                ApplyEffect(actor, actor, program.Row, extension, default, false, BattleHitKind.None, null, false);
                Changes.Add(BattleChange.ExtraTurn(actor.Id));
            }

            private int AlliedAura(Unit target, string operation) => Allies(target).SelectMany(EquippedPrograms)
                .SelectMany(program => program.Effects).Where(row => row.phase == "passive" && row.operation == operation)
                .Select(row => row.value).DefaultIfEmpty(0).Max();
        }
    }
}
