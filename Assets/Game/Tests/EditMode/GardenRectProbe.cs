using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GardenRectProbe
    {
        [Test]
        public void RecordNativeRectSaveAndReload()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_GARDEN_RECT_QA");
            Assert.That(output, Is.Not.Null.And.Not.Empty);
            Assert.That(Path.IsPathRooted(output), Is.True);
            Directory.CreateDirectory(output);
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("AstralOath.Client.BattleScene.BattleOnlineTransitionAssets", false)).Single(t => t != null);
            var expected = new Rect(.19921875f, .20703125f, .6015625f, .5859375f);
            var original = AssetDatabase.FindAssets("t:BattleOnlineTransitionAssets")
                .Select(AssetDatabase.GUIDToAssetPath).Select(p => AssetDatabase.LoadAssetAtPath(p, type)).Single();
            var source = new SerializedObject(original);
            var sourceFrame = source.FindProperty("mockBackdropFrame");
            string sourcePath = AssetDatabase.GetAssetPath(original);
            string project = Directory.GetParent(Application.dataPath).FullName;
            string temporary = AssetDatabase.GenerateUniqueAssetPath("Assets/GardenRectProbe.asset");
            ScriptableObject clone = null;
            var result = new JObject {
                ["status"] = "ObservingCloneNativeRectSerialization",
                ["sourcePath"] = sourcePath, ["sourceFrame"] = RectJson(sourceFrame.rectValue),
                ["temporary"] = temporary, ["expected"] = RectJson(expected),
                ["sourceRaw"] = File.ReadAllText(Path.Combine(project, sourcePath))
            };
            try
            {
                clone = ScriptableObject.CreateInstance(type);
                var serialized = new SerializedObject(clone);
                var frame = serialized.FindProperty("mockBackdropFrame");
                Assert.That(frame, Is.Not.Null);
                var children = new JArray();
                var next = frame.Copy(); var end = frame.GetEndProperty();
                while (next.Next(true) && !SerializedProperty.EqualContents(next, end))
                    children.Add(new JObject { ["path"] = next.propertyPath, ["type"] = next.propertyType.ToString(),
                        ["serializedType"] = next.type });
                result["propertyChildren"] = children;
                frame.rectValue = expected;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                result["editorJson"] = EditorJsonUtility.ToJson(clone, true);
                result["beforeSave"] = RectJson(new SerializedObject(clone).FindProperty("mockBackdropFrame").rectValue);
                AssetDatabase.CreateAsset(clone, temporary);
                AssetDatabase.SaveAssetIfDirty(clone);
                result["savedYaml"] = File.ReadAllText(Path.Combine(project, temporary));
                Resources.UnloadAsset(clone); clone = null;
                AssetDatabase.ImportAsset(temporary, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                clone = (ScriptableObject)AssetDatabase.LoadAssetAtPath(temporary, type);
                var reloaded = new SerializedObject(clone).FindProperty("mockBackdropFrame").rectValue;
                result["afterImport"] = RectJson(reloaded);
                result["status"] = "CapturedActualNativeRectSerialization";
                File.WriteAllText(Path.Combine(output, "NativeRect.json"), result.ToString());
                Assert.That(reloaded, Is.EqualTo(expected), "Only the independently saved clone is checked; actual source remains unchanged.");
            }
            finally
            {
                File.WriteAllText(Path.Combine(output, "NativeRect.json"), result.ToString());
                AssetDatabase.DeleteAsset(temporary);
                if (clone && !EditorUtility.IsPersistent(clone)) Object.DestroyImmediate(clone);
            }
        }

        static JObject RectJson(Rect value) => new JObject {
            ["x"] = value.x, ["y"] = value.y, ["width"] = value.width, ["height"] = value.height
        };
    }
}
