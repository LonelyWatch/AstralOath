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
            private readonly Dictionary<string, int> successfulDispels = new Dictionary<string, int>(StringComparer.Ordinal);
            private int FixedPenetrationResistance(Unit target) => Passives(target)
                .SelectMany(program => program.Effects)
                .Where(row => row.phase == "passive" && row.operation == "passive_penetration_resistance_fixed")
                .Select(row => row.value).DefaultIfEmpty(0).Max();

            private int SurvivingTeamReduction(Unit target) => Passives(target)
                .SelectMany(program => program.Effects)
                .Where(row => row.phase == "passive" && row.operation == "surviving_team_damage_reduction")
                .Select(row => row.value * Allies(target).Length).DefaultIfEmpty(0).Max();

            private decimal BorrowedAttack(Unit actor, Program program, AttackAuras auras)
            {
                int rate = SkillModifier(program, "borrow_highest_allied_attack", actor, actor, false);
                if (rate == 0) return 0m;
                decimal highest = auras?.HighestAlliedAttack(actor) ?? Allies(actor).Max(unit => EffectiveAttack(unit, auras));
                return highest * rate / Basis;
            }

            private void ResolveNonAttackProvoke(Unit enemy)
            {
                foreach (var holder in units.Where(unit => unit.Alive && unit.Side != enemy.Side && CanActivateOffTurn(unit)))
                foreach (var program in Passives(holder))
                {
                    var trigger = program.Effects.FirstOrDefault(row => row.phase == "after_enemy_non_attack_trigger" &&
                        (row.operation == "trigger_skill" || row.operation == "trigger_random_skill" || row.operation == "trigger_area_response"));
                    if (trigger == null || holder.Cooldowns.GetValueOrDefault(program.Row.id) > 0) continue;
                    // An offensive response cannot cleanse its own crowd control before triggering.
                    if (trigger.operation == "trigger_area_response")
                    {
                        if (!CanReact(holder)) continue;
                    }
                    else
                    {
                        foreach (var status in holder.Statuses.Where(status => IsHarmful(status.Kind)).ToArray())
                        {
                            holder.Statuses.Remove(status);
                            Changes.Add(BattleChange.RemoveStatus(holder.Id, holder.Id, status));
                        }
                    }
                    ChangeCooldown(holder, holder, program.Row.id,
                        Math.Max(0, program.Row.cooldownTurns - owner.ModifiersFor(holder, program).CooldownTurns));
                    TriggerSkill(holder, trigger, trigger.operation == "trigger_random_skill" ? RandomLivingEnemy(holder) : enemy);
                }
            }

            private void ResolveTeamFocus(Unit attacker, Unit[] targets, System.Collections.Generic.HashSet<string> attacked)
            {
                foreach (var holder in units.Where(unit => unit.Alive && unit.Side != attacker.Side && CanActivateOffTurn(unit)))
                foreach (var program in Passives(holder))
                foreach (var effect in program.Effects.Where(row => row.phase == "after_team_attacked" && row.operation == "focus_response"))
                {
                    int count = targets.Count(unit => unit.Side == holder.Side && attacked.Contains(unit.Id));
                    if (count == 0 || holder.Source.Resource == null) continue;
                    ChangeResource(holder, holder, count * effect.turns);
                    if (holder.ResourceAmount == holder.Source.Resource.Maximum && CanReact(holder))
                    {
                        var followup = FindProgram(holder, effect.value);
                        int castCost = ResourceCost(followup.Row, owner.ModifiersFor(holder, followup));
                        TriggerSkill(holder, effect, attacker, Math.Max(0, holder.Source.Resource.Maximum - castCost));
                    }
                }
            }

            private void ResolveEnemyBarrierSkill(Unit enemy)
            {
                if (!enemy.Alive || !enemy.Has(BattleStatusKind.Barrier)) return;
                foreach (var holder in units.Where(unit => unit.Alive && unit.Side != enemy.Side && CanReact(unit) && CanActivateOffTurn(unit)))
                foreach (var program in Passives(holder))
                {
                    var trigger = program.Effects.FirstOrDefault(row => row.phase == "after_enemy_skill_barrier" && row.operation == "trigger_skill");
                    if (trigger == null || holder.Cooldowns.GetValueOrDefault(program.Row.id) > 0) continue;
                    ChangeCooldown(holder, holder, program.Row.id,
                        Math.Max(0, program.Row.cooldownTurns - owner.ModifiersFor(holder, program).CooldownTurns));
                    TriggerSkill(holder, trigger, enemy);
                }
            }

            // 按对局规则转换敌方剩余护盾。actor、target 分别为 Unit 施法者和受击目标，limitedDamage 为 Dictionary<string,int> 本次伤害限额记录。
            // 返回 int 实际扣血量，护盾先被移除，无敌等保护再参与结算。
            private int ConvertBarrier(Unit actor, Unit target, Dictionary<string, int> limitedDamage)
            {
                if (!target.Alive || target.Side == actor.Side) return 0;
                // 普通竞技场用 PvE 的选敌规则，但防守方仍是英雄。只有旧局沿用按模式判定的转换规则。
                bool eligible = currentRulesVersion <= BattlePreviewFactory.ModeBarrierRulesVersion
                    ? mode == BattleMode.Pvp
                    : target.Source.IsHero;
                if (!eligible) return 0;
                var barrier = target.Status(BattleStatusKind.Barrier);
                if (barrier == null) return 0;
                target.Statuses.Remove(barrier);
                Changes.Add(BattleChange.RemoveStatus(actor.Id, target.Id, barrier));
                return ProjectDamage(actor, target, barrier.Strength, BattleHitKind.None, limitedDamage).HealthLost;
            }

            private void ResolveWarGodDeath(Unit holder, Unit defeated, BattleCatalogData.EffectRow effect)
            {
                if (holder == defeated || holder.Side != defeated.Side || !CanActivateOffTurn(holder)) return;
                var ultimate = FindProgram(holder, effect.value);
                int current = holder.Cooldowns.GetValueOrDefault(ultimate.Row.id);
                if (current > 0) ChangeCooldown(holder, holder, ultimate.Row.id, -current);
                ApplyStatus(holder, holder, BattleStatusKind.WarGod, 1, 5000);
            }

            private int WarGodPenetration(Unit actor, Program program) => program.Row.slot == 3 && actor.Has(BattleStatusKind.WarGod)
                ? SkillModifier(program, "war_god_penetration", actor, actor, false) : 0;

            private void ConsumeWarGod(Unit actor, Program program)
            {
                if (WarGodPenetration(actor, program) == 0) return;
                var state = actor.Status(BattleStatusKind.WarGod);
                actor.Statuses.Remove(state);
                Changes.Add(BattleChange.RemoveStatus(actor.Id, actor.Id, state));
            }

            private void ReviveRandomAlly(Unit actor, BattleCatalogData.EffectRow effect)
            {
                var fallen = units.Where(unit => unit.Side == actor.Side && !unit.Alive && !unit.Extinct &&
                    !HasPendingRevival(unit)).ToArray();
                if (fallen.Length == 0 || ReviveBlocked(actor)) return;
                var target = fallen.Length == 1 ? fallen[0] : Choose(fallen);
                bool awakened = actor.Source.Awakenings >= 3;
                Revive(actor, target, effect.value, () =>
                {
                    if (awakened) ChangeReadiness(actor, target, Basis);
                    ApplyStatus(actor, target, BattleStatusKind.SkillNullifier, 1, 0);
                });
            }

            private void CleanseOnceAfterAttacked(Unit target)
            {
                if (!CanActivateOffTurn(target)) return;
                foreach (var program in Passives(target))
                foreach (var row in program.Effects.Where(effect => effect.phase == "on_attacked_cleanse_once" && effect.operation == "cleanse"))
                {
                    if (target.Cooldowns.GetValueOrDefault(program.Row.id) > 0 || !target.Statuses.Any(status => IsHarmful(status.Kind))) continue;
                    var modifiers = owner.ModifiersFor(target, program);
                    if (!Roll(random, Math.Min(Basis, row.chanceBp + modifiers.ChanceBp))) continue;
                    ApplyEffect(target, target, program.Row, row, modifiers, false, BattleHitKind.None, null, false);
                    int cooldown = Math.Max(0, program.Row.cooldownTurns - modifiers.CooldownTurns);
                    if (cooldown > 0) ChangeCooldown(target, target, program.Row.id, cooldown);
                }
            }
        }
    }
}
