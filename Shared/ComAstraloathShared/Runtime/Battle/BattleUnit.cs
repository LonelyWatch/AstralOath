using System;
using System.Collections.Generic;

namespace AstralOath.Shared.Battle
{
    public enum MonsterRank { Normal, Elite, Boss }

    // One instance per combatant, regardless of team, definition or presentation.
    public sealed class BattleUnit
    {
        public string InstanceId { get; }
        public BattleUnitDefinition Definition { get; }
        public BattleSlot Slot { get; }
        public BattleUnitForm Form { get; }
        public BattleStats Stats { get; }
        public int Level { get; }
        public int? Stars { get; }
        public int? Awakenings { get; }
        public MonsterRank? MonsterRank { get; }
        internal ArtifactTemplate Artifact { get; }
        internal int ArtifactLevel { get; }
        internal IReadOnlyDictionary<string, int> SkillRanks { get; private set; }
        internal IReadOnlyDictionary<string, int> EquippedSets { get; private set; }
        internal int ImprintDualChance { get; private set; }
        public int CurrentHealth { get; private set; }
        public bool IsAlive => CurrentHealth > 0;

        private BattleUnit(string instanceId, BattleUnitDefinition definition, BattleSlot slot, BattleStats stats,
            int level, int? stars, int? awakenings, MonsterRank? monsterRank, ArtifactTemplate artifact = null, int artifactLevel = 0)
        {
            InstanceId = BattleUnitDefinition.RequireKey(instanceId, nameof(instanceId));
            _ = slot.GetIndex();
            Definition = definition;
            Slot = slot;
            Stats = stats;
            Form = definition.InitialForm;
            Level = level;
            Stars = stars;
            Awakenings = awakenings;
            MonsterRank = monsterRank;
            Artifact = artifact;
            ArtifactLevel = artifactLevel;
            CurrentHealth = stats.MaxHealth;
        }

        public static BattleUnit CreateHero(string instanceId, HeroDefinition definition, BattleSlot slot,
            int level, int stars, int awakenings, ArtifactTemplate artifact = null, int artifactLevel = 0) =>
            CreateHero(instanceId, definition, slot, level, stars, awakenings, artifact, artifactLevel, null);

        // 创建无强化记录的英雄。instanceId、definition、slot 为实例、模板和站位，level、stars、awakenings 是等级、星级和觉醒，
        // artifact、artifactLevel、equipment 是神器、神器等级和装备。返回 BattleUnit，保留不带技能档位的战斗构造入口。
        internal static BattleUnit CreateHero(string instanceId, HeroDefinition definition, BattleSlot slot,
            int level, int stars, int awakenings, ArtifactTemplate artifact, int artifactLevel,
            IReadOnlyList<EquipmentPiece> equipment) =>
            CreateHero(instanceId, definition, slot, level, stars, awakenings, artifact, artifactLevel, equipment, null);

        // instanceId、definition、slot 为英雄实例、模板和站位，level、stars、awakenings 为等级、星级和觉醒。
        // artifact、artifactLevel、equipment 为神器、神器等级及装备，skillRanks 复用开战时冻结的技能等级。返回 BattleUnit 实例。
        internal static BattleUnit CreateHero(string instanceId, HeroDefinition definition, BattleSlot slot,
            int level, int stars, int awakenings, ArtifactTemplate artifact, int artifactLevel,
            IReadOnlyList<EquipmentPiece> equipment, IReadOnlyDictionary<string, int> skillRanks,
            IReadOnlyList<BattleImprint> imprints = null)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            var stats = HeroStatCalculator.Calculate(definition.GrowthPreset, level, stars, awakenings,
                definition.AwakeningSteps, definition.SpecialtyStats);
            int dualChance = 0;
            if (imprints != null)
                foreach (var mark in imprints)
                    if (mark.Kind == "dualChanceBp") dualChance += mark.Value;
            if (equipment?.Count > 0 || imprints?.Count > 0)
                stats = EquipmentStatCalculator.Calculate(stats, equipment ?? Array.Empty<EquipmentPiece>(), imprints);
            if ((artifact == null && artifactLevel != 0) || artifactLevel < 0 || artifactLevel > 30)
                throw new ArgumentOutOfRangeException(nameof(artifactLevel));
            if (artifact != null)
            {
                if (!string.IsNullOrEmpty(artifact.HeroClass) && artifact.HeroClass != definition.HeroClass)
                    throw new ArgumentException("The artifact does not match the hero profession.", nameof(artifact));
                stats = new BattleStats(stats.Attack + artifact.AttackAt(artifactLevel),
                    stats.MaxHealth + artifact.HealthAt(artifactLevel), stats.Defense, stats.Speed,
                    stats.CritChanceBp, stats.CritDamageBp, stats.EffectivenessBp, stats.EffectResistanceBp);
            }
            return new BattleUnit(instanceId, definition, slot, stats, level, stars, awakenings, null, artifact, artifactLevel)
            {
                SkillRanks = skillRanks,
                ImprintDualChance = dualChance,
                EquippedSets = equipment?.Count > 0 ? EquipmentStatCalculator.ActiveSets(equipment) : null
            };
        }

        public static BattleUnit CreateMonster(string instanceId, MonsterDefinition definition, BattleSlot slot,
            int level, MonsterRank rank, BattleStats encounterStats)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            if (encounterStats == null)
                throw new ArgumentNullException(nameof(encounterStats));
            if (level <= 0)
                throw new ArgumentOutOfRangeException(nameof(level));
            if (!Enum.IsDefined(typeof(MonsterRank), rank))
                throw new ArgumentOutOfRangeException(nameof(rank));
            return new BattleUnit(instanceId, definition, slot, encounterStats, level, null, null, rank);
        }

        // Apply an already resolved health change. Damage, shields and revive rules live above this type.
        public int ApplyDamage(int amount)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            int applied = Math.Min(CurrentHealth, amount);
            CurrentHealth -= applied;
            return applied;
        }

        public int ApplyHealing(int amount)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            if (!IsAlive)
                return 0;
            int applied = Math.Min(Stats.MaxHealth - CurrentHealth, amount);
            CurrentHealth += applied;
            return applied;
        }
    }
}
