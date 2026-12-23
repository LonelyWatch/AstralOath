using System;
using System.Collections.Generic;
using System.Linq;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver
    {
        internal static bool IsResetOnDefeat(BattleStatusKind kind) => IsGuardStateResetOnDefeat(kind) ||
            kind == BattleStatusKind.AttackMomentum || kind == BattleStatusKind.SpeedMomentum ||
            kind == BattleStatusKind.SkillDamageMomentum || kind == BattleStatusKind.WarGod || kind == BattleStatusKind.Torrent;

        private sealed partial class Execution
        {
            private sealed class PendingCasterAttack
            {
                internal readonly Unit Actor;
                internal readonly HashSet<string> Attacked;
                internal readonly Dictionary<string, BattleHitKind> Hit;
                internal readonly BattleActionOrigin Origin;
                internal readonly Func<bool> Critical;
                internal readonly Unit SingleTarget;
                internal PendingCasterAttack(Unit actor, HashSet<string> attacked, Dictionary<string, BattleHitKind> hit,
                    BattleActionOrigin origin, Func<bool> critical, Unit singleTarget)
                { Actor = actor; Attacked = attacked; Hit = hit; Origin = origin; Critical = critical; SingleTarget = singleTarget; }
            }
            private PendingCasterAttack pendingCasterAttack;

            /// <summary>结算施法者待处理的单攻神器和被动，确保追加攻击能读取本次施加的减益。无参数。</summary>
            /// <returns>void，无返回值，结果写入当前战斗的状态与事件列表。</returns>
            private void FlushCasterAttackPassives()
            {
                var pending = pendingCasterAttack;
                // A before-damage nested action must not consume the parent's future attack callback.
                if (pending == null || pending.Attacked.Count == 0) return;
                pendingCasterAttack = null;
                // Close the single hit before a nested attack samples its target's debuffs.
                // Consuming the pending callback first keeps the parent from rolling twice.
                var target = pending.SingleTarget;
                if (pending.Actor.Alive && pending.Actor.ArtifactEffect == "single_attack_target_mark" &&
                    target?.Alive == true && pending.Hit.ContainsKey(target.Id))
                    TryArtifactDebuff(pending.Actor, target, BattleStatusKind.Targeted, 2, 1500);
                ResolveCasterAttackPassives(pending.Actor, pending.Attacked, pending.Hit, pending.Origin, pending.Critical());
            }

            private void StackMomentum(Unit actor, Unit target, BattleCatalogData.EffectRow effect, Modifiers modifiers)
            {
                var kind = effect.operation == "stack_attack_momentum" ? BattleStatusKind.AttackMomentum : BattleStatusKind.SpeedMomentum;
                if (ParseStatus(effect.status) != kind) throw new InvalidOperationException("Momentum operation/status mismatch.");
                int rate = effect.value + modifiers.PassiveStatBp;
                int previous = target.Strength(kind), next = Math.Min(rate * effect.turns, previous + rate);
                // Effect turns is a maximum stack count, while the intrinsic sentinel never ticks down.
                if (next > previous) ApplyStatus(actor, target, kind, 1, next);
            }

            private void ReduceDebuffDurations(Unit actor, Unit target, int reduction)
            {
                foreach (var status in target.Statuses.Where(status => IsHarmful(status.Kind)).ToArray())
                {
                    if (status.RemainingTurns > reduction) UpdateStatusDuration(actor, target, status, -reduction);
                    else
                    {
                        target.Statuses.Remove(status);
                        Changes.Add(BattleChange.RemoveStatus(actor.Id, target.Id, status));
                    }
                }
            }

            private void ResolveCasterAttackPassives(Unit actor, HashSet<string> attacked,
                Dictionary<string, BattleHitKind> hit, BattleActionOrigin origin, bool critical)
            {
                if (!actor.Alive || attacked.Count == 0) return;
                bool didHit = hit.Values.Any(kind => kind != BattleHitKind.Miss);
                foreach (var passive in Passives(actor))
                foreach (var effect in passive.Effects.Where(effect => effect.phase == "after_caster_attack"))
                foreach (var target in Recipients(effect.recipient, actor, System.Array.Empty<Unit>()))
                {
                    if (!ConditionMet(effect, actor, target, false, attackCritical: critical,
                        speedBuffed: actor.HasSpeedBuff, origin: origin, attackHit: didHit)) continue;
                    ApplyEffect(actor, target, passive.Row, effect, owner.ModifiersFor(actor, passive), false,
                        BattleHitKind.None, null, false);
                }
            }
        }
    }
}
