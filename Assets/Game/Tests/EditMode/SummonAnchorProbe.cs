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
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SummonAnchorProbe
    {
        const string SourcePath="Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab";
        sealed class Entry { internal string Id,Owner,Path;internal int[] Address;internal JObject Saved; }
        [Test]
        public void All70SavedStaticPanelRectsUseCenterAnchors()
        {
            var scope=JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_SUMMON_SCOPE")));
            Assert.That((string)scope["sourceAsset"],Is.EqualTo(SourcePath));
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);string guid=AssetDatabase.AssetPathToGUID(SourcePath);
            var rects=prefab.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());
            var ids=((JArray)scope["candidates"]).Select(c=>(string)c["id"]).ToArray();
            Assert.That(ids.Length,Is.EqualTo(70));Assert.That(ids.Distinct().Count(),Is.EqualTo(70));
            foreach(string id in ids)
            {
                Assert.That(rects.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1),id);
                Assert.That(found[0].anchorMin,Is.EqualTo(Vector2.one*.5f),id+" minimum");
                Assert.That(found[0].anchorMax,Is.EqualTo(Vector2.one*.5f),id+" maximum");
            }
            Assert.That(Hash(SourcePath+".meta"),Is.EqualTo((string)scope["sourceMetaSHA"]));
        }
        [Test]
        public void Measure70StaticPanelRectsWithRealSummonCardLayoutAtFourViewports()
        {
            string scopePath=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_SCOPE"),output=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_PROBE");
            Assert.That(scopePath,Is.Not.Null.And.Not.Empty);Assert.That(output,Is.Not.Null.And.Not.Empty);Assert.That(Path.IsPathRooted(output),Is.True);
            Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=JObject.Parse(File.ReadAllText(scopePath));Assert.That((string)scope["sourceAsset"],Is.EqualTo(SourcePath));
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);var map=prefab.GetComponent<BindingMap>();
            string guid=AssetDatabase.AssetPathToGUID(SourcePath);
            var all=prefab.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());
            RectTransform Find(string id)
            {Assert.That(all.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1),id);return found[0];}
            var owners=((JArray)scope["owners"]).OfType<JObject>().ToDictionary(o=>(string)o["name"],o=>Find((string)o["id"]));
            Assert.That(map.Require<GameText>("wishTitle").transform.parent,Is.SameAs(owners["Wish"]));
            Assert.That(map.Require<RectTransform>("infoSheet"),Is.SameAs(owners["Info"]));
            var cases=new List<Entry>();
            foreach(var candidate in ((JArray)scope["candidates"]).OfType<JObject>())
            {
                string id=(string)candidate["id"];var rect=Find(id);var owner=owners[(string)candidate["owner"]];
                Assert.That(Reference(rect.parent),Is.EqualTo(guid+":"+(string)candidate["parentSourceId"]));
                for(var node=(Transform)rect;node!=owner;node=node.parent)
                {
                    Assert.That(node,Is.Not.Null);Assert.That(node.GetComponent<ScrollRect>(),Is.Null);
                    Assert.That(node.GetComponent<ContentSizeFitter>(),Is.Null);Assert.That(node.GetComponent<LayoutGroup>(),Is.Null);
                    Assert.That(node.GetComponent<LayoutElement>(),Is.Null);Assert.That(node.GetComponent<InputField>(),Is.Null);
                    Assert.That(node.GetComponent<TMPro.TMP_InputField>(),Is.Null);Assert.That(node.GetComponent<RawImage>(),Is.Null);
                    Assert.That(node.GetComponent<Animator>(),Is.Null);Assert.That(node.GetComponent<Animation>(),Is.Null);
                    var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(node);
                    string origin=original?AssetDatabase.GetAssetPath(original):"";
                    Assert.That(origin==""||origin==SourcePath,Is.True,"Nested Common/foreign ownership is excluded.");
                }
                var text=rect.GetComponent<GameText>();if(text)Assert.That(text.enableAutoSizing,Is.False);
                cases.Add(new Entry{Id=id,Owner=(string)candidate["owner"],Path=(string)candidate["path"],Address=Address(prefab.transform,rect),
                    Saved=new JObject{["id"]=id,["parent"]=Reference(rect.parent),["rect"]=Saved(rect),["appearance"]=Appearance(rect)}});
            }
            Assert.That(cases.Count,Is.EqualTo(70));Assert.That(cases.Select(c=>c.Id).Distinct().Count(),Is.EqualTo(70));
            var boundaries=((JArray)scope["observedDynamicRoots"]).OfType<JObject>().Select(b=>new Entry{Id=(string)b["id"],Owner=(string)b["owner"],
                Path=(string)b["path"],Address=Address(prefab.transform,Find((string)b["id"]))}).ToList();
            bool Within(Transform node)=>owners.Values.Any(o=>node==o||node.IsChildOf(o));
            string Origin(RectTransform r)=>r?AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(r)):"";
            var nested=prefab.GetComponentsInChildren<RectTransform>(true).Where(r=>Within(r)&&Origin(r)!=""&&Origin(r)!=SourcePath&&Origin(r)!=Origin(r.parent as RectTransform)).ToArray();
            nested=nested.Where(r=>!nested.Any(p=>p!=r&&r.IsChildOf(p))).ToArray();
            var pins=new Dictionary<string,string>{{SourcePath,Hash(SourcePath)},{SourcePath+".meta",Hash(SourcePath+".meta")},{scopePath,Hash(scopePath)}};
            foreach(var root in nested)
            {
                string path=Origin(root);if(!pins.ContainsKey(path)){pins[path]=Hash(path);pins[path+".meta"]=Hash(path+".meta");}
                boundaries.Add(new Entry{Id=Reference(root),Owner="NestedReadOnly",Path=Relative(prefab.transform,root),Address=Address(prefab.transform,root)});
            }
            var rows=new JArray();var ownerRows=new JArray();var boundRows=new JArray();var unstable=new JArray();var first=new Dictionary<string,Vector2>();
            foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
            {
                float scale=viewport.y/1080f;var surface=new GameObject("SummonMeasure",typeof(RectTransform)).GetComponent<RectTransform>();
                surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);surface.gameObject.SetActive(false);
                var binding=new BindingScope(CancellationToken.None);
                try
                {
                    var instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab,surface);
                    try
                    {
                        foreach(var behaviour in instance.GetComponentsInChildren<Behaviour>(true))
                            if(behaviour is RawImage||behaviour is AudioSource||behaviour is Animator||behaviour is Animation||
                                (behaviour.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)behaviour.enabled=false;
                        foreach(var system in instance.GetComponentsInChildren<ParticleSystem>(true)){var main=system.main;main.playOnAwake=false;}
                        foreach(var entry in cases)Activate(At(instance.transform,entry.Address),surface);
                        var viewType=Type.GetType("AstralOath.Client.Summon.SummonWindow, AstralOath.Client.Summon",true);
                        Assert.That(typeof(UIBaseView).IsAssignableFrom(viewType),Is.True,"Resolve the actual registered module View.");
                        var view=(UIBaseView)Activator.CreateInstance(viewType);Invoke(typeof(UIBaseView),view,"Attach",instance);
                        Invoke(viewType,view,"BindCardLayout",binding);
                        surface.gameObject.SetActive(true);LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();
                        var actualMap=instance.GetComponent<BindingMap>();
                        foreach(var owner in owners)
                        {
                            var rect=(RectTransform)At(instance.transform,Address(prefab.transform,owner.Value));
                            Assert.That(rect.rect.width,Is.GreaterThan(0));Assert.That(rect.rect.height,Is.GreaterThan(0));
                            Assert.That(FinitePositive(rect.localScale.x)&&FinitePositive(rect.localScale.y),Is.True,"Real resize produced a nonfinite panel.");
                            Stable("Owner:"+owner.Key,rect.rect.size,viewport);
                            ownerRows.Add(new JObject{["owner"]=owner.Key,["width"]=viewport.x,["height"]=viewport.y,["rect"]=Measure(rect,surface,viewport)});
                            if(owner.Key=="Wish")Assert.That(actualMap.Require<GameText>("wishTitle").transform.parent,Is.SameAs(rect));
                            else Assert.That(actualMap.Require<RectTransform>("infoSheet"),Is.SameAs(rect));
                        }
                        foreach(var entry in cases)
                        {
                            var rect=(RectTransform)At(instance.transform,entry.Address);var parent=(RectTransform)rect.parent;
                            Assert.That(Reference(PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect)),Is.EqualTo(guid+":"+entry.Id));
                            Assert.That(rect.rect.width,Is.GreaterThan(0));Assert.That(rect.rect.height,Is.GreaterThan(0));
                            Assert.That(parent.rect.width,Is.GreaterThan(0));Assert.That(parent.rect.height,Is.GreaterThan(0));Stable("Parent:"+entry.Id,parent.rect.size,viewport);
                            rows.Add(new JObject{["id"]=entry.Id,["owner"]=entry.Owner,["path"]=entry.Path,["width"]=viewport.x,["height"]=viewport.y,["canvasScale"]=scale,
                                ["rect"]=Measure(rect,surface,viewport),["parent"]=Measure(parent,surface,viewport),["withinParent"]=Measure(rect,parent,viewport),["appearance"]=Appearance(rect)});
                        }
                        foreach(var entry in boundaries)
                        {
                            var rect=(RectTransform)At(instance.transform,entry.Address);
                            boundRows.Add(new JObject{["id"]=entry.Id,["owner"]=entry.Owner,["path"]=entry.Path,["width"]=viewport.x,["height"]=viewport.y,
                                ["rect"]=Measure(rect,surface,viewport),["parent"]=Measure((RectTransform)rect.parent,surface,viewport)});
                        }
                    }
                    finally{binding.Dispose();Object.DestroyImmediate(instance);}
                }
                finally{binding.Dispose();Object.DestroyImmediate(surface.gameObject);}
            }
            Assert.That(rows.Count,Is.EqualTo(280));foreach(var pin in pins)Assert.That(Hash(pin.Key),Is.EqualTo(pin.Value),"Read-only probe changed source.");
            var capture=new JObject{
                ["status"]=unstable.Count==0?"Measured280PositiveStableStaticPanelRects":"CapturedUnstableParentEvidence",["sourceHashes"]=JObject.FromObject(pins),
                ["savedSources"]=new JArray(cases.Select(c=>c.Saved)),["owners"]=ownerRows,["rows"]=rows,["boundaries"]=boundRows,["nestedRootCount"]=nested.Length,["unstable"]=unstable,
                ["excluded"]=scope["excluded"],["scope"]="Actual SummonWindow.Attach/BindCardLayout scope with callback disposal and native Canvas layout. Four height-match viewports. Owner dimensions measured, not frozen to ledger hints. Scroll/Grid/rate/input/media/foreign subtrees excluded; five dynamic roots and any nested roots observed only. No Binder/transactions/network, actor initialization, render/mesh/PNG or audio; clone media disabled before activation.",
                ["comparison"]="All parent sizes positive and exact Single-bit stable across profiles. Geometry tolerance remains .003; compare parsed Singles, never floating JToken.DeepEquals."};
            Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"Geometry.json"),capture.ToString());
            Assert.That(unstable.Count,Is.Zero,"Actual parent dimensions vary; data remains for scope correction, not forced geometry.");
            string baseline=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_BEFORE");
            if(!string.IsNullOrEmpty(baseline))
            {
                var comparison=Compare(JObject.Parse(File.ReadAllText(baseline)),capture);
                comparison["beforeFileSHA"]=Hash(baseline);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),comparison.ToString());
            }
            void Stable(string key,Vector2 size,Vector2Int viewport)
            {
                if(!first.TryGetValue(key,out var previous)){first.Add(key,size);return;}
                if(BitConverter.SingleToInt32Bits(size.x)!=BitConverter.SingleToInt32Bits(previous.x)||BitConverter.SingleToInt32Bits(size.y)!=BitConverter.SingleToInt32Bits(previous.y))
                    unstable.Add(new JObject{["key"]=key,["width"]=viewport.x,["height"]=viewport.y,["first"]=new JArray(previous.x,previous.y),["current"]=new JArray(size.x,size.y)});
            }
        }
        static JObject Compare(JObject before,JObject after)
        {
            int axes=0;float maximum=0;
            void Exact(JToken a,JToken b,string path)
            {
                Assert.That(a==null,Is.EqualTo(b==null),path);if(a==null)return;
                if(a.Type==JTokenType.Integer||a.Type==JTokenType.Float)
                {Assert.That(b.Type==JTokenType.Integer||b.Type==JTokenType.Float,Is.True,path);Assert.That(b.Value<float>(),Is.EqualTo(a.Value<float>()),path);return;}
                if(a is JObject ao)
                {
                    Assert.That(b,Is.TypeOf<JObject>(),path);var bo=(JObject)b;
                    Assert.That(bo.Properties().Select(p=>p.Name),Is.EquivalentTo(ao.Properties().Select(p=>p.Name)),path);
                    foreach(var p in ao.Properties())Exact(p.Value,bo[p.Name],path+"/"+p.Name);return;
                }
                if(a is JArray aa)
                {Assert.That(b,Is.TypeOf<JArray>(),path);Assert.That(b.Count(),Is.EqualTo(aa.Count),path);for(int i=0;i<aa.Count;i++)Exact(aa[i],b[i],path+"/"+i);return;}
                Assert.That(JToken.DeepEquals(a,b),Is.True,path);
            }
            void Rect(JObject a,JObject b,string path)
            {
                Exact(a["size"],b["size"],path+"/size");Exact(a["scale"],b["scale"],path+"/scale");
                foreach(string key in new[]{"physicalCanvasCorners","relativeCorners"})
                {
                    Assert.That(a[key].Count(),Is.EqualTo(4),path);Assert.That(b[key].Count(),Is.EqualTo(4),path);
                    for(int i=0;i<4;i++)
                    {
                        var delta=new Vector3();for(int j=0;j<3;j++){delta[j]=b[key][i][j].Value<float>()-a[key][i][j].Value<float>();axes++;}
                        maximum=Mathf.Max(maximum,delta.magnitude);Assert.That(delta.magnitude,Is.LessThanOrEqualTo(.003f),path+"/"+key+"/"+i);
                    }
                }
            }
            foreach(string group in new[]{"rows","owners","boundaries"})
            {
                string Key(JToken x)=>((string)x["id"]??(string)x["owner"])+":"+x["width"]+":"+x["height"];
                var old=((JArray)before[group]).ToDictionary(Key);var current=((JArray)after[group]).ToDictionary(Key);
                Assert.That(current.Keys,Is.EquivalentTo(old.Keys),group);
                foreach(var pair in old)
                {
                    var a=(JObject)pair.Value;var b=(JObject)current[pair.Key];
                    foreach(var property in a.Properties())
                        if(property.Name=="rect"||property.Name=="parent"||property.Name=="withinParent")Rect((JObject)property.Value,(JObject)b[property.Name],group+"/"+pair.Key+"/"+property.Name);
                        else Exact(property.Value,b[property.Name],group+"/"+pair.Key+"/"+property.Name);
                }
            }
            var saved=((JArray)before["savedSources"]).ToDictionary(s=>(string)s["id"]);
            Assert.That(saved.Count,Is.EqualTo(70));Assert.That(after["savedSources"].Count(),Is.EqualTo(70));
            foreach(var current in (JArray)after["savedSources"])
            {
                var prior=saved[(string)current["id"]];Exact(prior["parent"],current["parent"],"Saved parent");Exact(prior["appearance"],current["appearance"],"Saved appearance");
                foreach(string field in new[]{"pivot","scale","rotation"})Exact(prior["rect"][field],current["rect"][field],"Saved "+field);
                Exact(new JArray(.5f,.5f),current["rect"]["min"],"Saved center min");Exact(new JArray(.5f,.5f),current["rect"]["max"],"Saved center max");
            }
            foreach(var pin in ((JObject)before["sourceHashes"]).Properties())
                if(pin.Name!=SourcePath)Exact(pin.Value,after["sourceHashes"][pin.Name],"Source pin "+pin.Name);
            Exact(before["excluded"],after["excluded"],"Excluded scope");Exact(before["nestedRootCount"],after["nestedRootCount"],"Nested roots");
            return new JObject{["passed"]=true,["rows"]=280,["owners"]=8,["boundaries"]=20,["savedSources"]=70,["axes"]=axes,["maximumCornerDistance"]=maximum,["tolerance"]=.003f};
        }
        static bool FinitePositive(float f)=>f>0&&!float.IsNaN(f)&&!float.IsInfinity(f);
        static JObject Appearance(RectTransform r)
        {
            var result=new JObject{["active"]=r.gameObject.activeSelf};var text=r.GetComponent<GameText>();var image=r.GetComponent<Image>();var button=r.GetComponent<GameButton>();
            if(text)result["text"]=new JObject{["value"]=text.text,["font"]=Reference(text.font),["material"]=Reference(text.fontSharedMaterial),["size"]=text.fontSize,["style"]=text.fontStyle.ToString(),
                ["alignment"]=text.alignment.ToString(),["autoSize"]=text.enableAutoSizing,["spacing"]=new JArray(text.characterSpacing,text.wordSpacing,text.lineSpacing),["color"]=Color(text.color)};
            if(image)result["image"]=new JObject{["sprite"]=Reference(image.sprite),["color"]=Color(image.color),["enabled"]=image.enabled,["type"]=image.type.ToString(),["aspect"]=image.preserveAspect,["raycast"]=image.raycastTarget};
            if(button)result["button"]=new JObject{["enabled"]=button.enabled,["interactable"]=button.interactable};return result;
        }
        static JArray Color(Color c)=>new JArray(c.r,c.g,c.b,c.a);
        static JObject Saved(RectTransform r)=>new JObject{["min"]=new JArray(r.anchorMin.x,r.anchorMin.y),["max"]=new JArray(r.anchorMax.x,r.anchorMax.y),["position"]=new JArray(r.anchoredPosition.x,r.anchoredPosition.y),
            ["size"]=new JArray(r.sizeDelta.x,r.sizeDelta.y),["pivot"]=new JArray(r.pivot.x,r.pivot.y),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w)};
        static JObject Measure(RectTransform rect,Transform relative,Vector2Int viewport)
        {
            var corners=new Vector3[4];rect.GetWorldCorners(corners);return new JObject{["size"]=new JArray(rect.rect.width,rect.rect.height),["scale"]=new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),
                ["physicalCanvasCorners"]=new JArray(corners.Select(p=>new JArray(p.x+viewport.x*.5f,p.y+viewport.y*.5f,p.z))),["relativeCorners"]=new JArray(corners.Select(p=>{var q=relative.InverseTransformPoint(p);return new JArray(q.x,q.y,q.z);}))};
        }
        static string Reference(Object value)=>!value?"null":AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)?guid+":"+id:value.GetType().Name+":"+value.name;
        static int[] Address(Transform root,Transform node){var values=new Stack<int>();for(;node!=root;node=node.parent){Assert.That(node,Is.Not.Null);values.Push(node.GetSiblingIndex());}return values.ToArray();}
        static Transform At(Transform root,int[] address){foreach(int index in address)root=root.GetChild(index);return root;}
        static void Activate(Transform node,Transform stop){for(;node&&node!=stop;node=node.parent)node.gameObject.SetActive(true);}
        static string Relative(Transform root,Transform node){var names=new Stack<string>();for(;node!=root;node=node.parent)names.Push(node.name);return root.name+"/"+string.Join("/",names);}
        static void Invoke(Type type,object target,string name,params object[] args){var method=type.GetMethod(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);Assert.That(method,Is.Not.Null);method.Invoke(target,args);}
        static string Hash(string path){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
