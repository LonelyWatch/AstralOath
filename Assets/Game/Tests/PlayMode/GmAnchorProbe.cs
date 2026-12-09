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
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using AstralOath.Client.Mail;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GmAnchorProbe
    {
        const string Asset="Assets/Game/Modules/FoundationDemo/Res/Prefab/DevelopmentGmWindow.prefab";
        const string ScopeSha="d581827b59e71f7dd0967da673953df4003d00f7f6dddf61798a54afe00f5562";
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        const BindingFlags Statics=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_GM_ANCHOR_QA");
        static JObject Contract(){Assert.That(string.IsNullOrWhiteSpace(Folder),Is.False);string p=Path.Combine(Folder,"Scope.json");Assert.That(Hash(p),Is.EqualTo(ScopeSha));return JObject.Parse(File.ReadAllText(p));}
        static Dictionary<string,RectTransform> Sources(GameObject source,JObject contract)
        {
            var wanted=contract["targets"].Select(x=>(string)x["id"]).ToHashSet();var found=new Dictionary<string,RectTransform>();
            foreach(var rect in source.GetComponentsInChildren<RectTransform>(true))if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect,out string guid,out long id)&&guid==(string)contract["guid"]&&wanted.Contains(id.ToString(CultureInfo.InvariantCulture)))found.Add(id.ToString(CultureInfo.InvariantCulture),rect);
            Assert.That(found.Count,Is.EqualTo(139));foreach(var row in contract["targets"])Assert.That(PathOf(found[(string)row["id"]],source.transform),Is.EqualTo((string)row["path"]));return found;
        }
        [UnityTest,Timeout(120000)] public IEnumerator CaptureGmSidebarStates()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_GM_LAYOUT_QA");
            if(string.IsNullOrWhiteSpace(output))Assert.Ignore("Set ASTRAL_GM_LAYOUT_QA to record the GM layout states.");
            var source=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(Asset);
            var proof=new AnchorRenderScope.Proof{phase=Path.GetFileName(output.TrimEnd('/','\\')),prefabGuid=AssetDatabase.AssetPathToGUID(Asset),method="Actual GM Binder and WindowCoordinator with the existing in-memory readonly catalog fixture; no grants, forge, send, clipboard or live server."};
            foreach(var size in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(1280,1024)})
            {
                using var canvas=new AnchorRenderScope(size);canvas.Camera.enabled=false;
                using var owner=new BindingScope(CancellationToken.None);using var windows=new WindowCoordinator(owner.Token);using var handler=new Replies();
                using var generic=new DevelopmentGmApi(new Uri("http://gm-layout.invalid"),_=>Task.FromResult("fixture"));
                var field=typeof(DevelopmentGmApi).GetField("http",Hidden);var old=(HttpClient)field.GetValue(generic);field.SetValue(generic,new HttpClient(handler,false));old.Dispose();
                using var session=new MailSession(new EmptyMail());var mail=new DevelopmentGmMailApi(new Uri("http://gm-layout.invalid"),_=>Task.FromResult("fixture"),handler);
                GameObject host=null,events=null;
                try
                {
                    if(!EventSystem.current)events=new GameObject("GmLayoutEvents",typeof(EventSystem));
                    host=Object.Instantiate(source,canvas.Root.transform,false);
                    foreach(var button in host.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
                    var view=new DevelopmentGmWindow();typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[]{host});
                    var labels=JObject.Parse(global::AstralOath.Editor.NameFiles.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"].ToDictionary(x=>(string)x["key"],x=>(string)x["text"]);
                    var locale=new LocaleService(new Dictionary<string,IReadOnlyDictionary<string,string>>{["zh-Hans"]=labels},"zh-Hans","ja","ja");
                    var binder=new DevelopmentGmWindowBinder(view,windows,generic,locale,(_,key)=>key,()=>throw new InvalidOperationException("Layout capture forbids economic reconciliation."),()=>throw new InvalidOperationException("Layout capture forbids page writes."));
                    binder.ConfigureMail(session,mail);binder.Install(owner);canvas.Layer();var shown=windows.ShowPageAsync(_=>Task.CompletedTask);while(!shown.IsCompleted)yield return null;shown.GetAwaiter().GetResult();
                    var map=host.GetComponent<BindingMap>();Click(map,"entry");
                    yield return Wait(()=>map.Require<GameObject>("panel").activeInHierarchy&&Alpha(map.Require<GameObject>("panel").transform)>.99f,"GM open animation finishes");
                    yield return Wait(()=>typeof(DevelopmentGmWindowBinder).GetField("snapshot",Hidden).GetValue(binder)!=null,"Readonly GM catalog loaded");
                    yield return Settle();Record("Resources","resources");
                    Click(map,"inventory");yield return Settle();Record("Heroes","inventory");
                    var items=map.Require<ScrollRect>("items");items.verticalNormalizedPosition=0;yield return Settle();Record("HeroesScrolled","inventory");
                    Assert.That(items.verticalNormalizedPosition,Is.LessThan(.01f));
                    Click(map,"artifact");yield return Settle();Record("Artifacts","inventory");
                    Click(map,"equipment");yield return Settle();Record("Equipment","inventory");
                    Click(map,"forge");yield return Settle();Record("Forge","forge");
                    Click(map,"diagnostics");yield return Settle();Record("Diagnostics","diagnostics");
                    Click(map,"mail");yield return Wait(()=>map.Require<GameObject>("mailCompose").activeInHierarchy&&map.Require<GameButton>("mailPreviewMake").IsInteractable(),"Mail compose loaded");yield return Settle();Record("MailCompose","mail");
                    Click(map,"mailPreviewMake");yield return Wait(()=>map.Require<GameObject>("mailPreview").activeInHierarchy,"Readonly frozen preview loaded");yield return Settle();Record("MailFrozen","mail");
                    var frozen=map.Require<ScrollRect>("mailFrozen");frozen.verticalNormalizedPosition=0;yield return Settle();Record("MailScrolled","mail");
                    Assert.That(frozen.content.rect.height,Is.GreaterThan(frozen.viewport.rect.height));Assert.That(frozen.verticalNormalizedPosition,Is.LessThan(.01f));
                    Assert.That(handler.Writes,Is.Zero);Assert.That(handler.Previews,Is.EqualTo(1));
                    void Record(string state,string selected)
                    {
                        canvas.Layer();
                        foreach(string key in new[]{"resources","inventory","forge","mail","diagnostics"})
                            Assert.That(map.Require<GameButton>(key).interactable,Is.EqualTo(key!=selected),state+" selected category "+key);
                        var frame=new AnchorRenderScope.Frame{width=size.x,height=size.y,state=state,crop=new Rect(0,0,size.x,size.y)};
                        foreach(string key in new[]{"resources","inventory","forge","mail","diagnostics","close","refresh"})canvas.Add(frame,key,(RectTransform)map.Require<GameButton>(key).transform);
                        foreach(string key in new[]{"editor","forgePanel","mailPanel"})canvas.Add(frame,key,(RectTransform)map.Require<GameObject>(key).transform);
                        canvas.Add(frame,"status",map.Require<GameText>("status").rectTransform);canvas.Capture(frame,output,null);proof.frames.Add(frame);AnchorRenderScope.Save(output,proof);
                    }
                }
                finally{windows.Dispose();owner.Dispose();if(host)Object.DestroyImmediate(host);if(events)Object.DestroyImmediate(events);}
            }
            Assert.That(proof.frames.Count,Is.EqualTo(30));AnchorRenderScope.Save(output,proof);
        }
        [Test] public void Own139GmSourceRectsUseStandardLayoutAnchors()
        {
            var c=Contract();foreach(var item in Sources(AssetDatabase.LoadAssetAtPath<GameObject>(Asset),c))foreach(float n in new[]{item.Value.anchorMin.x,item.Value.anchorMin.y,item.Value.anchorMax.x,item.Value.anchorMax.y})Assert.That(n==0||n==.5f||n==1,Is.True,"GM139 canonical contract: "+item.Key+"/"+item.Value.name);
        }
        [UnityTest,Timeout(180000)] public IEnumerator ActualGmTabsForgeAndMailPreviewKeep139NodeGeometry()
        {
            Assert.That(Application.isPlaying,Is.True);var contract=Contract();string phase=Environment.GetEnvironmentVariable("ASTRAL_GM_ANCHOR_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Asset);var targets=Sources(source,contract);if(phase=="Before"){Assert.That(Hash(Asset),Is.EqualTo((string)contract["sourceSha256"]));Assert.That(Hash(Asset+".meta"),Is.EqualTo((string)contract["metaSha256"]));}
            var documents=Regex.Matches(File.ReadAllText(Asset),@"(?ms)^--- !u!\d+ &(-?\d+)(?: stripped)?\r?\n.*?(?=^--- |\z)").Cast<Match>().ToDictionary(m=>m.Groups[1].Value,m=>m.Value);
            foreach(var t in contract["targets"]){string doc=documents[(string)t["id"]];Assert.That(HashText(Regex.Replace(doc,@"(?m)^  m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{[^\r\n]+\}","LAYOUT")),Is.EqualTo((string)t["nonLayoutSha256"]),"Original139 identities/pivot/rotation/scale/hierarchy");}
            var hashes=new[]{Asset,Asset+".meta"}.ToDictionary(p=>p,Hash);string run=Path.Combine(Folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);
            var owners=new JArray();var proof=new JObject{["phase"]=phase,["complete"]=false,["owners"]=owners,["hashes"]=JObject.FromObject(hashes),["scopeSha256"]=ScopeSha,
                ["method"]="Actual DevelopmentGmWindowBinder.Install/WindowCoordinator overlay, real tabs/forge fields/mailcompose andfrozenpreview with in-memory HttpMessageHandlers. Generic readonlyHttpClient replaced only in fixture before Install, not production. No send/forge/grant/clipboard/network calls, scene switch, drag, HomeHeroArt/GPU, PNG/audio or mesh/glyph force. All139 source nodes recorded includinghidden, plus actual Binder-created template rows and scroll context. Entry root excluded; twoentrychildren retained."};
            string manifest=Path.Combine(run,phase+".json");Save(manifest,proof);
            foreach(var ratio in contract["ratios"])
            {
                var size=new Vector2Int((int)ratio[0],(int)ratio[1]);using var canvas=new AnchorRenderScope(size);canvas.Camera.enabled=false;
                using var owner=new BindingScope(CancellationToken.None);using var windows=new WindowCoordinator(owner.Token);using var handler=new Replies();using var generic=new DevelopmentGmApi(new Uri("http://gm-anchor.invalid"),_=>Task.FromResult("fixture"));
                var field=typeof(DevelopmentGmApi).GetField("http",Hidden);var old=(HttpClient)field.GetValue(generic);field.SetValue(generic,new HttpClient(handler,false));old.Dispose();
                using var session=new MailSession(new EmptyMail());var mail=new DevelopmentGmMailApi(new Uri("http://gm-anchor.invalid"),_=>Task.FromResult("fixture"),handler);
                GameObject host=null,events=null;
                try
                {
                    if(!EventSystem.current)events=new GameObject("GmProbeEvents",typeof(EventSystem));
                    host=Object.Instantiate(source,canvas.Root.transform,false);var clone=targets.ToDictionary(x=>x.Key,x=>At(source.transform,host.transform,x.Value));
                    int bindings=(int)typeof(RosterPageProbe).GetMethod("VerifyMap",Statics).Invoke(null,new object[]{source.GetComponent<BindingMap>(),host.GetComponent<BindingMap>(),source.transform,host.transform});
                    foreach(var button in host.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
                    var view=new DevelopmentGmWindow();typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[]{host});
                    var labels=JObject.Parse(global::AstralOath.Editor.NameFiles.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"].ToDictionary(x=>(string)x["key"],x=>(string)x["text"]);
                    var locale=new LocaleService(new Dictionary<string,IReadOnlyDictionary<string,string>>{["zh-Hans"]=labels},"zh-Hans","ja","ja");
                    var binder=new DevelopmentGmWindowBinder(view,windows,generic,locale,(_,key)=>key,()=>throw new InvalidOperationException("Geometry probe must never reconcile inventory."),()=>throw new InvalidOperationException("Geometry probe must not refresh a gameplay page."));
                    binder.ConfigureMail(session,mail);binder.Install(owner);canvas.Layer();var shown=windows.ShowPageAsync(_=>Task.CompletedTask);while(!shown.IsCompleted)yield return null;shown.GetAwaiter().GetResult();
                    var map=host.GetComponent<BindingMap>();Click(map,"entry");yield return Wait(()=>map.Require<GameObject>("panel").activeInHierarchy&&map.Require<GameButton>("close").IsInteractable()&&Alpha(map.Require<GameObject>("panel").transform)>.1f,"Natural GM open");
                    yield return Wait(()=>typeof(DevelopmentGmWindowBinder).GetField("snapshot",Hidden).GetValue(binder)!=null,"In-memory GM readonly snapshot");
                    var states=new JArray();var entry=new JObject{["width"]=size.x,["height"]=size.y,["states"]=states,["bindingReferencesVerified"]=bindings};owners.Add(entry);
                    yield return Settle();Record("Resources");Click(map,"inventory");yield return Settle();Record("Heroes");
                    Click(map,"artifact");yield return Settle();Record("Artifacts");Click(map,"equipment");yield return Settle();Record("Equipment");
                    Click(map,"forge");yield return Settle();Record("ForgeEpic");Choose(map,"forgeGrade",0);yield return Settle();Record("ForgeNormal");
                    map.Require<TMP_InputField>("forgeEnhance").text="3";yield return Settle();Record("ForgeNormal3");Choose(map,"forgeGrade",1);yield return Settle();Record("ForgeRare");Choose(map,"forgeGrade",2);yield return Settle();Record("ForgeHeroic");
                    map.Require<TMP_InputField>("forgeEnhance").text="15";yield return Settle();Record("ForgeHeroic15");Click(map,"diagnostics");yield return Settle();Record("Diagnostics");
                    Click(map,"mail");yield return Wait(()=>map.Require<GameObject>("mailCompose").activeInHierarchy&&map.Require<GameButton>("mailPreviewMake").IsInteractable(),"Real mailcompose");yield return Settle();Record("MailCompose");
                    Click(map,"mailPreviewMake");yield return Wait(()=>map.Require<GameObject>("mailPreview").activeInHierarchy,"In-memory frozenpreview");yield return Settle();Record("MailFrozen");
                    map.Require<ScrollRect>("mailFrozen").verticalNormalizedPosition=.37f;yield return Settle();Record("MailScrolled");Click(map,"mailEdit");yield return Settle();Record("MailEdited");
                    entry["neverNaturallyActiveIds"]=new JArray(clone.Keys.Where(id=>!states.Any(s=>(bool)s["rows"].Single(x=>(string)x["id"]==id)["activeInHierarchy"])));
                    entry["noResolvedParentWhenActiveIds"]=new JArray(clone.Keys.Where(id=>!states.Any(s=>{var x=s["rows"].Single(y=>(string)y["id"]==id);return (bool)x["activeInHierarchy"]&&(bool)x["parentResolved"]; })));
                    entry["httpReads"]=handler.Reads;entry["httpPreviews"]=handler.Previews;Assert.That(handler.Writes,Is.Zero);Assert.That(handler.Previews,Is.EqualTo(1));Save(manifest,proof);
                    void Record(string state)
                    {
                        var root=(RectTransform)host.transform;JArray V(Vector2 v)=>new JArray(v.x,v.y);
                        JObject Measure(RectTransform rect)
                        {
                            var p=rect.parent as RectTransform;var graphic=rect.GetComponent<Graphic>();var value=new JObject{["size"]=V(rect.rect.size),["parentSize"]=p?V(p.rect.size):null,["parentLocalPivot"]=p?V((Vector2)p.InverseTransformPoint(rect.position)):null,["corners"]=new JArray(canvas.Corners(rect).Select(v=>(JToken)V(v))),["pivot"]=V(rect.pivot),["localScale"]=new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),["anchorMin"]=V(rect.anchorMin),["anchorMax"]=V(rect.anchorMax),["activeSelf"]=rect.gameObject.activeSelf,["activeInHierarchy"]=rect.gameObject.activeInHierarchy,["alpha"]=Alpha(rect),["parentResolved"]=p&&p.rect.width>0&&p.rect.height>0,["graphicEnabled"]=graphic?(JToken)graphic.enabled:null};
                            if(graphic)value["color"]=new JArray(graphic.color.r,graphic.color.g,graphic.color.b,graphic.color.a);
                            if(graphic is Image image)value["spriteGuid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(image.sprite));
                            if(graphic is GameText text)value["textStyle"]=new JObject{["fontGuid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(text.font)),["materialGuid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(text.fontSharedMaterial)),["fontSize"]=text.fontSize,["autoSize"]=text.enableAutoSizing,["min"]=text.fontSizeMin,["max"]=text.fontSizeMax,["style"]=(int)text.fontStyle,["alignment"]=(int)text.alignment};return value;
                        }
                        var scrolls=new JObject();foreach(string key in new[]{"items","mailTemplates","mailResources","mailAttachments","mailFrozen"}){var s=map.Require<ScrollRect>(key);scrolls[key]=new JObject{["viewport"]=Measure(s.viewport),["content"]=Measure(s.content),["normalized"]=V(s.normalizedPosition)};}
                        var live=new JArray();var template=map.Require<GameButton>("row").transform;var templateIds=targets.Where(x=>x.Value.IsChildOf(source.GetComponent<BindingMap>().Require<GameButton>("row").transform)).ToArray();
                        foreach(string key in new[]{"items","mailTemplates","mailResources","mailAttachments"})foreach(Transform child in map.Require<ScrollRect>(key).content)
                        {
                            if(!child.gameObject.activeInHierarchy||!child.GetComponent<GameButton>())continue;
                            var mapped=new JArray();foreach(var t in templateIds){var original=clone[t.Key];var rect=original==template?(RectTransform)child:At(template,child,original);var m=Measure(rect);m["id"]=t.Key;mapped.Add(m);}live.Add(new JObject{["list"]=key,["index"]=child.GetSiblingIndex(),["name"]=child.name,["sourceTemplateIds"]=mapped});
                        }
                        var measured=new JArray(clone.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>{var m=Measure(x.Value);m["id"]=x.Key;return m;}));
                        foreach(var m in measured)if((bool)m["activeInHierarchy"])Assert.That((bool)m["parentResolved"],Is.True,"Naturally active GM source parent must resolve: "+state+"/"+m["id"]);
                        states.Add(new JObject{["state"]=state,["root"]=Measure(root),["parent"]=Measure((RectTransform)root.parent),["rows"]=measured,["scrolls"]=scrolls,["actualTemplateRows"]=live});Save(manifest,proof);
                    }
                }
                finally{windows.Dispose();owner.Dispose();if(host)Object.DestroyImmediate(host);if(events)Object.DestroyImmediate(events);}
                yield return null;
            }
            Assert.That(owners.Count,Is.EqualTo(4));Assert.That(owners.All(x=>x["states"].Count()==15),Is.True);foreach(var h in hashes)Assert.That(Hash(h.Key),Is.EqualTo(h.Value));proof["complete"]=true;Save(manifest,proof);
            File.WriteAllText(Path.Combine(Folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString());
            if(phase=="After")
            {
                string baseline=(string)JObject.Parse(File.ReadAllText(Path.Combine(Folder,"BeforeLatest.json")))["manifest"];
                Assert.That(Hash(baseline),Is.EqualTo("7006090ab83e76c59395c4893b717426a3752ddf15275d818f1a005aba4937da"),"Keep actual4ratio15state139Node Before immutable.");
                Compare(proof,JObject.Parse(File.ReadAllText(baseline)));
            }
        }
        static void Compare(JObject a,JObject b)
        {
            Assert.That((bool)b["complete"],Is.True);double maximum=0;
            foreach(var owner in a["owners"])
            {
                var old=b["owners"].Single(x=>(int)x["width"]==(int)owner["width"]&&(int)x["height"]==(int)owner["height"]);
                foreach(var state in owner["states"])
                {
                    var prior=old["states"].Single(x=>(string)x["state"]==(string)state["state"]);Near(state["root"],prior["root"]);Near(state["parent"],prior["parent"]);
                    foreach(var row in state["rows"])Near(row,prior["rows"].Single(x=>(string)x["id"]==(string)row["id"]));
                    foreach(var p in ((JObject)state["scrolls"]).Properties())foreach(string key in new[]{"viewport","content"})Near(p.Value[key],prior["scrolls"][p.Name][key]);
                    Assert.That(state["actualTemplateRows"].Count(),Is.EqualTo(prior["actualTemplateRows"].Count()));for(int i=0;i<state["actualTemplateRows"].Count();i++){var aa=state["actualTemplateRows"][i];var bb=prior["actualTemplateRows"][i];Assert.That((string)aa["list"],Is.EqualTo((string)bb["list"]));for(int k=0;k<aa["sourceTemplateIds"].Count();k++)Near(aa["sourceTemplateIds"][k],bb["sourceTemplateIds"][k]);}
                }
            }
            Assert.That(maximum,Is.LessThanOrEqualTo(.003),"Original139, actualBinder rows, root/parents andscroll geometry must remain; no font/glyph acceptance.");
            void Near(JToken x,JToken y){foreach(string field in new[]{"size","parentSize","parentLocalPivot","corners","pivot","localScale"}){double[] Values(JToken z)=>z is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Select(v=>(double)v).ToArray():Array.Empty<double>();var aa=Values(x[field]);var bb=Values(y[field]);Assert.That(aa.Length,Is.EqualTo(bb.Length));for(int i=0;i<aa.Length;i++)maximum=Math.Max(maximum,Math.Abs(aa[i]-bb[i]));}foreach(string key in new[]{"activeSelf","activeInHierarchy","graphicEnabled","spriteGuid"})if(x[key]!=null)Assert.That((string)x[key],Is.EqualTo((string)y[key]),key);}
        }
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static IEnumerator Wait(Func<bool> condition,string reason){double end=Time.realtimeSinceStartupAsDouble+3;while(!condition()&&Time.realtimeSinceStartupAsDouble<end)yield return null;Assert.That(condition(),Is.True,reason);}
        static void Click(BindingMap map,string key){var b=map.Require<GameButton>(key);Assert.That(b.gameObject.activeInHierarchy&&b.IsInteractable(),Is.True,key);b.FeedbackSound=GameUiFeedback.Sound.Silent;b.onClick.Invoke();}
        static void Choose(BindingMap map,string key,int index){Click(map,key);map.Require<GameObject>("panel").transform.Find("DropdownOverlay").GetComponentsInChildren<GameButton>().Single(button=>button.name=="Option"+index).onClick.Invoke();}
        static float Alpha(Transform node){float value=1;for(var t=node;t;t=t.parent){bool stop=false;foreach(var g in t.GetComponents<CanvasGroup>()){value*=g.alpha;stop|=g.ignoreParentGroups;}if(stop)break;}return value;}
        static RectTransform At(Transform source,Transform clone,Transform node)=>(RectTransform)typeof(RosterPageProbe).GetMethod("At",Statics).Invoke(null,new object[]{source,clone,node});
        static string PathOf(Transform node,Transform root){var names=new Stack<string>();for(var t=node;t!=root;t=t.parent)names.Push(t.name);return string.Join("/",names);}
        static string HashText(string text){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-",string.Empty).ToLowerInvariant();}
        static string Hash(string path){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-",string.Empty).ToLowerInvariant();}
        static void Save(string path,JObject value)=>File.WriteAllText(path,value.ToString(Formatting.None));
        sealed class EmptyMail:IMailApi
        {
            public Task<MailSummary> SummaryAsync(CancellationToken t)=>Task.FromResult(new MailSummary());public Task<MailPage> ListAsync(bool h,string c,CancellationToken t)=>throw new InvalidOperationException();public Task<MailLetter> ReadAsync(string id,CancellationToken t)=>throw new InvalidOperationException();public Task<MailClaimReceipt> ClaimAsync(MailClaimRequest r,CancellationToken t)=>throw new InvalidOperationException();public Task<MailClaimReceipt> ClaimAllAsync(MailClaimAllRequest r,CancellationToken t)=>throw new InvalidOperationException();public Task WatchAsync(Action<long> v,CancellationToken t)=>throw new InvalidOperationException();public void Dispose(){}
        }
        sealed class Replies:HttpMessageHandler
        {
            internal int Reads,Previews,Writes;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                token.ThrowIfCancellationRequested();JObject response;string path=request.RequestUri.AbsolutePath;
                if(path=="/api/development/gm"&&request.Method==HttpMethod.Get)
                {Reads++;response=new JObject{["playerId"]="Geometry",["realmId"]="Fixture",["resources"]=new JArray(Enumerable.Range(0,12).Select(i=>new JObject{["key"]="Resource"+i,["value"]=i+10})),["heroes"]=new JArray(Enumerable.Range(0,12).Select(i=>"Hero"+i)),["artifacts"]=new JArray(Enumerable.Range(0,12).Select(i=>"Artifact"+i)),["equipment"]=new JArray(Enumerable.Range(0,12).Select(i=>"Equipment"+i)),["forgeRules"]=JObject.Parse(DevelopmentGmForgeChecks.Rules)};}
                else if(path.EndsWith("/catalog",StringComparison.Ordinal)&&request.Method==HttpMethod.Get)
                {Reads++;response=new JObject{["letterTypes"]=new JArray(new JObject{["id"]="standard"}),["senders"]=new JArray(new JObject{["id"]="courier",["name"]="Courier"}),["resources"]=new JArray(Enumerable.Range(0,12).Select(i=>new JObject{["kind"]="energy",["key"]="Energy"+i,["name"]="Energy"+i})),["bundles"]=new JArray(),["templates"]=new JArray(Enumerable.Range(0,12).Select(i=>new JObject{["id"]="Template"+i,["purpose"]="maintenance",["letterType"]="standard",["senderId"]="courier",["title"]="Geometry",["body"]="Geometry fixture",["expiresInDays"]=7,["attachments"]=new JArray(new JObject{["kind"]="energy",["key"]="Energy0",["quantity"]=100})})),["limits"]=new JObject{["maxAttachments"]=20,["maxQuantity"]=1000000,["maxTitleLength"]=120,["maxBodyLength"]=8000,["maxExpiryDays"]=90}};}
                else if(path.EndsWith("/preview",StringComparison.Ordinal)&&request.Method==HttpMethod.Post)
                {Previews++;response=new JObject{["previewId"]="GeometryPreview",["realmId"]="Fixture",["playerId"]="Geometry",["recipientCount"]=1,["expiresInDays"]=7,["mail"]=new JObject{["letterType"]="standard",["senderName"]="Courier",["title"]="Geometry",["body"]=string.Join("\n",Enumerable.Range(0,80).Select(i=>"Geometry line "+i)),["attachments"]=new JArray(),["rewards"]=new JArray()},["totalRewards"]=new JArray()};}
                else{Writes++;throw new InvalidOperationException("GM139 fixture forbids every mutation/send/grant request: "+path);}
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(response.ToString(Formatting.None),Encoding.UTF8,"application/json")});
            }
        }
    }
}
#endif
