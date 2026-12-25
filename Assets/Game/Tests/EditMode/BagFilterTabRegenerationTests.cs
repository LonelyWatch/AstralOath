using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class BagFilterTabRegenerationTests
    {
        private const string TabPath = "Assets/Game/Modules/Home/Res/Prefab/BagFilterTab.prefab";
        private static readonly string[] Keys = { "button", "icon", "selected", "selectedIcon" };

        // This exercises the real fixed-path generator, only in Invoke-Unity's disposable
        // mirror. It restores exactly that mirror's source prefab and .meta, never the
        // main workspace. The consumer is a tiny temporary asset under the test folder.
        private sealed class AssetsScope : IDisposable
        {
            internal readonly string Folder;
            internal string Consumer => Folder + "/Consumer.prefab";
            private readonly string source, meta;
            private readonly byte[] before, metaBefore;
            private readonly DateTime sourceTime, metaTime;

            internal AssetsScope()
            {
                var project = Directory.GetParent(Application.dataPath);
                if (project?.Parent?.Name != ".artifacts" ||
                    !project.Name.StartsWith("Unity", StringComparison.Ordinal))
                    Assert.Ignore("Generator regeneration is restricted to the disposable .artifacts/Unity* mirror.");
                source = Path.Combine(project.FullName, TabPath);
                meta = source + ".meta";
                before = File.ReadAllBytes(source);
                metaBefore = File.ReadAllBytes(meta);
                sourceTime = File.GetLastWriteTimeUtc(source);
                metaTime = File.GetLastWriteTimeUtc(meta);
                string name = "TemporaryBagTabRegeneration_" + Guid.NewGuid().ToString("N");
                Folder = "Assets/Game/Tests/EditMode/" + name;
                Assert.That(AssetDatabase.CreateFolder("Assets/Game/Tests/EditMode", name), Is.Not.Empty);
            }

            public void Dispose()
            {
                try { AssetDatabase.DeleteAsset(Folder); }
                finally
                {
                    File.WriteAllBytes(source, before);
                    File.WriteAllBytes(meta, metaBefore);
                    File.SetLastWriteTimeUtc(source, sourceTime);
                    File.SetLastWriteTimeUtc(meta, metaTime);
                    AssetDatabase.ImportAsset(TabPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                }
            }
        }

        [Test]
        public void RepeatedGenerationAndCleanImportKeepExistingNestedConsumerBindings()
        {
            using var assets = new AssetsScope();
            GenerateTab();
            string guid = AssetDatabase.AssetPathToGUID(TabPath);
            var identifiers = SourceIdentifiers();
            SaveConsumer(assets.Consumer);
            for (int iteration = 0; iteration < 6; iteration++)
            {
                GenerateTab();
                AssetDatabase.ImportAsset(TabPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                AssetDatabase.ImportAsset(assets.Consumer, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                Assert.That(AssetDatabase.AssetPathToGUID(TabPath), Is.EqualTo(guid));
                var consumer = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(assets.Consumer));
                try
                {
                    var bindings = consumer.GetComponent<BindingMap>();
                    Assert.DoesNotThrow(bindings.Validate, "Consumer lost a nested BagFilterTab reference at regeneration " + iteration);
                    var current = AssetDatabase.LoadAssetAtPath<GameObject>(TabPath).GetComponent<BindingMap>();
                    foreach (string key in Keys)
                    {
                        var nested = bindings.Require<Component>(ConsumerKey(key));
                        var expected = current.Require<Component>(key);
                        Assert.That(Identifier(nested),
                            Is.EqualTo(Identifier(expected)), "Consumer points at the wrong source component: " + key);
                    }
                    var normal = bindings.Require<Image>(ConsumerKey("icon"));
                    var selected = bindings.Require<Image>(ConsumerKey("selectedIcon"));
                    // Transform 实现了 IEnumerable。EqualTo 会逐项比较两棵相同结构的子树，实际要验证的是父节点身份和选中图层归属。
                    var highlight = bindings.Require<Image>(ConsumerKey("selected")).transform;
                    Assert.That(normal.transform.parent, Is.Not.SameAs(selected.transform.parent));
                    Assert.That(normal.transform.IsChildOf(highlight), Is.False);
                    Assert.That(selected.transform.IsChildOf(highlight), Is.True);
                }
                finally { Object.DestroyImmediate(consumer); }
                var after = SourceIdentifiers();
                foreach (string key in Keys)
                    Assert.That(after[key], Is.EqualTo(identifiers[key]), "Rebuilding must keep persistent source localID: " + key);
            }
        }

        private static void GenerateTab()
        {
            var method = typeof(ArenaUiBuilder).GetMethod("BuildBagFilterTabPrefab", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(method, Is.Not.Null);
            method.Invoke(null, null);
        }

        private static Dictionary<string, long> SourceIdentifiers()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(TabPath).GetComponent<BindingMap>();
            source.Validate();
            return Keys.ToDictionary(key => key, key => Identifier(source.Require<Component>(key)));
        }

        private static long Identifier(Object target)
        {
            Assert.That(target, Is.Not.Null);
            // AssetDatabase components already are persistent source objects;
            // only connected prefab instances need to be resolved to that source.
            var source = EditorUtility.IsPersistent(target) ? target : PrefabUtility.GetCorrespondingObjectFromOriginalSource(target);
            Assert.That(source, Is.Not.Null, "Expected a persistent source or a connected nested prefab instance.");
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string _, out long identifier), Is.True);
            return identifier;
        }

        private static string ConsumerKey(string key) => key == "icon" ? "artifactClassIcon1" : "artifactClass_" + key;

        private static void SaveConsumer(string path)
        {
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Bag filter consumer"), typeof(RectTransform), typeof(BindingMap));
            try
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(TabPath);
                var tab = (GameObject)PrefabUtility.InstantiatePrefab(source, root.transform);
                var nested = tab.GetComponent<BindingMap>();
                var serialized = new SerializedObject(root.GetComponent<BindingMap>());
                var entries = serialized.FindProperty("entries");
                entries.arraySize = Keys.Length;
                for (int i = 0; i < Keys.Length; i++)
                {
                    var entry = entries.GetArrayElementAtIndex(i);
                    entry.FindPropertyRelative("key").stringValue = ConsumerKey(Keys[i]);
                    entry.FindPropertyRelative("component").objectReferenceValue = nested.Require<Component>(Keys[i]);
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(PrefabUtility.SaveAsPrefabAsset(root, path), Is.Not.Null);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
