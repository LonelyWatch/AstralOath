using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SourceNameTests
    {
        private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
        private static Type RuntimeType => RequiredType("AstralOath.Client.Common.SourceAssetKey, AstralOath.Client.Common");
        private static Type EditorType => RequiredType("AstralOath.Editor.AssetNamePaths, AstralOath.Client.Editor");

        private static Type RequiredType(string name)
        {
            var type = Type.GetType(name);
            Assert.That(type, Is.Not.Null, "The explicit source-name bridge must exist: " + name);
            return type;
        }

        private static object Call(Type type, string method, object instance, params object[] args)
        {
            var flags = BindingFlags.Public | BindingFlags.NonPublic | (instance == null ? BindingFlags.Static : BindingFlags.Instance);
            var member = type.GetMethod(method, flags);
            Assert.That(member, Is.Not.Null, type.Name + "." + method + " contract is missing");
            try { return member.Invoke(instance, args); }
            catch (TargetInvocationException error) when (error.InnerException != null) { throw error.InnerException; }
        }

        private static object ParseNames(string json) => Call(RuntimeType, "Parse", null, json);
        private static object ParsePaths(string json) => Call(EditorType, "Parse", null, json);
        private static string MapPath(object map, string method, string value) => (string)Call(map.GetType(), method, map, value);
        private static string PathJson(string from, string to) => "{\"PathMoves\":[{\"From\":\"" + from + "\",\"To\":\"" + to + "\"}],\"SourceNames\":[]}";

        [TearDown]
        public void ReleasePrivateTestState()
        {
            Type.GetType("AstralOath.Client.Common.SourceAssetKey, AstralOath.Client.Common")?.GetMethod("Reset", PrivateStatic)?.Invoke(null, null);
            Type.GetType("AstralOath.Editor.AssetNamePaths, AstralOath.Client.Editor")?.GetMethod("Reset", PrivateStatic)?.Invoke(null, null);
        }

        [Test]
        public void RuntimeMapUsesExplicitCanonicalToOriginalIdentity()
        {
            var names = (IDictionary<string, string>)ParseNames("{\"Entries\":[{\"Name\":\"HeroLevel0\",\"Source\":\"hero_lv_0\"}]}");
            Assert.That(names["HeroLevel0"], Is.EqualTo("hero_lv_0"));
            Assert.That(names.Count, Is.EqualTo(1));
        }

        [Test]
        public void MissingRuntimeTableHasAnEmptyMap()
        {
            Assert.That(((IDictionary<string, string>)ParseNames(null)).Count, Is.Zero);
        }

        [TestCase("{\"Entries\":[{\"Name\":\"HeroIcon\",\"Source\":\"one\"},{\"Name\":\"HeroIcon\",\"Source\":\"two\"}]}")]
        [TestCase("{\"Entries\":[{\"Name\":\"UIIcon\",\"Source\":\"one\"},{\"Name\":\"UiIcon\",\"Source\":\"two\"}]}")]
        [TestCase("{\"Entries\":[{\"Name\":\"HeroIcon\",\"Source\":\"\"}]}")]
        [TestCase("{\"Entries\":[{\"Name\":\"HeroIcon\",\"Source\":\"folder/icon\"}]}")]
        [TestCase("{\"Entries\":[{\"Name\":\"hero_icon\",\"Source\":\"old\"}]}")]
        [TestCase("{\"Entries\":[{\"Name\":\"HeroNameLongerThanTwenty\",\"Source\":\"old\"}]}")]
        [TestCase("{}")]
        [TestCase("not JSON")]
        public void InvalidRuntimeNamesAndAmbiguityAreRejected(string json)
        {
            Assert.Throws<FormatException>(() => ParseNames(json));
        }

        [Test]
        public void RuntimeResolveAndObjectUseReadOnlyCachedMapAndKeepUnknownNames()
        {
            var type = RuntimeType;
            var cache = type.GetField("names", PrivateStatic);
            Assert.That(cache, Is.Not.Null);
            cache.SetValue(null, ParseNames("{\"Entries\":[{\"Name\":\"HeroIcon\",\"Source\":\"cm_icon_hero\"}]}"));
            Assert.That(Call(type, "Resolve", null, "HeroIcon"), Is.EqualTo("cm_icon_hero"));
            Assert.That(Call(type, "Resolve", null, "Unmapped"), Is.EqualTo("Unmapped"));
            Assert.That(Call(type, "Resolve", null, ""), Is.EqualTo(""));
            Assert.That(Call(type, "Resolve", null, new object[] { null }), Is.Null);
            var sample = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("HeroIcon"));
            try
            {
                Assert.That(Call(type, "Of", null, sample), Is.EqualTo("cm_icon_hero"));
                Assert.That(Call(type, "Of", null, new object[] { null }), Is.EqualTo(string.Empty));
            }
            finally { Object.DestroyImmediate(sample); }
        }

        [Test]
        public void RuntimeCacheResetsAtSubsystemRegistrationWithoutPublicMutableInjection()
        {
            var type = RuntimeType;
            var reset = type.GetMethod("Reset", PrivateStatic);
            Assert.That(reset, Is.Not.Null);
            var attribute = reset.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>();
            Assert.That(attribute, Is.Not.Null);
            Assert.That(attribute.loadType, Is.EqualTo(RuntimeInitializeLoadType.SubsystemRegistration));
            type.GetField("names", PrivateStatic).SetValue(null, ParseNames("{\"Entries\":[]}"));
            reset.Invoke(null, null);
            Assert.That(type.GetField("names", PrivateStatic).GetValue(null), Is.Null);
            Assert.That(type.GetFields(BindingFlags.Public | BindingFlags.Static), Is.Empty);
            Assert.That(type.GetProperties(BindingFlags.Public | BindingFlags.Static), Is.Empty);
        }

        [Test]
        public void ProjectPathsUseExactAndLongestDirectoryPrefixInBothDirections()
        {
            var map = ParsePaths("{\"PathMoves\":[{\"From\":\"Assets/old folder\",\"To\":\"Assets/NewFolder\"},{\"From\":\"Assets/old folder/long child\",\"To\":\"Assets/NewFolder/LongChild\"},{\"From\":\"Assets/old folder/long child/icon_bad.png\",\"To\":\"Assets/NewFolder/LongChild/IconBad.png\"}],\"SourceNames\":[]}");
            Assert.That(MapPath(map, "Resolve", "Assets/old folder/long child/icon_bad.png"), Is.EqualTo("Assets/NewFolder/LongChild/IconBad.png"));
            Assert.That(MapPath(map, "Resolve", "Assets/old folder/long child/Other.png"), Is.EqualTo("Assets/NewFolder/LongChild/Other.png"));
            Assert.That(MapPath(map, "Original", "Assets/NewFolder/LongChild/IconBad.png"), Is.EqualTo("Assets/old folder/long child/icon_bad.png"));
            Assert.That(MapPath(map, "Original", "Assets/NewFolder/LongChild/Other.png"), Is.EqualTo("Assets/old folder/long child/Other.png"));
            Assert.That(MapPath(map, "Resolve", "Assets/old folders/Other.png"), Is.EqualTo("Assets/old folders/Other.png"));
        }

        [Test]
        public void NewProjectPathsAreIdempotentAndSeparatorsAreNormalized()
        {
            var map = ParsePaths(PathJson("Assets/old folder", "Assets/NewFolder"));
            string canonical = MapPath(map, "Resolve", "Assets\\old folder\\Icon.png");
            Assert.That(canonical, Is.EqualTo("Assets/NewFolder/Icon.png"));
            Assert.That(MapPath(map, "Resolve", canonical), Is.EqualTo(canonical));
            Assert.That(MapPath(map, "Original", "Assets\\NewFolder\\Icon.png"), Is.EqualTo("Assets/old folder/Icon.png"));
        }

        [Test]
        public void MissingEditorMapPreservesNormalizedProjectPath()
        {
            var map = ParsePaths(null);
            Assert.That(MapPath(map, "Resolve", "Assets\\UI\\Old.png"), Is.EqualTo("Assets/UI/Old.png"));
            Assert.That(MapPath(map, "Original", "Assets/UI/Old.png"), Is.EqualTo("Assets/UI/Old.png"));
        }

        [TestCase("{\"PathMoves\":[{\"From\":\"Assets/One\",\"To\":\"Assets/New\"},{\"From\":\"Assets/One\",\"To\":\"Assets/Other\"}],\"SourceNames\":[]}")]
        [TestCase("{\"PathMoves\":[{\"From\":\"Assets/One\",\"To\":\"Assets/New\"},{\"From\":\"Assets/Two\",\"To\":\"Assets/New\"}],\"SourceNames\":[]}")]
        [TestCase("{\"PathMoves\":[{\"From\":\"Assets/One\",\"To\":\"../Escape\"}],\"SourceNames\":[]}")]
        [TestCase("{\"PathMoves\":[{\"From\":\"D:/External\",\"To\":\"Assets/New\"}],\"SourceNames\":[]}")]
        [TestCase("{\"PathMoves\":[{\"From\":\"Assets/One\",\"To\":\"Assets/Two\"},{\"From\":\"Assets/Two\",\"To\":\"Assets/One\"}],\"SourceNames\":[]}")]
        [TestCase("{}")]
        public void InvalidProjectPathMapsAreRejected(string json)
        {
            Assert.Throws<FormatException>(() => ParsePaths(json));
        }

        [Test]
        public void EditorConfigPathIsRelativeToTheActualUnityProject()
        {
            string actual = (string)Call(EditorType, "ConfigPath", null);
            string expected = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Config", "NameMap.json").Replace('\\', '/');
            Assert.That(actual, Is.EqualTo(expected));
        }

        [Test]
        public void EditorCacheInvalidatesOnTimestampLengthAndMissingFile()
        {
            string project = Directory.GetParent(Application.dataPath).FullName;
            string directory = Path.Combine(project, ".artifacts", "SourceNameTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string file = Path.Combine(directory, "NameMap.json");
            try
            {
                var absent = Call(EditorType, "ReadMap", null, file);
                Assert.That(MapPath(absent, "Resolve", "Assets/Old"), Is.EqualTo("Assets/Old"));
                File.WriteAllText(file, PathJson("Assets/Old", "Assets/New"));
                var first = Call(EditorType, "ReadMap", null, file);
                Assert.That(MapPath(first, "Resolve", "Assets/Old"), Is.EqualTo("Assets/New"));
                DateTime changed = File.GetLastWriteTimeUtc(file).AddSeconds(2);
                File.WriteAllText(file, PathJson("Assets/Old", "Assets/Alt"));
                File.SetLastWriteTimeUtc(file, changed);
                var second = Call(EditorType, "ReadMap", null, file);
                Assert.That(MapPath(second, "Resolve", "Assets/Old"), Is.EqualTo("Assets/Alt"));
                File.WriteAllText(file, PathJson("Assets/Old", "Assets/Longer"));
                File.SetLastWriteTimeUtc(file, changed);
                var third = Call(EditorType, "ReadMap", null, file);
                Assert.That(MapPath(third, "Resolve", "Assets/Old"), Is.EqualTo("Assets/Longer"));
                File.Delete(file);
                var removed = Call(EditorType, "ReadMap", null, file);
                Assert.That(MapPath(removed, "Resolve", "Assets/Old"), Is.EqualTo("Assets/Old"));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
    }
}
