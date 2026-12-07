using System;
using System.Collections.Generic;
using System.Linq;

namespace AstralOath.Shared.Battle
{
    public enum BattleElement { Fire, Ice, Wind, Light, Dark }

    public sealed class BattleUnitForm
    {
        public string Id { get; }
        public string PresentationId { get; }
        public IReadOnlyList<string> SkillIds { get; }
        internal IReadOnlyList<string> HiddenSkillIds { get; }

        public BattleUnitForm(string id, string presentationId, IEnumerable<string> skillIds)
            : this(id, presentationId, skillIds, null) { }

        internal BattleUnitForm(string id, string presentationId, IEnumerable<string> skillIds,
            IEnumerable<string> hiddenSkillIds)
        {
            Id = BattleUnitDefinition.RequireKey(id, nameof(id));
            PresentationId = BattleUnitDefinition.RequireKey(presentationId, nameof(presentationId));
            if (skillIds == null)
                throw new ArgumentNullException(nameof(skillIds));

            string[] ids = skillIds.ToArray();
            if (ids.Any(string.IsNullOrWhiteSpace) || ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
                throw new ArgumentException("Skill IDs in a form must be nonempty and unique.", nameof(skillIds));
            string[] hidden = hiddenSkillIds?.ToArray() ?? Array.Empty<string>();
            if (hidden.Any(string.IsNullOrWhiteSpace) || hidden.Distinct(StringComparer.Ordinal).Count() != hidden.Length ||
                ids.Intersect(hidden, StringComparer.Ordinal).Any())
                throw new ArgumentException("Hidden skill IDs must be nonempty, unique and separate from public skills.", nameof(hiddenSkillIds));
            SkillIds = Array.AsReadOnly(ids);
            HiddenSkillIds = Array.AsReadOnly(hidden);
        }
    }

    public abstract class BattleUnitDefinition
    {
        public string Id { get; }
        public string NameKey { get; }
        public BattleElement Element { get; }
        public BattleUnitForm InitialForm { get; }

        protected BattleUnitDefinition(string id, string nameKey, BattleElement element, BattleUnitForm initialForm)
        {
            Id = RequireKey(id, nameof(id));
            NameKey = RequireKey(nameKey, nameof(nameKey));
            if (!Enum.IsDefined(typeof(BattleElement), element))
                throw new ArgumentOutOfRangeException(nameof(element));
            Element = element;
            InitialForm = initialForm ?? throw new ArgumentNullException(nameof(initialForm));
        }

        internal static string RequireKey(string value, string parameter) =>
            string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("An ID or key is required.", parameter) : value;
    }

    public enum BattleResourceKind { Focus, FightingSpirit }

    public sealed class BattleResourceDefinition
    {
        public BattleResourceKind Kind { get; }
        public int Maximum { get; }
        internal int TurnGain { get; }
        internal int AttackedSpend { get; }
        internal int OpeningGain { get; }
        internal int AttackedGain { get; }

        public BattleResourceDefinition(BattleResourceKind kind, int maximum, int turnGain = 0, int attackedSpend = 0,
            int openingGain = 0, int attackedGain = 0)
        {
            if (!Enum.IsDefined(typeof(BattleResourceKind), kind))
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (maximum <= 0) throw new ArgumentOutOfRangeException(nameof(maximum));
            if (turnGain < 0 || turnGain > maximum) throw new ArgumentOutOfRangeException(nameof(turnGain));
            if (attackedSpend < 0 || attackedSpend > maximum) throw new ArgumentOutOfRangeException(nameof(attackedSpend));
            if (openingGain < 0 || openingGain > maximum) throw new ArgumentOutOfRangeException(nameof(openingGain));
            if (attackedGain < 0 || attackedGain > maximum) throw new ArgumentOutOfRangeException(nameof(attackedGain));
            Kind = kind;
            Maximum = maximum;
            TurnGain = turnGain;
            AttackedSpend = attackedSpend;
            OpeningGain = openingGain;
            AttackedGain = attackedGain;
        }
    }

    public sealed class HeroDefinition : BattleUnitDefinition
    {
        public string HeroClass { get; }
        public string Zodiac { get; }
        public HeroGrowthPreset GrowthPreset { get; }
        public IReadOnlyList<HeroAwakeningStep> AwakeningSteps { get; }
        public HeroSpecialtyStats SpecialtyStats { get; }
        public BattleResourceDefinition Resource { get; }

        public HeroDefinition(string id, string nameKey, BattleElement element, string heroClass, string zodiac,
            BattleUnitForm initialForm, HeroGrowthPreset growthPreset, IEnumerable<HeroAwakeningStep> awakeningSteps,
            BattleResourceDefinition resource = null)
            : this(id, nameKey, element, heroClass, zodiac, initialForm, growthPreset, awakeningSteps, resource, null) { }

        public HeroDefinition(string id, string nameKey, BattleElement element, string heroClass, string zodiac,
            BattleUnitForm initialForm, HeroGrowthPreset growthPreset, IEnumerable<HeroAwakeningStep> awakeningSteps,
            BattleResourceDefinition resource, HeroSpecialtyStats specialtyStats)
            : base(id, nameKey, element, initialForm)
        {
            HeroClass = RequireKey(heroClass, nameof(heroClass));
            Zodiac = RequireKey(zodiac, nameof(zodiac));
            GrowthPreset = growthPreset ?? throw new ArgumentNullException(nameof(growthPreset));
            if (awakeningSteps == null)
                throw new ArgumentNullException(nameof(awakeningSteps));
            AwakeningSteps = Array.AsReadOnly(awakeningSteps.ToArray());
            Resource = resource;
            SpecialtyStats = specialtyStats;
        }
    }

    public sealed class MonsterDefinition : BattleUnitDefinition
    {
        public MonsterDefinition(string id, string nameKey, BattleElement element, BattleUnitForm initialForm)
            : base(id, nameKey, element, initialForm) { }
    }
}
