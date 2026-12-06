#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using AstralOath.Client.Skeletons;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public class HeroEquipmentPortraitFramingTests
    {
        [UnityTest]
        public IEnumerator PotionPortraitKeepsAuthoredOriginAcrossHeroesAndResize()
        {
            var frame=typeof(HeroRosterPortrait).GetMethod("FrameToStage");
            Assert.That(frame,Is.Not.Null,"Potion portraits must use the source 680×470 stage, not per-hero mesh bounds.");
            var canvas=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Source potion stage"),typeof(RectTransform),typeof(Canvas));
            var root=(RectTransform)canvas.transform;
            var output=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Portrait viewport"),typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            output.transform.SetParent(root,false);
            output.rectTransform.anchorMin=new Vector2(.239f,0);
            output.rectTransform.anchorMax=Vector2.one;
            output.rectTransform.offsetMin=output.rectTransform.offsetMax=Vector2.zero;
            var art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            using var portrait=new HeroRosterPortrait(output,512,true,42000,matchSurfaceAspect:true);
            try
            {
                foreach(var size in new[]{new Vector2(680,470),new Vector2(1020,705)})
                {
                    root.sizeDelta=size;
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    frame.Invoke(portrait,new object[]{root,470f,Vector2.zero,new Vector2(469,-200)});
                    foreach(var id in new[]{"c1001","c1002","c1024","c1062"})
                    {
                        Assert.That(portrait.Show(art.heroes.Single(h=>h.id==id)),Is.True,id);
                        portrait.Tick();
                        var camera=Resources.FindObjectsOfTypeAll<Camera>().Single(c=>c.targetTexture==output.texture);
                        var model=camera.transform.parent.GetComponentInChildren<MeshFilter>().transform;
                        Vector2 Project(Vector3 point)
                        {
                            Vector2 uv=camera.WorldToViewportPoint(model.TransformPoint(point));
                            var rect=output.rectTransform.rect;
                            // The authored origin is below the clipping viewport. Rect.NormalizedToPoint
                            // clamps via Mathf.Lerp, so use the unbounded projection for this assertion.
                            return root.InverseTransformPoint(output.rectTransform.TransformPoint(rect.min+Vector2.Scale(rect.size,uv)));
                        }
                        var origin=Project(Vector3.zero);
                        float ratio=470f/root.rect.height;
                        // Stages live far from the game camera; float world transforms can round
                        // below half a source pixel. This does not permit a full-pixel layout shift.
                        Assert.That((origin.x-root.rect.xMin)*ratio,Is.EqualTo(469).Within(.5f),id);
                        Assert.That((origin.y-root.rect.yMin)*ratio,Is.EqualTo(-200).Within(.5f),id);
                        Assert.That((Project(Vector3.up)-origin).y*ratio,Is.EqualTo(80).Within(.5f),id);
                    }
                }
            }
            finally {Object.Destroy(canvas);}
        }

        [UnityTest]
        public IEnumerator PreparedPortraitIsSharedAcrossWindowsAndClearedWithItsSession()
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var sources = new HeroPortraitSources();
            var catalog = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var hero = catalog.heroes.Single(row => row.id == "c1001");
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Portrait session test"), typeof(Canvas));
            var surface = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Portrait"), typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            surface.transform.SetParent(canvas.transform, false);
            SkeletonPlayerSource Source() => (SkeletonPlayerSource)typeof(HeroPortraitSources)
                .GetMethod("Get", members).Invoke(sources, new object[] { hero });
            var parsed = typeof(SkeletonPlayerSource).GetField("ParsedData", members);
            try
            {
                var preparation = sources.PrepareAsync(hero, CancellationToken.None);
                while (!preparation.IsCompleted) yield return null;
                preparation.GetAwaiter().GetResult();
                var prepared = Source();
                var data = parsed.GetValue(prepared);
                Assert.That(data, Is.Not.Null);
                for (int opening = 0; opening < 2; opening++)
                {
                    Camera camera;
                    using (var portrait = new HeroRosterPortrait(surface, sources))
                    {
                        Assert.That(portrait.Show(hero), Is.True);
                        camera = Resources.FindObjectsOfTypeAll<Camera>().Single(c => c.targetTexture == surface.texture);
                        // Inspect the data actually backing this live Spine skeleton.
                        var player = typeof(HeroRosterPortrait).GetField("player", members).GetValue(portrait);
                        var runtime = player.GetType().GetField("runtime", members).GetValue(player);
                        var skeleton = runtime.GetType().GetField("skeleton", members).GetValue(runtime);
                        Assert.That(skeleton.GetType().GetProperty("Data").GetValue(skeleton), Is.SameAs(data));
                    }
                    yield return null;
                    Assert.That(camera == null && surface.texture == null, Is.True, "Window disposal must release its camera and render target.");
                    Assert.That(Source(), Is.SameAs(prepared));
                }
                sources.Clear();
                var replacement = Source();
                Assert.That(replacement, Is.Not.SameAs(prepared));
                Assert.That(parsed.GetValue(replacement), Is.Null);
            }
            finally { sources.Clear(); Object.Destroy(canvas); }
        }

        [UnityTest]
        public IEnumerator EquipmentPortraitKeepsTheNativeScaleAndBottomOrigin()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var catalog = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Equipment portrait test"), typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            try
            {
                var root = Object.Instantiate(prefab, canvas.transform, false);
                var map = root.GetComponent<BindingMap>();
                map.Require<GameObject>("roster").SetActive(true);
                var page = map.Require<RectTransform>("rosterDetail");
                var output = map.Require<RawImage>("detailPortrait");
                using var portrait = new HeroRosterPortrait(output);
                foreach (var width in new[] { 960, 1280, 1478, 1720 })
                {
                    var panel = (RectTransform)root.transform;
                    panel.anchorMin = panel.anchorMax = Vector2.one * .5f;
                    panel.sizeDelta = new Vector2(width, 720);
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    Assert.That(output.rectTransform.rect.width, Is.EqualTo(page.rect.width).Within(.5f),
                        "The portrait surface must reach the page edges instead of cropping at a fixed square.");
                    foreach (var id in new[] { "c1001", "c1016", "c1062" })
                    {
                        Assert.That(portrait.Show(catalog.heroes.Single(hero => hero.id == id)), Is.True);
                        var camera = Resources.FindObjectsOfTypeAll<Camera>().Single(c => c.targetTexture == output.texture);
                        var model = camera.transform.parent.GetComponentInChildren<MeshFilter>().transform;
                        Vector2 Project(Vector3 point)
                        {
                            Vector2 uv = camera.WorldToViewportPoint(model.TransformPoint(point));
                            var surface = output.rectTransform;
                            return page.InverseTransformPoint(surface.TransformPoint(surface.rect.min + Vector2.Scale(surface.rect.size, uv)));
                        }
                        float pixels = 720f / page.rect.height;
                        var origin = Project(Vector3.zero);
                        Assert.That((Project(Vector3.up) - origin).y * pixels, Is.EqualTo(80f).Within(1f), id);
                        Assert.That((Project(Vector3.right) - origin).x * pixels, Is.EqualTo(80f).Within(1f), id);
                        Assert.That((origin.x - page.rect.center.x) * pixels, Is.EqualTo(20f).Within(1f), id);
                        Assert.That((origin.y - page.rect.yMin) * pixels, Is.EqualTo(0f).Within(1f), id);
                        if (id == "c1016" && width >= 1280)
                        {
                            var mesh = model.GetComponent<MeshFilter>().sharedMesh;
                            portrait.SetOverview(true, animate: false);
                            var left = camera.WorldToViewportPoint(model.TransformPoint(mesh.bounds.min));
                            var right = camera.WorldToViewportPoint(model.TransformPoint(mesh.bounds.max));
                            portrait.SetOverview(false, animate: false);
                            Assert.That(left.x, Is.GreaterThan(0f), "The enlarged portrait reaches the left edge.");
                            Assert.That(right.x, Is.LessThan(1f), "The enlarged portrait cuts off Yufine's axe.");
                        }
                    }
                }
            }
            finally { Object.Destroy(canvas.gameObject); }
        }
    }
}
#endif
