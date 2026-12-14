using System;
using System.Collections.Generic;
using System.Linq;
using static AstralOath.Shared.Battle.EpicSevenCombatMath;

namespace AstralOath.Shared.Battle
{
    internal interface IBattleStatusSpeedResolver
    {
        long StatusSpeedBonus(BattleUnit unit, IReadOnlyList<BattleStatusSnapshot> statuses, long normalRateBp);
    }

    public sealed partial class BattleSkillResolver : IBattleStatusSpeedResolver
    {
        internal const string EnemyDefeatGatePrefix = "b06:enemy-defeat:";
        internal static bool IsEnemyDefeatGate(string key) => key.StartsWith(EnemyDefeatGatePrefix, StringComparison.Ordinal);

        long IBattleStatusSpeedResolver.StatusSpeedBonus(BattleUnit unit, IReadOnlyList<BattleStatusSnapshot> statuses, long normalRateBp)
        {
            if (!statuses.Any(status => IsHarmful(status.Kind))) return 0;
            int rate = 0;
            foreach (var id in unit.Form.SkillIds)
            {
                if (!skills.TryGetValue(id, out var program) || program.Row.target != "passive") continue;
                foreach (var row in program.Effects.Where(row => row.phase == "passive" && row.operation == "debuff_speed"))
                    rate += row.value + ModifiersFor(unit.InstanceId, program).PassiveStatBp;
            }
            long combined = (long)unit.Stats.Speed * Math.Max(0L, normalRateBp + rate) / Basis;
            long original = (long)unit.Stats.Speed * Math.Max(0L, normalRateBp) / Basis;
            return combined - original;
        }

        private sealed partial class Execution
        {
            private bool HasControlImmunity(Unit target, BattleStatusKind kind) =>
                (kind == BattleStatusKind.Stun || kind == BattleStatusKind.Sleep || kind == BattleStatusKind.Silence) &&
                Passives(target).Any(program => program.Effects.Any(row => row.phase == "passive" && row.operation == "control_immunity"));

            private void RandomEnemyStatus(Unit actor, BattleCatalogData.EffectRow effect, int chance)
            {
                var targets = units.Where(unit => unit.Alive && unit.Side != actor.Side).ToArray();
                if (targets.Length == 0 || !Roll(random, chance)) return;
                var target = targets.Length == 1 ? targets[0] : Choose(targets);
                var kind = ParseStatus(effect.status);
                if (CheckEffect(actor, target, kind, Basis, BattleHitKind.None, true, true, false))
                    ApplyStatus(actor, target, kind, effect.turns, effect.value);
            }

            private int OutgoingHealing(Unit attacker)
            {
                int rate = 0;
                foreach (var holder in units.Where(unit => unit.Alive && unit.Side == attacker.Side))
                foreach (var passive in Passives(holder))
                foreach (var effect in passive.Effects.Where(effect => effect.phase == "passive" && effect.operation == "outgoing_lifesteal"))
                    rate = Math.Max(rate, effect.value + owner.ModifiersFor(holder, passive).PassiveStatBp);
                return rate + attacker.Strength(BattleStatusKind.Lifesteal);
            }

            private void TransferCapturedDebuffs(Unit actor, Unit target, BattleCatalogData.EffectRow effect,
                int chance, BattleHitKind hit, bool ignoresResistance)
            {
                if (castFacts == null) return;
                foreach (var status in castFacts[actor.Id].Debuffs.Take(effect.value))
                {
                    if (!CheckEffect(actor, target, status.Kind, chance, hit, true, true, ignoresResistance)) continue;
                    ApplyStatus(actor, target, status.Kind, status.RemainingTurns, status.Strength, status.SourceId, preserveSource: true);
                }
            }

            private void ResolveEnemyDefeatGroup(Unit holder, Unit defeated, BattleCatalogData.EffectRow effect)
            {
                if (holder.Side == defeated.Side || !CanActivateOffTurn(holder)) return;
                string gate = EnemyDefeatGatePrefix + effect.id;
                if (!holder.TriggeredTurnEffects.Add(gate)) return;
                Changes.Add(BattleChange.MarkTurnEffect(holder.Id, gate));
                if (effect.operation == "death_readiness") ChangeReadiness(holder, holder, effect.value);
                else foreach (var ally in Allies(holder)) Heal(holder, ally, ally.MaximumHealth, effect.value, 0);
            }
        }
    }
}
