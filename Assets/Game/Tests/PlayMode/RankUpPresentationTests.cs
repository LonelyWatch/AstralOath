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
        public IEnumerator FullscreenRankDisplaysTheCreditedEnergyAndClosesOnce()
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
                int dismissed=0;
                new RankUpBinder(view).Open(owner,2,75,()=>{dismissed++;return Task.CompletedTask;});
                yield return new WaitUntil(()=>view.Root.GetComponent<CanvasGroup>().alpha>=.999f&&view.Continue.IsInteractable());
                Assert.That(view.Root.activeInHierarchy,Is.True);
                Assert.That(view.Rank.text,Is.EqualTo("2"));
                Assert.That(view.Energy.text,Is.EqualTo("恢复 75 点行动力"));
                var bindings=view.Root.GetComponent<BindingMap>();
                Assert.That(bindings.Require<Image>("gradient").sprite,Is.Not.Null);
                Assert.That(bindings.Require<Image>("emblem").sprite,Is.Not.Null);
                var folder=Environment.GetEnvironmentVariable("ASTRAL_RANK_CAPTURE_DIR");
                if(!string.IsNullOrWhiteSpace(folder))
                {
                    Directory.CreateDirectory(folder);
                    var oldTarget=RenderTexture.active;
                    var capture=new Texture2D(width,height,TextureFormat.RGB24,false);
                    try
                    {
                        Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=output;
                        capture.ReadPixels(new Rect(0,0,width,height),0,0);capture.Apply();
                        File.WriteAllBytes(Path.Combine(folder,"Rank2.png"),capture.EncodeToPNG());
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
