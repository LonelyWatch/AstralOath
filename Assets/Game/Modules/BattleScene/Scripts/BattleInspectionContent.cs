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

        private readonly IReadOnlyDictionary<string, string> presentationText;

        public BattleInspectionContent(BattleCatalogData catalog) : this(catalog, null) { }

        public BattleInspectionContent(BattleCatalogData catalog, IReadOnlyDictionary<string, string> presentationText)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            this.presentationText = presentationText;
            messages = catalog.messages.ToDictionary(row => row.key, row => row.zhCn, StringComparer.Ordinal);
            effects = catalog.effects.OrderBy(row => row.order).ToLookup(row => row.skillId, StringComparer.Ordinal);
            enhancements = catalog.enhancements.OrderBy(row => row.step).ToLookup(row => row.skillId, StringComparer.Ordinal);
            previewHeroes = catalog.heroes;
        }

        // The exported default description is the source text for the fully awakened roster.
        public string SkillDescription(BattleCatalogData.SkillRow skill) =>
            DescribeResources(skill, SourceText("battle.skill." + skill.id + ".description", "battle.skill." + skill.id + ".note"));

        private string DescribeResources(BattleCatalogData.SkillRow skill, string description)
        {
            if (skill.hidden || presentationText == null) return description;
            var rules = effects[skill.id];
            // Triggered passives and hidden follow-ups already describe their own resource changes.
            var conditional = rules.FirstOrDefault(row => row.phase == "after_attack" && row.recipient == "self" &&
                row.operation == "resource_gain" && row.condition == "resource_not_full");
            if (skill.resourceCost <= 0 && skill.resourceGain <= 0 && conditional == null) return description;
            var kind = previewHeroes?.FirstOrDefault(hero => hero.id == skill.heroId)?.resourceKind;
            void Prefix(string key, int amount)
            {
                if (presentationText.TryGetValue("battle.inspect." + key + "." + kind, out var format))
                    description = string.Format(CultureInfo.CurrentCulture, format, amount) + "\n" + description;
            }
            if (conditional != null) Prefix("gain.not_full", conditional.value);
            if (skill.resourceGain > 0)
            {
                bool variable = skill.resourceGainWhenBuffed > 0 || enhancements[skill.id].Any(step => step.kind == "resource_gain") ||
                    rules.Any(row => row.operation == "resource_gain" && row.recipient == "self");
                string key = variable ? "gain.base" : "gain";
                if (rules.Any(row => row.operation == "no_extra_resource_gain")) key = "gain.active";
                if (rules.Any(row => row.operation == "resource_gain_on_cast")) key = "gain.cast";
                Prefix(key, skill.resourceGain);
            }
            if (skill.resourceCost > 0)
                Prefix(enhancements[skill.id].Any(step => step.kind == "resource_cost") ? "cost.base" : "cost", skill.resourceCost);
            return description;
        }

        public string SkillDescriptionAtAwakening(BattleCatalogData.SkillRow skill, int? awakenings)
        {
            if ((awakenings ?? 0) < 3)
            {
                string original = Label("battle.skill." + skill.id + ".unawakened.description");
                if (!string.IsNullOrEmpty(original)) return DescribeResources(skill, original);
            }
            return SkillDescription(skill);
        }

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
                // A passive modifier can change evasion, healing, damage sharing or other stats.
                string key = "battle.inspect.enhancement." + step.kind;
                string format = Label(key);
                if (presentationText != null && string.IsNullOrEmpty(format) &&
                    !presentationText.TryGetValue(key + "." + skill.id, out format))
                    presentationText.TryGetValue(key, out format);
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
            bool awakened = (awakenings ?? 0) >= 3;
            bool shownDual = false;
            bool grantsExtraTurn = skill.soulBurnCost > 0 && skill.soulBurnKind == "extra_turn";
            foreach (var effect in effects[skill.id])
            {
                if ((!awakened && effect.condition == "caster_skill_awakened") ||
                    (awakened && (effect.condition is "caster_skill_not_awakened" or "caster_skill_unawakened"))) continue;
                if (effect.operation is "team_barrier_on_area" or "caster_health_barrier" or
                    "caster_attack_barrier" or "target_health_barrier")
                {
                    const BattleStatusKind barrier = BattleStatusKind.Barrier;
                    if (shown.Add(barrier)) yield return (StatusName(barrier), StatusDescription(barrier), barrier);
                    continue;
                }
                if ((effect.operation is "grant_extra_turn" or "debuff_extra_turn") &&
                    !(!awakened && effect.condition == "attack_critical_after_skill_awakening"))
                    grantsExtraTurn = true;
                if (!shownDual && (effect.operation is "dual_attack" or "force_dual_exclusive"))
                {
                    shownDual = true;
                    yield return (Label("battle.inspect.dual_attack.name"), Label("battle.inspect.dual_attack.description"), null);
                }
                if ((effect.operation == "apply_status" || effect.operation == "initial_status" ||
                    effect.operation == "shorten_then_apply" ||
                    effect.operation == "apply_status_fixed_chance" || effect.operation == "attacked_status_proc" ||
                    effect.operation == "barrier_lowest_other_by_caster" || effect.operation == "team_defense_after_dark" ||
                    effect.operation == "defense_every_hits" || effect.operation == "revive_all_on_kill") &&
                    Enum.TryParse(effect.status, out BattleStatusKind kind) &&
                    BattleStatusArt.IsDisplayed(kind) && shown.Add(kind))
                {
                    string title = StatusName(kind);
                    if (!string.IsNullOrEmpty(title)) yield return (title, StatusDescription(kind), kind);
                }
            }
            // Passive descriptions can explain a follow-up attack's penetration without a
            // penetration field on the passive itself. Match the complete localized keyword,
            // not "penetration resistance" or an unmarked verb in the body of a skill.
            string piercing = Label("battle.inspect.piercing.name");
            if (!string.IsNullOrEmpty(piercing))
            {
                string keyword = "<color=#FFFFFF>" + piercing + "</color>";
                if (SkillDescriptionAtAwakening(skill, awakenings).Contains(keyword) ||
                    SkillBurnDescription(skill).Contains(keyword))
                {
                    string body = Label("battle.inspect.piercing.description");
                    if (!string.IsNullOrEmpty(body)) yield return (piercing, body, null);
                }
            }
            if (grantsExtraTurn)
            {
                string title = Label("battle.inspect.extra_turn.name");
                string description = Label("battle.inspect.extra_turn.description");
                if (!string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(description)) yield return (title, description, null);
            }
        }

        // 返回 skill 在指定觉醒次数下的基础冷却回合，不计技能强化和战斗内增减。
        public int SkillCooldownAtAwakening(BattleCatalogData.SkillRow skill, int awakenings)
        {
            if (awakenings < 3) return skill.cooldownTurns;
            var rules = effects[skill.id];
            if (rules.Any(effect => effect.operation == "cleanse_defense_proc")) return 0;
            int reduction = rules.Where(effect => effect.operation == "awakened_cooldown_reduction").Sum(effect => effect.value);
            return Math.Max(0, skill.cooldownTurns - reduction);
        }

        private static string StatusKey(BattleStatusKind kind) => "battle.status." + kind.ToString().ToLowerInvariant();

        private string Label(string key) => messages.TryGetValue(key, out string text) ? text : string.Empty;
    }
}
