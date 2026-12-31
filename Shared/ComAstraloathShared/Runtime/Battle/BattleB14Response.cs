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

            // 本次指令内使用命中事实判定反击对象，生命、封印、禁反和行动限制则在出手时重查。
            private struct IncomingAttack
            {
                internal Unit Actor;
                internal Unit[] Targets;
                internal Dictionary<string, BattleHitKind> Hits;
                internal HashSet<string> Attacked, Critical;
                internal BattleActionOrigin Origin;
                internal bool Suppressed, Area, Multiple, NonAttack, WasTaunted;
            }

            private IncomingAttack? dualAttack;

            // origin 是 BattleActionOrigin 行动来源，返回 bool 是否允许原本只监听主攻的反击来源参与判定。
            private bool IsCounterSource(BattleActionOrigin origin) =>
                origin == BattleActionOrigin.Primary || origin == BattleActionOrigin.DualAttack &&
                currentRulesVersion > BattlePreviewFactory.LegacyReactionRulesVersion;

            // attack 为 IncomingAttack，当前主攻或夹攻。claimed 为 HashSet<string>，两次攻击共用的已反击者。返回 void。
            private void ResolveCounters(IncomingAttack attack, HashSet<string> claimed)
            {
                ResolveSpecialCounters(attack, claimed);
                if (!attack.Suppressed) ResolveDirectCounters(attack, claimed, shared: true);
            }

            // attack 为 IncomingAttack，受击记录。claimed 为 HashSet<string>，旧局为空。返回 HashSet<string> 已发动特殊反击者。
            private HashSet<string> ResolveSpecialCounters(IncomingAttack attack, HashSet<string> claimed)
            {
                var countered = ResolveLightAttackPassives(attack.Actor, attack.Attacked, attack.Origin, attack.Suppressed, claimed);
                if (attack.Targets.Any(unit => unit.Source.Slot.Position == 4 && attack.Attacked.Contains(unit.Id)))
                    ResolveBackRowResponse(attack.Actor, attack.Origin, attack.Suppressed, ref countered);
                ResolveCoolingCounter(attack.Actor, attack.Targets, attack.Attacked, attack.Origin, attack.Suppressed, ref countered);
                ResolveTeamAttackResponses(attack, attack.Suppressed, ref countered,
                    countersOnly: claimed != null);
                return countered;
            }

            // attack 为 IncomingAttack，主攻或夹攻。reacted 为 HashSet<string>，特殊反击者。shared 为 bool，是否合并各来源。返回 void。
            private void ResolveDirectCounters(IncomingAttack attack, HashSet<string> reacted, bool shared)
            {
                var actor = attack.Actor;
                var countered = ResolveCriticalCounters(actor, attack.Targets, attack.Critical, shared ? reacted : null);
                foreach (var target in attack.Targets)
                {
                    if (!actor.Alive) break;
                    if (reacted?.Contains(target.Id) == true || countered.Contains(target.Id) ||
                        !attack.Hits.TryGetValue(target.Id, out var hit) || !CanCounter(target)) continue;
                    bool counterBuff = false;
                    if ((hit == BattleHitKind.Miss && ReadySkillEffect(target, "ready_evasion_counter") > 0) ||
                         RollsCounter(target, hit, out counterBuff) ||
                         (target.SetCount("counter") > 0 && Roll(random, 3000)) ||
                         (hit == BattleHitKind.Miss && target.SetCount("riposte") > 0 && Roll(random, 7000)))
                    {
                        if (shared) countered.Add(target.Id);
                        CastBasic(target, actor, BattleActionOrigin.Counter, counterBuff ? BattleStatusKind.Counter : (BattleStatusKind?)null);
                    }
                }
                if (!actor.Alive) return;
                foreach (var holder in units)
                {
                    if (holder.Side == actor.Side || !CanCounter(holder) || reacted?.Contains(holder.Id) == true ||
                        holder.ArtifactEffect != "ally_attacked_counter" ||
                        !attack.Targets.Any(target => target != holder && target.Side == holder.Side && attack.Attacked.Contains(target.Id)) ||
                        !Roll(random, holder.ArtifactValue)) continue;
                    if (shared) countered.Add(holder.Id);
                    ShowArtifact(holder);
                    CastBasic(holder, actor, BattleActionOrigin.Counter);
                    if (!shared || !actor.Alive) break;
                }
            }

            // attack 为 IncomingAttack，受击记录。countersResolved 为 bool，反击阶段是否结束。返回 HashSet<string>，仅旧版后续反击需读取。
            private HashSet<string> ResolveResponses(IncomingAttack attack, bool countersResolved)
            {
                var actor = attack.Actor;
                var attacked = attack.Attacked;
                var targets = attack.Targets;
                var origin = attack.Origin;
                // 无敌和护盾仍满足受击条件。仅禁反击的技能不阻止这些追加行动。
                if (attacked.Count != 0) ResolveTeamFocus(actor, targets, attacked);
                ReactToFollowUp(actor, origin, attacked);
                ResolveReceivedAoe(actor, attacked, attack.Area, origin);
                if (attack.Area && attacked.Count > 0) ResolveTeamAreaResponse(actor);
                ResolveAllyDamagedPassives(actor, targets, attacked, attack.Critical);
                HashSet<string> reacted = null;
                if (countersResolved)
                    ResolveTeamAttackResponses(attack, true, ref reacted, countersOnly: false);
                else
                    reacted = ResolveSpecialCounters(attack, null);
                if (origin == BattleActionOrigin.Counter) ResolveAfterCounter(actor);
                ResolveSingleAllyReadiness(actor, targets, attacked, attack.Multiple);
                ResolveOtherAllyAttackedReadiness(actor, targets, attacked);
                if (attack.NonAttack) ResolveEnemyNonAttackReadiness(actor);
                if (origin == BattleActionOrigin.Primary) ResolveAllySkillEffects(actor);
                if (origin != BattleActionOrigin.Passive) ResolveAllyAttackPassives(actor, targets, attacked);
                ResolvePoisonResponse(actor);
                if (origin != BattleActionOrigin.Passive) ResolveEnemyBarrierSkill(actor);
                return reacted;
            }

            // attack 为 IncomingAttack 受击记录，suppressed 为 bool 是否禁反，countered 是 ref HashSet<string> 已反击者。
            // countersOnly 为 bool 是否留待后续再追加。返回 void。
            private void ResolveTeamAttackResponses(IncomingAttack attack, bool suppressed,
                ref HashSet<string> countered, bool countersOnly)
            {
                if (attack.Attacked.Count == 0) return;
                var attacker = attack.Actor;
                var origin = attack.Origin;
                foreach (var holder in units)
                {
                    if (holder.Side == attacker.Side || !CanReact(holder) || !CanActivateOffTurn(holder)) continue;
                    foreach (var passive in Passives(holder))
                    foreach (var effect in passive.Effects)
                    {
                        if (effect.phase != "on_ally_attacked") continue;
                        if (effect.operation == "trigger_taunted_attack")
                        {
                            // 反击新增的挑衅不能追溯到上一次攻击，原挑衅若因施加者死亡而解除也不再触发。
                            if (!countersOnly && (currentRulesVersion <= BattlePreviewFactory.LegacyReactionRulesVersion || attack.WasTaunted) &&
                                Taunted(attacker) && units.Any(unit => unit.Alive && unit.Side == attacker.Side))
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
