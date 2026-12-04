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
    public static class DraftNativeAuthor
    {
        const string Page="Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        static RectTransform Find(Transform root,string path)=>(RectTransform)root.Find(NodeLabel.Path(path));
        static List<RectTransform> FixedRoles(BindingMap map)
        {
            var result=new List<RectTransform>();void Add(RectTransform rect){if(!rect||result.Contains(rect))throw new InvalidOperationException("Draft fixed role missing/duplicate.");result.Add(rect);}var layout=map.Require<RectTransform>("layout");if(layout.rect.size!=new Vector2(1920,1080))throw new InvalidOperationException("Draft must retain its actual1920x1080 reference.");Add(map.Require<GameText>("status").rectTransform);
            var panel=Find(map.Require<GameObject>("preban").transform,"Preban blue panel");Add(panel);foreach(string path in new[]{"Preban title","Preban line","Sort preban heroes","Sort preban heroes/Filter icon","Sort preban heroes/Active sorting","Find preban hero","Find preban hero/Search icon","Find preban hero/Text area","Preban grid","Recent border","Recent border/Decoration/Vertical rule sprite","Recent picks caption","Recent picks header divider","Recent choices","Selected band","Selected hero caption","Selected hero count","Selected preban chips","Remaining time caption","Preban timer","Preban timer/Tens","Preban timer/Units","Preban timer/Single","Confirm preban"})Add(Find(panel,path));
            var roster=Find(layout,"Hero roster sidebar");Add(roster);foreach(string path in new[]{"Border","Border/Decoration/Vertical rule sprite","Roster caption","Open roster filters","Open roster filters/Filter icon","Open roster filters/Active sorting","Find hero","Find hero/Search icon","Find hero/Text area","Scroll heroes","No matching heroes"})Add(Find(roster,path));
            foreach(string side in new[]{"blue","red"})for(int i=0;i<5;i++){var card=map.Require<BindingMap>(side+i);Add(card.Require<Image>("portrait").rectTransform);Add(card.Require<RawImage>("confirm").rectTransform);}foreach(string key in new[]{"blueGuide","redGuide","banFeedback"})Add(map.Require<RawImage>(key).rectTransform);Add(map.Require<GameText>("hint").rectTransform);foreach(string key in new[]{"timerTens","timerUnits","timerSingle"})Add(map.Require<Image>(key).rectTransform);foreach(string path in new[]{"Central slash","Preban result caption","Preban result heroes"})Add(Find(map.Require<GameObject>("reveal").transform,path));Add((RectTransform)map.Require<GameObject>("revealedOwn").transform);Add((RectTransform)map.Require<GameObject>("revealedEnemy").transform);Add(Find(layout,"Draft stage/Revealed preban footer/Centered preban title"));if(result.Count!=71)throw new InvalidOperationException("Draft fixed role closure must remain71.");return result;
        }
        internal static void ConfigureNew(BindingMap map)
        {
            var portraits=new HashSet<RectTransform>(new[]{"blue","red"}.SelectMany(side=>Enumerable.Range(0,5).Select(i=>map.Require<BindingMap>(side+i).Require<Image>("portrait").rectTransform)));foreach(var rect in FixedRoles(map))
            {
                var parent=rect.parent as RectTransform;if(!parent||parent.rect.width<=0||parent.rect.height<=0)throw new InvalidOperationException("Draft fixed role requires its actual positive native parent: "+rect.name);var anchor=portraits.Contains(rect)?new Vector2(1,.5f):Vector2.one*.5f;Vector2 size=rect.rect.size,position=rect.anchoredPosition+Vector2.Scale(rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot)-anchor,parent.rect.size);rect.anchorMin=rect.anchorMax=anchor;rect.sizeDelta=size;rect.anchoredPosition=position;
            }
            foreach(string key in new[]{"gridCell","chip"}){var go=map.Require<GameObject>(key);var owner=go.GetComponent<DraftCardLayout>()??go.AddComponent<DraftCardLayout>();owner.Configure(go.GetComponent<BindingMap>(),key=="gridCell");}var all=FixedRoles(map).Concat(map.GetComponentsInChildren<DraftCardLayout>(true).SelectMany(owner=>owner.OwnedRects)).ToArray();if(all.Length!=97||all.Distinct().Count()!=97)throw new InvalidOperationException("Draft native closure must retain97 unique original Rects.");
        }
        static string Id(Object value){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);var obj=original?original:value;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj,out string guid,out long id)||guid!=NameAssetDb.AssetPathToGUID(Page))throw new InvalidOperationException("Draft own identity changed.");return id.ToString(CultureInfo.InvariantCulture);}
        static string Relative(Transform node,Transform root)=>node==root?"":Relative(node.parent,root)+"/"+node.name+"["+node.GetSiblingIndex()+"]";
        static string Doc(string text,string id){var matches=Regex.Matches(text,@"(?ms)^--- !u!\d+ &"+id+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(matches.Count!=1)throw new InvalidDataException("Draft raw document missing/duplicate: "+id);return matches[0].Value;}
        internal static byte[] AppendOwners(byte[] before,byte[] candidate,string script,JArray specs)
        {
            string raw=Utf8.GetString(before),proposed=Utf8.GetString(candidate),result=raw;var all=new HashSet<string>();if(specs.Count!=2)throw new InvalidDataException("Draft requires exactly2 template owners.");var expectedFields=new HashSet<string>{"m_ObjectHideFlags","m_CorrespondingSourceObject","m_PrefabInstance","m_PrefabAsset","m_GameObject","m_Enabled","m_EditorHideFlags","m_Script","m_Name","m_EditorClassIdentifier","preban","hero","frame","role","element","title","state","grade","guard","stamp","background","strike","stars"};
            foreach(var spec in specs)
            {
                string id=(string)spec["owner"],go=(string)spec["gameObject"],doc=Doc(proposed,id);var fields=Regex.Matches(doc,@"(?m)^  (\w+):").Cast<Match>().Select(match=>match.Groups[1].Value).ToArray();if(fields.Length!=expectedFields.Count||!new HashSet<string>(fields).SetEquals(expectedFields)||!doc.StartsWith("--- !u!114 &"+id,StringComparison.Ordinal)||!Regex.IsMatch(doc,@"(?m)^  m_GameObject: \{fileID: "+go+@"\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  m_Script: \{fileID: 11500000, guid: "+script+@", type: 3\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  preban: "+((bool)spec["preban"]?1:0)+@"\r?$"))throw new InvalidDataException("Draft template owner identity/schema changed.");var refs=Regex.Matches(doc,@"(?m)^(?:  (?!m_)\w+:|  -) \{fileID: (-?\d+)\}\r?$").Cast<Match>().Select(match=>match.Groups[1].Value).Where(value=>value!="0").ToArray();var expected=spec["rectIDs"].Select(value=>(string)value).ToArray();if(refs.Length!=expected.Length||refs.Distinct().Count()!=refs.Length||!new HashSet<string>(refs).SetEquals(expected)||expected.Any(value=>!all.Add(value)))throw new InvalidDataException("Draft template serialized role references changed.");if(Regex.IsMatch(raw,@"(?m)^--- !u!114 &"+id+@"\r?$")){if(Doc(raw,id)!=doc)throw new InvalidDataException("Existing Draft content owner changed.");continue;}string old=Doc(result,go);var list=Regex.Match(old,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!old.StartsWith("--- !u!1 &"+go,StringComparison.Ordinal)||!list.Success)throw new InvalidDataException("Draft owner GO component list missing.");string nl=list.Value.EndsWith("\r\n",StringComparison.Ordinal)?"\r\n":"\n";result=result.Replace(old,old.Remove(list.Index,list.Length).Insert(list.Index,list.Value+"  - component: {fileID: "+id+"}"+nl))+doc;
            }
            if(all.Count!=26)throw new InvalidDataException("Draft template owner union must remain26.");return Utf8.GetBytes(result);
        }
        [MenuItem("Tools/游戏主页/更新模拟战原生布局边界")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_DRAFT_NATIVE_GEN"),path=AssetNamePaths.ResolveAsset(Page);if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use fresh absolute ASTRAL_DRAFT_NATIVE_GEN.");Directory.CreateDirectory(output);var assets=NameAssetDb.GetDependencies(Page).Where(p=>p.StartsWith("Assets/Game/",StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.Ordinal)).Append(path).Distinct();var before=assets.SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,File.ReadAllBytes);var errors=new List<string>();Application.LogCallback observe=(message,stack,type)=>{if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);};Application.logMessageReceived+=observe;
            try
            {
                File.WriteAllBytes(Path.Combine(output,"BeforeDraft.prefab"),before[path]);File.WriteAllBytes(Path.Combine(output,"BeforeDraft.prefab.meta"),before[path+".meta"]);var source=NameAssetDb.LoadAssetAtPath<GameObject>(Page);var originals=source.GetComponentsInChildren<RectTransform>(true).Where(rect=>{var origin=PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);return !origin||AssetDatabase.GetAssetPath(origin)==path;}).ToDictionary(rect=>Relative(rect,source.transform),Id);var loaded=NamePrefabs.LoadPrefabContents(Page);Dictionary<string,Vector2[]> changes;Exception failure=null;
                try{ConfigureNew(loaded.GetComponent<BindingMap>());changes=FixedRoles(loaded.GetComponent<BindingMap>()).Concat(loaded.GetComponentsInChildren<DraftCardLayout>(true).SelectMany(owner=>owner.OwnedRects)).ToDictionary(rect=>originals[Relative(rect,loaded.transform)],rect=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});if(changes.Count!=97)throw new InvalidDataException("Draft97 source identity closure changed.");if(!NamePrefabs.SaveAsPrefabAsset(loaded,Page))throw new InvalidDataException("Draft native save failed.");}catch(Exception error){failure=error;throw;}finally{try{NamePrefabs.UnloadPrefabContents(loaded);}catch(Exception cleanup) when(failure!=null){throw new AggregateException("Draft native generation and scene cleanup failed.",failure,cleanup);}}
                var owners=NameAssetDb.LoadAssetAtPath<GameObject>(Page).GetComponentsInChildren<DraftCardLayout>(true);var specs=new JArray(owners.Select(owner=>new JObject{["preban"]=owner.OwnedRects.Count()==17,["owner"]=Id(owner),["gameObject"]=Id(owner.gameObject),["rectIDs"]=new JArray(owner.OwnedRects.Select(Id))}));string script=NameAssetDb.AssetPathToGUID(NameAssetDb.GetAssetPath(MonoScript.FromMonoBehaviour(owners[0])));byte[] merged=AppendOwners(EnhanceLayoutAuthor.MergeRects(before[path],changes),File.ReadAllBytes(path),script,specs);foreach(var item in before)File.WriteAllBytes(item.Key,item.Key==path?merged:item.Value);NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);foreach(var item in before)if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Key==path?merged:item.Value))throw new InvalidDataException("Draft native touched undeclared raw dependency: "+item.Key);if(errors.Count!=0)throw new InvalidDataException("Draft native emitted Unity error: "+errors[0]);File.WriteAllBytes(Path.Combine(output,"CandidateDraft.prefab"),merged);File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["roles"]=97,["fixed"]=71,["dynamicTemplate"]=26,["newGameObjects"]=0,["owners"]=specs,["scriptGUID"]=script,["rectIDs"]=new JArray(changes.Keys),["boundary"]="97 oldRect4vectors+2 originaltemplateGO component refs+2 new114. Old262, foreignPlayerAvatar/ConfirmButton, alloldDocs/style/font/Sprite/Map/meta/dependencies exact."}.ToString());
            }
            catch(Exception operation)
            {
                var failures=new List<Exception>();void Restore(){foreach(var item in before)try{if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))File.WriteAllBytes(item.Key,item.Value);}catch(Exception error){failures.Add(error);}}Restore();try{NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){failures.Add(error);}Restore();if(failures.Count!=0)throw new AggregateException("Draft native generation and exact rollback failed.",new[]{operation}.Concat(failures));throw;
            }
            finally{Application.logMessageReceived-=observe;}
        }
    }
}
