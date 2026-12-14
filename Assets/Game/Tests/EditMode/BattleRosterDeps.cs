using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using YooAsset.Editor;

namespace AstralOath.Client.Tests
{
    // Metadata/file inspection only: no scene open, no full-roster LoadAssetAtPath.
    public sealed class BattleRosterDeps
    {
        private const string Scene = "Assets/Game/Modules/BattleScene/Scenes/BattleScene.unity";
        private const string Index = "Assets/Game/Modules/BattleScene/Configs/BattleRoster.json";
        private const string Lab = "Assets/Game/Modules/CharacterLab/Configs/Catalog.json";
        private const string Manifest = "Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json";
        private const string Catalog = "Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json";
        private static JObject Read(string path) => JObject.Parse(File.ReadAllText(path));

        private static string FeedbackSource(JToken row)
        {
            const string root = "SevenEpicRaw/";
            var key = (string)row["source"];
            Assert.That(key, Does.StartWith(root));
            return string.Join("/", key.Substring(root.Length).Split('/').Select(Uri.UnescapeDataString));
        }

        [Test]
        public void BattleSceneDoesNotDependOnEveryCharactersCutinFrames()
        {
            var cutins = AssetDatabase.GetDependencies(Scene, true)
                .Where(path => path.Contains("/CharacterPresentation/") && path.Contains("/Effects/Cut/") && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).ToArray();
            Assert.That(cutins, Is.Empty, "A hidden staged scene must not eagerly materialize any character's cut-in frame set. First: " + string.Join(", ", cutins.Take(3)));
            var serialized = File.ReadAllText(Scene);
            var staleActorSources = Regex.Matches(serialized, @"propertyPath: (?:skeleton|atlas|page)\r?\n      value:[^\r\n]*\r?\n      objectReference: \{fileID: (?!0\})[^\r\n]+")
                .Cast<Match>().Select(match => match.Value).ToArray();
            Assert.That(staleActorSources, Is.Empty, "Nested actor prefab overrides must also drop authored model handles, retaining their IDs/layout.");
        }

        [Test]
        public void LightIndexRetainsEveryCatalogHeroWithoutObjectReferences()
        {
            Assert.That(File.Exists(Index), Is.True, "Generate the light roster index in the isolated candidate project.");
            var index = Read(Index);
            var expected = Read(Catalog)["heroes"].Select(row => (string)row["id"]).ToArray();
            Assert.That(expected, Is.Not.Empty, "The generated index must cover the current battle source roster.");
            Assert.That(index["heroes"].Select(row => (string)row["id"]), Is.EquivalentTo(expected));
            Assert.That((int)index["schemaVersion"], Is.EqualTo(1));
            Assert.That((string)index["sharedAddress"], Is.EqualTo("battle/roster/shared"));
            foreach (var row in index["heroes"])
            {
                Assert.That((string)row["address"], Is.EqualTo("battle/roster/" + (string)row["id"]));
                Assert.That((string)row["path"], Does.EndWith(".asset"));
            }
            Assert.That(Regex.IsMatch(File.ReadAllText(Index), @"guid:\s*[0-9a-f]{32}"), Is.False);
            Assert.That(AssetDatabase.GetDependencies(Index, true).Any(path => path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)), Is.False);
        }

        [Test]
        public void EveryHeroPackRetainsAllAuthoredGraphsModelsFormsAndCutinFrames()
        {
            Assert.That(File.Exists(Index), Is.True, "Missing generated per-hero packs and light index.");
            var index = Read(Index);
            var paths = Read(Manifest)["entries"].ToDictionary(row => (string)row["address"], row => (string)row["path"], StringComparer.Ordinal);
            var characters = Read(Lab)["characters"].ToDictionary(row => (string)row["id"], StringComparer.Ordinal);
            var common = Read("Assets/Game/Modules/BattleScene/Res/Effects/ActionFeedback/Source.json")["files"]
                .Select(row => FeedbackSource(row)).ToHashSet(StringComparer.Ordinal);
            foreach (var row in index["heroes"])
            {
                string id = (string)row["id"], packPath = (string)row["path"];
                Assert.That(File.Exists(packPath), Is.True, id);
                var refs = Regex.Matches(File.ReadAllText(packPath), @"guid: ([0-9a-f]{32})")
                    .Cast<Match>().Select(match => match.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
                var expected = new HashSet<string>(StringComparer.Ordinal);
                var character = characters[id];
                Skeleton((string)character["battleSkeletonAddress"]);
                foreach (var form in character["statusForms"] ?? new JArray()) Skeleton((string)form["modelAddress"]);
                foreach (var skill in character["skills"])
                {
                    string address = (string)skill["graphAddress"];
                    Add(address);
                    foreach (var asset in Read(paths[address])["assets"].Where(IsBattleAsset))
                    {
                        // Existing BattleActionFeedbackAssets.AppendTo replaces these source keys
                        // with the authoritative shared import. Its full closure is checked separately.
                        if (common.Contains((string)asset["source"])) continue;
                        string kind = (string)asset["type"], dependency = (string)asset["address"];
                        if (kind == "skeleton") Skeleton(dependency);
                        else
                        {
                            Add(dependency);
                            if (kind == "cutin") foreach (var frame in Read(paths[dependency])["frames"]) Add((string)frame["address"]);
                        }
                    }
                }
                Assert.That(expected.Except(refs), Is.Empty, "Missing original dependency in " + id + ". No animation/frame may be dropped to fix memory.");

                void Add(string address)
                {
                    Assert.That(paths.ContainsKey(address), Is.True, id + ": " + address);
                    string guid = AssetDatabase.AssetPathToGUID(paths[address]);
                    Assert.That(guid, Is.Not.Empty, paths[address]);
                    expected.Add(guid);
                }
                void Skeleton(string address)
                {
                    var descriptor = Read(paths[address]);
                    Add((string)descriptor["jsonAddress"]);
                    if (!string.IsNullOrWhiteSpace((string)descriptor["atlasAddress"])) Add((string)descriptor["atlasAddress"]);
                    foreach (var page in descriptor["pages"]) Add((string)page["address"]);
                }
            }
        }

        [Test]
        public void SharedPackRetainsEveryExistingActionFeedbackSourceAndThreeCinematicBackgrounds()
        {
            Assert.That(File.Exists(Index), Is.True, "Missing generated shared feedback pack.");
            string shared = File.ReadAllText((string)Read(Index)["sharedPath"]);
            const string root = "Assets/Game/Modules/BattleScene/Res/Effects/ActionFeedback/";
            foreach (var row in Read(root + "Source.json")["files"])
            {
                string source = FeedbackSource(row);
                if (source.EndsWith(".atlas", StringComparison.Ordinal)) continue;
                Assert.That(shared, Does.Contain("source: " + source), source);
                var paths = new List<string> { root + (string)row["asset"] };
                if (source.EndsWith(".scsp", StringComparison.Ordinal))
                {
                    paths.Add(root + (string)row["dependencies"][0]);
                    paths.AddRange(row["pages"].Select(page => root + (string)page["asset"]));
                }
                foreach (string path in paths)
                {
                    string guid = AssetDatabase.AssetPathToGUID(path);
                    Assert.That(guid, Is.Not.Empty, path);
                    Assert.That(shared, Does.Contain("guid: " + guid), source + ": " + path);
                }
            }
            for (int number = 1; number <= 3; number++) Assert.That(shared, Does.Contain("source: effect/bg_hatch_" + number + ".png"));
        }

        [Test]
        public void RosterCollectorsUseIndependentPacksAndExposeTheLightIndex()
        {
            var package = AssetBundleCollectorSettingData.Setting.Packages.Single(row => row.PackageName == "Foundation");
            var group = package.Groups.SingleOrDefault(row => row.GroupName == "BattleRoster");
            Assert.That(group, Is.Not.Null, "Per-match packs must be available from the supplied current/archive package.");
            var expectedPaths = new List<string> { Index };
            var index = Read(Index);
            expectedPaths.Add((string)index["sharedPath"]);
            expectedPaths.AddRange(index["heroes"].Select(row => (string)row["path"]));
            Assert.That(group.Collectors.Select(row => row.CollectPath), Is.EquivalentTo(expectedPaths));
            Assert.That(group.Collectors.All(row => row.PackRuleName == nameof(PackSeparately)), Is.True);
            Assert.That(group.Collectors.All(row => row.AddressRuleName == "BattleRosterRule"), Is.True);
        }

        private static bool IsBattleAsset(JToken item)
        {
            string source = (string)item["source"], type = (string)item["type"];
            return type == "effect" || type == "particle" || type == "timeline" || type == "cutin" ||
                (type == "skeleton" && new[] { "model/", "effect/", "camera/", "spani/" }.Any(prefix => source.StartsWith(prefix, StringComparison.Ordinal))) ||
                (type == "texture" && source.StartsWith("particle/", StringComparison.Ordinal));
        }
    }
}
