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
            private BattleCatalogData.EffectRow ChooseWeightedAttack(Program skill, bool burn)
            {
                var options = skill.WeightedAttacks;
                if (options.Length == 0) return null;
                if (burn) return options[options.Length - 1];
                int roll = (int)(random.NextUInt64() % Basis);
                foreach (var option in options)
                {
                    roll -= option.chanceBp;
                    if (roll < 0) return option;
                }
                throw new InvalidOperationException($"Invalid attack weights for {skill.Row.id}.");
            }

            private void InitializePassiveStats(Unit unit)
            {
                foreach (var program in Passives(unit))
                foreach (var stat in program.Effects.Where(e => e.phase == "passive"))
                {
                    int bonus = stat.value + owner.ModifiersFor(unit, program).PassiveStatBp;
                    switch (stat.operation)
                    {
                        case "block_all_revive": unit.BlocksAllRevives = true; break;
                        case "passive_hit_chance": unit.PassiveHitChance += bonus; break;
                        case "block_enemy_revive": unit.BlocksEnemyRevives = true; break;
                        case "normal_hit_only": unit.NormalHitsOnly = true; break;
                        case "defense_penetration": unit.PassivePenetration += stat.value; break;
                        case "passive_attack": unit.HighHealthAttack += bonus; break;
                        case "debuff_attack": unit.DebuffedAttackBonus += bonus; break;
                        case "debuff_speed": unit.DebuffedSpeedBonus += bonus; break;
                        case "passive_attack_fixed": unit.FixedAttackBonus += bonus; break;
                        case "passive_critical_resistance_fixed": unit.PassiveCriticalResistance += stat.value; break;
                        case "passive_effect_resistance_fixed": unit.FixedEffectResistance += stat.value; break;
                        case "passive_dual_chance": unit.NativeDualChance += bonus; break;
                        case "passive_dual_chance_fixed": unit.NativeDualChance += stat.value; break;
                        case "passive_defense": unit.LowHealthDefense += bonus; break;
                        case "passive_critical_chance_fixed": unit.PassiveCriticalChance += stat.value; break;
                        case "passive_critical_chance": unit.PassiveCriticalChance += bonus; break;
                        case "passive_critical_resistance": unit.PassiveCriticalResistance += bonus; break;
                        case "passive_evasion_fixed": unit.PassiveEvasion = Math.Max(unit.PassiveEvasion, stat.value); break;
                        case "evasion_above_half": unit.HighHealthEvasion = Math.Max(unit.HighHealthEvasion, stat.value); break;
                        case "passive_evasion": unit.PassiveEvasion = Math.Max(unit.PassiveEvasion, bonus); break;
                        case "ally_evasion": unit.AllyEvasion = Math.Max(unit.AllyEvasion, stat.value); break;
                        case "missing_health_stats": unit.MissingHealthStats = Math.Max(unit.MissingHealthStats, bonus); break;
                        case "enemy_evasion_reduction": unit.EnemyEvasionReduction = Math.Max(unit.EnemyEvasionReduction, bonus); break;
                    }
                }
            }

            private int EnemyEvasionPenalty(Unit target)
            {
                int highest = 0;
                foreach (var opponent in units)
                    if (opponent.Alive && opponent.Side != target.Side)
                        highest = Math.Max(highest, opponent.EnemyEvasionReduction);
                return highest;
            }

            private void CleanseAtTurnStart(Unit actor)
            {
                foreach (var passive in Passives(actor))
                foreach (var row in passive.Effects.Where(e => e.phase == "turn_start" &&
                    (e.operation == "cleanse" || e.operation == "cleanse_debuffed_ally_group")))
                {
                    if (row.operation == "cleanse_debuffed_ally_group")
                    {
                        CleanseDebuffedAllyGroup(actor, passive, row);
                        continue;
                    }
                    CleanseTwoDebuffedAllies(actor, passive, row);
                }
            }

            private void ResolvePoisonResponse(Unit enemy)
            {
                foreach (var actor in units.Where(u => u.Alive && u.Side != enemy.Side && CanActivateOffTurn(u)))
                foreach (var passive in Passives(actor))
                {
                    if (!passive.RespondsToPoison || actor.Cooldowns.GetValueOrDefault(passive.Row.id) > 0 ||
                        !Allies(actor).Any(u => u.Has(BattleStatusKind.Poison) || u.Has(BattleStatusKind.Venom)) ||
                        !actor.TriggeredPassives.Add(passive.Row.id)) continue;
                    var cleanse = passive.Effects.First(e => e.phase == "after_enemy_skill" && e.operation == "cleanse");
                    ApplyEffect(actor, actor, passive.Row, cleanse, owner.ModifiersFor(actor, passive), false,
                        BattleHitKind.None, null, false);
                    int cd = passive.Row.cooldownTurns - owner.ModifiersFor(actor, passive).CooldownTurns;
                    if (cd > 0) ChangeCooldown(actor, actor, passive.Row.id, cd);
                    Cast(actor, passive, actor, false, BattleActionOrigin.Passive, "after_enemy_skill");
                }
            }
        }
    }
}
