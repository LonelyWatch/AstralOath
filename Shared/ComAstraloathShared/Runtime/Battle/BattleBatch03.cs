using System;
using System.Collections.Generic;
using System.Linq;
using static AstralOath.Shared.Battle.EpicSevenCombatMath;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver
    {
        // Only these intrinsic guard counters reset at actual death; other status death policies stay unchanged.
        internal static bool IsGuardStateResetOnDefeat(BattleStatusKind kind) =>
            kind == BattleStatusKind.DefenseGrowth || kind == BattleStatusKind.GuardHitCount;

        private sealed partial class Execution
        {
            // Fixed pack r4262 cs_player 103, CSP_DEF_UP .6. Existing catalog values are not rewritten here.
            private const int StandardDefenseUpBp = 6000;
            private Dictionary<Unit, BattleHitKind> pendingReceivedDefense;

            private void QueueReceivedDefense(Unit target, BattleHitKind hit)
            {
                if (!target.Alive || pendingReceivedDefense == null) return;
                if (Passives(target).Any(program => program.Effects.Any(effect => effect.phase == "on_evasion" ||
                    effect.phase == "on_attacked" && (effect.operation == "defense_on_attacked" ||
                    effect.operation == "defense_every_hits" || effect.operation == "attacked_status_proc"))))
                    pendingReceivedDefense[target] = hit;
            }

            private void FlushReceivedDefense()
            {
                if (pendingReceivedDefense == null || pendingReceivedDefense.Count == 0) return;
                var received = pendingReceivedDefense.ToArray();
                pendingReceivedDefense.Clear();
                foreach (var pair in received)
                {
                    var target = pair.Key;
                    if (!target.Alive) continue;
                    foreach (var passive in Passives(target))
                    foreach (var effect in passive.Effects.Where(effect => effect.phase == "on_attacked" ||
                        effect.phase == "on_evasion" && pair.Value == BattleHitKind.Miss))
                    {
                        var modifiers = owner.ModifiersFor(target, passive);
                        if (effect.operation == "attacked_status_proc")
                        {
                            if (target.Cooldowns.GetValueOrDefault(passive.Row.id) > 0 ||
                                !Roll(random, effect.chanceBp + modifiers.ChanceBp)) continue;
                            var status = effect.Copy();
                            status.operation = "apply_status";
                            status.chanceBp = Basis;
                            modifiers.ChanceBp = 0;
                            ApplyEffect(target, target, passive.Row, status, modifiers, false, BattleHitKind.None, null, false);
                            int cooldown = Math.Max(0, passive.Row.cooldownTurns - modifiers.CooldownTurns);
                            if (cooldown > 0) ChangeCooldown(target, target, passive.Row.id, cooldown);
                        }
                        else if (effect.phase == "on_evasion")
                            ApplyEffect(target, target, passive.Row, effect, modifiers, false, BattleHitKind.None, null, false);
                        else if (effect.operation == "defense_on_attacked")
                        {
                            int rate = effect.value + owner.ModifiersFor(target, passive).PassiveStatBp;
                            int previous = target.Strength(BattleStatusKind.DefenseGrowth);
                            int next = Math.Min(rate * effect.turns, previous + rate);
                            if (next > previous) ApplyStatus(target, target, BattleStatusKind.DefenseGrowth, 1, next);
                        }
                        else if (effect.operation == "defense_every_hits")
                        {
                            int next = target.Strength(BattleStatusKind.GuardHitCount) + 1;
                            bool trigger = next >= effect.value;
                            // A cyclic intrinsic counter replaces its value; ordinary buffs keep their stronger value.
                            int count = trigger ? 0 : next;
                            SetStatus(target, BattleStatusKind.GuardHitCount, 1, count, target.Id);
                            Changes.Add(BattleChange.ApplyStatus(target.Id, target.Id, BattleStatusKind.GuardHitCount, 1, count));
                            if (trigger)
                                foreach (var ally in Allies(target))
                                    // Fixed r4262 cs_player 103: CSP_DEF_UP = .6. The counter is a separate intrinsic state.
                                    ApplyStatus(target, ally, BattleStatusKind.DefenseUp, effect.turns, StandardDefenseUpBp);
                        }
                    }
                }
            }

            private int CriticalReflection(Unit target, BattleHitKind hit)
            {
                int rate = target.Strength(BattleStatusKind.Reflect);
                if (hit != BattleHitKind.Critical) return rate;
                foreach (var passive in Passives(target))
                foreach (var effect in passive.Effects.Where(effect => effect.phase == "passive" && effect.operation == "reflect_on_critical"))
                    rate = Math.Max(rate, effect.value + owner.ModifiersFor(target, passive).PassiveStatBp);
                // The existing Reflect path consumes received.Damage (including shield absorption), capped by effective max HP.
                return rate;
            }

            private void ResolveSingleAllyReadiness(Unit attacker, Unit[] targets, HashSet<string> attacked, bool multiTargetAttack)
            {
                if (multiTargetAttack || attacked.Count == 0) return;
                foreach (var guardian in units.Where(unit => unit.Alive && unit.Side != attacker.Side))
                {
                    if (!targets.Any(target => target != guardian && target.Side == guardian.Side && attacked.Contains(target.Id))) continue;
                    foreach (var passive in Passives(guardian))
                    foreach (var effect in passive.Effects.Where(effect => effect.phase == "after_ally_damaged" && effect.operation == "readiness_single_ally"))
                        ChangeReadiness(guardian, guardian, effect.value + owner.ModifiersFor(guardian, passive).PassiveStatBp);
                }
            }
        }
    }
}
