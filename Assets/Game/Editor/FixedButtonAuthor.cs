using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class FixedButtonAuthor
    {
        const string Home="Assets/Game/Modules/Home/Res/Prefab/";
        const string Tower="Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        sealed class Role
        {
            internal string Key;internal GameButton Button;internal bool Dynamic;
            internal RectTransform Rect=>(RectTransform)Button.transform;
        }
        static Role[] Enhancement(BindingMap map)=>new[]{"quantityMin","quantityMinus","quantityPlus","quantityMax","quantityConfirm"}.Select(key=>new Role{Key=key,Button=map.Require<GameButton>(key)}).ToArray();
        static Role[] Single(BindingMap map)=>new[]{"popupRemove","change","popupEnhance"}.Select(key=>new Role{Key=key,Button=map.Require<GameButton>(key)}).ToArray();
        static Role[] Artifact(BindingMap map)=>new[]{"remove","change","enhance"}.Select(key=>new Role{Key="artifact/"+key,Button=map.Require<GameButton>(key)}).ToArray();
        static Role[] Potion(BindingMap map)=>new[]{"cancel","confirm"}.Select(key=>new Role{Key="potion/"+key,Button=map.Require<GameButton>(key),Dynamic=true}).ToArray();
        static Role[] Formation(BindingMap map)=>new[]{"renameCancel","renameConfirm"}.Select(key=>new Role{Key=key,Button=map.Require<GameButton>(key)}).ToArray();
        static Role[] Resolve(string path,BindingMap map)
        {
            if(path==Home+"EquipmentEnhancement.prefab")return Enhancement(map);
            if(path==Home+"SingleSlotEquipment.prefab")return Single(map);
            if(path==Home+"HeroInventory.prefab")return Artifact(map.Require<BindingMap>("artifactHeroEquipment")).Concat(Potion(map.Require<BindingMap>("bagPotionPicker"))).ToArray();
            if(path==Tower)return Formation(map.Require<GameObject>("overlay").GetComponent<BindingMap>());
            throw new InvalidDataException("Unknown fixed-button owner.");
        }
        static void Configure(IEnumerable<Role> roles)
        {
            foreach(var role in roles)
            {
                var rect=role.Rect;var parent=rect.parent as RectTransform;
                if(!parent||parent.rect.width<=0||parent.rect.height<=0)throw new InvalidDataException("Button requires its actual positive layout parent: "+role.Key);
                if(!role.Dynamic&&(parent.anchorMin!=parent.anchorMax||parent.GetComponent<AspectRatioFitter>()||parent.GetComponent<ContentSizeFitter>()||parent.GetComponent<LayoutGroup>()))throw new InvalidDataException("Fixed button must retain its fixed design parent: "+role.Key);
                Vector2 size=rect.rect.size,position=rect.anchoredPosition+Vector2.Scale(rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot)-Vector2.one*.5f,parent.rect.size);
                rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=size;rect.anchoredPosition=position;
                if(PrefabUtility.IsPartOfPrefabInstance(rect))PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
            }
        }
        public static void ConfigureEnhancement(BindingMap map)=>Configure(Enhancement(map));
        public static void ConfigureSingle(BindingMap map)=>Configure(Single(map));
        public static void ConfigureArtifact(BindingMap map)=>Configure(Artifact(map));
        public static void ConfigurePotion(BindingMap map)=>Configure(Potion(map));
        public static void ConfigureFormation(BindingMap map)=>Configure(Formation(map));
        static string Document(string text,string id)
        {
            var found=Regex.Matches(text,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)");
            if(found.Count!=1)throw new InvalidDataException("Fixed button raw identity missing or duplicated: "+id);return found[0].Value;
        }
        static string Local(Object value,string path)
        {
            var source=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(value,path);if(!source&&AssetDatabase.GetAssetPath(value)==path)source=value;
            if(!source||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(path))throw new InvalidDataException("Fixed button exact persistent binding alias missing.");return id.ToString(CultureInfo.InvariantCulture);
        }
        static JObject Plan(Role role,string path,string text)
        {
            string alias=Document(text,Local(role.Button,path));var instance=Regex.Match(alias,@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$");
            if(!instance.Success||instance.Groups[1].Value=="0")throw new InvalidDataException("Fixed button lost its existing PrefabInstance: "+role.Key);
            string doc=Document(text,instance.Groups[1].Value);var source=Regex.Match(doc,@"(?m)^  m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}\r?$");
            if(!doc.StartsWith("--- !u!1001 &",StringComparison.Ordinal)||!source.Success)throw new InvalidDataException("Fixed button source instance contract changed.");
            var target=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(role.Rect,AssetDatabase.GUIDToAssetPath(source.Groups[1].Value));
            if(!target||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target,out string guid,out long id)||guid!=source.Groups[1].Value)throw new InvalidDataException("Fixed button source Rect identity missing.");
            return new JObject{["role"]=role.Key,["instance"]=instance.Groups[1].Value,["guid"]=guid,["target"]=id.ToString(CultureInfo.InvariantCulture),["dynamicParent"]=role.Dynamic};
        }
        static JObject Fields(RectTransform rect)
        {
            var result=new JObject();void Add(string name,Vector2 value){result[name+".x"]=value.x.ToString("R",CultureInfo.InvariantCulture);result[name+".y"]=value.y.ToString("R",CultureInfo.InvariantCulture);}
            Add("m_AnchorMin",rect.anchorMin);Add("m_AnchorMax",rect.anchorMax);Add("m_AnchoredPosition",rect.anchoredPosition);Add("m_SizeDelta",rect.sizeDelta);return result;
        }
        static string[] Expected(string path)
        {
            if(path==Home+"EquipmentEnhancement.prefab")return new[]{"3250534639676394644","3603678426141579131","4694217426979934939","5515437915899477115","7931843194205020797"};
            if(path==Home+"SingleSlotEquipment.prefab")return new[]{"3644848183864119501","7329164249877385215","7372732847805455986"};
            if(path==Home+"HeroInventory.prefab")return new[]{"97760976093105663","3336377655998945316","7560643085942202393","842251980486699503","7114985039374580401"};
            if(path==Tower)return new[]{"405302115473773599","944187554310682235"};throw new InvalidDataException("Unknown fixed-button raw scope.");
        }
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_FIXED_BUTTON_AUTHOR_QA");
            if(string.IsNullOrWhiteSpace(output)||!Path.GetFullPath(output).Replace('\\','/').StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||output.Replace('\\','/').IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidDataException("Use an explicit D artifacts directory for fixed-button diagnostics.");
            output=Path.Combine(output,"Fixed"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture));Directory.CreateDirectory(output);
            string[] paths={Home+"EquipmentEnhancement.prefab",Home+"SingleSlotEquipment.prefab",Home+"HeroInventory.prefab",Tower};
            var before=paths.ToDictionary(path=>path,File.ReadAllBytes);var metas=paths.ToDictionary(path=>path,path=>File.ReadAllBytes(path+".meta"));var candidates=new Dictionary<string,byte[]>();var receipts=new JArray();
            foreach(string path in paths)
            {
                byte[] original=before[path];string text=Utf8.GetString(original);var source=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(!source)throw new FileNotFoundException(path);
                var plans=Resolve(path,source.GetComponent<BindingMap>()).Select(role=>Plan(role,path,text)).ToArray();
                if(!plans.Select(plan=>(string)plan["instance"]).OrderBy(id=>id).SequenceEqual(Expected(path).OrderBy(id=>id)))throw new InvalidDataException("Fixed-button role/instance scope changed: "+path);
                var clone=(GameObject)PrefabUtility.InstantiatePrefab(source);
                try
                {
                    clone.SetActive(false);var roles=Resolve(path,clone.GetComponent<BindingMap>());Configure(roles);var plan=new JArray();
                    foreach(var command in plans){command["values"]=Fields(roles.Single(role=>role.Key==(string)command["role"]).Rect);plan.Add(command);}
                    byte[] merged=ReviewPlaceAuthor.Merge(original,plan);if(!ReviewPlaceAuthor.Merge(merged,plan).SequenceEqual(merged))throw new InvalidDataException("Fixed button merge is not idempotent.");candidates.Add(path,merged);
                    receipts.Add(new JObject{["asset"]=path,["beforeSHA256"]=Hash(original),["candidateSHA256"]=Hash(merged),["metaSHA256"]=Hash(metas[path]),["commands"]=plan});
                }
                finally{Object.DestroyImmediate(clone);}
            }
            for(int i=0;i<paths.Length;i++){string path=paths[i];File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab"),before[path]);File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab.meta"),metas[path]);File.WriteAllBytes(Path.Combine(output,"Candidate"+i+".prefab"),candidates[path]);}
            File.WriteAllText(Path.Combine(output,"Plan.json"),new JObject{["paths"]=new JArray(paths),["receipts"]=receipts,["scope"]="Only15 existing button root Rects and their8 scalar overrides in existing source-specific PrefabInstances. No added docs, components, wrappers, source styles, pivot, scale, rotation, maps or meta changes. Potion2 remain owned by the real LayoutPotionPicker callback."}.ToString());
            try
            {
                foreach(string path in paths)if(!File.ReadAllBytes(path).SequenceEqual(before[path])||!File.ReadAllBytes(path+".meta").SequenceEqual(metas[path]))throw new IOException("Fixed-button source changed while planning: "+path);
                AssetDatabase.StartAssetEditing();try{foreach(string path in paths)File.WriteAllBytes(path,candidates[path]);}finally{AssetDatabase.StopAssetEditing();}
                foreach(string path in paths)AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                foreach(string path in paths)if(!File.ReadAllBytes(path).SequenceEqual(candidates[path])||!File.ReadAllBytes(path+".meta").SequenceEqual(metas[path]))throw new InvalidDataException("Fixed-button import exceeded exact raw/meta scope: "+path);
            }
            catch(Exception operation)
            {
                var failures=new List<Exception>();foreach(string path in paths)try{File.WriteAllBytes(path,before[path]);File.WriteAllBytes(path+".meta",metas[path]);}catch(Exception error){failures.Add(error);}
                foreach(string path in paths)try{AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){failures.Add(error);}
                foreach(string path in paths)try{if(!File.ReadAllBytes(path).SequenceEqual(before[path]))File.WriteAllBytes(path,before[path]);if(!File.ReadAllBytes(path+".meta").SequenceEqual(metas[path]))File.WriteAllBytes(path+".meta",metas[path]);}catch(Exception error){failures.Add(error);}
                if(failures.Count!=0)throw new AggregateException("Fixed-button migration and exact rollback failed.",new[]{operation}.Concat(failures));throw;
            }
        }
        static string Hash(byte[] bytes){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    }
}
