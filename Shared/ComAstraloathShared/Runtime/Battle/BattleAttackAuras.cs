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

                public AttackAuras(Execution execution, bool allTargets)
                {
                    rows = new Dictionary<string, (int, int, int)>(StringComparer.Ordinal);
                    foreach (var unit in execution.units)
                    {
                        int defense = execution.units.Any(ally => ally.Alive && ally.Side == unit.Side &&
                            ally.ArtifactEffect == "aurius") ? 1000 : 0;
                        rows.Add(unit.Id, (execution.DamageReduction(unit, allTargets, BattleHitKind.Normal),
                            execution.DamageReduction(unit, allTargets, BattleHitKind.Critical), defense));
                    }
                }

                public int Reduction(Unit target, BattleHitKind hit) =>
                    hit == BattleHitKind.Critical ? rows[target.Id].Critical : rows[target.Id].Normal;

                public int Defense(Unit target) => rows[target.Id].Defense;
            }

            private decimal EffectiveDefense(Unit target, AttackAuras auras) =>
                auras == null ? EffectiveDefense(target) : target.DefenseWithAura(auras.Defense(target));
        }
    }
}
