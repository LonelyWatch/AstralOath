#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class RankBundleTests
    {
        [UnityTest,Timeout(90000)]
        public IEnumerator LiveRankActorsSurviveActualBundleCleanupAndCanReopen()
        {
            string packageRoot=Environment.GetEnvironmentVariable("ASTRAL_RANK_BUNDLE_QA");
            if(string.IsNullOrWhiteSpace(packageRoot))Assert.Ignore("Requires an actual Foundation offline package; AssetDatabase does not verify dependency leases.");
            Assert.That(Path.IsPathRooted(packageRoot),Is.True);
            var sdk=Type.GetType("YooAsset.YooAssets, YooAsset",true);
            Assert.That((bool)sdk.GetProperty("Initialized").GetValue(null),Is.False,"Use an isolated PlayMode process, never take over another runtime.");
            Assert.That(AssetBundle.GetAllLoadedAssetBundles().Any(),Is.False);
            using var service=new YooAssetService();
            using var lifetime=new BindingScope(default);
            var initialize=service.InitializeAsync(lifetime.Token,packageRoot);
            while(!initialize.IsCompleted)yield return null;
            initialize.GetAwaiter().GetResult();
            var root=new GameObject("RankBundleCanvas",typeof(RectTransform),typeof(Canvas));
            root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var views=new UIViewRegistry();views.Register<RankUp>();
            var type=typeof(RankUp).Assembly.GetType("AstralOath.Client.FoundationDemo.RankUpPlayback",true);
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var observations=new JArray();
            try
            {
                foreach(int rank in new[]{2,150})
                {
                    using var owner=new BindingScope(lifetime.Token);
                    var create=views.CreateAsync<RankUp>(service,root.transform,owner);
                    while(!create.IsCompleted)yield return null;
                    var view=create.GetAwaiter().GetResult();
                    var load=service.LoadAsync<RankUpArt>(RankUpArt.Address,owner);
                    while(!load.IsCompleted)yield return null;
                    var art=load.GetAwaiter().GetResult();
                    using var playback=(IDisposable)Activator.CreateInstance(type,flags,null,new object[]{art,view.Background,rank,owner},null);
                    view.OpenScoped(new UIPanelBase.Panels(owner.Token),owner);
                    var stage=(GameObject)type.GetField("stage",flags).GetValue(playback);
                    var emblem=(ISkeletonPlayer)type.GetField("emblem",flags).GetValue(playback);
                    var digits=(ISkeletonPlayer[])type.GetField("digits",flags).GetValue(playback);
                    var clean=service.CleanupAsync();
                    while(!clean.IsCompleted)yield return null;
                    clean.GetAwaiter().GetResult();
                    float until=Time.realtimeSinceStartup+3;
                    while(Time.realtimeSinceStartup<until)yield return null;
                    Canvas.ForceUpdateCanvases();
                    Assert.That(art&&art.emblemRig&&art.emblemAtlas&&art.emblemPage&&art.digitRig&&art.digitAtlas&&art.digitPage&&art.particlePage&&art.backdrop&&art.shade,Is.True,"A live RankUpArt scope owns every borrowed dependency across unused-bundle cleanup.");
                    Assert.That(emblem.CurrentAnimation,Is.EqualTo("loop"));
                    Assert.That(digits.Length,Is.EqualTo(rank.ToString().Length));
                    Assert.That(stage.GetComponentsInChildren<MeshFilter>().Count(mesh=>mesh.sharedMesh&&mesh.sharedMesh.vertexCount>0),Is.GreaterThanOrEqualTo(1+digits.Length));
                    var target=view.Background.texture as RenderTexture;
                    Assert.That(target&&target.IsCreated(),Is.True);
                    int bright=Bright(target);
                    Assert.That(bright,Is.GreaterThan(Mathf.Max(20,target.width*target.height/5000)),"Actual bundle-backed badge must keep rendering after cleanup.");
                    observations.Add(new JObject{["rank"]=rank,["width"]=target.width,["height"]=target.height,["brightUpperPixels"]=bright,["animation"]=emblem.CurrentAnimation});
                    owner.Dispose();yield return null;
                    Assert.That(!stage,Is.True,"Closing the scope must destroy the complete playback stage.");
                    clean=service.CleanupAsync();
                    while(!clean.IsCompleted)yield return null;
                    clean.GetAwaiter().GetResult();
                }
                string output=Environment.GetEnvironmentVariable("ASTRAL_RANK_BUNDLE_RECEIPT");
                if(!string.IsNullOrWhiteSpace(output))
                {
                    Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(File.Exists(output),Is.False);
                    Directory.CreateDirectory(Path.GetDirectoryName(output));
                    File.WriteAllText(output,new JObject{["status"]="Passed",["mode"]="ActualOfflineBundlesInEditor",["packageRoot"]=Path.GetFullPath(packageRoot),["accountRequests"]=0,["audioAuditioned"]=false,["cases"]=observations}.ToString());
                }
            }
            finally{Object.Destroy(root);}
        }

        private static int Bright(RenderTexture target)
        {
            var previous=RenderTexture.active;
            var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=target;pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0);pixels.Apply();
                int count=0;var values=pixels.GetPixels32();
                for(int y=target.height/2;y<target.height;y++)for(int x=target.width/4;x<target.width*3/4;x++)
                {var value=values[y*target.width+x];if(value.r>180&&value.g>180&&value.b>180)count++;}
                return count;
            }
            finally{RenderTexture.active=previous;Object.Destroy(pixels);}
        }
    }
}
#endif
