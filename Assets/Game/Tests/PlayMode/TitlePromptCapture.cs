#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class TitlePromptCapture
    {
        const int Width = 2464, Height = 1200;
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Rect ReferenceCrop = new Rect(752, 10, 960, 340);
        static readonly Rect ControlCrop = new Rect(752, 10, 960, 390);
        sealed class PendingCapture
        {
            internal Texture2D Texture;
            internal string Path;
            internal JObject Probe;
        }
        static readonly string[] Watched = {
            "Assets/Game/Bootstrap/EntryScreen.cs",
            "Assets/Game/Bootstrap/Resources/Entry/StartGlow.png",
            "Assets/Game/Bootstrap/Resources/Entry/StartGlowInk.mat",
            "Assets/Game/Bootstrap/Resources/Entry/StartPromptInk.mat",
            "Assets/Game/Common/Res/Fonts/EpicSeven.asset",
            "Assets/Game/Modules/FoundationDemo/Res/Fonts/FoundationFont.asset" };

        sealed class Fixture : IDisposable
        {
            internal readonly GameObject Root;
            internal readonly Camera Camera;
            internal readonly RenderTexture Target;
            internal readonly GameText Hint;
            internal readonly Image Glow;
            internal readonly Task Pending;
            internal readonly Component Pulse;
            internal readonly float Started;
            internal readonly Sprite Theme;
            readonly IDisposable screen;
            readonly CancellationTokenSource cancel = new CancellationTokenSource();
            internal Fixture()
            {
                Root = new GameObject("TitlePromptCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                Camera = new GameObject("TitlePromptCamera", typeof(Camera)).GetComponent<Camera>();
                Camera.enabled = false; Camera.clearFlags = CameraClearFlags.SolidColor;
                Camera.backgroundColor = new Color32(8, 14, 23, 255); Camera.cullingMask = 1 << 31;
                Camera.nearClipPlane = .1f; Camera.farClipPlane = 10;
                Target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32); Camera.targetTexture = Target;
                var canvas = Root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = Camera; canvas.planeDistance = 1; canvas.scaleFactor = Height / 1080f;
                var scaler = Root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1; scaler.enabled = false;
                var template = new GameObject("TitlePromptTemplate", typeof(RectTransform), typeof(GameText)).GetComponent<GameText>();
                template.transform.SetParent(Root.transform, false);
                template.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
                Assert.That(template.font, Is.Not.Null); template.gameObject.SetActive(false);
                var type = typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.EntryScreen");
                screen = (IDisposable)Activator.CreateInstance(type, Hidden, null, new object[] { Root.transform, template }, null);
                // This is the existing project's title theme, not the tournament
                // theme in the reference. No reference image is fed into the UI.
                Theme = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Entry/N26HalloweenBg.jpg");
                Assert.That(Theme, Is.Not.Null);
                Pending = (Task)type.GetMethod("WaitForStartAsync").Invoke(screen, new object[] { Theme, cancel.Token });
                Hint = Root.GetComponentsInChildren<GameText>(true).Single(item => item.name == NodeLabel.Format("Start prompt"));
                Glow = Root.GetComponentsInChildren<Image>(true).Single(item => item.name == NodeLabel.Format("StartGlow"));
                Pulse = Hint.GetComponents<Component>().Single(item => item.GetType().Name == "EntryScreenPulse");
                Started = (float)Pulse.GetType().GetField("start", Hidden).GetValue(Pulse);
                // Off-screen targets must not inherit an unrelated Editor
                // GameView's safe area. This fixture explicitly tests full safe
                // area; notch handling remains outside this capture's claim.
                foreach (var safe in Root.GetComponentsInChildren<SafeAreaLayout>(true))
                {
                    safe.enabled = false;
                    var rect = (RectTransform)safe.transform;
                    rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                    rect.offsetMin = rect.offsetMax = Vector2.zero;
                }
                foreach (var node in Root.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 31;
                Canvas.ForceUpdateCanvases(); Hint.ForceMeshUpdate(true, true);
            }
            public void Dispose()
            {
                cancel.Cancel(); screen.Dispose(); cancel.Dispose();
                if (Root) Object.DestroyImmediate(Root);
                if (Camera) { Camera.targetTexture = null; Object.DestroyImmediate(Camera.gameObject); }
                RenderTexture.ReleaseTemporary(Target);
            }
        }

        [UnityTest]
        public IEnumerator ActualPromptRendersContinuousPulseAndSeparateBlueEllipse()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_TITLE_PROMPT_QA");
            if (string.IsNullOrWhiteSpace(output)) output = Path.GetFullPath(Path.Combine(Application.dataPath,
                "../.artifacts/entry-filter-review/TitlePromptFix/ActualCapture"));
            Directory.CreateDirectory(output); Directory.CreateDirectory(Path.Combine(output, "Frames"));
            Directory.CreateDirectory(Path.Combine(output, "Snapshots"));
            var hashes = Watched.ToDictionary(path => path, Hash);
            var samples = new JArray(); var snapshots = new JArray();
            var deferred = new List<PendingCapture>();
            float oldTimeScale = Time.timeScale;
            try
            {
                using var fixture = new Fixture(); Time.timeScale = 0;
                yield return null;
                Canvas.ForceUpdateCanvases(); fixture.Hint.ForceMeshUpdate(true, true);
                Assert.That(fixture.Hint.text, Is.EqualTo("轻触画面开始"));
                var glyphs = Glyphs(fixture.Hint);
                var geometry = new JObject { ["prompt"] = Geometry(fixture.Hint.rectTransform, fixture.Camera),
                    ["ellipse"] = Geometry(fixture.Glow.rectTransform, fixture.Camera),
                    ["fontStyle"] = fixture.Hint.fontStyle.ToString(), ["fontSize"] = fixture.Hint.fontSize,
                    ["glyphs"] = glyphs, ["ellipseSprite"] = AssetDatabase.GetAssetPath(fixture.Glow.sprite),
                    ["ellipseShader"] = fixture.Glow.material.shader.name,
                    ["outline"] = fixture.Hint.fontSharedMaterial.GetFloat("_OutlineWidth"),
                    ["faceDilate"] = fixture.Hint.fontSharedMaterial.GetFloat("_FaceDilate") };
                File.WriteAllText(Path.Combine(output, "Geometry.json"), geometry.ToString());
                Assert.That(glyphs.Count, Is.EqualTo(6));
                Assert.That(glyphs.All(row => (string)row["sourceFontGuid"] == "34a0c5df9db215242bd6fafaa2956cea"), Is.True);
                float next = 0, wallStart = Time.realtimeSinceStartup;
                float[] snapshotAges = { 0, .30f, .75f, 1.25f, 1.85f, 2.65f, 3.75f, 5.65f };
                int snapshot = 0;
                while (Time.unscaledTime - fixture.Started < 6.10f)
                {
                    float age = Time.unscaledTime - fixture.Started;
                    if (age >= next)
                    {
                        string file = "Frames/Frame" + samples.Count.ToString("D4") + ".png";
                        var pixels = Capture(fixture, ReferenceCrop, Path.Combine(output, file), deferred);
                        samples.Add(new JObject { ["file"] = file, ["ageSeconds"] = age,
                            ["wallSeconds"] = Time.realtimeSinceStartup - wallStart,
                            ["textAlpha"] = fixture.Hint.alpha, ["ellipseAlpha"] = fixture.Glow.color.a,
                            ["pixelProbe"] = pixels, ["waiting"] = !fixture.Pending.IsCompleted });
                        next += 1f / 24;
                    }
                    if (snapshot < snapshotAges.Length && age >= snapshotAges[snapshot])
                    {
                        string prefix = "Snapshots/State" + snapshot.ToString("D2");
                        Capture(fixture, new Rect(0, 0, Width, Height), Path.Combine(output, prefix + "Theme.png"), deferred);
                        var layerSamples = new JObject();
                        var graphics = fixture.Root.GetComponentsInChildren<Graphic>(true);
                        var enabled = graphics.Select(item => item.enabled).ToArray();
                        try
                        {
                            foreach (string layer in new[] { "Prompt", "Text", "Ellipse" })
                            {
                                for (int i = 0; i < graphics.Length; i++)
                                {
                                    bool text = graphics[i].transform == fixture.Hint.transform || graphics[i].transform.IsChildOf(fixture.Hint.transform);
                                    bool ellipse = graphics[i] == fixture.Glow;
                                    graphics[i].enabled = enabled[i] && (layer == "Prompt" ? text || ellipse : layer == "Text" ? text : ellipse);
                                }
                                Canvas.ForceUpdateCanvases();
                                layerSamples[layer] = Capture(fixture, ControlCrop, Path.Combine(output, prefix + layer + ".png"), deferred);
                            }
                        }
                        finally
                        {
                            for (int i = 0; i < graphics.Length; i++) graphics[i].enabled = enabled[i];
                            Canvas.ForceUpdateCanvases();
                        }
                        snapshots.Add(new JObject { ["index"] = snapshot, ["requestedAge"] = snapshotAges[snapshot],
                            ["actualAge"] = age, ["textAlpha"] = fixture.Hint.alpha, ["ellipseAlpha"] = fixture.Glow.color.a,
                            ["prefix"] = prefix, ["layers"] = layerSamples });
                        snapshot++;
                    }
                    Assert.That(fixture.Pending.IsCompleted, Is.False, "Capture must not admit Home without a gesture.");
                    yield return null;
                }
                // Encode and scan after recording, so saving four large snapshot
                // layers cannot skip a short invisible phase in the actual pulse.
                foreach (var capture in deferred)
                {
                    WriteCapture(capture.Texture, capture.Path, capture.Probe);
                    Object.DestroyImmediate(capture.Texture); capture.Texture = null;
                }
                var low = new List<float>(); bool inLow = false;
                foreach (var row in samples)
                {
                    bool dark = (float)row["textAlpha"] < .03f;
                    if (dark && !inLow) low.Add((float)row["ageSeconds"]);
                    inLow = dark;
                }
                var periods = new JArray();
                for (int i = 1; i < low.Count; i++) periods.Add(low[i] - low[i-1]);
                var receipt = new JObject {
                    ["scope"] = "Actual current EntryScreen.WaitForStartAsync and pulse; no service/login/Home, reference image or product-material override. TimeScale0, unscaled animation, explicit full safe area.",
                    ["themeLimit"] = "Current N26HalloweenBg differs from original tournament frame. Theme screenshots are current-project evidence; controlled Prompt/Text/Ellipse layers only hide unrelated in-memory Graphics and are not original full-page matching.",
                    ["theme"] = AssetDatabase.GetAssetPath(fixture.Theme), ["width"] = Width, ["height"] = Height,
                    ["referenceCropTopLeft"] = new JArray(752, 850, 960, 340),
                    ["controlCropTopLeft"] = new JArray(752, 800, 960, 390),
                    ["timing"] = "Actual unscaled age sampled after natural Update; no private start reset. Pixels read during recording; PNG encoding and pixel statistics deferred until the sequence finished. Actual irregular ages and wall times retained; original already-waiting phase remains unconfirmed.",
                    ["geometry"] = geometry, ["sourceHashes"] = JObject.FromObject(hashes),
                    ["lowStarts"] = new JArray(low), ["periodsSeconds"] = periods,
                    ["samples"] = samples, ["snapshots"] = snapshots };
                File.WriteAllText(Path.Combine(output, "Receipt.json"), receipt.ToString());
                Assert.That(samples.Count, Is.GreaterThanOrEqualTo(60));
                Assert.That(snapshot, Is.EqualTo(snapshotAges.Length));
                Assert.That(low.Count, Is.GreaterThanOrEqualTo(3));
                Assert.That(samples.Min(row => (float)row["textAlpha"]), Is.LessThan(.03f));
                Assert.That(samples.Max(row => (float)row["textAlpha"]), Is.GreaterThan(.90f));
                foreach (var period in periods) Assert.That((float)period, Is.EqualTo(1.9f).Within(.18f));
                foreach (var row in samples) Assert.That((float)row["ellipseAlpha"], Is.EqualTo((float)row["textAlpha"] * 127 / 255).Within(.005f));
                var bright = snapshots.OrderByDescending(row => (float)row["textAlpha"]).First();
                var darkSnapshot = snapshots.OrderBy(row => (float)row["textAlpha"]).First();
                Assert.That((int)bright["layers"]["Ellipse"]["changedPixels"], Is.GreaterThan(1000), "Independent blue ellipse did not render.");
                Assert.That((int)bright["layers"]["Text"]["changedPixels"], Is.GreaterThan(100), "Actual glyphs did not render.");
                Assert.That((int)darkSnapshot["layers"]["Prompt"]["maxDelta"], Is.LessThanOrEqualTo(3), "Invisible hold leaves rendered ink/glow behind.");
            }
            finally
            {
                Time.timeScale = oldTimeScale;
                foreach (var capture in deferred) if (capture.Texture) Object.DestroyImmediate(capture.Texture);
            }
            foreach (var hash in hashes) Assert.That(Hash(hash.Key), Is.EqualTo(hash.Value), "Capture must not mutate shared source: " + hash.Key);
        }

        static JArray Glyphs(GameText hint) => new JArray(hint.textInfo.characterInfo.Take(hint.textInfo.characterCount).Select(character => new JObject {
            ["character"] = character.character.ToString(), ["glyphIndex"] = character.textElement?.glyph?.index ?? 0,
            ["font"] = character.fontAsset ? AssetDatabase.GetAssetPath(character.fontAsset) : null,
            ["fontGuid"] = character.fontAsset ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(character.fontAsset)) : null,
            ["sourceFontGuid"] = character.fontAsset && character.fontAsset.sourceFontFile ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(character.fontAsset.sourceFontFile)) : null }));
        static JObject Geometry(RectTransform rect, Camera camera)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            return new JObject { ["anchorsMin"] = new JArray(rect.anchorMin.x, rect.anchorMin.y),
                ["anchorsMax"] = new JArray(rect.anchorMax.x, rect.anchorMax.y), ["size"] = new JArray(rect.rect.width, rect.rect.height),
                ["screenCorners"] = new JArray(corners.Select(p => { var v = RectTransformUtility.WorldToScreenPoint(camera,p); return new JArray(v.x,v.y); })) };
        }
        static JObject Capture(Fixture fixture, Rect crop, string path, List<PendingCapture> deferred)
        {
            var previous = RenderTexture.active;
            var texture = new Texture2D((int)crop.width, (int)crop.height, TextureFormat.RGB24, false);
            bool retained = false;
            try
            {
                fixture.Camera.Render(); RenderTexture.active = fixture.Target;
                texture.ReadPixels(crop, 0, 0);
                var probe = new JObject();
                deferred.Add(new PendingCapture { Texture = texture, Path = path, Probe = probe });
                retained = true;
                return probe;
            }
            finally { RenderTexture.active = previous; if (!retained) Object.DestroyImmediate(texture); }
        }
        static void WriteCapture(Texture2D texture, string path, JObject probe)
        {
                var data = texture.GetPixels32(); Color32 baseline = data[0];
                int count = 0, maximum = 0, minX = texture.width, minY = texture.height, maxX = -1, maxY = -1;
                for (int i = 0; i < data.Length; i++)
                {
                    int delta = Math.Max(Math.Abs(data[i].r-baseline.r), Math.Max(Math.Abs(data[i].g-baseline.g), Math.Abs(data[i].b-baseline.b)));
                    maximum = Math.Max(maximum, delta);
                    if (delta <= 3) continue;
                    count++; int x=i%texture.width, y=i/texture.width;
                    minX=Math.Min(minX,x); minY=Math.Min(minY,y); maxX=Math.Max(maxX,x); maxY=Math.Max(maxY,y);
                }
                File.WriteAllBytes(path, texture.EncodeToPNG());
                probe["baseline"] = new JArray(baseline.r,baseline.g,baseline.b);
                probe["maxDelta"] = maximum;
                probe["changedPixels"] = count;
                probe["boundsBottomLeft"] = count > 0 ? new JArray(minX,minY,maxX+1,maxY+1) : null;
        }
        static string Hash(string path) { using var sha=SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
    }
}
#endif
