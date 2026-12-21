#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Shop;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ShopAnchorProbe
    {
        const BindingFlags Statics=BindingFlags.NonPublic|BindingFlags.Static;
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_SHOP_ANCHOR_QA");
        const string Asset="Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab",Config="Config/Shop/Arena.json",Labels="Assets/Game/Modules/Arena/Configs/ArenaZhHans.json";
        sealed class Assets:IAssetService{public Task<T> LoadAsync<T>(string address,BindingScope scope)where T:Object{Assert.That(address,Is.EqualTo(ShopWindow.Address));return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(Asset));}}
        sealed class Locale:ILocaleService
        {
            readonly Dictionary<string,string> values=JObject.Parse(File.ReadAllText(Labels))["rows"].ToDictionary(x=>(string)x["key"],x=>(string)x["text"]);
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";public event Action TextChanged{add{}remove{}}public void SelectText(string value){}public void SelectVoice(string value){}public string Resolve(string key)=>values[key];
        }
        static JObject Contract(){Assert.That(string.IsNullOrWhiteSpace(Folder),Is.False);string file=Path.Combine(Folder,"Scope.json");Assert.That(Hash(file),Is.EqualTo("d2a018e1f9a6301ef0247403df156dac64235672af673c3460aaaf2a911f9ee0"));return JObject.Parse(File.ReadAllText(file));}
        static Dictionary<string,RectTransform> Sources(GameObject source,JObject spec)
        {
            var wanted=spec["targets"].Select(x=>(string)x["id"]).ToHashSet();var result=new Dictionary<string,RectTransform>();foreach(var rect in source.GetComponentsInChildren<RectTransform>(true))if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect,out string guid,out long id)&&guid==(string)spec["guid"]&&wanted.Contains(id.ToString(CultureInfo.InvariantCulture)))result.Add(id.ToString(CultureInfo.InvariantCulture),rect);
            Assert.That(result.Count,Is.EqualTo(30),"Exact30 actual savedSource ownIDs, includingownRefresh undernestedUpdateButton; noalias parent-size guess.");return result;
        }
        [Test] public void SavedShop30UseStandardAnchors()
        {
            var spec=(JObject)Contract()["spec"];foreach(var pair in Sources(AssetDatabase.LoadAssetAtPath<GameObject>(Asset),spec))foreach(float n in new[]{pair.Value.anchorMin.x,pair.Value.anchorMin.y,pair.Value.anchorMax.x,pair.Value.anchorMax.y})Assert.That(n==0||n==.5f||n==1,Is.True,"Shop30 canonical: "+pair.Key);
        }
        [UnityTest,Timeout(150000)] public IEnumerator ActualShopGridDirectoryAndConfirmKeepGeometry()
        {
            var contract=Contract();var spec=(JObject)contract["spec"];string phase=Environment.GetEnvironmentVariable("ASTRAL_SHOP_ANCHOR_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);var source=AssetDatabase.LoadAssetAtPath<GameObject>(Asset);var targets=Sources(source,spec);string beforeHash=Hash(Asset),metaHash=Hash(Asset+".meta");if(phase=="Before")Assert.That(beforeHash,Is.EqualTo((string)spec["sha256"]));Assert.That(metaHash,Is.EqualTo((string)spec["metaSha256"]));
            var docs=Regex.Matches(File.ReadAllText(Asset),@"(?ms)^--- !u!\d+ &(-?\d+)(?: stripped)?\r?\n.*?(?=^--- |\z)").Cast<Match>().ToDictionary(x=>x.Groups[1].Value,x=>x.Value);foreach(var t in spec["targets"])Assert.That(HashText(Regex.Replace(docs[(string)t["id"]],@"(?m)^  m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{[^\r\n]+\}","LAYOUT")),Is.EqualTo((string)t["nonLayoutSha256"]));
            var prototype=source.GetComponent<BindingMap>().Require<BindingMap>("item");var itemSource=global::AstralOath.Editor.NamePrefabs.GetCorrespondingObjectFromOriginalSource(prototype);Assert.That(itemSource,Is.Not.Null);string itemGuid=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(itemSource));Assert.That(itemGuid,Is.EqualTo(AssetDatabase.AssetPathToGUID("Assets/Game/Modules/Shop/Res/Prefab/ShopItem.prefab")));
            string run=Path.Combine(Folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);string manifest=Path.Combine(run,phase+".json");var owners=new JArray();var proof=new JObject{["phase"]=phase,["complete"]=false,["sourceSha256"]=beforeHash,["metaSha256"]=metaHash,["itemGuid"]=itemGuid,["configSha256"]=Hash(Config),["labelsSha256"]=Hash(Labels),["owners"]=owners,
                ["method"]="RealShopWindow/UIViewRegistry/ShopWindowBinder/WindowCoordinator/WindowFade.ForPanels; 12 configured offers grouped as 7 cards andnative2-rowGrid/Scroll. Inmemoryreaddelegate only; buydirectlythrows andmustremain0; noHTTP/network/navigation/backend/HomeHeroArt/PNG/audio/forcedmesh/fonts. ActualsourceIDs mapped by complete sibling route/types andallBindingMap references, includingownRefresh childofnestedUpdateButton. Scope rawRefresh path alone lacksstrippedparent route: actualresolvedfullpath/parent size are recorded here. ShopItem andnestedCommon remain observers, notmigration targets."};Save();
            foreach(var ratio in contract["ratios"])
            {
                using var render=new AnchorRenderScope(new Vector2Int((int)ratio[0],(int)ratio[1]));render.Camera.enabled=false;using var owner=new BindingScope(CancellationToken.None);using var windows=new WindowCoordinator(owner.Token);GameObject events=null;
                try
                {
                    if(!EventSystem.current)events=new GameObject("ShopProbeEvents",typeof(EventSystem));var safe=AnchorRenderScope.Box(render.Root.transform,"ShopSafe",Vector2.zero,Vector2.zero);Safe(false);var registry=new UIViewRegistry();registry.Register<ShopWindow>();var creating=registry.CreateAsync<ShopWindow>(new Assets(),safe,owner);yield return Wait(()=>creating.IsCompleted,"Actual Shop asset");var view=creating.GetAwaiter().GetResult();var map=view.Root.GetComponent<BindingMap>();var mapped=targets.ToDictionary(x=>x.Key,x=>At(source.transform,view.Root.transform,x.Value));int references=0;var observers=new List<(string path,RectTransform rect)>();foreach(var m in source.GetComponentsInChildren<BindingMap>(true)){var t=m.transform==source.transform?view.Root.transform:At(source.transform,view.Root.transform,m.transform);references+=VerifyMap(m,t.GetComponent<BindingMap>(),source.transform,view.Root.transform);observers.Add((PathOf(m.transform,source.transform),(RectTransform)t));}
                    var offers=JsonConvert.DeserializeObject<ShopOfferDto[]>(File.ReadAllText(Config));Assert.That(offers.Length,Is.EqualTo(12));foreach(var offer in offers)offer.remaining=offer.limit;var current=new ShopPageDto{balance=8186,offers=offers};int reads=0,buys=0;var binder=new ShopWindowBinder(view,new Locale(),windows,new ShopExchangeRequests(),_=>{reads++;return Task.FromResult(current);},(_,__,___)=>{buys++;throw new InvalidOperationException("Shop geometry must never buy orsubmit.");},()=>Task.CompletedTask){FadePanel=WindowFade.ForPanels(owner.Token),Navigate=(_,__)=>throw new InvalidOperationException("Shop geometry must notnavigate.")};binder.ShowCurrencies(100000,21);Silent(view.Root);var opening=windows.ShowPageAsync(binder.OpenAsync);yield return Wait(()=>opening.IsCompleted,"Real Shop OpenAsync");opening.GetAwaiter().GetResult();yield return Settle();Silent(view.Root);var list=map.Require<ScrollRect>("list");var dialog=map.Require<BindingMap>("confirmation");var states=new JArray();owners.Add(new JObject{["width"]=(int)ratio[0],["height"]=(int)ratio[1],["bindingReferencesVerified"]=references,["states"]=states});
                    Assert.That(Items().Length,Is.EqualTo(7));Record("Open");list.horizontalNormalizedPosition=.37f;yield return Settle();Record("Scroll37");Safe(true);yield return Settle();Record("Inset");Safe(false);yield return Settle();Record("Restored");
                    var dismiss=map.Require<BindingMap>("seasonDirectory").Require<GameButton>("dismiss");
                    var directory=Items()[6].Require<GameButton>("directory");Reveal(directory);yield return Settle();AssertVisible(directory);Click(directory);yield return Ready(dismiss);yield return Settle();Assert.That(dialog.gameObject.activeInHierarchy,Is.False);Record("Directory");Safe(true);yield return Settle();Record("DirectoryInset");Safe(false);yield return Settle();Record("DirectoryRestored");Click(dismiss);yield return Wait(()=>!windows.IsOverlayOpen("shop/season-directory"),"Actualdirectoryclose");
                    var action=Items()[0].Require<GameButton>("action");Reveal(action);yield return Settle();AssertVisible(action);Click(action);yield return Ready(dialog.Require<GameButton>("cancel"));yield return Settle();Record("Confirmation");Click(dialog.Require<GameButton>("cancel"));yield return Wait(()=>!windows.IsOverlayOpen("shop/confirm-exchange"),"Actualconfirmcancel");
                    current=new ShopPageDto{balance=0,offers=offers};opening=windows.ShowPageAsync(binder.OpenAsync);yield return Wait(()=>opening.IsCompleted,"Real lowBalance reopening");opening.GetAwaiter().GetResult();yield return Settle();Silent(view.Root);action=Items()[0].Require<GameButton>("action");Reveal(action);yield return Settle();Click(action);yield return Ready(dialog.Require<GameButton>("cancel"));yield return Settle();Assert.That(dialog.Require<GameButton>("confirm").interactable,Is.False);Record("LowBalance");Click(dialog.Require<GameButton>("cancel"));yield return Wait(()=>!windows.IsOverlayOpen("shop/confirm-exchange"),"Actual lowbalance cancel");
                    current=new ShopPageDto{balance=0,offers=Array.Empty<ShopOfferDto>()};opening=windows.ShowPageAsync(binder.OpenAsync);yield return Wait(()=>opening.IsCompleted,"Real emptyShop reopening");opening.GetAwaiter().GetResult();yield return Settle();Silent(view.Root);Assert.That(Items().Length,Is.Zero);Record("Empty");Assert.That(reads,Is.EqualTo(3));Assert.That(buys,Is.Zero);Assert.That(states.Count,Is.EqualTo(10));Save();
                    void Safe(bool inset){safe.anchorMin=inset?new Vector2(.06f,.07f):Vector2.zero;safe.anchorMax=inset?new Vector2(.94f,.91f):Vector2.one;safe.offsetMin=safe.offsetMax=Vector2.zero;}
                    BindingMap[] Items()=>list.content.Cast<Transform>().Where(x=>x.gameObject.activeSelf).Select(x=>x.GetComponent<BindingMap>()).ToArray();
                    void Reveal(GameButton button){float travel=list.content.rect.width-list.viewport.rect.width;if(travel<=0)return;float x=list.content.InverseTransformPoint(button.transform.position).x;list.horizontalNormalizedPosition=Mathf.Clamp01((x-list.content.rect.xMin-list.viewport.rect.width*.5f)/travel);}
                    void AssertVisible(GameButton button){var p=RectTransformUtility.WorldToScreenPoint(render.Camera,button.transform.position);var corners=render.Corners(list.viewport);Assert.That(p.x,Is.InRange(corners.Min(x=>x.x)-.003f,corners.Max(x=>x.x)+.003f),"Actual selectedtile is in viewport beforeclick.");}
                    JObject Measure(RectTransform rect)
                    {
                        var parent=rect.parent as RectTransform;var graphic=rect.GetComponent<Graphic>();return new JObject{["size"]=V(rect.rect.size),["parentSize"]=parent?V(parent.rect.size):null,["parentLocalPivot"]=parent?V(parent.InverseTransformPoint(rect.position)):null,["corners"]=new JArray(render.Corners(rect).Select(x=>(JToken)V(x))),["pivot"]=V(rect.pivot),["scale"]=new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),["rotation"]=new JArray(rect.localRotation.x,rect.localRotation.y,rect.localRotation.z,rect.localRotation.w),["anchorMin"]=V(rect.anchorMin),["anchorMax"]=V(rect.anchorMax),["activeSelf"]=rect.gameObject.activeSelf,["active"]=rect.gameObject.activeInHierarchy,["alpha"]=Alpha(rect),["graphicEnabled"]=graphic?(JToken)graphic.enabled:null,["spriteGuid"]=graphic is Image image?GuidOf(image.sprite):null};
                    }
                    void Record(string state)
                    {
                        Canvas.ForceUpdateCanvases();var rows=new JArray(mapped.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>{var m=Measure(x.Value);m["id"]=x.Key;m["path"]=PathOf(x.Value,view.Root.transform);return m;}));foreach(var row in rows)Assert.That((float)row["parentSize"][0]>0&&(float)row["parentSize"][1]>0,Is.True,"Allactual30target parent dimensions, includingnestedRefresh, mustbepositive.");
                        var clones=new JArray();var actual=Items();var saved=source.GetComponent<BindingMap>().Require<BindingMap>("item");for(int i=0;i<actual.Length;i++){var item=actual[i];int refs=VerifyMap(saved,item,saved.transform,item.transform);clones.Add(new JObject{["index"]=i,["bindingReferencesVerified"]=refs,["rects"]=new JArray(new[]{(RectTransform)saved.transform}.Select(x=>{var t=x.transform==saved.transform?(RectTransform)item.transform:At(saved.transform,item.transform,x);var m=Measure(t);m["path"]=PathOf(x,saved.transform);return m;}))});}
                        var grid=list.content.GetComponent<GridLayoutGroup>();states.Add(new JObject{["state"]=state,["root"]=Measure((RectTransform)view.Root.transform),["parent"]=Measure(safe),["rows"]=rows,["clones"]=clones,["sharedRoots"]=new JArray(observers.Select(x=>new JObject{["path"]=x.path,["rect"]=Measure(x.rect)})),["scroll"]=new JObject{["viewport"]=Measure(list.viewport),["content"]=Measure(list.content),["normalized"]=V(list.normalizedPosition)},["grid"]=new JObject{["cellSize"]=V(grid.cellSize),["spacing"]=V(grid.spacing),["constraint"]=grid.constraint.ToString(),["count"]=grid.constraintCount,["padding"]=new JArray(grid.padding.left,grid.padding.right,grid.padding.top,grid.padding.bottom)},["confirmation"]=new JObject{["confirm"]=Measure((RectTransform)dialog.Require<GameButton>("confirm").transform),["cancel"]=Measure((RectTransform)dialog.Require<GameButton>("cancel").transform),["root"]=Measure((RectTransform)map.Require<GameObject>("modal").transform)}});Save();
                    }
                }
                finally{windows.Dispose();owner.Dispose();if(events)Object.DestroyImmediate(events);}
                yield return null;
            }
            Assert.That(owners.Count,Is.EqualTo(4));Assert.That(Hash(Asset),Is.EqualTo(beforeHash));Assert.That(Hash(Asset+".meta"),Is.EqualTo(metaHash));proof["complete"]=true;Save();File.WriteAllText(Path.Combine(Folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString());if(phase=="After"){var pin=JObject.Parse(File.ReadAllText(Path.Combine(Folder,"BeforeLatest.json")));string baseline=(string)pin["manifest"];Assert.That(Hash(baseline),Is.EqualTo("41e0827209742fd61c62b6d6c8dd0189aa5b5895d4449dba7222c002f030170d"));Assert.That(Hash(baseline),Is.EqualTo((string)pin["sha256"]));Compare(proof,JObject.Parse(File.ReadAllText(baseline)));Save();}
            void Save()=>File.WriteAllText(manifest,proof.ToString(Formatting.None));
        }
        static void Compare(JObject after,JObject before)
        {
            foreach(string key in new[]{"itemGuid","configSha256","labelsSha256"})Assert.That((string)after[key],Is.EqualTo((string)before[key]),"Same actualShop content/identity: "+key);
            Assert.That((bool)before["complete"],Is.True);double max=0;string worst="";foreach(var owner in after["owners"]){var oldOwner=before["owners"].Single(x=>(int)x["width"]==(int)owner["width"]&&(int)x["height"]==(int)owner["height"]);foreach(var state in owner["states"]){var old=oldOwner["states"].Single(x=>(string)x["state"]==(string)state["state"]);string where=owner["width"]+"/"+state["state"];foreach(string key in new[]{"root","parent"})Near(state[key],old[key],where+"/"+key);foreach(var row in state["rows"])Near(row,old["rows"].Single(x=>(string)x["id"]==(string)row["id"]),where+"/"+row["id"]);Assert.That(state["clones"].Count(),Is.EqualTo(old["clones"].Count()));foreach(var item in state["clones"]){var prior=old["clones"].Single(x=>(int)x["index"]==(int)item["index"]);foreach(var rect in item["rects"])Near(rect,prior["rects"].Single(x=>(string)x["path"]==(string)rect["path"]),where+"/item"+item["index"]+"/"+rect["path"]);}foreach(var item in state["sharedRoots"])Near(item["rect"],old["sharedRoots"].Single(x=>(string)x["path"]==(string)item["path"])["rect"],where+"/shared/"+item["path"]);foreach(string key in new[]{"viewport","content"})Near(state["scroll"][key],old["scroll"][key],where+"/scroll/"+key);foreach(string key in new[]{"root","confirm","cancel"})Near(state["confirmation"][key],old["confirmation"][key],where+"/dialog/"+key);Assert.That(state["grid"].ToString(Formatting.None),Is.EqualTo(old["grid"].ToString(Formatting.None)));if((double)old["scroll"]["content"]["size"][0]>(double)old["scroll"]["viewport"]["size"][0]+.003)Assert.That((double)state["scroll"]["normalized"][0],Is.EqualTo((double)old["scroll"]["normalized"][0]).Within(.003));}}
            after["maximumAxisError"]=max;after["maximumAt"]=worst;Assert.That(max,Is.LessThanOrEqualTo(.003),worst);
            void Near(JToken a,JToken b,string where){foreach(string key in new[]{"size","parentSize","parentLocalPivot","corners","pivot","scale","rotation"}){double[] Values(JToken t)=>t is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Select(x=>(double)x).ToArray():Array.Empty<double>();var p=Values(a[key]);var q=Values(b[key]);Assert.That(p.Length,Is.EqualTo(q.Length));for(int i=0;i<p.Length;i++){double delta=Math.Abs(p[i]-q[i]);if(delta>max){max=delta;worst=where+"/"+key+"/"+i;}}}foreach(string key in new[]{"activeSelf","active","graphicEnabled","spriteGuid"})Assert.That(a[key]?.ToString(Formatting.None),Is.EqualTo(b[key]?.ToString(Formatting.None)),where+"/"+key);}
        }
        static IEnumerator Ready(GameButton b)=>Wait(()=>b.gameObject.activeInHierarchy&&b.IsInteractable()&&Alpha(b.transform)>.999f,"NaturalShopmodal "+b.name);
        static IEnumerator Wait(Func<bool> ready,string reason){double end=Time.realtimeSinceStartupAsDouble+5;while(!ready()&&Time.realtimeSinceStartupAsDouble<end)yield return null;Assert.That(ready(),Is.True,reason);}
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static void Click(GameButton b){Assert.That(b.gameObject.activeInHierarchy&&b.IsInteractable()&&Alpha(b.transform)>.1f,Is.True,b.name);b.FeedbackSound=GameUiFeedback.Sound.Silent;b.onClick.Invoke();}
        static void Silent(GameObject root){foreach(var b in root.GetComponentsInChildren<GameButton>(true))b.FeedbackSound=GameUiFeedback.Sound.Silent;foreach(var audio in root.GetComponentsInChildren<AudioSource>(true)){audio.Stop();audio.clip=null;audio.mute=true;}}
        static float Alpha(Transform t){float alpha=1;for(;t;t=t.parent){bool stop=false;foreach(var g in t.GetComponents<CanvasGroup>()){alpha*=g.alpha;stop|=g.ignoreParentGroups;}if(stop)break;}return alpha;}
        static RectTransform At(Transform saved,Transform clone,Transform r)=>(RectTransform)typeof(RosterPageProbe).GetMethod("At",Statics).Invoke(null,new object[]{saved,clone,r});
        static int VerifyMap(BindingMap a,BindingMap b,Transform saved,Transform clone)=>(int)typeof(RosterPageProbe).GetMethod("VerifyMap",Statics).Invoke(null,new object[]{a,b,saved,clone});
        static string PathOf(Transform t,Transform root){var path=new Stack<string>();for(;t!=root;t=t.parent)path.Push(t.name);return string.Join("/",path);}
        static string GuidOf(Object o)=>o?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(o)):null;
        static JArray V(Vector2 v)=>new JArray(v.x,v.y);static string Hash(string file)=>HashBytes(File.ReadAllBytes(file));static string HashText(string text)=>HashBytes(Encoding.UTF8.GetBytes(text));static string HashBytes(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
#endif
