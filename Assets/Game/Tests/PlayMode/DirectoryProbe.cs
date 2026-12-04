#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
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
    public sealed class DirectoryProbe
    {
        const string Asset="Assets/Game/Modules/Arena/Res/Prefab/ArenaDirectory.prefab";
        const BindingFlags Statics=BindingFlags.Static|BindingFlags.NonPublic;
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_DIRECTORY_QA");
        static JObject Contract(){Assert.That(string.IsNullOrWhiteSpace(Folder),Is.False);string path=Path.Combine(Folder,"Scope.json");Assert.That(Hash(path),Is.EqualTo("f1b09ceb1fd22c6997d41cc02f57c5d090be36288369224bc1c3085ff4cf643e"));return JObject.Parse(File.ReadAllText(path));}
        static Dictionary<string,RectTransform> Sources(GameObject source,JObject contract)
        {
            var ids=contract["targets"].Select(x=>(string)x["id"]).ToHashSet();var found=new Dictionary<string,RectTransform>();
            foreach(var r in source.GetComponentsInChildren<RectTransform>(true))if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(r,out string guid,out long id)&&guid==(string)contract["guid"]&&ids.Contains(id.ToString(CultureInfo.InvariantCulture)))found.Add(id.ToString(CultureInfo.InvariantCulture),r);
            Assert.That(found.Count,Is.EqualTo(88),"Actual persistent source must resolve all88 original ownidentities, including additions under nestedChoiceBody.");return found;
        }
        [Test] public void SavedOwn88DirectoryRectsUseStandardAnchors()
        {var c=Contract();foreach(var p in Sources(AssetDatabase.LoadAssetAtPath<GameObject>(Asset),c))foreach(float v in new[]{p.Value.anchorMin.x,p.Value.anchorMin.y,p.Value.anchorMax.x,p.Value.anchorMax.y})Assert.That(v==0||v==.5f||v==1,Is.True,"Directory88 canonical: "+p.Key+"/"+p.Value.name);}

        [UnityTest,Timeout(180000)] public IEnumerator ActualDirectoryRowsFilterSearchAndPasswordKeepGeometry()
        {
            Assert.That(Application.isPlaying,Is.True);var c=Contract();string phase=Environment.GetEnvironmentVariable("ASTRAL_DIRECTORY_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);
            foreach(var dependency in c["dependencies"]){string path=(string)dependency["path"];string original=(string)dependency["sha256"];Assert.That(Hash(path)==original||(phase=="After"&&AllowedAfterDependency(path,Hash(path))),Is.True,"Frozen referenced prefab/locale or exact audited After chain: "+path);Assert.That(Hash(path+".meta"),Is.EqualTo((string)dependency["metaSha256"]));}
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Asset);var targets=Sources(source,c);if(phase=="Before"){Assert.That(Hash(Asset),Is.EqualTo((string)c["sourceSha256"]));Assert.That(Hash(Asset+".meta"),Is.EqualTo((string)c["metaSha256"]));}
            var docs=Regex.Matches(File.ReadAllText(Asset),@"(?ms)^--- !u!\d+ &(-?\d+)(?: stripped)?\r?\n.*?(?=^--- |\z)").Cast<Match>().ToDictionary(m=>m.Groups[1].Value,m=>m.Value);
            foreach(var t in c["targets"])Assert.That(HashText(Regex.Replace(docs[(string)t["id"]],@"(?m)^  m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{[^\r\n]+\}","LAYOUT")),Is.EqualTo((string)t["nonLayoutSha256"]));
            var template=source.GetComponent<BindingMap>().Require<GameObject>("row").transform;var rowRects=template.GetComponentsInChildren<RectTransform>(true);
            var observed=new HashSet<RectTransform>();foreach(var map in source.GetComponentsInChildren<BindingMap>(true))
            {
                if(map.transform!=source.transform)observed.Add((RectTransform)map.transform);
                var entries=new SerializedObject(map).FindProperty("entries");for(int i=0;i<entries.arraySize;i++){var e=entries.GetArrayElementAtIndex(i);if(e.FindPropertyRelative("key").stringValue=="label"&&e.FindPropertyRelative("component").objectReferenceValue is GameText text)observed.Add(text.rectTransform);}
            }
            observed.ExceptWith(targets.Values);var hashes=new[]{Asset,Asset+".meta"}.ToDictionary(x=>x,Hash);string run=Path.Combine(Folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);
            var owners=new JArray();var proof=new JObject{["phase"]=phase,["complete"]=false,["owners"]=owners,["hashes"]=JObject.FromObject(hashes),["sourceOwnCount"]=88,["observedNestedAndTemplateCount"]=observed.Count,
                ["method"]="Actual savedDirectory+CreateRoom, UIViewRegistry/ArenaDirectoryBinder/WindowCoordinator; injectableinmemoryHttpMessageHandler andaccount session, realfilter/search/password interactions. Sixactualroom rows fromoriginalzero-height template, native181 LayoutElement/VLG/scroll; sourcehidden andliveclones recordedseparately. NoRoom224/chat/HomeHeroArt/portraitmetadata/network/create/join/claim, noPNG/audio/forcedmesh/glyph. Offscreen height-match Canvas, camera disabled.",
                ["observedSourceIdentities"]=new JArray(observed.OrderBy(x=>PathOf(x,source.transform),StringComparer.Ordinal).Select(x=>Identity(x,source.transform))),["rowSourceIdentities"]=new JArray(rowRects.Select(x=>Identity(x,template))),["savedTemplateSizeDelta"]=V(((RectTransform)template).sizeDelta),["nativeRowPreferredHeight"]=template.GetComponent<LayoutElement>().preferredHeight};string manifest=Path.Combine(run,phase+".json");Save();
            foreach(var ratio in c["ratios"])
            {
                using var render=new AnchorRenderScope(new Vector2Int((int)ratio[0],(int)ratio[1]));render.Camera.enabled=false;using var owner=new BindingScope(CancellationToken.None);using var windows=new WindowCoordinator(owner.Token);using var transport=new Replies();using var api=new ArenaApi(new Uri("http://directory.invalid"),owner.Token,new GameAccountSession("directory-fixture","Fixture","Fixture","c1001"),transport);GameObject events=null;
                try
                {
                    if(!EventSystem.current)events=new GameObject("DirectoryEvents",typeof(EventSystem));var assets=new Assets();var registry=new UIViewRegistry();registry.Register<ArenaDirectory>();registry.Register<ArenaCreateRoom>();
                    var a=registry.CreateAsync<ArenaDirectory>(assets,render.Root.transform,owner);var b=registry.CreateAsync<ArenaCreateRoom>(assets,render.Root.transform,owner);var labels=ArenaLabels.LoadAsync(assets,owner,"zh-Hans","ja");yield return Wait(()=>a.IsCompleted&&b.IsCompleted&&labels.IsCompleted,"Actual directory assets");
                    var view=a.GetAwaiter().GetResult();var create=b.GetAwaiter().GetResult();var locale=labels.GetAwaiter().GetResult();var host=view.Root;var clone=targets.ToDictionary(p=>p.Key,p=>At(source.transform,host.transform,p.Value));var nested=observed.OrderBy(r=>PathOf(r,source.transform),StringComparer.Ordinal).ToDictionary(r=>PathOf(r,source.transform),r=>At(source.transform,host.transform,r));
                    int refs=0;foreach(var map in source.GetComponentsInChildren<BindingMap>(true)){var mapped=map.transform==source.transform?host.transform:At(source.transform,host.transform,map.transform);refs+=VerifyMap(map,mapped.GetComponent<BindingMap>(),source.transform,host.transform);}
                    Silent(host);Silent(create.Root);render.Layer();var binder=new ArenaDirectoryBinder(view,create,locale,api,windows,(_,__)=>throw new InvalidOperationException("Directory geometry must not enterRoom."),()=>Task.CompletedTask,"Fixture");var opening=windows.ShowPageAsync(binder.OpenAsync);yield return Wait(()=>opening.IsCompleted,"Actual directory opening");opening.GetAwaiter().GetResult();yield return Ready(view.Create);yield return Settle();
                    var states=new JArray();var data=new JObject{["width"]=(int)ratio[0],["height"]=(int)ratio[1],["bindingReferencesVerified"]=refs,["states"]=states};owners.Add(data);Record("Main");view.List.verticalNormalizedPosition=.37f;yield return Settle();Record("Scrolled");Click(view.Refresh);yield return Ready(view.Create);yield return Settle();Record("Refreshed");
                    Click(view.Filter);var choice=view.Choice.GetComponent<BindingMap>();var body=choice.Require<RectTransform>("body").GetComponent<BindingMap>();yield return Ready(body.Require<GameButton>("all"));yield return Settle();Record("FilterAll");
                    foreach(var select in new[]{("public","FilterPublic"),("private","FilterPrivate"),("players","PlayersAscending"),("recent","RecentDescending"),("recent","RecentAscending")}){Click(body.Require<GameButton>(select.Item1));yield return Ready(view.Create);yield return Settle();Record(select.Item2);}
                    Click(choice.Require<GameButton>("dismiss"));yield return Wait(()=>!view.Choice.activeInHierarchy,"Naturalfilter close");yield return Settle();Record("FilterClosed");
                    Click(view.Search);yield return Ready(view.SubmitSearch);yield return Settle();Record("SearchOpen");view.Query.SetTextWithoutNotify("Room");Click(view.SubmitSearch);yield return Ready(view.Create);yield return Settle();Record("SearchSubmitted");Click(view.Search);yield return Wait(()=>!view.SearchPanel.activeInHierarchy,"Naturalsearch close");yield return Ready(view.Create);yield return Settle();Record("SearchCancelled");
                    var privateRow=view.List.content.Cast<Transform>().First(x=>x.gameObject.activeInHierarchy).GetComponent<BindingMap>();Click(privateRow.Require<GameButton>("join"));var password=ArenaPasswordEntry.FromInstance(view.Password);yield return Ready(password.Confirm);yield return Settle();Record("PasswordOpen");Click(password.Dismiss);yield return Wait(()=>!view.Password.activeInHierarchy,"Naturalpassword close");yield return Settle();Record("PasswordClosed");
                    transport.Empty=true;Click(view.Refresh);yield return Ready(view.Create);yield return Settle();Record("Empty");Assert.That(transport.Forbidden,Is.Zero);data["reads"]=transport.Reads;data["auditRequests"]=transport.Audits;data["neverNaturallyActiveIds"]=new JArray(clone.Keys.Where(id=>!states.Any(s=>(bool)s["rows"].Single(x=>(string)x["id"]==id)["active"])));Save();
                    void Record(string state)
                    {
                        JObject Measure(RectTransform r)
                        {
                            var parent=r.parent as RectTransform;var graphic=r.GetComponent<Graphic>();return new JObject{["size"]=V(r.rect.size),["parentSize"]=parent?V(parent.rect.size):null,["parentLocalPivot"]=parent?V(parent.InverseTransformPoint(r.position)):null,["corners"]=new JArray(render.Corners(r).Select(x=>(JToken)V(x))),["pivot"]=V(r.pivot),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["anchorMin"]=V(r.anchorMin),["anchorMax"]=V(r.anchorMax),["active"]=r.gameObject.activeInHierarchy,["parentResolved"]=parent&&parent.rect.width>0&&parent.rect.height>0,["alpha"]=Alpha(r),["graphicEnabled"]=graphic?(JToken)graphic.enabled:null,["spriteGuid"]=graphic is Image image?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(image.sprite)):null};
                        }
                        var own=new JArray(clone.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>{var m=Measure(x.Value);m["id"]=x.Key;m["path"]=PathOf(x.Value,host.transform);return m;}));foreach(var row in own)if((bool)row["active"])Assert.That((bool)row["parentResolved"],Is.True,"Naturally active source parent: "+state+"/"+row["id"]);
                        var live=new JArray();foreach(Transform row in view.List.content){if(!row.gameObject.activeInHierarchy)continue;var rowMap=row.GetComponent<BindingMap>();if(!rowMap)continue;Assert.That(Mathf.Abs(((RectTransform)row).rect.height-template.GetComponent<LayoutElement>().preferredHeight),Is.LessThanOrEqualTo(.003f),"Real native row height, not hidden template inference.");int verified=0;foreach(var map in template.GetComponentsInChildren<BindingMap>(true)){var target=map.transform==template?row:At(template,row,map.transform);verified+=VerifyMap(map,target.GetComponent<BindingMap>(),template,row);}var sampled=new JArray(rowRects.Select(r=>{var mapped=r==template?(RectTransform)row:At(template,row,r);var m=Measure(mapped);m["key"]=PathOf(r,template);return m;}));live.Add(new JObject{["index"]=row.GetSiblingIndex(),["bindingReferencesVerified"]=verified,["rects"]=sampled});}
                        var observedRects=new JArray(nested.Select(x=>{var m=Measure(x.Value);m["key"]=x.Key;return m;}));states.Add(new JObject{["state"]=state,["root"]=Measure((RectTransform)host.transform),["parent"]=Measure((RectTransform)host.transform.parent),["rows"]=own,["observed"]=observedRects,["actualRoomRows"]=live,["scroll"]=new JObject{["viewport"]=Measure(view.List.viewport),["content"]=Measure(view.List.content),["normalized"]=V(view.List.normalizedPosition)}});Save();
                    }
                }
                finally{windows.Dispose();owner.Dispose();if(events)Object.DestroyImmediate(events);}
                yield return null;
            }
            Assert.That(owners.Count,Is.EqualTo(4));Assert.That(owners.All(x=>x["states"].Count()==16),Is.True);foreach(var p in hashes)Assert.That(Hash(p.Key),Is.EqualTo(p.Value));proof["complete"]=true;Save();File.WriteAllText(Path.Combine(Folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString());
            if(phase=="After")
            {string baseline=(string)JObject.Parse(File.ReadAllText(Path.Combine(Folder,"BeforeLatest.json")))["manifest"];Assert.That(Hash(baseline),Is.EqualTo("7b9886a838d1097f1da7781f39e5a6dd0ed2a63aa2c24d92dc9e003a76afe353"));Compare(proof,JObject.Parse(File.ReadAllText(baseline)));}
            void Save()=>File.WriteAllText(manifest,proof.ToString(Formatting.None));
        }
        static void Compare(JObject a,JObject b)
        {
            Assert.That((bool)b["complete"],Is.True);double maximum=0;foreach(var owner in a["owners"]){var prior=b["owners"].Single(x=>(int)x["width"]==(int)owner["width"]&&(int)x["height"]==(int)owner["height"]);foreach(var state in owner["states"]){var old=prior["states"].Single(x=>(string)x["state"]==(string)state["state"]);foreach(string role in new[]{"root","parent"})Near(state[role],old[role]);foreach(var row in state["rows"])Near(row,old["rows"].Single(x=>(string)x["id"]==(string)row["id"]));foreach(var r in state["observed"])Near(r,old["observed"].Single(x=>(string)x["key"]==(string)r["key"]));foreach(string role in new[]{"viewport","content"})Near(state["scroll"][role],old["scroll"][role]);Assert.That(state["actualRoomRows"].Count(),Is.EqualTo(old["actualRoomRows"].Count()));for(int i=0;i<state["actualRoomRows"].Count();i++)foreach(var r in state["actualRoomRows"][i]["rects"])Near(r,old["actualRoomRows"][i]["rects"].Single(x=>(string)x["key"]==(string)r["key"]));}}
            Assert.That(maximum,Is.LessThanOrEqualTo(.003),"All88 actualsource/observednested/nativeclonedrows andscroll geometry; zero-height originaltemplate retained, never assumed181.");
            void Near(JToken x,JToken y){foreach(string field in new[]{"size","parentSize","parentLocalPivot","corners","pivot","scale"}){double[] Values(JToken z)=>z is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Select(v=>(double)v).ToArray():Array.Empty<double>();var p=Values(x[field]);var q=Values(y[field]);Assert.That(p.Length,Is.EqualTo(q.Length));for(int i=0;i<p.Length;i++)maximum=Math.Max(maximum,Math.Abs(p[i]-q[i]));}foreach(string key in new[]{"active","graphicEnabled","spriteGuid"})if(x[key]!=null)Assert.That((string)x[key],Is.EqualTo((string)y[key]),key);}
        }
        static bool AllowedAfterDependency(string path,string hash)
        {
            // Exact adopted raw transitions: SharedTooltipToast/RootAdopted+ToastRawAudit,
            // DialogFilterGreen/DialogAdopted. Original dependency hashes/metas remain frozen.
            switch(path.Replace('\\','/'))
            {
                case "Assets/Game/Common/Res/Prefab/GameToast.prefab":return hash=="16946092f6fd18bd374f9101882695a94f4ba7e804ce696e8d9ad55aaaaad6d4";
                case "Assets/Game/Modules/Arena/Res/Prefab/ArenaCreateRoom.prefab":return hash=="74cd5337ec280be161fdb2d46af23f1e5ad4e0eae1b4bfa973df346dd50d108f";
                case "Assets/Game/Modules/Arena/Res/Prefab/ArenaPasswordEntry.prefab":
                    // The latter is the separately raw-audited Response39 candidate, not a claim
                    // that the rejected joint Hero31 V1 had passed geometry or was adopted.
                    return hash=="025f220a1485649ca2f7e5a4b6914a8076d7ba777225a384ffa036356e3174d7"||hash=="81aadebc96f1bbea9cf226e74f335749650e36905764b058bad07a04b84f4581";
                default:return false;
            }
        }
        static IEnumerator Ready(GameButton b)=>Wait(()=>b.gameObject.activeInHierarchy&&b.IsInteractable()&&Alpha(b.transform)>.1f,"Naturalwindow interactable: "+b.name);
        static IEnumerator Wait(Func<bool> ready,string reason){double end=Time.realtimeSinceStartupAsDouble+4;while(!ready()&&Time.realtimeSinceStartupAsDouble<end)yield return null;Assert.That(ready(),Is.True,reason);}
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static void Click(GameButton b){Assert.That(b.gameObject.activeInHierarchy&&b.IsInteractable()&&Alpha(b.transform)>.1f,Is.True,b.name);b.FeedbackSound=GameUiFeedback.Sound.Silent;b.onClick.Invoke();}
        static float Alpha(Transform t){float value=1;for(;t;t=t.parent){bool stop=false;foreach(var g in t.GetComponents<CanvasGroup>()){value*=g.alpha;stop|=g.ignoreParentGroups;}if(stop)break;}return value;}
        static void Silent(GameObject root){foreach(var b in root.GetComponentsInChildren<GameButton>(true))b.FeedbackSound=GameUiFeedback.Sound.Silent;}
        static RectTransform At(Transform saved,Transform clone,Transform value)=>(RectTransform)typeof(RosterPageProbe).GetMethod("At",Statics).Invoke(null,new object[]{saved,clone,value});
        static int VerifyMap(BindingMap saved,BindingMap clone,Transform savedRoot,Transform cloneRoot)=>(int)typeof(RosterPageProbe).GetMethod("VerifyMap",Statics).Invoke(null,new object[]{saved,clone,savedRoot,cloneRoot});
        static string PathOf(Transform t,Transform root){var names=new Stack<string>();for(;t!=root;t=t.parent)names.Push(t.name);return string.Join("/",names);}
        static JObject Identity(RectTransform r,Transform root)
        {var original=global::AstralOath.Editor.NamePrefabs.GetCorrespondingObjectFromOriginalSource(r);if(!original)original=r;Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id),Is.True);return new JObject{["path"]=PathOf(r,root),["originalGuid"]=guid,["originalId"]=id.ToString(CultureInfo.InvariantCulture),["originalAsset"]=AssetDatabase.GetAssetPath(original)};}
        static JArray V(Vector2 v)=>new JArray(v.x,v.y);
        static string Hash(string p)=>HashBytes(File.ReadAllBytes(p));static string HashText(string s)=>HashBytes(Encoding.UTF8.GetBytes(s));static string HashBytes(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
        sealed class Assets:IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope scope)where T:Object=>Task.FromResult(global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<T>(address==ArenaDirectory.Address?Asset:address==ArenaCreateRoom.Address?"Assets/Game/Modules/Arena/Res/Prefab/ArenaCreateRoom.prefab":address==ArenaLabels.Address?"Assets/Game/Modules/Arena/Configs/ArenaZhHans.json":throw new InvalidOperationException("Unexpected directory asset: "+address)));
        }
        sealed class Replies:HttpMessageHandler
        {
            internal bool Empty;internal int Reads,Audits,Forbidden;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                token.ThrowIfCancellationRequested();if(request.Headers.Authorization?.Parameter!="directory-fixture")throw new InvalidOperationException("Only isolatedfixture identity is permitted.");string path=request.RequestUri.AbsolutePath;HttpResponseMessage response;
                if(path=="/api/arena/rooms/current"&&request.Method==HttpMethod.Get){Reads++;response=new HttpResponseMessage(HttpStatusCode.NoContent);}
                else if(path=="/api/arena/rooms"&&request.Method==HttpMethod.Get)
                {
                    Reads++;var q=request.RequestUri.Query.TrimStart('?').Split('&').Where(x=>x.Length>0).Select(x=>x.Split(new[]{'='},2)).ToDictionary(x=>Uri.UnescapeDataString(x[0]),x=>x.Length>1?Uri.UnescapeDataString(x[1]):"");var rooms=Enumerable.Range(0,Empty?0:6).Select(i=>new JObject{["id"]="Room"+i,["name"]="Room"+i,["rule"]="basic",["capacity"]=8,["memberCount"]=i+1,["requiresPassword"]=i%2==0,["host"]=new JObject{["id"]="Host"+i,["displayName"]="Owner"+i,["avatarId"]="c1001"}});
                    if(q.TryGetValue("visibility",out string v)&&v!="all")rooms=rooms.Where(x=>(bool)x["requiresPassword"]==(v=="private"));if(q.TryGetValue("query",out string query)&&query.Length>0)rooms=rooms.Where(x=>((string)x["name"]).Contains(query));if(q.TryGetValue("direction",out string direction)&&direction=="asc")rooms=rooms.Reverse();response=new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(new JObject{["rooms"]=new JArray(rooms)}.ToString(Formatting.None),Encoding.UTF8,"application/json")};
                }
                else if(path=="/api/arena/telemetry"&&request.Method==HttpMethod.Post){Audits++;response=new HttpResponseMessage(HttpStatusCode.NoContent);}
                else{Forbidden++;throw new InvalidOperationException("Directory geometry forbids create/join/chat/other network routes: "+path);}return Task.FromResult(response);
            }
        }
    }
}
#endif
