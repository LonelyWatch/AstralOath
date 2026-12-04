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
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class ResponsiveAuthor
    {
        const string Home="Assets/Game/Modules/Home/Res/Prefab/",Arena="Assets/Game/Modules/Arena/Res/Prefab/";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        static readonly BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        sealed class Role { internal string Key;internal GameButton Button;internal RectTransform Rect=>(RectTransform)Button.transform; }
        static GameButton NativeAwake(BindingMap map)
        {
            var potion=map.Require<GameButton>("awakenSubmit");var parent=potion.transform.parent;
            var bound=Enumerable.Range(0,6).Select(i=>map.Require<GameButton>("node"+i)).Append(potion).ToArray();
            if(bound.Any(button=>button.transform.parent!=parent))throw new InvalidDataException("Awakening roles escaped their original native page.");
            var buttons=parent.GetComponentsInChildren<GameButton>(true).Where(button=>button.transform.parent==parent).ToArray();
            var native=buttons.Except(bound).ToArray();if(buttons.Length!=8||native.Length!=1||native[0].interactable)throw new InvalidDataException("Original unavailable awakening action is not uniquely recoverable.");return native[0];
        }
        static Role[] Resolve(string path,BindingMap map)
        {
            var result=new List<Role>();void Add(BindingMap owner,string prefix,params string[] keys){foreach(string key in keys)result.Add(new Role{Key=prefix+key,Button=owner.Require<GameButton>(key)});}
            if(path==Home+"EquipmentEnhancement.prefab")Add(map,"",new[]{"clear","submit","auto","powderOnly"}.Concat(Enumerable.Range(1,5).Select(i=>"auto"+(i*3))).ToArray());
            else if(path==Home+"SingleSlotEquipment.prefab")Add(map,"","unequip","equip","currentEnhance","candidateEnhance");
            else if(path==Arena+"ArenaDirectory.prefab"){Add(map,"","create","submitSearch");Add(map.Require<GameObject>("row").GetComponent<BindingMap>(),"row/","join");}
            else if(path==Arena+"ArenaPasswordEntry.prefab")Add(map,"","confirm");
            else if(path==Arena+"ArenaTower.prefab")Add(map,"","shop","challenge");
            else if(path==Home+"HeroInventory.prefab")
            {
                var growth=map.Require<BindingMap>("growth");Add(growth,"growth/","clear","autofill","submit","awakenSubmit","skillSubmit");result.Add(new Role{Key="growth/nativeAwaken",Button=NativeAwake(growth)});
                Add(map.Require<BindingMap>("bagGrowth"),"bag/","retry","use","sell");
                Add(map.Require<BindingMap>("gearBrowser").Require<BindingMap>("bagPane"),"gear/","review","remove","apply","enhance");
                Add(map.Require<BindingMap>("artifactHeroEquipment"),"artifact/","sort","retry","training","equip","unequip","rotate");Add(map.Require<BindingMap>("artifactEnhancement"),"enhance/","submit");
            }
            else throw new InvalidDataException("Unknown responsive button owner.");
            if(result.Select(role=>role.Rect).Distinct().Count()!=result.Count)throw new InvalidDataException("Responsive button roles overlap.");return result.ToArray();
        }
        static void ConfigureGrowth(BindingMap map)
        {
            void Group(GrowthActionLayout.Part part,params GameButton[] buttons)
            {
                var parent=buttons[0].transform.parent;var owner=parent.GetComponent<GrowthActionLayout>()??parent.gameObject.AddComponent<GrowthActionLayout>();owner.Configure(part,buttons);
            }
            Group(GrowthActionLayout.Part.Training,map.Require<GameButton>("clear"),map.Require<GameButton>("autofill"),map.Require<GameButton>("submit"));
            Group(GrowthActionLayout.Part.Awakening,NativeAwake(map),map.Require<GameButton>("awakenSubmit"));
            var skill=map.Require<GameButton>("skillSubmit");var column=(RectTransform)skill.transform.parent;var fitter=column.GetComponent<AspectRatioFitter>();
            if(!fitter||fitter.aspectMode!=AspectRatioFitter.AspectMode.HeightControlsWidth)throw new InvalidDataException("Skill action must retain its actual native height-controlled column.");
            var chain=new List<Transform>();for(Transform parent=column;parent;parent=parent.parent)chain.Add(parent);var active=chain.ToDictionary(parent=>parent,parent=>parent.gameObject.activeSelf);
            try
            {
                foreach(var parent in chain.AsEnumerable().Reverse())parent.gameObject.SetActive(true);
                Canvas.ForceUpdateCanvases();
                if(column.rect.height<=0||Mathf.Abs(column.rect.width-column.rect.height*fitter.aspectRatio)>.003f)throw new InvalidDataException("Native skill ARF must settle its actual dimensions before action authoring.");
                Group(GrowthActionLayout.Part.Skill,skill);
            }
            finally{foreach(var parent in chain)parent.gameObject.SetActive(active[parent]);}
        }
        static void Configure(string path,BindingMap map)
        {
            WithReference(map.gameObject,()=>
            {
                if(path==Home+"EquipmentEnhancement.prefab")map.GetComponent<EnhanceMatLayout>().SetLayoutHorizontal();
                else if(path==Home+"SingleSlotEquipment.prefab")map.GetComponent<SingleSlotLayout>().SetLayoutHorizontal();
                else if(path==Arena+"ArenaDirectory.prefab")map.GetComponent<DirectoryLayout>().SetLayoutHorizontal();
                else if(path==Arena+"ArenaPasswordEntry.prefab")foreach(var owner in map.GetComponentsInChildren<ArenaDialogLayout>(true))owner.SetLayoutHorizontal();
                else if(path==Arena+"ArenaTower.prefab")map.GetComponent<TowerPanelLayout>().SetLayoutHorizontal();
                else if(path==Home+"HeroInventory.prefab")
                {
                    var view=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[]{map.gameObject});
                    typeof(HeroInventory).GetMethod("FitInventoryLayout",Hidden).Invoke(view,new object[]{true});typeof(HeroInventory).GetMethod("FitEquipmentLayout",Hidden).Invoke(view,null);
                    ConfigureGrowth(map.Require<BindingMap>("growth"));
                    var artifact=map.Require<BindingMap>("artifactHeroEquipment");artifact.Require<GameObject>("picker").GetComponent<ArtifactEquipLayout>().SetLayoutHorizontal();map.Require<BindingMap>("artifactEnhancement").GetComponent<ArtifactUpLayout>().SetLayoutHorizontal();
                }
                else throw new InvalidDataException("Unknown responsive authoring page.");
                foreach(var role in Resolve(path,map))
                {
                    if(!Standard(role.Rect))throw new InvalidDataException("Responsive layout did not publish its original role: "+role.Key);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(role.Rect);
                }
            });
        }
        public static void ConfigureEnhancement(BindingMap map)=>Configure(Home+"EquipmentEnhancement.prefab",map);
        public static void ConfigureSingle(BindingMap map)=>Configure(Home+"SingleSlotEquipment.prefab",map);
        public static void ConfigureDirectory(BindingMap map)=>Configure(Arena+"ArenaDirectory.prefab",map);
        public static void ConfigurePassword(BindingMap map)=>Configure(Arena+"ArenaPasswordEntry.prefab",map);
        public static void ConfigureTower(BindingMap map)=>Configure(Arena+"ArenaTower.prefab",map);
        public static void ConfigureHero(BindingMap map)=>Configure(Home+"HeroInventory.prefab",map);
        static bool Standard(RectTransform rect)=>new[]{rect.anchorMin.x,rect.anchorMin.y,rect.anchorMax.x,rect.anchorMax.y}.All(value=>value==0||value==.5f||value==1);
        static void WithReference(GameObject root,Action action)
        {
            var rect=(RectTransform)root.transform;var parent=rect.parent;int sibling=rect.GetSiblingIndex();var original=(rect.anchorMin,rect.anchorMax,rect.pivot,rect.anchoredPosition3D,rect.sizeDelta,rect.localScale,rect.localRotation);
            var reference=new GameObject("ActionReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);if(root.scene.IsValid()&&reference.scene!=root.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(reference,root.scene);
            try{rect.SetParent(reference.transform,false);action();}
            finally{rect.SetParent(parent,false);rect.SetSiblingIndex(sibling);rect.anchorMin=original.Item1;rect.anchorMax=original.Item2;rect.pivot=original.Item3;rect.anchoredPosition3D=original.Item4;rect.sizeDelta=original.Item5;rect.localScale=original.Item6;rect.localRotation=original.Item7;Object.DestroyImmediate(reference);}
        }
        static string Document(string text,string id)
        {
            var matches=Regex.Matches(text,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(matches.Count!=1)throw new InvalidDataException("Responsive original raw identity missing or ambiguous: "+id);return matches[0].Value;
        }
        static string Local(Object value,string path)
        {
            var source=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(value,path);if(!source&&AssetDatabase.GetAssetPath(value)==path)source=value;
            if(!source||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(path))throw new InvalidDataException("Responsive original persistent alias missing.");return id.ToString(CultureInfo.InvariantCulture);
        }
        static JObject Plan(Role role,string path,string raw)
        {
            string alias=Document(raw,Local(role.Rect,path));var instance=Regex.Match(alias,@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$");if(!instance.Success||instance.Groups[1].Value=="0")throw new InvalidDataException("Responsive button must retain its original nested source instance: "+role.Key);
            string doc=Document(raw,instance.Groups[1].Value);var source=Regex.Match(doc,@"(?m)^  m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}\r?$");if(!source.Success)throw new InvalidDataException("Responsive button source pairing missing.");var target=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(role.Rect,AssetDatabase.GUIDToAssetPath(source.Groups[1].Value));
            if(!target||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target,out string guid,out long id)||guid!=source.Groups[1].Value)throw new InvalidDataException("Responsive button source-specific Rect identity missing.");return new JObject{["role"]=role.Key,["instance"]=instance.Groups[1].Value,["guid"]=guid,["target"]=id.ToString(CultureInfo.InvariantCulture)};
        }
        static JObject Fields(RectTransform rect)
        {
            var result=new JObject();void Add(string name,Vector2 value){result[name+".x"]=value.x.ToString("R",CultureInfo.InvariantCulture);result[name+".y"]=value.y.ToString("R",CultureInfo.InvariantCulture);}Add("m_AnchorMin",rect.anchorMin);Add("m_AnchorMax",rect.anchorMax);Add("m_AnchoredPosition",rect.anchoredPosition);Add("m_SizeDelta",rect.sizeDelta);return result;
        }
        static string[] Expected(string path)
        {
            // Original source-specific instance identities are guards, not layout data.
            if(path==Arena+"ArenaPasswordEntry.prefab")return new[]{"1796903564965162082"};
            if(path==Arena+"ArenaDirectory.prefab")return new[]{"3487221346620448637","4923978257871199273","8557545000211473508"};
            if(path==Arena+"ArenaTower.prefab")return new[]{"6288248522981053143","7770934357501590387"};
            if(path==Home+"EquipmentEnhancement.prefab")return new[]{"2404458677349458057","3309268972914835743","3822172378416361717","5150667029727768278","5254214680992745412","7549341787896099090","8707374061845042896","9035035850689745740","9186656218807492266"};
            if(path==Home+"HeroInventory.prefab")return new[]{"103993229203719544","1183295253773059964","1625142104968629488","1968586861054243401","2576363498171980727","266679173212817567","2811356351622711369","2940542448445379468","3102485329385914890","3458447734535335965","4191330279565686847","4556699843213479553","4614677877915253988","4799677186820750995","5386511468626105882","5715198575591885647","6233784253372648217","7451048030278714360","8522867845948005086","8879520826494180737"};
            if(path==Home+"SingleSlotEquipment.prefab")return new[]{"2563185752005399159","3984910396298972617","7907840046732027540","8697982463006381835"};
            throw new InvalidDataException("Unknown responsive original source scope.");
        }
        static byte[] AppendGrowth(byte[] original,GameObject clone,string path,out JArray receipts)
        {
            string script=AssetDatabase.AssetPathToGUID("Assets/Game/Common/GrowthActionLayout.cs");receipts=new JArray();var owners=clone.GetComponentsInChildren<GrowthActionLayout>(true);if(owners.Length!=3)throw new InvalidDataException("Growth requires its3 original surfaces, no per-button owner.");
            foreach(var owner in owners)
            {
                var serialized=new SerializedObject(owner);int part=serialized.FindProperty("part").enumValueIndex;var actions=serialized.FindProperty("actions");var refs=new JArray();for(int i=0;i<actions.arraySize;i++)refs.Add(Local(actions.GetArrayElementAtIndex(i).objectReferenceValue,path));
                receipts.Add(new JObject{["part"]=part,["component"]=(9217422721735358100L+part).ToString(CultureInfo.InvariantCulture),["ownerGameObject"]=Local(owner.gameObject,path),["script"]=script,["originalRectAliases"]=refs});
            }
            return MergeGrowth(original,receipts);
        }
        internal static byte[] MergeGrowth(byte[] original,JArray groups)
        {
            string text=Utf8.GetString(original),newline=text.Contains("\r\n")?"\r\n":"\n";if(groups.Count!=3)throw new InvalidDataException("Growth requires exactly3 original semantic surfaces.");var parts=new HashSet<int>();var owners=new HashSet<string>();
            foreach(var group in groups)
            {
                int part=(int)group["part"];string id=(string)group["component"],go=(string)group["ownerGameObject"],script=(string)group["script"];string[] refs=((JArray)group["originalRectAliases"]).Values<string>().ToArray();
                if(part<0||part>2||!parts.Add(part)||!owners.Add(go)||id!=(9217422721735358100L+part).ToString(CultureInfo.InvariantCulture)||!Regex.IsMatch(go,@"\A-?\d+\z")||!Regex.IsMatch(script,@"\A[a-f0-9]{32}\z")||refs.Length!=(part==0?3:part==1?2:1)||refs.Distinct().Count()!=refs.Length)throw new InvalidDataException("Growth semantic identity/reference closure changed.");
                foreach(string target in refs)if(!Regex.IsMatch(target,@"\A-?\d+\z")||!Document(text,target).StartsWith("--- !u!224 &",StringComparison.Ordinal))throw new InvalidDataException("Growth must use original Rect aliases; no invented nested references.");
                string doc=Document(text,go);if(!doc.StartsWith("--- !u!1 &",StringComparison.Ordinal)||doc.StartsWith("--- !u!1 &"+go+" stripped",StringComparison.Ordinal))throw new InvalidDataException("Growth owner must retain an original local GameObject.");var list=Regex.Match(doc,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!list.Success)throw new InvalidDataException("Growth original component list missing.");
                string component=string.Join(newline,new[]{"--- !u!114 &"+id,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+go+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+script+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  part: "+part,"  actions:"}.Concat(refs.Select(target=>"  - {fileID: "+target+"}")).Append(""));
                string reference="  - component: {fileID: "+id+"}"+newline;bool exists=Regex.IsMatch(text,@"(?m)^--- !u!\d+ &"+id+@"(?: stripped)?\r?$");
                if(exists){if(Document(text,id)!=component||Regex.Matches(list.Value,Regex.Escape(reference)).Count!=1)throw new InvalidDataException("Existing growth component identity/fields changed.");continue;}
                if(list.Value.Contains(reference))throw new InvalidDataException("Growth component reference has no original document.");text=text.Replace(doc,doc.Insert(list.Index+list.Length,reference))+component;
            }
            return Utf8.GetBytes(text);
        }
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_RESPONSE_AUTHOR_QA");if(string.IsNullOrWhiteSpace(output)||!Path.GetFullPath(output).Replace('\\','/').StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||output.Replace('\\','/').IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidDataException("Use an explicit D artifacts directory for responsive action diagnostics.");output=Path.Combine(output,"Response"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture));Directory.CreateDirectory(output);
            string[] paths={Home+"EquipmentEnhancement.prefab",Home+"SingleSlotEquipment.prefab",Home+"HeroInventory.prefab",Arena+"ArenaDirectory.prefab",Arena+"ArenaPasswordEntry.prefab",Arena+"ArenaTower.prefab"};var originals=paths.ToDictionary(path=>path,File.ReadAllBytes);var metas=paths.ToDictionary(path=>path,path=>File.ReadAllBytes(path+".meta"));var candidates=new Dictionary<string,byte[]>();var receipts=new JArray();
            foreach(string path in paths)
            {
                byte[] before=originals[path];var source=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(!source)throw new FileNotFoundException(path);var commands=Resolve(path,source.GetComponent<BindingMap>()).Select(role=>Plan(role,path,Utf8.GetString(before))).ToArray();if(!commands.Select(command=>(string)command["instance"]).OrderBy(id=>id).SequenceEqual(Expected(path).OrderBy(id=>id)))throw new InvalidDataException("Responsive original role/source instance scope changed: "+path);
                var clone=(GameObject)PrefabUtility.InstantiatePrefab(source);try
                {
                    Configure(path,clone.GetComponent<BindingMap>());var roles=Resolve(path,clone.GetComponent<BindingMap>()).ToDictionary(role=>role.Key);var plan=new JArray();foreach(var command in commands){command["values"]=Fields(roles[(string)command["role"]].Rect);plan.Add(command);}byte[] merged=ReviewPlaceAuthor.Merge(before,plan);if(!ReviewPlaceAuthor.Merge(merged,plan).SequenceEqual(merged))throw new InvalidDataException("Responsive exact PI merge is not idempotent.");JArray growth=new JArray();if(path==Home+"HeroInventory.prefab")merged=AppendGrowth(merged,clone,path,out growth);candidates.Add(path,merged);receipts.Add(new JObject{["asset"]=path,["beforeSHA256"]=Hash(before),["candidateSHA256"]=Hash(merged),["metaSHA256"]=Hash(metas[path]),["commands"]=plan,["growthOwners"]=growth});
                }
                finally{Object.DestroyImmediate(clone);}
            }
            for(int i=0;i<paths.Length;i++){string path=paths[i];File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab"),originals[path]);File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab.meta"),metas[path]);File.WriteAllBytes(Path.Combine(output,"Candidate"+i+".prefab"),candidates[path]);}File.WriteAllText(Path.Combine(output,"Plan.json"),new JObject{["paths"]=new JArray(paths),["receipts"]=receipts,["scope"]="39 original PI root Rects8axes,6 source assets; Hero additionally3 existing growth surface GO component refs and3 exact GrowthActionLayout docs referencing only existing Rect aliases. No new GO/carrier/alias, native/other component fields, old doc order, map, pivot/scale/rotation, meta/style or business mutation."}.ToString());
            try
            {
                foreach(string path in paths)if(!File.ReadAllBytes(path).SequenceEqual(originals[path])||!File.ReadAllBytes(path+".meta").SequenceEqual(metas[path]))throw new IOException("Responsive source changed during planning: "+path);
                AssetDatabase.StartAssetEditing();try{foreach(string path in paths)File.WriteAllBytes(path,candidates[path]);}finally{AssetDatabase.StopAssetEditing();}foreach(string path in paths)AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                foreach(string path in paths)if(!File.ReadAllBytes(path).SequenceEqual(candidates[path])||!File.ReadAllBytes(path+".meta").SequenceEqual(metas[path]))throw new InvalidDataException("Responsive import exceeded exact raw/meta scope: "+path);
            }
            catch(Exception operation)
            {
                var failures=new List<Exception>();foreach(string path in paths)try{File.WriteAllBytes(path,originals[path]);File.WriteAllBytes(path+".meta",metas[path]);}catch(Exception error){failures.Add(error);}foreach(string path in paths)try{AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){failures.Add(error);}foreach(string path in paths)try{if(!File.ReadAllBytes(path).SequenceEqual(originals[path]))File.WriteAllBytes(path,originals[path]);if(!File.ReadAllBytes(path+".meta").SequenceEqual(metas[path]))File.WriteAllBytes(path+".meta",metas[path]);}catch(Exception error){failures.Add(error);}if(failures.Count!=0)throw new AggregateException("Responsive migration and exact rollback failed.",new[]{operation}.Concat(failures));throw;
            }
        }
        static string Hash(byte[] bytes){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    }
}
