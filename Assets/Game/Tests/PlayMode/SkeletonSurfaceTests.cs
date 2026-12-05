#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SkeletonSurfaceTests
    {
        [UnityTest]
        public IEnumerator NativeSurfacesRenderOnlyOwnedMeshesAndReleaseOnOwnerClose()
        {
            var type = Find("AstralOath.Client.Common.SkeletonSurface");
            Assert.That(type, Is.Not.Null, "A reusable native-player-to-UGUI surface is required.");
            var factoryType = Find("AstralOath.Client.Skeletons.SkeletonPlayerFactory");
            var sourceType = Find("AstralOath.Client.Skeletons.SkeletonPlayerSource");
            Assert.That(factoryType, Is.Not.Null); Assert.That(sourceType, Is.Not.Null);
            var shader = Shader.Find("AstralOath/UI/SkeletonSurface"); Assert.That(shader, Is.Not.Null);
            var material = new Material(shader);
            var red = Texture(Color.red); var blue = Texture(Color.blue);
            var a = new GameObject("SurfaceA", typeof(RectTransform), typeof(RawImage));
            var b = new GameObject("SurfaceB", typeof(RectTransform), typeof(RawImage));
            ((RectTransform)a.transform).sizeDelta = ((RectTransform)b.transform).sizeDelta = Vector2.one * 128;
            var unrelated = GameObject.CreatePrimitive(PrimitiveType.Quad); unrelated.name = "UnrelatedSceneQuad";
            unrelated.transform.localScale = Vector3.one * 100;
            var ownerA = new BindingScope(default); var ownerB = new BindingScope(default);
            object first = null, second = null;
            try
            {
                first = Make(red, a.GetComponent<RawImage>(), ownerA);
                second = Make(blue, b.GetComponent<RawImage>(), ownerB);
                type.GetMethod("Play").Invoke(first, new object[] { "animation", true });
                type.GetMethod("Play").Invoke(second, new object[] { "animation", true });
                type.GetMethod("Tick").Invoke(first, new object[] { .25f });
                type.GetMethod("Tick").Invoke(second, new object[] { .5f });
                var firstTexture = a.GetComponent<RawImage>().texture as RenderTexture;
                var secondTexture = b.GetComponent<RawImage>().texture as RenderTexture;
                Assert.That(firstTexture, Is.Not.Null); Assert.That(secondTexture, Is.Not.Null);
                Assert.That(firstTexture, Is.Not.SameAs(secondTexture));
                Assert.That(Pixel(firstTexture).r, Is.GreaterThan(.8f));
                Assert.That(Pixel(firstTexture).b, Is.LessThan(.05f));
                Assert.That(Pixel(secondTexture).b, Is.GreaterThan(.8f));
                Assert.That(Pixel(secondTexture).r, Is.LessThan(.05f));
                ownerA.Dispose();
                Assert.That(a.GetComponent<RawImage>().texture, Is.Null);
                Assert.That(b.GetComponent<RawImage>().texture, Is.SameAs(secondTexture));
                type.GetMethod("Tick").Invoke(first, new object[] { 1f });
                type.GetMethod("Tick").Invoke(second, new object[] { .1f });
                Assert.That(Pixel(secondTexture).b, Is.GreaterThan(.8f));
                ownerB.Dispose();
                Assert.That(b.GetComponent<RawImage>().texture, Is.Null);
                yield return null;
                Assert.That(firstTexture == null, Is.True, "Closing the owner must destroy its native RT.");
                Assert.That(secondTexture == null, Is.True);
            }
            finally
            {
                ownerA.Dispose(); ownerB.Dispose(); (first as IDisposable)?.Dispose(); (second as IDisposable)?.Dispose();
                Object.DestroyImmediate(a); Object.DestroyImmediate(b); Object.DestroyImmediate(unrelated);
                Object.DestroyImmediate(red); Object.DestroyImmediate(blue); Object.DestroyImmediate(material);
            }
            object Make(Texture2D texture, RawImage output, BindingScope owner)
            {
                const string skeleton = "{\"skeleton\":{\"hash\":\"owned-surface\",\"spine\":\"3.8.99\"},\"bones\":[{\"name\":\"root\"}],\"slots\":[{\"name\":\"body\",\"bone\":\"root\",\"attachment\":\"quad\"}],\"skins\":[{\"name\":\"default\",\"attachments\":{\"body\":{\"quad\":{\"width\":2,\"height\":2}}}}],\"animations\":{\"animation\":{\"bones\":{\"root\":{\"rotate\":[{\"time\":0,\"angle\":0},{\"time\":1,\"angle\":10}]}}}}}";
                const string atlas = "\npage.png\nsize: 8,8\nformat: RGBA8888\nfilter: Nearest,Nearest\nrepeat: none\nquad\n  rotate: false\n  xy: 0,0\n  size: 8,8\n  orig: 8,8\n  offset: 0,0\n  index: -1\n";
                var source = Activator.CreateInstance(sourceType, skeleton, atlas, new Dictionary<string, Texture2D> { ["page.png"] = texture }, false, 1f);
                return Activator.CreateInstance(type, Activator.CreateInstance(factoryType), source, output, material, new Rect(-2, -2, 4, 4), owner, 128);
            }
        }
        static Type Find(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType(name)).FirstOrDefault(type => type != null);
        static Texture2D Texture(Color color) { var value = new Texture2D(8, 8, TextureFormat.RGBA32, false); value.SetPixels(Enumerable.Repeat(color, 64).ToArray()); value.Apply(); return value; }
        static Color Pixel(RenderTexture target)
        {
            var previous = RenderTexture.active; var value = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            try { RenderTexture.active = target; value.ReadPixels(new Rect(target.width / 2, target.height / 2, 1, 1), 0, 0); value.Apply(); return value.GetPixel(0, 0); }
            finally { RenderTexture.active = previous; Object.DestroyImmediate(value); }
        }
    }
}
#endif
