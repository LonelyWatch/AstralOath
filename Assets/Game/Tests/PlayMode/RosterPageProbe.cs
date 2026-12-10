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
using AstralOath.Client.Home;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class RosterPageProbe
    {
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Art="Assets/Game/Modules/Home/Configs/HomeHeroArt.asset";
        const string ScopeSha="247c12111a8513d73672f957c52c83a94e5bdcf35888cd8e910a2779deabe973";
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const BindingFlags Statics=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Vector2Int[] Sizes={new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1080)};
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_ROSTER_PAGE_QA");
        static JObject Contract()
        {
            Assert.That(string.IsNullOrWhiteSpace(Folder),Is.False);
            string file=Path.Combine(Folder,"Scope.json");Assert.That(Hash(file),Is.EqualTo(ScopeSha));
            var contract=JObject.Parse(File.ReadAllText(file));Assert.That(contract["targets"].Count(),Is.EqualTo(117));return contract;
        }
        [Test]
        public void Own117SourceRolesUseStandardSemanticAnchors()
        {
            var contract=Contract();var saved=AssetDatabase.LoadAssetAtPath<GameObject>(Hero);var source=SourceRects(saved,contract);
            foreach(var target in contract["targets"])
            {
                string id=(string)target["id"];var rect=source[id];
                foreach(float value in new[]{rect.anchorMin.x,rect.anchorMin.y,rect.anchorMax.x,rect.anchorMax.y})
                    Assert.That(value==0||value==.5f||value==1,Is.True,"Frozen117 source role requires standard semantic anchors: "+id+"/"+target["path"]);
            }
        }
        [UnityTest,Timeout(180000)]
        public IEnumerator ActualRoster117ThroughFourRatiosAndNaturalPageStates()
        {
            Assert.That(Application.isPlaying,Is.True);var contract=Contract();
            string phase=Environment.GetEnvironmentVariable("ASTRAL_ROSTER_PAGE_PHASE")??"Before";
            Assert.That(phase=="Before"||phase=="After",Is.True);
            var saved=AssetDatabase.LoadAssetAtPath<GameObject>(Hero);var source=SourceRects(saved,contract);
            var documents=Regex.Matches(File.ReadAllText(Hero),@"(?ms)^--- !u!\d+ &(-?\d+)(?: stripped)?\r?\n.*?(?=^--- |\z)").Cast<Match>().ToDictionary(m=>m.Groups[1].Value,m=>m.Value);
            foreach(var target in contract["targets"])
            {
                string doc=documents[(string)target["id"]];
                Assert.That(HashText(Regex.Replace(doc,@"(?m)^  m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}","LAYOUT")),Is.EqualTo((string)target["nonLayoutSha256"]),"Original identity/pivot/scale/rotation/children must remain: "+target["id"]);
                if(phase=="Before")Assert.That(HashText(doc),Is.EqualTo((string)target["documentSha256"]),"Actual117 original source documents, independent of unrelated Edge consumer override migration.");
            }
            string run=Path.Combine(Folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+System.Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);
            var owners=new JArray();var proof=new JObject{["phase"]=phase,["complete"]=false,["sourceSha256"]=Hash(Hero),["sourceMetaSha256"]=Hash(Hero+".meta"),["scopeSha256"]=ScopeSha,["owners"]=owners,
                ["method"]="Actual HeroInventory.Attach/Validate, real Binder.OpenAsync(true) with readonly complete memory inventory; actual FitInventoryLayout and natural overview/expand/card-selection callbacks. Four height-scaled Canvas ratios. A runtime-only metadata copy uses the real indexed character-art service. The native preview stage Rect and AspectRatioFitter are measured. Geometry only: no original/fullpage/portrait rendering claim, no PNG/audio/network/API write/prewarm or alpha override."};
            var assetHashes=new[]{Hero,Hero+".meta",Art,Art+".meta"}.ToDictionary(p=>p,Hash);string manifest=Path.Combine(run,phase+".json");Save(manifest,proof);
            foreach(var size in Sizes)
            {
                using var canvas=new AnchorRenderScope(size);canvas.Camera.enabled=false;
                var host=Object.Instantiate(saved,canvas.Root.transform,false);host.SetActive(false);
                var clone=source.ToDictionary(p=>p.Key,p=>At(saved.transform,host.transform,p.Value));
                int references=VerifyMap(saved.GetComponent<BindingMap>(),host.GetComponent<BindingMap>(),saved.transform,host.transform);
                var artwork=Object.Instantiate(AssetDatabase.LoadAssetAtPath<HomeHeroArt>(Art));
                Assert.That(ReferenceEquals(artwork.heroes[0],AssetDatabase.LoadAssetAtPath<HomeHeroArt>(Art).heroes[0]),Is.False,"Only an isolated art data copy may suppress skeleton upload.");
                Assert.That(typeof(HomeHeroArt.Hero).GetField("page"),Is.Null);
                using var scope=new BindingScope(CancellationToken.None);
                try
                {
                    foreach(var button in host.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
                    var view=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[]{host});
                    var locale=(ILocaleService)Activator.CreateInstance(typeof(FilterSortLife).GetNestedType("Texts",BindingFlags.NonPublic),true);
                    var account=new HeroInventorySnapshot{capacity=100,used=3,heroes=new[]{
                        new HeroInventoryItem{instanceId="RosterThree",templateId="c1001",level=1,stars=3},
                        new HeroInventoryItem{instanceId="RosterFive",templateId="c1001",level=25,stars=5,awakenings=3},
                        new HeroInventoryItem{instanceId="RosterSix",templateId="c1062",level=60,stars=6,awakenings=6}}};
                    int requests=0;
                    var binder=new HeroInventoryBinder(view, artwork, global::AstralOath.Editor.TestCharacterArt.Open(view.Root),locale,_=>{requests++;throw new InvalidOperationException("Complete probe snapshot must not request inventory.");},()=>Task.CompletedTask);
                    var opening=binder.OpenAsync(true,scope,account,null);while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();
                    Assert.That(requests,Is.Zero);host.SetActive(true);canvas.Layer();yield return Settle(host,view);
                    var states=new JArray();var owner=new JObject{["width"]=size.x,["height"]=size.y,["states"]=states,["identityReferencesChecked"]=references,["nativeAnimationSuppressed"]=false};
                    Record("InitialEquipment");
                    Click(host,"growthHeroTab");yield return Settle(host,view);Record("Overview");Assert.That(host.GetComponent<BindingMap>().Require<GameObject>("growthOverview").activeInHierarchy,Is.True);
                    Click(host,"expand");yield return Settle(host,view);Record("ExpandedOverview");Assert.That((bool)Field(binder,"expanded"),Is.True);
                    Select(binder,"RosterThree");yield return Settle(host,view);Record("SelectedThreeOverview");Assert.That(((HeroInventoryItem)Field(binder,"selected")).instanceId,Is.EqualTo("RosterThree"));Assert.That((bool)Field(binder,"expanded"),Is.False);
                    Click(host,"growthEquipmentTab");yield return Settle(host,view);Record("EquipmentThree");
                    Click(host,"expand");yield return Settle(host,view);Record("ExpandedEquipment");
                    Select(binder,"RosterSix");yield return Settle(host,view);Record("SelectedSixEquipment");Assert.That(((HeroInventoryItem)Field(binder,"selected")).instanceId,Is.EqualTo("RosterSix"));
                    Assert.That(Field(Field(binder,"portrait"),"player"),Is.Null,"Geometry probe must not upload a skeleton or create a live actor.");
                    owner["neverNaturallyActiveIds"]=new JArray(clone.Keys.Where(id=>!states.Any(s=>(bool)s["rows"].Single(row=>(string)row["id"]==id)["activeInHierarchy"])));
                    owner["neverGraphicEligibleIds"]=new JArray(clone.Where(p=>p.Value.GetComponent<Graphic>()).Select(p=>p.Key).Where(id=>!states.Any(s=>(bool)s["rows"].Single(row=>(string)row["id"]==id)["graphicEligible"])));
                    string file=Path.Combine(run,size.x+"x"+size.y+".json");Save(file,owner);owners.Add(new JObject{["width"]=size.x,["height"]=size.y,["file"]=file,["sha256"]=Hash(file),["states"]=states.Count,["rows"]=states.Count*117});Save(manifest,proof);
                    void Record(string state)
                    {
                        var root=(RectTransform)host.transform;JObject Measure(RectTransform rect)=>(JObject)typeof(FilterPanelProbe).GetMethod("Measure",Statics).Invoke(null,new object[]{rect,root,canvas});
                        var selected=(HeroInventoryItem)Field(binder,"selected");
                        states.Add(new JObject{["state"]=state,["selected"]=selected.instanceId,["stars"]=selected.stars,["awakenings"]=selected.awakenings,["expanded"]=(bool)Field(binder,"expanded"),["root"]=Measure(root),["parent"]=Measure((RectTransform)root.parent),
                            ["rows"]=new JArray(clone.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>{
                                var row=Measure(p.Value);row["id"]=p.Key;row["components"]=new JArray(p.Value.GetComponents<Component>().Where(c=>c).Select(c=>c.GetType().FullName));
                                row["parentComponents"]=new JArray(p.Value.parent.GetComponents<Component>().Where(c=>c).Select(c=>c.GetType().FullName));
                                var text=p.Value.GetComponent<GameText>();if(text)row["text"]=new JObject{["value"]=text.text,["fontSize"]=text.fontSize,["fontGuid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(text.font)),["preferredWidth"]=text.preferredWidth,["preferredHeight"]=text.preferredHeight};return row;
                            })),["portraitStage"]=Measure(host.GetComponent<BindingMap>().Require<RawImage>("detailPortrait").rectTransform),
                            ["rosterScroll"]=new JObject{["viewport"]=Measure(host.GetComponent<BindingMap>().Require<ScrollRect>("rosterScroll").viewport),["content"]=Measure(host.GetComponent<BindingMap>().Require<ScrollRect>("rosterScroll").content)}});
                    }
                }
                finally{scope.Dispose();Object.DestroyImmediate(host);Object.DestroyImmediate(artwork);}
                yield return null;
            }
            foreach(var hash in assetHashes)Assert.That(Hash(hash.Key),Is.EqualTo(hash.Value),"Probe never saves asset data: "+hash.Key);
            Assert.That(owners.Count,Is.EqualTo(4));proof["complete"]=true;Save(manifest,proof);
            File.WriteAllText(Path.Combine(Folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString(Formatting.Indented));
            if(phase=="After")
            {
                string baseline=(string)JObject.Parse(File.ReadAllText(Path.Combine(Folder,"BeforeLatest.json")))["manifest"];
                Assert.That(Hash(baseline),Is.EqualTo("5e223f6f594f3eb267356ae93d799bd93cdebf83e96df7300d9ea53a2da03e43"),"Preserve the complete actual117 Before.");
                Compare(proof,JObject.Parse(File.ReadAllText(baseline)));
            }
        }
        static IEnumerator Settle(GameObject host,HeroInventory view)
        {typeof(HeroInventory).GetMethod("FitInventoryLayout",Hidden).Invoke(view,new object[]{true});Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();Assert.That(host.GetComponent<BindingMap>().Require<GameObject>("roster").activeInHierarchy,Is.True);}
        static void Click(GameObject host,string key)
        {var button=host.GetComponent<BindingMap>().Require<GameButton>(key);Assert.That(button.gameObject.activeInHierarchy&&button.IsInteractable(),Is.True,key);button.FeedbackSound=GameUiFeedback.Sound.Silent;button.onClick.Invoke();}
        static object Field(object owner,string key)=>owner.GetType().GetField(key,Hidden).GetValue(owner);
        static void Select(HeroInventoryBinder binder,string id)
        {
            var cards=((IEnumerable)Field(binder,"rosterCards")).Cast<object>();
            var card=cards.Single(c=>((HeroInventoryItem)c.GetType().GetProperty("Item",Hidden).GetValue(c)).instanceId==id);
            var button=(GameButton)Field(card,"Button");Assert.That(button.gameObject.activeInHierarchy&&button.IsInteractable(),Is.True);button.FeedbackSound=GameUiFeedback.Sound.Silent;button.onClick.Invoke();
        }
        static Dictionary<string,RectTransform> SourceRects(GameObject saved,JObject contract)
        {
            var ids=contract["targets"].Select(t=>(string)t["id"]).ToHashSet();var found=new Dictionary<string,RectTransform>();
            foreach(var rect in saved.GetComponentsInChildren<RectTransform>(true))
                if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect,out string guid,out long id)&&guid==(string)contract["guid"]&&ids.Contains(id.ToString(CultureInfo.InvariantCulture)))found.Add(id.ToString(CultureInfo.InvariantCulture),rect);
            Assert.That(found.Count,Is.EqualTo(117));
            foreach(var target in contract["targets"])Assert.That(PathOf(found[(string)target["id"]],saved.transform),Is.EqualTo((string)target["path"]));return found;
        }
        static string PathOf(Transform node,Transform root)
        {var names=new Stack<string>();for(var t=node;t!=root;t=t.parent)names.Push(t.name);return string.Join("/",names);}
        static RectTransform At(Transform savedRoot,Transform cloneRoot,Transform node)
        {
            var route=new Stack<Transform>();for(var t=node;t!=savedRoot;t=t.parent)route.Push(t);
            var cursor=cloneRoot;foreach(var step in route){cursor=cursor.GetChild(step.GetSiblingIndex());Assert.That(cursor.name,Is.EqualTo(step.name));Assert.That(cursor.GetComponents<Component>().Select(c=>c.GetType()),Is.EqualTo(step.GetComponents<Component>().Select(c=>c.GetType())));}
            return (RectTransform)cursor;
        }
        static int VerifyMap(BindingMap saved,BindingMap clone,Transform savedRoot,Transform cloneRoot)
        {
            var a=new SerializedObject(saved).FindProperty("entries");var b=new SerializedObject(clone).FindProperty("entries");Assert.That(b.arraySize,Is.EqualTo(a.arraySize));
            for(int i=0;i<a.arraySize;i++)
            {
                var x=a.GetArrayElementAtIndex(i);var y=b.GetArrayElementAtIndex(i);Assert.That(y.FindPropertyRelative("key").stringValue,Is.EqualTo(x.FindPropertyRelative("key").stringValue));
                var target=x.FindPropertyRelative("component").objectReferenceValue;Object expected=target;
                if(target is GameObject go)expected=go.transform==savedRoot?cloneRoot.gameObject:At(savedRoot,cloneRoot,go.transform).gameObject;
                else if(target is Component c){var t=c.transform==savedRoot?cloneRoot:At(savedRoot,cloneRoot,c.transform);var components=c.GetComponents(c.GetType());expected=t.GetComponents(c.GetType())[Array.IndexOf(components,c)];}
                Assert.That(y.FindPropertyRelative("component").objectReferenceValue,Is.SameAs(expected),x.FindPropertyRelative("key").stringValue);
            }
            return a.arraySize;
        }
        static void Compare(JObject after,JObject before)
        {
            Assert.That((bool)before["complete"],Is.True);double maximum=0;
            foreach(var owner in after["owners"])
            {
                var prior=before["owners"].Single(o=>(int)o["width"]==(int)owner["width"]&&(int)o["height"]==(int)owner["height"]);Assert.That(Hash((string)prior["file"]),Is.EqualTo((string)prior["sha256"]));
                var a=JObject.Parse(File.ReadAllText((string)owner["file"]));var b=JObject.Parse(File.ReadAllText((string)prior["file"]));
                foreach(var state in a["states"])
                {
                    var old=b["states"].Single(s=>(string)s["state"]==(string)state["state"]);
                    Near(state["root"],old["root"]);Near(state["parent"],old["parent"]);Near(state["portraitStage"],old["portraitStage"]);
                    foreach(var row in state["rows"])Near(row,old["rows"].Single(r=>(string)r["id"]==(string)row["id"]));
                    foreach(string key in new[]{"viewport","content"})Near(state["rosterScroll"][key],old["rosterScroll"][key]);
                }
            }
            Assert.That(maximum,Is.LessThanOrEqualTo(.003),"Every117 role, actual runtime-driven state and parent must preserve geometry.");
            void Near(JToken a,JToken b)
            {
                double[] Numbers(JToken t)=>t is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Select(v=>(double)v).ToArray():Array.Empty<double>();
                foreach(string key in new[]{"size","parentSize","parentLocalPivot","corners","pivot","localScale"}){var x=Numbers(a[key]);var y=Numbers(b[key]);Assert.That(x.Length,Is.EqualTo(y.Length));for(int i=0;i<x.Length;i++)maximum=Math.Max(maximum,Math.Abs(x[i]-y[i]));}
            }
        }
        static string Hash(string file)=>HashBytes(File.ReadAllBytes(file));
        static string HashText(string value)=>HashBytes(Encoding.UTF8.GetBytes(value));
        static string HashBytes(byte[] bytes){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-",string.Empty).ToLowerInvariant();}
        static void Save(string file,JObject value)=>File.WriteAllText(file,value.ToString(Formatting.None));
    }
}
#endif
