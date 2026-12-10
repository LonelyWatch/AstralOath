using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using UnityEngine;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using YooAsset.Editor;

namespace AstralOath.Editor.Tests
{
    public sealed class HeroUiContractTests
    {
        [TestCase("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset")]
        [TestCase("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset")]
        public void CatalogDoesNotRetainIndividualCharacterArt(string catalog)
        {
            Assert.That(AssetDatabase.LoadMainAssetAtPath(catalog), Is.Not.Null, catalog);
            var heavy = AssetDatabase.GetDependencies(catalog, true)
                .Where(path => path.Contains("/CharacterPresentation/Res/Characters/")
                    || path.Contains("/Textures/Draft/Heroes/")
                    || path.Contains("/Textures/Hud/Faces/")).ToArray();
            Assert.That(heavy.Length, Is.Zero, string.Join("\n", heavy.Take(12)));
        }

        [Test]
        public void AllHeroUsesAndMetadataSkillsResolveToTheirSourceAssets()
        {
            const string indexPath = "Assets/Game/Modules/CharacterPresentation/Res/Ui/Index.json";
            const string faces = "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Faces/";
            const string cards = "Assets/Game/Modules/Arena/Res/Textures/Draft/Heroes/";
            var index = CharacterArtIndex.Parse(File.ReadAllText(indexPath));
            var catalog = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText("Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json"));
            var home = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var skills = catalog.skills.ToLookup(s => s.heroId);
            var metadata = home.heroes.ToDictionary(h => h.id);
            var assets = AssetBundleCollectorSettingData.Setting.BeginCollect("Foundation", true, false).CollectAssets;
            var byPath = assets.ToDictionary(a => a.AssetInfo.AssetPath, StringComparer.OrdinalIgnoreCase);
            var byBundle = assets.ToLookup(a => a.BundleName, StringComparer.Ordinal);
            var addressed = assets.Where(a => a.CollectorType == ECollectorType.MainAssetCollector &&
                a.Address.StartsWith("character/ui/", StringComparison.Ordinal)).ToDictionary(a => a.Address, a => a.AssetInfo.AssetPath);
            string SpriteAddress(string logical) => "character/ui/sprite/" + NameAssetDb.AssetPathToGUID(logical);
            var expectedAddresses = new HashSet<string> {"character/ui/index"};
            foreach (var row in catalog.heroes)
            {
                var hero = index.Get(row.id);
                string list = SpriteAddress(faces + row.id + "_s.png");
                string card = SpriteAddress(cards + row.id + "_l.png");
                string detail = SpriteAddress(cards + row.id + "_fu.png");
                Assert.That(hero.cardAddress, Is.EqualTo(card), row.id);
                Assert.That(hero.wideAddress, Is.EqualTo(SpriteAddress(faces + row.id + "_su.png")), row.id);
                Assert.That(hero.detailAddress, Is.EqualTo(detail.EndsWith("/") ? card : detail), row.id);
                var groupBundle = byPath[addressed[list]].BundleName;
                foreach (string standalone in new[] {card, hero.wideAddress, hero.detailAddress}.Distinct())
                {
                    var bundle = byPath[addressed[standalone]].BundleName;
                    Assert.That(bundle, Is.Not.EqualTo(groupBundle), standalone);
                    Assert.That(byBundle[bundle].Count(), Is.EqualTo(1), standalone);
                }
                expectedAddresses.UnionWith(new[] {list, card, hero.wideAddress, hero.detailAddress, hero.thumbnailGroupAddress,
                    hero.modelAddress, hero.portraitAddress});
                var group = AssetDatabase.LoadAssetAtPath<CharacterThumbGroup>(addressed[hero.thumbnailGroupAddress]);
                var thumb = group.heroes.Single(h => h.id == row.id);
                Assert.That(AssetDatabase.GetAssetPath(thumb.sprite), Is.EqualTo(addressed[list]).IgnoreCase, row.id);
                var variants = new Dictionary<(string,string),string>();
                foreach (var skill in skills[row.id])
                {
                    void Track(string variant, string path)
                    {
                        if (string.IsNullOrEmpty(path)) return;
                        string address = SpriteAddress(path);
                        variants.Add((skill.id,variant), address);
                        expectedAddresses.Add(address);
                    }
                    Track("normal", skill.iconAsset); Track("speedUp", skill.speedUpIconAsset); Track("alternate", skill.alternateIconAsset);
                }
                Assert.That(hero.skills.ToDictionary(s => (s.id,s.variant), s=>s.address), Is.EquivalentTo(variants), row.id);
                Assert.That(metadata[row.id].skills.Select(s=>s.id),
                    Is.EqualTo(skills[row.id].Where(s=>!s.hidden).OrderBy(s=>s.slot).Select(s=>s.id)), row.id);
            }
            Assert.That(addressed.Keys, Is.EquivalentTo(expectedAddresses));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MovedAtlasRejectsChangedContentsOrImporterBeforeGenerating(bool changedMeta)
        {
            const string source = "Assets/Game/Modules/Arena/Res/Atlas/DraftHeroes.spriteatlasv2";
            const string atlas = "Assets/Game/Modules/CharacterPresentation/Res/Characters/C1001/Ui/Atlas/Skills.spriteatlasv2";
            const string guid = "b08ad9fb13f314c42b691335a264bcf6";
            Assert.That(AssetDatabase.GUIDToAssetPath(guid), Is.EqualTo(atlas));
            string Hash(string path)
            {
                using var sha = SHA256.Create();
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
            }
            string mismatch = new string('0', 64);
            var moved = new { sourcePath = source, destinationPath = atlas, expectedGUID = guid,
                expectedSourceSHA256 = changedMeta ? Hash(atlas) : mismatch,
                expectedSourceMetaSHA256 = changedMeta ? mismatch : Hash(atlas + ".meta") };
            // A second, invalid destination stops validation even with the old
            // implementation. Neither outcome can move assets or run the author.
            var stop = new { sourcePath = source, destinationPath = "invalid", expectedGUID = new string('f', 32),
                expectedSourceSHA256 = mismatch, expectedSourceMetaSHA256 = mismatch };
            string file = Path.GetTempFileName();
            try
            {
                File.WriteAllText(file, JsonConvert.SerializeObject(new { moves = new[] { moved, stop } }));
                var error = Assert.Throws<InvalidDataException>(() => HeroUiAuthor.MigrateReviewedPlan(file));
                Assert.That(error.Message, Does.Contain(atlas));
            }
            finally { File.Delete(file); }
        }

        [Test]
        public void PortraitAndModelOwnDistinctRawBundles()
        {
            var assets = AssetBundleCollectorSettingData.Setting.BeginCollect("Foundation", false, false).CollectAssets
                .ToDictionary(a => a.AssetInfo.AssetPath, StringComparer.OrdinalIgnoreCase);
            foreach (var part in new[] {"Portrait", "Model"})
            {
                var root = "Assets/Game/Modules/CharacterPresentation/Res/Characters/C1001/";
                var art = AssetDatabase.LoadAssetAtPath<CharacterSkeletonArt>(root + "Ui/" + part + ".asset");
                Assert.That(art, Is.Not.Null);
                var members = new UnityEngine.Object[] {art.skeleton, art.atlas}.Concat(art.pages).ToArray();
                var bundles = members.Select(o => assets[AssetDatabase.GetAssetPath(o)].BundleName).Distinct().ToArray();
                Assert.That(bundles.Length, Is.EqualTo(1), part);
                foreach (var item in assets.Values.Where(a=>a.BundleName==bundles[0]))
                    Assert.That(item.AssetInfo.AssetPath, Does.Contain("/" + part + "/").IgnoreCase);
                Assert.That(art.pageNames, Is.Not.Empty);
                Assert.That(art.pageNames.Length, Is.EqualTo(art.pages.Length));
            }
        }

        [Test]
        public void PackedSharedSkillHasExactlyOneAddressableAtlasOwner()
        {
            const string sharedSkillGuid = "92600f9bb7e552ef9707afb242624ba4";
            string path = AssetDatabase.GUIDToAssetPath(sharedSkillGuid);
            Assert.That(path, Is.Not.Empty);
            var create = typeof(HotUpdateBuilder).GetMethod("CreateUiAtlasDependencies", BindingFlags.NonPublic | BindingFlags.Static);
            var group = (AssetBundleCollectorGroup)create.Invoke(null, null);
            var owners = group.Collectors.Where(item => item.CollectPath == path).ToArray();
            Assert.That(owners.Length, Is.EqualTo(1), path);
            Assert.That(owners[0].CollectorType, Is.EqualTo(ECollectorType.MainAssetCollector), path);
        }
    }
}
