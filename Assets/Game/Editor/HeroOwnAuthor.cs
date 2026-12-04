using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class HeroOwnAuthor
    {
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string RootOwner="9027310000000000001",EquipmentOwner="9027310000000000002",PotionOwner="9027310000000000003";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        static RectTransform Field(BindingMap map,string key)
        {var value=map.Require<Object>(key);return (RectTransform)(value is GameObject go?go.transform:((Component)value).transform);}
        static RectTransform Child(Transform parent,string path)
        {var rect=parent.Find(NodeLabel.Path(path)) as RectTransform;if(!rect)throw new InvalidDataException("Original Hero role missing: "+path);return rect;}
        static RectTransform[] Resolve(BindingMap map)
        {
            var gear=map.Require<BindingMap>("gearBrowser");var artifact=map.Require<BindingMap>("artifactHeroEquipment");var growth=map.Require<BindingMap>("growth");var potion=map.Require<BindingMap>("bagPotionPicker");var body=artifact.Require<GameText>("popupBody").rectTransform;var painting=artifact.Require<GameObject>("painting").transform;
            var values=new RectTransform[27];void Put(HeroOwnLayout.Role role,RectTransform rect)=>values[(int)role]=rect;
            Put(HeroOwnLayout.Role.Resources,(RectTransform)gear.Require<Image>("icon_weapon").transform.parent);
            Put(HeroOwnLayout.Role.Browser,Field(map,"artifactBrowser"));Put(HeroOwnLayout.Role.PickerTitle,Field(map,"artifactPickerTitle"));Put(HeroOwnLayout.Role.Status,Field(map,"artifactStatus"));Put(HeroOwnLayout.Role.List,Field(map,"artifactItems"));Put(HeroOwnLayout.Role.Close,Field(map,"artifactPickerClose"));Put(HeroOwnLayout.Role.Retry,Field(map,"artifactRetry"));Put(HeroOwnLayout.Role.RetryCaption,Field(map,"artifactRetryLabel"));
            Put(HeroOwnLayout.Role.PaintTitle,Field(artifact,"paintingTitle"));Put(HeroOwnLayout.Role.GestureIcon,Child(painting,"Gesture help icon"));Put(HeroOwnLayout.Role.Gestures,Field(artifact,"gestures"));Put(HeroOwnLayout.Role.PaintHeader,(RectTransform)artifact.Require<GameButton>("paintBack").transform.parent);Put(HeroOwnLayout.Role.Painting,artifact.Require<Image>("paintingImage").rectTransform);Put(HeroOwnLayout.Role.RotateGlyph,Child(artifact.Require<GameButton>("rotate").transform,"Rotate"));Put(HeroOwnLayout.Role.GestureHelp,Child(painting,"Painting gesture help"));
            Put(HeroOwnLayout.Role.DescriptionViewport,(RectTransform)body.parent);Put(HeroOwnLayout.Role.Description,body);Put(HeroOwnLayout.Role.Dialog,(RectTransform)body.parent.parent.parent);Put(HeroOwnLayout.Role.DismissHint,Field(artifact,"dismissHint"));
            Put(HeroOwnLayout.Role.Portrait,growth.Require<RectTransform>("artLayer"));var page=growth.Require<GameObject>("page").transform;Put(HeroOwnLayout.Role.LeftShade,Child(page,"SourceVignettes/LeftNativeStage/LeftSourceShade"));Put(HeroOwnLayout.Role.HeaderGlow,Child(page,"SourceVignettes/HeaderNativeStage/GrowthHeaderGlow"));Put(HeroOwnLayout.Role.FootShade,Child(page,"FootShade"));Put(HeroOwnLayout.Role.PotionHint,Child(potion.transform,"Outside close hint"));
            Put(HeroOwnLayout.Role.LightOffering,(RectTransform)growth.Require<RawImage>("potionLight").transform.parent);Put(HeroOwnLayout.Role.BloomOffering,(RectTransform)growth.Require<Image>("promotionIcon").transform.parent);Put(HeroOwnLayout.Role.GrowthCard,(RectTransform)map.Require<BindingMap>("bagGrowth").Require<BindingMap>("item").transform);
            if(values.Any(value=>!value)||values.Distinct().Count()!=27)throw new InvalidDataException("Hero page roles are not exactly27 distinct original Rects.");return values;
        }
        static HeroChoiceLayout Choice(BindingMap map,bool equipment)
        {
            var template=equipment?map.Require<BindingMap>("gearBrowser").Require<GameObject>("targetTemplate").GetComponent<BindingMap>():map.Require<BindingMap>("bagPotionPicker").Require<BindingMap>("tile");var rect=equipment?template.Require<GameText>("title").rectTransform:(RectTransform)template.Require<BindingMap>("avatar").transform;var owner=template.GetComponent<HeroChoiceLayout>();if(!owner)owner=template.gameObject.AddComponent<HeroChoiceLayout>();owner.Configure(equipment?HeroChoiceLayout.Kind.Equipment:HeroChoiceLayout.Kind.Potion,rect);return owner;
        }
        internal static void ConfigureNew(BindingMap map)
        {
            EnhanceLayoutAuthor.WithFrame((RectTransform)map.transform,()=>Configure(map));
        }
        static HeroOwnLayout Configure(BindingMap map)
        {
            var roles=Resolve(map);var equipment=Choice(map,true);var potion=Choice(map,false);var owner=map.GetComponent<HeroOwnLayout>();if(!owner)owner=map.gameObject.AddComponent<HeroOwnLayout>();owner.Configure(roles,equipment,potion);
            // These two saved caches have explicit native Binder writers. Runtime Refresh
            // supplies the real full-window/picker frame and responsive list insets.
            AvatarPlaceAuthor.CenterFixed(roles[(int)HeroOwnLayout.Role.Browser]);AvatarPlaceAuthor.CenterFixed(roles[(int)HeroOwnLayout.Role.List]);
            return owner;
        }
        static RectTransform[] Targets(HeroOwnLayout owner)=>owner.Roles.Concat(new[]{(RectTransform)owner.EquipmentChoice.transform,owner.EquipmentChoice.Member,(RectTransform)owner.PotionChoice.transform,owner.PotionChoice.Member}).ToArray();
        static string Local(Object value)
        {
            var original=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(value,Hero);if(!original&&AssetDatabase.GetAssetPath(value)==Hero)original=value;if(!original||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id)||guid!=NameAssetDb.AssetPathToGUID(Hero))throw new InvalidDataException("Original Hero local alias missing: "+value.name);return id.ToString(CultureInfo.InvariantCulture);
        }
        static string Doc(string raw,string id)
        {var found=Regex.Matches(raw,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(found.Count!=1)throw new InvalidDataException("Missing/duplicate original Hero document: "+id);return found[0].Value;}
        static JObject InstancePlan(RectTransform rect,string raw)
        {
            string alias=Doc(raw,Local(rect));string instance=Regex.Match(alias,@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$").Groups[1].Value;string pfi=Doc(raw,instance);string guid=Regex.Match(pfi,@"(?m)^  m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}\r?$").Groups[1].Value;string origin=Regex.Match(alias,@"(?m)^  m_CorrespondingSourceObject: \{fileID: (-?\d+), guid: "+guid+@", type: 3\}\r?$").Groups[1].Value;if(guid==""||origin=="")throw new InvalidDataException("Hero exact nested source/alias pairing missing.");var values=new JObject();var pairs=Vectors(rect);string[] fields={"m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta"};for(int i=0;i<4;i++){values[fields[i]+".x"]=pairs[i].x.ToString("R",CultureInfo.InvariantCulture);values[fields[i]+".y"]=pairs[i].y.ToString("R",CultureInfo.InvariantCulture);}return new JObject{["instance"]=instance,["guid"]=guid,["target"]=origin,["values"]=values};
        }
        static Vector2[] Vectors(RectTransform rect)=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta};
        static JObject ComponentPlan(string id,Component owner,string script,string fields)
        {return new JObject{["id"]=id,["gameObject"]=Local(owner.gameObject),["script"]=NameAssetDb.AssetPathToGUID(script),["fields"]=fields};}
        static JObject[] Components(HeroOwnLayout owner)
        {
            var fields=new StringBuilder("  roles:\n");foreach(var rect in owner.Roles)fields.Append("  - {fileID: ").Append(Local(rect)).Append("}\n");fields.Append("  equipmentChoice: {fileID: ").Append(EquipmentOwner).Append("}\n  potionChoice: {fileID: ").Append(PotionOwner).Append("}\n");
            JObject ChoicePlan(HeroChoiceLayout choice,string id)=>ComponentPlan(id,choice,"Assets/Game/Common/HeroChoiceLayout.cs","  kind: "+(int)choice.Style+"\n  member: {fileID: "+Local(choice.Member)+"}\n");
            return new[]{ComponentPlan(RootOwner,owner,"Assets/Game/Common/HeroOwnLayout.cs",fields.ToString()),ChoicePlan(owner.EquipmentChoice,EquipmentOwner),ChoicePlan(owner.PotionChoice,PotionOwner)};
        }
        internal static byte[] AddComponents(byte[] bytes,JArray plans)
        {
            string text=Utf8.GetString(bytes),nl=text.Contains("\r\n")?"\r\n":"\n";if(plans.Count!=3||plans.Select(p=>(string)p["id"]).Distinct().Count()!=3)throw new InvalidDataException("Hero migration needs exactly3 named new owners.");
            foreach(var plan in plans)
            {
                string id=(string)plan["id"],go=(string)plan["gameObject"],script=(string)plan["script"],fields=(string)plan["fields"];if(!new[]{RootOwner,EquipmentOwner,PotionOwner}.Contains(id)||!Regex.IsMatch(go,@"\A\d+\z")||!Regex.IsMatch(script,@"\A[a-f0-9]{32}\z")||!fields.EndsWith("\n",StringComparison.Ordinal))throw new InvalidDataException("Hero new owner identity/schema invalid.");
                string header="--- !u!114 &"+id+"\nMonoBehaviour:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n  m_GameObject: {fileID: "+go+"}\n  m_Enabled: 1\n  m_EditorHideFlags: 0\n  m_Script: {fileID: 11500000, guid: "+script+", type: 3}\n  m_Name: \n  m_EditorClassIdentifier: \n"+fields;string document=header.Replace("\n",nl);
                var existing=Regex.Matches(text,@"(?ms)^--- !u!\d+ &"+id+@"(?: stripped)?\r?\n.*?(?=^---|\z)");string gameObject=Doc(text,go);if(!gameObject.StartsWith("--- !u!1 &"+go+nl,StringComparison.Ordinal))throw new InvalidDataException("Hero owner must attach to an original concrete GameObject.");string reference="  - component: {fileID: "+id+"}"+nl;
                if(existing.Count!=0){if(existing.Count!=1||existing[0].Value!=document||Regex.Matches(gameObject,Regex.Escape(reference)).Count!=1)throw new InvalidDataException("Hero existing owner changed.");continue;}
                if(gameObject.Contains(reference))throw new InvalidDataException("Hero dangling component reference.");var list=Regex.Matches(gameObject,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(list.Count!=1)throw new InvalidDataException("Hero original component list missing/duplicate.");string changed=gameObject.Insert(list[0].Index+list[0].Length,reference);text=text.Replace(gameObject,changed);if(!text.EndsWith(nl,StringComparison.Ordinal))throw new InvalidDataException("Hero raw final newline changed.");text+=document;
            }
            return Utf8.GetBytes(text);
        }
        [MenuItem("Tools/游戏主页/更新英雄剩余页面布局")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_HERO_OWN_GEN");if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use fresh absolute ASTRAL_HERO_OWN_GEN.");Directory.CreateDirectory(output);var paths=NameAssetDb.GetDependencies(Hero).Where(p=>p.StartsWith("Assets/Game/",StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.Ordinal)).Append(Hero).Distinct();var before=paths.SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,File.ReadAllBytes);var errors=new List<string>();Application.LogCallback observe=(message,stack,type)=>{if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);};Application.logMessageReceived+=observe;
            try
            {
                File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),before[Hero]);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),before[Hero+".meta"]);string raw=Utf8.GetString(before[Hero]);var own=new Dictionary<string,Vector2[]>();var instances=new JArray();JArray components=null;GameObject clone=null,frame=null;
                try
                {
                    clone=(GameObject)PrefabUtility.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Hero));clone.SetActive(false);frame=new GameObject("HeroOwnDesignFrame",typeof(RectTransform));if(frame.scene!=clone.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(frame,clone.scene);((RectTransform)frame.transform).sizeDelta=new Vector2(1920,1080);clone.transform.SetParent(frame.transform,false);var owner=Configure(clone.GetComponent<BindingMap>());var targets=Targets(owner);if(targets.Length!=31||targets.Distinct().Count()!=31)throw new InvalidDataException("Hero31 target closure changed.");
                    foreach(var rect in targets){string id=Local(rect);if(Doc(raw,id).StartsWith("--- !u!224 &"+id+" stripped",StringComparison.Ordinal))instances.Add(InstancePlan(rect,raw));else own.Add(id,Vectors(rect));}if(own.Count!=27||instances.Count!=4)throw new InvalidDataException("Hero31 must retain27 owned and4 nested roots.");components=new JArray(Components(owner));
                }
                finally{if(clone)Object.DestroyImmediate(clone);if(frame)Object.DestroyImmediate(frame);}
                byte[] merged=AddComponents(ReviewPlaceAuthor.Merge(EnhanceLayoutAuthor.MergeRects(before[Hero],own),instances),components);if(!AddComponents(ReviewPlaceAuthor.Merge(EnhanceLayoutAuthor.MergeRects(merged,own),instances),components).SequenceEqual(merged))throw new InvalidDataException("Hero raw merge is not idempotent.");foreach(var item in before)if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))throw new InvalidDataException("Hero sceneplanning changed persistent asset: "+item.Key);if(errors.Count!=0)throw new InvalidDataException("Hero sceneplanning emitted Unity error: "+errors[0]);File.WriteAllBytes(Hero,merged);NameAssetDb.ImportAsset(Hero,ImportAssetOptions.ForceSynchronousImport);foreach(var item in before)if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Key==Hero?merged:item.Value))throw new InvalidDataException("Hero import changed undeclared bytes: "+item.Key);
                File.WriteAllBytes(Path.Combine(output,"CandidateHero.prefab"),merged);var vectors=new JObject();foreach(var item in own)vectors[item.Key]=new JArray(item.Value.Select(v=>new JArray(v.x,v.y)));File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["path"]=Hero,["own27"]=vectors,["instances4"]=instances,["components3"]=components}.ToString());
            }
            catch(Exception operation)
            {
                var failures=new List<Exception>();void Restore(){foreach(var item in before)try{if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))File.WriteAllBytes(item.Key,item.Value);}catch(Exception error){failures.Add(error);}}Restore();try{NameAssetDb.ImportAsset(Hero,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){failures.Add(error);}Restore();if(failures.Count!=0)throw new AggregateException("Hero31 raw rollback failed.",new[]{operation}.Concat(failures));throw;
            }
            finally{Application.logMessageReceived-=observe;}
        }
    }
}
