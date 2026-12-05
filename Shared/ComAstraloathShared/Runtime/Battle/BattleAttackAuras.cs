using System;
using System.Collections.Generic;
using System.Linq;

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

                public AttackAuras(Execution execution, bool allTargets, bool allEnemyTargets)
                {
                    rows = new Dictionary<string, (int, int, int)>(StringComparer.Ordinal);
                    healingReduction = execution.units.ToDictionary(unit => unit.Id, execution.HealingReduction, StringComparer.Ordinal);
                    outgoingHealing = execution.units.ToDictionary(unit => unit.Id, execution.OutgoingHealing, StringComparer.Ordinal);
                    foreach (var unit in execution.units)
                    {
                        int defense = execution.units.Any(ally => ally.Alive && ally.Side == unit.Side &&
                            ally.ArtifactEffect == "aurius") ? 1000 : 0;
                        rows.Add(unit.Id, (execution.DamageReduction(unit, allTargets, BattleHitKind.Normal, allEnemyTargets),
                            execution.DamageReduction(unit, allTargets, BattleHitKind.Critical, allEnemyTargets), defense));
                    }
                }

                public int Reduction(Unit target, BattleHitKind hit) =>
                    hit == BattleHitKind.Critical ? rows[target.Id].Critical : rows[target.Id].Normal;

                public int Defense(Unit target) => rows[target.Id].Defense;

                public int HealingReduction(Unit target) => healingReduction[target.Id];
                public int OutgoingHealing(Unit attacker) => outgoingHealing[attacker.Id];
            }

            private decimal EffectiveDefense(Unit target, AttackAuras auras) =>
                auras == null ? EffectiveDefense(target) : target.DefenseWithAura(auras.Defense(target));
        }
    }
}
