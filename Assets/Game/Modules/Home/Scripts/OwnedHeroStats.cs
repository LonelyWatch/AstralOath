using System;
using System.Collections.Generic;
using System.Linq;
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

        public static BattleStats Equipped(BattleStats basis, IReadOnlyList<EquipmentPiece> pieces, int artifactAttack, int artifactHealth)
        {
            var stats = EquipmentStatCalculator.Calculate(basis,pieces);
            return new BattleStats(checked(stats.Attack+artifactAttack),checked(stats.MaxHealth+artifactHealth),
                stats.Defense,stats.Speed,stats.CritChanceBp,stats.CritDamageBp,stats.EffectivenessBp,stats.EffectResistanceBp);
        }

        public static int CombatPower(BattleStats panel, int artifactStars, int artifactLevel) =>
            CombatPowerCalculator.Calculate(panel,artifactStars,artifactLevel,0m,0m,0m);
    }
}
