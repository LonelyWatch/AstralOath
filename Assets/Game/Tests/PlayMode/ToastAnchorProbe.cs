#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ToastAnchorProbe
    {
        const string Source="Assets/Game/Common/Res/Prefab/GameToast.prefab";
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        sealed class Entry{internal string Asset;internal GameObject Root;internal Dictionary<string,int[]> Addresses;}
        sealed class Fixture:IDisposable
        {
            internal Entry Entry;internal RectTransform Host,Root;internal GameToast View;internal GameToastBinder Binder;internal BindingScope Owner=new BindingScope(System.Threading.CancellationToken.None);internal double StartedBefore,StartedAfter;internal float Rise;internal Vector2 LastMotion;
            internal Fixture(Entry e,RectTransform surface,Vector2 size)
            {
                Entry=e;Host=(RectTransform)new GameObject("ToastAnchorHost",typeof(RectTransform)).transform;Host.SetParent(surface,false);Host.anchorMin=Host.anchorMax=Vector2.one*.5f;Host.sizeDelta=size;Root=(RectTransform)Object.Instantiate(e.Root,Host,false).transform;View=GameToast.ForInstance(Root.gameObject);View.Sound.enabled=false;foreach(var c in Root.GetComponentsInChildren<Canvas>(true))c.enabled=false;LayoutRebuilder.ForceRebuildLayoutImmediate(Host);Canvas.ForceUpdateCanvases();Binder=new GameToastBinder(View);
            }
            internal Vector2 Rest=>(Vector2)typeof(GameToastBinder).GetField("rest",Hidden).GetValue(Binder);
            internal void Show(string text){Rise=View.Content.rect.height*(30f/140f);StartedBefore=Time.realtimeSinceStartupAsDouble;Binder.Show(text,Owner);StartedAfter=Time.realtimeSinceStartupAsDouble;}
            public void Dispose(){Binder.Hide();Owner.Dispose();Object.DestroyImmediate(Host.gameObject);}
        }
        static JObject Scope()=>JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_TOAST_ANCHOR_SCOPE")));
        [Test]public void SharedThreeToastRolesUseStandardAxesAcrossSevenSavedEntries()
        {var scope=Scope();var entries=Entries(scope);int count=0;foreach(var e in entries)foreach(string id in scope["roles"].Values<string>()){count++;var r=(RectTransform)At(e.Root.transform,e.Addresses[id]);Assert.That(Canonical(r),Is.True,e.Asset+"/"+id);}Assert.That(count,Is.EqualTo(21));}
        [UnityTest,Timeout(180000)]public IEnumerator ObserveOriginalToastClockWriterAtRestReplacementAndResize()
        {
            Assert.That(Application.isPlaying,Is.True);string output=Environment.GetEnvironmentVariable("ASTRAL_TOAST_ANCHOR_PROBE"),scopeFile=Environment.GetEnvironmentVariable("ASTRAL_TOAST_ANCHOR_SCOPE").Replace('\\','/');Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=Scope();var entries=Entries(scope);var pins=new JObject{[scopeFile]=Hash(scopeFile)};foreach(var e in entries)foreach(string p in new[]{e.Asset,e.Asset+".meta"})pins[p]=Hash(p);var saved=new JArray(entries.Select(SavedEntry));var rows=new JArray();var frames=new JArray();var initialSounds=Object.FindObjectsOfType<UiAudioPlayback>().ToHashSet();var surface=(RectTransform)new GameObject("ToastAnchorSurface",typeof(RectTransform),typeof(Canvas)).transform;surface.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;surface.GetComponent<Canvas>().enabled=false;var fixtures=new List<Fixture>();
            try
            {
                foreach(var size in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1080)})
                {
                    float scale=size.y/1080f;var logical=new Vector2(size.x/scale,1080);surface.sizeDelta=logical;surface.localScale=new Vector3(scale,scale,1);foreach(var e in entries)fixtures.Add(new Fixture(e,surface,logical));
                    foreach(var f in fixtures)Capture(f,"Hidden",size,rows,frames,surface,false);
                    foreach(var f in fixtures){f.Show("已保存");Capture(f,"Entry",size,rows,frames,surface,true);}
                    while(Time.realtimeSinceStartupAsDouble<fixtures.Max(f=>f.StartedAfter)+.32)yield return null;
                    foreach(var f in fixtures)Capture(f,"Hold",size,rows,frames,surface,false);
                    foreach(var f in fixtures){f.Show("再次保存");Capture(f,"ReplaceEntry",size,rows,frames,surface,true);f.LastMotion=f.Rest-f.View.Content.anchoredPosition;}
                    foreach(var f in fixtures){f.Host.sizeDelta=new Vector2(logical.x*.78f,logical.y*.8f);LayoutRebuilder.ForceRebuildLayoutImmediate(f.Host);Canvas.ForceUpdateCanvases();Assert.That(Vector2.Distance(f.LastMotion,f.Rest-f.View.Content.anchoredPosition),Is.LessThanOrEqualTo(.003f),"A resize must preserve the actual in-flight displacement, not reset the animation to a static point");Capture(f,"ResizeEntry",size,rows,frames,surface,true);}
                    while(Time.realtimeSinceStartupAsDouble<fixtures.Max(f=>f.StartedAfter)+.32)yield return null;
                    foreach(var f in fixtures)Capture(f,"HoldResized",size,rows,frames,surface,false);
                    while(Time.realtimeSinceStartupAsDouble<fixtures.Max(f=>f.StartedAfter)+1.4)yield return null;
                    foreach(var f in fixtures)Capture(f,"Fade",size,rows,frames,surface,false);
                    while(Time.realtimeSinceStartupAsDouble<fixtures.Max(f=>f.StartedAfter)+1.84)yield return null;
                    foreach(var f in fixtures){Capture(f,"AutoHidden",size,rows,frames,surface,false);f.Owner.Dispose();}
                    yield return null;foreach(var f in fixtures)Capture(f,"CancelHidden",size,rows,frames,surface,false);
                    Assert.That(Object.FindObjectsOfType<UiAudioPlayback>().Where(x=>!initialSounds.Contains(x)),Is.Empty,"Disabled settings invokes original Play early-exit; no new playback may be created");foreach(var f in fixtures)f.Dispose();fixtures.Clear();
                }
            }
            finally{foreach(var f in fixtures)f.Dispose();Object.DestroyImmediate(surface.gameObject);}
            foreach(var pin in pins.Properties())Assert.That(Hash(pin.Name),Is.EqualTo((string)pin.Value),pin.Name);Assert.That(rows.Count,Is.EqualTo(1260));Assert.That(frames.Count,Is.EqualTo(252));Directory.CreateDirectory(output);var result=new JObject{["status"]="ActualOriginalToastShowReplaceResizeClockAndRestGeometry",["sourceHashes"]=pins,["savedEntries"]=saved,["rows"]=rows,["frames"]=frames,["soundPlaybacksCreated"]=0,["scope"]="7savedToastGUID/physicalRootfullfill contracts+3roles=>21. RealShow/Hide/replace/autohide,4ratios,simultaneous7smallsubtrees under provenequivalentfullpageparents. AudioSource.enabled=false hits originalPlayearlyexit. NoAPI/business/fullpage-model/fontmesh/PNG. Entry frames retain actual AP/clock/rise and measured displacement; only measured animation translation removed for common-rest geometric comparison. Steady/Hidden/Fade phases compare actualworldquads. No runtime clock or writer patched."};File.WriteAllText(Path.Combine(output,"Geometry.json"),result.ToString());string before=Environment.GetEnvironmentVariable("ASTRAL_TOAST_ANCHOR_BEFORE");if(!string.IsNullOrEmpty(before))File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),Compare(JObject.Parse(File.ReadAllText(before)),result).ToString());
        }
        static Entry[] Entries(JObject scope)
        {
            var expected=AssetDatabase.LoadAssetAtPath<GameObject>(Source);string guid=AssetDatabase.AssetPathToGUID(Source);var entries=new List<Entry>();foreach(var d in scope["entries"])
            {
                string path=(string)d["asset"];var page=AssetDatabase.LoadAssetAtPath<GameObject>(path);GameObject toast;if(path==Source)toast=page;else{var matches=page.GetComponentsInChildren<BindingMap>(true).Where(m=>Origin(m.transform)==Reference(expected.transform)).ToArray();Assert.That(matches.Length,Is.EqualTo(1),path);toast=matches[0].gameObject;Assert.That(toast.transform.parent,Is.SameAs(page.transform));}
                var root=(RectTransform)toast.transform;Assert.That(Origin(root),Is.EqualTo(Reference(expected.transform)));Assert.That(root.anchorMin,Is.EqualTo(Vector2.zero));Assert.That(root.anchorMax,Is.EqualTo(Vector2.one));Assert.That(root.sizeDelta,Is.EqualTo(Vector2.zero));Assert.That(root.anchoredPosition,Is.EqualTo(Vector2.zero));Assert.That(root.localScale,Is.EqualTo(Vector3.one));
                var map=toast.GetComponent<BindingMap>();map.Validate();var content=map.Require<RectTransform>("content");var notice=content.GetComponentInChildren<AspectRatioFitter>(true);Assert.That(notice,Is.Not.Null);Assert.That(notice.aspectMode,Is.EqualTo(AspectRatioFitter.AspectMode.FitInParent));Assert.That(notice.aspectRatio,Is.EqualTo(624f/140f));
                var addresses=new Dictionary<string,int[]>{{"root",Array.Empty<int>()},{"notice",Address(toast.transform,notice.transform)}};foreach(string id in scope["roles"].Values<string>()){var found=toast.GetComponentsInChildren<RectTransform>(true).Where(r=>Origin(r)==guid+":"+id).ToArray();Assert.That(found.Length,Is.EqualTo(1),path+id);addresses.Add(id,Address(toast.transform,found[0]));}Assert.That(At(root,addresses["6752118998972040865"]),Is.SameAs(content));entries.Add(new Entry{Asset=path,Root=toast,Addresses=addresses});
            }Assert.That(entries.Count,Is.EqualTo(7));return entries.ToArray();
        }
        static JObject SavedEntry(Entry e)=>new JObject{["asset"]=e.Asset,["rootOrigin"]=Origin(e.Root.transform),["directParent"]=e.Root.transform.parent?Reference(e.Root.transform.parent):"DetachedSource",["map"]=Map(e.Root.GetComponent<BindingMap>()),["roles"]=new JArray(e.Addresses.Select(p=>{var r=(RectTransform)At(e.Root.transform,p.Value);return new JObject{["id"]=p.Key,["address"]=new JArray(p.Value),["reference"]=Reference(r),["origin"]=Origin(r),["saved"]=Saved(r),["state"]=State(r)};}))};
        static void Capture(Fixture f,string phase,Vector2Int size,JArray rows,JArray frames,RectTransform surface,bool moving)
        {
            Canvas.ForceUpdateCanvases();var motion=f.Rest-f.View.Content.anchoredPosition;double time=Time.realtimeSinceStartupAsDouble;bool hidden=phase=="Hidden"||phase=="AutoHidden"||phase=="CancelHidden";Assert.That(f.Root.gameObject.activeSelf,Is.EqualTo(!hidden),phase);Assert.That(f.View.Sound.enabled||f.View.Sound.isPlaying,Is.False);
            if(moving){Assert.That(motion.x,Is.EqualTo(0));Assert.That(motion.y,Is.InRange(f.Rise*.95f,f.Rise*1.001f));Assert.That(f.View.Opacity.alpha,Is.EqualTo(1));}else{Assert.That(motion.sqrMagnitude,Is.LessThanOrEqualTo(.000009f),phase+" actual original writer at its fixed rest");if(phase=="Fade")Assert.That(f.View.Opacity.alpha,Is.InRange(.001f,.999f));else Assert.That(f.View.Opacity.alpha,Is.EqualTo(1));}
            var correction=f.View.Content.parent.TransformVector(new Vector3(motion.x,motion.y,0));foreach(var p in f.Entry.Addresses){var r=(RectTransform)At(f.Root,p.Value);rows.Add(new JObject{["asset"]=f.Entry.Asset,["id"]=p.Key,["phase"]=phase,["width"]=size.x,["height"]=size.y,["moving"]=moving,["actual"]=Box(r,surface,size,Vector3.zero),["restEquivalent"]=Box(r,surface,size,p.Key=="root"?Vector3.zero:correction),["parent"]=Box((RectTransform)r.parent,surface,size,p.Key=="root"||p.Key=="6752118998972040865"?Vector3.zero:correction),["saved"]=Saved(r),["state"]=State(r)});}
            frames.Add(new JObject{["asset"]=f.Entry.Asset,["phase"]=phase,["width"]=size.x,["height"]=size.y,["actualClock"]=time,["showBefore"]=f.StartedBefore,["showAfter"]=f.StartedAfter,["rest"]=new JArray(f.Rest.x,f.Rest.y),["position"]=new JArray(f.View.Content.anchoredPosition.x,f.View.Content.anchoredPosition.y),["motion"]=new JArray(motion.x,motion.y),["riseCapturedByRealShow"]=f.Rise,["rootActive"]=f.Root.gameObject.activeSelf,["alpha"]=f.View.Opacity.alpha,["message"]=f.View.Message.text,["audioEnabled"]=f.View.Sound.enabled,["audioPlaying"]=f.View.Sound.isPlaying});
        }
        static JObject Compare(JObject a,JObject b)
        {
            int axes=0;float max=0;void Vec(JToken x,JToken y,string p){Assert.That(x.Count(),Is.EqualTo(y.Count()));var d=new Vector3();for(int i=0;i<x.Count();i++){d[i]=y[i].Value<float>()-x[i].Value<float>();axes++;}max=Mathf.Max(max,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),p);}
            void R(JToken x,JToken y,string p){Vec(x["size"],y["size"],p);Exact(x["scale"],y["scale"],p);foreach(string f in new[]{"world","relative"})for(int i=0;i<4;i++)Vec(x[f][i],y[f][i],p+f);}
            string Key(JToken x)=>x["asset"]+":"+x["id"]+":"+x["phase"]+":"+x["width"]+":"+x["height"];var old=a["rows"].ToDictionary(Key);Assert.That(b["rows"].Count(),Is.EqualTo(old.Count));foreach(var y in b["rows"]){var x=old[Key(y)];Exact(x["state"],y["state"],Key(y));Exact(x["moving"],y["moving"],Key(y));R(x["restEquivalent"],y["restEquivalent"],Key(y)+"/rest");R(x["parent"],y["parent"],Key(y)+"/parent");if(!y["moving"].Value<bool>())R(x["actual"],y["actual"],Key(y)+"/actual");if(y["id"].ToString()!="root"&&y["id"].ToString()!="notice")for(int i=0;i<2;i++)Assert.That(Axis(y["saved"]["min"][i].Value<float>(),y["saved"]["max"][i].Value<float>()),Is.True);}
            Assert.That(a["savedEntries"].Count(),Is.EqualTo(b["savedEntries"].Count()));foreach(var y in b["savedEntries"]){var x=a["savedEntries"].Single(v=>(string)v["asset"]==(string)y["asset"]);foreach(string f in new[]{"rootOrigin","directParent","map"})Exact(x[f],y[f],f);foreach(var q in y["roles"]){var p=x["roles"].Single(v=>(string)v["id"]==(string)q["id"]);foreach(string f in new[]{"reference","origin","address","state"})Exact(p[f],q[f],f);foreach(string f in new[]{"pivot","scale","rotation"})Exact(p["saved"][f],q["saved"][f],f);}}
            Exact(a["soundPlaybacksCreated"],b["soundPlaybacksCreated"],"NoSound");return new JObject{["passed"]=true,["rows"]=old.Count,["axes"]=axes,["maximumDistance"]=max,["tolerance"]=.003f,["boundary"]="Steady/hidden/fadeactualworldquads; entry actualsamples retained and measuredanimationtranslationremoved for common-rest phase geometry only. Resizeinflightmotion strictindependentguard. No fabricated identical-clock claim."};
        }
        static JObject Box(RectTransform r,Transform surface,Vector2Int viewport,Vector3 correction){var c=new Vector3[4];r.GetWorldCorners(c);return new JObject{["size"]=new JArray(r.rect.width,r.rect.height),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["world"]=new JArray(c.Select(p=>new JArray(p.x+correction.x+viewport.x*.5f,p.y+correction.y+viewport.y*.5f,p.z+correction.z))),["relative"]=new JArray(c.Select(p=>{var v=surface.InverseTransformPoint(p+correction);return new JArray(v.x,v.y,v.z);}))};}
        static JObject Saved(RectTransform r)=>new JObject{["min"]=new JArray(r.anchorMin.x,r.anchorMin.y),["max"]=new JArray(r.anchorMax.x,r.anchorMax.y),["size"]=new JArray(r.sizeDelta.x,r.sizeDelta.y),["position"]=new JArray(r.anchoredPosition.x,r.anchoredPosition.y),["pivot"]=new JArray(r.pivot.x,r.pivot.y),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w)};
        static JObject State(RectTransform r){var j=new JObject();var t=r.GetComponent<GameText>();var image=r.GetComponent<Image>();if(t)j["text"]=new JObject{["font"]=Reference(t.font),["material"]=Reference(t.fontSharedMaterial),["size"]=t.fontSize,["style"]=t.fontStyle.ToString(),["color"]=new JArray(t.color.r,t.color.g,t.color.b,t.color.a)};if(image)j["image"]=new JObject{["sprite"]=Reference(image.sprite),["color"]=new JArray(image.color.r,image.color.g,image.color.b,image.color.a),["type"]=image.type.ToString(),["aspect"]=image.preserveAspect};var fit=r.GetComponent<AspectRatioFitter>();if(fit)j["fit"]=new JObject{["enabled"]=fit.enabled,["mode"]=fit.aspectMode.ToString(),["ratio"]=fit.aspectRatio};return j;}
        static JArray Map(BindingMap map){var list=new SerializedObject(map).FindProperty("entries");var a=new JArray();for(int i=0;i<list.arraySize;i++){var e=list.GetArrayElementAtIndex(i);var v=e.FindPropertyRelative("component").objectReferenceValue;var t=v is GameObject go?go.transform:((Component)v).transform;a.Add(new JObject{["key"]=e.FindPropertyRelative("key").stringValue,["type"]=v.GetType().FullName,["address"]=new JArray(Address(map.transform,t))});}return a;}
        static void Exact(JToken a,JToken b,string p){Assert.That(a==null,Is.EqualTo(b==null),p);if(a==null)return;if(a.Type==JTokenType.Float||a.Type==JTokenType.Integer){Assert.That(a.Value<float>(),Is.EqualTo(b.Value<float>()),p);return;}if(a is JObject o){Assert.That(((JObject)b).Properties().Select(x=>x.Name),Is.EquivalentTo(o.Properties().Select(x=>x.Name)));foreach(var x in o.Properties())Exact(x.Value,b[x.Name],p+x.Name);return;}if(a is JArray r){Assert.That(r.Count,Is.EqualTo(b.Count()));for(int i=0;i<r.Count;i++)Exact(r[i],b[i],p+i);return;}Assert.That(JToken.DeepEquals(a,b),Is.True,p);}
        static string Reference(Object o)=>!o?"null":AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string g,out long id)?g+":"+id:o.GetType().Name+":"+o.name;static string Origin(Object o){var p=PrefabUtility.GetCorrespondingObjectFromOriginalSource(o);return Reference(p?p:o);}static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){Assert.That(node,Is.Not.Null);a.Push(node.GetSiblingIndex());}return a.ToArray();}static Transform At(Transform r,int[] a){foreach(int i in a)r=r.GetChild(i);return r;}
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);static string Hash(string path){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
