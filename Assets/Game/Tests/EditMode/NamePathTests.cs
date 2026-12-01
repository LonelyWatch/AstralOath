using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AstralOath.Editor;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class NamePathTests
    {
        private const BindingFlags Private = BindingFlags.Static | BindingFlags.NonPublic;
        private readonly Dictionary<FieldInfo, object> previous = new Dictionary<FieldInfo, object>();
        private string projectRoot;

        [SetUp]
        public void InstallPrivateFixtureWithoutChangingTheProjectMap()
        {
            projectRoot = Directory.GetParent(Application.dataPath).FullName;
            var type = typeof(AssetNamePaths);
            foreach (string name in new[] { "cachedFile", "cachedWriteUtc", "cachedLength", "cachedMap" })
            {
                var field = type.GetField(name, Private);
                previous.Add(field, field.GetValue(null));
            }
            var file = new FileInfo((string)type.GetMethod("ConfigPath", Private).Invoke(null, null));
            type.GetField("cachedFile", Private).SetValue(null, file.FullName);
            type.GetField("cachedWriteUtc", Private).SetValue(null, file.Exists ? file.LastWriteTimeUtc : default(DateTime));
            type.GetField("cachedLength", Private).SetValue(null, file.Exists ? file.Length : -1L);
            type.GetField("cachedMap", Private).SetValue(null, type.GetMethod("Parse", Private).Invoke(null, new object[] {
                "{\"PathMoves\":[{\"From\":\"Assets/Game/old art\",\"To\":\"Assets/Game/NewArt\"}," +
                "{\"From\":\"Assets/Game/old art/old_icon.png\",\"To\":\"Assets/Game/NewArt/OldIcon.png\"}," +
                "{\"From\":\"Config/old_config.json\",\"To\":\"Config/NewConfig.json\"}," +
                "{\"From\":\"Assets/Settings/old_asset.asset\",\"To\":\"Assets/Settings/NewAsset.asset\"}," +
                "{\"From\":\"Assets/ThirdParty/old_asset.asset\",\"To\":\"Assets/ThirdParty/NewAsset.asset\"}," +
                "{\"From\":\"Assets/TextMesh Pro/old_asset.asset\",\"To\":\"Assets/TextMesh Pro/NewAsset.asset\"}," +
                "{\"From\":\"Tools/Mcp/Server/old_file.cs\",\"To\":\"Tools/Mcp/Server/NewFile.cs\"}," +
                "{\"From\":\".artifacts/cache/old_asset.asset\",\"To\":\".artifacts/cache/NewAsset.asset\"}," +
                "{\"From\":\"Assets/Game/Modules/Arena/Configs/arena-zh-hans.json\",\"To\":\"Assets/Game/Modules/Arena/Configs/ArenaLabels.json\"}," +
                "{\"From\":\"Assets/Game/Common/Res/Sounds/ui_confirm.wav\",\"To\":\"Assets/Game/Common/Res/Sounds/ConfirmFixture.wav\"}]}" }));
        }

        [TearDown]
        public void RestorePrivateCache()
        {
            foreach (var pair in previous) pair.Key.SetValue(null, pair.Value);
            previous.Clear();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NativeIoMapsOwnedRelativeAndAbsolutePaths(bool absolute)
        {
            string oldPath = "Assets/Game/old art/old_icon.png";
            string newPath = "Assets/Game/NewArt/OldIcon.png";
            if (absolute)
            {
                oldPath = Path.GetFullPath(Path.Combine(projectRoot, oldPath));
                newPath = Path.GetFullPath(Path.Combine(projectRoot, newPath));
            }
            Assert.That(Call("ResolveNative", oldPath), Is.EqualTo(newPath));
            Assert.That(Call("ResolveNative", newPath), Is.EqualTo(newPath));
            Assert.That(Call("OriginalNative", newPath), Is.EqualTo(oldPath));
            Assert.That(Call("ResolveNative", oldPath + ".meta"), Is.EqualTo(newPath + ".meta"));
            Assert.That(Call("OriginalNative", newPath + ".meta"), Is.EqualTo(oldPath + ".meta"));
            string mixed = Path.Combine(Path.GetDirectoryName(newPath), "old_icon.png");
            if (!absolute) mixed = mixed.Replace('\\', '/');
            Assert.That(Call("ResolveNative", mixed), Is.EqualTo(newPath));
            Assert.That(Call("ResolveNative", mixed + ".meta"), Is.EqualTo(newPath + ".meta"));
        }

        [TestCase("D:/sevenepic/img/_grow_s.png")]
        [TestCase(".artifacts/cache/old art/old_icon.png")]
        [TestCase(".tools/cache/old_icon.png")]
        [TestCase("Assets/ThirdParty/FMOD/Plugins/x86_64/fmodstudio.dll")]
        public void NativeIoPreservesExternalInputsAndExcludedCachePaths(string path)
        {
            Assert.That(Call("ResolveNative", path), Is.EqualTo(path));
            Assert.That(Call("OriginalNative", path), Is.EqualTo(path));
        }

        [Test]
        public void NativeIoMapsProjectConfigurationAndLeavesIdentityStringsAlone()
        {
            Assert.That(Call("ResolveNative", "Config/old_config.json"), Is.EqualTo("Config/NewConfig.json"));
            Assert.That(Call("ResolveNative", "Assets/Settings/old_asset.asset"), Is.EqualTo("Assets/Settings/NewAsset.asset"));
            Assert.That(Call("ResolveNative", "_grow_s"), Is.EqualTo("_grow_s"));
            Assert.That(Call("ResolveNative", "ui/audio/ui_confirm"), Is.EqualTo("ui/audio/ui_confirm"));
            Assert.That(Call("ResolveNative", null), Is.Null);
        }

        [Test]
        public void ExcludedInputsRemainNativeEvenWithAnExplicitFixtureMove()
        {
            foreach (string path in new[] { "Assets/ThirdParty/old_asset.asset", "Assets/TextMesh Pro/old_asset.asset",
                         "Tools/Mcp/Server/old_file.cs", ".artifacts/cache/old_asset.asset" })
            {
                Assert.That(Call("ResolveNative", path), Is.EqualTo(path));
                Assert.That(Call("ResolveNative", Path.GetFullPath(Path.Combine(projectRoot, path))),
                    Is.EqualTo(Path.GetFullPath(Path.Combine(projectRoot, path))));
            }
        }

        [Test]
        public void RenamedCollectorAssetsKeepTheirStableVirtualAddresses()
        {
            var rule = new HomeArenaAddressRule();
            var old = new YooAsset.Editor.AddressRuleData("Assets/Game/Modules/Arena/Configs/arena-zh-hans.json", "", "", "");
            var renamed = new YooAsset.Editor.AddressRuleData("Assets/Game/Modules/Arena/Configs/ArenaLabels.json", "", "", "");
            Assert.That(rule.GetAssetAddress(renamed), Is.EqualTo(rule.GetAssetAddress(old)));
            var audio = new UiAudioClipAddress();
            Assert.That(audio.GetAssetAddress(new YooAsset.Editor.AddressRuleData(
                "Assets/Game/Common/Res/Sounds/ConfirmFixture.wav", "", "", "")), Is.EqualTo("ui/audio/ui_confirm"));
        }

        [TestCase("NameAssetDb", "LoadAssetAtPath")]
        [TestCase("NameFiles", "ReadAllText")]
        [TestCase("NameDirs", "GetFiles")]
        [TestCase("NamePrefabs", "SaveAsPrefabAsset")]
        [TestCase("NameScenes", "OpenScene")]
        [TestCase("NameImporter", "GetAtPath")]
        public void EditorPathApiHasAnExplicitSharedBoundary(string typeName, string methodName)
        {
            var type = typeof(AssetNamePaths).Assembly.GetType("AstralOath.Editor." + typeName);
            Assert.That(type, Is.Not.Null, "Editor callers must cross one shared path boundary.");
            Assert.That(Array.Exists(type.GetMethods(BindingFlags.Public | BindingFlags.Static),
                method => method.Name == methodName), Is.True);
        }

        [Test]
        public void SharedBoundaryWritesImportsAndLoadsOnlyTheMappedAsset()
        {
            if (!Application.dataPath.Replace('\\', '/').Contains("/.artifacts/UnityProject/"))
                Assert.Ignore("Temporary AssetDatabase writes run only in the disposable Unity mirror.");
            string suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            string oldRoot = "Assets/Game/Tests/OldPath" + suffix;
            string actualRoot = "Assets/Game/Tests/NamePath" + suffix;
            string oldText = oldRoot + "/old_text.txt", actualText = actualRoot + "/TextFixture.txt";
            var type = typeof(AssetNamePaths);
            type.GetField("cachedMap", Private).SetValue(null, type.GetMethod("Parse", Private).Invoke(null, new object[] {
                "{\"PathMoves\":[{\"From\":\"" + oldRoot + "\",\"To\":\"" + actualRoot + "\"}," +
                "{\"From\":\"" + oldText + "\",\"To\":\"" + actualText + "\"}]}" }));
            var files = RequiredBoundary("NameFiles");
            var dirs = RequiredBoundary("NameDirs");
            var assets = RequiredBoundary("NameAssetDb");
            var prefabs = RequiredBoundary("NamePrefabs");
            GameObject root = null;
            try
            {
                dirs.GetMethod("CreateDirectory", new[] { typeof(string) }).Invoke(null, new object[] { oldRoot });
                string oldAbsolute = Path.GetFullPath(Path.Combine(projectRoot, oldText));
                files.GetMethod("WriteAllText", new[] { typeof(string), typeof(string) })
                    .Invoke(null, new object[] { oldAbsolute, "mapped fixture" });
                Assert.That(File.Exists(actualText), Is.True);
                Assert.That(File.Exists(oldText), Is.False);
                assets.GetMethod("ImportAsset", new[] { typeof(string), typeof(UnityEditor.ImportAssetOptions) })
                    .Invoke(null, new object[] { oldText, UnityEditor.ImportAssetOptions.ForceSynchronousImport });
                var load = Array.Find(assets.GetMethods(), method => method.Name == "LoadAssetAtPath" && method.IsGenericMethodDefinition);
                var loaded = load.MakeGenericMethod(typeof(TextAsset)).Invoke(null, new object[] { oldText }) as TextAsset;
                Assert.That(loaded, Is.Not.Null);
                Assert.That(loaded.text, Is.EqualTo("mapped fixture"));
                var matching = (string[])dirs.GetMethod("GetFiles", new[] { typeof(string), typeof(string) })
                    .Invoke(null, new object[] { oldRoot, "old_*.txt" });
                Assert.That(matching.Length, Is.EqualTo(1), "Import patterns still refer to the original source filenames.");
                Assert.That(Path.GetFullPath(matching[0]), Is.EqualTo(Path.GetFullPath(actualText)));
                Assert.That(assets.GetMethod("AssetPathToGUID", new[] { typeof(string) }).Invoke(null, new object[] { oldText }),
                    Is.EqualTo(UnityEditor.AssetDatabase.AssetPathToGUID(actualText)));
                root = new GameObject("NameFixture");
                prefabs.GetMethod("SaveAsPrefabAsset", new[] { typeof(GameObject), typeof(string) })
                    .Invoke(null, new object[] { root, oldRoot + "/Fixture.prefab" });
                Assert.That(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(actualRoot + "/Fixture.prefab"), Is.Not.Null);
                Assert.That(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(oldRoot + "/Fixture.prefab"), Is.Null);
            }
            finally
            {
                if (root) UnityEngine.Object.DestroyImmediate(root);
                UnityEditor.AssetDatabase.DeleteAsset(actualRoot);
            }
        }

        private static Type RequiredBoundary(string name)
        {
            var type = typeof(AssetNamePaths).Assembly.GetType("AstralOath.Editor." + name);
            Assert.That(type, Is.Not.Null, name);
            return type;
        }

        private static string Call(string method, string value)
        {
            var member = typeof(AssetNamePaths).GetMethod(method, BindingFlags.Public | BindingFlags.Static,
                null, new[] { typeof(string) }, null);
            Assert.That(member, Is.Not.Null, method);
            return (string)member.Invoke(null, new object[] { value });
        }
    }
}
