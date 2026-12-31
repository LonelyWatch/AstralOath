using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace AstralOath.Shared.Battle
{
    public enum BattleOutcome { InProgress, AllyVictory, EnemyVictory, Draw }
    public enum BattleMode { Pve, Pvp }
    public enum BattleActionOrigin { Primary, DualAttack, Counter, ExtraAttack, Passive }
    public enum BattleHitKind { None, Miss, Normal, Crushing, Critical }
    public enum BattleEffectRejection { Blocked, Resisted, ChanceFailed, Missed, HealingPrevented, RevivalBlocked, BuffPrevented }
    public enum BattleStatusKind
    {
        AttackUp, DefenseUp, Immunity, Barrier, Stun, Counter,
        SpeedUp, SpeedDown, AttackDown, DefenseDown, Unhealable, Silence, EvasionUp, CriticalResistanceUp, Stealth, Provoke, Indomitable,
        GreaterSpeedUp, CriticalDamageUp, EffectivenessUp, Poison, Invincible,
        CriticalChanceUp, ContinuousHealing, Burn, Bleed, Immortality, HitChanceDown,
        GreaterAttackUp, Unbuffable, DamageLimit, SpiritlordProtection, Rage, Targeted, Reflect, Bomb, VampiricTouch,
        MagicNail, Sleep, Restrict, Bind, SkillNullifier, Vigor, Idol, Venom, Perception, MagicBarrier,
        Frostbite, Rupture, PenetrationResistanceUp, AttackGrowth, SpiritBlessing, WeaknessExploit, Phantom, CriticalCharge, DeathGrowth, Escort, DefenseGrowth, GuardHitCount, AttackMomentum, SpeedMomentum, KirisFocus, ReviveBuff, Lovely, WarGod, Laceration, Curse, MindsEye, EffectResistanceUp, BloodAura, Lifesteal, SkillDamageMomentum,
        HitChanceUp, Torrent,
        Fear, RedirectedProvoke, Seal
    }
    public enum BattleFlowEventKind
    {
        BattleStarted, TurnStarted, Action, Damage, Healing, ReadinessChanged,
        StatusApplied, StatusRemoved, CooldownChanged, SoulChanged, BarrierAbsorbed,
        UnitDefeated, TurnSkipped, TurnEnded, BattleEnded, EffectRejected, ResourceChanged, StatusDurationChanged, ExtraTurnGranted, InjuryApplied, OpeningAttackBonusApplied, TurnEffectTriggered, UnitRevived, ArtifactStateChanged, ArtifactTriggered, UnitExtinct, LethalProtectionConsumed, HealthSpent, HealthBalanced, FrenzyChanged,
        WaveStarted, UnitAdded, OpeningMaxHealthApplied
    }
    internal enum ArtifactCounter { Stack, Cooldown, DelayedTurn }

    public enum BattleCommandStatus
    {
        Accepted, Duplicate, WrongBattle, WrongRulesVersion, SequenceMismatch, WrongActor,
        UnknownSkill, UnknownTarget, BattleEnded, CommandIdConflict, SkillOnCooldown, InvalidAction, InvalidResolution
    }

    public sealed class BattleSkillCommand : IBattleCommand
    {
        public BattleSkillCommand(string battleId, uint rulesVersion, ulong sequence, string commandId,
            string actorId, string skillId, string targetId, bool useSoulBurn = false)
        {
            BattleId = battleId;
            RulesVersion = rulesVersion;
            Sequence = sequence;
            CommandId = commandId;
            ActorId = actorId;
            SkillId = skillId;
            TargetId = targetId;
            UseSoulBurn = useSoulBurn;
        }

        public string BattleId { get; }
        public uint RulesVersion { get; }
        public ulong Sequence { get; }
        public string CommandId { get; }
        public string ActorId { get; }
        public string SkillId { get; }
        public string TargetId { get; }
        public bool UseSoulBurn { get; }

        internal bool SameInput(BattleSkillCommand other) =>
            BattleId == other.BattleId && RulesVersion == other.RulesVersion && Sequence == other.Sequence &&
            CommandId == other.CommandId && ActorId == other.ActorId && SkillId == other.SkillId &&
            TargetId == other.TargetId && UseSoulBurn == other.UseSoulBurn;
    }

    public sealed class BattleFlowRules
    {
        public const int StandardMaximumSoul = 80;
        public const int SoulPerSlot = 10;

        public BattleFlowRules(int openingReadinessMaxBp = 0, int maxTurns = 200,
            int initialAllySoul = 0, int initialEnemySoul = 0, int maximumSoul = StandardMaximumSoul,
            BattleFrenzyRules frenzy = null, BattleMode mode = BattleMode.Pve)
        {
            if (openingReadinessMaxBp < 0 || openingReadinessMaxBp >= 10000)
                throw new ArgumentOutOfRangeException(nameof(openingReadinessMaxBp));
            if (maxTurns < 1 || maxTurns > 10000) throw new ArgumentOutOfRangeException(nameof(maxTurns));
            if (maximumSoul < 0 || initialAllySoul < 0 || initialEnemySoul < 0 ||
                initialAllySoul > maximumSoul || initialEnemySoul > maximumSoul)
                throw new ArgumentOutOfRangeException(nameof(maximumSoul));
            if (!Enum.IsDefined(typeof(BattleMode), mode)) throw new ArgumentOutOfRangeException(nameof(mode));
            Mode = mode;
            OpeningReadinessMaxBp = openingReadinessMaxBp;
            MaxTurns = maxTurns;
            InitialAllySoul = initialAllySoul;
            InitialEnemySoul = initialEnemySoul;
            MaximumSoul = maximumSoul;
            Frenzy = frenzy;
        }

        public BattleMode Mode { get; }
        public int OpeningReadinessMaxBp { get; }
        public int MaxTurns { get; }
        public int InitialAllySoul { get; }
        public int InitialEnemySoul { get; }
        public int MaximumSoul { get; }
        public BattleFrenzyRules Frenzy { get; }
    }

    public sealed class BattleStatusSnapshot
    {
        internal BattleStatusSnapshot(BattleStatusKind kind, int remainingTurns, int strength)
            : this(kind, remainingTurns, strength, null) { }

        internal BattleStatusSnapshot(BattleStatusKind kind, int remainingTurns, int strength, string sourceId, ulong instanceId = 0)
        {
            SourceId = sourceId;
            InstanceId = instanceId;
            Kind = kind;
            RemainingTurns = remainingTurns;
            Strength = strength;
        }
        public BattleStatusKind Kind { get; }
        public ulong InstanceId { get; }
        public int RemainingTurns { get; }
        public int Strength { get; }
        public string SourceId { get; }

        // cs_player 114, 210, 224, 225, 227 and 236 decrease after their turn-start effect.
        internal bool DecreasesAtTurnStart => Kind == BattleStatusKind.ContinuousHealing || Kind == BattleStatusKind.Poison ||
            Kind == BattleStatusKind.Burn || Kind == BattleStatusKind.Bleed || Kind == BattleStatusKind.Bomb || Kind == BattleStatusKind.Venom;

        internal static bool IsStackable(BattleStatusKind kind) => kind == BattleStatusKind.Poison || kind == BattleStatusKind.Venom ||
            kind == BattleStatusKind.Burn || kind == BattleStatusKind.Bleed || kind == BattleStatusKind.ContinuousHealing || kind == BattleStatusKind.Bomb;
    }

    public sealed class BattleResourceSnapshot
    {
        internal BattleResourceSnapshot(BattleResourceDefinition definition, int amount)
        {
            Kind = definition.Kind;
            Maximum = definition.Maximum;
            Amount = amount;
        }
        public BattleResourceKind Kind { get; }
        public int Maximum { get; }
        public int Amount { get; }
    }

    public struct BattleContribution
    {
        public long Damage { get; internal set; }
        public long DamageTaken { get; internal set; }
        public long Healing { get; internal set; }
        public int Kills { get; internal set; }
        public int Debuffs { get; internal set; }
        public int Buffs { get; internal set; }
        public int Revives { get; internal set; }
        public int FirstTurn { get; internal set; }

        public BattleContribution(long damage, long damageTaken, long healing, int kills, int debuffs, int buffs, int revives, int firstTurn)
        {
            Damage = damage; DamageTaken = damageTaken; Healing = healing; Kills = kills;
            Debuffs = debuffs; Buffs = buffs; Revives = revives; FirstTurn = firstTurn;
        }
    }

    public sealed class BattleUnitSnapshot
    {
        internal BattleUnitSnapshot(BattleUnit unit, BattleStats battleStats, int health, int readinessBp,
            IReadOnlyDictionary<string, int> cooldowns, IReadOnlyList<BattleStatusSnapshot> statuses,
            int resourceAmount, int injuryAmount, int openingAttackBonus, IReadOnlyCollection<string> triggeredTurnEffects,
            IReadOnlyDictionary<ArtifactCounter, int> artifactCounters, bool isExtinct = false, bool lethalProtectionConsumed = false,
            BattleFrenzyStage frenzy = null)
            : this(unit.InstanceId, unit.Definition.Id, unit.Definition.NameKey, unit.Level, unit.Definition.Element,
                unit.Slot, unit.Form, battleStats, health, readinessBp, cooldowns, statuses,
                (unit.Definition as HeroDefinition)?.Resource, resourceAmount, injuryAmount, openingAttackBonus,
                unit.Awakenings ?? 0, unit.Definition is HeroDefinition, triggeredTurnEffects, unit.Artifact, unit.ArtifactLevel, artifactCounters, isExtinct, lethalProtectionConsumed, frenzy)
        {
            MonsterRank = unit.MonsterRank;
            SkillRanks = unit.SkillRanks;
            ImprintDualChance = unit.ImprintDualChance;
            HeroClass = (unit.Definition as HeroDefinition)?.HeroClass;
            equippedSets = unit.EquippedSets;
        }

        private readonly IReadOnlyDictionary<string, int> equippedSets;
        internal int SetCount(string id) => equippedSets != null && equippedSets.TryGetValue(id, out int n) ? n : 0;
        internal bool MightReady { get; set; }

        internal BattleUnitSnapshot(string instanceId, string definitionId, string nameKey, int level, BattleElement element,
            BattleSlot slot, BattleUnitForm form, BattleStats stats, int health, int readinessBp,
            IReadOnlyDictionary<string, int> cooldowns, IReadOnlyList<BattleStatusSnapshot> statuses,
            BattleResourceDefinition resourceRules, int resourceAmount, int injuryAmount, int openingAttackBonus,
            int awakenings, bool isHero, IReadOnlyCollection<string> triggeredTurnEffects, ArtifactTemplate artifact = null,
            int artifactLevel = 0, IReadOnlyDictionary<ArtifactCounter, int> artifactCounters = null, bool isExtinct = false,
            bool lethalProtectionConsumed = false, BattleFrenzyStage frenzy = null)
        {
            IsExtinct = isExtinct;
            LethalProtectionConsumed = lethalProtectionConsumed;
            InstanceId = instanceId;
            DefinitionId = definitionId;
            NameKey = nameKey;
            Level = level;
            Awakenings = awakenings;
            IsHero = isHero;
            Element = element;
            Slot = slot;
            Form = form;
            Stats = stats;
            Frenzy = frenzy;
            CurrentHealth = health;
            InjuryAmount = injuryAmount;
            OpeningAttackBonus = openingAttackBonus;
            TriggeredTurnEffects = triggeredTurnEffects;
            Artifact = artifact;
            ArtifactLevel = artifactLevel;
            ArtifactCounters = artifactCounters;
            ReadinessBp = readinessBp;
            Cooldowns = cooldowns;
            Statuses = statuses;
            ResourceRules = resourceRules;
            Resource = ResourceRules == null ? null : new BattleResourceSnapshot(ResourceRules, resourceAmount);
        }
        public string InstanceId { get; }
        public BattleContribution Contribution { get; internal set; }
        public string DefinitionId { get; }
        public string NameKey { get; }
        public int Level { get; }
        public BattleElement Element { get; }
        public BattleSlot Slot { get; }
        public BattleUnitForm Form { get; }
        public BattleStats Stats { get; }
        public int CurrentHealth { get; }
        public int InjuryAmount { get; }
        public int MaximumHealth => BattleFrenzyMath.MaximumHealth(Stats.MaxHealth, InjuryAmount, Frenzy);
        internal BattleFrenzyStage Frenzy { get; }
        public int OpeningAttackBonus { get; }
        internal IReadOnlyCollection<string> TriggeredTurnEffects { get; }
        internal bool IsHero { get; }
        internal string HeroClass { get; set; }
        public MonsterRank? MonsterRank { get; }
        internal ArtifactTemplate Artifact { get; }
        internal int ArtifactLevel { get; }
        internal IReadOnlyDictionary<ArtifactCounter, int> ArtifactCounters { get; }
        public bool IsAlive => CurrentHealth > 0;
        public bool IsExtinct { get; }
        public bool LethalProtectionConsumed { get; }
        public int ReadinessBp { get; }
        public BattleResourceSnapshot Resource { get; }
        internal BattleResourceDefinition ResourceRules { get; }
        // 实例觉醒数同时供联机自动选技和长按说明使用，不能从同名英雄的预览模板推断。
        public int Awakenings { get; }
        public int Barrier => GetStatus(BattleStatusKind.Barrier)?.Strength ?? 0;
        public IReadOnlyDictionary<string, int> Cooldowns { get; }
        // 展示实例的技能强化档数。旧快照、怪物及无实例的模板不提供该字段。
        internal int ImprintDualChance { get; }
        public IReadOnlyDictionary<string, int> SkillRanks { get; internal set; }
        public IReadOnlyList<BattleStatusSnapshot> Statuses { get; }
        public int GetCooldown(string skillId) => Cooldowns.TryGetValue(skillId, out int turns) ? turns : 0;
        public bool HasSpeedBuff => GetStatus(BattleStatusKind.SpeedUp) != null || GetStatus(BattleStatusKind.GreaterSpeedUp) != null;
        public BattleStatusSnapshot GetStatus(BattleStatusKind kind) => Statuses.FirstOrDefault(status => status.Kind == kind);
    }

    public sealed class BattleWaveDefinition
    {
        public const int MaximumWaves = 10;
        public BattleWaveDefinition(string id, IEnumerable<BattleUnit> enemies, bool isBoss)
        {
            Id = BattleUnitDefinition.RequireKey(id, nameof(id));
            var units = enemies?.ToArray() ?? throw new ArgumentNullException(nameof(enemies));
            if (units.Length < 1 || units.Length > BattleSlot.PositionsPerSide ||
                units.Any(unit => unit == null || unit.Slot.Side != BattleSide.Enemy || !(unit.Definition is MonsterDefinition)) ||
                units.Select(unit => unit.Slot).Distinct().Count() != units.Length ||
                units.Select(unit => unit.InstanceId).Distinct(StringComparer.Ordinal).Count() != units.Length)
                throw new ArgumentException("A wave requires one to four distinct enemy monsters.", nameof(enemies));
            Enemies = Array.AsReadOnly(units.Select(Clone).ToArray()); IsBoss = isBoss;
        }
        public string Id { get; }
        public IReadOnlyList<BattleUnit> Enemies { get; }
        public bool IsBoss { get; }
        private static BattleUnit Clone(BattleUnit unit)
        {
            var copy = BattleUnit.CreateMonster(unit.InstanceId, (MonsterDefinition)unit.Definition, unit.Slot,
                unit.Level, unit.MonsterRank.Value, unit.Stats);
            copy.ApplyDamage(copy.Stats.MaxHealth - unit.CurrentHealth);
            return copy;
        }
    }

    public sealed class BattleWaveSnapshot
    {
        public BattleWaveSnapshot(int index, int count, string id, bool isBoss)
        {
            if (count < 1 || count > BattleWaveDefinition.MaximumWaves || index < 1 || index > count)
                throw new ArgumentOutOfRangeException(nameof(index));
            Id = BattleUnitDefinition.RequireKey(id, nameof(id)); Index = index; Count = count; IsBoss = isBoss;
        }
        public int Index { get; }
        public int Count { get; }
        public string Id { get; }
        public bool IsBoss { get; }
    }

    public sealed class BattleSnapshot : IBattleSnapshot, IBattleResult
    {
        internal BattleSnapshot(string battleId, uint rulesVersion, ulong commandSequence, ulong eventSequence,
            int turn, string currentActorId, BattleOutcome outcome, int allySoul, int enemySoul,
            BattleUnitSnapshot[] units, BattleFrenzySnapshot frenzy = null, BattleMode mode = BattleMode.Pve,
            BattleWaveSnapshot wave = null)
        {
            Mode = mode;
            BattleId = battleId;
            RulesVersion = rulesVersion;
            LastCommandSequence = commandSequence;
            LastEventSequence = eventSequence;
            TurnNumber = turn;
            CurrentActorId = currentActorId;
            Outcome = outcome;
            AllySoul = allySoul;
            EnemySoul = enemySoul;
            Units = Array.AsReadOnly(units);
            Frenzy = frenzy;
            Wave = wave;
        }
        public string BattleId { get; }
        public uint RulesVersion { get; }
        public BattleMode Mode { get; }
        public ulong LastCommandSequence { get; }
        public ulong LastEventSequence { get; }
        public int TurnNumber { get; }
        public string CurrentActorId { get; }
        public BattleOutcome Outcome { get; }
        public int AllySoul { get; }
        public int EnemySoul { get; }
        public IReadOnlyList<BattleUnitSnapshot> Units { get; }
        public BattleFrenzySnapshot Frenzy { get; }
        public BattleWaveSnapshot Wave { get; }
        public BattleUnitSnapshot GetUnit(string instanceId) => Units.FirstOrDefault(unit => unit.InstanceId == instanceId);
        public int GetSoul(BattleSide side) => side == BattleSide.Ally ? AllySoul : EnemySoul;
    }

    public sealed class BattleFlowEvent : IBattleEvent
    {
        // 复用事件已有的表现标识。回合末神器和攻击后神器即便同名，播放时点也不同。
        public const string TurnEndArtifactPresentation = "artifact.turn_end";
        public const string ImpactArtifactPresentation = "artifact.impact";

        internal BattleFlowEvent(ulong sequence, int turn, BattleFlowEventKind kind,
            string sourceId = null, string targetId = null, int amount = 0, string skillId = null,
            string presentationId = null, BattleActionOrigin origin = BattleActionOrigin.Primary,
            BattleStatusKind? statusKind = null, BattleStatusSnapshot status = null, BattleSide? side = null,
            BattleOutcome? outcome = null, BattleHitKind hitKind = BattleHitKind.None,
            BattleEffectRejection? effectRejection = null, bool useSoulBurn = false, int? remainingHealth = null,
            int? maximumHealth = null, bool immortalityPreventedLethalDamage = false, int cooldownReduction = 0,
            BattleUnitSnapshot addedUnit = null, BattleWaveSnapshot wave = null, IReadOnlyList<BattleUnitSnapshot> waveUnits = null,
            int calculatedHealing = 0, bool isAdditionalDamage = false)
        {
            Sequence = sequence; TurnNumber = turn; Kind = kind; SourceId = sourceId; TargetId = targetId;
            Amount = amount; SkillId = skillId; PresentationId = presentationId; Origin = origin;
            IsAdditionalDamage = kind == BattleFlowEventKind.Damage && isAdditionalDamage;
            CalculatedHealing = kind == BattleFlowEventKind.Healing ? Math.Max(amount, calculatedHealing) : 0;
            StatusKind = statusKind; Status = status; Side = side; Outcome = outcome; HitKind = hitKind;
            EffectRejection = effectRejection; UseSoulBurn = useSoulBurn; RemainingHealth = remainingHealth; MaximumHealth = maximumHealth;
            ImmortalityPreventedLethalDamage = immortalityPreventedLethalDamage;
            CooldownReduction = cooldownReduction;
            AddedUnit = addedUnit; Wave = wave;
            WaveUnits = waveUnits == null ? null : Array.AsReadOnly(waveUnits.ToArray());
        }
        public ulong Sequence { get; }
        public int TurnNumber { get; }
        public BattleFlowEventKind Kind { get; }
        public string SourceId { get; }
        public string TargetId { get; }
        public int Amount { get; }
        /// <summary>治疗经增减益与狂热修正后的完整数值，仅供表现。旧事件回退到实际恢复量 Amount。</summary>
        public int CalculatedHealing { get; }
        /// <summary>一笔攻击后追加伤害，独立于主击。分摊、反射和周期伤害同样没有命中判定，不能靠 HitKind 推断。</summary>
        public bool IsAdditionalDamage { get; }
        public string SkillId { get; }
        public string PresentationId { get; }
        public BattleActionOrigin Origin { get; }
        public BattleStatusKind? StatusKind { get; }
        public BattleStatusSnapshot Status { get; }
        public BattleSide? Side { get; }
        public BattleOutcome? Outcome { get; }
        public BattleHitKind HitKind { get; }
        public BattleEffectRejection? EffectRejection { get; }
        public bool UseSoulBurn { get; }
        public bool ImmortalityPreventedLethalDamage { get; }
        public int CooldownReduction { get; }
        public int? RemainingHealth { get; }
        public int? MaximumHealth { get; }
        public BattleUnitSnapshot AddedUnit { get; }
        public BattleWaveSnapshot Wave { get; }
        public IReadOnlyList<BattleUnitSnapshot> WaveUnits { get; }
    }

    public sealed class BattleCommandResult
    {
        internal BattleCommandResult(BattleCommandStatus status, BattleSnapshot snapshot, IReadOnlyList<BattleFlowEvent> events)
        {
            Status = status;
            Snapshot = snapshot;
            Events = events;
        }
        public BattleCommandStatus Status { get; }
        public BattleSnapshot Snapshot { get; }
        public IReadOnlyList<BattleFlowEvent> Events { get; }
    }

    public interface IBattleActionResolver
    {
        bool TryResolve(BattleActionContext context, BattleSkillCommand command, BattleRandom random,
            out BattleActionResolution resolution);
    }

    internal interface IBattleSpeedResolver
    {
        long SpeedBonus(BattleUnit unit, int currentHealth, int maximumHealth);
    }

    internal interface IBattleLifecycleResolver
    {
        IReadOnlyList<BattleChange> BattleStart(BattleSnapshot snapshot, BattleRandom random);
        IReadOnlyList<BattleChange> StartOfTurn(BattleSnapshot snapshot, string actorId, BattleRandom random);
        IReadOnlyList<BattleChange> TurnEnd(BattleSnapshot snapshot, string actorId, BattleRandom random);
    }

    internal interface IBattleWaveLifecycleResolver
    {
        IReadOnlyList<BattleChange> WaveStart(BattleSnapshot snapshot, BattleRandom random);
    }

    public sealed class BattleActionContext
    {
        internal BattleActionContext(BattleSnapshot snapshot) => Snapshot = snapshot;
        public BattleSnapshot Snapshot { get; }
        public BattleUnitSnapshot Actor => Snapshot.GetUnit(Snapshot.CurrentActorId);
    }

    public sealed class BattleActionResolution
    {
        public BattleActionResolution(IEnumerable<BattleChange> changes, string presentationId = null)
        {
            if (changes == null) throw new ArgumentNullException(nameof(changes));
            Changes = Array.AsReadOnly(changes.ToArray());
            PresentationId = presentationId;
        }
        public IReadOnlyList<BattleChange> Changes { get; }
        public string PresentationId { get; }
    }

    public sealed class BattleChange
    {
        private BattleChange(BattleFlowEventKind kind, string source, string target, int amount = 0,
            string skillId = null, string presentationId = null, BattleActionOrigin origin = BattleActionOrigin.Primary,
            BattleStatusKind? status = null, int turns = 0, BattleSide side = default,
            BattleHitKind hitKind = default, BattleEffectRejection rejection = default, ulong statusInstanceId = 0,
            bool immortalityPreventedLethalDamage = false, string statusSourceId = null,
            MonsterDefinition spawnDefinition = null, int spawnLevel = 0, MonsterRank spawnRank = default, BattleStats spawnStats = null,
            bool requiresDefeatedSlot = false, bool isAdditionalDamage = false)
        {
            IsAdditionalDamage = isAdditionalDamage;
            Kind = kind; SourceId = source; TargetId = target; Amount = amount; SkillId = skillId;
            StatusSourceId = statusSourceId;
            PresentationId = presentationId; Origin = origin; Status = status; Turns = turns;
            Side = side; HitKind = hitKind; Rejection = rejection; StatusInstanceId = statusInstanceId;
            ImmortalityPreventedLethalDamage = immortalityPreventedLethalDamage;
            SpawnDefinition = spawnDefinition; SpawnLevel = spawnLevel; SpawnRank = spawnRank; SpawnStats = spawnStats;
            RequiresDefeatedSlot = requiresDefeatedSlot;
        }
        internal ArtifactCounter Counter => (ArtifactCounter)Turns;
        internal BattleFlowEventKind Kind { get; }
        internal string SourceId { get; }
        internal string TargetId { get; }
        internal int Amount { get; }
        internal string SkillId { get; }
        internal string PresentationId { get; }
        internal BattleActionOrigin Origin { get; }
        internal BattleStatusKind? Status { get; }
        internal int Turns { get; }
        internal ulong StatusInstanceId { get; }
        internal string StatusSourceId { get; }
        internal BattleSide Side { get; }
        internal BattleHitKind HitKind { get; }
        internal bool IsAdditionalDamage { get; }
        internal BattleEffectRejection Rejection { get; }
        internal bool ImmortalityPreventedLethalDamage { get; }
        internal MonsterDefinition SpawnDefinition { get; }
        internal int SpawnLevel { get; }
        internal MonsterRank SpawnRank { get; }
        internal BattleStats SpawnStats { get; }
        internal bool RequiresDefeatedSlot { get; }

        public static BattleChange SpawnMonster(string sourceId, MonsterDefinition definition, int level,
            MonsterRank rank, BattleStats stats, bool requiresDefeatedSlot = false)
        {
            if (definition == null || stats == null) throw new ArgumentNullException(nameof(definition));
            if (level < 1 || !Enum.IsDefined(typeof(MonsterRank), rank)) throw new ArgumentOutOfRangeException(nameof(level));
            return new BattleChange(BattleFlowEventKind.UnitAdded, sourceId, null, spawnDefinition: definition,
                spawnLevel: level, spawnRank: rank, spawnStats: stats, requiresDefeatedSlot: requiresDefeatedSlot);
        }

        internal static BattleChange PeriodicDamage(BattleStatusSnapshot status, string target, int amount,
            bool immortalityPreventedLethalDamage) =>
            new BattleChange(BattleFlowEventKind.Damage, status.SourceId, target, amount, status: status.Kind,
                statusInstanceId: status.InstanceId, immortalityPreventedLethalDamage: immortalityPreventedLethalDamage);
        internal static BattleChange PeriodicHealing(BattleStatusSnapshot status, string target, int amount) =>
            new BattleChange(BattleFlowEventKind.Healing, status.SourceId, target, amount, status: status.Kind,
                statusInstanceId: status.InstanceId);
        public static BattleChange Damage(string source, string target, int amount, BattleHitKind hitKind = BattleHitKind.Normal) =>
            Damage(source, target, amount, hitKind, false);
        // source、target 为 string 攻守方，amount 为 int 伤害，hitKind 为 BattleHitKind 命中类型。
        // immortalityPreventedLethalDamage、isAdditionalDamage、skillNullified 为 bool 不死保命、独立追加、技能免伤标记。返回 BattleChange 伤害记录。
        internal static BattleChange Damage(string source, string target, int amount, BattleHitKind hitKind,
            bool immortalityPreventedLethalDamage, bool isAdditionalDamage = false, bool skillNullified = false) =>
            new BattleChange(BattleFlowEventKind.Damage, source, target, amount, hitKind: hitKind,
                status: skillNullified ? BattleStatusKind.SkillNullifier : (BattleStatusKind?)null,
                immortalityPreventedLethalDamage: immortalityPreventedLethalDamage, isAdditionalDamage: isAdditionalDamage);
        internal static BattleChange UpdateStatusDuration(string source, string target, BattleStatusSnapshot status) =>
            new BattleChange(BattleFlowEventKind.StatusDurationChanged, source, target, status.Strength, status: status.Kind,
                turns: status.RemainingTurns, statusInstanceId: status.InstanceId);
        internal static BattleChange Extinction(string source, string target) =>
            new BattleChange(BattleFlowEventKind.UnitExtinct, source, target);
        internal static BattleChange Revive(string source, string target, int health) =>
            new BattleChange(BattleFlowEventKind.UnitRevived, source, target, health);
        internal static BattleChange SetArtifactCounter(string source, ArtifactCounter counter, int value) =>
            new BattleChange(BattleFlowEventKind.ArtifactStateChanged, source, source, value, turns: (int)counter);
        // source、id 为 string 持有者和神器标识，stacks 为 int 本次层数，atImpact 为 bool 是否参与本次伤害计算。返回 BattleChange 提示记录。
        internal static BattleChange TriggerArtifact(string source, string id, int stacks, bool atImpact) =>
            new BattleChange(BattleFlowEventKind.ArtifactTriggered, source, source, stacks, skillId: id,
                presentationId: atImpact ? BattleFlowEvent.ImpactArtifactPresentation : null);
        public static BattleChange Healing(string source, string target, int amount) =>
            new BattleChange(BattleFlowEventKind.Healing, source, target, amount);
        public static BattleChange Readiness(string source, string target, int deltaBp) =>
            new BattleChange(BattleFlowEventKind.ReadinessChanged, source, target, deltaBp);
        public static BattleChange ApplyStatus(string source, string target, BattleStatusKind status, int turns, int strength = 0) =>
            new BattleChange(BattleFlowEventKind.StatusApplied, source, target, strength, status: status, turns: turns);
        internal static BattleChange ApplyStatus(string source, string target, BattleStatusSnapshot status) =>
            new BattleChange(BattleFlowEventKind.StatusApplied, source, target, status.Strength, status: status.Kind,
                turns: status.RemainingTurns, statusInstanceId: status.InstanceId);
        internal static BattleChange ApplyTransferredStatus(string source, string target, BattleStatusSnapshot status) =>
            new BattleChange(BattleFlowEventKind.StatusApplied, source, target, status.Strength, status: status.Kind,
                turns: status.RemainingTurns, statusInstanceId: status.InstanceId, statusSourceId: status.SourceId);
        internal static BattleChange RemoveStatus(string source, string target, BattleStatusSnapshot status) =>
            new BattleChange(BattleFlowEventKind.StatusRemoved, source, target, status: status.Kind, statusInstanceId: status.InstanceId);
        public static BattleChange RemoveStatus(string source, string target, BattleStatusKind status) =>
            new BattleChange(BattleFlowEventKind.StatusRemoved, source, target, status: status);
        public static BattleChange EffectRejected(string source, string target, BattleStatusKind? status, BattleEffectRejection reason) =>
            new BattleChange(BattleFlowEventKind.EffectRejected, source, target, status: status, rejection: reason);
        public static BattleChange Cooldown(string source, string target, string skillId, int delta) =>
            new BattleChange(BattleFlowEventKind.CooldownChanged, source, target, delta, skillId);
        public static BattleChange Soul(string source, BattleSide side, int delta) =>
            new BattleChange(BattleFlowEventKind.SoulChanged, source, null, delta, side: side);
        internal static BattleChange Resource(string source, string target, int delta) =>
            new BattleChange(BattleFlowEventKind.ResourceChanged, source, target, delta);
        internal static BattleChange Injury(string source, string target, int amount) =>
            new BattleChange(BattleFlowEventKind.InjuryApplied, source, target, amount);
        internal static BattleChange SpendHealth(string actor, int amount) =>
            new BattleChange(BattleFlowEventKind.HealthSpent, actor, actor, amount);

        internal static BattleChange BalanceHealth(string source, string target, int amount) =>
            new BattleChange(BattleFlowEventKind.HealthBalanced, source, target, amount);

        internal static BattleChange OpeningMaxHealth(string actor, int permanentHealth) =>
            new BattleChange(BattleFlowEventKind.OpeningMaxHealthApplied, actor, actor, permanentHealth);

        internal static BattleChange OpeningAttackBonus(string actor, int amount) =>
            new BattleChange(BattleFlowEventKind.OpeningAttackBonusApplied, actor, actor, amount);
        internal static BattleChange MarkTurnEffect(string actor, string effectId) =>
            new BattleChange(BattleFlowEventKind.TurnEffectTriggered, actor, actor, skillId: effectId);
        internal static BattleChange ConsumeLethalProtection(string actor) =>
            new BattleChange(BattleFlowEventKind.LethalProtectionConsumed, actor, actor);
        public static BattleChange ExtraTurn(string actor) =>
            new BattleChange(BattleFlowEventKind.ExtraTurnGranted, actor, actor);
        public static BattleChange Action(string source, string target, string skillId, BattleActionOrigin origin,
            string presentationId = null, BattleStatusKind? triggeringStatus = null) =>
            new BattleChange(BattleFlowEventKind.Action, source, target, skillId: skillId, origin: origin,
                presentationId: presentationId, status: triggeringStatus);
    }

    // Hydrate presentation data received from the authoritative battle service.
    // These factories never replace the state of a BattleMatch.
    public static class BattlePresentationWire
    {
        public static BattleUnitSnapshot Monster(string instanceId, MonsterDefinition definition, int level, MonsterRank? rank,
            BattleSlot slot, BattleStats stats, int health, int readiness, Dictionary<string, int> cooldowns,
            BattleStatusSnapshot[] statuses, int injury, int openingAttackBonus, bool isExtinct = false,
            bool lethalProtectionConsumed = false, BattleContribution contribution = default, BattleFrenzyStage frenzy = null)
        {
            // Definition/form ownership is validated by the selected monster catalog at the network
            // boundary. This presentation bridge must preserve registered NPCs without turning them into heroes.
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            BattleUnitDefinition.RequireKey(instanceId, nameof(instanceId));
            _ = slot.GetIndex();
            if (level <= 0) throw new ArgumentOutOfRangeException(nameof(level));
            if (rank.HasValue && !Enum.IsDefined(typeof(MonsterRank), rank.Value)) throw new ArgumentOutOfRangeException(nameof(rank));
            if (stats == null) throw new ArgumentNullException(nameof(stats));
            if (cooldowns == null) throw new ArgumentNullException(nameof(cooldowns));
            if (statuses == null) throw new ArgumentNullException(nameof(statuses));
            var timers = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(cooldowns));
            var effects = Array.AsReadOnly(statuses.ToArray());
            if (rank.HasValue)
                return new BattleUnitSnapshot(BattleUnit.CreateMonster(instanceId, definition, slot, level, rank.Value, stats), stats,
                    health, readiness, timers, effects, 0, injury, openingAttackBonus, Array.Empty<string>(), null,
                    isExtinct, lethalProtectionConsumed, frenzy) { Contribution = contribution };
            // Older presentation payloads omit rank. Preserve unknown rather than inventing Normal.
            return new BattleUnitSnapshot(instanceId, definition.Id, definition.NameKey, level, definition.Element, slot,
                definition.InitialForm, stats, health, readiness, timers, effects, null, 0, injury, openingAttackBonus,
                0, false, Array.Empty<string>(), isExtinct: isExtinct, lethalProtectionConsumed: lethalProtectionConsumed,
                frenzy: frenzy) { Contribution = contribution };
        }

        public static BattleUnitSnapshot Unit(string instanceId, BattleCatalogData.HeroRow hero, int level,
            BattleElement element, BattleSlot slot, BattleUnitForm form, BattleStats stats, int health, int readiness,
            Dictionary<string, int> cooldowns, BattleStatusSnapshot[] statuses,
            int resourceAmount, int injury, int openingAttackBonus) =>
            Unit(instanceId, hero, level, element, slot, form, stats, health, readiness, cooldowns, statuses,
                resourceAmount, injury, openingAttackBonus, false);

        public static BattleUnitSnapshot Unit(string instanceId, BattleCatalogData.HeroRow hero, int level,
            BattleElement element, BattleSlot slot, BattleUnitForm form, BattleStats stats, int health, int readiness,
            Dictionary<string, int> cooldowns, BattleStatusSnapshot[] statuses,
            int resourceAmount, int injury, int openingAttackBonus, bool isExtinct) =>
            Unit(instanceId, hero, level, element, slot, form, stats, health, readiness, cooldowns, statuses,
                resourceAmount, injury, openingAttackBonus, isExtinct, false);

        // 用 instanceId、hero、level、element、slot、form、stats 还原实例、模板、等级、属性、站位、形态和面板数值。
        // health、readiness、cooldowns、statuses、resourceAmount、injury、openingAttackBonus 为血量、行动条、冷却、状态、资源、伤势、开场攻击加成。
        // isExtinct、lethalProtectionConsumed 为灭亡和致死保护消耗标记，contribution、frenzy、skillRanks、awakenings 表示贡献、狂热、技能强化和实例觉醒。返回展示用 BattleUnitSnapshot。
        public static BattleUnitSnapshot Unit(string instanceId, BattleCatalogData.HeroRow hero, int level,
            BattleElement element, BattleSlot slot, BattleUnitForm form, BattleStats stats, int health, int readiness,
            Dictionary<string, int> cooldowns, BattleStatusSnapshot[] statuses,
            int resourceAmount, int injury, int openingAttackBonus, bool isExtinct, bool lethalProtectionConsumed,
            BattleContribution contribution = default, BattleFrenzyStage frenzy = null,
            Dictionary<string, int> skillRanks = null, int awakenings = 0) =>
            new BattleUnitSnapshot(instanceId, hero.id, hero.nameKey, level, element, slot, form, stats, health,
                readiness, new ReadOnlyDictionary<string, int>(cooldowns), Array.AsReadOnly(statuses),
                hero.GetResourceDefinition(), resourceAmount, injury, openingAttackBonus, awakenings, true,
                Array.Empty<string>(), isExtinct: isExtinct, lethalProtectionConsumed: lethalProtectionConsumed, frenzy: frenzy)
            {
                Contribution = contribution,
                HeroClass = hero.heroClass,
                SkillRanks = skillRanks == null ? null : new ReadOnlyDictionary<string, int>(skillRanks)
            };

        public static BattleSnapshot Snapshot(string battleId, uint rulesVersion, ulong commandSequence, ulong eventSequence,
            int turn, string currentActorId, BattleOutcome outcome, int localSoul, int opponentSoul, BattleUnitSnapshot[] units,
            BattleFrenzySnapshot frenzy = null, BattleMode mode = BattleMode.Pve, BattleWaveSnapshot wave = null) =>
            new BattleSnapshot(battleId, rulesVersion, commandSequence, eventSequence, turn, currentActorId, outcome,
                localSoul, opponentSoul, units.ToArray(), frenzy: frenzy, mode: mode, wave: wave);

        public static BattleFrenzyStage FrenzyStage(int stage,int completedTurnThreshold,int attackBonusBp,
            int effectivenessBonusBp,int maximumHealthReductionBp,int healingReductionBp,int barrierReductionBp)
        {
            if(stage!=0)return new BattleFrenzyStage(stage,completedTurnThreshold,attackBonusBp,effectivenessBonusBp,maximumHealthReductionBp,healingReductionBp,barrierReductionBp);
            if(completedTurnThreshold!=0||attackBonusBp!=0||effectivenessBonusBp!=0||maximumHealthReductionBp!=0||healingReductionBp!=0||barrierReductionBp!=0)throw new ArgumentException("Inactive frenzy has no modifiers.");
            return BattleFrenzyStage.Inactive;
        }

        public static BattleFrenzySnapshot Frenzy(string profileId,int completedTurns,BattleFrenzyStage stage,BattleFrenzyStage next) =>
            new BattleFrenzySnapshot(profileId,completedTurns,stage,next);

        public static BattleStatusSnapshot Status(BattleStatusKind kind, int turns, int strength, string sourceId, ulong instanceId) =>
            new BattleStatusSnapshot(kind, turns, strength, sourceId, instanceId);

        public static BattleFlowEvent Event(ulong sequence, int turn, BattleFlowEventKind kind, string sourceId, string targetId,
            int amount, string skillId, string presentationId, BattleActionOrigin origin, BattleStatusKind? statusKind,
            BattleStatusSnapshot status, BattleSide? side, BattleOutcome? outcome, BattleHitKind hitKind,
            BattleEffectRejection? effectRejection, bool useSoulBurn, int? remainingHealth, int? maximumHealth,
            bool immortalityPreventedLethalDamage = false, int cooldownReduction = 0,
            BattleUnitSnapshot addedUnit = null, BattleWaveSnapshot wave = null, IReadOnlyList<BattleUnitSnapshot> waveUnits = null,
            int calculatedHealing = 0, bool isAdditionalDamage = false) =>
            new BattleFlowEvent(sequence, turn, kind, sourceId, targetId, amount, skillId, presentationId,
                origin, statusKind, status, side, outcome, hitKind, effectRejection, useSoulBurn, remainingHealth, maximumHealth,
                immortalityPreventedLethalDamage, cooldownReduction, addedUnit, wave, waveUnits, calculatedHealing, isAdditionalDamage);
    }
}
