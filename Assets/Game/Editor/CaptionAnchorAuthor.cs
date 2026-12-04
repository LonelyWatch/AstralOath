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
    public static class CaptionAnchorAuthor
    {
        const string Styles="Assets/Game/Common/Res/Prefab/Styles/",Arena="Assets/Game/Modules/Arena/Res/Prefab/",Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Shop="Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        static readonly BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        sealed class Role { internal string Key;internal RectTransform Rect; }
        static Role[] Resolve(string path,BindingMap map)
        {
            Role Caption(string key,GameButton button)=>new Role{Key=key,Rect=button.GetComponent<BindingMap>().Require<GameText>("label").rectTransform};
            if(path.StartsWith(Styles,StringComparison.Ordinal))return new[]{new Role{Key="defaultCaption",Rect=map.Require<GameText>("label").rectTransform}};
            if(path==Arena+"ArenaDirectory.prefab")return new[]{Caption("join",map.Require<GameObject>("row").GetComponent<BindingMap>().Require<GameButton>("join")),Caption("create",map.Require<GameButton>("create"))};
            if(path==Hero)return new[]{new Role{Key="rotate",Rect=map.Require<BindingMap>("artifactHeroEquipment").Require<GameText>("rotateLabel").rectTransform}};
            if(path==Shop)return new[]{Caption("refresh",map.Require<GameButton>("refresh"))};
            if(path==Arena+"ArenaTower.prefab")
            {
                var command=map.Require<GameObject>("overlay").GetComponent<BindingMap>().Require<GameButton>("confirm");var local=command.GetComponent<BindingMap>();var owner=command.GetComponent<ButtonDefaultLayout>();if(!owner||owner.OwnsDefault)throw new InvalidDataException("Tower local caption/price must retain its explicit default opt-out.");
                return new[]{Caption("shop",map.Require<GameButton>("shop")),new Role{Key="priceIcon",Rect=local.Require<Image>("costIcon").rectTransform},new Role{Key="price",Rect=local.Require<GameText>("cost").rectTransform},new Role{Key="priceBacking",Rect=local.Require<Image>("costPlate").rectTransform},new Role{Key="startCaption",Rect=local.Require<GameText>("label").rectTransform}};
            }
            throw new InvalidDataException("Unknown caption owner.");
        }
        static void Configure(string path,BindingMap map)
        {
            var root=(RectTransform)map.transform;var parent=root.parent;int sibling=root.GetSiblingIndex();var state=(root.anchorMin,root.anchorMax,root.pivot,root.anchoredPosition3D,root.sizeDelta,root.localScale,root.localRotation);var reference=new GameObject("CaptionReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);if(root.gameObject.scene.IsValid()&&root.gameObject.scene!=reference.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(reference,root.gameObject.scene);
            try
            {
                root.SetParent(reference.transform,false);
                if(path.StartsWith(Styles,StringComparison.Ordinal)){var owner=map.GetComponent<ButtonDefaultLayout>();if(!owner||!owner.OwnsDefault)throw new InvalidDataException("Default caption requires its existing explicit owner.");owner.SetLayoutHorizontal();}
                else if(path==Arena+"ArenaDirectory.prefab")map.GetComponent<DirectoryLayout>().SetLayoutHorizontal();
                else if(path==Arena+"ArenaTower.prefab")map.GetComponent<TowerPanelLayout>().SetLayoutHorizontal();
                else if(path==Hero){var view=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[]{map.gameObject});typeof(HeroInventory).GetMethod("FitEquipmentLayout",Hidden).Invoke(view,null);}
                else if(path==Shop)
                {
                    var role=Resolve(path,map).Single();var button=role.Rect.GetComponentInParent<GameButton>(true);var actual=(RectTransform)button.transform;
                    if(Vector2.Distance(actual.rect.size,new Vector2(176.4f,54))>.003f)throw new InvalidDataException("Shop update must retain its proven176.4x54 actual button.");
                    Center(role.Rect);
                }
                else throw new InvalidDataException("Unknown caption authoring surface.");
                foreach(var role in Resolve(path,map)){if(!Standard(role.Rect))throw new InvalidDataException("Caption owner did not publish its standard frame: "+role.Key);PrefabUtility.RecordPrefabInstancePropertyModifications(role.Rect);}
            }
            finally{root.SetParent(parent,false);root.SetSiblingIndex(sibling);root.anchorMin=state.Item1;root.anchorMax=state.Item2;root.pivot=state.Item3;root.anchoredPosition3D=state.Item4;root.sizeDelta=state.Item5;root.localScale=state.Item6;root.localRotation=state.Item7;Object.DestroyImmediate(reference);}
        }
        public static void ConfigureDirectory(BindingMap map)=>Configure(Arena+"ArenaDirectory.prefab",map);
        public static void ConfigureTower(BindingMap map)=>Configure(Arena+"ArenaTower.prefab",map);
        public static void ConfigureHero(BindingMap map)=>Configure(Hero,map);
        public static void ConfigureShop(BindingMap map)=>Configure(Shop,map);
        static void Center(RectTransform rect)
        {
            var parent=(RectTransform)rect.parent;if(parent.rect.width<=0||parent.rect.height<=0)throw new InvalidDataException("Caption fixed parent must retain its actual positive dimensions.");var size=rect.rect.size;var position=rect.anchoredPosition+Vector2.Scale(rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot)-Vector2.one*.5f,parent.rect.size);rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=size;rect.anchoredPosition=position;
        }
        static bool Standard(RectTransform rect)=>new[]{rect.anchorMin.x,rect.anchorMin.y,rect.anchorMax.x,rect.anchorMax.y}.All(value=>value==0||value==.5f||value==1);
        static string Document(string text,string id,bool optional=false)
        {
            var matches=Regex.Matches(text,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(matches.Count==0&&optional)return null;if(matches.Count!=1)throw new InvalidDataException("Caption original raw identity missing or ambiguous: "+id);return matches[0].Value;
        }
        static string Local(Object value,string path)
        {
            var source=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(value,path);if(!source&&AssetDatabase.GetAssetPath(value)==path)source=value;if(!source||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(path))throw new InvalidDataException("Caption persistent source-specific identity missing.");return id.ToString(CultureInfo.InvariantCulture);
        }
        static JObject Plan(Role role,string path,string raw)
        {
            var button=role.Rect.GetComponentInParent<GameButton>(true);if(!button)throw new InvalidDataException("Caption/price escaped its original button.");string anchor=Document(raw,Local(button.transform,path),true)??Document(raw,Local(button.gameObject,path));var instance=Regex.Match(anchor,@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$");if(!instance.Success||instance.Groups[1].Value=="0")throw new InvalidDataException("Caption must retain its original source instance.");string doc=Document(raw,instance.Groups[1].Value);var source=Regex.Match(doc,@"(?m)^  m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}\r?$");if(!source.Success)throw new InvalidDataException("Caption source pairing missing.");var target=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(role.Rect,AssetDatabase.GUIDToAssetPath(source.Groups[1].Value));if(!target||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target,out string guid,out long id)||guid!=source.Groups[1].Value)throw new InvalidDataException("Caption original source-specific Rect missing.");return new JObject{["role"]=role.Key,["instance"]=instance.Groups[1].Value,["guid"]=guid,["target"]=id.ToString(CultureInfo.InvariantCulture),["localRectIdentity"]=Local(role.Rect,path)};
        }
        static JObject Fields(RectTransform rect)
        {
            var result=new JObject();void Add(string name,Vector2 v){result[name+".x"]=v.x.ToString("R",CultureInfo.InvariantCulture);result[name+".y"]=v.y.ToString("R",CultureInfo.InvariantCulture);}Add("m_AnchorMin",rect.anchorMin);Add("m_AnchorMax",rect.anchorMax);Add("m_AnchoredPosition",rect.anchoredPosition);Add("m_SizeDelta",rect.sizeDelta);return result;
        }
        static string[] Expected(string path)
        {
            if(path=="Assets/Game/Common/Res/Prefab/Styles/Check/ConfirmButton.prefab")return new[]{"5693534506188569292"};
            if(path=="Assets/Game/Common/Res/Prefab/Styles/GreenCost/ConfirmButton.prefab")return new[]{"3320384622384642820"};
            if(path=="Assets/Game/Modules/Arena/Res/Prefab/ArenaDirectory.prefab")return new[]{"3504481422842441792","788267996636578100"};
            if(path=="Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab")return new[]{"1721813112691220003","2804945491391259904","6774010069712256216","7446769733178920568","7603552884528607663"};
            if(path=="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab")return new[]{"8820731767897596778"};
            if(path=="Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab")return new[]{"8333018675245438314"};
            throw new InvalidDataException("Unknown caption source scope.");
        }
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_CAPTION_AUTHOR_QA");if(string.IsNullOrWhiteSpace(output)||!Path.GetFullPath(output).Replace('\\','/').StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||output.Replace('\\','/').IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidDataException("Use an explicit D artifacts directory for caption diagnostics.");output=Path.Combine(output,"Caption"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture));Directory.CreateDirectory(output);
            string[] paths={Styles+"Check/ConfirmButton.prefab",Styles+"GreenCost/ConfirmButton.prefab",Arena+"ArenaDirectory.prefab",Arena+"ArenaTower.prefab",Hero,Shop};var originals=paths.ToDictionary(path=>path,File.ReadAllBytes);var metas=paths.ToDictionary(path=>path,path=>File.ReadAllBytes(path+".meta"));var candidates=new Dictionary<string,byte[]>();var receipts=new JArray();
            foreach(string path in paths)
            {
                var source=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(!source)throw new FileNotFoundException(path);var commands=Resolve(path,source.GetComponent<BindingMap>()).Select(role=>Plan(role,path,Utf8.GetString(originals[path]))).ToArray();if(!commands.Select(command=>(string)command["localRectIdentity"]).OrderBy(id=>id).SequenceEqual(Expected(path).OrderBy(id=>id)))throw new InvalidDataException("Caption exact11 original Rect scope changed: "+path);var clone=(GameObject)PrefabUtility.InstantiatePrefab(source);
                try{Configure(path,clone.GetComponent<BindingMap>());var roles=Resolve(path,clone.GetComponent<BindingMap>()).ToDictionary(role=>role.Key);var plan=new JArray();foreach(var command in commands){command["values"]=Fields(roles[(string)command["role"]].Rect);plan.Add(command);}byte[] merged=ReviewPlaceAuthor.Merge(originals[path],plan);if(!ReviewPlaceAuthor.Merge(merged,plan).SequenceEqual(merged))throw new InvalidDataException("Caption exact merge is not idempotent.");candidates.Add(path,merged);receipts.Add(new JObject{["asset"]=path,["beforeSHA256"]=Hash(originals[path]),["candidateSHA256"]=Hash(merged),["metaSHA256"]=Hash(metas[path]),["commands"]=plan});}finally{Object.DestroyImmediate(clone);}
            }
            for(int i=0;i<paths.Length;i++){string path=paths[i];File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab"),originals[path]);File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab.meta"),metas[path]);File.WriteAllBytes(Path.Combine(output,"Candidate"+i+".prefab"),candidates[path]);}File.WriteAllText(Path.Combine(output,"Plan.json"),new JObject{["paths"]=new JArray(paths),["receipts"]=receipts,["scope"]="Only11 original caption/price Rects8axes in8 existing source-specific PIs; all11 local identities guarded. Tower local caption explicitly receives all8axes before changed defaultsource inheritance. No newdoc/component/GameObject/alias or Map/meta/HLG/font/style/state/pivot/scale/rotation modification. Execution-time response/Hero/other adopted increments preserved."}.ToString());
            try
            {
                foreach(string path in paths)if(!File.ReadAllBytes(path).SequenceEqual(originals[path])||!File.ReadAllBytes(path+".meta").SequenceEqual(metas[path]))throw new IOException("Caption source changed while planning: "+path);
                AssetDatabase.StartAssetEditing();try{foreach(string path in paths.Skip(2).Concat(paths.Take(2)))File.WriteAllBytes(path,candidates[path]);}finally{AssetDatabase.StopAssetEditing();}foreach(string path in paths)AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                foreach(string path in paths)if(!File.ReadAllBytes(path).SequenceEqual(candidates[path])||!File.ReadAllBytes(path+".meta").SequenceEqual(metas[path]))throw new InvalidDataException("Caption import exceeded exact raw/meta scope: "+path);
            }
            catch(Exception operation)
            {
                var failures=new List<Exception>();foreach(string path in paths)try{File.WriteAllBytes(path,originals[path]);File.WriteAllBytes(path+".meta",metas[path]);}catch(Exception e){failures.Add(e);}foreach(string path in paths)try{AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);}catch(Exception e){failures.Add(e);}foreach(string path in paths)try{if(!File.ReadAllBytes(path).SequenceEqual(originals[path]))File.WriteAllBytes(path,originals[path]);if(!File.ReadAllBytes(path+".meta").SequenceEqual(metas[path]))File.WriteAllBytes(path+".meta",metas[path]);}catch(Exception e){failures.Add(e);}if(failures.Count!=0)throw new AggregateException("Caption migration and exact rollback failed.",new[]{operation}.Concat(failures));throw;
            }
        }
        static string Hash(byte[] bytes){using var hash=SHA256.Create();return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    }
}
