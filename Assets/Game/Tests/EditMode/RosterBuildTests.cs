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
