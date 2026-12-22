#if UNITY_EDITOR
using System.Reflection;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class ClaimHaloTests
    {
        [Test]
        public void OnlyRimMovesAndItNeverInterceptsTheClaim()
        {
            var type = typeof(GameButton).Assembly.GetType("AstralOath.Client.Common.ClaimHalo");
            Assert.That(type, Is.Not.Null);
            var root = new GameObject("Claim", typeof(Canvas));
            try
            {
                var item = new GameObject("Halo", typeof(RectTransform));
                item.transform.SetParent(root.transform, false);
                var halo = (Image)item.AddComponent(type);
                halo.rectTransform.sizeDelta = new Vector2(56, 56);
                halo.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/Feedback/UiTouchSpark.png");
                Assert.That(halo.sprite, Is.Not.Null);
                Assert.That(halo.raycastTarget, Is.False);
                var phase = type.GetField("phase", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(phase, Is.Not.Null);
                Vector3[] previous = null;
                foreach (float time in new[] { 0f, .065f, .233f, .5f, .998f })
                {
                    phase.SetValue(halo, time);
                    halo.canvasRenderer.cull = false;
                    halo.SetAllDirty();
                    halo.Rebuild(CanvasUpdate.PreRender);
                    var mesh = halo.canvasRenderer.GetMesh();
                    Assert.That(mesh.vertexCount, Is.InRange(20, 256));
                    Assert.That(halo.canvasRenderer.materialCount, Is.EqualTo(1));
                    Assert.That(halo.mainTexture, Is.SameAs(halo.sprite.texture));
                    var points = mesh.vertices;
                    if (previous != null) CollectionAssert.AreNotEqual(previous, points);
                    foreach (var point in points)
                        Assert.That(Mathf.Max(Mathf.Abs(point.x), Mathf.Abs(point.y)), Is.InRange(19f, 28.01f));
                    previous = points;
                }
                item.SetActive(false);
                Assert.That(halo.canvasRenderer.materialCount, Is.Zero);
                item.SetActive(true);
                Assert.That(halo.raycastTarget, Is.False);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
#endif
