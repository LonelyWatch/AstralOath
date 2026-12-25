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
            private void ShieldLowestOther(Unit caster, BattleCatalogData.EffectRow effect)
            {
                var target = Allies(caster).Where(unit => unit != caster)
                    .OrderBy(unit => (decimal)unit.Health / unit.MaximumHealth).FirstOrDefault();
                if (target != null)
                    ApplyStatus(caster, target, BattleStatusKind.Barrier, effect.turns, ScaleHealth(caster.MaximumHealth, effect.value));
            }

            private void RespondToDarkAttack(Unit actor, Unit attacker, BattleCatalogData.EffectRow effect)
            {
                if (attacker.Side == actor.Side || attacker.Source.Element != BattleElement.Dark ||
                    !CanActivateOffTurn(actor) || !Roll(random, effect.chanceBp)) return;
                // One roll for the entire team, independent of the number of damage rows.
                foreach (var ally in Allies(actor))
                {
                    if (effect.operation == "team_heal_after_dark")
                        Heal(actor, ally, ally.MaximumHealth, effect.value, 0);
                    else
                        ApplyStatus(actor, ally, BattleStatusKind.DefenseUp, effect.turns, effect.value);
                }
            }

            // Torrent is spent by an attack even if it is not a single-target basic.
            // Spend before the after-attack phase so a kill can grant a fresh instance.
            private (int Damage, int HealthLost, int LifestealBasis) ResolveTorrent(Unit caster, Unit target, bool basic, int damage, bool defeated,
                AttackAuras auras, Dictionary<string, int> limitedDamage)
            {
                var previous = caster.Status(BattleStatusKind.Torrent);
                if (previous == null || caster.Side == target.Side) return default;
                RemoveAttackStatus(caster, BattleStatusKind.Torrent);
                if (!basic || defeated || !target.Alive || damage <= 0) return default;
                return ProjectAdditionalImpact(caster, target, ScaleHealth(damage, previous.Strength), auras, limitedDamage);
            }

            private static int PenetrationFromSpeedAdvantage(Unit caster, Unit target, int rate) =>
                (int)Math.Min(Basis, Math.Max(0m, caster.Speed - target.Speed) * rate);
        }
    }
}
