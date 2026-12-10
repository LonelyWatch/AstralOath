#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SlotPlaceProbe
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Slot="Assets/Game/Common/Res/Prefab/EquipmentSlot.prefab";
        const string RootId="6227823080651637538",ItemId="4766620234579850938",SymbolId="7916266237510861496";
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        sealed class Entry{internal string Key,Context;internal BindingMap Map;internal int[] Address;internal string[] Targets;}
        sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";public event Action TextChanged{add{}remove{}}
            public void SelectText(string x){}public void SelectVoice(string x){}public string Resolve(string x)=>"节点量测";
        }
        static JObject Scope()=>JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_SLOT_PLACE_SCOPE")));
        [Test]public void All78OriginalPhysicalSlotPlacementsUseStandardAxes()
        {
            var scope=Scope();var hero=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var entries=Resolve(hero,scope);int count=0;
            foreach(var e in entries)foreach(string role in e.Targets){var r=Role(e.Map,role);count++;Assert.That(Canonical(r),Is.True,e.Key+"/"+role);}
            var physical=Physical(AssetDatabase.LoadAssetAtPath<GameObject>(Slot).GetComponent<BindingMap>());Assert.That(Canonical(physical),Is.True,"Common/physicalItem");Assert.That(count+1,Is.EqualTo(78));
        }
        [Test]public void MeasureRealSlotConsumersAndDormantPhysicalImages()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_SLOT_PLACE_PROBE"),scopeFile=Environment.GetEnvironmentVariable("ASTRAL_SLOT_PLACE_SCOPE").Replace('\\','/');Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=Scope();var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var common=AssetDatabase.LoadAssetAtPath<GameObject>(Slot);var entries=Resolve(source,scope);var sourceSlots=new JArray(entries.Select(SavedSlot));var pins=new JObject{[Page]=Hash(Page),[Page+".meta"]=Hash(Page+".meta"),[Slot]=Hash(Slot),[Slot+".meta"]=Hash(Slot+".meta"),[scopeFile]=Hash(scopeFile)};
            foreach(string name in new[]{"EquipmentItemCard","NotificationBadge","PlayerAvatar"})foreach(string ext in new[]{".prefab",".prefab.meta"}){string p="Assets/Game/Common/Res/Prefab/"+name+ext;pins[p]=Hash(p);}
            bool after=!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASTRAL_SLOT_PLACE_BEFORE"));if(after){foreach(var pair in new[]{(Slot,"ASTRAL_SLOT_PLACE_SLOT_SHA"),(Page,"ASTRAL_SLOT_PLACE_PAGE_SHA")}){string expected=Environment.GetEnvironmentVariable(pair.Item2);Assert.That(expected?.Length,Is.EqualTo(64),pair.Item2+" must pin the exact generated candidate");Assert.That((string)pins[pair.Item1],Is.EqualTo(expected));}}else foreach(string p in new[]{Slot,Page})Assert.That((string)pins[p],Is.EqualTo((string)scope["sourceHashes"][p]));foreach(string p in new[]{Page+".meta",Slot+".meta"})Assert.That((string)pins[p],Is.EqualTo((string)scope["sourceHashes"][p]));
            if(after){foreach(var e in entries)ValidateOwner(e,e.Map);ValidateOwner(new Entry{Key="Common",Context="Common",Map=common.GetComponent<BindingMap>()},common.GetComponent<BindingMap>());}
            var allowed=(JObject)Helper("AllowedZeroSources",source.GetComponent<BindingMap>().Require<GameObject>("bagRow"));Assert.That(allowed.Count,Is.EqualTo(14));var artifactProof=ArtifactProof(source.GetComponent<BindingMap>().Require<GameObject>("bagRow"));
            var rows=new JArray();var frames=new JArray();var zeros=new JArray();var nativeTransitions=new JArray();var surface=new GameObject("SlotPlaceProbe",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();surface.gameObject.SetActive(false);surface.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;surface.GetComponent<Canvas>().enabled=false;
            GameObject instance=null,standalone=null;var art=ScriptableObject.CreateInstance<HomeHeroArt>();
            try
            {
                surface.sizeDelta=new Vector2(1920,1080);instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);Silence(instance);var view=new HeroInventory();Call(typeof(UIBaseView),view,"Attach",instance);var map=instance.GetComponent<BindingMap>();var gear=map.Require<BindingMap>("gearBrowser");
                var starMap=map.Require<GameObject>("rosterRow").GetComponent<BindingMap>();art.star=starMap.Require<Image>("baseStar").sprite;art.awakenedStar=starMap.Require<Image>("awakenedStar").sprite;Assert.That(art.star&&art.awakenedStar,Is.True);art.heroes=new[]{new HomeHeroArt.Hero{id="c1001",name="槽位量测",role=art.star,element=art.star}};
                var hero=new HeroInventoryItem{instanceId="SlotNodeHero",templateId="c1001",stars=3,level=1};var type=typeof(HeroInventoryBinder).Assembly.GetType("AstralOath.Client.Home.EquipmentInventoryBinder",true);
                var equipment=Activator.CreateInstance(type,Hidden,null,new object[]{map,new Labels(),null,(Func<CancellationToken,Task<EquipmentInventorySnapshot>>)(_=>throw new InvalidOperationException("Slot geometry must not fetch")),(Func<HeroInventoryItem[]>)(()=>new[]{hero}),(Func<HeroInventoryItem>)(()=>hero),(Func<string,string>)(_=>"拉斯"),(Func<HeroInventoryItem,BattleStats>)(_=>new BattleStats(70,300,60,95)),(Func<string,(int attack,int health)>)(_ => (0,0)),(Action<Image,string>)((image,id)=>{image.sprite=id==null?null:art.star;image.enabled=image.sprite;}),(Action)(()=>{}),art.star,art.awakenedStar},null);
                var imageScope=global::AstralOath.Editor.TestCharacterArt.Scope(view.Root);
                var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(imageScope);
                var binder=new HeroInventoryBinder(view, art, imageArt,new Labels(),null,null);
                typeof(HeroInventoryBinder).GetField("images",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(binder,new HeroArtImages(imageArt,imageScope));var scroll=map.Require<ScrollRect>("bagScroll");typeof(HeroInventoryBinder).GetProperty("Scroll",Hidden).SetValue(binder,scroll);Set(binder,"visible",new[]{hero});Set(binder,"equipment",equipment);
                var originalTemplate=source.GetComponent<BindingMap>().Require<GameObject>("bagRow");var template=map.Require<GameObject>("bagRow");var bagEntries=entries.Where(e=>e.Context=="Bag").ToArray();
                standalone=(GameObject)PrefabUtility.InstantiatePrefab(common,surface);var standaloneMap=standalone.GetComponent<BindingMap>();var sourceCommon=common.GetComponent<BindingMap>();var commonEntry=new Entry{Key="Common",Context="Common",Map=sourceCommon,Address=Array.Empty<int>(),Targets=new[]{"physicalItem"}};
                surface.gameObject.SetActive(true);
                foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1080)})
                {
                    float scale=viewport.y/1080f;surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);Call(typeof(HeroInventory),view,"FitInventoryLayout",true);Call(typeof(HeroInventory),view,"FitInventoryLayout",false);Call(typeof(HeroInventory),view,"FitEquipmentLayout");
                    foreach(string context in new[]{"Hero","Management","Bag","Common"})
                    {
                        var contextEntries=entries.Where(e=>e.Context==context).ToArray();int states=context=="Management"?4:3;
                        for(int state=0;state<states;state++)
                        {
                            bool full=state==1||context=="Management"&&state==2;bool preview=context=="Management"&&state==2;string mode=preview?"Preview":full?"Equipped":state==0?"Empty":"EmptyAgain";
                            var items=full?Equipment(hero.instanceId):Array.Empty<EquipmentInventoryItem>();Call(type,equipment,"AcceptSnapshot",new EquipmentInventorySnapshot{version=1,capacity=100,used=items.Length,items=items});
                            map.Require<GameObject>("roster").SetActive(context=="Hero");map.Require<GameObject>("bag").SetActive(context=="Bag");gear.gameObject.SetActive(context=="Management");standalone.SetActive(context=="Common");
                            if(context=="Hero")
                            {
                                Activate(At(instance.transform,contextEntries[0].Address),surface);Call(type,equipment,"PaintSlots",hero.instanceId);
                                var artifact=contextEntries.Single(e=>e.Map.name.IndexOf("Artifact",StringComparison.Ordinal)>=0);new EquipmentSlotBinder(At(instance.transform,artifact.Address).GetComponent<BindingMap>()).Set(full?gear.Require<Image>("icon_weapon").sprite:null,full?9:0);
                            }
                            if(context=="Management")
                            {
                                gear.Require<GameObject>("pickerSurface").SetActive(true);Activate(gear.Require<RectTransform>("manageComposition"),surface);Set(equipment,"picker",true);Set(equipment,"selected",preview?Equipment(null)[0]:null);Call(type,equipment,"PaintManager");
                            }
                            object bagCard=null;RectTransform liveRow=null;
                            if(context=="Bag")
                            {
                                Call(typeof(HeroInventoryBinder),binder,"ResizeGridContent");scroll.content.anchoredPosition=Vector2.zero;Call(typeof(HeroInventoryBinder),binder,"ShowCards");var cards=(IList)Get(binder,"bagCards");Assert.That(cards.Count,Is.EqualTo(1));bagCard=cards[0];liveRow=(RectTransform)Get(bagCard,"Root");NativeTrace(nativeTransitions,liveRow,"BeforeExplicitArtifact",viewport,mode,surface);Call(bagCard.GetType(),bagCard,"DisplayArtifact",(full?gear.Require<Image>("icon_weapon").sprite:null,full?9:0,full?3:0,false));NativeTrace(nativeTransitions,liveRow,"AfterExplicitArtifact",viewport,mode,surface);Call(bagCard.GetType(),bagCard,"DisplayGear",hero.instanceId,equipment);
                            }
                            if(context=="Common")new EquipmentSlotBinder(standaloneMap).Set(full?gear.Require<Image>("icon_weapon").sprite:null,full?9:0);
                            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();
                            if(context=="Common")Capture(commonEntry,standaloneMap,"Common",viewport,mode,rows,zeros,surface,allowed,artifactProof,originalTemplate.transform);
                            else foreach(var entry in contextEntries)
                            {
                                Capture(entry,At(instance.transform,entry.Address).GetComponent<BindingMap>(),context=="Bag"?"DormantTemplate":context,viewport,mode,rows,zeros,surface,allowed,artifactProof,originalTemplate.transform);
                                if(context=="Bag")
                                {
                                    var relative=Address(originalTemplate.transform,entry.Map.transform);var clone=At(liveRow,relative).GetComponent<BindingMap>();Capture(entry,clone,"LiveRow",viewport,mode,rows,zeros,surface,allowed,artifactProof,originalTemplate.transform);
                                }
                            }
                            if(context=="Bag"){NativeTrace(nativeTransitions,liveRow,"AfterNativeLayout",viewport,mode,surface);Assert.That(liveRow.rect.height,Is.EqualTo(217.5f).Within(.003f),"Actual existing native hero row height");}
                            frames.Add(new JObject{["context"]=context,["mode"]=mode,["width"]=viewport.x,["height"]=viewport.y,["row"]=liveRow?Box(liveRow,surface,viewport):JValue.CreateNull(),["pageActive"]=new JArray(map.Require<GameObject>("roster").activeSelf,map.Require<GameObject>("bag").activeSelf,gear.gameObject.activeSelf)});
                        }
                    }
                }
            }
            catch(Exception error){Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"IncompleteGeometry.json"),new JObject{["complete"]=false,["exception"]=error.ToString(),["sourceHashes"]=pins,["savedSlots"]=sourceSlots,["originalBagZeroProof"]=allowed,["artifactInitialZeroProof"]=artifactProof,["rows"]=rows,["frames"]=frames,["zeroDiagnostics"]=zeros,["nativeTransitions"]=nativeTransitions}.ToString());throw;}
            finally{if(instance)Object.DestroyImmediate(instance);if(standalone)Object.DestroyImmediate(standalone);Object.DestroyImmediate(art);Object.DestroyImmediate(surface.gameObject);}
            foreach(var p in pins.Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value),p.Name);Directory.CreateDirectory(output);var result=new JObject{["status"]="CapturedRealSlotsPhysicalSourceAndConsumerBindings",["sourceHashes"]=pins,["savedSlots"]=sourceSlots,["savedCommon"]=SavedSlot(new Entry{Key="Common",Context="Common",Map=common.GetComponent<BindingMap>(),Targets=new[]{"physicalItem"}}),["originalBagZeroProof"]=allowed,["artifactInitialZeroProof"]=artifactProof,["rows"]=rows,["frames"]=frames,["zeroDiagnostics"]=zeros,["nativeTransitions"]=nativeTransitions,["scope"]="78targets;27realPI roots+physicalEquippedItem+placeholder measured,24Map.item rebinds excludedfromphysicalowner. RealView+PaintSlots/PaintManager/ShowCards+DisplayGear/Artifact,4ratios13states. Source/dormantBag andactual217.5liveRow separate;14originalhiddenforeignBadge/AHLproofs strict. NoAPI/model/audio/fontmesh/PNG."};File.WriteAllText(Path.Combine(output,"Geometry.json"),result.ToString());Assert.That(frames.Count,Is.EqualTo(52));Assert.That(rows.Count,Is.EqualTo(4104));Assert.That(zeros.Count(x=>x["unknownZero"].Value<bool>()),Is.EqualTo(0),"Full diagnostics retained; every unknown target/boundary zero must be proved separately");string baseline=Environment.GetEnvironmentVariable("ASTRAL_SLOT_PLACE_BEFORE");if(!string.IsNullOrEmpty(baseline)){var delta=Compare(JObject.Parse(File.ReadAllText(baseline)),result);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());}
        }
        static EquipmentInventoryItem[] Equipment(string hero)=>new[]{"weapon","helmet","armor","necklace","ring","boots"}.Select((s,i)=>new EquipmentInventoryItem{instanceId="SlotItem"+i,templateId=i==0?"training_speed_weapon":s,slot=s,setId="speed",grade="epic",itemLevel=85,enhanceLevel=9,equippedHeroId=hero,mainStat=new EquipmentStatValue{kind="attack",value=70},substats=new[]{new EquipmentStatValue{kind="speed",value=3}}}).ToArray();
        static Entry[] Resolve(GameObject source,JObject scope)
        {
            string guid=AssetDatabase.AssetPathToGUID(Slot);var maps=source.GetComponentsInChildren<BindingMap>(true).Where(m=>Origin(m.transform)==guid+":"+RootId).ToArray();Assert.That(maps.Length,Is.EqualTo(27));var slots=new List<Entry>();
            foreach(var definition in scope["instances"])
            {
                string pi=(string)definition["instanceChain"][0];var found=maps.Where(m=>Reference(PrefabUtility.GetPrefabInstanceHandle(m.gameObject))==AssetDatabase.AssetPathToGUID(Page)+":"+pi).ToArray();Assert.That(found.Length,Is.EqualTo(1),"Unique original27PrefabInstance identity: "+pi);var m=found[0];Assert.That(Origin(Physical(m)),Is.EqualTo(guid+":"+ItemId));Assert.That(Origin(m.Require<Image>("placeholder").rectTransform),Is.EqualTo(guid+":"+SymbolId));
                var targetIds=scope["targets"].Where(x=>(string)x["asset"]==Page&&(string)x["instanceChain"][0]==pi).Select(x=>(string)x["fileID"]).ToArray();var roleIds=new Dictionary<string,string>{{RootId,"root"},{ItemId,"physicalItem"},{SymbolId,"placeholder"}};Assert.That(targetIds.All(roleIds.ContainsKey),Is.True);slots.Add(new Entry{Key=pi,Context=(string)definition["context"],Map=m,Address=Address(source.transform,m.transform),Targets=targetIds.Select(x=>roleIds[x]).ToArray()});
            }
            Assert.That(slots.SelectMany(x=>x.Targets).Count()+1,Is.EqualTo(78));Assert.That(slots.Count(x=>x.Map.Require<Image>("item").rectTransform!=Physical(x.Map)),Is.EqualTo(24),"WornCard.icon is already owned by nativeEquipmentCardLayout");return slots.ToArray();
        }
        static int[] physicalAddress;
        static RectTransform Physical(BindingMap map)
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Slot);string identity=AssetDatabase.AssetPathToGUID(Slot)+":"+ItemId;
            if(physicalAddress==null){var matches=source.GetComponentsInChildren<RectTransform>(true).Where(r=>Reference(r)==identity).ToArray();Assert.That(matches.Length,Is.EqualTo(1),"Original physical Image sourceUID");physicalAddress=Address(source.transform,matches[0]);}
            var physical=(RectTransform)At(map.transform,physicalAddress);var original=(RectTransform)At(source.transform,physicalAddress);Assert.That(physical.name,Is.EqualTo(original.name));Assert.That(physical.GetComponent<Image>(),Is.Not.Null);var linked=PrefabUtility.GetCorrespondingObjectFromOriginalSource(physical);if(linked)Assert.That(Reference(linked),Is.EqualTo(identity));else Assert.That(EditorUtility.IsPersistent(physical)?Reference(physical)==identity:true,Is.True,"Only detached runtime clones may lack a source link; exact original child address/name/Image remain required");return physical;
        }
        static RectTransform Role(BindingMap map,string role)=>role=="root"?(RectTransform)map.transform:role=="physicalItem"?Physical(map):map.Require<Image>("placeholder").rectTransform;
        static IEnumerable<(string role,RectTransform rect)> Parts(BindingMap map)
        {
            yield return("root",(RectTransform)map.transform);yield return("physicalItem",Physical(map));yield return("placeholder",map.Require<Image>("placeholder").rectTransform);yield return("frame",map.Require<Image>("frame").rectTransform);var badge=map.Require<BindingMap>("badge");yield return("badge",(RectTransform)badge.transform);yield return("badgeGroup",badge.Require<RectTransform>("sourceGroup"));
            if(map.Require<Image>("item").rectTransform!=Physical(map)){var card=map.Require<BindingMap>("wornCard");Assert.That(map.Require<Image>("item"),Is.SameAs(card.Require<Image>("icon")));Assert.That(card.GetComponent<EquipmentCardLayout>(),Is.Not.Null);yield return("wornCard",(RectTransform)card.transform);yield return("wornArt",card.Require<RectTransform>("art"));yield return("wornIcon",card.Require<Image>("icon").rectTransform);}
        }
        static JObject SavedSlot(Entry e)=>new JObject{["key"]=e.Key,["context"]=e.Context,["map"]=Bindings(e.Map),["parts"]=new JArray(Parts(e.Map).Select(p=>new JObject{["role"]=p.role,["reference"]=Reference(p.rect),["origin"]=Origin(p.rect),["parent"]=Reference(p.rect.parent),["target"]=e.Targets.Contains(p.role),["saved"]=Saved(p.rect),["state"]=State(p.rect)}))};
        static void Capture(Entry e,BindingMap map,string family,Vector2Int viewport,string mode,JArray rows,JArray zero,RectTransform surface,JObject allowed,JObject artifactProof,Transform sourceTemplate)
        {
            if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASTRAL_SLOT_PLACE_BEFORE")))ValidateOwner(e,map);
            Exact(Bindings(e.Map),Bindings(map),e.Key+"binding identities");foreach(var pair in Parts(map))
            {
                string id=e.Key+":"+pair.role;var r=pair.rect;var parent=(RectTransform)r.parent;bool target=e.Targets.Contains(pair.role);var source=Parts(e.Map).Single(p=>p.role==pair.role).rect;if(pair.role=="physicalItem"&&map.Require<Image>("item").rectTransform!=r)Assert.That(r.GetComponent<Image>().enabled,Is.False,"The dormant original Image must not shadow the existing WornCard.icon owner");
                var record=new JObject{["id"]=id,["family"]=family,["context"]=e.Context,["mode"]=mode,["width"]=viewport.x,["height"]=viewport.y,["target"]=target,["origin"]=Origin(source),["rect"]=Box(r,surface,viewport),["parent"]=Box(parent,surface,viewport),["anchors"]=Saved(r),["state"]=State(r)};rows.Add(record);
                if(r.rect.width<=0||r.rect.height<=0||parent.rect.width<=0||parent.rect.height<=0)
                {
                    var diagnostic=(JObject)record.DeepClone();diagnostic["sourceReference"]=Reference(source);diagnostic["sourceState"]=State(source);diagnostic["sourceRect"]=Saved(source);diagnostic["sourceDrivers"]=(JToken)Helper("Drivers",source);diagnostic["cloneDrivers"]=(JToken)Helper("Drivers",r);diagnostic["sourceParentReference"]=Reference(source.parent);diagnostic["sourceParentRect"]=Saved((RectTransform)source.parent);diagnostic["sourceParentDrivers"]=LayoutInfo((RectTransform)source.parent);diagnostic["cloneParentDrivers"]=LayoutInfo(parent);diagnostic["sourceAncestry"]=Trail((RectTransform)source.parent);diagnostic["cloneAncestry"]=Trail(parent);bool nativeColumn=NativeColumn(e,pair.role,r,source,target);diagnostic["knownNativeColumn"]=nativeColumn;bool badgeRole=e.Context=="Bag"&&(pair.role=="badge"||pair.role=="badgeGroup");string registeredKey=badgeRole?"Nested:"+string.Join("/",Address(sourceTemplate,source)):null;bool knownBag=badgeRole&&allowed[registeredKey]!=null;diagnostic["originalProofKey"]=registeredKey==null?JValue.CreateNull():new JValue(registeredKey);bool artifactInitial=e.Key=="5383969458239640778"&&badgeRole&&family=="LiveRow";if(artifactInitial){var badgeMap=map.Require<BindingMap>("badge");var contentField=new SerializedObject(badgeMap.Require<AuthoredHeightLayout>("scaleLayout")).FindProperty("content").objectReferenceValue;diagnostic["nativeContentBinding"]=contentField==badgeMap.Require<RectTransform>("sourceGroup");AssertArtifactZero(diagnostic,artifactProof);}diagnostic["knownArtifactInitialZero"]=artifactInitial;diagnostic["unknownZero"]=!nativeColumn&&!knownBag&&!artifactInitial;zero.Add(diagnostic);if(nativeColumn||artifactInitial||!knownBag)continue;Assert.That(target,Is.False,id+" target mustpositive");Assert.That(e.Context=="Bag"&&(pair.role=="badge"||pair.role=="badgeGroup"),Is.True,id+" unknownzero");string key="Nested:"+string.Join("/",Address(sourceTemplate,source));var proof=allowed[key];Assert.That(proof,Is.Not.Null,key);Exact(proof["sourceReference"],diagnostic["sourceReference"],key);Exact(proof["sourceState"],diagnostic["sourceState"],key);Exact(proof["sourceRect"],diagnostic["sourceRect"],key);Exact(proof["sourceDrivers"],diagnostic["sourceDrivers"],key);Exact(diagnostic["sourceState"],record["state"],key+" cloneInactive");Exact(diagnostic["sourceDrivers"],diagnostic["cloneDrivers"],key+" drivers");Assert.That(r.gameObject.activeInHierarchy,Is.False,key);Assert.That(Origin(r)==Origin(source)||family=="LiveRow",Is.True);
                    var badge=map.Require<BindingMap>("badge");var owner=(RectTransform)badge.transform;var group=badge.Require<RectTransform>("sourceGroup");Assert.That(owner.gameObject.activeSelf,Is.False);Assert.That(owner.rect.size,Is.EqualTo(Vector2.zero));Assert.That(owner.anchorMin,Is.EqualTo(Vector2.zero));Assert.That(owner.anchorMax,Is.EqualTo(Vector2.zero));Assert.That(owner.sizeDelta,Is.EqualTo(Vector2.zero));Assert.That(owner.anchoredPosition,Is.EqualTo(Vector2.zero));Assert.That(group.rect.size,Is.EqualTo(new Vector2(66,45)));Assert.That(group.localScale,Is.EqualTo(new Vector3(0,0,1)));Assert.That(badge.Require<AuthoredHeightLayout>("scaleLayout").AuthoredHeight,Is.EqualTo(45));
                }
            }
        }
        static void ValidateOwner(Entry e,BindingMap map)
        {
            var type=typeof(EquipmentSlotBinder).Assembly.GetType("AstralOath.Client.Common.EquipmentSlotLayout",true);var owners=map.GetComponents(type);Assert.That(owners.Length,Is.EqualTo(1),e.Key+" unique shared layoutowner");var data=new SerializedObject(owners[0]);Assert.That(data.FindProperty("physicalItem").objectReferenceValue,Is.SameAs(Physical(map)),"Physical sourceImage mustnotbe reboundWornCard.icon");Assert.That(data.FindProperty("placeholder").objectReferenceValue,Is.SameAs(map.Require<Image>("placeholder").rectTransform));
            int profile=0,index=0;string name=e.Map.name;if(e.Context=="Hero"){string[] n={"EmptyWeaponSlot","EmptyHelmSlot","EmptyArmorSlot","EmptyNeckSlot","EmptyRingSlot","EmptyBootsSlot"};int at=Array.IndexOf(n,name);if(at<0){Assert.That(name,Is.EqualTo("EmptyArtifactSlot"));profile=3;}else{profile=at<3?1:2;index=at<3?at:at-3;}}
            else if(e.Context=="Management"){profile=4;index=Array.IndexOf(new[]{"Weapon","Helmet","Armor","Necklace","Ring5D33","Boots"},name);Assert.That(index,Is.GreaterThanOrEqualTo(0));}
            else if(e.Context=="Bag"){if(name=="EmptyArtifactSlot")profile=6;else if(name=="EmptExclusiEquSl89E7")profile=7;else{profile=5;Assert.That(name.StartsWith("EmptyEquipmentSlot",StringComparison.Ordinal),Is.True);index=int.Parse(name.Substring("EmptyEquipmentSlot".Length));}}
            Assert.That(data.FindProperty("profile").intValue,Is.EqualTo(profile));Assert.That(data.FindProperty("index").intValue,Is.EqualTo(index));
        }
        static JObject ArtifactProof(GameObject template)
        {
            var slot=template.GetComponent<BindingMap>().Require<BindingMap>("bagArtifactSlot");var badge=slot.Require<BindingMap>("badge");var group=badge.Require<RectTransform>("sourceGroup");var root=(RectTransform)badge.transform;string pageGuid=AssetDatabase.AssetPathToGUID(Page),badgeGuid=AssetDatabase.AssetPathToGUID("Assets/Game/Common/Res/Prefab/NotificationBadge.prefab");
            Assert.That(Reference(root),Is.EqualTo(pageGuid+":8914489345523918260"));Assert.That(Reference(group),Is.EqualTo(pageGuid+":3189318076075398664"));Assert.That(Reference(root.parent),Is.EqualTo(pageGuid+":2079008993825871848"));Assert.That(Origin(root),Is.EqualTo(badgeGuid+":594511391337610330"));Assert.That(Origin(group),Is.EqualTo(badgeGuid+":6896202649764892646"));Assert.That(root.gameObject.activeSelf,Is.False);Assert.That(group.gameObject.activeSelf,Is.True);Assert.That(root.sizeDelta.x>0&&root.sizeDelta.y>0,Is.True,"Original dormant positive serialized cache is retained");Assert.That(group.sizeDelta,Is.EqualTo(new Vector2(66,45)));Assert.That(group.localScale,Is.EqualTo(new Vector3(0,0,1)));
            var authored=badge.Require<AuthoredHeightLayout>("scaleLayout");Assert.That(authored.AuthoredHeight,Is.EqualTo(45));Assert.That(new SerializedObject(authored).FindProperty("content").objectReferenceValue,Is.SameAs(group));Assert.That(new SerializedObject(badge.GetComponent<OwnedBadgeLayout>()).FindProperty("placement").intValue,Is.EqualTo(4));
            JObject P(RectTransform r)=>new JObject{["sourceReference"]=Reference(r),["origin"]=Origin(r),["sourceRect"]=Saved(r),["sourceState"]=State(r),["sourceDrivers"]=(JToken)Helper("Drivers",r),["sourceParentReference"]=Reference(r.parent)};
            return new JObject{["5383969458239640778:badge"]=P(root),["5383969458239640778:badgeGroup"]=P(group)};
        }
        static void AssertArtifactZero(JObject d,JObject proof)
        {
            string id=(string)d["id"];Assert.That(proof[id],Is.Not.Null);Assert.That(d["target"].Value<bool>(),Is.False);Assert.That((string)d["context"],Is.EqualTo("Bag"));Assert.That((string)d["family"],Is.EqualTo("LiveRow"));Assert.That((string)d["mode"],Is.EqualTo("Empty"));Assert.That(d["width"].Value<int>(),Is.EqualTo(1920));Assert.That(d["height"].Value<int>(),Is.EqualTo(1080));Assert.That(d["nativeContentBinding"].Value<bool>(),Is.True);
            foreach(string f in new[]{"sourceReference","origin","sourceRect","sourceState","sourceDrivers","sourceParentReference"})Exact(proof[id][f],d[f],"ArtifactInitial/"+f);Exact(d["sourceDrivers"],d["cloneDrivers"],"ArtifactInitialActualDrivers");Exact(d["sourceState"],d["state"],"ArtifactInitialInactiveState");Assert.That(d["state"]["activeInHierarchy"].Value<bool>(),Is.False);var a=d["anchors"];void V(JToken x,float u,float v){Assert.That(x[0].Value<float>(),Is.EqualTo(u));Assert.That(x[1].Value<float>(),Is.EqualTo(v));}V(a["position"],0,0);V(a["rotation"],0,0);Assert.That(a["rotation"][2].Value<float>(),Is.EqualTo(0));Assert.That(a["rotation"][3].Value<float>(),Is.EqualTo(1));
            if(id.EndsWith(":badge",StringComparison.Ordinal)){V(a["min"],0,0);V(a["max"],0,0);V(a["size"],0,0);V(a["scale"],1,1);V(d["rect"]["size"],0,0);Assert.That(d["parent"]["size"][0].Value<float>(),Is.GreaterThan(0));Assert.That(d["parent"]["size"][1].Value<float>(),Is.GreaterThan(0));}
            else{V(a["min"],1,.5f);V(a["max"],1,.5f);V(a["size"],66,45);V(a["scale"],0,0);V(d["rect"]["size"],66,45);V(d["parent"]["size"],0,0);}Assert.That(a["scale"][2].Value<float>(),Is.EqualTo(1));
        }
        [Test]public void ArtifactInitialZeroGuardRejectsOwnedVisibleWrongSourcesAndLifecycle()
        {
            string seed=Environment.GetEnvironmentVariable("ASTRAL_SLOT_PLACE_ZERO_SEED");Assert.That(Hash(seed),Is.EqualTo("bde71722778815737e3720f3d99aeb870a219e8512132fc58deabf2112445a88"));var data=JObject.Parse(File.ReadAllText(seed));var proof=ArtifactProof(AssetDatabase.LoadAssetAtPath<GameObject>(Page).GetComponent<BindingMap>().Require<GameObject>("bagRow"));var actual=data["zeroDiagnostics"].Where(x=>x["unknownZero"].Value<bool>()).Cast<JObject>().ToArray();Assert.That(actual.Length,Is.EqualTo(2));foreach(var original in actual){var d=(JObject)original.DeepClone();d["nativeContentBinding"]=true;AssertArtifactZero(d,proof);}
            void Reject(Action<JObject> change){var d=(JObject)actual[0].DeepClone();d["nativeContentBinding"]=true;change(d);Assert.Throws<AssertionException>(()=>AssertArtifactZero(d,proof));}
            Reject(d=>d["target"]=true);Reject(d=>d["state"]["activeInHierarchy"]=true);Reject(d=>d["sourceReference"]="WrongOwner");Reject(d=>d["origin"]="WrongSource");Reject(d=>d["sourceDrivers"][3]["placement"]=1);Reject(d=>d["nativeContentBinding"]=false);Reject(d=>d["mode"]="Equipped");Reject(d=>d["parent"]["size"][0]=0);Reject(d=>d["anchors"]["scale"][0]=.5f);Reject(d=>d["rect"]["size"][0]=1);
        }
        static void NativeTrace(JArray log,RectTransform row,string step,Vector2Int viewport,string mode,RectTransform surface)
        {
            var slot=row.GetComponent<BindingMap>().Require<BindingMap>("bagArtifactSlot");var badge=slot.Require<BindingMap>("badge");var group=badge.Require<RectTransform>("sourceGroup");var sourceLayout=badge.Require<AuthoredHeightLayout>("scaleLayout");var serialized=new SerializedObject(sourceLayout);var content=serialized.FindProperty("content").objectReferenceValue;Assert.That(content,Is.SameAs(group));
            JObject Info(RectTransform r)=>new JObject{["name"]=r.name,["reference"]=Reference(r),["origin"]=Origin(r),["persistent"]=EditorUtility.IsPersistent(r),["sceneValid"]=r.gameObject.scene.IsValid(),["rect"]=Box(r,surface,viewport),["saved"]=Saved(r),["state"]=State(r),["drivers"]=LayoutInfo(r)};
            log.Add(new JObject{["step"]=step,["mode"]=mode,["width"]=viewport.x,["height"]=viewport.y,["row"]=Info(row),["slot"]=Info((RectTransform)slot.transform),["badge"]=Info((RectTransform)badge.transform),["group"]=Info(group),["authoredHeight"]=sourceLayout.AuthoredHeight,["nativeContentIsOriginalGroup"]=true,["placement"]=new SerializedObject(badge.GetComponent<OwnedBadgeLayout>()).FindProperty("placement").intValue,["message"]=badge.Require<GameText>("label").text});
        }
        static bool NativeColumn(Entry e,string role,RectTransform r,RectTransform source,bool target)
        {
            if(e.Context!="Hero"||role!="root"||target)return false;
            var expected=new[]{"1088653072441138920","1820906153037785738","2151239812003478421","2243281317365104886"};if(!expected.Contains(e.Key))return false;
            string guid=AssetDatabase.AssetPathToGUID(Page);if(Reference(source.parent)!=guid+":1728332714083003377")return false;
            var parent=(RectTransform)r.parent;var element=parent.GetComponent<LayoutElement>();var layout=parent.parent.GetComponent<HorizontalLayoutGroup>();
            Assert.That(element&&layout,Is.True);Assert.That(Origin(parent),Is.EqualTo(guid+":1728332714083003377"));Assert.That(Origin(layout),Is.EqualTo(guid+":3410556915428706189"));Assert.That(Origin(element),Is.EqualTo(guid+":3967393043647134478"));
            Assert.That(element.enabled&&!element.ignoreLayout,Is.True);Assert.That(element.minWidth,Is.EqualTo(0));Assert.That(element.preferredWidth,Is.EqualTo(0));Assert.That(element.flexibleWidth,Is.EqualTo(0));Assert.That(layout.enabled&&layout.childControlWidth&&layout.childControlHeight&&layout.childForceExpandHeight&&!layout.childForceExpandWidth,Is.True);Assert.That(layout.spacing,Is.EqualTo(0));
            Assert.That(parent.rect.width,Is.EqualTo(0));Assert.That(parent.rect.height,Is.GreaterThan(0));Assert.That(r.anchorMin,Is.EqualTo(new Vector2(.5f,0)));Assert.That(r.anchorMax,Is.EqualTo(new Vector2(.5f,0)));Assert.That(r.pivot,Is.EqualTo(Vector2.one*.5f));Assert.That(r.sizeDelta,Is.EqualTo(source.sizeDelta));Assert.That(r.rect.width,Is.GreaterThan(0));Assert.That(r.rect.height,Is.GreaterThan(0));Exact(Saved(source)["position"],Saved(r)["position"],"Original fixed column offset");return true;
        }
        static JObject LayoutInfo(RectTransform r)
        {
            var j=new JObject{["components"]=(JToken)Helper("Drivers",r)};var e=r.GetComponent<LayoutElement>();if(e)j["element"]=new JObject{["enabled"]=e.enabled,["ignore"]=e.ignoreLayout,["minWidth"]=e.minWidth,["preferredWidth"]=e.preferredWidth,["flexibleWidth"]=e.flexibleWidth,["minHeight"]=e.minHeight,["preferredHeight"]=e.preferredHeight,["flexibleHeight"]=e.flexibleHeight};var h=r.GetComponent<HorizontalLayoutGroup>();if(h)j["horizontal"]=new JObject{["enabled"]=h.enabled,["controlWidth"]=h.childControlWidth,["controlHeight"]=h.childControlHeight,["expandWidth"]=h.childForceExpandWidth,["expandHeight"]=h.childForceExpandHeight,["spacing"]=h.spacing};return j;
        }
        static JArray Trail(RectTransform r){var a=new JArray();for(int i=0;r&&i<8;r=r.parent as RectTransform,i++)a.Add(new JObject{["name"]=r.name,["reference"]=Reference(r),["origin"]=Origin(r),["activeSelf"]=r.gameObject.activeSelf,["activeInHierarchy"]=r.gameObject.activeInHierarchy,["size"]=new JArray(r.rect.width,r.rect.height),["rect"]=Saved(r),["drivers"]=LayoutInfo(r)});return a;}
        static JObject Compare(JObject a,JObject b)
        {
            int axes=0;float maximum=0;void V(JToken x,JToken y,string p){Assert.That(x.Count(),Is.EqualTo(y.Count()));var d=new Vector3();for(int i=0;i<x.Count();i++){d[i]=y[i].Value<float>()-x[i].Value<float>();axes++;}maximum=Mathf.Max(maximum,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),p);}
            void B(JToken x,JToken y,string p){V(x["size"],y["size"],p);Exact(x["scale"],y["scale"],p);foreach(string f in new[]{"world","relative"})for(int i=0;i<4;i++)V(x[f][i],y[f][i],p+f);}
            string Key(JToken x)=>x["id"]+":"+x["family"]+":"+x["width"]+":"+x["height"]+":"+x["mode"];var old=a["rows"].ToDictionary(Key);var now=b["rows"].ToDictionary(Key);Assert.That(now.Keys,Is.EquivalentTo(old.Keys));foreach(var p in old){var x=p.Value;var y=now[p.Key];foreach(string f in new[]{"target","origin","state"})Exact(x[f],y[f],p.Key+f);B(x["rect"],y["rect"],p.Key);B(x["parent"],y["parent"],p.Key+" parent");if(y["target"].Value<bool>()){var lo=y["anchors"]["min"];var hi=y["anchors"]["max"];for(int i=0;i<2;i++)Assert.That(Axis(lo[i].Value<float>(),hi[i].Value<float>()),Is.True,p.Key);}}
            Exact(a["originalBagZeroProof"],b["originalBagZeroProof"],"Known14ForeignZeroProof");Exact(a["artifactInitialZeroProof"],b["artifactInitialZeroProof"],"DistinctArtifact2NativeInitialProof");var oldZero=a["zeroDiagnostics"].ToDictionary(Key);var newZero=b["zeroDiagnostics"].ToDictionary(Key);Assert.That(newZero.Keys,Is.EquivalentTo(oldZero.Keys));var rootRefs=new HashSet<string>(a["savedSlots"].SelectMany(x=>x["parts"]).Where(x=>(string)x["role"]=="root").Select(x=>(string)x["reference"]));
            JToken Drivers(JToken token,bool root){var clone=token.DeepClone();var array=clone is JArray direct?direct:(JArray)clone["components"];var extra=array.Where(x=>(string)x["type"]=="AstralOath.Client.Common.EquipmentSlotLayout").ToArray();Assert.That(extra.Length,Is.EqualTo(root?1:0),"Only originalslotroot receives one knownlayoutowner");foreach(var x in extra)x.Remove();return clone;}
            foreach(var z in oldZero){var q=newZero[z.Key];foreach(string f in new[]{"sourceReference","sourceState","sourceRect","sourceParentReference","knownNativeColumn","knownArtifactInitialZero","unknownZero"})Exact(z.Value[f],q[f],"ForeignZero/"+f);foreach(string f in new[]{"sourceDrivers","cloneDrivers"})Exact(z.Value[f],Drivers(q[f],rootRefs.Contains((string)q["sourceReference"])),"ForeignZero/"+f);foreach(string f in new[]{"sourceParentDrivers","cloneParentDrivers"})Exact(z.Value[f],Drivers(q[f],rootRefs.Contains((string)q["sourceParentReference"])),"ForeignParent/"+f);}foreach(var x in a["savedSlots"]){var y=b["savedSlots"].Single(v=>(string)v["key"]==(string)x["key"]);Exact(x["map"],y["map"],"savedMap");foreach(var part in x["parts"]){var q=y["parts"].Single(v=>(string)v["role"]==(string)part["role"]);foreach(string f in new[]{"reference","origin","parent","state","target"})Exact(part[f],q[f],"saved"+f);foreach(string f in part["target"].Value<bool>()?new[]{"pivot","scale","rotation"}:new[]{"min","max","position","size","pivot","scale","rotation"})Exact(part["saved"][f],q["saved"][f],"saved"+f);}}
            Exact(a["savedCommon"]["map"],b["savedCommon"]["map"],"CommonMap");foreach(var part in a["savedCommon"]["parts"]){var q=b["savedCommon"]["parts"].Single(x=>(string)x["role"]==(string)part["role"]);foreach(string f in new[]{"reference","origin","parent","state","target"})Exact(part[f],q[f],"Common/"+f);foreach(string f in part["target"].Value<bool>()?new[]{"pivot","scale","rotation"}:new[]{"min","max","position","size","pivot","scale","rotation"})Exact(part["saved"][f],q["saved"][f],"CommonSaved/"+f);}
            foreach(var pin in ((JObject)a["sourceHashes"]).Properties())if(pin.Name!=Page&&pin.Name!=Slot)Exact(pin.Value,b["sourceHashes"][pin.Name],pin.Name);
            string FrameKey(JToken x)=>x["context"]+":"+x["mode"]+":"+x["width"]+":"+x["height"];var oldFrames=a["frames"].ToDictionary(FrameKey);foreach(var y in b["frames"]){var x=oldFrames[FrameKey(y)];Exact(x["pageActive"],y["pageActive"],"FrameVisible");if(x["row"].Type==JTokenType.Null)Exact(x["row"],y["row"],"NoRow");else B(x["row"],y["row"],"NativeRow");}
            string NativeKey(JToken x)=>x["step"]+":"+x["mode"]+":"+x["width"]+":"+x["height"];var nativeOld=a["nativeTransitions"].ToDictionary(NativeKey);Assert.That(nativeOld.Count,Is.EqualTo(36));Assert.That(b["nativeTransitions"].Count(),Is.EqualTo(36));foreach(var y in b["nativeTransitions"]){var x=nativeOld[NativeKey(y)];foreach(string f in new[]{"authoredHeight","placement","message","nativeContentIsOriginalGroup"})Exact(x[f],y[f],"NativeLifecycle/"+f);foreach(string part in new[]{"row","slot","badge","group"}){B(x[part]["rect"],y[part]["rect"],"NativeLifecycle/"+part);foreach(string f in new[]{"persistent","sceneValid","state"})Exact(x[part][f],y[part][f],"NativeLifecycle/"+part+f);foreach(string f in new[]{"pivot","scale","rotation"})Exact(x[part]["saved"][f],y[part]["saved"][f],"NativeLifecycle/"+part+f);Exact(x[part]["drivers"],Drivers(y[part]["drivers"],part=="slot"),"NativeLifecycle/"+part+"driver");}}
            return new JObject{["passed"]=true,["rows"]=now.Count,["axes"]=axes,["maximumDistance"]=maximum,["tolerance"]=.003f};
        }
        static JArray Bindings(BindingMap map){var so=new SerializedObject(map);var list=so.FindProperty("entries");var result=new JArray();for(int i=0;i<list.arraySize;i++){var x=list.GetArrayElementAtIndex(i);var v=x.FindPropertyRelative("component").objectReferenceValue;var t=v is GameObject go?go.transform:((Component)v).transform;result.Add(new JObject{["key"]=x.FindPropertyRelative("key").stringValue,["type"]=v.GetType().FullName,["address"]=new JArray(Address(map.transform,t))});}return result;}
        static object Helper(string method,params object[] args){try{return typeof(BagTemplateProbe).GetMethod(method,Hidden).Invoke(null,args);}catch(TargetInvocationException error)when(error.InnerException!=null){System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw();throw;}}
        static JObject State(RectTransform r)=>(JObject)Helper("State",r);static JObject Saved(RectTransform r)=>(JObject)Helper("Saved",r);static JObject Box(RectTransform r,Transform surface,Vector2Int viewport)=>(JObject)Helper("Measure",r,surface,viewport);static void Exact(JToken a,JToken b,string label)=>Helper("Exact",a,b,label);
        static string Reference(Object v)=>!v?"null":AssetDatabase.TryGetGUIDAndLocalFileIdentifier(v,out string guid,out long id)?guid+":"+id:v.GetType().Name+":"+v.name;
        static string Origin(Object v){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(v);return Reference(original?original:v);}
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){Assert.That(node,Is.Not.Null);a.Push(node.GetSiblingIndex());}return a.ToArray();}static Transform At(Transform root,int[] address){foreach(int i in address)root=root.GetChild(i);return root;}
        static void Activate(Transform t,Transform stop){for(;t&&t!=stop;t=t.parent)t.gameObject.SetActive(true);}static object Get(object o,string f)=>o.GetType().GetField(f,Hidden).GetValue(o);static void Set(object o,string f,object v)=>o.GetType().GetField(f,Hidden).SetValue(o,v);static object Call(Type t,object o,string method,params object[] args)=>t.GetMethod(method,Hidden).Invoke(o,args);
        static void Silence(GameObject root){foreach(var b in root.GetComponentsInChildren<Behaviour>(true))if(b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").Contains("Spine"))b.enabled=false;foreach(var p in root.GetComponentsInChildren<ParticleSystem>(true)){var m=p.main;m.playOnAwake=false;}}
        static string Hash(string p){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
