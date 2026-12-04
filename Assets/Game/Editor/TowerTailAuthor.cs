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
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class TowerTailAuthor
    {
        const string Page="Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        internal static void ConfigureNew(BindingMap map)
        {
            var root=(RectTransform)map.transform;EnhanceLayoutAuthor.WithFrame(root,()=>
            {
                if(root.rect.width<=0||Mathf.Abs(root.rect.height-1080)>.003f)throw new InvalidOperationException("Tower authoring requires its full positive1080-height host.");var layout=map.GetComponent<TowerPanelLayout>();if(!layout)layout=map.gameObject.AddComponent<TowerPanelLayout>();layout.Configure(map);
                var authored=layout.OwnedRects.ToDictionary(rect=>rect,rect=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});layout.enabled=false;foreach(var item in authored){item.Key.anchorMin=item.Value[0];item.Key.anchorMax=item.Value[1];item.Key.anchoredPosition=item.Value[2];item.Key.sizeDelta=item.Value[3];}layout.enabled=true;
            });
        }
        static string Id(Object value)
        {
            var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);var source=original?original:value;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long id)||guid!=NameAssetDb.AssetPathToGUID(Page))throw new InvalidOperationException("Tower role must retain its original own identity.");return id.ToString(CultureInfo.InvariantCulture);
        }
        static string Relative(Transform value,Transform root)=>value==root?"":Relative(value.parent,root)+"/"+value.name+"["+value.GetSiblingIndex()+"]";
        static string Doc(string text,string id)
        {
            var docs=Regex.Matches(text,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(docs.Count>1)throw new InvalidOperationException("Duplicate Tower raw identity.");return docs.Count==0?"":docs[0].Value;
        }
        internal static byte[] AppendOwner(byte[] before,byte[] candidate,string root,string owner,string script,IEnumerable<string> rectIds,string scene)
        {
            string text=Utf8.GetString(before),proposed=Utf8.GetString(candidate),layout=Doc(proposed,owner);var expected=new HashSet<string>(rectIds);if(expected.Count!=64)throw new InvalidOperationException("Tower owner requires exactly64 original Rect references.");
            if(!layout.StartsWith("--- !u!114 &"+owner,StringComparison.Ordinal)||!Regex.IsMatch(layout,@"(?m)^  m_GameObject: \{fileID: "+Regex.Escape(root)+@"\}\r?$")||!Regex.IsMatch(layout,@"(?m)^  m_Script: \{fileID: 11500000, guid: "+Regex.Escape(script)+@", type: 3\}\r?$")||!Regex.IsMatch(layout,@"(?m)^  formationScene: \{fileID: "+Regex.Escape(scene)+@"\}\r?$"))throw new InvalidOperationException("Tower owner root/script/formation reference changed.");
            var refs=Regex.Matches(layout,@"(?m)^  [a-zA-Z][a-zA-Z0-9]*: \{fileID: (-?\d+)\}\r?$").Cast<Match>().Select(match=>match.Groups[1].Value).ToArray();if(refs.Length!=65||refs.Distinct().Count()!=65||!new HashSet<string>(refs).SetEquals(expected.Concat(new[]{scene})))throw new InvalidOperationException("Tower owner serialized reference closure exceeded64roles plus existing formation scene.");
            if(Doc(text,owner)!=""){if(Doc(text,owner)!=layout)throw new InvalidOperationException("Existing Tower owner configuration changed.");return before;}string go=Doc(text,root);var list=Regex.Match(go,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!go.StartsWith("--- !u!1 &"+root,StringComparison.Ordinal)||!list.Success)throw new InvalidOperationException("Original Tower root component list missing.");string newline=list.Value.EndsWith("\r\n",StringComparison.Ordinal)?"\r\n":"\n";string changed=go.Remove(list.Index,list.Length).Insert(list.Index,list.Value+"  - component: {fileID: "+owner+"}"+newline);return Utf8.GetBytes(text.Replace(go,changed)+layout);
        }
        [MenuItem("Tools/游戏主页/更新竞技场信息面板布局")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_TOWER_TAIL_GEN");if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a fresh absolute ASTRAL_TOWER_TAIL_GEN.");Directory.CreateDirectory(output);
            string path=AssetNamePaths.ResolveAsset(Page);var assets=NameAssetDb.GetDependencies(Page).Where(p=>p.StartsWith("Assets/Game/",StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.Ordinal)).Append(path).Distinct();var original=assets.SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,File.ReadAllBytes);var errors=new List<string>();Application.LogCallback observe=(message,stack,type)=>{if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);};Application.logMessageReceived+=observe;
            try
            {
                File.WriteAllBytes(Path.Combine(output,"BeforeTower.prefab"),original[path]);File.WriteAllBytes(Path.Combine(output,"BeforeTower.prefab.meta"),original[path+".meta"]);var source=NameAssetDb.LoadAssetAtPath<GameObject>(Page);string rootId=Id(source);var originalRefs=source.GetComponentsInChildren<RectTransform>(true).Where(rect=>{var obj=PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);return !obj||AssetDatabase.GetAssetPath(obj)==path;}).ToDictionary(rect=>Relative(rect,source.transform),Id);var loaded=NamePrefabs.LoadPrefabContents(Page);Dictionary<string,Vector2[]> changes;string component=null,script=null,scene=null;Exception failure=null;
                try
                {
                    ConfigureNew(loaded.GetComponent<BindingMap>());var owner=loaded.GetComponent<TowerPanelLayout>();changes=owner.OwnedRects.ToDictionary(rect=>originalRefs[Relative(rect,loaded.transform)],rect=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});if(changes.Count!=64)throw new InvalidOperationException("Tower target identity closure must remain64.");scene=Id(source.GetComponent<BindingMap>().Require<GameObject>("overlay").GetComponent<BindingMap>().Require<GameObject>("scene"));if(!NamePrefabs.SaveAsPrefabAsset(loaded,Page))throw new InvalidOperationException("Tower candidate save failed.");
                }
                catch(Exception error){failure=error;throw;}
                finally{try{NamePrefabs.UnloadPrefabContents(loaded);}catch(Exception cleanup) when(failure!=null){throw new AggregateException("Tower authoring and prefab ownership cleanup failed.",failure,cleanup);}}
                var saved=NameAssetDb.LoadAssetAtPath<GameObject>(Page).GetComponent<TowerPanelLayout>();component=Id(saved);script=NameAssetDb.AssetPathToGUID(NameAssetDb.GetAssetPath(MonoScript.FromMonoBehaviour(saved)));byte[] merged=AppendOwner(EnhanceLayoutAuthor.MergeRects(original[path],changes),File.ReadAllBytes(path),rootId,component,script,changes.Keys,scene);
                foreach(var item in original)File.WriteAllBytes(item.Key,item.Key==path?merged:item.Value);NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);foreach(var item in original)if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Key==path?merged:item.Value))throw new InvalidOperationException("Tower generation changed undeclared raw dependency bytes: "+item.Key);if(errors.Count!=0)throw new InvalidOperationException("Tower generation emitted Unity error: "+errors[0]);File.WriteAllBytes(Path.Combine(output,"CandidateTower.prefab"),merged);File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["roles"]=64,["rootGO"]=rootId,["ownerID"]=component,["scriptGUID"]=script,["formationGO"]=scene,["rectIDs"]=new JArray(changes.Keys),["newNodes"]=0,["newComponents"]=1,["boundary"]="Only64 own Rect fourvectors, original rootGO one component ref and one layout114.38 native/writer/row/projection/Input roles and all foreign placements/old documents/meta remain raw exact."}.ToString());
            }
            catch(Exception operation)
            {
                var failures=new List<Exception>();void Restore(){foreach(var item in original)try{if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))File.WriteAllBytes(item.Key,item.Value);}catch(Exception error){failures.Add(error);}}Restore();try{NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){failures.Add(error);}Restore();if(failures.Count!=0)throw new AggregateException("Tower narrow generation and exact restore failed.",new[]{operation}.Concat(failures));throw;
            }
            finally{Application.logMessageReceived-=observe;}
        }
    }
}
