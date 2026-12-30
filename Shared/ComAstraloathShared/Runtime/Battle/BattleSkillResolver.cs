using System;
using System.Collections.Generic;
using System.Linq;
using static AstralOath.Shared.Battle.EpicSevenCombatMath;

namespace AstralOath.Shared.Battle
{
    // A program runs synchronously against a private projection. Only BattleMatch commits its typed changes.
    public sealed partial class BattleSkillResolver : IBattleActionResolver, IBattleLifecycleResolver, IBattleSpeedResolver
    {
        public const int DefaultRandomDualChanceBp = 300;
        private readonly Dictionary<string, Program> skills;
        private readonly Func<string, string, int> enhancementRank;
        private readonly int randomDualChanceBp;
        private readonly BattleMonsterCatalog monsters;

        public BattleSkillResolver(BattleCatalogData catalog, bool includePreviewSlime = false,
            Func<string, string, int> enhancementRank = null, int randomDualChanceBp = DefaultRandomDualChanceBp,
            BattleMonsterCatalog monsters = null)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            if (catalog.schemaVersion != 2 || catalog.skills == null || catalog.effects == null || catalog.enhancements == null)
                throw new ArgumentException("Battle skill catalog is incomplete.", nameof(catalog));
            if (randomDualChanceBp < 0 || randomDualChanceBp > Basis)
                throw new ArgumentOutOfRangeException(nameof(randomDualChanceBp));
            this.enhancementRank = enhancementRank ?? ((_, _) => 0);
            this.randomDualChanceBp = randomDualChanceBp;
            this.monsters = monsters;
            var effectGroups = catalog.effects.ToLookup(row => row.skillId, StringComparer.Ordinal);
            var rankGroups = catalog.enhancements.ToLookup(row => row.skillId, StringComparer.Ordinal);
            skills = catalog.skills.ToDictionary(row => row.id,
                row => new Program(row, effectGroups[row.id], rankGroups[row.id]), StringComparer.Ordinal);
            if (catalog.effects.Any(row => !skills.ContainsKey(row.skillId)))
                throw new ArgumentException("A skill effect refers to an unknown skill.", nameof(catalog));
            if(monsters!=null)
            {
                var monsterEffects=monsters.Effects.ToLookup(row=>row.skillId,StringComparer.Ordinal);
                foreach(var row in monsters.Skills)
                {
                    if(skills.ContainsKey(row.id))throw new ArgumentException("Hero and monster skill identities overlap.",nameof(monsters));
                    skills.Add(row.id,new Program(row,monsterEffects[row.id],Array.Empty<BattleCatalogData.EnhancementRow>()));
                }
            }
            if (includePreviewSlime)
            {
                var slime = CreatePreviewSlimeSkill();
                skills.Add(slime.id, new Program(slime, new[]
                {
                    new BattleCatalogData.EffectRow { order = 1, phase = "impact", operation = "damage", recipient = "targets", status = "none", chanceBp = Basis }
                }, Array.Empty<BattleCatalogData.EnhancementRow>()));
            }
        }

        public bool TryResolve(BattleActionContext context, BattleSkillCommand command, BattleRandom random,
            out BattleActionResolution resolution)
        {
            resolution = null;
            var work = new Execution(this, context.Snapshot, random);
            var actor = work.Get(command.ActorId);
            if (actor == null || !skills.TryGetValue(command.SkillId, out var program) ||
                !CanUseSkill(context.Snapshot, actor.Source, program.Row, command.UseSoulBurn, ModifiersFor(actor, program).ResourceCost))
                return false;

            var selected = work.Get(command.TargetId);
            string targetRule = BattleTargeting.PrimaryRule(program.Row, actor.Source, command.UseSoulBurn);
            if (!BattleTargeting.CanSelect(context.Snapshot, actor.Source, targetRule, command.TargetId)) return false;
            var modifiers = ModifiersFor(actor, program);
            int cooldown = EffectiveMaximumCooldown(actor, program, modifiers);
            if (command.UseSoulBurn)
            {
                work.Changes.Add(BattleChange.Soul(actor.Id, actor.Side, -program.Row.soulBurnCost));
                if (program.Row.soulBurnKind == "reduce_cooldown")
                    cooldown = Math.Max(0, cooldown - program.Row.soulBurnTurns);
            }
            if (cooldown > 0)
                work.ChangeCooldown(actor, actor, program.Row.id, cooldown);
            actor.Readiness = 0;
            string presentationId = work.Cast(actor, program, selected, command.UseSoulBurn, BattleActionOrigin.Primary);
            if (command.UseSoulBurn && actor.Alive)
            {
                if (program.Row.soulBurnKind == "extra_turn") work.Changes.Add(BattleChange.ExtraTurn(actor.Id));
                if (program.Row.soulBurnKind == "refill_resource")
                    work.ChangeResource(actor, actor, actor.Source.Resource?.Maximum ?? 0);
            }
            work.ResolveDetonations();
            int soulGain = program.Row.soulGain + modifiers.SoulGain;
            if (soulGain > 0)
                work.Changes.Add(BattleChange.Soul(actor.Id, actor.Side, soulGain));
            work.FlushRevivals();
            resolution = new BattleActionResolution(work.Changes, presentationId);
            return true;
        }

        internal static BattleCatalogData.SkillRow CreatePreviewSlimeSkill() => new BattleCatalogData.SkillRow
        {
            id = BattlePreviewFactory.SlimeSkillId, heroId = "preview.slime", slot = 1,
            target = "one_enemy", soulBurnKind = "none", attackRateBp = 10000, powerBp = 10000
        };

        public static bool IsSkillVisibleInForm(BattleUnitSnapshot actor, string skillId) =>
            skillId != "c1067.s3" || actor.GetStatus(BattleStatusKind.Idol) == null;

        private static int EffectiveMaximumCooldown(Unit unit, Program program, Modifiers modifiers) =>
            Math.Max(0, program.Row.cooldownTurns - modifiers.CooldownTurns - (unit.Source.Awakenings >= 3
                ? program.Effects.Where(effect => effect.operation == "awakened_cooldown_reduction").Sum(effect => effect.value) : 0));

        internal static bool CanUseSkill(BattleSnapshot snapshot, BattleUnitSnapshot actor,
            BattleCatalogData.SkillRow skill, bool useSoulBurn, int resourceDiscount = 0) =>
            actor.IsAlive && !skill.hidden && skill.target != "passive" && actor.GetCooldown(skill.id) == 0 &&
            IsSkillVisibleInForm(actor, skill.id) &&
            (skill.slot == 1 && !useSoulBurn || BattleTargeting.ActiveProvoker(snapshot, actor) == null) &&
            (skill.slot <= 1 || actor.GetStatus(BattleStatusKind.Silence) == null) &&
            (skill.target != "one_other_ally" || snapshot.Units.Any(unit => unit.IsAlive &&
                unit.Slot.Side == actor.Slot.Side && unit.InstanceId != actor.InstanceId)) &&
            (actor.Resource?.Amount ?? 0) >= Math.Max(0, skill.resourceCost - resourceDiscount) &&
            (!useSoulBurn || skill.soulBurnCost > 0 && snapshot.GetSoul(actor.Slot.Side) >= skill.soulBurnCost);

        /// <summary>按战斗规则判断状态是否为减益，供结算与被阻止效果的表现共同使用。</summary>
        public static bool IsHarmful(BattleStatusKind kind) =>
            IsImmobilizing(kind) || kind == BattleStatusKind.Curse || kind == BattleStatusKind.MagicNail || kind == BattleStatusKind.SpeedDown ||
            kind == BattleStatusKind.AttackDown || kind == BattleStatusKind.DefenseDown ||
            kind == BattleStatusKind.Restrict || kind == BattleStatusKind.Bind || kind == BattleStatusKind.Frostbite || kind == BattleStatusKind.Rupture ||
            kind == BattleStatusKind.VampiricTouch || kind == BattleStatusKind.Bomb || kind == BattleStatusKind.Venom || kind == BattleStatusKind.Poison || kind == BattleStatusKind.Burn || kind == BattleStatusKind.Bleed ||
            kind == BattleStatusKind.HitChanceDown || kind == BattleStatusKind.Unbuffable || kind == BattleStatusKind.Unhealable || kind == BattleStatusKind.Silence || kind == BattleStatusKind.Provoke || kind == BattleStatusKind.Targeted || kind == BattleStatusKind.Laceration ||
            kind == BattleStatusKind.Fear || kind == BattleStatusKind.RedirectedProvoke || kind == BattleStatusKind.Seal;

        private Modifiers ModifiersFor(Unit actor, Program program)
        {
            var inherited = program.Row.hidden ? program.Effects.SingleOrDefault(effect => effect.operation == "inherit_skill_ranks") : null;
            if (inherited != null) program = skills[program.Row.heroId + ".s" + inherited.value];
            if (program.Row.hidden && program.Effects.Any(effect => effect.operation == "inherit_basic_skill_ranks"))
                program = skills[program.Row.heroId + ".s1"];
            return ModifiersFor(actor.Id, program);
        }

        private Modifiers ModifiersFor(string actorId, Program program)
        {
            int rank = enhancementRank(actorId, program.Row.id);
            if (rank < 0 || rank >= program.Modifiers.Length)
                throw new ArgumentOutOfRangeException(nameof(rank), "Skill enhancement is outside the loaded program.");
            return program.Modifiers[rank];
        }

        private sealed class Program
        {
            public readonly BattleCatalogData.SkillRow Row;
            public readonly BattleCatalogData.EffectRow[] Effects;
            public readonly Modifiers[] Modifiers;
            public readonly BattleCatalogData.EffectRow AllyAttackTrigger;
            public readonly BattleCatalogData.EffectRow[] CriticalEffects;
            public readonly BattleCatalogData.EffectRow[] AllySkillEffects;
            public readonly BattleCatalogData.EffectRow[] WeightedAttacks;
            public readonly bool RespondsToPoison;
            public readonly bool TracksHealthLoss;
            public readonly bool ReplacesBasicCounter;
            public readonly BattleCatalogData.EffectRow AllyDamagedTrigger;
            public readonly BattleCatalogData.EffectRow[] CriticalBuffOptions;

            public Program(BattleCatalogData.SkillRow row, IEnumerable<BattleCatalogData.EffectRow> effects,
                IEnumerable<BattleCatalogData.EnhancementRow> ranks)
            {
                Row = row.Copy();
                Effects = effects.OrderBy(item => item.order).Select(item => item.Copy()).ToArray();
                WeightedAttacks = Effects.Where(e => e.operation == "weighted_attack" ||
                    e.operation == "weighted_variant" || e.operation == "weighted_critical_variant").ToArray();
                RespondsToPoison = Effects.Any(e => e.phase == "after_enemy_skill" && e.condition == "ally_poisoned");
                ReplacesBasicCounter = Effects.Any(effect => effect.phase == "counter_basic");
                TracksHealthLoss = Effects.Any(effect => effect.operation == "lifesteal" ||
                    effect.operation == "team_lifesteal" || effect.operation == "lowest_health_ally_lifesteal" || effect.operation == "injury");
                if ((row.target != "passive" && Effects.Length == 0) || Effects.Length > 64)
                    throw new ArgumentException($"Skill '{row.id}' has an invalid number of effects.");
                for (int i = 0; i < Effects.Length; i++)
                {
                    var effect = Effects[i];
                    if (effect.order != i + 1 || effect.chanceBp < 1 || effect.chanceBp > Basis)
                        throw new ArgumentException($"Skill '{row.id}' has an invalid effect sequence.");
                }
                AllyAttackTrigger = Effects.SingleOrDefault(effect =>
                    effect.phase == "after_ally_attack" && effect.operation == "trigger");
                AllyDamagedTrigger = Effects.SingleOrDefault(effect =>
                    effect.phase == "after_ally_damaged" && effect.operation == "trigger");
                if (AllyAttackTrigger == null && Effects.Any(effect => effect.phase == "after_ally_attack"))
                    throw new ArgumentException($"Passive attack '{row.id}' has no trigger.");
                AllySkillEffects = Effects.Where(effect => effect.phase == "after_ally_skill").ToArray();
                CriticalEffects = Effects.Where(effect => effect.phase == "after_caster_critical" &&
                    effect.operation != "random_buff_option").ToArray();
                CriticalBuffOptions = Effects.Where(effect => effect.phase == "after_caster_critical" &&
                    effect.operation == "random_buff_option").ToArray();
                if (CriticalEffects.Count(effect => effect.operation == "random_buff") != (CriticalBuffOptions.Length > 0 ? 1 : 0))
                    throw new ArgumentException($"Passive '{row.id}' has inconsistent random buff options.");
                var rankRows = ranks.OrderBy(item => item.step).ToArray();
                Modifiers = new Modifiers[rankRows.Length + 1];
                for (int i = 0; i < rankRows.Length; i++)
                {
                    var step = rankRows[i];
                    if (step.step != i + 1) throw new ArgumentException($"Skill '{row.id}' has a missing enhancement.");
                    var current = Modifiers[i];
                    switch (step.kind)
                    {
                        case "damage_bp": current.DamageBp += step.value; break;
                        case "healing_bp": current.HealingBp += step.value; break;
                        case "effect_chance_bp": current.ChanceBp += step.value; break;
                        case "debuff_chance_bp": current.DebuffChanceBp += step.value; break;
                        case "cooldown_turns": current.CooldownTurns += step.value; break;
                        case "readiness_bp": current.ReadinessBp += step.value; break;
                        case "soul_gain": current.SoulGain += step.value; break;
                        case "counter_chance_bp": current.CounterChanceBp += step.value; break;
                        case "barrier_bp": current.BarrierBp += step.value; break;
                        case "passive_stat_bp": current.PassiveStatBp += step.value; break;
                        case "healing_and_readiness_bp": current.HealingBp += step.value; current.ReadinessBp += step.value; break;
                        case "barrier_multiplier_bp": current.BarrierMultiplierBp += step.value; break;
                        case "damage_limit_reduction_bp": current.DamageLimitReductionBp += step.value; break;
                        case "resource_gain": current.ResourceGain += step.value; break;
                        case "resource_cost": current.ResourceCost += step.value; break;
                        default: throw new ArgumentException($"Unsupported enhancement '{step.kind}'.");
                    }
                    Modifiers[i + 1] = current;
                }
            }
        }

        private struct Modifiers
        {
            public int DamageBp, HealingBp, ChanceBp, CooldownTurns, ReadinessBp, SoulGain, CounterChanceBp, BarrierBp, ResourceCost, ResourceGain;
            public int BarrierMultiplierBp, DamageLimitReductionBp, PassiveStatBp, DebuffChanceBp, GrantedDurationBonus;
        }

        private static int ResourceCost(BattleCatalogData.SkillRow skill, Modifiers modifiers) =>
            Math.Max(0, skill.resourceCost - modifiers.ResourceCost);

        private struct PassiveBonuses
        {
            public int HighHealthAttack, LowHealthDefense, PassiveCriticalChance, PassiveCriticalResistance;
            public int FixedAttackBonus, FixedEffectResistance, NativeDualChance, DebuffedAttackBonus, DebuffedSpeedBonus;
            public int EnemyEvasionReduction, PassiveEvasion, HighHealthEvasion, AllyEvasion, MissingHealthStats, PassivePenetration;
            public bool BlocksEnemyRevives, BlocksAllRevives, NormalHitsOnly;
            public int PassiveHitChance;
        }

        private sealed partial class Unit
        {
            public readonly BattleUnitSnapshot Source;
            public readonly List<BattleStatusSnapshot> Statuses;
            // Build once per command. A seal or cleanse can change the effective values mid-attack.
            public PassiveBonuses Innate;
            public PassiveBonuses Bonuses => Has(BattleStatusKind.Seal) ? default : Innate;
            private decimal LostHealthStats => (decimal)Bonuses.MissingHealthStats * (MaximumHealth - Health) / MaximumHealth;
            public int Health;
            public int PermanentHealth;
            public bool Extinct;
            public bool LethalProtectionConsumed;
            public int InjuryAmount;
            public readonly HashSet<string> TriggeredTurnEffects;
            public int ResourceAmount;
            public int Readiness;
            public readonly Dictionary<ArtifactCounter, int> ArtifactCounters;
            public readonly bool IsOffTurn;
            public readonly Dictionary<string, int> Cooldowns;
            public readonly HashSet<string> TriggeredPassives = new HashSet<string>(StringComparer.Ordinal);

            public Unit(BattleUnitSnapshot source, string activeActorId)
            {
                Source = source;
                MightReady = source.MightReady;
                IsOffTurn = activeActorId != null && activeActorId != source.InstanceId;
                if (source.Artifact != null)
                    ArtifactCounters = source.ArtifactCounters?.ToDictionary(item => item.Key, item => item.Value) ??
                        new Dictionary<ArtifactCounter, int>();
                Health = source.CurrentHealth;
                PermanentHealth = source.Stats.MaxHealth;
                Extinct = source.IsExtinct;
                LethalProtectionConsumed = source.LethalProtectionConsumed;
                InjuryAmount = source.InjuryAmount;
                TriggeredTurnEffects = new HashSet<string>(source.TriggeredTurnEffects, StringComparer.Ordinal);
                ResourceAmount = source.Resource?.Amount ?? 0;
                Readiness = source.ReadinessBp;
                Cooldowns = source.Cooldowns.ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);
                Statuses = source.Statuses.ToList();
            }

            public int SetCount(string id) => Source.SetCount(id);
            public bool MightReady;
            public string Id => Source.InstanceId;
            public BattleSide Side => Source.Slot.Side;
            public bool Alive => Health > 0;
            public string ArtifactEffect => Source.Artifact?.Effect;
            public int ArtifactSecondary => Source.Artifact?.SecondaryEffectAt(Source.ArtifactLevel) ?? 0;
            public int ArtifactValue => Source.Artifact?.EffectAt(Source.ArtifactLevel) ?? 0;
            public int Counter(ArtifactCounter key) => ArtifactCounters?.GetValueOrDefault(key) ?? 0;
            private int ArtifactAttack => TeamAttack + (ArtifactEffect switch
            {
                "low_health_attack_speed" when 2L * Health <= MaximumHealth => ArtifactValue,
                "high_health_attack" when 2L * Health >= MaximumHealth => ArtifactValue,
                "el_fist" => 1000 + BattleArtifactStats.MissingHealthBonus(ArtifactValue, Health, MaximumHealth),
                "turn_start_attack_crit_stack" => ArtifactValue * Counter(ArtifactCounter.Stack),
                "off_turn_attack_dual" when IsOffTurn => 3000,
                "sigurd" => ArtifactValue,
                "turn_end_extra_turn" => 1000,
                "stat_attack" => ArtifactValue,
                "wind_rider" => ArtifactValue + (Counter(ArtifactCounter.Stack) == 2 ? ArtifactSecondary : 0),
                "noctis" => ArtifactValue + ArtifactSecondary * Counter(ArtifactCounter.Stack),
                string effect when effect == "violet_talisman" || effect == "desert" || effect == "border_coin" => ArtifactValue * Counter(ArtifactCounter.Stack),
                _ => 0
            });
            public int MaximumHealth => BattleFrenzyMath.MaximumHealth(PermanentHealth, InjuryAmount, Source.Frenzy);
            public decimal AttackWithAura(int auraBp) => BattleFrenzyMath.Attack(Source.Stats.Attack * Math.Max(0m, 1m +
                (Math.Max(Strength(BattleStatusKind.AttackUp), Strength(BattleStatusKind.GreaterAttackUp)) +
                    Strength(BattleStatusKind.Rage) + Strength(BattleStatusKind.Vigor) + Strength(BattleStatusKind.AttackGrowth) + Strength(BattleStatusKind.AttackMomentum) +
                    Strength(BattleStatusKind.CriticalCharge) + Strength(BattleStatusKind.DeathGrowth) +
                    Bonuses.FixedAttackBonus + auraBp + (Statuses.Any(status => IsHarmful(status.Kind)) ? Bonuses.DebuffedAttackBonus : 0) + (2L * Health >= MaximumHealth ? Bonuses.HighHealthAttack : 0) + LostHealthStats + ArtifactAttack - (decimal)Strength(BattleStatusKind.AttackDown)) / Basis) + Source.OpeningAttackBonus, Source.Frenzy);
            public int CriticalChance => ArtifactCrit + Source.Stats.CritChanceBp + Bonuses.PassiveCriticalChance + Strength(BattleStatusKind.CriticalChanceUp) + Strength(BattleStatusKind.Perception) +
                (ArtifactEffect == "critical_chance" ? ArtifactValue :
                    ArtifactEffect == "turn_start_attack_crit_stack" ? ArtifactValue * Counter(ArtifactCounter.Stack) : 0);
            public decimal DefenseWithAura(int auraBp) => ScaleStat(Source.Stats.Defense, BattleStatusKind.DefenseUp, BattleStatusKind.DefenseDown,
                ArtifactDefense + auraBp + (int)LostHealthStats + Strength(BattleStatusKind.DeathGrowth) + Strength(BattleStatusKind.DefenseGrowth) + Strength(BattleStatusKind.Indomitable) + Strength(BattleStatusKind.Vigor) + (2L * Health < MaximumHealth ? Bonuses.LowHealthDefense : 0) +
                (ArtifactEffect == "high_health_defense" && 2L * Health >= MaximumHealth ? ArtifactValue : 0));
            public int EffectResistance => ArtifactResistance + Source.Stats.EffectResistanceBp + Strength(BattleStatusKind.EffectResistanceUp) + Bonuses.FixedEffectResistance + Strength(BattleStatusKind.Indomitable) + Strength(BattleStatusKind.SpiritBlessing);
            public int Effectiveness => BattleFrenzyMath.Effectiveness(ArtifactAccuracy + Source.Stats.EffectivenessBp + Strength(BattleStatusKind.EffectivenessUp) +
                Strength(BattleStatusKind.BloodAura), Source.Frenzy);
            public int CriticalDamage => Math.Min(35000, ArtifactCritDamage + Source.Stats.CritDamageBp + Strength(BattleStatusKind.CriticalDamageUp) + Strength(BattleStatusKind.Perception));
            public decimal Speed => Source.Stats.Speed * Math.Max(0m, 1m +
                (Math.Max(Strength(BattleStatusKind.SpeedUp), Strength(BattleStatusKind.GreaterSpeedUp)) -
                    (decimal)Strength(BattleStatusKind.SpeedDown) + Strength(BattleStatusKind.Rage) + Strength(BattleStatusKind.BloodAura) +
                    Strength(BattleStatusKind.SpeedMomentum) + LostHealthStats + (Statuses.Any(status => IsHarmful(status.Kind)) ? Bonuses.DebuffedSpeedBonus : 0) +
                    EquipmentSets.RevengeBonus(SetCount("revenge") > 0, Health, MaximumHealth) +
                    BattleArtifactStats.SpeedBonus(Source.Artifact, Source.ArtifactLevel, Health, MaximumHealth,
                        Counter(ArtifactCounter.Stack))) / Basis);
            public bool HasSpeedBuff => Has(BattleStatusKind.SpeedUp) || Has(BattleStatusKind.GreaterSpeedUp);
            public BattleStatusSnapshot Status(BattleStatusKind kind) => Statuses.FirstOrDefault(item => item.Kind == kind);
            public bool Has(BattleStatusKind kind) => Status(kind) != null;
            public int Strength(BattleStatusKind kind) => Status(kind)?.Strength ?? 0;
            private decimal ScaleStat(int value, BattleStatusKind up, BattleStatusKind down, int bonusBp = 0) =>
                value * Math.Max(0m, 1m + (Strength(up) + bonusBp - (decimal)Strength(down)) / Basis);
        }

        private sealed partial class Execution
        {
            private readonly BattleSkillResolver owner;
            private readonly Unit[] units;
            private readonly BattleRandom random;
            private readonly string activeActorId;
            private readonly BattleMode mode;
            private readonly bool legacyLifesteal;
            private readonly bool independentAdditionalDamage;
            private readonly uint currentRulesVersion;
            private readonly bool releaseProvokeOnDefeat;
            private readonly bool immediateRevival;
            private List<(Unit Target, Action Restore)> pendingRevivals;
            private ulong nextStatusId;
            internal readonly List<BattleChange> Changes = new List<BattleChange>();

            /// <summary>按战斗快照保留本局规则版本，构建此次技能结算所需的单位和被动状态。</summary>
            /// <param name="owner">BattleSkillResolver，技能及强化配置的解析器。</param>
            /// <param name="snapshot">BattleSnapshot，结算前的对局状态与规则版本。</param>
            /// <param name="random">BattleRandom，本次结算的确定性随机源。</param>
            /// <returns>构造函数，无返回值，初始化 Execution 对象。</returns>
            public Execution(BattleSkillResolver owner, BattleSnapshot snapshot, BattleRandom random)
            {
                this.owner = owner;
                this.random = random;
                mode = snapshot.Mode;
                currentRulesVersion = snapshot.RulesVersion;
                legacyLifesteal = snapshot.RulesVersion == 39;
                independentAdditionalDamage = snapshot.RulesVersion > BattlePreviewFactory.SharedDamageLimitRulesVersion;
                releaseProvokeOnDefeat = snapshot.RulesVersion > BattlePreviewFactory.RetainedProvokeRulesVersion;
                immediateRevival = snapshot.RulesVersion == 39 || snapshot.RulesVersion == 40;
                nextStatusId = snapshot.LastEventSequence;
                activeActorId = snapshot.CurrentActorId;
                units = snapshot.Units.Select(unit => new Unit(unit, activeActorId)).ToArray();
                foreach (var unit in units)
                {
                    unit.Roster = units;
                    InitializePassiveStats(unit);
                }
            }

            public Unit Get(string id) => units.FirstOrDefault(unit => unit.Id == id);

            private Unit[] ChooseTargets(string rule, Unit actor, Unit selected)
            {
                if (rule == "all_enemies" || rule == "passive") return units.Where(unit => unit.Alive && unit.Side != actor.Side).ToArray();
                if (rule == "all_allies") return Allies(actor);
                if (rule == "self") return new[] { actor };
                if (rule == "one_enemy" || rule == "one_ally" || rule == "one_other_ally" || rule == "one_ally_including_dead")
                    return new[] { selected };
                if (rule != "two_enemies") throw new InvalidOperationException($"Unknown targeting rule '{rule}'.");
                var other = units.Where(unit => unit.Alive && unit.Side != actor.Side && unit != selected).ToArray();
                return other.Length == 0 ? new[] { selected } : new[] { selected, Choose(other) };
            }

            /// <summary>按技能阶段和各目标的命中结果结算本次行动，并处理由此触发的后续行动。</summary>
            /// <param name="actor">Unit，施法者。</param>
            /// <param name="program">Program，技能配置及有序效果列表。</param>
            /// <param name="selected">Unit，指定目标，无需指定时可为空。</param>
            /// <param name="soulBurn">bool，本次施法是否使用灵魂燃烧。</param>
            /// <param name="origin">BattleActionOrigin，主动行动、反击、夹攻或额外攻击等行动来源。</param>
            /// <param name="triggerPhase">string，限定触发阶段，未限定时为空。</param>
            /// <param name="repeatStage">int，重复施放的阶段序号，首次为零。</param>
            /// <param name="triggeringStatus">BattleStatusKind?，触发本次行动的状态，非状态触发时为空。</param>
            /// <returns>string，本次行动对应的技能表现标识。</returns>
            public string Cast(Unit actor, Program program, Unit selected, bool soulBurn, BattleActionOrigin origin,
                string triggerPhase = null, int repeatStage = 0, BattleStatusKind? triggeringStatus = null)
            {
                var skill = program.Row;
                var modifiers = owner.ModifiersFor(actor, program);
                int resourceCost = ResourceCost(skill, modifiers);
                if (!actor.Alive || actor.ResourceAmount < resourceCost) return skill.presentationId;
                if (origin != BattleActionOrigin.Primary && (!CanReact(actor) || !CanActivateOffTurn(actor)))
                    return skill.presentationId;
                // A nested cast begins a new attack before it samples any effective stats.
                FlushDeathGrowth();
                FlushReceivedDefense();
                FlushCasterAttackPassives();
                bool buffed = HasBuff(actor);
                bool exclusiveDual = false;
                bool speedBuffed = actor.HasSpeedBuff;
                bool speedVariant = speedBuffed && !string.IsNullOrEmpty(skill.speedUpPresentationId);
                string presentationId = speedVariant ? skill.speedUpPresentationId : skill.presentationId;
                if (!string.IsNullOrEmpty(skill.alternatePresentationId) &&
                    Enum.TryParse<BattleStatusKind>(skill.alternatePresentationStatus, out var variantStatus) && actor.Has(variantStatus))
                    presentationId = skill.alternatePresentationId;
                if (origin == BattleActionOrigin.Counter && !string.IsNullOrEmpty(skill.counterPresentationId))
                    presentationId = skill.counterPresentationId;
                if (soulBurn && !string.IsNullOrEmpty(skill.burnPresentationId)) presentationId = skill.burnPresentationId;
                var weightedAttack = ChooseWeightedAttack(program, soulBurn);
                if (weightedAttack != null)
                    presentationId = weightedAttack.turns switch { 1 => skill.presentationId, 2 => skill.alternatePresentationId, _ => skill.burnPresentationId };
                bool nonDualBuffed = buffed && origin != BattleActionOrigin.DualAttack;
                bool fullResource = actor.Source.Resource != null && actor.ResourceAmount == actor.Source.Resource.Maximum;
                int healthLostBeforeCast = actor.MaximumHealth - actor.Health;
                var variant = program.Effects.FirstOrDefault(effect => effect.operation == "presentation_from_slot" &&
                    ConditionMet(effect, actor, actor, false, fullResource: fullResource, nonDualBuffed: nonDualBuffed, soulBurn: soulBurn));
                if (variant != null) presentationId = FindProgram(actor, variant.value).Row.presentationId;
                string targeting = soulBurn && skill.soulBurnKind == "all_enemies" ? "all_enemies" :
                    soulBurn && skill.soulBurnKind == "all_allies" ? "all_allies" : skill.target;
                if (actor.IsOffTurn && SkillModifier(program, "off_turn_single", actor, actor, false) > 0)
                    targeting = "one_enemy";
                if (program.Effects.Any(e => e.operation == "aoe_if_status" && actor.Has(ParseStatus(e.status)))) targeting = "all_enemies";
                if ((skill.aoeWhenBuffed && origin != BattleActionOrigin.DualAttack && buffed) ||
                    (skill.aoeOutsideTurn && (origin == BattleActionOrigin.Counter || origin == BattleActionOrigin.DualAttack)))
                    targeting = "all_enemies";
                if (SkillModifier(program, "second_target_if_third_cooling", actor, actor, false) > 0 &&
                    actor.Cooldowns.GetValueOrDefault(FindProgram(actor, 3).Row.id) > 0) targeting = "two_enemies";
                if (triggerPhase == "critical_counter") targeting = "one_enemy";
                var targets = triggerPhase == "after_ally_damaged" ? new[] { selected } : ChooseTargets(targeting, actor, selected);
                bool allTargetAttack = targeting == "all_enemies" || targeting == "passive";
                bool multiTargetAttack = allTargetAttack || targeting == "two_enemies";
                // Each attack has its own death notifications, including nested reactions.
                var previousDeathGrowth = pendingDeathGrowth;
                var previousAllyDefeats = pendingAllyDefeats;
                pendingAllyDefeats = null;
                var previousReceivedDefense = pendingReceivedDefense;
                var previousCasterAttack = pendingCasterAttack;
                var previousArtifactHolders = announcedArtifactHolders;
                announcedArtifactHolders = null;
                var previousCastFacts = castFacts;
                var previousAttackAuras = currentAttackAuras;
                // 血玫瑰涵盖本次单攻的技能效果和神器效果，反击、夹攻等嵌套行动各用自己的命中。
                var previousRose = bloodyRoseAttacker;
                bloodyRoseAttacker = actor.ArtifactEffect == "bloody_rose" && targeting == "one_enemy" &&
                    program.Effects.Any(e => e.operation == "damage") ? actor : null;
                castFacts = CaptureCastFacts();
                currentAttackAuras = null;
                pendingCasterAttack = null;
                pendingDeathGrowth = new List<PendingDeathGrowth>();
                pendingReceivedDefense = new Dictionary<Unit, BattleHitKind>();
                try
                {
                var attacked = new HashSet<string>(StringComparer.Ordinal);
                HashSet<string> readinessDrained = null;
                var highestDefense = skill.highestDefensePenetrationBp.HasValue
                    ? targets.OrderByDescending(EffectiveDefense).FirstOrDefault()
                    : null;
                var healthPenetration = SkillModifier(program, "highest_health_penetration", actor, actor, multiTargetAttack);
                var highestHealth = healthPenetration > 0 ? targets.OrderByDescending(target => target.MaximumHealth).FirstOrDefault() : null;
                var hit = new Dictionary<string, BattleHitKind>(StringComparer.Ordinal);
                int firstChange = Changes.Count;
                int dispelsBeforeCast = successfulDispels.GetValueOrDefault(actor.Id);
                BattleCatalogData.EffectRow durationBonus = null;
                var limitedDamage = new Dictionary<string, int>(StringComparer.Ordinal);
                AttackAuras attackAuras = null;
                var nullifiedTargets = new HashSet<string>(StringComparer.Ordinal);
                if (origin != BattleActionOrigin.Primary)
                    Changes.Add(BattleChange.Action(actor.Id, selected?.Id, skill.id, origin, presentationId, triggeringStatus));
                ChangeResource(actor, actor, -resourceCost);
                int resourceGain = (origin != BattleActionOrigin.DualAttack && buffed && skill.resourceGainWhenBuffed > 0
                    ? skill.resourceGainWhenBuffed : skill.resourceGain) + modifiers.ResourceGain;
                if (origin == BattleActionOrigin.ExtraAttack && program.Effects.Any(row => row.operation == "no_extra_resource_gain"))
                    resourceGain = 0;
                // Flat skill gains occur on cast. Conditional gains such as
                // taking damage or evading remain on their own effect events.
                ChangeResource(actor, actor, resourceGain);

                HashSet<string> criticallyHit = null;
                bool attackCritical = false;
                pendingCasterAttack = new PendingCasterAttack(actor, attacked, hit, origin, () => attackCritical,
                    targeting == "one_enemy" ? targets.FirstOrDefault() : null);
                bool injurySet = mode == BattleMode.Pvp && actor.SetCount("injury") > 0;
                int lifesteal = actor.SetCount("lifesteal") * 2000;
                bool tracksHealthLoss = injurySet || lifesteal > 0 || program.TracksHealthLoss || actor.ArtifactEffect == "sigurd" || actor.ArtifactEffect == "attack_low_ally_heal" || OutgoingHealing(actor) > 0 || targets.Any(t => t.ArtifactEffect == "water_origin");
                Dictionary<string, int> damageDealt = null;
                decimal lifestealBasis = 0;
                bool defeatedTarget = false;
                var defeated = new HashSet<string>(StringComparer.Ordinal);
                Dictionary<Unit, int> pendingRuptures = null;
                int attackRateOverride = SkillModifier(program, "attack_rate_override", actor, actor, multiTargetAttack,
                    fullResource: fullResource, nonDualBuffed: nonDualBuffed, soulBurn: soulBurn);
                if (origin == BattleActionOrigin.ExtraAttack)
                    attackRateOverride = Math.Max(attackRateOverride, SkillModifier(program, "triggered_attack_rate_override", actor, actor, multiTargetAttack));
                if (weightedAttack != null) attackRateOverride = weightedAttack.value;
                if (repeatStage > 0)
                    attackRateOverride = program.Effects.Single(e => e.operation == "repeat_on_kill" && e.turns == repeatStage).value;
                int missingTargetsBonus = Math.Max(0, 4 - targets.Length) *
                    SkillModifier(program, "damage_bonus_per_missing_target", actor, actor, multiTargetAttack);
                foreach (var effect in program.Effects)
                {
                    if ((triggerPhase != null && effect.phase != triggerPhase) ||
                        (triggerPhase == null && effect.phase != "impact" && effect.phase != "after_hit" &&
                            effect.phase != "after_attack" && effect.phase != "before_attack")) continue;
                    if (pendingRuptures != null && (effect.phase == "after_hit" || effect.phase == "after_attack"))
                        ResolveRuptures();
                    switch (effect.operation)
                    {
                        case "granted_duration_bonus":
                            // The roll belongs to the cast; all recipients get the same duration.
                            if (Roll(random, effect.chanceBp)) durationBonus = effect;
                            continue;
                        case "trigger_if_selected_buffed":
                            if (selected?.Alive == true && HasBuff(selected) &&
                                ConditionMet(effect, actor, actor, multiTargetAttack) &&
                                Roll(random, Math.Min(Basis, effect.chanceBp + modifiers.ChanceBp)))
                                TriggerSkill(actor, effect, selected);
                            continue;
                        case "trigger_on_kill_random":
                            if (defeatedTarget && ConditionMet(effect, actor, actor, multiTargetAttack))
                            {
                                var remaining = units.Where(unit => unit.Alive && unit.Side != actor.Side).ToArray();
                                if (remaining.Length > 0) TriggerSkill(actor, effect, remaining.Length == 1 ? remaining[0] : Choose(remaining));
                            }
                            continue;
                        case "trigger_if_dispelled":
                            if (successfulDispels.GetValueOrDefault(actor.Id) > dispelsBeforeCast)
                                TriggerSkill(actor, effect, selected);
                            continue;
                        case "revive_all_on_kill":
                            if (defeatedTarget) ReviveFallenTeam(actor, effect);
                            continue;
                        case "readiness_if_dispelled":
                            if (successfulDispels.GetValueOrDefault(actor.Id) > dispelsBeforeCast)
                                foreach (var recipient in Recipients(effect.recipient, actor, targets))
                                    ChangeReadiness(actor, recipient, effect.value + modifiers.ReadinessBp);
                            continue;
                        case "revive_random_ally_on_kill":
                            if (defeatedTarget && actor.Alive && ConditionMet(effect, actor, actor, multiTargetAttack))
                                ReviveRandomAlly(actor, effect);
                            continue;
                        case "resource_gain_on_cast":
                        case "trigger":
                        case "awakened_cooldown_reduction":
                        case "cooldown_immune":
                        case "full_resource_damage_bonus":
                        case "normal_hit_only":
                        case "forced_miss":
                        case "suppress_dual":
                        case "romantic_cancel":
                        case "guaranteed_critical":
                        case "ignore_damage_share":
                        case "random_dual_attack_if_third_cooling":
                        case "missing_health_base_per_100000":
                        case "resource_nullifier":
                        case "ready_evasion_counter":
                        case "ready_evasion":
                        case "share_when_ready":
                        case "penetration_per_debuff":
                        case "extra_attack_effect_chance":
                        case "no_extra_resource_gain":
                        case "spend_full_trigger":
                        case "presentation_from_slot":
                        case "attack_rate_override":
                        case "weighted_attack":
                        case "weighted_variant":
                        case "weighted_critical_variant":
                        case "aoe_if_status":
                        case "damage_bonus_per_status":
                        case "triggered_attack_rate_override":
                        case "ignore_resistance_on_critical":
                        case "ignore_resistance":
                        case "target_health_rate_bonus":
                        case "target_missing_health_damage_bonus":
                        case "extinction":
                        case "caster_missing_health_damage_bonus":
                        case "readiness_per_health_gap_ppm":
                            if (actor.Alive && selected != null)
                            {
                                long gap = Math.Max(0, selected.MaximumHealth - actor.MaximumHealth);
                                int cap = SkillModifier(program, "max_health_gap_cap", actor, selected, false);
                                // Readiness uses basis points. Round once, after multiplying the source ppm by the entire gap.
                                ChangeReadiness(actor, actor, (int)Math.Min(cap, (gap * effect.value + 50) / 100));
                            }
                            continue;
                        case "max_health_gap_cap":
                        case "damage_per_health_gap":
                        case "damage_bonus_per_missing_target":
                        case "suppress_counter":
                        case "highest_health_penetration":
                        case "power_override":
                        case "targeted_damage_multiplier":
                        case "burn_power_override":
                        case "speed_advantage_penetration":
                        case "hit_chance_bonus":
                        case "second_target_if_third_cooling":
                        case "burn_effect_chance_bonus":
                        case "random_status_option":
                        case "random_status_after_transfer":
                            continue;
                        case "consume_cast_status":
                            if (ConditionMet(effect, actor, actor, multiTargetAttack)) RemoveAttackStatus(actor, ParseStatus(effect.status));
                            continue;
                        case "remove_status":
                            // Charge is spent after this attack has notified all logical critical listeners.
                            continue;
                        case "readiness_per_status_applied":
                            if (ConditionMet(effect, actor, actor, multiTargetAttack))
                            {
                                var kind = ParseStatus(effect.status);
                                int count = Changes.Skip(firstChange).Count(change => change.Kind == BattleFlowEventKind.StatusApplied &&
                                    change.SourceId == actor.Id && change.Status == kind);
                                if (count > 0) ChangeReadiness(actor, actor, count * effect.value);
                            }
                            continue;
                        case "trigger_on_target_half":
                            if (selected?.Alive == true && 2L * selected.Health <= selected.MaximumHealth)
                                TriggerSkill(actor, effect, selected);
                            continue;
                        case "trigger_readiness":
                            if (CanReact(actor) && CanActivateOffTurn(actor) && Roll(random, effect.chanceBp))
                            {
                                var presentation = FindProgram(actor, effect.turns).Row.presentationId;
                                Changes.Add(BattleChange.Action(actor.Id, actor.Id, skill.id, BattleActionOrigin.ExtraAttack, presentation));
                                ChangeReadiness(actor, actor, effect.value);
                            }
                            continue;
                        case "repeat_on_kill":
                            if (effect.turns == repeatStage + 1 && defeatedTarget && CanReact(actor) && CanActivateOffTurn(actor))
                            {
                                var next = units.FirstOrDefault(unit => unit.Alive && unit.Side != actor.Side);
                                if (next != null)
                                {
                                    Cast(actor, program, next, false, BattleActionOrigin.ExtraAttack, repeatStage: effect.turns);
                                    if (skill.soulGain > 0) Changes.Add(BattleChange.Soul(actor.Id, actor.Side, skill.soulGain));
                                }
                            }
                            continue;
                        case "repeat_random_spend":
                            if (origin != BattleActionOrigin.ExtraAttack && actor.ResourceAmount >= effect.value &&
                                CanReact(actor) && CanActivateOffTurn(actor))
                            {
                                var enemies = units.Where(unit => unit.Alive && unit.Side != actor.Side).ToArray();
                                if (enemies.Length != 0)
                                {
                                    ChangeResource(actor, actor, -effect.value);
                                    Cast(actor, program, Choose(enemies), false, BattleActionOrigin.ExtraAttack);
                                    Changes.Add(BattleChange.Soul(actor.Id, actor.Side, skill.soulGain));
                                }
                            }
                            continue;
                        case "off_turn_readiness":
                            if (actor.IsOffTurn) ChangeReadiness(actor, actor, effect.value);
                            continue;
                        case "off_turn_resource":
                            if (actor.IsOffTurn) ChangeResource(actor, actor, effect.value);
                            continue;
                        case "trigger_skill_own_turn":
                            TriggerSkillOnOwnTurn(actor, selected, effect, multiTargetAttack, soulBurn, attackCritical, origin);
                            continue;
                        case "trigger_random_for_each_critical":
                            if (origin != BattleActionOrigin.ExtraAttack && criticallyHit != null && CanReact(actor) && CanActivateOffTurn(actor) &&
                                ConditionMet(effect, actor, actor, multiTargetAttack))
                            {
                                for (int i = 0; i < criticallyHit.Count; i++)
                                {
                                    var enemies = units.Where(unit => unit.Alive && unit.Side != actor.Side).ToArray();
                                    if (enemies.Length == 0 || !actor.Alive) break;
                                    TriggerSkill(actor, effect, enemies.Length == 1 ? enemies[0] : Choose(enemies));
                                }
                            }
                            continue;
                        case "inherit_basic_skill_ranks":
                        case "inherit_skill_ranks":
                            continue;
                        case "transfer_debuff_shared":
                            TransferSharedDebuffs(actor, program, effect, targets, hit, soulBurn, multiTargetAttack);
                            continue;
                        case "apply_status_team_roll":
                            if (ConditionMet(effect, actor, actor, multiTargetAttack) &&
                                Roll(random, Math.Min(Basis, effect.chanceBp + modifiers.ChanceBp)))
                                foreach (var recipient in Recipients(effect.recipient, actor, targets))
                                    ApplyStatus(actor, recipient, ParseStatus(effect.status), effect.turns, effect.value);
                            continue;
                        case "trigger_if_selected_status":
                            if (origin != BattleActionOrigin.ExtraAttack && selected?.Alive == true && selected.Has(ParseStatus(effect.status)))
                                TriggerSkill(actor, effect, selected);
                            continue;
                        case "trigger_on_sealed_basic":
                            if (selected?.Alive == true && selected.Has(BattleStatusKind.Seal) &&
                                !actor.Has(BattleStatusKind.Seal) && CanReact(actor) && CanActivateOffTurn(actor))
                            {
                                ApplyStatus(actor, actor, BattleStatusKind.AttackUp, 1, 5000);
                                TriggerSkill(actor, effect, selected);
                            }
                            continue;
                        case "trigger_same_target":
                            if (selected?.Alive != true || defeatedTarget) continue;
                            goto case "trigger_skill";
                        case "trigger_skill":
                        case "trigger_skill_no_soul":
                            if ((origin == BattleActionOrigin.Primary || origin == BattleActionOrigin.Counter || origin == BattleActionOrigin.DualAttack) &&
                                ConditionMet(effect, actor, selected, multiTargetAttack, soulBurn: soulBurn) &&
                                Roll(random, effect.chanceBp + ChanceBonus(effect, actor, selected)))
                                TriggerSkill(actor, effect, selected);
                            continue;
                        case "cleanse" when effect.recipient == "two_debuffed_allies":
                            if (ConditionMet(effect, actor, actor, multiTargetAttack, soulBurn: soulBurn))
                                CleanseTwoDebuffedAllies(actor, program, effect);
                            continue;
                        case "reduce_third_on_mark":
                            if (selected?.Has(ParseStatus(effect.status)) == true && Roll(random, effect.chanceBp))
                            {
                                string ultimate = FindProgram(actor, 3).Row.id;
                                if (!IsCooldownImmune(ultimate) && actor.Cooldowns.GetValueOrDefault(ultimate) > 0)
                                    ChangeCooldown(actor, actor, ultimate, -effect.value);
                            }
                            continue;
                        case "readiness_if_selected_status":
                            if (selected?.Alive == true && selected.Has(ParseStatus(effect.status)))
                                foreach (var recipient in Recipients(effect.recipient, actor, targets))
                                    ChangeReadiness(actor, recipient, effect.value);
                            continue;
                        case "readiness_per_target_status":
                            if (selected != null) ChangeReadiness(actor, actor, effect.value * Math.Min(effect.turns,
                                selected.Statuses.Count(s => s.Kind == ParseStatus(effect.status))));
                            continue;
                        case "reduce_enemy_soul":
                            if (effect.value > 0 && ConditionMet(effect, actor, selected ?? actor, multiTargetAttack,
                                defeatedTarget: defeatedTarget, soulBurn: soulBurn))
                            {
                                var opposite = actor.Side == BattleSide.Ally ? BattleSide.Enemy : BattleSide.Ally;
                                Changes.Add(BattleChange.Soul(actor.Id, opposite, -effect.value));
                            }
                            continue;
                        case "grant_soul":
                            if (effect.value > 0 && ConditionMet(effect, actor, actor, multiTargetAttack, defeatedTarget: defeatedTarget, soulBurn: soulBurn)) Changes.Add(BattleChange.Soul(actor.Id, actor.Side, effect.value));
                            continue;
                        case "damage_bonus":
                        case "injury_base_damage_bp":
                        case "skill_damage_enhancement_bp":
                        case "target_speed_damage_ppm":
                        case "effectiveness_bonus":
                        case "damage_bonus_per_debuff":
                        case "critical_damage_bonus":
                        case "defense_penetration":
                        case "attack_rate_bonus":
                        case "defense_rate_bonus":
                        case "health_rate_bonus":
                        case "borrow_highest_allied_attack":
                        case "war_god_penetration":
                        case "burn_health_rate_bonus":
                        case "burn_healing_rate_bonus":
                        case "off_turn_single":
                        case "no_elemental_weakness":
                        case "elemental_advantage":
                            continue;
                        case "readiness_per_critical":
                            ChangeReadiness(actor, actor, effect.value * (criticallyHit?.Count ?? 0));
                            continue;
                        case "readiness_per_target":
                            ChangeReadiness(actor, actor, effect.value * targets.Length);
                            continue;
                        case "readiness_against_fire":
                            if (selected?.Source.Element == BattleElement.Fire) ChangeReadiness(actor, actor, effect.value);
                            continue;
                        case "kill_splash":
                        case "attack_splash":
                            if (effect.operation == "kill_splash" ? defeatedTarget :
                                selected != null && hit.TryGetValue(selected.Id, out var primaryHit) && primaryHit != BattleHitKind.Miss)
                                foreach (var other in units.Where(unit => unit.Alive && unit.Side != actor.Side && unit != selected))
                                {
                                    int splash = AdditionalAttackDamage(actor, other, effect.value,
                                        effect.operation == "attack_splash" ? attackAuras : null);
                                    if (effect.operation == "attack_splash" || independentAdditionalDamage)
                                        ProjectAdditionalDamage(actor, other, splash, attackAuras, limitedDamage);
                                    else
                                        ProjectDamage(actor, other, splash, BattleHitKind.None);
                                    if (!other.Alive) defeated.Add(other.Id);
                                }
                            continue;
                        case "lowest_health_ally_lifesteal":
                            if (actor.Alive && damageDealt != null)
                            {
                                var ally = Recipients(effect.recipient, actor, Array.Empty<Unit>()).FirstOrDefault();
                                if (ally != null)
                                    Heal(actor, ally, lifestealBasis, effect.value, modifiers.HealingBp);
                            }
                            continue;
                        case "team_lifesteal":
                            if (damageDealt != null)
                                foreach (var ally in Allies(actor))
                                    Heal(actor, ally, lifestealBasis, effect.value, modifiers.HealingBp);
                            continue;
                        case "lifesteal":
                            if (actor.Alive && damageDealt != null && ConditionMet(effect, actor, actor, multiTargetAttack))
                                Heal(actor, actor, lifestealBasis, effect.value, modifiers.HealingBp);
                            continue;
                        case "debuff_extra_turn":
                            if (origin == BattleActionOrigin.Primary && actor.Alive)
                            {
                                int chance = effect.chanceBp + modifiers.ChanceBp;
                                if (actor.Source.Awakenings >= 3 && actor.Statuses.Any(status => IsHarmful(status.Kind))) chance *= 2;
                                if (Roll(random, Math.Min(Basis, chance))) Changes.Add(BattleChange.ExtraTurn(actor.Id));
                            }
                            continue;
                        case "grant_extra_turn":
                            if (origin == BattleActionOrigin.Primary && actor.Alive &&
                                ConditionMet(effect, actor, actor, multiTargetAttack, attackCritical: attackCritical, defeatedTarget: defeatedTarget))
                                Changes.Add(BattleChange.ExtraTurn(actor.Id));
                            continue;
                        case "force_dual_exclusive":
                            if (origin == BattleActionOrigin.Primary && actor.Alive &&
                                ConditionMet(effect, actor, actor, multiTargetAttack))
                            {
                                exclusiveDual = true;
                                if (selected?.Alive == true) ForceDual(actor, selected);
                            }
                            continue;
                        case "dual_attack":
                            if (origin == BattleActionOrigin.Primary && ConditionMet(effect, actor, actor, multiTargetAttack))
                            {
                                var dualTarget = selected?.Alive == true ? selected : targets.FirstOrDefault(t => t.Alive);
                                if (dualTarget != null) ForceDual(actor, dualTarget);
                            }
                            continue;
                        case "repeat_if_status":
                            if (origin == BattleActionOrigin.Primary && actor.Has(ParseStatus(effect.status)) &&
                                units.Any(unit => unit.Alive && unit.Side != actor.Side))
                                Cast(actor, program, selected?.Alive == true ? selected : null, false, BattleActionOrigin.ExtraAttack);
                            continue;
                    }

                    List<(Unit Target, int Received, int Nail)> areaFollowUps = null;
                    if (effect.operation == "damage")
                    {
                        attackAuras ??= new AttackAuras(this, multiTargetAttack, allTargetAttack, actor);
                        currentAttackAuras = attackAuras;
                        // 群攻先命中所有目标，避免首个目标的诅咒在其他目标受击前消耗护盾或将其击杀。
                        if (independentAdditionalDamage && multiTargetAttack &&
                            units.Any(u => u.Has(BattleStatusKind.Curse) || u.Has(BattleStatusKind.MagicNail)))
                            areaFollowUps = new List<(Unit, int, int)>();
                    }

                    foreach (var target in Recipients(effect.recipient, actor, targets))
                    {
                        if (!target.Alive && effect.operation != "revive") continue;
                        bool hasHit = hit.TryGetValue(target.Id, out var lastHit);
                        if (effect.phase == "after_hit" && !hasHit) continue;
                        if (!ConditionMet(effect, actor, target, multiTargetAttack, lastHit, attackCritical,
                            readinessDrained?.Contains(target.Id) == true, speedBuffed, defeatedTarget, fullResource, nonDualBuffed, soulBurn, origin, hit.Values.Any(kind => kind != BattleHitKind.Miss), selected: selected))
                            continue;
                        if (effect.operation == "extend_sleep")
                        {
                            ExtendNewSleep(actor, target, firstChange, effect);
                            continue;
                        }
                        if (effect.operation == "injury")
                        {
                            if (damageDealt != null && damageDealt.TryGetValue(target.Id, out int lostHealth))
                                ApplyInjury(actor, target, lostHealth, effect.value);
                            continue;
                        }
                        int previousHealth = target.Health;
                        int previousReadiness = target.Readiness;
                        var effectModifiers = modifiers;
                        if (durationBonus != null && effect.operation == "apply_status" && effect.status == durationBonus.status)
                            effectModifiers.GrantedDurationBonus = durationBonus.value;
                        if (origin == BattleActionOrigin.ExtraAttack && effect.operation == "apply_status")
                            effectModifiers.ChanceBp += SkillModifier(program, "extra_attack_effect_chance", actor, target, multiTargetAttack);
                        if (triggerPhase == "counter_basic" && effect.status != "Stun")
                        {
                            var basicModifiers = owner.ModifiersFor(actor, FindProgram(actor, 1));
                            effectModifiers.DamageBp += basicModifiers.DamageBp;
                            effectModifiers.ChanceBp += basicModifiers.ChanceBp;
                        }
                        if (effect.operation == "damage" && !attacked.Contains(target.Id) && target.Status(BattleStatusKind.Rupture) is { } rupture)
                        {
                            pendingRuptures ??= new Dictionary<Unit, int>();
                            pendingRuptures[target] = rupture.Strength;
                        }
                        // 攻击后附加的减益仍使用该目标本次的命中结果，只有独立驱散另行检查抗性。
                        var effectHit = effect.phase == "after_attack" &&
                            (effect.operation == "dispel" || effect.operation == "dispel_all")
                            ? BattleHitKind.None : lastHit;
                        var (healthLost, hitBasis) = ApplyEffect(actor, target, skill, effect, effectModifiers, soulBurn, effectHit, hit, target == highestDefense,
                            allTargetAttack, program, multiTargetAttack, speedVariant, speedBuffed,
                            attackRateOverride, SkillModifier(program, "ignore_resistance", actor, target, multiTargetAttack, fullResource: fullResource) > 0,
                            missingTargetsBonus, fullResource, limitedDamage, target == highestHealth ? healthPenetration : 0,
                            nullifiedTargets, healthLostBeforeCast, attackAuras,
                            weightedAttack?.operation == "weighted_critical_variant", areaFollowUps);
                        if (previousReadiness > 0 && target.Readiness == 0)
                        {
                            readinessDrained ??= new HashSet<string>(StringComparer.Ordinal);
                            readinessDrained.Add(target.Id);
                        }
                        // A target can die and revive inside ApplyEffect. Preserve the actual lethal loss.
                        bool inflictedDefeat = previousHealth > 0 && healthLost >= previousHealth;
                        if ((effect.operation == "fixed_damage" || effect.operation == "attacker_scaled_damage" || effect.operation == "target_max_health_damage"
                            || effect.operation == "barrier_conversion") &&
                            (!target.Alive || inflictedDefeat) && actor.Side != target.Side)
                        {
                            defeated.Add(target.Id);
                            defeatedTarget = true;
                        }
                        if (effect.operation != "damage" || actor.Side == target.Side) continue;
                        if (tracksHealthLoss)
                        {
                            damageDealt ??= new Dictionary<string, int>(StringComparer.Ordinal);
                            damageDealt[target.Id] = damageDealt.GetValueOrDefault(target.Id) + healthLost;
                            // 伤口、击杀等仍按扣血量判定。旧战斗重放沿用原吸血口径。
                            lifestealBasis += legacyLifesteal ? healthLost : hitBasis;
                        }
                        attacked.Add(target.Id);
                        QueueReceivedDefense(target, hit[target.Id]);
                        defeatedTarget |= !target.Alive || inflictedDefeat;
                        if (!target.Alive || inflictedDefeat) defeated.Add(target.Id);
                        if (hit[target.Id] == BattleHitKind.Critical)
                        {
                            attackCritical = true;
                            criticallyHit ??= new HashSet<string>(StringComparer.Ordinal);
                            criticallyHit.Add(target.Id);
                        }
                    }
                    if (areaFollowUps != null)
                    {
                        foreach (var pending in areaFollowUps)
                        {
                            if (pending.Nail > 0 && pending.Target.Alive)
                            {
                                ProjectAdditionalDamage(actor, pending.Target, pending.Nail, attackAuras, limitedDamage);
                                if (!pending.Target.Alive && actor.Side != pending.Target.Side)
                                {
                                    defeated.Add(pending.Target.Id);
                                    defeatedTarget = true;
                                }
                            }
                            if (actor.Side != pending.Target.Side && pending.Received > 0)
                                ApplyCurseDamage(pending.Target, pending.Received, attackAuras, limitedDamage);
                        }
                    }
                }

                if (pendingRuptures != null) ResolveRuptures();
                if (damageDealt != null)
                {
                    if (injurySet)
                        foreach (var target in targets)
                            if (damageDealt.TryGetValue(target.Id, out int lost))
                                ApplyInjury(actor, target, lost, multiTargetAttack ? 600 : 1200);
                    int healingRate = lifesteal + (attackAuras?.OutgoingHealing(actor) ?? 0);
                    if (actor.Alive && healingRate > 0 && lifestealBasis > 0)
                        Heal(actor, actor, lifestealBasis, healingRate, 0);
                }
                FlushReceivedDefense();
                FlushDeathGrowth();
                if (weightedAttack?.operation == "weighted_attack")
                    foreach (var id in actor.Source.Form.SkillIds.Where(id => actor.Cooldowns.GetValueOrDefault(id) > 0 && !IsCooldownImmune(id)))
                        ChangeCooldown(actor, actor, id, -weightedAttack.turns);
                RomanticCancel(actor, program, origin);
                // 满资源追加攻击开始前，先把本次攻击的神器触发归入当前行动。
                FlushCasterAttackPassives();
                ApplyAfterSkillArtifact(actor, program, targets, hit, lifestealBasis, origin, targeting == "one_enemy");
                AfterArtifactAttack(actor, program, targets, hit, defeated, origin, targeting == "one_enemy",
                    allTargetAttack, limitedDamage, attackAuras);
                ResolveArtifactDefense(actor, targets, hit, damageDealt, targeting == "one_enemy", allTargetAttack);
                var fullTrigger = program.Effects.FirstOrDefault(row => row.operation == "spend_full_trigger");
                if (fullTrigger != null && actor.Source.Resource != null && actor.ResourceAmount == actor.Source.Resource.Maximum)
                {
                    var followup = FindProgram(actor, fullTrigger.value);
                    int castCost = ResourceCost(followup.Row, owner.ModifiersFor(actor, followup));
                    TriggerSkill(actor, fullTrigger, selected, Math.Max(0, actor.ResourceAmount - castCost));
                }

                if (actor.Alive && criticallyHit != null) ResolveCriticalPassives(actor, criticallyHit.Count);
                if (criticallyHit != null) ResolveAlliedCriticals(actor, criticallyHit.Count);
                if (attacked.Count > 0) SpendAttackStatuses(actor, program);
                if (attacked.Count > 0) ConsumeWarGod(actor, program);
                if (defeated.Count > 0)
                {
                    ResolveEnemyDefeats(actor, defeated.Count);
                    if (triggerPhase != "after_caster_kill") ResolveKillPassives(actor, skill.slot);
                }
                foreach (var target in targets)
                    if (target.Alive && attacked.Contains(target.Id))
                        ApplyReceivedAttackArtifact(actor, target, hit[target.Id]);
                ResolveAttackedPassives(actor, targets, attacked, criticallyHit, hit, allTargetAttack);
                // The passive counts attacked allies, including those protected by invincibility or barriers.
                if (attacked.Count != 0) ResolveTeamFocus(actor, targets, attacked);
                ReactToFollowUp(actor, origin, attacked);
                ResolveReceivedAoe(actor, attacked, allTargetAttack, origin);
                if (allTargetAttack && attacked.Count > 0) ResolveTeamAreaResponse(actor);
                ResolveAllyDamagedPassives(actor, targets, attacked, criticallyHit);
                bool counterSuppressed = SkillModifier(program, "suppress_counter", actor, actor, multiTargetAttack) > 0;
                var reactionCounters = ResolveLightAttackPassives(actor, attacked, origin, counterSuppressed);
                if (targets.Any(unit => unit.Source.Slot.Position == 4 && attacked.Contains(unit.Id)))
                    ResolveBackRowResponse(actor, origin, counterSuppressed, ref reactionCounters);
                ResolveCoolingCounter(actor, targets, attacked, origin, counterSuppressed, ref reactionCounters);
                ResolveTeamAttackResponses(actor, origin, attacked, counterSuppressed, ref reactionCounters);
                if (origin == BattleActionOrigin.Counter) ResolveAfterCounter(actor);
                ResolveSingleAllyReadiness(actor, targets, attacked, multiTargetAttack);
                ResolveOtherAllyAttackedReadiness(actor, targets, attacked);
                if (skill.target != "passive" && !program.Effects.Any(effect => effect.operation == "damage"))
                    ResolveEnemyNonAttackReadiness(actor);
                if (origin == BattleActionOrigin.Primary) ResolveAllySkillEffects(actor);
                if (origin != BattleActionOrigin.Passive) ResolveAllyAttackPassives(actor, targets, attacked);
                ResolvePoisonResponse(actor);
                if (origin != BattleActionOrigin.Passive) ResolveEnemyBarrierSkill(actor);

                // Counters and random Dual Attacks are limited to the primary attack window.
                if (origin != BattleActionOrigin.Primary || hit.Count == 0)
                {
                    FlushDeathGrowth();
                    return presentationId;
                }
                if (!exclusiveDual && !program.Effects.Any(row => row.operation == "suppress_dual") && actor.Alive && program.Row.slot == 1 && targeting == "one_enemy" && program.Row.heroId != "preview.slime" &&
                    selected?.Alive == true && (!soulBurn || (skill.soulBurnKind != "increase_damage_no_dual" && skill.soulBurnKind != "increase_healing_no_dual")))
                {
                    var eligible = Allies(actor).Where(unit => unit != actor && CanReact(unit) && CanActivateOffTurn(unit)).ToArray();
                    bool forced = eligible.Length > 0 && program.Effects.Any(e => e.operation == "random_dual_attack_if_third_cooling") &&
                        actor.Cooldowns.GetValueOrDefault(FindProgram(actor, 3).Row.id) > 0;
                    var helper = forced ? Choose(eligible) : RandomDualHelper(eligible, actor);
                    if (helper != null) CastBasic(helper, selected, BattleActionOrigin.DualAttack);
                }
                if (counterSuppressed)
                {
                    FlushDeathGrowth();
                    return presentationId;
                }
                var sourceCountered = ResolveCriticalCounters(actor, targets, criticallyHit);
                foreach (var target in targets)
                {
                    if (!actor.Alive) break;
                    bool counterBuff = false;
                    if (reactionCounters?.Contains(target.Id) != true && !sourceCountered.Contains(target.Id) &&
                        hit.ContainsKey(target.Id) && CanCounter(target) &&
                        ((hit[target.Id] == BattleHitKind.Miss && ReadySkillEffect(target, "ready_evasion_counter") > 0) ||
                         RollsCounter(target, hit[target.Id], out counterBuff) ||
                         (target.SetCount("counter") > 0 && Roll(random, 3000)) ||
                         (hit[target.Id] == BattleHitKind.Miss && target.SetCount("riposte") > 0 && Roll(random, 7000))))
                        CastBasic(target, actor, BattleActionOrigin.Counter, counterBuff ? BattleStatusKind.Counter : (BattleStatusKind?)null);
                }
                if (actor.Alive)
                {
                    var holder = units.FirstOrDefault(unit => unit.Side != actor.Side && CanCounter(unit) &&
                        reactionCounters?.Contains(unit.Id) != true && unit.ArtifactEffect == "ally_attacked_counter" &&
                        targets.Any(target => target != unit && target.Side == unit.Side && attacked.Contains(target.Id)) &&
                        Roll(random, unit.ArtifactValue));
                    if (holder != null)
                    {
                        ShowArtifact(holder);
                        CastBasic(holder, actor, BattleActionOrigin.Counter);
                    }
                }
                FlushDeathGrowth();
                return presentationId;

                void ResolveRuptures()
                {
                    foreach (var pair in pendingRuptures)
                    {
                        var target = pair.Key;
                        if (!target.Alive || nullifiedTargets.Contains(target.Id) || !target.Has(BattleStatusKind.Rupture)) continue;
                        ProjectAdditionalDamage(actor, target, ScaleHealth(target.MaximumHealth, pair.Value), attackAuras, limitedDamage);
                        if (target.Alive) continue;
                        defeatedTarget = true;
                        defeated.Add(target.Id);
                    }
                    pendingRuptures = null;
                }
                }
                finally
                {
                    pendingDeathGrowth = previousDeathGrowth;
                    pendingAllyDefeats = previousAllyDefeats;
                    pendingReceivedDefense = previousReceivedDefense;
                    pendingCasterAttack = previousCasterAttack;
                    announcedArtifactHolders = previousArtifactHolders;
                    castFacts = previousCastFacts;
                    currentAttackAuras = previousAttackAuras;
                    bloodyRoseAttacker = previousRose;
                }
            }

            private Unit RandomDualHelper(Unit[] candidates, Unit actor)
            {
                if (candidates.Length == 0) return null;
                var bonuses = candidates.Select(candidate => DualBonus(candidate, actor)).ToArray();
                if (bonuses.All(value => value == 0))
                    return Roll(random, owner.randomDualChanceBp) ? Choose(candidates) : null;
                int total = owner.randomDualChanceBp + bonuses.Sum();
                if (!Roll(random, total)) return null;
                int ticket = (int)(random.NextUInt64() % (ulong)total);
                if (ticket < owner.randomDualChanceBp) return Choose(candidates);
                ticket -= owner.randomDualChanceBp;
                for (int index = 0; index < candidates.Length; index++)
                {
                    ticket -= bonuses[index];
                    if (ticket < 0) return candidates[index];
                }
                return null;
            }

            // Returns the health removed by this damage effect before any reaction can revive the target.
            /// <summary>在一次施法中对指定目标结算一条效果，按该目标独立记录和读取命中结果。</summary>
            /// <param name="actor">Unit，施法者。</param>
            /// <param name="target">Unit，当前效果的接收者。</param>
            /// <param name="skill">BattleCatalogData.SkillRow，技能基础配置。</param>
            /// <param name="effect">BattleCatalogData.EffectRow，要结算的效果配置。</param>
            /// <param name="modifiers">Modifiers，强化和条件产生的效果修正。</param>
            /// <param name="soulBurn">bool，是否使用灵魂燃烧。</param>
            /// <param name="lastHit">BattleHitKind，当前目标最近一次与效果相关的命中结果。</param>
            /// <param name="hit">Dictionary&lt;string, BattleHitKind&gt;，本次施法按目标标识记录的命中结果。</param>
            /// <param name="highestDefense">bool，当前目标是否为防御最高者。</param>
            /// <param name="allTargetAttack">bool，是否为全体攻击。</param>
            /// <param name="program">Program，包含其他条件效果的技能程序。</param>
            /// <param name="multiTargetAttack">bool，是否为多目标攻击。</param>
            /// <param name="speedVariant">bool，是否使用速度提升时的技能变体。</param>
            /// <param name="speedBuffed">bool，施法时是否获得速度提升。</param>
            /// <param name="attackRateOverride">int，指定攻击倍率，零表示使用技能倍率。</param>
            /// <param name="conditionalIgnoreResistance">bool，是否满足忽略效果抗性的条件。</param>
            /// <param name="missingTargetsBonus">int，目标数量不足时的伤害加成。</param>
            /// <param name="fullResource">bool，施法前专属资源是否已满。</param>
            /// <param name="limitedDamage">Dictionary&lt;string, int&gt;，各目标的伤害限制记录。</param>
            /// <param name="healthTargetPenetration">int，对生命值最高目标的贯穿比例。</param>
            /// <param name="nullifiedTargets">HashSet&lt;string&gt;，伤害被无效化的目标标识集合。</param>
            /// <param name="healthLostBeforeCast">int，施法者在施法前已损失的生命值。</param>
            /// <param name="attackAuras">AttackAuras，本次攻击使用的光环快照。</param>
            /// <param name="weightedCritical">bool，本次抽取到的攻击变体是否必定暴击。</param>
            /// <param name="areaFollowUps">群攻本段结束后按序处理的目标、受击量和魔法钉追加伤害。为空时直接处理。</param>
            /// <returns>实际扣血量、攻击吸血基数，非伤害效果均为零。</returns>
            private (int HealthLost, int LifestealBasis) ApplyEffect(Unit actor, Unit target, BattleCatalogData.SkillRow skill, BattleCatalogData.EffectRow effect,
                Modifiers modifiers, bool soulBurn, BattleHitKind lastHit, Dictionary<string, BattleHitKind> hit,
                bool highestDefense, bool allTargetAttack = false, Program program = null, bool multiTargetAttack = false,
                bool speedVariant = false, bool speedBuffed = false, int attackRateOverride = 0,
                bool conditionalIgnoreResistance = false, int missingTargetsBonus = 0, bool fullResource = false,
                Dictionary<string, int> limitedDamage = null, int healthTargetPenetration = 0, HashSet<string> nullifiedTargets = null,
                int healthLostBeforeCast = 0, AttackAuras attackAuras = null, bool weightedCritical = false,
                List<(Unit Target, int Received, int Nail)> areaFollowUps = null)
            {
                int bonusChance = ChanceBonus(effect, actor, target);
                int burnChance = soulBurn && effect.phase == "after_hit"
                    ? SkillModifier(program, "burn_effect_chance_bonus", actor, target, multiTargetAttack) : 0;
                int chance = Math.Min(Basis, effect.chanceBp + modifiers.ChanceBp + bonusChance + burnChance);
                bool ignoresResistance = conditionalIgnoreResistance || (soulBurn && skill.soulBurnKind == "ignore_resistance") ||
                    (lastHit == BattleHitKind.Critical && SkillModifier(program, "ignore_resistance_on_critical", actor, target, multiTargetAttack) > 0);
                switch (effect.operation)
                {
                    case "monster_summon":
                        SummonOriginalMonster(actor, effect);
                        break;
                    case "barrier_conversion":
                        return (ConvertBarrier(actor, target, limitedDamage), 0);
                    case "damage":
                        int relation = SkillModifier(program, "elemental_advantage", actor, target, multiTargetAttack,
                            speedBuffed) > 0 ? 1 : ElementRelation(actor.Source.Element, target.Source.Element);
                        if (relation < 0 && SkillModifier(program, "no_elemental_weakness", actor, target, multiTargetAttack) > 0)
                            relation = 0;
                        int sleepPenalty = target.Has(BattleStatusKind.Sleep) ? Basis : 0;
                        var result = RollHit(random, relation, actor.CriticalChance,
                            target.Strength(BattleStatusKind.EvasionUp) + PassiveEvasion(target) + ReadySkillEffect(target, "ready_evasion_counter") +
                            ReadySkillEffect(target, "ready_evasion") - sleepPenalty -
                                EnemyEvasionPenalty(target) - (target.Has(BattleStatusKind.Targeted) ? 5000 : 0) +
                                target.ArtifactEvasion,
                            target.Strength(BattleStatusKind.CriticalResistanceUp) + target.Bonuses.PassiveCriticalResistance + (target.ArtifactEffect == "snow_crystal" ? 2000 : 0) - sleepPenalty,
                            hitChance: actor.Bonuses.PassiveHitChance + actor.Strength(BattleStatusKind.HitChanceUp) +
                                actor.ArtifactHit -
                                actor.Strength(BattleStatusKind.HitChanceDown) + SkillModifier(program, "hit_chance_bonus", actor, target, multiTargetAttack, soulBurn: soulBurn),
                            alwaysCritical: weightedCritical || skill.alwaysCritical || SkillModifier(program, "guaranteed_critical",
                                actor, target, multiTargetAttack) > 0);
                        if ((result == BattleHitKind.Critical || result == BattleHitKind.Crushing) &&
                            (actor.Bonuses.NormalHitsOnly || SkillModifier(program, "normal_hit_only", actor, target, multiTargetAttack) > 0))
                            result = BattleHitKind.Normal;
                        if (SkillModifier(program, "forced_miss", actor, target, multiTargetAttack) > 0) result = BattleHitKind.Miss;
                        int rate = (attackRateOverride > 0 ? attackRateOverride : ((soulBurn ? skill.burnAttackRateBp : null) ??
                            (speedVariant ? skill.speedUpAttackRateBp : null) ?? skill.attackRateBp.Value)) +
                            SkillModifier(program, "attack_rate_bonus", actor, target, multiTargetAttack, fullResource: fullResource);
                        int defenseRate = (skill.casterDefenseDamageBp ?? 0) +
                            SkillModifier(program, "defense_rate_bonus", actor, target, multiTargetAttack);
                        int healthRate = (skill.casterHealthDamageBp ?? 0) +
                            SkillModifier(program, "health_rate_bonus", actor, target, multiTargetAttack, fullResource: fullResource);
                        if (soulBurn) healthRate += SkillModifier(program, "burn_health_rate_bonus", actor, target, multiTargetAttack);
                        int perDebuffPenetration = SkillModifier(program, "penetration_per_debuff", actor, target, multiTargetAttack);
                        int penetration = actor.Bonuses.PassivePenetration + perDebuffPenetration * target.Statuses.Count(status => IsHarmful(status.Kind)) + healthTargetPenetration + (skill.defensePenetrationBp ?? 0) +
                            (actor.Has(BattleStatusKind.Stealth) ? skill.stealthPenetrationBp ?? 0 : 0) +
                            (highestDefense ? skill.highestDefensePenetrationBp ?? 0 : 0) +
                            SkillModifier(program, "defense_penetration", actor, target, multiTargetAttack, fullResource: fullResource) + WarGodPenetration(actor, program);
                        if (actor.ArtifactEffect == "summer_twilight" && allTargetAttack || actor.ArtifactEffect == "wounded_penetration" && target.Health < target.MaximumHealth)
                            penetration += actor.ArtifactValue;
                        // Set penetration acts on the remaining defense and does not stack with itself.
                        if (!multiTargetAttack && actor.SetCount("penetration") > 0)
                            penetration += Math.Max(0, Basis - penetration) * 1500 / Basis;
                        decimal defense = DefenseAfterPenetration(target, penetration, attackAuras);
                        int speedScale = (soulBurn ? skill.burnSpeedDamagePpm : null) ?? skill.casterSpeedDamagePpm ?? 0;
                        int perDebuff = SkillModifier(program, "damage_bonus_per_debuff", actor, target, multiTargetAttack);
                        int debuffBonus = perDebuff == 0 ? 0 : perDebuff * target.Statuses.Count(status => IsHarmful(status.Kind));
                        if (program != null)
                            foreach (var bonus in program.Effects.Where(e => e.operation == "damage_bonus_per_status"))
                                debuffBonus += bonus.value * target.Statuses.Count(s => s.Kind == ParseStatus(bonus.status));
                        int missingHealthRate = SkillModifier(program, "caster_missing_health_damage_bonus", actor, target, multiTargetAttack);
                        decimal resourceBonus = actor.Source.Resource == null ? 0m :
                            SkillModifier(program, "full_resource_damage_bonus", actor, target, multiTargetAttack) *
                            (decimal)actor.ResourceAmount / actor.Source.Resource.Maximum / Basis;
                        int targetSpeedScale = SkillModifier(program, "target_speed_damage_ppm", actor, target, multiTargetAttack);
                        long gapRate = SkillModifier(program, "damage_per_health_gap", actor, target, multiTargetAttack);
                    decimal gapBonus = gapRate == 0 ? 0m : Math.Min(
                        gapRate * Math.Max(0, target.MaximumHealth - actor.MaximumHealth),
                        SkillModifier(program, "max_health_gap_cap", actor, target, multiTargetAttack)) / (decimal)Basis;
                    decimal damageBonus = gapBonus + resourceBonus + (actor.Speed * speedScale + target.Speed * targetSpeedScale) / 1000000m +
                            (1m - (decimal)actor.Health / actor.MaximumHealth) * missingHealthRate / Basis +
                            (1m - (decimal)target.Health / target.MaximumHealth) * SkillModifier(program, "target_missing_health_damage_bonus", actor, target, multiTargetAttack) / Basis +
                            (decimal)actor.Health / actor.MaximumHealth * (skill.casterHealthRatioDamageBp ?? 0) / Basis +
                            (HasBuff(target) ? (skill.damageAgainstBuffBp ?? 0) / (decimal)Basis : 0m) +
                            (actor.SetCount("torrent") * 1000 + (attackAuras?.Might == true ? 2000 : 0) +
                            (actor.SetCount("rage") > 0 && target.Statuses.Any(status => IsHarmful(status.Kind)) ? 3000 : 0) +
                            actor.Strength(BattleStatusKind.WeaknessExploit) + debuffBonus + missingTargetsBonus + ArtifactDamageBonus(actor, target, program?.ReplacesBasicCounter == true ? 1 : skill.slot) + ExtraArtifactDamage(actor, target, allTargetAttack, !multiTargetAttack) + SkillModifier(program, "damage_bonus", actor, target, multiTargetAttack) +
                                Passives(actor).Sum(passive => SkillModifier(passive, "damage_bonus", actor, target, multiTargetAttack))) / (decimal)Basis;
                        bool frozen = target.Has(BattleStatusKind.Frostbite);
                        int reduction = frozen ? 0 : attackAuras?.Reduction(target, result) ?? DamageReduction(target, multiTargetAttack, result, attacker: actor);
                        if (!frozen) reduction = RollDefenseArtifact(target, RollDamageGuard(target, reduction));
                        int criticalDamage = actor.CriticalDamage +
                            SkillModifier(program, "critical_damage_bonus", actor, target, multiTargetAttack);
                        int burnPower = soulBurn ? SkillModifier(program, "burn_power_override", actor, target, multiTargetAttack) : 0;
                        int overridePower = SkillModifier(program, "power_override", actor, target, multiTargetAttack, soulBurn: soulBurn);
                        int power = burnPower > 0 ? burnPower : overridePower > 0 ? overridePower : (speedVariant ? skill.speedUpPowerBp : null) ?? skill.powerBp.Value;
                        int targetHealthDamage = SkillModifier(program, "target_health_rate_bonus", actor, target, multiTargetAttack, soulBurn: soulBurn) +
                            (actor.ArtifactEffect == "target_max_hp_damage" ? actor.ArtifactValue : 0);
                        if (actor.ArtifactEffect == "target_max_hp_damage" && result != BattleHitKind.Miss) ShowArtifact(actor);
                        decimal attack = EffectiveAttack(actor, attackAuras) * (1m + BasketAttackDuringDual(actor) / (decimal)Basis);
                        int damage = Damage(attack, defense, actor.MaximumHealth, rate, power,
                            healthRate, modifiers.DamageBp +
                                SkillModifier(program, "skill_damage_enhancement_bp", actor, target, multiTargetAttack),
                            relation, result, criticalDamage,
                            additionalBaseDamage: healthLostBeforeCast *
                                (decimal)SkillModifier(program, "missing_health_base_per_100000", actor, target, multiTargetAttack, soulBurn: soulBurn) / 100000 +
                                BorrowedAttack(actor, program, attackAuras) +
                                ((defenseRate == 0 ? 0m : EffectiveDefense(actor, attackAuras) * defenseRate) +
                                    target.MaximumHealth * (decimal)targetHealthDamage +
                                    target.InjuryAmount * (decimal)SkillModifier(program, "injury_base_damage_bp", actor, target, multiTargetAttack)) / Basis,
                            damageMultiplier: (1m + damageBonus) *
                                (1m + (target.Has(BattleStatusKind.Targeted) ? SkillModifier(program, "targeted_damage_multiplier", actor, target, multiTargetAttack) / (decimal)Basis : 0m)) * (1m - reduction / (decimal)Basis) *
                                (allTargetAttack && !frozen && target.Has(BattleStatusKind.Stealth) ? .5m : 1m));
                        hit[target.Id] = result;
                        if (target.Has(BattleStatusKind.MagicBarrier) && nullifiedTargets?.Contains(target.Id) != true)
                        {
                            int cost = EquippedSkillEffect(target, "resource_nullifier");
                            if (cost > 0 && target.ResourceAmount >= cost)
                            {
                                ChangeResource(target, target, -cost);
                                nullifiedTargets?.Add(target.Id);
                                damage = 0;
                            }
                        }
                        var nullifier = target.Status(BattleStatusKind.SkillNullifier);
                        if (nullifier != null)
                        {
                            target.Statuses.Remove(nullifier);
                            Changes.Add(BattleChange.RemoveStatus(actor.Id, target.Id, nullifier));
                            nullifiedTargets?.Add(target.Id);
                        }
                        if (nullifier != null || nullifiedTargets?.Contains(target.Id) == true) damage = 0;
                        (Unit Holder, int Strength) sharing = actor == target || damage == 0 || frozen ||
                            SkipSharing(actor, target, allTargetAttack) || target.Has(BattleStatusKind.Invincible) || SkillModifier(program, "ignore_damage_share", actor, target, multiTargetAttack) > 0
                            ? default : DamageShareHolder(target);
                        int shared = sharing.Holder == null ? 0 : ScaleHealth(damage, sharing.Strength);
                        int reflect = CriticalReflection(target, result);
                        int vampiricTouch = target.Strength(BattleStatusKind.VampiricTouch);
                        int nail = target.Strength(BattleStatusKind.MagicNail);
                        int healthBeforeImpact = target.Health;
                        var received = ProjectDamage(actor, target, damage - shared, result, limitedDamage,
                            extinction: SkillModifier(program, "extinction", actor, target, multiTargetAttack) > 0);
                        if (received.Damage > 0) WakeOnAttackDamage(actor, target);
                        if (vampiricTouch > 0 && actor.Alive)
                            Heal(actor, actor, actor.MaximumHealth, vampiricTouch, 0);
                        if (shared > 0) ApplyArtifactDamageShare(actor, sharing.Holder, shared, sharing.Strength);
                        if (reflect > 0 && received.Damage > 0 && actor.Alive)
                        {
                            ProjectDamage(target, actor, Math.Min(target.MaximumHealth, ScaleHealth(received.Damage, reflect)), BattleHitKind.None);
                            if (!actor.Alive) ResolveEnemyDefeats(target, 1);
                        }
                        int nailDamage = nail > 0 && target.Alive ? AdditionalAttackDamage(actor, target, nail, attackAuras) : 0;
                        if (areaFollowUps != null)
                            areaFollowUps.Add((target, received.Damage, nailDamage));
                        else
                        {
                            if (nail > 0 && target.Alive)
                                ProjectAdditionalDamage(actor, target, nailDamage, attackAuras, independentAdditionalDamage ? limitedDamage : null);
                            if (actor.Side != target.Side && received.Damage > 0)
                                ApplyCurseDamage(target, received.Damage, attackAuras, limitedDamage);
                        }
                        var torrent = ResolveTorrent(actor, target,
                            skill.slot == 1 && !multiTargetAttack, received.Damage, received.HealthLost >= healthBeforeImpact,
                            attackAuras, limitedDamage);
                        return (received.HealthLost + torrent.HealthLost, received.LifestealBasis + torrent.LifestealBasis);
                    case "barrier_lowest_other_by_caster":
                        ShieldLowestOther(actor, effect);
                        break;
                    case "heal_target_health_fixed":
                        Heal(actor, target, target.MaximumHealth, effect.value, 0);
                        break;
                    case "attacked_resource_heal":
                        Heal(actor, target, target.MaximumHealth, effect.value + modifiers.PassiveStatBp, modifiers.HealingBp);
                        break;
                    case "heal":
                    case "heal_target_health":
                        bool scalesFromTarget = effect.operation == "heal_target_health";
                        int healRate = scalesFromTarget ? effect.value : skill.casterHealthHealBp.Value;
                        if ((scalesFromTarget || effect.recipient == "lowest_two_health_allies") &&
                            skill.target == "passive" && effect.phase == "turn_start")
                            healRate += modifiers.PassiveStatBp;
                        if (soulBurn && (skill.soulBurnKind == "increase_healing" || skill.soulBurnKind == "increase_healing_no_dual"))
                        {
                            int bonus = SkillModifier(program, "burn_healing_rate_bonus", actor, target, multiTargetAttack);
                            healRate += bonus > 0 ? bonus : healRate;
                        }
                        int maximumHealth = scalesFromTarget ? target.MaximumHealth : actor.MaximumHealth;
                        Heal(actor, target, maximumHealth, healRate, modifiers.HealingBp);
                        break;
                    case "balance_health":
                        BalanceHealth(actor, target);
                        break;
                    case "heal_caster_attack":
                        Heal(actor, target, EffectiveAttack(actor, attackAuras), effect.value, modifiers.HealingBp);
                        break;
                    case "random_enemy_status":
                        RandomEnemyStatus(actor, effect, DebuffChance(actor, chance));
                        break;
                    case "target_max_health_damage":
                        if (!(nullifiedTargets?.Contains(target.Id) ?? false))
                            return (ProjectAdditionalDamage(actor, target, ScaleHealth(target.MaximumHealth, effect.value),
                                attackAuras, limitedDamage), 0);
                        break;
                    case "fixed_damage":
                        if (!(nullifiedTargets?.Contains(target.Id) ?? false))
                            return (ProjectAdditionalDamage(actor, target, effect.value, attackAuras, limitedDamage), 0);
                        break;
                    case "attacker_scaled_damage":
                        if (!(nullifiedTargets?.Contains(target.Id) ?? false))
                            return (ProjectAdditionalDamage(actor, target, AdditionalAttackDamage(actor, target, effect.value, attackAuras),
                                attackAuras, limitedDamage), 0);
                        break;
                    case "stack_attack_momentum":
                    case "stack_speed_momentum":
                        StackMomentum(actor, target, effect, modifiers);
                        break;
                    case "reduce_debuff_durations":
                        ReduceDebuffDurations(actor, target, effect.value);
                        break;
                    case "stack_attack":
                        int strengthAfterCast = Math.Min(effect.value * effect.turns, target.Strength(BattleStatusKind.AttackGrowth) + effect.value);
                        if (strengthAfterCast > target.Strength(BattleStatusKind.AttackGrowth))
                            ApplyStatus(actor, target, BattleStatusKind.AttackGrowth, 1, strengthAfterCast);
                        break;
                    case "caster_attack_barrier":
                        ApplyStatus(actor, target, BattleStatusKind.Barrier, effect.turns,
                            ScaleHealth(EffectiveAttack(actor, attackAuras), effect.value + modifiers.BarrierBp, modifiers.BarrierMultiplierBp));
                        break;
                    case "team_barrier_on_area":
                    case "caster_health_barrier":
                        ApplyStatus(actor, target, BattleStatusKind.Barrier, effect.turns,
                            ScaleHealth(actor.MaximumHealth, effect.value + modifiers.BarrierBp, modifiers.BarrierMultiplierBp));
                        break;
                    case "reduce_third_cooldown":
                        var third = FindProgram(target, 3).Row.id;
                        if (target.Cooldowns.GetValueOrDefault(third) > 0 && !IsCooldownImmune(third)) ChangeCooldown(actor, target, third, -effect.value);
                        break;
                    case "extend_debuffs":
                    case "extend_mobile_debuffs":
                        if (CheckEffect(actor,target,null,chance,lastHit,true,false,ignoresResistance))
                            foreach (var item in target.Statuses.Where(s => IsHarmful(s.Kind) &&
                                (effect.operation != "extend_mobile_debuffs" || !IsImmobilizing(s.Kind))).ToArray()) UpdateStatusDuration(actor,target,item,effect.value);
                        break;
                    case "reduce_resource":
                        if (target.Source.Resource != null)
                            ChangeResource(actor, target, -ScaleHealth(target.Source.Resource.Maximum, effect.value));
                        break;
                    case "resource_per_enemy_buff":
                        ResourceFromEnemyBuffs(actor, effect.value);
                        break;
                    case "trigger_full_resource":
                        TriggerFullResource(actor, effect);
                        break;
                    case "stack_skill_damage":
                        StackSkillDamage(actor, effect);
                        break;
                    case "resource_gain":
                        ChangeResource(actor, target, effect.value);
                        break;
                    case "resource_spend_all":
                        ChangeResource(actor, target, -target.ResourceAmount);
                        break;
                    case "level_barrier":
                        ApplyStatus(actor, target, BattleStatusKind.Barrier, effect.turns, target.Source.Level * effect.value);
                        break;
                    case "spend_current_health":
                        int spent = Math.Min(actor.Health - 1, ScaleHealth(actor.Health, effect.value));
                        actor.Health -= spent;
                        Changes.Add(BattleChange.SpendHealth(actor.Id, spent));
                        if (actor.Has(BattleStatusKind.Laceration)) ApplyInjury(actor, actor, spent, 5000);
                        break;
                    case "revive":
                        // 旧版立即复活后由原循环处理后置效果。新规则只带走该复活技能明确赋予的保护。
                        Revive(actor, target, effect.value, immediateRevival || program == null ? (Action)null :
                            () => ApplyRevivalBenefits(actor, target, program, effect, modifiers, soulBurn));
                        break;
                    case "extend_buffs":
                        if (!Roll(random, chance)) break;
                        foreach (var status in target.Statuses.Where(item => !IsHarmful(item.Kind) &&
                            item.Kind != BattleStatusKind.Idol && !IsExclusiveTimedStatus(item.Kind) && !IsIntrinsicStatus(item.Kind) && item.Kind != BattleStatusKind.SpiritlordProtection && item.Kind != BattleStatusKind.SkillNullifier).ToArray())
                            UpdateStatusDuration(actor, target, status, effect.value);
                        break;
                    case "readiness":
                    case "readiness_fixed":
                        ChangeReadiness(actor, target, effect.value + (effect.operation == "readiness" ? modifiers.ReadinessBp : 0));
                        break;
                    case "reduce_readiness":
                    case "reduce_readiness_fixed_chance":
                    case "reduce_readiness_double":
                    case "reduce_readiness_random":
                        if (effect.operation == "reduce_readiness_fixed_chance") chance = effect.chanceBp;
                        if (CheckEffect(actor, target, null, chance, lastHit, hostile: true, checksImmunity: true, ignoresResistance))
                        {
                            int reductionBp = (effect.operation == "reduce_readiness_random" ? RandomReadinessLoss(effect) : effect.value) + modifiers.ReadinessBp;
                            if (effect.operation == "reduce_readiness_double") reductionBp *= 2;
                            ChangeReadiness(actor, target, -reductionBp);
                        }
                        break;
                    case "reduce_second_cooldown_roll":
                        var second = FindProgram(target, 2).Row.id;
                        if (target.Cooldowns.GetValueOrDefault(second) > 0 && !IsCooldownImmune(second) && Roll(random, effect.chanceBp))
                            ChangeCooldown(actor, target, second, -effect.value);
                        break;
                    case "reset_cooldown":
                    case "reset_cooldown_roll":
                        if (effect.operation == "reset_cooldown_roll" && !Roll(random, chance)) break;
                        foreach (var id in target.Source.Form.SkillIds)
                        {
                            if (!owner.skills.TryGetValue(id, out var reset) || reset.Row.slot != effect.value || IsCooldownImmune(id)) continue;
                            int remaining = target.Cooldowns.GetValueOrDefault(id);
                            if (remaining > 0) ChangeCooldown(actor, target, id, -remaining);
                        }
                        break;
                    case "reduce_cooldown":
                        foreach (var id in target.Source.Form.SkillIds)
                            if (target.Cooldowns.GetValueOrDefault(id) > 0 && !IsCooldownImmune(id))
                                ChangeCooldown(actor, target, id, -effect.value);
                        break;
                    case "reduce_own_cooldown":
                        if (target.Cooldowns.GetValueOrDefault(skill.id) > 0)
                            ChangeCooldown(actor, target, skill.id, -effect.value);
                        break;
                    case "reduce_caster_cooldown":
                        if (actor.Cooldowns.GetValueOrDefault(skill.id) > 0) ChangeCooldown(actor, actor, skill.id, -effect.value);
                        break;
                    case "max_cooldowns":
                        if (CheckEffect(actor, target, null, chance, lastHit, hostile: true, checksImmunity: true, ignoresResistance))
                            foreach (var id in target.Source.Form.SkillIds)
                            {
                                if (!owner.skills.TryGetValue(id, out var delayed) || delayed.Row.target == "passive" || IsCooldownImmune(id)) continue;
                                int maximumCooldown = EffectiveMaximumCooldown(target, delayed, owner.ModifiersFor(target, delayed));
                                int increase = maximumCooldown - target.Cooldowns.GetValueOrDefault(id);
                                if (increase > 0) ChangeCooldown(actor, target, id, increase);
                            }
                        break;
                    case "extend_cooldown":
                    case "extend_cooldown_once":
                        int attempts = effect.operation == "extend_cooldown_once" ? 1 : effect.value;
                        int turnsPerAttempt = effect.operation == "extend_cooldown_once" ? effect.value : 1;
                        for (int attempt = 0; attempt < attempts; attempt++)
                        {
                            if (!CheckEffect(actor, target, null, chance, lastHit, hostile: true, checksImmunity: true, ignoresResistance)) continue;
                            foreach (var id in target.Source.Form.SkillIds.Skip(1))
                                // 规则 43 起，敌方延长冷却只作用于主动技能。被动仍在自身触发后进入冷却。
                                if (owner.skills.TryGetValue(id, out var delayed) && delayed.Row.cooldownTurns > 0 &&
                                    (currentRulesVersion <= BattlePreviewFactory.RetainedProvokeRulesVersion || delayed.Row.target != "passive") && !IsCooldownImmune(id))
                                    ChangeCooldown(actor, target, id, turnsPerAttempt);
                        }
                        break;
                    case "cleanse":
                    case "cleanse_all":
                        int maximum = effect.operation == "cleanse_all" ? int.MaxValue : effect.value;
                        foreach (var status in target.Statuses.Where(item => IsHarmful(item.Kind)).Take(maximum).ToArray())
                        {
                            target.Statuses.Remove(status);
                            Changes.Add(BattleChange.RemoveStatus(actor.Id, target.Id, status));
                        }
                        break;
                    case "dispel":
                    case "dispel_all":
                        var buffs = target.Statuses.Where(item => IsDispellableBuff(item.Kind))
                            .Take(effect.operation == "dispel_all" && effect.value == 0 ? int.MaxValue : effect.value).ToArray();
                        if (effect.operation == "dispel_all" && buffs.Length > 0 &&
                            !CheckEffect(actor, target, null, chance, lastHit, hostile: true, checksImmunity: false, ignoresResistance))
                            break;
                        foreach (var status in buffs)
                            if (effect.operation == "dispel_all" ||
                                CheckEffect(actor, target, status.Kind, chance, lastHit, hostile: true, checksImmunity: false, ignoresResistance))
                            {
                                target.Statuses.Remove(status);
                                successfulDispels[actor.Id] = successfulDispels.GetValueOrDefault(actor.Id) + 1;
                                Changes.Add(BattleChange.RemoveStatus(actor.Id, target.Id, status));
                            }
                        break;
                    case "steal_buff":
                    case "steal_buff_team":
                        StealBuffs(actor, target, effect.value, chance, lastHit, ignoresResistance, effect.operation == "steal_buff_team");
                        break;
                    case "shorten_then_apply":
                        var chainedStatus = ParseStatus(effect.status);
                        if (!CheckEffect(actor, target, null, chance, lastHit, hostile: true,
                            checksImmunity: false, ignoresResistance: true)) break;
                        ShortenBuffs(actor, target, effect.value, Basis, lastHit, ignoresResistance);
                        if (CheckEffect(actor, target, chainedStatus, Basis, lastHit, hostile: true,
                            checksImmunity: true, ignoresResistance))
                            ApplyStatus(actor, target, chainedStatus, effect.turns, 0);
                        break;
                    case "shorten_buffs":
                        ShortenBuffs(actor, target, effect.value, chance, lastHit, ignoresResistance);
                        break;
                    case "detonate":
                        QueueDetonation(actor, target, ParseStatus(effect.status), effect.value);
                        break;
                    case "transfer_debuff_all":
                        TransferCapturedDebuffs(actor, target, effect, chance, lastHit, ignoresResistance);
                        break;
                    case "transfer_debuff_after_attack":
                        TransferAfterAttackDebuffs(actor, target, chance, lastHit, ignoresResistance);
                        break;
                    case "transfer_debuff":
                        foreach (var status in actor.Statuses.Where(item => IsHarmful(item.Kind)).Take(effect.value).ToArray())
                        {
                            if (!CheckEffect(actor, target, status.Kind, chance, lastHit, hostile: true, checksImmunity: true, ignoresResistance)) continue;
                            ApplyStatus(actor, target, status.Kind, status.RemainingTurns, status.Strength, status.SourceId);
                            actor.Statuses.Remove(status);
                            Changes.Add(BattleChange.RemoveStatus(actor.Id, actor.Id, status));
                            var follow = program?.Effects.FirstOrDefault(row => row.operation == "random_status_after_transfer");
                            if (follow != null) ApplyRandomStatuses(actor, target, program, follow.value, soulBurn, lastHit, ignoresResistance);
                        }
                        break;
                    case "random_statuses":
                        ApplyRandomStatuses(actor, target, program, effect.value, soulBurn, lastHit, ignoresResistance);
                        break;
                    case "apply_status_fixed_chance":
                    case "target_health_barrier":
                    case "apply_status":
                    case "apply_status_on_miss":
                    case "apply_status_unresistable":
                        bool targetHealthBarrier = effect.operation == "target_health_barrier";
                        var kind = targetHealthBarrier ? BattleStatusKind.Barrier : ParseStatus(effect.status);
                        bool harmful = IsHarmful(kind);
                        if (effect.operation == "apply_status_fixed_chance") chance = effect.chanceBp;
                        else if (harmful) chance = DebuffChance(actor, chance + modifiers.DebuffChanceBp);
                        int effectivenessBonus = harmful ? SkillModifier(program, "effectiveness_bonus", actor, target, multiTargetAttack) : 0;
                        if (!CheckEffect(actor, target, kind, chance, effect.operation == "apply_status_on_miss" ? BattleHitKind.None : lastHit,
                            harmful, harmful, ignoresResistance || effect.operation == "apply_status_unresistable",
                            effectivenessBonus)) break;
                        int duration = effect.turns + modifiers.GrantedDurationBonus;
                        if (soulBurn && !harmful && skill.soulBurnKind == "extend_granted_buffs") duration += skill.soulBurnTurns;
                        int strength = effect.value;
                        if (targetHealthBarrier) strength = ScaleHealth(target.MaximumHealth, effect.value + modifiers.BarrierBp, modifiers.BarrierMultiplierBp);
                        else if (kind == BattleStatusKind.Barrier) strength = BarrierStrength(actor, skill, modifiers.BarrierBp);
                        else if (kind == BattleStatusKind.Burn || kind == BattleStatusKind.Bleed || kind == BattleStatusKind.Bomb)
                            strength = ScaleHealth(EffectiveAttack(actor, attackAuras), effect.value);
                        ApplyStatus(actor, target, kind, duration, strength);
                        break;
                    default: throw new InvalidOperationException($"Unknown skill effect '{effect.operation}'.");
                }
                return default;
            }

            private void Heal(Unit source, Unit target, decimal basis, int rate, int enhancement)
            {
                if (target.Has(BattleStatusKind.Unhealable))
                {
                    Changes.Add(BattleChange.EffectRejected(source.Id, target.Id, BattleStatusKind.Unhealable,
                        BattleEffectRejection.HealingPrevented));
                    return;
                }
                int healing = ReduceReceivedHealing(target, ScaleHealth(basis, rate, enhancement));
                target.Health += Math.Min(BattleFrenzyMath.Healing(healing, target.Source.Frenzy), target.MaximumHealth - target.Health);
                Changes.Add(BattleChange.Healing(source.Id, target.Id, healing));
            }

            private void ApplyInjury(Unit source, Unit target, int lostHealth, int limitBp)
            {
                if (!target.Source.IsHero || lostHealth <= 0) return;
                int baseHealth = target.PermanentHealth;
                int maximumThisCast = (int)((long)baseHealth * limitBp / Basis);
                int remainingLimit = baseHealth / 2 - target.InjuryAmount;
                int injury = Math.Min(lostHealth, Math.Min(maximumThisCast, remainingLimit));
                if (injury <= 0) return;
                target.InjuryAmount += injury;
                target.Health = Math.Min(target.Health, target.MaximumHealth);
                Changes.Add(BattleChange.Injury(source.Id, target.Id, injury));
            }

            private void ApplyStatus(Unit actor, Unit target, BattleStatusKind kind, int duration, int strength, string sourceId = null, bool preserveSource = false)
            {
                if ((kind == BattleStatusKind.Frostbite || kind == BattleStatusKind.Rupture || kind == BattleStatusKind.Laceration || kind == BattleStatusKind.Seal) && !target.Source.IsHero) return;
                if (!IsHarmful(kind) && kind != BattleStatusKind.MagicBarrier && kind != BattleStatusKind.SpiritlordProtection && kind != BattleStatusKind.SpiritBlessing && kind != BattleStatusKind.Idol &&
                    !IsExclusiveTimedStatus(kind) && !IsIntrinsicStatus(kind) && target.Has(BattleStatusKind.Unbuffable))
                {
                    // 禁强化拦截的是己方增益，不能借用敌方减益被免疫的反馈。
                    var reason = currentRulesVersion > BattlePreviewFactory.RetainedProvokeRulesVersion
                        ? BattleEffectRejection.BuffPrevented : BattleEffectRejection.Blocked;
                    Changes.Add(BattleChange.EffectRejected(actor.Id, target.Id, kind, reason));
                    return;
                }
                sourceId ??= actor.Id;
                if (releaseProvokeOnDefeat && IsProvoke(kind) && Get(sourceId)?.Alive != true) return;
                if (kind == BattleStatusKind.Venom && (!target.Source.IsHero || target.Statuses.Count(s => s.Kind == kind) >= 10)) return;
                if (BattleStatusSnapshot.IsStackable(kind))
                {
                    var added = new BattleStatusSnapshot(kind, duration, strength, sourceId, ++nextStatusId);
                    target.Statuses.Add(added);
                    Changes.Add(preserveSource ? BattleChange.ApplyTransferredStatus(actor.Id, target.Id, added) :
                        BattleChange.ApplyStatus(actor.Id, target.Id, added));
                    return;
                }
                if (kind == BattleStatusKind.AttackUp && target.Has(BattleStatusKind.GreaterAttackUp)) return;
                if (kind == BattleStatusKind.GreaterAttackUp) RemoveAttackStatus(target, BattleStatusKind.AttackUp);
                // A successful application replaces the other member of the taunt group.
                if (kind == BattleStatusKind.Provoke) RemoveAttackStatus(target, BattleStatusKind.RedirectedProvoke);
                if (kind == BattleStatusKind.RedirectedProvoke) RemoveAttackStatus(target, BattleStatusKind.Provoke);
                int requestedStrength = strength;
                if (kind == BattleStatusKind.Barrier) strength = BattleFrenzyMath.Barrier(strength, target.Source.Frenzy);
                var previous = target.Status(kind);
                if (previous != null)
                {
                    duration = Math.Max(duration, previous.RemainingTurns);
                    strength = Math.Max(strength, previous.Strength);
                }
                SetStatus(target, kind, duration, strength, preserveSource ? sourceId : actor.Id);
                int emittedStrength = kind == BattleStatusKind.Barrier && target.Source.Frenzy != null ? requestedStrength : strength;
                Changes.Add(preserveSource ? BattleChange.ApplyTransferredStatus(actor.Id, target.Id,
                    new BattleStatusSnapshot(kind, duration, emittedStrength, sourceId)) :
                    BattleChange.ApplyStatus(actor.Id, target.Id, kind, duration, emittedStrength));
            }

            public void ChangeCooldown(Unit source, Unit target, string skillId, int delta)
            {
                int current = target.Cooldowns.GetValueOrDefault(skillId);
                target.Cooldowns[skillId] = (int)Math.Clamp((long)current + delta, 0L, 60L);
                Changes.Add(BattleChange.Cooldown(source.Id, target.Id, skillId, delta));
            }

            private void ChangeReadiness(Unit source, Unit target, int delta)
            {
                if (delta < 0) delta = ResistReadinessReduction(target, delta);
                else if (delta > 0) delta = ReduceReadinessGain(target, delta);
                if (delta == 0 || (delta > 0 && target.Has(BattleStatusKind.Restrict))) return;
                target.Readiness = (int)Math.Clamp((long)target.Readiness + delta, 0L, 1000000L);
                Changes.Add(BattleChange.Readiness(source.Id, target.Id, delta));
            }

            private static bool IsDispellableBuff(BattleStatusKind kind) =>
                !IsHarmful(kind) && kind != BattleStatusKind.Torrent && kind != BattleStatusKind.BloodAura && kind != BattleStatusKind.MindsEye && kind != BattleStatusKind.Perception && kind != BattleStatusKind.MagicBarrier && kind != BattleStatusKind.Indomitable &&
                !IsExclusiveTimedStatus(kind) && kind != BattleStatusKind.SpiritBlessing && kind != BattleStatusKind.Rage && kind != BattleStatusKind.Idol && !IsIntrinsicStatus(kind) && kind != BattleStatusKind.Vigor && kind != BattleStatusKind.SpiritlordProtection;

            private decimal DefenseAfterPenetration(Unit target, int penetrationBp, AttackAuras auras = null)
            {
                decimal penetration = Math.Min(Basis, penetrationBp) / (decimal)Basis *
                    (1m - Math.Min(Basis, target.Strength(BattleStatusKind.PenetrationResistanceUp) + FixedPenetrationResistance(target)) / (decimal)Basis);
                return EffectiveDefense(target, auras) * (1m - penetration);
            }

            private int DamageFromStatus(Unit target, int strength) =>
                AttackProportionalDamage(strength, DefenseAfterPenetration(target, 7000));

            // HPDOWN_CASTER_ATT after an attack uses fixed 70% penetration.
            private int AdditionalAttackDamage(Unit actor, Unit target, int rateBp, AttackAuras auras = null) =>
                AttackProportionalDamage(ScaleHealth(EffectiveAttack(actor, auras), rateBp), EffectiveDefense(target, auras) * .3m);

            private int BarrierStrength(Unit actor, BattleCatalogData.SkillRow skill, int enhancementBp)
            {
                if (skill.casterDefenseBarrierBp.HasValue) return ScaleHealth(EffectiveDefense(actor), skill.casterDefenseBarrierBp.Value + enhancementBp);
                if (skill.casterAttackBarrierBp.HasValue) return ScaleHealth(EffectiveAttack(actor, currentAttackAuras), skill.casterAttackBarrierBp.Value + enhancementBp);
                return ScaleHealth(actor.MaximumHealth, skill.casterHealthBarrierBp.Value + enhancementBp);
            }

            private static int DebuffChance(Unit actor, int chance) =>
                Math.Min(Basis, chance + actor.SetCount("weak") * 1500);

            private Unit bloodyRoseAttacker;

            private bool CheckEffect(Unit source, Unit target, BattleStatusKind? kind, int chance, BattleHitKind hit,
                bool hostile, bool checksImmunity, bool ignoresResistance, int effectivenessBonus = 0)
            {
                BattleEffectRejection? reason = null;
                if (hostile && hit == BattleHitKind.Miss)
                    reason = BattleEffectRejection.Missed;
                else if (hostile && checksImmunity && (target.Has(BattleStatusKind.Immunity) ||
                    (kind.HasValue && owner.monsters?.IsImmune(target.Source, kind.Value) == true) ||
                    (kind.HasValue && HasNamedImmunity(target, kind.Value)) ||
                    (kind.HasValue && HasControlImmunity(target, kind.Value)) ||
                    ((kind == BattleStatusKind.Bind || kind == BattleStatusKind.Venom || kind == BattleStatusKind.Frostbite ||
                        kind == BattleStatusKind.Rupture || kind == BattleStatusKind.Seal) && !target.Source.IsHero) ||
                    (kind.HasValue && IsImmobilizing(kind.Value) && Passives(target).Any(p => p.Effects.Any(e => e.operation == "immobilize_immunity")))))
                    reason = BattleEffectRejection.Blocked;
                else if (!Roll(random, chance))
                    reason = BattleEffectRejection.ChanceFailed;
                else if (hostile && !ignoresResistance && !Roll(random, EffectSuccessBp(
                    (int)Math.Min(int.MaxValue, (long)source.Effectiveness + effectivenessBonus +
                        (source == bloodyRoseAttacker ? source.ArtifactValue : 0) +
                        (currentAttackAuras?.Effectiveness(source) ?? (FireAura(source, "fire_allied_effectiveness_aura") + AlliedAura(source, "allied_effectiveness_aura")))),
                    target.EffectResistance + (currentAttackAuras?.Resistance(target) ?? ResistanceAura(target)))))
                    reason = BattleEffectRejection.Resisted;
                if (!reason.HasValue) return true;
                if (reason != BattleEffectRejection.ChanceFailed)
                    Changes.Add(BattleChange.EffectRejected(source.Id, target.Id, kind, reason.Value));
                return false;
            }

            public void ChangeResource(Unit source, Unit target, int delta)
            {
                if (delta == 0 || target.Source.Resource == null) return;
                int next = (int)Math.Clamp((long)target.ResourceAmount + delta, 0L, target.Source.Resource.Maximum);
                if (next == target.ResourceAmount) return;
                Changes.Add(BattleChange.Resource(source.Id, target.Id, next - target.ResourceAmount));
                target.ResourceAmount = next;
                UpdateResourceNullifier(target);
            }

            // source、target 是 Unit 来源与承伤者，damage 为 int 伤害，hit 为 BattleHitKind，limitedDamage 记录单次攻击已用额度。
            // periodic 指 BattleStatusSnapshot 持续伤害，extinction 与 isAdditionalDamage 分别标识灭亡与独立追加。
            // 返回含吸收的实际伤害、扣血量和吸血基数。独立追加各自判断限伤，不消耗或继承主击额度。
            private (int Damage, int HealthLost, int LifestealBasis) ProjectDamage(Unit source, Unit target, int damage, BattleHitKind hit,
                Dictionary<string, int> limitedDamage = null, BattleStatusSnapshot periodic = null, bool extinction = false, bool isAdditionalDamage = false)
            {
                int healthBeforeDamage = target.Health;
                bool invincible = target.Has(BattleStatusKind.Invincible);
                var barrier = target.Status(BattleStatusKind.Barrier);
                int limit = limitedDamage == null ? Basis : AttackDamageLimit(target);
                if (limit < Basis)
                {
                    int alreadyApplied = isAdditionalDamage ? 0 : limitedDamage.GetValueOrDefault(target.Id);
                    damage = Math.Min(damage, Math.Max(0, ScaleHealth(target.MaximumHealth, limit) - alreadyApplied));
                    if (!invincible && !isAdditionalDamage) limitedDamage[target.Id] = alreadyApplied + damage;
                }
                int floor = target.Has(BattleStatusKind.Immortality) ? 1 : 0;
                bool lethalAfterBarrier = damage - (barrier?.Strength ?? 0) >= target.Health;
                bool immortalityPreventedLethalDamage = floor == 1 && lethalAfterBarrier;
                var lethal = !invincible && lethalAfterBarrier && floor == 0 ? LethalProtection(target) : null;
                if (lethal != null)
                    floor = Math.Min(target.Health, Math.Max(1, ScaleHealth(target.MaximumHealth,
                        lethal.Effects.Single(effect => effect.phase == "on_lethal_damage" &&
                            (effect.operation == "life_floor" || effect.operation == "life_floor_once")).value)));
                // A real survival floor prevents damage. Ordinary overkill only caps HP-dependent effects.
                int resolvedDamage = damage;
                damage = (int)Math.Min(damage, Math.Max(0, target.Health - floor) + (long)(barrier?.Strength ?? 0));
                // 只为吸血保留本次伤害。无敌不扣盾、不扣血、不触发受伤或致死保护。
                if (invincible)
                {
                    EmitDamage(0);
                    return (0, 0, damage);
                }
                int absorb = Math.Min(damage, barrier?.Strength ?? 0);
                if (absorb > 0)
                {
                    if (absorb == barrier.Strength) target.Statuses.Remove(barrier);
                    else SetStatus(target, barrier.Kind, barrier.RemainingTurns, barrier.Strength - absorb, barrier.SourceId);
                }
                target.Health = Math.Max(0, target.Health - (damage - absorb));
                EmitDamage(floor == 0 ? resolvedDamage : damage, immortalityPreventedLethalDamage);
                if (target.Has(BattleStatusKind.Laceration))
                    ApplyInjury(source, target, damage - absorb, 5000);
                if (lethal != null) ResolveLethalProtection(target, lethal);
                if (!target.Alive && extinction)
                {
                    target.Extinct = true;
                    Changes.Add(BattleChange.Extinction(source.Id, target.Id));
                }
                if (healthBeforeDamage > 0 && !target.Alive)
                {
                    // 各复活途径共用本次阵亡提示，不写入永久灭亡，也不为灭亡重复发送。
                    if (currentRulesVersion > BattlePreviewFactory.RetainedProvokeRulesVersion && !target.Extinct && ReviveBlocked(target))
                        Changes.Add(BattleChange.EffectRejected(periodic?.SourceId ?? source.Id, target.Id, null,
                            BattleEffectRejection.RevivalBlocked));
                    ResolveActualDefeat(target);
                }
                if (!target.Alive && !target.Extinct && !ReviveBlocked(target)) TrySelfRevive(target);
                if (!target.Alive && !target.Extinct && target.Has(BattleStatusKind.ReviveBuff))
                    Revive(target, target, target.Strength(BattleStatusKind.ReviveBuff));
                if (!target.Alive && !target.Extinct && target.Has(BattleStatusKind.SpiritlordProtection))
                {
                    var protection = target.Status(BattleStatusKind.SpiritlordProtection);
                    Revive(target, target, protection.Strength, () => ChangeReadiness(target, target, 5000));
                }
                if (healthBeforeDamage > 0 && healthBeforeDamage <= damage - absorb) ResolveFatalArtifact(target);
                if (damage > absorb)
                {
                    var stealth = target.Status(BattleStatusKind.Stealth);
                    if (stealth != null)
                    {
                        target.Statuses.Remove(stealth);
                        if (target.Alive) Changes.Add(BattleChange.RemoveStatus(source.Id, target.Id, BattleStatusKind.Stealth));
                    }
                }

                return (damage, damage - absorb, damage);

                void EmitDamage(int amount, bool prevented = false) => Changes.Add(periodic == null
                    ? BattleChange.Damage(source.Id, target.Id, amount, hit, prevented, isAdditionalDamage)
                    : BattleChange.PeriodicDamage(periodic, target.Id, amount, prevented));
            }

            private int EquippedSkillEffect(Unit actor, string operation, bool readyOnly = false)
            {
                int amount = 0;
                foreach (var id in actor.Source.Form.SkillIds)
                {
                    if ((readyOnly && actor.Cooldowns.GetValueOrDefault(id) > 0) || !owner.skills.TryGetValue(id, out var program)) continue;
                    amount = Math.Max(amount, SkillModifier(program, operation, actor, actor, false));
                }
                return amount;
            }

            private int ReadySkillEffect(Unit actor, string operation) => EquippedSkillEffect(actor, operation, true);

            private int ShareStrength(Unit actor) => Math.Max(actor.Strength(BattleStatusKind.Escort),
                Math.Max(actor.ArtifactEffect == "aurius" ? actor.ArtifactValue : 0, ReadySkillEffect(actor, "share_when_ready")));

            private void UpdateResourceNullifier(Unit actor)
            {
                int threshold = EquippedSkillEffect(actor, "resource_nullifier");
                if (threshold == 0) return;
                var current = actor.Status(BattleStatusKind.MagicBarrier);
                if (actor.ResourceAmount >= threshold && current == null)
                    ApplyStatus(actor, actor, BattleStatusKind.MagicBarrier, 1, 0);
                else if (actor.ResourceAmount < threshold && current != null)
                {
                    actor.Statuses.Remove(current);
                    Changes.Add(BattleChange.RemoveStatus(actor.Id, actor.Id, current));
                }
            }

            private Program FindProgram(Unit actor, int slot) => actor.Source.Form.SkillIds.Concat(actor.Source.Form.HiddenSkillIds)
                .Select(id => owner.skills.GetValueOrDefault(id)).Single(program => program?.Row.slot == slot);

            private bool IsCooldownImmune(string skillId) =>
                owner.skills.TryGetValue(skillId, out var program) && program.Effects.Any(effect => effect.operation == "cooldown_immune");

            private void TriggerSkill(Unit actor, BattleCatalogData.EffectRow effect, Unit previousTarget, int resourceCost = 0)
            {
                if (!CanReact(actor) || !CanActivateOffTurn(actor)) return;
                var program = FindProgram(actor, effect.value);
                Unit target = previousTarget?.Alive == true ? previousTarget :
                    units.FirstOrDefault(unit => unit.Alive && unit.Side != actor.Side);
                if (target == null) return;
                ChangeResource(actor, actor, -resourceCost);
                Cast(actor, program, target, false, BattleActionOrigin.ExtraAttack);
                int soul = program.Row.soulGain + owner.ModifiersFor(actor, program).SoulGain;
                if (effect.operation != "trigger_skill_no_soul" && soul > 0)
                    Changes.Add(BattleChange.Soul(actor.Id, actor.Side, soul));
            }

            // 同一指令内的反击、追加攻击及引爆共享队列。触发时冻结禁复活判定，不让先回来的角色阻断后来的角色。
            private bool HasPendingRevival(Unit target) => pendingRevivals?.Any(entry => entry.Target == target) == true;

            private void Revive(Unit actor, Unit target, int rate, Action onRevived = null)
            {
                if (target.Alive || target.Extinct || ReviveBlocked(target) || HasPendingRevival(target)) return;
                if (immediateRevival)
                {
                    Restore();
                    return;
                }
                pendingRevivals ??= new List<(Unit, Action)>();
                pendingRevivals.Add((target, Restore));

                void Restore()
                {
                    if (target.Alive || target.Extinct) return;
                    RestoreLife(actor, target, rate);
                    onRevived?.Invoke();
                }
            }

            public void FlushRevivals()
            {
                if (pendingRevivals == null) return;
                foreach (var entry in pendingRevivals) entry.Restore();
                pendingRevivals = null;
            }

            private void ApplyRevivalBenefits(Unit actor, Unit target, Program program, BattleCatalogData.EffectRow revive,
                Modifiers modifiers, bool soulBurn)
            {
                // 光之瑞儿、雅卡泰丝的指定目标保护，女仆克萝爱的复活后全队防御提升。
                foreach (var benefit in program.Effects)
                {
                    if (benefit.phase != revive.phase || benefit.order <= revive.order || benefit.operation != "apply_status") continue;
                    bool direct = revive.recipient == "targets" && benefit.recipient == "targets";
                    bool team = revive.recipient == "dead_allies" && benefit.recipient == "allies";
                    if ((!direct && !team) || IsHarmful(ParseStatus(benefit.status)) ||
                        !ConditionMet(benefit, actor, target, false, soulBurn: soulBurn, selected: target)) continue;
                    ApplyEffect(actor, target, program.Row, benefit, modifiers, soulBurn, BattleHitKind.None, null, false,
                        program: program);
                }
            }

            // actor、target 是 Unit 复活来源与目标，rate 是 int 恢复生命万分比。返回 void，更新复活投影并依次追加复活及套装事件。
            private void RestoreLife(Unit actor, Unit target, int rate)
            {
                target.Health = Math.Max(1, ScaleHealth(target.MaximumHealth, rate));
                if (currentRulesVersion <= BattlePreviewFactory.ResetRevivalReadinessRulesVersion) target.Readiness = 0;
                target.Statuses.Clear();
                Changes.Add(BattleChange.Revive(actor.Id, target.Id, target.Health));
                if (target.SetCount("revenant") > 0) ChangeReadiness(target, target, 5000);
                UpdateResourceNullifier(target);
                RestorePhantom(target);
            }

            private void UpdateStatusDuration(Unit actor, Unit target, BattleStatusSnapshot status, int extension)
            {
                if (status.Kind == BattleStatusKind.Torrent) return;
                var updated = new BattleStatusSnapshot(status.Kind, Math.Min(60, status.RemainingTurns + extension),
                    status.Strength, status.SourceId, status.InstanceId);
                target.Statuses[target.Statuses.IndexOf(status)] = updated;
                Changes.Add(BattleChange.UpdateStatusDuration(actor.Id, target.Id, updated));
            }

            private Unit[] Recipients(string selector, Unit actor, Unit[] targets)
            {
                switch (selector)
                {
                    case "self": return new[] { actor };
                    case "allies": return Allies(actor);
                    case "allies_except_selected": return Allies(actor).Where(unit => !targets.Contains(unit)).ToArray();
                    case "caster_and_targets": return new[] { actor }.Concat(targets).Distinct().ToArray();
                    case "enemies": return units.Where(unit => unit.Alive && unit.Side != actor.Side).ToArray();
                    case "highest_readiness_enemy": return units.Where(unit => unit.Alive && unit.Side != actor.Side).OrderByDescending(unit => unit.Readiness).Take(1).ToArray();
                    case "highest_attack_ally": return Allies(actor).OrderByDescending(unit => EffectiveAttack(unit, currentAttackAuras)).Take(1).ToArray();
                    case "dead_allies": return units.Where(unit => !unit.Alive && unit.Side == actor.Side).ToArray();
                    case "other_allies": return Allies(actor).Where(unit => unit != actor).ToArray();
                    case "targets": return targets;
                    case "highest_attack_other_ally": return Allies(actor).Where(a => a != actor).OrderByDescending(unit => EffectiveAttack(unit, currentAttackAuras)).Take(1).ToArray();
                    case "random_ally":
                        var eligible = Allies(actor);
                        return eligible.Length > 1 ? new[] { Choose(eligible) } : eligible;
                    case "lowest_health_ally": return Allies(actor).OrderBy(a => (decimal)a.Health / a.MaximumHealth).Take(1).ToArray();
                    case "lowest_two_health_allies": return Allies(actor).OrderBy(a => (decimal)a.Health / a.MaximumHealth).Take(2).ToArray();
                    case "target_and_lowest_ally":
                        var selected = targets[0];
                        var lowest = Allies(actor).OrderBy(unit => (decimal)unit.Health / unit.MaximumHealth).First();
                        return lowest == selected ? new[] { selected } : new[] { selected, lowest };
                    default: throw new InvalidOperationException($"Unknown effect recipient '{selector}'.");
                }
            }

            private void ForceDual(Unit actor, Unit target)
            {
                var ally = Allies(actor).Where(unit => unit != actor && CanReact(unit) && CanActivateOffTurn(unit))
                    .OrderByDescending(unit => EffectiveAttack(unit, currentAttackAuras)).FirstOrDefault();
                if (ally != null) CastBasic(ally, target, BattleActionOrigin.DualAttack);
            }

            private void CastBasic(Unit actor, Unit target, BattleActionOrigin origin, BattleStatusKind? triggeringStatus = null)
            {
                if (origin == BattleActionOrigin.Counter)
                {
                    var replacement = Passives(actor).FirstOrDefault(passive => passive.ReplacesBasicCounter);
                    if (replacement != null)
                    {
                        Cast(actor, replacement, target, false, origin, "counter_basic", triggeringStatus: triggeringStatus);
                        return;
                    }
                }
                var skillId = actor.Source.Form.SkillIds.FirstOrDefault();
                if (skillId != null && owner.skills.TryGetValue(skillId, out var program) &&
                    (program.Row.target == "one_enemy" || program.Row.target == "two_enemies" || program.Row.target == "all_enemies"))
                    Cast(actor, program, target, false, origin, triggeringStatus: triggeringStatus);
            }

            private Unit Choose(Unit[] candidates) => candidates.Length == 1 ? candidates[0]
                : candidates[(int)(random.NextUInt64() % (ulong)candidates.Length)];
            private Unit[] Allies(Unit actor) => units.Where(unit => unit.Alive && unit.Side == actor.Side).ToArray();
            private static bool HasBuff(Unit unit) => unit.Statuses.Any(CountsAsBuff);
            private static bool CountsAsBuff(BattleStatusSnapshot status) => status.Kind != BattleStatusKind.Idol &&
                !IsIntrinsicStatus(status.Kind) && !IsExclusiveTimedStatus(status.Kind) && status.Kind != BattleStatusKind.SpiritBlessing && !IsHarmful(status.Kind);
            private static bool CanReact(Unit unit) => unit.Alive && !unit.Has(BattleStatusKind.Stun) && !unit.Has(BattleStatusKind.Sleep) && !unit.Has(BattleStatusKind.Fear);
            private static bool CanActivateOffTurn(Unit unit) => !unit.IsOffTurn || !unit.Has(BattleStatusKind.Bind);
            private static BattleStatusKind ParseStatus(string value) => Enum.Parse<BattleStatusKind>(value);
            private static void SetStatus(Unit target, BattleStatusKind kind, int turns, int strength, string sourceId)
            {
                int index = target.Statuses.FindIndex(item => item.Kind == kind);
                var status = new BattleStatusSnapshot(kind, turns, strength, sourceId);
                if (index < 0) target.Statuses.Add(status);
                else target.Statuses[index] = status;
            }
        }
    }
}
