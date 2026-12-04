#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class CardAnchorTests
    {
        const string Card = "Assets/Game/Common/Res/Prefab/EquipmentItemCard.prefab";
        const string Guid = "75cf87a677ef6274ab9860c81ea0645a";
        static string ContractPath
        {
            get
            {
                string folder = Environment.GetEnvironmentVariable("ASTRAL_CARD257_QA");
                Assert.That(folder, Is.Not.Null.And.Not.Empty, "Use the same explicit D evidence root for Edit and Play.");
                return Path.Combine(folder,"Contract.json");
            }
        }
        static JObject Contract => JObject.Parse(File.ReadAllText(ContractPath));

        [Test]
        public void All47OwnersResolveByTheirExactHostAndOriginalSourceIdentity()
        {
            var cases = (JArray)Contract["cases"];
            Assert.That(cases.Count, Is.EqualTo(47));
            Assert.That(cases.Count(c => (string)c["category"] == "SquareThumbnail"), Is.EqualTo(32));
            foreach (var group in cases.GroupBy(c => (string)c["asset"]))
            {
                var host = AssetDatabase.LoadAssetAtPath<GameObject>(group.Key);
                Assert.That(host, Is.Not.Null, group.Key);
                foreach (var owner in group)
                {
                    var root = Find(host.transform, (string)owner["path"]);
                    Assert.That(root, Is.Not.Null, owner.ToString());
                    var map = root.GetComponent<BindingMap>();
                    Assert.That(map, Is.Not.Null, (string)owner["key"]);
                    map.Validate();
                    AssertSource((RectTransform)root, 4920291520471238964L);
                    Assert.That(map.Require<GameButton>("select").transform, Is.SameAs(root));
                    AssertSource(map.Require<GameText>("level").rectTransform, 4195544650231135849L);
                    AssertSource(map.Require<GameText>("stat").rectTransform, 7262226677038222073L);
                    AssertSource(map.Require<RectTransform>("art"), 3159759137781608932L);
                    foreach (var pair in new Dictionary<string,long> { { "icon",5787099886561499739L },{ "gradeFrame",8954624088616712777L },
                        { "setIcon",3023049982901344733L },{ "statIcon",6839245364712900078L },{ "selectedPlate",4391369745248866584L },{ "highlight",7391210678936507252L } })
                        AssertSource(map.Require<UnityEngine.UI.Image>(pair.Key).rectTransform,pair.Value);
                    AssertSource((RectTransform)map.Require<GameText>("stat").transform.parent,7963639363494409216L);
                    Assert.That(map.Require<GameText>("enhancement"),
                        Is.SameAs(map.Require<BindingMap>("badge").Require<GameText>("label")));
                }
            }
        }

        [Test]
        public void CommonArtworkUsesSemanticAnchorsWithoutScalingTheLevelFont()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Card);
            var map = root.GetComponent<BindingMap>();
            Assert.That(map.Require<GameText>("level").fontSize, Is.EqualTo(22));
            var ownIds = new HashSet<long>(((JArray)Contract["sourceRectIds"]).Select(v => (long)v));
            int seen = 0;
            foreach (var rect in root.GetComponentsInChildren<RectTransform>(true))
            {
                if (!Original(rect, out string guid, out long id) || guid != Guid || !ownIds.Contains(id)) continue;
                seen++;
                Assert.That(Semantic(rect), Is.True,
                    id + " " + rect.name + " encodes a fixed artwork rectangle in fractional anchors: " + rect.anchorMin + "/" + rect.anchorMax);
            }
            Assert.That(seen, Is.EqualTo(11), "Do not silently drop or substitute the eleven original card RectTransforms.");
        }

        [Test]
        public void All32SquareOwnersKeepSemanticInnerAnchorsAndTheirFixedLevelFont()
        {
            var cases = ((JArray)Contract["cases"]).Where(c => (string)c["category"] == "SquareThumbnail");
            foreach (var group in cases.GroupBy(c => (string)c["asset"]))
            {
                var host = AssetDatabase.LoadAssetAtPath<GameObject>(group.Key);
                foreach (var owner in group)
                {
                    var root = Find(host.transform, (string)owner["path"]);
                    var map = root.GetComponent<BindingMap>();
                    Assert.That(map.Require<GameText>("level").fontSize, Is.EqualTo(22), (string)owner["key"]);
                    Assert.That(map.Require<GameText>("level").transform.lossyScale.x,
                        Is.EqualTo(map.transform.lossyScale.x).Within(.00001f), "No whole-card authored-height font scaling.");
                    Assert.That(root.parent.GetComponent<UnityEngine.UI.AspectRatioFitter>(), Is.Not.Null,
                        "Square owner must retain its actual Square fitter, not a stand-alone Common replacement.");
                    foreach (string key in new[] { "art", "icon", "gradeFrame", "setIcon", "level", "selectedPlate", "highlight" })
                    {
                        var rect = key == "art" ? map.Require<RectTransform>(key) : key == "level"
                            ? map.Require<GameText>(key).rectTransform : map.Require<UnityEngine.UI.Image>(key).rectTransform;
                        Assert.That(Semantic(rect), Is.True, owner["key"] + "/" + key + " inherited a nonsemantic override.");
                    }
                }
            }
        }

        static Transform Find(Transform root, string path)
        {
            if (string.IsNullOrEmpty(path)) return root;
            // Exact relative path plus original source identity, never a first matching leaf name.
            return root.Find(path);
        }
        static bool Original(UnityEngine.Object value, out string guid, out long id)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);
            return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source ? source : value, out guid, out id);
        }
        static void AssertSource(RectTransform value, long id)
        {
            Assert.That(Original(value, out string guid, out long actual), Is.True);
            Assert.That(guid, Is.EqualTo(Guid)); Assert.That(actual, Is.EqualTo(id));
        }
        static bool Semantic(RectTransform value) => Axis(value.anchorMin.x) && Axis(value.anchorMin.y) &&
            Axis(value.anchorMax.x) && Axis(value.anchorMax.y) && value.anchorMin.x <= value.anchorMax.x && value.anchorMin.y <= value.anchorMax.y;
        static bool Axis(float value) => value == 0 || value == .5f || value == 1;
    }
}
#endif
