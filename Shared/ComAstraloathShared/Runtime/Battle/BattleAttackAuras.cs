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
            // Capture after before-attack effects, before the first target takes damage.
            // A nested counter, follow-up or repeat attack gets its own capture in Cast.
            private sealed class AttackAuras
            {
                private readonly Dictionary<string, (int Normal, int Critical, int Defense)> rows;
                private readonly Dictionary<string, int> healingReduction;
                private readonly Dictionary<string, int> outgoingHealing;
                private readonly Dictionary<string, int> additionalDamageReduction;
                private readonly Dictionary<string, int> resistance;
                private readonly Dictionary<string, (int Attack, int Effectiveness)> fireAuras;
                private readonly Dictionary<BattleSide, decimal> highestAlliedAttack;

                public readonly bool BlocksAllRevives;
                public readonly bool Might;

                public AttackAuras(Execution execution, bool allTargets, bool allEnemyTargets, Unit attacker)
                {
                    Might = attacker.MightReady;
                    attacker.MightReady = false;
                    BlocksAllRevives = execution.units.Any(unit => unit.Alive && unit.Bonuses.BlocksAllRevives);
                    rows = new Dictionary<string, (int, int, int)>(StringComparer.Ordinal);
                    healingReduction = execution.units.ToDictionary(unit => unit.Id, execution.HealingReduction, StringComparer.Ordinal);
                    outgoingHealing = execution.units.ToDictionary(unit => unit.Id, execution.OutgoingHealing, StringComparer.Ordinal);
                    resistance = execution.units.ToDictionary(unit => unit.Id, execution.ResistanceAura, StringComparer.Ordinal);
                    fireAuras = execution.units
                        .ToDictionary(unit => unit.Id, unit => (execution.FireAura(unit, "fire_allied_attack_aura") + execution.AlliedAura(unit, "allied_attack_aura"),
                            execution.FireAura(unit, "fire_allied_effectiveness_aura") + execution.AlliedAura(unit, "allied_effectiveness_aura")), StringComparer.Ordinal);
                    highestAlliedAttack = execution.units.Where(unit => unit.Alive).GroupBy(unit => unit.Side)
                        .ToDictionary(group => group.Key, group => group.Max(unit => execution.EffectiveAttack(unit, this)));
                    if (execution.mode == BattleMode.Pvp)
                        additionalDamageReduction = execution.units.ToDictionary(unit => unit.Id,
                            execution.AdditionalDamageReduction, StringComparer.Ordinal);
                    foreach (var unit in execution.units)
                    {
                        int defense = execution.units.Any(ally => ally.Alive && ally.Side == unit.Side &&
                            ally.ArtifactEffect == "aurius") ? 1000 : 0;
                        rows.Add(unit.Id, (execution.DamageReduction(unit, allTargets, BattleHitKind.Normal, allEnemyTargets, attacker),
                            execution.DamageReduction(unit, allTargets, BattleHitKind.Critical, allEnemyTargets, attacker), defense));
                    }
                }

                public int Reduction(Unit target, BattleHitKind hit) =>
                    hit == BattleHitKind.Critical ? rows[target.Id].Critical : rows[target.Id].Normal;

                public int Defense(Unit target) => rows[target.Id].Defense;

                public int HealingReduction(Unit target) => healingReduction[target.Id];
                public int OutgoingHealing(Unit attacker) => outgoingHealing[attacker.Id];
                public int Resistance(Unit target) => resistance[target.Id];

                public int AdditionalDamageReduction(Unit target) => additionalDamageReduction?.GetValueOrDefault(target.Id) ?? 0;

                public int Attack(Unit target) => fireAuras.GetValueOrDefault(target.Id).Attack;
                public int Effectiveness(Unit target) => fireAuras.GetValueOrDefault(target.Id).Effectiveness;
                public decimal HighestAlliedAttack(Unit target) => highestAlliedAttack.GetValueOrDefault(target.Side);
            }

            private int AdditionalDamageReduction(Unit target)
            {
                int strongest = 0;
                foreach (var holder in Allies(target))
                foreach (var passive in Passives(holder))
                foreach (var effect in passive.Effects.Where(e => e.phase == "damage_guard" && e.operation == "additional_damage_reduction"))
                    if ((effect.recipient != "self" || holder == target) && ConditionMet(effect, holder, target, false))
                        strongest = Math.Max(strongest, effect.value);
                return Math.Min(strongest, Basis);
            }

            private void ApplyCurseDamage(Unit attacked, int received, AttackAuras auras, Dictionary<string, int> limitedDamage)
            {
                foreach (var bearer in units)
                {
                    if (!bearer.Alive || bearer == attacked || bearer.Side != attacked.Side) continue;
                    var curse = bearer.Status(BattleStatusKind.Curse);
                    if (curse == null) continue;
                    var source = Get(curse.SourceId);
                    if (source == null) continue;
                    int damage = ScaleHealth(received, curse.Strength);
                    if (damage == 0) continue;
                    int healthBefore = bearer.Health;
                    int lost = ProjectAdditionalDamage(source, bearer, damage, auras, limitedDamage);
                    // ProjectDamage may already have revived the bearer after this lethal hit.
                    if (lost == healthBefore && source.Side != bearer.Side) ResolveEnemyDefeats(source, 1);
                }
            }

            private int ProjectAdditionalDamage(Unit source, Unit target, int damage, AttackAuras auras,
                Dictionary<string, int> limitedDamage = null) =>
                ProjectAdditionalImpact(source, target, damage, auras, limitedDamage).HealthLost;

            // source、target 是 Unit 来源及目标，damage 为 int 追加伤害，auras 为 AttackAuras 光环快照，limitedDamage 为本次伤害限额字典。
            // 返回含护盾的伤害、实际扣血及吸血基数。保持原命中类型，另行标明追加，避免和分摊、反射混淆。
            private (int Damage, int HealthLost, int LifestealBasis) ProjectAdditionalImpact(Unit source, Unit target, int damage, AttackAuras auras,
                Dictionary<string, int> limitedDamage = null)
            {
                if (source.SetCount("chase") > 0) damage = ScaleHealth(damage, 12000);
                int reduction = mode == BattleMode.Pvp && source.Source.IsHero
                    ? auras?.AdditionalDamageReduction(target) ?? AdditionalDamageReduction(target)
                    : 0;
                return ProjectDamage(source, target, ScaleHealth(damage, Basis - reduction), BattleHitKind.None, limitedDamage,
                    isAdditionalDamage: independentAdditionalDamage);
            }

            private int FireAura(Unit target, string operation)
            {
                if (target.Source.Element != BattleElement.Fire) return 0;
                return Allies(target).SelectMany(EquippedPrograms).SelectMany(program => program.Effects)
                    .Where(effect => effect.phase == "passive" && effect.operation == operation)
                    .Select(effect => effect.value).DefaultIfEmpty(0).Max();
            }

            private decimal EffectiveAttack(Unit target, AttackAuras auras) =>
                target.AttackWithAura(auras?.Attack(target) ?? (FireAura(target, "fire_allied_attack_aura") + AlliedAura(target, "allied_attack_aura")));

            private decimal EffectiveDefense(Unit target, AttackAuras auras) =>
                auras == null ? EffectiveDefense(target) : target.DefenseWithAura(auras.Defense(target));
        }
    }
}
