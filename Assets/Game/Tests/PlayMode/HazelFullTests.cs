using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;
namespace AstralOath.Tests
{
    // Full unchanged 61-primitive original CFX, not a claim of complete skill/film parity.
    public sealed class HazelFullTests
    {
        const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
        const string Source="effect/magicbook_fire_c_skill03_fighting.cfx";
        [UnityTest] public IEnumerator FullOriginalCfxProducesBoundCrowdAndDiagnosticFrames()
        {
            var rows=JObject.Parse(File.ReadAllText("Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json"))["entries"].OfType<JObject>().ToArray();
            JObject Entry(string source,string kind)=>rows.Single(r=>(string)r["source"]==source&&(string)r["type"]==kind);
            T Load<T>(string address)where T:Object=>AssetDatabase.LoadAssetAtPath<T>((string)rows.Single(r=>(string)r["address"]==address)["path"]);
            JObject Read(JObject e)=>JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>((string)e["path"]).text);
            var original=Read(Entry(Source,"effect"));
            Assert.That(original["primitive"],Has.Count.EqualTo(61));
            Assert.That(original["primitive"].Count(p=>p["attach"]!=null),Is.EqualTo(50));
            var actorType=Type.GetType("AstralOath.Client.BattleScene.BattlePreviewActor, AstralOath.Client.BattleScene",true);
            var runtime=actorType.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentation",true);
            var assetType=actorType.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentationAsset",true);
            var assets=new Dictionary<string,object>(StringComparer.Ordinal);
            void Add(JObject row)
            {
                string source=(string)row["source"];if(assets.ContainsKey(source))return;
                var item=Activator.CreateInstance(assetType);
                void Set(string name,object value)=>assetType.GetField(name).SetValue(item,value);
                Set("source",source);
                string kind=(string)row["type"];
                if(kind=="skeleton")
                {
                    var d=Read(row);Set("document",Load<TextAsset>((string)d["jsonAddress"]));
                    string atlas=(string)d["atlasAddress"];if(!string.IsNullOrEmpty(atlas))Set("atlas",Load<TextAsset>(atlas));
                    var pages=d["pages"].OfType<JObject>().ToArray();Set("pageNames",pages.Select(p=>(string)p["name"]).ToArray());
                    Set("pages",pages.Select(p=>Load<Texture2D>((string)p["address"])).ToArray());
                    Set("scale",(float)d["scale"]);Set("premultipliedAlpha",(bool)d["premultipliedAlpha"]);
                }
                else if(kind=="texture")Set("texture",AssetDatabase.LoadAssetAtPath<Texture2D>((string)row["path"]));
                else Set("document",AssetDatabase.LoadAssetAtPath<TextAsset>((string)row["path"]));
                assets.Add(source,item);
                if(kind=="particle")foreach(string address in row["dependencies"].Values<string>())Add(rows.Single(r=>(string)r["address"]==address));
            }
            Add(Entry(Source,"effect"));
            foreach(var p in original["primitive"].OfType<JObject>())
                Add(Entry("effect/"+p["source"]+((string)p["format"]=="spine"?".scsp":".particle"),(string)p["format"]=="spine"?"skeleton":"particle"));
            var array=Array.CreateInstance(assetType,assets.Count);int i=0;foreach(var a in assets.Values)array.SetValue(a,i++);
            var world=new GameObject(NodeLabel.Format("Full original Hazel CFX"));world.SetActive(false);
            IDisposable stage=null;
            var requested=Environment.GetEnvironmentVariable("ASTRAL_HAZEL_FULL_CFX_DIR");var output=string.IsNullOrEmpty(requested)?Path.GetFullPath(".artifacts/TestCaptures/HazelFullTests"):requested;Assert.That(Path.IsPathRooted(output),Is.True);Directory.CreateDirectory(output);
            try
            {
                var camRoot=new GameObject("Diagnostic camera");camRoot.transform.SetParent(world.transform,false);var camera=camRoot.AddComponent<Camera>();camera.orthographic=true;camera.orthographicSize=3.6f;camera.aspect=16f/9f;
                camera.transform.position=Vector3.back*10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.08f,.08f,.08f);camera.enabled=false;
                var actorRoot=new GameObject("CFX source anchor");actorRoot.transform.SetParent(world.transform,false);var actor=actorRoot.AddComponent(actorType);
                stage=(IDisposable)Activator.CreateInstance(runtime,world.transform,Array.Empty<TextAsset>(),array,camera,null,null);
                runtime.GetField("caster",Private).SetValue(stage,actor);
                world.SetActive(true);
                runtime.GetMethod("Cfx",Private).Invoke(stage,new object[]{Source,actor,Array.CreateInstance(actorType,0),null,1f,Vector2.zero,false,Vector2.zero,null,false,false,false,null,"full61"});
                var frames=new JArray();float previous=0;
                foreach(float at in new[]{0f,.4f,.666f,.9f,1.5f,2.49f,2.7f})
                {
                    runtime.GetMethod("Tick").Invoke(stage,new object[]{at-previous});previous=at;
                    int bindings=world.GetComponentsInChildren<Transform>(true).Count(t=>t.name==NodeLabel.Format("SkeletonBoneFrame"));
                    if(at==.4f||at==1.5f)Assert.That(bindings,Is.GreaterThanOrEqualTo(20),"Full original crowd must retain separate parent-bone instances.");
                    frames.Add(new JObject{["seconds"]=at,["boneBindings"]=bindings,["meshRenderers"]=world.GetComponentsInChildren<MeshRenderer>(true).Length});
                    int pixels=Capture(camera,Path.Combine(output,"Cfx"+Mathf.RoundToInt(at*1000).ToString("D4")+".png"));
                    ((JObject)frames.Last)["nonBackgroundPixels"]=pixels;
                    if(at==.4f||at==1.5f)Assert.That(pixels,Is.GreaterThan(1000),"A mesh/attach count cannot pass a blank or fully off-camera rendered frame.");
                    yield return null;
                }
                var diagnostics=((IEnumerable)runtime.GetProperty("EditorDiagnostics",Private).GetValue(stage)).Cast<string>().ToArray();
                File.WriteAllText(Path.Combine(output,"Frames.json"),frames.ToString());File.WriteAllLines(Path.Combine(output,"Diagnostics.txt"),diagnostics);
                Assert.That(diagnostics.Where(d=>d.Contains("attach")||d.Contains("Missing skill")||d.Contains("Unknown CFX animation")||d.Contains("Unresolved CFX animation")),Is.Empty,
                    "Exact original full CFX must not lose its attachment/rig/clip closure.");
            }
            finally {stage?.Dispose();if(world)Object.Destroy(world);}
            yield return null;
        }
        static int Capture(Camera camera,string file)
        {
            var target=new RenderTexture(1280,720,24,RenderTextureFormat.ARGB32);var previous=RenderTexture.active;var before=camera.targetTexture;
            var image=new Texture2D(1280,720,TextureFormat.RGBA32,false);
            try{camera.targetTexture=target;camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,1280,720),0,0);image.Apply();File.WriteAllBytes(file,image.EncodeToPNG());var pixels=image.GetPixels32();var background=pixels[0];return pixels.Count(p=>Mathf.Abs(p.r-background.r)>16||Mathf.Abs(p.g-background.g)>16||Mathf.Abs(p.b-background.b)>16);}
            finally{camera.targetTexture=before;RenderTexture.active=previous;Object.Destroy(image);target.Release();Object.Destroy(target);}
        }
    }
}