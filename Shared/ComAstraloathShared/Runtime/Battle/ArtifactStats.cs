using System;
using static AstralOath.Shared.Battle.EpicSevenCombatMath;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver
    {
        private sealed partial class Unit
        {
            public Unit[] Roster;

            // 同名队伍加成仅取存活持有者中的最高值，不缓存死亡或换波前的结果。
            public int Aura(string effect)
            {
                int value = 0;
                foreach (var ally in Roster)
                    if (ally.Side == Side && ally.Alive && ally.ArtifactEffect == effect)
                        value = Math.Max(value, ally.ArtifactValue);
                return value;
            }

            public bool FirstHolder
            {
                get
                {
                    foreach (var ally in Roster)
                        if (ally.Side == Side && ally.Alive && ally.ArtifactEffect == ArtifactEffect)
                            return ally == this;
                    return false;
                }
            }

            private int TeamAttack => Aura("team_power") + (Aura("team_water") > 0 ? 500 : 0);
            private int LostBonus => BattleArtifactStats.MissingHealthBonus(ArtifactValue, Health, MaximumHealth);
            private int ArtifactCrit => Aura("team_critical") + (ArtifactEffect == "manica" ||
                ArtifactEffect == "goddess" || ArtifactEffect == "alencinox" || ArtifactEffect == "circus" ? 1500 : 0);
            private int ArtifactDefense => Aura("team_power") + Aura("team_tactics") + Aura("team_fortify") +
                Aura("monarch") + (Aura("gatekeeper") > 0 ? 500 : 0) + (ArtifactEffect switch
                {
                    "stat_defense" => ArtifactValue,
                    "chaos_guard" => 1000 + LostBonus,
                    "noble_oath" => LostBonus,
                    _ => 0
                });
            private int ArtifactResistance => Aura("team_debuffs") + Aura("team_focus") + Aura("team_fortify") +
                (Aura("shimadra") > 0 ? 2000 : 0) + (Aura("unfading_memories") > 0 ? 2000 : 0) +
                (ArtifactEffect switch
                {
                    "stat_resistance" => ArtifactValue,
                    "noble_oath" => LostBonus,
                    "strak" => 2L * Health >= MaximumHealth ? ArtifactValue : ArtifactValue / 2,
                    _ => 0
                });
            private int ArtifactAccuracy => Aura("team_debuffs") + Aura("team_accuracy") + Aura("team_tactics") +
                Aura("team_water") + (ArtifactEffect switch
                {
                    "stat_effectiveness" => ArtifactValue,
                    "crossbow" => ArtifactValue,
                    "trophy" => ArtifactValue,
                    "flower_shower" => ArtifactValue,
                    "alabastron" => 3500,
                    "crimson_moon" when IsOffTurn => ArtifactSecondary,
                    "circus" => ArtifactValue - Counter(ArtifactCounter.Stack) * ArtifactSecondary,
                    _ => 0
                });
            private int ArtifactCritDamage => ArtifactEffect switch
            {
                "stat_critical_damage" => ArtifactValue,
                "draco_plate" => ArtifactValue,
                "goddess" => Math.Max(ArtifactSecondary, ArtifactValue - Counter(ArtifactCounter.Stack) * 300),
                _ => 0
            };
            public int ArtifactHit => Aura("team_accuracy") + Aura("team_focus") + (ArtifactEffect switch
            {
                "hit_chance" => ArtifactValue,
                "manica" => ArtifactValue,
                "crossbow" => ArtifactValue,
                "unity" when FirstHolder => ArtifactValue,
                _ => 0
            });
            public int ArtifactEvasion => ArtifactEffect switch
            {
                "evasion_attack_buff" => ArtifactValue,
                "evasion_counter" => 2000,
                "hollow" => 2000,
                "chaos_guard" => LostBonus,
                "violet_talisman" => ArtifactSecondary * Counter(ArtifactCounter.Stack),
                _ => 0
            };
        }

        private sealed partial class Execution
        {
            private static bool IsFirstArtifact(Unit holder) => holder.FirstHolder;

            // 按技能的目标规则结算，不依赖场上剩余人数。
            private static int ExtraArtifactDamage(Unit actor, Unit target, bool area, bool single)
            {
                int value = actor.ArtifactValue, secondary = actor.ArtifactSecondary;
                switch (actor.ArtifactEffect)
                {
                    case "flag": return actor.Source.Element != BattleElement.Light && actor.Source.Element != BattleElement.Dark &&
                        actor.FirstHolder ? value : 0;
                    case "unity": return actor.FirstHolder ? secondary : 0;
                    case "hollow": return value + BattleArtifactStats.MissingHealthBonus(secondary - value, actor.Health, actor.MaximumHealth);
                    case "time_matter": return value + secondary * actor.Counter(ArtifactCounter.Stack);
                    case "radiant": return area && target.Source.MonsterRank != MonsterRank.Normal ? value : 0;
                    case "last_tea": return area ? value : 0;
                    case "machinery": return area ? 1000 : 0;
                    case "dignus": return actor.Counter(ArtifactCounter.Stack) * 1500;
                    case "glutton": return single ? value : 0;
                    case "samsara": return single ? 1000 : 0;
                    case "huge_crown": return single ? value + (target.Has(BattleStatusKind.Barrier) ? secondary : 0) : 0;
                    default: return 0;
                }
            }

            private bool SkipSharing(Unit actor, Unit target, bool area) =>
                area && actor.ArtifactEffect == "machinery" && target.Source.MonsterRank == MonsterRank.Normal &&
                Roll(random, actor.ArtifactValue);
        }
    }
}
