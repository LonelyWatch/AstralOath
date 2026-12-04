using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static class ArtifactFilterAuthor
    {
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Guid="5df659e978850ac4abd5aaa2b21c121a";
        static readonly string[] Ids={ "2016374351525988150", "3360471085732493395", "5202707220884556309", "1837653423646904540", "6958674464174107400", "7567169090659891019", "99726981919562271", "2230599129343697249", "6719688837120879294", "1164918684204206412", "6418197014189626070", "7913656688043636120", "5241820591424080134", "3433376869894947543", "7704810406710029398", "597071739753147510", "1352064829373753369", "1819143058269664491", "5298658322266349867", "484098409715496609", "1509298870501177834", "8315304726498020489", "4517347494809157163", "4125082921713097591", "4034410354244703458", "6694150786423267054", "7812351041052251725", "8724016426758221675", "5625441911804036130", "5141160037803492551", "1933090292314839845", "4067247369040838727", "205046310882349082", "3862987590364904917", "7300670902350806533", "2642537708102310800", "6021120783993445049", "4929642278204623369", "1899411365634409623", "624188179249536931", "3394589833825593323", "3266758657690987081" };
        internal static void ConfigureNew(RectTransform filter)
        {
            var host=filter;while(host.parent is RectTransform parent)host=parent;
            var scene=host.gameObject.scene;Exception failure=null;
            try
            {
                EnhanceLayoutAuthor.WithFrame(host,()=>
                {
                    if(filter.rect.width<=0||Mathf.Abs(filter.rect.height-1080)>.003f)throw new InvalidOperationException("Artifact filter requires its actual positive-width/1080-height authored host.");
                    var layout=filter.GetComponent<ArtifactFilterLayout>();if(!layout)layout=filter.gameObject.AddComponent<ArtifactFilterLayout>();layout.Configure(filter);
                    var authored=layout.OwnedRects.ToDictionary(rect=>rect,rect=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});
                    layout.enabled=false;foreach(var pair in authored){pair.Key.anchorMin=pair.Value[0];pair.Key.anchorMax=pair.Value[1];pair.Key.anchoredPosition=pair.Value[2];pair.Key.sizeDelta=pair.Value[3];}layout.enabled=true;
                });
            }
            catch(Exception error){failure=error;throw;}
            finally
            {
                try{if(host&&host.gameObject.scene!=scene){if(host.parent)throw new InvalidOperationException("Filter host parent was not restored before its scene.");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host.gameObject,scene);}}
                catch(Exception cleanup) when(failure!=null){throw new AggregateException("Filter authoring and scene restoration both failed.",failure,cleanup);}
            }
        }
        [MenuItem("Tools/游戏主页/更新神器排序筛选布局")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_FILTER_GEN");if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a new absolute filter generation directory.");Directory.CreateDirectory(output);
            var assets=NameAssetDb.GetDependencies(Hero).Where(p=>p.StartsWith("Assets/Game/",StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.Ordinal)).Append(AssetNamePaths.ResolveAsset(Hero)).Distinct();
            var original=assets.SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,File.ReadAllBytes);string path=AssetNamePaths.ResolveAsset(Hero);var errors=new List<string>();
            Application.LogCallback observe=(message,stack,type)=>{if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);};Application.logMessageReceived+=observe;
            try
            {
                if(NameAssetDb.AssetPathToGUID(Hero)!=Guid)throw new InvalidOperationException("Artifact filter Hero GUID changed.");File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),original[path]);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),original[path+".meta"]);
                var source=NameAssetDb.LoadAssetAtPath<GameObject>(Hero);var filter=(RectTransform)source.GetComponent<BindingMap>().Require<BindingMap>("artifactListOptions").transform;
                string root=Id(filter.gameObject);var refs=filter.GetComponentsInChildren<RectTransform>(true).Where(rect=>Ids.Contains(Id(rect))).ToDictionary(rect=>Relative(rect,source.transform),Id);
                if(refs.Count!=42||!new HashSet<string>(refs.Values).SetEquals(Ids))throw new InvalidOperationException("Artifact filter original42 identity closure changed.");
                var loaded=NamePrefabs.LoadPrefabContents(Hero);Dictionary<string,Vector2[]> changes;Exception contentError=null;
                try
                {
                    var live=(RectTransform)loaded.GetComponent<BindingMap>().Require<BindingMap>("artifactListOptions").transform;ConfigureNew(live);
                    changes=live.GetComponent<ArtifactFilterLayout>().OwnedRects.ToDictionary(rect=>refs[Relative(rect,loaded.transform)],rect=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});
                    if(changes.Count!=42)throw new InvalidOperationException("Artifact filter requires its original42 source Rects.");
                    if(!NamePrefabs.SaveAsPrefabAsset(loaded,Hero))throw new InvalidOperationException("Artifact filter candidate save failed.");
                }
                catch(Exception error){contentError=error;throw;}
                finally{try{NamePrefabs.UnloadPrefabContents(loaded);}catch(Exception cleanup) when(contentError!=null){throw new AggregateException("Filter save and prefab cleanup both failed.",contentError,cleanup);}}
                var owner=NameAssetDb.LoadAssetAtPath<GameObject>(Hero).GetComponent<BindingMap>().Require<BindingMap>("artifactListOptions").GetComponent<ArtifactFilterLayout>();string component=Id(owner),script=NameAssetDb.AssetPathToGUID(NameAssetDb.GetAssetPath(MonoScript.FromMonoBehaviour(owner)));
                byte[] merged=AppendOwner(EnhanceLayoutAuthor.MergeRects(original[path],changes),File.ReadAllBytes(path),root,component,script,changes.Keys);
                foreach(var file in original)File.WriteAllBytes(file.Key,file.Key==path?merged:file.Value);NameAssetDb.ImportAsset(Hero,ImportAssetOptions.ForceSynchronousImport);
                foreach(var file in original)if(!File.ReadAllBytes(file.Key).SequenceEqual(file.Key==path?merged:file.Value))throw new InvalidOperationException("Artifact filter changed undeclared raw bytes: "+file.Key);
                if(errors.Count!=0)throw new InvalidOperationException("Artifact filter generation emitted Unity error: "+errors[0]);File.WriteAllBytes(Path.Combine(output,"CandidateHero.prefab"),merged);
            }
            catch(Exception operationError)
            {
                var cleanupErrors=new List<Exception>();void Restore(){foreach(var file in original)try{File.WriteAllBytes(file.Key,file.Value);}catch(Exception error){cleanupErrors.Add(error);}}
                Restore();try{NameAssetDb.ImportAsset(Hero,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){cleanupErrors.Add(error);}Restore();if(cleanupErrors.Count!=0)throw new AggregateException("Filter authoring and exact rollback failed.",new[]{operationError}.Concat(cleanupErrors));throw;
            }
            finally{Application.logMessageReceived-=observe;}
        }
        static string Id(UnityEngine.Object value)
        {
            var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);var target=original?original:value;
            if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target,out string guid,out long id)||guid!=Guid)return "";return id.ToString(CultureInfo.InvariantCulture);
        }
        static string Relative(Transform value,Transform root)=>value==root?"":Relative(value.parent,root)+"/"+value.name+"["+value.GetSiblingIndex()+"]";
        static string Doc(string text,string id)=>Regex.Match(text,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)").Value;
        static byte[] AppendOwner(byte[] before,byte[] candidate,string root,string id,string script,IEnumerable<string> roles)
        {
            var utf8=new UTF8Encoding(false,true);string text=utf8.GetString(before),proposed=utf8.GetString(candidate),layout=Doc(proposed,id);var expected=roles.ToArray();
            void Validate(string doc)
            {
                if(!doc.StartsWith("--- !u!114 &"+id,StringComparison.Ordinal)||!Regex.IsMatch(doc,@"(?m)^  m_GameObject: \{fileID: "+Regex.Escape(root)+@"\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  m_Script: \{fileID: 11500000, guid: "+Regex.Escape(script)+@", type: 3\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  m_Enabled: 1\r?$"))throw new InvalidOperationException("Filter unique layout owner identity changed.");
                var refs=Regex.Matches(doc,@"(?m)^ +(?:- )?(?:[A-Za-z][A-Za-z0-9]*: )?\{fileID: (-?\d+)\}\r?$").Cast<Match>().Select(m=>m.Groups[1].Value).ToArray();
                if(expected.Length!=42||refs.Length!=42||refs.Distinct().Count()!=42||!new HashSet<string>(refs).SetEquals(expected))throw new InvalidOperationException("Filter owner must reference exactly42 original roles; root ownership is its GameObject.");
            }
            Validate(layout);string old=Doc(text,id);if(old!=""){Validate(old);if(old!=layout)throw new InvalidOperationException("Existing filter owner fields changed.");return before;}
            string go=Doc(text,root);var list=Regex.Match(go,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!go.StartsWith("--- !u!1 &"+root,StringComparison.Ordinal)||!list.Success)throw new InvalidOperationException("Filter original root component list missing.");
            string nl=list.Value.EndsWith("\r\n",StringComparison.Ordinal)?"\r\n":"\n";string changed=go.Remove(list.Index,list.Length).Insert(list.Index,list.Value+"  - component: {fileID: "+id+"}"+nl);return utf8.GetBytes(text.Replace(go,changed)+layout);
        }
    }
}
