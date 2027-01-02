using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace AstralOath.Shared.Battle
{
    // The host serializes commands for each match. Consumers observe immutable snapshots.
    public sealed partial class BattleMatch
    {
        private const int Ready = 10000;
        private readonly string id;
        private readonly uint version;
        private readonly ulong seed;
        private readonly IBattleActionResolver resolver;
        private readonly BattleFlowRules rules;
        private State[] units;
        private readonly Dictionary<string, State> byId;
        private readonly Dictionary<string, (BattleSkillCommand Command, BattleCommandResult Result)> accepted =
            new Dictionary<string, (BattleSkillCommand, BattleCommandResult)>(StringComparer.Ordinal);
        private readonly int[] soul;
        private ulong eventSequence;
        private ulong commandSequence;
        private int turn;
        private State actor;
        private BattleOutcome outcome;
        private State extraTurn;

        public BattleMatch(string battleId, uint rulesVersion, ulong randomSeed, BattleFormation formation,
            IBattleActionResolver resolver, BattleFlowRules rules = null, IReadOnlyList<BattleWaveDefinition> waves = null)
        {
            id = BattleUnitDefinition.RequireKey(battleId, nameof(battleId));
            if (rulesVersion == 0) throw new ArgumentOutOfRangeException(nameof(rulesVersion));
            if (formation == null) throw new ArgumentNullException(nameof(formation));
            version = rulesVersion;
            seed = randomSeed;
            this.resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
            this.rules = rules ?? new BattleFlowRules();
            soul = new[] { this.rules.InitialAllySoul, this.rules.InitialEnemySoul };
            var random = new BattleRandom(seed);
            units = formation.Units.Select(unit => new State(unit,
                this.rules.OpeningReadinessMaxBp == 0 ? 0 : (int)(random.NextUInt64() % (ulong)(this.rules.OpeningReadinessMaxBp + 1)))).ToArray();
            byId = units.ToDictionary(unit => unit.Id, StringComparer.Ordinal);
            InitializeWaves(waves);
            InitializeFrenzy();
            var opening = new List<BattleFlowEvent>();
            Emit(opening, BattleFlowEventKind.BattleStarted);
            foreach (var unit in units)
                ChangeResource(unit, unit.Id, unit.Resource?.OpeningGain ?? 0, opening);
            if (resolver is IBattleLifecycleResolver lifecycle) ApplyLifecycle(lifecycle.BattleStart(Capture(), ArtifactRandom(0)), opening, isOpening: true);
            Advance(opening);
            OpeningEvents = opening.AsReadOnly();
            Snapshot = Capture();
        }

        public BattleSnapshot Snapshot { get; private set; }
        public int MaximumSoul => rules.MaximumSoul;
        public IReadOnlyList<BattleFlowEvent> OpeningEvents { get; }

        public BattleCommandResult Submit(BattleSkillCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (command.BattleId != id) return Reject(BattleCommandStatus.WrongBattle);
            if (command.RulesVersion != version) return Reject(BattleCommandStatus.WrongRulesVersion);
            if (string.IsNullOrWhiteSpace(command.CommandId) || command.CommandId.Length > 80)
                return Reject(BattleCommandStatus.InvalidAction);
            if (accepted.TryGetValue(command.CommandId, out var previous))
                return previous.Command.SameInput(command)
                    ? new BattleCommandResult(BattleCommandStatus.Duplicate, previous.Result.Snapshot, previous.Result.Events)
                    : Reject(BattleCommandStatus.CommandIdConflict);
            if (outcome != BattleOutcome.InProgress) return Reject(BattleCommandStatus.BattleEnded);
            if (command.Sequence != commandSequence + 1) return Reject(BattleCommandStatus.SequenceMismatch);
            if (command.ActorId != actor.Id) return Reject(BattleCommandStatus.WrongActor);
            if (!actor.Unit.Form.SkillIds.Contains(command.SkillId)) return Reject(BattleCommandStatus.UnknownSkill);
            if (actor.Cooldowns.ContainsKey(command.SkillId)) return Reject(BattleCommandStatus.SkillOnCooldown);
            if (!string.IsNullOrEmpty(command.TargetId) && !units.Any(unit => unit.Id == command.TargetId))
                return Reject(BattleCommandStatus.UnknownTarget);
            var random = new BattleRandom(unchecked(seed ^ command.Sequence * 0x9E3779B97F4A7C15UL));
            if (!resolver.TryResolve(new BattleActionContext(Snapshot), command, random, out var resolution))
                return Reject(BattleCommandStatus.InvalidAction);
            if (resolution == null || resolution.Changes.Count > 512 || resolution.Changes.Any(change => !IsValid(change) ||
                    (change.Kind == BattleFlowEventKind.ExtraTurnGranted &&
                        (!byId.TryGetValue(change.SourceId, out var grantee) || grantee.Health <= 0 ||
                            grantee.Unit.Slot.Side != actor.Unit.Slot.Side))))
                return Reject(BattleCommandStatus.InvalidResolution);

            var events = new List<BattleFlowEvent>();
            var previousStatuses = actor.Statuses.ToArray();
            actor.Readiness = 0;
            commandSequence = command.Sequence;
            Emit(events, BattleFlowEventKind.Action, actor.Id, command.TargetId, skillId: command.SkillId,
                presentationId: resolution.PresentationId, useSoulBurn: command.UseSoulBurn);
            var refreshed = new HashSet<BattleStatusKind>();
            foreach (var change in resolution.Changes)
            {
                Apply(change, events);
                if (change.Kind == BattleFlowEventKind.StatusApplied && change.TargetId == actor.Id &&
                    !BattleStatusSnapshot.IsStackable(change.Status.Value))
                    refreshed.Add(change.Status.Value);
            }
            FinishTurn(actor, previousStatuses, events, refreshed);
            Advance(events);
            Snapshot = Capture();
            var result = new BattleCommandResult(BattleCommandStatus.Accepted, Snapshot, events.AsReadOnly());
            accepted.Add(command.CommandId, (command, result));
            return result;
        }

        private BattleCommandResult Reject(BattleCommandStatus status) =>
            new BattleCommandResult(status, Snapshot, Array.Empty<BattleFlowEvent>());

        private BattleRandom ArtifactRandom(ulong phase) =>
            new BattleRandom(unchecked(seed ^ ((ulong)turn * 3 + phase) * 0xD1B54A32D192ED03UL));

        private bool IsValid(BattleChange change, bool isOpening = false)
        {
            if (change == null || change.SourceId == null || !byId.TryGetValue(change.SourceId, out var source))
                return false;
            if (change.Kind == BattleFlowEventKind.UnitAdded)
                return rules.Mode == BattleMode.Pve && source.Health > 0 && units.Contains(source) &&
                    source.Unit.Slot.Side == BattleSide.Enemy && source.Unit.Definition is MonsterDefinition &&
                    change.SpawnDefinition != null && change.SpawnStats != null && change.SpawnLevel > 0 &&
                    Enum.IsDefined(typeof(MonsterRank), change.SpawnRank);
            if (change.Kind == BattleFlowEventKind.SoulChanged)
                return (change.Side == BattleSide.Ally || change.Side == BattleSide.Enemy) &&
                    (source.Unit.Slot.Side == change.Side || change.Amount < 0);
            if (change.Kind == BattleFlowEventKind.Action)
                return (source.Unit.Form.SkillIds.Contains(change.SkillId) ||
                        change.Origin == BattleActionOrigin.ExtraAttack && source.Unit.Form.HiddenSkillIds.Contains(change.SkillId)) &&
                    (change.TargetId == null || byId.ContainsKey(change.TargetId));
            if (change.TargetId == null || !byId.TryGetValue(change.TargetId, out var target))
                return false;
            switch (change.Kind)
            {
                case BattleFlowEventKind.Damage:
                case BattleFlowEventKind.Healing: return change.Amount >= 0;
                case BattleFlowEventKind.UnitRevived: return source.Unit.Slot.Side == target.Unit.Slot.Side && change.Amount > 0;
                case BattleFlowEventKind.StatusDurationChanged:
                    return change.Status.HasValue && change.Turns > 0 && change.Turns <= 60;
                case BattleFlowEventKind.CooldownChanged: return target.Unit.Form.SkillIds.Contains(change.SkillId) || target.Unit.Form.HiddenSkillIds.Contains(change.SkillId);
                case BattleFlowEventKind.ResourceChanged: return target.Resource != null;
                case BattleFlowEventKind.HealthSpent: return source == target && change.Amount >= 0;
                case BattleFlowEventKind.HealthBalanced: return source.Unit.Slot.Side == target.Unit.Slot.Side && change.Amount > 0;
                case BattleFlowEventKind.InjuryApplied: return target.Unit.Definition is HeroDefinition && change.Amount > 0;
                case BattleFlowEventKind.OpeningMaxHealthApplied: return isOpening && source == target && change.Amount > target.Stats.MaxHealth;
                case BattleFlowEventKind.OpeningAttackBonusApplied: return source == target && change.Amount > 0;
                case BattleFlowEventKind.ArtifactStateChanged:
                    return source == target && target.Unit.Artifact != null &&
                        Enum.IsDefined(typeof(ArtifactCounter), change.Counter) && change.Amount >= 0 && change.Amount <= 10;
                case BattleFlowEventKind.ArtifactTriggered:
                    return source == target && target.Unit.Artifact?.Id == change.SkillId;
                case BattleFlowEventKind.TurnEffectTriggered: return source == target && !string.IsNullOrWhiteSpace(change.SkillId);
                case BattleFlowEventKind.StatusApplied: return change.Status.HasValue && change.Turns > 0 && change.Turns <= (change.Status == BattleStatusKind.CriticalCharge ? 99 : 60) && change.Amount >= 0;
                case BattleFlowEventKind.StatusRemoved: return change.Status.HasValue;
                default: return true;
            }
        }

        // change 是 BattleChange 结算变更，events 是 List<BattleFlowEvent> 事件队列。返回 void，写入实际战斗状态及对应事件。
        // change 为 BattleChange 权威变更，events 为 List<BattleFlowEvent> 事件序列，endingTurn 为 bool 回合末阶段。返回 void，按序写入事件。
        private void Apply(BattleChange change, List<BattleFlowEvent> events, bool endingTurn = false)
        {
            string source = change.SourceId;
            string target = change.TargetId;
            if (change.Kind == BattleFlowEventKind.UnitAdded)
            {
                AddSummonedMonster(change, events);
                return;
            }
            if (change.Kind == BattleFlowEventKind.SoulChanged)
            {
                int side = (int)change.Side;
                soul[side] = (int)Math.Clamp((long)soul[side] + change.Amount, 0L, rules.MaximumSoul);
                Emit(events, change.Kind, source, amount: soul[side], side: change.Side);
                return;
            }
            if (change.Kind == BattleFlowEventKind.Action)
            {
                Emit(events, change.Kind, source, target, skillId: change.SkillId,
                    presentationId: change.PresentationId, origin: change.Origin, statusKind: change.Status);
                return;
            }

            var unit = byId[target];
            if (change.Kind == BattleFlowEventKind.OpeningMaxHealthApplied)
            {
                int previous = unit.MaximumHealth;
                unit.Stats = unit.Stats.WithMaxHealth(change.Amount);
                unit.Health = BattleStats.RescaleCurrentHealth(unit.Health, previous, unit.MaximumHealth);
                Emit(events, change.Kind, source, target, change.Amount, remainingHealth: unit.Health, maximumHealth: unit.MaximumHealth);
                return;
            }
            if (change.Kind == BattleFlowEventKind.UnitExtinct)
            {
                if (unit.Health == 0 && !unit.IsExtinct)
                {
                    unit.IsExtinct = true;
                    Emit(events, change.Kind, source, target);
                }
                return;
            }
            // 禁复活提示发生在阵亡之后，普通效果拒绝仍然不能作用于死者。
            if (change.Kind == BattleFlowEventKind.EffectRejected && change.Rejection == BattleEffectRejection.RevivalBlocked)
            {
                if (version > BattlePreviewFactory.RetainedProvokeRulesVersion && unit.Health == 0 && !unit.IsExtinct)
                    Emit(events, change.Kind, source, target, rejection: change.Rejection);
                return;
            }
            if (change.Kind == BattleFlowEventKind.UnitRevived)
            {
                if (unit.Health != 0 || unit.IsExtinct) return;
                // 上一条生命的状态先退场，再发复活事件。复活技能附带的同名新状态由后续变更独立施加。
                var priorStatuses = unit.Statuses.ToArray();
                unit.Statuses.Clear();
                foreach (var status in priorStatuses)
                    Emit(events, BattleFlowEventKind.StatusRemoved, source, target, statusKind: status.Kind, status: status);
                unit.Health = Math.Min(unit.MaximumHealth, change.Amount);
                if (version <= BattlePreviewFactory.ResetRevivalReadinessRulesVersion) unit.Readiness = 0;
                Emit(events, change.Kind, source, target, unit.Health, remainingHealth: unit.Health, maximumHealth: unit.MaximumHealth);
                return;
            }
            // 死亡神器必须在持有者阵亡时写入触发提示与次数，否则复活后会重复发动。
            if (unit.Health == 0 && change.Kind != BattleFlowEventKind.InjuryApplied &&
                change.Kind != BattleFlowEventKind.ArtifactStateChanged && change.Kind != BattleFlowEventKind.ArtifactTriggered) return;
            if (change.Kind == BattleFlowEventKind.ExtraTurnGranted)
            {
                if (extraTurn == null)
                {
                    extraTurn = unit;
                    Emit(events, change.Kind, source, target);
                }
                return;
            }
            switch (change.Kind)
            {
                case BattleFlowEventKind.Damage:
                    if (change.HitKind != BattleHitKind.None) byId[source].MightReady = false;
                    bool skillNullified = change.Status == BattleStatusKind.SkillNullifier;
                    ApplyDamage(unit, source, change.Amount, change.HitKind, events, skillNullified ? null : PeriodicStatus(unit, change),
                        change.ImmortalityPreventedLethalDamage, change.IsAdditionalDamage, skillNullified);
                    break;
                case BattleFlowEventKind.ResourceChanged:
                    ChangeResource(unit, source, change.Amount, events);
                    break;
                case BattleFlowEventKind.InjuryApplied:
                    int injury = Math.Min(change.Amount, unit.Stats.MaxHealth / 2 - unit.InjuryAmount);
                    if (injury <= 0) break;
                    unit.InjuryAmount += injury;
                    unit.Health = Math.Min(unit.Health, unit.MaximumHealth);
                    Emit(events, change.Kind, source, target, injury, remainingHealth: unit.Health, maximumHealth: unit.MaximumHealth);
                    break;
                case BattleFlowEventKind.HealthSpent:
                    int spent = Math.Min(Math.Max(0, unit.Health - 1), change.Amount);
                    unit.Health -= spent;
                    Emit(events, change.Kind, source, target, spent, remainingHealth: unit.Health, maximumHealth: unit.MaximumHealth);
                    break;
                case BattleFlowEventKind.HealthBalanced:
                    int balanced = Math.Min(change.Amount, unit.MaximumHealth - unit.Health);
                    unit.Health += balanced;
                    Emit(events, change.Kind, source, target, balanced, remainingHealth: unit.Health, maximumHealth: unit.MaximumHealth);
                    break;
                case BattleFlowEventKind.OpeningAttackBonusApplied:
                    unit.OpeningAttackBonus = (int)Math.Min(int.MaxValue, (long)unit.OpeningAttackBonus + change.Amount);
                    Emit(events, change.Kind, source, target, unit.OpeningAttackBonus);
                    break;
                case BattleFlowEventKind.TurnEffectTriggered:
                    unit.TriggeredTurnEffects.Add(change.SkillId);
                    break;
                case BattleFlowEventKind.LethalProtectionConsumed:
                    unit.LethalProtectionConsumed = true;
                    Emit(events, change.Kind, source, target);
                    break;
                case BattleFlowEventKind.ArtifactStateChanged:
                    unit.ArtifactCounters[change.Counter] = change.Amount;
                    break;
                case BattleFlowEventKind.ArtifactTriggered:
                    Emit(events, change.Kind, source, target, change.Amount, skillId: change.SkillId,
                        presentationId: endingTurn && version > BattlePreviewFactory.LegacyReactionRulesVersion
                            ? BattleFlowEvent.TurnEndArtifactPresentation : change.PresentationId);
                    break;
                case BattleFlowEventKind.Healing:
                    int calculatedHealing = BattleFrenzyMath.Healing(change.Amount, unit.Frenzy);
                    int healing = Math.Min(calculatedHealing, unit.MaximumHealth - unit.Health);
                    unit.Health += healing;
                    var healStatus = PeriodicStatus(unit, change);
                    Emit(events, change.Kind, source, target, healing, statusKind: healStatus?.Kind, status: healStatus,
                        remainingHealth: unit.Health, maximumHealth: unit.MaximumHealth, calculatedHealing: calculatedHealing);
                    break;
                case BattleFlowEventKind.ReadinessChanged:
                    unit.Readiness = (int)Math.Clamp((long)unit.Readiness + change.Amount, 0L, 1000000L);
                    Emit(events, change.Kind, source, target, unit.Readiness);
                    break;
                case BattleFlowEventKind.CooldownChanged:
                    int cooldown = unit.Cooldowns.TryGetValue(change.SkillId, out int value) ? value : 0;
                    int nextCooldown = (int)Math.Clamp((long)cooldown + change.Amount, 0L, 60L);
                    ChangeCooldown(unit, source, change.SkillId, nextCooldown, events, Math.Max(0, cooldown - nextCooldown));
                    break;
                case BattleFlowEventKind.StatusApplied:
                    var kind = change.Status.Value;
                    if (version > BattlePreviewFactory.RetainedProvokeRulesVersion && BattleSkillResolver.IsProvoke(kind) &&
                        (!byId.TryGetValue(change.StatusSourceId ?? source, out var provoker) || provoker.Health <= 0)) break;
                    bool stackable = BattleStatusSnapshot.IsStackable(kind);
                    ulong instanceId = change.StatusInstanceId;
                    if (stackable && instanceId == 0) instanceId = eventSequence + 1;
                    int strength = change.Amount;
                    int duration = change.Turns;
                    if (kind == BattleStatusKind.Barrier && unit.Frenzy != null)
                    {
                        var previousBarrier = unit.Statuses.FirstOrDefault(item => item.Kind == kind);
                        strength = Math.Max(previousBarrier?.Strength ?? 0, BattleFrenzyMath.Barrier(strength, unit.Frenzy));
                        duration = Math.Max(duration, previousBarrier?.RemainingTurns ?? 0);
                    }
                    var status = new BattleStatusSnapshot(kind, duration, strength, change.StatusSourceId ?? source, instanceId);
                    int index = stackable ? -1 : unit.Statuses.FindIndex(item => item.Kind == kind);
                    if (index < 0) unit.Statuses.Add(status);
                    else unit.Statuses[index] = status;
                    Emit(events, change.Kind, source, target, statusKind: change.Status, status: status);
                    break;
                case BattleFlowEventKind.StatusDurationChanged:
                    int durationIndex = unit.Statuses.FindIndex(item => item.Kind == change.Status.Value &&
                        item.InstanceId == change.StatusInstanceId);
                    if (durationIndex < 0) break;
                    var previous = unit.Statuses[durationIndex];
                    var extended = new BattleStatusSnapshot(previous.Kind, change.Turns, previous.Strength,
                        previous.SourceId, previous.InstanceId);
                    unit.Statuses[durationIndex] = extended;
                    Emit(events, change.Kind, source, target, extended.RemainingTurns, statusKind: extended.Kind, status: extended);
                    break;
                case BattleFlowEventKind.StatusRemoved:
                    RemoveStatus(unit, source, change.Status.Value, events, change.StatusInstanceId);
                    break;
                case BattleFlowEventKind.EffectRejected:
                    Emit(events, change.Kind, source, target, statusKind: change.Status, rejection: change.Rejection);
                    break;
            }
        }

        // unit 为 State 承伤者，source 为 string 来源，amount 是 int 伤害，hit 为 BattleHitKind，events 为 List<BattleFlowEvent> 事件队列。
        // periodic 为 BattleStatusSnapshot 持续状态，projectedImmortalitySave、isAdditionalDamage、skillNullified 是 bool 不死、独立追加、技能免伤标记。返回 void，应用伤害并记录原因。
        private void ApplyDamage(State unit, string source, int amount, BattleHitKind hit, List<BattleFlowEvent> events,
            BattleStatusSnapshot periodic = null, bool projectedImmortalitySave = false, bool isAdditionalDamage = false, bool skillNullified = false)
        {
            int floor = unit.Statuses.Any(item => item.Kind == BattleStatusKind.Immortality) ? 1 : 0;
            bool invincible = skillNullified || unit.Statuses.Any(item => item.Kind == BattleStatusKind.Invincible);
            int afterBarrier = invincible ? 0 : Absorb(unit, amount, source, events);
            bool immortalityPreventedLethalDamage = floor == 1 && !invincible &&
                (projectedImmortalitySave || afterBarrier >= unit.Health);
            int damage = floor == 0 ? afterBarrier : Math.Min(unit.Health - floor, afterBarrier);
            unit.Health = Math.Max(floor, unit.Health - damage);
            // 生命快照仍受不死保护，攻击跳字报告扣盾后的命中值。持续伤害不改变原口径。
            int reported = version > BattlePreviewFactory.CappedImmortalRulesVersion && immortalityPreventedLethalDamage &&
                (hit != BattleHitKind.None || isAdditionalDamage) ? afterBarrier : damage;
            Emit(events, BattleFlowEventKind.Damage, source, unit.Id, reported,
                statusKind: skillNullified ? BattleStatusKind.SkillNullifier : periodic?.Kind ?? (invincible ? BattleStatusKind.Invincible : (BattleStatusKind?)null),
                status: periodic, hitKind: hit, remainingHealth: unit.Health, maximumHealth: unit.MaximumHealth,
                immortalityPreventedLethalDamage: immortalityPreventedLethalDamage, isAdditionalDamage: isAdditionalDamage);
            if (unit.Health == 0)
            {
                Emit(events, BattleFlowEventKind.UnitDefeated, source, unit.Id, statusKind: periodic?.Kind, status: periodic);
                if (version > BattlePreviewFactory.RetainedProvokeRulesVersion)
                {
                    foreach (var recipient in units)
                    foreach (var status in recipient.Statuses.Where(item =>
                        item.SourceId == unit.Id && BattleSkillResolver.IsProvoke(item.Kind)).ToArray())
                        RemoveStatus(recipient, unit.Id, status.Kind, events, status.InstanceId);
                }
                foreach (var status in unit.Statuses.Where(status => BattleSkillResolver.IsResetOnDefeat(status.Kind)).ToArray())
                    RemoveStatus(unit, source, status.Kind, events, status.InstanceId);
            }
        }

        private static BattleStatusSnapshot PeriodicStatus(State unit, BattleChange change) =>
            change.Status.HasValue ? unit.Statuses.FirstOrDefault(status => status.Kind == change.Status &&
                status.InstanceId == change.StatusInstanceId) : null;

        private void ApplyStartOfTurnEffects(State unit, List<BattleFlowEvent> events)
        {
            var ticking = unit.Statuses.Where(status => status.DecreasesAtTurnStart).ToArray();
            if (resolver is IBattleLifecycleResolver lifecycle)
            {
                var changes = lifecycle.StartOfTurn(Capture(), unit.Id, ArtifactRandom(1));
                if (changes.Count > 512 || changes.Any(change => !IsValid(change) ||
                    change.Kind == BattleFlowEventKind.Action || change.Kind == BattleFlowEventKind.ExtraTurnGranted))
                    throw new InvalidOperationException("Battle periodic program returned invalid changes.");
                foreach (var change in changes) Apply(change, events);
            }
            else
            {
                foreach (var status in ticking.Where(item => item.Kind == BattleStatusKind.Poison))
                {
                    int damage = EpicSevenCombatMath.ScaleHealth(unit.MaximumHealth, status.Strength);
                    ApplyDamage(unit, status.SourceId, damage, BattleHitKind.None, events, status);
                    if (unit.Health == 0) return;
                }
            }
            if (unit.Health > 0)
                foreach (var status in ticking) DecreaseStatusDuration(unit, status, events);
        }

        private int Absorb(State unit, int amount, string source, List<BattleFlowEvent> events)
        {
            int index = unit.Statuses.FindIndex(item => item.Kind == BattleStatusKind.Barrier);
            if (index < 0 || amount == 0) return amount;
            var barrier = unit.Statuses[index];
            int absorbed = Math.Min(amount, barrier.Strength);
            Emit(events, BattleFlowEventKind.BarrierAbsorbed, source, unit.Id, absorbed);
            if (barrier.Strength == absorbed)
                RemoveStatus(unit, source, BattleStatusKind.Barrier, events);
            else
                unit.Statuses[index] = new BattleStatusSnapshot(barrier.Kind, barrier.RemainingTurns, barrier.Strength - absorbed, barrier.SourceId);
            return amount - absorbed;
        }

        private void RemoveStatus(State unit, string source, BattleStatusKind kind, List<BattleFlowEvent> events,
            ulong instanceId = 0)
        {
            for (int index = 0; index < unit.Statuses.Count;)
            {
                var status = unit.Statuses[index];
                if (status.Kind != kind || (instanceId != 0 && status.InstanceId != instanceId))
                {
                    index++;
                    continue;
                }
                unit.Statuses.RemoveAt(index);
                Emit(events, BattleFlowEventKind.StatusRemoved, source, unit.Id, statusKind: kind, status: status);
            }
        }

        private void ChangeResource(State unit, string source, int delta, List<BattleFlowEvent> events)
        {
            if (delta == 0 || unit.Resource == null) return;
            int next = (int)Math.Clamp((long)unit.ResourceAmount + delta, 0L, unit.Resource.Maximum);
            if (next == unit.ResourceAmount) return;
            unit.ResourceAmount = next;
            Emit(events, BattleFlowEventKind.ResourceChanged, source, unit.Id, next);
        }

        private void ChangeCooldown(State unit, string source, string skill, int value, List<BattleFlowEvent> events,
            int cooldownReduction = 0)
        {
            if (value == 0) unit.Cooldowns.Remove(skill);
            else unit.Cooldowns[skill] = value;
            Emit(events, BattleFlowEventKind.CooldownChanged, source, unit.Id, value, skillId: skill,
                cooldownReduction: cooldownReduction);
        }

        private void FinishTurn(State unit, BattleStatusSnapshot[] previous, List<BattleFlowEvent> events,
            HashSet<BattleStatusKind> refreshed = null)
        {
            foreach (var skill in unit.Unit.Form.SkillIds.Concat(unit.Unit.Form.HiddenSkillIds))
                if (unit.Cooldowns.TryGetValue(skill, out int cooldown) &&
                    !unit.TriggeredTurnEffects.Contains(BattleSkillResolver.AnyDefeatCooldownPrefix + skill))
                    ChangeCooldown(unit, unit.Id, skill, cooldown - 1, events);
            foreach (var status in previous)
            {
                if (status.DecreasesAtTurnStart || refreshed?.Contains(status.Kind) == true || status.Kind == BattleStatusKind.SpiritlordProtection ||
                    status.Kind == BattleStatusKind.SkillNullifier || status.Kind == BattleStatusKind.MagicBarrier ||
                    (BattleSkillResolver.IsIntrinsicStatus(status.Kind) && status.Kind != BattleStatusKind.CriticalCharge) || status.Kind == BattleStatusKind.WeaknessExploit ||
                    status.Kind == BattleStatusKind.Torrent) continue;
                DecreaseStatusDuration(unit, status, events);
            }
            if (unit.Health > 0 && resolver is IBattleLifecycleResolver lifecycle)
                ApplyLifecycle(lifecycle.TurnEnd(Capture(), unit.Id, ArtifactRandom(2)), events, endingActorId: unit.Id);
            Emit(events, BattleFlowEventKind.TurnEnded, unit.Id);
            CompleteFrenzyTurn(events);
        }

        private void DecreaseStatusDuration(State unit, BattleStatusSnapshot status, List<BattleFlowEvent> events)
        {
            int index = unit.Statuses.FindIndex(item => item.Kind == status.Kind && item.InstanceId == status.InstanceId);
            if (index < 0) return;
            var remaining = unit.Statuses[index];
            if (remaining.RemainingTurns == 1)
                RemoveStatus(unit, unit.Id, remaining.Kind, events, remaining.InstanceId);
            else
            {
                var updated = new BattleStatusSnapshot(remaining.Kind, remaining.RemainingTurns - 1,
                    remaining.Strength, remaining.SourceId, remaining.InstanceId);
                unit.Statuses[index] = updated;
                Emit(events, BattleFlowEventKind.StatusDurationChanged, unit.Id, unit.Id, statusKind: updated.Kind, status: updated);
            }
        }

        /// <summary>区分回合结束的己方治疗、开局及换波的饼干治疗，以及禁强阻止友方强化的提示。</summary>
        /// <param name="change">BattleChange，已通过来源和目标存在性检查的事件。</param>
        /// <param name="endingActorId">string，结束回合的行动者，开局及换波时为空。</param>
        /// <returns>bool，是否允许在此阶段结算该友方支援事件。</returns>
        private bool ValidSupportChange(BattleChange change, string endingActorId)
        {
            bool rejection = change.Kind == BattleFlowEventKind.EffectRejected;
            if (change.Kind != BattleFlowEventKind.Healing && !rejection) return false;
            var source = byId[change.SourceId].Unit;
            var target = byId[change.TargetId];
            if (source.Slot.Side != target.Unit.Slot.Side) return false;
            if (rejection && change.Status.HasValue &&
                change.Rejection == (version > BattlePreviewFactory.RetainedProvokeRulesVersion
                    ? BattleEffectRejection.BuffPrevented : BattleEffectRejection.Blocked))
                return target.Statuses.Any(status => status.Kind == BattleStatusKind.Unbuffable);
            if (rejection && (change.Status != BattleStatusKind.Unhealable ||
                change.Rejection != BattleEffectRejection.HealingPrevented)) return false;
            return endingActorId == null
                ? source.Artifact?.Effect == "opening_team_heal"
                : change.SourceId == endingActorId;
        }

        // changes 为 IReadOnlyList<BattleChange> 阶段变更，events 为 List<BattleFlowEvent> 输出，isOpening 为 bool 开局标记，
        // endingActorId 为 string 回合末角色标识（其他阶段为空）。返回 void，校验并按同一阶段投递。
        private void ApplyLifecycle(IReadOnlyList<BattleChange> changes, List<BattleFlowEvent> events,
            bool isOpening = false, string endingActorId = null)
        {
            if (changes.Count > 512 || changes.Any(change => !IsValid(change, isOpening) ||
                change.Kind != BattleFlowEventKind.StatusApplied && change.Kind != BattleFlowEventKind.StatusRemoved &&
                change.Kind != BattleFlowEventKind.ArtifactStateChanged && change.Kind != BattleFlowEventKind.ArtifactTriggered &&
                change.Kind != BattleFlowEventKind.ReadinessChanged && change.Kind != BattleFlowEventKind.ExtraTurnGranted &&
                change.Kind != BattleFlowEventKind.CooldownChanged &&
                !ValidSupportChange(change, endingActorId) &&
                !(isOpening && change.Kind == BattleFlowEventKind.OpeningMaxHealthApplied) &&
                !(turn == 0 && (change.Kind == BattleFlowEventKind.OpeningAttackBonusApplied ||
                    change.Kind == BattleFlowEventKind.SoulChanged))))
                throw new InvalidOperationException("Battle lifecycle program returned invalid changes.");
            if (isOpening && changes.Where(c => c.Kind == BattleFlowEventKind.OpeningMaxHealthApplied)
                .GroupBy(c => c.TargetId).Any(group => group.Count() > 1))
                throw new InvalidOperationException("Duplicate opening maximum health change.");
            foreach (var change in changes) Apply(change, events, endingTurn: endingActorId != null);
        }

        // events 是 List<BattleFlowEvent> 事件队列。返回 void，推进至下一可操作的回合或战斗结束。
        private void Advance(List<BattleFlowEvent> events)
        {
            while (true)
            {
                bool allyAlive = units.Any(unit => unit.Health > 0 && unit.Unit.Slot.Side == BattleSide.Ally);
                bool enemyAlive = units.Any(unit => unit.Health > 0 && unit.Unit.Slot.Side == BattleSide.Enemy) &&
                    !DefeatedWaveBosses();
                if (allyAlive && !enemyAlive && HasNextWave)
                {
                    if (turn >= rules.MaxTurns) { End(events, BattleOutcome.Draw); return; }
                    BeginNextWave(events);
                    continue;
                }
                if (!allyAlive || !enemyAlive || turn >= rules.MaxTurns)
                {
                    End(events, allyAlive == enemyAlive ? BattleOutcome.Draw :
                        allyAlive ? BattleOutcome.AllyVictory : BattleOutcome.EnemyVictory);
                    return;
                }
                var living = units.Where(unit => unit.Health > 0).ToArray();
                var granted = extraTurn;
                extraTurn = null;
                if (granted?.Health <= 0) granted = null;
                if (granted == null && living.All(unit => unit.Readiness < Ready))
                {
                    long ticks = long.MaxValue;
                    foreach (var unit in living)
                    {
                        long speed = Speed(unit);
                        if (speed > 0) ticks = Math.Min(ticks, (Ready - unit.Readiness + speed - 1) / speed);
                    }
                    if (ticks == long.MaxValue)
                    {
                        End(events, BattleOutcome.Draw);
                        return;
                    }
                    foreach (var unit in living)
                        unit.Readiness = (int)Math.Min(1000000L, unit.Readiness + ticks * Speed(unit));
                }
                actor = granted ?? living.OrderByDescending(unit => unit.Readiness).First();
                if (granted != null && actor.Unit.EquippedSets?.ContainsKey("might") == true)
                    actor.MightReady = true;
                turn++;
                foreach (var unit in units)
                    unit.TriggeredTurnEffects.RemoveWhere(key => !key.StartsWith(BattleSkillResolver.OncePerBattlePrefix, StringComparison.Ordinal) &&
                        !key.StartsWith(BattleSkillResolver.AnyDefeatCooldownPrefix, StringComparison.Ordinal) &&
                        ((!BattleSkillResolver.IsEnemyDefeatGate(key) && !key.StartsWith(BattleSkillResolver.LightAttackGatePrefix, StringComparison.Ordinal)) || unit == actor));
                Emit(events, BattleFlowEventKind.TurnStarted, actor.Id);
                foreach (string skill in actor.Unit.Form.SkillIds)
                {
                    if (actor.TriggeredTurnEffects.Remove(BattleSkillResolver.AnyDefeatCooldownPrefix + skill) &&
                        actor.Cooldowns.ContainsKey(skill))
                        ChangeCooldown(actor, actor.Id, skill, 0, events);
                }
                int firstPeriodicEvent = events.Count;
                ApplyStartOfTurnEffects(actor, events);
                // 仅旧局在回合初复活后重新排队。新局沿用已经开始的回合，不再触发一次回合初效果。
                bool skipRevivedTurn = version <= BattlePreviewFactory.ResetRevivalReadinessRulesVersion &&
                    events.Skip(firstPeriodicEvent).Any(item => item.Kind == BattleFlowEventKind.UnitRevived && item.TargetId == actor.Id);
                if (actor.Health == 0 || skipRevivedTurn)
                {
                    CompleteFrenzyTurn(events);
                    continue;
                }
                ChangeResource(actor, actor.Id, actor.Resource?.TurnGain ?? 0, events);
                var control = actor.Statuses.FirstOrDefault(status => BattleSkillResolver.IsImmobilizing(status.Kind));
                if (control == null) return;
                actor.Readiness = 0;
                Emit(events, BattleFlowEventKind.TurnSkipped, actor.Id, statusKind: control.Kind);
                FinishTurn(actor, actor.Statuses.ToArray(), events);
            }
        }

        private void End(List<BattleFlowEvent> events, BattleOutcome result)
        {
            outcome = result;
            actor = null;
            Emit(events, BattleFlowEventKind.BattleEnded, result: result);
        }

        private BattleSnapshot Capture() => new BattleSnapshot(id, version, commandSequence, eventSequence, turn,
            actor?.Id, outcome, soul[0], soul[1], units.Select(unit => unit.Snapshot()).ToArray(), frenzy: CaptureFrenzy(), mode: rules.Mode,
            wave: CaptureWave());

        private void Emit(List<BattleFlowEvent> events, BattleFlowEventKind kind, string source = null,
            string target = null, int amount = 0, string skillId = null, string presentationId = null,
            BattleActionOrigin origin = BattleActionOrigin.Primary, BattleStatusKind? statusKind = null,
            BattleStatusSnapshot status = null, BattleSide? side = null, BattleOutcome? result = null,
            BattleHitKind hitKind = BattleHitKind.None, BattleEffectRejection? rejection = null,
            bool useSoulBurn = false, int? remainingHealth = null, int? maximumHealth = null,
            bool immortalityPreventedLethalDamage = false, int cooldownReduction = 0,
            BattleUnitSnapshot addedUnit = null, BattleWaveSnapshot wave = null, IReadOnlyList<BattleUnitSnapshot> waveUnits = null,
            int calculatedHealing = 0, bool isAdditionalDamage = false)
        {
            if (source != null && byId.TryGetValue(source, out var unit))
            {
                switch (kind)
                {
                    case BattleFlowEventKind.TurnStarted:
                        if (unit.Contribution.FirstTurn == 0) unit.Contribution.FirstTurn = turn;
                        break;
                    case BattleFlowEventKind.Damage:
                        byId[target].Contribution.DamageTaken += amount;
                        if (unit.Unit.Slot.Side != byId[target].Unit.Slot.Side) unit.Contribution.Damage += amount;
                        break;
                    case BattleFlowEventKind.Healing:
                        unit.Contribution.Healing += amount;
                        break;
                    case BattleFlowEventKind.UnitDefeated:
                        if (unit.Unit.Slot.Side != byId[target].Unit.Slot.Side) unit.Contribution.Kills++;
                        break;
                    case BattleFlowEventKind.UnitRevived:
                        unit.Contribution.Revives++;
                        break;
                    case BattleFlowEventKind.StatusApplied:
                        if (BattleSkillResolver.IsHarmful(statusKind.Value)) unit.Contribution.Debuffs++;
                        else if (!BattleSkillResolver.IsExclusiveTimedStatus(statusKind.Value)) unit.Contribution.Buffs++;
                        break;
                }
            }
            events.Add(new BattleFlowEvent(++eventSequence, turn, kind, source, target, amount, skillId, presentationId,
                origin, statusKind, status, side, result, hitKind, rejection, useSoulBurn, remainingHealth, maximumHealth,
                immortalityPreventedLethalDamage, cooldownReduction, addedUnit, wave, waveUnits, calculatedHealing, isAdditionalDamage));
        }

        private long Speed(State unit) => unit.Statuses.Any(status => status.Kind == BattleStatusKind.Seal) ? unit.Speed : unit.Speed +
            (resolver is IBattleSpeedResolver stats ? stats.SpeedBonus(unit.Unit, unit.Health, unit.MaximumHealth) : 0) +
            (resolver is IBattleStatusSpeedResolver conditional ? conditional.StatusSpeedBonus(unit.Unit, unit.Statuses, unit.SpeedRateBp) : 0);

        private sealed class State
        {
            public State(BattleUnit unit, int readiness)
            {
                Unit = unit; Stats = unit.Stats; Health = unit.CurrentHealth; Readiness = readiness;
                if (unit.Artifact != null) ArtifactCounters = new Dictionary<ArtifactCounter, int>();
            }
            public BattleUnit Unit { get; }
            public BattleStats Stats { get; set; }
            public string Id => Unit.InstanceId;
            public int Health { get; set; }
            public BattleContribution Contribution;
            public bool MightReady { get; set; }
            public int InjuryAmount { get; set; }
            public bool IsExtinct { get; set; }
            public bool LethalProtectionConsumed { get; set; }
            public BattleFrenzyStage Frenzy { get; set; }
            public int MaximumHealth => BattleFrenzyMath.MaximumHealth(Stats.MaxHealth, InjuryAmount, Frenzy);
            public int OpeningAttackBonus { get; set; }
            public HashSet<string> TriggeredTurnEffects { get; } = new HashSet<string>(StringComparer.Ordinal);
            public BattleResourceDefinition Resource => (Unit.Definition as HeroDefinition)?.Resource;
            public int ResourceAmount { get; set; }
            public int Readiness { get; set; }
            public Dictionary<ArtifactCounter, int> ArtifactCounters { get; }
            public Dictionary<string, int> Cooldowns { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
            public List<BattleStatusSnapshot> Statuses { get; } = new List<BattleStatusSnapshot>();
            public long SpeedRateBp => 10000L +
                Math.Max(Statuses.FirstOrDefault(item => item.Kind == BattleStatusKind.SpeedUp)?.Strength ?? 0,
                    Statuses.FirstOrDefault(item => item.Kind == BattleStatusKind.GreaterSpeedUp)?.Strength ?? 0) -
                (Statuses.FirstOrDefault(item => item.Kind == BattleStatusKind.SpeedDown)?.Strength ?? 0) +
                (Statuses.FirstOrDefault(item => item.Kind == BattleStatusKind.Rage)?.Strength ?? 0) +
                (Statuses.FirstOrDefault(item => item.Kind == BattleStatusKind.BloodAura)?.Strength ?? 0) +
                (Statuses.FirstOrDefault(item => item.Kind == BattleStatusKind.SpeedMomentum)?.Strength ?? 0) +
                EquipmentSets.RevengeBonus(Unit.EquippedSets?.ContainsKey("revenge") == true, Health, MaximumHealth) +
                BattleArtifactStats.SpeedBonus(Unit.Artifact, Unit.ArtifactLevel, Health, MaximumHealth,
                    ArtifactCounters?.GetValueOrDefault(ArtifactCounter.Stack) ?? 0);
            public long Speed => Stats.Speed * Math.Max(0L, SpeedRateBp) / 10000L;
            public BattleUnitSnapshot Snapshot() => new BattleUnitSnapshot(Unit, Stats, Health, Readiness,
                new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(Cooldowns, StringComparer.Ordinal)),
                Array.AsReadOnly(Statuses.ToArray()), ResourceAmount, InjuryAmount, OpeningAttackBonus,
                Array.AsReadOnly(TriggeredTurnEffects.ToArray()), ArtifactCounters == null ? null :
                    new ReadOnlyDictionary<ArtifactCounter, int>(new Dictionary<ArtifactCounter, int>(ArtifactCounters)), IsExtinct, LethalProtectionConsumed, Frenzy)
                { Contribution = Contribution, MightReady = MightReady };
        }
    }
}
