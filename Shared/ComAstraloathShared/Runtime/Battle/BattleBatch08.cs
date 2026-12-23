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

            /// <summary>按本次攻击对该目标的命中结果，尝试转移施法者当前持有的减益。</summary>
            /// <param name="actor">Unit，施法者。</param>
            /// <param name="target">Unit，接收减益的受击者。</param>
            /// <param name="chance">int，转移触发概率，单位为万分之一。</param>
            /// <param name="hit">BattleHitKind，本次攻击对该目标的命中结果。</param>
            /// <param name="ignoresResistance">bool，是否忽略效果抗性。</param>
            /// <returns>void，无返回值，成功转移的减益写入目标状态。</returns>
            private void TransferAfterAttackDebuffs(Unit actor, Unit target, int chance, BattleHitKind hit, bool ignoresResistance)
            {
                foreach (var status in actor.Statuses.Where(row => IsHarmful(row.Kind)).ToArray())
                    if (CheckEffect(actor, target, status.Kind, chance, hit, true, true, ignoresResistance))
                        ApplyStatus(actor, target, status.Kind, status.RemainingTurns, status.Strength, status.SourceId, preserveSource: true);
            }

            /// <summary>把同一批减益分别判定给各目标，只移除至少被一个目标接收的减益。</summary>
            /// <param name="actor">Unit，施法者。</param>
            /// <param name="program">Program，技能及其效果配置。</param>
            /// <param name="effect">BattleCatalogData.EffectRow，转移规则和数量限制。</param>
            /// <param name="targets">Unit[]，本次施法的目标。</param>
            /// <param name="hits">Dictionary&lt;string, BattleHitKind&gt;，各目标本次受击的命中结果。</param>
            /// <param name="soulBurn">bool，是否使用灵魂燃烧。</param>
            /// <param name="allTargets">bool，是否属于多目标攻击。</param>
            /// <returns>void，无返回值，更新施法者和目标的减益状态。</returns>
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
                    var hit = hits.GetValueOrDefault(target.Id);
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
