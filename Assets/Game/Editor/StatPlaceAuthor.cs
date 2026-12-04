using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class StatPlaceAuthor
    {
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Slot="Assets/Game/Modules/Home/Res/Prefab/SingleSlotEquipment.prefab",Row="Assets/Game/Common/Res/Prefab/EquipmentStatRow.prefab";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        static readonly string[] Stats={"attack","defense","health","speed","critChanceBp","critDamageBp","effectivenessBp","resistanceBp"};
        sealed class Role{internal string Key;internal RectTransform Rect;internal Vector2 FixedParent;}
        internal static void CenterFixed(RectTransform rect)=>AvatarPlaceAuthor.CenterFixed(rect);
        static Role[] Resolve(string asset,BindingMap map)
        {
            var roles=new List<Role>();void Add(string key,BindingMap target,Vector2 expected=default)=>roles.Add(new Role{Key=key,Rect=(RectTransform)target.transform,FixedParent=expected});
            if(asset==Hero)
            {
                var browser=map.Require<BindingMap>("gearBrowser");foreach(string group in new[]{"manageCurrent","managePreview"})foreach(string stat in Stats)Add(group+"_"+stat,browser.Require<BindingMap>(group+"_"+stat),new Vector2(421.344f,730.08f));
                Add("manageItemStat0",browser.Require<BindingMap>("manageItemStat0"),new Vector2(480,864));Add("bagMain",browser.Require<BindingMap>("bagMain"));
            }
            else if(asset==Slot)
            {
                foreach(string key in new[]{"current","candidate","popupItem"})Add(key+".main",map.Require<BindingMap>(key).Require<BindingMap>("main"),key=="popupItem"?new Vector2(514.8f,748.8f):Vector2.zero);
            }
            else throw new InvalidDataException("Unknown Stat placement owner.");
            if(roles.Count!=(asset==Hero?18:3)||roles.Select(role=>role.Rect).Distinct().Count()!=roles.Count)throw new InvalidDataException("Stat placement closure changed.");return roles.ToArray();
        }
        static void Configure(string asset,GameObject root)
        {
            if(asset==Hero)
            {
                var view=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,new object[]{root});
                typeof(HeroInventory).GetMethod("FitInventoryLayout",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,new object[]{false});typeof(HeroInventory).GetMethod("FitEquipmentLayout",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,null);
            }
            else {var layout=root.GetComponent<SingleSlotLayout>();layout.SetLayoutHorizontal();layout.SetLayoutVertical();}
            foreach(var role in Resolve(asset,root.GetComponent<BindingMap>()))
            {
                var parent=role.Rect.parent as RectTransform;
                if(!parent||parent.rect.width<=0||parent.rect.height<=0)throw new InvalidDataException("Stat placement needs its positive actual parent: "+role.Key);
                if(role.FixedParent!=Vector2.zero){if(Vector2.Distance(parent.rect.size,role.FixedParent)>.003f)throw new InvalidDataException("Measured fixed Stat parent changed: "+role.Key);CenterFixed(role.Rect);}
                else if(asset==Hero)StatRowFrames.Inventory(role.Rect);else StatRowFrames.Comparison(role.Rect);
            }
        }
        static string Doc(string raw,string id){var m=Regex.Matches(raw,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(m.Count!=1)throw new InvalidDataException("Original Stat document missing/duplicate: "+id);return m[0].Value;}
        static JObject Plan(string asset,Role role,string raw)
        {
            var alias=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(role.Rect,asset);if(!alias||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(alias,out string host,out long local)||host!=NameAssetDb.AssetPathToGUID(asset))throw new InvalidDataException("Stat original owning asset alias missing.");string doc=Doc(raw,local.ToString(CultureInfo.InvariantCulture));string instance=Regex.Match(doc,@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$").Groups[1].Value;string pfi=Doc(raw,instance);string guid=Regex.Match(pfi,@"(?m)^  m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}\r?$").Groups[1].Value;
            var original=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(role.Rect,Row);if(!original||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string actual,out long id)||actual!=guid||guid!=NameAssetDb.AssetPathToGUID(Row))throw new InvalidDataException("Stat exact original source GUID/root pairing changed.");return new JObject{["role"]=role.Key,["instance"]=instance,["guid"]=guid,["target"]=id.ToString(CultureInfo.InvariantCulture)};
        }
        static JObject Values(RectTransform rect){var result=new JObject();void Add(string key,Vector2 pair){result[key+".x"]=pair.x.ToString("R",CultureInfo.InvariantCulture);result[key+".y"]=pair.y.ToString("R",CultureInfo.InvariantCulture);}Add("m_AnchorMin",rect.anchorMin);Add("m_AnchorMax",rect.anchorMax);Add("m_AnchoredPosition",rect.anchoredPosition);Add("m_SizeDelta",rect.sizeDelta);return result;}
        [MenuItem("Tools/游戏主页/更新属性行消费根")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_STAT_PLACE_GEN");if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use fresh absolute ASTRAL_STAT_PLACE_GEN.");Directory.CreateDirectory(output);
            string[] assets={Hero,Slot};var paths=assets.SelectMany(asset=>NameAssetDb.GetDependencies(asset)).Where(path=>path.StartsWith("Assets/Game/",StringComparison.Ordinal)&&path.EndsWith(".prefab",StringComparison.Ordinal)).Concat(assets).Distinct();var before=paths.SelectMany(path=>new[]{path,path+".meta"}).ToDictionary(path=>path,File.ReadAllBytes);var merged=new Dictionary<string,byte[]>();var applied=new JObject();var errors=new List<string>();Application.LogCallback observe=(message,stack,type)=>{if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);};Application.logMessageReceived+=observe;
            try
            {
                foreach(string asset in assets)
                {
                    string name=asset==Hero?"Hero":"Slot";File.WriteAllBytes(Path.Combine(output,"Before"+name+".prefab"),before[asset]);File.WriteAllBytes(Path.Combine(output,"Before"+name+".prefab.meta"),before[asset+".meta"]);var source=NameAssetDb.LoadAssetAtPath<GameObject>(asset);var plans=Resolve(asset,source.GetComponent<BindingMap>()).ToDictionary(role=>role.Key,role=>Plan(asset,role,Utf8.GetString(before[asset])));GameObject clone=null,frame=null;
                    try
                    {
                        clone=(GameObject)PrefabUtility.InstantiatePrefab(source);clone.SetActive(false);frame=new GameObject("StatDesignFrame",typeof(RectTransform));if(frame.scene!=clone.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(frame,clone.scene);((RectTransform)frame.transform).sizeDelta=new Vector2(1920,1080);clone.transform.SetParent(frame.transform,false);Configure(asset,clone);foreach(var role in Resolve(asset,clone.GetComponent<BindingMap>()))plans[role.Key]["values"]=Values(role.Rect);
                    }
                    finally{if(clone)Object.DestroyImmediate(clone);if(frame)Object.DestroyImmediate(frame);}
                    var plan=new JArray(plans.Values);byte[] bytes=ReviewPlaceAuthor.Merge(before[asset],plan);if(!ReviewPlaceAuthor.Merge(bytes,plan).SequenceEqual(bytes))throw new InvalidDataException("Stat raw merge is not idempotent.");merged.Add(asset,bytes);applied[name]=new JObject{["path"]=asset,["roles"]=plan};
                }
                foreach(var item in before)if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))throw new InvalidDataException("Stat sceneplanning changed persistent bytes: "+item.Key);if(errors.Count!=0)throw new InvalidDataException("Stat planning emitted Unity error: "+errors[0]);foreach(var item in merged)File.WriteAllBytes(item.Key,item.Value);foreach(string asset in assets)NameAssetDb.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);foreach(var item in before)if(!File.ReadAllBytes(item.Key).SequenceEqual(merged.TryGetValue(item.Key,out var value)?value:item.Value))throw new InvalidDataException("Stat import changed undeclared bytes: "+item.Key);foreach(var item in applied.Properties())File.WriteAllBytes(Path.Combine(output,"Candidate"+item.Name+".prefab"),merged[(string)item.Value["path"]]);File.WriteAllText(Path.Combine(output,"Applied.json"),applied.ToString());
            }
            catch(Exception operation)
            {
                var failures=new List<Exception>();void Restore(){foreach(var item in before)try{if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))File.WriteAllBytes(item.Key,item.Value);}catch(Exception error){failures.Add(error);}}Restore();foreach(string asset in assets)try{NameAssetDb.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){failures.Add(error);}Restore();if(failures.Count!=0)throw new AggregateException("Stat raw rollback failed.",new[]{operation}.Concat(failures));throw;
            }
            finally{Application.logMessageReceived-=observe;}
        }
    }
}
