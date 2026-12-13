using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SourceNumberFontTests
    {
        private const string Common = "Assets/Game/Common/Res/";

        [Test]
        public void DinmedNumbersKeepsStaticGlyphsAndSlashInTheOriginalAtlas()
        {
            var font = Load("DinmedNumbers");
            Assert.That(font.atlasPopulationMode, Is.EqualTo(AtlasPopulationMode.Static));
            Assert.That(font.atlasTextures.Length, Is.EqualTo(1));
            Assert.That(font.material.mainTexture, Is.SameAs(font.atlasTexture));
            Assert.That(new string(font.characterTable.Select(ch => (char)ch.unicode).ToArray()),
                Does.StartWith("0123456789,_ /"), "Keep the existing character order and append the ratio separator.");
            var slash = font.characterTable.Single(ch => ch.unicode == '/').glyph;
            Assert.That(slash.atlasIndex, Is.Zero);
            Assert.That(slash.glyphRect.width * slash.glyphRect.height, Is.Positive);
            Assert.That(slash.metrics.horizontalAdvance, Is.Positive);

            void SameAsset(Object obj, long expected)
            {
                Assert.True(UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out string guid, out long id));
                Assert.That(guid, Is.EqualTo("222de02f21a2fc243811dde141589661"));
                Assert.That(id, Is.EqualTo(expected));
            }
            SameAsset(font, 11400000);
            SameAsset(font.atlasTexture, 7507665648010060143L);
            SameAsset(font.material, -1463222730850196770L);
        }

        [TestCase("HeroLevelBitmapDigits")]
        [TestCase("EnhancementBitmapDigits")]
        public void SharedBitmapNumberGeneratorsArePublic(string name)
        {
            var builder = typeof(AstralOath.Editor.ArenaUiBuilder);
            var method = builder.GetMethod(name, BindingFlags.Public | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "Every page generator must reuse the shared bitmap font generator.");
            Assert.That(method.ReturnType, Is.EqualTo(typeof(TMP_FontAsset)));
        }

        [TestCase("BuildHeroLevelBitmapDigits", '/')]
        [TestCase("BuildEnhancementBitmapDigits", '+')]
        public void ColdCreatingOriginalNumberFontsHasMaterialBeforeTmpValidation(string builder, char extraCharacter)
        {
            string assets = Path.GetFullPath(Application.dataPath).Replace('\\', '/');
            if (!assets.Contains("/.artifacts/UnityProject/"))
                Assert.Ignore("Temporary font creation/deletion runs only in the disposable UnityProject mirror.");
            var method = typeof(AstralOath.Editor.ArenaUiBuilder).GetMethod(builder,
                BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(string) }, null);
            Assert.That(method, Is.Not.Null);
            string path = Common + "Fonts/__SourceNumberFontColdCreate_" + System.Guid.NewGuid().ToString("N") + ".asset";
            Assert.That(AssetDatabase.LoadAssetAtPath<Object>(path), Is.Null);
            var errors = new List<string>();
            void Capture(string message, string trace, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message);
            }
            Application.logMessageReceived += Capture;
            try
            {
                var font = (TMP_FontAsset)method.Invoke(null, new object[] { path });
                Assert.That(font, Is.Not.Null);
                Assert.That(font.material, Is.Not.Null);
                Assert.That(font.material.shader.name, Is.EqualTo("AstralOath/UI/SourceBitmapNumber"));
                Assert.That(font.HasCharacter('0') && font.HasCharacter(extraCharacter) && font.HasCharacter('_'), Is.True);
                string guid = AssetDatabase.AssetPathToGUID(path);
                var material = font.material;
                var atlas = font.atlasTextures[0];
                var cached = (TMP_FontAsset)method.Invoke(null, new object[] { path });
                Assert.That(cached, Is.SameAs(font));
                Assert.That(cached.material, Is.SameAs(material));
                Assert.That(cached.atlasTextures[0], Is.SameAs(atlas));
                Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid), "A valid font and its subassets must not be rebuilt.");
                material.shader = Shader.Find("TextMeshPro/Bitmap Custom Atlas");
                material.SetFloat("_Padding", 0);
                var migrated = (TMP_FontAsset)method.Invoke(null, new object[] { path });
                Assert.That(migrated, Is.SameAs(font));
                Assert.That(migrated.material, Is.SameAs(material));
                Assert.That(migrated.atlasTextures[0], Is.SameAs(atlas));
                Assert.That(migrated.material.shader.name, Is.EqualTo("AstralOath/UI/SourceBitmapNumber"));
                Assert.That(migrated.material.GetFloat("_Padding"), Is.EqualTo(-1));
                Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
                Assert.That(errors, Is.Empty, "A pre-existing default asset must not hide cold-create OnValidate errors.");
            }
            finally
            {
                Application.logMessageReceived -= Capture;
                if (AssetDatabase.LoadAssetAtPath<Object>(path)) AssetDatabase.DeleteAsset(path);
            }
        }

        [TestCase("HeroLevelDigits", 21, 30)]
        [TestCase("EquipmentEnhancementDigits", 26, 34)]
        public void BitmapDigitsKeepOriginalRgbaPixelsAndUntrimmedMetrics(string name, int width, int height)
        {
            var font = Load(name);
            Assert.That(font.faceInfo.pointSize, Is.EqualTo(height));
            Assert.That(font.atlasPopulationMode, Is.EqualTo(AtlasPopulationMode.Static));
            Assert.That(font.material.shader.name, Is.EqualTo("AstralOath/UI/SourceBitmapNumber"));
            Assert.That(font.material.HasProperty("_CullMode"), Is.True);
            Assert.That(font.material.GetFloat("_CullMode"), Is.Zero);
            Assert.That(font.material.GetFloat("_Padding"), Is.EqualTo(-1));
            Assert.That(font.material.FindPass("Default"), Is.GreaterThanOrEqualTo(0));
            var atlas = font.atlasTextures[0];
            Assert.That(font.material.mainTexture, Is.SameAs(atlas));
            Assert.That(atlas.format, Is.EqualTo(TextureFormat.RGBA32));
            Assert.That(atlas.mipmapCount, Is.EqualTo(1));
            string tokens = name == "HeroLevelDigits" ? "0123456789/M" : "+0123456789";
            foreach (char token in tokens)
            {
                Assert.That(font.characterLookupTable.TryGetValue(token, out var character), Is.True, token.ToString());
                var glyph = character.glyph;
                int glyphWidth = token == 'M' ? 61 : width;
                Assert.That(glyph.metrics.width, Is.EqualTo(glyphWidth));
                Assert.That(glyph.metrics.height, Is.EqualTo(height));
                Assert.That(glyph.metrics.horizontalBearingX, Is.Zero);
                Assert.That(glyph.metrics.horizontalBearingY, Is.EqualTo(height));
                Assert.That(glyph.metrics.horizontalAdvance, Is.EqualTo(token == 'M' ? 61 : token == '+' ? 15 : 16));
                Assert.That(glyph.glyphRect.width, Is.EqualTo(glyphWidth));
                Assert.That(glyph.glyphRect.height, Is.EqualTo(height));
                var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    string path = name == "HeroLevelDigits"
                        ? "hero_lv_" + (token == '/' ? "s" : token == 'M' ? "max" : token.ToString()) + ".png"
                        : "itxt_num" + (token == '+' ? "plus" : token.ToString()) + "_b.png";
                    Assert.That(source.LoadImage(global::AstralOath.Editor.ArenaUiBuilder.ReadNumberGlyph(path)), Is.True);
                    var rect = glyph.glyphRect;
                    CollectionAssert.AreEqual(source.GetPixels32(), atlas.GetPixels(rect.x, rect.y, rect.width, rect.height)
                        .Select(pixel => (Color32)pixel).ToArray(), "Preserve source color, outline and transparent padding: " + token);
                }
                finally { Object.DestroyImmediate(source); }
            }
            Assert.That(font.characterLookupTable.TryGetValue('_', out var underline), Is.True,
                "TMP requires a real primary-font underline glyph even for an undecorated numeric run.");
            var stroke = underline.glyph.glyphRect;
            Assert.That(stroke.width * stroke.height, Is.GreaterThan(0));
            Assert.That(atlas.GetPixels(stroke.x, stroke.y, stroke.width, stroke.height).Any(pixel => pixel.a > .5f), Is.True);
        }

        [TestCase("HeroLevelDigits", "1/30")]
        [TestCase("HeroLevelDigits", "M")]
        [TestCase("HeroLevelDigits", "141102")]
        [TestCase("EquipmentEnhancementDigits", "01")]
        [TestCase("EquipmentEnhancementDigits", "+15")]
        public void AWholeNumericRunDrawsWithOneGameTextAndNoDigitImages(string name, string value)
        {
            var font = Load(name);
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Whole numeric run"), typeof(RectTransform), typeof(Canvas));
            var texture = new RenderTexture(256, 96, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(256, 96, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                root.layer = 31;
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                ((RectTransform)root.transform).sizeDelta = new Vector2(256, 96);
                var node = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Number"), typeof(RectTransform));
                node.layer = root.layer;
                node.transform.SetParent(root.transform, false);
                var label = node.AddComponent<GameText>();
                label.font = font;
                label.fontSharedMaterial = font.material;
                label.fontSize = font.faceInfo.pointSize;
                label.fontStyle = FontStyles.Normal;
                label.color = Color.white;
                label.alignment = TextAlignmentOptions.Center;
                label.enableWordWrapping = false;
                label.enableAutoSizing = false;
                label.rectTransform.sizeDelta = new Vector2(256, 96);
                label.text = value;
                label.ForceMeshUpdate();
                Assert.That(root.GetComponentsInChildren<GameText>(true).Length, Is.EqualTo(1));
                Assert.That(root.GetComponentsInChildren<Image>(true), Is.Empty);
                Assert.That(label.textInfo.characterCount, Is.EqualTo(value.Length));
                Assert.That(label.textInfo.characterInfo.Take(value.Length).All(character => character.isVisible), Is.True);
                // TMP uploads a capacity-sized vertex buffer, including a spare
                // quad; meshInfo.vertexCount tracks the actual rendered glyphs.
                Assert.That(label.textInfo.meshInfo[0].vertexCount, Is.EqualTo(value.Length * 4));
                for (int i = 1; i < value.Length; i++)
                    Assert.That(label.textInfo.characterInfo[i].origin - label.textInfo.characterInfo[i - 1].origin,
                        Is.EqualTo(value[i - 1] == '+' ? 15 : 16).Within(.01f));

                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                    Assert.Ignore("Mesh geometry checked; pixel rendering requires the graphical Unity validation run.");
                var cameraNode = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Number render camera"), typeof(Camera));
                cameraNode.transform.SetParent(root.transform, false);
                cameraNode.transform.localPosition = new Vector3(0, 0, -10);
                var camera = cameraNode.GetComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 48;
                camera.aspect = 256f / 96f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.cullingMask = 1 << root.layer;
                camera.targetTexture = texture;
                canvas.worldCamera = camera;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = texture;
                pixels.ReadPixels(new Rect(0, 0, 256, 96), 0, 0);
                pixels.Apply();
                Assert.That(pixels.GetPixels32().Count(pixel => pixel.a > 127), Is.GreaterThan(50),
                    "The single GameText must upload and render visible original bitmap glyphs.");
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(root);
                texture.Release();
                Object.DestroyImmediate(texture);
                Object.DestroyImmediate(pixels);
            }
        }

        [Test]
        public void FallbackSubmeshCanReadItsParentNumberMaterialsCullMetadata()
        {
            var font = Object.Instantiate(Load("EquipmentEnhancementDigits"));
            var fallback = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            Assert.That(fallback, Is.Not.Null);
            fallback.ReadFontAssetDefinition();
            char fallbackCharacter = (char)fallback.characterTable.First(item =>
                item.unicode >= 32 && item.unicode < 0xD800 && !font.HasCharacter((char)item.unicode)).unicode;
            font.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback };
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Numeric fallback material"), typeof(Canvas));
            var errors = new List<string>();
            void Capture(string message, string trace, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message);
            }
            Application.logMessageReceived += Capture;
            try
            {
                var node = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Number with fallback"), typeof(RectTransform));
                node.transform.SetParent(root.transform, false);
                var label = node.AddComponent<GameText>();
                label.font = font;
                label.fontSharedMaterial = font.material;
                label.fontSize = font.faceInfo.pointSize;
                label.rectTransform.sizeDelta = new Vector2(300, 100);
                label.text = "01" + fallbackCharacter;
                label.ForceMeshUpdate();
                Assert.That(label.textInfo.characterInfo[2].fontAsset, Is.SameAs(fallback));
                var submeshes = root.GetComponentsInChildren<TMP_SubMeshUI>(true);
                Assert.That(submeshes.Length, Is.GreaterThan(0));
                foreach (var submesh in submeshes) submesh.RefreshMaterial();
                Assert.That(errors, Is.Empty, "TMP reads _CullMode on the parent even when only the fallback material declares it.");
            }
            finally
            {
                Application.logMessageReceived -= Capture;
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(font);
            }
        }

        private static TMP_FontAsset Load(string name)
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Common + "Fonts/" + name + ".asset");
            Assert.That(font, Is.Not.Null, "Generate the shared original bitmap font before validating its consumers.");
            font.ReadFontAssetDefinition();
            return font;
        }
    }
}
