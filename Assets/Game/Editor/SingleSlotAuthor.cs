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
    public static class SingleSlotAuthor
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/SingleSlotEquipment.prefab",Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Guid="52b9bcf0fa9d81e418f292935efb04bc";
        static readonly string[] Ids={ "71849923136426810", "7891063617972992305", "135229634897305505", "207299981678254964", "3190142050111004209", "1356575707998185598", "1452942817952047632", "152580682557149759", "34188138636517197", "5683118314181202465", "2481225180168449859", "3382123241339569055", "6908862224209373894", "5673441267369366070", "255439576878777805", "6689025716495121966", "1435917452482167779", "1951183171396745549", "2280544412114987784", "1435763718572798347", "5701186960960112559", "6376999564186533776", "253261603081378314", "7013787288735323810", "3899494652615199059", "293978454686552518", "4679326756766536087", "804855102555907513", "3784472877131336148", "2751919266030223987", "122082630136311995", "5411872233608818540", "1001844257398153417", "4558183999824346384", "6759528306469561038", "489912835482875879", "4135938763164617733", "1677937906280613093", "8509181124263349905", "1725807589843180044", "7552122797727977618", "4629789787278849632", "4588171479789572402", "7611796333081519992", "1638771302506102587", "655861754283322514", "8919903468290682863", "6618010284592065250", "753678077003636315", "4307278062388214782", "4387805204094852500", "2930814435468262898", "5269085005784497648" };
        internal static void ConfigureNew(RectTransform root)
        {
            var map=root.GetComponent<BindingMap>();var row=(RectTransform)map.Require<GameObject>("row").transform;
            var chain=new List<RectTransform>();for(var current=row;current;current=current.parent as RectTransform)chain.Add(current);
            var host=chain[chain.Count-1];var active=chain.ToDictionary(rect=>rect,rect=>rect.gameObject.activeSelf);var scene=host.gameObject.scene;Exception failure=null;
            try
            {
                EnhanceLayoutAuthor.WithFrame(host,()=>
                {
                    try
                    {
                        foreach(var rect in chain.AsEnumerable().Reverse())rect.gameObject.SetActive(true);
                        if(root.rect.width<=0||Mathf.Abs(root.rect.height-1080)>.003f)throw new InvalidOperationException("Single slot requires its actual positive-width/1080-height host.");
                        var inner=row.GetComponent<SlotRowLayout>();if(!inner)inner=row.gameObject.AddComponent<SlotRowLayout>();inner.Configure(row);
                        var page=root.GetComponent<SingleSlotLayout>();if(!page)page=root.gameObject.AddComponent<SingleSlotLayout>();page.Configure(root);
                        if(page.OwnedRects.Intersect(inner.OwnedRects).Any()||page.OwnedRects.Count()!=49||inner.OwnedRects.Count()!=4)throw new InvalidOperationException("Single slot page49 and row4 must be disjoint.");
                        var authored=page.OwnedRects.Concat(inner.OwnedRects).ToDictionary(rect=>rect,rect=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});
                        page.enabled=false;inner.enabled=false;foreach(var pair in authored){pair.Key.anchorMin=pair.Value[0];pair.Key.anchorMax=pair.Value[1];pair.Key.anchoredPosition=pair.Value[2];pair.Key.sizeDelta=pair.Value[3];}inner.enabled=true;page.enabled=true;
                    }
                    finally{foreach(var rect in chain)rect.gameObject.SetActive(active[rect]);}
                });
            }
            catch(Exception error){failure=error;throw;}
            finally
            {
                try{if(host&&host.gameObject.scene!=scene){if(host.parent)throw new InvalidOperationException("Slot host parent was not restored before scene ownership.");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host.gameObject,scene);}}
                catch(Exception cleanup) when(failure!=null){throw new AggregateException("Slot authoring and scene restoration both failed.",failure,cleanup);}
            }
        }
        [MenuItem("Tools/游戏主页/更新单槽装备布局")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_SINGLE_SLOT_GEN");if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a new absolute filter generation directory.");Directory.CreateDirectory(output);
            var assets=NameAssetDb.GetDependencies(Page).Where(p=>p.StartsWith("Assets/Game/",StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.Ordinal)).Append(AssetNamePaths.ResolveAsset(Page)).Append(AssetNamePaths.ResolveAsset(Hero)).Distinct();
            var original=assets.SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,File.ReadAllBytes);string path=AssetNamePaths.ResolveAsset(Page);var errors=new List<string>();
            Application.LogCallback observe=(message,stack,type)=>{if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);};Application.logMessageReceived+=observe;
            try
            {
                if(NameAssetDb.AssetPathToGUID(Page)!=Guid)throw new InvalidOperationException("Single slot original GUID changed.");File.WriteAllBytes(Path.Combine(output,"BeforeSlot.prefab"),original[path]);File.WriteAllBytes(Path.Combine(output,"BeforeSlot.prefab.meta"),original[path+".meta"]);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),original[AssetNamePaths.ResolveAsset(Hero)]);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),original[AssetNamePaths.ResolveAsset(Hero)+".meta"]);
                var source=NameAssetDb.LoadAssetAtPath<GameObject>(Page);string pageGO=Id(source),rowGO=Id(source.GetComponent<BindingMap>().Require<GameObject>("row"));
                var refs=source.GetComponentsInChildren<RectTransform>(true).Where(rect=>Ids.Contains(Id(rect))).ToDictionary(rect=>Relative(rect,source.transform),Id);
                if(refs.Count!=53||!new HashSet<string>(refs.Values).SetEquals(Ids))throw new InvalidOperationException("Single slot original53 identity closure changed.");
                var loaded=NamePrefabs.LoadPrefabContents(Page);Dictionary<string,Vector2[]> changes;Exception contentError=null;
                try
                {
                    var live=(RectTransform)loaded.transform;ConfigureNew(live);var inner=loaded.GetComponent<BindingMap>().Require<GameObject>("row").GetComponent<SlotRowLayout>();
                    changes=loaded.GetComponent<SingleSlotLayout>().OwnedRects.Concat(inner.OwnedRects).ToDictionary(rect=>refs[Relative(rect,loaded.transform)],rect=>new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});
                    if(changes.Count!=53)throw new InvalidOperationException("Single slot requires exactly53 original source Rects.");
                    if(!NamePrefabs.SaveAsPrefabAsset(loaded,Page))throw new InvalidOperationException("Single slot candidate save failed.");
                }
                catch(Exception error){contentError=error;throw;}
                finally{try{NamePrefabs.UnloadPrefabContents(loaded);}catch(Exception cleanup) when(contentError!=null){throw new AggregateException("Slot save and cleanup both failed.",contentError,cleanup);}}
                var saved=NameAssetDb.LoadAssetAtPath<GameObject>(Page);var pageOwner=saved.GetComponent<SingleSlotLayout>();var rowOwner=saved.GetComponent<BindingMap>().Require<GameObject>("row").GetComponent<SlotRowLayout>();
                string Script(MonoBehaviour owner)=>NameAssetDb.AssetPathToGUID(NameAssetDb.GetAssetPath(MonoScript.FromMonoBehaviour(owner)));
                byte[] candidate=File.ReadAllBytes(path);byte[] merged=EnhanceLayoutAuthor.MergeRects(original[path],changes);
                merged=AppendOwner(merged,candidate,pageGO,Id(pageOwner),Script(pageOwner),pageOwner.OwnedRects.Select(Id),49);
                merged=AppendOwner(merged,candidate,rowGO,Id(rowOwner),Script(rowOwner),rowOwner.OwnedRects.Select(Id),4);
                foreach(var file in original)File.WriteAllBytes(file.Key,file.Key==path?merged:file.Value);NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);
                foreach(var file in original)if(!File.ReadAllBytes(file.Key).SequenceEqual(file.Key==path?merged:file.Value))throw new InvalidOperationException("Single slot changed undeclared raw bytes: "+file.Key);
                if(errors.Count!=0)throw new InvalidOperationException("Single slot generation emitted Unity error: "+errors[0]);File.WriteAllBytes(Path.Combine(output,"CandidateSlot.prefab"),merged);
            }
            catch(Exception operationError)
            {
                var cleanupErrors=new List<Exception>();void Restore(){foreach(var file in original)try{File.WriteAllBytes(file.Key,file.Value);}catch(Exception error){cleanupErrors.Add(error);}}
                Restore();try{NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){cleanupErrors.Add(error);}Restore();if(cleanupErrors.Count!=0)throw new AggregateException("Slot authoring and exact rollback failed.",new[]{operationError}.Concat(cleanupErrors));throw;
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
        static byte[] AppendOwner(byte[] before,byte[] candidate,string root,string id,string script,IEnumerable<string> roles,int count)
        {
            var utf8=new UTF8Encoding(false,true);string text=utf8.GetString(before),proposed=utf8.GetString(candidate),layout=Doc(proposed,id);var expected=roles.ToArray();
            void Validate(string doc)
            {
                if(!doc.StartsWith("--- !u!114 &"+id,StringComparison.Ordinal)||!Regex.IsMatch(doc,@"(?m)^  m_GameObject: \{fileID: "+Regex.Escape(root)+@"\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  m_Script: \{fileID: 11500000, guid: "+Regex.Escape(script)+@", type: 3\}\r?$")||!Regex.IsMatch(doc,@"(?m)^  m_Enabled: 1\r?$"))throw new InvalidOperationException("Slot unique layout owner identity changed.");
                var refs=Regex.Matches(doc,@"(?m)^ +(?:- )?(?:[A-Za-z][A-Za-z0-9]*: )?\{fileID: (-?\d+)\}\r?$").Cast<Match>().Select(m=>m.Groups[1].Value).ToArray();
                if(expected.Length!=count||refs.Length!=count||refs.Distinct().Count()!=count||!new HashSet<string>(refs).SetEquals(expected))throw new InvalidOperationException("Slot owner must reference only its declared original roles; root ownership is its GameObject.");
            }
            Validate(layout);string old=Doc(text,id);if(old!=""){Validate(old);if(old!=layout)throw new InvalidOperationException("Existing filter owner fields changed.");return before;}
            string go=Doc(text,root);var list=Regex.Match(go,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!go.StartsWith("--- !u!1 &"+root,StringComparison.Ordinal)||!list.Success)throw new InvalidOperationException("Slot original root component list missing.");
            string nl=list.Value.EndsWith("\r\n",StringComparison.Ordinal)?"\r\n":"\n";string changed=go.Remove(list.Index,list.Length).Insert(list.Index,list.Value+"  - component: {fileID: "+id+"}"+nl);return utf8.GetBytes(text.Replace(go,changed)+layout);
        }
    }
}
