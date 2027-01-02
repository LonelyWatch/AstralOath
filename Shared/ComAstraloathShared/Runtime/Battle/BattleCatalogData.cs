using System;
using System.Collections.Generic;
using System.Linq;

namespace AstralOath.Shared.Battle
{
    // Names match the generated Luban snapshot. Unity and the server choose their own JSON reader.
    [Serializable]
    public sealed class BattleCatalogData
    {
        public int schemaVersion;
        public HeroRow[] heroes;
        public GrowthRow[] growthPresets;
        public AwakeningRow[] awakeningSteps;
        public SpecialtyRow[] specialties;
        public SkillRow[] skills;
        public EffectRow[] effects;
        public EnhancementRow[] enhancements;
        public MessageRow[] messages;

        [Serializable]
        public sealed class HeroRow
        {
            public string id, nameKey, element, heroClass, zodiac, growthPresetId, variant;
            public int level, stars, awakenings;
            public string resourceKind;
            public int resourceMaximum, resourceTurnGain, resourceAttackedSpend, resourceOpeningGain, resourceAttackedGain;

            public BattleResourceDefinition GetResourceDefinition()
            {
                switch (resourceKind)
                {
                    case "none":
                    case null:
                    case "":
                        if (resourceMaximum != 0 || resourceTurnGain != 0 || resourceAttackedSpend != 0 ||
                            resourceOpeningGain != 0 || resourceAttackedGain != 0)
                            throw new ArgumentException($"Hero '{id}' configures resource amounts without a resource kind.");
                        return null;
                    case "focus":
                        return new BattleResourceDefinition(BattleResourceKind.Focus, resourceMaximum, resourceTurnGain, resourceAttackedSpend,
                            resourceOpeningGain, resourceAttackedGain);
                    case "fighting_spirit":
                        return new BattleResourceDefinition(BattleResourceKind.FightingSpirit, resourceMaximum, resourceTurnGain, resourceAttackedSpend,
                            resourceOpeningGain, resourceAttackedGain);
                    default: throw new ArgumentException($"Unknown resource kind '{resourceKind}' for '{id}'.");
                }
            }
        }

        [Serializable]
        public sealed class GrowthRow
        {
            public string id;
            public int nativeStars, attackCoefficientMilli, healthCoefficientMilli, defenseCoefficientMilli, speedMilli;
        }

        [Serializable]
        public sealed class AwakeningRow
        {
            public string heroId;
            public int rank, attackFlat, healthFlat, attackPercentBp, healthPercentBp, defensePercentBp,
                speedFlat, critChanceBp, critDamageBp, effectivenessBp, effectResistanceBp;
        }

        [Serializable]
        public sealed class SpecialtyRow
        {
            public string heroId;
            public int attackPercentBp, healthPercentBp, defensePercentBp, speedFlat,
                critChanceBp, effectivenessBp, effectResistanceBp, critDamageBp;

            public HeroSpecialtyStats ToStats() =>
                new HeroSpecialtyStats(attackPercentBp, healthPercentBp, defensePercentBp, speedFlat,
                    critChanceBp, effectivenessBp, effectResistanceBp, critDamageBp);
        }

        [Serializable]
        public sealed class SkillRow
        {
            public string id, heroId, nameKey, presentationId, iconAsset, target, soulBurnKind;
            public int slot, cooldownTurns, soulGain, soulBurnCost, soulBurnTurns;
            public int resourceCost, resourceGain, resourceGainWhenBuffed;
            public int? attackRateBp, powerBp, casterHealthDamageBp, casterHealthHealBp,
                casterHealthBarrierBp, burnAttackRateBp, casterDefenseBarrierBp, casterAttackBarrierBp, casterDefenseDamageBp,
                casterSpeedDamagePpm, burnSpeedDamagePpm, casterHealthRatioDamageBp, damageAgainstBuffBp,
                defensePenetrationBp, stealthPenetrationBp, highestDefensePenetrationBp;
            public bool alwaysCritical, aoeWhenBuffed, aoeOutsideTurn;
            public bool hidden;
            public string burnPresentationId;
            public string counterPresentationId;
            public string alternatePresentationStatus;
            public string alternatePresentationId;
            public string alternateNameKey, alternateDescriptionKey, alternateIconAsset;
            public string speedUpPresentationId, speedUpIconAsset, speedUpNameKey, speedUpDescriptionKey;
            public int? speedUpAttackRateBp, speedUpPowerBp;
            internal SkillRow Copy() => (SkillRow)MemberwiseClone();
        }

        [Serializable]
        public sealed class EffectRow
        {
            public string id, skillId, phase, operation, recipient, status, condition, chanceBonusStatus;
            public int order, chanceBp, turns, value, chanceBonusBp;
            internal EffectRow Copy() => (EffectRow)MemberwiseClone();
        }

        [Serializable]
        public sealed class EnhancementRow
        {
            public string skillId, kind;
            public int step, value;
        }

        [Serializable]
        public sealed class MessageRow
        {
            public string key, zhCn;
        }
    }

    // 在组队时冻结档位、方向与实际增益。百分比使用万分比单位。
    public sealed class BattleImprint
    {
        public BattleImprint(int rank, bool self, string direction, string kind, int value)
        {
            Rank = rank;
            Self = self;
            Direction = direction;
            Kind = kind;
            Value = value;
        }

        public int Rank { get; }
        public bool Self { get; }
        public string Direction { get; }
        public string Kind { get; }
        public int Value { get; }

        // 配表同时提供固定值和百分比。名册与对局按同一规则转换为战斗属性键。
        public static string CatalogKind(string stat) => stat switch
        {
            "攻击力" => "attack", "攻击力 %" => "attackPct", "生命值" => "health", "生命值 %" => "healthPct",
            "防御力" => "defense", "防御力 %" => "defensePct", "速度" => "speed", "暴击率" => "critChanceBp",
            "效果命中" => "effectivenessBp", "效果抗性" => "resistanceBp", "夹攻率" => "dualChanceBp",
            _ => throw new ArgumentException("Unsupported imprint stat " + stat)
        };

        internal bool Applies(bool owner, int slot) => Self ? owner : !owner && Direction.IndexOf((char)('0' + slot)) >= 0;
    }

    public sealed class BattleOwnedHero
    {
        public BattleOwnedHero(string heroId, int level, int stars, int awakenings,
            ArtifactTemplate artifact = null, int artifactLevel = 0)
            : this(heroId, level, stars, awakenings, artifact, artifactLevel, null) { }

        public BattleOwnedHero(string heroId, int level, int stars, int awakenings,
            ArtifactTemplate artifact, int artifactLevel, IReadOnlyList<EquipmentPiece> equipment,
            IReadOnlyDictionary<string, int> skillRanks = null, BattleImprint imprint = null)
        {
            Imprint = imprint;
            SkillRanks = skillRanks == null ? null : new System.Collections.ObjectModel.ReadOnlyDictionary<string,int>(
                skillRanks.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal));
            HeroId = heroId;
            Level = level;
            Stars = stars;
            Awakenings = awakenings;
            Artifact = artifact;
            ArtifactLevel = artifactLevel;
            Equipment = equipment == null ? Array.Empty<EquipmentPiece>() : Array.AsReadOnly(equipment.ToArray());
        }

        public string HeroId { get; }
        public int Level { get; }
        public int Stars { get; }
        public int Awakenings { get; }
        public ArtifactTemplate Artifact { get; }
        public int ArtifactLevel { get; }
        public IReadOnlyList<EquipmentPiece> Equipment { get; }
        public BattleImprint Imprint { get; }
        public IReadOnlyDictionary<string,int> SkillRanks { get; }
    }

    public static class BattlePreviewFactory
    {
        public const uint RulesVersion = 48;
        public const uint CappedImmortalRulesVersion = 47;
        public const uint ModeBarrierRulesVersion = 46;
        public const uint LegacyReactionRulesVersion = 45;
        public const uint ResetRevivalReadinessRulesVersion = 44;
        public const uint SlotFirstRulesVersion = 43;
        public const uint RetainedProvokeRulesVersion = 42;
        public const uint SharedDamageLimitRulesVersion = 41;
        public const uint ImmediateRevivalRulesVersion = 40;
        public const uint PreviousRulesVersion = 39;

        /// <summary>校验服务端保存的战斗能否按原规则继续。</summary>
        /// <param name="version">uint，已保存的规则版本。</param>
        /// <returns>bool，当前版本和仍可恢复的旧版本返回 true。</returns>
        public static bool SupportsRules(uint version) => version == RulesVersion ||
            version == CappedImmortalRulesVersion || version == ModeBarrierRulesVersion || version == LegacyReactionRulesVersion ||
            version == ResetRevivalReadinessRulesVersion || version == SlotFirstRulesVersion || version == RetainedProvokeRulesVersion ||
            version == SharedDamageLimitRulesVersion || version == ImmediateRevivalRulesVersion || version == PreviousRulesVersion;
        public const string SlimeSkillId = "preview.slime.s1";
        public static IReadOnlyList<string> DefaultHeroIds { get; } = Array.AsReadOnly(new[] { "c1001", "c1062", "c1005", "c1001" });

        public static BattleMatch Create(string battleId, ulong seed, BattleCatalogData data, bool duel = false,
            IReadOnlyList<string> allyHeroIds = null, BattleFrenzyRules frenzy = null, BattleMode mode = BattleMode.Pve) =>
            Create(battleId, seed, data, allyHeroIds, null, duel, frenzy: frenzy, mode: mode);

        public static BattleMatch Create(string battleId, ulong seed, BattleCatalogData data,
            IReadOnlyList<string> allyHeroIds, IReadOnlyList<string> enemyHeroIds, bool duel = false,
            BattleFrenzyRules frenzy = null, BattleMode mode = BattleMode.Pve, uint rulesVersion = RulesVersion) =>
            CreateMatch(battleId, seed, data, allyHeroIds, enemyHeroIds, duel, null, frenzy: frenzy, mode: mode, rulesVersion: rulesVersion);

        public static BattleMatch CreateOwned(string battleId, ulong seed, BattleCatalogData data,
            IReadOnlyList<BattleOwnedHero> allyHeroes, BattleFrenzyRules frenzy = null, BattleMode mode = BattleMode.Pve)
        {
            if (allyHeroes == null || allyHeroes.Count < 1 || allyHeroes.Count > BattleSlot.PositionsPerSide ||
                allyHeroes.Any(hero => hero == null))
                throw new ArgumentException("Select one to four owned heroes.", nameof(allyHeroes));
            return CreateMatch(battleId, seed, data, allyHeroes.Select(hero => hero.HeroId).ToArray(), null, false, allyHeroes, frenzy: frenzy, mode: mode);
        }

        public static BattleMatch CreateOwnedDuel(string battleId, ulong seed, BattleCatalogData data,
            IReadOnlyList<BattleOwnedHero> allies, IReadOnlyList<BattleOwnedHero> defenders, IReadOnlyList<int> allySlots = null,
            BattleFrenzyRules frenzy = null, BattleMode mode = BattleMode.Pve, uint rulesVersion = RulesVersion)
        {
            if (allies == null || defenders == null || allies.Count < 1 || allies.Count > 4 ||
                defenders.Count < 1 || defenders.Count > 4 || allies.Any(hero => hero == null) || defenders.Any(hero => hero == null))
                throw new ArgumentException("Both formations require one to four heroes.");
            if (allySlots != null && (allySlots.Count != allies.Count || allySlots.Any(i => i < 1 || i > 4) ||
                allySlots.Distinct().Count() != allies.Count)) throw new ArgumentException("Invalid ally formation positions.");
            return CreateMatch(battleId, seed, data, allies.Select(hero => hero.HeroId).ToArray(),
                defenders.Select(hero => hero.HeroId).ToArray(), true, allies, defenders, allySlots, frenzy: frenzy, mode: mode, rulesVersion: rulesVersion);
        }

        public static BattleMatch CreateOwnedEncounter(string battleId, ulong seed, BattleCatalogData data,
            IReadOnlyList<BattleOwnedHero> allies, IReadOnlyList<BattleUnit> enemies, IReadOnlyList<int> allySlots = null,
            BattleMonsterCatalog monsters = null, IReadOnlyList<BattleWaveDefinition> waves = null, uint rulesVersion = RulesVersion)
        {
            if (allies == null || allies.Count < 1 || allies.Count > BattleSlot.PositionsPerSide ||
                allies.Any(hero => hero == null))
                throw new ArgumentException("Select one to four owned heroes.", nameof(allies));
            if (allySlots != null && (allySlots.Count != allies.Count ||
                allySlots.Any(slot => slot < 1 || slot > BattleSlot.PositionsPerSide) ||
                allySlots.Distinct().Count() != allies.Count))
                throw new ArgumentException("Invalid ally formation positions.", nameof(allySlots));
            var enemyUnits = enemies?.ToArray();
            bool Supported(BattleUnit unit) => unit!=null && unit.Slot.Side==BattleSide.Enemy && unit.Definition is MonsterDefinition &&
                (monsters?.Matches(unit)==true || unit.Definition.Id=="preview.slime" &&
                 unit.Definition.NameKey=="battle.preview.slime" && unit.Form.Id=="preview" &&
                 unit.Form.PresentationId=="slime" && unit.Form.SkillIds.Count==1 && unit.Form.SkillIds[0]==SlimeSkillId && unit.Form.HiddenSkillIds.Count==0);
            if (enemyUnits == null || enemyUnits.Length < 1 || enemyUnits.Length > BattleSlot.PositionsPerSide ||
                enemyUnits.Any(unit => !Supported(unit)) ||
                enemyUnits.Select(unit => unit.Slot).Distinct().Count() != enemyUnits.Length ||
                enemyUnits.Select(unit => unit.InstanceId).Distinct(StringComparer.Ordinal).Count() != enemyUnits.Length ||
                waves!=null && waves.Any(wave=>wave==null || wave.Enemies.Any(unit=>!Supported(unit))))
                throw new ArgumentException("Select one to four supported enemy monsters in unique positions.", nameof(enemies));
            return CreateMatch(battleId, seed, data, allies.Select(hero => hero.HeroId).ToArray(), null,
                false, allies, allySlots: allySlots, mode: BattleMode.Pve, encounterEnemies: enemyUnits, monsters:monsters,waves:waves, rulesVersion: rulesVersion);
        }

        private static BattleMatch CreateMatch(string battleId, ulong seed, BattleCatalogData data,
            IReadOnlyList<string> allyHeroIds, IReadOnlyList<string> enemyHeroIds, bool duel,
            IReadOnlyList<BattleOwnedHero> owned, IReadOnlyList<BattleOwnedHero> defenders = null, IReadOnlyList<int> allySlots = null,
            BattleFrenzyRules frenzy = null, BattleMode mode = BattleMode.Pve, IReadOnlyList<BattleUnit> encounterEnemies = null,
            BattleMonsterCatalog monsters = null, IReadOnlyList<BattleWaveDefinition> waves = null, uint rulesVersion = RulesVersion)
        {
            if (!SupportsRules(rulesVersion)) throw new ArgumentOutOfRangeException(nameof(rulesVersion));
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.schemaVersion != 2) throw new ArgumentException("Unsupported battle catalog schema.", nameof(data));
            var heroes = data.heroes.ToDictionary(row => row.id, StringComparer.Ordinal);
            var specialties = ReadSpecialties(data.specialties, heroes);
            var allies = allyHeroIds ?? DefaultHeroIds;
            var enemies = encounterEnemies != null ? null : enemyHeroIds ??
                (owned != null ? DefaultHeroIds.Take(allies.Count).ToArray() : (duel ? allies : null));
            ValidateRoster(allies, nameof(allyHeroIds));
            if (enemies != null) ValidateRoster(enemies, nameof(enemyHeroIds));

            var skillRanks = new Dictionary<string,IReadOnlyDictionary<string,int>>(StringComparer.Ordinal);
            var programs = new BattleSkillResolver(data, includePreviewSlime: enemies == null,
                enhancementRank: (actor, skill) => skillRanks.TryGetValue(actor, out var ranks) &&
                    ranks.TryGetValue(skill, out int rank) ? rank : 0, monsters:monsters);
            var growth = data.growthPresets.ToDictionary(row => row.id, StringComparer.Ordinal);
            var roster = new List<BattleUnit>();
            var definitions = new Dictionary<string, HeroDefinition>(StringComparer.Ordinal);
            for (int index = 0; index < allies.Count; index++)
            {
                int slot = allySlots?[index] ?? index + 1;
                roster.Add(CreateHero(allies[index], BattleSide.Ally, "ally-", slot, owned?[index]));
            }
            if (encounterEnemies != null) roster.AddRange(encounterEnemies);
            else for (int index = 0; index < (enemies?.Count ?? allies.Count); index++)
            {
                int slot = index + 1;
                var defender = defenders?[index];
                if (defender == null && owned != null)
                    defender = new BattleOwnedHero(enemies[index], owned[index].Level,
                        Math.Max(growth[heroes[enemies[index]].growthPresetId].nativeStars, owned[index].Stars), 0);
                roster.Add(enemies == null ? Slime(slot) : CreateHero(enemies[index], BattleSide.Enemy, "enemy-", slot, defender));
            }

            // The local exercise starts with souls to make all three heroes' Soul Burns testable.
            var rules = new BattleFlowRules(openingReadinessMaxBp: 500, initialAllySoul: duel || owned != null ? 0 : 20, frenzy: frenzy, mode: mode);
            return new BattleMatch(battleId, rulesVersion, seed, new BattleFormation(roster), programs, rules,waves);

            void ValidateRoster(IReadOnlyList<string> selection, string parameter)
            {
                if ((owned == null && selection.Count != DefaultHeroIds.Count) || selection.Any(id => id == null || !heroes.ContainsKey(id)))
                    throw new ArgumentException("The battle roster must specify known heroes and fill a standard formation.", parameter);
            }

            BattleUnit CreateHero(string id, BattleSide side, string prefix, int slot, BattleOwnedHero ownedHero = null)
            {
                var row = heroes[id];
                if (!definitions.TryGetValue(id, out var hero))
                {
                    var presetRow = growth[row.growthPresetId];
                    var preset = new HeroGrowthPreset(presetRow.id, presetRow.nativeStars, presetRow.attackCoefficientMilli,
                        presetRow.healthCoefficientMilli, presetRow.defenseCoefficientMilli, presetRow.speedMilli);
                    var steps = data.awakeningSteps.Where(step => step.heroId == row.id).OrderBy(step => step.rank)
                        .Select(step => new HeroAwakeningStep(step.rank, step.attackFlat, step.healthFlat, step.attackPercentBp,
                            step.healthPercentBp, step.defensePercentBp, step.speedFlat, step.critChanceBp,
                            step.critDamageBp, step.effectivenessBp, step.effectResistanceBp));
                    var form = new BattleUnitForm(row.variant, row.id,
                        data.skills.Where(skill => skill.heroId == row.id && !skill.hidden).OrderBy(skill => skill.slot).Select(skill => skill.id),
                        data.skills.Where(skill => skill.heroId == row.id && skill.hidden).OrderBy(skill => skill.slot).Select(skill => skill.id));
                    specialties.TryGetValue(id, out var specialty);
                    hero = new HeroDefinition(row.id, row.nameKey, ReadElement(row.element),
                        row.heroClass, row.zodiac, form, preset, steps, row.GetResourceDefinition(), specialty);
                    definitions.Add(id, hero);
                }
                if (ownedHero?.SkillRanks != null) skillRanks.Add(prefix + slot, ownedHero.SkillRanks);
                var team = side == BattleSide.Ally ? owned : defenders;
                var bonuses = team?.Where(member => member.Imprint != null)
                    .Where(member => member.Imprint.Applies(ReferenceEquals(member, ownedHero), slot))
                    .Select(member => member.Imprint).ToArray();
                return BattleUnit.CreateHero(prefix + slot, hero, new BattleSlot(side, slot), ownedHero?.Level ?? row.level,
                    ownedHero?.Stars ?? row.stars, ownedHero?.Awakenings ?? row.awakenings, ownedHero?.Artifact,
                    ownedHero?.ArtifactLevel ?? 0, ownedHero?.Equipment, ownedHero?.SkillRanks, bonuses);
            }
        }

        private static Dictionary<string, HeroSpecialtyStats> ReadSpecialties(BattleCatalogData.SpecialtyRow[] rows,
            IReadOnlyDictionary<string, BattleCatalogData.HeroRow> heroes)
        {
            var result = new Dictionary<string, HeroSpecialtyStats>(StringComparer.Ordinal);
            foreach (var row in rows ?? Array.Empty<BattleCatalogData.SpecialtyRow>())
            {
                if (row == null || string.IsNullOrWhiteSpace(row.heroId) || !heroes.ContainsKey(row.heroId))
                    throw new ArgumentException($"Specialty profile refers to an unknown hero '{row?.heroId}'.", nameof(rows));
                if (result.ContainsKey(row.heroId))
                    throw new ArgumentException($"Duplicate specialty profile for '{row.heroId}'.", nameof(rows));
                result.Add(row.heroId, row.ToStats());
            }
            return result;
        }

        private static BattleElement ReadElement(string element) =>
            Enum.TryParse<BattleElement>(element, true, out var value) && Enum.IsDefined(typeof(BattleElement), value)
                ? value : throw new ArgumentException($"Unknown element '{element}'.");

        private static BattleUnit Slime(int slot)
        {
            var elements = new[] { BattleElement.Ice, BattleElement.Fire, BattleElement.Wind, BattleElement.Dark };
            var form = new BattleUnitForm("preview", "slime", new[] { SlimeSkillId });
            var definition = new MonsterDefinition("preview.slime", "battle.preview.slime", elements[slot - 1], form);
            return BattleUnit.CreateMonster($"enemy-{slot}", definition, new BattleSlot(BattleSide.Enemy, slot),
                60, MonsterRank.Normal, new BattleStats(850, 3200, 460, 88 + slot));
        }
    }
}
