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
        public const string TargetingVersion = "targeting.v4";
        public const string PreviousTargetingVersion = "targeting.v3";
        public const string DungeonTargetingVersion = TargetingVersion + ".dungeon.weighted.v1";
        public const string PreviousDungeonTargetingVersion = PreviousTargetingVersion + ".dungeon.weighted.v1";
        private readonly ulong? dungeonSeed;
        private readonly bool legacyDungeonTargeting;
        private readonly bool legacyRevival;
        private readonly Dictionary<string, BattleCatalogData.SkillRow> skills;
        private readonly ILookup<string, BattleCatalogData.EffectRow> effects;
        private readonly HashSet<string> soulWeavers;

        private readonly ILookup<string, BattleCatalogData.EnhancementRow> resourceDiscounts;
        private readonly Func<string, string, int> enhancementRank;

        /// <summary>使用技能目录 catalog、副本种子 dungeonSeed 和可选怪物目录 monsters 构造当前版本的 BattleAiPolicy。</summary>
        public BattleAiPolicy(BattleCatalogData catalog, ulong dungeonSeed, BattleMonsterCatalog monsters = null)
            : this(catalog, dungeonSeed, monsters, legacyDungeonTargeting: false) { }

        /// <summary>用技能目录 catalog、副本种子 dungeonSeed、怪物目录 monsters 构造策略。仅按存档摘要恢复旧怪物选敌 legacyDungeonTargeting 和旧复活选技 legacyRevival。</summary>
        public BattleAiPolicy(BattleCatalogData catalog, ulong dungeonSeed, BattleMonsterCatalog monsters,
            bool legacyDungeonTargeting, bool legacyRevival = false)
            : this(catalog, monsters: monsters, legacyRevival: legacyRevival)
        {
            this.dungeonSeed = dungeonSeed;
            this.legacyDungeonTargeting = legacyDungeonTargeting;
        }

        /// <summary>按技能目录 catalog、强化查询 enhancementRank 和怪物目录 monsters 构造策略。legacyRevival 仅用于重建旧局自动指令。</summary>
        public BattleAiPolicy(BattleCatalogData catalog, Func<string, string, int> enhancementRank = null,
            BattleMonsterCatalog monsters = null, bool legacyRevival = false)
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
            resourceDiscounts = (catalog.enhancements ?? Array.Empty<BattleCatalogData.EnhancementRow>())
                .Where(row => row.kind == "resource_cost")
                .Select(row => new BattleCatalogData.EnhancementRow { skillId = row.skillId, step = row.step, value = row.value })
                .ToLookup(row => row.skillId, StringComparer.Ordinal);
            effects = catalog.effects.Concat(monsters?.Effects??Array.Empty<BattleCatalogData.EffectRow>())
                .Select(row => row.Copy()).ToLookup(row => row.skillId, StringComparer.Ordinal);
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

        public BattleAiChoice ChooseAction(BattleSnapshot snapshot)
        {
            var actor = CurrentActor(snapshot);
            if (actor == null) return null;
            var available = actor.Form.SkillIds.Where(id => IsSkillAvailable(snapshot, id))
                .Select(id => skills[id]).OrderByDescending(skill => skill.slot).ToArray();
            if (IsForcedAction(snapshot) || !soulWeavers.Contains(actor.DefinitionId))
                return available.Select(skill => ChooseTarget(snapshot, actor, skill, false)).FirstOrDefault(choice => choice != null);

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
            // An ally may trigger support without being a legal primary target (e.g. a self-cast team cleanse).
            BattleAiChoice firstSupport = null;
            foreach (var skill in available.Where(skill => TargetsAllies(skill.target)))
            {
                var choice = ChooseTarget(snapshot, actor, skill, false);
                if (choice == null) continue;
                firstSupport ??= choice;
                if (CleanseScore(skill, actor, snapshot.GetUnit(choice.TargetId), allies) > 0)
                    return choice;
            }
            if (firstSupport != null && allies.Any(unit => IsBelowHalf(unit) && unit.GetStatus(BattleStatusKind.Unhealable) == null))
                return firstSupport;
            return available.Where(skill => skill.slot == 1)
                .Select(skill => ChooseTarget(snapshot, actor, skill, false)).FirstOrDefault(choice => choice != null);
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
            // Rank invincibility instead of filtering it so an all-invincible team remains targetable.
            var ranked = snapshot.Units
                .Where(unit => BattleTargeting.CanSelectUnit(snapshot, actor, targetRule, unit))
                .Select(unit =>
                {
                    // 副本怪物单攻只区分无敌状态，避免属性或残血将其他合法站位排除在抽取范围外。
                    int relation = weightedSingle ? 0 : EpicSevenCombatMath.ElementRelation(actor.Element, unit.Element);
                    var priority = (Invincible: unit.GetStatus(BattleStatusKind.Invincible) != null,
                        NoAdvantage: relation <= 0, Health: weightedSingle ? 0m : HealthRatio(unit), Disadvantage: relation < 0);
                    return (Unit: unit, Priority: priority);
                })
                .OrderBy(candidate => candidate.Priority)
                .ThenBy(candidate => candidate.Unit.Slot.Position)
                .ToArray();
            if (ranked.Length == 0) return null;
            var best = ranked[0];
            if (!dungeonMonster) return best.Unit;

            int tied = 1;
            while (tied < ranked.Length && ranked[tied].Priority == best.Priority) tied++;
            if (tied == 1) return best.Unit;

            // Each tied slot has one ticket. Slot 1, if present, is first and gets one extra.
            // Use a separate roll per command so repeated queries never advance damage or proc rolls.
            int tickets = best.Unit.Slot.Position == 1 ? tied + 1 : tied;
            const ulong targetingStream = 0x94D049BB133111EBUL;
            var random = new BattleRandom(unchecked(dungeonSeed.Value ^ (snapshot.LastCommandSequence + 1) * targetingStream));
            int pick = (int)(random.NextUInt64() % (ulong)tickets);
            return ranked[pick == tied ? 0 : pick].Unit;
        }

        private BattleUnitSnapshot BestAllyTarget(BattleCatalogData.SkillRow skill, BattleUnitSnapshot actor,
            BattleUnitSnapshot[] allies)
        {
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
