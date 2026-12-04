#if UNITY_EDITOR
using System;
using System.Collections;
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
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    public sealed class AttendanceProbe
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/MerurinAttendance.prefab";
        const string Day="Assets/Game/Modules/Home/Res/Prefab/MerurinAttendanceDay.prefab";
        const string Art="Assets/Game/Modules/Home/Res/Attendance/MerurinAttendanceArt.asset";
        sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"GeometryOnly";public event Action TextChanged{add{}remove{}}
            public void SelectText(string x){}public void SelectVoice(string x){}public string Resolve(string x)=>x=="attendance.day"?"第{0}天":x=="attendance.streak"?"连续签到 {0}天":x=="attendance.collected"?"{0}/{1}":"签到";
        }
        sealed class Entry{internal string Id;internal RectTransform Source;internal int[] Address;}
        static JObject Scope()=>JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_ATTEND_PAGE_SCOPE")));
        [Test]public void SavedEightPageAndTwentyEightDayPlacementsHaveStandardAxes()
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);foreach(var e in Own(source,Scope()))Assert.That(Canonical(e.Source),Is.True,e.Id);var map=source.GetComponent<BindingMap>();foreach(int i in Enumerable.Range(1,28))Assert.That(Canonical((RectTransform)map.Require<BindingMap>("day"+i).transform),Is.True,"Day"+i);
        }
        [UnityTest,Timeout(180000)]public IEnumerator MeasureActualSilentBinderCalendarAndIndependentDayPrototype()
        {
            Assert.That(Application.isPlaying,Is.True);string output=Environment.GetEnvironmentVariable("ASTRAL_ATTEND_PAGE_PROBE"),scopeFile=Environment.GetEnvironmentVariable("ASTRAL_ATTEND_PAGE_SCOPE").Replace('\\','/');Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var definition=Scope();var pageSource=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var daySource=AssetDatabase.LoadAssetAtPath<GameObject>(Day);var art=AssetDatabase.LoadAssetAtPath<MerurinAttendanceArt>(Art);var locale=new Labels();Assert.That(locale.VoiceLocale,Is.Not.EqualTo(art.voiceLocale).IgnoreCase);
            var own=Own(pageSource,definition);var sourceMap=pageSource.GetComponent<BindingMap>();var dayRects=daySource.GetComponentsInChildren<RectTransform>(true).ToDictionary(Original);Assert.That(dayRects.Count,Is.EqualTo(9));
            Assert.That(Hash(scopeFile),Is.EqualTo("f0ad7f0de35aba0c9c5963523eb88638dcd68f22ea8c958995f0b62eb9f3f5df"),"Original frozen scope");
            string originalBefore=Environment.GetEnvironmentVariable("ASTRAL_ATTEND_PAGE_BEFORE");bool after=!string.IsNullOrEmpty(originalBefore);
            if(after){Assert.That(Hash(originalBefore),Is.EqualTo("1e51f27be994b1932019502a137fd693a0429f6b0bc6a6c470fa0218ba2788cf"),"Original4384 baseline must remain exact");Assert.That((string)JObject.Parse(File.ReadAllText(originalBefore))["sourceHashes"][Page],Is.EqualTo((string)definition["sourceHashes"][Page]));}
            var pins=new JObject();foreach(string p in new[]{Page,Page+".meta",Day,Day+".meta",Art}){pins[p]=Hash(p);string accepted=p==Page&&after?"6f23e4a45a0c7987ef6d34eb20bccd8dc4a7e100a2949afe2adad604fcfdfd4e":(string)definition["sourceHashes"][p];Assert.That((string)pins[p],Is.EqualTo(accepted),p+" must match its explicit Before/After source contract");}pins[scopeFile]=Hash(scopeFile);var rows=new JArray();var frames=new JArray();var zero=new JArray();var savedOwn=new JArray(own.Select(e=>new JObject{["id"]=e.Id,["reference"]=Reference(e.Source),["parent"]=Reference(e.Source.parent),["rect"]=Saved(e.Source),["state"]=State(e.Source)}));var savedPlacements=new JArray();var uniqueCells=new HashSet<BindingMap>();
            for(int i=1;i<=28;i++){var cell=sourceMap.Require<BindingMap>("day"+i);Assert.That(uniqueCells.Add(cell),Is.True);var rt=(RectTransform)cell.transform;Assert.That(Original(rt),Is.EqualTo(Original((RectTransform)daySource.transform)));var d=definition["dayPlacements"].Single(x=>(string)x["binding"]=="day"+i);var handle=PrefabUtility.GetPrefabInstanceHandle(cell.gameObject);savedPlacements.Add(new JObject{["id"]="Day"+i,["reference"]=Reference(rt),["origin"]=Original(rt),["address"]=new JArray(Address(pageSource.transform,rt)),["handle"]=Reference(handle),["ledgerKey"]=d["key"].DeepClone(),["instanceChain"]=d["instanceChain"].DeepClone(),["parent"]=Reference(rt.parent),["rect"]=Saved(rt),["state"]=State(rt)});}
            var initialSounds=Object.FindObjectsOfType<UiAudioPlayback>().ToHashSet();
            foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1080)})
            {
                using var surface=new AnchorRenderScope(viewport);surface.Camera.enabled=false;var page=(GameObject)PrefabUtility.InstantiatePrefab(pageSource,surface.Root.transform);BindingScope opening=null;GameObject prototype=null;
                try
                {
                    page.SetActive(false);var view=new MerurinAttendance();typeof(UIBaseView).GetMethod("Attach",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,new object[]{page});var map=page.GetComponent<BindingMap>();map.Require<AudioSource>("audio").mute=true;
                    var first=(RectTransform)map.Require<BindingMap>("day1").transform;var paper=(RectTransform)first.parent;var composition=(RectTransform)paper.parent;var fitter=composition.GetComponent<AspectRatioFitter>();Assert.That(fitter,Is.Not.Null);Assert.That(fitter.enabled,Is.True);Assert.That(fitter.aspectMode,Is.EqualTo(AspectRatioFitter.AspectMode.FitInParent));Assert.That(fitter.aspectRatio,Is.EqualTo(16f/9f));
                    foreach(int claimed in new[]{0,1,14,28})
                    {
                        if(opening!=null){opening.Dispose();opening=null;yield return null;}if(prototype)Object.DestroyImmediate(prototype);
                        opening=new BindingScope(CancellationToken.None);var data=new AttendanceCalendar{serviceDay="2026-12-04",cycle=1,claimedDays=claimed,consecutiveDays=claimed,canClaim=claimed<28,rewards=Enumerable.Range(1,28).Select(i=>new AttendanceReward{day=i,itemId="GeometryReward"+i,name="量测奖励",description="量测奖励说明",icon=SourceAssetKey.Of(art.icons[(i-1)%art.icons.Length]),quantity=i%3==0?100000:i%3==1?1:10,rarity=1+(i%art.itemBackgrounds.Length)}).ToArray()};
                        new MerurinAttendanceBinder().Open(view,data,art,locale,opening,()=>{},(_,__,___)=>{},false);Assert.That(map.Require<RawImage>("portrait").texture,Is.Not.Null,"Only the small real NPC is used by the actual Open; no model fixture substitutes its lifecycle.");
                        surface.Layer();Canvas.ForceUpdateCanvases();LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)page.transform);yield return null;Canvas.ForceUpdateCanvases();LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)page.transform);yield return null;Canvas.ForceUpdateCanvases();
                        float width=Mathf.Min(((RectTransform)page.transform).rect.width,((RectTransform)page.transform).rect.height*16f/9f);Assert.That(composition.rect.width,Is.EqualTo(width).Within(.003f));Assert.That(composition.rect.height,Is.EqualTo(width*9f/16f).Within(.003f));
                        foreach(var e in own)Add(rows,zero,"Own:"+e.Id,true,(RectTransform)At(page.transform,e.Address),surface,viewport,claimed,Reference(e.Source));
                        var stamps=new JArray();for(int i=1;i<=28;i++)
                        {
                            var cell=map.Require<BindingMap>("day"+i);Assert.That(cell.transform.parent,Is.SameAs(paper));Assert.That(cell.Require<GameObject>("stamp").activeSelf,Is.EqualTo(i<=claimed));Assert.That(cell.Require<GameText>("quantity").text,Is.EqualTo(data.rewards[i-1].quantity==1?"":data.rewards[i-1].quantity.ToString("N0",System.Globalization.CultureInfo.InvariantCulture)));
                            var members=cell.GetComponentsInChildren<RectTransform>(true);Assert.That(members.Length,Is.EqualTo(9));foreach(var member in members){string origin=Original(member);Assert.That(dayRects.ContainsKey(origin),Is.True,origin);Add(rows,zero,"Day"+i+"/"+origin,member==cell.transform,member,surface,viewport,claimed,origin);}stamps.Add(cell.Require<GameObject>("stamp").activeSelf);
                        }
                        var owner=AnchorRenderScope.Box(surface.Root.transform,"PrototypeOwner",first.rect.size,Vector2.zero);prototype=(GameObject)PrefabUtility.InstantiatePrefab(daySource,owner);var prototypeView=new MerurinAttendanceDay();typeof(UIBaseView).GetMethod("Attach",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(prototypeView,new object[]{prototype});var proto=prototype.GetComponent<BindingMap>();var day1=map.Require<BindingMap>("day1");foreach(string key in new[]{"day","quantity"})proto.Require<GameText>(key).text=day1.Require<GameText>(key).text;foreach(string key in new[]{"background","rewardIcon"})proto.Require<Image>(key).sprite=day1.Require<Image>(key).sprite;proto.Require<GameObject>("stamp").SetActive(day1.Require<GameObject>("stamp").activeSelf);
                        Canvas.ForceUpdateCanvases();LayoutRebuilder.ForceRebuildLayoutImmediate(owner);yield return null;Canvas.ForceUpdateCanvases();foreach(var member in prototype.GetComponentsInChildren<RectTransform>(true)){string origin=Original(member);Assert.That(dayRects.ContainsKey(origin),Is.True);Add(rows,zero,"Prototype/"+origin,false,member,surface,viewport,claimed,origin);}Assert.That(Vector2.Distance(((RectTransform)prototype.transform).rect.size,first.rect.size),Is.LessThanOrEqualTo(.003f));
                        foreach(var pair in new[]{("Composition",composition),("Paper",paper),("Page",(RectTransform)page.transform),("Confirm",(RectTransform)map.Require<GameButton>("confirm").transform),("Tooltip",map.Require<BindingMap>("itemTooltip").Require<RectTransform>("tooltipPanel"))})Add(rows,zero,"Boundary:"+pair.Item1,false,pair.Item2,surface,viewport,claimed,Original(pair.Item2));
                        Assert.That(page.GetComponentsInChildren<AudioSource>(true).All(a=>!a.isPlaying),Is.True);Assert.That(Object.FindObjectsOfType<UiAudioPlayback>().Where(x=>!initialSounds.Contains(x)),Is.Empty,"GeometryOnly voice and newlyClaimed=false must bypass every audio Play, not merely mute an active sound.");Assert.That(map.Require<MerurinClaimEffect>("claimEffect").enabled,Is.False);
                        frames.Add(new JObject{["width"]=viewport.x,["height"]=viewport.y,["claimed"]=claimed,["canClaim"]=data.canClaim,["stamps"]=stamps,["day1Size"]=new JArray(first.rect.width,first.rect.height),["composition"]=Rect(composition,surface),["paper"]=Rect(paper,surface),["audioPlaybacksCreated"]=0,["newlyClaimed"]=false});
                    }
                }
                finally{opening?.Dispose();if(prototype)Object.DestroyImmediate(prototype);Object.DestroyImmediate(page);}
                yield return null;
            }
            foreach(var p in pins.Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value),p.Name);Directory.CreateDirectory(output);var result=new JObject{["status"]="CapturedActualSilentAttendanceOpenAndNativeCalendarFit",["sourceHashes"]=pins,["rows"]=rows,["frames"]=frames,["zeroDiagnostics"]=zero,["savedOwn"]=savedOwn,["savedPlacements"]=savedPlacements,["savedDay"]=new JArray(dayRects.Select(p=>new JObject{["id"]=p.Key,["rect"]=Saved(p.Value),["state"]=State(p.Value)})),["scope"]="8own+28dayplacements.4ratiosx4committed-calendar snapshots through originalBinder.Open. NoAPI/realclaims/voicePlay/effect;smallrealNPC only. Independent prototype gets measuredday1bounds andcopiesactualBinder-resultmetadata. NativeDay8innerRects/ARF/Confirm/Tooltip areboundaries;sourceDay has0pendingroles andmustremainbyteexact. Node-only,noglyph/PNG/audio/actor-visualacceptance."};File.WriteAllText(Path.Combine(output,"Geometry.json"),result.ToString());Assert.That(rows.Count,Is.EqualTo(4384));Assert.That(zero.Count,Is.EqualTo(0));string before=Environment.GetEnvironmentVariable("ASTRAL_ATTEND_PAGE_BEFORE");if(!string.IsNullOrEmpty(before)){var delta=Compare(JObject.Parse(File.ReadAllText(before)),result);delta["beforeSHA"]=Hash(before);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());}
        }
        static Entry[] Own(GameObject source,JObject scope)
        {string guid=AssetDatabase.AssetPathToGUID(Page);var by=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());var entries=scope["own"].Select(x=>{string id=(string)x["id"];Assert.That(by.TryGetValue(guid+":"+id,out var matches),Is.True,id);Assert.That(matches.Length,Is.EqualTo(1));return new Entry{Id=id,Source=matches[0],Address=Address(source.transform,matches[0])};}).ToArray();Assert.That(entries.Length,Is.EqualTo(8));return entries;}
        static void Add(JArray rows,JArray zero,string id,bool target,RectTransform r,AnchorRenderScope surface,Vector2Int viewport,int claimed,string reference)
        {var p=(RectTransform)r.parent;if(r.rect.width<=0||r.rect.height<=0||p.rect.width<=0||p.rect.height<=0)zero.Add(new JObject{["id"]=id,["target"]=target,["width"]=viewport.x,["height"]=viewport.y,["claimed"]=claimed,["size"]=new JArray(r.rect.width,r.rect.height),["parent"]=new JArray(p.rect.width,p.rect.height)});rows.Add(new JObject{["id"]=id,["target"]=target,["reference"]=reference,["width"]=viewport.x,["height"]=viewport.y,["claimed"]=claimed,["rect"]=Rect(r,surface),["parent"]=Rect(p,surface),["actualAnchors"]=Saved(r),["state"]=State(r)});}
        static JObject Rect(RectTransform r,AnchorRenderScope s){var v=new Vector3[4];r.GetWorldCorners(v);return new JObject{["size"]=new JArray(r.rect.width,r.rect.height),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["world"]=new JArray(s.Corners(r).Select(p=>new JArray(p.x,p.y))),["relative"]=new JArray(v.Select(p=>{var q=s.Root.transform.InverseTransformPoint(p);return new JArray(q.x,q.y,q.z);}))};}
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static string Original(Object value){var origin=PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);return Reference(origin?origin:value);}
        static JObject Compare(JObject a,JObject b)
        {
            int axes=0;float maximum=0;void V(JToken x,JToken y,string path){var d=new Vector3();Assert.That(x.Count(),Is.EqualTo(y.Count()));for(int i=0;i<x.Count();i++){d[i]=y[i].Value<float>()-x[i].Value<float>();axes++;}maximum=Mathf.Max(maximum,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),path);}
            void Box(JToken x,JToken y,string path){V(x["size"],y["size"],path+"/size");Exact(x["scale"],y["scale"],path+"/scale");foreach(string f in new[]{"world","relative"})for(int i=0;i<4;i++)V(x[f][i],y[f][i],path+"/"+f);}
            string Key(JToken x)=>x["id"]+":"+x["width"]+":"+x["height"]+":"+x["claimed"];var old=a["rows"].ToDictionary(Key);var now=b["rows"].ToDictionary(Key);Assert.That(now.Keys,Is.EquivalentTo(old.Keys));foreach(var p in old){var x=p.Value;var y=now[p.Key];foreach(string f in new[]{"target","reference","state"})Exact(x[f],y[f],p.Key+f);Box(x["rect"],y["rect"],p.Key);Box(x["parent"],y["parent"],p.Key+"parent");if(y["target"].Value<bool>())Assert.That(Axis(y["actualAnchors"]["min"][0].Value<float>(),y["actualAnchors"]["max"][0].Value<float>())&&Axis(y["actualAnchors"]["min"][1].Value<float>(),y["actualAnchors"]["max"][1].Value<float>()),Is.True,p.Key);}
            foreach(string group in new[]{"savedOwn","savedPlacements"}){var saved=a[group].ToDictionary(x=>(string)x["id"]);foreach(var x in b[group]){var prior=saved[(string)x["id"]];foreach(var f in ((JObject)prior).Properties())if(f.Name!="rect")Exact(f.Value,x[f.Name],group+f.Name);foreach(string f in new[]{"pivot","scale","rotation"})Exact(prior["rect"][f],x["rect"][f],group+f);}}
            Exact(a["savedDay"],b["savedDay"],"OriginalDaySource");foreach(var p in ((JObject)a["sourceHashes"]).Properties())if(p.Name!=Page)Exact(p.Value,b["sourceHashes"][p.Name],p.Name);var oldFrames=a["frames"].ToDictionary(x=>x["width"]+":"+x["height"]+":"+x["claimed"]);foreach(var f in b["frames"]){var prior=oldFrames[f["width"]+":"+f["height"]+":"+f["claimed"]];foreach(string key in new[]{"canClaim","stamps","audioPlaybacksCreated","newlyClaimed"})Exact(prior[key],f[key],key);V(prior["day1Size"],f["day1Size"],"CellSize");Box(prior["composition"],f["composition"],"Composition");Box(prior["paper"],f["paper"],"Paper");}return new JObject{["passed"]=true,["rows"]=now.Count,["axes"]=axes,["maximumDistance"]=maximum,["tolerance"]=.003f};
        }
        static void Exact(JToken x,JToken y,string p){Assert.That(x==null,Is.EqualTo(y==null),p);if(x==null)return;if(x.Type==JTokenType.Float||x.Type==JTokenType.Integer){Assert.That(y.Value<float>(),Is.EqualTo(x.Value<float>()),p);return;}if(x is JObject o){Assert.That(((JObject)y).Properties().Select(v=>v.Name),Is.EquivalentTo(o.Properties().Select(v=>v.Name)));foreach(var v in o.Properties())Exact(v.Value,y[v.Name],p+"/"+v.Name);return;}if(x is JArray r){Assert.That(y.Count(),Is.EqualTo(r.Count));for(int i=0;i<r.Count;i++)Exact(r[i],y[i],p+"/"+i);return;}Assert.That(JToken.DeepEquals(x,y),Is.True,p);}
        static JObject State(RectTransform r)
        {
            var j=new JObject{["activeSelf"]=r.gameObject.activeSelf,["activeInHierarchy"]=r.gameObject.activeInHierarchy};var button=r.GetComponent<GameButton>();var image=r.GetComponent<Image>();var text=r.GetComponent<GameText>();
            if(button)j["button"]=new JObject{["enabled"]=button.enabled,["interactable"]=button.interactable,["raycast"]=button.targetGraphic&&button.targetGraphic.raycastTarget};
            if(image)j["image"]=new JObject{["enabled"]=image.enabled,["sprite"]=Reference(image.sprite),["color"]=new JArray(image.color.r,image.color.g,image.color.b,image.color.a),["type"]=image.type.ToString(),["aspect"]=image.preserveAspect};
            if(text)j["text"]=new JObject{["value"]=text.text==null?JValue.CreateNull():new JValue(text.text),["font"]=Reference(text.font),["material"]=Reference(text.fontSharedMaterial),["size"]=text.fontSize,["style"]=text.fontStyle.ToString(),["color"]=new JArray(text.color.r,text.color.g,text.color.b,text.color.a)};return j;
        }
        static JObject Saved(RectTransform r)=>new JObject{["min"]=new JArray(r.anchorMin.x,r.anchorMin.y),["max"]=new JArray(r.anchorMax.x,r.anchorMax.y),["position"]=new JArray(r.anchoredPosition.x,r.anchoredPosition.y),["size"]=new JArray(r.sizeDelta.x,r.sizeDelta.y),["pivot"]=new JArray(r.pivot.x,r.pivot.y),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w)};
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static string Reference(Object value)=>!value?"null":AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)?guid+":"+id:value.GetType().Name+":"+value.name;
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){Assert.That(node,Is.Not.Null);a.Push(node.GetSiblingIndex());}return a.ToArray();}
        static Transform At(Transform root,int[] a){foreach(int i in a)root=root.GetChild(i);return root;}
        static string Hash(string p){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
