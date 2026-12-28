using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class HeroEquipmentBonusTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        [Test]
        public void FormationShowsTheActiveImprintOnlyAtItsCurrentRank()
        {
            var art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var hero=art.heroes.First(h=>h.id=="c1001");
            string Read(bool self,int rank)=>OwnedHeroStats.ImprintBonus(hero,self,rank);
            Assert.That(Read(true,0),Is.Null);
            Assert.That(Read(true,1),Is.EqualTo("生命值 +230"));
            Assert.That(Read(false,1),Is.EqualTo("生命值 +150"));
            Assert.That(Read(true,7),Is.EqualTo("生命值 +920"));
            Assert.That(Read(true,8),Is.Null);
        }

        /// <summary>构造大量同模板英雄，校验逐实例穿戴、预算让帧和关窗取消。无参数。</summary>
        /// <returns>IEnumerator，等待名册按帧返回并核对全部战力。</returns>
        [UnityEngine.TestTools.UnityTest, Timeout(15000)]
        public System.Collections.IEnumerator FormationRosterKeepsInstancesSeparateAndYieldsOnExpensiveWork()
        {
            var navigation = Assembly.Load("AstralOath.Client.FoundationDemo")
                .GetType("AstralOath.Client.FoundationDemo.StartupNavigation", true);
            var build = navigation.GetMethod("BuildFormationRoster", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(build, Is.Not.Null, "配队应通过同一条可让帧的路径直接生成所需名册。");
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var catalog = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var template = catalog.Catalog.Templates.First();
            var definition = art.heroes.First(h => h.id == "c1001");
            var heroes = Enumerable.Range(0, 512).Select(i => new HeroInventoryItem
            {
                instanceId = "copy" + i, templateId = definition.id, level = 20 + i % 3,
                stars = 3 + i / 12 % 2, awakenings = i / 24 % 2
            }).ToArray();
            heroes[4].imprintRank=1;
            heroes[4].imprintUnlocked=heroes[4].imprintSelf=true;
            heroes[7].imprintRank=1;
            var gear = Enumerable.Range(0, 4).Select(i => new EquipmentInventoryItem
            {
                instanceId = "gear" + i, equippedHeroId = heroes[0].instanceId, setId = "speed",
                mainStat = Stat("attack", 10), substats = Array.Empty<EquipmentStatValue>()
            }).ToArray();
            var worn = new[] { new ArtifactInventoryItem { heroInstanceId = heroes[3].instanceId, templateId = template.Id } };
            int visited = 0;
            // 收集战力。hero 是英雄实例，row 为模板，power 为整数战力，sets 为生效套装数组。返回 int 战力。
            Func<HeroInventoryItem, HomeHeroArt.Hero, int, string[], int> collect = (hero, row, power, sets) =>
            {
                Assert.That(hero, Is.SameAs(heroes[visited++]));
                Assert.That(row, Is.SameAs(definition));
                CollectionAssert.AreEqual(hero == heroes[0] ? new[] { "speed" } : Array.Empty<string>(), sets);
                return power;
            };
            var method = build.MakeGenericMethod(typeof(int));
            var task = (Task<int[]>)method.Invoke(null, new object[] { heroes, gear, worn, art, catalog, collect, CancellationToken.None });
            while (!task.IsCompleted) yield return null;
            var result = task.GetAwaiter().GetResult();
            Assert.That(result.Length, Is.EqualTo(heroes.Length));
            for (int i = 0; i < heroes.Length; ++i)
            {
                var basis = OwnedHeroStats.BaseStats(heroes[i], definition.growth, definition.awakeningSteps, art.GetSpecialty(definition.id));
                var pieces = i == 0 ? gear.Select(item => item.ToPiece()).ToArray() : Array.Empty<EquipmentPiece>();
                var panel = OwnedHeroStats.Equipped(basis, pieces, i == 3 ? template.AttackAt(0) : 0, i == 3 ? template.HealthAt(0) : 0);
                if(i==4) panel=new BattleStats(panel.Attack,panel.MaxHealth+230,panel.Defense,panel.Speed,
                    panel.CritChanceBp,panel.CritDamageBp,panel.EffectivenessBp,panel.EffectResistanceBp);
                Assert.That(result[i], Is.EqualTo(OwnedHeroStats.CombatPower(panel, i == 3 ? template.Stars : 0, 0)));
            }

            // 空快照不能残留前一次的英雄。只取战力，参数与 collect 一致，返回 int。
            Func<HeroInventoryItem, HomeHeroArt.Hero, int, string[], int> powerOnly = (_, __, power, ___) => power;
            var args = new object[] { Array.Empty<HeroInventoryItem>(), Array.Empty<EquipmentInventoryItem>(),
                Array.Empty<ArtifactInventoryItem>(), art, catalog, powerOnly, CancellationToken.None };
            task = (Task<int[]>)method.Invoke(null, args);
            while (!task.IsCompleted) yield return null;
            Assert.That(task.GetAwaiter().GetResult(), Is.Empty);

            // 用全模板空装快照对照原有逐实例计算，计时只记录差异，避免机器负载影响用例结果。
            var sample = Enumerable.Range(0, heroes.Length).Select(i =>
            {
                var row = art.heroes[i % art.heroes.Length];
                return new HeroInventoryItem { instanceId = heroes[i].instanceId, templateId = row.id,
                    level = 1, stars = row.growth.nativeStars };
            }).ToArray();
            args[0] = sample;
            var expected = new int[sample.Length];
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var index = art.heroes.ToDictionary(row => row.id, StringComparer.Ordinal);
            for (int i = 0; i < sample.Length; ++i)
            {
                var row = index[sample[i].templateId];
                var basis = OwnedHeroStats.BaseStats(sample[i], row.growth, row.awakeningSteps, art.GetSpecialty(row.id));
                var panel = OwnedHeroStats.Equipped(basis, Array.Empty<EquipmentPiece>(), 0, 0);
                expected[i] = OwnedHeroStats.CombatPower(panel, 0, 0);
                _ = EquipmentStatCalculator.ActiveSets(Array.Empty<EquipmentPiece>()).Keys.ToArray();
            }
            double previousMs = timer.Elapsed.TotalMilliseconds;
            timer.Restart();
            task = (Task<int[]>)method.Invoke(null, args);
            double firstMs = timer.Elapsed.TotalMilliseconds;
            bool yielded = !task.IsCompleted;
            while (!task.IsCompleted) yield return null;
            timer.Stop();
            CollectionAssert.AreEqual(expected, task.GetAwaiter().GetResult());
            UnityEngine.Debug.Log($"ASTRAL_ROSTER_COMPARISON heroes={sample.Length} templates={index.Count} " +
                $"previousMs={previousMs:F3} firstSliceMs={firstMs:F3} totalMs={timer.Elapsed.TotalMilliseconds:F3} yielded={yielded}");

            using var owner = new CancellationTokenSource();
            visited = 0;
            // 模拟一次较慢的首行绑定，参数与 collect 一致。返回 int 战力。
            Func<HeroInventoryItem, HomeHeroArt.Hero, int, string[], int> slow = (_, __, power, ___) =>
            {
                if (++visited == 1) Thread.Sleep(5);
                return power;
            };
            var pending = (Task<int[]>)method.Invoke(null, new object[] { heroes, gear, worn, art, catalog, slow, owner.Token });
            int beforeClose = visited;
            owner.Cancel();
            while (!pending.IsCompleted) yield return null;
            Assert.That(beforeClose, Is.InRange(1, heroes.Length - 1), "超过预算后应让出当前帧。");
            Assert.That(pending.IsCanceled, Is.True);
            Assert.That(visited, Is.EqualTo(beforeClose));
        }

        [Test]
        public void RosterPowerIncludesOwnedLevelGearSetAndArtifactExactlyOnce()
        {
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var growth = art.heroes.First(hero => hero.id=="c1001").growth;
            var owned = new HeroInventoryItem{instanceId="owned",templateId="c1001",level=1,stars=3};
            var initial = OwnedHeroStats.BaseStats(owned,growth);
            owned.level=30;
            var basis = OwnedHeroStats.BaseStats(owned,growth);
            Assert.That(basis.Attack,Is.GreaterThan(initial.Attack));
            var item = new EquipmentPiece("speed",new EquipmentStat("attack",10),Array.Empty<EquipmentStat>());
            var equipped = OwnedHeroStats.Equipped(basis,Enumerable.Repeat(item,4).ToArray(),12,62);
            Assert.That(equipped.Attack,Is.EqualTo(basis.Attack+52));
            Assert.That(equipped.MaxHealth,Is.EqualTo(basis.MaxHealth+62));
            Assert.That(equipped.Speed,Is.GreaterThan(basis.Speed));
            Assert.That(OwnedHeroStats.CombatPower(equipped,5,15),Is.EqualTo(CombatPowerCalculator.Calculate(equipped,5,15,0m,0m,0m)));
        }

        [Test]
        public void HeroBonusUsesCurrentEquipmentAndArtifactInsteadOfPreviousChange()
        {
            var instance = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"));
            using var equipmentApi = new EquipmentInventoryApi(new Uri("http://127.0.0.1:7728"), _ => Task.FromResult("unused"), CancellationToken.None);
            using var artifactApi = new ArtifactInventoryApi(new Uri("http://127.0.0.1:7728"), _ => Task.FromResult("unused"), CancellationToken.None);
            try
            {
                var map = instance.GetComponent<BindingMap>();
                var view = new HeroInventory();
                typeof(UIBaseView).GetMethod("Attach", Hidden).Invoke(view, new object[] { instance });
                var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                var artifactArt = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
                var binder = new HeroInventoryBinder(view, art, global::AstralOath.Editor.TestCharacterArt.Open(view.Root), new Text(), null, () => Task.CompletedTask,
                    artifactArt, artifactApi, equipmentApi: equipmentApi);
                var hero = new HeroInventoryItem { instanceId = "bonus-hero", templateId = "c1001", level = 30, stars = 3 };
                Set(binder, "selected", hero);
                Invoke(binder, "SetDetailStats");
                int plainAttack = int.Parse(map.Require<GameText>("detailStat_attack").text,CultureInfo.InvariantCulture);
                int plainHealth = int.Parse(map.Require<GameText>("detailStat_health").text,CultureInfo.InvariantCulture);
                var gear = Field(binder, "equipment");
                var artifacts = Field(binder, "artifacts");
                var template = artifactArt.Catalog.Templates.First();
                Set(artifacts, "snapshot", new ArtifactInventorySnapshot { artifacts = new[] {
                    new ArtifactInventoryItem { instanceId = "bonus-artifact", templateId = template.Id, heroInstanceId = hero.instanceId }
                }});
                var equipment = new EquipmentInventorySnapshot { version = 1, items = new[] {
                    new EquipmentInventoryItem { instanceId = "bonus-weapon", slot = "weapon", equippedHeroId = hero.instanceId,
                        setId = "critical", mainStat = Stat("attack", 100), substats = new[] { Stat("health", 200), Stat("healthPct", 1000), Stat("speed", 5), Stat("critDamageBp", 500) } },
                    new EquipmentInventoryItem { instanceId = "bonus-ring", slot = "ring", equippedHeroId = hero.instanceId,
                        setId = "critical", mainStat = Stat("defense", 20), substats = new[] { Stat("attackPct", 2000) } }
                }};
                Invoke(gear, "AcceptSnapshot", equipment);
                Invoke(binder, "SetDetailStats");
                Assert.That(map.Require<GameText>("detailStat_attack").text,
                    Is.EqualTo((plainAttack + plainAttack / 5 + 100 + template.AttackAt(0)).ToString(CultureInfo.InvariantCulture)));
                Assert.That(map.Require<GameText>("detailBonus_attack").text, Is.EqualTo((plainAttack / 5 + 100 + template.AttackAt(0)).ToString()));
                Assert.That(map.Require<GameText>("detailBonus_health").text, Is.EqualTo((plainHealth / 10 + 200 + template.HealthAt(0)).ToString()));
                Assert.That(map.Require<GameText>("detailBonus_defense").text, Is.EqualTo("20"));
                Assert.That(map.Require<GameText>("detailBonus_speed").text, Is.EqualTo("5"));
                Assert.That(map.Require<GameText>("detailBonus_critChance").text, Is.EqualTo("12%"), "The current two-piece set contributes to the total bonus.");
                Assert.That(map.Require<GameText>("detailBonus_critDamage").text, Is.EqualTo("5%"));
                Assert.That(map.Require<GameText>("detailBonus_effectiveness").gameObject.activeSelf, Is.False);
                Assert.That(map.Require<Image>("detailBonusArrow_attack").gameObject.activeSelf, Is.True);

                // Repainting and selecting another hero must derive from the current snapshots every time.
                Invoke(binder, "SetDetailStats");
                Assert.That(map.Require<GameText>("detailBonus_defense").text, Is.EqualTo("20"));
                Set(artifacts, "snapshot", null);
                Invoke(binder, "SetDetailStats");
                Assert.That(map.Require<GameText>("detailBonus_attack").gameObject.activeSelf, Is.False,
                    "An unknown artifact snapshot must not present an equipment-only attack value as the complete bonus.");
                Assert.That(map.Require<GameText>("detailBonus_health").gameObject.activeSelf, Is.False);
                Assert.That(map.Require<Image>("detailBonusArrow_attack").gameObject.activeSelf, Is.False);
                Assert.That(map.Require<GameText>("detailBonus_defense").gameObject.activeSelf, Is.True);
                Assert.That(map.Require<GameText>("detailBonus_defense").text, Is.EqualTo("20"));
                Assert.That(map.Require<GameText>("detailBonus_speed").text, Is.EqualTo("5"));
                Set(binder, "selected", new HeroInventoryItem { instanceId = "empty-hero", templateId = "c1001", level = 30, stars = 3 });
                Invoke(binder, "SetDetailStats");
                Assert.That(map.Require<GameText>("detailBonus_attack").gameObject.activeSelf, Is.False);
                Assert.That(map.Require<Image>("detailBonusArrow_attack").gameObject.activeSelf, Is.False);

                Set(binder, "selected", hero);
                Set(artifacts, "snapshot", new ArtifactInventorySnapshot { artifacts = Array.Empty<ArtifactInventoryItem>() });
                Invoke(gear, "AcceptSnapshot", new EquipmentInventorySnapshot { version = 2, items = Array.Empty<EquipmentInventoryItem>() });
                Invoke(binder, "SetDetailStats");
                Assert.That(map.Require<GameText>("detailBonus_attack").text, Is.Empty);
                Assert.That(map.Require<GameText>("detailBonus_attack").gameObject.activeSelf, Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        private static EquipmentStatValue Stat(string kind, int value) => new EquipmentStatValue { kind = kind, value = value };
        private static object Field(object owner, string name) => owner.GetType().GetField(name, Hidden).GetValue(owner);
        private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Hidden).SetValue(owner, value);
        private static void Invoke(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Hidden).Invoke(owner, args);
        private sealed class Text : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string locale) { }
            public void SelectVoice(string locale) { }
            public string Resolve(string key) => key;
        }
    }
}
