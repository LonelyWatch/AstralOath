#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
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
    public sealed class TowerTailProbe
    {
        const string Page="Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,S=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        static readonly Vector2Int[] Sizes={new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)};
        static readonly string[] States={"DirectoryLoaded","FormationEmpty","SquadFilled","SquadLast","NoFlags","QueryEmpty","History","Reopened"};
        static readonly Type Up=typeof(ArtifactUpProbe);

        [UnityTest,Timeout(300000)]
        public IEnumerator MeasureRealTower64AndNativeBoundaries()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_TOWER_TAIL_QA");Assert.That(Path.IsPathRooted(folder),Is.True);var scope=ReadScope(folder);string metadataFile=Path.Combine(folder,"Metadata.json");Assert.That(Hash(metadataFile),Is.EqualTo("7d2f73d14ba954ee312a56c722e368877e1b92c6e8bf36bf2d38f1bbff549105"));var metadata=JObject.Parse(File.ReadAllText(metadataFile));string phase=Environment.GetEnvironmentVariable("ASTRAL_TOWER_TAIL_PHASE")=="After"?"After":"Before";JObject before=null;if(phase=="Before")Assert.That(Hash(Asset(Page)),Is.EqualTo((string)scope["sourceSHA256"]));else{string baseline=Path.Combine(folder,"Before","Geometry.json");Assert.That(Hash(baseline),Is.EqualTo("4caef468089a7311ac3576fa332059eff410ae73b9bc8c9eafe9384a01f63e42"));before=JObject.Parse(File.ReadAllText(baseline));Assert.That((bool)before["complete"],Is.True);}
            string file=Path.Combine(folder,phase,"Geometry.json");Assert.That(File.Exists(file),Is.False);Directory.CreateDirectory(Path.GetDirectoryName(file));var frames=new JArray();var rows=new JArray();var boundaries=new JArray();var result=new JObject{["complete"]=false,["frames"]=frames,["rows"]=rows,["boundaries"]=boundaries,["scopeSHA256"]=Hash(Path.Combine(folder,"Scope.json")),["metadataSHA256"]=Hash(metadataFile),["sourceSHA256"]=Hash(Asset(Page)),["metaSHA256"]=Hash(Asset(Page+".meta")),["method"]="Actual connected ArenaTower/ArenaTowerBinder.OpenAsync, challenge, squad2/10, noflags reopen, real query listener, history and reopen. Exact3 hero metadata and9 small original sprites; no full ArenaDraftArt/HomeHeroArt asset, model/skeleton/particles, PNG/audio/network/economic callbacks. Header uses public ShowPage/Amount via real RefreshAccountWallet callback, a view projection seam, not Foundation/mail-network coverage.",["ownership"]="64 static UI roles;38 native/projection/writer roles plus source prototypes, actual native rows/Avatar/roster and two AccountHeader trees measured separately. ResponsiveX recorded, never frozen to1280/1920."};Save(file,result);
            foreach(var size in Sizes)
            {
                using var render=new AnchorRenderScope(size);render.Camera.enabled=false;using var fixture=new Fixture(render.Root.transform,metadata);var own=fixture.Root.GetComponentsInChildren<RectTransform>(true).Where(rect=>(string)Raw(rect)["guid"]==AssetDatabase.AssetPathToGUID(Page)).ToDictionary(rect=>(string)Raw(rect)["fileID"]);var targets=((JArray)scope["targets"]).ToDictionary(role=>(string)role["id"],role=>own[(string)role["id"]]);var guards=((JArray)scope["boundaries"]).ToDictionary(role=>(string)role["id"],role=>own[(string)role["id"]]);Assert.That(targets.Count,Is.EqualTo(64));Assert.That(guards.Count,Is.EqualTo(38));yield return Await(fixture.Open());yield return Settle();
                foreach(string state in States)
                {
                    if(state=="FormationEmpty"){fixture.OpenFormation();yield return fixture.FormationReady(3);Assert.That(fixture.Ui.Require<GameButton>("confirm").interactable,Is.False);}
                    if(state=="SquadFilled"){fixture.ChooseSquad(2);yield return Settle();Assert.That(fixture.Ui.Require<GameButton>("confirm").interactable,Is.True);}
                    if(state=="SquadLast"){fixture.ChooseSquad(10);yield return Settle();Assert.That(fixture.Saved.selectedSquad,Is.EqualTo(10));}
                    if(state=="NoFlags"){fixture.CloseFormation();yield return Hidden(fixture.Ui.gameObject);fixture.Data.flags=0;fixture.WalletEpoch=1;fixture.PaintWallet();fixture.OpenFormation();yield return fixture.FormationReady(3);Assert.That(fixture.Ui.Require<GameButton>("confirm").interactable,Is.False);}
                    if(state=="QueryEmpty"){fixture.Ui.Require<TMPro.TMP_InputField>("query").text="TowerTailNoMatch";yield return Settle();Assert.That(fixture.LiveRoster.Length,Is.Zero);Assert.That(fixture.Ui.Require<GameButton>("rosterAction").interactable,Is.False);}
                    if(state=="History"){fixture.CloseFormation();yield return Hidden(fixture.Ui.gameObject);fixture.OpenHistory();yield return Visible(fixture.Ui.gameObject);Assert.That(fixture.Ui.Require<GameObject>("history").activeInHierarchy,Is.True);Assert.That(fixture.Ui.Require<Image>("historyAlly0").enabled,Is.True);Assert.That(fixture.Ui.Require<Image>("historyAlly3").enabled,Is.False);}
                    if(state=="Reopened"){fixture.Ui.Require<GameButton>("historyBack").onClick.Invoke();yield return Hidden(fixture.Ui.gameObject);fixture.Data.flags=5;fixture.WalletEpoch=0;fixture.PaintWallet();fixture.OpenFormation();yield return fixture.FormationReady(3);Assert.That(fixture.Ui.Require<GameButton>("confirm").interactable,Is.True);}
                    yield return Settle();fixture.AssertNoEconomicOrMedia();var root=(RectTransform)fixture.Root.transform;
                    frames.Add(new JObject{["width"]=size.x,["height"]=size.y,["state"]=state,["pageRoot"]=Rect(render,root),["actualParent"]=Rect(render,(RectTransform)root.parent),["overlayActive"]=fixture.Ui.gameObject.activeSelf,["formationActive"]=fixture.Ui.Require<GameObject>("scene").activeSelf,["historyActive"]=fixture.Ui.Require<GameObject>("history").activeSelf,["selectedSquad"]=fixture.Saved.selectedSquad,["flags"]=fixture.Data.flags,["walletEpoch"]=fixture.WalletEpoch,["stageRows"]=fixture.StageGeometry(render),["squadRows"]=fixture.SquadGeometry(render),["roster"]=fixture.RosterGeometry(render),["header"]=fixture.HeaderGeometry(render),["scrolls"]=fixture.ScrollGeometry(render),["sourcePrototypes"]=fixture.PrototypeGeometry(render),["nativeRosterRules"]=fixture.RosterRules(render),["nativePlayerLabels"]=new JArray(new[]{"playerRank","playerName","playerTier"}.Select(key=>Node(render,fixture.Ui.Require<GameText>(key).rectTransform,root))),["calls"]=fixture.Calls()});
                    foreach(var role in (JArray)scope["targets"]){var rect=targets[(string)role["id"]];var parent=(RectTransform)rect.parent;Assert.That(parent.rect.width,Is.GreaterThan(0),(string)role["path"]+"/actualParentX");Assert.That(parent.rect.height,Is.GreaterThan(0),(string)role["path"]+"/actualParentY");var node=Node(render,rect,root);AddContext(node,size,state,role);rows.Add(node);}
                    foreach(var role in (JArray)scope["boundaries"]){var node=Node(render,guards[(string)role["id"]],root);AddContext(node,size,state,role);boundaries.Add(node);}Save(file,result);
                }
            }
            Assert.That(frames.Count,Is.EqualTo(32));Assert.That(rows.Count,Is.EqualTo(2048));Assert.That(boundaries.Count,Is.EqualTo(1216));var dimensions=new JArray();foreach(var group in rows.GroupBy(row=>(string)row["sourceID"]))
            {
                float Min(string field,string axis)=>group.Min(row=>(float)row[field]["size"][axis]);float Max(string field,string axis)=>group.Max(row=>(float)row[field]["size"][axis]);dimensions.Add(new JObject{["id"]=group.Key,["group"]=group.First()["group"].DeepClone(),["observations"]=group.Count(),["parentMin"]=new JArray(Min("parent","x"),Min("parent","y")),["parentMax"]=new JArray(Max("parent","x"),Max("parent","y")),["rootMin"]=new JArray(Min("root","x"),Min("root","y")),["rootMax"]=new JArray(Max("root","x"),Max("root","y")),["classification"]="Observed dimensions only; variableX requires semantic actual-parent layout, no assumed fixed-frame conversion."});
            }
            Assert.That(dimensions.Count,Is.EqualTo(64));Assert.That(Hash(Asset(Page)),Is.EqualTo((string)result["sourceSHA256"]));Assert.That(Hash(Asset(Page+".meta")),Is.EqualTo((string)result["metaSHA256"]));result["dimensions"]=dimensions;result["complete"]=true;Save(file,result);if(before!=null){Compare(before,result);result["comparisonPassed"]=true;Save(file,result);}
        }
        [Test]
        public void StaticTower64UseStandardAxes()
        {
            var scope=ReadScope(Environment.GetEnvironmentVariable("ASTRAL_TOWER_TAIL_QA"));var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var ids=new HashSet<string>(scope["targets"].Select(role=>(string)role["id"]));var own=source.GetComponentsInChildren<RectTransform>(true).Where(rect=>(string)Raw(rect)["guid"]==AssetDatabase.AssetPathToGUID(Page)&&ids.Contains((string)Raw(rect)["fileID"])).ToArray();Assert.That(own.Length,Is.EqualTo(64));var owner=source.GetComponent<TowerPanelLayout>();Assert.That(owner,Is.Not.Null);Assert.That(source.GetComponents<TowerPanelLayout>().Length,Is.EqualTo(1));Assert.That(owner.OwnedRects,Is.EquivalentTo(own));owner.CalculateLayoutInputHorizontal();owner.CalculateLayoutInputVertical();Assert.That(new[]{owner.minWidth,owner.preferredWidth,owner.flexibleWidth,owner.minHeight,owner.preferredHeight,owner.flexibleHeight},Is.All.EqualTo(0));Assert.That(own.Where(rect=>!Axis(rect.anchorMin.x,rect.anchorMax.x)||!Axis(rect.anchorMin.y,rect.anchorMax.y)).Select(rect=>(string)Raw(rect)["fileID"]+"/"+rect.name),Is.Empty);
        }
        static void Compare(JObject before,JObject after)
        {
            string Key(JToken value)=>(int)value["width"]+"/"+(int)value["height"]+"/"+(string)value["state"];foreach(string section in new[]{"frames","rows","boundaries"})
            {
                string ItemKey(JToken value)=>Key(value)+(section=="frames"?"":"/"+(string)value["sourceID"]);var old=((JArray)before[section]).ToDictionary(ItemKey);Assert.That(after[section].Select(ItemKey),Is.EquivalentTo(old.Keys));foreach(var value in after[section]){string label=section+"/"+ItemKey(value);CompareToken(old[ItemKey(value)],value,label);if(section=="rows"){var min=value["root"]["anchorMin"];var max=value["root"]["anchorMax"];Assert.That(Axis((float)min["x"],(float)max["x"])&&Axis((float)min["y"],(float)max["y"]),Is.True,label+"/canonical");}}
            }
            foreach(string pin in new[]{"scopeSHA256","metadataSHA256","metaSHA256"})CompareToken(before[pin],after[pin],pin);
        }
        static void CompareToken(JToken a,JToken b,string label)
        {
            Assert.That(b,Is.Not.Null,label);if(a.Type==JTokenType.Null){Assert.That(b.Type,Is.EqualTo(JTokenType.Null),label);return;}
            if(a is JObject obj)
            {
                if(obj["instancePath"]!=null&&obj["root"]!=null&&obj["parent"]!=null){CompareNode(a,b,label,null,null);return;}
                Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)),label);
                if(obj["corners"]!=null&&obj["size"]!=null&&obj["identity"]!=null){CompareToken(a["identity"],b["identity"],label+"/identity");Point(a["size"],b["size"],label+"/size");Assert.That(b["corners"].Count(),Is.EqualTo(4));for(int i=0;i<4;i++)Point(a["corners"][i],b["corners"][i],label+"/corner"+i);foreach(string field in new[]{"pivot","rotation","scale"})CompareToken(a[field],b[field],label+"/"+field);return;}
                bool scroll=obj["span"]!=null&&obj["normalized"]!=null;foreach(var p in obj.Properties()){if(scroll&&p.Name=="normalized"){if(Mathf.Max((float)a["span"],(float)b["span"])>.003f)Assert.That((float)b[p.Name],Is.EqualTo((float)p.Value).Within(.00001f),label+"/normalized");continue;}if(scroll&&p.Name=="span"){Assert.That(Mathf.Abs((float)p.Value-(float)b[p.Name]),Is.LessThanOrEqualTo(.003f),label+"/span");continue;}CompareToken(p.Value,b[p.Name],label+"/"+p.Name);}return;
            }
            if(a is JArray array)
            {
                Assert.That(b.Count(),Is.EqualTo(array.Count),label);bool nodes=array.Count>0&&array.All(value=>value is JObject&&value["instancePath"]!=null&&value["root"]!=null&&value["parent"]!=null);if(nodes){var oldIndex=array.ToDictionary(value=>(string)value["instancePath"]);var index=b.ToDictionary(value=>(string)value["instancePath"]);Assert.That(index.Keys,Is.EquivalentTo(oldIndex.Keys),label+"/uniqueActualInstancePaths");for(int i=0;i<array.Count;i++)CompareNode(array[i],b[i],label+"/"+i,oldIndex,index);}else for(int i=0;i<array.Count;i++)CompareToken(array[i],b[i],label+"/"+i);return;
            }
            if(a.Type==JTokenType.Float||a.Type==JTokenType.Integer)Assert.That(b.Value<float>(),Is.EqualTo(a.Value<float>()),label);else Assert.That(JToken.DeepEquals(a,b),Is.True,label);
        }
        const string AvatarGuid="4555729892a9d08438d32554f911def3",AvatarContent="6304860437239010065",AvatarRoot="6547624197573702295",AvatarDriver="8864679225351255904";
        static bool Native126(JToken rect)=>(string)rect["identity"]["guid"]==AvatarGuid&&(string)rect["identity"]["fileID"]==AvatarContent;
        static string ParentPath(string path)=>path.Substring(0,path.LastIndexOf('/'));
        static void NativeScale(JToken rect,JToken parent,string label)
        {
            Assert.That((float)parent["size"]["y"],Is.GreaterThan(0),label+"/positiveActualParent");float ratio=(float)parent["size"]["y"]/126f;Assert.That((float)rect["scale"][0],Is.EqualTo(ratio),label+"/actualParentHeightOver126");Assert.That((float)rect["scale"][1],Is.EqualTo(ratio),label+"/uniformY");Assert.That((float)rect["scale"][2],Is.EqualTo(1f),label+"/z");
        }
        static void EqualRect(JToken a,JToken b,string label,bool native=false)
        {
            CompareToken(a["identity"],b["identity"],label+"/identity");Point(a["size"],b["size"],label+"/size");for(int i=0;i<4;i++)Point(a["corners"][i],b["corners"][i],label+"/corner"+i);foreach(string field in new[]{"pivot","rotation"})CompareToken(a[field],b[field],label+"/"+field);if(!native)CompareToken(a["scale"],b["scale"],label+"/scale");
        }
        static void NativeNode(JToken a,JToken b,string label)
        {
            Assert.That(Native126(a["root"])&&Native126(b["root"]),Is.True,label+"/onlyBoundHeroAvatar126");var proof=b["nativeHeightScale"];Assert.That(proof,Is.Not.Null,label+"/actualRuntimeOwnerProof");Assert.That((string)proof["controller"]["guid"],Is.EqualTo(AvatarGuid));Assert.That((string)proof["controller"]["fileID"],Is.EqualTo(AvatarDriver));Assert.That((string)b["parent"]["identity"]["guid"],Is.EqualTo(AvatarGuid));Assert.That((string)b["parent"]["identity"]["fileID"],Is.EqualTo(AvatarRoot));Assert.That((float)proof["authoredHeight"],Is.EqualTo(126f));Assert.That((bool)proof["enabled"],Is.True);Assert.That((bool)proof["persistent"],Is.False);Assert.That((string)proof["contentPath"],Is.EqualTo((string)b["instancePath"]));Assert.That((string)proof["parentPath"],Is.EqualTo(ParentPath((string)b["instancePath"])));Assert.That((int)proof["fieldContentRuntimeID"],Is.EqualTo((int)proof["contentRuntimeID"]));Assert.That((int)proof["contentParentRuntimeID"],Is.EqualTo((int)proof["parentRuntimeID"]));CompareToken(proof["actualParent"],b["parent"],label+"/actualParentProof");
            NativeScale(a["root"],a["parent"],label+"/before");NativeScale(b["root"],b["parent"],label+"/after");var parts=label.Split('/');Assert.That(parts.Length>2&&int.TryParse(parts[2],out _),Is.True,label+"/viewportContext");float units=int.Parse(parts[2])/1080f;Assert.That((float)proof["canvasScale"],Is.EqualTo(units));Vector2 Extent(JToken rect)=>new Vector2((float)rect["size"]["x"]*(float)rect["scale"][0],(float)rect["size"]["y"]*(float)rect["scale"][1])*units;Assert.That(Vector2.Distance(Extent(a["root"]),Extent(b["root"])),Is.LessThanOrEqualTo(.003f),label+"/nativeScaledExtentPixels");EqualRect(a["root"],b["root"],label+"/root",true);
        }
        static void CompareNode(JToken a,JToken b,string label,Dictionary<string,JToken> oldIndex,Dictionary<string,JToken> index)
        {
            var expected=((JObject)a).Properties().Select(property=>property.Name).Where(name=>name!="nativeHeightScale").ToArray();Assert.That(((JObject)b).Properties().Select(property=>property.Name).Where(name=>name!="nativeHeightScale"),Is.EquivalentTo(expected),label+"/fields");foreach(string field in expected.Where(name=>name!="root"&&name!="parent"))CompareToken(a[field],b[field],label+"/"+field);
            if(Native126(a["root"]))NativeNode(a,b,label);else{Assert.That(b["nativeHeightScale"],Is.Null,label+"/noUnrelatedOwnerExemption");EqualRect(a["root"],b["root"],label+"/root");}
            if(Native126(a["parent"]))
            {
                string path=ParentPath((string)a["instancePath"]);Assert.That(oldIndex!=null&&index!=null&&oldIndex.ContainsKey(path)&&index.ContainsKey(path),Is.True,label+"/actualParentUniqueInstancePath");var old=oldIndex[path];var current=index[path];Assert.That(JToken.DeepEquals(old["root"],a["parent"]),Is.True,label+"/oldActualParentLink");Assert.That(JToken.DeepEquals(current["root"],b["parent"]),Is.True,label+"/actualParentLink");NativeNode(old,current,label+"/parentOwner");EqualRect(a["parent"],b["parent"],label+"/parent",true);
            }
            else EqualRect(a["parent"],b["parent"],label+"/parent");
        }
        [Test]
        public void HeroAvatarScaleRequiresItsExactActualParentRatio()
        {
            var parent=new JObject{["size"]=new JObject{["y"]=126f*2}};var rect=new JObject{["scale"]=new JArray(2f,2f,1f)};NativeScale(rect,parent,"valid");rect["scale"]=new JArray(2.00000024f,2.00000024f,1f);Assert.Throws<AssertionException>(()=>NativeScale(rect,parent,"unrelatedOneUlp"));rect["scale"]=new JArray(2f,1.99999988f,1f);Assert.Throws<AssertionException>(()=>NativeScale(rect,parent,"nonuniform"));rect["scale"]=new JArray(2f,2f,1.00000012f);Assert.Throws<AssertionException>(()=>NativeScale(rect,parent,"wrongZ"));rect["scale"]=new JArray(2f,2f,1f);parent["size"]["y"]=251.99998f;Assert.Throws<AssertionException>(()=>NativeScale(rect,parent,"wrongParentHeight"));
            var native=new JObject{["identity"]=new JObject{["guid"]=AvatarGuid,["fileID"]=AvatarContent}};Assert.That(Native126(native),Is.True);native["identity"]["fileID"]=AvatarRoot;Assert.That(Native126(native),Is.False);native["identity"]["fileID"]=AvatarContent;native["identity"]["guid"]="71327706d39b11d429430a2fbaec4aba";Assert.That(Native126(native),Is.False);
        }
        static void Point(JToken a,JToken b,string label)=>Assert.That(Vector2.Distance(new Vector2((float)a["x"],(float)a["y"]),new Vector2((float)b["x"],(float)b["y"])),Is.LessThanOrEqualTo(.003f),label);
        static JObject ReadScope(string folder){Assert.That(Path.IsPathRooted(folder),Is.True);string file=Path.Combine(folder,"Scope.json");Assert.That(Hash(file),Is.EqualTo("280fb19f0d6cb4894131ea17a58ece5d9e1bf3a7c66ae73fd0f1280b25fc1cd1"));var scope=JObject.Parse(File.ReadAllText(file));Assert.That(scope["targets"].Count(),Is.EqualTo(64));Assert.That(scope["boundaries"].Count(),Is.EqualTo(38));return scope;}
        static void AddContext(JObject node,Vector2Int size,string state,JToken role){node["width"]=size.x;node["height"]=size.y;node["state"]=state;node["sourceID"]=(string)role["id"];node["group"]=(string)role["group"];}

        sealed class Fixture:IDisposable
        {
            internal readonly GameObject Root;internal readonly BindingMap Map,Ui;internal readonly TowerPageDto Data;internal readonly TowerSquadsDto Saved;readonly ArenaTower view;readonly ArenaTowerBinder binder;readonly ArenaDraftArt art;readonly ILocaleService locale;readonly BindingScope life=new BindingScope(CancellationToken.None);readonly WindowCoordinator windows;readonly TowerHeroDto[] heroes;readonly BindingMap[] headers;readonly int stagesBefore;int listings,historyReads,inventoryReads,squadReads,selects,saves,adds,battles,menus,walletRefresh;
            internal int WalletEpoch;
            internal Fixture(Transform parent,JObject metadata)
            {
                string metadataSource=Asset((string)metadata["source"]);Assert.That(Hash(metadataSource),Is.EqualTo((string)metadata["sourceSHA256"]));string raw=File.ReadAllText(metadataSource);art=ScriptableObject.CreateInstance<ArenaDraftArt>();art.Heroes=metadata["heroes"].Select(row=>
                {
                    string block=Regex.Match(raw,@"(?ms)^  - Id: "+(string)row["Id"]+@"\r?\n.*?(?=^  - Id:|^  ScoreDigits:|\z)").Value.Replace("\r\n","\n");Assert.That(HashBytes(Encoding.UTF8.GetBytes(block)),Is.EqualTo((string)row["sourceBlockSHA256"]));return new ArenaDraftArt.Hero{Id=(string)row["Id"],Name=(string)row["Name"],Element=(string)row["Element"],Class=(string)row["Class"],Level=(int)row["Level"],Stars=(int)row["Stars"],Awakenings=(int)row["Awakenings"],BaseStars=(int)row["BaseStars"],Attack=(int)row["Attack"],Defense=(int)row["Defense"],Health=(int)row["Health"],Speed=(int)row["Speed"],FilterEffects=row["FilterEffects"].ToObject<string[]>(),Face=Sprite(row["Face"]),Card=Sprite(row["Card"]),ElementIcon=Sprite(row["ElementIcon"]),ClassIcon=Sprite(row["ClassIcon"])};
                }).ToArray();Assert.That(art.Heroes.Length,Is.EqualTo(3));stagesBefore=ActiveStages();Root=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Page),parent);Map=Root.GetComponent<BindingMap>();Ui=Map.Require<GameObject>("overlay").GetComponent<BindingMap>();MapSource(AssetDatabase.LoadAssetAtPath<GameObject>(Page),Root);foreach(var b in Root.GetComponentsInChildren<Behaviour>(true))if(b is AudioSource||b is Animator||b is Animation||b is RawImage)b.enabled=false;foreach(var p in Root.GetComponentsInChildren<ParticleSystem>(true)){p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);var main=p.main;main.playOnAwake=false;}
                view=new ArenaTower();typeof(UIBaseView).GetMethod("Attach",I).Invoke(view,new object[]{Root});locale=(ILocaleService)Activator.CreateInstance(typeof(ThumbnailRefCapture).GetNestedType("Labels",BindingFlags.NonPublic),true);windows=new WindowCoordinator(life.Token);
                heroes=art.Heroes.Select((hero,i)=>new TowerHeroDto{instanceId="TailHero"+i,heroId=hero.Id,displayName=hero.Name,level=new[]{30,50,60}[i],stars=new[]{3,5,6}[i],awakenings=i==2?1:0,combatPower=1500+i*1234,slot=i,activeSets=Array.Empty<string>()}).ToArray();Data=new TowerPageDto{highestCleared=2,currentStage=3,playerRank=7,opponentRank=70,playerName="TowerTail",rankId="master",flags=5,conquestPoints=987,gold=1234,crystals=56,winStreak=2,stages=Enumerable.Range(1,5).Select(n=>new TowerStageDto{stage=n,level=n*10,reward=10+n,heroIds=art.Heroes.Select(hero=>hero.Id).ToArray(),heroStars=new[]{3,5,6},heroAwakenings=new[]{0,0,1},cleared=n<3,unlocked=n<=3}).ToArray()};
                Saved=new TowerSquadsDto{selectedSquad=1,squads=Enumerable.Range(1,10).Select(n=>new TowerSquadDto{number=n,name="",heroInstanceIds=n==2||n==10?new[]{heroes[0].instanceId,heroes[1].instanceId,heroes[2].instanceId,""}:new[]{"","","",""}}).ToArray()};
                binder=new ArenaTowerBinder(view,locale,windows,_=>{listings++;return Task.FromResult(Data);},(stage,_)=>{historyReads++;return Task.FromResult(new TowerTeamDto{stage=stage,heroes=heroes.Take(2).ToArray(),defenderHeroIds=art.Heroes.Select(hero=>hero.Id).ToArray()});},_=>{inventoryReads++;return Task.FromResult(heroes);},(stage,ids,_)=>{battles++;throw new InvalidOperationException("No challenge/economic callback.");},id=>art.Heroes.Single(hero=>hero.Id==id).Face,Menu,Menu,Menu,_=>Assert.Fail("Unexpected Tower request failure."),id=>art.Heroes.Single(hero=>hero.Id==id).Name,art,_=>{squadReads++;return Task.FromResult(Saved);},(row,_)=>{saves++;throw new InvalidOperationException("No squad mutation expected.");},(number,_)=>{selects++;Saved.selectedSquad=number;return Task.CompletedTask;},_=>{adds++;throw new InvalidOperationException("No addSquad callback.");},_=>{menus++;throw new InvalidOperationException("No header navigation callback.");});
                headers=Root.GetComponentsInChildren<BindingMap>(true).Where(map=>AccountHeader.TryGetPage(map,out var page)&&(page==AccountHeaderPage.Tower||page==AccountHeaderPage.TowerFormation)).ToArray();Assert.That(headers.Length,Is.EqualTo(2));foreach(var header in headers){AccountHeader.TryGetPage(header,out var page);AccountHeader.ShowPage(header,page);}binder.RefreshAccountWallet=_=>{walletRefresh++;PaintWallet();};binder.FadePanel=WindowFade.ForPanels(life.Token);PaintWallet();Silence();
            }
            Task Menu(){menus++;throw new InvalidOperationException("No external navigation callback.");}
            internal Task Open()=>windows.ShowPageAsync(binder.OpenAsync);
            internal void OpenFormation(){Map.Require<GameButton>("challenge").onClick.Invoke();Silence();}
            internal void CloseFormation()=>Ui.Require<GameButton>("back").onClick.Invoke();
            internal GameObject[] LiveRoster=>Ui.Require<ScrollRect>("list").content.Cast<Transform>().Where(t=>t.gameObject.activeSelf).Select(t=>t.gameObject).ToArray();
            internal IEnumerator FormationReady(int count)
            {
                yield return Visible(Ui.gameObject);float until=Time.realtimeSinceStartup+5;while(Time.realtimeSinceStartup<until&&(Ui.Require<ScrollRect>("squads").content.Cast<Transform>().Count(t=>t.gameObject.activeSelf)!=10||LiveRoster.Length!=count))yield return null;yield return Settle();Assert.That(Ui.Require<GameObject>("scene").activeInHierarchy,Is.True);Assert.That(Ui.Require<ScrollRect>("squads").content.Cast<Transform>().Count(t=>t.gameObject.activeSelf),Is.EqualTo(10));Assert.That(LiveRoster.Length,Is.EqualTo(count));Assert.That(Ui.Require<GameText>("playerName").text,Is.EqualTo(Data.playerName));Silence();
            }
            internal void ChooseSquad(int number){var list=Ui.Require<ScrollRect>("squads");var name=string.Format(locale.Resolve("tower.default_squad"),number);var row=list.content.Cast<Transform>().Where(t=>t.gameObject.activeSelf).Select(t=>t.GetComponent<BindingMap>()).Single(map=>map.Require<GameText>("name").text==name);row.Require<GameButton>("choose").onClick.Invoke();}
            internal void OpenHistory(){var row=Map.Require<ScrollRect>("list").content.Cast<Transform>().Where(t=>t.gameObject.activeSelf).Select(t=>t.GetComponent<BindingMap>()).Single(map=>map.Require<GameText>("label").text==string.Format(locale.Resolve("tower.stage"),1));Assert.That(row.Require<GameButton>("inspect").interactable,Is.True);row.Require<GameButton>("inspect").onClick.Invoke();}
            internal void PaintWallet(){foreach(var header in headers){AccountHeader.Amount(header,"flags",Data.flags,5);AccountHeader.Amount(header,"conquest",WalletEpoch==0?987:1234567);AccountHeader.Amount(header,"gold",WalletEpoch==0?1234:987654321);AccountHeader.Amount(header,"crystals",WalletEpoch==0?56:89012);}}
            internal JObject Calls()=>new JObject{["listings"]=listings,["historyReads"]=historyReads,["inventoryReads"]=inventoryReads,["squadReads"]=squadReads,["inMemorySelections"]=selects,["squadWrites"]=saves,["addedSquads"]=adds,["battles"]=battles,["menus"]=menus,["walletRefreshProjection"]=walletRefresh,["networkRequests"]=0,["newModelStages"]=ActiveStages()-stagesBefore};
            internal void AssertNoEconomicOrMedia(){Assert.That(saves+adds+battles+menus,Is.Zero);Assert.That(ActiveStages(),Is.EqualTo(stagesBefore));Assert.That(art.Heroes.All(hero=>!hero.ModelSkeleton&&!hero.ModelAtlas&&!hero.ModelPage&&!hero.PortraitSkeleton&&!hero.PortraitAtlas&&!hero.PortraitPage),Is.True);}
            internal JArray HeaderGeometry(AnchorRenderScope render)=>new JArray(headers.Select(header=>new JObject{["name"]=header.name,["nodes"]=new JArray(header.GetComponentsInChildren<RectTransform>(true).Select(rect=>Node(render,rect,header.transform)))}));
            internal JArray StageGeometry(AnchorRenderScope render)
            {
                var list=Map.Require<ScrollRect>("list");var source=Map.Require<GameObject>("row");return new JArray(list.content.Cast<Transform>().Where(t=>t.gameObject.activeSelf).Select(t=>{MapSource(source,t.gameObject);var map=t.GetComponent<BindingMap>();var avatars=new JArray();for(int i=0;i<3;i++){var face=map.Require<Image>("portrait"+i);var avatar=face.GetComponentInParent<BindingMap>(true);avatars.Add(new JObject{["slot"]=i,["nodes"]=new JArray(avatar.GetComponentsInChildren<RectTransform>(true).Select(rect=>Node(render,rect,t))),["configuredStars"]=new[]{3,5,6}[i],["configuredAwakenings"]=i==2?1:0,["sourceStarRailActive"]=avatar.Require<GameObject>("stars").activeSelf});}return new JObject{["stageLabel"]=map.Require<GameText>("label").text,["root"]=Node(render,(RectTransform)t,Root.transform),["avatars"]=avatars};}));
            }
            internal JArray SquadGeometry(AnchorRenderScope render){var list=Ui.Require<ScrollRect>("squads");var source=Ui.Require<GameObject>("squadRow");return new JArray(list.content.Cast<Transform>().Where(t=>t.gameObject.activeSelf).Select(t=>{MapSource(source,t.gameObject);return new JObject{["name"]=t.GetComponent<BindingMap>().Require<GameText>("name").text,["nodes"]=new JArray(t.GetComponentsInChildren<RectTransform>(true).Select(rect=>Node(render,rect,Root.transform)))};}));}
            internal JArray RosterGeometry(AnchorRenderScope render){var source=Ui.Require<GameObject>("row");return new JArray(LiveRoster.Select(row=>{MapSource(source,row);return new JObject{["nodes"]=new JArray(row.GetComponentsInChildren<RectTransform>(true).Select(rect=>Node(render,rect,Root.transform)))};}));}
            internal JArray PrototypeGeometry(AnchorRenderScope render)=>new JArray(new[]{Map.Require<GameObject>("row"),Ui.Require<GameObject>("squadRow"),Ui.Require<GameObject>("row")}.Select(row=>new JObject{["name"]=row.name,["activeSelf"]=row.activeSelf,["root"]=Node(render,(RectTransform)row.transform,Root.transform)}));
            internal JArray ScrollGeometry(AnchorRenderScope render)=>new JArray(new[]{Map.Require<ScrollRect>("list"),Ui.Require<ScrollRect>("squads"),Ui.Require<ScrollRect>("list")}.Select(scroll=>new JObject{["root"]=Node(render,(RectTransform)scroll.transform,Root.transform),["viewport"]=Rect(render,scroll.viewport),["content"]=Rect(render,scroll.content),["span"]=Mathf.Max(0,scroll.content.rect.height-scroll.viewport.rect.height),["normalized"]=scroll.verticalNormalizedPosition}));
            internal JArray RosterRules(AnchorRenderScope render){var directory=Ui.Require<ScrollRect>("list").transform.parent;var fitters=directory.GetComponentsInChildren<AspectRatioFitter>(true).Where(fitter=>fitter.transform.parent&&fitter.transform.parent.parent==directory).ToArray();Assert.That(fitters.Length,Is.EqualTo(2));return new JArray(fitters.Select(fitter=>new JObject{["nativeAspectMode"]=(int)fitter.aspectMode,["nativeAspectRatio"]=fitter.aspectRatio,["nodes"]=new JArray(fitter.transform.parent.GetComponentsInChildren<RectTransform>(true).Select(rect=>Node(render,rect,Root.transform)))}));}
            void Silence(){foreach(var button in Root.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;}
            public void Dispose(){windows.Dispose();life.Dispose();if(Root)Object.DestroyImmediate(Root);if(art)Object.DestroyImmediate(art);}
            static Sprite Sprite(JToken value){var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath((string)value["guid"]));Assert.That(sprite,Is.Not.Null);Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite,out string guid,out long id),Is.True);Assert.That(guid,Is.EqualTo((string)value["guid"]));Assert.That(id.ToString(),Is.EqualTo((string)value["fileID"]));return sprite;}
            static int ActiveStages(){var type=typeof(ArenaTower).Assembly.GetType("AstralOath.Client.Arena.ArenaDraftPortrait",true);return ((HashSet<int>)type.GetField("ActiveStages",S).GetValue(null)).Count;}
        }
        static JObject Node(AnchorRenderScope render,RectTransform rect,Transform root)
        {
            var value=new JObject{["identity"]=Identity(rect),["instancePath"]=PathOf(rect,root),["activeSelf"]=rect.gameObject.activeSelf,["active"]=rect.gameObject.activeInHierarchy,["root"]=Rect(render,rect),["parent"]=Rect(render,(RectTransform)rect.parent),["style"]=Style(rect)};if(!Native126(value["root"]))return value;var parent=(RectTransform)rect.parent;var owner=parent.GetComponent<AuthoredHeightLayout>();Assert.That(parent.GetComponents<AuthoredHeightLayout>().Length,Is.EqualTo(1));Assert.That(owner,Is.Not.Null);var content=(RectTransform)typeof(AuthoredHeightLayout).GetField("content",I).GetValue(owner);Assert.That(content,Is.SameAs(rect));Assert.That(owner.AuthoredHeight,Is.EqualTo(126f));Assert.That((string)Identity(owner)["guid"],Is.EqualTo(AvatarGuid));Assert.That((string)Identity(owner)["fileID"],Is.EqualTo(AvatarDriver));Assert.That((string)Identity(parent)["fileID"],Is.EqualTo(AvatarRoot));value["nativeHeightScale"]=new JObject{["controller"]=Identity(owner),["authoredHeight"]=owner.AuthoredHeight,["enabled"]=owner.enabled,["persistent"]=EditorUtility.IsPersistent(owner),["contentPath"]=PathOf(content,root),["parentPath"]=PathOf(parent,root),["contentRuntimeID"]=rect.GetInstanceID(),["parentRuntimeID"]=parent.GetInstanceID(),["contentParentRuntimeID"]=rect.parent.GetInstanceID(),["fieldContentRuntimeID"]=content.GetInstanceID(),["actualParent"]=Rect(render,parent),["canvasScale"]=render.Canvas.scaleFactor};return value;
        }
        static JObject Style(RectTransform rect){var value=(JObject)typeof(ArtifactDetailProbe).GetMethod("Style",S).Invoke(null,new object[]{rect});if(rect.TryGetComponent<GameText>(out var text))value["text"]=text.text;if(rect.TryGetComponent<Selectable>(out var button)){value["interactable"]=button.interactable;value["transition"]=(int)button.transition;}return value;}
        static void MapSource(GameObject source,GameObject actual)=>Up.GetMethod("MapSource",S).Invoke(null,new object[]{source,actual});
        static JObject Identity(Object value)=>(JObject)Up.GetMethod("Identity",S).Invoke(null,new object[]{value});
        static JObject Raw(Object value)=>(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{value});
        static JObject Rect(AnchorRenderScope render,RectTransform rect)=>(JObject)Up.GetMethod("Rect",S).Invoke(null,new object[]{render,rect});
        static string PathOf(Transform node,Transform root)=>node==root?"":PathOf(node.parent,root)+"/"+node.name+"["+node.GetSiblingIndex()+"]";
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static IEnumerator Await(Task task){while(!task.IsCompleted)yield return null;task.GetAwaiter().GetResult();}
        static IEnumerator Visible(GameObject root){float until=Time.realtimeSinceStartup+5;while(Time.realtimeSinceStartup<until){var group=root.GetComponent<CanvasGroup>();if(root.activeInHierarchy&&(!group||group.alpha>=.99999f)&&Vector3.Distance(root.transform.localScale,Vector3.one)<.00001f)yield break;yield return null;}Assert.Fail("Actual Tower panel did not finish opening: "+root.name);}
        static IEnumerator Hidden(GameObject root){float until=Time.realtimeSinceStartup+5;while(root.activeSelf&&Time.realtimeSinceStartup<until)yield return null;Assert.That(root.activeSelf,Is.False);}
        static string Asset(string path)=>Path.Combine(Application.dataPath,"..",path);
        static string Hash(string path){using var stream=File.OpenRead(path);using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
        static string HashBytes(byte[] bytes){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
        static void Save(string file,JObject value)=>File.WriteAllText(file,value.ToString(Newtonsoft.Json.Formatting.None));
    }
}
#endif
