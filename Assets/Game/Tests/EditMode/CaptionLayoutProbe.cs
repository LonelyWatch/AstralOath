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
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class CaptionLayoutProbe
    {
        [Test]
        public void Measure303ActualOwnerAndCaptionCornersWithoutRendering()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_CAPTION_PROBE");
            Assert.That(output, Is.Not.Null.And.Not.Empty, "Set a new empty ASTRAL_CAPTION_PROBE directory.");
            Assert.That(!Directory.Exists(output) || !Directory.EnumerateFileSystemEntries(output).Any(), Is.True);
            Directory.CreateDirectory(output);
            var contracts = new CaptionAnchorTests();
            contracts.ReadExplicitCaptionClosure();
            contracts.All101OwnersResolveToOriginalCaptionAndButtonIdentities();
            contracts.BaseCaptionKeepsItsLegalFillMarginsAndBaselineOffset();
            contracts.OrdinaryClosureDoesNotAbsorbSpecialCaptionOrAddedCostAndCheckNodes();
            var manifest = JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_CAPTION_CASES")));
            var cases = ((JArray)manifest["cases"]).OfType<JObject>().ToArray();
            var paths = ((JObject)manifest["frozenMainHashes"]).Properties().Select(p => p.Name).SelectMany(p => new[] { p, p + ".meta" }).ToArray();
            var hashes = paths.ToDictionary(p => p, Hash);
            var rows = new JArray();
            foreach (int width in new[] { 1920, 2464, 1280 })
            {
                var surface = new GameObject("CaptionMeasure", typeof(RectTransform)).GetComponent<RectTransform>();
                surface.sizeDelta = new Vector2(width, 1080);
                var seen = new HashSet<string>();
                try
                {
                    foreach (var group in cases.GroupBy(c => (string)c["asset"]))
                    {
                        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(group.Key);
                        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, surface);
                        try
                        {
                            foreach (var entry in group)
                            {
                                var button = CaptionAnchorTests.ResolveButton(instance.transform, entry, false);
                                for (var node = button.transform; node && node != surface; node = node.parent) node.gameObject.SetActive(true);
                            }
                            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);
                            Canvas.ForceUpdateCanvases();
                            foreach (var entry in group)
                            {
                                var button = CaptionAnchorTests.ResolveButton(instance.transform, entry, false);
                                var rect = (RectTransform)button.transform;
                                var label = button.GetComponent<BindingMap>().Require<GameText>("label");
                                Assert.That(seen.Add(group.Key + "|" + button.GetInstanceID()), Is.True, "Distinct source placements must remain distinct actual buttons.");
                                Assert.That(rect.rect.width, Is.GreaterThan(0));
                                Assert.That(rect.rect.height, Is.GreaterThan(0));
                                rows.Add(new JObject { ["index"] = entry["index"], ["identityKey"] = entry["identityKey"], ["profile"] = entry["profile"],
                                    ["viewportWidth"] = width, ["viewportHeight"] = 1080, ["asset"] = group.Key,
                                    ["root"] = Rect(rect, surface), ["parent"] = Rect((RectTransform)rect.parent, surface),
                                    ["label"] = Rect(label.rectTransform, surface), ["labelWithinButton"] = Rect(label.rectTransform, rect),
                                    ["text"] = label.text, ["font"] = AssetDatabase.GetAssetPath(label.font), ["material"] = AssetDatabase.GetAssetPath(label.fontSharedMaterial),
                                    ["fontSize"] = label.fontSize, ["style"] = label.fontStyle.ToString(), ["alignment"] = label.alignment.ToString(),
                                    ["autoSize"] = label.enableAutoSizing, ["color"] = new JArray(label.color.r, label.color.g, label.color.b, label.color.a),
                                    ["buttonEnabled"] = button.enabled, ["interactable"] = button.interactable, ["glyphStatus"] = "NoCanvasNoRendering; no mesh read or forced asset update" });
                            }
                        }
                        finally { Object.DestroyImmediate(instance); }
                    }
                    Assert.That(seen.Count, Is.EqualTo(101));
                }
                finally { Object.DestroyImmediate(surface.gameObject); }
            }
            Assert.That(rows.Count, Is.EqualTo(303));
            foreach (var hash in hashes) Assert.That(Hash(hash.Key), Is.EqualTo(hash.Value), "Probe cannot edit sources.");
            File.WriteAllText(Path.Combine(output, "Geometry.json"), new JObject {
                ["status"] = "Measured303OwnerAndCaptionCorners", ["rawSourceContract"] = "All101 source identities and7rootfields plus legalbase margins checked before instances.",
                ["scope"] = "Actual complete authored parent layouts at3widths; no Canvas/gallery/raycast/audio/mesh, no businessBinder or whole-page claim.",
                ["projectRoot"] = Path.GetDirectoryName(Application.dataPath), ["sourceHashes"] = JObject.FromObject(hashes), ["rows"] = rows }.ToString());
        }
        static JObject Rect(RectTransform rect, Transform relative)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            return new JObject { ["size"] = new JArray(rect.rect.width, rect.rect.height), ["localScale"] = new JArray(rect.localScale.x, rect.localScale.y, rect.localScale.z),
                ["corners"] = new JArray(corners.Select(p => { var point = relative.InverseTransformPoint(p); return new JArray(point.x, point.y, point.z); })) };
        }
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
    }
}
#endif
