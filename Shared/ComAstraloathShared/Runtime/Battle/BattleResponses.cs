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
            private static int ChanceBonus(BattleCatalogData.EffectRow effect, Unit actor, Unit target)
            {
                if (effect.chanceBonusBp <= 0) return 0;
                var status = ParseStatus(effect.chanceBonusStatus);
                return (status == BattleStatusKind.Lovely ? actor : target)?.Has(status) == true ? effect.chanceBonusBp : 0;
            }

            private int RandomReadinessLoss(BattleCatalogData.EffectRow effect)
            {
                // The lower bound is in basis points, the upper bound in whole percent.
                if (effect.turns < 1 || effect.turns > 100 || effect.value < 0 || effect.value > effect.turns * 100)
                    throw new InvalidOperationException($"Invalid readiness reduction interval {effect.id}.");
                int count = effect.turns * 100 - effect.value + 1;
                return count == 1 ? effect.value : effect.value + (int)(random.NextUInt64() % (ulong)count);
            }

            private void CleanseTwoDebuffedAllies(Unit actor, Program program, BattleCatalogData.EffectRow effect)
            {
                var candidates = Allies(actor).Where(unit => unit.Statuses.Any(s => IsHarmful(s.Kind))).ToList();
                int count = Math.Min(2, candidates.Count);
                for (int i = 0; i < count; ++i)
                {
                    var target = candidates.Count > count - i ? Choose(candidates.ToArray()) : candidates[0];
                    candidates.Remove(target);
                    ApplyEffect(actor, target, program.Row, effect, owner.ModifiersFor(actor, program), false,
                        BattleHitKind.None, null, false);
                }
            }

            // A full-team hit is one opportunity regardless of the number of targets. The
            // passive timer belongs to its bearer, not to the hidden healing skill.
            private void ResolveTeamAreaResponse(Unit attacker)
            {
                foreach (var holder in units.Where(unit => unit.Side != attacker.Side && CanReact(unit) && CanActivateOffTurn(unit)))
                foreach (var passive in Passives(holder))
                foreach (var effect in passive.Effects)
                {
                    if (effect.phase != "after_team_aoe" || effect.operation != "trigger_skill" ||
                        holder.Cooldowns.GetValueOrDefault(passive.Row.id) > 0) continue;
                    ChangeCooldown(holder, holder, passive.Row.id, effect.turns);
                    TriggerSkill(holder, effect, holder);
                }
            }

            // attacker 为 Unit 攻击者，origin 为 BattleActionOrigin 行动来源，suppressCounter 为 bool 禁反标志。
            // countered 是 ref HashSet<string> 已反击者。返回 void，独立处理后排受击后的拉条和反击。
            private void ResolveBackRowResponse(Unit attacker, BattleActionOrigin origin, bool suppressCounter,
                ref HashSet<string> countered)
            {
                foreach (var holder in units.Where(unit => unit.Alive && unit.Side != attacker.Side && CanActivateOffTurn(unit)))
                foreach (var passive in Passives(holder))
                foreach (var effect in passive.Effects)
                {
                    if (effect.phase != "on_back_row_attacked") continue;
                    if (effect.operation == "readiness_fixed") ChangeReadiness(holder, holder, effect.value);
                    if (effect.operation != "counterattack" || suppressCounter || !IsCounterSource(origin) ||
                        !attacker.Alive || !CanCounter(holder) || countered?.Contains(holder.Id) == true ||
                        !Roll(random, effect.chanceBp)) continue;
                    countered ??= new HashSet<string>(StringComparer.Ordinal);
                    countered.Add(holder.Id);
                    CastBasic(holder, attacker, BattleActionOrigin.Counter);
                }
            }
        }
    }
}
