using System.Reflection;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class EditorCleanupTests
    {
        [Test]
        public void AttendanceCleanupCanRunAfterUnityHasDestroyedItsView()
        {
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("ClaimCleanup"), typeof(RectTransform), typeof(CanvasRenderer));
            var effect = root.AddComponent<MerurinClaimEffect>();
            Object.DestroyImmediate(root);
            Assert.DoesNotThrow(effect.Stop);
            Assert.DoesNotThrow(effect.Stop);
        }

        [Test]
        public void PortraitCleanupOutsidePlayReleasesItsOwnedObjectsAndKeepsAuthoredMaterial()
        {
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("PortraitCleanup"), typeof(RectTransform), typeof(RawImage));
            var authored = new Material(Shader.Find("UI/Default"));
            var owned = new Material(authored);
            var stage = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("PortraitStage"));
            var surface = new RenderTexture(8, 8, 0);
            var output = root.GetComponent<RawImage>();
            output.material = authored;
            var portrait = new HeroRosterPortrait(output, 8, false);
            try
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(HeroRosterPortrait).GetField("stage", flags).SetValue(portrait, stage);
                typeof(HeroRosterPortrait).GetField("material", flags).SetValue(portrait, owned);
                typeof(HeroRosterPortrait).GetField("target", flags).SetValue(portrait, surface);
                portrait.Dispose();
                portrait.Dispose();
                Assert.That(stage == null && owned == null && surface == null, Is.True,
                    "Stopping Play can run its final continuation in EditMode; release owned instances immediately there.");
                Assert.That(authored, Is.Not.Null);
                Assert.That(output.material, Is.SameAs(authored));
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                if (stage) Object.DestroyImmediate(stage);
                if (owned) Object.DestroyImmediate(owned);
                if (surface) Object.DestroyImmediate(surface);
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(authored);
            }
        }
    }
}
