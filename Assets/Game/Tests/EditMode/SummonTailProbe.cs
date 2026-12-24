#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SummonTailProbe
    {
        const string Page="Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab";
        sealed class Entry{internal string Id,Role,Path;internal int[] Address,OwnerAddress;internal RectTransform Source;}
        [Test]
        public void All44SavedTailAxesAreStandard()
        {
            var scope=JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_SUMMON_TAIL_SCOPE")));var root=AssetDatabase.LoadAssetAtPath<GameObject>(Page);string guid=AssetDatabase.AssetPathToGUID(Page);
            var by=root.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());
            foreach(var x in scope["candidates"]){string id=(string)x["id"];Assert.That(by.TryGetValue(guid+":"+id,out var found),Is.True);Assert.That(found.Length,Is.EqualTo(1));var r=found[0];Assert.That(Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y),Is.True,id);}
        }
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        [Test]
        public void Measure44ResponsiveAndNativeDrivenRegionsAtFourViewports()
        {
            string scopePath=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_TAIL_SCOPE"),output=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_TAIL_PROBE");
            Assert.That(scopePath,Is.Not.Null.And.Not.Empty);Assert.That(output,Is.Not.Null.And.Not.Empty);Assert.That(Path.IsPathRooted(output),Is.True);
            Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=JObject.Parse(File.ReadAllText(scopePath));var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);string guid=AssetDatabase.AssetPathToGUID(Page);
            var all=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());var entries=new List<Entry>();
            string baselinePath=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_TAIL_BEFORE");var baseline=string.IsNullOrEmpty(baselinePath)?null:JObject.Parse(File.ReadAllText(baselinePath));
            var oldParents=baseline==null?null:((JArray)baseline["savedSources"]).ToDictionary(x=>(string)x["id"],x=>(string)x["parent"]);
            foreach(var c in scope["candidates"]){string id=(string)c["id"];Assert.That(all.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1));
                var owner=(RectTransform)found[0].parent;
                if(oldParents!=null){Assert.That(all.TryGetValue(oldParents[id],out var prior),Is.True,"Original owner UID remains");Assert.That(prior.Length,Is.EqualTo(1));owner=prior[0];Assert.That(found[0].IsChildOf(owner),Is.True,"Original parent remains an ancestor");}
                entries.Add(new Entry{Id=id,Role=(string)c["role"],Path=(string)c["path"],Address=Address(source.transform,found[0]),OwnerAddress=Address(source.transform,owner),Source=found[0]});}
            Assert.That(entries.Count,Is.EqualTo(44));Assert.That(entries.Count(e=>e.Role=="Responsive"),Is.EqualTo(28));
            var pins=new JObject{[Page]=Hash(Page),[Page+".meta"]=Hash(Page+".meta"),[scopePath]=Hash(scopePath)};var rows=new JArray();
            foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
            foreach(bool up in new[]{false,true})
            {
                float scale=viewport.y/1080f;var surface=new GameObject("SummonTail",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();
                var canvas=surface.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.enabled=false;surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);surface.gameObject.SetActive(false);
                var binding=new BindingScope(CancellationToken.None);var art=ScriptableObject.CreateInstance<HomeHeroArt>();GameObject instance=null;
                try
                {
                    instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);foreach(var behaviour in instance.GetComponentsInChildren<Behaviour>(true))
                        if(behaviour is RawImage||behaviour is AudioSource||behaviour is Animator||behaviour is Animation||(behaviour.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)behaviour.enabled=false;
                    foreach(var system in instance.GetComponentsInChildren<ParticleSystem>(true)){var main=system.main;main.playOnAwake=false;}
                    foreach(var e in entries)Activate(At(instance.transform,e.Address),surface);
                    var viewType=Type.GetType("AstralOath.Client.Summon.SummonWindow, AstralOath.Client.Summon",true);var view=Activator.CreateInstance(viewType);
                    Invoke(typeof(UIBaseView),view,"Attach",instance);Invoke(viewType,view,"BindCardLayout",binding);
                    var binderType=Type.GetType("AstralOath.Client.Summon.SummonWindowBinder, AstralOath.Client.Summon",true);
                    var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(binding);
                    var binder=Activator.CreateInstance(binderType,new object[]{view,null,art,imageArt,null,null,null,new SummonDataProbe.Labels(),null,null});
                    var map=instance.GetComponent<BindingMap>();
                    var backdrop=map.Require<RawImage>("featuredBackdropImage");
                    SummonDataProbe.Set(binder,"images",new HeroArtImages(imageArt,binding));
                    SummonDataProbe.Set(binder,"covenantPosition",((RectTransform)map.Require<GameButton>("covenant").transform).anchoredPosition);
                    SummonDataProbe.Set(binder,"iseriaBanner",map.Require<Image>("iseriaPoster").sprite);
                    SummonDataProbe.Set(binder,"iseriaBackdrop",backdrop.texture);
                    SummonDataProbe.Set(binder,"iseriaBackdropUv",backdrop.uvRect);
                    SummonDataProbe.Set(binder,"state",SummonDataProbe.Dto("SummonState",new JObject{["banners"]=new JArray(
                        new JObject{["id"]="iseria",["featuredHero"]="c1024"},new JObject{["id"]="covenant"})}));
                    SummonDataProbe.Set(binder,"bannerId",up?"iseria":"covenant");
                    Invoke(binderType,binder,"RenderBannerTabs",!up);
                    map.Require<GameText>("revealQuote").text=up?string.Concat(Enumerable.Repeat("用于核对字形与自动字号的长段台词。",12)):"用于核对字形的短台词。";
                    map.Require<GameText>("revealSpeaker").text="拉斯";map.Require<GameText>("skipLabel").text="跳过";map.Require<GameText>("status").text="召唤状态说明";
                    surface.gameObject.SetActive(true);LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();
                    foreach(var e in entries)
                    {
                        var rect=(RectTransform)At(instance.transform,e.Address);var parent=(RectTransform)rect.parent;Assert.That(Reference(PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect)),Is.EqualTo(guid+":"+e.Id));
                        Assert.That(rect.rect.width,Is.GreaterThan(0),e.Id);Assert.That(rect.rect.height,Is.GreaterThan(0),e.Id);Assert.That(parent.rect.width,Is.GreaterThan(0),e.Id);Assert.That(parent.rect.height,Is.GreaterThan(0),e.Id);
                        var drivers=new JArray();for(var node=(Transform)rect;node!=instance.transform;node=node.parent)
                        {
                            var fitter=node.GetComponent<AspectRatioFitter>();var group=node.GetComponent<LayoutGroup>();var text=node.GetComponent<GameText>();
                            if(fitter||group||text&&text.enableAutoSizing)drivers.Add(new JObject{["path"]=Relative(instance.transform,node),["fitter"]=fitter?fitter.aspectMode.ToString():null,["aspect"]=fitter?fitter.aspectRatio:0,
                                ["layout"]=group?group.GetType().Name:null,["autoSize"]=text&&text.enableAutoSizing});
                        }
                        var glyphs=Glyphs(rect,viewport);
                        rows.Add(new JObject{["id"]=e.Id,["role"]=e.Role,["path"]=e.Path,["state"]=up?"Featured":"Covenant",["width"]=viewport.x,["height"]=viewport.y,
                            ["rect"]=Measure(rect,surface,viewport),["parent"]=Measure(parent,surface,viewport),["owner"]=Measure((RectTransform)At(instance.transform,e.OwnerAddress),surface,viewport),["actualAnchors"]=Saved(rect),["appearance"]=Appearance(rect),
                            ["nativeDriver"]=rect.drivenByObject?rect.drivenByObject.GetType().FullName:null,["ancestorDrivers"]=drivers,["glyphs"]=glyphs});
                    }
                }
                finally{binding.Dispose();if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(art);Object.DestroyImmediate(surface.gameObject);}
            }
            Assert.That(rows.Count,Is.EqualTo(352));foreach(var p in pins.Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value));
            Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"Geometry.json"),new JObject{["status"]="Measured44ResponsiveNativeRegions",["sourceHashes"]=pins,["rows"]=rows,
                ["savedSources"]=new JArray(entries.Select(e=>new JObject{["id"]=e.Id,["role"]=e.Role,["path"]=e.Path,["parent"]=Reference(e.Source.parent),["rect"]=Saved(e.Source),["appearance"]=Appearance(e.Source)})),
                ["scope"]="Actual View.Attach/BindCardLayout and normal Binder.RenderBannerTabs, four positive height-match surfaces, disabled WorldSpace canvas/media, no services/Open/render/audio. ASRF/layout/autoSize ownership and actual drivenByObject are observations, not blanket compliance exceptions. Responsive widths remain measured; no detached-zero-parent inference."}.ToString());
            if(baseline!=null)
            {
                var delta=Compare(baseline,JObject.Parse(File.ReadAllText(Path.Combine(output,"Geometry.json"))));delta["beforeFileSHA"]=Hash(baselinePath);
                File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());
            }
        }
        static JObject Compare(JObject before,JObject after)
        {
            int axes=0,glyphs=0;float maximum=0;
            void Exact(JToken a,JToken b,string path)
            {
                Assert.That(a==null,Is.EqualTo(b==null),path);if(a==null)return;
                if(a.Type==JTokenType.Float||a.Type==JTokenType.Integer){Assert.That(b.Type==JTokenType.Float||b.Type==JTokenType.Integer,Is.True);Assert.That(b.Value<float>(),Is.EqualTo(a.Value<float>()),path);return;}
                if(a is JObject o){Assert.That(b,Is.TypeOf<JObject>(),path);Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(o.Properties().Select(p=>p.Name)));foreach(var p in o.Properties())Exact(p.Value,b[p.Name],path+"/"+p.Name);return;}
                if(a is JArray array){Assert.That(b.Count(),Is.EqualTo(array.Count),path);for(int i=0;i<array.Count;i++)Exact(array[i],b[i],path+"/"+i);return;}
                Assert.That(JToken.DeepEquals(a,b),Is.True,path);
            }
            void Vector(JToken a,JToken b,string path){Assert.That(a.Count(),Is.EqualTo(b.Count()));var v=new Vector3();for(int i=0;i<a.Count();i++){v[i]=b[i].Value<float>()-a[i].Value<float>();axes++;}maximum=Mathf.Max(maximum,v.magnitude);Assert.That(v.magnitude,Is.LessThanOrEqualTo(.003f),path);}
            void Box(JToken a,JToken b,string path){Vector(a["size"],b["size"],path+"/size");Exact(a["scale"],b["scale"],path+"/scale");foreach(string k in new[]{"physicalCanvasCorners","relativeCorners"})for(int i=0;i<4;i++)Vector(a[k][i],b[k][i],path+"/"+k+"/"+i);}
            string Key(JToken r)=>r["id"]+":"+r["state"]+":"+r["width"]+":"+r["height"];
            var prior=((JArray)before["rows"]).ToDictionary(Key);var current=((JArray)after["rows"]).ToDictionary(Key);Assert.That(current.Keys,Is.EquivalentTo(prior.Keys));Assert.That(current.Count,Is.EqualTo(352));
            foreach(var pair in prior)
            {
                var a=pair.Value;var b=current[pair.Key];Box(a["rect"],b["rect"],pair.Key);Box(a["owner"]??a["parent"],b["owner"],pair.Key+"/original owner");Exact(a["appearance"],b["appearance"],pair.Key+"/appearance");
                Assert.That(b["glyphs"].Count(),Is.EqualTo(a["glyphs"].Count()),pair.Key);
                for(int i=0;i<a["glyphs"].Count();i++){var x=a["glyphs"][i];var y=b["glyphs"][i];foreach(string k in new[]{"character","visible","font"})Exact(x[k],y[k],pair.Key+"/glyph/"+k);for(int j=0;j<4;j++)Vector(x["quad"][j],y["quad"][j],pair.Key+"/glyph/"+i);glyphs++;}
                var p=b["actualAnchors"];Assert.That(Axis(p["min"][0].Value<float>(),p["max"][0].Value<float>())&&Axis(p["min"][1].Value<float>(),p["max"][1].Value<float>()),Is.True,pair.Key+"/standard axes");
            }
            var saved=((JArray)before["savedSources"]).ToDictionary(s=>(string)s["id"]);
            foreach(var s in after["savedSources"]){var old=saved[(string)s["id"]];Exact(old["appearance"],s["appearance"],"Saved source style");Exact(old["rect"]["scale"],s["rect"]["scale"],"Saved scale");Exact(old["rect"]["pivot"],s["rect"]["pivot"],"Saved pivot");}
            foreach(var pin in ((JObject)before["sourceHashes"]).Properties())if(pin.Name!=Page)Exact(pin.Value,after["sourceHashes"][pin.Name],"Pin");
            return new JObject{["passed"]=true,["rows"]=352,["glyphCount"]=glyphs,["axes"]=axes,["maximumDistance"]=maximum,["tolerance"]=.003f};
        }
        static JObject Appearance(RectTransform r)
        {
            var value=new JObject{["active"]=r.gameObject.activeSelf};var text=r.GetComponent<GameText>();var image=r.GetComponent<Image>();var button=r.GetComponent<GameButton>();
            if(text)value["text"]=new JObject{["value"]=text.text,["font"]=Reference(text.font),["material"]=Reference(text.fontSharedMaterial),["size"]=text.fontSize,["style"]=text.fontStyle.ToString(),
                ["alignment"]=text.alignment.ToString(),["autoSize"]=text.enableAutoSizing,["spacing"]=new JArray(text.characterSpacing,text.wordSpacing,text.lineSpacing),["color"]=Color(text.color)};
            if(image)value["image"]=new JObject{["sprite"]=Reference(image.sprite),["color"]=Color(image.color),["enabled"]=image.enabled,["type"]=image.type.ToString(),["aspect"]=image.preserveAspect,["raycast"]=image.raycastTarget};
            if(button)value["button"]=new JObject{["enabled"]=button.enabled,["interactable"]=button.interactable};return value;
        }
        static JArray Color(Color c)=>new JArray(c.r,c.g,c.b,c.a);
        static JObject Saved(RectTransform r)=>new JObject{["min"]=new JArray(r.anchorMin.x,r.anchorMin.y),["max"]=new JArray(r.anchorMax.x,r.anchorMax.y),["position"]=new JArray(r.anchoredPosition.x,r.anchoredPosition.y),
            ["size"]=new JArray(r.sizeDelta.x,r.sizeDelta.y),["pivot"]=new JArray(r.pivot.x,r.pivot.y),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w)};
        static JObject Measure(RectTransform r,Transform relative,Vector2Int viewport)
        {
            var corners=new Vector3[4];r.GetWorldCorners(corners);return new JObject{["size"]=new JArray(r.rect.width,r.rect.height),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),
                ["physicalCanvasCorners"]=new JArray(corners.Select(p=>new JArray(p.x+viewport.x*.5f,p.y+viewport.y*.5f,p.z))),["relativeCorners"]=new JArray(corners.Select(p=>{var q=relative.InverseTransformPoint(p);return new JArray(q.x,q.y,q.z);}))};
        }
        static string Reference(Object value)=>!value?"null":AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)?guid+":"+id:value.GetType().Name+":"+value.name;
        static int[] Address(Transform root,Transform node){var result=new Stack<int>();for(;node!=root;node=node.parent){Assert.That(node,Is.Not.Null);result.Push(node.GetSiblingIndex());}return result.ToArray();}
        static Transform At(Transform root,int[] address){foreach(int index in address)root=root.GetChild(index);return root;}
        static void Activate(Transform node,Transform stop){for(;node&&node!=stop;node=node.parent)node.gameObject.SetActive(true);}
        static void Invoke(Type type,object target,string name,params object[] args){var method=type.GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);Assert.That(method,Is.Not.Null);method.Invoke(target,args);}
        static string Hash(string path){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
        static JArray Glyphs(RectTransform r,Vector2Int viewport)
        {
            var text=r.GetComponent<GameText>();var result=new JArray();if(!text)return result;Assert.That(EditorUtility.IsPersistent(text),Is.False);text.ForceMeshUpdate(true,false);Assert.That(text.textInfo,Is.Not.Null);
            if(!string.IsNullOrEmpty(text.text))Assert.That(text.textInfo.characterCount,Is.GreaterThan(0));
            for(int i=0;i<text.textInfo.characterCount;i++){var c=text.textInfo.characterInfo[i];result.Add(new JObject{["character"]=(int)c.character,["visible"]=c.isVisible,["font"]=Reference(c.fontAsset),["quad"]=new JArray(new[]{c.vertex_BL.position,c.vertex_TL.position,c.vertex_TR.position,c.vertex_BR.position}.Select(p=>{var q=text.transform.TransformPoint(p);return new JArray(q.x+viewport.x*.5f,q.y+viewport.y*.5f,q.z);}))});}return result;
        }
        static string Relative(Transform root,Transform node){var names=new Stack<string>();for(;node!=root;node=node.parent)names.Push(node.name);return root.name+"/"+string.Join("/",names);}
    }
}
#endif
