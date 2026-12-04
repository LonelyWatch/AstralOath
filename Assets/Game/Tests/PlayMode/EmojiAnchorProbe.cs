#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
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
    public sealed class EmojiAnchorProbe
    {
        const string Asset="Assets/Game/Modules/Arena/Res/Prefab/ArenaRoom.prefab",LabelAsset="Assets/Game/Modules/Arena/Configs/ArenaZhHans.json";
        const BindingFlags Statics=BindingFlags.NonPublic|BindingFlags.Static;
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_EMOJI_ANCHOR_QA");
        sealed class Assets:IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope scope)where T:Object=>Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(address==ArenaRoom.Address?Asset:address==ArenaLabels.Address?LabelAsset:throw new InvalidOperationException("Unexpected emoji asset: "+address)));
        }
        sealed class NoRequests:HttpMessageHandler
        {
            internal int Events,Forbidden;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                if(request.Method==HttpMethod.Get&&request.RequestUri.AbsolutePath.EndsWith("/rooms/r/events",StringComparison.Ordinal)){Events++;await Task.Delay(Timeout.Infinite,token);throw new OperationCanceledException(token);}
                Forbidden++;throw new InvalidOperationException("Emoji geometry must never sendchat/settings/room/network requests: "+request.Method+" "+request.RequestUri.AbsolutePath);
            }
        }
        static JObject Contract(){Assert.That(string.IsNullOrWhiteSpace(Folder),Is.False);string p=Path.Combine(Folder,"Scope.json");Assert.That(Hash(p),Is.EqualTo("68dfe78dfa5eba3f51ffafa408efad54452225716468652186342919f422fa93"));return JObject.Parse(File.ReadAllText(p));}
        static Dictionary<string,RectTransform> Sources(GameObject source,JObject spec)
        {
            var wanted=spec["targets"].Select(x=>(string)x["id"]).ToHashSet();var result=new Dictionary<string,RectTransform>();foreach(var r in source.GetComponentsInChildren<RectTransform>(true))if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(r,out string guid,out long id)&&guid==(string)spec["guid"]&&wanted.Contains(id.ToString(CultureInfo.InvariantCulture)))result.Add(id.ToString(CultureInfo.InvariantCulture),r);
            Assert.That(result.Count,Is.EqualTo(139),"All exact139 savedEmoji ownIDs required, nofirstmatch leaf guess.");return result;
        }
        [Test] public void SavedEmoji139UseStandardAnchors()
        {
            var spec=(JObject)Contract()["spec"];foreach(var p in Sources(AssetDatabase.LoadAssetAtPath<GameObject>(Asset),spec))foreach(float n in new[]{p.Value.anchorMin.x,p.Value.anchorMin.y,p.Value.anchorMax.x,p.Value.anchorMax.y})Assert.That(n==0||n==.5f||n==1,Is.True,"Emoji139 savedcanonical: "+p.Key);
        }
        [UnityTest,Timeout(120000)] public IEnumerator RealRoomEmojiRowsScrollResizeAndLocalSelectionKeepGeometry()
        {
            Assert.That(Application.isPlaying,Is.True);var c=Contract();var spec=(JObject)c["spec"];string phase=Environment.GetEnvironmentVariable("ASTRAL_EMOJI_ANCHOR_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);var source=AssetDatabase.LoadAssetAtPath<GameObject>(Asset);var targets=Sources(source,spec);string sourceHash=Hash(Asset),metaHash=Hash(Asset+".meta");if(phase=="Before")Assert.That(sourceHash,Is.EqualTo((string)spec["sha256"]));Assert.That(metaHash,Is.EqualTo((string)spec["metaSha256"]));
            var docs=Regex.Matches(File.ReadAllText(Asset),@"(?ms)^--- !u!\d+ &(-?\d+)(?: stripped)?\r?\n.*?(?=^--- |\z)").Cast<Match>().ToDictionary(x=>x.Groups[1].Value,x=>x.Value);foreach(var t in spec["targets"])Assert.That(HashText(Regex.Replace(docs[(string)t["id"]],@"(?m)^  m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{[^\r\n]+\}","LAYOUT")),Is.EqualTo((string)t["nonLayoutSha256"]));
            string run=Path.Combine(Folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);string manifest=Path.Combine(run,phase+".json");var owners=new JArray();var proof=new JObject{["phase"]=phase,["complete"]=false,["sourceSha256"]=sourceHash,["metaSha256"]=metaHash,["labelsSha256"]=Hash(LabelAsset),["owners"]=owners,
                ["method"]="ActualUIViewRegistry/ArenaRoomBinder.OpenAsync/WindowCoordinator/PanelFade opensEmoji. Actual67 sourcechoices and23 nativeVLG rows. Pureinmemory events request waitsforcancellation; noTCP/socket ornetwork; everyotherrequest throws. LocalSelect is Selectable.Select only, never tile.onClick/SendSticker. Nochat/bodywriter, settings, other85roles, PNG/audio/forcedmesh/glyph. ExactsourceIDs/full siblingindex routes/componenttypes/allBindingMaps are verified beforebinder mutations; viewport intersection is recorded rather than claimingoffscreen tiles arevisible.",
                ["scrollbarOwner"]="NativeScrollRect/Scrollbar retainsvalue,size andliveThumb axisY anchors. SavedThumb arbitraryX is in139; liveUGUI-driven Y is recorded asnative layout ownership, notforcedfixedcenter."};Save();
            foreach(var ratio in c["ratios"])
            {
                using var render=new AnchorRenderScope(new Vector2Int((int)ratio[0],(int)ratio[1]));render.Camera.enabled=false;using var owner=new BindingScope(CancellationToken.None);using var windows=new WindowCoordinator(owner.Token);using var transport=new NoRequests();using var api=new ArenaApi(new Uri("http://emoji.invalid/"),owner.Token,new GameAccountSession("emoji-fixture","Fixture","Fixture","c1001"),transport);GameObject events=null;
                try
                {
                    if(!EventSystem.current)events=new GameObject("EmojiProbeEvents",typeof(EventSystem));var safe=AnchorRenderScope.Box(render.Root.transform,"EmojiSafe",Vector2.zero,Vector2.zero);Safe(false);var assets=new Assets();var registry=new UIViewRegistry();registry.Register<ArenaRoom>();var creating=registry.CreateAsync<ArenaRoom>(assets,safe,owner);var loading=ArenaLabels.LoadAsync(assets,owner,"zh-Hans","ja");yield return Wait(()=>creating.IsCompleted&&loading.IsCompleted,"Emoji assets");var view=creating.GetAwaiter().GetResult();var map=view.Root.GetComponent<BindingMap>();var mapped=targets.ToDictionary(x=>x.Key,x=>At(source.transform,view.Root.transform,x.Value));int references=0;foreach(var binding in source.GetComponentsInChildren<BindingMap>(true)){var t=binding.transform==source.transform?view.Root.transform:At(source.transform,view.Root.transform,binding.transform);references+=VerifyMap(binding,t.GetComponent<BindingMap>(),source.transform,view.Root.transform);}
                    var player=new ArenaPlayer{id="Fixture",displayName="Fixture",avatarId="c1001"};var initial=new ArenaRoomState{room=new ArenaRoomInfo{id="r",name="Fixture",rule="basic",allowChat=true,capacity=8,memberCount=1,host=player,firstPick="host"},members=new[]{player}};var binder=new ArenaRoomBinder(view,loading.GetAwaiter().GetResult(),api,windows,()=>Task.CompletedTask);Silent(view.Root);render.Layer();var opening=windows.ShowPageAsync(scope=>binder.OpenAsync(initial,scope));yield return Wait(()=>opening.IsCompleted&&transport.Events==1,"Realroomopen/blockedfeed");opening.GetAwaiter().GetResult();yield return Settle();Silent(view.Root);Click(view.Emoji);var picker=view.EmojiPicker.GetComponent<BindingMap>();var dismiss=picker.Require<GameButton>("dismiss");yield return Ready(dismiss);yield return Settle();
                    var scroll=picker.Require<ScrollRect>("choices");var tiles=scroll.content.GetComponentsInChildren<GameButton>(true);Assert.That(tiles.Length,Is.EqualTo(67));Assert.That(scroll.content.childCount,Is.EqualTo(23));var states=new JArray();owners.Add(new JObject{["width"]=(int)ratio[0],["height"]=(int)ratio[1],["bindingReferencesVerified"]=references,["states"]=states});
                    scroll.verticalNormalizedPosition=1;yield return Settle();Record("OpenTop");Select(tiles[0]);yield return Settle();Record("SelectedFirst");scroll.verticalNormalizedPosition=.37f;yield return Settle();Record("Scroll37");scroll.verticalNormalizedPosition=0;yield return Settle();Select(tiles[66]);yield return Settle();Record("SelectedLast");Safe(true);yield return Settle();Record("Inset");Safe(false);yield return Settle();Record("Restored");Click(dismiss);yield return Wait(()=>!view.EmojiPicker.activeInHierarchy,"Naturalemojidismiss");Click(view.Emoji);yield return Ready(dismiss);yield return Settle();Record("Reopened");scroll.verticalNormalizedPosition=1;yield return Settle();Record("TopAgain");Click(dismiss);yield return Wait(()=>!view.EmojiPicker.activeInHierarchy,"Finalemojidismiss");Assert.That(transport.Forbidden,Is.Zero);Assert.That(transport.Events,Is.EqualTo(1));Assert.That(states.Count,Is.EqualTo(8));Save();
                    void Safe(bool inset){safe.anchorMin=inset?new Vector2(.06f,.07f):Vector2.zero;safe.anchorMax=inset?new Vector2(.94f,.91f):Vector2.one;safe.offsetMin=safe.offsetMax=Vector2.zero;}
                    void Select(GameButton button){var point=RectTransformUtility.WorldToScreenPoint(render.Camera,button.transform.position);var clip=render.Corners(scroll.viewport);Assert.That(point.y,Is.InRange(clip.Min(x=>x.y)-.003f,clip.Max(x=>x.y)+.003f),"Actualtilecenter isvisible beforelocalSelect.");button.Select();Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(button.gameObject));}
                    JObject Measure(RectTransform r)
                    {
                        var parent=r.parent as RectTransform;var image=r.GetComponent<Image>();var corners=render.Corners(r);var clip=render.Corners(scroll.viewport);return new JObject{["size"]=V(r.rect.size),["parentSize"]=parent?V(parent.rect.size):null,["parentLocalPivot"]=parent?V(parent.InverseTransformPoint(r.position)):null,["corners"]=new JArray(corners.Select(x=>(JToken)V(x))),["pivot"]=V(r.pivot),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w),["anchorMin"]=V(r.anchorMin),["anchorMax"]=V(r.anchorMax),["activeSelf"]=r.gameObject.activeSelf,["active"]=r.gameObject.activeInHierarchy,["alpha"]=Alpha(r),["imageEnabled"]=image?(JToken)image.enabled:null,["spriteGuid"]=image?GuidOf(image.sprite):null,["intersectsViewport"]=corners.Max(x=>x.x)>=clip.Min(x=>x.x)&&corners.Min(x=>x.x)<=clip.Max(x=>x.x)&&corners.Max(x=>x.y)>=clip.Min(x=>x.y)&&corners.Min(x=>x.y)<=clip.Max(x=>x.y)};
                    }
                    void Record(string state)
                    {
                        Canvas.ForceUpdateCanvases();var rows=new JArray(mapped.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>{var value=Measure(x.Value);value["id"]=x.Key;value["path"]=PathOf(x.Value,view.Root.transform);return value;}));foreach(var row in rows)Assert.That((float)row["parentSize"][0]>0&&(float)row["parentSize"][1]>0,Is.True,"Actual139 parent sizepositive, neverderivefromsavedzeros.");
                        var native=scroll.content.GetComponent<VerticalLayoutGroup>();var lineRows=new JArray();for(int i=0;i<scroll.content.childCount;i++){var line=(RectTransform)scroll.content.GetChild(i);var size=line.GetComponent<LayoutElement>();Assert.That(size.preferredHeight,Is.EqualTo(146));lineRows.Add(new JObject{["index"]=i,["preferredHeight"]=size.preferredHeight,["rect"]=Measure(line),["tileCount"]=line.childCount});}
                        var bar=scroll.verticalScrollbar;var selected=EventSystem.current.currentSelectedGameObject;states.Add(new JObject{["state"]=state,["root"]=Measure((RectTransform)view.Root.transform),["parent"]=Measure(safe),["picker"]=Measure((RectTransform)view.EmojiPicker.transform),["rows"]=rows,["nativeRows"]=lineRows,["selected"]=selected&&selected.transform.IsChildOf(view.EmojiPicker.transform)?PathOf(selected.transform,view.Root.transform):null,["scroll"]=new JObject{["viewport"]=Measure(scroll.viewport),["content"]=Measure(scroll.content),["normalized"]=V(scroll.normalizedPosition)},["layout"]=new JObject{["spacing"]=native.spacing,["padding"]=new JArray(native.padding.left,native.padding.right,native.padding.top,native.padding.bottom),["childControlWidth"]=native.childControlWidth,["childControlHeight"]=native.childControlHeight},["scrollbar"]=new JObject{["value"]=bar.value,["size"]=bar.size,["direction"]=bar.direction.ToString(),["track"]=Measure((RectTransform)bar.transform),["handle"]=Measure(bar.handleRect)}});Save();
                    }
                }
                finally{windows.Dispose();owner.Dispose();if(events)Object.DestroyImmediate(events);}
                yield return null;
            }
            Assert.That(owners.Count,Is.EqualTo(4));Assert.That(Hash(Asset),Is.EqualTo(sourceHash));Assert.That(Hash(Asset+".meta"),Is.EqualTo(metaHash));proof["complete"]=true;Save();File.WriteAllText(Path.Combine(Folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString());if(phase=="After"){var pin=JObject.Parse(File.ReadAllText(Path.Combine(Folder,"BeforeLatest.json")));string file=(string)pin["manifest"];Assert.That(Hash(file),Is.EqualTo("557e5cc27dc1b0e2c9785504271b479adec22e66a7667af653e51fdbe30c87f7"));Assert.That(Hash(file),Is.EqualTo((string)pin["sha256"]));Compare(proof,JObject.Parse(File.ReadAllText(file)));Save();}
            void Save()=>File.WriteAllText(manifest,proof.ToString(Formatting.None));
        }
        static void Compare(JObject after,JObject before)
        {
            Assert.That((bool)before["complete"],Is.True);Assert.That((string)after["labelsSha256"],Is.EqualTo((string)before["labelsSha256"]));double maximum=0;string worst="";foreach(var owner in after["owners"]){var previous=before["owners"].Single(x=>(int)x["width"]==(int)owner["width"]&&(int)x["height"]==(int)owner["height"]);foreach(var state in owner["states"]){var old=previous["states"].Single(x=>(string)x["state"]==(string)state["state"]);string where=owner["width"]+"/"+state["state"];foreach(string key in new[]{"root","parent","picker"})Near(state[key],old[key],where+"/"+key);foreach(var row in state["rows"])Near(row,old["rows"].Single(x=>(string)x["id"]==(string)row["id"]),where+"/"+row["id"]);foreach(var row in state["nativeRows"])Near(row["rect"],old["nativeRows"].Single(x=>(int)x["index"]==(int)row["index"])["rect"],where+"/native"+row["index"]);foreach(string key in new[]{"viewport","content"})Near(state["scroll"][key],old["scroll"][key],where+"/scroll/"+key);foreach(string key in new[]{"track","handle"})Near(state["scrollbar"][key],old["scrollbar"][key],where+"/bar/"+key);Assert.That(state["layout"].ToString(Formatting.None),Is.EqualTo(old["layout"].ToString(Formatting.None)));Assert.That((string)state["selected"],Is.EqualTo((string)old["selected"]));foreach(string key in new[]{"value","size"})Assert.That((double)state["scrollbar"][key],Is.EqualTo((double)old["scrollbar"][key]).Within(.003));Assert.That((double)state["scroll"]["normalized"][1],Is.EqualTo((double)old["scroll"]["normalized"][1]).Within(.003));}}
            after["maximumAxisError"]=maximum;after["maximumAt"]=worst;Assert.That(maximum,Is.LessThanOrEqualTo(.003),worst);
            void Near(JToken a,JToken b,string where){foreach(string key in new[]{"size","parentSize","parentLocalPivot","corners","pivot","scale","rotation"}){double[] Values(JToken t)=>t is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Select(x=>(double)x).ToArray():Array.Empty<double>();var p=Values(a[key]);var q=Values(b[key]);Assert.That(p.Length,Is.EqualTo(q.Length));for(int i=0;i<p.Length;i++){double d=Math.Abs(p[i]-q[i]);if(d>maximum){maximum=d;worst=where+"/"+key+"/"+i;}}}foreach(string key in new[]{"activeSelf","active","imageEnabled","spriteGuid"})Assert.That(a[key]?.ToString(Formatting.None),Is.EqualTo(b[key]?.ToString(Formatting.None)),where+"/"+key);}
        }
        static IEnumerator Ready(GameButton button)=>Wait(()=>button.gameObject.activeInHierarchy&&button.IsInteractable()&&Alpha(button.transform)>.999f,"Naturalemojipopupalpha/interactable");
        static IEnumerator Wait(Func<bool> condition,string reason){double end=Time.realtimeSinceStartupAsDouble+5;while(!condition()&&Time.realtimeSinceStartupAsDouble<end)yield return null;Assert.That(condition(),Is.True,reason);}
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static void Click(GameButton button){Assert.That(button.gameObject.activeInHierarchy&&button.IsInteractable()&&Alpha(button.transform)>.1f,Is.True);button.FeedbackSound=GameUiFeedback.Sound.Silent;button.onClick.Invoke();}
        static void Silent(GameObject root){foreach(var b in root.GetComponentsInChildren<GameButton>(true))b.FeedbackSound=GameUiFeedback.Sound.Silent;foreach(var a in root.GetComponentsInChildren<AudioSource>(true)){a.Stop();a.clip=null;a.mute=true;}}
        static float Alpha(Transform t){float alpha=1;for(;t;t=t.parent){bool stop=false;foreach(var g in t.GetComponents<CanvasGroup>()){alpha*=g.alpha;stop|=g.ignoreParentGroups;}if(stop)break;}return alpha;}
        static RectTransform At(Transform saved,Transform clone,Transform r)=>(RectTransform)typeof(RosterPageProbe).GetMethod("At",Statics).Invoke(null,new object[]{saved,clone,r});
        static int VerifyMap(BindingMap a,BindingMap b,Transform saved,Transform clone)=>(int)typeof(RosterPageProbe).GetMethod("VerifyMap",Statics).Invoke(null,new object[]{a,b,saved,clone});
        static string PathOf(Transform t,Transform root){var path=new Stack<string>();for(;t!=root;t=t.parent)path.Push(t.name);return string.Join("/",path);}
        static string GuidOf(Object obj)=>obj?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(obj)):null;
        static JArray V(Vector2 v)=>new JArray(v.x,v.y);static string Hash(string path)=>HashBytes(File.ReadAllBytes(path));static string HashText(string text)=>HashBytes(Encoding.UTF8.GetBytes(text));static string HashBytes(byte[] bytes){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
#endif
