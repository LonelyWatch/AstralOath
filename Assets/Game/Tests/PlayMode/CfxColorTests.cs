#if UNITY_EDITOR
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
namespace AstralOath.Client.Tests
{
    // Actual Cfx parsing/scheduling with original parent+child and valid attach.
    // Same source/clip/tick on both sides; only color or Color actions differ.
    public sealed class CfxColorTests
    {
        const string Source="effect/magicbook_fire_c_skill03_fighting.cfx";
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Type Actor=Type.GetType("AstralOath.Client.BattleScene.BattlePreviewActor, AstralOath.Client.BattleScene",true);
        static readonly Type Runtime=Actor.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentation",true);
        static readonly Type Asset=Actor.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentationAsset",true);
        JObject[] rows;
        string output;
        [SetUp] public void Inputs()
        {
            Assert.That(SystemInfo.graphicsDeviceType,Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null));
            rows=JObject.Parse(File.ReadAllText("Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json"))["entries"].OfType<JObject>().ToArray();
            string requested=Environment.GetEnvironmentVariable("ASTRAL_CFX_COLOR_DIR");
            output=string.IsNullOrEmpty(requested)?Path.GetFullPath(".artifacts/TestCaptures/CfxColorTests"):requested;
            Assert.That(Path.IsPathRooted(output),Is.True);Directory.CreateDirectory(output);
        }
        [UnityTest] public IEnumerator OriginalStaticColorChangesActualSpinePixels()
        {
            var original=Original();var part=(JObject)original["primitive"][2].DeepClone();
            Assert.That((string)part["ani"],Is.EqualTo("fighting"));Assert.That((string)part["color"],Is.EqualTo("128,102,0"));
            var control=(JObject)part.DeepClone();control.Remove("color");
            var plain=Render(control,.05f,"StaticPlain");var colored=Render(part,.05f,"StaticOriginal");
            int changed=Difference(plain,colored);
            File.WriteAllText(Path.Combine(output,"StaticReceipt.json"),new JObject{["source"]=Source,["originalSourceSha256"]=Entry(Source,"effect")["sourceSha256"],
                ["primitive"]=part,["sampleLocalSeconds"]=.05f,["changedPixels"]=changed,["scope"]="Actual Cfx/ReadPrimitive pipeline with original parent+child and valid attach. Source child delay included; full STG/layout not under test",["gammaModelAssumed"]=false}.ToString());
            Assert.That(changed,Is.GreaterThan(250),"Original CFX color must affect real rendered pixels. A retained JSON field or visible un-tinted sprite is not color playback.");
            yield return null;
        }
        [UnityTest] public IEnumerator OriginalColorActionChangesPixelsOnlyAfterItsOwnDelay()
        {
            var original=Original();var part=(JObject)original["primitive"][45].DeepClone();
            Assert.That((string)part["source"],Is.EqualTo("magicbook_fire_c_male2"));
            var action=part["actions"].OfType<JObject>().Single(a=>(string)a["action"]=="Color");
            Assert.That((string)action["delay"],Is.EqualTo("666"));Assert.That((string)action["interval"],Is.EqualTo("0"));
            var control=(JObject)part.DeepClone();control["actions"]=new JArray(control["actions"].OfType<JObject>().Where(a=>(string)a["action"]!="Color").Select(a=>a.DeepClone()));
            // Controls have the same animation and local tick on both sides of666ms.
            // Character motion, pose changes or the parent movement cannot fake tint.
            int before=Difference(Render(control,.64f,"ActionPlainBefore"),Render(part,.64f,"ActionOriginalBefore"));
            int after=Difference(Render(control,.68f,"ActionPlainAfter"),Render(part,.68f,"ActionOriginalAfter"));
            File.WriteAllText(Path.Combine(output,"ActionReceipt.json"),new JObject{["source"]=Source,["originalSourceSha256"]=Entry(Source,"effect")["sourceSha256"],
                ["primitive"]=part,["beforeLocalSeconds"]=.64f,["afterLocalSeconds"]=.68f,["beforeDifference"]=before,["afterDifference"]=after,["gammaModelAssumed"]=false,
                ["scope"]="Original Color action versus same-tick same-clip action-removed controls; not a complete skill visual assertion"}.ToString());
            Assert.That(before,Is.LessThanOrEqualTo(4),"The authored666ms action cannot tint earlier.");
            Assert.That(after,Is.GreaterThan(250),"The original instantaneous Color action must affect the live idle primitive after666ms and before its701ms lifetime ends.");
            yield return null;
        }
        JObject Original()
        {var j=JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>((string)Entry(Source,"effect")["path"]).text);Assert.That(j["primitive"],Has.Count.EqualTo(61));return j;}
        JObject Entry(string source,string kind)=>rows.Single(r=>(string)r["source"]==source&&(string)r["type"]==kind);
        T Load<T>(string address)where T:Object=>AssetDatabase.LoadAssetAtPath<T>((string)rows.Single(r=>(string)r["address"]==address)["path"]);
        Color32[] Render(JObject part,float seconds,string name)
        {
            var original=Original();string attach=(string)part["attach"];
            Assert.That(attach,Is.Not.Null.And.Not.Empty);
            string parentName=attach.Substring(0,attach.LastIndexOf('/'));
            var parent=(JObject)original["primitive"].OfType<JObject>().Single(p=>(string)p["source"]==parentName).DeepClone();
            var subset=(JObject)original.DeepClone();subset["primitive"]=new JArray(parent,part.DeepClone());
            var effectDocument=new TextAsset(subset.ToString());
            var assets=Array.CreateInstance(Asset,3);int assetIndex=0;
            foreach(var primitive in new[]{parent,part})
            {
                var entry=Entry("effect/"+primitive["source"]+".scsp","skeleton");
                var d=JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>((string)entry["path"]).text);var item=Activator.CreateInstance(Asset);
                void Set(string key,object value)=>Asset.GetField(key).SetValue(item,value);
                Set("source",(string)entry["source"]);Set("document",Load<TextAsset>((string)d["jsonAddress"]));
                string atlas=(string)d["atlasAddress"];if(!string.IsNullOrEmpty(atlas))Set("atlas",Load<TextAsset>(atlas));
                Set("scale",(float)d["scale"]);Set("premultipliedAlpha",(bool)d["premultipliedAlpha"]);
                var pages=d["pages"].OfType<JObject>().ToArray();Set("pageNames",pages.Select(p=>(string)p["name"]).ToArray());Set("pages",pages.Select(p=>Load<Texture2D>((string)p["address"])).ToArray());
                assets.SetValue(item,assetIndex++);
            }
            var cfxAsset=Activator.CreateInstance(Asset);Asset.GetField("source").SetValue(cfxAsset,Source);Asset.GetField("document").SetValue(cfxAsset,effectDocument);assets.SetValue(cfxAsset,assetIndex);
            var world=new GameObject(NodeLabel.Format("Original CFX color probe"));world.SetActive(false);IDisposable stage=null;
            try
            {
                var cameraRoot=new GameObject("ColorProbeCamera");cameraRoot.transform.SetParent(world.transform,false);var camera=cameraRoot.AddComponent<Camera>();
                camera.enabled=false;camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.cullingMask=1<<30;
                var casterRoot=new GameObject("ColorProbeAnchor");casterRoot.transform.SetParent(world.transform,false);var caster=casterRoot.AddComponent(Actor);
                stage=(IDisposable)Activator.CreateInstance(Runtime,world.transform,Array.Empty<TextAsset>(),assets,camera,null,null);
                Runtime.GetField("caster",Members).SetValue(stage,caster);world.SetActive(true);
                Runtime.GetMethod("Cfx",Members).Invoke(stage,new object[]{Source,caster,Array.CreateInstance(Actor,0),(int?)1,1f,Vector2.zero,false,Vector2.zero,null,false,false,false,null,"color-native"});
                float sourceDelay=float.TryParse((string)part["delay"],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float delay)?delay/1000f:0f;
                Runtime.GetMethod("Tick").Invoke(stage,new object[]{sourceDelay+seconds});
                var diagnostics=((IEnumerable)Runtime.GetProperty("EditorDiagnostics",Members).GetValue(stage)).Cast<string>().ToArray();
                Assert.That(diagnostics.Where(d=>d.IndexOf("attach",StringComparison.OrdinalIgnoreCase)>=0||d.Contains("Missing skill")||d.Contains("Unknown CFX animation")||d.Contains("Unresolved CFX animation")),Is.Empty,"The original parent+child closure must resolve before color is asserted.");
                var renderer=world.GetComponentsInChildren<MeshRenderer>(true).Single(r=>r.name==NodeLabel.Format((string)part["source"]));
                Assert.That(renderer.enabled&&renderer.gameObject.activeInHierarchy&&!renderer.forceRenderingOff,Is.True);
                Assert.That(renderer.GetComponent<MeshFilter>().sharedMesh.vertexCount,Is.GreaterThan(0));
                var bounds=renderer.bounds;camera.transform.position=new Vector3(bounds.center.x,bounds.center.y,bounds.center.z-10);
                camera.orthographicSize=Mathf.Max(bounds.extents.x,bounds.extents.y)*1.2f;camera.aspect=1;
                foreach(var t in world.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
                var pixels=Capture(camera,Path.Combine(output,name+".png"));var background=pixels[0];
                int visible=pixels.Count(p=>Mathf.Abs(p.r-background.r)>3||Mathf.Abs(p.g-background.g)>3||Mathf.Abs(p.b-background.b)>3);
                Assert.That(visible,Is.GreaterThan(250),name+" must have actual non-background body pixels before any tint assertion");return pixels;
            }
            finally{stage?.Dispose();world.SetActive(false);Object.Destroy(world);Object.Destroy(effectDocument);}
        }
        static int Difference(Color32[] a,Color32[] b)
        {Assert.That(a.Length,Is.EqualTo(b.Length));int changed=0;for(int i=0;i<a.Length;i++)if(Mathf.Abs(a[i].r-b[i].r)>3||Mathf.Abs(a[i].g-b[i].g)>3||Mathf.Abs(a[i].b-b[i].b)>3)changed++;return changed;}
        static Color32[] Capture(Camera camera,string path)
        {
            var target=new RenderTexture(512,512,24,RenderTextureFormat.ARGB32);var image=new Texture2D(512,512,TextureFormat.RGBA32,false);var before=RenderTexture.active;
            try{Assert.That(target.Create(),Is.True);camera.targetTexture=target;camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,512,512),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());return image.GetPixels32();}
            finally{camera.targetTexture=null;RenderTexture.active=before;target.Release();Object.Destroy(target);Object.Destroy(image);}
        }
    }
}
#endif