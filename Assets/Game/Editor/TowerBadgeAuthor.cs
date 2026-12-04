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
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class TowerBadgeAuthor
    {
        const string Page="Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab",Badge="Assets/Game/Common/Res/Prefab/HeroLevelBadge.prefab";
        internal static void CenterNew(BindingMap badge)
        {
            var rect=(RectTransform)badge.transform;var parent=rect.parent as RectTransform;if(!parent||Vector2.Distance(parent.rect.size,new Vector2(152.76f,47.3f))>.003f||!badge.GetComponent<AuthoredHeightLayout>()||badge.GetComponent<AuthoredHeightLayout>().AuthoredHeight!=27)throw new InvalidDataException("Tower level badge lost its actual fixed positive UnitInfo parent or27-height source owner.");if(rect.anchorMin==Vector2.one*.5f&&rect.anchorMax==Vector2.one*.5f)return;Vector2 size=rect.rect.size;Vector2 position=rect.anchoredPosition+Vector2.Scale(rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot)-Vector2.one*.5f,parent.rect.size);rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=size;rect.anchoredPosition=position;
        }
        static IEnumerable<(string Key,BindingMap Badge)> Resolve(BindingMap page)
        {
            var ui=page.Require<GameObject>("overlay").GetComponent<BindingMap>();foreach(string side in new[]{"ally","enemy"})for(int i=0;i<4;i++){var badge=ui.Require<BindingMap>(side+"Level"+i);if(badge.transform.parent!=ui.Require<GameObject>(side+"Tag"+i).transform)throw new InvalidDataException("Tower badge binding/UnitInfo parent changed.");yield return(side+"Level"+i,badge);}
        }
        static string Local(Object value){var reference=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(value,Page);if(!reference&&AssetDatabase.GetAssetPath(value)==Page)reference=value;if(!reference||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(reference,out string guid,out long id)||guid!=NameAssetDb.AssetPathToGUID(Page))throw new InvalidDataException("Tower badge source alias missing.");return id.ToString(CultureInfo.InvariantCulture);}
        static string Doc(string raw,string id){var matches=Regex.Matches(raw,@"(?ms)^--- !u!\d+ &"+id+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(matches.Count!=1)throw new InvalidDataException("Tower badge raw document identity changed.");return matches[0].Value;}
        static JObject Plan(string key,BindingMap map,string raw)
        {
            var rect=(RectTransform)map.transform;string alias=Doc(raw,Local(rect));string instance=Regex.Match(alias,@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$").Groups[1].Value;string doc=Doc(raw,instance),guid=NameAssetDb.AssetPathToGUID(Badge);if(!doc.StartsWith("--- !u!1001 &",StringComparison.Ordinal)||!doc.Contains("m_SourcePrefab: {fileID: 100100000, guid: "+guid+", type: 3}"))throw new InvalidDataException("Tower badge no longer has its original nested source.");var origin=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(rect,Badge);if(!origin||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(origin,out string actual,out long id)||actual!=guid)throw new InvalidDataException("Tower badge original root missing.");return new JObject{["role"]=key,["instance"]=instance,["guid"]=guid,["target"]=id.ToString(CultureInfo.InvariantCulture)};
        }
        static JObject Values(RectTransform rect){var value=new JObject();void Add(string key,Vector2 pair){value[key+".x"]=pair.x.ToString("R",CultureInfo.InvariantCulture);value[key+".y"]=pair.y.ToString("R",CultureInfo.InvariantCulture);}Add("m_AnchorMin",rect.anchorMin);Add("m_AnchorMax",rect.anchorMax);Add("m_AnchoredPosition",rect.anchoredPosition);Add("m_SizeDelta",rect.sizeDelta);return value;}
        [MenuItem("Tools/游戏主页/更新竞技场等级徽章消费锚点")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_TOWER_BADGE_GEN"),path=AssetNamePaths.ResolveAsset(Page);if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use fresh absolute ASTRAL_TOWER_BADGE_GEN.");Directory.CreateDirectory(output);var paths=NameAssetDb.GetDependencies(Page).Where(p=>p.StartsWith("Assets/Game/",StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.Ordinal)).Append(path).Distinct();var before=paths.SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,File.ReadAllBytes);GameObject instance=null;
            try
            {
                File.WriteAllBytes(Path.Combine(output,"BeforeTower.prefab"),before[path]);File.WriteAllBytes(Path.Combine(output,"BeforeTower.prefab.meta"),before[path+".meta"]);var source=NameAssetDb.LoadAssetAtPath<GameObject>(Page);var commands=Resolve(source.GetComponent<BindingMap>()).ToDictionary(role=>role.Key,role=>Plan(role.Key,role.Badge,Encoding.UTF8.GetString(before[path])));if(commands.Count!=8||commands.Values.Select(command=>(string)command["instance"]).Distinct().Count()!=8)throw new InvalidDataException("Tower badge must retain8 unique original instances.");instance=(GameObject)PrefabUtility.InstantiatePrefab(source);instance.SetActive(false);foreach(var role in Resolve(instance.GetComponent<BindingMap>())){CenterNew(role.Badge);commands[role.Key]["values"]=Values((RectTransform)role.Badge.transform);}var plan=new JArray(commands.Values);byte[] merged=ReviewPlaceAuthor.Merge(before[path],plan);if(!ReviewPlaceAuthor.Merge(merged,plan).SequenceEqual(merged))throw new InvalidDataException("Tower badge override merge is not idempotent.");foreach(var item in before)if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))throw new InvalidDataException("Tower badge planning changed a persistent dependency.");File.WriteAllBytes(path,merged);NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);foreach(var item in before)if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Key==path?merged:item.Value))throw new InvalidDataException("Tower badge import changed unrelated raw data: "+item.Key);File.WriteAllBytes(Path.Combine(output,"CandidateTower.prefab"),merged);File.WriteAllText(Path.Combine(output,"Commands.json"),plan.ToString());File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["roles"]=8,["instances"]=8,["newDocuments"]=0,["newRuntimeComponents"]=0,["beforeSHA256"]=Hash(before[path]),["candidateSHA256"]=Hash(merged),["boundary"]="Only8 original HeroLevelBadge root8-axis overrides in8 existingPFI; original27-height owner/content, UnitInfo parents,64+38/layout/style/Map/font/Sprite/meta/dependencies exact."}.ToString());
            }
            catch(Exception operation)
            {
                var failures=new List<Exception>();void Restore(){foreach(var item in before)try{if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))File.WriteAllBytes(item.Key,item.Value);}catch(Exception error){failures.Add(error);}}Restore();try{NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){failures.Add(error);}Restore();if(failures.Count!=0)throw new AggregateException("Tower badge exact rollback failed.",new[]{operation}.Concat(failures));throw;
            }
            finally{if(instance)Object.DestroyImmediate(instance);}
        }
        static string Hash(byte[] value){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(value)).Replace("-","").ToLowerInvariant();}
    }
}
