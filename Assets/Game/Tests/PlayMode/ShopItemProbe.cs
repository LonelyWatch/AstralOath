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
    public sealed class ShopItemProbe
    {
        const BindingFlags Statics=BindingFlags.NonPublic|BindingFlags.Static;
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_SHOP_ITEM_QA");
        const string ItemAsset="Assets/Game/Modules/Shop/Res/Prefab/ShopItem.prefab";
        const string Asset="Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab",Config="Config/Shop/Arena.json",Labels="Assets/Game/Modules/Arena/Configs/ArenaZhHans.json";
        sealed class Assets:IAssetService{public Task<T> LoadAsync<T>(string address,BindingScope scope)where T:Object{Assert.That(address,Is.EqualTo(ShopWindow.Address));return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(Asset));}}
        sealed class Locale:ILocaleService
        {
            readonly Dictionary<string,string> values=JObject.Parse(File.ReadAllText(Labels))["rows"].ToDictionary(x=>(string)x["key"],x=>(string)x["text"]);
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";public event Action TextChanged{add{}remove{}}public void SelectText(string value){}public void SelectVoice(string value){}public string Resolve(string key)=>values[key];
        }
        static JObject Contract(){Assert.That(string.IsNullOrWhiteSpace(Folder),Is.False);string file=Path.Combine(Folder,"Scope.json");Assert.That(Hash(file),Is.EqualTo("d5ffa4ece74afd8f4dbd6501b303e8a1b0260f3cd5179601970a21afb8936c81"));return JObject.Parse(File.ReadAllText(file));}
        static Dictionary<string,RectTransform> Sources(GameObject source,JObject spec)
        {
            var wanted=spec["targets"].Select(x=>(string)x["id"]).ToHashSet();var result=new Dictionary<string,RectTransform>();foreach(var rect in source.GetComponentsInChildren<RectTransform>(true))if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect,out string guid,out long id)&&guid==(string)spec["guid"]&&wanted.Contains(id.ToString(CultureInfo.InvariantCulture)))result.Add(id.ToString(CultureInfo.InvariantCulture),rect);
            Assert.That(result.Count,Is.EqualTo(7),"Exact7 original own source RectTransform IDs; no guessed parent dimensions.");return result;
        }
        static Dictionary<string,RectTransform> Slots(GameObject source,JObject c)
        {
            var map=source.GetComponent<BindingMap>();var roles=new Dictionary<string,RectTransform>{{"Buy",(RectTransform)map.Require<GameButton>("action").transform},{"Directory",(RectTransform)map.Require<GameButton>("directory").transform},{"Price",map.Require<GameText>("price").rectTransform}};
            foreach(var p in c["placements"]){var r=roles[(string)p["role"]];var original=global::AstralOath.Editor.NamePrefabs.GetCorrespondingObjectFromOriginalSource(r);Assert.That(original,Is.Not.Null);Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id),Is.True);Assert.That(guid,Is.EqualTo((string)p["sourceGuid"]));Assert.That(id.ToString(CultureInfo.InvariantCulture),Is.EqualTo((string)p["sourceRectId"]));}return roles;
        }
        [Test] public void SavedShopItem10UseStandardAnchors()
        {
            var c=Contract();var source=AssetDatabase.LoadAssetAtPath<GameObject>(ItemAsset);foreach(var r in Sources(source,c).Values.Concat(Slots(source,c).Values))foreach(float n in new[]{r.anchorMin.x,r.anchorMin.y,r.anchorMax.x,r.anchorMax.y})Assert.That(n==0||n==.5f||n==1,Is.True,"ShopItem10 canonical: "+r.name);
        }
        [UnityTest]
        public IEnumerator ProductSparklesMoveWithTheIconAndStopWhenUnbound()
        {
            using var render = new AnchorRenderScope(new Vector2Int(1280,720));
            using var owner = new BindingScope(CancellationToken.None);
            var card = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ItemAsset),render.Root.transform,false);
            var map = card.GetComponent<BindingMap>();
            var root = map.Require<RectTransform>("productLight");
            for (var t=root.parent; t!=render.Root.transform; t=t.parent) t.gameObject.SetActive(true);
            Canvas.ForceUpdateCanvases();
            var effects = typeof(ShopWindow).Assembly.GetType("AstralOath.Client.Shop.ShopProductEffects",true);
            effects.GetMethod("Bind",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{owner,map});
            yield return null;
            Canvas.ForceUpdateCanvases();
            var sparks = root.GetComponentsInChildren<Image>();
            Assert.Greater(sparks.Length,2);
            Assert.IsTrue(sparks.All(image=>!image.raycastTarget));
            var alpha = sparks.Select(image=>image.canvasRenderer.GetAlpha()).ToArray();
            var positions = sparks.Select(image=>image.rectTransform.anchoredPosition).ToArray();
            yield return new WaitForSecondsRealtime(.23f);
            Canvas.ForceUpdateCanvases();
            Assert.IsTrue(sparks.Where((image,i)=>Mathf.Abs(alpha[i]-image.canvasRenderer.GetAlpha())>.025f).Any());
            Assert.IsTrue(sparks.Where((image,i)=>(positions[i]-image.rectTransform.anchoredPosition).magnitude>.1f).Any());
            owner.Dispose();
            yield return null;
            Assert.IsFalse(root.gameObject.activeSelf);
        }

        [UnityTest,Timeout(150000)] public IEnumerator ActualShopItemGridOffersAndLocalDialogsKeepGeometry()
        {
            var contract=Contract();var spec=contract;string phase=Environment.GetEnvironmentVariable("ASTRAL_SHOP_ITEM_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);var source=AssetDatabase.LoadAssetAtPath<GameObject>(ItemAsset);var targets=Sources(source,spec);var slots=Slots(source,spec);var windowSource=AssetDatabase.LoadAssetAtPath<GameObject>(Asset);string beforeHash=Hash(ItemAsset),metaHash=Hash(ItemAsset+".meta");Assert.That(Hash(Asset),Is.EqualTo((string)spec["windowSha256"]));Assert.That(Hash(Asset+".meta"),Is.EqualTo((string)spec["windowMetaSha256"]));if(phase=="Before")Assert.That(beforeHash,Is.EqualTo((string)spec["sha256"]));Assert.That(metaHash,Is.EqualTo((string)spec["metaSha256"]));
            var docs=Regex.Matches(File.ReadAllText(ItemAsset),@"(?ms)^--- !u!\d+ &(-?\d+)(?: stripped)?\r?\n.*?(?=^--- |\z)").Cast<Match>().ToDictionary(x=>x.Groups[1].Value,x=>x.Value);foreach(var t in spec["targets"])Assert.That(HashText(Regex.Replace(docs[(string)t["id"]],@"(?m)^  m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{[^\r\n]+\}","LAYOUT")),Is.EqualTo((string)t["nonLayoutSha256"]));
            foreach(var p in spec["placements"])if(phase=="Before")Assert.That(HashText(docs[(string)p["instanceId"]]),Is.EqualTo((string)p["instanceDocSha256"]));
            var prototype=windowSource.GetComponent<BindingMap>().Require<BindingMap>("item");var itemSource=global::AstralOath.Editor.NamePrefabs.GetCorrespondingObjectFromOriginalSource(prototype);Assert.That(itemSource,Is.Not.Null);string itemGuid=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(itemSource));Assert.That(itemGuid,Is.EqualTo((string)spec["guid"]));
            string run=Path.Combine(Folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);File.WriteAllBytes(Path.Combine(run,phase+"Item.prefab"),File.ReadAllBytes(ItemAsset));File.WriteAllBytes(Path.Combine(run,phase+"Item.prefab.meta"),File.ReadAllBytes(ItemAsset+".meta"));File.WriteAllBytes(Path.Combine(run,phase+"Window.prefab"),File.ReadAllBytes(Asset));File.WriteAllBytes(Path.Combine(run,phase+"Window.prefab.meta"),File.ReadAllBytes(Asset+".meta"));string manifest=Path.Combine(run,phase+".json");var owners=new JArray();var proof=new JObject{["phase"]=phase,["complete"]=false,["sourceSha256"]=beforeHash,["metaSha256"]=metaHash,["itemGuid"]=itemGuid,["windowSha256"]=Hash(Asset),["configSha256"]=Hash(Config),["labelsSha256"]=Hash(Labels),["owners"]=owners,
                ["method"]="Actual ShopWindow/View/Binder/WindowCoordinator/WindowFade,17 configured offers andnative2rowGrid/Scroll. Own7+Buy/Directory roots+explicitprice override:10roles. Source7 savedIDs and3exactoriginalsharedGUID/fileIDs; full siblingindex/type/allBindingMap remap verifiesSourceItem→savedWindowprototype→realclone. Current hiddenprototype canspanwindow, neverpretenditsdimensions equal nativeGridcell. CardArtwork outsidefeather preserved(-.029,-.028,1.058,1.056) andactualparents measured. Onlyinmemoryreaddelegate; buy/navigation throw+count0, noHTTP/network/HomeHeroArt/replay/economy/PNG/audio/mesh/glyph. Actual ordinary/directory/sale/quota active states observed; hiddenroles recorded, notprewarmed."};Save();
            foreach(var ratio in contract["ratios"])
            {
                using var render=new AnchorRenderScope(new Vector2Int((int)ratio[0],(int)ratio[1]));render.Camera.enabled=false;using var owner=new BindingScope(CancellationToken.None);using var windows=new WindowCoordinator(owner.Token);GameObject events=null;
                try
                {
                    if(!EventSystem.current)events=new GameObject("ShopProbeEvents",typeof(EventSystem));var safe=AnchorRenderScope.Box(render.Root.transform,"ShopSafe",Vector2.zero,Vector2.zero);Safe(false);var registry=new UIViewRegistry();registry.Register<ShopWindow>();var creating=registry.CreateAsync<ShopWindow>(new Assets(),safe,owner);yield return Wait(()=>creating.IsCompleted,"Actual Shop asset");var view=creating.GetAwaiter().GetResult();var map=view.Root.GetComponent<BindingMap>();var actualPrototype=map.Require<BindingMap>("item");var mapped=targets.ToDictionary(x=>x.Key,x=>At(source.transform,actualPrototype.transform,x.Value));var placed=slots.ToDictionary(x=>x.Key,x=>At(source.transform,actualPrototype.transform,x.Value));int references=0;var observers=new List<(string path,RectTransform rect)>();foreach(var m in windowSource.GetComponentsInChildren<BindingMap>(true)){var t=m.transform==windowSource.transform?view.Root.transform:At(windowSource.transform,view.Root.transform,m.transform);references+=VerifyMap(m,t.GetComponent<BindingMap>(),windowSource.transform,view.Root.transform);observers.Add((PathOf(m.transform,windowSource.transform),(RectTransform)t));}foreach(var m in source.GetComponentsInChildren<BindingMap>(true)){var t=m.transform==source.transform?actualPrototype.transform:At(source.transform,actualPrototype.transform,m.transform);references+=VerifyMap(m,t.GetComponent<BindingMap>(),source.transform,actualPrototype.transform);}
                    var offers=JsonConvert.DeserializeObject<ShopOfferDto[]>(File.ReadAllText(Config));Assert.That(offers.Length,Is.EqualTo(17));foreach(var offer in offers)offer.remaining=offer.limit;var current=new ShopPageDto{balance=8186,offers=offers};int reads=0,buys=0;var binder=new ShopWindowBinder(view,new Locale(),windows,new ShopExchangeRequests(),_=>{reads++;return Task.FromResult(current);},(_,__,___)=>{buys++;throw new InvalidOperationException("Shop geometry must never buy orsubmit.");},()=>Task.CompletedTask){FadePanel=WindowFade.ForPanels(owner.Token),Navigate=(_,__)=>throw new InvalidOperationException("Shop geometry must notnavigate.")};binder.ShowCurrencies(100000,21);Silent(view.Root);var opening=windows.ShowPageAsync(binder.OpenAsync);yield return Wait(()=>opening.IsCompleted,"Real Shop OpenAsync");opening.GetAwaiter().GetResult();yield return Settle();Silent(view.Root);var list=map.Require<ScrollRect>("list");var dialog=map.Require<BindingMap>("confirmation");var states=new JArray();owners.Add(new JObject{["width"]=(int)ratio[0],["height"]=(int)ratio[1],["bindingReferencesVerified"]=references,["states"]=states});
                    Assert.That(Items().Length,Is.EqualTo(17));Record("Open");list.horizontalNormalizedPosition=.37f;yield return Settle();Record("Scroll37");Safe(true);yield return Settle();Record("Inset");Safe(false);yield return Settle();Record("Restored");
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
                        Canvas.ForceUpdateCanvases();Assert.That(actualPrototype.gameObject.activeSelf,Is.False);var rows=new JArray(mapped.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>{var m=Measure(x.Value);m["id"]=x.Key;m["path"]=PathOf(x.Value,actualPrototype.transform);return m;}));var placements=new JArray(placed.Select(x=>{var m=Measure(x.Value);m["role"]=x.Key;return m;}));var grid=list.content.GetComponent<GridLayoutGroup>();var clones=new JArray();var actual=Items();for(int i=0;i<actual.Length;i++){var item=actual[i];int refs=0;foreach(var m in source.GetComponentsInChildren<BindingMap>(true)){var t=m.transform==source.transform?item.transform:At(source.transform,item.transform,m.transform);refs+=VerifyMap(m,t.GetComponent<BindingMap>(),source.transform,item.transform);}var root=(RectTransform)item.transform;Assert.That(root.rect.width,Is.EqualTo(grid.cellSize.x).Within(.003f));Assert.That(root.rect.height,Is.EqualTo(grid.cellSize.y).Within(.003f));var own=new JArray(targets.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>{var m=Measure(At(source.transform,item.transform,x.Value));m["id"]=x.Key;return m;}));var nested=new JArray(slots.Select(x=>{var m=Measure(At(source.transform,item.transform,x.Value));m["role"]=x.Key;return m;}));clones.Add(new JObject{["index"]=i,["offerId"]=current.offers[i].id,["bindingReferencesVerified"]=refs,["root"]=Measure(root),["rows"]=own,["placements"]=nested,["state"]=new JObject{["actionActive"]=item.Require<GameButton>("action").gameObject.activeSelf,["directoryActive"]=item.Require<GameButton>("directory").gameObject.activeSelf,["actionInteractable"]=item.Require<GameButton>("action").interactable,["quotaActive"]=item.Require<GameText>("quota").transform.parent.gameObject.activeSelf,["saleEnabled"]=item.Require<Image>("sale").enabled,["name"]=item.Require<GameText>("name").text,["price"]=item.Require<GameText>("price").text,["quota"]=item.Require<GameText>("quota").text,["period"]=item.Require<GameText>("period").text}});}
                        states.Add(new JObject{["state"]=state,["root"]=Measure((RectTransform)view.Root.transform),["parent"]=Measure(safe),["prototype"]=Measure((RectTransform)actualPrototype.transform),["rows"]=rows,["placements"]=placements,["clones"]=clones,["sharedRoots"]=new JArray(observers.Select(x=>new JObject{["path"]=x.path,["rect"]=Measure(x.rect)})),["scroll"]=new JObject{["viewport"]=Measure(list.viewport),["content"]=Measure(list.content),["normalized"]=V(list.normalizedPosition)},["grid"]=new JObject{["cellSize"]=V(grid.cellSize),["spacing"]=V(grid.spacing),["constraint"]=grid.constraint.ToString(),["count"]=grid.constraintCount,["padding"]=new JArray(grid.padding.left,grid.padding.right,grid.padding.top,grid.padding.bottom)},["confirmation"]=new JObject{["confirm"]=Measure((RectTransform)dialog.Require<GameButton>("confirm").transform),["cancel"]=Measure((RectTransform)dialog.Require<GameButton>("cancel").transform),["root"]=Measure((RectTransform)map.Require<GameObject>("modal").transform)}});Save();
                    }
                }
                finally{windows.Dispose();owner.Dispose();if(events)Object.DestroyImmediate(events);}
                yield return null;
            }
            Assert.That(owners.Count,Is.EqualTo(4));Assert.That(Hash(ItemAsset),Is.EqualTo(beforeHash));Assert.That(Hash(ItemAsset+".meta"),Is.EqualTo(metaHash));Assert.That(Hash(Asset),Is.EqualTo((string)spec["windowSha256"]));proof["complete"]=true;Save();if(phase=="After"){var pin=JObject.Parse(File.ReadAllText(Path.Combine(Folder,"BeforeLatest.json")));string baseline=(string)pin["manifest"];Assert.That(Hash(baseline),Is.EqualTo("3a237feb2505e1b49aede1a2931c5156f16293db7d016e46d3c87914c03992ee"));Assert.That(Hash(baseline),Is.EqualTo((string)pin["sha256"]));Compare(proof,JObject.Parse(File.ReadAllText(baseline)));Save();}File.WriteAllText(Path.Combine(Folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString());
            void Save()=>File.WriteAllText(manifest,proof.ToString(Formatting.None));
        }
        static void Compare(JObject after,JObject before)
        {
            Assert.That((bool)before["complete"],Is.True);foreach(string key in new[]{"itemGuid","configSha256","labelsSha256","windowSha256"})Assert.That((string)after[key],Is.EqualTo((string)before[key]));double maximum=0;string worst="";foreach(var owner in after["owners"]){var previous=before["owners"].Single(x=>(int)x["width"]==(int)owner["width"]&&(int)x["height"]==(int)owner["height"]);foreach(var state in owner["states"]){var old=previous["states"].Single(x=>(string)x["state"]==(string)state["state"]);Walk(state,old,owner["width"]+"/"+state["state"]);}}after["maximumAxisError"]=maximum;after["maximumAt"]=worst;Assert.That(maximum,Is.LessThanOrEqualTo(.003),worst);
            void Walk(JToken a,JToken b,string where)
            {
                if(a is JObject o&&o["corners"]!=null){foreach(string key in new[]{"size","parentSize","parentLocalPivot","corners","pivot","scale","rotation"}){double[] Values(JToken t)=>t is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Select(x=>(double)x).ToArray():Array.Empty<double>();var p=Values(a[key]);var q=Values(b[key]);Assert.That(p.Length,Is.EqualTo(q.Length));for(int i=0;i<p.Length;i++){double e=Math.Abs(p[i]-q[i]);if(e>maximum){maximum=e;worst=where+"/"+key+"/"+i;}}}foreach(string key in new[]{"activeSelf","active","graphicEnabled","spriteGuid"})Assert.That(a[key]?.ToString(Formatting.None),Is.EqualTo(b[key]?.ToString(Formatting.None)),where+"/"+key);return;}
                if(a is JObject obj){foreach(var p in obj.Properties()){if(p.Name=="normalized"&&obj["viewport"]!=null&&obj["content"]!=null){for(int axis=0;axis<2;axis++)if((double)b["content"]["size"][axis]>(double)b["viewport"]["size"][axis]+.003)Walk(p.Value[axis],b[p.Name][axis],where+"/normalized/"+axis);}else Walk(p.Value,b[p.Name],where+"/"+p.Name);}return;}if(a is JArray array){Assert.That(array.Count,Is.EqualTo(b.Count()),where);for(int i=0;i<array.Count;i++)Walk(array[i],b[i],where+"/"+i);return;}if(a?.Type==JTokenType.Float||b?.Type==JTokenType.Float)Assert.That((double)a,Is.EqualTo((double)b).Within(.003),where);else Assert.That(a?.ToString(Formatting.None),Is.EqualTo(b?.ToString(Formatting.None)),where);
            }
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
