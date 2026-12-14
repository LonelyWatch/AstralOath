using System;
using System.Collections.Generic;
using System.Linq;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver
    {
        private sealed partial class Execution
        {
            private Unit RandomLivingEnemy(Unit actor)
            {
                var living = units.Where(other => other.Alive && other.Side != actor.Side).ToArray();
                return living.Length == 0 ? null : Choose(living);
            }

            // Consume focus through the hidden skill's normal cast cost, before another
            // attack can revisit this holder. The active third skill keeps its own timer.
            private void TriggerFullResource(Unit holder, BattleCatalogData.EffectRow effect)
            {
                if (holder.Source.Resource == null || holder.ResourceAmount != holder.Source.Resource.Maximum ||
                    !CanReact(holder) || !CanActivateOffTurn(holder)) return;
                var skill = FindProgram(holder, effect.value);
                if (ResourceCost(skill.Row, owner.ModifiersFor(holder, skill)) != holder.Source.Resource.Maximum)
                    throw new InvalidOperationException($"Invalid full-resource follow-up '{effect.id}'.");
                var target = RandomLivingEnemy(holder);
                if (target != null) TriggerSkill(holder, effect, target);
            }

            private void ReduceThirdAfterAttack(Unit holder, int turns, bool area)
            {
                var id = FindProgram(holder, 3).Row.id;
                if (holder.Cooldowns.GetValueOrDefault(id) > 0 && !IsCooldownImmune(id))
                    ChangeCooldown(holder, holder, id, area ? -turns * 2 : -turns);
            }

            // The shield has its own cooldown, independent of both cooldown reductions.
            // All direct recipients have taken damage before the barrier can be granted.
            private void GrantTeamAreaBarrier(Unit holder, Program passive, BattleCatalogData.EffectRow effect)
            {
                if (holder.Cooldowns.GetValueOrDefault(passive.Row.id) > 0 || !CanActivateOffTurn(holder)) return;
                var modifiers = owner.ModifiersFor(holder, passive);
                ChangeCooldown(holder, holder, passive.Row.id, EffectiveMaximumCooldown(holder, passive, modifiers));
                foreach (var ally in Allies(holder))
                    ApplyEffect(holder, ally, passive.Row, effect, modifiers, false, BattleHitKind.None, null, false);
            }

            private void StackSkillDamage(Unit actor, BattleCatalogData.EffectRow effect)
            {
                var kind = BattleStatusKind.SkillDamageMomentum;
                int previous = actor.Strength(kind);
                int next = Math.Min(effect.value * effect.turns, previous + effect.value);
                if (previous < next) ApplyStatus(actor, actor, kind, 1, next);
            }

            private void ResourceFromEnemyBuffs(Unit actor, int amount)
            {
                int count = 0;
                foreach (var unit in units)
                    if (unit.Alive && unit.Side != actor.Side)
                        count += unit.Statuses.Count(CountsAsBuff);
                if (count > 0) ChangeResource(actor, actor, count * amount);
            }
        }
    }
}
