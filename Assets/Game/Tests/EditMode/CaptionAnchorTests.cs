#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class CaptionAnchorTests
    {
        const string BasePath = "Assets/Game/Common/Res/Prefab/ConfirmButton.prefab";
        const string CaseHash = "8fa80def72bcb4549b07158775bd215e0a5fff7949a27e89d1316c8a4ce7345c";
        JObject manifest;
        JArray cases;

        [OneTimeSetUp]
        public void ReadExplicitCaptionClosure()
        {
            string path = Environment.GetEnvironmentVariable("ASTRAL_CAPTION_CASES");
            Assert.That(path, Is.Not.Null.And.Not.Empty, "Set ASTRAL_CAPTION_CASES to the frozen Caption101/CasesV4.json.");
            Assert.That(Hash(path), Is.EqualTo(CaseHash), "Do not silently substitute a smaller owner closure.");
            manifest = JObject.Parse(File.ReadAllText(path));
            cases = (JArray)manifest["cases"];
        }

        [Test]
        public void All101OwnersResolveToOriginalCaptionAndButtonIdentities()
        {
            Assert.That(cases.Count, Is.EqualTo(101));
            foreach (var profile in new[] { "P03", "P025", "P04" })
                Assert.That(cases.Count(c => (string)c["profile"] == profile), Is.EqualTo((int)manifest["profiles"][profile]));
            var resolved = new HashSet<string>();
            foreach (JObject entry in cases)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>((string)entry["asset"]);
                Assert.That(asset, Is.Not.Null, entry.ToString());
                var button = ResolveButton(asset.transform, entry);
                var label = button.GetComponent<BindingMap>().Require<GameText>("label");
                Assert.That(resolved.Add((string)entry["asset"] + "|" + button.GetInstanceID()), Is.True, "Two effective owners resolved to the same actual button.");
                Assert.That(label, Is.Not.Null, entry.ToString());
                Assert.That(button, Is.Not.Null, entry.ToString());
                var map = button.GetComponent<BindingMap>();
                Assert.That(map.Require<GameText>("label"), Is.SameAs(label));
                Assert.That(map.Require<GameButton>("button"), Is.SameAs(button));
                Identity(label.rectTransform, (string)manifest["baseLabelId"]);
                Identity((RectTransform)button.transform, (string)manifest["baseRootId"]);
            }
        }

        [TestCase("P03", 73)]
        [TestCase("P025", 24)]
        [TestCase("P04", 4)]
        public void OrdinaryInsetUsesAnExplicitBuiltInLayoutAndStandardAnchors(string profile, int count)
        {
            var entries = cases.OfType<JObject>().Where(c => (string)c["profile"] == profile).ToArray();
            Assert.That(entries.Length, Is.EqualTo(count));
            var errors = new List<string>();
            foreach (var entry in entries)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>((string)entry["asset"]);
                var label = ResolveButton(asset.transform, entry).GetComponent<BindingMap>().Require<GameText>("label");
                var rect = label.rectTransform;
                string context = (string)entry["asset"] + " / " + (string)entry["labelPath"];
                if (!Standard(rect.anchorMin) || !Standard(rect.anchorMax)) errors.Add("Nonstandard caption anchors: " + context);
                var layout = rect.parent.GetComponent<HorizontalLayoutGroup>();
                if (!layout) errors.Add("Missing owned built-in inset layout: " + context);
                else
                {
                    if (!layout.enabled || !layout.childControlWidth || !layout.childControlHeight) errors.Add("Inset layout does not control both dimensions: " + context);
                    if (layout.spacing != 0) errors.Add("Unexpected inset spacing: " + context);
                    if (!rect.GetComponent<LayoutElement>()) errors.Add("Missing caption LayoutElement: " + context);
                }
            }
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [Test]
        public void BaseCaptionKeepsItsLegalFillMarginsAndBaselineOffset()
        {
            var map = AssetDatabase.LoadAssetAtPath<GameObject>(BasePath).GetComponent<BindingMap>();
            var root = (RectTransform)map.transform;
            var rect = map.Require<GameText>("label").rectTransform;
            Assert.That(root.anchorMin, Is.EqualTo(Vector2.one * .5f));
            Assert.That(root.anchorMax, Is.EqualTo(Vector2.one * .5f));
            Assert.That(root.sizeDelta, Is.EqualTo(new Vector2(288, 91.5f)));
            Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(rect.sizeDelta, Is.EqualTo(new Vector2(-40, 0)));
            Assert.That(rect.anchoredPosition.x, Is.Zero);
            Assert.That(rect.anchoredPosition.y, Is.EqualTo(5.49f).Within(.0001f));
            Assert.That(map.Require<GameButton>("button").targetGraphic, Is.SameAs(root.GetComponent<Image>()));
        }

        [Test]
        public void OrdinaryClosureDoesNotAbsorbSpecialCaptionOrAddedCostAndCheckNodes()
        {
            Assert.That(cases.All(c => new[] { "P03", "P025", "P04" }.Contains((string)c["profile"])), Is.True);
            Assert.That(cases.All(c => (string)c["labelSourceId"] == (string)manifest["baseLabelId"]), Is.True);
            Assert.That(cases.Select(c => (string)c["identityKey"]).Distinct().Count(), Is.EqualTo(101));
            Assert.That(cases.All(c => !((string)c["asset"]).Contains("/Styles/GreenCost/") && !((string)c["asset"]).Contains("/Styles/Check/")), Is.True);
        }

        void Identity(RectTransform rect, string expected)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
            if (!source && AssetDatabase.GetAssetPath(rect) == BasePath) source = rect;
            Assert.That(source, Is.Not.Null, "Original prefab identity must survive nested variants.");
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long id), Is.True);
            Assert.That(guid, Is.EqualTo((string)manifest["sourceGuid"]));
            Assert.That(id.ToString(System.Globalization.CultureInfo.InvariantCulture), Is.EqualTo(expected));
        }

        static JObject lastResolution;
        internal static GameButton ResolveButton(Transform host, JObject entry, bool validateSavedGeometry = true)
        {
            string path = (string)entry["buttonPath"];
            int separator = path.IndexOf('/');
            string relative = separator < 0 ? "" : path.Substring(separator + 1);
            var candidates = host.GetComponentsInChildren<GameButton>(true).Where(button => RelativePath(host, button.transform) == relative).ToArray();
            var expectedRects = new HashSet<string>(((JArray)entry["uniqueButtonAliasPairs"]).Select(p => (string)p["guid"] + ":" + (string)p["fileID"]));
            var expectedHandles = new HashSet<string>(((JArray)entry["uniqueInstanceHandlePairs"]).Select(p => (string)p["guid"] + ":" + (string)p["fileID"]));
            var sourcePaths = ((JArray)entry["buttonAliasPairs"]).Concat((JArray)entry["instanceHandlePairs"])
                .Select(p => AssetDatabase.GUIDToAssetPath((string)p["guid"])).Where(p => !string.IsNullOrEmpty(p)).Distinct().ToArray();
            var matches = new List<GameButton>();
            var evidence = new JArray();
            foreach (var button in candidates)
            {
                var aliases = new HashSet<string>(); var handles = new HashSet<string>();
                var trace = new JArray(); var queue = new Queue<UnityEngine.Object>(); var visited = new HashSet<int>();
                queue.Enqueue(button.transform);
                while (queue.Count > 0)
                {
                    var value = queue.Dequeue(); if (!value || !visited.Add(value.GetInstanceID())) continue;
                    Assert.That(visited.Count, Is.LessThanOrEqualTo(32), "Unexpected prefab source chain; stop without guessing.");
                    AddIdentity(value, aliases, trace, "Rect");
                    var handle = PrefabUtility.GetPrefabInstanceHandle(value);
                    if (handle) AddIdentity(handle, handles, trace, "InstanceHandle");
                    var source = PrefabUtility.GetCorrespondingObjectFromSource(value);
                    if (source) queue.Enqueue(source);
                    foreach (string sourcePath in sourcePaths)
                    {
                        var scoped = PrefabUtility.GetCorrespondingObjectFromSourceAtPath(value, sourcePath);
                        if (scoped) queue.Enqueue(scoped);
                    }
                }
                bool matchedRect = aliases.Overlaps(expectedRects), matchedHandle = handles.Overlaps(expectedHandles);
                evidence.Add(new JObject { ["siblingIndex"] = button.transform.GetSiblingIndex(), ["instanceId"] = button.GetInstanceID(),
                    ["matchedRect"] = matchedRect, ["matchedHandle"] = matchedHandle, ["trace"] = trace });
                if (matchedRect || matchedHandle) matches.Add(button);
            }
            Assert.That(matches.Count, Is.EqualTo(1), "Resolve a unique authored instance, never first same-name/geometry match: " + (string)entry["identityKey"] + "\n" + evidence);
            lastResolution = new JObject { ["identityKey"] = entry["identityKey"], ["expectedInstanceChain"] = entry["instanceChain"].DeepClone(), ["candidates"] = evidence.DeepClone(), ["selectedInstanceId"] = matches.Single().GetInstanceID() };
            var result = matches.Single(); var rect = (RectTransform)result.transform; var geometry = (JObject)entry["buttonRootGeometry"];
            if (validateSavedGeometry)
            {
                AssertVector(rect.anchorMin, (JArray)geometry["anchorMin"], .00001f, "Root anchorMin");
                AssertVector(rect.anchorMax, (JArray)geometry["anchorMax"], .00001f, "Root anchorMax");
                AssertVector(rect.sizeDelta, (JArray)geometry["sizeDelta"], .003f, "Root sizeDelta");
                AssertVector(rect.anchoredPosition, (JArray)geometry["anchoredPosition"], .003f, "Root anchoredPosition");
                AssertVector(rect.pivot, (JArray)geometry["pivot"], .00001f, "Root pivot");
                var scale = (JArray)geometry["localScale"]; var rotation = (JArray)geometry["localRotation"];
                Assert.That(rect.localScale.x, Is.EqualTo((float)scale[0]).Within(.00001f));
                Assert.That(rect.localScale.y, Is.EqualTo((float)scale[1]).Within(.00001f));
                Assert.That(rect.localScale.z, Is.EqualTo((float)scale[2]).Within(.00001f));
                Assert.That(rect.localRotation.x, Is.EqualTo((float)rotation[0]).Within(.00001f));
                Assert.That(rect.localRotation.y, Is.EqualTo((float)rotation[1]).Within(.00001f));
                Assert.That(rect.localRotation.z, Is.EqualTo((float)rotation[2]).Within(.00001f));
                Assert.That(rect.localRotation.w, Is.EqualTo((float)rotation[3]).Within(.00001f));
            }
            return result;
        }
        static void AddIdentity(UnityEngine.Object value, HashSet<string> identities, JArray trace, string kind)
        {
            if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out string guid, out long id) && id != 0)
            {
                string identity = guid + ":" + id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                identities.Add(identity); trace.Add(new JObject { ["kind"] = kind, ["method"] = "AssetDatabase", ["identity"] = identity });
            }
            var global = GlobalObjectId.GetGlobalObjectIdSlow(value);
            if (global.targetObjectId != 0)
            {
                string identity = global.assetGUID + ":" + global.targetObjectId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                identities.Add(identity); trace.Add(new JObject { ["kind"] = kind, ["method"] = "GlobalObjectId", ["identity"] = identity,
                    ["prefabId"] = global.targetPrefabId.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            }
        }
        static void AssertVector(Vector2 value, JArray expected, float tolerance, string context)
        {
            Assert.That(value.x, Is.EqualTo((float)expected[0]).Within(tolerance), context + " X");
            Assert.That(value.y, Is.EqualTo((float)expected[1]).Within(tolerance), context + " Y");
        }
        static string RelativePath(Transform root, Transform value)
        {
            if (value == root) return "";
            var names = new Stack<string>();
            for (var item = value; item && item != root; item = item.parent) names.Push(item.name);
            return string.Join("/", names);
        }

        static bool Standard(Vector2 value) => Axis(value.x) && Axis(value.y);
        static bool Axis(float value) => Mathf.Abs(value) < .00001f || Mathf.Abs(value - .5f) < .00001f || Mathf.Abs(value - 1) < .00001f;
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
    }
}
#endif
