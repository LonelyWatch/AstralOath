#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using AstralOath.Client.BattleScene;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // CUTIN diagnostics are separate from the summon poster camera. A source's own
    // transparent edge is not evidence that the poster viewport crops the portrait.
    public sealed class RaviClipTests
    {
        private const string DefinitionPath = "Assets/Game/Modules/Summon/Res/Presentation/RaviSkillLoop/RaviSkillPreview.asset";

        [Test, Explicit("Writes source-timeline reference frames for the reported clipping investigation.")]
        public void CaptureTheFullRaviPreviewTimeline()
        {
            string folder = Environment.GetEnvironmentVariable("ASTRAL_RAVI_TIMELINE");
            Assert.That(folder, Is.Not.Null.And.Not.Empty);
            Directory.CreateDirectory(folder);
            var output = new GameObject("RaviTimeline", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            output.rectTransform.sizeDelta = new Vector2(1280, 720);
            try
            {
                var definition = AssetDatabase.LoadAssetAtPath<BattleSkillPreviewDefinition>(DefinitionPath);
                using var session = definition.Create(output);
                File.WriteAllText(Path.Combine(folder, "Duration.txt"), session.Duration.ToString(CultureInfo.InvariantCulture));
                for (int i = 0; i <= Mathf.CeilToInt(session.Duration / .16f); i++)
                {
                    Capture((RenderTexture)output.texture, Path.Combine(folder, "Frame" + i.ToString("000") + ".png"));
                    session.Step(.16f);
                }
            }
            finally { Object.DestroyImmediate(output.gameObject); }
        }

        [TestCase(1280, 720)]
        [TestCase(1920, 720)]
        [TestCase(960, 720)]
        public void RaviCutinUsesTheWholeOutputSurfaceWithoutAnExtraRightClip(int width, int height)
        {
            var definition = AssetDatabase.LoadAssetAtPath<BattleSkillPreviewDefinition>(DefinitionPath);
            Assert.That(definition, Is.Not.Null);
            var cutin = definition.SkillAssets.Single(asset => asset.source == "cut/fhd/sk_c1019_3.webp");
            var output = new GameObject("RaviClipSurface", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            output.rectTransform.sizeDelta = new Vector2(width, height);
            var folder = Environment.GetEnvironmentVariable("ASTRAL_RAVI_CAPTURE_DIR") ??
                Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/RaviPreviewFix/Visual/Observed"));
            Directory.CreateDirectory(folder);
            try
            {
                using var session = definition.Create(output);
                var surface = (RenderTexture)output.texture;
                var camera = Resources.FindObjectsOfTypeAll<Camera>().Single(item => item.targetTexture == surface);
                Assert.That(surface.width, Is.EqualTo(width));
                Assert.That(surface.height, Is.EqualTo(height));
                Assert.That(output.uvRect, Is.EqualTo(new Rect(0, 0, 1, 1)));
                Assert.That(camera.pixelRect, Is.EqualTo(new Rect(0, 0, width, height)));
                MeshRenderer Cutin() => camera.GetComponentsInChildren<MeshRenderer>()
                    .SingleOrDefault(renderer => renderer.sharedMaterial &&
                        cutin.pages.Contains(renderer.sharedMaterial.mainTexture as Texture2D));

                MeshRenderer layer = null;
                // Follow the actual graph clock; do not replace choreography with a fabricated cutin.
                for (int step = 0; step < 300 && !layer; step++)
                {
                    session.Step(.02f);
                    layer = Cutin();
                }
                Assert.That(layer, Is.Not.Null, "The real c_ravi_skill_03 must reach its source cut-in.");
                Assert.That(layer.sharedMaterial.mainTexture, Is.SameAs(cutin.pages[0]),
                    "The first captured native frame must be source frame zero.");
                Observe(0, layer);
                for (int step = 0; step < 100 && layer.sharedMaterial.mainTexture != cutin.pages[5]; step++)
                    session.Step(.01f);
                Assert.That(layer.sharedMaterial.mainTexture, Is.SameAs(cutin.pages[5]));
                Observe(5, layer);

                void Observe(int frame, MeshRenderer renderer)
                {
                    var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    var corners = mesh.vertices.Select(point => camera.WorldToViewportPoint(renderer.transform.TransformPoint(point))).ToArray();
                    float left = corners.Min(point => point.x), right = corners.Max(point => point.x);
                    float bottom = corners.Min(point => point.y), top = corners.Max(point => point.y);
                    string key = width + "x" + height + "Frame" + frame.ToString("00");
                    TestContext.WriteLine(string.Format(CultureInfo.InvariantCulture,
                        "{0}: clock={1:F6}, camera={2}, source={3}x{4}, quad=({5:F6},{6:F6})..({7:F6},{8:F6})",
                        key, session.Elapsed, camera.pixelRect, cutin.pages[frame].width, cutin.pages[frame].height,
                        left, bottom, right, top));
                    Capture(surface, Path.Combine(folder, key + ".png"));
                    File.WriteAllText(Path.Combine(folder, key + ".txt"), string.Format(CultureInfo.InvariantCulture,
                        "graph=c_ravi_skill_03\nframe={0}\nclock={1:R}\nwidth={2}\nheight={3}\nleft={4:R}\nbottom={5:R}\nright={6:R}\ntop={7:R}\n",
                        frame, session.Elapsed, width, height, left, bottom, right, top));
                    Assert.That(left, Is.LessThanOrEqualTo(.001f), "CUTIN must cover the output's left edge.");
                    Assert.That(right, Is.GreaterThanOrEqualTo(.999f), "CUTIN must reach the output's right edge, not x1100 in a 1280-wide surface.");
                    Assert.That(bottom, Is.LessThanOrEqualTo(.001f));
                    Assert.That(top, Is.GreaterThanOrEqualTo(.999f));
                }
            }
            finally { Object.DestroyImmediate(output.gameObject); }
        }

        private static void Capture(RenderTexture surface, string path)
        {
            var before = RenderTexture.active;
            var picture = new Texture2D(surface.width, surface.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = surface;
                picture.ReadPixels(new Rect(0, 0, surface.width, surface.height), 0, 0);
                picture.Apply();
                File.WriteAllBytes(path, picture.EncodeToPNG());
            }
            finally { RenderTexture.active = before; Object.DestroyImmediate(picture); }
        }
    }
}
#endif
