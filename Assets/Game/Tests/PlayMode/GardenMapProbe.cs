using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Viewport-only geometry contract. Actual seven-route scene and eight-actor captures remain separate.
    public sealed class GardenMapProbe
    {
        static Type TypeNamed(string fullName) => AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType(fullName, false)).Single(t => t != null);

        [Test]
        public void NativeGardenHasAnExplicitSourceReferenceFrame()
        {
            var type = TypeNamed("AstralOath.Client.BattleScene.BattleOnlineTransitionAssets");
            var field = type.GetField("mockBackdropFrame", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "A source reference frame is required; do not reuse the Castle crop.");
            Assert.That(field.FieldType, Is.EqualTo(typeof(Rect)));
            string path = AssetDatabase.GUIDToAssetPath("08b5e77af902561cbc33da9ba00445b1");
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            Assert.That(sprite, Is.Not.Null, "Native Garden sprite must be imported explicitly.");
            Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(4096, 2048)));
            var transition = AssetDatabase.FindAssets("t:BattleOnlineTransitionAssets")
                .Select(AssetDatabase.GUIDToAssetPath).Select(p => AssetDatabase.LoadAssetAtPath(p, type)).Single();
            Assert.That(field.GetValue(transition), Is.EqualTo(new Rect(.19921875f, .20703125f, .6015625f, .5859375f)));
            var mock = (Sprite)type.GetField("mockBackdrop", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(transition);
            Assert.That(mock, Is.SameAs(sprite));
            var arena = (Sprite)type.GetField("arenaBackdrop", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(transition);
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(arena)),
                Is.EqualTo("93cd2d9c1d56554cb3a16c6468c3b411"));
        }

        [UnityTest]
        public IEnumerator NativeFrameKeepsUniformScaleThroughActualViewportAndEntry()
        {
            var type = TypeNamed("AstralOath.Client.BattleScene.BattlePreviewViewport");
            var use = type.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(m => m.Name == "UseOnlineBackdrop");
            var root = new GameObject("GardenGeometryProbe");
            var art = new GameObject("NativeSprite");
            var texture = new Texture2D(256, 128);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 256, 128), Vector2.one * .5f, 100);
            try
            {
                var camera = root.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 10;
                camera.transform.position = new Vector3(0, 0, -20);
                var viewport = root.AddComponent(type);
                var renderer = art.AddComponent<SpriteRenderer>(); renderer.sprite = sprite;
                var frame = new Rect(.19921875f, .20703125f, .6015625f, .5859375f);
                use.Invoke(viewport, use.GetParameters().Length == 1
                    ? new object[] { renderer } : new object[] { renderer, (Rect?)frame });
                var apply = type.GetMethod("ApplyScreen", BindingFlags.Instance | BindingFlags.NonPublic);
                var begin = type.GetMethod("BeginOnlineEntry", BindingFlags.Instance | BindingFlags.NonPublic);
                var end = type.GetMethod("SetOnlineEntryScale", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(2464, 1200),
                    new Vector2Int(3440, 1440), new Vector2Int(1280, 960) })
                {
                    apply.Invoke(viewport, new object[] { size, new Rect(0, 0, size.x, size.y) });
                    Assert.That(renderer.transform.localScale.x, Is.EqualTo(renderer.transform.localScale.y));
                    float aspect = size.x / (float)size.y;
                    float expectedHeight = Mathf.Min(1f, aspect / (16f / 9f));
                    var min = renderer.transform.TransformPoint(new Vector3(sprite.bounds.min.x + sprite.bounds.size.x * frame.x,
                        sprite.bounds.min.y + sprite.bounds.size.y * frame.y));
                    var max = renderer.transform.TransformPoint(new Vector3(sprite.bounds.min.x + sprite.bounds.size.x * frame.xMax,
                        sprite.bounds.min.y + sprite.bounds.size.y * frame.yMax));
                    var a = camera.WorldToViewportPoint(min); var b = camera.WorldToViewportPoint(max);
                    Assert.That(Mathf.Abs((b.y - a.y) - expectedHeight) * size.y, Is.LessThan(.003f), size.ToString());
                    Assert.That(Mathf.Abs((a.x + b.x) * .5f - .5f) * size.x, Is.LessThan(.003f));
                    Assert.That(Mathf.Abs((a.y + b.y) * .5f - .5f) * size.y, Is.LessThan(.003f));
                    begin.Invoke(viewport, new object[] { 1.15f });
                    Bounds bounds = renderer.bounds;
                    var left = camera.WorldToViewportPoint(bounds.min); var right = camera.WorldToViewportPoint(bounds.max);
                    Assert.That(left.x, Is.LessThanOrEqualTo(0)); Assert.That(left.y, Is.LessThanOrEqualTo(0));
                    Assert.That(right.x, Is.GreaterThanOrEqualTo(1)); Assert.That(right.y, Is.GreaterThanOrEqualTo(1));
                    end.Invoke(viewport, new object[] { 1f });
                }
            }
            finally { Object.DestroyImmediate(art); Object.DestroyImmediate(root); Object.DestroyImmediate(sprite); Object.DestroyImmediate(texture); }
            yield return null;
        }
    }
}
