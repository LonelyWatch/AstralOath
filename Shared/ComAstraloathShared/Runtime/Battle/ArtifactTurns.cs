using System;
using System.Linq;
using static AstralOath.Shared.Battle.EpicSevenCombatMath;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver
    {
        private sealed partial class Execution
        {
            /// <summary>处理首次入场及跨波重置，不清除已消耗的整场限次标记。</summary>
            /// <param name="holder">Unit，存活的神器持有者。</param>
            /// <param name="phase">string，首次战斗或下一波开始。</param>
            /// <returns>void，按佩戴者结算开局效果。</returns>
            private void OpenArtifact(Unit holder, string phase)
            {
                switch (holder.ArtifactEffect)
                {
                    case "violet_talisman" when phase == "wave_start":
                        SetArtifactCounter(holder, ArtifactCounter.Stack, 0);
                        break;
                    case "chatty":
                        ApplyChatty(holder);
                        break;
                    case "opening_team_heal":
                        HealArtifactTeam(holder);
                        break;
                    case "perlutia":
                        ShowArtifact(holder);
                        foreach (var ally in Allies(holder))
                        {
                            if (ally != holder && ally.Source.Slot.Position != 4) continue;
                            ApplyStatus(holder, ally, BattleStatusKind.Immunity, 1, 0);
                            ApplyStatus(holder, ally, BattleStatusKind.Barrier, 2,
                                ScaleHealth(holder.MaximumHealth, holder.ArtifactValue));
                        }
                        break;
                    case "guiding_light":
                        ShowArtifact(holder);
                        ApplyStatus(holder, holder, BattleStatusKind.Stealth, 1, 0);
                        break;
                }
            }

            /// <summary>在持有者行动开始时衰减冷却，结算叠层与开回合效果。</summary>
            /// <param name="actor">Unit，当前回合的行动者。</param>
            /// <returns>void，更新持有者状态并写入战斗事件。</returns>
            private void StartArtifact(Unit actor)
            {
                switch (actor.ArtifactEffect)
                {
                    case "guiding_light":
                    case "doctor_bag":
                    case "chatty":
                        int remaining = actor.Counter(ArtifactCounter.Cooldown);
                        if (remaining > 0) SetArtifactCounter(actor, ArtifactCounter.Cooldown, remaining - 1);
                        break;
                    case "violet_talisman":
                        IncrementArtifactStack(actor, 3);
                        break;
                    case "sepulcrum" when actor.Counter(ArtifactCounter.Stack) > 0:
                        SetArtifactCounter(actor, ArtifactCounter.Stack, 0);
                        break;
                    case "etica" when Roll(random, actor.ArtifactValue):
                        ReduceArtifactCooldowns(actor, actor);
                        break;
                    case "unfading_memories" when IsFirstArtifact(actor):
                        HealArtifactTeam(actor);
                        break;
                    case "order_wall":
                        int buffs = units.Where(unit => unit.Alive && unit.Side != actor.Side)
                            .Sum(unit => unit.Statuses.Count(CountsAsBuff));
                        if (buffs == 0 || !Roll(random, Math.Min(Basis, buffs * actor.ArtifactValue))) break;
                        ShowArtifact(actor);
                        ApplyStatus(actor, actor, BattleStatusKind.GreaterAttackUp, 1, 7500);
                        break;
                }
            }

            /// <summary>行动者的结束效果与对侧埃特诺斯各自结算。</summary>
            /// <param name="actor">Unit，当前回合的行动者，可能没有装备神器。</param>
            /// <returns>void，结算隐身、护盾以及敌方速攻。</returns>
            private void EndArtifact(Unit actor)
            {
                switch (actor.ArtifactEffect)
                {
                    case "justice" when Roll(random, actor.ArtifactValue):
                        ShowArtifact(actor);
                        // 使用战斗随机流，避免客户端和服务端各自抽取不同的强化。
                        var (kind, strength) = (random.NextUInt64() % 8) switch
                        {
                            0 => (BattleStatusKind.AttackUp, 5000),
                            1 => (BattleStatusKind.DefenseUp, 6000),
                            2 => (BattleStatusKind.SpeedUp, 3000),
                            3 => (BattleStatusKind.CriticalChanceUp, 5000),
                            4 => (BattleStatusKind.Barrier, ScaleHealth(actor.MaximumHealth, 1500)),
                            5 => (BattleStatusKind.Immunity, 0),
                            6 => (BattleStatusKind.ContinuousHealing, 1500),
                            _ => (BattleStatusKind.CriticalResistanceUp, 5000)
                        };
                        ApplyStatus(actor, actor, kind, 2, strength);
                        break;
                    case "guiding_light" when actor.Counter(ArtifactCounter.Cooldown) == 0 && Roll(random, actor.ArtifactValue):
                        ShowArtifact(actor);
                        SetArtifactCounter(actor, ArtifactCounter.Cooldown, 2);
                        ApplyStatus(actor, actor, BattleStatusKind.Stealth, 2, 0);
                        break;
                    case "order_wall" when Roll(random, actor.ArtifactSecondary):
                        ShowArtifact(actor);
                        ApplyStatus(actor, actor, BattleStatusKind.Stealth, 1, 0);
                        break;
                    case "monarch" when IsFirstArtifact(actor):
                        var others = Allies(actor).Where(ally => ally != actor).ToArray();
                        if (others.Length == 0) break;
                        ShowArtifact(actor);
                        ApplyStatus(actor, LowestHealthAlly(others), BattleStatusKind.Barrier, 2,
                            ScaleHealth(actor.MaximumHealth, actor.ArtifactSecondary));
                        break;
                }
                // 每名行动者只产生一次回合结束，在此按持有人各判定一次，与减益的个数无关。
                foreach (var holder in units)
                {
                    if (!holder.Alive || holder.Side == actor.Side || holder.ArtifactEffect != "eternus" ||
                        !Allies(holder).Any(ally => ally.Statuses.Any(status => IsHarmful(status.Kind)))) continue;
                    ShowArtifact(holder);
                    ChangeReadiness(holder, holder, holder.ArtifactValue);
                }
            }

            /// <summary>非攻击技能完成后独立处理自身神器与敌方雷天一剑。</summary>
            /// <param name="actor">Unit，技能施放者。</param>
            /// <returns>void，写入技能冷却、灵魂、状态和行动条变化。</returns>
            private void NonAttackArtifact(Unit actor)
            {
                switch (actor.ArtifactEffect)
                {
                    case "border_coin":
                        IncrementArtifactStack(actor, 3);
                        break;
                    case "spirit_breath" when Roll(random, actor.ArtifactValue):
                        ReduceArtifactCooldowns(actor, actor);
                        break;
                    case "doctor_bag" when actor.Counter(ArtifactCounter.Cooldown) == 0:
                        ShowArtifact(actor);
                        SetArtifactCounter(actor, ArtifactCounter.Cooldown, 3);
                        foreach (var ally in Allies(actor)) CleanseArtifact(actor, ally);
                        HealArtifactTeam(actor);
                        break;
                    case "dragon_legacy":
                        if (actor.Counter(ArtifactCounter.Stack) == 0)
                        {
                            SetArtifactCounter(actor, ArtifactCounter.Stack, 1);
                            foreach (var ally in Allies(actor)) ReduceArtifactCooldowns(actor, ally);
                        }
                        if (!Roll(random, actor.ArtifactValue)) break;
                        ShowArtifact(actor);
                        ApplyStatus(actor, actor, BattleStatusKind.CriticalDamageUp, 2, 5000);
                        break;
                    case "observer":
                        ShowArtifact(actor);
                        ChangeReadiness(actor, actor, actor.ArtifactValue);
                        if (actor.Counter(ArtifactCounter.Stack) != 0) break;
                        SetArtifactCounter(actor, ArtifactCounter.Stack, 1);
                        Changes.Add(BattleChange.Soul(actor.Id, actor.Side, BattleFlowRules.SoulPerSlot));
                        break;
                    case "silver_rain":
                        var strongest = Allies(actor).Where(ally => ally != actor)
                            .OrderByDescending(ally => EffectiveAttack(ally, currentAttackAuras))
                            .ThenBy(ally => ally.Source.Slot.Position).FirstOrDefault();
                        if (strongest == null || !Roll(random, actor.ArtifactValue)) break;
                        ShowArtifact(actor);
                        ApplyStatus(actor, strongest, BattleStatusKind.AttackUp, 2, 5000);
                        break;
                    case "dignus":
                        ShowArtifact(actor);
                        SetArtifactCounter(actor, ArtifactCounter.Stack, 1);
                        ApplyStatus(actor, actor, BattleStatusKind.Barrier, 2,
                            ScaleHealth(EffectiveAttack(actor, currentAttackAuras), actor.ArtifactValue));
                        break;
                }
                foreach (var holder in units)
                {
                    if (!holder.Alive || holder.Side == actor.Side || holder.ArtifactEffect != "storm_sword" ||
                        holder.TriggeredTurnEffects.Contains(holder.Source.Artifact.Id)) continue;
                    MarkArtifactForTurn(holder);
                    ShowArtifact(holder);
                    ChangeReadiness(holder, holder, holder.ArtifactValue);
                    if (Roll(random, holder.ArtifactSecondary))
                        ApplyStatus(holder, holder, BattleStatusKind.AttackUp, 1, 5000);
                }
            }

            /// <summary>逐人使用目标自身最大生命值和受疗修正，满血不产生空治疗。</summary>
            /// <param name="holder">Unit，提供治疗效果的神器佩戴者。</param>
            /// <returns>void，结算全体存活且有缺血的友军。</returns>
            private void HealArtifactTeam(Unit holder)
            {
                foreach (var ally in Allies(holder))
                {
                    if (ally.Health >= ally.MaximumHealth) continue;
                    ShowArtifact(holder);
                    Heal(holder, ally, ally.MaximumHealth, holder.ArtifactValue, 0);
                }
            }

            /// <summary>柴迪开局和受击共用护盾，开局不占用受击冷却。</summary>
            /// <param name="holder">Unit，柴迪佩戴者。</param>
            /// <returns>void，按当前攻击力施加持续两回合的护盾。</returns>
            private void ApplyChatty(Unit holder)
            {
                ShowArtifact(holder);
                ApplyStatus(holder, holder, BattleStatusKind.Barrier, 2, ScaleHealth(EffectiveAttack(holder, currentAttackAuras), Basis));
            }
        }
    }
}
