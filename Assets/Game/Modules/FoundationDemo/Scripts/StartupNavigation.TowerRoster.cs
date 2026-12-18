using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Home;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        private void ConfigureFormationSets(RosterFilterControls controls)
        {
            var cards = pages.Heroes.Loaded?.gearCards;
            if (cards) controls.ConfigureSets(EquipmentSets.Ids, cards.SetIcon);
        }

        private async Task<TowerHeroDto[]> ReadTowerRoster(CancellationToken ct)
        {
            var heroes = firstReads.ReadHeroesAsync(ct);
            var equipment = firstReads.ReadEquipmentAsync(ct);
            var artifacts = firstReads.ReadArtifactsAsync(ct);
            var heroArt = pages.Heroes.Get();
            var artifactArt = pages.Artifacts.Get();
            await Task.WhenAll(heroes,equipment,artifacts,heroArt,artifactArt);
            ct.ThrowIfCancellationRequested();

            var definitions = heroArt.Result.heroes.ToDictionary(hero => hero.id,StringComparer.Ordinal);
            var pieces = equipment.Result.items.Where(item => !string.IsNullOrEmpty(item.equippedHeroId))
                .ToLookup(item => item.equippedHeroId,item => item.ToPiece(),StringComparer.Ordinal);
            var wornArtifacts = artifacts.Result.artifacts.Where(item => !string.IsNullOrEmpty(item.heroInstanceId))
                .ToDictionary(item => item.heroInstanceId,StringComparer.Ordinal);
            var roster = new List<TowerHeroDto>(heroes.Result.heroes.Length);
            foreach (var hero in heroes.Result.heroes)
            {
                definitions.TryGetValue(hero.templateId,out var definition);
                var basis = OwnedHeroStats.BaseStats(hero,definition?.growth,definition?.awakeningSteps,
                    heroArt.Result.GetSpecialty(hero.templateId));
                if (basis == null) throw new InvalidDataException("Missing owned hero growth.");
                int artifactStars = 0, artifactLevel = 0, attack = 0, health = 0;
                if (wornArtifacts.TryGetValue(hero.instanceId,out var worn))
                {
                    var template = artifactArt.Result.Catalog.Get(worn.templateId);
                    artifactStars = template.Stars;
                    artifactLevel = worn.level;
                    attack = template.AttackAt(worn.level);
                    health = template.HealthAt(worn.level);
                }
                var wornPieces=pieces[hero.instanceId].ToArray();
                var panel = OwnedHeroStats.Equipped(basis,wornPieces,attack,health);
                roster.Add(new TowerHeroDto
                {
                    instanceId=hero.instanceId,heroId=hero.templateId,displayName=definition.name,
                    activeSets=AstralOath.Shared.Battle.EquipmentStatCalculator.ActiveSets(wornPieces).Keys.ToArray(),
                    skillPlus=hero.skillPlus,favorite=hero.favorite,representative=hero.representative,
                    level=hero.level,stars=hero.stars,awakenings=hero.awakenings,combatPower=OwnedHeroStats.CombatPower(panel,artifactStars,artifactLevel)
                });
            }
            return roster.ToArray();
        }
    }
}
