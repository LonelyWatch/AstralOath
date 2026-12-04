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
    public sealed class SummonStageProbe
    {
        const string Page="Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab";
        sealed class Entry{internal string Id,Path,Mode;internal int[] Address;internal JObject Saved;}
        [Test]
        public void All88SavedStageRectsUseDeclaredStandardAxes()
        {
            var scope=JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_SUMMON_STAGE_SCOPE")));
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);string guid=AssetDatabase.AssetPathToGUID(Page);
            var rects=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());
            Assert.That(scope["candidates"].Count(),Is.EqualTo(88));
            foreach(var item in scope["candidates"])
            {
                string id=(string)item["id"];Assert.That(rects.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1),id);
                var rect=found[0];bool stretch=(string)item["mode"]=="StretchX";
                Assert.That(rect.anchorMin,Is.EqualTo(new Vector2(stretch?0:.5f,.5f)),id+" minimum");
                Assert.That(rect.anchorMax,Is.EqualTo(new Vector2(stretch?1:.5f,.5f)),id+" maximum");
            }
        }
        [Test]
        public void Measure88StaticStagesAcrossFourViewportsAndBothBannerConfirmStates()
        {
            string scopePath=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_STAGE_SCOPE"),output=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_STAGE_PROBE");
            Assert.That(scopePath,Is.Not.Null.And.Not.Empty);Assert.That(output,Is.Not.Null.And.Not.Empty);Assert.That(Path.IsPathRooted(output),Is.True);
            Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=JObject.Parse(File.ReadAllText(scopePath));Assert.That((string)scope["sourceAsset"],Is.EqualTo(Page));
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var map=source.GetComponent<BindingMap>();string guid=AssetDatabase.AssetPathToGUID(Page);
            var objects=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());
            RectTransform Find(string id){Assert.That(objects.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1),id);return found[0];}
            var entries=new List<Entry>();var prior70=new HashSet<string>(((JArray)scope["excludedAccepted70"]).Select(x=>(string)x));
            var explicitWriters=new HashSet<Transform>{map.Require<RectTransform>("confirmCurrencyCaption"),map.Require<RectTransform>("revealGrade")};
            foreach(var row in (JArray)scope["candidates"])
            {
                string id=(string)row["id"],mode=(string)row["mode"];var rect=Find(id);
                Assert.That(prior70.Contains(id),Is.False,"Previously frozen70 is not this migration scope.");Assert.That(explicitWriters.Contains(rect),Is.False);
                Assert.That(Reference(rect.parent),Is.EqualTo(guid+":"+(string)row["parentSourceId"]));
                Assert.That(mode=="Center"||mode=="StretchX",Is.True);if(mode=="StretchX"){Assert.That(rect.anchorMin.x,Is.Zero);Assert.That(rect.anchorMax.x,Is.EqualTo(1));}
                for(var node=(Transform)rect;node!=source.transform;node=node.parent)
                {
                    Assert.That(node,Is.Not.Null);Assert.That(node.GetComponent<ScrollRect>(),Is.Null);Assert.That(node.GetComponent<LayoutGroup>(),Is.Null);
                    Assert.That(node.GetComponent<LayoutElement>(),Is.Null);Assert.That(node.GetComponent<ContentSizeFitter>(),Is.Null);Assert.That(node.GetComponent<AspectRatioFitter>(),Is.Null);
                    Assert.That(node.GetComponent<InputField>(),Is.Null);Assert.That(node.GetComponent<TMPro.TMP_InputField>(),Is.Null);Assert.That(node.GetComponent<RawImage>(),Is.Null);
                    Assert.That(node.GetComponent<Animator>(),Is.Null);Assert.That(node.GetComponent<Animation>(),Is.Null);
                    var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(node);string origin=original?AssetDatabase.GetAssetPath(original):"";
                    Assert.That(origin==""||origin==Page,Is.True,"Foreign nested source is excluded.");
                }
                var text=rect.GetComponent<GameText>();if(text)Assert.That(text.enableAutoSizing,Is.False,id);
                entries.Add(new Entry{Id=id,Path=(string)row["path"],Mode=mode,Address=Address(source.transform,rect),
                    Saved=new JObject{["id"]=id,["mode"]=mode,["parent"]=Reference(rect.parent),["rect"]=Saved(rect),["appearance"]=Appearance(rect)}});
            }
            Assert.That(entries.Count,Is.EqualTo(88));Assert.That(entries.Select(x=>x.Id).Distinct().Count(),Is.EqualTo(88));
            Assert.That(entries.Count(x=>x.Mode=="Center"),Is.EqualTo(84));Assert.That(entries.Count(x=>x.Mode=="StretchX"),Is.EqualTo(4));
            var boundaryObjects=new Dictionary<string,RectTransform>();
            foreach(string key in new[]{"confirmPriceRow","confirmCurrencyCaption","revealGrade","artifactFrame","rowTemplate","wishTemplate","resultCardTemplate","confirmHeroRow","confirmNo","confirmYes","heroCaption"})
            {var target=map.Require<Object>(key);boundaryObjects.Add(key,(RectTransform)(target is GameObject go?go.transform:((Component)target).transform));}
            boundaryObjects.Add("confirmOwnedBox",(RectTransform)map.Require<GameText>("confirmBody").transform.parent);
            var pins=new JObject{[Page]=Hash(Page),[Page+".meta"]=Hash(Page+".meta"),[scopePath]=Hash(scopePath)};
            Assert.That((string)pins[Page+".meta"],Is.EqualTo((string)scope["sourceMetaSHA"]));
            var rows=new JArray();var boundaries=new JArray();var first=new Dictionary<string,Vector2>();var unstable=new JArray();
            foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
            foreach(bool featured in new[]{false,true})
            {
                float scale=viewport.y/1080f;string state=featured?"Featured":"Covenant";
                var surface=new GameObject("SummonStages",typeof(RectTransform)).GetComponent<RectTransform>();surface.sizeDelta=new Vector2(viewport.x/scale,1080);
                surface.localScale=new Vector3(scale,scale,1);surface.gameObject.SetActive(false);var binding=new BindingScope(CancellationToken.None);
                var heroArt=ScriptableObject.CreateInstance<HomeHeroArt>();GameObject instance=null;
                try
                {
                    instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);
                    foreach(var behaviour in instance.GetComponentsInChildren<Behaviour>(true))
                        if(behaviour is RawImage||behaviour is AudioSource||behaviour is Animator||behaviour is Animation||(behaviour.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)behaviour.enabled=false;
                    foreach(var system in instance.GetComponentsInChildren<ParticleSystem>(true)){var main=system.main;main.playOnAwake=false;}
                    foreach(var entry in entries)Activate(At(instance.transform,entry.Address),surface);
                    var viewType=Type.GetType("AstralOath.Client.Summon.SummonWindow, AstralOath.Client.Summon",true);
                    Assert.That(typeof(UIBaseView).IsAssignableFrom(viewType),Is.True);var view=Activator.CreateInstance(viewType);Invoke(typeof(UIBaseView),view,"Attach",instance);
                    Invoke(viewType,view,"BindCardLayout",binding);Invoke(viewType,view,"LayoutConfirmation",featured);
                    // Use the real style method without OpenAsync, services, assets or media initialization.
                    var binderType=Type.GetType("AstralOath.Client.Summon.SummonWindowBinder, AstralOath.Client.Summon",true);
                    var binder=Activator.CreateInstance(binderType,new object[]{view,null,heroArt,null,null,null,null,null,null});
                    Invoke(binderType,binder,"StyleBanner","covenant",!featured);Invoke(binderType,binder,"StyleBanner","iseria",featured);
                    surface.gameObject.SetActive(true);LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();
                    var actual=instance.GetComponent<BindingMap>();
                    Assert.That(actual.Require<GameButton>("covenant").transform.localScale.x,Is.EqualTo(featured?1f:1.1f));
                    Assert.That(actual.Require<GameButton>("iseria").transform.localScale.x,Is.EqualTo(featured?1.1f:1f));
                    foreach(var entry in entries)
                    {
                        var rect=(RectTransform)At(instance.transform,entry.Address);var parent=(RectTransform)rect.parent;
                        Assert.That(Reference(PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect)),Is.EqualTo(guid+":"+entry.Id));
                        Assert.That(rect.rect.width,Is.GreaterThan(0));Assert.That(rect.rect.height,Is.GreaterThan(0));Assert.That(parent.rect.width,Is.GreaterThan(0));Assert.That(parent.rect.height,Is.GreaterThan(0));
                        string key=entry.Id+":"+state;Vector2 stable=parent.rect.size;if(entry.Mode=="StretchX")stable.x=0;
                        if(first.TryGetValue(key,out var old))
                        {if(BitConverter.SingleToInt32Bits(old.x)!=BitConverter.SingleToInt32Bits(stable.x)||BitConverter.SingleToInt32Bits(old.y)!=BitConverter.SingleToInt32Bits(stable.y))
                            unstable.Add(new JObject{["id"]=entry.Id,["mode"]=entry.Mode,["state"]=state,["width"]=viewport.x,["height"]=viewport.y,["first"]=new JArray(old.x,old.y),["current"]=new JArray(stable.x,stable.y)});}
                        else first.Add(key,stable);
                        rows.Add(new JObject{["id"]=entry.Id,["path"]=entry.Path,["mode"]=entry.Mode,["state"]=state,["width"]=viewport.x,["height"]=viewport.y,
                            ["rect"]=Measure(rect,surface,viewport),["parent"]=Measure(parent,surface,viewport),["withinParent"]=Measure(rect,parent,viewport),["appearance"]=Appearance(rect)});
                    }
                    foreach(var boundary in boundaryObjects)
                    {
                        var rect=(RectTransform)At(instance.transform,Address(source.transform,boundary.Value));
                        boundaries.Add(new JObject{["key"]=boundary.Key,["id"]=Reference(boundary.Value),["state"]=state,["width"]=viewport.x,["height"]=viewport.y,
                            ["saved"]=Saved(rect),["rect"]=Measure(rect,surface,viewport),["parent"]=Measure((RectTransform)rect.parent,surface,viewport)});
                    }
                }
                finally{binding.Dispose();if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(heroArt);Object.DestroyImmediate(surface.gameObject);}
            }
            foreach(var pin in pins.Properties())Assert.That(Hash(pin.Name),Is.EqualTo((string)pin.Value),"Read-only probe changed source.");
            Assert.That(rows.Count,Is.EqualTo(704));Assert.That(boundaries.Count,Is.EqualTo(96));
            Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"Geometry.json"),new JObject{
                ["status"]=unstable.Count==0?"Measured704FixedAndStretchStages":"CapturedUnstableStageEvidence",["sourceHashes"]=pins,
                ["savedSources"]=new JArray(entries.Select(e=>e.Saved)),["rows"]=rows,["boundaries"]=boundaries,["unstable"]=unstable,["excluded"]=scope["excluded"],
                ["scope"]="Real View.Attach/BindCardLayout/LayoutConfirmation(false,true), actual Binder.StyleBanner on a normal constructor with a new empty HeroArt catalog; no OpenAsync, API, audio, actor/particle playback, network, transactions, media rendering or PNG. Center parents exact Single stable; StretchX preserves responsive width and requires stable local height. Canonical70 sibling is excluded."}.ToString());
            Assert.That(unstable.Count,Is.Zero,"Do not freeze varying parents; captured data remains for narrower scope.");
            string before=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_STAGE_BEFORE");
            if(!string.IsNullOrEmpty(before))
            {
                var delta=Compare(JObject.Parse(File.ReadAllText(before)),JObject.Parse(File.ReadAllText(Path.Combine(output,"Geometry.json"))));
                delta["beforeFileSHA"]=Hash(before);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());
            }
        }
        static JObject Compare(JObject before,JObject after)
        {
            int axes=0;float max=0;
            void Exact(JToken a,JToken b,string path)
            {
                Assert.That(a==null,Is.EqualTo(b==null),path);if(a==null)return;
                if(a.Type==JTokenType.Integer||a.Type==JTokenType.Float){Assert.That(b.Type==JTokenType.Integer||b.Type==JTokenType.Float,Is.True,path);Assert.That(b.Value<float>(),Is.EqualTo(a.Value<float>()),path);return;}
                if(a is JObject ao){Assert.That(b,Is.TypeOf<JObject>(),path);Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(ao.Properties().Select(p=>p.Name)),path);foreach(var p in ao.Properties())Exact(p.Value,b[p.Name],path+"/"+p.Name);return;}
                if(a is JArray aa){Assert.That(b,Is.TypeOf<JArray>(),path);Assert.That(b.Count(),Is.EqualTo(aa.Count),path);for(int i=0;i<aa.Count;i++)Exact(aa[i],b[i],path+"/"+i);return;}
                Assert.That(JToken.DeepEquals(a,b),Is.True,path);
            }
            void Rect(JObject a,JObject b,string path)
            {
                Exact(a["size"],b["size"],path+"/size");Exact(a["scale"],b["scale"],path+"/scale");
                foreach(string key in new[]{"physicalCanvasCorners","relativeCorners"})
                {
                    Assert.That(a[key].Count(),Is.EqualTo(4),path);Assert.That(b[key].Count(),Is.EqualTo(4),path);
                    for(int i=0;i<4;i++){var d=new Vector3();for(int j=0;j<3;j++){d[j]=b[key][i][j].Value<float>()-a[key][i][j].Value<float>();axes++;}max=Mathf.Max(max,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),path+"/"+key+"/"+i);}
                }
            }
            foreach(string group in new[]{"rows","boundaries"})
            {
                string Key(JToken row)=>((string)row["id"])+":"+row["state"]+":"+row["width"]+":"+row["height"];
                var prior=((JArray)before[group]).ToDictionary(Key);var current=((JArray)after[group]).ToDictionary(Key);Assert.That(current.Keys,Is.EquivalentTo(prior.Keys),group);
                foreach(var pair in prior)
                {
                    var b=current[pair.Key];foreach(var property in ((JObject)pair.Value).Properties())
                        if(property.Name=="rect"||property.Name=="parent"||property.Name=="withinParent")Rect((JObject)property.Value,(JObject)b[property.Name],pair.Key+"/"+property.Name);
                        else Exact(property.Value,b[property.Name],pair.Key+"/"+property.Name);
                }
            }
            var saved=((JArray)before["savedSources"]).ToDictionary(s=>(string)s["id"]);Assert.That(saved.Count,Is.EqualTo(88));Assert.That(after["savedSources"].Count(),Is.EqualTo(88));
            foreach(var item in after["savedSources"])
            {
                var prior=saved[(string)item["id"]];bool stretch=(string)item["mode"]=="StretchX";
                foreach(string field in new[]{"id","mode","parent","appearance"})Exact(prior[field],item[field],"Saved "+field);
                foreach(string field in new[]{"pivot","scale","rotation"})Exact(prior["rect"][field],item["rect"][field],"Saved "+field);
                Exact(new JArray(stretch?0:.5f,.5f),item["rect"]["min"],"Saved min");Exact(new JArray(stretch?1:.5f,.5f),item["rect"]["max"],"Saved max");
                if(stretch){Exact(prior["rect"]["position"][0],item["rect"]["position"][0],"Preserve X position");Exact(prior["rect"]["size"][0],item["rect"]["size"][0],"Preserve X margins");}
            }
            foreach(var pin in ((JObject)before["sourceHashes"]).Properties())if(pin.Name!=Page)Exact(pin.Value,after["sourceHashes"][pin.Name],"Pin "+pin.Name);
            Exact(before["excluded"],after["excluded"],"Excluded scope");return new JObject{["passed"]=true,["rows"]=704,["boundaryRecords"]=96,["savedSources"]=88,["axes"]=axes,["maximumCornerDistance"]=max,["tolerance"]=.003f};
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
    }
}
#endif
