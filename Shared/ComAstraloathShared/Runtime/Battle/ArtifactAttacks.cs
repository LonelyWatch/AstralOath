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
            // 在最后一击之后按目标结算。额外伤害复用行动的光环快照，规则 42 起独立限伤，不递归发动攻击。
            private void AfterArtifactAttack(Unit actor, Program program, Unit[] targets,
                IReadOnlyDictionary<string, BattleHitKind> hits, HashSet<string> defeated, BattleActionOrigin origin,
                bool single, bool area, Dictionary<string, int> limitedDamage, AttackAuras auras)
            {
                if (!actor.Alive) return;
                if (hits.Count == 0 && origin == BattleActionOrigin.Primary && !program.Effects.Any(e => e.operation == "damage"))
                    NonAttackArtifact(actor);
                if (actor.Source.Artifact == null) return;
                var effect = actor.ArtifactEffect;
                int value = actor.ArtifactValue, secondary = actor.ArtifactSecondary;
                bool primary = origin == BattleActionOrigin.Primary;
                if (effect == "creation" && primary && !IsCooldownImmune(program.Row.id))
                {
                    int turns = actor.Cooldowns.GetValueOrDefault(program.Row.id);
                    if (turns > 0 && Roll(random, value))
                    {
                        ShowArtifact(actor);
                        ChangeCooldown(actor, actor, program.Row.id, -turns);
                    }
                }
                if (hits.Count == 0) return;
                bool basic = program.Row.slot == 1 || program.ReplacesBasicCounter;
                foreach (var victim in targets)
                {
                    if (!victim.Alive || !hits.TryGetValue(victim.Id, out var hit)) continue;
                    switch (effect)
                    {
                        case "drink" when area:
                        case "uberius":
                            if (Roll(random, value))
                                BonusHit(victim, AdditionalAttackDamage(actor, victim, effect == "drink" ? 3000 : 4500, auras));
                            break;
                        case "flat_extra":
                            BonusHit(victim, value);
                            break;
                        case "fairy_tale" when origin == BattleActionOrigin.DualAttack ||
                            origin == BattleActionOrigin.Counter || origin == BattleActionOrigin.ExtraAttack:
                            RemoveOne(victim, hit);
                            BonusHit(victim, secondary);
                            break;
                        case "violin": RemoveOne(victim, hit); break;
                        case "single_steal" when single:
                            int count = victim.Statuses.Count;
                            StealBuffs(actor, victim, 1, value, hit, false);
                            if (victim.Statuses.Count < count) ShowArtifact(actor);
                            break;
                        case "single_detonate" when single:
                            if (hit != BattleHitKind.Miss && (victim.Has(BattleStatusKind.Burn) || victim.Has(BattleStatusKind.Bleed)) &&
                                Roll(random, value))
                            {
                                ShowArtifact(actor);
                                QueueDetonation(actor, victim, BattleStatusKind.Burn, 0);
                                QueueDetonation(actor, victim, BattleStatusKind.Bleed, 0);
                            }
                            break;
                        case "nature_push" when single && victim.Source.Element == BattleElement.Wind:
                            if (CheckEffect(actor, victim, null, Basis, hit, true, true, false))
                            {
                                ShowArtifact(actor);
                                ChangeReadiness(actor, victim, -value);
                            }
                            break;
                        case "single_bleed" when single:
                            Inflict(victim, hit, BattleStatusKind.Bleed, 2, value);
                            break;
                        case "ms_confille" when single && primary:
                            Inflict(victim, hit, BattleStatusKind.DefenseDown, 1, value);
                            break;
                        case "bloody_rose" when single && primary:
                            Inflict(victim, hit, BattleStatusKind.VampiricTouch, 2, secondary);
                            break;
                        case "trophy" when basic && primary:
                            Inflict(victim, hit, BattleStatusKind.Stun, 1, secondary);
                            break;
                        case "junkyard" when basic:
                            Inflict(victim, hit, BattleStatusKind.Burn, 2, value);
                            break;
                        case "sira_ren":
                            Inflict(victim, hit, ChooseStatus(new[] { BattleStatusKind.AttackDown, BattleStatusKind.HitChanceDown,
                                BattleStatusKind.Silence, BattleStatusKind.Sleep, BattleStatusKind.Poison }), 1, value);
                            break;
                        case "cradle" when single && !actor.IsOffTurn:
                            Inflict(victim, hit, ChooseStatus(new[] { BattleStatusKind.AttackDown, BattleStatusKind.HitChanceDown,
                                BattleStatusKind.Burn, BattleStatusKind.Bleed }), 2, value);
                            break;
                        case "alabastron" when single && !Spent():
                            if (Inflict(victim, hit, ChooseStatus(new[] { BattleStatusKind.AttackDown, BattleStatusKind.DefenseDown,
                                BattleStatusKind.SpeedDown, BattleStatusKind.Unhealable }), 2, value)) MarkArtifactForTurn(actor);
                            break;
                    }
                }

                switch (effect)
                {
                    case "iron_fan" when area && !basic && !Spent():
                        MarkArtifactForTurn(actor);
                        Push(value);
                        break;
                    case "necro" when primary && area: Push(value); break;
                    case "alencinox" when !actor.IsOffTurn && origin == BattleActionOrigin.ExtraAttack: Push(value); break;
                    case "desert" when area:
                    case "ambrote" when basic:
                    case "circus":
                        IncrementArtifactStack(actor, 5);
                        break;
                    case "goddess": IncrementArtifactStack(actor, 4); break;
                    case "dignus":
                        if (actor.Counter(ArtifactCounter.Stack) > 0) SetArtifactCounter(actor, ArtifactCounter.Stack, 0);
                        break;
                    case "last_tea" when area && Roll(random, secondary):
                        ReduceArtifactCooldowns(actor, actor);
                        break;
                    case "celestine" when single:
                        var ally = LowestHealthAlly(actor);
                        if (ally.Health < ally.MaximumHealth)
                        {
                            ShowArtifact(actor);
                            Heal(actor, ally, ally.MaximumHealth, value, 0);
                        }
                        break;
                    case "crimson_seed" when !Spent() && actor.Statuses.Any(s => IsHarmful(s.Kind)) && Roll(random, value):
                        MarkArtifactForTurn(actor);
                        CleanseArtifact(actor, actor);
                        break;
                    case "judgment" when single && !Spent() && targets[0].Alive && CanReact(actor) && Roll(random, value):
                        MarkArtifactForTurn(actor);
                        ShowArtifact(actor);
                        CastBasic(actor, targets[0], BattleActionOrigin.ExtraAttack);
                        break;
                    case "time_matter":
                        if (actor.Counter(ArtifactCounter.Stack) > 0) SetArtifactCounter(actor, ArtifactCounter.Stack, 0);
                        if (defeated.Count > 0)
                        {
                            IncrementArtifactStack(actor, 1);
                            ReduceArtifactCooldowns(actor, actor);
                        }
                        break;
                    case "flower_shower" when defeated.Count > 0:
                        ShowArtifact(actor);
                        ApplyStatus(actor, actor, BattleStatusKind.AttackUp, 2, 5000);
                        break;
                    case "wind_rider" when defeated.Count > 0:
                        ShowArtifact(actor);
                        ApplyStatus(actor, actor, BattleStatusKind.Stealth, 1, 0);
                        SetArtifactCounter(actor, ArtifactCounter.Stack, 1);
                        break;
                    case "summer_twilight" when area && defeated.Count > 0:
                    case "glutton" when single && defeated.Count > 0:
                        ShowArtifact(actor);
                        foreach (var other in Allies(actor))
                            if (other != actor) ChangeReadiness(actor, other, effect == "glutton" ? secondary : 1000);
                        break;
                }

                BattleStatusKind ChooseStatus(BattleStatusKind[] choices) =>
                    choices[(int)(random.NextUInt64() % (ulong)choices.Length)];

                bool Spent() => actor.TriggeredTurnEffects.Contains(actor.Source.Artifact.Id);

                void Push(int amount)
                {
                    ShowArtifact(actor);
                    ChangeReadiness(actor, actor, amount);
                }

                void BonusHit(Unit victim, int amount)
                {
                    ShowArtifact(actor);
                    int hp = victim.Health;
                    if (ProjectAdditionalDamage(actor, victim, amount, auras, limitedDamage) >= hp) defeated.Add(victim.Id);
                }

                void RemoveOne(Unit victim, BattleHitKind hit)
                {
                    var buff = victim.Statuses.FirstOrDefault(s => IsDispellableBuff(s.Kind));
                    if (buff == null || !CheckEffect(actor, victim, null, value, hit, true, false, false)) return;
                    ShowArtifact(actor);
                    victim.Statuses.Remove(buff);
                    Changes.Add(BattleChange.RemoveStatus(actor.Id, victim.Id, buff));
                }

                bool Inflict(Unit victim, BattleHitKind hit, BattleStatusKind kind, int duration, int chance)
                {
                    if (!CheckEffect(actor, victim, kind, chance, hit, true, true, false))
                        return false;
                    int strength = kind switch
                    {
                        BattleStatusKind.AttackDown => 5000,
                        BattleStatusKind.DefenseDown => 7000,
                        BattleStatusKind.SpeedDown => 3000,
                        BattleStatusKind.HitChanceDown => 5000,
                        BattleStatusKind.Burn => ScaleHealth(EffectiveAttack(actor, auras), 6000),
                        BattleStatusKind.Bleed => ScaleHealth(EffectiveAttack(actor, auras), 3000),
                        BattleStatusKind.Poison => 500,
                        BattleStatusKind.VampiricTouch => 1000,
                        _ => 0
                    };
                    ShowArtifact(actor);
                    ApplyStatus(actor, victim, kind, duration, strength);
                    return true;
                }
            }
        }
    }
}
