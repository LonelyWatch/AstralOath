using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class NameTableTests
    {
        [TestCase("NodeLabels", "AstralOath.Client.Core.NodeLabel, AstralOath.Client.Core")]
        [TestCase("SourceKeys", "AstralOath.Client.Common.SourceAssetKey, AstralOath.Client.Common")]
        public void TheActualRuntimeIdentityTableHasNoAmbiguousOrChainedNames(string name, string typeName)
        {
            var json = Resources.Load<TextAsset>(name);
            Assert.That(json, Is.Not.Null, "The real player table must be included in Resources.");
            Parse(typeName, json.text);
        }

        [Test]
        public void TheEditorPhysicalPathTableIsPresentAndValidInThisProject()
        {
            var file = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Config", "NameMap.json");
            Assert.That(File.Exists(file), Is.True, "A mirrored project must carry its own map instead of reading another workspace.");
            Parse("AstralOath.Editor.AssetNamePaths, AstralOath.Client.Editor", File.ReadAllText(file));
        }

        private static void Parse(string typeName, string json)
        {
            var type = Type.GetType(typeName, true);
            var parse = type.GetMethod("Parse", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(parse, Is.Not.Null);
            try { Assert.That(parse.Invoke(null, new object[] { json }), Is.Not.Null); }
            catch (TargetInvocationException error) when (error.InnerException != null) { throw error.InnerException; }
        }
    }
}
