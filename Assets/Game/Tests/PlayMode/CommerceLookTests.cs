#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class CommerceLookTests
    {
        [UnityTest]
        public IEnumerator WalletTitleKeepsTheFrozenReferenceInkWeight()
        {
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null));
            string output = Environment.GetEnvironmentVariable("ASTRAL_COMMERCE_LOOK");
            Assert.That(output, Is.Not.Null.And.Not.Empty, "A D-drive output directory is required.");
            Assert.That(Path.GetFullPath(output).StartsWith("D:", StringComparison.OrdinalIgnoreCase), Is.True);
            string folder = Path.Combine(output, "Title" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(folder);
            var canvasObject = new GameObject("TitleCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.planeDistance = 1;
            var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1;
            var cameraObject = new GameObject("TitleCamera", typeof(Camera)); var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black; camera.cullingMask = 1 << 30;
            var target = RenderTexture.GetTemporary(2464, 1200, 24); camera.targetTexture = target; canvas.worldCamera = camera;
            var rows = new JArray(); JObject current = null;
            try
            {
                var source = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/WalletBuy.prefab");
                Assert.That(source, Is.Not.Null);
                var root = Object.Instantiate(source, canvasObject.transform, false); root.SetActive(true); Layer(canvasObject.transform);
                var title = root.GetComponent<BindingMap>().Require<GameText>("title"); title.text = "购买旗帜";
                var material = title.fontSharedMaterial; var style = title.fontStyle; var weight = title.fontWeight;
                var light = Assets.LoadAssetAtPath<Material>("Assets/Game/Common/Res/Materials/SourMessaButtLab0350.mat");
                Assert.That(light, Is.Not.Null, "Use the existing source-message material; do not invent another contour.");
                string[] names = { "Current", "CocosGeometry", "LightBold30", "LightBold29p5", "RewardRegular30", "RewardRegular29" };
                float[] sizes = { title.fontSize, 31.5f, 30, 29.5f, 30, 29 };
                var originalScale = title.rectTransform.localScale;
                for (int mode = 0; mode < names.Length; mode++)
                {
                    string name = names[mode];
                    title.fontSharedMaterial = mode == 2 || mode == 3 ? light : material;
                    title.fontStyle = mode == 0 ? style : mode == 2 || mode == 3 ? FontStyles.Bold : FontStyles.Normal;
                    title.fontWeight = mode == 0 ? weight : FontWeight.Regular;
                    title.fontSize = sizes[mode];
                    title.rectTransform.localScale = mode == 1 ? new Vector3(31 / 31.5f, 1, 1) : originalScale;
                    Canvas.ForceUpdateCanvases(); title.ForceMeshUpdate(true, true); yield return null; Canvas.ForceUpdateCanvases(); camera.Render();
                    var previous = RenderTexture.active; var image = new Texture2D(304, 90, TextureFormat.RGB24, false);
                    try
                    {
                        RenderTexture.active = target; image.ReadPixels(new Rect(1080, 890, 304, 90), 0, 0); image.Apply();
                        var pixels = image.GetPixels32(); int area = 0, minX = 304, maxX = -1, minY = 90, maxY = -1;
                        for (int y = 0; y < 90; y++) for (int x = 0; x < 304; x++)
                        {
                            var pixel = pixels[y * 304 + x]; if (Math.Min(pixel.r, Math.Min(pixel.g, pixel.b)) < 220) continue;
                            area++; minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                        }
                        var row = new JObject { ["mode"] = name, ["whitePixels"] = area, ["inkWidth"] = maxX - minX + 1,
                            ["inkHeight"] = maxY - minY + 1, ["fontSize"] = title.fontSize, ["style"] = title.fontStyle.ToString(),
                            ["material"] = Assets.GetAssetPath(title.fontSharedMaterial), ["outline"] = title.fontSharedMaterial.GetFloat(ShaderUtilities.ID_OutlineWidth), ["scaleX"] = title.rectTransform.localScale.x,
                            ["glyphFonts"] = new JArray(title.textInfo.characterInfo.Take(title.textInfo.characterCount).Where(glyph => glyph.isVisible).Select(glyph => new JObject {
                                ["code"] = (int)glyph.character, ["font"] = Assets.GetAssetPath(glyph.fontAsset), ["guid"] = UnityEditor.AssetDatabase.AssetPathToGUID(Assets.GetAssetPath(glyph.fontAsset)) })) };
                        rows.Add(row); if (mode == 0) current = row;
                        File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
                    }
                    finally { RenderTexture.active = previous; Object.DestroyImmediate(image); }
                }
                File.WriteAllText(Path.Combine(folder, "Probe.json"), new JObject {
                    ["reference"] = ".artifacts/CommerceSpectate/Reference/KeyFrames/Ref004.jpg", ["referenceBlackLeft"] = 144,
                    ["referenceThreshold"] = 220, ["referenceWhitePixels"] = 4615, ["referenceInkWidth"] = 194,
                    ["roiTopLeft"] = new JArray(1080, 220, 304, 90), ["fixture"] = true,
                    ["sourceGeometry"] = "pvp_config_buy txt_title=50font*.62x/.63y =>31x/31.5y. EpicSeven.ttf is byte-identical to source daum.ttf. A configured fallback does not prove glyph selection; actual per-glyph font GUID/path are recorded. 30/29.5/29 are explicit render-fitting candidates, not claimed source font sizes.", ["modes"] = rows }.ToString());
                if (Environment.GetEnvironmentVariable("ASTRAL_COMMERCE_BODY_PROBE") == "1")
                    yield return BodySamples(root.GetComponent<BindingMap>(), camera, target, folder);
                foreach (JObject row in rows)
                    Assert.That((int)row["whitePixels"], Is.GreaterThan(1000), "Invalid fixture: the real title must render nonblack before comparing its reference ink weight: " + row["mode"]);
                Assert.That((int)current["inkWidth"], Is.InRange(186, 202), "The actual title must preserve the reference word width, not thicken into a white block.");
                Assert.That((int)current["whitePixels"], Is.InRange(3922, 5307), "Reference4615white pixels at1200height; allow15% for JPEG/SDF edges, not47% extra ink.");
            }
            finally
            {
                camera.targetTexture = null; RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(canvasObject); Object.DestroyImmediate(cameraObject);
            }
            void Layer(Transform node) { node.gameObject.layer = 30; foreach (Transform child in node) Layer(child); }
        }

        [Test]
        public void WalletGreenVariantUsesTheOriginalRoundedNormalAndPressedSkin()
        {
            var root = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/Styles/PopupGreen/ConfirmButton.prefab");
            Assert.That(root, Is.Not.Null);
            var button = root.GetComponent<BindingMap>().Require<GameButton>("button");
            Assert.That(Hash(((Image)button.targetGraphic).sprite), Is.EqualTo("225a05c81de08f57d930dff6d67d57cd29aef9d384a9c57c272002fd91d5bdbc"));
            Assert.That(Hash(button.spriteState.pressedSprite), Is.EqualTo("09b9ed3c465af65605433d5168dc55e93a35d0fd42b4fa08ac23aaf4fd122a60"));
        }

        [Test]
        public void WalletArrowsKeepTheActualSourceCapsSizeAndOpacity()
        {
            var root = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/WalletBuy.prefab");
            var sprite = Assets.LoadAssetAtPath<Sprite>(UnityEditor.AssetDatabase.GUIDToAssetPath("38ea0c40e5195272a9dd133c05dc92f9"));
            var arrows = root.GetComponentsInChildren<Image>(true).Where(image => image.sprite == sprite).ToArray();
            Assert.That(arrows.Length, Is.EqualTo(2));
            foreach (var arrow in arrows)
            {
                Assert.That(arrow.type, Is.EqualTo(Image.Type.Sliced));
                Assert.That(arrow.sprite.border, Is.EqualTo(new Vector4(0, 29, 22, 29)));
                Assert.That(arrow.rectTransform.sizeDelta, Is.EqualTo(new Vector2(44, 89)));
                Assert.That(arrow.preserveAspect, Is.False);
                Assert.That(arrow.color.a, Is.EqualTo(25 / 255f).Within(.000001f));
                Assert.That(arrow.material.shader.name, Is.EqualTo("AstralOath/UI/SourceOverlay"));
            }
        }

        static string Hash(Sprite sprite)
        {
            Assert.That(sprite, Is.Not.Null);
            using var algorithm = SHA256.Create();
            return BitConverter.ToString(algorithm.ComputeHash(File.ReadAllBytes(Assets.GetAssetPath(sprite)))).Replace("-", "").ToLowerInvariant();
        }

        static IEnumerator BodySamples(BindingMap map, Camera camera, RenderTexture target, string folder)
        {
            var labels = new[] { map.Require<GameText>("cost0"), map.Require<GameText>("grant0"), map.Require<GameText>("owned0") };
            labels[0].text = "100"; labels[1].text = "5"; labels[2].text = "持有：150948";
            var instruction = map.Require<GameText>("instruction"); instruction.text = "可利用以下货币立即购买旗帜。";
            var original = labels.Select(label => label.fontSharedMaterial).ToArray(); var instructionInk = instruction.fontSharedMaterial;
            var clones = original.Select(material => new Material(material)).ToArray();
            var plain = new Material(instruction.font.material); plain.DisableKeyword("OUTLINE_ON");
            plain.SetFloat(ShaderUtilities.ID_OutlineWidth, 0); plain.SetFloat(ShaderUtilities.ID_FaceDilate, 0);
            var result = new JArray();
            try
            {
                for (int mode = 0; mode < 2; mode++)
                {
                    for (int index = 0; index < labels.Length; index++)
                    {
                        clones[index].SetFloat(ShaderUtilities.ID_FaceDilate, .18f);
                        labels[index].fontSharedMaterial = mode == 0 ? original[index] : clones[index];
                    }
                    instruction.fontSharedMaterial = mode == 0 ? instructionInk : plain;
                    foreach (var label in labels.Concat(new[] { instruction })) label.ForceMeshUpdate(true, true);
                    Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases(); camera.Render();
                    string name = mode == 0 ? "Current" : "PrivateFace";
                    Crop(name + "Body", new Rect(800, 1200 - 755, 440, 130));
                    Crop(mode == 0 ? "CurrentInstruction" : "PlainInstruction", new Rect(900, 1200 - 445, 680, 80));
                    foreach (var label in labels.Concat(new[] { instruction }))
                        result.Add(new JObject { ["mode"] = name, ["role"] = label.name, ["fontSize"] = label.fontSize, ["color"] = label.color.ToString(),
                            ["rect"] = label.rectTransform.rect.ToString(), ["outline"] = label.fontSharedMaterial.GetFloat(ShaderUtilities.ID_OutlineWidth),
                            ["face"] = label.fontSharedMaterial.GetFloat(ShaderUtilities.ID_FaceDilate),
                            ["glyphs"] = new JArray(label.textInfo.characterInfo.Take(label.textInfo.characterCount).Where(glyph => glyph.isVisible).Select(glyph => new JObject {
                                ["code"] = (int)glyph.character, ["font"] = Assets.GetAssetPath(glyph.fontAsset), ["guid"] = UnityEditor.AssetDatabase.AssetPathToGUID(Assets.GetAssetPath(glyph.fontAsset)),
                                ["atlases"] = new JArray(glyph.fontAsset.atlasTextures.Where(texture => texture).Select(texture => Assets.GetAssetPath(texture))) })) });
                }
                File.WriteAllText(Path.Combine(folder, "BodyProbe.json"), new JObject { ["fixture"] = true, ["productMaterialsUnchanged"] = true,
                    ["scope"] = "Two controlled private-material comparisons only: counter/owned Face.18 with originalW.18; instructionoutline-off. Rectangles,positions,colors andfontSizes fixed. No visual approval asserted.", ["samples"] = result }.ToString());
            }
            finally
            {
                for (int index = 0; index < labels.Length; index++) { labels[index].fontSharedMaterial = original[index]; Object.DestroyImmediate(clones[index]); }
                instruction.fontSharedMaterial = instructionInk; Object.DestroyImmediate(plain);
            }
            void Crop(string name, Rect rect)
            {
                var previous = RenderTexture.active; var image = new Texture2D((int)rect.width, (int)rect.height, TextureFormat.RGB24, false);
                try { RenderTexture.active = target; image.ReadPixels(rect, 0, 0); image.Apply(); File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG()); }
                finally { RenderTexture.active = previous; Object.DestroyImmediate(image); }
            }
        }
    }
}
#endif
