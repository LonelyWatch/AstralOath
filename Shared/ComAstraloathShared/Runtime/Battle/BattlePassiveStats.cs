using System;
using System.Collections.Generic;
using System.Linq;
using static AstralOath.Shared.Battle.EpicSevenCombatMath;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver
    {
        long IBattleSpeedResolver.SpeedBonus(BattleUnit unit, int currentHealth, int maximumHealth)
        {
            int bonus = 0;
            foreach (string id in unit.Form.SkillIds)
            {
                if (!skills.TryGetValue(id, out var passive)) continue;
                foreach (var row in passive.Effects.Where(effect => effect.phase == "passive" && effect.operation == "missing_health_stats"))
                    bonus = Math.Max(bonus, row.value + ModifiersFor(unit.InstanceId, passive).PassiveStatBp);
            }
            return (long)unit.Stats.Speed * bonus * (maximumHealth - currentHealth) / maximumHealth / Basis;
        }

        private sealed partial class Execution
        {
            private int PassiveEvasion(Unit target) => target.Bonuses.PassiveEvasion +
                (2L * target.Health >= target.MaximumHealth ? target.Bonuses.HighHealthEvasion : 0) +
                Allies(target).Where(ally => ally != target).Select(ally => ally.Bonuses.AllyEvasion).DefaultIfEmpty(0).Max();

            private void ReduceAllCooldowns(Unit actor, int turns)
            {
                foreach (string id in actor.Source.Form.SkillIds)
                    if (actor.Cooldowns.GetValueOrDefault(id) > 0 && !IsCooldownImmune(id))
                        ChangeCooldown(actor, actor, id, -turns);
            }

            private void TrySelfRevive(Unit target)
            {
                var passive = Passives(target).FirstOrDefault(program =>
                    target.Cooldowns.GetValueOrDefault(program.Row.id) == 0 &&
                    program.Effects.Any(effect => effect.phase == "on_defeated" && effect.operation == "self_revive"));
                if (passive == null) return;
                var row = passive.Effects.Single(effect => effect.phase == "on_defeated" && effect.operation == "self_revive");
                var modifiers = owner.ModifiersFor(target, passive);
                Revive(target, target, Math.Min(Basis, row.value + modifiers.PassiveStatBp), () =>
                {
                    ChangeCooldown(target, target, passive.Row.id, Math.Max(0, passive.Row.cooldownTurns - modifiers.CooldownTurns));
                    foreach (var effect in passive.Effects.Where(effect => effect.phase == "on_defeated" && effect.operation != "self_revive"))
                        ApplyEffect(target, target, passive.Row, effect, modifiers, false, BattleHitKind.None, null, false);
                });
            }
        }
    }
}
