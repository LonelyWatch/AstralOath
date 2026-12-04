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
    public sealed class RoomTailProbe
    {
        const string Asset="Assets/Game/Modules/Arena/Res/Prefab/ArenaRoom.prefab";
        const BindingFlags Statics=BindingFlags.NonPublic|BindingFlags.Static;
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_ROOM_TAIL_QA");
        sealed class Feed:Stream
        {
            readonly Queue<byte[]> queue=new Queue<byte[]>();byte[] current;int offset;bool closed;TaskCompletionSource<bool> signal=NewSignal();
            static TaskCompletionSource<bool> NewSignal()=>new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal void Push(){lock(queue){queue.Enqueue(Encoding.UTF8.GetBytes("{\"kind\":\"room\"}\n"));signal.TrySetResult(true);}}
            public override async Task<int> ReadAsync(byte[] buffer,int start,int count,CancellationToken token)
            {
                while(true){Task wait;lock(queue){if(current==null&&queue.Count>0){current=queue.Dequeue();offset=0;}if(current!=null){int n=Math.Min(count,current.Length-offset);Array.Copy(current,offset,buffer,start,n);offset+=n;if(offset==current.Length)current=null;return n;}if(closed)return 0;if(signal.Task.IsCompleted)signal=NewSignal();wait=signal.Task;}using var cancel=token.Register(()=>{lock(queue)signal.TrySetCanceled(token);});await wait;token.ThrowIfCancellationRequested();}
            }
            protected override void Dispose(bool disposing){lock(queue){closed=true;signal.TrySetResult(true);}base.Dispose(disposing);}
            public override bool CanRead=>true;public override bool CanSeek=>false;public override bool CanWrite=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}public override void Flush(){}public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();
        }
        sealed class Replies:HttpMessageHandler
        {
            internal ArenaRoomState State;internal Feed Current;internal int Events,Reads,Forbidden;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                string path=request.RequestUri.AbsolutePath;if(request.Method==HttpMethod.Get&&path.EndsWith("/rooms/r/events",StringComparison.Ordinal)){Events++;Current?.Dispose();Current=new Feed();return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StreamContent(Current)});}
                if(request.Method==HttpMethod.Get&&path.EndsWith("/rooms/r",StringComparison.Ordinal)){Reads++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonUtility.ToJson(State),Encoding.UTF8,"application/json")});}
                Forbidden++;throw new InvalidOperationException("RoomTail must never submitsettings/chat/navigation oruseotherrequests: "+request.Method+" "+path);
            }
            protected override void Dispose(bool disposing){Current?.Dispose();base.Dispose(disposing);}
        }
        static JObject Contract(){Assert.That(string.IsNullOrWhiteSpace(Folder),Is.False);string p=Path.Combine(Folder,"Scope.json");Assert.That(Hash(p),Is.EqualTo("6082e9ad7190f85341f4aa3b17df3a4defbd0ebf27af9d83cf8656b300c3a780"));return JObject.Parse(File.ReadAllText(p));}
        static Dictionary<string,RectTransform> Own(GameObject source,JObject c)
        {
            var ids=c["targets"].Select(x=>(string)x["id"]).ToHashSet();var result=new Dictionary<string,RectTransform>();foreach(var r in source.GetComponentsInChildren<RectTransform>(true))if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(r,out string guid,out long id)&&guid==(string)c["guid"]&&ids.Contains(id.ToString(CultureInfo.InvariantCulture)))result.Add(id.ToString(CultureInfo.InvariantCulture),r);Assert.That(result.Count,Is.EqualTo(55));return result;
        }
        static RectTransform Placement(BindingMap map,string role)=>role switch{"Host"=>(RectTransform)map.Require<BindingMap>("host").transform,"Guest"=>(RectTransform)map.Require<BindingMap>("guest").transform,"Member"=>(RectTransform)map.Require<GameObject>("memberRow").GetComponent<BindingMap>().Require<BindingMap>("avatar").transform,"Start"=>(RectTransform)map.Require<GameButton>("start").transform,_=>throw new InvalidOperationException()};
        static Dictionary<string,RectTransform> Placements(GameObject source,JObject c)
        {
            var result=new Dictionary<string,RectTransform>();foreach(var p in c["placements"]){string role=(string)p["role"];var r=Placement(source.GetComponent<BindingMap>(),role);var original=global::AstralOath.Editor.NamePrefabs.GetCorrespondingObjectFromOriginalSource(r);Assert.That(original,Is.Not.Null);Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id),Is.True);Assert.That(guid,Is.EqualTo((string)p["sourceGuid"]));Assert.That(id.ToString(CultureInfo.InvariantCulture),Is.EqualTo((string)p["sourceRectId"]));result.Add(role,r);}return result;
        }
        [Test] public void SavedRoom55AndFourConsumerPlacementsUseStandardAnchors()
        {
            var c=Contract();var source=AssetDatabase.LoadAssetAtPath<GameObject>(Asset);foreach(var r in Own(source,c).Values.Concat(Placements(source,c).Values))foreach(float n in new[]{r.anchorMin.x,r.anchorMin.y,r.anchorMax.x,r.anchorMax.y})Assert.That(n==0||n==.5f||n==1,Is.True,"RoomTail59 canonical: "+r.name);
        }
        [UnityTest,Timeout(180000)] public IEnumerator RealRoomSnapshotsMembersAndSettingsKeepGeometry()
        {
            var c=Contract();string phase=Environment.GetEnvironmentVariable("ASTRAL_ROOM_TAIL_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);byte[] sourceBytes=File.ReadAllBytes(Asset),metaBytes=File.ReadAllBytes(Asset+".meta");string sourceHash=HashBytes(sourceBytes);Assert.That(HashBytes(metaBytes),Is.EqualTo((string)c["metaSha256"]));var source=AssetDatabase.LoadAssetAtPath<GameObject>(Asset);var targets=Own(source,c);var slots=Placements(source,c);
            var docs=Regex.Matches(Encoding.UTF8.GetString(sourceBytes),@"(?ms)^--- !u!\d+ &(-?\d+)(?: stripped)?\r?\n.*?(?=^--- |\z)").Cast<Match>().ToDictionary(x=>x.Groups[1].Value,x=>x.Value);foreach(var t in c["targets"]){string d=docs[(string)t["id"]];if(phase=="Before")Assert.That(HashText(d),Is.EqualTo((string)t["docSha256"]));Assert.That(HashText(Regex.Replace(d,@"(?m)^  m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{[^\r\n]+\}","LAYOUT")),Is.EqualTo((string)t["nonLayoutSha256"]));}foreach(var p in c["placements"]){string d=docs[(string)p["instanceId"]];if(phase=="Before")Assert.That(HashText(d),Is.EqualTo((string)p["instanceDocSha256"]));string pattern=@"(?m)^    - target: \{fileID: "+p["sourceRectId"]+", guid: "+p["sourceGuid"]+@", type: 3\}\r?\n      propertyPath: m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.[xy]\r?\n      value: [^\r\n]*\r?\n      objectReference: \{fileID: 0\}\r?\n";Assert.That(HashText(Regex.Replace(d,pattern,"")),Is.EqualTo((string)p["nonLayoutSha256"]));}
            string run=Path.Combine(Folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);File.WriteAllBytes(Path.Combine(run,phase=="Before"?"SourceBefore.prefab":"SourceAfter.prefab"),sourceBytes);File.WriteAllBytes(Path.Combine(run,phase=="Before"?"SourceBefore.prefab.meta":"SourceAfter.prefab.meta"),metaBytes);string manifest=Path.Combine(run,phase+".json");var owners=new JArray();var proof=new JObject{["phase"]=phase,["complete"]=false,["sourceSha256"]=sourceHash,["sourceSnapshot"]=Path.Combine(run,phase=="Before"?"SourceBefore.prefab":"SourceAfter.prefab"),["owners"]=owners,
                ["method"]="ActualArenaRoomBinder/WindowCoordinator withpureinmemoryHttpHandler+Stream feed. InitialOpenandrealroom events/GET snapshots invokeactualRender; noTCP/socket/network, allwrites/chat/otherrequests throw. 55own sourceIDs+4exactnestedsourceGUID/fileID/instanceplacements; full siblingindex/type/BindingMap checks. Actualruntime-sourcebytes saved here, nooldEmoji c82e fullsourceassert. MemberTemplate remainsnativehiddenH0, actualGrid clones420x100 mappedseparately; neverpresentcloneasprototype. Onlycurrentselectedsettings option clicks orlocalSelectable.Select, noAPIsetting writes. Emoji existingboundary only; Chat32/Toastsource3 excluded, noPNG/audio/mesh/glyph."};Save();
            foreach(var ratio in c["ratios"])
            {
                using var render=new AnchorRenderScope(new Vector2Int((int)ratio[0],(int)ratio[1]));render.Camera.enabled=false;using var owner=new BindingScope(CancellationToken.None);using var windows=new WindowCoordinator(owner.Token);using var replies=new Replies{State=State(1)};using var api=new ArenaApi(new Uri("http://roomtail.invalid/"),owner.Token,new GameAccountSession("roomtail-fixture","Fixture","Host","c1001"),replies);GameObject events=null;
                try
                {
                    if(!EventSystem.current)events=new GameObject("RoomTailEvents",typeof(EventSystem));var safe=AnchorRenderScope.Box(render.Root.transform,"RoomTailSafe",Vector2.zero,Vector2.zero);Safe(false);var assets=(IAssetService)Activator.CreateInstance(typeof(EmojiAnchorProbe).GetNestedType("Assets",BindingFlags.NonPublic),true);var registry=new UIViewRegistry();registry.Register<ArenaRoom>();var create=registry.CreateAsync<ArenaRoom>(assets,safe,owner);var labels=ArenaLabels.LoadAsync(assets,owner,"zh-Hans","ja");yield return Wait(()=>create.IsCompleted&&labels.IsCompleted,"CurrentRoom assets");var view=create.GetAwaiter().GetResult();var map=view.Root.GetComponent<BindingMap>();var mapped=targets.ToDictionary(x=>x.Key,x=>At(source.transform,view.Root.transform,x.Value));var placed=slots.ToDictionary(x=>x.Key,x=>At(source.transform,view.Root.transform,x.Value));int references=0;foreach(var m in source.GetComponentsInChildren<BindingMap>(true)){var t=m.transform==source.transform?view.Root.transform:At(source.transform,view.Root.transform,m.transform);references+=VerifyMap(m,t.GetComponent<BindingMap>(),source.transform,view.Root.transform);}
                    var binder=new ArenaRoomBinder(view,labels.GetAwaiter().GetResult(),api,windows,()=>Task.CompletedTask);Silent(view.Root);render.Layer();var opening=windows.ShowPageAsync(scope=>binder.OpenAsync(replies.State,scope));yield return Wait(()=>opening.IsCompleted&&replies.Events==1,"Actualroomopen/feed");opening.GetAwaiter().GetResult();yield return Settle();Silent(view.Root);var states=new JArray();owners.Add(new JObject{["width"]=(int)ratio[0],["height"]=(int)ratio[1],["bindingReferencesVerified"]=references,["states"]=states});
                    Record("HostOnly");yield return Snapshot(State(1,locked:true));Record("Locked");yield return Snapshot(State(2));Record("Guest");yield return Snapshot(State(2,ready:true));Record("GuestReady");yield return Snapshot(State(8,ready:true));Record("Members8");view.Members.horizontalNormalizedPosition=.37f;yield return Settle();Record("MemberScroll37");Safe(true);yield return Settle();Record("Inset");Safe(false);yield return Settle();Record("Restored");yield return Snapshot(State(8,ready:true,rule:"wild"));Record("NonBasic");yield return Snapshot(State(8,ready:true));Record("BasicRestored");
                    Click(map.Require<GameButton>("prebanCount"));var preban=map.Require<GameObject>("prebanPicker").GetComponent<BindingMap>();yield return Ready(preban.Require<GameButton>("choice2"));yield return Settle();Assert.That(preban.Require<Image>("selected2").enabled,Is.True);Record("Preban");Safe(true);yield return Settle();Record("PrebanInset");Safe(false);yield return Settle();Click(preban.Require<GameButton>("choice2"));yield return Wait(()=>!preban.gameObject.activeInHierarchy,"Onlycurrentpreban choice closeswithoutAPIwrite");
                    Click(map.Require<GameButton>("banProtection"));var protection=map.Require<GameObject>("protectionPicker").GetComponent<BindingMap>();yield return Ready(protection.Require<GameButton>("choice1"));yield return Settle();Assert.That(protection.Require<Image>("selected1").enabled,Is.True);Record("Protection");protection.Require<GameButton>("choice1").Select();yield return Settle();Record("ProtectionSelected");Click(protection.Require<GameButton>("choice1"));yield return Wait(()=>!protection.gameObject.activeInHierarchy,"Onlycurrentprotection choice closeswithoutAPIwrite");
                    opening=windows.ShowPageAsync(scope=>binder.OpenAsync(replies.State,scope));yield return Wait(()=>opening.IsCompleted&&replies.Events==2,"Actualpageclose/reopen");opening.GetAwaiter().GetResult();yield return Settle();Silent(view.Root);Record("Reopened");Assert.That(replies.Forbidden,Is.Zero);Assert.That(states.Count,Is.EqualTo(15));Save();
                    IEnumerator Snapshot(ArenaRoomState value){int reads=replies.Reads;replies.State=value;replies.Current.Push();yield return Wait(()=>replies.Reads>reads&&view.Count.text==value.room.memberCount+"/8"&&view.RoomLock.gameObject.activeSelf==value.room.requiresPassword&&map.Require<GameObject>("draftSettings").activeSelf==(value.room.rule=="basic")&&view.Guest.gameObject.activeSelf==(value.members.Length>1),"Actualread-onlyroom event snapshot");yield return Settle();Silent(view.Root);Assert.That(MemberRows().Length,Is.EqualTo(value.members.Length));}
                    GameObject[] MemberRows()=>view.Members.content.Cast<Transform>().Where(x=>x.gameObject.activeSelf).Select(x=>x.gameObject).ToArray();
                    void Safe(bool inset){safe.anchorMin=inset?new Vector2(.06f,.07f):Vector2.zero;safe.anchorMax=inset?new Vector2(.94f,.91f):Vector2.one;safe.offsetMin=safe.offsetMax=Vector2.zero;}
                    JObject Measure(RectTransform r){var p=r.parent as RectTransform;var image=r.GetComponent<Image>();return new JObject{["size"]=V(r.rect.size),["parentSize"]=p?V(p.rect.size):null,["parentLocalPivot"]=p?V(p.InverseTransformPoint(r.position)):null,["corners"]=new JArray(render.Corners(r).Select(x=>(JToken)V(x))),["pivot"]=V(r.pivot),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w),["anchorMin"]=V(r.anchorMin),["anchorMax"]=V(r.anchorMax),["activeSelf"]=r.gameObject.activeSelf,["active"]=r.gameObject.activeInHierarchy,["alpha"]=Alpha(r),["imageEnabled"]=image?(JToken)image.enabled:null,["spriteGuid"]=image?GuidOf(image.sprite):null};}
                    void Record(string state)
                    {
                        Canvas.ForceUpdateCanvases();var rows=new JArray(mapped.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>{var m=Measure(x.Value);m["id"]=x.Key;m["path"]=PathOf(x.Value,view.Root.transform);return m;}));var placementRows=new JArray(placed.Select(x=>{var m=Measure(x.Value);m["role"]=x.Key;return m;}));foreach(var item in rows){var role=c["targets"].Single(x=>(string)x["id"]==(string)item["id"]);if(!(bool)role["hiddenZeroTemplate"])Assert.That((float)item["parentSize"][0]>0&&(float)item["parentSize"][1]>0,Is.True,"Actual non-template parent positive");}foreach(var item in placementRows)if((string)item["role"]!="Member")Assert.That((float)item["parentSize"][0]>0&&(float)item["parentSize"][1]>0,Is.True,"Actual non-template consumer parent positive");var saved=view.MemberRow;Assert.That(saved.activeSelf,Is.False,"Actualhiddenprototype staysinactive");Assert.That(((RectTransform)saved.transform).rect.height,Is.Zero,"HiddenprototypeH0 neverreplacedwithclone100");
                        var template=source.GetComponent<BindingMap>().Require<GameObject>("memberRow");var members=new JArray();var live=MemberRows();for(int i=0;i<live.Length;i++){var row=live[i];int refs=0;foreach(var m in template.GetComponentsInChildren<BindingMap>(true)){var t=m.transform==template.transform?row.transform:At(template.transform,row.transform,m.transform);refs+=VerifyMap(m,t.GetComponent<BindingMap>(),template.transform,row.transform);}var root=(RectTransform)row.transform;Assert.That(root.rect.width,Is.EqualTo(420).Within(.003));Assert.That(root.rect.height,Is.EqualTo(100).Within(.003));members.Add(new JObject{["index"]=i,["bindingReferencesVerified"]=refs,["rects"]=new JArray(template.GetComponentsInChildren<RectTransform>(true).Select(x=>{var t=x.transform==template.transform?root:At(template.transform,row.transform,x);var m=Measure(t);m["path"]=PathOf(x,template.transform);return m;}))});}
                        var grid=view.Members.content.GetComponent<GridLayoutGroup>();var emoji=map.Require<GameObject>("emojiPicker").GetComponent<BindingMap>().Require<ScrollRect>("choices");states.Add(new JObject{["state"]=state,["root"]=Measure((RectTransform)view.Root.transform),["parent"]=Measure(safe),["rows"]=rows,["placements"]=placementRows,["prototype"]=Measure((RectTransform)saved.transform),["clones"]=members,["grid"]=new JObject{["cell"]=V(grid.cellSize),["spacing"]=V(grid.spacing),["constraint"]=grid.constraint.ToString(),["count"]=grid.constraintCount},["members"]=new JObject{["viewport"]=Measure(view.Members.viewport),["content"]=Measure(view.Members.content),["normalized"]=V(view.Members.normalizedPosition)},["heading"]=new JObject{["name"]=Measure(view.RoomName.rectTransform),["lock"]=Measure(view.RoomLock.rectTransform)},["emojiBoundary"]=new JObject{["root"]=Measure((RectTransform)map.Require<GameObject>("emojiPicker").transform),["panel"]=Measure((RectTransform)emoji.transform.parent),["scroll"]=Measure((RectTransform)emoji.transform),["content"]=Measure(emoji.content),["track"]=Measure((RectTransform)emoji.verticalScrollbar.transform),["thumb"]=Measure(emoji.verticalScrollbar.handleRect)}});Save();
                    }
                }
                finally{windows.Dispose();owner.Dispose();if(events)Object.DestroyImmediate(events);}
                yield return null;
            }
            Assert.That(owners.Count,Is.EqualTo(4));Assert.That(Hash(Asset),Is.EqualTo(sourceHash));Assert.That(Hash(Asset+".meta"),Is.EqualTo(HashBytes(metaBytes)));proof["complete"]=true;Save();File.WriteAllText(Path.Combine(Folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString());if(phase=="After"){var pin=JObject.Parse(File.ReadAllText(Path.Combine(Folder,"BeforeLatest.json")));string file=(string)pin["manifest"];Assert.That(Hash(file),Is.EqualTo("eed289a60e924c8c683e09098ad6f526583bb3b49abf19152d7105ce3fa1ca27"));Assert.That(Hash(file),Is.EqualTo((string)pin["sha256"]));Compare(proof,JObject.Parse(File.ReadAllText(file)));Save();}
            void Save()=>File.WriteAllText(manifest,proof.ToString(Formatting.None));
        }
        static ArenaRoomState State(int count,bool locked=false,bool ready=false,string rule="basic")
        {
            var members=Enumerable.Range(0,count).Select(i=>new ArenaPlayer{id=i==0?"Fixture":"Guest"+i,displayName=i==0?"Host":"Guest"+i,avatarId="c1001"}).ToArray();return new ArenaRoomState{room=new ArenaRoomInfo{id="r",name="Fixture",host=members[0],rule=rule,requiresPassword=locked,allowChat=true,memberCount=count,capacity=8,prebanCount=2,banProtection=true,firstPick="host"},members=members,supportsDraftReady=true,readyPlayerIds=ready&&count>1?new[]{members[1].id}:Array.Empty<string>()};
        }
        static void Compare(JObject after,JObject before)
        {
            Assert.That((bool)before["complete"],Is.True);double maximum=0;string worst="";foreach(var owner in after["owners"]){var previous=before["owners"].Single(x=>(int)x["width"]==(int)owner["width"]&&(int)x["height"]==(int)owner["height"]);foreach(var state in owner["states"]){var old=previous["states"].Single(x=>(string)x["state"]==(string)state["state"]);string w=owner["width"]+"/"+state["state"];foreach(string key in new[]{"root","parent","prototype"})Near(state[key],old[key],w+"/"+key);foreach(var row in state["rows"])Near(row,old["rows"].Single(x=>(string)x["id"]==(string)row["id"]),w+"/"+row["id"]);foreach(var row in state["placements"])Near(row,old["placements"].Single(x=>(string)x["role"]==(string)row["role"]),w+"/"+row["role"]);Assert.That(state["clones"].Count(),Is.EqualTo(old["clones"].Count()));foreach(var clone in state["clones"]){var p=old["clones"].Single(x=>(int)x["index"]==(int)clone["index"]);foreach(var rect in clone["rects"])Near(rect,p["rects"].Single(x=>(string)x["path"]==(string)rect["path"]),w+"/clone"+clone["index"]+"/"+rect["path"]);}foreach(string key in new[]{"viewport","content"})Near(state["members"][key],old["members"][key],w+"/members/"+key);foreach(string key in new[]{"name","lock"})Near(state["heading"][key],old["heading"][key],w+"/heading/"+key);foreach(JProperty p in state["emojiBoundary"])Near(p.Value,old["emojiBoundary"][p.Name],w+"/emoji/"+p.Name);Assert.That(state["grid"].ToString(Formatting.None),Is.EqualTo(old["grid"].ToString(Formatting.None)));if((double)old["members"]["content"]["size"][0]>(double)old["members"]["viewport"]["size"][0]+.003)Assert.That((double)state["members"]["normalized"][0],Is.EqualTo((double)old["members"]["normalized"][0]).Within(.003));}}
            after["maximumAxisError"]=maximum;after["maximumAt"]=worst;Assert.That(maximum,Is.LessThanOrEqualTo(.003),worst);
            void Near(JToken a,JToken b,string where){foreach(string key in new[]{"size","parentSize","parentLocalPivot","corners","pivot","scale","rotation"}){double[] Values(JToken t)=>t is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Select(x=>(double)x).ToArray():Array.Empty<double>();var p=Values(a[key]);var q=Values(b[key]);Assert.That(p.Length,Is.EqualTo(q.Length));for(int i=0;i<p.Length;i++){double e=Math.Abs(p[i]-q[i]);if(e>maximum){maximum=e;worst=where+"/"+key+"/"+i;}}}foreach(string key in new[]{"activeSelf","active","imageEnabled","spriteGuid"})Assert.That(a[key]?.ToString(Formatting.None),Is.EqualTo(b[key]?.ToString(Formatting.None)),where+"/"+key);}
        }
        static IEnumerator Ready(GameButton b)=>Wait(()=>b.gameObject.activeInHierarchy&&b.IsInteractable()&&Alpha(b.transform)>.999f,"Actualsettingspopupopen");
        static IEnumerator Wait(Func<bool> condition,string reason){double end=Time.realtimeSinceStartupAsDouble+5;while(!condition()&&Time.realtimeSinceStartupAsDouble<end)yield return null;Assert.That(condition(),Is.True,reason);}
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static void Click(GameButton b){Assert.That(b.gameObject.activeInHierarchy&&b.IsInteractable()&&Alpha(b.transform)>.1f,Is.True);b.FeedbackSound=GameUiFeedback.Sound.Silent;b.onClick.Invoke();}
        static void Silent(GameObject root){foreach(var b in root.GetComponentsInChildren<GameButton>(true))b.FeedbackSound=GameUiFeedback.Sound.Silent;foreach(var a in root.GetComponentsInChildren<AudioSource>(true)){a.Stop();a.clip=null;a.mute=true;}}
        static float Alpha(Transform t){float value=1;for(;t;t=t.parent){bool stop=false;foreach(var g in t.GetComponents<CanvasGroup>()){value*=g.alpha;stop|=g.ignoreParentGroups;}if(stop)break;}return value;}
        static RectTransform At(Transform a,Transform b,Transform r)=>(RectTransform)typeof(RosterPageProbe).GetMethod("At",Statics).Invoke(null,new object[]{a,b,r});
        static int VerifyMap(BindingMap a,BindingMap b,Transform source,Transform clone)=>(int)typeof(RosterPageProbe).GetMethod("VerifyMap",Statics).Invoke(null,new object[]{a,b,source,clone});
        static string PathOf(Transform t,Transform root){var path=new Stack<string>();for(;t!=root;t=t.parent)path.Push(t.name);return string.Join("/",path);}
        static string GuidOf(Object o)=>o?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(o)):null;
        static JArray V(Vector2 v)=>new JArray(v.x,v.y);static string Hash(string p)=>HashBytes(File.ReadAllBytes(p));static string HashText(string s)=>HashBytes(Encoding.UTF8.GetBytes(s));static string HashBytes(byte[] bytes){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
#endif
