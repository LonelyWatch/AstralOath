using System;
using System.Collections.Generic;
using System.Linq;
using static AstralOath.Shared.Battle.EpicSevenCombatMath;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver : IBattleWaveLifecycleResolver
    {
        IReadOnlyList<BattleChange> IBattleLifecycleResolver.BattleStart(BattleSnapshot snapshot, BattleRandom random) =>
            new Execution(this, snapshot, random).ApplyLifecycle("battle_start", null);

        IReadOnlyList<BattleChange> IBattleWaveLifecycleResolver.WaveStart(BattleSnapshot snapshot, BattleRandom random) =>
            new Execution(this, snapshot, random).ApplyLifecycle("battle_start", null, waveStart: true);

        IReadOnlyList<BattleChange> IBattleLifecycleResolver.StartOfTurn(BattleSnapshot snapshot, string actorId, BattleRandom random) =>
            new Execution(this, snapshot, random).ApplyPeriodicEffects(actorId);

        IReadOnlyList<BattleChange> IBattleLifecycleResolver.TurnEnd(BattleSnapshot snapshot, string actorId, BattleRandom random) =>
            new Execution(this, snapshot, random).ApplyLifecycle("turn_end", actorId);

        private sealed partial class Execution
        {
            private IEnumerable<Program> KnownPrograms(Unit unit) => unit.Source.Form.SkillIds.Concat(
                unit.Source.Form.HiddenSkillIds.Where(id => owner.skills.TryGetValue(id, out var program) && program.Row.target == "passive"))
                .Select(id => owner.skills.GetValueOrDefault(id)).Where(program => program != null);

            private IEnumerable<Program> EquippedPrograms(Unit unit) => KnownPrograms(unit)
                .Where(program => program.Row.target != "passive" || !unit.Has(BattleStatusKind.Seal));

            private IEnumerable<Program> Passives(Unit unit) =>
                EquippedPrograms(unit).Where(program => program.Row.target == "passive");

            // Resolve intrinsic health before any opening programs read it, independent of skill/slot order.
            private void ApplyOpeningMaxHealth()
            {
                foreach (var unit in units)
                {
                    long bonusBp = 0;
                    foreach (var passive in Passives(unit))
                    foreach (var effect in passive.Effects)
                    {
                        if (effect.phase != "battle_start" || effect.operation != "opening_max_health") continue;
                        if (effect.recipient != "self" || effect.condition != "none" || effect.chanceBp != Basis)
                            throw new InvalidOperationException($"Invalid opening maximum health effect {effect.id}.");
                        long rate = (long)effect.value + owner.ModifiersFor(unit, passive).PassiveStatBp;
                        if (effect.value < 0 || rate < 0) throw new ArgumentOutOfRangeException(nameof(effect.value));
                        bonusBp += rate;
                    }
                    if (bonusBp == 0) continue;
                    int permanent = (int)Math.Min(int.MaxValue, unit.PermanentHealth * (Basis + (decimal)bonusBp) / Basis);
                    if (permanent == unit.PermanentHealth) continue;
                    int previous = unit.MaximumHealth;
                    unit.PermanentHealth = permanent;
                    unit.Health = BattleStats.RescaleCurrentHealth(unit.Health, previous, unit.MaximumHealth);
                    Changes.Add(BattleChange.OpeningMaxHealth(unit.Id, permanent));
                }
            }

            public IReadOnlyList<BattleChange> ApplyLifecycle(string phase, string actorId, bool waveStart = false)
            {
                if (phase == "battle_start" && !waveStart) ApplyOpeningMaxHealth();
                ApplyArtifactLifecycle(waveStart ? "wave_start" : phase, actorId);
                if (phase == "turn_end" && Get(actorId) is { } ending) ResolveOtherTurnEnded(ending);
                if (phase == "turn_end" && Get(actorId) is { } endingActor && endingActor.Source.Element == BattleElement.Light)
                    ResolveLightEnemyTurnEnded(endingActor);
                foreach (var actor in units)
                {
                    if (!actor.Alive || (actorId != null && actorId != actor.Id)) continue;
                    if (phase == "battle_start" && !waveStart) UpdateResourceNullifier(actor);
                    foreach (var passive in EquippedPrograms(actor))
                    foreach (var effect in passive.Effects)
                    {
                        if (effect.phase != phase) continue;
                        // Opening panels/cooldowns and the explicitly first-battle-only protections do not restart per wave.
                        if (waveStart && (effect.operation != "apply_status" ||
                            effect.status == nameof(BattleStatusKind.SpiritlordProtection) ||
                            effect.status == nameof(BattleStatusKind.SpiritBlessing))) continue;
                        if (phase == "battle_start" && effect.operation == "opening_max_health" && passive.Row.target == "passive") continue;
                        if (phase == "battle_start" && effect.operation == "initial_status")
                        {
                            ApplyStatus(actor, actor, ParseStatus(effect.status), effect.turns, effect.value);
                            continue;
                        }
                        if (phase == "turn_end" && effect.operation == "readiness" &&
                            effect.recipient == "highest_attack_other_ally")
                        {
                            foreach (var ally in Recipients(effect.recipient, actor, Array.Empty<Unit>()))
                                if (ConditionMet(effect, actor, ally, false))
                                    ApplyEffect(actor, ally, passive.Row, effect, owner.ModifiersFor(actor, passive), false,
                                        BattleHitKind.None, null, false);
                            continue;
                        }
                        if (phase == "turn_end" && effect.operation == "cleanse_debuffed_ally_group")
                        {
                            if (ConditionMet(effect, actor, actor, false))
                                CleanseDebuffedAllyGroup(actor, passive, effect);
                            continue;
                        }
                        if (phase == "turn_end" && effect.operation == "heal_lowest_by_caster")
                        {
                            HealLowestByCaster(actor, passive, effect);
                            continue;
                        }
                        if (phase == "turn_end" && effect.operation == "readiness_roll")
                        {
                            if (Roll(random, effect.chanceBp)) ChangeReadiness(actor, actor, effect.value);
                            continue;
                        }
                        if (effect.recipient != "self" && effect.operation == "apply_status")
                        {
                            foreach (var recipient in Recipients(effect.recipient, actor, Array.Empty<Unit>()))
                                if (ConditionMet(effect, actor, recipient, false))
                                    ApplyEffect(actor, recipient, passive.Row, effect, owner.ModifiersFor(actor, passive), false, BattleHitKind.None, null, false);
                            continue;
                        }
                        if (effect.recipient != "self" || (effect.chanceBp != Basis && effect.operation != "apply_status"))
                            throw new InvalidOperationException($"Unsupported lifecycle effect {effect.id}.");
                        if (!ConditionMet(effect, actor, actor, false)) continue;
                        if (phase == "battle_start" && effect.operation == "opening_max_cooldown")
                        {
                            int remaining = Math.Max(0, passive.Row.cooldownTurns - owner.ModifiersFor(actor, passive).CooldownTurns);
                            if (remaining > 0) ChangeCooldown(actor, actor, passive.Row.id, remaining);
                        }
                        else if (phase == "battle_start" && effect.operation == "opening_attack_from_health")
                            Changes.Add(BattleChange.OpeningAttackBonus(actor.Id, ScaleHealth(actor.MaximumHealth, effect.value)));
                        else if (phase == "battle_start" && effect.operation == "opening_attack_from_effectiveness")
                        {
                            int bonus = ScaleHealth(actor.Effectiveness, effect.value);
                            if (bonus > 0) Changes.Add(BattleChange.OpeningAttackBonus(actor.Id, bonus));
                        }
                        else if (effect.operation == "apply_status")
                            ApplyEffect(actor, actor, passive.Row, effect, owner.ModifiersFor(actor, passive), false,
                                BattleHitKind.None, null, false);
                        else throw new InvalidOperationException($"Unsupported lifecycle effect {effect.id}.");
                    }
                }
                if (phase == "battle_start" && !waveStart) ApplyOpeningSets();
                FlushRevivals();
                return Changes;
            }

            private void ApplyOpeningSets()
            {
                foreach (var wearer in units)
                {
                    if (!wearer.Alive) continue;
                    if (wearer.SetCount("immunity") > 0)
                        ApplyStatus(wearer, wearer, BattleStatusKind.Immunity, 1, 0);
                    if (wearer.SetCount("protection") > 0)
                    {
                        int barrier = ScaleHealth(wearer.MaximumHealth, 1200);
                        foreach (var ally in Allies(wearer))
                            ApplyStatus(wearer, ally, BattleStatusKind.Barrier, 2, barrier);
                    }
                    if (wearer.SetCount("opener") > 0)
                        foreach (var cooldown in wearer.Cooldowns.Where(pair => pair.Value > 0).ToArray())
                            ChangeCooldown(wearer, wearer, cooldown.Key, -cooldown.Value);
                }
            }

            public IReadOnlyList<BattleChange> ApplyPeriodicEffects(string actorId)
            {
                var target = Get(actorId);
                CleanseAtTurnStart(target);
                if (target.Has(BattleStatusKind.Fear) && Roll(random, 4000))
                    RemoveAttackStatus(target, BattleStatusKind.Fear);
                foreach (var status in target.Statuses.Where(item => item.DecreasesAtTurnStart).ToArray())
                {
                    if (!target.Statuses.Contains(status)) break; // A preceding lethal tick may have triggered self-revival.
                    var source = Get(status.SourceId);
                    if (status.Kind == BattleStatusKind.ContinuousHealing)
                    {
                        if (target.Has(BattleStatusKind.Unhealable)) continue;
                        int healing = ReduceReceivedHealing(target, ScaleHealth(target.MaximumHealth, status.Strength));
                        // 投影生命按缺口截断，保留完整请求量给 BattleMatch 统一计算治疗事件。
                        target.Health += Math.Min(target.MaximumHealth - target.Health,
                            BattleFrenzyMath.Healing(healing, target.Source.Frenzy));
                        Changes.Add(BattleChange.PeriodicHealing(status, target.Id, healing));
                        continue;
                    }
                    if (status.Kind == BattleStatusKind.Bomb)
                    {
                        if (status.RemainingTurns > 1) continue;
                        ExplodeStatus(source, target, status, 0);
                        if (!target.Alive) break;
                        continue;
                    }
                    int damage = status.Kind == BattleStatusKind.Poison || status.Kind == BattleStatusKind.Venom
                        ? ScaleHealth(target.MaximumHealth, status.Strength)
                        : DamageFromStatus(target, status.Strength);
                    var loss = ProjectDamage(source, target, damage, BattleHitKind.None, periodic: status);
                    if (status.Kind == BattleStatusKind.Venom && source != null)
                        ApplyInjury(source, target, loss.HealthLost, status.Strength);
                    if (!target.Alive)
                    {
                        ResolveEnemyDefeats(source, 1);
                        break;
                    }
                    if (!target.Statuses.Contains(status)) break; // A self-revive cleared the queue.
                }
                if (target.Alive)
                {
                    foreach (var passive in EquippedPrograms(target))
                    foreach (var effect in passive.Effects.Where(effect => effect.phase == "turn_start" &&
                        effect.operation != "cleanse" && effect.operation != "cleanse_debuffed_ally_group"))
                    foreach (var recipient in Recipients(effect.recipient, target, Array.Empty<Unit>()))
                        if (ConditionMet(effect, target, recipient, false,
                            fullResource: target.Source.Resource != null && target.ResourceAmount >= target.Source.Resource.Maximum))
                            ApplyEffect(target, recipient, passive.Row, effect, owner.ModifiersFor(target, passive), false, BattleHitKind.None, null, false);
                    if (target.ArtifactEffect == "sepulcrum" && target.Counter(ArtifactCounter.Stack) > 0)
                        SetArtifactCounter(target, ArtifactCounter.Stack, 0);
                    StartArtifactTurn(target);
                }
                FlushRevivals();
                return Changes;
            }

            private Program LethalProtection(Unit target) =>
                Passives(target).FirstOrDefault(passive => passive.Effects.Any(effect =>
                    effect.phase == "on_lethal_damage" &&
                    ((effect.operation == "life_floor" && target.Cooldowns.GetValueOrDefault(passive.Row.id) == 0) ||
                     (effect.operation == "life_floor_once" && !target.LethalProtectionConsumed))));

            private void ResolveLethalProtection(Unit target, Program program)
            {
                var modifiers = owner.ModifiersFor(target, program);
                if (program.Effects.Any(effect => effect.operation == "life_floor_once"))
                {
                    target.LethalProtectionConsumed = true;
                    Changes.Add(BattleChange.ConsumeLethalProtection(target.Id));
                }
                else ChangeCooldown(target, target, program.Row.id, Math.Max(0, program.Row.cooldownTurns - modifiers.CooldownTurns));
                foreach (var effect in program.Effects.Where(effect => effect.phase == "on_lethal_damage" &&
                    effect.operation != "life_floor" && effect.operation != "life_floor_once"))
                    ApplyEffect(target, target, program.Row, effect, modifiers, false, BattleHitKind.None, null, false);
            }

            // attacker 为 Unit 攻击者，count 为 int 击败目标数。返回 void，逐次结算击败事件。
            private void ResolveEnemyDefeats(Unit attacker, int count)
            {
                foreach (var ally in Allies(attacker))
                {
                    if (ally.ArtifactEffect == "sashe" && IsFirstArtifact(ally))
                    {
                        ShowArtifact(ally);
                        for (int index = 0; index < count; index++)
                            foreach (var recipient in Allies(ally))
                                ChangeReadiness(ally, recipient, ally.ArtifactValue);
                    }
                    if (ally.ArtifactEffect != "enemy_defeated_soul") continue;
                    for (int index = 0; index < count; index++)
                    {
                        if (!Roll(random, ally.ArtifactValue)) continue;
                        ShowArtifact(ally);
                        Changes.Add(BattleChange.Soul(ally.Id, ally.Side, 1));
                    }
                }
                foreach (var ally in Allies(attacker))
                foreach (string id in ally.Source.Form.SkillIds)
                {
                    if (!owner.skills.TryGetValue(id, out var program)) continue;
                    var modifiers = owner.ModifiersFor(ally, program);
                    foreach (var effect in program.Effects.Where(effect => effect.phase == "after_enemy_defeated"))
                        for (int index = 0; index < count; index++)
                            ApplyEffect(ally, ally, program.Row, effect, modifiers, false, BattleHitKind.None, null, false);
                }
            }

            private void ResolveKillPassives(Unit actor, int slot)
            {
                if (!CanReact(actor) || !CanActivateOffTurn(actor) || (slot != 1 && slot != 3)) return;
                var target = units.FirstOrDefault(unit => unit.Alive && unit.Side != actor.Side);
                foreach (var passive in Passives(actor))
                {
                    if (!passive.Effects.Any(effect => effect.phase == "after_caster_kill" && effect.operation == "trigger" &&
                        effect.condition == "basic_or_ultimate_kill") ||
                        !actor.TriggeredPassives.Add(passive.Row.id)) continue;
                    Cast(actor, passive, target, false, BattleActionOrigin.Passive, "after_caster_kill");
                }
            }

            private void ResolveTeamCleanseAfterHit(Unit holder)
            {
                if (!CanActivateOffTurn(holder)) return;
                foreach (var passive in Passives(holder))
                {
                    var cleanse = passive.Effects.FirstOrDefault(row => row.phase == "on_team_debuffed" && row.operation == "cleanse");
                    if (cleanse == null || holder.Cooldowns.GetValueOrDefault(passive.Row.id) > 0) continue;
                    var allies = Allies(holder);
                    if (!allies.Any(ally => ally.Statuses.Any(status => IsHarmful(status.Kind)))) continue;
                    // One check per attack. The holder can cleanse an ally even if undebuffed.
                    var modifiers = owner.ModifiersFor(holder, passive);
                    if (!Roll(random, Math.Min(Basis, cleanse.chanceBp + modifiers.ChanceBp))) continue;
                    foreach (var ally in allies)
                        ApplyEffect(holder, ally, passive.Row, cleanse, modifiers, false, BattleHitKind.None, null, false);
                    foreach (var buff in passive.Effects.Where(row => row.phase == "on_team_debuffed" && row.recipient == "self"))
                        ApplyEffect(holder, holder, passive.Row, buff, modifiers, false, BattleHitKind.None, null, false);
                    int cooldown = passive.Row.cooldownTurns - modifiers.CooldownTurns;
                    if (cooldown > 0) ChangeCooldown(holder, holder, passive.Row.id, cooldown);
                }
            }

            private void ResolveAttackedPassives(Unit attacker, Unit[] targets, HashSet<string> attacked,
                HashSet<string> criticallyHit, Dictionary<string, BattleHitKind> hits, bool allTargetAttack)
            {
                foreach (var target in targets)
                {
                    if (!target.Alive || !attacked.Contains(target.Id)) continue;
                    if (target.Source.Slot.Position == 4) ProtectBackRow(target);
                    ResolveReadyAttackedGroups(target);
                    CleanseOnceAfterAttacked(target);
                    ResolveTeamCleanseAfterHit(target);
                    foreach (var passive in EquippedPrograms(target))
                    foreach (var effect in passive.Effects)
                    {
                        if (effect.phase != "on_attacked" || !ConditionMet(effect, target, target, false)) continue;
                        if (effect.operation == "team_heal_after_dark" || effect.operation == "team_defense_after_dark")
                        {
                            RespondToDarkAttack(target, attacker, effect);
                            continue;
                        }
                        if (effect.operation == "third_cooldown_response")
                        {
                            ReduceThirdAfterAttack(target, effect.value, allTargetAttack);
                            continue;
                        }
                        if (effect.operation == "team_barrier_on_area")
                        {
                            if (allTargetAttack) GrantTeamAreaBarrier(target, passive, effect);
                            continue;
                        }
                        if (effect.operation == "resource_on_evasion")
                        {
                            if (hits.GetValueOrDefault(target.Id) == BattleHitKind.Miss)
                                ChangeResource(target, target, effect.value);
                            continue;
                        }
                        if (effect.operation == "cooldown_on_attacked" || effect.operation == "cooldown_on_critical")
                        {
                            if (effect.operation == "cooldown_on_critical" && criticallyHit?.Contains(target.Id) != true) continue;
                            if (Roll(random, effect.chanceBp + owner.ModifiersFor(target, passive).PassiveStatBp))
                                ReduceAllCooldowns(target, effect.value);
                            continue;
                        }
                        if (effect.operation == "readiness_on_evasion")
                        {
                            if (hits.GetValueOrDefault(target.Id) == BattleHitKind.Miss)
                                ChangeReadiness(target, target, effect.value + owner.ModifiersFor(target, passive).PassiveStatBp);
                            continue;
                        }
                        if (effect.operation == "cleanse_once_on_critical")
                        {
                            if (criticallyHit?.Contains(target.Id) == true &&
                                !target.TriggeredTurnEffects.Contains(effect.id))
                            {
                                var debuff = target.Statuses.FirstOrDefault(item => IsHarmful(item.Kind));
                                if (debuff == null) continue;
                                target.Statuses.Remove(debuff);
                                target.TriggeredTurnEffects.Add(effect.id);
                                Changes.Add(BattleChange.RemoveStatus(target.Id, target.Id, debuff));
                                Changes.Add(BattleChange.MarkTurnEffect(target.Id, effect.id));
                            }
                            continue;
                        }
                        var modifiers = owner.ModifiersFor(target, passive);
                        if (effect.operation == "cleanse_defense_proc")
                        {
                            CleanseDefenseProc(target, passive, effect, modifiers);
                            continue;
                        }

                        // These counted defenses were queued by the logical attack and already flushed at its boundary.
                        if (effect.operation == "defense_on_attacked" || effect.operation == "defense_every_hits" ||
                            effect.operation == "attacked_status_proc") continue;
                        if (effect.operation == "counterattack" || effect.operation == "readiness_bonus") continue;
                        if (effect.operation == "readiness")
                            modifiers.ReadinessBp += SkillModifier(passive, "readiness_bonus", target, target, false);
                        if (effect.recipient == "attacker" && !attacker.Alive) continue;
                        foreach (var recipient in effect.recipient == "attacker" ? new[] { attacker } : Recipients(effect.recipient, target, new[] { target }))
                            ApplyEffect(target, recipient, passive.Row, effect, modifiers, false,
                                BattleHitKind.None, null, false);
                    }
                    var resource = target.Source.ResourceRules;
                    if (resource != null) ChangeResource(attacker, target, resource.AttackedGain - resource.AttackedSpend);
                }
            }

            private void ResolveLightEnemyTurnEnded(Unit endingActor)
            {
                foreach (var holder in units.Where(unit => unit.Alive && unit.Side != endingActor.Side && CanActivateOffTurn(unit)))
                foreach (var passive in EquippedPrograms(holder))
                foreach (var effect in passive.Effects.Where(effect => effect.phase == "after_light_enemy_turn"))
                    ChangeReadiness(holder, holder, effect.value);
            }

            // attacker 为 Unit 攻击者，attacked 为 HashSet<string> 受击者，origin 为 BattleActionOrigin 行动类型。
            // counterSuppressed 为 bool 是否禁反，countered 为 HashSet<string> 已反击者。返回 HashSet<string> 更新后的已反击者集合。
            private HashSet<string> ResolveLightAttackPassives(Unit attacker, HashSet<string> attacked,
                BattleActionOrigin origin, bool counterSuppressed, HashSet<string> countered)
            {
                if (attacker.Source.Element != BattleElement.Light || attacked.Count == 0) return countered;
                foreach (var holder in units.Where(unit => unit.Alive && unit.Side != attacker.Side && CanActivateOffTurn(unit)))
                foreach (var passive in EquippedPrograms(holder))
                foreach (var effect in passive.Effects)
                {
                    if (effect.phase == "on_light_attacked" && attacked.Contains(holder.Id))
                    {
                        string gate = LightAttackGatePrefix + effect.id;
                        if (!holder.TriggeredTurnEffects.Add(gate)) continue;
                        Changes.Add(BattleChange.MarkTurnEffect(holder.Id, gate));
                        foreach (var ally in Allies(holder).Where(ally => ally != holder))
                            ChangeReadiness(holder, ally, effect.value);
                    }
                    else if (effect.phase == "on_light_ally_attacked" && !counterSuppressed && attacker.Alive &&
                        CanCounter(holder) && (origin == BattleActionOrigin.Primary || origin == BattleActionOrigin.DualAttack) &&
                        countered?.Contains(holder.Id) != true && Roll(random, effect.chanceBp))
                    {
                        countered ??= new HashSet<string>(StringComparer.Ordinal);
                        countered.Add(holder.Id);
                        Cast(holder, FindProgram(holder, effect.value), attacker, false, BattleActionOrigin.Counter);
                    }
                }
                return countered;
            }

            private void ResolveAllyAttackPassives(Unit attacker, Unit[] targets, HashSet<string> attacked)
            {
                if (attacked.Count == 0) return;
                const string phase = "after_ally_attack";
                foreach (var ally in Allies(attacker))
                {
                    if (!CanReact(ally) || !CanActivateOffTurn(ally)) continue;
                    foreach (var passive in Passives(ally))
                    {
                        var trigger = passive.AllyAttackTrigger;
                        if (trigger == null || ally.Cooldowns.GetValueOrDefault(passive.Row.id) > 0) continue;
                        bool otherAllyOnly = trigger.condition == "other_ally_attacked_below_thirty_percent";
                        if (otherAllyOnly && ally == attacker) continue;
                        var target = targets.FirstOrDefault(candidate => attacked.Contains(candidate.Id) &&
                            (otherAllyOnly ? 10L * candidate.Health <= 3L * candidate.MaximumHealth :
                                candidate.Alive && ConditionMet(trigger, ally, candidate, false)));
                        if (target != null && !target.Alive)
                            target = units.FirstOrDefault(unit => unit.Alive && unit.Side != attacker.Side);
                        if (target == null || !ally.TriggeredPassives.Add(passive.Row.id)) continue;
                        if (passive.Row.cooldownTurns > 0)
                            ChangeCooldown(ally, ally, passive.Row.id, passive.Row.cooldownTurns);
                        Cast(ally, passive, target, false, BattleActionOrigin.Passive, phase);
                    }
                }
            }

            private void ResolveAllyDamagedPassives(Unit attacker, Unit[] targets, HashSet<string> attacked, HashSet<string> criticallyHit)
            {
                if (attacked.Count == 0) return;
                foreach (var guardian in units.Where(unit => unit.Side != attacker.Side && unit.Alive))
                foreach (var passive in Passives(guardian))
                {
                    var trigger = passive.AllyDamagedTrigger;
                    // 先判断施放者能否行动。受控期间不抽取触发概率，也不消耗冷却。
                    if (trigger == null || !CanReact(guardian) || !CanActivateOffTurn(guardian) ||
                        guardian.Cooldowns.GetValueOrDefault(passive.Row.id) > 0) continue;
                    var ward = targets.FirstOrDefault(unit => unit.Side == guardian.Side && attacked.Contains(unit.Id) &&
                        (unit.Alive || trigger.condition == "ally_suffered_critical") && MatchesTrigger(unit));
                    if (ward == null || !Roll(random, trigger.chanceBp)) continue;
                    int awakenedReduction = guardian.Source.Awakenings >= 3
                        ? passive.Effects.Where(e => e.operation == "awakened_cooldown_reduction").Sum(e => e.value) : 0;
                    int cooldown = Math.Max(0, passive.Row.cooldownTurns - owner.ModifiersFor(guardian, passive).CooldownTurns - awakenedReduction);
                    if (cooldown > 0) ChangeCooldown(guardian, guardian, passive.Row.id, cooldown);
                    Cast(guardian, passive, ward, false, BattleActionOrigin.Passive, trigger.phase);

                    bool MatchesTrigger(Unit unit) => trigger.condition switch
                    {
                        "ally_suffered_critical" => criticallyHit?.Contains(unit.Id) == true,
                        "back_row_immobilized" => unit.Source.Slot.Position == 4 && unit.Statuses.Any(status => IsImmobilizing(status.Kind)),
                        "self_attacked_at_half" => unit == guardian && 2L * unit.Health <= unit.MaximumHealth,
                        "self_attacked_debuffed" => unit == guardian && guardian.Statuses.Any(status => IsHarmful(status.Kind)),
                        _ => ConditionMet(trigger, guardian, unit, false)
                    };
                }
            }

            private int AttackDamageLimit(Unit target)
            {
                int limit = target.Status(BattleStatusKind.DamageLimit)?.Strength ?? Basis;
                foreach (var passive in Passives(target))
                foreach (var effect in passive.Effects)
                    if (effect.operation == "attack_damage_limit" && ConditionMet(effect, target, target, false))
                        limit = Math.Min(limit, effect.value - owner.ModifiersFor(target, passive).DamageLimitReductionBp);
                return Math.Max(0, limit);
            }

            private void ResolveAllySkillEffects(Unit caster)
            {
                bool? enemyHasDebuff = null;
                foreach (var listener in Allies(caster))
                {
                    if (listener == caster) continue;
                    foreach (string id in listener.Source.Form.SkillIds)
                    {
                        if (!owner.skills.TryGetValue(id, out var program) || program.AllySkillEffects.Length == 0 ||
                            listener.Cooldowns.GetValueOrDefault(id) > 0) continue;
                        foreach (var effect in program.AllySkillEffects)
                        {
                            if (effect.condition == "enemy_debuffed")
                            {
                                enemyHasDebuff ??= units.Any(unit => unit.Alive && unit.Side != caster.Side &&
                                    unit.Statuses.Any(status => IsHarmful(status.Kind)));
                                if (!enemyHasDebuff.Value) continue;
                            }
                            ApplyEffect(listener, listener, program.Row, effect, owner.ModifiersFor(listener, program),
                                false, BattleHitKind.None, null, false);
                        }
                    }
                }
            }

            private void ResolveCriticalPassives(Unit actor, int criticalTargets)
            {
                foreach (var passive in Passives(actor))
                foreach (var effect in passive.CriticalEffects)
                {
                    if (!ConditionMet(effect, actor, actor, false)) continue;
                    var modifiers = owner.ModifiersFor(actor, passive);
                    if (effect.operation == "random_buff")
                    {
                        if (actor.TriggeredPassives.Contains(effect.id) ||
                            !Roll(random, Math.Min(Basis, effect.chanceBp + modifiers.ChanceBp))) continue;
                        actor.TriggeredPassives.Add(effect.id);
                        var options = passive.CriticalBuffOptions;
                        var option = options[(int)(random.NextUInt64() % (ulong)options.Length)];
                        ApplyStatus(actor, actor, ParseStatus(option.status), option.turns, option.value);
                    }
                    else if (effect.operation == "readiness")
                    {
                        foreach (var target in Recipients(effect.recipient, actor, Array.Empty<Unit>()))
                            ChangeReadiness(actor, target, (effect.value + modifiers.ReadinessBp) * criticalTargets);
                    }
                    else ApplyEffect(actor, actor, passive.Row, effect, modifiers, false,
                        BattleHitKind.None, null, false);
                }
            }

            // actor 为 Unit 反击者，hit 为 BattleHitKind 受击判定，counterBuff 为 out bool 反击增益来源。
            // 返回 bool，真表示成功触发一次反击。
            private bool RollsCounter(Unit actor, BattleHitKind hit, out bool counterBuff)
            {
                counterBuff = Roll(random, actor.Strength(BattleStatusKind.Counter));
                if (counterBuff) return true;
                foreach (var passive in Passives(actor))
                foreach (var effect in passive.Effects)
                    if (effect.phase == "on_attacked" && effect.operation == "counterattack" &&
                        ConditionMet(effect, actor, actor, false) &&
                        Roll(random, Math.Min(Basis, effect.chanceBp + owner.ModifiersFor(actor, passive).CounterChanceBp)))
                        return true;
                if (hit == BattleHitKind.Miss && actor.ArtifactEffect == "evasion_counter" && Roll(random, actor.ArtifactValue))
                {
                    ShowArtifact(actor);
                    return true;
                }
                return false;
            }

            // recipient 为 Unit 受击单位，allTargets 为 bool 是否多目标，hit 为 BattleHitKind 命中类型，
            // allEnemyTargets 为 bool 是否全体攻击，attacker 为 Unit 攻击者。返回 int 最强减伤基点，预计算时不掷骰。
            private int DamageReduction(Unit recipient, bool allTargets, BattleHitKind hit, bool allEnemyTargets = false, Unit attacker = null)
            {
                int highest = DefenseArtifactRate(recipient, attacker, hit, allTargets, allEnemyTargets);
                highest = Math.Max(highest, SurvivingTeamReduction(recipient));
                if (hit == BattleHitKind.Critical)
                    highest = Math.Max(highest, Allies(recipient).Where(ally => ally.ArtifactEffect == "team_critical_reduction")
                        .Select(ally => ally.ArtifactValue).DefaultIfEmpty(0).Max());
                foreach (var ally in Allies(recipient))
                foreach (var passive in EquippedPrograms(ally))
                foreach (var effect in passive.Effects)
                {
                    if (effect.phase == "damage_guard" && effect.operation == "critical_damage_reduction" &&
                        ally == recipient && hit == BattleHitKind.Critical)
                        highest = Math.Max(highest, effect.value + owner.ModifiersFor(ally, passive).PassiveStatBp);
                    if (effect.phase == "damage_guard" && effect.operation == "dark_critical_reduction" &&
                        ally == recipient && hit == BattleHitKind.Critical && attacker != null &&
                        attacker.Side != recipient.Side && attacker.Source.Element == BattleElement.Dark)
                        highest = Math.Max(highest, effect.value);
                    if (effect.phase != "damage_guard" || effect.operation != "damage_reduction" ||
                        (effect.recipient == "self" && ally != recipient)) continue;
                    bool eligible = effect.condition == "attacker_not_elite_or_boss"
                        ? attacker != null && attacker.Source.MonsterRank != MonsterRank.Elite && attacker.Source.MonsterRank != MonsterRank.Boss
                        : ConditionMet(effect, ally, recipient, allTargets, allEnemyTargets: allEnemyTargets);
                    if (eligible) highest = Math.Max(highest, effect.value + owner.ModifiersFor(ally, passive).PassiveStatBp);
                }
                return Math.Min(highest, Basis);
            }

            private int SkillModifier(Program program, string operation, Unit caster, Unit recipient, bool allTargets,
                bool speedBuffed = false, bool fullResource = false, bool nonDualBuffed = false, bool soulBurn = false)
            {
                if (program == null) return 0;
                int amount = operation == "damage_bonus" && program.Effects.Any(row => row.operation == "stack_skill_damage")
                    ? caster.Strength(BattleStatusKind.SkillDamageMomentum) : 0;
                foreach (var effect in program.Effects)
                {
                    bool speedPenetration = operation == "defense_penetration" && effect.operation == "speed_advantage_penetration";
                    if ((effect.operation == operation || speedPenetration) &&
                        ConditionMet(effect, caster, recipient, allTargets, speedBuffed: speedBuffed,
                            fullResource: fullResource, nonDualBuffed: nonDualBuffed, soulBurn: soulBurn))
                        amount += speedPenetration ? PenetrationFromSpeedAdvantage(caster, recipient, effect.value) : effect.value;
                }
                return amount;
            }

            private bool ConditionMet(BattleCatalogData.EffectRow effect, Unit caster, Unit recipient, bool allTargets,
                BattleHitKind targetHit = BattleHitKind.None, bool attackCritical = false, bool readinessDrained = false,
                bool speedBuffed = false, bool defeatedTarget = false, bool fullResource = false,
                bool nonDualBuffed = false, bool soulBurn = false, BattleActionOrigin origin = BattleActionOrigin.Primary,
                bool attackHit = false, bool allEnemyTargets = false, Unit selected = null)
            {
                return effect.condition switch
                {
                    null or "" or "none" => true,
                    "recipient_started_shielded" => castFacts != null && castFacts[recipient.Id].Shielded,
                "recipient_started_alive" => recipient.Source.IsAlive,
                    "recipient_started_below_half" => castFacts != null && castFacts[recipient.Id].BelowHalf,
                    "recipient_started_debuffed" => castFacts != null && castFacts[recipient.Id].Debuffed,
                    "recipient_started_unbuffed" => castFacts != null && castFacts[recipient.Id].Unbuffed,
                    "recipient_dark" => recipient.Source.Element == BattleElement.Dark,
                    "target_hit_landed" => targetHit != BattleHitKind.None && targetHit != BattleHitKind.Miss,
                    "selected_started_buffed" => selected != null && castFacts != null && !castFacts[selected.Id].Unbuffed,
                    "selected_started_asleep" => selected != null && castFacts != null && castFacts[selected.Id].Asleep,
                    "caster_health_at_most_seventy" => 10L * caster.Health <= 7L * caster.MaximumHealth,
                    "recipient_started_asleep" => castFacts != null && castFacts[recipient.Id].Asleep,
                    "recipient_started_asleep_unawakened" => castFacts != null && castFacts[recipient.Id].Asleep && caster.Source.Awakenings < 3,
                    "recipient_started_asleep_awakened" => castFacts != null && castFacts[recipient.Id].Asleep && caster.Source.Awakenings >= 3,
                    "caster_lovely" => caster.Has(BattleStatusKind.Lovely),
                    "caster_immortal" => caster.Has(BattleStatusKind.Immortality),
                    "caster_blood_aura" => caster.Has(BattleStatusKind.BloodAura),
                    "caster_minds_eye" => caster.Has(BattleStatusKind.MindsEye),
                    "pvp_minds_eye" => mode == BattleMode.Pvp && caster.Has(BattleStatusKind.MindsEye),
                    "awakened_target_offense" => caster.Source.Awakenings >= 3 &&
                        recipient.Source.HeroClass is "warrior" or "ranger" or "thief" or "mage",
                    "awakened_target_support" => caster.Source.Awakenings >= 3 &&
                        recipient.Source.HeroClass is "knight" or "soul_weaver",
                    "caster_started_kiris_focus" => castFacts != null && castFacts[caster.Id].Focus,
                    "caster_not_started_kiris_focus" => castFacts == null || !castFacts[caster.Id].Focus,
                    "caster_health_at_least_eighty_percent" => 5L * caster.Health >= 4L * caster.MaximumHealth,
                    "caster_health_at_least_9999_bp" => (long)Basis * caster.Health >= 9999L * caster.MaximumHealth,
                    "caster_health_below_9999_bp" => (long)Basis * caster.Health < 9999L * caster.MaximumHealth,
                    "caster_resistance_at_least_two_hundred_percent" => (long)caster.EffectResistance + ResistanceAura(caster) >= 20000,
                    "recipient_started_dead" => !recipient.Source.IsAlive,
                    "recipient_at_most_thirty_percent" => 10L * recipient.Health <= 3L * recipient.MaximumHealth,
                    "caster_stealthed" => caster.Has(BattleStatusKind.Stealth),
                    "caster_debuff_free" => !caster.Statuses.Any(status => IsHarmful(status.Kind)),
                    "caster_debuffed" => caster.Statuses.Any(status => IsHarmful(status.Kind)),
                    "caster_resistance_at_least_one_hundred_percent" => (long)caster.EffectResistance + ResistanceAura(caster) >= 10000,
                    "caster_health_below_three_quarters" => 4L * caster.Health < 3L * caster.MaximumHealth,
                    "caster_health_below_half" => 2L * caster.Health < caster.MaximumHealth,
                    "caster_health_at_least_half" => 2L * caster.Health >= caster.MaximumHealth,
                    "caster_health_at_least_eighty" => 5L * caster.Health >= 4L * caster.MaximumHealth,
                    "caster_health_at_most_half" => 2L * caster.Health <= caster.MaximumHealth,
                    "caster_health_above_half" => 2L * caster.Health > caster.MaximumHealth,
                    "unawakened_above_half_health" => caster.Source.Awakenings < 3 && 2L * caster.Health > caster.MaximumHealth,
                    "awakened_or_at_most_half_health" => caster.Source.Awakenings >= 3 || 2L * caster.Health <= caster.MaximumHealth,
                    "caster_has_resource" => caster.ResourceAmount >= Math.Max(1, effect.turns),
                    "caster_buffed" => HasBuff(caster),
                    "caster_buffed_non_dual" => nonDualBuffed,
                    "caster_buffed_non_dual_burn" => nonDualBuffed && soulBurn,
                    "resource_full" => fullResource,
                    "resource_not_full" => !fullResource,
                    "resource_full_after_awakening" => fullResource && caster.Source.Awakenings >= 3,
                    "caster_at_least_three_buffs" => caster.Statuses.Count(status => !IsExclusiveTimedStatus(status.Kind) && !IsIntrinsicStatus(status.Kind) && !IsHarmful(status.Kind)) >= 3,
                    "caster_fewer_than_three_buffs" => caster.Statuses.Count(status => !IsExclusiveTimedStatus(status.Kind) && !IsIntrinsicStatus(status.Kind) && !IsHarmful(status.Kind)) < 3,
                    "enemy_has_frostbite" => units.Any(unit => unit.Alive && unit.Side != caster.Side && unit.Has(BattleStatusKind.Frostbite)),
                    "recipient_not_elite_or_boss" => recipient.Source.MonsterRank != MonsterRank.Elite && recipient.Source.MonsterRank != MonsterRank.Boss,
                    "awakened_recipient_debuffed" => caster.Source.Awakenings >= 3 && recipient.Statuses.Any(status => IsHarmful(status.Kind)),
                    "recipient_fire" => recipient.Source.Element == BattleElement.Fire,
                    "recipient_not_fire" => recipient.Source.Element != BattleElement.Fire,
                    "recipient_not_caster" => recipient != caster,
                    "team_all_wind" => units.All(ally => ally.Side != caster.Side || ally.Source.Element == BattleElement.Wind),
                    "team_not_all_wind" => units.Any(ally => ally.Side == caster.Side && ally.Source.Element != BattleElement.Wind),
                    "team_all_fire" => units.Where(ally => ally.Side == caster.Side).All(ally => ally.Source.Element == BattleElement.Fire),
                    "recipient_light" => recipient.Source.Element == BattleElement.Light,
                    "caster_own_turn" => !caster.IsOffTurn,
                    "caster_own_turn_no_burn" => !caster.IsOffTurn && !soulBurn,
                    "caster_off_turn" => caster.IsOffTurn,
                    "selected_attack_down_or_burn" => soulBurn || recipient?.Has(BattleStatusKind.AttackDown) == true,
                    "recipient_attack_down_awakened" => caster.Source.Awakenings >= 3 && recipient.Has(BattleStatusKind.AttackDown),
                    "recipient_attack_down_unawakened" => caster.Source.Awakenings < 3 && recipient.Has(BattleStatusKind.AttackDown),
                    "caster_own_turn_recipient_light" => !caster.IsOffTurn && recipient.Source.Element == BattleElement.Light,
                    "caster_own_turn_recipient_not_light" => !caster.IsOffTurn && recipient.Source.Element != BattleElement.Light,
                    "recipient_magic_nail" => recipient.Has(BattleStatusKind.MagicNail),
                    "recipient_bleeding" => recipient.Has(BattleStatusKind.Bleed),
                    "recipient_stunned" => recipient.Has(BattleStatusKind.Stun),
                    "recipient_bound" => recipient.Has(BattleStatusKind.Bind),
                    "caster_has_vigor" => caster.Has(BattleStatusKind.Vigor),
                    "caster_enraged" => caster.Has(BattleStatusKind.Rage),
                    "caster_idol" => caster.Has(BattleStatusKind.Idol),
                    "caster_not_idol" => !caster.Has(BattleStatusKind.Idol),
                    "caster_invincible" => caster.Has(BattleStatusKind.Invincible),
                    "caster_invincible_awakened" => caster.Has(BattleStatusKind.Invincible) && caster.Source.Awakenings >= 3,
                    "unawakened_kill" => defeatedTarget && caster.Source.Awakenings < 3,
                    "awakened_kill" => defeatedTarget && caster.Source.Awakenings >= 3,
                    "soul_burn" => soulBurn,
                    "no_soul_burn" => !soulBurn,
                    "caster_speed_buffed" => speedBuffed,
                    "caster_not_speed_buffed" => !speedBuffed,
                    "attack_hit" => attackHit,
                    "dual_attack" => origin == BattleActionOrigin.DualAttack,
                    "not_dual_attack" => origin != BattleActionOrigin.DualAttack,
                    "dual_attack_awakened" => origin == BattleActionOrigin.DualAttack && caster.Source.Awakenings >= 3,
                    "battle_pvp" => mode == BattleMode.Pvp,
                    "caster_speed_buffed_after_skill_awakening" => speedBuffed && caster.Source.Awakenings >= 3,
                    "defeated_target" => defeatedTarget,
                    "caster_indomitable" => caster.Has(BattleStatusKind.Indomitable),
                    "caster_not_indomitable" => !caster.Has(BattleStatusKind.Indomitable),
                    "caster_skill_awakened" => caster.Source.Awakenings >= 3,
                    "caster_skill_unawakened" => caster.Source.Awakenings < 3,
                    "caster_skill_awakened_recipient_fire" => caster.Source.Awakenings >= 3 && recipient.Source.Element == BattleElement.Fire,
                    "caster_skill_awakened_recipient_not_fire" => caster.Source.Awakenings >= 3 && recipient.Source.Element != BattleElement.Fire,
                    "caster_skill_not_awakened_recipient_fire" => caster.Source.Awakenings < 3 && recipient.Source.Element == BattleElement.Fire,
                    "caster_skill_not_awakened_recipient_not_fire" => caster.Source.Awakenings < 3 && recipient.Source.Element != BattleElement.Fire,
                    "caster_skill_not_awakened" => caster.Source.Awakenings < 3,
                    "target_readiness_drained" => readinessDrained,
                    "recipient_lower_max_health" => recipient.MaximumHealth < caster.MaximumHealth,
                    "recipient_taunted" => Taunted(recipient),
                    "recipient_lower_attack" => EffectiveAttack(recipient, currentAttackAuras) < EffectiveAttack(caster, currentAttackAuras),
                    "recipient_above_thirty_percent" => 10L * recipient.Health > 3L * recipient.MaximumHealth,
                    "recipient_low_thirty_awakened" => 10L * recipient.Health <= 3L * recipient.MaximumHealth && caster.Source.Awakenings >= 3,
                    "recipient_low_thirty_unawakened" => 10L * recipient.Health <= 3L * recipient.MaximumHealth && caster.Source.Awakenings < 3,
                    "recipient_buffed" => HasBuff(recipient),
                    "recipient_debuffed_after_skill_awakening" => caster.Source.Awakenings >= 3 &&
                        recipient.Statuses.Any(status => IsHarmful(status.Kind)),
                    "recipient_health_above_half" => 2L * recipient.Health > recipient.MaximumHealth,
                    "recipient_is_hero" => recipient.Source.IsHero,
                    "recipient_health_at_most_half" => 2L * recipient.Health <= recipient.MaximumHealth,
                    "target_hit_critical" => targetHit == BattleHitKind.Critical,
                    "attack_critical" => attackCritical,
                    "attack_critical_unawakened" => attackCritical && caster.Source.Awakenings < 3,
                    "attack_critical_after_skill_awakening" => attackCritical && caster.Source.Awakenings >= 3,
                    "single_target_attack" => !allTargets,
                    "all_target_attack" => allEnemyTargets,
                    _ => throw new InvalidOperationException($"Unknown skill condition '{effect.condition}'.")
                };
            }
        }
    }
}
