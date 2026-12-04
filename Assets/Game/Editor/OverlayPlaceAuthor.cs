using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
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
    public static class OverlayPlaceAuthor
    {
        static readonly string[] Assets={"Assets/Game/Modules/Arena/Res/Prefab/ArenaDirectory.prefab","Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab","Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab","Assets/Game/Modules/BattleScene/Res/Prefab/BattleResult.prefab"};
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        static RectTransform[] Roles(GameObject root,int index)
        {
            var map=root.GetComponent<BindingMap>();
            if(index==0)return new[]{map.Require<GameObject>("choice").GetComponent<BindingMap>().Require<RectTransform>("body")};
            if(index==1)return new[]{(RectTransform)map.Require<GameText>("confirmTitle").GetComponentInParent<BindingMap>(true).transform};
            if(index==2)return new[]{(RectTransform)map.Require<BindingMap>("confirmation").transform};
            return new[]{map.Require<RectTransform>("emblem"),(RectTransform)root.transform.Find("EmblemBand")};
        }
        static string Id(Object value,string asset)
        {
            var original=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(value,asset);if(!original&&AssetDatabase.GetAssetPath(value)==asset)original=value;
            if(!original||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id)||guid!=NameAssetDb.AssetPathToGUID(asset))throw new InvalidDataException("Overlay original host alias missing.");return id.ToString(CultureInfo.InvariantCulture);
        }
        static string Doc(string raw,string id)
        {var found=Regex.Matches(raw,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(found.Count!=1)throw new InvalidDataException("Overlay original document missing/duplicate.");return found[0].Value;}
        static JObject Plan(RectTransform rect,string asset,string raw)
        {
            string alias=Doc(raw,Id(rect,asset));string instance=Regex.Match(alias,@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$").Groups[1].Value;string source=Doc(raw,instance);string guid=Regex.Match(source,@"(?m)^  m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}\r?$").Groups[1].Value;
            var original=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(rect,AssetDatabase.GUIDToAssetPath(guid));if(!original||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string actual,out long id)||actual!=guid)throw new InvalidDataException("Overlay original nested rect missing.");return new JObject{["instance"]=instance,["guid"]=guid,["target"]=id.ToString(CultureInfo.InvariantCulture)};
        }
        static JObject Values(RectTransform r)
        {var result=new JObject();void Add(string key,Vector2 v){result[key+".x"]=v.x.ToString("R",CultureInfo.InvariantCulture);result[key+".y"]=v.y.ToString("R",CultureInfo.InvariantCulture);}Add("m_AnchorMin",r.anchorMin);Add("m_AnchorMax",r.anchorMax);Add("m_AnchoredPosition",r.anchoredPosition);Add("m_SizeDelta",r.sizeDelta);return result;}
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_OVERLAY_PLACE_GEN");if(!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Fresh absolute overlay output required.");Directory.CreateDirectory(output);
            var all=Assets.SelectMany(asset=>NameAssetDb.GetDependencies(asset)).Where(path=>path.StartsWith("Assets/Game/",StringComparison.Ordinal)&&path.EndsWith(".prefab",StringComparison.Ordinal)).Concat(Assets).Distinct().SelectMany(path=>new[]{path,path+".meta"}).ToDictionary(path=>path,File.ReadAllBytes);
            var candidates=new Dictionary<string,byte[]>();var result=new JArray();
            try
            {
                for(int i=0;i<Assets.Length;i++)
                {
                    string asset=Assets[i],raw=Utf8.GetString(all[asset]);File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab"),all[asset]);File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab.meta"),all[asset+".meta"]);
                    var source=NameAssetDb.LoadAssetAtPath<GameObject>(asset);var plans=i<3?new JArray(Roles(source,i).Select(rect=>Plan(rect,asset,raw))):new JArray();var ownIds=i==3?Roles(source,i).Select(rect=>Id(rect,asset)).ToArray():Array.Empty<string>();
                    var frame=new GameObject("OverlayDesignFrame",typeof(RectTransform));GameObject clone=null;var changes=new Dictionary<string,Vector2[]>();
                    try
                    {
                        frame.SetActive(false);((RectTransform)frame.transform).sizeDelta=new Vector2(1920,1080);clone=(GameObject)PrefabUtility.InstantiatePrefab(source,frame.transform);
                        foreach(var layout in clone.GetComponents<ILayoutController>()){layout.SetLayoutHorizontal();layout.SetLayoutVertical();}
                        if(i==3)
                        {
                            var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("AstralOath.Client.BattleScene.BattleResult")).First(t=>t!=null);var view=Activator.CreateInstance(type);typeof(UIBaseView).GetMethod("Attach",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,new object[]{clone});
                        }
                        var roles=Roles(clone,i);for(int n=0;n<roles.Length;n++)if(i<3)plans[n]["values"]=Values(roles[n]);else{var r=roles[n];changes.Add(ownIds[n],new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});}
                    }finally{if(clone)Object.DestroyImmediate(clone);Object.DestroyImmediate(frame);}
                    candidates.Add(asset,i<3?ReviewPlaceAuthor.Merge(all[asset],plans):EnhanceLayoutAuthor.MergeRects(all[asset],changes));result.Add(new JObject{["asset"]=asset,["nested"]=plans,["ownIds"]=new JArray(ownIds)});
                }
                foreach(var pair in all)if(!File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value))throw new InvalidDataException("Overlay planning changed persistent bytes: "+pair.Key);
                foreach(var pair in candidates)File.WriteAllBytes(pair.Key,pair.Value);
                foreach(string asset in Assets)NameAssetDb.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);
                foreach(var pair in all)if(!File.ReadAllBytes(pair.Key).SequenceEqual(candidates.TryGetValue(pair.Key,out var changed)?changed:pair.Value))throw new InvalidDataException("Overlay import changed undeclared bytes: "+pair.Key);
                for(int i=0;i<Assets.Length;i++)File.WriteAllBytes(Path.Combine(output,"Candidate"+i+".prefab"),candidates[Assets[i]]);File.WriteAllText(Path.Combine(output,"Applied.json"),result.ToString());
            }
            catch
            {
                foreach(var pair in all)File.WriteAllBytes(pair.Key,pair.Value);foreach(string asset in Assets)NameAssetDb.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);foreach(var pair in all)File.WriteAllBytes(pair.Key,pair.Value);throw;
            }
        }
    }
}
