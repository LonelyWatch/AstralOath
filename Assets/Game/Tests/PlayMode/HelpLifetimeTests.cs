#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class HelpLifetimeTests
    {
        sealed class Pending
        {
            public string Address;
            public BindingScope Scope;
            public readonly TaskCompletionSource<Sprite> Result = new TaskCompletionSource<Sprite>();
        }

        sealed class Assets : IAssetService
        {
            public readonly List<Pending> Requests = new List<Pending>();
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                if (typeof(T) == typeof(GameObject)) return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(
                    "Assets/Game/Modules/Home/Res/Prefab/HelpPanel.prefab"));
                var pending = new Pending { Address = address, Scope = scope };
                Requests.Add(pending);
                return Await<T>(pending.Result.Task);
            }
            static async Task<T> Await<T>(Task<Sprite> task) where T : Object => (T)(Object)await task;
        }

        [UnityTest]
        public IEnumerator GroupScrollIndicatorMovesThenFadesAtUnscaledTimeAndReleasesWithItsPanel()
        {
            var canvas=new GameObject("HelpScrollFixture",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            var cameraObject=new GameObject("HelpScrollCamera",typeof(Camera));
            var camera=cameraObject.GetComponent<Camera>();
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color32(8,14,23,255);
            var target=RenderTexture.GetTemporary(2464,1200,24);camera.targetTexture=target;
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceCamera;
            canvas.GetComponent<Canvas>().worldCamera=camera;canvas.GetComponent<Canvas>().planeDistance=1;
            var scaler=canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
            using var lifetime=new BindingScope(CancellationToken.None);
            using var opening=new BindingScope(lifetime.Token);
            var registry=new UIViewRegistry();registry.Register<HelpPanel>();
            var assets=new Assets();
            var loading=registry.CreateAsync<HelpPanel>(assets,canvas.transform,lifetime);
            while(!loading.IsCompleted)yield return null;
            var view=loading.GetAwaiter().GetResult();
            var catalog=HelpCatalog.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/Home/Configs/HelpCatalog.json").text);
            var binder=new HelpPanelBinder(view,catalog,assets,opening,()=>{},"infounit1_2");
            assets.Requests[0].Result.SetResult(AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Game/Modules/Home/Res/Help/Pages/HelpHero121.png"));
            float oldTimeScale=Time.timeScale;
            try
            {
                var map=view.Root.GetComponent<BindingMap>();
                var scroll=map.Require<ScrollRect>("groupScroll");
                Assert.That(scroll.verticalScrollbar,Is.Not.Null,"The source scroll indicator must be present before testing its fade.");
                var hint=map.Require<CanvasGroup>("groupScrollHint");
                yield return new WaitForSecondsRealtime(.3f);
                Assert.That(hint.alpha,Is.Zero.Within(.01f),"136.6/140.8 s show the idle bar hidden.");
                Time.timeScale=0;
                scroll.verticalNormalizedPosition=.25f;
                Canvas.ForceUpdateCanvases();
                yield return null;
                Assert.That(hint.alpha,Is.GreaterThan(.1f),"A real directory scroll reveals the original thumb.");
                Assert.That(scroll.verticalScrollbar.value,Is.EqualTo(.25f).Within(.02f));
                Assert.That(scroll.verticalScrollbar.size,Is.InRange(.01f,.99f));
                scroll.verticalNormalizedPosition=1;Canvas.ForceUpdateCanvases();yield return null;
                CaptureScrollState(camera,target,"Scrolling");
                yield return new WaitForSecondsRealtime(.3f);
                Assert.That(hint.alpha,Is.Zero.Within(.01f),"Cocos 0.2 s idle fade must continue while game time is paused.");
                CaptureScrollState(camera,target,"Idle");
                scroll.verticalNormalizedPosition=.6f;
                Canvas.ForceUpdateCanvases();yield return null;
                Assert.That(hint.alpha,Is.GreaterThan(.1f));
                binder.Dispose();
                Assert.That(hint.alpha,Is.Zero);
                scroll.onValueChanged.Invoke(Vector2.up);
                yield return null;
                Assert.That(hint.alpha,Is.Zero,"Closed panels release the scroll listener and pending fade.");
            }
            finally
            {
                Time.timeScale=oldTimeScale;binder.Dispose();
                foreach(var pending in assets.Requests)pending.Result.TrySetCanceled();
                lifetime.Dispose();Object.DestroyImmediate(canvas);
                camera.targetTexture=null;RenderTexture.ReleaseTemporary(target);Object.DestroyImmediate(cameraObject);
            }
        }

        static void CaptureScrollState(Camera camera,RenderTexture target,string name)
        {
            var prior=RenderTexture.active;
            var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try
            {
                Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;
                pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0);pixels.Apply();
                var folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../help-review/Scrollbar/After"));
                Directory.CreateDirectory(folder);File.WriteAllBytes(Path.Combine(folder,name+".png"),pixels.EncodeToPNG());
            }
            finally{RenderTexture.active=prior;Object.DestroyImmediate(pixels);}
        }

        [UnityTest]
        public IEnumerator OriginalPagesStayBoundedAndLateImagesCannotChangeAnotherPageOrClosedPanel()
        {
            var canvas = new GameObject("HelpFixture", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920,1080); scaler.matchWidthOrHeight = 1;
            using var lifetime = new BindingScope(CancellationToken.None);
            using var opening = new BindingScope(lifetime.Token);
            var registry = new UIViewRegistry(); registry.Register<HelpPanel>();
            var assets = new Assets();
            var loading = registry.CreateAsync<HelpPanel>(assets, canvas.transform, lifetime);
            while (!loading.IsCompleted) yield return null;
            var view = loading.GetAwaiter().GetResult();
            var map = view.Root.GetComponent<BindingMap>();
            var catalog = HelpCatalog.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/Home/Configs/HelpCatalog.json").text);
            int dismissed = 0;
            var binder = new HelpPanelBinder(view,catalog,assets,opening,()=>{ dismissed++; opening.Dispose(); },"infounit1_2");
            try
            {
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(assets.Requests.Count,Is.EqualTo(1),"Only the currently visible source picture is loaded.");
                Assert.That(binder.CategoryId,Is.EqualTo("infounit1_2"));
                Assert.That(map.Require<GameText>("title").text,Is.EqualTo("英雄"));
                Assert.That(map.Require<GameButton>("previous").interactable,Is.False);
                Assert.That(map.Require<GameButton>("next").interactable,Is.False);
                map.Require<GameButton>("surface").onClick.Invoke();
                Assert.That(dismissed,Is.Zero,"Clicks on the actual panel plate must not invoke outside dismissal.");
                binder.Select("growth_3");
                Assert.That(assets.Requests[0].Scope.Token.IsCancellationRequested,Is.True);
                Assert.That(map.Require<GameText>("pageNumber").text,Is.EqualTo("1/5页"));
                Assert.That(map.Require<GameButton>("previous").interactable,Is.False);
                Assert.That(map.Require<GameButton>("next").interactable,Is.True);
                var late = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Help/Pages/HelpHero121.png");
                assets.Requests[0].Result.SetResult(late);
                yield return null;
                Assert.That(map.Require<Image>("picture").sprite,Is.Null,"A stale first page cannot paint the replacement page.");
                for (int index=0;index<7;index++) map.Require<GameButton>("next").onClick.Invoke();
                Assert.That(binder.PageIndex,Is.EqualTo(4));
                Assert.That(map.Require<GameText>("pageNumber").text,Is.EqualTo("5/5页"));
                Assert.That(map.Require<GameButton>("next").interactable,Is.False);
                Assert.That(assets.Requests.Count,Is.EqualTo(6),"At the end, extra clicks cannot create duplicate loads.");
                foreach (var request in assets.Requests.GetRange(0,assets.Requests.Count-1))
                    Assert.That(request.Scope.Token.IsCancellationRequested,Is.True);
                var last = assets.Requests[assets.Requests.Count-1];
                map.Require<GameButton>("close").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(dismissed,Is.EqualTo(1));
                Assert.That(last.Scope.Token.IsCancellationRequested,Is.True);
                last.Result.SetResult(late);
                yield return null;
                Assert.That(map.Require<Image>("picture").sprite,Is.Null);
                map.Require<GameButton>("close").onClick.Invoke();
                Assert.That(dismissed,Is.EqualTo(1),"Closing releases its listeners.");
            }
            finally
            {
                binder.Dispose();
                foreach (var pending in assets.Requests) pending.Result.TrySetCanceled();
                lifetime.Dispose();
                Object.DestroyImmediate(canvas);
            }
        }
    }
}
#endif
