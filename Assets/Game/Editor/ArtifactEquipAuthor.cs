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
    public static class ArtifactEquipAuthor
    {
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Guid="5df659e978850ac4abd5aaa2b21c121a";
        static readonly string[] Ids={ "2801423821312808440", "646968321758339062", "4782347236109406211", "7046891568414049579", "5192567022642029392", "1926456836915818884", "7853471380427848482", "381079589222598419", "78504513550486234", "5227084861667340368", "8361717211061718869", "8791167769616872", "3613146982735903282", "2640300989717528604", "6691825852141511653", "6478358213648906439", "5439094035399557560", "7125780292151601068", "5569741739784079601", "3608231968892009535", "4995566097697936429", "2236463160742768733", "1570303359099884569", "4376419214009585249", "3919310939736994814", "8907593554051883641", "2602940895737522258", "5629375378270026543", "7497039522640192635", "3801408345496447236", "1966385558040941238", "1523689278637292840", "1726237230831195136", "3694016629857559165", "7536055847118049845", "1444794563842982719", "5139334422424842151", "4533397994471448471", "15061077433938030", "4729029178230722445", "1830210661081066743", "5207191293202998077", "2058283489597582102", "3752897118721391238", "2109634691076976132", "1682343947224754603", "106514501893082046" };
        internal static void ConfigureNew(RectTransform picker)
        {
            var portrait=picker.GetComponentsInChildren<UnityEngine.UI.AspectRatioFitter>(true).Single(fit=>fit.aspectMode==UnityEngine.UI.AspectRatioFitter.AspectMode.FitInParent);
            if(portrait.aspectRatio!=378f/598f)throw new InvalidOperationException("Artifact picker native portrait aspect changed.");
            var chain=new List<RectTransform>();for(var current=(RectTransform)portrait.transform;current;current=current.parent as RectTransform)chain.Add(current);
            var host=chain[chain.Count-1];var active=chain.ToDictionary(rect=>rect,rect=>rect.gameObject.activeSelf);
            var scene=host.gameObject.scene;Exception failure=null;
            try
            {
                EnhanceLayoutAuthor.WithFrame(host,()=>
                {
                    try
                    {
                        foreach(var rect in chain.AsEnumerable().Reverse())rect.gameObject.SetActive(true);
                        if(picker.rect.width<=0||Mathf.Abs(picker.rect.height-1080)>.003f)throw new InvalidOperationException("Artifact picker requires its actual positive-width/1080-height authored host.");
                        var layout=picker.GetComponent<ArtifactEquipLayout>();if(!layout)layout=picker.gameObject.AddComponent<ArtifactEquipLayout>();layout.Configure(picker);
                        // Native ARF OnEnable owns the fitted plane. Refit after its own
                        // parent has been arranged, then bake only the47 owned roles.
                        bool enabled=portrait.enabled;try{portrait.enabled=false;portrait.enabled=true;layout.Arrange();}finally{portrait.enabled=enabled;}
                        var authored=layout.OwnedRects.ToDictionary(rect=>rect,rect=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});
                        layout.enabled=false;foreach(var pair in authored){pair.Key.anchorMin=pair.Value[0];pair.Key.anchorMax=pair.Value[1];pair.Key.anchoredPosition=pair.Value[2];pair.Key.sizeDelta=pair.Value[3];}layout.enabled=true;
                    }
                    finally{foreach(var rect in chain)rect.gameObject.SetActive(active[rect]);}
                });
            }
            catch(Exception error){failure=error;throw;}
            finally
            {
                try{if(host&&host.gameObject.scene!=scene){if(host.parent)throw new InvalidOperationException("Picker host parent was not restored before its scene.");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host.gameObject,scene);}}
                catch(Exception cleanup) when(failure!=null){throw new AggregateException("Picker authoring and scene restoration both failed.",failure,cleanup);}
            }
        }
        [MenuItem("Tools/游戏主页/更新神器替换布局")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_EQUIP_GEN");if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a new absolute picker generation directory.");Directory.CreateDirectory(output);
            var assets=NameAssetDb.GetDependencies(Hero).Where(p=>p.StartsWith("Assets/Game/",StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.Ordinal)).Append(AssetNamePaths.ResolveAsset(Hero)).Distinct();
            var original=assets.SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,File.ReadAllBytes);string path=AssetNamePaths.ResolveAsset(Hero);var errors=new List<string>();
            Application.LogCallback observe=(message,stack,type)=>{if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);};Application.logMessageReceived+=observe;
            try
            {
                if(NameAssetDb.AssetPathToGUID(Hero)!=Guid)throw new InvalidOperationException("Artifact picker Hero GUID changed.");File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),original[path]);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),original[path+".meta"]);
                var source=NameAssetDb.LoadAssetAtPath<GameObject>(Hero);var picker=(RectTransform)source.GetComponent<BindingMap>().Require<BindingMap>("artifactHeroEquipment").Require<GameObject>("picker").transform;
                string root=Id(picker.gameObject);var refs=picker.GetComponentsInChildren<RectTransform>(true).Where(rect=>Ids.Contains(Id(rect))).ToDictionary(rect=>Relative(rect,source.transform),Id);
                if(refs.Count!=47||!new HashSet<string>(refs.Values).SetEquals(Ids))throw new InvalidOperationException("Artifact picker original47 identity closure changed.");
                var loaded=NamePrefabs.LoadPrefabContents(Hero);Dictionary<string,Vector2[]> changes;Exception contentError=null;
                try
                {
                    var live=(RectTransform)loaded.GetComponent<BindingMap>().Require<BindingMap>("artifactHeroEquipment").Require<GameObject>("picker").transform;ConfigureNew(live);
                    changes=live.GetComponent<ArtifactEquipLayout>().OwnedRects.ToDictionary(rect=>refs[Relative(rect,loaded.transform)],rect=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});
                    if(changes.Count!=47)throw new InvalidOperationException("Artifact picker requires its original47 source Rects.");
                    if(!NamePrefabs.SaveAsPrefabAsset(loaded,Hero))throw new InvalidOperationException("Artifact picker candidate save failed.");
                }
                catch(Exception error){contentError=error;throw;}
                finally{try{NamePrefabs.UnloadPrefabContents(loaded);}catch(Exception cleanup) when(contentError!=null){throw new AggregateException("Equip save and prefab cleanup both failed.",contentError,cleanup);}}
                var owner=NameAssetDb.LoadAssetAtPath<GameObject>(Hero).GetComponent<BindingMap>().Require<BindingMap>("artifactHeroEquipment").Require<GameObject>("picker").GetComponent<ArtifactEquipLayout>();string component=Id(owner),script=NameAssetDb.AssetPathToGUID(NameAssetDb.GetAssetPath(MonoScript.FromMonoBehaviour(owner)));
                byte[] merged=AppendOwner(EnhanceLayoutAuthor.MergeRects(original[path],changes),File.ReadAllBytes(path),root,component,script,changes.Keys);
                foreach(var file in original)File.WriteAllBytes(file.Key,file.Key==path?merged:file.Value);NameAssetDb.ImportAsset(Hero,ImportAssetOptions.ForceSynchronousImport);
                foreach(var file in original)if(!File.ReadAllBytes(file.Key).SequenceEqual(file.Key==path?merged:file.Value))throw new InvalidOperationException("Artifact picker changed undeclared raw bytes: "+file.Key);
                if(errors.Count!=0)throw new InvalidOperationException("Artifact picker generation emitted Unity error: "+errors[0]);File.WriteAllBytes(Path.Combine(output,"CandidateHero.prefab"),merged);
            }
            catch(Exception operationError)
            {
                var cleanupErrors=new List<Exception>();void Restore(){foreach(var file in original)try{File.WriteAllBytes(file.Key,file.Value);}catch(Exception error){cleanupErrors.Add(error);}}
                Restore();try{NameAssetDb.ImportAsset(Hero,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){cleanupErrors.Add(error);}Restore();if(cleanupErrors.Count!=0)throw new AggregateException("Equip authoring and exact rollback failed.",new[]{operationError}.Concat(cleanupErrors));throw;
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
                if(!doc.StartsWith("--- !u!114 &"+id,StringComparison.Ordinal)||!Regex.IsMatch(doc,@"(?m)^  m_GameObject: \{fileID: "+Regex.Escape(root)+@"\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  m_Script: \{fileID: 11500000, guid: "+Regex.Escape(script)+@", type: 3\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  m_Enabled: 1\r?$"))throw new InvalidOperationException("Equip unique layout owner identity changed.");
                var refs=Regex.Matches(doc,@"(?m)^ +(?:- )?(?:[A-Za-z][A-Za-z0-9]*: )?\{fileID: (-?\d+)\}\r?$").Cast<Match>().Select(m=>m.Groups[1].Value).ToArray();
                if(expected.Length!=47||refs.Length!=47||refs.Distinct().Count()!=47||!new HashSet<string>(refs).SetEquals(expected))throw new InvalidOperationException("Equip owner must reference exactly47 original roles; root ownership is its GameObject.");
            }
            Validate(layout);string old=Doc(text,id);if(old!=""){Validate(old);if(old!=layout)throw new InvalidOperationException("Existing picker owner fields changed.");return before;}
            string go=Doc(text,root);var list=Regex.Match(go,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!go.StartsWith("--- !u!1 &"+root,StringComparison.Ordinal)||!list.Success)throw new InvalidOperationException("Equip original root component list missing.");
            string nl=list.Value.EndsWith("\r\n",StringComparison.Ordinal)?"\r\n":"\n";string changed=go.Remove(list.Index,list.Length).Insert(list.Index,list.Value+"  - component: {fileID: "+id+"}"+nl);return utf8.GetBytes(text.Replace(go,changed)+layout);
        }
    }
}
