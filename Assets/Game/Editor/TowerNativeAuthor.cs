using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static class TowerNativeAuthor
    {
        const string Page="Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        internal static void ConfigureNew(BindingMap map)
        {
            EnhanceLayoutAuthor.WithFrame((RectTransform)map.transform,()=>
            {
                var root=(RectTransform)map.transform;if(root.rect.width<=0||Mathf.Abs(root.rect.height-1080)>.003f)throw new InvalidOperationException("Tower native author requires its positive full1080-height host.");var ui=map.Require<GameObject>("overlay").GetComponent<BindingMap>();var stage=map.Require<GameObject>("row");var squad=ui.Require<GameObject>("squadRow");TowerNativeLayout Owner(GameObject go)=>go.GetComponent<TowerNativeLayout>()??go.AddComponent<TowerNativeLayout>();var stageLayout=Owner(stage);stageLayout.ConfigureStage(stage.GetComponent<BindingMap>());var squadLayout=Owner(squad);squadLayout.ConfigureSquad(squad.GetComponent<BindingMap>());var page=Owner(map.gameObject);page.ConfigurePage(map);page.Arrange();if(Owners(map.gameObject).SelectMany(owner=>owner.OwnedRects).Distinct().Count()!=38)throw new InvalidOperationException("Tower native owner closure must retain exactly38 own original Rects.");
            });
        }
        static TowerNativeLayout[] Owners(GameObject root)=>root.GetComponentsInChildren<TowerNativeLayout>(true).OrderBy(owner=>(int)owner.Profile).ToArray();
        static string Id(UnityEngine.Object obj){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(obj);var value=original?original:obj;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=NameAssetDb.AssetPathToGUID(Page))throw new InvalidOperationException("Tower native role lost original own identity.");return id.ToString(CultureInfo.InvariantCulture);}
        static string Relative(Transform rect,Transform root)=>rect==root?"":Relative(rect.parent,root)+"/"+rect.name+"["+rect.GetSiblingIndex()+"]";
        static string Doc(string text,string id){var matches=Regex.Matches(text,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(matches.Count!=1)throw new InvalidOperationException("Expected one Tower raw document: "+id);return matches[0].Value;}
        internal static byte[] AppendOwners(byte[] before,byte[] candidate,string script,JArray specs)
        {
            string original=Utf8.GetString(before),proposed=Utf8.GetString(candidate),result=original;var allowed=new HashSet<string>{"m_ObjectHideFlags","m_CorrespondingSourceObject","m_PrefabInstance","m_PrefabAsset","m_GameObject","m_Enabled","m_EditorHideFlags","m_Script","m_Name","m_EditorClassIdentifier","kind","stagePrototype","squadPrototype","stageColumn","squadScroll","ownedScroll","sortLabel","pen","focusAction","renameInput","renameViewport","playerRank","playerName","playerTier","allyPads","enemyPads","commands","selected","stageLabel","stageState","captain","npc","inspect","inspectIcon","squadName","defenders"};var all=new HashSet<string>();if(specs.Count!=3)throw new InvalidOperationException("Tower native requires Page/Stage/Squad owners.");
            foreach(var spec in specs)
            {
                string id=(string)spec["owner"],go=(string)spec["gameObject"],doc=Doc(proposed,id);var fields=Regex.Matches(doc,@"(?m)^  (\w+):").Cast<Match>().Select(match=>match.Groups[1].Value).ToArray();if(fields.Length!=allowed.Count||!new HashSet<string>(fields).SetEquals(allowed)||!doc.StartsWith("--- !u!114 &"+id,StringComparison.Ordinal)||!Regex.IsMatch(doc,@"(?m)^  m_GameObject: \{fileID: "+go+@"\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  m_Script: \{fileID: 11500000, guid: "+script+@", type: 3\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  kind: "+(int)spec["kind"]+@"\r?$"))throw new InvalidOperationException("Tower native component identity/schema changed.");
                var refs=Regex.Matches(doc,@"(?m)^(?:  (?!m_)\w+:|  -) \{fileID: (-?\d+)\}\r?$").Cast<Match>().Select(match=>match.Groups[1].Value).Where(value=>value!="0").ToArray();var expected=spec["rectIDs"].Select(value=>(string)value).ToArray();if(refs.Length!=expected.Length||refs.Distinct().Count()!=refs.Length||!new HashSet<string>(refs).SetEquals(expected)||expected.Any(value=>!all.Add(value)))throw new InvalidOperationException("Tower native serialized role references changed.");
                if(Regex.IsMatch(original,@"(?m)^--- !u!114 &"+id+@"\r?$")){if(Doc(original,id)!=doc)throw new InvalidOperationException("Existing native owner changed unexpectedly.");continue;}string old=Doc(result,go);var list=Regex.Match(old,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!old.StartsWith("--- !u!1 &"+go,StringComparison.Ordinal)||!list.Success)throw new InvalidOperationException("Native owner root component list missing.");string newline=list.Value.EndsWith("\r\n",StringComparison.Ordinal)?"\r\n":"\n";string changed=old.Remove(list.Index,list.Length).Insert(list.Index,list.Value+"  - component: {fileID: "+id+"}"+newline);result=result.Replace(old,changed)+doc;
            }
            if(all.Count!=38)throw new InvalidOperationException("Tower native raw merge must own exactly38 Rects.");return Utf8.GetBytes(result);
        }
        [MenuItem("Tools/游戏主页/更新竞技场原生布局边界")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_TOWER_NATIVE_GEN");if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a fresh absolute ASTRAL_TOWER_NATIVE_GEN.");Directory.CreateDirectory(output);string path=AssetNamePaths.ResolveAsset(Page);var assets=NameAssetDb.GetDependencies(Page).Where(value=>value.StartsWith("Assets/Game/",StringComparison.Ordinal)&&value.EndsWith(".prefab",StringComparison.Ordinal)).Append(path).Distinct();var before=assets.SelectMany(value=>new[]{value,value+".meta"}).ToDictionary(value=>value,File.ReadAllBytes);var errors=new List<string>();Application.LogCallback observe=(message,stack,kind)=>{if(kind==LogType.Error||kind==LogType.Exception||kind==LogType.Assert)errors.Add(message);};Application.logMessageReceived+=observe;
            try
            {
                File.WriteAllBytes(Path.Combine(output,"BeforeTower.prefab"),before[path]);File.WriteAllBytes(Path.Combine(output,"BeforeTower.prefab.meta"),before[path+".meta"]);var source=NameAssetDb.LoadAssetAtPath<GameObject>(Page);var original=source.GetComponentsInChildren<RectTransform>(true).Where(rect=>{var origin=PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);return !origin||AssetDatabase.GetAssetPath(origin)==path;}).ToDictionary(rect=>Relative(rect,source.transform),Id);var loaded=NamePrefabs.LoadPrefabContents(Page);Dictionary<string,Vector2[]> changes;Exception failure=null;
                try
                {
                    ConfigureNew(loaded.GetComponent<BindingMap>());changes=Owners(loaded).SelectMany(owner=>owner.OwnedRects).ToDictionary(rect=>original[Relative(rect,loaded.transform)],rect=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});if(changes.Count!=38)throw new InvalidOperationException("Tower native target identities changed.");if(!NamePrefabs.SaveAsPrefabAsset(loaded,Page))throw new InvalidOperationException("Tower native save failed.");
                }
                catch(Exception error){failure=error;throw;}
                finally{try{NamePrefabs.UnloadPrefabContents(loaded);}catch(Exception cleanup) when(failure!=null){throw new AggregateException("Tower native generation and scene cleanup failed.",failure,cleanup);}}
                var saved=NameAssetDb.LoadAssetAtPath<GameObject>(Page);var owners=Owners(saved);var specs=new JArray(owners.Select(owner=>new JObject{["kind"]=(int)owner.Profile,["gameObject"]=Id(owner.gameObject),["owner"]=Id(owner),["rectIDs"]=new JArray(owner.OwnedRects.Select(Id))}));string script=NameAssetDb.AssetPathToGUID(NameAssetDb.GetAssetPath(MonoScript.FromMonoBehaviour(owners[0])));byte[] merged=AppendOwners(EnhanceLayoutAuthor.MergeRects(before[path],changes),File.ReadAllBytes(path),script,specs);foreach(var value in before)File.WriteAllBytes(value.Key,value.Key==path?merged:value.Value);NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);foreach(var value in before)if(!File.ReadAllBytes(value.Key).SequenceEqual(value.Key==path?merged:value.Value))throw new InvalidOperationException("Tower native changed an undeclared dependency: "+value.Key);if(errors.Count!=0)throw new InvalidOperationException("Tower native emitted Unity error: "+errors[0]);File.WriteAllBytes(Path.Combine(output,"CandidateTower.prefab"),merged);File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["roles"]=38,["scriptGUID"]=script,["owners"]=specs,["newGameObjects"]=0,["newComponents"]=3,["boundary"]="Exactly38 original Rect fourvectors,3 existing GO component refs and3 new114 docs. Existing64 owner/fields, nativeVLG/scroll/factory row root162/90 and all other source/style/Map/meta/dependency bytes remain exact."}.ToString());
            }
            catch(Exception operation)
            {
                var failures=new List<Exception>();void Restore(){foreach(var value in before)try{if(!File.ReadAllBytes(value.Key).SequenceEqual(value.Value))File.WriteAllBytes(value.Key,value.Value);}catch(Exception error){failures.Add(error);}}Restore();try{NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){failures.Add(error);}Restore();if(failures.Count!=0)throw new AggregateException("Tower native exact rollback failed.",new[]{operation}.Concat(failures));throw;
            }
            finally{Application.logMessageReceived-=observe;}
        }
    }
}
