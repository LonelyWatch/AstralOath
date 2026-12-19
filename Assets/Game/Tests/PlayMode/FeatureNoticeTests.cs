#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
#if UNITY_EDITOR
using System.Collections;
using System.Threading;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class FeatureNoticeTests
    {
        [UnityTest]
        public IEnumerator RankCapUsesSeparateAmountsAndResetsWhenReused()
        {
            using var render=new AnchorRenderScope(new Vector2Int(2348,1320));
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/FeatureNotice.prefab");
            var root=Object.Instantiate(prefab,render.Root.transform,false);
            var map=root.GetComponent<BindingMap>();
            var panel=map.Require<BindingMap>("rankCap");
            var view=FeatureNotice.ForInstance(root);
            var binder=new FeatureNoticeBinder(view);
            using var owner=new BindingScope(default);
            binder.OpenRankCap(owner,150,161,()=>{});
            yield return new WaitForSecondsRealtime(.6f);
            render.Layer();
            Canvas.ForceUpdateCanvases();
            Assert.IsFalse(map.Require<UnityEngine.UI.Image>("surface").gameObject.activeSelf);
            Assert.IsTrue(panel.gameObject.activeInHierarchy);
            var before=panel.Require<GameText>("before");
            var after=panel.Require<GameText>("after");
            Assert.AreEqual("150",before.text);
            Assert.AreEqual("161",after.text);
            Assert.Less(before.color.r,after.color.r);
            Assert.Less(before.transform.position.x,after.transform.position.x);
            Assert.IsTrue(panel.Require<UnityEngine.UI.Image>("arrow").sprite);
            var folder=System.Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
            if(!string.IsNullOrEmpty(folder))
            {
                System.IO.Directory.CreateDirectory(folder);
                render.Capture(new AnchorRenderScope.Frame{state="RankCap",crop=new Rect(0,0,2348,1320)},folder,null);
            }
            // 10:05, 2348 x 1320. Keep the two amounts anchored to the arrow as
            // the number of digits changes. The ink occupies 103 and 94 pixels.
            int InkWidth(int left)
            {
                var previous=RenderTexture.active;
                var sample=new Texture2D(160,100,TextureFormat.RGB24,false);
                try
                {
                    render.Camera.Render();
                    RenderTexture.active=render.Target;
                    sample.ReadPixels(new Rect(left,600,160,100),0,0);
                    int min=160,max=-1;
                    var pixels=sample.GetPixels32();
                    for(int i=0;i<pixels.Length;i++)
                    {
                        if(pixels[i].r<90)continue;
                        min=Mathf.Min(min,i%160);
                        max=Mathf.Max(max,i%160);
                    }
                    return max-min+1;
                }
                finally{RenderTexture.active=previous;Object.DestroyImmediate(sample);}
            }
            Assert.That(InkWidth(940),Is.EqualTo(103).Within(3));
            Assert.That(InkWidth(1250),Is.EqualTo(94).Within(3));
            Assert.That(panel.Require<GameText>("close").color.a,Is.LessThan(.22f));
            binder.Open(owner,"Title","Message","Close",()=>{});
            Assert.False(panel.gameObject.activeSelf);
            Assert.True(view.Message.gameObject.activeInHierarchy);
        }

        [UnityTest]
        public IEnumerator OpeningKeepsTheAuthoredBackdropAfterTheAnimation()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2348,1320));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/FeatureNotice.prefab");
            var root = Object.Instantiate(prefab,render.Root.transform,false);
            var view = FeatureNotice.ForInstance(root);
            using var owner = new BindingScope(default);
            new FeatureNoticeBinder(view).Open(owner,"变更日期","日期变更，将前往大厅。","点击关闭",()=>{});
            yield return new WaitForSecondsRealtime(.6f);
            render.Layer();
            Canvas.ForceUpdateCanvases();
            render.Camera.backgroundColor=Color.white;
            int light=OpacityTests.WhiteAtCorner(render);
            render.Camera.backgroundColor=Color.black;
            int dark=OpacityTests.WhiteAtCorner(render);
            OpacityTests.CaptureOverReference(render,"FeatureNotice","OpenedNotice");
            Debug.Log($"Opened FeatureNotice light={light} dark={dark}");
            Assert.That(light,Is.EqualTo(36).Within(4));
            Assert.That(dark,Is.InRange(0,5));
        }

        [UnityTest]
        public IEnumerator BannerOpensFromTheCentreBeforeCopyAndRestoresAfterAnInterruptedOpening()
        {
            var canvas = new GameObject("NoticeCanvas", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/FeatureNotice.prefab");
            var instance = Object.Instantiate(prefab, canvas.transform, false);
            try
            {
                var view = FeatureNotice.ForInstance(instance);
                var binder = new FeatureNoticeBinder(view);
                var banner = instance.GetComponent<BindingMap>().Require<UnityEngine.UI.Image>("surface").rectTransform;
                var authored = banner.localScale;
                int closed = 0;
                using (var first = new BindingScope(default))
                {
                    binder.Open(first, "Title", "Text", "Close", () => closed++);
                    Assert.That(banner.localScale.y, Is.InRange(.01f, .1f), "Only a thin line is present on the first frame.");
                    Assert.That(banner.localScale.x, Is.EqualTo(authored.x));
                    Assert.That(view.Dismiss.transform.localScale, Is.EqualTo(Vector3.one));
                    var shade = view.Dismiss.GetComponent<UnityEngine.UI.Image>();
                    var authoredShade = prefab.GetComponent<BindingMap>().Require<GameButton>("dismiss").targetGraphic;
                    Assert.That(shade.color,Is.EqualTo(authoredShade.color),"Opening the banner must not double-convert the authored opacity.");
                    Assert.That(view.Title.GetComponent<CanvasGroup>().alpha, Is.Zero);
                    Assert.That(view.Message.GetComponent<CanvasGroup>().alpha, Is.Zero);
                }
                Assert.That(instance.activeSelf, Is.False);
                Assert.That(banner.localScale, Is.EqualTo(authored));
                using var second = new BindingScope(default);
                binder.Open(second, "Next", "Text", "Close", () => closed++);
                Assert.That(banner.localScale.y, Is.LessThan(.1f));
                yield return new WaitForSecondsRealtime(.5f);
                Assert.That(banner.localScale, Is.EqualTo(authored));
                Assert.That(view.Title.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(view.Message.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                view.Dismiss.onClick.Invoke();
                yield return null;
                Assert.That(banner.localScale, Is.EqualTo(authored), "A dismissal fades the open banner without folding it back.");
                yield return new WaitForSecondsRealtime(.24f);
                Assert.That(closed, Is.EqualTo(1));
                Assert.That(instance.activeSelf, Is.False);
            }
            finally { Object.Destroy(canvas); }
        }

        [UnityTest]
        public IEnumerator DismissalIsSingleUseAndClosingTheOwnerUnbindsTheReusableBanner()
        {
            var canvas=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Feature notice test"),typeof(RectTransform),typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/FeatureNotice.prefab");
            Assert.That(prefab,Is.Not.Null);
            var instance=Object.Instantiate(prefab,canvas.transform,false);
            try
            {
                var view=FeatureNotice.ForInstance(instance);var binder=new FeatureNoticeBinder(view);int closed=0;
                using(var scope=new BindingScope(CancellationToken.None))
                {
                    binder.Open(scope,"title","<color=red>plain</color>","close",()=>closed++);
                    Assert.That(view.Root.activeSelf,Is.True);Assert.That(view.Message.richText,Is.False);
                    Assert.That(view.Message.text,Is.EqualTo("<color=red>plain</color>"));
                    view.Dismiss.onClick.Invoke();view.Dismiss.onClick.Invoke();
                    Assert.That(closed,Is.Zero);
                    yield return new WaitForSecondsRealtime(.25f);
                    Assert.That(closed,Is.EqualTo(1));
                }
                Assert.That(view.Root.activeSelf,Is.False);
                view.Dismiss.onClick.Invoke();Assert.That(closed,Is.EqualTo(1));
                using(var next=new BindingScope(CancellationToken.None))
                {
                    binder.Open(next,"second","message","close",()=>closed++);
                    Assert.That(view.Root.activeSelf,Is.True);
                    view.Dismiss.onClick.Invoke();
                    yield return new WaitForSecondsRealtime(.25f);
                    Assert.That(closed,Is.EqualTo(2));
                }
                Assert.That(view.Root.activeSelf,Is.False);
                yield return null;
            }
            finally{Object.Destroy(instance);Object.Destroy(canvas);}
        }
    }
}
#endif
