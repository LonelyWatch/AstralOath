#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
using TMPro;
using Newtonsoft.Json.Linq;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class UiReviewTests
    {
        [Serializable] sealed class Labels { public Label[] rows; }
        [Serializable] sealed class Label { public string key,text; }
        sealed class ArtAssets:IAssetService
        {
            readonly HelpCatalog catalog;
            public ArtAssets(HelpCatalog catalog){this.catalog=catalog;}
            public Task<T> LoadAsync<T>(string address,BindingScope scope) where T:Object
            {
                scope.Token.ThrowIfCancellationRequested();
                if(typeof(T)==typeof(GameObject))return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(address==HelpPanel.Address?
                    "Assets/Game/Modules/Home/Res/Prefab/HelpPanel.prefab":address==HomeWindow.Address?
                    "Assets/Game/Modules/Home/Res/Prefab/HomeWindow.prefab":"Assets/Game/Common/Res/Prefab/RewardNotice.prefab"));
                var path=catalog.images.Single(row=>row.address==address).assetPath;
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(path));
            }
        }

        [UnityTest]
        public IEnumerator RevisedHelpTypographyHasInspectableSourcePages()
        {
            var root=new GameObject("HelpReview",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
            using var lifetime=new BindingScope(CancellationToken.None);
            try
            {
                var catalog=HelpCatalog.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Home/Configs/HelpCatalog.json").text);
                var registry=new UIViewRegistry();registry.Register<HelpPanel>();
                var resources=new ArtAssets(catalog);
                var view=registry.CreateAsync<HelpPanel>(resources,root.transform,lifetime).GetAwaiter().GetResult();
                using var opening=new BindingScope(lifetime.Token);
                using var binder=new HelpPanelBinder(view,catalog,resources,opening,()=>{},"infounit1_2");
                yield return new WaitForSecondsRealtime(.35f);
                var picture=view.Root.GetComponent<BindingMap>().Require<Image>("picture");
                var heroImage=picture.sprite;
                Assert.That(heroImage,Is.Not.Null);
                yield return Capture(root,"help-source-hero");
                binder.Select("growth_3");yield return null;
                Assert.That(picture.sprite,Is.Not.Null.And.Not.SameAs(heroImage));
                yield return Capture(root,"help-source-imprint");
            }
            finally{Object.DestroyImmediate(root);}
        }

        [UnityTest]
        public IEnumerator ActualHelpCatalogAndSharedRewardNoticeHaveInspectableFrames()
        {
            var root=new GameObject("ReviewCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
            using var scope=new BindingScope(CancellationToken.None);
            try
            {
                var catalog=HelpCatalog.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Home/Configs/HelpCatalog.json").text);
                var registry=new UIViewRegistry();registry.Register<HelpPanel>();registry.Register<RewardNotice>();
                var resources=new ArtAssets(catalog);
                var view=registry.CreateAsync<HelpPanel>(resources,root.transform,scope).GetAwaiter().GetResult();
                var instance=view.Root;
                using(var opening=new BindingScope(scope.Token))
                {
                    var binder=new HelpPanelBinder(view,catalog,new ArtAssets(catalog),opening,()=>{},"infounit1_2");
                    yield return new WaitForSecondsRealtime(.3f);
                    Assert.That(instance.activeInHierarchy,Is.True,"Opening the actual help Binder must show its registered view.");
                    Assert.That(instance.GetComponent<BindingMap>().Require<Image>("picture").sprite,Is.Not.Null);
                    yield return Capture(root,"help-hero");
                    binder.Select("growth_3");yield return null;
                    yield return Capture(root,"help-imprint");
                    binder.Dispose();
                }
                Object.Destroy(instance);yield return null;
                var art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                var hero=art.heroes.First(row=>row.id=="c1001");
                // The original alpha230 plate lets the real home scene show through.
                // A clear-color-only harness cannot assess that backdrop or its lighting.
                registry.Register<HomeWindow>();
                var home=registry.CreateAsync<HomeWindow>(resources,root.transform,scope).GetAwaiter().GetResult();
                var labels=JsonUtility.FromJson<Labels>(global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<TextAsset>(
                    "Assets/Game/Modules/Arena/Configs/arena-zh-hans.json").text).rows.ToDictionary(row=>row.key,row=>row.text);
                var locale=new LocaleService(new Dictionary<string,IReadOnlyDictionary<string,string>>{["zh"]=labels},"zh","ja","ja");
                new HomeWindowBinder(home,locale,_=>Task.CompletedTask,_=>Task.CompletedTask,_=>Task.CompletedTask,null).OpenAsync(scope).GetAwaiter().GetResult();
                yield return null;
                var reward=registry.CreateAsync<RewardNotice>(resources,root.transform,scope).GetAwaiter().GetResult();
                var notice=reward.Root;
                var presenter=new RewardNoticeBinder(reward);
                var gold=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/ItemIcon/TokenGold.png");
                Assert.That(gold,Is.Not.Null);
                using(var opening=new BindingScope(scope.Token))
                {
                    presenter.Open(opening,new RewardNoticeBinder.Presentation{Title="获得奖励",Message="共享提示布局验收",CloseLabel="点击关闭",
                        Avatar=global::AstralOath.Editor.TestCharacterArt.Thumb(hero.id),Level=1,Stars=3,AvatarCaption=hero.name,ItemCaption="验收物品",
                        Items=new[]{new RewardNoticeBinder.Item{
                            Icon=gold,
                            Quantity="100,000",Caption="金币"}}},()=>{});
                    yield return new WaitForSecondsRealtime(.35f);
                    yield return Capture(root,"reward-notice",notice.GetComponent<BindingMap>().Require<Image>("banner").gameObject);
                }
                Assert.That(notice.activeSelf,Is.False,"Owner disposal hides the common notice.");
            }
            finally{Object.DestroyImmediate(root);}
        }

        static IEnumerator Capture(GameObject root,string name,GameObject alphaBanner=null)
        {
            string dir=Environment.GetEnvironmentVariable("ASTRAL_UI_REVIEW_OUTPUT");
            if(string.IsNullOrWhiteSpace(dir))yield break;
            Directory.CreateDirectory(dir);
            var cameraObject=new GameObject("ReviewCamera",typeof(Camera));
            var camera=cameraObject.GetComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color32(8,14,23,255);
            var canvas=root.GetComponent<Canvas>();var previousMode=canvas.renderMode;
            var scaler=root.GetComponent<CanvasScaler>();bool previousScaler=scaler.enabled;float previousScale=canvas.scaleFactor;
            var rt=RenderTexture.GetTemporary(2464,1200,24);var prior=RenderTexture.active;
            var pixels=new Texture2D(2464,1200,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=rt;canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
                bool typography=name.StartsWith("help-source",StringComparison.Ordinal);
                if(typography){scaler.enabled=false;canvas.scaleFactor=1200f/1080f;}
                Canvas.ForceUpdateCanvases();yield return null;camera.Render();RenderTexture.active=rt;
                pixels.ReadPixels(new Rect(0,0,2464,1200),0,0);pixels.Apply();
                WriteNew(Path.Combine(dir,name+".png"),pixels.EncodeToPNG());
                if(typography)
                {
                    var rows=new JArray();
                    foreach(var text in root.GetComponentsInChildren<GameText>())
                    {
                        text.ForceMeshUpdate();
                        var fonts=new JArray();
                        for(int i=0;i<text.textInfo.characterCount;i++)
                        {
                            var character=text.textInfo.characterInfo[i];if(!character.isVisible)continue;
                            fonts.Add(new JObject{["character"]=character.character.ToString(),["font"]=character.fontAsset.name,
                                ["sourceGuid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(character.fontAsset.sourceFontFile))});
                        }
                        rows.Add(new JObject{["node"]=text.name,["text"]=text.text,["style"]=text.fontStyle.ToString(),["size"]=text.fontSize,["glyphFonts"]=fonts});
                    }
                    var report=new JObject{["scope"]="Controlled Editor help fixture; matchHeight=1 at 2464x1200. Not Native.",["texts"]=rows};
                    WriteNew(Path.Combine(dir,name+"Fonts.json"),Encoding.UTF8.GetBytes(report.ToString()));
                }
                if(alphaBanner)
                {
                    // Render the identical Home pose/time again, retaining the dismiss
                    // dim but hiding the banner and all its content. No intervening yield.
                    bool active=alphaBanner.activeSelf;
                    try
                    {
                        alphaBanner.SetActive(false);Canvas.ForceUpdateCanvases();camera.Render();
                        RenderTexture.active=rt;pixels.ReadPixels(new Rect(0,0,2464,1200),0,0);pixels.Apply();
                        WriteNew(Path.Combine(dir,"reward-underlay.png"),pixels.EncodeToPNG());
                    }
                    finally{alphaBanner.SetActive(active);Canvas.ForceUpdateCanvases();}
                }
            }
            finally{canvas.renderMode=previousMode;canvas.worldCamera=null;scaler.enabled=previousScaler;canvas.scaleFactor=previousScale;RenderTexture.active=prior;camera.targetTexture=null;RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(pixels);Object.DestroyImmediate(cameraObject);}
        }

        static void WriteNew(string path,byte[] data)
        {
            using var output=new FileStream(path,FileMode.CreateNew);
            output.Write(data,0,data.Length);
        }
    }
}
#endif
