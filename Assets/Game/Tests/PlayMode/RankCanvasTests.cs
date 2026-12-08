#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Observe the real return-window ownership, rather than assuming a disabled
    // ancestor Canvas also disables a newly created independent sorting Canvas.
    public sealed class RankCanvasTests
    {
        [UnityTest,Timeout(15000)]
        public IEnumerator ReturningRankUnderSuspendedHomeCanvasDoesNotThrow()
        {
            const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
            var panelType=typeof(FoundationEntry).Assembly.GetType("AstralOath.Client.FoundationDemo.SocialPanel",true);
            var home=new GameObject("RankHomeCanvas",typeof(RectTransform),typeof(Canvas));
            var battle=new GameObject("RankBattleCanvas",typeof(RectTransform),typeof(Canvas));
            var homeCanvas=home.GetComponent<Canvas>();homeCanvas.renderMode=RenderMode.ScreenSpaceOverlay;
            battle.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var errors=new List<string>();
            var samples=new JArray();
            var proof=new JObject{["status"]="Opening",["errors"]=new JArray(),["samples"]=samples,
                ["actualSocialPanel"]=true,["actualRankUpBinder"]=true,["battleResourcesLoaded"]=false};
            string folder=Environment.GetEnvironmentVariable("ASTRAL_RANK_CANVAS_QA");
            if(!string.IsNullOrWhiteSpace(folder))
            {
                Assert.That(Path.IsPathRooted(folder),Is.True);
                Directory.CreateDirectory(folder);
            }
            void Save(){if(!string.IsNullOrWhiteSpace(folder))File.WriteAllText(Path.Combine(folder,"Receipt.json"),proof.ToString());}
            void Log(string text,string stack,LogType kind)
            {if((kind==LogType.Exception||kind==LogType.Error||kind==LogType.Assert)&&errors.Count<20)errors.Add(text+"\n"+stack);}
            using var owner=new BindingScope(default);
            IDisposable panel=null;
            RankUp view=null;
            bool oldIgnore=LogAssert.ignoreFailingMessages;
            try
            {
                // BattleOnlineLaunch.SuspendHome disables only Canvas instances
                // existing before the Returning callback creates SocialPanel.
                homeCanvas.enabled=false;
                panel=(IDisposable)Activator.CreateInstance(panelType,Hidden,null,
                    new object[]{home.transform,180,owner.Token,false},null);
                var registry=new UIViewRegistry();registry.Register<RankUp>();
                var assets=new RankAssets();
                Application.logMessageReceived+=Log;LogAssert.ignoreFailingMessages=true;
                Func<BindingScope,Task> open=async scope=>
                {
                    var create=panelType.GetMethod("CreateViewAsync",Hidden).MakeGenericMethod(typeof(RankUp));
                    view=await (Task<RankUp>)create.Invoke(panel,new object[]{registry,assets,scope});
                    view.Audio.mute=true;
                    var art=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<RankUpArt>(
                        "Assets/Game/Modules/FoundationDemo/Res/RankUp/RankUpArt.asset");
                    new RankUpBinder(view).Open(scope,70,100,art,()=>Task.CompletedTask);
                };
                var opening=(Task)panelType.GetMethod("OpenAsync",Hidden).Invoke(panel,new object[]{open});
                while(!opening.IsCompleted)yield return null;
                opening.GetAwaiter().GetResult();
                Assert.That(view,Is.Not.Null);
                proof["status"]="HomeSuspended";Observe("BeforeRender");Save();
                double until=Time.realtimeSinceStartupAsDouble+2.5;
                while(Time.realtimeSinceStartupAsDouble<until)
                {
                    Canvas.ForceUpdateCanvases();
                    if(errors.Count>0)break;
                    yield return null;
                }
                Observe("AfterSuspendedRender");
                proof["errorsWhileSuspended"]=new JArray(errors);Save();
                Assert.That(errors,Is.Empty,"A real RankUpBinder under a suspended Home Canvas emitted an exception; inspect the original stack and Canvas samples.");
                homeCanvas.enabled=true;
                yield return null;Canvas.ForceUpdateCanvases();
                yield return new WaitForSecondsRealtime(.3f);Canvas.ForceUpdateCanvases();
                Observe("HomeRestored");proof["errors"]=new JArray(errors);Save();
                Assert.That(errors,Is.Empty,"Restoring Home must not resume a broken Rank render callback.");
                Assert.That(view.Background.texture is RenderTexture target&&target.IsCreated(),Is.True);
                proof["status"]="Passed";Save();

                void Observe(string point)
                {
                    var image=view.Background;var canvas=image.canvas;var root=canvas?canvas.rootCanvas:null;
                    samples.Add(new JObject{["point"]=point,["homeEnabled"]=homeCanvas.enabled,
                        ["imageEnabled"]=image.isActiveAndEnabled,["canvasPresent"]=!!canvas,
                        ["canvasEnabled"]=canvas&&canvas.enabled,["rootCanvasPresent"]=!!root,
                        ["rootCanvasEnabled"]=root&&root.enabled,["canvasName"]=canvas?canvas.name:null,
                        ["rootCanvasName"]=root?root.name:null,["renderTexturePresent"]=image.texture is RenderTexture});
                }
            }
            finally
            {
                proof["errors"]=new JArray(errors);Save();
                Application.logMessageReceived-=Log;LogAssert.ignoreFailingMessages=oldIgnore;
                panel?.Dispose();owner.Dispose();Object.Destroy(home);Object.Destroy(battle);
            }
            yield return null;
        }

        sealed class RankAssets:IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope scope) where T:Object
            {
                scope.Token.ThrowIfCancellationRequested();
                if(address!=RankUp.Address)throw new InvalidDataException("Unexpected test asset "+address);
                return Task.FromResult(global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<T>(
                    "Assets/Game/Modules/FoundationDemo/Res/Prefab/RankUp.prefab"));
            }
        }
    }
}
#endif
