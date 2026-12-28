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
            // target 为 Unit 受击者，attacker 为 Unit 攻击者，hit 为 BattleHitKind 命中类型，
            // multi、area 分别为 bool 多目标、全体判定。返回 int 减伤基点。光环快照只读取当前层数。
            private static int DefenseArtifactRate(Unit target, Unit attacker, BattleHitKind hit, bool multi, bool area)
            {
                int rate = target.ArtifactValue;
                bool boss = attacker != null && (attacker.Source.MonsterRank == MonsterRank.Elite ||
                    attacker.Source.MonsterRank == MonsterRank.Boss);
                int own = target.ArtifactEffect switch
                {
                    "received_attack_damage_reduction" => rate,
                    "valor" when IsFirstArtifact(target) =>
                        Math.Max(rate / 2, rate - target.Counter(ArtifactCounter.Stack) * target.ArtifactSecondary),
                    "flag" when IsFirstArtifact(target) && target.Source.Element != BattleElement.Light &&
                        target.Source.Element != BattleElement.Dark => target.ArtifactSecondary,
                    "ezera" when boss => rate,
                    "gatekeeper" when boss && IsFirstArtifact(target) => rate,
                    "draco_plate" when hit == BattleHitKind.Critical => target.ArtifactSecondary,
                    "sepulcrum" => rate * Math.Min(3, 1 + target.Counter(ArtifactCounter.Stack)),
                    "samsara" when !multi => rate,
                    _ => 0
                };
                return area ? Math.Max(own, target.Aura("glory")) : own;
            }

            // target 为 Unit 实际受击者，reduction 为 int 已有的最高减伤基点。返回 int 合并概率减伤后的值。
            private int RollDefenseArtifact(Unit target, int reduction)
            {
                if (target.ArtifactEffect != "barthez" || reduction >= 5000 || !Roll(random, target.ArtifactValue))
                    return reduction;
                ShowArtifact(target);
                return 5000;
            }

            // attacker 为 Unit 攻击者，targets 为 Unit[] 目标，hits 保存各目标命中类型，damageDealt 保存实际扣血。
            // single、area 分别为 bool 单体和全体判定。返回 void，按实际受击目标和本次技能分别结算。
            private void ResolveArtifactDefense(Unit attacker, Unit[] targets, Dictionary<string, BattleHitKind> hits,
                Dictionary<string, int> damageDealt, bool single, bool area)
            {
                if (hits.Count == 0) return;
                int criticals = 0;
                Unit first = null;
                foreach (var target in targets)
                {
                    if (target.Side == attacker.Side || !hits.TryGetValue(target.Id, out var hit)) continue;
                    first ??= target;
                    if (hit == BattleHitKind.Critical) criticals++;
                    if (!target.Alive) continue;
                    int rate = target.ArtifactValue;
                    switch (target.ArtifactEffect)
                    {
                        case "valor" when IsFirstArtifact(target):
                            IncrementArtifactStack(target, 5);
                            break;
                        case "sepulcrum":
                            IncrementArtifactStack(target, 2);
                            break;
                        case "water_origin" when 5L * (damageDealt?.GetValueOrDefault(target.Id) ?? 0) >= target.MaximumHealth:
                            ShowArtifact(target);
                            Heal(target, target, target.MaximumHealth, 800, 0);
                            ChangeReadiness(target, target, rate);
                            break;
                        case "idol":
                            var carry = Allies(target).OrderByDescending(ally => EffectiveAttack(ally, currentAttackAuras)).First();
                            ShowArtifact(target);
                            ChangeReadiness(target, carry, rate);
                            break;
                        case "stella":
                            var afflicted = Allies(target).Where(u => u.Statuses.Any(s => IsHarmful(s.Kind))).ToArray();
                            if (afflicted.Length > 0 && Roll(random, rate)) CleanseArtifact(target, Choose(afflicted));
                            break;
                        case "rekos" when !target.TriggeredTurnEffects.Contains(target.Source.Artifact.Id):
                            MarkArtifactForTurn(target);
                            ShowArtifact(target);
                            foreach (var ally in Allies(target)) Heal(target, ally, ally.MaximumHealth, rate, 0);
                            break;
                        case "chatty" when 2L * target.Health <= target.MaximumHealth &&
                            target.Counter(ArtifactCounter.Cooldown) == 0 && Roll(random, rate):
                            SetArtifactCounter(target, ArtifactCounter.Cooldown, 2);
                            ApplyChatty(target);
                            break;
                        case "durandal":
                            ShowArtifact(target);
                            ChangeReadiness(target, target, rate +
                                (4L * target.Health <= 3L * target.MaximumHealth ? target.ArtifactSecondary : 0));
                            break;
                        case "snow_crystal" when hit != BattleHitKind.Critical &&
                            !target.TriggeredTurnEffects.Contains(target.Source.Artifact.Id):
                            MarkArtifactForTurn(target);
                            ShowArtifact(target);
                            ChangeReadiness(target, target, rate);
                            break;
                    }
                }
                if (first == null) return;
                foreach (var holder in units)
                {
                    if (!holder.Alive) continue;
                    if (holder.Side == attacker.Side)
                    {
                        if (holder.ArtifactEffect == "noctis")
                            for (int i = 0; i < criticals; i++) IncrementArtifactStack(holder, 6);
                    }
                    else if (single && holder != first && holder.ArtifactEffect == "hilag")
                    {
                        ShowArtifact(holder);
                        ChangeReadiness(holder, holder, holder.ArtifactValue);
                    }
                    else if (area && holder.ArtifactEffect == "glory" && IsFirstArtifact(holder))
                    {
                        ShowArtifact(holder);
                        Changes.Add(BattleChange.Soul(holder.Id, attacker.Side, -10));
                    }
                }
            }

            // target 为 Unit 本次受到致命伤害的角色。返回 void，已有复活效果先结算，神器每场成功至多一次。
            private void ResolveFatalArtifact(Unit target)
            {
                if (target.Counter(ArtifactCounter.Stack) != 0) return;
                if (target.ArtifactEffect == "holy_sacrifice")
                {
                    if (target.Alive || target.Extinct || HasPendingRevival(target) || ReviveBlocked(target) ||
                        !Roll(random, target.ArtifactValue)) return;
                    ShowArtifact(target);
                    SetArtifactCounter(target, ArtifactCounter.Stack, 1);
                    // 原描述未提供防护罩系数，暂按与复活量相同的生命比例处理。
                    Revive(target, target, 2500,
                        () => ApplyStatus(target, target, BattleStatusKind.Barrier, 1, ScaleHealth(target.MaximumHealth, 2500)));
                }
                else if (target.ArtifactEffect == "knowledge_seed" && Roll(random, target.ArtifactValue))
                {
                    ShowArtifact(target);
                    SetArtifactCounter(target, ArtifactCounter.Stack, 1);
                    foreach (var ally in Allies(target))
                    {
                        if (ally == target) continue;
                        var (kind, strength) = (random.NextUInt64() % 5) switch
                        {
                            0 => (BattleStatusKind.GreaterAttackUp, 7500),
                            1 => (BattleStatusKind.DefenseUp, 6000),
                            2 => (BattleStatusKind.EvasionUp, 5000),
                            3 => (BattleStatusKind.Immunity, 0),
                            _ => (BattleStatusKind.CriticalResistanceUp, 5000)
                        };
                        ApplyStatus(target, ally, kind, 2, strength);
                    }
                }
            }
        }
    }
}
