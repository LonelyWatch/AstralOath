using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
using Profile=AstralOath.Client.Common.EquipmentSlotLayout.Profile;

namespace AstralOath.Editor
{
    internal static class SlotPlaceAuthor
    {
        const string Slot="Assets/Game/Common/Res/Prefab/EquipmentSlot.prefab",Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Script="Assets/Game/Common/EquipmentSlotLayout.cs",NewId="6138382748192741127";
        static readonly string[] Fields={"m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta"};
        static readonly BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        sealed class Entry{internal string Key;internal BindingMap Map;internal Profile Profile;internal int Index;internal bool RootTarget=>Profile==Profile.HeroLeft||Profile==Profile.Manage||Profile==Profile.BagGear||Profile==Profile.BagArtifact||Profile==Profile.BagExclusive;}
        static RectTransform Physical(BindingMap map)
        {
            // Deliberately use the original direct physical child. In24 consumers,
            // BindingMap.item belongs to the already adopted nested WornCard.icon.
            var r=map.transform.Find(NodeLabel.Path("Equipped item")) as RectTransform;if(!r||!r.GetComponent<Image>())throw new InvalidDataException("Original direct EquippedItem Image missing.");return r;
        }
        static EquipmentSlotLayout Configure(Entry e)
        {var owner=e.Map.GetComponent<EquipmentSlotLayout>()??e.Map.gameObject.AddComponent<EquipmentSlotLayout>();owner.Configure(Physical(e.Map),e.Map.Require<Image>("placeholder").rectTransform,e.Profile,e.Index);Record(owner);Record(Physical(e.Map));Record(e.Map.Require<Image>("placeholder").rectTransform);if(e.RootTarget)Record(e.Map.transform);return owner;}
        static void Record(Object o){if(PrefabUtility.IsPartOfPrefabInstance(o))PrefabUtility.RecordPrefabInstancePropertyModifications(o);}
        internal static void ConfigureDefault(BindingMap map)=>Configure(new Entry{Map=map,Profile=Profile.Default});
        static Entry[] Entries(BindingMap map)
        {
            var all=new List<Entry>();void Add(string key,BindingMap m,Profile p,int i=0)=>all.Add(new Entry{Key=key,Map=m,Profile=p,Index=i});
            string[] hero={"weapon","helm","armor","neck","ring","boots"},api={"weapon","helmet","armor","necklace","ring","boots"};
            for(int i=0;i<6;i++)Add("Hero"+i,map.Require<BindingMap>("equipmentSlot_"+hero[i]),i<3?Profile.HeroLeft:Profile.HeroRight,i<3?i:i-3);
            Add("HeroArtifact",map.Require<BindingMap>("artifactEquipmentSlot"),Profile.HeroArtifact);
            var browser=map.Require<BindingMap>("gearBrowser");foreach(string prefix in new[]{"manageCurrent","managePreview"})for(int i=0;i<6;i++)Add(prefix+i,browser.Require<BindingMap>(prefix+"_"+api[i]),Profile.Manage,i);
            var bag=map.Require<GameObject>("bagRow").GetComponent<BindingMap>();for(int i=0;i<6;i++)Add("Bag"+i,bag.Require<Image>("emptyGear"+i).GetComponentInParent<BindingMap>(true),Profile.BagGear,i);Add("BagArtifact",bag.Require<BindingMap>("bagArtifactSlot"),Profile.BagArtifact);Add("BagExclusive",bag.Require<Image>("emptyExclusive").GetComponentInParent<BindingMap>(true),Profile.BagExclusive);
            if(all.Count!=27||all.Select(x=>x.Map).Distinct().Count()!=27||all.Count(x=>x.Map.Require<Image>("item").rectTransform!=Physical(x.Map))!=24)throw new InvalidDataException("Original27slots/24reboundcard identities changed.");return all.ToArray();
        }
        static void Center(RectTransform r)
        {
            var parent=r.parent as RectTransform;if(!parent||parent.rect.width<=0||parent.rect.height<=0||r.rect.width<=0||r.rect.height<=0)throw new InvalidDataException("Managed source owner must resolve positively.");var center=(Vector2)parent.InverseTransformPoint(r.position)-parent.rect.center;var size=r.rect.size;r.anchorMin=r.anchorMax=Vector2.one*.5f;r.sizeDelta=size;r.anchoredPosition=center;
        }
        static void ConfigureEntries(Entry[] entries)
        {
            foreach(var e in entries){if(e.Profile==Profile.Manage&&!Canonical((RectTransform)e.Map.transform))Center((RectTransform)e.Map.transform);Configure(e);}
        }
        internal static void ConfigureInventory(BindingMap map)
        {
            var root=(RectTransform)map.transform;var parent=root.parent;int sibling=root.GetSiblingIndex();var state=(root.anchorMin,root.anchorMax,root.pivot,root.anchoredPosition3D,root.sizeDelta,root.localScale,root.localRotation);var host=(RectTransform)new GameObject("SlotDesignFrame",typeof(RectTransform)).transform;host.sizeDelta=new Vector2(1920,1080);
            if(root.gameObject.scene.IsValid()&&host.gameObject.scene!=root.gameObject.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host.gameObject,root.gameObject.scene);
            var active=root.GetComponentsInChildren<Transform>(true).ToDictionary(t=>t.gameObject,t=>t.gameObject.activeSelf);
            try
            {
                root.SetParent(host,false);var view=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[]{map.gameObject});typeof(HeroInventory).GetMethod("FitInventoryLayout",Hidden).Invoke(view,new object[]{true});typeof(HeroInventory).GetMethod("FitInventoryLayout",Hidden).Invoke(view,new object[]{false});typeof(HeroInventory).GetMethod("FitEquipmentLayout",Hidden).Invoke(view,null);
                var entries=Entries(map);foreach(var e in entries)for(var t=e.Map.transform;t&&t!=host;t=t.parent)t.gameObject.SetActive(true);LayoutRebuilder.ForceRebuildLayoutImmediate(root);Canvas.ForceUpdateCanvases();ConfigureEntries(entries);
            }
            finally{foreach(var p in active)if(p.Key)p.Key.SetActive(p.Value);root.SetParent(parent,false);root.SetSiblingIndex(sibling);root.anchorMin=state.Item1;root.anchorMax=state.Item2;root.pivot=state.Item3;root.anchoredPosition3D=state.Item4;root.sizeDelta=state.Item5;root.localScale=state.Item6;root.localRotation=state.Item7;Object.DestroyImmediate(host.gameObject);}
        }
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static string Id(Object o,string path){if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(path))throw new InvalidDataException("Original local identity missing: "+path);return id.ToString(CultureInfo.InvariantCulture);}
        static string N(float f)=>f.ToString("R",CultureInfo.InvariantCulture);
        static string V(Vector2 v)=>"{x: "+N(v.x)+", y: "+N(v.y)+"}";
        static Vector2[] Values(RectTransform r)=>new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta};
        static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
        static JObject FieldsOf(Vector2[] v)=>new JObject(Fields.Select((f,i)=>new JProperty(f,V(v[i]))));
        static JObject Scalars(Vector2[] v)=>new JObject(Fields.SelectMany((f,i)=>new[]{new JProperty(f+".x",N(v[i].x)),new JProperty(f+".y",N(v[i].y))}));
        static byte[] AddOwner(byte[] input,string rootGo,string guid,string physical,string placeholder,out string mono)
        {
            string text=Encoding.UTF8.GetString(input),nl=text.Contains("\r\n")?"\r\n":"\n";if(Regex.IsMatch(text,@"(?m)^--- !u!\d+ &"+NewId+@"(?: |\r?$)"))throw new InvalidDataException("New shared owner UID collides.");var doc=Regex.Match(text,@"(?ms)^--- !u!1 &"+rootGo+@"\r?\n.*?(?=^--- !u!|\z)");var list=Regex.Match(doc.Value,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!doc.Success||!list.Success)throw new InvalidDataException("Original slot root component list missing.");text=text.Insert(doc.Index+list.Index+list.Length,"  - component: {fileID: "+NewId+"}"+nl);
            mono=string.Join(nl,new[]{"--- !u!114 &"+NewId,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+rootGo+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+guid+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  physicalItem: {fileID: "+physical+"}","  placeholder: {fileID: "+placeholder+"}","  profile: 0","  index: 0"})+nl;return Encoding.UTF8.GetBytes(text+mono);
        }
        static byte[] MergeInstances(byte[] before,JObject instances,string sourceGuid,Dictionary<string,Vector2[]> inherited)
        {
            string text=Encoding.UTF8.GetString(before),nl=text.Contains("\r\n")?"\r\n":"\n";
            foreach(var pi in instances.Properties())
            {
                var doc=Regex.Match(text,@"(?ms)^--- !u!1001 &"+pi.Name+@"\r?\n.*?(?=^--- !u!|\z)");if(!doc.Success||!doc.Value.Contains("m_SourcePrefab: {fileID: 100100000, guid: "+sourceGuid+", type: 3}"))throw new InvalidDataException("Original slot PFI/source missing.");string updated=doc.Value;var appended=new StringBuilder();
                foreach(var target in ((JObject)pi.Value["targets"]).Properties())foreach(var field in ((JObject)target.Value["fields"]).Properties())
                {
                    string name=field.Name;var rx=new Regex(@"(?m)^    - target: \{fileID: "+target.Name+", guid: "+sourceGuid+@", type: 3\}\r?\n      propertyPath: "+Regex.Escape(name)+@"\r?\n      value: ([^\r\n]*)\r?\n      objectReference: \{fileID: 0\}\r?$");var hits=rx.Matches(updated);if(hits.Count>1)throw new InvalidDataException("Duplicate original property override.");bool config=target.Name==NewId;
                    if(hits.Count==1){if(config||float.Parse(hits[0].Groups[1].Value,CultureInfo.InvariantCulture)!=target.Value["old"][name].Value<float>())throw new InvalidDataException("Original native/raw slot scalar mismatch.");var v=hits[0].Groups[1];updated=updated.Substring(0,v.Index)+(string)field.Value+updated.Substring(v.Index+v.Length);}
                    else
                    {
                        if(!config){int axis=name.EndsWith(".x",StringComparison.Ordinal)?0:1;int f=Array.IndexOf(Fields,name.Substring(0,name.Length-2));if(f<0||target.Value["old"][name].Value<float>()!=inherited[target.Name][f][axis])throw new InvalidDataException("Missing override did not match actual original shared inheritance.");}
                        appended.Append("    - target: {fileID: ").Append(target.Name).Append(", guid: ").Append(sourceGuid).Append(", type: 3}").Append(nl).Append("      propertyPath: ").Append(name).Append(nl).Append("      value: ").Append((string)field.Value).Append(nl).Append("      objectReference: {fileID: 0}").Append(nl);
                    }
                }
                var end=Regex.Match(updated,@"(?m)^    m_RemovedComponents:");if(!end.Success)throw new InvalidDataException("Original instance modification list boundary missing.");updated=updated.Insert(end.Index,appended.ToString());text=text.Substring(0,doc.Index)+updated+text.Substring(doc.Index+doc.Length);
            }return Encoding.UTF8.GetBytes(text);
        }
        [MenuItem("Tools/UI/迁移装备槽布局")]
        public static void GenerateSlotPlacements()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_SLOT_PLACE_GENERATE");if(!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use fresh absolute ASTRAL_SLOT_PLACE_GENERATE.");var paths=new[]{Slot,Hero};var before=paths.ToDictionary(p=>p,File.ReadAllBytes);var metas=paths.ToDictionary(p=>p,p=>File.ReadAllBytes(p+".meta"));var slot=AssetDatabase.LoadAssetAtPath<GameObject>(Slot).GetComponent<BindingMap>();var hero=AssetDatabase.LoadAssetAtPath<GameObject>(Hero).GetComponent<BindingMap>();var entries=Entries(hero);bool pending=!Canonical(Physical(slot));
            if(!pending)
            {
                ValidateOwner(slot,Profile.Default,0);foreach(var e in entries){ValidateOwner(e.Map,e.Profile,e.Index);if(!Canonical(Physical(e.Map))||!Canonical(e.Map.Require<Image>("placeholder").rectTransform)||e.RootTarget&&!Canonical((RectTransform)e.Map.transform))throw new InvalidDataException("Partial migrated consumer closure.");}
                Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]="AlreadyCanonicalNoAssetWriteOrImport",["sharedSHA"]=Hash(before[Slot]),["heroSHA"]=Hash(before[Hero]),["targets"]=78,["instances"]=27}.ToString());return;
            }
            if(slot.GetComponent<EquipmentSlotLayout>())throw new InvalidDataException("Partial source migration.");
            string physical=Id(Physical(slot),Slot),symbol=Id(slot.Require<Image>("placeholder").rectTransform,Slot),root=Id(slot.transform,Slot),guid=AssetDatabase.AssetPathToGUID(Slot),scriptGuid=AssetDatabase.AssetPathToGUID(Script);var inherited=new Dictionary<string,Vector2[]>{{physical,Values(Physical(slot))},{symbol,Values(slot.Require<Image>("placeholder").rectTransform)},{root,Values((RectTransform)slot.transform)}};
            var sourceChanges=new Dictionary<string,Vector2[]>();var instances=new JObject();var sharedHost=(RectTransform)new GameObject("SlotDesignFrame",typeof(RectTransform)).transform;sharedHost.sizeDelta=new Vector2(1920,1080);GameObject sharedPreview=null,heroPreview=null;
            try
            {
                sharedPreview=Object.Instantiate(slot.gameObject,sharedHost,false);ConfigureDefault(sharedPreview.GetComponent<BindingMap>());sourceChanges[physical]=Values(Physical(sharedPreview.GetComponent<BindingMap>()));
                sharedHost.gameObject.SetActive(false);heroPreview=Object.Instantiate(hero.gameObject,sharedHost,false);foreach(var b in heroPreview.GetComponentsInChildren<Behaviour>(true))if(b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").Contains("Spine"))b.enabled=false;foreach(var ps in heroPreview.GetComponentsInChildren<ParticleSystem>(true)){var main=ps.main;main.playOnAwake=false;}ConfigureInventory(heroPreview.GetComponent<BindingMap>());var planned=Entries(heroPreview.GetComponent<BindingMap>()).ToDictionary(e=>e.Key);
                foreach(var e in entries)
                {
                    string pi=Id(PrefabUtility.GetPrefabInstanceHandle(e.Map.gameObject),Hero);var targets=new JObject();var n=planned[e.Key];var oldRoles=new[]{Physical(e.Map),e.Map.Require<Image>("placeholder").rectTransform,(RectTransform)e.Map.transform};var newRoles=new[]{Physical(n.Map),n.Map.Require<Image>("placeholder").rectTransform,(RectTransform)n.Map.transform};
                    for(int i=0;i<(e.RootTarget?3:2);i++){string target=i==0?physical:i==1?symbol:root;var old=Values(oldRoles[i]);var now=Values(newRoles[i]);if(!Canonical(newRoles[i])||newRoles[i].rect.width<=0||newRoles[i].rect.height<=0)throw new InvalidDataException("Positive original slot role design not resolved.");targets[target]=new JObject{["fields"]=Scalars(now),["old"]=Scalars(old)};}
                    targets[NewId]=new JObject{["fields"]=new JObject{["profile"]=((int)e.Profile).ToString(CultureInfo.InvariantCulture),["index"]=e.Index.ToString(CultureInfo.InvariantCulture)}};instances[pi]=new JObject{["role"]=e.Key,["targets"]=targets};
                }
            }
            finally{if(sharedPreview)Object.DestroyImmediate(sharedPreview);if(heroPreview)Object.DestroyImmediate(heroPreview);Object.DestroyImmediate(sharedHost.gameObject);}
            if(instances.Count!=27||instances.Properties().Sum(p=>((JObject)p.Value["targets"]).Count-1)!=77)throw new InvalidDataException("Exact78/27closure changed.");string mono;var slotAfter=AddOwner(EnhanceLayoutAuthor.MergeRects(before[Slot],sourceChanges),Id(slot.gameObject,Slot),scriptGuid,physical,symbol,out mono);var heroAfter=MergeInstances(before[Hero],instances,guid,inherited);var after=new Dictionary<string,byte[]>{{Slot,slotAfter},{Hero,heroAfter}};Directory.CreateDirectory(output);
            foreach(var p in paths){string name=p==Slot?"Slot":"Hero";File.WriteAllBytes(Path.Combine(output,"Before"+name+".prefab"),before[p]);File.WriteAllBytes(Path.Combine(output,"Before"+name+".prefab.meta"),metas[p]);File.WriteAllBytes(Path.Combine(output,"Candidate"+name+".prefab"),after[p]);}File.WriteAllText(Path.Combine(output,"Commands.json"),new JObject{["sharedRects"]=new JObject(sourceChanges.Select(p=>new JProperty(p.Key,FieldsOf(p.Value)))),["rootGameObject"]=Id(slot.gameObject,Slot),["sourceGuid"]=guid,["newComponent"]=NewId,["componentDocument"]=mono,["scriptGuid"]=scriptGuid,["instances"]=instances}.ToString());var written=new List<string>();
            try
            {
                foreach(string p in paths)if(!File.ReadAllBytes(p).SequenceEqual(before[p])||!File.ReadAllBytes(p+".meta").SequenceEqual(metas[p]))throw new IOException("Slot sources changed during planning.");foreach(string p in paths){File.WriteAllBytes(p,after[p]);written.Add(p);AssetDatabase.ImportAsset(p,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);}
                foreach(string p in paths)if(!File.ReadAllBytes(p).SequenceEqual(after[p])||!File.ReadAllBytes(p+".meta").SequenceEqual(metas[p]))throw new InvalidDataException("Import exceeded original78role/oneowner/profile override closure.");ValidateOwner(AssetDatabase.LoadAssetAtPath<GameObject>(Slot).GetComponent<BindingMap>(),Profile.Default,0);var actual=Entries(AssetDatabase.LoadAssetAtPath<GameObject>(Hero).GetComponent<BindingMap>());foreach(var e in actual){ValidateOwner(e.Map,e.Profile,e.Index);foreach(var r in new[]{Physical(e.Map),e.Map.Require<Image>("placeholder").rectTransform})if(!Canonical(r))throw new InvalidDataException("Consumer inner role noncanonical.");if(e.RootTarget&&!Canonical((RectTransform)e.Map.transform))throw new InvalidDataException("Consumer placement noncanonical.");}
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["sharedBeforeSHA"]=Hash(before[Slot]),["sharedSHA"]=Hash(slotAfter),["heroBeforeSHA"]=Hash(before[Hero]),["heroSHA"]=Hash(heroAfter),["targets"]=78,["instances"]=27,["newMonoDocuments"]=1,["boundary"]="Common1physicalRTfourvectors+RootGO1componentref+1newownerMono. Hero27originalPFImodifications only77originalRTfourvectors and27profile/index pairs. AlloldUIDs/Map/reboundCard.icon/4standardGearroots/NativeARF/Badge/AHL/otherraw/meta preserved. NoSave/newGO/nativebusiness/audio changes."}.ToString());
            }
            catch{foreach(string p in written){File.WriteAllBytes(p,before[p]);File.WriteAllBytes(p+".meta",metas[p]);AssetDatabase.ImportAsset(p,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);}throw;}
        }
        static void ValidateOwner(BindingMap map,Profile profile,int index)
        {
            var owner=map.GetComponent<EquipmentSlotLayout>();if(!owner||map.GetComponents<EquipmentSlotLayout>().Length!=1)throw new InvalidDataException("Unique inherited owner missing.");var data=new SerializedObject(owner);if(data.FindProperty("physicalItem").objectReferenceValue!=Physical(map)||data.FindProperty("placeholder").objectReferenceValue!=map.Require<Image>("placeholder").rectTransform||data.FindProperty("profile").intValue!=(int)profile||data.FindProperty("index").intValue!=index)throw new InvalidDataException("Original physical refs/profile closure changed.");
        }
    }
}
