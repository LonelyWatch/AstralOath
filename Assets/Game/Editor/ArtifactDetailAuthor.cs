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
    public static class ArtifactDetailAuthor
    {
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Guid="5df659e978850ac4abd5aaa2b21c121a";
        static readonly string[] Ids={ "6655084505296396551", "2342787522774004241", "2045607298497099711", "7000714664250460759", "1470389123997591165", "3492687933255311518", "4661824276609026552", "4899068025444657550", "4894861919396283758", "4686619345550840836", "1781530549338299079", "4863067274565049258", "1727398385911011715", "4536859859819220659", "6659037284607795120", "7931081884539752634", "6336310944927046200", "3520257663253462680", "371285954451772469", "6572194543293546121", "3572186848105942191", "3047816266479409519", "3861690314623762214", "7633519871968857942", "6741017154325950695", "9045355932674394555", "6869305204968476619", "39500620158491910", "3834086083614611293", "78656889120458006", "746968921537827815", "1113604701058940736", "5699524075674290857", "3147304168846391510", "311389101417919680", "4742466046919460032", "8732632631801655995", "4146414059706063571", "6905750106472071585", "4452993601960039825", "8162868082974545892", "4848489629116269840", "8994738913345843497", "8773966207833938752", "3640829987249186736", "5470430462069588392", "7154284823690963405", "4583291571753141301" };
        internal static void ConfigureNew(RectTransform detail)
        {
            var host=detail;while(host.parent is RectTransform parent)host=parent;
            var scene=host.gameObject.scene;Exception failure=null;
            try
            {
                EnhanceLayoutAuthor.WithFrame(host,()=>
                {
                    var parent=detail.parent as RectTransform;
                    if(!parent||parent.rect.width<=0||parent.rect.height<=0||detail.rect.width<=0||detail.rect.height<=0)throw new InvalidOperationException("Artifact detail requires actual positive authored parent and own dimensions.");
                    // Preserve the source authored rectangle. At runtime the existing
                    // LayoutBrowser remains the sole clamped-width/right-edge root writer.
                    var min=new Vector2(1,0);var max=Vector2.one;
                    var oldReference=detail.anchorMin+Vector2.Scale(detail.anchorMax-detail.anchorMin,detail.pivot);var next=min+Vector2.Scale(max-min,detail.pivot);
                    var position=detail.anchoredPosition+Vector2.Scale(oldReference-next,parent.rect.size);var delta=detail.rect.size-Vector2.Scale(max-min,parent.rect.size);
                    detail.anchorMin=min;detail.anchorMax=max;detail.anchoredPosition=position;detail.sizeDelta=delta;
                    var layout=detail.GetComponent<ArtifactDetailLayout>();if(!layout)layout=detail.gameObject.AddComponent<ArtifactDetailLayout>();layout.Configure(detail);
                    // Canonical base values must survive a fresh full-builder save too.
                    var authored=layout.OwnedRects.Where(rect=>rect!=detail).ToDictionary(rect=>rect,rect=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});
                    layout.enabled=false;foreach(var pair in authored){pair.Key.anchorMin=pair.Value[0];pair.Key.anchorMax=pair.Value[1];pair.Key.anchoredPosition=pair.Value[2];pair.Key.sizeDelta=pair.Value[3];}layout.enabled=true;
                });
            }
            catch(Exception error){failure=error;throw;}
            finally
            {
                try{if(host&&host.gameObject.scene!=scene){if(host.parent)throw new InvalidOperationException("Detail host parent was not restored before its scene.");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host.gameObject,scene);}}
                catch(Exception cleanup) when(failure!=null){throw new AggregateException("Detail authoring and scene restoration both failed.",failure,cleanup);}
            }
        }
        [MenuItem("Tools/游戏主页/更新神器背包详情布局")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_DETAIL_GEN");if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a new absolute detail generation directory.");Directory.CreateDirectory(output);
            var assets=NameAssetDb.GetDependencies(Hero).Where(p=>p.StartsWith("Assets/Game/",StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.Ordinal)).Append(AssetNamePaths.ResolveAsset(Hero)).Distinct();
            var original=assets.SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,File.ReadAllBytes);string path=AssetNamePaths.ResolveAsset(Hero);var errors=new List<string>();
            Application.LogCallback observe=(message,stack,type)=>{if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);};Application.logMessageReceived+=observe;
            try
            {
                if(NameAssetDb.AssetPathToGUID(Hero)!=Guid)throw new InvalidOperationException("Artifact detail Hero GUID changed.");File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),original[path]);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),original[path+".meta"]);
                var source=NameAssetDb.LoadAssetAtPath<GameObject>(Hero);var detail=(RectTransform)source.GetComponent<BindingMap>().Require<GameObject>("artifactDetail").transform;
                string root=Id(detail.gameObject),rootRect=Id(detail);var refs=detail.GetComponentsInChildren<RectTransform>(true).Where(rect=>Ids.Contains(Id(rect))).ToDictionary(rect=>Relative(rect,source.transform),Id);
                if(refs.Count!=48||!new HashSet<string>(refs.Values).SetEquals(Ids))throw new InvalidOperationException("Artifact detail original48 identity closure changed.");
                var loaded=NamePrefabs.LoadPrefabContents(Hero);Dictionary<string,Vector2[]> changes;Exception contentError=null;
                try
                {
                    var live=(RectTransform)loaded.GetComponent<BindingMap>().Require<GameObject>("artifactDetail").transform;ConfigureNew(live);
                    changes=live.GetComponent<ArtifactDetailLayout>().OwnedRects.ToDictionary(rect=>refs[Relative(rect,loaded.transform)],rect=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});
                    if(changes.Count!=48)throw new InvalidOperationException("Artifact detail requires its original48 source Rects.");
                    if(!NamePrefabs.SaveAsPrefabAsset(loaded,Hero))throw new InvalidOperationException("Artifact detail candidate save failed.");
                }
                catch(Exception error){contentError=error;throw;}
                finally{try{NamePrefabs.UnloadPrefabContents(loaded);}catch(Exception cleanup) when(contentError!=null){throw new AggregateException("Detail save and prefab cleanup both failed.",contentError,cleanup);}}
                var owner=NameAssetDb.LoadAssetAtPath<GameObject>(Hero).GetComponent<BindingMap>().Require<GameObject>("artifactDetail").GetComponent<ArtifactDetailLayout>();string component=Id(owner),script=NameAssetDb.AssetPathToGUID(NameAssetDb.GetAssetPath(MonoScript.FromMonoBehaviour(owner)));
                byte[] merged=AppendOwner(EnhanceLayoutAuthor.MergeRects(original[path],changes),File.ReadAllBytes(path),root,component,script,changes.Keys.Where(id=>id!=rootRect));
                foreach(var file in original)File.WriteAllBytes(file.Key,file.Key==path?merged:file.Value);NameAssetDb.ImportAsset(Hero,ImportAssetOptions.ForceSynchronousImport);
                foreach(var file in original)if(!File.ReadAllBytes(file.Key).SequenceEqual(file.Key==path?merged:file.Value))throw new InvalidOperationException("Artifact detail changed undeclared raw bytes: "+file.Key);
                if(errors.Count!=0)throw new InvalidOperationException("Artifact detail generation emitted Unity error: "+errors[0]);File.WriteAllBytes(Path.Combine(output,"CandidateHero.prefab"),merged);
            }
            catch(Exception operationError)
            {
                var cleanupErrors=new List<Exception>();void Restore(){foreach(var file in original)try{File.WriteAllBytes(file.Key,file.Value);}catch(Exception error){cleanupErrors.Add(error);}}
                Restore();try{NameAssetDb.ImportAsset(Hero,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){cleanupErrors.Add(error);}Restore();if(cleanupErrors.Count!=0)throw new AggregateException("Detail authoring and exact rollback failed.",new[]{operationError}.Concat(cleanupErrors));throw;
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
                if(!doc.StartsWith("--- !u!114 &"+id,StringComparison.Ordinal)||!Regex.IsMatch(doc,@"(?m)^  m_GameObject: \{fileID: "+Regex.Escape(root)+@"\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  m_Script: \{fileID: 11500000, guid: "+Regex.Escape(script)+@", type: 3\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  m_Enabled: 1\r?$"))throw new InvalidOperationException("Detail unique layout owner identity changed.");
                var refs=Regex.Matches(doc,@"(?m)^ +(?:- )?(?:[A-Za-z][A-Za-z0-9]*: )?\{fileID: (-?\d+)\}\r?$").Cast<Match>().Select(m=>m.Groups[1].Value).ToArray();
                if(expected.Length!=47||refs.Length!=47||refs.Distinct().Count()!=47||!new HashSet<string>(refs).SetEquals(expected))throw new InvalidOperationException("Detail owner must reference exactly47 original children; root ownership is its GameObject.");
            }
            Validate(layout);string old=Doc(text,id);if(old!=""){Validate(old);if(old!=layout)throw new InvalidOperationException("Existing detail owner fields changed.");return before;}
            string go=Doc(text,root);var list=Regex.Match(go,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!go.StartsWith("--- !u!1 &"+root,StringComparison.Ordinal)||!list.Success)throw new InvalidOperationException("Detail original root component list missing.");
            string nl=list.Value.EndsWith("\r\n",StringComparison.Ordinal)?"\r\n":"\n";string changed=go.Remove(list.Index,list.Length).Insert(list.Index,list.Value+"  - component: {fileID: "+id+"}"+nl);return utf8.GetBytes(text.Replace(go,changed)+layout);
        }
    }
}
