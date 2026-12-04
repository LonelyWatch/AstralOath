#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    public sealed class TowerSeatProbe
    {
        const string Page="Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab";
        sealed class Entry{internal string Id,Path,Role;internal int[] Address;internal RectTransform Source;}
        [Test] public void All78TowerRolesUseStandardAxes()
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);
            foreach(var e in Resolve(source,JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_TOWER_SEAT_SCOPE")))))
                Assert.That(Axis(e.Source.anchorMin.x,e.Source.anchorMax.x)&&Axis(e.Source.anchorMin.y,e.Source.anchorMax.y),Is.True,e.Id);
        }
        [Test] public void Measure16SeatRolesAndRegress62OriginalRoles()
        {
            string scopeFile=Environment.GetEnvironmentVariable("ASTRAL_TOWER_SEAT_SCOPE"),output=Environment.GetEnvironmentVariable("ASTRAL_TOWER_SEAT_PROBE");
            Assert.That(scopeFile,Is.Not.Null.And.Not.Empty);Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            scopeFile=scopeFile.Replace('\\','/');var scope=JObject.Parse(File.ReadAllText(scopeFile));
            var baseline=JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_TOWER_SEAT_BEFORE")));
            var oldRows=((JArray)baseline["rows"]).ToDictionary(r=>r["id"]+":"+r["mode"]+":"+r["width"]+":"+r["height"]);
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var entries=Resolve(source,scope);
            var by=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());string guid=AssetDatabase.AssetPathToGUID(Page);
            var boundaries=((JArray)scope["boundaries"]).Select(b=>{var found=by[guid+":"+(string)b["id"]];Assert.That(found.Length,Is.EqualTo(1));return new Entry{Id=(string)b["id"],Path=(string)b["path"],Role=(string)b["reason"],Source=found[0],Address=Address(source.transform,found[0])};}).ToArray();
            Assert.That(entries.Length,Is.EqualTo(78));Assert.That(boundaries.Length,Is.EqualTo(14));
            var pins=new JObject{[Page]=Hash(Page),[Page+".meta"]=Hash(Page+".meta"),[scopeFile]=Hash(scopeFile)};
            Assert.That((string)pins[Page+".meta"],Is.EqualTo((string)scope["sourceMetaSHA"]));
            var rows=new JArray();var guards=new JArray();var movements=new JArray();var stable=new Dictionary<string,(Vector2 Size,Vector2 Parent)>();
            foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
            {
                float scale=viewport.y/1080f;var surface=new GameObject("TowerProbe",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();
                surface.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;surface.GetComponent<Canvas>().enabled=false;surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);surface.gameObject.SetActive(false);GameObject instance=null;
                try
                {
                    instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);
                    foreach(var b in instance.GetComponentsInChildren<Behaviour>(true))if(b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)b.enabled=false;
                    foreach(var p in instance.GetComponentsInChildren<ParticleSystem>(true)){var main=p.main;main.playOnAwake=false;}
                    var type=Type.GetType("AstralOath.Client.Arena.ArenaTower, AstralOath.Client.Arena",true);var view=Activator.CreateInstance(type);
                    typeof(UIBaseView).GetMethod("Attach",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,new object[]{instance});
                    var map=instance.GetComponent<BindingMap>();var overlay=map.Require<GameObject>("overlay").GetComponent<BindingMap>();overlay.gameObject.SetActive(true);surface.gameObject.SetActive(true);
                    foreach(string state in new[]{"FormationActions","History","Rename"})
                    {
                        overlay.Require<GameObject>("scene").SetActive(state!="History");overlay.Require<GameObject>("history").SetActive(state=="History");overlay.Require<GameObject>("renameDialog").SetActive(state=="Rename");
                        for(int i=0;i<4;i++)overlay.Require<GameObject>("commands"+i).SetActive(state=="FormationActions");
                        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();
                        foreach(var e in entries)
                        {
                            var r=(RectTransform)At(instance.transform,e.Address);var parent=(RectTransform)r.parent;
                            Assert.That(Reference(PrefabUtility.GetCorrespondingObjectFromOriginalSource(r)),Is.EqualTo(guid+":"+e.Id));
                            Assert.That(r.rect.width,Is.GreaterThan(0),e.Path);Assert.That(r.rect.height,Is.GreaterThan(0),e.Path);Assert.That(parent.rect.width,Is.GreaterThan(0),e.Path);Assert.That(parent.rect.height,Is.GreaterThan(0),e.Path);
                            if(stable.TryGetValue(e.Id,out var prior))
                            {
                                Assert.That(r.rect.width,Is.EqualTo(prior.Size.x),e.Path+" fixed width");Assert.That(r.rect.height,Is.EqualTo(prior.Size.y),e.Path+" fixed height");
                                if(e.Role!="FixedBoxY")Assert.That(parent.rect.width,Is.EqualTo(prior.Parent.x),e.Path+" owner width");
                                Assert.That(parent.rect.height,Is.EqualTo(prior.Parent.y),e.Path+" owner height");
                            }
                            else stable.Add(e.Id,(r.rect.size,parent.rect.size));
                            if(e.Role=="FixedBoxY"){Assert.That(r.anchorMin.x,Is.EqualTo(.5f));Assert.That(r.anchorMax.x,Is.EqualTo(.5f));}
                            rows.Add(Record(e,r,state,viewport,surface));
                        }
                        foreach(var e in boundaries)guards.Add(Record(e,(RectTransform)At(instance.transform,e.Address),state,viewport,surface));
                        if(state=="FormationActions")for(int i=0;i<4;i++)
                        {
                            var seat=overlay.Require<RectTransform>("seat"+i);var other=overlay.Require<RectTransform>("seat"+((i+1)%4));
                            Assert.That(((RectTransform)seat.parent).pivot,Is.EqualTo(Vector2.one*.5f));Assert.That(((RectTransform)other.parent).pivot,Is.EqualTo(Vector2.one*.5f));
                            string Key(string id)=>id+":"+state+":"+viewport.x+":"+viewport.y;
                            string Id(RectTransform r)=>Reference(PrefabUtility.GetCorrespondingObjectFromOriginalSource(r)).Split(':')[1];
                            Vector3 Centre(JToken box){var sum=Vector3.zero;foreach(var q in box["world"])sum+=new Vector3(q[0].Value<float>(),q[1].Value<float>(),q[2].Value<float>());return sum*.25f;}
                            var worldDelta=Centre(oldRows[Key(Id(other))]["parent"])-Centre(oldRows[Key(Id(seat))]["parent"]);
                            // Exact origin-plus-parent-space-delta primitive used by PickPosition/AnimateSeats.
                            var delta=(Vector2)seat.parent.InverseTransformVector(other.parent.position-seat.parent.position);var origin=seat.anchoredPosition;
                            try
                            {
                                foreach(float t in new[]{0f,.25f,.5f,1f})
                                {
                                    float factor=1-Mathf.SmoothStep(0,1,t);seat.anchoredPosition=origin+delta*factor;
                                    foreach(var e in entries)
                                    {
                                        var r=(RectTransform)At(instance.transform,e.Address);if(r!=seat&&!r.IsChildOf(seat))continue;
                                        var prior=oldRows[Key(e.Id)];var current=Measure(r,surface,viewport);
                                        for(int corner=0;corner<4;corner++)
                                        {
                                            var q=prior["rect"]["world"][corner];var expected=new Vector3(q[0].Value<float>(),q[1].Value<float>(),q[2].Value<float>())+worldDelta*factor;
                                            var v=current["world"][corner];var actual=new Vector3(v[0].Value<float>(),v[1].Value<float>(),v[2].Value<float>());
                                            Assert.That(Vector3.Distance(actual,expected),Is.LessThanOrEqualTo(.003f),e.Id+" writer rebase t="+t);
                                        }
                                        movements.Add(new JObject{["id"]=e.Id,["width"]=viewport.x,["height"]=viewport.y,["t"]=t,["rect"]=current});
                                    }
                                }
                            }
                            finally{seat.anchoredPosition=origin;}
                        }
                    }
                }
                finally{if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(surface.gameObject);}
            }
            Assert.That(rows.Count,Is.EqualTo(936));Assert.That(guards.Count,Is.EqualTo(168));Assert.That(stable.Count,Is.EqualTo(78));Assert.That(movements.Count,Is.EqualTo(128));foreach(var p in pins.Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value));
            Directory.CreateDirectory(output);var data=new JObject{["status"]="CapturedActualTowerFixedOwnersNoRendering",["sourceHashes"]=pins,["rows"]=rows,["boundaries"]=guards,["movementSamples"]=movements,
                ["savedSources"]=new JArray(entries.Select(e=>new JObject{["id"]=e.Id,["role"]=e.Role,["path"]=e.Path,["parent"]=Reference(e.Source.parent),["rect"]=Saved(e.Source),["state"]=State(e.Source)})),
                ["scope"]="Actual full ArenaTower View.Attach/Validate, four positive height-match surfaces, controlled formation actions/history/rename visibility. Native layout completed; media disabled, no Binder.Open/network/actors/input/font mesh/PNG. Sixteen previously captured actor/raw roles promoted to migration; original62 geometry regressed. Fourteen outer-slot/Input boundaries remain raw-exact. Exact parent-space origin+delta/SmoothStep primitive is sampled and checked against original actor/child worldquad; actual OS input/animation playback is not claimed."};
            File.WriteAllText(Path.Combine(output,"Geometry.json"),data.ToString());
            string before=Environment.GetEnvironmentVariable("ASTRAL_TOWER_SEAT_BEFORE");if(!string.IsNullOrEmpty(before)){var delta=Compare(JObject.Parse(File.ReadAllText(before)),data);delta["beforeSHA"]=Hash(before);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());}
        }
        static JObject Record(Entry e,RectTransform r,string state,Vector2Int viewport,RectTransform surface)=>new JObject{["id"]=e.Id,["role"]=e.Role,["path"]=e.Path,["mode"]=state,["width"]=viewport.x,["height"]=viewport.y,["rect"]=Measure(r,surface,viewport),["parent"]=Measure((RectTransform)r.parent,surface,viewport),["state"]=State(r),["actualAnchors"]=Saved(r)};
        static Entry[] Resolve(GameObject source,JObject scope)
        {
            string guid=AssetDatabase.AssetPathToGUID(Page);var by=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());
            return ((JArray)scope["candidates"]).Select(x=>{string id=(string)x["id"];Assert.That(by.TryGetValue(guid+":"+id,out var found),Is.True);Assert.That(found.Length,Is.EqualTo(1));return new Entry{Id=id,Path=(string)x["path"],Role=(string)x["role"],Source=found[0],Address=Address(source.transform,found[0])};}).ToArray();
        }
        static JObject Compare(JObject a,JObject b)
        {
            int axes=0;float maximum=0;
            void Exact(JToken x,JToken y,string p){Assert.That(x==null,Is.EqualTo(y==null),p);if(x==null)return;if(x.Type==JTokenType.Float||x.Type==JTokenType.Integer){Assert.That(y.Value<float>(),Is.EqualTo(x.Value<float>()),p);return;}if(x is JObject o){Assert.That(((JObject)y).Properties().Select(v=>v.Name),Is.EquivalentTo(o.Properties().Select(v=>v.Name)));foreach(var v in o.Properties())Exact(v.Value,y[v.Name],p+"/"+v.Name);return;}if(x is JArray r){Assert.That(y.Count(),Is.EqualTo(r.Count));for(int i=0;i<r.Count;i++)Exact(r[i],y[i],p+"/"+i);return;}Assert.That(JToken.DeepEquals(x,y),Is.True,p);}
            void V(JToken x,JToken y,string p){var d=new Vector3();Assert.That(x.Count(),Is.EqualTo(y.Count()));for(int i=0;i<x.Count();i++){d[i]=y[i].Value<float>()-x[i].Value<float>();axes++;}maximum=Mathf.Max(maximum,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),p);}
            void Box(JToken x,JToken y,string p){V(x["size"],y["size"],p+"/size");Exact(x["scale"],y["scale"],p+"/scale");foreach(string f in new[]{"world","relative"})for(int i=0;i<4;i++)V(x[f][i],y[f][i],p+"/"+f);}
            string Key(JToken x)=>x["id"]+":"+x["mode"]+":"+x["width"]+":"+x["height"];
            foreach(string f in new[]{"rows","boundaries"})
            {
                var old=((JArray)a[f]).ToDictionary(Key);var current=((JArray)b[f]).ToDictionary(Key);Assert.That(current.Keys,Is.EquivalentTo(old.Keys));
                foreach(var p in old){var x=p.Value;var y=current[p.Key];Box(x["rect"],y["rect"],p.Key);Box(x["parent"],y["parent"],p.Key+"/parent");Exact(x["state"],y["state"],p.Key+"/state");
                    if(f=="rows"){var r=y["actualAnchors"];Assert.That(Axis(r["min"][0].Value<float>(),r["max"][0].Value<float>())&&Axis(r["min"][1].Value<float>(),r["max"][1].Value<float>()),Is.True,p.Key);}
                    else Exact(x["actualAnchors"],y["actualAnchors"],p.Key+"/unchanged writer vectors");}
            }
            var original=((JArray)a["savedSources"]).ToDictionary(x=>(string)x["id"]);foreach(var x in b["savedSources"]){var old=original[(string)x["id"]];foreach(string f in new[]{"state","parent"})Exact(old[f],x[f],"Saved/"+f);foreach(string f in new[]{"pivot","scale","rotation"})Exact(old["rect"][f],x["rect"][f],"Saved/"+f);}
            foreach(var pin in ((JObject)a["sourceHashes"]).Properties())if(pin.Name!=Page)Exact(pin.Value,b["sourceHashes"][pin.Name],"Pin");
            return new JObject{["passed"]=true,["rows"]=936,["boundaries"]=168,["axes"]=axes,["maximumDistance"]=maximum,["tolerance"]=.003f};
        }
        static JObject State(RectTransform r)
        {
            var j=new JObject{["activeSelf"]=r.gameObject.activeSelf,["activeInHierarchy"]=r.gameObject.activeInHierarchy};var button=r.GetComponent<GameButton>();var image=r.GetComponent<Image>();var text=r.GetComponent<GameText>();
            if(button)j["button"]=new JObject{["enabled"]=button.enabled,["interactable"]=button.interactable,["raycast"]=button.targetGraphic&&button.targetGraphic.raycastTarget};
            if(image)j["image"]=new JObject{["enabled"]=image.enabled,["sprite"]=Reference(image.sprite),["color"]=new JArray(image.color.r,image.color.g,image.color.b,image.color.a),["type"]=image.type.ToString(),["aspect"]=image.preserveAspect};
            if(text)j["text"]=new JObject{["value"]=text.text,["font"]=Reference(text.font),["material"]=Reference(text.fontSharedMaterial),["size"]=text.fontSize,["style"]=text.fontStyle.ToString()};return j;
        }
        static JObject Saved(RectTransform r)=>new JObject{["min"]=new JArray(r.anchorMin.x,r.anchorMin.y),["max"]=new JArray(r.anchorMax.x,r.anchorMax.y),["position"]=new JArray(r.anchoredPosition.x,r.anchoredPosition.y),["size"]=new JArray(r.sizeDelta.x,r.sizeDelta.y),["pivot"]=new JArray(r.pivot.x,r.pivot.y),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w)};
        static JObject Measure(RectTransform r,Transform surface,Vector2Int viewport){var c=new Vector3[4];r.GetWorldCorners(c);return new JObject{["size"]=new JArray(r.rect.width,r.rect.height),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["world"]=new JArray(c.Select(p=>new JArray(p.x+viewport.x*.5f,p.y+viewport.y*.5f,p.z))),["relative"]=new JArray(c.Select(p=>{var v=surface.InverseTransformPoint(p);return new JArray(v.x,v.y,v.z);} ))};}
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static string Reference(Object value)=>!value?"null":AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)?guid+":"+id:value.GetType().Name+":"+value.name;
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){Assert.That(node,Is.Not.Null);a.Push(node.GetSiblingIndex());}return a.ToArray();}
        static Transform At(Transform root,int[] a){foreach(int i in a)root=root.GetChild(i);return root;}
        static string Hash(string path){using var s=SHA256.Create();return BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
