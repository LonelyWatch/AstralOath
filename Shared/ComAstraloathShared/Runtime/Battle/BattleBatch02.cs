using System;
using System.Collections.Generic;
using System.Linq;
using static AstralOath.Shared.Battle.EpicSevenCombatMath;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver
    {
        internal const string AnyDefeatCooldownPrefix = "defeat-cooldown:";
        internal const string LightAttackGatePrefix = "light-attack:";

        // 普通挑衅与转移挑衅都依赖原施加者存活，转移挑衅的攻击目标不一定是施加者。
        internal static bool IsProvoke(BattleStatusKind kind) =>
            kind == BattleStatusKind.Provoke || kind == BattleStatusKind.RedirectedProvoke;

        internal static bool IsExclusiveTimedStatus(BattleStatusKind kind) =>
            kind == BattleStatusKind.KirisFocus || kind == BattleStatusKind.Lovely;

        internal static bool IsIntrinsicStatus(BattleStatusKind kind) => kind == BattleStatusKind.AttackGrowth ||
            kind == BattleStatusKind.Phantom || kind == BattleStatusKind.CriticalCharge || kind == BattleStatusKind.DeathGrowth ||
            kind == BattleStatusKind.DefenseGrowth || kind == BattleStatusKind.GuardHitCount ||
            kind == BattleStatusKind.AttackMomentum || kind == BattleStatusKind.SpeedMomentum ||
            kind == BattleStatusKind.SkillDamageMomentum || kind == BattleStatusKind.WarGod;

        private sealed partial class Execution
        {
            private void BalanceHealth(Unit actor, Unit target)
            {
                if (actor == target) return;
                // Ratio synchronization is not healing; only the following Heal operations check Unhealable.
                Unit lower = (long)actor.Health * target.MaximumHealth < (long)target.Health * actor.MaximumHealth ? actor : target;
                Unit higher = lower == actor ? target : actor;
                int raised = (int)Math.Round((decimal)lower.MaximumHealth * higher.Health / higher.MaximumHealth,
                    MidpointRounding.AwayFromZero) - lower.Health;
                if (raised <= 0) return;
                lower.Health += raised;
                Changes.Add(BattleChange.BalanceHealth(actor.Id, lower.Id, raised));
            }

            private readonly struct PendingDeathGrowth
            {
                public readonly Unit Holder;
                public readonly int Rate, Maximum, ChangeIndex;
                public PendingDeathGrowth(Unit holder, int rate, int maximum, int changeIndex)
                { Holder = holder; Rate = rate; Maximum = maximum; ChangeIndex = changeIndex; }
            }

            private List<PendingDeathGrowth> pendingDeathGrowth;

            private void ResolveActualDefeat(Unit defeated)
            {
                defeated.Statuses.RemoveAll(status => IsResetOnDefeat(status.Kind));
                // 同一指令内的追击和复活会先读取推演状态，移除事件由 BattleMatch 在阵亡时发出。
                if (releaseProvokeOnDefeat)
                    foreach (var recipient in units)
                        recipient.Statuses.RemoveAll(status => status.SourceId == defeated.Id && IsProvoke(status.Kind));
                // Capture eligible living listeners at the actual death, before any immediate revive.
                foreach (var holder in units.Where(unit => unit.Alive))
                foreach (var program in Passives(holder))
                {
                    ResolveAnyDefeatPassive(holder, program);
                    QueueAllyDefeat(holder, defeated, program);
                    foreach (var effect in program.Effects.Where(effect => effect.phase == "after_unit_defeated"))
                    {
                        if (effect.operation == "death_target_heal")
                        {
                            HealOnEnemyDefeat(holder, defeated, program, effect);
                            continue;
                        }
                        if (effect.operation == "war_god_ally_death")
                        {
                            ResolveWarGodDeath(holder, defeated, effect);
                            continue;
                        }
                        if (effect.operation == "reduce_cooldown_ally_death")
                        {
                            ResolveAllyDefeatCooldown(holder, defeated, effect);
                            continue;
                        }
                        if (effect.operation == "death_team_heal" || effect.operation == "death_readiness")
                        {
                            ResolveEnemyDefeatGroup(holder, defeated, effect);
                            continue;
                        }
                        if (effect.operation != "death_growth")
                            throw new InvalidOperationException($"Unsupported defeat effect {effect.id}.");
                        int rate = effect.value + owner.ModifiersFor(holder, program).PassiveStatBp;
                        var growth = new PendingDeathGrowth(holder, rate, rate * effect.turns, Changes.Count);
                        if (pendingDeathGrowth == null) ApplyDeathGrowth(growth);
                        else pendingDeathGrowth.Add(growth);
                    }
                }
            }

            private void ResolveAnyDefeatPassive(Unit holder, Program passive)
            {
                if (!CanActivateOffTurn(holder) || holder.Cooldowns.GetValueOrDefault(passive.Row.id) != 0 ||
                    !passive.Effects.Any(effect => effect.phase == "after_any_unit_defeated")) return;
                string key = AnyDefeatCooldownPrefix + passive.Row.id;
                if (!holder.TriggeredTurnEffects.Add(key)) return;
                Changes.Add(BattleChange.MarkTurnEffect(holder.Id, key));
                ChangeCooldown(holder, holder, passive.Row.id, 1);
                var modifiers = owner.ModifiersFor(holder, passive);
                foreach (var effect in passive.Effects.Where(effect => effect.phase == "after_any_unit_defeated"))
                    ApplyEffect(holder, holder, passive.Row, effect, modifiers, false, BattleHitKind.None, null, false);
            }

            private void FlushDeathGrowth()
            {
                FlushAllyDefeats();
                if (pendingDeathGrowth == null || pendingDeathGrowth.Count == 0) return;
                var growth = pendingDeathGrowth.ToArray();
                pendingDeathGrowth.Clear();
                foreach (var entry in growth) ApplyDeathGrowth(entry);
            }

            private void ApplyDeathGrowth(PendingDeathGrowth growth)
            {
                // A later death/revive resets the holder's earlier stacks and pending gains together.
                if (!growth.Holder.Alive || Changes.Skip(growth.ChangeIndex).Any(change =>
                    change.Kind == BattleFlowEventKind.UnitRevived && change.TargetId == growth.Holder.Id)) return;
                int next = Math.Min(growth.Maximum, growth.Holder.Strength(BattleStatusKind.DeathGrowth) + growth.Rate);
                ApplyStatus(growth.Holder, growth.Holder, BattleStatusKind.DeathGrowth, 1, next);
            }

            // attacker 为 Unit 攻击者，targets 为 Unit[] 目标，critical 为 HashSet<string> 被暴击者。
            // countered 为 HashSet<string> 共享反击记录，旧规则传空。返回 HashSet<string> 补入暴击反击者后的记录。
            private HashSet<string> ResolveCriticalCounters(Unit attacker, Unit[] targets, HashSet<string> critical, HashSet<string> countered)
            {
                countered ??= new HashSet<string>(StringComparer.Ordinal);
                if (critical == null || !attacker.Alive) return countered;
                foreach (var holder in units.Where(unit => unit.Side != attacker.Side && CanCounter(unit)))
                foreach (var passive in Passives(holder).Where(program => program.Effects.Any(effect =>
                    effect.phase == "on_critical_attacked" && effect.operation == "critical_counter_trigger")))
                {
                    if (!attacker.Alive || countered.Contains(holder.Id)) continue;
                    bool self = critical.Contains(holder.Id);
                    bool ally = targets.Any(unit => unit != holder && unit.Side == holder.Side && critical.Contains(unit.Id));
                    // A self critical hit takes priority when the same AoE also critically hits an ally.
                    if (self)
                        Cast(holder, passive, attacker, false, BattleActionOrigin.Counter, "critical_counter");
                    else if (ally)
                    {
                        CastBasic(holder, attacker, BattleActionOrigin.Counter);
                        var basic = FindProgram(holder, 1);
                        int soul = basic.Row.soulGain + owner.ModifiersFor(holder, basic).SoulGain;
                        if (soul > 0) Changes.Add(BattleChange.Soul(holder.Id, holder.Side, soul));
                    }
                    else continue;
                    countered.Add(holder.Id);
                }
                return countered;
            }

            private void CleanseDefenseProc(Unit target, Program passive, BattleCatalogData.EffectRow effect, Modifiers modifiers)
            {
                if (target.Cooldowns.GetValueOrDefault(passive.Row.id) > 0 ||
                    !Roll(random, Math.Min(Basis, effect.chanceBp + modifiers.ChanceBp))) return;
                // Both effects belong to one source proc and therefore share one chance roll.
                var debuff = target.Statuses.FirstOrDefault(status => IsHarmful(status.Kind));
                if (debuff != null)
                {
                    target.Statuses.Remove(debuff);
                    Changes.Add(BattleChange.RemoveStatus(target.Id, target.Id, debuff));
                }
                ApplyStatus(target, target, BattleStatusKind.DefenseUp, 2, effect.value);
                int cooldown = target.Source.Awakenings >= 3 ? 0 : passive.Row.cooldownTurns;
                if (cooldown > 0) ChangeCooldown(target, target, passive.Row.id, cooldown);
            }

            private void ResolveAlliedCriticals(Unit attacker, int count)
            {
                foreach (var holder in units.Where(unit => unit.Alive && unit.Side == attacker.Side))
                foreach (var passive in Passives(holder))
                foreach (var effect in passive.Effects.Where(effect => effect.phase == "after_ally_critical"))
                {
                    if (!ConditionMet(effect, holder, holder, false)) continue;
                    if (effect.operation == "critical_charge")
                    {
                        int rate = effect.value + owner.ModifiersFor(holder, passive).PassiveStatBp;
                        int previous = holder.Strength(BattleStatusKind.CriticalCharge);
                        int next = (int)Math.Min((long)rate * effect.turns, (long)previous + (long)rate * count);
                        ApplyStatus(holder, holder, BattleStatusKind.CriticalCharge, effect.turns, next);
                    }
                    else if (effect.operation == "readiness_fixed")
                        ChangeReadiness(holder, holder, effect.value * count);
                    else throw new InvalidOperationException($"Unsupported allied critical effect {effect.id}.");
                }
            }

            private void SpendAttackStatuses(Unit actor, Program program)
            {
                RemoveAttackStatus(actor, BattleStatusKind.WeaknessExploit);
                foreach (var effect in program.Effects.Where(effect => effect.operation == "remove_status"))
                    RemoveAttackStatus(actor, ParseStatus(effect.status));
            }

            private void RemoveAttackStatus(Unit actor, BattleStatusKind kind)
            {
                var previous = actor.Status(kind);
                if (previous == null) return;
                actor.Statuses.Remove(previous);
                Changes.Add(BattleChange.RemoveStatus(actor.Id, actor.Id, previous));
            }

            private void RestorePhantom(Unit unit)
            {
                foreach (var passive in Passives(unit))
                foreach (var effect in passive.Effects.Where(effect => effect.phase == "battle_start" &&
                    effect.operation == "apply_status" && effect.status == nameof(BattleStatusKind.Phantom)))
                    ApplyStatus(unit, unit, BattleStatusKind.Phantom, effect.turns, effect.value);
            }
        }
    }
}
