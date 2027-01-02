#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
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
    public sealed class GrowthPortraitTests
    {
        static ISkeletonPlayer Actor(HeroRosterPortrait portrait) =>
            (ISkeletonPlayer)typeof(HeroRosterPortrait).GetField("player", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(portrait);

        [UnityTest]
        public IEnumerator GrowthCircleKeepsTheActorsNativeColorsDuringEntryAndZoom()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("PortraitColorTest"), typeof(RectTransform), typeof(Canvas));
            var layout = (RectTransform)root.transform;
            layout.sizeDelta = new Vector2(1280, 720);
            RawImage Surface(string name)
            {
                var image = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(name), typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                image.transform.SetParent(layout, false);
                image.rectTransform.anchorMin = Vector2.zero;
                image.rectTransform.anchorMax = Vector2.one;
                image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
                return image;
            }
            var plain = Surface("NativePortrait");
            var growth = Surface("GrowthPortrait");
            using var nativePortrait = new HeroRosterPortrait(plain, string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("ASTRAL_FACE_CAPTURE")) ? 512 : 3072, true, 45000, matchSurfaceAspect: true);
            using var growthPortrait = new HeroRosterPortrait(growth, 512, true, 47000, growthCircle: catalog.growthCircle, matchSurfaceAspect: true);
            try
            {
                yield return null;
                Canvas.ForceUpdateCanvases();
                foreach (var portrait in new[] { nativePortrait, growthPortrait })
                    portrait.FrameToStage(layout, 720, new Vector2(.5f, 0), new Vector2(6, 0));
                foreach (string heroId in new[] { "c1001", "c1005", "c1062", "c1054", "c2054" })
                {
                    var hero = catalog.heroes.Single(item => item.id == heroId);
                    Assert.That(nativePortrait.ShowSource(global::AstralOath.Editor.TestCharacterArt.Source(hero.id)) && growthPortrait.ShowSource(global::AstralOath.Editor.TestCharacterArt.Source(hero.id)), Is.True, heroId);
                    Compare("Show");
                    string folder = System.Environment.GetEnvironmentVariable("ASTRAL_FACE_CAPTURE");
                    if (!string.IsNullOrEmpty(folder))
                    {
                        var rt = (RenderTexture)plain.texture;
                        var portraitCamera = Resources.FindObjectsOfTypeAll<Camera>().Single(item => item.targetTexture == rt);
                        portraitCamera.Render();
                        var readback = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                        var previous = RenderTexture.active;
                        try
                        {
                            RenderTexture.active = rt;
                            readback.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                            readback.Apply();
                            System.IO.Directory.CreateDirectory(folder);
                            System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, heroId + ".png"),readback.EncodeToPNG());
                        }
                        finally { RenderTexture.active = previous; Object.Destroy(readback); }
                    }
                    foreach (var portrait in new[] { nativePortrait, growthPortrait }) portrait.BeginZoom(.88f, .05f);
                    for (int frame = 0; frame < 4; frame++)
                    {
                        yield return null;
                        nativePortrait.Tick();
                        growthPortrait.Tick();
                        Compare("Zoom/Tick " + frame);
                    }
                    var camera = Resources.FindObjectsOfTypeAll<Camera>().Single(item => item.targetTexture == growth.texture);
                    Assert.That(camera.transform.parent.GetComponentsInChildren<Renderer>(true)
                        .Any(item => item.sortingOrder == -4 && item.gameObject.activeInHierarchy), Is.True,
                        "Keeping actor brightness must not disable the original growth circle.");
                    void Compare(string phase)
                    {
                        var expected = Actor(nativePortrait).Root.GetComponent<MeshFilter>().sharedMesh.colors;
                        var actual = Actor(growthPortrait).Root.GetComponent<MeshFilter>().sharedMesh.colors;
                        Assert.That(actual.Length, Is.EqualTo(expected.Length));
                        Assert.That(actual.Length, Is.GreaterThan(100));
                        for (int i = 0; i < actual.Length; i++)
                            Assert.That((Vector4)actual[i], Is.EqualTo((Vector4)expected[i]),
                                heroId + " " + phase + " vertex " + i + ": adding the background must retain the native actor color.");
                    }
                }
            }
            finally { Object.Destroy(root); }
        }
    }
}
#endif
