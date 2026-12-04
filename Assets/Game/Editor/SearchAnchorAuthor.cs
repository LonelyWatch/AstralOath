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
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class SearchAnchorAuthor
    {
        const string Source="Assets/Game/Modules/Home/Res/Prefab/HeroSearchPanel.prefab";
        const string Home="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Tower="Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab";
        const string Guid="8c55ed311f216ca4e9a93b2285e571fa";
        static readonly string[] Ids={ "50301947500213602", "1299188515801482941", "5654916401289311710", "5990069998044758490", "799875803307997282", "7114344886849295508", "4306847023886702067", "6924465700129597840", "8479956985354725243", "7918757988565856672", "4752868517876819900" };
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        internal static void ConfigureNew(BindingMap map)
        {
            var root=(RectTransform)map.transform;var scene=map.gameObject.scene;Exception failure=null;
            try
            {
                EnhanceLayoutAuthor.WithFrame(root,()=>
                {
                    var layout=map.GetComponent<SearchPanelLayout>();if(!layout)layout=map.gameObject.AddComponent<SearchPanelLayout>();
                    layout.Configure(map,false);
                    // Bake the authored standard vectors before re-enabling driven layout,
                    // so a fresh full builder also serializes canonical base rectangles.
                    var authored=layout.OwnedRects.ToDictionary(rect=>rect,rect=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});
                    layout.enabled=false;
                    foreach(var pair in authored){pair.Key.anchorMin=pair.Value[0];pair.Key.anchorMax=pair.Value[1];pair.Key.anchoredPosition=pair.Value[2];pair.Key.sizeDelta=pair.Value[3];}
                    layout.enabled=true;
                });
            }
            catch(Exception error){failure=error;throw;}
            finally
            {
                try{if(root&&root.gameObject.scene!=scene){if(root.parent)throw new InvalidOperationException("Search frame root parent was not restored.");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root.gameObject,scene);}}
                catch(Exception cleanup) when(failure!=null){throw new AggregateException("Search authoring and scene ownership cleanup both failed.",failure,cleanup);}
            }
        }
        [MenuItem("Tools/游戏主页/更新共享英雄搜索布局")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_SEARCH_ANCHOR_GEN");
            if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a new absolute search generation directory.");
            Directory.CreateDirectory(output);
            var assets=NameAssetDb.GetDependencies(Source).Where(p=>p.StartsWith("Assets/Game/",StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.Ordinal)).Concat(new[]{Source,Home,Tower}.Select(AssetNamePaths.ResolveAsset)).Distinct();
            var original=assets.SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,File.ReadAllBytes);
            string source=AssetNamePaths.ResolveAsset(Source),home=AssetNamePaths.ResolveAsset(Home),tower=AssetNamePaths.ResolveAsset(Tower);var errors=new List<string>();
            Application.LogCallback observe=(message,stack,type)=>{if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);};Application.logMessageReceived+=observe;
            try
            {
                if(NameAssetDb.AssetPathToGUID(Source)!=Guid)throw new InvalidOperationException("Search original source GUID changed.");
                foreach(string p in new[]{source,home,tower}){File.WriteAllBytes(Path.Combine(output,"Before"+Path.GetFileName(p)),original[p]);File.WriteAllBytes(Path.Combine(output,"Before"+Path.GetFileName(p)+".meta"),original[p+".meta"]);}
                var saved=NameAssetDb.LoadAssetAtPath<GameObject>(Source);string rootId=Id(saved);var originals=saved.GetComponentsInChildren<RectTransform>(true).Where(r=>Ids.Contains(Id(r))).ToDictionary(r=>Relative(r,saved.transform),Id);
                if(originals.Count!=11||!new HashSet<string>(originals.Values).SetEquals(Ids))throw new InvalidOperationException("Search original11 source identities are incomplete.");
                string panelId=Id(saved.GetComponent<BindingMap>().Require<RectTransform>("panel"));
                var loaded=NamePrefabs.LoadPrefabContents(Source);Dictionary<string,Vector2[]> changes;Exception contentError=null;
                try
                {
                    ConfigureNew(loaded.GetComponent<BindingMap>());var layout=loaded.GetComponent<SearchPanelLayout>();
                    changes=layout.OwnedRects.ToDictionary(r=>originals[Relative(r,loaded.transform)],r=>new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});
                    if(changes.Count!=11)throw new InvalidOperationException("Search owner requires exactly11 original roles.");
                    if(!NamePrefabs.SaveAsPrefabAsset(loaded,Source))throw new InvalidOperationException("Search owner candidate save failed.");
                }
                catch(Exception error){contentError=error;throw;}
                finally{try{NamePrefabs.UnloadPrefabContents(loaded);}catch(Exception cleanup) when(contentError!=null){throw new AggregateException("Search save and prefab cleanup both failed.",contentError,cleanup);}}
                var owner=NameAssetDb.LoadAssetAtPath<GameObject>(Source).GetComponent<SearchPanelLayout>();string component=Id(owner),script=NameAssetDb.AssetPathToGUID(NameAssetDb.GetAssetPath(MonoScript.FromMonoBehaviour(owner)));
                byte[] merged=AppendOwner(EnhanceLayoutAuthor.MergeRects(original[source],changes),File.ReadAllBytes(source),rootId,component,script);
                ValidateHome(original[home],component);byte[] formation=MergeFormation(original[tower],panelId,component);
                foreach(var file in original)File.WriteAllBytes(file.Key,file.Key==source?merged:file.Key==tower?formation:file.Value);
                NameAssetDb.ImportAsset(Source,ImportAssetOptions.ForceSynchronousImport);NameAssetDb.ImportAsset(Tower,ImportAssetOptions.ForceSynchronousImport);
                foreach(var file in original)if(!File.ReadAllBytes(file.Key).SequenceEqual(file.Key==source?merged:file.Key==tower?formation:file.Value))throw new InvalidOperationException("Search narrow authoring changed undeclared raw bytes: "+file.Key);
                if(errors.Count!=0)throw new InvalidOperationException("Search generation emitted Unity error: "+errors[0]);
                File.WriteAllBytes(Path.Combine(output,"CandidateSearch.prefab"),merged);File.WriteAllBytes(Path.Combine(output,"CandidateTower.prefab"),formation);
            }
            catch(Exception operationError)
            {
                var rollbackErrors=new List<Exception>();void Restore(){foreach(var file in original)try{File.WriteAllBytes(file.Key,file.Value);}catch(Exception error){rollbackErrors.Add(error);}}
                Restore();foreach(string p in new[]{Source,Tower})try{NameAssetDb.ImportAsset(p,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){rollbackErrors.Add(error);}Restore();
                if(rollbackErrors.Count!=0)throw new AggregateException("Search authoring and exact rollback failed.",new[]{operationError}.Concat(rollbackErrors));throw;
            }
            finally{Application.logMessageReceived-=observe;}
        }
        static string Id(Object value)
        {
            var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);var source=original?original:value;
            if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long id)||guid!=Guid)return "";
            return id.ToString(CultureInfo.InvariantCulture);
        }
        static string Relative(Transform value,Transform root)=>value==root?"":Relative(value.parent,root)+"/"+value.name+"["+value.GetSiblingIndex()+"]";
        static string Doc(string text,string id)=>Regex.Match(text,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)").Value;
        static byte[] AppendOwner(byte[] before,byte[] candidate,string root,string id,string script)
        {
            string text=Utf8.GetString(before),proposed=Utf8.GetString(candidate),layout=Doc(proposed,id);
            void Validate(string doc)
            {
                if(!doc.StartsWith("--- !u!114 &"+id,StringComparison.Ordinal)||!Regex.IsMatch(doc,@"(?m)^  m_GameObject: \{fileID: "+Regex.Escape(root)+@"\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  m_Script: \{fileID: 11500000, guid: "+Regex.Escape(script)+@", type: 3\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  m_Enabled: 1\r?$")||!Regex.IsMatch(doc,@"(?m)^  profile: 0\r?$"))throw new InvalidOperationException("Search unique owner identity/profile changed.");
                var refs=Regex.Matches(doc,@"(?m)^ +(?:- )?(?:[A-Za-z][A-Za-z0-9]*: )?\{fileID: (-?\d+)\}\r?$").Cast<Match>().Select(m=>m.Groups[1].Value).ToArray();
                if(refs.Length!=11||refs.Distinct().Count()!=11||!new HashSet<string>(refs).SetEquals(Ids))throw new InvalidOperationException("Search owner must reference exactly11 original Rects.");
            }
            Validate(layout);string old=Doc(text,id);
            if(old!=""){Validate(old);if(old!=layout)throw new InvalidOperationException("Existing search owner fields changed outside the declared scope.");return before;}
            string go=Doc(text,root);var components=Regex.Match(go,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");
            if(!go.StartsWith("--- !u!1 &"+root,StringComparison.Ordinal)||!components.Success)throw new InvalidOperationException("Search original root component list missing.");
            string newline=components.Value.EndsWith("\r\n",StringComparison.Ordinal)?"\r\n":"\n";
            string changed=go.Remove(components.Index,components.Length).Insert(components.Index,components.Value+"  - component: {fileID: "+id+"}"+newline);
            return Utf8.GetBytes(text.Replace(go,changed)+layout);
        }
        static readonly Regex Entries=new Regex(@"(?m)^    - target: \{fileID: (-?\d+), guid: "+Guid+@", type: 3\}\r?\n      propertyPath: ([^\r\n]+)\r?\n      value: ([^\r\n]*)\r?\n      objectReference: \{fileID: (-?\d+)\}\r?\n");
        static string Instance(string text)
        {
            var docs=Regex.Matches(text,@"(?ms)^--- !u!1001 &-?\d+\r?\n.*?(?=^---|\z)").Cast<Match>().Where(m=>m.Value.Contains("m_SourcePrefab: {fileID: 100100000, guid: "+Guid+", type: 3}")).ToArray();
            if(docs.Length!=1)throw new InvalidOperationException("Each search consumer must retain its unique original source instance.");return docs[0].Value;
        }
        static bool VectorField(string field)=>Regex.IsMatch(field,@"^m_(AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.[xy]$");
        static void ValidateHome(byte[] bytes,string owner)
        {
            foreach(Match entry in Entries.Matches(Instance(Utf8.GetString(bytes))))
                if(Ids.Contains(entry.Groups[1].Value)&&VectorField(entry.Groups[2].Value)||entry.Groups[1].Value==owner)throw new InvalidOperationException("Home search has an unexpected geometry/profile override.");
        }
        static byte[] MergeFormation(byte[] bytes,string panel,string owner)
        {
            // Unity Mono retained the float arguments in its wider evaluation stack
            // until Vector2 storage. Match that saved result explicitly on pure .NET too.
            float left=.510f,top=.164f,width=.326f,height=.545f;
            string text=Utf8.GetString(bytes),doc=Instance(text);var expected=new Dictionary<string,float>{{"m_AnchorMin.x",left},{"m_AnchorMin.y",(float)(1d-top-height)},{"m_AnchorMax.x",(float)((double)left+width)},{"m_AnchorMax.y",(float)(1d-top)}};var removed=new HashSet<string>();bool configured=false;
            string changed=Entries.Replace(doc,entry=>
            {
                string target=entry.Groups[1].Value,field=entry.Groups[2].Value,value=entry.Groups[3].Value;
                if(target==owner)
                {
                    if(field!="profile"||value!="1"||entry.Groups[4].Value!="0"||configured)throw new InvalidOperationException("Formation search owner has an unknown/duplicate override.");configured=true;return entry.Value;
                }
                if(!Ids.Contains(target)||!VectorField(field))return entry.Value;
                if(target!=panel||!expected.TryGetValue(field,out float number)||float.Parse(value,CultureInfo.InvariantCulture)!=number||entry.Groups[4].Value!="0"||!removed.Add(field))throw new InvalidOperationException("Formation search has an undeclared original Rect override: "+target+"/"+field);
                return "";
            });
            if(configured){if(removed.Count!=0)throw new InvalidOperationException("Formation has both legacy geometry and a new owner profile.");return bytes;}
            if(removed.Count!=4)throw new InvalidOperationException("Formation search must have exactly its four original panel anchor overrides.");
            string newline=doc.Contains("\r\n")?"\r\n":"\n",marker="    m_RemovedComponents:";
            if(changed.IndexOf(marker,StringComparison.Ordinal)<0)throw new InvalidOperationException("Formation modification boundary missing.");
            string entryText="    - target: {fileID: "+owner+", guid: "+Guid+", type: 3}"+newline+"      propertyPath: profile"+newline+"      value: 1"+newline+"      objectReference: {fileID: 0}"+newline;
            changed=changed.Replace(marker,entryText+marker);return Utf8.GetBytes(text.Replace(doc,changed));
        }
    }
}
