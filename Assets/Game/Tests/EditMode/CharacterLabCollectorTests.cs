using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using YooAsset.Editor;

namespace AstralOath.Client.Tests
{
    public sealed class CharacterLabCollectorTests
    {
        [Test]
        public void EveryManifestAddressHasAnExactCanonicalCollectorAndRules()
        {
            var entries = (JArray)typeof(CharacterLabAssets).GetMethod("ReadEntries", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { CharacterLabAssets.ManifestPath });
            var expected = (Dictionary<string, string>)typeof(CharacterLabAssets).GetMethod("AddressMap", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { entries });
            Assert.That(entries.Count, Is.GreaterThan(0), "The real source manifest must be loaded.");
            var package = AssetBundleCollectorSettingData.Setting.Packages.Single(item => item.PackageName == "CharacterLab");
            var group = package.Groups.Single(item => item.GroupName == "CharacterLabAssets");
            var actual = group.Collectors.GroupBy(item => item.CollectPath, StringComparer.Ordinal)
                .ToDictionary(items => items.Key, items => items.ToArray(), StringComparer.Ordinal);
            var errors = new List<string>();
            CharacterLabAddressRule.Invalidate();
            var comparison = UnityEngine.Application.platform == UnityEngine.RuntimePlatform.WindowsEditor
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            foreach (var pair in expected)
            {
                string path = AssetNamePaths.Resolve(pair.Key);
                string guid = UnityEditor.AssetDatabase.AssetPathToGUID(path);
                if (string.IsNullOrEmpty(guid)) { errors.Add("Missing native asset: " + path); continue; }
                if (!actual.TryGetValue(path, out var collectors)) { errors.Add("Missing collector: " + path); continue; }
                if (collectors.Length != 1) { errors.Add("Duplicate canonical collectors: " + path); continue; }
                var collector = collectors[0];
                if (collector.CollectorGUID != guid || !string.Equals(UnityEditor.AssetDatabase.GUIDToAssetPath(collector.CollectorGUID), path, comparison))
                    errors.Add("Collector GUID/path mismatch: " + path + " expected=" + guid + " stored=" + collector.CollectorGUID + " guidPath=" + UnityEditor.AssetDatabase.GUIDToAssetPath(collector.CollectorGUID));
                if (collector.AddressRuleName != nameof(CharacterLabAddressRule)) errors.Add("Address rule mismatch: " + path);
                if (collector.PackRuleName != nameof(CharacterLabPackRule)) errors.Add("Pack rule mismatch: " + path);
                string address = new CharacterLabAddressRule().GetAssetAddress(new AddressRuleData(path,
                    collector.CollectPath, group.GroupName, collector.UserData));
                if (address != pair.Value) errors.Add("Runtime address mismatch: " + path);
            }
            TestContext.WriteLine("manifest=" + entries.Count + " expectedAddresses=" + expected.Count +
                " collectors=" + group.Collectors.Count + " errors=" + errors.Count);
            Assert.That(errors, Is.Empty, "Every public source address must have its own exact collector. " + errors.Count +
                " mismatches:\n" + string.Join("\n", errors.Take(30)));
        }
    }
}
