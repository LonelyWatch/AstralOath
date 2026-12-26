using System;
using static AstralOath.Shared.Battle.EpicSevenCombatMath;
using System.Linq;
using System.Collections.Generic;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver
    {
        private sealed partial class Execution
        {
            private Dictionary<string, (bool BelowHalf, bool Debuffed, bool Asleep, bool Focus, BattleStatusSnapshot[] Debuffs, bool Unbuffed, bool Shielded)> castFacts;
            private AttackAuras currentAttackAuras;

            private Dictionary<string, (bool BelowHalf, bool Debuffed, bool Asleep, bool Focus, BattleStatusSnapshot[] Debuffs, bool Unbuffed, bool Shielded)> CaptureCastFacts() =>
                units.ToDictionary(unit => unit.Id, unit => (2L * unit.Health < unit.MaximumHealth,
                    unit.Statuses.Any(status => IsHarmful(status.Kind)), unit.Has(BattleStatusKind.Sleep), unit.Has(BattleStatusKind.KirisFocus),
                    unit.Statuses.Where(status => IsHarmful(status.Kind)).ToArray(), !HasBuff(unit), unit.Has(BattleStatusKind.Barrier)), StringComparer.Ordinal);

            private int ReduceReceivedHealing(Unit target, int healing) =>
                ScaleHealth(ScaleHealth(healing, Basis + Math.Max(target.Aura("shimadra"), target.Aura("team_recovery"))), Math.Max(0, Basis - (currentAttackAuras?.HealingReduction(target) ?? HealingReduction(target))));

            private int HealingReduction(Unit target)
            {
                int reduction = 0;
                foreach (var holder in units.Where(unit => unit.Alive && unit.Side != target.Side))
                foreach (var passive in Passives(holder))
                foreach (var effect in passive.Effects.Where(effect => effect.phase == "passive" &&
                    effect.operation == "healing_received_reduction"))
                    reduction = Math.Max(reduction, effect.value + owner.ModifiersFor(holder, passive).PassiveStatBp);
                return reduction;
            }

            private void ResolveEnemyNonAttackReadiness(Unit caster)
            {
                ResolveReadyNonAttack(caster);
                ResolveNonAttackProvoke(caster);
                foreach (var holder in units.Where(unit => unit.Alive && unit.Side != caster.Side && CanActivateOffTurn(unit)))
                foreach (var passive in Passives(holder))
                foreach (var effect in passive.Effects.Where(effect => effect.phase == "after_enemy_non_attack"))
                {
                    if (effect.operation != "readiness") throw new InvalidOperationException($"Unsupported non-attack effect {effect.id}.");
                    if (ConditionMet(effect, holder, holder, false) && Roll(random, effect.chanceBp))
                        ChangeReadiness(holder, holder, effect.value);
                }
            }

            private void ResolveOtherAllyAttackedReadiness(Unit attacker, Unit[] targets, HashSet<string> attacked)
            {
                foreach (var holder in units.Where(unit => unit.Alive && unit.Side != attacker.Side && CanActivateOffTurn(unit)))
                foreach (var passive in Passives(holder))
                foreach (var effect in passive.Effects.Where(effect => effect.phase == "after_ally_damaged" &&
                    effect.operation == "readiness_other_ally_attacked"))
                {
                    int count = targets.Count(unit => unit != holder && unit.Side == holder.Side && attacked.Contains(unit.Id));
                    int readiness = effect.value + owner.ModifiersFor(holder, passive).ReadinessBp;
                    for (int i = 0; i < count; i++)
                        if (Roll(random, effect.chanceBp)) ChangeReadiness(holder, holder, readiness);
                }
            }

            private void ResolveAllyDefeatCooldown(Unit holder, Unit defeated, BattleCatalogData.EffectRow effect)
            {
                if (effect.condition != "other_ally_defeated") throw new InvalidOperationException($"Unsupported ally defeat condition {effect.id}.");
                if (holder != defeated && holder.Side == defeated.Side && holder.Source.Awakenings >= 3 && CanActivateOffTurn(holder))
                    ReduceAllCooldowns(holder, effect.value);
            }

            private void CleanseDebuffedAllyGroup(Unit actor, Program passive, BattleCatalogData.EffectRow row)
            {
                var candidates = Allies(actor).Where(unit => unit.Statuses.Any(status => IsHarmful(status.Kind))).ToArray();
                var modifiers = owner.ModifiersFor(actor, passive);
                if (candidates.Length == 0 || !Roll(random, Math.Min(Basis, row.chanceBp + modifiers.ChanceBp))) return;
                var target = candidates.Length == 1 ? candidates[0] : Choose(candidates);
                foreach (var status in target.Statuses.Where(status => IsHarmful(status.Kind)).Take(row.value).ToArray())
                {
                    target.Statuses.Remove(status);
                    Changes.Add(BattleChange.RemoveStatus(actor.Id, target.Id, status));
                }
            }

            // Fixed source Carrot S2 is a cooldown group, not an active SKILLUSE.
            // Its separate incoming-attacker burn stays in the ordinary on_attacked route.
            private void ResolveReadyAttackedGroups(Unit target)
            {
                foreach (var passive in Passives(target))
                {
                    var group = passive.Effects.Where(effect => effect.phase == "on_attacked_ready").ToArray();
                    if (group.Length == 0 || target.Cooldowns.GetValueOrDefault(passive.Row.id) > 0) continue;
                    var modifiers = owner.ModifiersFor(target, passive);
                    foreach (var effect in group)
                    {
                        if (!ConditionMet(effect, target, target, false)) continue;
                        ApplyEffect(target, target, passive.Row, effect, modifiers, false, BattleHitKind.None, null, false);
                    }
                    int cooldown = Math.Max(0, passive.Row.cooldownTurns - modifiers.CooldownTurns);
                    if (cooldown > 0) ChangeCooldown(target, target, passive.Row.id, cooldown);
                }
            }
        }
    }
}
