using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
using AstralOath.Shared.Battle;

namespace AstralOath.Client.Home
{
    public static class OwnedHeroStats
    {
        public static BattleStats BaseStats(HeroInventoryItem hero, BattleCatalogData.GrowthRow growth, BattleCatalogData.AwakeningRow[] awakeningSteps=null) =>
            BaseStats(hero, growth, awakeningSteps, null);

        public static BattleStats BaseStats(HeroInventoryItem hero, BattleCatalogData.GrowthRow growth,
            BattleCatalogData.AwakeningRow[] awakeningSteps, HeroSpecialtyStats specialtyStats)
        {
            if (hero == null || growth == null || hero.stars < growth.nativeStars || hero.stars > 6 ||
                hero.level < 1 || hero.level > (hero.stars == 1 ? 15 : hero.stars * 10)) return null;
            var preset = new HeroGrowthPreset(growth.id, growth.nativeStars, growth.attackCoefficientMilli,
                growth.healthCoefficientMilli, growth.defenseCoefficientMilli, growth.speedMilli);
            if (hero.awakenings>0 && (awakeningSteps?.Length ?? 0)<hero.awakenings) return null;
            var steps=hero.awakenings==0?Array.Empty<HeroAwakeningStep>():awakeningSteps.Select(s=>new HeroAwakeningStep(
                s.rank,s.attackFlat,s.healthFlat,s.attackPercentBp,s.healthPercentBp,s.defensePercentBp,s.speedFlat,
                s.critChanceBp,s.critDamageBp,s.effectivenessBp,s.effectResistanceBp)).ToArray();
            return HeroStatCalculator.Calculate(preset,hero.level,hero.stars,hero.awakenings,steps,specialtyStats);
        }

        // 副本配队与实例详情共用同一档数值，未开启的刻印不显示加成。
        public static string ImprintBonus(HomeHeroArt.Hero definition, bool self, int rank)
        {
            var table=definition?.imprint;
            if (rank<1 || table==null) return null;
            var rows=Regex.Matches((self ? table.focus : table.release) ?? "", @"(?:SSS|SS|S|A|B|C|D)\s+(\+[^\s]+)");
            if (rank>rows.Count) return null;
            return (self ? table.selfStat : table.stat).Replace(" %","")+" "+rows[rank-1].Groups[1].Value;
        }

        // 名册显示自身刻印。开放型刻印需在队伍站位确定后由战斗工厂分配。
        public static BattleImprint[] Focus(HomeHeroArt.Hero definition, bool self, int rank)
        {
            if (!self || rank < 1 || definition?.imprint?.focus == null) return null;
            var rows = Regex.Matches(definition.imprint.focus, @"(?:SSS|SS|S|A|B|C|D)\s+\+([\d.]+)(%?)");
            if (rank > rows.Count) return null;
            var fields = rows[rank-1].Groups;
            var amount = decimal.Parse(fields[1].Value, CultureInfo.InvariantCulture);
            int value = checked((int)(amount * (fields[2].Length == 0 ? 1 : 100)));
            return new[] { new BattleImprint(rank, true, definition.imprint.direction,
                BattleImprint.CatalogKind(definition.imprint.selfStat), value) };
        }

        public static BattleStats Equipped(BattleStats basis, IReadOnlyList<EquipmentPiece> pieces, int artifactAttack, int artifactHealth,
            BattleImprint[] focus = null)
        {
            var stats = EquipmentStatCalculator.Calculate(basis,pieces,focus);
            return new BattleStats(checked(stats.Attack+artifactAttack),checked(stats.MaxHealth+artifactHealth),
                stats.Defense,stats.Speed,stats.CritChanceBp,stats.CritDamageBp,stats.EffectivenessBp,stats.EffectResistanceBp);
        }

        public static int CombatPower(BattleStats panel, int artifactStars, int artifactLevel) =>
            CombatPowerCalculator.Calculate(panel,artifactStars,artifactLevel,0m,0m,0m);
    }
}
