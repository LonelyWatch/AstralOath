using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AstralOath.Shared.Battle;

namespace AstralOath.Client.BattleScene
{
    public sealed class BattleInspectionContent
    {
        private readonly IReadOnlyDictionary<string, string> messages;
        private readonly ILookup<string, BattleCatalogData.EffectRow> effects;
        private readonly ILookup<string, BattleCatalogData.EnhancementRow> enhancements;
        private readonly BattleCatalogData.HeroRow[] previewHeroes;

        public BattleInspectionContent(BattleCatalogData catalog)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            messages = catalog.messages.ToDictionary(row => row.key, row => row.zhCn, StringComparer.Ordinal);
            effects = catalog.effects.OrderBy(row => row.order).ToLookup(row => row.skillId, StringComparer.Ordinal);
            enhancements = catalog.enhancements.OrderBy(row => row.step).ToLookup(row => row.skillId, StringComparer.Ordinal);
            previewHeroes = catalog.heroes;
        }

        // The exported default description is the source text for the fully awakened roster.
        public string SkillDescription(BattleCatalogData.SkillRow skill) =>
            SourceText("battle.skill." + skill.id + ".description", "battle.skill." + skill.id + ".note");

        public string SkillDescriptionAtAwakening(BattleCatalogData.SkillRow skill, int? awakenings) =>
            ShowKarinBase(skill, awakenings) ? Label("battle.skill.c1011.s2.unawakened.description") : SkillDescription(skill);

        internal int? PreviewAwakenings(string heroId) =>
            previewHeroes?.FirstOrDefault(hero => hero.id == heroId)?.awakenings;

        internal string StatusName(BattleStatusKind kind) =>
            BattleStatusArt.IsDisplayed(kind) ? Label(StatusKey(kind) + ".name") : string.Empty;

        internal string StatusDescription(BattleStatusKind kind) =>
            BattleStatusArt.IsDisplayed(kind) ?
                SourceText(StatusKey(kind) + ".description", StatusKey(kind) + ".note") : string.Empty;

        public string SkillBurnDescription(BattleCatalogData.SkillRow skill) => skill.soulBurnCost <= 0
            ? string.Empty
            : SourceText("battle.skill." + skill.id + ".burn.description", "battle.skill." + skill.id + ".burn.note");

        private string SourceText(string descriptionKey, string noteKey)
        {
            string original = Label(descriptionKey);
            string note = Label(noteKey);
            return string.IsNullOrEmpty(note) ? original : original + "\n\n" + note;
        }

        public string SkillEnhancements(BattleCatalogData.SkillRow skill)
        {
            var lines = new List<string>();
            foreach (var step in enhancements[skill.id])
            {
                string format = Label("battle.inspect.enhancement." + step.kind);
                if (string.IsNullOrEmpty(format)) continue;
                decimal amount = step.kind.EndsWith("_bp", StringComparison.Ordinal) ? step.value / 100m : step.value;
                lines.Add(string.Format(CultureInfo.CurrentCulture, format, step.step, amount));
            }
            return string.Join("\n", lines);
        }

        public IEnumerable<(string Title, string Description, BattleStatusKind? Status)> SkillAuxiliaryEffects(BattleCatalogData.SkillRow skill) =>
            SkillAuxiliaryEffectsAtAwakening(skill, 3);

        public IEnumerable<(string Title, string Description, BattleStatusKind? Status)> SkillAuxiliaryEffectsAtAwakening(
            BattleCatalogData.SkillRow skill, int? awakenings)
        {
            var shown = new HashSet<BattleStatusKind>();
            bool shownDual = false;
            bool grantsExtraTurn = skill.soulBurnCost > 0 && skill.soulBurnKind == "extra_turn";
            foreach (var effect in effects[skill.id])
            {
                if ((effect.operation is "grant_extra_turn" or "debuff_extra_turn") &&
                    !(ShowKarinBase(skill, awakenings) && effect.condition == "attack_critical_after_skill_awakening"))
                    grantsExtraTurn = true;
                if (!shownDual && (effect.operation is "dual_attack" or "force_dual_exclusive"))
                {
                    shownDual = true;
                    yield return (Label("battle.inspect.dual_attack.name"), Label("battle.inspect.dual_attack.description"), null);
                }
                if ((effect.operation == "apply_status" || effect.operation == "attacked_status_proc" ||
                    effect.operation == "defense_every_hits" || effect.operation == "revive_all_on_kill") &&
                    Enum.TryParse(effect.status, out BattleStatusKind kind) &&
                    BattleStatusArt.IsDisplayed(kind) && shown.Add(kind))
                {
                    string title = StatusName(kind);
                    if (!string.IsNullOrEmpty(title)) yield return (title, StatusDescription(kind), kind);
                }
            }
            if (grantsExtraTurn)
            {
                string title = Label("battle.inspect.extra_turn.name");
                string description = Label("battle.inspect.extra_turn.description");
                if (!string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(description)) yield return (title, description, null);
            }
        }

        private static bool ShowKarinBase(BattleCatalogData.SkillRow skill, int? awakenings) =>
            skill.id == "c1011.s2" && (awakenings ?? 0) < 3;

        private static string StatusKey(BattleStatusKind kind) => "battle.status." + kind.ToString().ToLowerInvariant();

        private string Label(string key) => messages.TryGetValue(key, out string text) ? text : string.Empty;
    }
}
