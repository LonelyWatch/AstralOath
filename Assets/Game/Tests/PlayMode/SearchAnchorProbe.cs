#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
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
    public sealed class SearchAnchorProbe
    {
        const string Source="Assets/Game/Modules/Home/Res/Prefab/HeroSearchPanel.prefab";
        const string Home="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Tower="Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab";
        const string Guid="8c55ed311f216ca4e9a93b2285e571fa";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly string[] Ids={ "50301947500213602", "1299188515801482941", "5654916401289311710", "5990069998044758490", "799875803307997282", "7114344886849295508", "4306847023886702067", "6924465700129597840", "8479956985354725243", "7918757988565856672", "4752868517876819900" };
        static readonly string[] Kinds={"Source","Home","Tower"};
        static readonly Vector2Int[] Sizes={new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)};
        [UnityTest,Timeout(180000)]
        public IEnumerator ActualThreeSearchOwnersAcrossFourRatios()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_SEARCH_ANCHOR_QA");Assert.That(Path.IsPathRooted(folder),Is.True);
            string phase=Environment.GetEnvironmentVariable("ASTRAL_SEARCH_ANCHOR_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);
            string output=Path.Combine(folder,phase,"Geometry.json");Assert.That(File.Exists(output),Is.False);Directory.CreateDirectory(Path.GetDirectoryName(output));
            JObject before=null;
            if(phase=="After")
            {
                string baseline=Path.Combine(folder,"Before","Geometry.json");Assert.That(HashFile(baseline),Is.EqualTo("9fb4d235161ad88e18d74961769edcd396f7f0b5722d03fd94a6467bb759a63d"));
                before=JObject.Parse(File.ReadAllText(baseline));Assert.That((bool)before["complete"],Is.True);
            }
            var frames=new JArray();var rows=new JArray();var result=new JObject{["complete"]=false,["frames"]=frames,["rows"]=rows,["ids"]=JArray.FromObject(Ids),
                ["scope"]="All11 original search roles in source prototype plus real HomeRoster and TowerFormation,4whole-parent ratios,4states. FilterSortLife fixture construction/lifecycle reused; its old filter checks are not Search acceptance. Home uses the same empty authoritative account with empty transient HomeHeroArt: no unused full metadata/model/illustration load. Tower binds actual ArenaTowerBinder.OpenAsync -> challenge -> formation -> search, with local readonly inventory/page/squad data and no writes. Source is explicitly a standalone HeroSearchPanel UIView prototype, not a business owner. Geometry only; no PNG/audio/network/OS-input/ForceMesh/visual claim.",
                ["assets"]=new JObject{[Source]=Hash(Source),[Home]=Hash(Home),[Tower]=Hash(Tower)}};
            Save(output,result);
            GameObject events=null;if(!EventSystem.current)events=new GameObject("SearchProbeEvents",typeof(EventSystem));
            try
            {
                foreach(var size in Sizes)
                {
                    using var render=new AnchorRenderScope(size);render.Camera.enabled=false;
                    foreach(string kind in Kinds)
                    {
                        using var owner=new Owner(kind,render.Root.transform);yield return owner.Open();
                        var saved=SavedMap(kind);var mapping=Map(saved,owner.Search);
                        var originals=saved.GetComponentsInChildren<RectTransform>(true).Where(rect=>Ids.Contains(Id(rect))).ToDictionary(Id);
                        Assert.That(originals.Keys,Is.EquivalentTo(Ids));
                        var targets=originals.ToDictionary(pair=>pair.Key,pair=>(RectTransform)mapping[pair.Value]);
                        owner.Show();yield return Visible(owner.Search.gameObject);yield return Settle();Capture("Empty");
                        owner.Field.text="NoMatchFixture";yield return Settle();Assert.That(owner.Field.text,Is.EqualTo("NoMatchFixture"));Capture("Typed");
                        owner.Clear();yield return Settle();Assert.That(owner.Field.text,Is.Empty);Capture("Cleared");
                        owner.Submit();yield return Hidden(owner.Search.gameObject);owner.Show();yield return Visible(owner.Search.gameObject);yield return Settle();Capture("Reopened");
                        owner.Dismiss();yield return Hidden(owner.Search.gameObject);Assert.That(owner.Writes,Is.Zero);
                        void Capture(string state)
                        {
                            Assert.That(owner.Search.gameObject.activeInHierarchy,Is.True);Assert.That(owner.Writes,Is.Zero);
                            frames.Add(new JObject{["owner"]=kind,["width"]=size.x,["height"]=size.y,["state"]=state,["focused"]=owner.Field.isFocused,["panel"]=Rect(render,owner.Search.Require<RectTransform>("panel")),["root"]=Rect(render,(RectTransform)owner.Search.transform),["method"]=owner.Method,["writes"]=owner.Writes});
                            foreach(var pair in targets)
                            {
                                var rect=pair.Value;var parent=(RectTransform)rect.parent;
                                Assert.That(parent.rect.width,Is.GreaterThan(0),kind+"/"+pair.Key+"/parentX");Assert.That(parent.rect.height,Is.GreaterThan(0),kind+"/"+pair.Key+"/parentY");
                                Assert.That(rect.rect.width,Is.GreaterThan(0),kind+"/"+pair.Key+"/ownX");Assert.That(rect.rect.height,Is.GreaterThan(0),kind+"/"+pair.Key+"/ownY");
                                rows.Add(new JObject{["owner"]=kind,["width"]=size.x,["height"]=size.y,["state"]=state,["id"]=pair.Key,["sourceGuid"]=Guid,["path"]=PathOf(originals[pair.Key],saved.transform),["active"]=rect.gameObject.activeInHierarchy,["root"]=Rect(render,rect),["parent"]=Rect(render,parent),["style"]=Style(rect)});
                            }
                            Save(output,result);
                        }
                    }
                }
                Assert.That(frames.Count,Is.EqualTo(48));Assert.That(rows.Count,Is.EqualTo(528));
                foreach(string path in new[]{Source,Home,Tower})Assert.That(Hash(path),Is.EqualTo((string)result["assets"][path]),"Probe cannot save any source/consumer asset.");
                result["complete"]=true;Save(output,result);
                if(before!=null){Compare(before,result);result["comparisonPassed"]=true;Save(output,result);}
            }
            finally{if(events)Object.DestroyImmediate(events);}
        }
        [Test]
        public void AbsentImageSpriteKeepsItsJsonNullIdentity()
        {
            var root=new GameObject("SearchNullSprite",typeof(RectTransform),typeof(Image));
            try
            {
                Assert.That(root.GetComponent<Image>().sprite,Is.Null);
                var live=Style((RectTransform)root.transform);var saved=JObject.Parse(live.ToString());
                Assert.That(live["sprite"].Type,Is.EqualTo(JTokenType.Null));
                Exact(saved,live,"ActualEmptyImageStyleRoundTrip");
                Assert.That(JToken.DeepEquals(JValue.CreateNull(),new JValue("")),Is.False,"A missing Sprite must remain different from an empty asset GUID.");
            }
            finally{Object.DestroyImmediate(root);}
        }
        [Test]
        public void SavedThreeSearchOwnersUseCanonicalAxes()
        {
            var errors=new List<string>();int total=0;
            foreach(string kind in Kinds)
            {
                var map=SavedMap(kind);var roles=map.GetComponentsInChildren<RectTransform>(true).Where(rect=>Ids.Contains(Id(rect))).ToArray();Assert.That(roles.Select(Id),Is.EquivalentTo(Ids));
                var layout=map.GetComponent<SearchPanelLayout>();Assert.That(layout,Is.Not.Null,kind+"/singleSemanticOwner");
                Assert.That(map.GetComponents<SearchPanelLayout>().Length,Is.EqualTo(1));Assert.That(layout.OwnedRects,Is.EquivalentTo(roles));
                Assert.That(layout.Style,Is.EqualTo(kind=="Tower"?SearchPanelLayout.Profile.Formation:SearchPanelLayout.Profile.Shared));
                layout.CalculateLayoutInputHorizontal();layout.CalculateLayoutInputVertical();
                Assert.That(new[]{layout.minWidth,layout.preferredWidth,layout.flexibleWidth,layout.minHeight,layout.preferredHeight,layout.flexibleHeight},Is.All.EqualTo(0),"Search cannot request parent space.");
                foreach(var rect in roles){total++;if(!Axis(rect.anchorMin.x,rect.anchorMax.x)||!Axis(rect.anchorMin.y,rect.anchorMax.y))errors.Add(kind+"/"+Id(rect)+"/"+rect.name);}
            }
            Assert.That(total,Is.EqualTo(33));Assert.That(errors,Is.Empty,"All33 effective search roles require declared standard axes.");
        }
        static void Compare(JObject before,JObject after)
        {
            string Key(JToken row)=>(string)row["owner"]+"/"+(int)row["width"]+"/"+(int)row["height"]+"/"+(string)row["state"];
            var oldFrames=((JArray)before["frames"]).ToDictionary(Key);var frames=(JArray)after["frames"];Assert.That(frames.Count,Is.EqualTo(48));Assert.That(frames.Select(Key),Is.EquivalentTo(oldFrames.Keys));
            foreach(var frame in frames)
            {
                var old=oldFrames[Key(frame)];Assert.That((bool)frame["focused"],Is.EqualTo((bool)old["focused"]),Key(frame)+"/focus");Assert.That((int)frame["writes"],Is.Zero);
                EqualRect(old["panel"],frame["panel"],Key(frame)+"/panel");EqualRect(old["root"],frame["root"],Key(frame)+"/root");
            }
            string RoleKey(JToken row)=>Key(row)+"/"+(string)row["id"];
            var oldRows=((JArray)before["rows"]).ToDictionary(RoleKey);var rows=(JArray)after["rows"];Assert.That(rows.Count,Is.EqualTo(528));Assert.That(rows.Select(RoleKey),Is.EquivalentTo(oldRows.Keys));
            foreach(var row in rows)
            {
                string label=RoleKey(row);var old=oldRows[label];
                foreach(string field in new[]{"sourceGuid","path"})Assert.That((string)row[field],Is.EqualTo((string)old[field]),label+"/"+field);
                Assert.That((bool)row["active"],Is.EqualTo((bool)old["active"]),label+"/active");EqualRect(old["root"],row["root"],label+"/root");EqualRect(old["parent"],row["parent"],label+"/parent");Exact(old["style"],row["style"],label+"/style");
                var min=row["root"]["anchorMin"];var max=row["root"]["anchorMax"];Assert.That(Axis((float)min[0],(float)max[0])&&Axis((float)min[1],(float)max[1]),Is.True,label+"/canonical");
            }
        }
        static void EqualRect(JToken a,JToken b,string label)
        {
            Point(a["size"],b["size"],label+"/size");Assert.That(b["corners"].Count(),Is.EqualTo(4));for(int i=0;i<4;i++)Point(a["corners"][i],b["corners"][i],label+"/corner"+i);
            foreach(string field in new[]{"pivot","scale","rotation"})Exact(a[field],b[field],label+"/"+field);
        }
        static void Point(JToken a,JToken b,string label)=>Assert.That(Vector2.Distance(new Vector2((float)a[0],(float)a[1]),new Vector2((float)b[0],(float)b[1])),Is.LessThanOrEqualTo(.003f),label);
        static void Exact(JToken a,JToken b,string label)
        {
            Assert.That(b,Is.Not.Null,label);
            if(a is JObject obj){Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)),label);foreach(var p in obj.Properties())Exact(p.Value,b[p.Name],label+"/"+p.Name);}
            else if(a is JArray){Assert.That(b.Count(),Is.EqualTo(a.Count()),label);for(int i=0;i<a.Count();i++)Exact(a[i],b[i],label+"/"+i);}
            else if(a.Type==JTokenType.Float||a.Type==JTokenType.Integer)Assert.That(b.Value<float>(),Is.EqualTo(a.Value<float>()),label);
            else Assert.That(JToken.DeepEquals(a,b),Is.True,label);
        }
        static string HashFile(string file){using var sha=SHA256.Create();using var input=File.OpenRead(file);return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();}
        static BindingMap SavedMap(string kind)
        {
            var map=AssetDatabase.LoadAssetAtPath<GameObject>(kind=="Source"?Source:kind=="Home"?Home:Tower).GetComponent<BindingMap>();
            return kind=="Source"?map:kind=="Home"?map.Require<BindingMap>("rosterTools").Require<GameObject>("searchPanel").GetComponent<BindingMap>():map.Require<GameObject>("overlay").GetComponent<BindingMap>().Require<BindingMap>("searchPanel");
        }
        static string Id(RectTransform rect)
        {
            var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);var value=original?original:rect;
            return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)&&guid==Guid?id.ToString():null;
        }
        // Exact saved subtree identity survives Object.Instantiate through its original
        // sibling-name occurrence, component type/order and every actual BindingMap reference.
        static Dictionary<Object,Object> Map(BindingMap source,BindingMap actual)
        {
            Assert.That(AssetDatabase.AssetPathToGUID(Source),Is.EqualTo(Guid));
            var mapped=new Dictionary<Object,Object>();
            void Walk(Transform from,Transform to)
            {
                Assert.That(to.name,Is.EqualTo(from.name));mapped.Add(from.gameObject,to.gameObject);
                var a=from.GetComponents<Component>();var b=to.GetComponents<Component>();int previous=-1;
                for(int i=0;i<a.Length;i++)
                {
                    Assert.That(a[i],Is.Not.Null);int ordinal=a.Take(i).Count(c=>c.GetType()==a[i].GetType());var matches=b.Select((v,n)=>new{v,n}).Where(c=>c.v&&c.v.GetType()==a[i].GetType()).ToArray();
                    Assert.That(matches.Length,Is.GreaterThan(ordinal));Assert.That(matches[ordinal].n,Is.GreaterThan(previous));previous=matches[ordinal].n;mapped.Add(a[i],matches[ordinal].v);
                }
                var children=from.Cast<Transform>().ToArray();
                for(int i=0;i<children.Length;i++)
                {int ordinal=children.Take(i).Count(c=>c.name==children[i].name);var matches=to.Cast<Transform>().Where(c=>c.name==children[i].name).ToArray();Assert.That(matches.Length,Is.GreaterThan(ordinal));Walk(children[i],matches[ordinal]);}
            }
            Walk(source.transform,actual.transform);source.Validate();actual.Validate();
            var entries=typeof(BindingMap).GetField("entries",I);
            var aEntries=((IEnumerable)entries.GetValue(source)).Cast<object>().ToArray();var bEntries=((IEnumerable)entries.GetValue(actual)).Cast<object>().ToArray();Assert.That(bEntries.Length,Is.EqualTo(aEntries.Length));
            foreach(var item in aEntries)
            {
                string key=(string)item.GetType().GetField("key",I).GetValue(item);var expected=(Object)item.GetType().GetField("component",I).GetValue(item);
                var live=bEntries.Single(e=>(string)e.GetType().GetField("key",I).GetValue(e)==key);var value=(Object)live.GetType().GetField("component",I).GetValue(live);Assert.That(value,Is.SameAs(mapped[expected]),"Actual search binding reference: "+key);
            }
            return mapped;
        }
        sealed class Owner:IDisposable
        {
            readonly string kind;readonly object fixture;readonly Type type=typeof(FilterSortLife).GetNestedType("Fixture",BindingFlags.NonPublic);
            readonly BindingScope scope;readonly UIBaseView view;readonly WindowCoordinator windows;readonly HomeHeroArt art;
            internal readonly GameObject Host;internal readonly BindingMap Search;internal int Writes;internal string Method;
            internal TMP_InputField Field=>Search.Require<TMP_InputField>("input");
            object Value(string key)=>type.GetField(key,I).GetValue(fixture);
            internal Owner(string kind,Transform parent)
            {
                this.kind=kind;
                if(kind=="Source")
                {
                    Host=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Source),parent);Host.SetActive(false);Search=Host.GetComponent<BindingMap>();
                    view=new HeroSearchPanel();typeof(UIBaseView).GetMethod("Attach",I).Invoke(view,new object[]{Host});
                }
                else
                {
                    fixture=Activator.CreateInstance(type,I,null,new object[]{kind,parent},null);Host=(GameObject)Value("Host");scope=(BindingScope)Value("scope");view=(UIBaseView)Value("view");windows=(WindowCoordinator)Value("windows");
                    var root=Host.GetComponent<BindingMap>();Search=kind=="Home"?root.Require<BindingMap>("rosterTools").Require<GameObject>("searchPanel").GetComponent<BindingMap>():root.Require<GameObject>("overlay").GetComponent<BindingMap>().Require<BindingMap>("searchPanel");
                    if(kind=="Home")art=ScriptableObject.CreateInstance<HomeHeroArt>();
                }
                foreach(var button in Host.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
            }
            internal IEnumerator Open()
            {
                var locale=(ILocaleService)Activator.CreateInstance(typeof(FilterSortLife).GetNestedType("Texts",BindingFlags.NonPublic),true);
                if(kind=="Home")
                {
                    var account=new HeroInventorySnapshot{capacity=10,used=0,heroes=Array.Empty<HeroInventoryItem>()};
                    var binder=new HeroInventoryBinder((HeroInventory)view, art, global::AstralOath.Editor.TestCharacterArt.Open(((HeroInventory)view).Root),locale,_=>Task.FromResult(account),()=>Task.CompletedTask);
                    var work=binder.OpenAsync(true,scope,account,null);while(!work.IsCompleted)yield return null;work.GetAwaiter().GetResult();
                    Method="FilterSortLife.Fixture actualHeroInventory + realBinder.OpenAsync(true,emptyAccount) -> rosterSearchButton; emptyTransientArt avoids unused13.9MB metadata.";
                }
                else if(kind=="Tower")
                {
                    var stage=new TowerStageDto{stage=1,level=1,unlocked=true,heroIds=new[]{"c1001"},heroStars=new[]{3}};
                    var page=new TowerPageDto{currentStage=1,flags=5,rankId="bronze",playerRank=1,stages=new[]{stage}};
                    var heroes=new[]{new TowerHeroDto{instanceId="SearchHero",heroId="c1001",displayName="SearchHero",level=1,stars=3,combatPower=1}};
                    var squads=new TowerSquadsDto{selectedSquad=1,squads=new[]{new TowerSquadDto{number=1,name="SearchSquad",heroInstanceIds=new[]{"","","",""}}}};
                    Task NoWrite(){Writes++;throw new InvalidOperationException("Search geometry cannot write/start/select squads.");}
                    var binder=new ArenaTowerBinder((ArenaTower)view,locale,windows,_=>Task.FromResult(page),(_,__)=>Task.FromResult(new TowerTeamDto()),_=>Task.FromResult(heroes),(_,__,___)=>NoWrite(),global::AstralOath.Editor.TestCharacterArt.Open(scope),()=>Task.CompletedTask,()=>Task.CompletedTask,()=>Task.CompletedTask,_=>{},loadSquads:_=>Task.FromResult(squads),saveSquad:(_,__)=>NoWrite(),selectSquad:(_,__)=>NoWrite());
                    var work=windows.ShowPageAsync(binder.OpenAsync);while(!work.IsCompleted)yield return null;work.GetAwaiter().GetResult();
                    Host.GetComponent<BindingMap>().Require<GameButton>("challenge").onClick.Invoke();
                    var ui=Host.GetComponent<BindingMap>().Require<GameObject>("overlay").GetComponent<BindingMap>();float deadline=Time.realtimeSinceStartup+5;
                    while(!ui.Require<ScrollRect>("list").content.Cast<Transform>().Any(child=>child.gameObject.activeInHierarchy)&&Time.realtimeSinceStartup<deadline)yield return null;
                    Assert.That(ui.Require<ScrollRect>("list").content.Cast<Transform>().Count(child=>child.gameObject.activeInHierarchy),Is.EqualTo(1),"ActualFormation must finish binding its owned hero and search callbacks.");
                    Method="FilterSortLife.Fixture actualArenaTower + realArenaTowerBinder.OpenAsync -> challenge -> BindFormation -> search; localPage/oneHero/emptySquad, no draftArt/model or writes.";
                }
                else Method="Standalone HeroSearchPanel UIView Attach/Validate prototype; no business callback claim.";
                yield return Settle();
            }
            internal void Show(){if(kind=="Source"){view.Show();Field.ActivateInputField();}else if(kind=="Home")Host.GetComponent<BindingMap>().Require<GameButton>("rosterSearchButton").onClick.Invoke();else Host.GetComponent<BindingMap>().Require<GameObject>("overlay").GetComponent<BindingMap>().Require<GameButton>("search").onClick.Invoke();}
            internal void Clear(){if(kind=="Source")Field.text="";else Search.Require<GameButton>("clear").onClick.Invoke();}
            internal void Submit(){if(kind=="Source"){Field.DeactivateInputField();view.Hide();}else Search.Require<GameButton>("submit").onClick.Invoke();}
            internal void Dismiss(){if(kind=="Source"){Field.DeactivateInputField();view.Hide();}else Search.Require<GameButton>("dismiss").onClick.Invoke();}
            public void Dispose(){try{if(fixture!=null)((IDisposable)fixture).Dispose();else if(Host)Object.DestroyImmediate(Host);}finally{if(art)Object.DestroyImmediate(art);}}
        }
        static JObject Rect(AnchorRenderScope render,RectTransform rect)=>new JObject{["size"]=V(rect.rect.size),["anchorMin"]=V(rect.anchorMin),["anchorMax"]=V(rect.anchorMax),["position"]=V(rect.anchoredPosition),["sizeDelta"]=V(rect.sizeDelta),["pivot"]=V(rect.pivot),["scale"]=new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),["rotation"]=new JArray(rect.localRotation.x,rect.localRotation.y,rect.localRotation.z,rect.localRotation.w),["corners"]=new JArray(render.Corners(rect).Select(V))};
        static JObject Style(RectTransform rect)
        {
            var result=new JObject();if(rect.TryGetComponent<Graphic>(out var graphic)){result["enabled"]=graphic.enabled;result["color"]=new JArray(graphic.color.r,graphic.color.g,graphic.color.b,graphic.color.a);}
            if(rect.TryGetComponent<GameText>(out var text)){result["font"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(text.font));result["material"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(text.fontSharedMaterial));result["fontSize"]=text.fontSize;result["characterSpacing"]=text.characterSpacing;result["lineSpacing"]=text.lineSpacing;result["fontStyle"]=(int)text.fontStyle;}
            if(rect.TryGetComponent<Image>(out var image)){result["sprite"]=image.sprite?(JToken)new JValue(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(image.sprite))):JValue.CreateNull();result["type"]=(int)image.type;result["preserveAspect"]=image.preserveAspect;result["ppu"]=image.pixelsPerUnitMultiplier;}
            return result;
        }
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static IEnumerator Visible(GameObject root){float deadline=Time.realtimeSinceStartup+5;while(Time.realtimeSinceStartup<deadline){var group=root.GetComponent<CanvasGroup>();if(root.activeInHierarchy&&(!group||group.alpha>=.99999f)&&Vector3.Distance(root.transform.localScale,Vector3.one)<.00001f)yield break;yield return null;}Assert.Fail("ActualSearch did not finish its native window transition.");}
        static IEnumerator Hidden(GameObject root){float deadline=Time.realtimeSinceStartup+5;while(root.activeSelf&&Time.realtimeSinceStartup<deadline)yield return null;Assert.That(root.activeSelf,Is.False);}
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static string PathOf(Transform node,Transform root)=>node==root?"":node.parent==root?node.name:PathOf(node.parent,root)+"/"+node.name;
        static JArray V(Vector2 v)=>new JArray(v.x,v.y);
        static string Hash(string asset){using var sha=SHA256.Create();using var file=File.OpenRead(Path.Combine(Application.dataPath,"..",asset));return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();}
        static void Save(string path,JObject value)=>File.WriteAllText(path,value.ToString());
    }
}
#endif
