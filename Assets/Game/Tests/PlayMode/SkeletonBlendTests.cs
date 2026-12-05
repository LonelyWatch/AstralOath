#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SkeletonBlendTests
    {
        [Test]
        public void NativeMultiplySlotsAreRejectedByTheIsolatedSurface()
        {
            Type Find(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType(name)).FirstOrDefault(value => value != null);
            var type = Find("AstralOath.Client.Common.SkeletonSurface"); Assert.That(type, Is.Not.Null);
            var factory = Find("AstralOath.Client.Skeletons.SkeletonPlayerFactory"); Assert.That(factory, Is.Not.Null);
            var sourceType = Find("AstralOath.Client.Skeletons.SkeletonPlayerSource"); Assert.That(sourceType, Is.Not.Null);
            var shader = Shader.Find("AstralOath/UI/SkeletonSurface"); Assert.That(shader, Is.Not.Null);
            var texture = new Texture2D(8, 8, TextureFormat.RGBA32, false); texture.SetPixels(Enumerable.Repeat(Color.gray, 64).ToArray()); texture.Apply();
            var material = new Material(shader);
            var output = new GameObject("MultiplyOutput", typeof(RectTransform), typeof(RawImage));
            var owner = new BindingScope(default);
            object surface = null;
            try
            {
                const string skeleton = "{\"skeleton\":{\"hash\":\"multiply-surface\",\"spine\":\"3.8.99\"},\"bones\":[{\"name\":\"root\"}],\"slots\":[{\"name\":\"body\",\"bone\":\"root\",\"attachment\":\"quad\",\"blend\":\"multiply\"}],\"skins\":[{\"name\":\"default\",\"attachments\":{\"body\":{\"quad\":{\"width\":2,\"height\":2}}}}],\"animations\":{\"animation\":{}}}";
                const string atlas = "\npage.png\nsize: 8,8\nformat: RGBA8888\nfilter: Nearest,Nearest\nrepeat: none\nquad\n  rotate: false\n  xy: 0,0\n  size: 8,8\n  orig: 8,8\n  offset: 0,0\n  index: -1\n";
                var source = Activator.CreateInstance(sourceType, skeleton, atlas, new Dictionary<string, Texture2D> { ["page.png"] = texture }, false, 1f);
                surface = Activator.CreateInstance(type, Activator.CreateInstance(factory), source, output.GetComponent<RawImage>(), material, new Rect(-2, -2, 4, 4), owner, 128);
                var failure = Assert.Throws<TargetInvocationException>(() => type.GetMethod("Play").Invoke(surface, new object[] { "animation", true }),
                    "Core's real Multiply uses Src=DstColor with the same Dst as normal; checking only Dst incorrectly accepts it.");
                Assert.That(failure.InnerException, Is.TypeOf<NotSupportedException>(), "A setup/parser/shader exception cannot satisfy the blend contract.");
            }
            finally
            {
                owner.Dispose(); (surface as IDisposable)?.Dispose();
                Object.DestroyImmediate(output); Object.DestroyImmediate(material); Object.DestroyImmediate(texture);
            }
        }
    }
}
#endif
