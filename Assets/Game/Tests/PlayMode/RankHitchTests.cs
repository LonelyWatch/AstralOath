#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class RankHitchTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;

        [UnityTest,Timeout(30000)]
        public IEnumerator IntroCrossesTwoAndHalfSecondHitch()=>Check(2.5f);

        [UnityTest,Timeout(30000)]
        public IEnumerator IntroCrossesFiveSecondHitch()=>Check(5f);

        [UnityTest,Timeout(30000)]
        public IEnumerator IntroCrossesTwentySecondHitch()=>Check(20f);

        static IEnumerator Check(float delta)
        {
            string name="Delta"+Mathf.RoundToInt(delta*1000);
            string folder=Environment.GetEnvironmentVariable("ASTRAL_RANK_HITCH_QA");
            if(!string.IsNullOrWhiteSpace(folder))
            {
                Assert.That(Path.IsPathRooted(folder),Is.True);
                Directory.CreateDirectory(folder);
                Assert.That(File.Exists(Path.Combine(folder,name+".json")),Is.False,"Use a fresh evidence directory.");
            }
            var rows=new JArray();
            var proof=new JObject{["status"]="Running",["deltaSeconds"]=delta,["oldRankArt"]=true,
                ["mainThreadSleepUsed"]=false,["directActualStepAfterNormalFirstRender"]=true,["cases"]=rows};
            void Save(){if(!string.IsNullOrWhiteSpace(folder))File.WriteAllText(Path.Combine(folder,name+".json"),proof.ToString());}
            var type=typeof(RankUp).Assembly.GetType("AstralOath.Client.FoundationDemo.RankUpPlayback",true);
            var step=type.GetMethod("Step",Hidden);
            var art=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<RankUpArt>(
                "Assets/Game/Modules/FoundationDemo/Res/RankUp/RankUpArt.asset");
            Assert.That(art,Is.Not.Null);Assert.That(step,Is.Not.Null);
            foreach(int rank in new[]{2,70,150})
            {
                var root=new GameObject("RankHitchCanvas",typeof(RectTransform),typeof(Canvas));
                root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
                var image=new GameObject("RankHitchSurface",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
                image.transform.SetParent(root.transform,false);
                image.rectTransform.anchorMin=Vector2.zero;image.rectTransform.anchorMax=Vector2.one;
                image.rectTransform.offsetMin=image.rectTransform.offsetMax=Vector2.zero;
                image.enabled=false;
                var errors=new List<string>();var phases=new List<string>();string last="BeforeConstructor";
                var row=new JObject{["rank"]=rank,["status"]="Constructing",["phases"]=new JArray()};rows.Add(row);Save();
                void Trace(string phase){last=phase;phases.Add(phase);}
                void Log(string message,string stack,LogType kind)
                {if((kind==LogType.Exception||kind==LogType.Error||kind==LogType.Assert)&&errors.Count<20)errors.Add(message+"\n"+stack);}
                using var owner=new BindingScope(default);
                IDisposable playback=null;GameObject stage=null;
                bool oldIgnore=LogAssert.ignoreFailingMessages;
                Application.logMessageReceived+=Log;LogAssert.ignoreFailingMessages=true;
                try
                {
                    playback=(IDisposable)Activator.CreateInstance(type,Hidden,null,
                        new object[]{art,image,rank,owner,(Action<string>)Trace},null);
                    stage=(GameObject)type.GetField("stage",Hidden).GetValue(playback);
                    var emblem=(ISkeletonPlayer)type.GetField("emblem",Hidden).GetValue(playback);
                    var digits=(ISkeletonPlayer[])type.GetField("digits",Hidden).GetValue(playback);
                    image.enabled=true;Canvas.ForceUpdateCanvases();
                    Assert.That(image.texture is RenderTexture initial&&initial.IsCreated(),Is.True,"The normal Canvas render must create the real first frame before any injected hitch.");
                    Assert.That(emblem.CurrentAnimation,Is.EqualTo("intro"));
                    Assert.That(emblem.Time,Is.LessThan(emblem.Duration),"This test must inject the hitch before intro finishes.");
                    row["beforeHitch"]=Actors();row["firstFramePhase"]=last;Save();
                    // Execute the real Step on the Unity thread, with no clamp,
                    // no sleeping and no product clock or actor mutation.
                    Advance(delta,"CrossIntro");
                    row["afterHitch"]=Actors();
                    Assert.That(emblem.CurrentAnimation,Is.EqualTo("loop"));
                    Advance(.016f,"TickAfterHitch");
                    row["afterNextTick"]=Actors();
                    Assert.That(errors,Is.Empty,"The actual Step emitted an error; inspect its original stack and phase.");
                    Assert.That(phases,Does.Contain("step.emblem.tickLoop"));
                    foreach(int index in Enumerable.Range(0,digits.Length))Assert.That(phases,Does.Contain("step.digit."+index));
                    Assert.That(phases,Does.Contain("step.particle.0"));Assert.That(phases,Does.Contain("step.particle.1"));
                    yield return null;Canvas.ForceUpdateCanvases();
                    yield return null;Canvas.ForceUpdateCanvases();
                    Assert.That(errors,Is.Empty,"Rendering after a long Step emitted an error.");
                    var target=image.texture as RenderTexture;
                    Assert.That(target&&target.IsCreated(),Is.True);
                    int bright=Capture(target,name+"Rank"+rank,folder);
                    row["width"]=target.width;row["height"]=target.height;row["brightUpperPixels"]=bright;
                    Assert.That(bright,Is.GreaterThan(Mathf.Max(20,target.width*target.height/5000)),"The long hitch must leave the real emblem and digits visibly rendered.");
                    row["status"]="Passed";Save();

                    void Advance(float amount,string point)
                    {
                        row["status"]=point;row["requestedStep"]=amount;Save();
                        try{step.Invoke(playback,new object[]{amount});}
                        catch(TargetInvocationException error)when(error.InnerException!=null)
                        {
                            row["status"]="Failed";row["failurePhase"]=last;row["error"]=error.InnerException.ToString();Save();
                            ExceptionDispatchInfo.Capture(error.InnerException).Throw();throw;
                        }
                    }
                    JObject Actors()=>new JObject{["emblemAnimation"]=emblem.CurrentAnimation,["emblemTime"]=emblem.Time,
                        ["emblemDuration"]=emblem.Duration,["digitTimes"]=new JArray(digits.Select(digit=>digit.Time)),
                        ["liveMeshes"]=stage.GetComponentsInChildren<MeshFilter>(true).Count(mesh=>mesh.sharedMesh&&mesh.sharedMesh.vertexCount>0),["phase"]=last};
                }
                finally
                {
                    row["lastPhase"]=last;row["phases"]=new JArray(phases);row["errors"]=new JArray(errors);Save();
                    owner.Dispose();playback?.Dispose();
                    Application.logMessageReceived-=Log;LogAssert.ignoreFailingMessages=oldIgnore;
                    Object.Destroy(root);
                }
                yield return null;
                Assert.That(!stage,Is.True,"Closing the fixture scope must release every hitch-tested actor.");
            }
            proof["status"]="Passed";Save();
        }

        static int Capture(RenderTexture target,string name,string folder)
        {
            var previous=RenderTexture.active;var image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=target;image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();
                if(!string.IsNullOrWhiteSpace(folder))File.WriteAllBytes(Path.Combine(folder,name+".png"),image.EncodeToPNG());
                int bright=0;var pixels=image.GetPixels32();
                for(int y=target.height/2;y<target.height;y++)for(int x=target.width/4;x<target.width*3/4;x++)
                {var pixel=pixels[y*target.width+x];if(pixel.r>180&&pixel.g>180&&pixel.b>180)bright++;}
                return bright;
            }
            finally{RenderTexture.active=previous;Object.Destroy(image);}
        }
    }
}
#endif
