using System;
using System.Collections.Generic;
using System.Linq;

namespace AstralOath.Shared.Battle
{
    public sealed class BattleAiChoice
    {
        internal BattleAiChoice(string skillId, string targetId, bool useSoulBurn)
        {
            SkillId = skillId;
            TargetId = targetId;
            UseSoulBurn = useSoulBurn;
        }

        public string SkillId { get; }
        public string TargetId { get; }
        public bool UseSoulBurn { get; }
    }

    // Returns an intent for the normal command path. A choice never mutates the snapshot or the random stream.
    public sealed class BattleAiPolicy
    {
        // Only rooms that regenerate automatic commands on restore need this identity.
        public const string TargetingVersion = "targeting.v5";
        public const string PreviousTargetingVersion = "targeting.v4";
        public const string LegacyTargetingVersion = "targeting.v3";
        public const string DungeonTargetingVersion = TargetingVersion + ".dungeon.weighted.v1";
        public const string PreviousDungeonTargetingVersion = PreviousTargetingVersion + ".dungeon.weighted.v1";
        public const string LegacyDungeonTargetingVersion = LegacyTargetingVersion + ".dungeon.weighted.v1";
        private readonly HashSet<string> allyResets = new HashSet<string>(StringComparer.Ordinal);
        private readonly ulong? dungeonSeed;
        private readonly bool legacyDungeonTargeting;
        private readonly bool legacyRevival;
        private readonly bool legacyReset;
        private readonly Dictionary<string, BattleCatalogData.SkillRow> skills;
        private readonly ILookup<string, BattleCatalogData.EffectRow> effects;
        private readonly HashSet<string> soulWeavers;

        private readonly ILookup<string, BattleCatalogData.EnhancementRow> resourceDiscounts;
        private readonly Func<string, string, int> enhancementRank;

        /// <summary>使用技能目录 catalog、副本种子 dungeonSeed 和可选怪物目录 monsters 构造当前版本的 BattleAiPolicy。</summary>
        public BattleAiPolicy(BattleCatalogData catalog, ulong dungeonSeed, BattleMonsterCatalog monsters = null)
            : this(catalog, dungeonSeed, monsters, legacyDungeonTargeting: false) { }

        /// <summary>由 catalog（BattleCatalogData 技能表）、dungeonSeed（ulong 种子）与 monsters（BattleMonsterCatalog 怪物表）构造策略，无返回值。
        /// legacyDungeonTargeting、legacyRevival、legacyReset 均为 bool，分别恢复旧选敌、复活和重置选择。</summary>
        public BattleAiPolicy(BattleCatalogData catalog, ulong dungeonSeed, BattleMonsterCatalog monsters,
            bool legacyDungeonTargeting, bool legacyRevival = false, bool legacyReset = false)
            : this(catalog, monsters: monsters, legacyRevival: legacyRevival, legacyReset: legacyReset)
        {
            this.dungeonSeed = dungeonSeed;
            this.legacyDungeonTargeting = legacyDungeonTargeting;
        }

        /// <summary>由 catalog（BattleCatalogData 技能表）、enhancementRank（按角色和技能 ID 查询强化等级的委托）与 monsters（BattleMonsterCatalog 怪物表）构造策略，无返回值。
        /// legacyRevival 和 legacyReset 均为 bool，分别指定是否恢复旧复活与重置策略。</summary>
        public BattleAiPolicy(BattleCatalogData catalog, Func<string, string, int> enhancementRank = null,
            BattleMonsterCatalog monsters = null, bool legacyRevival = false, bool legacyReset = false)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            if (catalog.skills == null || catalog.effects == null)
                throw new ArgumentException("Battle AI requires the skill and effect catalog.", nameof(catalog));
            skills = catalog.skills.ToDictionary(row => row.id, row => row.Copy(), StringComparer.Ordinal);
            if(monsters!=null)
                foreach(var row in monsters.Skills)
                {
                    if(skills.ContainsKey(row.id))throw new ArgumentException("Hero and monster skill identities overlap.",nameof(monsters));
                    skills.Add(row.id,row.Copy());
                }
            skills.Add(BattlePreviewFactory.SlimeSkillId, BattleSkillResolver.CreatePreviewSlimeSkill());
            this.enhancementRank = enhancementRank;
            this.legacyRevival = legacyRevival;
            this.legacyReset = legacyReset;
            resourceDiscounts = (catalog.enhancements ?? Array.Empty<BattleCatalogData.EnhancementRow>())
                .Where(row => row.kind == "resource_cost")
                .Select(row => new BattleCatalogData.EnhancementRow { skillId = row.skillId, step = row.step, value = row.value })
                .ToLookup(row => row.skillId, StringComparer.Ordinal);
            effects = catalog.effects.Concat(monsters?.Effects??Array.Empty<BattleCatalogData.EffectRow>())
                .Select(row => row.Copy()).ToLookup(row => row.skillId, StringComparer.Ordinal);
            // 目录用减 99 回合表示完全重置。普通减冷却技能维持原有优先级。
            if (!legacyRevival && !legacyReset)
                foreach (var skill in catalog.skills)
                    if (skill.target == "one_other_ally" && effects[skill.id].Any(e =>
                        e.operation == "reduce_cooldown" && e.recipient == "targets" && e.value == 99 &&
                        e.condition == "none" && e.chanceBp == 10000))
                        allyResets.Add(skill.id);
            soulWeavers = new HashSet<string>((catalog.heroes ?? Array.Empty<BattleCatalogData.HeroRow>())
                .Where(row => row.heroClass == "soul_weaver").Select(row => row.id), StringComparer.Ordinal);
        }

        public bool IsSkillAvailable(BattleSnapshot snapshot, string skillId, bool useSoulBurn = false)
        {
            var actor = CurrentActor(snapshot);
            if (actor == null || skillId == null || !actor.Form.SkillIds.Contains(skillId) ||
                !skills.TryGetValue(skillId, out var skill)) return false;
            int discount = 0;
            if (enhancementRank != null && resourceDiscounts.Contains(skillId))
            {
                int rank = enhancementRank(actor.InstanceId, skillId);
                discount = resourceDiscounts[skillId].Where(row => row.step <= rank).Sum(row => row.value);
            }
            return BattleSkillResolver.CanUseSkill(snapshot, actor, skill, useSoulBurn, discount);
        }

        public bool CanSelectTarget(BattleSnapshot snapshot, string skillId, string targetId, bool useSoulBurn = false)
        {
            return IsSkillAvailable(snapshot, skillId, useSoulBurn) && IsTargetForSkill(snapshot, skillId, targetId, useSoulBurn);
        }

        // Target previews may be requested before the server decides whether the skill is ready.
        public bool IsTargetForSkill(BattleSnapshot snapshot, string skillId, string targetId, bool useSoulBurn = false)
        {
            var actor = CurrentActor(snapshot);
            return actor != null && skillId != null && skills.TryGetValue(skillId, out var skill) &&
                BattleTargeting.CanSelect(snapshot, actor, BattleTargeting.PrimaryRule(skill, actor, useSoulBurn), targetId);
        }

        public bool IsForcedAction(BattleSnapshot snapshot)
        {
            var actor = CurrentActor(snapshot);
            return actor != null && BattleTargeting.ActiveProvoker(snapshot, actor) != null;
        }

        /// <summary>按 snapshot（BattleSnapshot 当前战局）返回自动行动 BattleAiChoice，无合法操作时为 null。</summary>
        public BattleAiChoice ChooseAction(BattleSnapshot snapshot)
        {
            var actor = CurrentActor(snapshot);
            if (actor == null) return null;
            // 规则 43 起仅调整自动选技。卡琳先破甲，克劳乌保留大招至低于半血。
            bool proactive = snapshot.RulesVersion > BattlePreviewFactory.RetainedProvokeRulesVersion;
            bool extraTurnFirst = snapshot.RulesVersion > BattlePreviewFactory.SlotFirstRulesVersion &&
                !legacyReset && !legacyRevival && !actor.MonsterRank.HasValue;
            var available = actor.Form.SkillIds.Where(id => IsSkillAvailable(snapshot, id))
                .Where(id => !proactive || id != "c1070.s3" || IsBelowHalf(actor))
                .Select(id => skills[id])
                .OrderByDescending(skill => (proactive && skill.id == "c1011.s2") ||
                    (extraTurnFirst && GrantsExtraTurn(skill, actor)))
                .ThenByDescending(skill => skill.slot).ToArray();
            if (IsForcedAction(snapshot) || !soulWeavers.Contains(actor.DefinitionId))
            {
                foreach (var skill in available)
                {
                    if (!allyResets.Contains(skill.id)) continue;
                    var reset = ChooseTarget(snapshot, actor, skill, false);
                    if (reset != null && ResettableTurns(snapshot.GetUnit(reset.TargetId)) > 0) return reset;
                }
                return available.Where(skill => !allyResets.Contains(skill.id))
                    .Select(skill => ChooseTarget(snapshot, actor, skill, false)).FirstOrDefault(choice => choice != null);
            }

            // An offensive ultimate that shields the entire team should open at full HP too.
            var protection = available.FirstOrDefault(skill => skill.slot == 3 && skill.target == "all_enemies" &&
                effects[skill.id].Any(effect => effect.operation == "apply_status" && effect.recipient == "allies" &&
                    effect.status == "Invincible" && effect.condition == "none"));
            if (protection != null) return ChooseTarget(snapshot, actor, protection, false);

            var allies = AliveOnSide(snapshot, actor.Slot.Side).ToArray();
            if (snapshot.Units.Any(unit => unit.Slot.Side == actor.Slot.Side && !unit.IsAlive && !unit.IsExtinct) &&
                (legacyRevival || !RevivalBlocked(snapshot, actor.Slot.Side)))
            {
                var resurrection = available.FirstOrDefault(skill => skill.target == "one_ally_including_dead" ||
                    !legacyRevival && skill.target == "all_allies" && effects[skill.id].Any(effect =>
                        effect.phase == "impact" && effect.operation == "revive" && effect.recipient == "dead_allies" &&
                        (effect.condition == "none" || effect.condition == "caster_skill_awakened" && actor.Awakenings >= 3)));
                // 群体技仍需以存活队员为主目标，复活对象由结算器从 dead_allies 中选取。
                if (resurrection != null) return ChooseTarget(snapshot, actor, resurrection, false);
            }
            // 按自动施法顺序保留可用的普通治疗，让后续能实际净化的技能优先。
            bool needsHealing = allies.Any(unit => IsBelowHalf(unit) && unit.GetStatus(BattleStatusKind.Unhealable) == null);
            BattleAiChoice firstSupport = null;
            foreach (var skill in available)
            {
                bool support = TargetsAllies(skill.target);
                if (!support && (!proactive || skill.slot == 1)) continue;
                var choice = ChooseTarget(snapshot, actor, skill, false);
                if (choice == null) continue;
                if (!support) return firstSupport ?? choice;
                var target = snapshot.GetUnit(choice.TargetId);
                if (CleanseScore(skill, actor, target, allies) > 0) return choice;
                if (proactive)
                {
                    if (CanOpenWithSupport(skill, actor, target, allies, out bool heals)) return firstSupport ?? choice;
                    // 全队无法强化时，未觉醒的罗安纳等纯增益技能没有治疗收益。
                    if (skill.target == "all_allies" && !heals) continue;
                }
                if (needsHealing) firstSupport ??= choice;
            }
            if (firstSupport != null) return firstSupport;
            return available.Where(skill => skill.slot == 1)
                .Select(skill => ChooseTarget(snapshot, actor, skill, false)).FirstOrDefault(choice => choice != null);
        }

        // skill 是当前可用的主动技能，actor 是施法者。返回是否能按当前觉醒直接获得额外回合。
        // 自动不烧魂，也不假定会暴击、击杀或触发概率效果。完全重置仍需队友有技能正在冷却。
        private bool GrantsExtraTurn(BattleCatalogData.SkillRow skill, BattleUnitSnapshot actor) =>
            !allyResets.Contains(skill.id) && effects[skill.id].Any(row =>
                (row.phase == "impact" || row.phase == "after_attack") &&
                row.operation == "grant_extra_turn" && row.recipient == "self" && row.chanceBp == 10000 &&
                (row.condition == "none" || row.condition == "caster_skill_awakened" && actor.Awakenings >= 3 ||
                 row.condition == "caster_skill_not_awakened" && actor.Awakenings < 3));

        /// <summary>判断是否有可立即生效的群体增益或变身。skill（SkillRow）为技能，actor、target（BattleUnitSnapshot）为施法者和选中单位，
        /// allies（BattleUnitSnapshot[]）为存活友方，heals（out bool）指当前形态是否附带治疗。返回 bool，true 时可在满血施放。</summary>
        private bool CanOpenWithSupport(BattleCatalogData.SkillRow skill, BattleUnitSnapshot actor,
            BattleUnitSnapshot target, BattleUnitSnapshot[] allies, out bool heals)
        {
            heals = false;
            foreach (var effect in effects[skill.id])
            {
                // 自动不烧魂，不把开场被动、变身后的效果或三觉新增效果算在当前技能上。
                if (effect.phase != "impact" && effect.phase != "after_attack" || effect.chanceBp <= 0 ||
                    effect.condition == "soul_burn" ||
                    effect.condition == "caster_skill_awakened" && actor.Awakenings < 3 ||
                    effect.condition == "caster_skill_not_awakened" && actor.Awakenings >= 3 ||
                    effect.condition == "caster_idol" && actor.GetStatus(BattleStatusKind.Idol) == null) continue;
                if (IsHealing(effect.operation) || effect.operation == "heal_caster_attack" || effect.operation == "heal_target_health_fixed")
                {
                    heals = true;
                    continue;
                }
                if (effect.operation == "apply_status")
                {
                    if (effect.recipient == "self" && effect.status == "Idol") return true;
                    if (!Enum.TryParse<BattleStatusKind>(effect.status, out var kind) || BattleSkillResolver.IsHarmful(kind)) continue;
                }
                else if (effect.operation != "caster_health_barrier" && effect.operation != "target_health_barrier" &&
                    effect.operation != "random_statuses") continue;

                foreach (var ally in allies)
                {
                    if (ally.GetStatus(BattleStatusKind.Unbuffable) != null) continue;
                    if (effect.recipient == "allies" || effect.recipient == "targets" && skill.target == "all_allies" ||
                        effect.recipient == "other_allies" && ally != actor ||
                        effect.recipient == "allies_except_selected" && ally != target) return true;
                }
            }
            return false;
        }

        /// <summary>按当前快照 snapshot 的存活、封印与被动范围判断 side 阵营能否复活，返回 true 表示禁止。</summary>
        private bool RevivalBlocked(BattleSnapshot snapshot, BattleSide side)
        {
            foreach (var holder in snapshot.Units)
            {
                if (!holder.IsAlive || holder.GetStatus(BattleStatusKind.Seal) != null) continue;
                foreach (var id in holder.Form.SkillIds.Concat(holder.Form.HiddenSkillIds))
                    if (skills.TryGetValue(id, out var skill) && skill.target == "passive" &&
                        effects[id].Any(effect => effect.phase == "passive" && (effect.operation == "block_all_revive" ||
                            effect.operation == "block_enemy_revive" && holder.Slot.Side != side))) return true;
            }
            return false;
        }

        public BattleAiChoice ChooseTarget(BattleSnapshot snapshot, string skillId, bool useSoulBurn = false)
        {
            if (!IsSkillAvailable(snapshot, skillId, useSoulBurn)) return null;
            return ChooseTarget(snapshot, CurrentActor(snapshot), skills[skillId], useSoulBurn);
        }

        private BattleAiChoice ChooseTarget(BattleSnapshot snapshot, BattleUnitSnapshot actor,
            BattleCatalogData.SkillRow skill, bool useSoulBurn)
        {
            string targetRule = BattleTargeting.PrimaryRule(skill, actor, useSoulBurn);
            var provoker = BattleTargeting.ActiveProvoker(snapshot, actor);
            if (provoker != null)
                return BattleTargeting.CanSelectUnit(snapshot, actor, targetRule, provoker)
                    ? new BattleAiChoice(skill.id, provoker.InstanceId, useSoulBurn) : null;

            BattleUnitSnapshot target;
            switch (targetRule)
            {
                case "self":
                    target = actor;
                    break;
                case "one_ally":
                case "one_other_ally":
                case "one_ally_including_dead":
                case "all_allies":
                    bool livingOnly = targetRule == "one_ally_including_dead" && !legacyRevival &&
                        RevivalBlocked(snapshot, actor.Slot.Side);
                    target = BestAllyTarget(skill, actor, snapshot.Units.Where(unit =>
                        (!livingOnly || unit.IsAlive) && BattleTargeting.CanSelectUnit(snapshot, actor, targetRule, unit)).ToArray());
                    break;
                case "one_enemy":
                case "two_enemies":
                case "all_enemies":
                    target = BestEnemyTarget(snapshot, actor, targetRule);
                    break;
                default:
                    return null;
            }
            return target == null ? null : new BattleAiChoice(skill.id, target.InstanceId, useSoulBurn);
        }

        /// <summary>按快照 snapshot、行动者 actor 和技能主目标规则 targetRule 选择敌方。返回 BattleUnitSnapshot，无合法目标时返回 null。</summary>
        private BattleUnitSnapshot BestEnemyTarget(BattleSnapshot snapshot, BattleUnitSnapshot actor, string targetRule)
        {
            bool dungeonMonster = dungeonSeed.HasValue && actor.Slot.Side == BattleSide.Enemy && actor.MonsterRank.HasValue;
            bool weightedSingle = dungeonMonster && !legacyDungeonTargeting && targetRule == "one_enemy";
            bool rankedTies = snapshot.RulesVersion > BattlePreviewFactory.CappedImmortalRulesVersion;
            // 无敌降级而不排除，以免全队无敌时没有合法目标。
            var ranked = snapshot.Units
                .Where(unit => BattleTargeting.CanSelectUnit(snapshot, actor, targetRule, unit))
                .Select(unit =>
                {
                    // 旧版怪物单攻忽略克制。新局先找可伤害的克制目标，再在同一优先级内分配站位权重。
                    int relation = weightedSingle && !rankedTies ? 0 : EpicSevenCombatMath.ElementRelation(actor.Element, unit.Element);
                    var priority = (Invincible: unit.GetStatus(BattleStatusKind.Invincible) != null,
                        NoAdvantage: relation <= 0, Health: weightedSingle ? 0m : HealthRatio(unit), Disadvantage: relation < 0);
                    return (Unit: unit, Priority: priority);
                })
                .OrderBy(candidate => candidate.Priority)
                .ThenBy(candidate => candidate.Unit.Slot.Position)
                .ToArray();
            if (ranked.Length == 0) return null;
            var best = ranked[0];
            if (!rankedTies && !dungeonMonster) return best.Unit;

            int tied = 1;
            while (tied < ranked.Length && ranked[tied].Priority == best.Priority) tied++;
            if (tied == 1) return best.Unit;

            // 新局仅副本怪物的单攻给前排额外一票。角色自动、竞技场与多目标技能在同档中等权。
            bool doubleFront = (rankedTies ? weightedSingle : dungeonMonster) && best.Unit.Slot.Position == 1;
            int tickets = doubleFront ? tied + 1 : tied;
            // 双端以战斗标识和指令序号独立抽签，不依赖进程的字符串哈希，也不消费命中、暴击随机流。
            ulong seed = dungeonSeed.GetValueOrDefault();
            if (!dungeonMonster)
            {
                seed = 14695981039346656037UL;
                foreach (char c in snapshot.BattleId) seed = unchecked((seed ^ c) * 1099511628211UL);
            }
            const ulong targetingStream = 0x94D049BB133111EBUL;
            var random = new BattleRandom(unchecked(seed ^ (snapshot.LastCommandSequence + 1) * targetingStream));
            int pick = (int)(random.NextUInt64() % (ulong)tickets);
            return ranked[pick == tied ? 0 : pick].Unit;
        }

        /// <summary>按 unit（BattleUnitSnapshot 候选队友）返回可被完全重置的剩余冷却回合之和（int）。</summary>
        private int ResettableTurns(BattleUnitSnapshot unit)
        {
            int turns = 0;
            foreach (var id in unit.Form.SkillIds)
                if (unit.GetCooldown(id) > 0 && !effects[id].Any(e => e.operation == "cooldown_immune"))
                    turns += unit.GetCooldown(id);
            return turns;
        }

        /// <summary>按 skill（SkillRow 技能）、actor（BattleUnitSnapshot 行动者）和 allies（BattleUnitSnapshot[] 合法候选）选出队友快照，空集返回 null。</summary>
        private BattleUnitSnapshot BestAllyTarget(BattleCatalogData.SkillRow skill, BattleUnitSnapshot actor,
            BattleUnitSnapshot[] allies)
        {
            if (allyResets.Contains(skill.id))
                return allies.OrderByDescending(ResettableTurns).ThenBy(HealthRatio).ThenBy(unit => unit.Slot.Position).FirstOrDefault();
            bool heals = effects[skill.id].Any(effect => IsHealing(effect.operation));
            return allies.OrderBy(unit => unit.IsAlive).ThenByDescending(unit => CleanseScore(skill, actor, unit, allies))
                .ThenBy(unit => heals && unit.GetStatus(BattleStatusKind.Unhealable) != null)
                .ThenBy(HealthRatio).ThenBy(unit => unit.Slot.Position).FirstOrDefault();
        }

        private int CleanseScore(BattleCatalogData.SkillRow skill, BattleUnitSnapshot actor,
            BattleUnitSnapshot target, BattleUnitSnapshot[] allies)
        {
            int score = 0;
            foreach (var effect in effects[skill.id])
            {
                bool all = effect.operation == "cleanse_all";
                if ((!all && (effect.operation != "cleanse" || effect.value <= 0)) ||
                    effect.condition == "caster_health_below_half" && !IsBelowHalf(actor))
                    continue;
                int maximum = all ? int.MaxValue : effect.value;
                if (effect.recipient == "self")
                    score += CountRemovals(actor, maximum);
                else if (effect.recipient == "allies" || effect.recipient == "targets" && skill.target == "all_allies")
                    score += allies.Sum(unit => CountRemovals(unit, maximum));
                else if (effect.recipient == "targets" || effect.recipient == "target_and_lowest_ally")
                {
                    score += CountRemovals(target, maximum);
                    if (effect.recipient == "target_and_lowest_ally")
                    {
                        var lowest = allies.OrderBy(HealthRatio).ThenBy(unit => unit.Slot.Position).FirstOrDefault();
                        if (lowest != null && lowest != target)
                            score += CountRemovals(lowest, maximum);
                    }
                }
            }
            return score;
        }

        private static int CountRemovals(BattleUnitSnapshot unit, int maximum) =>
            Math.Min(maximum, unit.Statuses.Count(status => BattleSkillResolver.IsHarmful(status.Kind)));

        private static bool IsHealing(string operation) => operation == "heal" || operation == "heal_target_health";
        private static bool TargetsAllies(string target) => target == "one_ally" || target == "all_allies" ||
            target == "one_other_ally" || target == "one_ally_including_dead" || target == "self";
        private static bool IsBelowHalf(BattleUnitSnapshot unit) => 2L * unit.CurrentHealth < unit.MaximumHealth;
        private static decimal HealthRatio(BattleUnitSnapshot unit) => unit.CurrentHealth / (decimal)unit.MaximumHealth;

        private static IEnumerable<BattleUnitSnapshot> AliveOnSide(BattleSnapshot snapshot, BattleSide side) =>
            snapshot.Units.Where(unit => unit.IsAlive && unit.Slot.Side == side);

        private static BattleUnitSnapshot CurrentActor(BattleSnapshot snapshot) =>
            snapshot?.Outcome == BattleOutcome.InProgress ? snapshot.GetUnit(snapshot.CurrentActorId) : null;
    }
}
