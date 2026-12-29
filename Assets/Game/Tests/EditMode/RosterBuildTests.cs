using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using AstralOath.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    // Read-only metadata/source policy: no scene open, asset import, or full-hero loading.
    public sealed class RosterBuildTests
    {
        private const string Index = "Assets/Game/Modules/BattleScene/Configs/BattleRoster.json";

        // 无参数，返回 void。挑衅也能由神器或怪物施加，不能依赖特定英雄上阵。
        [Test]
        public void ProvokeAnimationIsSharedAndOwnedByTheStatus()
        {
            var index = JObject.Parse(File.ReadAllText(Index));
            var shared = File.ReadAllText((string)index["sharedPath"]);
            var previous = File.ReadAllText((string)index["heroes"].Single(h => (string)h["id"] == "c5050")["path"]);
            foreach (string source in new[] { "effect/taunt_angry.cfx", "effect/angry_mark.scsp", "angry_mark.sct" })
            {
                Assert.That(Regex.Matches(shared, Regex.Escape(source)).Count, Is.EqualTo(1), source);
                Assert.That(previous, Does.Not.Contain(source));
            }
        }

        [TestCase("Curse", "stse_bleed", "target")]
        [TestCase("EffectResistanceUp", "stse_defense_up", "top")]
        [TestCase("HitChanceUp", "stse_accuracy_up", "top")]
        [TestCase("Torrent", "stse_attackpower_up", "top")]
        [TestCase("Fear", "stse_fear", "top")]
        [TestCase("Seal", "stse_dizzy", "top")]
        public void StatusGainUsesTheConfiguredEffectAndBone(string kind, string source, string bone)
        {
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleActionFeedback, AstralOath.Client.BattleScene", true);
            var method = type.GetMethod("StatusCue", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(method, Is.Not.Null);
            var status = Enum.Parse(method.GetParameters()[0].ParameterType, kind);
            Assert.That(method.Invoke(null, new[] { status }), Is.EqualTo((source, bone)));
        }

        [Test]
        public void CurseFeedbackLoadsWithItsCasterAndReusesSharedParticleTexture()
        {
            var index = JObject.Parse(File.ReadAllText(Index));
            string Pack(string id) => File.ReadAllText((string)index["heroes"].Single(row => (string)row["id"] == id)["path"]);
            string caster = Pack("c1096"), other = Pack("c1091"), shared = File.ReadAllText((string)index["sharedPath"]);
            foreach (string source in new[] { "effect/stse_bleed.cfx", "effect/stse_bleed.scsp", "effect/stse_bleed_pati.particle" })
            {
                Assert.That(Regex.Matches(caster, Regex.Escape("- source: " + source)).Count, Is.EqualTo(1), source);
                Assert.That(other, Does.Not.Contain("- source: " + source));
                Assert.That(shared, Does.Not.Contain("- source: " + source));
            }
            foreach (string source in new[] { "particle/pati_01.sct", "effect/stse_defense_up.cfx" })
            {
                Assert.That(Regex.Matches(shared, Regex.Escape("- source: " + source)).Count, Is.EqualTo(1), source);
                Assert.That(caster, Does.Not.Contain("- source: " + source));
                Assert.That(other, Does.Not.Contain("- source: " + source));
            }
        }

        [Test]
        public void GlennLoadsTheHitChanceCueAndSharesTheExistingAttackPowerCue()
        {
            var index = JObject.Parse(File.ReadAllText(Index));
            var glenn = index["heroes"].Single(row => (string)row["id"] == "c3103");
            var pack = File.ReadAllText((string)glenn["path"]);
            var common = File.ReadAllText((string)index["sharedPath"]);
            foreach (string source in new[] { "stse_accuracy_up.cfx", "stse_accuracy.scsp" })
                Assert.That(Regex.Matches(pack, Regex.Escape("- source: effect/" + source)).Count, Is.EqualTo(1), source);
            Assert.That(common, Does.Contain("- source: effect/stse_attackpower_up.cfx"));
            Assert.That(pack, Does.Not.Contain("- source: effect/stse_attackpower_up.cfx"));
        }

        [TestCase("c1104", "stse_fear.cfx", "stse_fear.scsp")]
        [TestCase("c5004", "stse_dizzy.cfx", "stse_dizzy.scsp")]
        public void HeroPackKeepsOneStatusCueWithItsSpineDependency(string heroId, string cue, string spine)
        {
            var index = JObject.Parse(File.ReadAllText(Index));
            var hero = index["heroes"].Single(row => (string)row["id"] == heroId);
            var pack = File.ReadAllText((string)hero["path"]);
            foreach (var source in new[] { cue, spine })
                Assert.That(Regex.Matches(pack, Regex.Escape("- source: effect/" + source)).Count, Is.EqualTo(1), source);
        }

        [TestCase("c5016", 1, "c_yupine_a01_skill_01", "c_yupine_a01_skill_02")]
        [TestCase("c1109", 3, "c_landy_skill_03", "c_landy_skill_02")]
        public void ActionVariantsKeepThePassiveSlotGraphInTheHeroPack(string heroId, int activeSlot, string main, string variant)
        {
            var skills = JObject.Parse(File.ReadAllText("Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json"))["skills"];
            string Graph(int slot) => (string)skills.Single(row => (string)row["id"] == $"{heroId}.s{slot}")["presentationId"];
            Assert.That(Graph(activeSlot), Is.EqualTo(main));
            Assert.That(Graph(2), Is.EqualTo(variant));
            var character = JObject.Parse(File.ReadAllText("Assets/Game/Modules/CharacterLab/Configs/Catalog.json"))["characters"]
                .Single(row => (string)row["id"] == heroId);
            var entries = JObject.Parse(File.ReadAllText("Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json"))["entries"];
            var pack = JObject.Parse(File.ReadAllText(Index))["heroes"].Single(row => (string)row["id"] == heroId);
            var source = File.ReadAllText((string)pack["path"]);
            foreach (string graph in new[] { main, variant })
            {
                string address = (string)character["skills"].Single(row => (string)row["id"] == graph)["graphAddress"];
                string path = (string)entries.Single(entry => (string)entry["address"] == address)["path"];
                string guid = AssetDatabase.AssetPathToGUID(path);
                Assert.That(guid, Is.Not.Empty, path);
                Assert.That(source, Does.Contain("fileID: 4900000, guid: " + guid), graph);
            }
        }

        [Test]
        public void GeneratedObjectNamesMatchPascalCaseFileStems()
        {
            var index = JObject.Parse(File.ReadAllText(Index));
            var failures = new List<string>();
            foreach (string path in index["heroes"].Select(row => (string)row["path"]).Prepend((string)index["sharedPath"]))
            {
                string expected = Path.GetFileNameWithoutExtension(path);
                string name = Regex.Match(File.ReadAllText(path), @"^  m_Name: ([^\r\n]*)", RegexOptions.Multiline).Groups[1].Value;
                if (name != expected || !Regex.IsMatch(name, @"^[A-Z][A-Za-z0-9]{0,19}$")) failures.Add(path + ": " + name);
            }
            Assert.That(failures, Is.Empty, "New project-owned ScriptableObjects must use the same PascalCase name as their files.");
        }

        [Test]
        public void SourcePlanIgnoresScenesAndPriorOutputsAndHasStableEnumerationOrder()
        {
            var type = Type.GetType("AstralOath.Client.BattleScene.Editor.BattleRosterPolicy, AstralOath.Client.BattleScene.Editor");
            Assert.That(type, Is.Not.Null, "Generation must rebuild its complete data from immutable catalogs/descriptors and an explicit shared source policy.");
            var method = type.GetMethod("BuildPlan", BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(Func<string, string>), typeof(Func<string, string>), typeof(Func<string, string, string[]>) }, null);
            Assert.That(method, Is.Not.Null, "The pure plan must use explicit source text/GUID/file readers, independent of previously generated assets.");
            var reads = new HashSet<string>(StringComparer.Ordinal);
            string Source(string path)
            {
                string physical = AssetNamePaths.Resolve(path);
                Assert.That(physical.Contains("/Res/Roster/") || physical.EndsWith("/Configs/BattleRoster.json", StringComparison.Ordinal) ||
                    physical.Contains("/Scenes/"), Is.False, "Generated scenes/index/packs cannot become authoritative source inputs: " + physical);
                reads.Add(physical);
                return File.ReadAllText(physical);
            }
            string Guid(string path)
            {
                Assert.That(path.Contains("/Res/Roster/") || path.EndsWith("/BattleRoster.json", StringComparison.Ordinal) || path.Contains("/Scenes/"), Is.False);
                string guid = AssetDatabase.AssetPathToGUID(path);
                Assert.That(guid, Is.Not.Empty, path);
                return guid;
            }
            Dictionary<string, string> Plan(bool reverse)
            {
                Func<string, string, string[]> files = (folder, pattern) =>
                {
                    Assert.That(folder.Contains("/Res/Roster") || folder.Contains("/Scenes"), Is.False);
                    var result = Directory.GetFiles(folder, pattern);
                    return reverse ? result.Reverse().ToArray() : result;
                };
                object value;
                try { value = method.Invoke(null, new object[] { (Func<string, string>)Source, (Func<string, string>)Guid, files }); }
                catch (TargetInvocationException error) when (error.InnerException != null)
                { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
                Assert.That(value, Is.InstanceOf<IEnumerable<KeyValuePair<string, string>>>());
                return ((IEnumerable<KeyValuePair<string, string>>)value).ToDictionary(row => row.Key, row => row.Value, StringComparer.Ordinal);
            }
            var first = Plan(false);
            var clean = Plan(true);
            Assert.That(first.Count, Is.EqualTo(JObject.Parse(Source("Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json"))["heroes"].Count() + 2), "Every configured hero, the shared closure and the light index are reconstructable.");
            Assert.That(clean.Keys, Is.EquivalentTo(first.Keys));
            foreach (var row in first)
            {
                Assert.That(clean[row.Key], Is.EqualTo(row.Value), "Source enumeration order changed generated data: " + row.Key);
                if (!row.Key.EndsWith(".asset", StringComparison.Ordinal)) continue;
                Assert.That(Regex.Match(row.Value, @"^  m_Name: ([^\r\n]*)", RegexOptions.Multiline).Groups[1].Value,
                    Is.EqualTo(Path.GetFileNameWithoutExtension(row.Key)), row.Key);
            }
            Assert.That(reads.Count, Is.GreaterThan(3), "A plan must read authored source catalogs and closures, not return a previously captured output dump.");
        }
    }
}
