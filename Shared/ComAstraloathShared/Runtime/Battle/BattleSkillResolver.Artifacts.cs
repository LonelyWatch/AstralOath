using System;
using System.Collections.Generic;
using System.Linq;
using static AstralOath.Shared.Battle.EpicSevenCombatMath;

namespace AstralOath.Shared.Battle
{
    internal static class BattleArtifactStats
    {
        internal static int SpeedBonus(ArtifactTemplate artifact, int level, int health, int maximum, int stacks) =>
            artifact?.Effect switch
            {
                "attack_speed_stack" => artifact.EffectAt(level) * stacks,
                "ambrote" => artifact.SecondaryEffectAt(level) * stacks,
                "border_coin" => artifact.SecondaryEffectAt(level) * stacks,
                "low_health_attack_speed" when 2L * health <= maximum => artifact.EffectAt(level),
                "el_fist" => MissingHealthBonus(artifact.EffectAt(level), health, maximum),
                _ => 0
            };

        internal static int MissingHealthBonus(int value, int health, int maximum) =>
            (int)(value * (long)(maximum - health) / maximum);
    }

    public sealed partial class BattleSkillResolver
    {
        private sealed partial class Execution
        {
            private void ApplyArtifactLifecycle(string phase, string actorId)
            {
                if (phase == "battle_start" || phase == "wave_start")
                {
                    foreach (var holder in units.Where(unit => unit.Alive && unit.Source.Artifact != null))
                    {
                        OpenArtifact(holder, phase);
                        switch (holder.ArtifactEffect)
                        {
                            case "opening_soul":
                                if (phase != "battle_start") break;
                                ShowArtifact(holder);
                                Changes.Add(BattleChange.Soul(holder.Id, holder.Side, holder.ArtifactValue));
                                break;
                            case "opening_effectiveness":
                                ShowArtifact(holder);
                                ApplyStatus(holder, holder, BattleStatusKind.EffectivenessUp, 1, holder.ArtifactValue);
                                break;
                            case "opening_team_cooldown":
                                if (!Roll(random, holder.ArtifactValue)) break;
                                foreach (var target in Allies(holder)) ReduceArtifactCooldowns(holder, target);
                                break;
                        }
                    }
                    return;
                }
                if (phase != "turn_end") return;
                var actor = Get(actorId);
                if (actor == null || !actor.Alive) return;
                EndArtifact(actor);
                if (actor.ArtifactEffect == "turn_end_extra_turn")
                {
                    if (actor.Counter(ArtifactCounter.Cooldown) > 0)
                        SetArtifactCounter(actor, ArtifactCounter.Cooldown, 0);
                    else if (Roll(random, actor.ArtifactValue))
                    {
                        SetArtifactCounter(actor, ArtifactCounter.Cooldown, 1);
                        AwardArtifactTurn(actor);
                    }
                }
                if (actor.ArtifactEffect == "received_attack_delayed_turn" && actor.Counter(ArtifactCounter.DelayedTurn) == 1)
                {
                    SetArtifactCounter(actor, ArtifactCounter.DelayedTurn, 0);
                    AwardArtifactTurn(actor);
                }
                foreach (var holder in units.Where(unit => unit.Alive && unit.Side != actor.Side &&
                    unit.ArtifactEffect == "enemy_turn_end_readiness"))
                {
                    if (!Roll(random, holder.ArtifactValue)) continue;
                    ShowArtifact(holder);
                    ChangeReadiness(holder, holder, 1500);
                }
            }

            private void StartArtifactTurn(Unit actor)
            {
                StartArtifact(actor);
                if (actor.ArtifactEffect == "wind_rider" && actor.Counter(ArtifactCounter.Stack) > 0)
                    SetArtifactCounter(actor, ArtifactCounter.Stack, actor.Counter(ArtifactCounter.Stack) == 1 ? 2 : 0);
                foreach (var holder in units.Where(unit => unit.Alive && unit.ArtifactEffect == "turn_start_attack_crit_stack"))
                    IncrementArtifactStack(holder, 10);
                switch (actor.ArtifactEffect)
                {
                    case "turn_heal_attack":
                        if (actor.Health < actor.MaximumHealth)
                        {
                            ShowArtifact(actor);
                            int rate = actor.ArtifactValue;
                            Heal(actor, actor, EffectiveAttack(actor, currentAttackAuras), 10L * actor.Health <= 3L * actor.MaximumHealth ? rate * 3 / 2 : rate, 0);
                        }
                        break;
                    case "start_resistance_stack":
                        IncrementArtifactStack(actor, 5);
                        break;
                    case "turn_start_ally_cleanse":
                        var afflicted = Allies(actor).Where(ally => ally.Statuses.Any(item => IsHarmful(item.Kind))).ToArray();
                        if (afflicted.Length > 0 && Roll(random, actor.ArtifactValue))
                            CleanseArtifact(actor, Choose(afflicted));
                        break;
                    case "turn_start_attack_buffs":
                        bool attack = Roll(random, actor.Source.Artifact.SecondaryEffectAt(actor.Source.ArtifactLevel));
                        bool greater = Roll(random, actor.ArtifactValue);
                        if (attack || greater) ShowArtifact(actor);
                        if (attack) ApplyStatus(actor, actor, BattleStatusKind.AttackUp, 1, 5000);
                        if (greater) ApplyStatus(actor, actor, BattleStatusKind.GreaterAttackUp, 1, 7500);
                        break;
                    case "received_attack_barrier":
                    case "received_attack_continuous_heal":
                        int cooldown = actor.Counter(ArtifactCounter.Cooldown);
                        if (cooldown > 0) SetArtifactCounter(actor, ArtifactCounter.Cooldown, cooldown - 1);
                        break;
                    case "received_attack_delayed_turn":
                        if (actor.Counter(ArtifactCounter.DelayedTurn) == 2)
                            SetArtifactCounter(actor, ArtifactCounter.DelayedTurn, 1);
                        break;
                }
            }

            private void ApplyReceivedAttackArtifact(Unit attacker, Unit target, BattleHitKind hit)
            {
                switch (target.ArtifactEffect)
                {
                    case "received_attack_cooldown":
                        if (!target.TriggeredTurnEffects.Contains(target.Source.Artifact.Id) &&
                            target.Cooldowns.Values.Any(value => value > 0) && Roll(random, target.ArtifactValue))
                        {
                            MarkArtifactForTurn(target);
                            ReduceArtifactCooldowns(target, target);
                        }
                        break;
                    case "received_attack_barrier":
                        if (target.Counter(ArtifactCounter.Cooldown) == 0 && Roll(random, 5000))
                        {
                            SetArtifactCounter(target, ArtifactCounter.Cooldown, 2);
                            ShowArtifact(target);
                            ApplyStatus(target, target, BattleStatusKind.Barrier, 2,
                                ScaleHealth(target.MaximumHealth, target.ArtifactValue));
                        }
                        break;
                    case "received_attack_continuous_heal":
                        if (target.Counter(ArtifactCounter.Cooldown) == 0 && Roll(random, target.ArtifactValue))
                        {
                            SetArtifactCounter(target, ArtifactCounter.Cooldown, 2);
                            ShowArtifact(target);
                            ApplyStatus(target, target, BattleStatusKind.ContinuousHealing, 2, 1500);
                        }
                        break;
                    case "received_attack_delayed_turn":
                        if (target.Counter(ArtifactCounter.DelayedTurn) == 0 && Roll(random, target.ArtifactValue))
                        {
                            SetArtifactCounter(target, ArtifactCounter.DelayedTurn, 2);
                            ShowArtifact(target);
                        }
                        break;
                    case "evasion_attack_buff":
                        if (hit == BattleHitKind.Miss)
                        {
                            ShowArtifact(target);
                            ApplyStatus(target, target, BattleStatusKind.AttackUp, 1, 5000);
                        }
                        break;
                }
            }

            /// <summary>依据技能类型和实际受击目标，结算技能结束后的神器效果。</summary>
            /// <param name="actor">Unit，持有神器的施法者。</param>
            /// <param name="program">Program，本次施放的技能。</param>
            /// <param name="targets">IReadOnlyList&lt;Unit&gt;，技能目标列表。</param>
            /// <param name="hits">IReadOnlyDictionary&lt;string, BattleHitKind&gt;，按目标标识索引的命中结果，包含闪避。</param>
            /// <param name="lifestealBasis">decimal，依对局版本汇总的本次攻击吸血基数。</param>
            /// <param name="origin">BattleActionOrigin，当前行动的来源。</param>
            /// <param name="singleTarget">bool，技能是否属于单体攻击。</param>
            /// <returns>void，无返回值，生效结果写入当前战斗。</returns>
            private void ApplyAfterSkillArtifact(Unit actor, Program program, IReadOnlyList<Unit> targets,
                IReadOnlyDictionary<string, BattleHitKind> hits, decimal lifestealBasis,
                BattleActionOrigin origin, bool singleTarget)
            {
                if (!actor.Alive || actor.Source.Artifact == null) return;
                string effect = actor.ArtifactEffect;
                if (hits.Count == 0)
                {
                    if (program.Effects.Any(row => row.operation == "damage") || origin != BattleActionOrigin.Primary) return;
                    if (effect == "nonattack_readiness")
                    {
                        ShowArtifact(actor);
                        ChangeReadiness(actor, actor, actor.ArtifactValue);
                    }
                    if (effect == "nonattack_low_ally_heal")
                    {
                        var recipient = LowestHealthAlly(actor);
                        if (recipient.Health < recipient.MaximumHealth)
                        {
                            ShowArtifact(actor);
                            Heal(actor, recipient, recipient.MaximumHealth, actor.ArtifactValue, 0);
                        }
                    }
                    return;
                }
                var target = singleTarget ? targets[0] : null;
                switch (effect)
                {
                    case "attack_speed_stack":
                        IncrementArtifactStack(actor, 10);
                        break;
                    case "turn_start_attack_crit_stack":
                        SetArtifactCounter(actor, ArtifactCounter.Stack, 0);
                        break;
                    case "single_attack_reduce_readiness":
                        if (target?.Alive == true && CheckEffect(actor, target, null, Basis, hits[target.Id], true, true, false))
                        {
                            ShowArtifact(actor);
                            ChangeReadiness(actor, target, -actor.ArtifactValue);
                        }
                        break;
                    case "attack_cleanse":
                        if (actor.Statuses.Any(item => IsHarmful(item.Kind)) && Roll(random, actor.ArtifactValue))
                            CleanseArtifact(actor, actor);
                        break;
                    case "attack_stun":
                        foreach (var victim in targets.Where(unit => unit.Alive && hits.ContainsKey(unit.Id)))
                            TryArtifactDebuff(actor, victim, BattleStatusKind.Stun, 1, 0);
                        break;
                    case "attack_low_ally_heal":
                        if (lifestealBasis > 0)
                        {
                            ShowArtifact(actor);
                            Heal(actor, LowestHealthAlly(actor), lifestealBasis, actor.ArtifactValue, 0);
                        }
                        break;
                    case "sigurd":
                        if (2L * actor.Health <= actor.MaximumHealth && lifestealBasis > 0)
                        {
                            ShowArtifact(actor);
                            Heal(actor, actor, lifestealBasis,
                                actor.Source.Artifact.SecondaryEffectAt(actor.Source.ArtifactLevel), 0);
                        }
                        break;
                    case "basic_repeat":
                        if (target?.Alive == true && program.Row.slot == 1 && origin != BattleActionOrigin.ExtraAttack &&
                            !actor.TriggeredTurnEffects.Contains(actor.Source.Artifact.Id) && CanReact(actor) &&
                            Roll(random, actor.ArtifactValue))
                        {
                            MarkArtifactForTurn(actor);
                            ShowArtifact(actor);
                            CastBasic(actor, target, BattleActionOrigin.ExtraAttack);
                        }
                        break;
                }
            }

            private int ArtifactDamageBonus(Unit actor, Unit target, int slot)
            {
                int bonus = actor.ArtifactEffect switch
                {
                    "basic_skill_damage" when slot == 1 => actor.ArtifactValue,
                    "high_target_health_damage" when 2L * target.Health > target.MaximumHealth => actor.ArtifactValue,
                    "debuffed_target_damage" when target.Statuses.Any(item => IsHarmful(item.Kind)) => actor.ArtifactValue,
                    _ => 0
                };
                return bonus + target.Strength(BattleStatusKind.Targeted) + target.Strength(BattleStatusKind.Laceration);
            }

            private (Unit Holder, int Strength) DamageShareHolder(Unit target)
            {
                (Unit Holder, int Strength) best = default;
                foreach (var ally in Allies(target))
                {
                    if (ally == target) continue;
                    int strength = Math.Max(ShareStrength(ally), IntrinsicShareStrength(ally, target));
                    if (strength > best.Strength) best = (ally, strength);
                }
                return best;
            }

            // attacker、holder 为 Unit 攻击者与分摊者，shared、strength 为 int 分摊量与万分比，defeated 为本次施法击杀 ID 集。返回 void。
            private void ApplyArtifactDamageShare(Unit attacker, Unit holder, int shared, int strength, HashSet<string> defeated)
            {
                if (holder.ArtifactEffect == "aurius" && holder.ArtifactValue == strength) ShowArtifact(holder);
                int before = holder.Health;
                var result = ProjectDamage(attacker, holder, shared, BattleHitKind.None);
                if (currentRulesVersion <= BattlePreviewFactory.CappedImmortalRulesVersion || defeated == null)
                {
                    if (!holder.Alive) ResolveEnemyDefeats(attacker, 1);
                    return;
                }
                // 即使本次伤害后立即苏醒，也已发生一次真实阵亡。统一在技能结束时结算击杀被动和神器。
                if (attacker.Side != holder.Side && before > 0 && result.HealthLost >= before) defeated.Add(holder.Id);
            }

            private decimal EffectiveDefense(Unit target) => target.DefenseWithAura(
                units.Any(ally => ally.Alive && ally.Side == target.Side && ally.ArtifactEffect == "aurius") ? 1000 : 0);
            private int ResistanceAura(Unit target) => Allies(target).Where(ally => ally.ArtifactEffect == "start_resistance_stack")
                .Sum(ally => ally.ArtifactValue * ally.Counter(ArtifactCounter.Stack)) + AlliedAura(target, "allied_resistance_aura");
            private int BasketAttackDuringDual(Unit actor) => units.Any(unit => unit.Alive && unit.Side == actor.Side &&
                unit.Id == activeActorId && unit != actor && unit.ArtifactEffect == "allies_dual_attack") ? 2000 : 0;
            private int DualBonus(Unit helper, Unit actor) => helper.Source.ImprintDualChance + helper.Bonuses.NativeDualChance + helper.SetCount("unity") * 800 +
                helper.Aura("team_dual") + (helper.ArtifactEffect == "off_turn_attack_dual" || helper.ArtifactEffect == "crimson_moon" ? helper.ArtifactValue : 0) +
                (actor.ArtifactEffect == "allies_dual_attack" ? actor.ArtifactValue : 0);

            private static Unit LowestHealthAlly(Unit[] allies) =>
                allies.OrderBy(unit => unit.Health / (decimal)unit.MaximumHealth)
                    .ThenBy(unit => unit.Source.Slot.Position).First();
            private Unit LowestHealthAlly(Unit origin) => LowestHealthAlly(Allies(origin));

            /// <summary>神器减益独立检查免疫、触发概率和效果抗性，忽略本次技能的闪避结果。</summary>
            /// <param name="actor">Unit，神器持有者。</param>
            /// <param name="target">Unit，本次攻击实际作用的目标。</param>
            /// <param name="kind">BattleStatusKind，神器施加的减益种类。</param>
            /// <param name="turns">int，持续回合数。</param>
            /// <param name="strength">int，减益强度，按状态定义取值。</param>
            /// <returns>void，无返回值，判定成功时记录神器触发并施加状态。</returns>
            private void TryArtifactDebuff(Unit actor, Unit target, BattleStatusKind kind, int turns, int strength)
            {
                if (!CheckEffect(actor, target, kind, actor.ArtifactValue, BattleHitKind.None, true, true, false)) return;
                ShowArtifact(actor);
                ApplyStatus(actor, target, kind, turns, strength);
            }

            private void AwardArtifactTurn(Unit actor)
            {
                ShowArtifact(actor);
                Changes.Add(BattleChange.ExtraTurn(actor.Id));
            }

            private void ReduceArtifactCooldowns(Unit holder, Unit target)
            {
                var ids = target.Source.Form.SkillIds
                    .Where(id => target.Cooldowns.GetValueOrDefault(id) > 0 && !IsCooldownImmune(id)).ToArray();
                if (ids.Length == 0) return;
                ShowArtifact(holder);
                foreach (var id in ids) ChangeCooldown(holder, target, id, -1);
            }

            private void MarkArtifactForTurn(Unit actor)
            {
                string key = actor.Source.Artifact.Id;
                actor.TriggeredTurnEffects.Add(key);
                Changes.Add(BattleChange.MarkTurnEffect(actor.Id, key));
            }

            private void CleanseArtifact(Unit actor, Unit target)
            {
                var debuff = target.Statuses.FirstOrDefault(item => IsHarmful(item.Kind));
                if (debuff == null) return;
                ShowArtifact(actor);
                target.Statuses.Remove(debuff);
                Changes.Add(BattleChange.RemoveStatus(actor.Id, target.Id, debuff));
            }

            // actor 为 Unit 持有者，maximum、gain 为 int 上限与本次叠层数。返回 void，按触发当时的层数显示，避免读到回合末重置值。
            private void IncrementArtifactStack(Unit actor, int maximum, int gain = 1)
            {
                int current = actor.Counter(ArtifactCounter.Stack);
                if (gain <= 0 || current >= maximum) return;
                int next = Math.Min(maximum, current + gain);
                SetArtifactCounter(actor, ArtifactCounter.Stack, next);
                // 降低系数、一次性标记也复用 Stack，只有可叠加的正向效果显示层数。
                int stacks = maximum == 1 || actor.ArtifactEffect is "valor" or "circus" or "goddess"
                    ? 0 : actor.ArtifactEffect == "sepulcrum" ? next + 1 : next;
                ShowArtifact(actor, stacks);
            }

            private void SetArtifactCounter(Unit actor, ArtifactCounter counter, int value)
            {
                actor.ArtifactCounters[counter] = value;
                Changes.Add(BattleChange.SetArtifactCounter(actor.Id, counter, value));
            }

            private HashSet<Unit> announcedArtifactHolders;

            /// <summary>同一行动中多目标触发只提示一次，追加攻击与反击各自独立。</summary>
            /// <param name="actor">Unit，实际触发神器的持有者。</param>
            /// <param name="stacks">int，叠加后的层数，其余触发传零。</param>
            /// <param name="atImpact">bool，参与该目标本次伤害计算的神器随命中显示。</param>
            /// <returns>void，首次触发时将持有者和神器标识写入事件列表。</returns>
            private void ShowArtifact(Unit actor, int stacks = 0, bool atImpact = false)
            {
                announcedArtifactHolders ??= new HashSet<Unit>();
                if (!announcedArtifactHolders.Add(actor)) return;
                bool current = currentRulesVersion > BattlePreviewFactory.LegacyReactionRulesVersion;
                Changes.Add(BattleChange.TriggerArtifact(actor.Id, actor.Source.Artifact.Id,
                    current ? stacks : 0, current && atImpact));
            }
        }
    }
}
