using File = global::AstralOath.Editor.NameFiles;
using System.Collections.Generic;
using System.IO;
using AstralOath.Client.Skeletons;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
namespace AstralOath.Client.Tests
{
    public sealed class SkeletonRenderingTests
    {
        private GameObject parent;
        private Texture2D texture;
        private ISkeletonPlayer player;
        [SetUp] public void SetUp() { parent = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("render-test")); texture = new Texture2D(16,16); }
        [TearDown] public void TearDown()
        { player?.Dispose(); Object.DestroyImmediate(parent); Object.DestroyImmediate(texture); }
        private Mesh Create(string slots, string attachments, bool pma = false, string animations = null)
        {
            string json = "{\"skeleton\":{\"hash\":\"synthetic-test\",\"spine\":\"3.8.99\"},\"bones\":[{\"name\":\"root\"}],\"slots\":[" + slots +
                "],\"skins\":[{\"name\":\"default\",\"attachments\":{" + attachments + "}}]" +
                (animations == null ? "" : ",\"animations\":" + animations) + "}";
            player = new SkeletonPlayerFactory().Create(new SkeletonPlayerSource(json, SkeletonPlayerTests.Atlas,
                new Dictionary<string,Texture2D>{{"page.png",texture}}, pma, 1), parent.transform);
            return player.Root.GetComponent<MeshFilter>().sharedMesh;
        }
        [TestCase("c1002", "cecilia_skill_03_lanceaura2", 1213, 846, 144, 144)] // Oversized flash in Cecilia S3.
        [TestCase("c1002", "cecilia_skill_03_lanceaura2", 1359, 842, 144, 144)] // Travelling scan_glow2.
        [TestCase("c1006", "kise_m_skill_03_space", 1390, 334, 330, 330)] // Kise S3 board_ring.
        public void AuthoredWhiteGlowRegionsKeepContinuousNeutralPma(string unit, string atlas, int x, int y, int width, int height)
        {
            string asset = $"Assets/Game/Modules/CharacterPresentation/Res/Characters/{unit}/Textures/effect/{atlas}.png";
            Assert.That(ImageConversion.LoadImage(texture, File.ReadAllBytes(asset)), Is.True);
            var pixels = texture.GetPixels32();
            var alphaLevels = new HashSet<byte>();
            for (int row = y; row < y + height; row++)
                for (int column = x; column < x + width; column++)
                {
                    var pixel = pixels[(texture.height - 1 - row) * texture.width + column];
                    alphaLevels.Add(pixel.a);
                    if (pixel.r != pixel.a || pixel.g != pixel.a || pixel.b != pixel.a)
                        Assert.Fail($"Neutral PMA must use the native A8 ramp at ({column},{row}), got {pixel}.");
                }
            Assert.That(alphaLevels.Count, Is.GreaterThan(200), "Keep the authored opacity ramp.");
        }

        [Test] public void ClippingCutsRealTrianglesAndEndsAtDeclaredSlot()
        {
            var mesh = Create(
                "{\"name\":\"clip\",\"bone\":\"root\",\"attachment\":\"mask\"},{\"name\":\"body\",\"bone\":\"root\",\"attachment\":\"quad\"}",
                "\"clip\":{\"mask\":{\"type\":\"clipping\",\"end\":\"body\",\"vertexCount\":4,\"vertices\":[0,-2,0,2,2,2,2,-2]}},\"body\":{\"quad\":{\"width\":2,\"height\":2}}");
            Assert.That(mesh.vertexCount, Is.GreaterThan(0));
            Assert.That(mesh.bounds.min.x, Is.EqualTo(0).Within(0.001));
            Assert.That(mesh.bounds.max.x, Is.EqualTo(1).Within(0.001));
            Assert.That(mesh.bounds.size.y, Is.EqualTo(2).Within(0.001));
        }
        [Test] public void RepeatedMaterialStaysInDrawOrderAndTintHasSecondColor()
        {
            var mesh = Create(
                "{\"name\":\"a\",\"bone\":\"root\",\"attachment\":\"quad\"}," +
                "{\"name\":\"b\",\"bone\":\"root\",\"attachment\":\"quad\",\"blend\":\"additive\",\"dark\":\"ff0000\"}," +
                "{\"name\":\"c\",\"bone\":\"root\",\"attachment\":\"quad\"}",
                "\"a\":{\"quad\":{\"width\":2,\"height\":2}},\"b\":{\"quad\":{\"width\":2,\"height\":2}},\"c\":{\"quad\":{\"width\":2,\"height\":2}}", true);
            Assert.That(mesh.subMeshCount, Is.EqualTo(3));
            Assert.That(mesh.GetTriangles(0)[0], Is.EqualTo(0));
            Assert.That(mesh.GetTriangles(1)[0], Is.EqualTo(4));
            Assert.That(mesh.GetTriangles(2)[0], Is.EqualTo(8));
            var materials = player.Root.GetComponent<MeshRenderer>().sharedMaterials;
            Assert.That(materials[0], Is.SameAs(materials[2]));
            Assert.That(materials[0].GetInt("_DstBlend"), Is.EqualTo((int)BlendMode.OneMinusSrcAlpha));
            Assert.That(materials[1].GetInt("_DstBlend"), Is.EqualTo((int)BlendMode.One));
            Assert.That(materials[0].GetFloat("_PremultipliedAlpha"), Is.EqualTo(1));
            Assert.That(materials[0].GetFloat("_PmaSrgb"), Is.EqualTo(texture.isDataSRGB && QualitySettings.activeColorSpace == ColorSpace.Linear ? 1 : 0));
            var dark = new List<Vector4>(); mesh.GetUVs(1, dark);
            Assert.That(dark[4].x, Is.EqualTo(1)); Assert.That(dark[4].y, Is.Zero);
        }
        [Test] public void ShrinkingDrawSegmentsClearsTrailingMaterialsAndCanRestoreSourceOrder()
        {
            var mesh = Create(
                "{\"name\":\"a\",\"bone\":\"root\",\"attachment\":\"quad\"}," +
                "{\"name\":\"b\",\"bone\":\"root\",\"attachment\":\"quad\",\"blend\":\"additive\"}," +
                "{\"name\":\"c\",\"bone\":\"root\",\"attachment\":\"quad\"}",
                "\"a\":{\"quad\":{\"width\":2,\"height\":2}},\"b\":{\"quad\":{\"width\":2,\"height\":2}},\"c\":{\"quad\":{\"width\":2,\"height\":2}}",
                animations: @"{""one"":{""slots"":{""b"":{""attachment"":[{""name"":null}]},""c"":{""attachment"":[{""name"":null}]}}},
                    ""empty"":{""slots"":{""a"":{""attachment"":[{""name"":null}]},""b"":{""attachment"":[{""name"":null}]},""c"":{""attachment"":[{""name"":null}]}}}}");
            var renderer = player.Root.GetComponent<MeshRenderer>();
            var original = renderer.sharedMaterials;
            Assert.That(mesh.subMeshCount, Is.EqualTo(3));
            Assert.That(original.Length, Is.EqualTo(3));
            Assert.That(original[0], Is.SameAs(original[2]));

            player.Play("one", false);
            Assert.That(mesh.subMeshCount, Is.EqualTo(1));
            Assert.That(mesh.vertexCount, Is.EqualTo(4));
            Assert.That(renderer.sharedMaterials, Is.EqualTo(new[] { original[0] }));
            Assert.That(mesh.GetTriangles(0)[0], Is.Zero);

            player.Play("empty", false);
            Assert.That(mesh.subMeshCount, Is.Zero);
            Assert.That(mesh.vertexCount, Is.Zero);
            Assert.That(renderer.sharedMaterials, Is.Empty, "An empty frame must not retain the previous material slots.");

            player.Stop();
            Assert.That(mesh.subMeshCount, Is.EqualTo(3));
            Assert.That(renderer.sharedMaterials, Is.EqualTo(original));
            Assert.That(mesh.GetTriangles(0)[0], Is.EqualTo(0));
            Assert.That(mesh.GetTriangles(1)[0], Is.EqualTo(4));
            Assert.That(mesh.GetTriangles(2)[0], Is.EqualTo(8));
        }

        // 无参数。返回 void，在线性空间合成同色底和 sRGB 预乘五官边缘，插值位置不应出现更亮的轮廓。
        [Test]
        public void PortraitEdgesPreserveSkinToneAcrossTransparentTexels()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || QualitySettings.activeColorSpace != ColorSpace.Linear)
                Assert.Ignore("Requires a linear GPU rendering context.");
            var skin = new Color32(230, 186, 164, 255);
            var pixels = new Color32[256];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = i % 4 == 0 ? skin : i % 4 == 1 ? new Color32(115, 93, 82, 128) : new Color32(0, 0, 0, 0);
            texture.SetPixels32(pixels);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.Apply(false, false);
            var mesh = Create(@"{""name"":""face"",""bone"":""root"",""attachment"":""quad""}",
                @"""face"":{""quad"":{""width"":2,""height"":2}}", true);
            mesh.vertices = new[] { new Vector3(-1,-1), new Vector3(-1,1), new Vector3(1,1), new Vector3(1,-1) };
            mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            mesh.triangles = new[] { 0,1,2,0,2,3 };
            var background = ((Color)skin).linear;
            var target = RenderTexture.GetTemporary(128, 16, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var readback = new Texture2D(128, 16, TextureFormat.RGBA32, false, true);
            var previous = RenderTexture.active;
            var commands = new CommandBuffer();
            try
            {
                commands.SetRenderTarget(target);
                commands.ClearRenderTarget(false, true, new Color(background.r, background.g, background.b, 0));
                commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.identity);
                commands.DrawMesh(mesh, Matrix4x4.identity, player.Root.GetComponent<MeshRenderer>().sharedMaterial);
                Graphics.ExecuteCommandBuffer(commands);
                RenderTexture.active = target;
                readback.ReadPixels(new Rect(0,0,128,16),0,0);
                readback.Apply();
                Assert.That(readback.GetPixel(0, 8).a, Is.GreaterThan(.95f));
                Assert.That(readback.GetPixel(20, 8).a, Is.LessThan(.05f));
                for (int x = 0; x < 128; x++)
                {
                    var actual = readback.GetPixel(x, 8);
                    Assert.That(actual.r, Is.EqualTo(background.r).Within(.012f), "red " + x);
                    Assert.That(actual.g, Is.EqualTo(background.g).Within(.012f), "green " + x);
                    Assert.That(actual.b, Is.EqualTo(background.b).Within(.012f), "blue " + x);
                }
            }
            finally
            {
                RenderTexture.active = previous;
                commands.Release();
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(readback);
            }
        }

        [TestCase(180)][TestCase(270)]
        public void UnsupportedRegionRotationFailsExplicitly(int degrees)
        {
            Assert.Throws<System.NotSupportedException>(() => { using var unsupported = new SkeletonPlayerFactory().Create(
                new SkeletonPlayerSource(SkeletonPlayerTests.Json("3.8.99"),
                    SkeletonPlayerTests.Atlas.Replace("rotate: false", "rotate: " + degrees),
                    new Dictionary<string,Texture2D>{{"page.png",texture}}), parent.transform); });
            Assert.That(parent.transform.childCount, Is.Zero);
        }
        [TestCase("multiply", BlendMode.DstColor, BlendMode.OneMinusSrcAlpha)]
        [TestCase("screen", BlendMode.One, BlendMode.OneMinusSrcColor)]
        public void UsesRequestedSlotBlend(string blend, BlendMode source, BlendMode destination)
        {
            Create("{\"name\":\"body\",\"bone\":\"root\",\"attachment\":\"quad\",\"blend\":\"" + blend + "\"}",
                "\"body\":{\"quad\":{\"width\":2,\"height\":2}}");
            var material = player.Root.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(material.GetInt("_SrcBlend"), Is.EqualTo((int)source));
            Assert.That(material.GetInt("_DstBlend"), Is.EqualTo((int)destination));
        }
    }
}
