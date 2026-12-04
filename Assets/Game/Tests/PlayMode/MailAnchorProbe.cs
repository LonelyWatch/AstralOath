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
using AstralOath.Client.Mail;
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
    public sealed class MailAnchorProbe
    {
        const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
        const BindingFlags Statics=BindingFlags.NonPublic|BindingFlags.Static;
        const string ScopeHash="7063c9965b06375649eb6a5aed005c788083e3abb7a48b70ba03b0af56123358";
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_MAIL_ANCHOR_QA");
        static JObject Contract(){Assert.That(string.IsNullOrWhiteSpace(Folder),Is.False);string path=Path.Combine(Folder,"Scope.json");Assert.That(Hash(path),Is.EqualTo(ScopeHash));return JObject.Parse(File.ReadAllText(path));}
        static Dictionary<string,RectTransform> Sources(GameObject source,JObject spec)
        {
            var wanted=spec["targets"].Select(x=>(string)x["id"]).ToHashSet();var result=new Dictionary<string,RectTransform>();
            foreach(var r in source.GetComponentsInChildren<RectTransform>(true))if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(r,out string guid,out long id)&&guid==(string)spec["guid"]&&wanted.Contains(id.ToString(CultureInfo.InvariantCulture)))result.Add(id.ToString(CultureInfo.InvariantCulture),r);
            Assert.That(result.Count,Is.EqualTo(86),"Exactly all86 saved own sourceIDs; nestedCommon/210FX excluded.");return result;
        }
        [Test] public void SavedMail86UseStandardAnchors()
        {
            var spec=(JObject)Contract()["spec"];foreach(var item in Sources(AssetDatabase.LoadAssetAtPath<GameObject>((string)spec["asset"]),spec))foreach(float n in new[]{item.Value.anchorMin.x,item.Value.anchorMin.y,item.Value.anchorMax.x,item.Value.anchorMax.y})Assert.That(n==0||n==.5f||n==1,Is.True,"Mail86 canonical: "+item.Key);
        }
        [UnityTest,Timeout(180000)] public IEnumerator ActualMailboxRowsAndRewardGridsKeepGeometry()
        {
            Assert.That(Application.isPlaying,Is.True);var contract=Contract();var spec=(JObject)contract["spec"];string phase=Environment.GetEnvironmentVariable("ASTRAL_MAIL_ANCHOR_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);
            string asset=(string)spec["asset"];var source=AssetDatabase.LoadAssetAtPath<GameObject>(asset);var targets=Sources(source,spec);string sourceHash=Hash(asset),metaHash=Hash(asset+".meta");
            if(phase=="Before")Assert.That(sourceHash,Is.EqualTo((string)spec["sha256"]));Assert.That(metaHash,Is.EqualTo((string)spec["metaSha256"]));
            var docs=Regex.Matches(File.ReadAllText(asset),@"(?ms)^--- !u!\d+ &(-?\d+)(?: stripped)?\r?\n.*?(?=^--- |\z)").Cast<Match>().ToDictionary(m=>m.Groups[1].Value,m=>m.Value);
            foreach(var t in spec["targets"])Assert.That(HashText(Regex.Replace(docs[(string)t["id"]],@"(?m)^  m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{[^\r\n]+\}","LAYOUT")),Is.EqualTo((string)t["nonLayoutSha256"]));
            string run=Path.Combine(Folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);string manifest=Path.Combine(run,phase+".json");var owners=new JArray();
            var proof=new JObject{["phase"]=phase,["complete"]=false,["sourceSha256"]=sourceHash,["metaSha256"]=metaHash,["owners"]=owners,
                ["method"]="ActualMailWindow/UIViewRegistry/MailWindowBinder/MailSession with existing MailPresentationTests.Assets/Replies. Inmemoryfakeclaims only; noHTTP/network/backend/GPUheroart, noPNG/audio/forcedmesh/glyph. Every86 savedsource target is mapped by full sibling route/component sequence plus completeBindingMap check; liveRows mapped from exactsaved row template, never runtime prefabGUID guessing.",
                ["boundaries"]="Reward6/3/20 andcover opened through actual binder actions/inmemory receipts; artificial20batch is explicit fakeauthority data. Scope86 excludesalreadyverified210FX and canonicaldetailPanel, but observes theirparent/detail geometry. FX.Stop is called only after actual reward opens to isolate rectangle checks from animation; noFX/audio acceptance claimed. Hidden nodes are recorded with realactive/alpha, notprewarmed. Insets are controlled parentRect seams, notphysicaldeviceSafeArea."};Save();
            foreach(var ratio in contract["ratios"])
            {
                using var render=new AnchorRenderScope(new Vector2Int((int)ratio[0],(int)ratio[1]));render.Camera.enabled=false;using var owner=new BindingScope(CancellationToken.None);
                using var api=(IMailApi)Activator.CreateInstance(typeof(MailPresentationTests).GetNestedType("Replies",BindingFlags.NonPublic),true);using var session=new MailSession(api);GameObject events=null;
                try
                {
                    if(!EventSystem.current)events=new GameObject("MailProbeEvents",typeof(EventSystem));var safe=AnchorRenderScope.Box(render.Root.transform,"MailSafe",Vector2.zero,Vector2.zero);Safe(false);
                    var assets=(IAssetService)Activator.CreateInstance(typeof(MailPresentationTests).GetNestedType("Assets",BindingFlags.NonPublic),true);var registry=new UIViewRegistry();registry.Register<MailWindow>();var creating=registry.CreateAsync<MailWindow>(assets,safe,owner);yield return Wait(()=>creating.IsCompleted,"Mail asset");var view=creating.GetAwaiter().GetResult();
                    var mapped=targets.ToDictionary(x=>x.Key,x=>At(source.transform,view.Root.transform,x.Value));int bindings=0;var observed=new List<(string key,RectTransform rect)>();foreach(var map in source.GetComponentsInChildren<BindingMap>(true))
                    {
                        var t=map.transform==source.transform?view.Root.transform:At(source.transform,view.Root.transform,map.transform);bindings+=VerifyMap(map,t.GetComponent<BindingMap>(),source.transform,view.Root.transform);observed.Add((PathOf(map.transform,source.transform),(RectTransform)t));
                    }
                    Silent(view.Root);render.Layer();var binder=new MailWindowBinder(view,owner,null,session,view.Hide,(_,__)=>Task.CompletedTask);Silent(view.Root);var opening=binder.InitializeAsync(owner.Token);yield return Wait(()=>opening.IsCompleted,"Actual Mail InitializeAsync");opening.GetAwaiter().GetResult();yield return Ready(Get<GameButton>("inbox"));yield return Settle();
                    var states=new JArray();var data=new JObject{["width"]=(int)ratio[0],["height"]=(int)ratio[1],["bindingReferencesVerified"]=bindings,["states"]=states};owners.Add(data);
                    Record("Inbox");var scroll=Get<ScrollRect>("scroll");scroll.verticalNormalizedPosition=.37f;yield return Settle();Record("Scroll37");Safe(true);yield return Settle();Record("Inset");Safe(false);yield return Settle();Record("Restored");
                    Click(Get<GameButton>("claimAll"));yield return Ready(Get<GameButton>("confirmOk"));yield return Settle();Record("Confirmation");Click(Get<GameButton>("confirmCancel"));yield return Wait(()=>!Get<GameObject>("confirmation").activeInHierarchy,"Actual cancel confirmation");
                    Click(Row("3").GetComponent<BindingMap>().Require<GameButton>("action"));yield return Ready(Get<GameButton>("detailClaim"));yield return AnimationDone();Record("Detail");Click(Get<GameButton>("detailClose"));yield return Wait(()=>!Get<GameObject>("detail").activeInHierarchy,"Actual detail close");
                    SetApi("bulkRewards",Rewards(6));Click(Get<GameButton>("claimAll"));yield return Ready(Get<GameButton>("confirmOk"));Click(Get<GameButton>("confirmOk"));yield return Ready(Get<GameButton>("rewardClose"));StopFx();yield return AnimationDone();Record("Rewards6");Safe(true);yield return Settle();Record("Rewards6Inset");Safe(false);yield return Settle();Click(Get<GameButton>("rewardClose"));yield return Wait(()=>!Get<GameObject>("reward").activeInHierarchy,"Actual6rewardclose");
                    Click(Row("3").GetComponent<BindingMap>().Require<GameButton>("action"));yield return Ready(Get<GameButton>("detailClaim"));Click(Get<GameButton>("detailClaim"));yield return Ready(Get<GameButton>("rewardClose"));StopFx();yield return AnimationDone();Assert.That(Get<GameObject>("rewardCoverCard").activeInHierarchy,Is.True);Record("Cover");Click(Get<GameButton>("rewardClose"));StopFx();yield return Settle();Record("Rewards3");Click(Get<GameButton>("rewardClose"));yield return Wait(()=>!Get<GameObject>("reward").activeInHierarchy,"Actual3rewardclose");
                    Click(Get<GameButton>("history"));yield return Settle();Record("History");
                    var inbox=(IList<MailLetter>)Api("inbox");inbox.Add(new MailLetter{deliveryId="20",letterType="standard",senderName="Fixture",senderIcon="npc1004_s",title="Fixture",body="Fixture",outcome="active",bulkEligible=true,attachments=Rewards(1),rewards=Rewards(1),presentation="bundle",expiresAt=DateTimeOffset.UtcNow.AddDays(6).ToString("O")});Bump();SetApi("bulkRewards",Rewards(20));
                    Click(Get<GameButton>("inbox"));yield return Settle();Click(Get<GameButton>("claimAll"));yield return Ready(Get<GameButton>("confirmOk"));Click(Get<GameButton>("confirmOk"));yield return Ready(Get<GameButton>("rewardClose"));StopFx();yield return AnimationDone();for(int i=0;i<20;i++)Assert.That(Get<GameObject>("rewardTile"+i).activeInHierarchy,Is.True,"Actual20grid");Record("Rewards20");Safe(true);yield return Settle();Record("Rewards20Inset");Click(Get<GameButton>("rewardClose"));yield return Wait(()=>!Get<GameObject>("reward").activeInHierarchy,"Actual20rewardclose");Safe(false);
                    inbox.Clear();Bump();Click(Get<GameButton>("history"));yield return Settle();Click(Get<GameButton>("inbox"));yield return Settle();Assert.That(Get<Image>("emptyIcon").enabled,Is.True);Record("EmptyInbox");((IList<MailLetter>)Api("history")).Clear();Bump();Click(Get<GameButton>("history"));yield return Settle();Assert.That(Get<Image>("emptyIcon").enabled,Is.True);Record("EmptyHistory");
                    Assert.That((int)Api("writes"),Is.EqualTo(3),"Only3 in-memory fixture writes, no real mail authority.");Assert.That(states.Count,Is.EqualTo(15));Save();
                    T Get<T>(string key)where T:Object=>view.Map.Require<T>(key);
                    object Api(string key)=>api.GetType().GetField(key,BindingFlags.Public|BindingFlags.Instance).GetValue(api);
                    void SetApi(string key,object value)=>api.GetType().GetField(key,BindingFlags.Public|BindingFlags.Instance).SetValue(api,value);
                    void Bump()=>SetApi("version",(long)Api("version")+1);
                    List<GameObject> Rows()=>(List<GameObject>)typeof(MailWindowBinder).GetField("rows",Hidden).GetValue(binder);
                    GameObject Row(string id)=>Rows().Single(r=>r&&r.name==NodeLabel.Format("Mail "+id));
                    void StopFx(){var fx=typeof(MailWindowBinder).GetField("effects",Hidden).GetValue(binder);fx.GetType().GetMethod("Stop",Hidden).Invoke(fx,null);}
                    IEnumerator AnimationDone()=>Wait(()=>{var layer=(CanvasGroup)typeof(MailWindowBinder).GetField("animatedLayer",Hidden).GetValue(binder);return !layer||layer.alpha>.999f;},"Actual layer animation complete");
                    void Safe(bool inset){safe.anchorMin=inset?new Vector2(.06f,.07f):Vector2.zero;safe.anchorMax=inset?new Vector2(.94f,.91f):Vector2.one;safe.offsetMin=safe.offsetMax=Vector2.zero;}
                    JObject Measure(RectTransform r)
                    {
                        var p=r.parent as RectTransform;var g=r.GetComponent<Graphic>();var image=g as Image;var text=g as GameText;
                        return new JObject{["size"]=V(r.rect.size),["parentSize"]=p?V(p.rect.size):null,["parentLocalPivot"]=p?V(p.InverseTransformPoint(r.position)):null,["corners"]=new JArray(render.Corners(r).Select(x=>(JToken)V(x))),["pivot"]=V(r.pivot),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w),["anchorMin"]=V(r.anchorMin),["anchorMax"]=V(r.anchorMax),["activeSelf"]=r.gameObject.activeSelf,["active"]=r.gameObject.activeInHierarchy,["alpha"]=Alpha(r),["graphicEnabled"]=g?(JToken)g.enabled:null,["spriteGuid"]=image?GuidOf(image.sprite):null,["style"]=g?new JObject{["graphic"]=g.GetType().FullName,["materialGuid"]=GuidOf(g.material),["raycast"]=g.raycastTarget,["maskable"]=g is MaskableGraphic mask?mask.maskable:false,["fontGuid"]=text?GuidOf(text.font):null,["fontMaterialGuid"]=text?GuidOf(text.fontSharedMaterial):null,["fontSize"]=text?(JToken)text.fontSize:null,["fontMin"]=text?(JToken)text.fontSizeMin:null,["fontMax"]=text?(JToken)text.fontSizeMax:null,["autoSize"]=text?(JToken)text.enableAutoSizing:null}:null,["text"]=text?text.text:null};
                    }
                    void Record(string state)
                    {
                        Canvas.ForceUpdateCanvases();var values=new JArray(mapped.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>{var m=Measure(x.Value);m["id"]=x.Key;return m;}));var clones=new JArray();var savedRow=source.GetComponent<BindingMap>().Require<GameObject>("row");
                        foreach(var row in Rows().Where(r=>r&&r.activeInHierarchy))
                        {
                            int refs=VerifyMap(savedRow.GetComponent<BindingMap>(),row.GetComponent<BindingMap>(),savedRow.transform,row.transform);var rects=new JArray();foreach(var r in savedRow.GetComponentsInChildren<RectTransform>(true)){var live=r.transform==savedRow.transform?(RectTransform)row.transform:At(savedRow.transform,row.transform,r);var v=Measure(live);v["path"]=PathOf(r,savedRow.transform);rects.Add(v);}clones.Add(new JObject{["name"]=row.name,["bindingReferencesVerified"]=refs,["rects"]=rects});
                        }
                        var s=Get<ScrollRect>("scroll");states.Add(new JObject{["state"]=state,["root"]=Measure((RectTransform)view.Root.transform),["parent"]=Measure(safe),["rows"]=values,["clones"]=clones,["scroll"]=new JObject{["viewport"]=Measure(s.viewport),["content"]=Measure(s.content),["normalized"]=V(s.normalizedPosition)},["detailPanel"]=Measure(Get<RectTransform>("detailPanel")),["effectParent"]=Measure(Get<RectTransform>("effectParticles")),["sharedRoots"]=new JArray(observed.Select(x=>new JObject{["path"]=x.key,["rect"]=Measure(x.rect)})),["rewardIcons"]=new JArray(Enumerable.Range(0,20).Select(i=>{var v=Measure(Get<Image>("rewardIcon"+i).rectTransform);v["index"]=i;return v;}))});Save();
                    }
                }
                finally{owner.Dispose();if(events)Object.DestroyImmediate(events);}
                yield return null;
            }
            Assert.That(owners.Count,Is.EqualTo(4));Assert.That(owners.All(x=>x["states"].Count()==15),Is.True);Assert.That(Hash(asset),Is.EqualTo(sourceHash));Assert.That(Hash(asset+".meta"),Is.EqualTo(metaHash));proof["complete"]=true;Save();File.WriteAllText(Path.Combine(Folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString());
            if(phase=="After"){var pin=JObject.Parse(File.ReadAllText(Path.Combine(Folder,"BeforeLatest.json")));string baseline=(string)pin["manifest"];Assert.That(Hash(baseline),Is.EqualTo("fe0e326f6591d8eb1ee48b41f84793d41f8ff82cc1643c82ed46ed6af1f390e7"));Assert.That(Hash(baseline),Is.EqualTo((string)pin["sha256"]));Compare(proof,JObject.Parse(File.ReadAllText(baseline)));Save();}
            void Save()=>File.WriteAllText(manifest,proof.ToString(Formatting.None));
        }
        static void Compare(JObject a,JObject b)
        {
            Assert.That((bool)b["complete"],Is.True);double maximum=0;string maximumAt="";
            foreach(var owner in a["owners"]){var prior=b["owners"].Single(x=>(int)x["width"]==(int)owner["width"]&&(int)x["height"]==(int)owner["height"]);foreach(var state in owner["states"]){var old=prior["states"].Single(x=>(string)x["state"]==(string)state["state"]);string where=owner["width"]+"/"+state["state"];
                foreach(string key in new[]{"root","parent","detailPanel","effectParent"})Near(state[key],old[key],where+"/"+key);
                foreach(var row in state["rows"])Near(row,old["rows"].Single(x=>(string)x["id"]==(string)row["id"]),where+"/"+row["id"]);
                Assert.That(state["clones"].Count(),Is.EqualTo(old["clones"].Count()));foreach(var row in state["clones"]){var saved=old["clones"].Single(x=>(string)x["name"]==(string)row["name"]);foreach(var r in row["rects"])Near(r,saved["rects"].Single(x=>(string)x["path"]==(string)r["path"]),where+"/"+row["name"]+"/"+r["path"]);}
                foreach(string key in new[]{"viewport","content"})Near(state["scroll"][key],old["scroll"][key],where+"/scroll/"+key);
                for(int axis=0;axis<2;axis++)if(Math.Abs((double)old["scroll"]["content"]["size"][axis]-(double)old["scroll"]["viewport"]["size"][axis])>.003&&(double)old["scroll"]["content"]["size"][axis]>(double)old["scroll"]["viewport"]["size"][axis])Assert.That((double)state["scroll"]["normalized"][axis],Is.EqualTo((double)old["scroll"]["normalized"][axis]).Within(.003),where+"/scroll normalized with realtravel");
                foreach(var r in state["sharedRoots"])Near(r["rect"],old["sharedRoots"].Single(x=>(string)x["path"]==(string)r["path"])["rect"],where+"/shared/"+r["path"]);
                foreach(var r in state["rewardIcons"])Near(r,old["rewardIcons"].Single(x=>(int)x["index"]==(int)r["index"]),where+"/icon/"+r["index"]);
            }}
            a["maximumAxisError"]=maximum;a["maximumAt"]=maximumAt;Assert.That(maximum,Is.LessThanOrEqualTo(.003),"Mail86/liveRows/scroll/nestedboundaries: "+maximumAt);
            void Near(JToken x,JToken y,string where){foreach(string key in new[]{"size","parentSize","parentLocalPivot","corners","pivot","scale","rotation"}){double[] Values(JToken t)=>t is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Select(v=>(double)v).ToArray():Array.Empty<double>();var p=Values(x[key]);var q=Values(y[key]);Assert.That(p.Length,Is.EqualTo(q.Length));for(int i=0;i<p.Length;i++){double error=Math.Abs(p[i]-q[i]);if(error>maximum){maximum=error;maximumAt=where+"/"+key+"/"+i;}}}foreach(string key in new[]{"activeSelf","active","graphicEnabled","spriteGuid","style"})Assert.That((string)(x[key]?.ToString(Formatting.None)),Is.EqualTo((string)(y[key]?.ToString(Formatting.None))),where+"/"+key);}
        }
        static MailReward[] Rewards(int n)=>Enumerable.Range(0,n).Select(i=>new MailReward{kind="material",key="fixture"+i,name="Fixture",icon=i%2==0?"charm_artifact_2":"to_covenant",quantity=i+2}).ToArray();
        static IEnumerator Ready(GameButton b)=>Wait(()=>b.gameObject.activeInHierarchy&&b.IsInteractable()&&Alpha(b.transform)>.999f,"Natural Mail interactable: "+b.name);
        static IEnumerator Wait(Func<bool> ready,string reason){double end=Time.realtimeSinceStartupAsDouble+5;while(!ready()&&Time.realtimeSinceStartupAsDouble<end)yield return null;Assert.That(ready(),Is.True,reason);}
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static void Click(GameButton b){Assert.That(b.gameObject.activeInHierarchy&&b.IsInteractable()&&Alpha(b.transform)>.1f,Is.True,b.name);b.FeedbackSound=GameUiFeedback.Sound.Silent;b.onClick.Invoke();}
        static void Silent(GameObject root){foreach(var b in root.GetComponentsInChildren<GameButton>(true))b.FeedbackSound=GameUiFeedback.Sound.Silent;foreach(var a in root.GetComponentsInChildren<AudioSource>(true)){a.playOnAwake=false;a.Stop();a.clip=null;a.mute=true;}}
        static float Alpha(Transform t){float value=1;for(;t;t=t.parent){bool stop=false;foreach(var g in t.GetComponents<CanvasGroup>()){value*=g.alpha;stop|=g.ignoreParentGroups;}if(stop)break;}return value;}
        static RectTransform At(Transform saved,Transform clone,Transform r)=>(RectTransform)typeof(RosterPageProbe).GetMethod("At",Statics).Invoke(null,new object[]{saved,clone,r});
        static int VerifyMap(BindingMap saved,BindingMap clone,Transform a,Transform b)=>(int)typeof(RosterPageProbe).GetMethod("VerifyMap",Statics).Invoke(null,new object[]{saved,clone,a,b});
        static string PathOf(Transform t,Transform root){var path=new Stack<string>();for(;t!=root;t=t.parent)path.Push(t.name);return string.Join("/",path);}
        static string GuidOf(Object o)=>o?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(o)):null;
        static JArray V(Vector2 v)=>new JArray(v.x,v.y);
        static string Hash(string p)=>HashBytes(File.ReadAllBytes(p));static string HashText(string s)=>HashBytes(Encoding.UTF8.GetBytes(s));static string HashBytes(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
#endif
