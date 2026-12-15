#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using AstralOath.Client.Summon;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public class SummonRewardResolutionTests
    {
        [UnityTest] public IEnumerator SilkCloseUpSamplesTheProjectedPortrait() => CheckReward(true);
        [UnityTest] public IEnumerator SilkMiniatureSamplesTheProjectedStage() => CheckReward(false);

        [UnityTest]
        public IEnumerator NextRevealPublishesItsOwnHallInTheClickFrame()
        {
            var assets = AssetDatabase.LoadAssetAtPath<SummonPresentation>(
                "Assets/Game/Modules/Summon/Res/Presentation/SummonPresentation.asset");
            var page = new GameObject("SummonHall", typeof(RectTransform), typeof(RawImage), typeof(AudioSource));
            var stage = page.GetComponent<RawImage>();
            using var player = assets.CreatePlayer(stage, page.GetComponent<AudioSource>());
            using var skip = new System.Threading.CancellationTokenSource();
            var pixel = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                player.PlaySummary(false);
                // Simulate a click immediately after the previous card's camera render.
                var target = (RenderTexture)stage.texture;
                RenderTexture.active = target;
                GL.Clear(true, true, Color.magenta);
                RenderTexture.active = previous;
                bool ready = false;
                var reveal = player.PlayRevealAsync(3, false, skip.Token, () => ready = true);
                RenderTexture.active = (RenderTexture)stage.texture;
                pixel.ReadPixels(new Rect(target.width / 2, target.height / 2, 1, 1), 0, 0);
                pixel.Apply();
                RenderTexture.active = previous;
                var color = pixel.GetPixel(0, 0);
                skip.Cancel();
                float deadline = Time.realtimeSinceStartup + 3f;
                while (!reveal.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(reveal.IsCanceled, Is.True, reveal.Exception?.ToString());
                Assert.That(ready, Is.False, "Skipping the hall must not reveal a stale card.");
                Assert.That(color.r > .95f && color.b > .95f && color.g < .05f, Is.False,
                    "The old reward was still on the render target immediately after the click.");
            }
            finally { RenderTexture.active = previous; Object.Destroy(pixel); Object.Destroy(page); }
        }

        [UnityTest]
        public IEnumerator RevealAllowsNextAtFullCaptionBeforeTheIdleLoop()
        {
            var assets = AssetDatabase.LoadAssetAtPath<SummonPresentation>(
                "Assets/Game/Modules/Summon/Res/Presentation/SummonPresentation.asset");
            var page = new GameObject("SummonCaption", typeof(RectTransform), typeof(RawImage), typeof(AudioSource));
            using var player = assets.CreatePlayer(page.GetComponent<RawImage>(), page.GetComponent<AudioSource>());
            try
            {
                int reveals = 0;
                float opacity = -1f;
                var reveal = player.PlayRevealAsync(3, false, System.Threading.CancellationToken.None, () => reveals++,
                    heroClass: "ranger", captionOpacity: value => opacity = value);
                float deadline = Time.realtimeSinceStartup + 15f;
                while (!reveal.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(reveal.IsCompletedSuccessfully, Is.True, reveal.Exception?.ToString());
                Assert.That(reveals, Is.EqualTo(1));
                Assert.That(opacity, Is.EqualTo(1f));
                var field = typeof(SummonPresentation.Player).GetField("elapsed",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                float age = (float)field.GetValue(player);
                TestContext.WriteLine($"Caption fully readable, next accepted at {age:F3}s.");
                Assert.That(age, Is.InRange(.8f, 1.3f), "The 2.4 second background loop must not block Next.");
            }
            finally { Object.Destroy(page); }
        }

        [UnityTest]
        public IEnumerator FourStarMoonlightUsesVioletWithoutTheFiveStarParticles()
        {
            using var scope = new global::AstralOath.Client.Core.BindingScope(System.Threading.CancellationToken.None);
            var assets = AssetDatabase.LoadAssetAtPath<SummonPresentation>(
                "Assets/Game/Modules/Summon/Res/Presentation/SummonPresentation.asset");
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var imageArt = global::AstralOath.Editor.TestCharacterArt.Open(scope);
            var binder = new SummonWindowBinder(null, null, art, imageArt, null, assets, null, null, null);
            const System.Reflection.BindingFlags instance = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            var method = typeof(SummonWindowBinder).GetMethod("EffectGrade", instance);
            SummonEffectGrade Grade(string id, string kind, int stars) => (SummonEffectGrade)method.Invoke(binder, new object[]
                { new SummonReward { templateId = id, kind = kind, stars = stars } });
            var grade = Grade("c2011", "hero", 4);
            Assert.That(grade.ToString(), Is.EqualTo("Violet"));
            Assert.That(Grade("c2011", "hero", 5), Is.EqualTo(SummonEffectGrade.VioletStars));
            Assert.That(Grade("c2011", "artifact", 4), Is.EqualTo(SummonEffectGrade.Gold));
            Assert.That(Grade("c1001", "hero", 4), Is.EqualTo(SummonEffectGrade.Gold));
            Assert.That(Grade("c2011", "hero", 3), Is.EqualTo(SummonEffectGrade.Blue));
            var page = new GameObject("MoonlightHall", typeof(RectTransform), typeof(RawImage), typeof(AudioSource));
            using var player = assets.CreatePlayer(page.GetComponent<RawImage>(), page.GetComponent<AudioSource>());
            using var skip = new System.Threading.CancellationTokenSource();
            try
            {
                string[] Phases() => ((IList)typeof(SummonPresentation.Player).GetField("active", instance).GetValue(player))
                    .Cast<object>().Select(part => (string)part.GetType().GetField("id", instance).GetValue(part)).Distinct().ToArray();
                var opening = player.PlayOpeningAsync(grade, skip.Token);
                Assert.That(Phases(), Is.EquivalentTo(new[] { "1_violet1" }));
                var hall = player.PlayRevealAsync(4, false, skip.Token, heroClass: "thief", moonlight: true);
                Assert.That(Phases(), Is.EquivalentTo(new[] { "2_b_violet", "2_class", "2_violet" }));
                skip.Cancel();
                float deadline = Time.realtimeSinceStartup + 3f;
                while ((!opening.IsCompleted || !hall.IsCompleted) && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(opening.IsCanceled && hall.IsCanceled, Is.True);
            }
            finally { Object.Destroy(page); }
        }

        private static IEnumerator CheckReward(bool large)
        {
            var hero = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset")
                .heroes.Single(row => row.id == "c1004");
            var portraitSource=global::AstralOath.Editor.TestCharacterArt.Source(hero.id);
            var modelSource=global::AstralOath.Editor.TestCharacterArt.Source(hero.id,global::AstralOath.Client.CharacterPresentation.CharacterSkeletonUse.Model);
            var portraitPage=portraitSource.Textures.Values.Single();
            var modelPage=modelSource.Textures.Values.Single();
            Assert.That(new Vector2Int(portraitPage.width, portraitPage.height), Is.EqualTo(new Vector2Int(2001, 634)));
            Assert.That(new Vector2Int(modelPage.width, modelPage.height), Is.EqualTo(new Vector2Int(126, 2017)));
            var camera = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Reward test camera"), typeof(Camera)).GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.cullingMask = 1 << 5;
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Reward test canvas"), typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1f;
            canvas.scaleFactor = 1.25f;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab");
            var window = Object.Instantiate(prefab, canvas.transform, false).GetComponent<BindingMap>();
            window.Require<GameObject>("revealPanel").SetActive(true);
            var actor = window.Require<RawImage>("revealHero");
            var stage = window.Require<RawImage>("effectCanvas");
            var assets = AssetDatabase.LoadAssetAtPath<SummonPresentation>("Assets/Game/Modules/Summon/Res/Presentation/SummonPresentation.asset");
            var art = window.Require<Image>("revealArt").rectTransform;
            Camera actorCamera = null;
            RenderTexture screen = null;
            using var portrait = new HeroRosterPortrait(actor, 1024, positionOffset: 3000, framing: .90f, headFocus: .26f);
            using var show = assets.CreatePlayer(stage, window.Require<AudioSource>("audio"));
            try
            {
                foreach (var size in new[] { new Vector2Int(1824,1120), new Vector2Int(1368,840) })
                {
                    var previousScreen = screen;
                    screen = RenderTexture.GetTemporary(size.x, size.y, 16);
                    camera.targetTexture = screen;
                    if (previousScreen) RenderTexture.ReleaseTemporary(previousScreen);
                    Canvas.ForceUpdateCanvases();
                    if (!actorCamera)
                    {
                        Assert.That(portrait.ShowSource(portraitSource), Is.True);
                        actorCamera = Resources.FindObjectsOfTypeAll<Camera>().Single(c => c.targetTexture == actor.texture);
                        show.ShowRewardDetail(false, art);
                        show.ShowHeroMiniature(modelSource);
                    }
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    portrait.Tick();
                    actorCamera.Render();
                    var output = large ? actor : stage;
                    var corners = new Vector3[4];
                    output.rectTransform.GetWorldCorners(corners);
                    Vector2 origin = camera.WorldToScreenPoint(corners[0]);
                    var width = Mathf.RoundToInt(Vector2.Distance(origin, camera.WorldToScreenPoint(corners[3])));
                    var height = Mathf.RoundToInt(Vector2.Distance(origin, camera.WorldToScreenPoint(corners[1])));
                    var target = (RenderTexture)output.texture;
                    Debug.Log($"Silk reveal {size}, {(large ? "portrait" : "stage")} display={width}x{height}, target={target.width}x{target.height}");
                    var folder = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_QUALITY_CAPTURE");
                    if (!string.IsNullOrEmpty(folder) && size.x == 1824)
                    {
                        Directory.CreateDirectory(folder);
                        var active = RenderTexture.active;
                        var copy = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
                        try
                        {
                            RenderTexture.active = target;
                            copy.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                            copy.Apply();
                            File.WriteAllBytes(Path.Combine(folder, large ? "portrait.png" : "stage.png"), copy.EncodeToPNG());
                        }
                        finally { RenderTexture.active = active; Object.Destroy(copy); }
                    }
                    Assert.That(width, Is.GreaterThan(large ? 1024 : 1280));
                    Assert.That(height, Is.GreaterThan(720));
                    Assert.That(target.width, Is.EqualTo(width).Within(1));
                    Assert.That(target.height, Is.EqualTo(height).Within(1));
                }
            }
            finally
            {
                camera.targetTexture = null;
                if (screen) RenderTexture.ReleaseTemporary(screen);
                Object.Destroy(canvas.gameObject);
                Object.Destroy(camera.gameObject);
            }
        }
    }
}
#endif
