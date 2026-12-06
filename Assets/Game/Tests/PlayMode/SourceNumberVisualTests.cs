#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SourceNumberVisualTests
    {
        const int Width = 256, Height = 96;
        const float SourceScale = .855f;

        [Serializable]
        sealed class Metrics
        {
            public string text = "+15", coordinateOrigin = "bottom-left readback pixels";
            public string sourceShader = "UI/Default", candidateShader;
            public string clipping;
            public int width = Width, height = Height, sourceCoveredPixels, textCoveredPixels, maskDifferentPixels;
            public int maskBoundaryQuantizationPixels;
            public int unionPixels, maxRgbaDifference, maxAlphaDifference;
            public float meanAbsoluteRgba, meanAbsoluteAlpha;
            public int[] sourceBounds, textBounds;
            public int[] uniformUiDefaultRgba, uniformTmpBitmapRgba;
        }

        [UnityTest]
        public IEnumerator PlusFifteenBitmapTextMatchesTheSourceSpriteComposition() => CompareComposition(false);

        [UnityTest]
        public IEnumerator OriginalUiAndLegacyBitmapAlphaProbeRetainsProductionTmpMetadata() => CompareComposition(true);

        [UnityTest]
        public IEnumerator RectMask2DClipsTheWholeBitmapNumberLikeItsOriginalImages() => CompareComposition(false, "rectmask2d");

        [UnityTest]
        public IEnumerator StencilMaskClipsTheWholeBitmapNumberLikeItsOriginalImages() => CompareComposition(false, "stencil");

        IEnumerator CompareComposition(bool includeBlendProbe, string clipping = null)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("This comparison needs a graphical Unity run; no pixel equivalence is inferred from mesh metadata.");
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EquipmentEnhancementDigits.asset");
            Assert.That(font, Is.Not.Null);
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Source numeral pixel comparison"), typeof(RectTransform), typeof(Canvas));
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32)
                { antiAliasing = 1, filterMode = FilterMode.Point };
            Texture2D source = null, text = null, rgbaDifference = null, alphaDifference = null;
            Texture2D uniform = null, uiProbe = null, bitmapProbe = null;
            Sprite uniformSprite = null;
            var sourceSprites = new List<Sprite>();
            var sourceTextures = new List<Texture2D>();
            Material uiProbeMaterial = null, bitmapProbeMaterial = null;
            var previous = RenderTexture.active;
            Camera camera = null;
            try
            {
                root.layer = 31;
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                ((RectTransform)root.transform).sizeDelta = new Vector2(Width, Height);
                var parent = root.transform;
                if (clipping != null)
                {
                    var clip = Child("Actual " + clipping, root.transform);
                    ((RectTransform)clip.transform).sizeDelta = new Vector2(28, 18);
                    if (clipping == "rectmask2d") clip.AddComponent<RectMask2D>();
                    else
                    {
                        clip.AddComponent<Image>().color = Color.white;
                        clip.AddComponent<Mask>().showMaskGraphic = false;
                    }
                    parent = clip.transform;
                }
                var reference = Child("Original source sprites", parent);
                // This temporary reference exists only inside the test. It is
                // the old source composition, not a product digit-image pool.
                string value = "+15";
                float[] pen = { 0, 15, 31 };
                for (int i = 0; i < value.Length; i++)
                {
                    var node = Child("Original " + value[i], reference.transform);
                    var image = node.AddComponent<Image>();
                    var numberTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    sourceTextures.Add(numberTexture);
                    string path = "itxt_num" + (value[i] == '+' ? "plus" : value[i].ToString()) + "_b.png";
                    Assert.That(numberTexture.LoadImage(global::AstralOath.Editor.ArenaUiBuilder.ReadNumberGlyph(path)), Is.True);
                    numberTexture.filterMode = FilterMode.Bilinear;
                    numberTexture.wrapMode = TextureWrapMode.Clamp;
                    var numberSprite = Sprite.Create(numberTexture, new Rect(0, 0, numberTexture.width, numberTexture.height),
                        Vector2.one * .5f, 100f, 0, SpriteMeshType.FullRect);
                    sourceSprites.Add(numberSprite);
                    image.sprite = numberSprite;
                    Assert.That(image.sprite.rect.size, Is.EqualTo(new Vector2(26, 34)));
                    image.color = Color.white;
                    image.raycastTarget = false;
                    image.useSpriteMesh = false;
                    image.preserveAspect = false;
                    var box = image.rectTransform;
                    box.anchorMin = box.anchorMax = new Vector2(.5f, .5f);
                    box.pivot = Vector2.zero;
                    box.sizeDelta = new Vector2(26, 34) * SourceScale;
                    box.anchoredPosition = new Vector2(pen[i] - 57f / 2, -34f / 2) * SourceScale;
                    node.transform.SetAsFirstSibling();
                }
                var candidate = Child("Whole GameText", parent);
                var label = candidate.AddComponent<GameText>();
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = Vector2.one * .5f;
                label.rectTransform.sizeDelta = new Vector2(57, 34) * SourceScale;
                label.font = font;
                label.fontSharedMaterial = font.material;
                label.fontSize = 34 * SourceScale;
                label.fontStyle = FontStyles.Normal;
                label.color = Color.white;
                label.alignment = TextAlignmentOptions.BottomLeft;
                label.margin = Vector4.zero;
                label.enableAutoSizing = false;
                label.enableWordWrapping = false;
                label.enableKerning = false;
                label.characterSpacing = label.wordSpacing = label.lineSpacing = 0;
                label.overflowMode = TextOverflowModes.Overflow;
                label.geometrySortingOrder = VertexSortingOrder.Reverse;
                label.text = value;
                candidate.SetActive(false);
                var cameraNode = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Number pixel camera"), typeof(Camera));
                cameraNode.transform.SetParent(root.transform, false);
                cameraNode.transform.localPosition = new Vector3(0, 0, -10);
                camera = cameraNode.GetComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = Height / 2f;
                camera.aspect = Width / (float)Height;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.cullingMask = 1 << root.layer;
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.targetTexture = target;
                canvas.worldCamera = camera;
                yield return null;
                Canvas.ForceUpdateCanvases();
                source = Capture(camera, target);
                reference.SetActive(false);
                candidate.SetActive(true);
                label.ForceMeshUpdate();
                yield return null;
                Canvas.ForceUpdateCanvases();
                text = Capture(camera, target);

                var expected = source.GetPixels32();
                var actual = text.GetPixels32();
                var metrics = Compare(expected, actual);
                metrics.candidateShader = label.fontSharedMaterial.shader.name;
                metrics.clipping = clipping ?? "none";
                var rgba = new Color32[expected.Length];
                var alpha = new Color32[expected.Length];
                for (int i = 0; i < expected.Length; i++)
                {
                    rgba[i] = new Color32((byte)Math.Abs(expected[i].r - actual[i].r),
                        (byte)Math.Abs(expected[i].g - actual[i].g), (byte)Math.Abs(expected[i].b - actual[i].b), 255);
                    byte difference = (byte)Math.Abs(expected[i].a - actual[i].a);
                    alpha[i] = new Color32(difference, difference, difference, 255);
                }
                rgbaDifference = Texture(rgba);
                alphaDifference = Texture(alpha);
                string directory = OutputDirectory();
                if (includeBlendProbe) directory = Path.Combine(directory, "ui-default-pass-probe");
                else if (clipping != null) directory = Path.Combine(directory, "mask-" + clipping);
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory, "plus15-source.png"), source.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(directory, "plus15-text.png"), text.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(directory, "plus15-rgb-absolute-difference.png"), rgbaDifference.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(directory, "plus15-alpha-absolute-difference.png"), alphaDifference.EncodeToPNG());
                if (includeBlendProbe)
                {
                    // A constant alpha=128 Image isolates shader blending from
                    // font UVs, atlas padding, outlines and vertex pixel snap.
                    candidate.SetActive(false);
                    uniform = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                    uniform.SetPixel(0, 0, new Color32(255, 255, 255, 128));
                    uniform.Apply();
                    uniformSprite = Sprite.Create(uniform, new Rect(0, 0, 1, 1), Vector2.one * .5f);
                    var probe = Child("Constant alpha blend probe", root.transform).AddComponent<Image>();
                    probe.sprite = uniformSprite;
                    probe.color = Color.white;
                    probe.raycastTarget = false;
                    probe.useSpriteMesh = false;
                    probe.rectTransform.sizeDelta = new Vector2(24, 24);
                    uiProbeMaterial = new Material(Shader.Find("UI/Default")) { mainTexture = uniform };
                    probe.material = uiProbeMaterial;
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    uiProbe = Capture(camera, target);
                    metrics.uniformUiDefaultRgba = Pixel(uiProbe.GetPixels32()[Width / 2 + Height / 2 * Width]);
                    File.WriteAllBytes(Path.Combine(directory, "uniform-alpha128-ui-default.png"), uiProbe.EncodeToPNG());
                    bitmapProbeMaterial = new Material(Shader.Find("TextMeshPro/Bitmap Custom Atlas")) { mainTexture = uniform };
                    probe.material = bitmapProbeMaterial;
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    bitmapProbe = Capture(camera, target);
                    metrics.uniformTmpBitmapRgba = Pixel(bitmapProbe.GetPixels32()[Width / 2 + Height / 2 * Width]);
                    File.WriteAllBytes(Path.Combine(directory, "uniform-alpha128-tmp-bitmap.png"), bitmapProbe.EncodeToPNG());
                }
                string json = JsonUtility.ToJson(metrics, true);
                File.WriteAllText(Path.Combine(directory, "plus15-metrics.json"), json);
                Debug.Log("SourceNumberVisual " + directory + "\n" + json);

                Assert.That(metrics.sourceCoveredPixels, Is.GreaterThan(100), "The source reference must actually render.");
                if (clipping != null)
                {
                    Assert.That(metrics.sourceBounds[0], Is.GreaterThanOrEqualTo(Width / 2 - 14));
                    Assert.That(metrics.sourceBounds[1], Is.GreaterThanOrEqualTo(Height / 2 - 9));
                    Assert.That(metrics.sourceBounds[2], Is.LessThanOrEqualTo(Width / 2 + 14));
                    Assert.That(metrics.sourceBounds[3], Is.LessThanOrEqualTo(Height / 2 + 9));
                    Assert.That(root.GetComponentsInChildren<GameText>(true).Length, Is.EqualTo(1));
                    Assert.That(candidate.GetComponentsInChildren<Image>(true), Is.Empty);
                }
                if (clipping == null)
                {
                    Assert.That(metrics.textBounds, Is.EqualTo(metrics.sourceBounds), "Keep original coverage bounds without recentering readbacks.");
                    Assert.That(metrics.maskDifferentPixels, Is.Zero, "The alpha>127 coverage mask must retain every original outline pixel.");
                }
                else
                {
                    // Rect clipping can quantize an exact half-alpha edge to
                    // 127 or 128. Raw masks/bounds stay in the receipt; only
                    // these exact one-step pairs may differ at the threshold.
                    Assert.That(metrics.maskDifferentPixels, Is.EqualTo(metrics.maskBoundaryQuantizationPixels));
                }
                // At most one 8-bit rounding step, never a visual tolerance for
                // missing outline, changed opacity, different size or spacing.
                Assert.That(metrics.maxAlphaDifference, Is.LessThanOrEqualTo(1));
                Assert.That(metrics.meanAbsoluteAlpha, Is.LessThanOrEqualTo(.1f));
                Assert.That(metrics.maxRgbaDifference, Is.LessThanOrEqualTo(1));
            }
            finally
            {
                RenderTexture.active = previous;
                if (camera) { camera.enabled = false; camera.targetTexture = null; }
                root.SetActive(false);
                Object.Destroy(root);
                target.Release();
                Object.Destroy(target);
                if (source) Object.Destroy(source);
                if (text) Object.Destroy(text);
                if (rgbaDifference) Object.Destroy(rgbaDifference);
                if (alphaDifference) Object.Destroy(alphaDifference);
                if (uiProbe) Object.Destroy(uiProbe);
                if (bitmapProbe) Object.Destroy(bitmapProbe);
                if (uiProbeMaterial) Object.Destroy(uiProbeMaterial);
                if (bitmapProbeMaterial) Object.Destroy(bitmapProbeMaterial);
                if (uniformSprite) Object.Destroy(uniformSprite);
                if (uniform) Object.Destroy(uniform);
                foreach (var sprite in sourceSprites) Object.Destroy(sprite);
                foreach (var texture in sourceTextures) Object.Destroy(texture);
            }
        }

        static int[] Pixel(Color32 color) => new[] { (int)color.r, color.g, color.b, color.a };

        static GameObject Child(string name, Transform parent)
        {
            var node = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(name), typeof(RectTransform));
            node.layer = parent.gameObject.layer;
            node.transform.SetParent(parent, false);
            var rect = (RectTransform)node.transform;
            rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(Width, Height);
            return node;
        }

        static Texture2D Capture(Camera camera, RenderTexture target)
        {
            camera.Render();
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                texture.Apply();
            }
            finally { RenderTexture.active = previous; }
            return texture;
        }

        static Texture2D Texture(Color32[] values)
        {
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            texture.SetPixels32(values); texture.Apply(); return texture;
        }

        static Metrics Compare(Color32[] source, Color32[] text)
        {
            var result = new Metrics { sourceBounds = Bounds(source), textBounds = Bounds(text) };
            long rgba = 0, alpha = 0;
            for (int i = 0; i < source.Length; i++)
            {
                bool a = source[i].a > 127, b = text[i].a > 127;
                if (a) result.sourceCoveredPixels++;
                if (b) result.textCoveredPixels++;
                if (a != b)
                {
                    result.maskDifferentPixels++;
                    if ((source[i].a == 127 && text[i].a == 128) || (source[i].a == 128 && text[i].a == 127))
                        result.maskBoundaryQuantizationPixels++;
                }
                if (source[i].a == 0 && text[i].a == 0) continue;
                result.unionPixels++;
                int dr = Math.Abs(source[i].r - text[i].r), dg = Math.Abs(source[i].g - text[i].g);
                int db = Math.Abs(source[i].b - text[i].b), da = Math.Abs(source[i].a - text[i].a);
                rgba += dr + dg + db + da; alpha += da;
                result.maxRgbaDifference = Math.Max(result.maxRgbaDifference, Math.Max(Math.Max(dr, dg), Math.Max(db, da)));
                result.maxAlphaDifference = Math.Max(result.maxAlphaDifference, da);
            }
            result.meanAbsoluteRgba = rgba / (float)Math.Max(1, result.unionPixels * 4);
            result.meanAbsoluteAlpha = alpha / (float)Math.Max(1, result.unionPixels);
            return result;
        }

        static int[] Bounds(Color32[] pixels)
        {
            int left = Width, bottom = Height, right = -1, top = -1;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a <= 127) continue;
                int x = i % Width, y = i / Width;
                left = Math.Min(left, x); right = Math.Max(right, x);
                bottom = Math.Min(bottom, y); top = Math.Max(top, y);
            }
            return new[] { left, bottom, right + 1, top + 1 };
        }

        static string OutputDirectory()
        {
            string configured = Environment.GetEnvironmentVariable("ASTRAL_SOURCE_NUMBER_VISUAL_DIR");
            if (!string.IsNullOrEmpty(configured)) return Path.GetFullPath(configured);
            for (var directory = new DirectoryInfo(Application.dataPath); directory != null; directory = directory.Parent)
                if (directory.Name == ".artifacts") return Path.Combine(directory.FullName, "hero-ui-followup", "number-visual");
            return Path.Combine(Directory.GetParent(Application.dataPath).FullName, ".artifacts", "source-number-visual");
        }
    }
}
#endif
