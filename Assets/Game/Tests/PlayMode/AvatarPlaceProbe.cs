#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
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
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class AvatarPlaceProbe
    {
        const string Avatar="Assets/Game/Common/Res/Prefab/PlayerAvatar.prefab",Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Card="Assets/Game/Modules/Home/Res/Prefab/ArtifactInventoryCard.prefab",Draft="Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab",DirectoryPage="Assets/Game/Modules/Arena/Res/Prefab/ArenaDirectory.prefab";
        const string ScopeSha="d4372e03152a05225c8d60e68a16364e6d1be8f62e05c255b6a3e1fa6f64bc37",GrowthSha="836dd82b70c8c6808e81c97f336b820c0b37a1869bc261a4b11aa2b985b960ca",AvatarGuid="71327706d39b11d429430a2fbaec4aba",AvatarRoot="8463755015317989630";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Type Up=typeof(ArtifactUpProbe),Tail=typeof(TowerTailProbe);
        static bool After=>Environment.GetEnvironmentVariable("ASTRAL_AVATAR_PLACE_PHASE")=="After";
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_AVATAR_PLACE_QA");
        static JObject Scope(){Assert.That(Path.IsPathRooted(Folder),Is.True);Assert.That(Hash(Path.Combine(Folder,"Scope.json")),Is.EqualTo(ScopeSha));return Read(Path.Combine(Folder,"Scope.json"));}
        [Test]
        public void TenAvatarPlacementsUseDeclaredStandardAxes()
        {
            var scope=Scope();Assert.That(scope["targets"].Count(),Is.EqualTo(10));foreach(var role in scope["targets"]){var rect=Source(role);bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;Assert.That(Axis(rect.anchorMin.x,rect.anchorMax.x)&&Axis(rect.anchorMin.y,rect.anchorMax.y),Is.True,(string)role["nodePath"]);}
        }
        [UnityTest,Timeout(300000)]
        public IEnumerator MeasureTenAvatarPlacementsThroughActualOwnerParents()
        {
            var scope=Scope();Pin(scope);string file=Path.Combine(Folder,After?"After":"Before","Geometry.json");Assert.That(File.Exists(file),Is.False,"Preserve all original/partial captures.");Directory.CreateDirectory(Path.GetDirectoryName(file));Assert.That(Hash(Path.Combine(Folder,"Growth.json")),Is.EqualTo(GrowthSha));var growthData=Read(Path.Combine(Folder,"Growth.json"));
            var frames=new JArray();var rows=new JArray();var result=new JObject{["complete"]=false,["frames"]=frames,["rows"]=rows,["scopeSHA256"]=ScopeSha,["growthSHA256"]=GrowthSha,["avatarSHA256"]=Hash(Avatar),["hostHashes"]=JObject.FromObject(scope["currentAssets"].Children<JProperty>().ToDictionary(p=>p.Name,p=>Hash(p.Name))),["method"]="Ten exact foreignPlayerAvatar consumer roots from sourceGUID+fullhierarchy+actualBindingMap. Actual DirectoryBinder six181-height row factories/sourcezero-height separately; frozenDraftNative low-memory actualBinder phases; existing ArtifactUp/CardNarrow actualbag/picker/wearer toggle; existingHeroInventory Binder PaintGrowth/ChangeFood and PaintGrowthBag/FitGrowthGrids with readonlylocalstate. Entire root/actualparent/allAvatar innerRect/style/native126field pointers recorded. No fullHomeHeroArt object/illustration/model/audio/forcedmesh/PNG/externalnetwork/economics.",["scope"]="Only10 outerplacements; adoptedAvatar internals/AHL126/style/ArtifactCard25 are boundaries. Sourceprototype contexts are explicit authoring observations, never naturalvisible rows; sourceparent0 is retained unresolved, never inferred from1920."};Save(file,result);
            var narrowType=typeof(ArtifactCardProbe).GetNestedType("NarrowAssets",BindingFlags.NonPublic);var data=Activator.CreateInstance(narrowType,I,null,new object[]{Environment.GetEnvironmentVariable("ASTRAL_AVATAR_PLACE_DATA")},null);
            try
            {
                var heroes=(HomeHeroArt)Field(data,"Heroes");var art=(ArtifactArtCatalog)Field(data,"Artifacts");var originalHero=heroes.heroes.Single();var presetField=typeof(HomeHeroArt.Hero).GetField("growth");presetField.SetValue(originalHero,growthData["growth"].ToObject(presetField.FieldType));Assert.That(typeof(HomeHeroArt.Hero).GetField("skeleton"),Is.Null);Assert.That(typeof(HomeHeroArt.Hero).GetField("illustration"),Is.Null);
                foreach(var ratio in scope["ratios"])
                {
                    var size=new Vector2Int((int)ratio[0],(int)ratio[1]);using var render=new AnchorRenderScope(size);render.Camera.enabled=false;if(!EventSystem.current){var events=new GameObject("AvatarPlaceEvents",typeof(EventSystem));events.transform.SetParent(render.Root.transform,false);}((IDictionary)Up.GetField("Sources",S).GetValue(null)).Clear();
                    // NativeDirectory source row has zeroheight; live clones inherit native181.
                    using(var life=new BindingScope(CancellationToken.None))using(var windows=new WindowCoordinator(life.Token))using(var replies=(HttpMessageHandler)Activator.CreateInstance(typeof(AvatarPlaceProbe).Assembly.GetType("AstralOath.Client.Tests.DirectoryProbe",true).GetNestedType("Replies",BindingFlags.NonPublic),true))using(var api=new ArenaApi(new Uri("http://avatar-place.invalid/"),life.Token,new GameAccountSession("directory-fixture","Fixture","Fixture","c1001"),replies))
                    {
                        var assets=(IAssetService)Activator.CreateInstance(typeof(AvatarPlaceProbe).Assembly.GetType("AstralOath.Client.Tests.DirectoryProbe",true).GetNestedType("Assets",BindingFlags.NonPublic),true);var registry=new UIViewRegistry();registry.Register<ArenaDirectory>();registry.Register<ArenaCreateRoom>();var a=registry.CreateAsync<ArenaDirectory>(assets,render.Root.transform,life);var b=registry.CreateAsync<ArenaCreateRoom>(assets,render.Root.transform,life);var labels=ArenaLabels.LoadAsync(assets,life,"zh-Hans","ja");yield return Wait(a);yield return Wait(b);yield return Wait(labels);var view=a.Result;var create=b.Result;MapSource(Load(DirectoryPage),view.Root);Silent(view.Root);Silent(create.Root);var role=scope["targets"].Single(x=>(string)x["asset"]==DirectoryPage);var sourceRow=Load(DirectoryPage).GetComponent<BindingMap>().Require<GameObject>("row");var avatar=view.Row.GetComponent<BindingMap>().Require<BindingMap>("avatar");AssertSource(avatar,role);Record("Directory","AuthoredTemplate",view.Root,new[]{(role,avatar)});
                        var binder=new ArenaDirectoryBinder(view,create,labels.Result,api,windows,(_,__)=>throw new InvalidOperationException("Avatar placement cannot enterRoom."),()=>Task.CompletedTask,"Fixture");yield return Wait(windows.ShowPageAsync(binder.OpenAsync));yield return Visible(view.Root);yield return Settle();
                        foreach(string state in new[]{"RowsTop","RowsBottom","Refresh"})
                        {
                            if(state=="RowsBottom")view.List.verticalNormalizedPosition=0;if(state=="Refresh"){view.Refresh.onClick.Invoke();yield return Settle();}yield return Settle();var clones=view.List.content.Cast<Transform>().Where(child=>child.gameObject.activeInHierarchy).ToArray();Assert.That(clones.Length,Is.EqualTo(6));var samples=new List<(JToken,BindingMap)>();foreach(var clone in clones){MapSource(sourceRow,clone.gameObject);Assert.That(((RectTransform)clone).rect.height,Is.EqualTo(181).Within(.003f));var face=clone.GetComponent<BindingMap>().Require<BindingMap>("avatar");samples.Add((role,face));}Record("Directory",state,view.Root,samples);Assert.That((int)Field(replies,"Forbidden"),Is.Zero);
                        }
                    }
                    var draftType=typeof(DraftNativeProbe).GetNestedType("Fixture",BindingFlags.NonPublic);var draft=Activator.CreateInstance(draftType,I,null,new object[]{render.Root.transform,Read(Environment.GetEnvironmentVariable("ASTRAL_AVATAR_PLACE_DRAFT"))},null);
                    try
                    {
                        var root=(GameObject)Field(draft,"Root");var map=(BindingMap)Field(draft,"Map");var roles=scope["targets"].Where(x=>(string)x["asset"]==Draft).ToArray();var samples=new[]{(roles.Single(x=>((string)x["nodePath"]).EndsWith("LocalProfile",StringComparison.Ordinal)),map.Require<BindingMap>("hostAvatar")),(roles.Single(x=>((string)x["nodePath"]).EndsWith("RemoteProfile",StringComparison.Ordinal)),map.Require<BindingMap>("guestAvatar"))};foreach(var sample in samples)AssertSource(sample.Item2,sample.Item1);Record("Draft","Authored",root,samples);yield return Wait((Task)Call(draft,"Open"));yield return Settle();Record("Draft","Preban",root,samples);Call(draft,"Adopt","pick","host",1,0);yield return Settle();Record("Draft","Pick",root,samples);Call(draft,"FinishReveal");Call(draft,"Adopt","formation","both",5,5);yield return Settle();Record("Draft","Formation",root,samples);Call(draft,"AssertNoRenderingOrWrites");
                    }
                    finally{((IDisposable)draft).Dispose();}
                    var ft=Up.GetNestedType("Fixture",BindingFlags.NonPublic);var fixture=Activator.CreateInstance(ft,true);
                    try
                    {
                        yield return Wait((Task)Call(fixture,"OpenWithArt",render.Root.transform,heroes,art));yield return Settle();var root=(GameObject)Property(fixture,"Root");var map=root.GetComponent<BindingMap>();var owner=Field(fixture,"artifacts");var binder=(HeroInventoryBinder)Field(fixture,"binder");var snapshot=(ArtifactInventorySnapshot)Field(owner,"snapshot");var target=snapshot.artifacts.Single(x=>x.instanceId=="Target");string worn=target.heroInstanceId;var bagRole=scope["targets"].Single(x=>(string)x["asset"]==Hero&&((string)x["nodePath"]).Contains("ArtifactBaBrowse"));var pickerRole=scope["targets"].Single(x=>(string)x["asset"]==Hero&&((string)x["nodePath"]).Contains("HeroArtifactEqui"));var sourceRole=scope["targets"].Single(x=>(string)x["asset"]==Card);var prototype=map.Require<GameObject>("artifactCard");var picker=(BindingMap)Field(owner,"heroPage");var pickerPrototype=picker.Require<GameObject>("row");Record("Artifact","SavedBagAndPickerPrototypes",root,new[]{(bagRole,prototype.GetComponent<BindingMap>().Require<BindingMap>("artifactCardWearer")),(pickerRole,pickerPrototype.GetComponent<BindingMap>().Require<BindingMap>("artifactCardWearer"))});
                        int wearIndex=0;foreach(bool on in new[]{false,true,false})
                        {
                            target.heroInstanceId=on?worn:null;Call(owner,"Refresh",false);yield return Settle();Call(fixture,"FocusTarget");yield return Settle();var card=(RectTransform)Call(fixture,"TargetCard");MapSource(prototype,card.gameObject);var face=card.GetComponent<BindingMap>().Require<BindingMap>("artifactCardWearer");Assert.That(face.gameObject.activeSelf,Is.EqualTo(on));Record("Artifact",on?"BagWearerOn":wearIndex++==0?"BagWearerOff":"BagWearerCleared",root,new[]{(bagRole,face)});
                        }
                        var source=Object.Instantiate(Load(Card),render.Root.transform,false);
                        try
                        {
                            MapSource(Load(Card),source);var ct=typeof(ArtifactInventoryCard).Assembly.GetType("AstralOath.Client.Home.ArtifactInventoryCardBinder",true);var card=Activator.CreateInstance(ct,I,null,new object[]{source},null);foreach(bool on in new[]{false,true}){Call(card,"Display",target,art.Find(target.templateId),null,"+0",false,on?global::AstralOath.Editor.TestCharacterArt.Thumb(originalHero.id):null);yield return Settle();Record("Artifact",on?"SourceWearerOn":"SourceWearerOff",source,new[]{(sourceRole,source.GetComponent<BindingMap>().Require<BindingMap>("artifactCardWearer"))});}
                        }
                        finally{Object.DestroyImmediate(source);}
                        var pickerWorn=snapshot.artifacts.Single(item=>item.instanceId=="Spare0");Assert.That(art.Find(pickerWorn.templateId).template.Stars,Is.EqualTo(3));target.heroInstanceId=null;pickerWorn.heroInstanceId=worn;Call(owner,"Refresh",false);yield return SelectArtifact(owner,map.Require<ScrollRect>("artifactItems"),"Spare0");map.Require<GameButton>("artifactChange").onClick.Invoke();yield return Settle();yield return Visible(picker.Require<GameObject>("picker"));Assert.That(picker.Require<GameObject>("picker").activeInHierarchy,Is.True);var list=(ScrollRect)Field(owner,"heroList");
                        foreach(bool on in new[]{true,false})foreach(float position in new[]{1f,0f})
                        {
                            pickerWorn.heroInstanceId=on?worn:null;list.StopMovement();list.verticalNormalizedPosition=position;Call(owner,"DrawHeroRows");yield return Settle();var pool=((IEnumerable)Field(owner,"heroRows")).Cast<object>().Where(card=>((RectTransform)Property(card,"Root")).gameObject.activeInHierarchy).ToArray();Assert.That(pool.Length,Is.GreaterThan(0));var samples=new List<(JToken,BindingMap)>();foreach(var card in pool){var cr=(RectTransform)Property(card,"Root");MapSource(pickerPrototype,cr.gameObject);samples.Add((pickerRole,cr.GetComponent<BindingMap>().Require<BindingMap>("artifactCardWearer")));}if(position==0)Assert.That(samples.Any(sample=>sample.Item2.gameObject.activeInHierarchy),Is.EqualTo(on),"Legal3star actualpicker wearer must become visible/hidden throughrealDisplay.");Record("Artifact",(on?"PickerWorn":"PickerFree")+(position==1?"Top":"Bottom"),root,samples);
                        }
                        // Same already-open realHero binder, exactc1001 small metadata, no Growth API.
                        picker.Require<GameButton>("back").onClick.Invoke();yield return Hidden(picker.Require<GameObject>("picker"));yield return Settle();var growth=map.Require<BindingMap>("growth");var chosen=Enumerable.Range(0,3).Select(i=>growth.Require<BindingMap>("chosenFace"+i)).ToArray();var chosenRoles=chosen.Select(face=>scope["targets"].Single(r=>(string)r["asset"]==Hero&&root.transform.Find(((string)r["nodePath"]).Substring(((string)r["nodePath"]).IndexOf('/')+1))==face.transform)).ToArray();var growthBag=map.Require<BindingMap>("bagGrowth");var foodKeys=new[]{"icon_ma_m8011","icon_ma_m8021","icon_ma_m8031"};var icons=foodKeys.Select(key=>growthBag.Require<RectTransform>("icons").Find(NodeLabel.Path(key)).GetComponent<Image>()).ToArray();Assert.That(icons.Length,Is.EqualTo(3));var food=icons.Select((image,i)=>new HeroGrowthItem{itemId="PlacementFood"+i,name="企鹅"+(i+1),icon=foodKeys[i],category="material",subcategory="growth",action="level",rarity=i+1,value=(i+1)*500,gold=100,quantity=100}).ToArray();foreach(var item in food)Assert.That(growthBag.Require<RectTransform>("icons").Find(NodeLabel.Path(item.icon)),Is.Not.Null);
                        var state=new HeroGrowthState{instanceId="Hero",heroId="c1001",level=1,stars=3,levelCap=30,starLevelCaps=new[]{15,20,30,40,50,60},gold=10000000,levels=Enumerable.Range(1,60).Select(i=>new HeroGrowthLevel{level=i,xp=150}).ToArray(),items=food,awakeningSteps=Array.Empty<HeroGrowthAwakening>(),skills=Array.Empty<HeroGrowthSkill>(),promotion=new HeroGrowthPromotion{itemId="Unused",quantity=12,gold=1200}};Set(binder,"selected",new HeroInventoryItem{instanceId="Hero",templateId="c1001",level=1,stars=3});Set(binder,"growthState",state);Set(binder,"section","level");Activate(growth.transform,root.transform);growth.Require<GameObject>("page").SetActive(true);Call(binder,"PaintGrowth");yield return Settle();Record("Growth","ChosenEmpty",root,chosenRoles.Zip(chosen,(r,face)=>(r,face)));for(int i=0;i<3;i++)Call(binder,"ChangeFood",i,1);yield return Settle();Record("Growth","ChosenThree",root,chosenRoles.Zip(chosen,(r,face)=>(r,face)));for(int i=0;i<3;i++)growth.Require<GameButton>("remove"+i).onClick.Invoke();yield return Settle();Record("Growth","ChosenRemoved",root,chosenRoles.Zip(chosen,(r,face)=>(r,face)));growth.Require<GameObject>("page").SetActive(false);
                        var grid=growthBag.Require<GridLayoutGroup>("grid");var tile=growthBag.Require<BindingMap>("item");var penguinRole=scope["targets"].Single(r=>((string)r["nodePath"]).EndsWith("/PenguinFace",StringComparison.Ordinal));Activate(growthBag.transform,root.transform);Set(binder,"bagGrid",grid);Set(binder,"growthBagState",new HeroGrowthBagState{items=food.Concat(Enumerable.Range(3,13).Select(i=>new HeroGrowthItem{itemId="PlacementFood"+i,name="企鹅",icon=food[0].icon,category="material",subcategory="growth",action="level",rarity=1,value=500,quantity=i})).ToArray()});var tab=typeof(HeroInventoryBinder).GetField("tab",I);tab.SetValue(binder,Enum.Parse(tab.FieldType,"Materials"));Set(binder,"materialFilter","all");Call(binder,"PaintGrowthBag");Call(binder,"FitGrowthGrids");yield return Settle();Call(binder,"FitGrowthGrids");yield return Settle();var tiles=((IEnumerable)Field(binder,"itemTiles")).Cast<GameObject>().ToArray();Assert.That(tiles.Length,Is.EqualTo(16));var faces=new List<(JToken,BindingMap)>();foreach(var instance in tiles){MapSource(tile.gameObject,instance);var face=instance.GetComponent<BindingMap>().Require<RectTransform>("art").Find(NodeLabel.Path("Penguin face")).GetComponent<BindingMap>();Assert.That(face.gameObject.activeInHierarchy,Is.True);faces.Add((penguinRole,face));}Record("Growth","PenguinEightColumns",root,faces);Assert.That((int)Field(fixture,"Requests"),Is.Zero);Assert.That(typeof(HomeHeroArt.Hero).GetField("illustration"),Is.Null);
                    }
                    finally{((IDisposable)fixture).Dispose();}
                    Save(file,result);
                    void Record(string family,string state,GameObject host,IEnumerable<(JToken Role,BindingMap Map)> samples)
                    {
                        var values=samples.ToArray();Assert.That(values.Length,Is.GreaterThan(0));frames.Add(new JObject{["width"]=size.x,["height"]=size.y,["family"]=family,["state"]=state,["host"]=Rect(render,(RectTransform)host.transform),["samples"]=values.Length});int index=0;foreach(var sample in values){var face=sample.Map;var rect=(RectTransform)face.transform;AssertSource(face,sample.Role);var owner=face.GetComponent<AuthoredHeightLayout>();Assert.That(owner.AuthoredHeight,Is.EqualTo(126));var content=(RectTransform)typeof(AuthoredHeightLayout).GetField("content",I).GetValue(owner);Assert.That(content.parent,Is.SameAs(rect));float expected=rect.rect.height/126;rows.Add(new JObject{["width"]=size.x,["height"]=size.y,["family"]=family,["state"]=state,["index"]=index++,["placement"]=(string)sample.Role["asset"]+":"+(string)sample.Role["key"],["sourcePath"]=sample.Role["nodePath"].DeepClone(),["consumer"]=Node(render,rect,host.transform),["nodes"]=new JArray(face.GetComponentsInChildren<RectTransform>(true).Select(node=>Node(render,node,host.transform))),["card25Boundary"]=rect.parent.GetComponent<ArtifactCardLayout>() is ArtifactCardLayout cardOwner?new JArray(cardOwner.OwnedRects.Select(node=>Node(render,node,host.transform))):new JArray(),["actualParentPositive"]=((RectTransform)rect.parent).rect.width>0&&((RectTransform)rect.parent).rect.height>0,["native126"]=new JObject{["owner"]=Identity(owner),["content"]=Identity(content),["authoredHeight"]=owner.AuthoredHeight,["expectedScale"]=expected,["actualScale"]=new JArray(content.localScale.x,content.localScale.y,content.localScale.z),["exactRatioNow"]=content.localScale.x==expected&&content.localScale.y==expected&&content.localScale.z==1,["active"]=owner.isActiveAndEnabled,["contentRuntimeID"]=content.GetInstanceID(),["fieldRuntimeID"]=((RectTransform)typeof(AuthoredHeightLayout).GetField("content",I).GetValue(owner)).GetInstanceID(),["contentParentRuntimeID"]=content.parent.GetInstanceID(),["rootRuntimeID"]=rect.GetInstanceID()}});}
                        Save(file,result);
                    }
                }
                var placements=rows.Select(r=>(string)r["placement"]).Distinct().ToArray();Assert.That(placements.Length,Is.EqualTo(10));result["actualPlacements"]=new JArray(placements);result["complete"]=true;Pin(scope);Save(file,result);if(After){var beforeFile=Path.Combine(Folder,"Before","Geometry.json");Assert.That(Hash(beforeFile),Is.EqualTo("3ac5e55913c6ca13deab4084889dcb406206ee63001291bc2c7061672e47096f"));Compare(Read(beforeFile),Read(file));result["comparisonPassed"]=true;Save(file,result);}
            }
            finally{Save(file,result);((IDisposable)data).Dispose();}
        }
        static IEnumerator SelectArtifact(object owner,ScrollRect scroll,string wanted)
        {
            foreach(float position in new[]{1f,0f}){scroll.StopMovement();scroll.verticalNormalizedPosition=position;Call(owner,"DrawCards");yield return Settle();var matches=((IEnumerable)Field(owner,"cards")).Cast<object>().Where(card=>((ArtifactInventoryItem)Property(card,"Item"))?.instanceId==wanted&&((RectTransform)Property(card,"Root")).gameObject.activeInHierarchy).ToArray();Assert.That(matches.Length,Is.LessThanOrEqualTo(1));if(matches.Length==0)continue;var root=(RectTransform)Property(matches[0],"Root");var button=root.GetComponent<BindingMap>().Require<GameButton>("artifactCardButton");Assert.That(button.isActiveAndEnabled&&button.IsInteractable(),Is.True);button.onClick.Invoke();yield return Settle();Assert.That(((ArtifactInventoryItem)Field(owner,"selected")).instanceId,Is.EqualTo(wanted));yield break;}Assert.Fail("Actual nativeCard pool didnot materialize "+wanted);
        }
        static RectTransform Source(JToken role){var host=Load((string)role["asset"]);string path=((string)role["nodePath"]).Substring(host.name.Length+1);var rect=host.transform.Find(path) as RectTransform;Assert.That(rect,Is.Not.Null,path);var raw=Raw(rect);Assert.That((string)raw["guid"],Is.EqualTo(AvatarGuid));Assert.That((string)raw["fileID"],Is.EqualTo(AvatarRoot));return rect;}
        static void AssertSource(BindingMap map,JToken role){var source=Source(role);var origins=(IDictionary)Up.GetField("Sources",S).GetValue(null);Assert.That(origins.Contains(map.transform.GetInstanceID()),Is.True,"Actual fullpath/component/Map provenance required.");Assert.That(origins[map.transform.GetInstanceID()],Is.SameAs(source),"Exact persistent consumer from actual prototype, not common originUID alone.");var raw=Identity(map.transform);Assert.That((string)raw["guid"],Is.EqualTo(AvatarGuid));Assert.That((string)raw["fileID"],Is.EqualTo(AvatarRoot));Assert.That(map.Require<Image>("portrait").name,Is.EqualTo(source.GetComponent<BindingMap>().Require<Image>("portrait").name));}
        static void Pin(JObject scope)
        {
            Assert.That(Hash(Avatar),Is.EqualTo((string)scope["avatarSHA256"]));Assert.That(Hash(Avatar+".meta"),Is.EqualTo((string)scope["avatarMetaSHA256"]));
            if(!After){foreach(var role in scope["targets"]){Source(role);string raw=File.ReadAllText(Asset((string)role["asset"])).Replace("\r\n","\n");foreach(var pair in ((JObject)role["instancePins"]).Properties()){var doc=Regex.Match(raw,@"(?ms)^--- !u!1001 &"+pair.Name+@"\n.*?(?=^---|\z)").Value;Assert.That(HashBytes(Encoding.UTF8.GetBytes(doc)),Is.EqualTo((string)pair.Value),(string)role["nodePath"]+"/exactExistingPFI");}}return;}
            string contract=Path.Combine(Folder,"AfterContract.json");Assert.That(Hash(contract),Is.EqualTo("90899d875b997c5685cb45486317dfac32170382355b413a97455e2ee27992a2"));foreach(var asset in ((JObject)Read(contract)["unchangedPFIFieldsAfterRemovingOnlyAvatarRootFourVectors"]).Properties())
            {
                string raw=File.ReadAllText(Asset(asset.Name)).Replace("\r\n","\n");foreach(var pair in ((JObject)asset.Value).Properties())
                {
                    var doc=Regex.Match(raw,@"(?ms)^--- !u!1001 &"+pair.Name+@"\n.*?(?=^---|\z)").Value;Assert.That(doc.Length,Is.GreaterThan(0));
                    doc=Regex.Replace(doc,@"(?m)^    - target: \{fileID: 8463755015317989630, guid: 71327706d39b11d429430a2fbaec4aba, type: 3\}\n      propertyPath: m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.[xy]\n      value:[^\n]*\n      objectReference:[^\n]*\n","");
                    if(pair.Name=="7142154067860147784")
                    {
                        string field=@"(?m)^    - target: \{fileID: 3405409103229909686, guid: 75cf87a677ef6274ab9860c81ea0645a, type: 3\}\n      propertyPath: penguin\n      value: \n      objectReference: \{fileID: 7301562794586994129\}\n";Assert.That(Regex.Matches(doc,field).Count,Is.EqualTo(1),"Only Growth EquipmentCard nullablepenguin override.");doc=Regex.Replace(doc,field,"");
                    }
                    Assert.That(HashBytes(Encoding.UTF8.GetBytes(doc)),Is.EqualTo((string)pair.Value),asset.Name+"/"+pair.Name+"/allOtherPFIFieldsExact");
                }
            }
        }
        static void Exact(JToken a,JToken b,string label)
        {
            if(a is JObject obj){Assert.That(b is JObject,Is.True,label);Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)),label);foreach(var property in obj.Properties())Exact(property.Value,b[property.Name],label+"/"+property.Name);}
            else if(a is JArray array){Assert.That(b.Count(),Is.EqualTo(array.Count),label);for(int i=0;i<array.Count;i++)Exact(array[i],b[i],label+"/"+i);}
            else if(a.Type==JTokenType.Float||a.Type==JTokenType.Integer)Assert.That(b.Value<float>(),Is.EqualTo(a.Value<float>()),label);
            else Assert.That(JToken.DeepEquals(a,b),Is.True,label);
        }
        static void Geometry(JToken a,JToken b,string label)
        {
            if(a is JObject obj)
            {
                if(obj["corners"]!=null&&obj["identity"]!=null&&obj["size"]!=null)
                {
                    Exact(a["identity"],b["identity"],label+"/identity");Point(a["size"],b["size"],label+"/size");Assert.That(b["corners"].Count(),Is.EqualTo(4));for(int i=0;i<4;i++)Point(a["corners"][i],b["corners"][i],label+"/corner"+i);foreach(string field in new[]{"pivot","scale","rotation"})Exact(a[field],b[field],label+"/"+field);return;
                }
                Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)),label);foreach(var property in obj.Properties())Geometry(property.Value,b[property.Name],label+"/"+property.Name);
            }
            else if(a is JArray array){Assert.That(b.Count(),Is.EqualTo(array.Count),label);for(int i=0;i<array.Count;i++)Geometry(array[i],b[i],label+"/"+i);}
            else Exact(a,b,label);
        }
        static void Point(JToken a,JToken b,string label)=>Assert.That(Vector2.Distance(new Vector2((float)a["x"],(float)a["y"]),new Vector2((float)b["x"],(float)b["y"])),Is.LessThanOrEqualTo(.003f),label);
        static void Native(JToken row)
        {
            var p=row["native126"];Exact(p["owner"],new JObject{["guid"]=AvatarGuid,["fileID"]="7553397036157409337"},"nativeOwner");Exact(p["content"],new JObject{["guid"]=AvatarGuid,["fileID"]="4302309990139478217"},"nativeContent");Assert.That((int)p["contentRuntimeID"],Is.EqualTo((int)p["fieldRuntimeID"]));Assert.That((int)p["contentParentRuntimeID"],Is.EqualTo((int)p["rootRuntimeID"]));Assert.That((int)p["contentRuntimeID"],Is.Not.EqualTo((int)p["rootRuntimeID"]));Assert.That((float)p["authoredHeight"],Is.EqualTo(126));Assert.That((float)p["expectedScale"],Is.EqualTo((float)row["consumer"]["root"]["size"]["y"]/126));var content=row["nodes"].Single(n=>(string)n["identity"]["guid"]==AvatarGuid&&(string)n["identity"]["fileID"]=="4302309990139478217");Exact(content["root"]["scale"],p["actualScale"],"actualContentScale");Exact(content["parent"],row["consumer"]["root"],"uniqueActualContentParent");
        }
        static void Compare(JObject before,JObject after)
        {
            Assert.That((bool)before["complete"]&&(bool)after["complete"],Is.True);Assert.That(before["frames"].Count(),Is.EqualTo(88));Assert.That(after["frames"].Count(),Is.EqualTo(88));Assert.That(before["rows"].Count(),Is.EqualTo(360));Assert.That(after["rows"].Count(),Is.EqualTo(360));foreach(string field in new[]{"scopeSHA256","growthSHA256","avatarSHA256","method","scope","actualPlacements"})Exact(before[field],after[field],field);Geometry(before["frames"],after["frames"],"frames");int uninitialized=0;
            for(int i=0;i<360;i++)
            {
                var a=(JObject)before["rows"][i];var b=(JObject)after["rows"][i];Native(a);Native(b);if(!(bool)a["native126"]["exactRatioNow"])uninitialized++;var x=(JObject)a.DeepClone();var y=(JObject)b.DeepClone();foreach(string field in new[]{"contentRuntimeID","fieldRuntimeID","contentParentRuntimeID","rootRuntimeID"}){((JObject)x["native126"]).Remove(field);((JObject)y["native126"]).Remove(field);}Geometry(x,y,"rows/"+i);
                bool Axis(float low,float high)=>low==high&&(low==0||low==.5f||low==1)||low==0&&high==1;var rect=b["consumer"]["root"];Assert.That(Axis((float)rect["anchorMin"]["x"],(float)rect["anchorMax"]["x"])&&Axis((float)rect["anchorMin"]["y"],(float)rect["anchorMax"]["y"]),Is.True,"Runtime consumer standardaxes "+i);
            }
            Assert.That(uninitialized,Is.EqualTo(12),"Exactly original twelve hidden authoring caches remain strict; zero waivers.");
        }
        static GameObject Load(string path)=>global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(path);
        static object Field(object value,string name)=>value.GetType().GetField(name,I).GetValue(value);
        static object Property(object value,string name)=>value.GetType().GetProperty(name,I).GetValue(value);
        static object Call(object value,string name,params object[] args)=>value.GetType().GetMethod(name,I).Invoke(value,args);
        static void Set(object value,string name,object data)=>typeof(HeroInventoryBinder).GetField(name,I).SetValue(value,data);
        static void Activate(Transform node,Transform root){var chain=new Stack<GameObject>();for(;node&&node!=root;node=node.parent)chain.Push(node.gameObject);foreach(var go in chain)go.SetActive(true);}
        static void Silent(GameObject root){foreach(var button in root.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;foreach(var audio in root.GetComponentsInChildren<AudioSource>(true))audio.enabled=false;}
        static IEnumerator Wait(Task task){while(!task.IsCompleted)yield return null;task.GetAwaiter().GetResult();}
        static IEnumerator Visible(GameObject root)=>(IEnumerator)Tail.GetMethod("Visible",S).Invoke(null,new object[]{root});
        static IEnumerator Hidden(GameObject root)=>(IEnumerator)Tail.GetMethod("Hidden",S).Invoke(null,new object[]{root});
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static JObject Node(AnchorRenderScope render,RectTransform rect,Transform host)=>(JObject)Tail.GetMethod("Node",S).Invoke(null,new object[]{render,rect,host});
        static JObject Rect(AnchorRenderScope render,RectTransform rect)=>(JObject)Up.GetMethod("Rect",S).Invoke(null,new object[]{render,rect});
        static JObject Identity(Object value)=>(JObject)Up.GetMethod("Identity",S).Invoke(null,new object[]{value});
        static JObject Raw(Object value)=>(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{value});
        static void MapSource(GameObject original,GameObject instance){var sources=(IDictionary)Up.GetField("Sources",S).GetValue(null);if(sources.Contains(original.GetInstanceID()))original=(GameObject)sources[original.GetInstanceID()];Assert.That(EditorUtility.IsPersistent(original),Is.True,"Every dynamic clone maps to its exact persistent prototype, never an unmapped runtimeorigin.");Up.GetMethod("MapSource",S).Invoke(null,new object[]{original,instance});}
        static JObject Read(string path)=>JObject.Parse(File.ReadAllText(path));
        static string Asset(string path)=>Path.IsPathRooted(path)?path:Path.Combine(Application.dataPath,"..",path);
        static string Hash(string path)=>HashBytes(File.ReadAllBytes(Asset(path)));
        static string HashBytes(byte[] bytes){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
        static void Save(string path,JObject value)=>File.WriteAllText(path,value.ToString(Newtonsoft.Json.Formatting.None));
    }
}
#endif
