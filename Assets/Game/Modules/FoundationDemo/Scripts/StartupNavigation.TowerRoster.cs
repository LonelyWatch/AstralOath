using System;
using System.Collections.Generic;
using System.Diagnostics;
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

        /// <summary>为竞技场读取本次配队的英雄实例，直接写入竞技场行。</summary>
        /// <param name="ct">CancellationToken，取消本次读取和组装。</param>
        /// <returns>Task&lt;TowerHeroDto[]&gt;，按背包顺序返回含战力和生效套装的名册。</returns>
        private Task<TowerHeroDto[]> ReadTowerRoster(CancellationToken ct) =>
            ReadFormationRoster(ct, (hero, definition, power, sets) => new TowerHeroDto
            {
                instanceId = hero.instanceId, heroId = hero.templateId, displayName = definition.name,
                imprintBadge = pages.Heroes.Loaded.ImprintIcon(definition.growth?.nativeStars ?? 0, hero.imprintRank),
                lockBadge = hero.locked ? pages.Heroes.Loaded.rosterLock : null,
                skillPlus = hero.skillPlus, favorite = hero.favorite, representative = hero.representative,
                level = hero.level, stars = hero.stars, awakenings = hero.awakenings,
                combatPower = power, activeSets = sets
            });

        /// <summary>并行读取配队所需的三份背包快照及两份配置，沿用现有快照失效规则。</summary>
        /// <typeparam name="T">当前页面使用的英雄行类型。</typeparam>
        /// <param name="ct">CancellationToken，页面关闭时取消。</param>
        /// <param name="project">Func，将英雄实例、模板、战力和生效套装转换成当前页面的一行。</param>
        /// <returns>Task&lt;T[]&gt;，完成后提供当前页面的名册。</returns>
        private async Task<T[]> ReadFormationRoster<T>(CancellationToken ct,
            Func<HeroInventoryItem, HomeHeroArt.Hero, int, string[], T> project)
        {
            var heroes = firstReads.ReadHeroesAsync(ct);
            var equipment = firstReads.ReadEquipmentAsync(ct);
            var artifacts = firstReads.ReadArtifactsAsync(ct);
            var heroArt = pages.Heroes.Get();
            var artifactArt = pages.Artifacts.Get();
            await Task.WhenAll(heroes, equipment, artifacts, heroArt, artifactArt);
            return await BuildFormationRoster(heroes.Result.heroes, equipment.Result.items, artifacts.Result.artifacts,
                heroArt.Result, artifactArt.Result, project, ct);
        }

        /// <summary>在本次快照内按实例汇合穿戴信息，直接生成目标名册。工作量较大时分帧，避免阻塞页面过渡。</summary>
        /// <typeparam name="T">当前页面使用的英雄行类型。</typeparam>
        /// <param name="heroes">HeroInventoryItem[]，账号拥有的英雄，保留服务端顺序。</param>
        /// <param name="equipment">EquipmentInventoryItem[]，按穿戴者实例编号归组的装备来源。</param>
        /// <param name="artifacts">ArtifactInventoryItem[]，按穿戴者实例编号索引的神器来源。</param>
        /// <param name="heroArt">HomeHeroArt，提供英雄模板、成长、觉醒和转职配置。</param>
        /// <param name="artifactArt">ArtifactArtCatalog，提供神器等级对应的属性。</param>
        /// <param name="project">Func，将英雄实例、模板、战力和生效套装转换成 T。</param>
        /// <param name="ct">CancellationToken，页面关闭时终止并丢弃部分结果。</param>
        /// <returns>Task&lt;T[]&gt;，按背包顺序返回所有实例对应的页面数据。</returns>
        private static async Task<T[]> BuildFormationRoster<T>(HeroInventoryItem[] heroes, EquipmentInventoryItem[] equipment,
            ArtifactInventoryItem[] artifacts, HomeHeroArt heroArt, ArtifactArtCatalog artifactArt,
            Func<HeroInventoryItem, HomeHeroArt.Hero, int, string[], T> project, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (heroes.Length == 0) return Array.Empty<T>();

            long budget = Stopwatch.Frequency / 500;
            long deadline = Stopwatch.GetTimestamp() + budget;
            var definitions = heroArt.heroes.ToDictionary(hero => hero.id, StringComparer.Ordinal);
            var pieces = new Dictionary<string, List<EquipmentPiece>>(StringComparer.Ordinal);
            for (int i = 0; i < equipment.Length; ++i)
            {
                var item = equipment[i];
                if (!string.IsNullOrEmpty(item.equippedHeroId))
                {
                    if (!pieces.TryGetValue(item.equippedHeroId, out var group))
                        pieces.Add(item.equippedHeroId, group = new List<EquipmentPiece>(6));
                    group.Add(item.ToPiece());
                }
                if ((i & 31) == 31 && Stopwatch.GetTimestamp() >= deadline)
                {
                    await Task.Yield();
                    ct.ThrowIfCancellationRequested();
                    deadline = Stopwatch.GetTimestamp() + budget;
                }
            }

            var wornArtifacts = new Dictionary<string, ArtifactInventoryItem>(StringComparer.Ordinal);
            for (int i = 0; i < artifacts.Length; ++i)
            {
                var item = artifacts[i];
                if (!string.IsNullOrEmpty(item.heroInstanceId)) wornArtifacts.Add(item.heroInstanceId, item);
                if ((i & 31) == 31 && Stopwatch.GetTimestamp() >= deadline)
                {
                    await Task.Yield();
                    ct.ThrowIfCancellationRequested();
                    deadline = Stopwatch.GetTimestamp() + budget;
                }
            }

            // 仅无穿戴时，当前成长公式的全部可变输入为模板、等级、星级和觉醒。不得跨快照复用。
            var barePower = new Dictionary<(string template, int level, int stars, int awakenings), int>();
            var rows = new T[heroes.Length];
            for (int i = 0; i < heroes.Length; ++i)
            {
                var hero = heroes[i];
                if (!definitions.TryGetValue(hero.templateId, out var definition))
                    throw new InvalidDataException("Missing owned hero growth.");
                pieces.TryGetValue(hero.instanceId, out var gear);
                wornArtifacts.TryGetValue(hero.instanceId, out var worn);
                var key = (hero.templateId, hero.level, hero.stars, hero.awakenings);
                var sets = Array.Empty<string>();
                bool bare = gear == null && worn == null && !hero.imprintSelf;
                if (!bare || !barePower.TryGetValue(key, out int power))
                {
                    var basis = OwnedHeroStats.BaseStats(hero, definition.growth, definition.awakeningSteps,
                        heroArt.GetSpecialty(hero.templateId));
                    if (basis == null) throw new InvalidDataException("Missing owned hero growth.");
                    if (bare)
                    {
                        power = OwnedHeroStats.CombatPower(basis, 0, 0);
                        barePower.Add(key, power);
                    }
                    else
                    {
                        var template = worn == null ? null : artifactArt.Catalog.Get(worn.templateId);
                        int level = worn?.level ?? 0;
                        IReadOnlyList<EquipmentPiece> equipped = gear;
                        var panel = OwnedHeroStats.Equipped(basis, equipped ?? Array.Empty<EquipmentPiece>(),
                            template?.AttackAt(level) ?? 0, template?.HealthAt(level) ?? 0,
                            OwnedHeroStats.Focus(definition,hero.imprintSelf,hero.imprintRank));
                        power = OwnedHeroStats.CombatPower(panel, template?.Stars ?? 0, level);
                        if (gear != null) sets = EquipmentStatCalculator.ActiveSets(gear).Keys.ToArray();
                    }
                }
                rows[i] = project(hero, definition, power, sets);
                if ((i & 15) == 15 && i + 1 < heroes.Length && Stopwatch.GetTimestamp() >= deadline)
                {
                    await Task.Yield();
                    ct.ThrowIfCancellationRequested();
                    deadline = Stopwatch.GetTimestamp() + budget;
                }
            }
            ct.ThrowIfCancellationRequested();
            return rows;
        }
    }
}
