using System;
using System.IO;
using System.Linq;
using YooAsset.Editor;
using System.Reflection;
using AstralOath.Editor;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SummonCatalogTests
    {
        private static Type CatalogType => Type.GetType(
            "AstralOath.Client.Summon.SummonSkillCatalog, AstralOath.Client.Summon", true);

        [Test]
        public void FoundationContainsAnActorIndependentStageAndTheLiveRoster()
        {
            const string path = "Assets/Game/Modules/Summon/Res/Presentation/SummonStage.asset";
            var rows = AssetBundleCollectorSettingData.Setting.BeginCollect("Foundation", true, false).CollectAssets;
            var stage = rows.Single(x => x.Address == "summon/stage");
            Assert.That(stage.AssetInfo.AssetPath, Is.EqualTo(path));
            var index = rows.Single(x => x.Address == "battle/roster/index");
            var roster = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(index.AssetInfo.AssetPath));
            var addresses = rows.Select(row => row.Address).ToHashSet(StringComparer.Ordinal);
            Assert.That(addresses, Does.Contain((string)roster["sharedAddress"]));
            foreach (var hero in roster["heroes"])
                Assert.That(addresses, Does.Contain((string)hero["address"]));
            var data = NameAssetDb.LoadAssetAtPath<ScriptableObject>(path);
            using var obj = new UnityEditor.SerializedObject(data);
            foreach (string key in new[] { "BattleCatalog", "Background", "Garden", "Arena", "TargetModel.document",
                "TimelineOverrides", "AudioCatalog", "Shadow" })
                Assert.That(obj.FindProperty(key).objectReferenceValue, Is.Not.Null, key);
            Assert.That(obj.FindProperty("Graph").objectReferenceValue, Is.Null);
            Assert.That(obj.FindProperty("SkillAssets").arraySize, Is.Zero);
            Assert.That(obj.FindProperty("CasterModel.document").objectReferenceValue, Is.Null);
        }

        [Test]
        public void SourceCatalogKeepsRavisStableSkillAddress()
        {
            var document = NameAssetDb.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/Summon/Res/Presentation/SkillPreviews.json");
            Assert.That(document, Is.Not.Null);
            var catalog = CatalogType.GetMethod("Parse").Invoke(null, new object[] { document });
            var ravi = CatalogType.GetMethod("Find").Invoke(catalog, new object[] { "c1019" });
            Assert.That(ravi, Is.Not.Null);
            Assert.That(ravi.GetType().GetField("address").GetValue(ravi), Is.EqualTo("summon/skill/c1019"));
            Assert.That(ravi.GetType().GetField("graphId").GetValue(ravi), Is.EqualTo("c_ravi_skill_03"));
        }

        [Test]
        public void CatalogRejectsAnEntryWithoutItsDefinitionPath()
        {
            var document = new TextAsset("{\"entries\":[{\"heroId\":\"c1019\",\"graphId\":\"c_ravi_skill_03\"," +
                "\"address\":\"summon/skill/c1019\",\"loopPath\":\"RaviSkillLoop.asset\"}]}");
            try
            {
                var failure = Assert.Throws<TargetInvocationException>(() =>
                    CatalogType.GetMethod("Parse").Invoke(null, new object[] { document }));
                Assert.That(failure.InnerException, Is.TypeOf<InvalidDataException>());
            }
            finally { Object.DestroyImmediate(document); }
        }
    }
}
