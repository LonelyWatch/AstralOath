using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using NameImporter = global::AstralOath.Editor.NameImporter;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class BattleStatusIconRenderingTests
    {
        private const string Hud = "Assets/Game/Modules/BattleScene/Res/Textures/Hud/";
        private const string Root = Hud + "Statuses/";

        [TestCase("stic_att_up")]
        [TestCase("stic_protect")]
        [TestCase("stic_provoke")]
        [TestCase("stic_speed_up")]
        public void OverheadStatusGlyphsKeepUncompressedBilinearSamplingAfterImport(string name)
        {
            AssertLosslessGlyph(Root + name + ".png", FilterMode.Bilinear);
        }

        [Test]
        public void ReadinessDetailsKeepStatusGlyphsSharp()
        {
            AssertLosslessGlyph(Hud + "Readiness/stic_protect.png");
        }

        [Test]
        public void LevelUsesTheTenLosslessBoldSourceDigits()
        {
            AssertLosslessFont("Assets/Game/Common/Res/Fonts/EquipmentEnhancementDigits.asset", 26, 34);
        }

        [Test]
        public void OverheadTurnFontKeepsTheTenLosslessSourceCells()
        {
            AssertLosslessFont("Assets/Game/Modules/BattleScene/Res/Fonts/BattleStatusDigits.asset", 12, 16);
        }

        private static void AssertLosslessFont(string path, int width, int height)
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            Assert.That(font, Is.Not.Null, path);
            var atlas = font.atlasTexture;
            Assert.That(atlas.format, Is.EqualTo(TextureFormat.RGBA32), path);
            Assert.That(atlas.filterMode, Is.EqualTo(FilterMode.Bilinear), path);
            Assert.That(atlas.mipmapCount, Is.EqualTo(1), path);
            for (char digit = '0'; digit <= '9'; digit++)
            {
                var glyph = font.characterLookupTable[digit].glyph.glyphRect;
                Assert.That((glyph.width, glyph.height), Is.EqualTo((width, height)), path);
            }
        }

        private static void AssertLosslessGlyph(string path, FilterMode sampling = FilterMode.Point)
        {
            var importer = NameImporter.GetAtPath(path) as TextureImporter;
            Assert.That(importer, Is.Not.Null, path);
            Assert.That(importer.userData, Is.EqualTo("AstralOath.ImportOverride"), path);
            Assert.That(importer.filterMode, Is.EqualTo(sampling), path);
            Assert.That(importer.mipmapEnabled, Is.False, path);
            foreach (string platform in new[] { "DefaultTexturePlatform", "Standalone", "Android" })
                Assert.That(importer.GetPlatformTextureSettings(platform).textureCompression,
                    Is.EqualTo(TextureImporterCompression.Uncompressed), path + " (" + platform + ")");
        }

        // sprite 为待测战斗图标，返回 Rect，表示它在独立贴图或图集中的实际采样范围，与 UGUI Image 一致。
        private static Rect StatusUv(Sprite sprite)
        {
            var uv = UnityEngine.Sprites.DataUtility.GetOuterUV(sprite);
            return Rect.MinMaxRect(uv.x, uv.y, uv.z, uv.w);
        }

        // width 为非整数倍缩放后的边长，返回 void，检查护盾边缘的插值和底色。
        [TestCase(37)]
        [TestCase(53)]
        public void FractionalScaleInterpolatesAcrossGlyphAndCornerWithoutChangingDarkBacking(int width)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("This test samples graphics output.");

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Root + "stic_protect.png");
            var target = RenderTexture.GetTemporary(width, width, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            var image = new Texture2D(width, width, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                GL.Clear(false, true, Color.white);
                GL.PushMatrix();
                try
                {
                    GL.LoadPixelMatrix(0f, width, width, 0f);
                    Graphics.DrawTexture(new Rect(0f, 0f, width, width), sprite.texture, StatusUv(sprite),
                        0, 0, 0, 0, Color.white, Graphic.defaultGraphicMaterial);
                }
                finally { GL.PopMatrix(); }
                image.ReadPixels(new Rect(0, 0, width, width), 0, 0);
                image.Apply();
                var pixels = image.GetPixels32();
                Color32 Pixel(int x, int y) => pixels[(width - 1 - y) * width + x];
                // In the source, the left edge of the shield glyph at y=14 crosses texels
                // x=4 and x=5. Sample between their centers on a non-integer scale.
                int sampleY = Mathf.FloorToInt(14.5f * width / 28f);
                int edgeX = Mathf.FloorToInt(5f * width / 28f);
                Color32 edge = Pixel(edgeX, sampleY);
                Assert.That((int)edge.b - edge.r, Is.InRange(100, 175),
                    "A fractional sample at a glyph edge must blend blue and black.");
                Assert.That(Pixel(width / 2, width / 6).r, Is.EqualTo(64).Within(6));
                Assert.That(Pixel(0, 0).r, Is.GreaterThan(245));
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
            }
        }

        // name 为图标名，x、y 为左上角起算的采样坐标，expected 为期望红色通道值。返回 void，检查深色背景与圆角。
        [TestCase("stic_protect", 15, 5, 64)]
        [TestCase("stic_speed_dn", 15, 5, 51)]
        public void IconBackingLooksDarkOverWhiteAndRetainsSoftCorners(string name, int x, int y, int expected)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("This test samples graphics output.");
            Assert.That(QualitySettings.activeColorSpace, Is.EqualTo(ColorSpace.Linear));
            string path = Root + name + ".png";
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            Assert.That(sprite, Is.Not.Null);
            var target = RenderTexture.GetTemporary(28, 28, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            var image = new Texture2D(28, 28, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                GL.Clear(false, true, Color.white);
                GL.PushMatrix();
                try
                {
                    GL.LoadPixelMatrix(0f, 28f, 28f, 0f);
                    Graphics.DrawTexture(new Rect(0f, 0f, 28f, 28f), sprite.texture, StatusUv(sprite),
                        0, 0, 0, 0, Color.white, Graphic.defaultGraphicMaterial);
                }
                finally { GL.PopMatrix(); }
                image.ReadPixels(new Rect(0, 0, 28, 28), 0, 0);
                image.Apply();
                var pixels = image.GetPixels32();
                Assert.That(pixels[(27 - y) * 28 + x].r, Is.EqualTo(expected).Within(4),
                    "On white, the nominal backing should keep the source's display-space transmittance.");
                Assert.That(pixels[27 * 28].r, Is.GreaterThan(245), "Rounded corners must stay transparent.");
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
            }
        }
    }
}
