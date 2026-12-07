#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class RankUpPresentationTests
    {
        [UnityTest,Timeout(10000)]
        public IEnumerator FullscreenRankDisplaysTheCreditedEnergyAndClosesOnce() => Display(2, 75);

        [UnityTest,Timeout(10000)]
        public IEnumerator OriginalRankFiveUsesTheSeparateCredit() => Display(5, 81);

        private static IEnumerator Display(int rank, int credit)
        {
            const int width=1920,height=1080;
            var stage=new GameObject("RankStage",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            var cameraObject=new GameObject("RankCamera",typeof(Camera));
            var camera=cameraObject.GetComponent<Camera>();
            var canvas=stage.GetComponent<Canvas>();
            var output=RenderTexture.GetTemporary(width,height,24);
            using var owner=new BindingScope(default);
            try
            {
                camera.targetTexture=output;
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=camera;
                var registry=new UIViewRegistry();
                registry.Register<RankUp>();
                var opened=registry.CreateAsync<RankUp>(new RankAsset(),stage.transform,owner);
                yield return new WaitUntil(()=>opened.IsCompleted);
                var view=opened.GetAwaiter().GetResult();
                var art=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<RankUpArt>(
                    "Assets/Game/Modules/FoundationDemo/Res/RankUp/RankUpArt.asset");
                Assert.That(art,Is.Not.Null);
                int dismissed=0;
                new RankUpBinder(view).Open(owner,rank,credit,art,()=>{dismissed++;return Task.CompletedTask;});
                yield return new WaitUntil(()=>view.Background.texture is RenderTexture && view.Root.GetComponent<CanvasGroup>().alpha>=.999f&&view.Continue.IsInteractable());
                Assert.That(view.Root.activeInHierarchy,Is.True);
                Assert.That(view.Energy.text,Is.EqualTo($"账号Rank提升，已恢复{credit}点行动力。"));
                Assert.That(view.Arrow.sprite,Is.Not.Null);
                Assert.That(view.Background.texture.width,Is.EqualTo(width).Within(1));
                Assert.That(view.Background.texture.height,Is.EqualTo(height).Within(1));
                yield return new WaitForSecondsRealtime(2);
                Canvas.ForceUpdateCanvases();
                camera.Render();
                AssertBrightEmblemInUpperHalf(output, width, height);
                var folder=Environment.GetEnvironmentVariable("ASTRAL_RANK_CAPTURE_DIR");
                if(!string.IsNullOrWhiteSpace(folder))
                {
                    Directory.CreateDirectory(folder);
                    var oldTarget=RenderTexture.active;
                    var capture=new Texture2D(width,height,TextureFormat.RGB24,false);
                    try
                    {
                        RenderTexture.active=output;
                        capture.ReadPixels(new Rect(0,0,width,height),0,0);capture.Apply();
                        File.WriteAllBytes(Path.Combine(folder,$"Rank{rank}.png"),capture.EncodeToPNG());
                    }
                    finally{RenderTexture.active=oldTarget;Object.Destroy(capture);}
                }
                view.Continue.onClick.Invoke();
                view.Continue.onClick.Invoke();
                yield return new WaitUntil(()=>dismissed==1);
                Assert.That(view.Root.activeSelf,Is.False);
            }
            finally
            {
                camera.targetTexture=null;RenderTexture.ReleaseTemporary(output);
                Object.Destroy(stage);Object.Destroy(cameraObject);
            }
        }

        private static void AssertBrightEmblemInUpperHalf(RenderTexture output,int width,int height)
        {
            int left = (int)(width * .35f), span = (int)(width * .30f);
            var saved = RenderTexture.active;
            var sample = new Texture2D(span,height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active = output;
                sample.ReadPixels(new Rect(left,0,span,height),0,0);
                var pixels = sample.GetPixels32();
                int upper = 0, lower = 0;
                for (int y = (int)(height * .20f); y < height; y++)
                for (int x = 0; x < span; x++)
                {
                    var pixel = pixels[y * span + x];
                    if (pixel.r < 180 || pixel.g < 180 || pixel.b < 180) continue;
                    if (y >= height * .52f) upper++;
                    else if (y < height * .48f) lower++;
                }
                Assert.That(upper, Is.GreaterThan(Mathf.Max(1000, lower * 2)),
                    "The original badge belongs above the center; a double Y flip puts its light below it.");
            }
            finally { RenderTexture.active = saved; Object.Destroy(sample); }
        }

        private sealed class RankAsset : IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope scope) where T:Object
            {
                Assert.That(address,Is.EqualTo(RankUp.Address));
                return Task.FromResult(global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<T>(
                    "Assets/Game/Modules/FoundationDemo/Res/Prefab/RankUp.prefab"));
            }
        }
    }
}
#endif
