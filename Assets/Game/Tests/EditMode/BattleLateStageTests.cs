using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AstralOath.Tests
{
    public sealed class BattleLateStageTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly Type Preview = Type.GetType(
            "AstralOath.Client.BattleScene.Editor.SkillTimelinePreviewSession, AstralOath.Client.BattleScene.Editor", true);
        private IDisposable session;
        private Renderer body;
        private Camera camera;

        private void Load(string hero, string graph, bool right, bool allies)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("图形预览需要渲染设备。");
            session = (IDisposable)Activator.CreateInstance(Preview, true);
            Preview.GetMethod("Load", Members).Invoke(session, new object[] { hero, graph, null, "c1001", right, true, allies });
            var caster = Preview.GetField("caster", Members).GetValue(session);
            body = (Renderer)caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(caster);
            camera = (Camera)Preview.GetField("camera", Members).GetValue(session);
        }

        [TearDown] public void Close() { session?.Dispose(); session = null; }
        private void Seek(float at) => Preview.GetMethod("SeekStage", Members).Invoke(session, new object[] { at });

        [TestCase(false)]
        [TestCase(true)]
        public void RasStaysOffscreenBetweenTheCutAndTheReturn(bool right)
        {
            Load("c1001", "c_ras_skill_03", right, false);
            Seek(1.70f);
            Assert.That(body.enabled, Is.True);
            foreach (float at in new[] { 1.96f, 2.192f, 3.7f, 5.20f })
            {
                Seek(at);
                Assert.That(body.enabled, Is.False, "caster at " + at);
            }
            Seek(5.4f);
            Assert.That(body.enabled, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AngelicaLeavesTheHeldPoseWhenHerPartyReturns(bool right)
        {
            Load("c2062", "c_angelica_m_skill_03", right, true);
            var origin = body.transform.localPosition;
            var scale = body.transform.localScale;
            Seek(4.9f);
            Assert.That(Vector3.Distance(body.transform.localScale, scale), Is.GreaterThan(.01f));
            foreach (float at in new[] { 5.12f, 6.093f })
            {
                Seek(at);
                Assert.That(Vector3.Distance(body.transform.localScale, scale), Is.LessThan(.001f));
                Assert.That(Vector3.Distance(body.transform.localPosition, origin), Is.LessThan(.001f));
            }
        }

        [TestCase(false, 960)]
        [TestCase(true, 960)]
        [TestCase(false, 1280)]
        [TestCase(true, 1280)]
        public void MeadowHasNoBareFloorAtTheWidestPoint(bool right, int width)
        {
            Load("c2022", "c_ruell_m_skill_03", right, true);
            var old = camera.targetTexture;
            var prev = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, 540, 24, RenderTextureFormat.ARGB32);
            var floor = new Texture2D(width, 24, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.aspect = width / 540f;
                foreach (float at in new[] { 4.15f, 4.68f, 4.9f })
                {
                    Seek(at);
                    Preview.GetMethod("Render", Members).Invoke(session, null);
                    RenderTexture.active = target;
                    floor.ReadPixels(new Rect(0,0,width,24),0,0);
                    var pixels = floor.GetPixels32();
                    // The exposed underlay changes from black to dark amber. Count that
                    // range directly. The meadow also contains dark red flowers on wider screens.
                    int exposed = pixels.Count(c => c.r < 75 && c.g < 50 && c.b < 25);
                    Assert.That(exposed, Is.LessThan(pixels.Length * .03f), "Meadow bottom at " + at);
                }
            }
            finally
            {
                RenderTexture.active = prev;
                camera.targetTexture = old;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(floor);
            }
        }
    }
}
