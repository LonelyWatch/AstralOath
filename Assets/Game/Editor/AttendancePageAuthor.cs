using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Editor
{
    internal static class AttendancePageAuthor
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/MerurinAttendance.prefab",Day="Assets/Game/Modules/Home/Res/Prefab/MerurinAttendanceDay.prefab";
        static readonly string[] Fields={"m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta"};
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static RectTransform Child(Transform p,string name)=>p.Find(NodeLabel.Path(name)) as RectTransform??throw new InvalidDataException("Missing calendar role: "+name);
        static RectTransform[] Own(BindingMap map)
        {
            var paper=(RectTransform)map.Require<BindingMap>("day1").transform.parent;var composition=paper.parent;
            return new[]{map.Require<RawImage>("portrait").rectTransform,Child(composition,"Courier lower shade"),paper,Child(paper,"Title"),Child(paper,"Daily rule"),Child(composition,"Summary separator"),map.Require<GameText>("streak").rectTransform,map.Require<GameText>("collected").rectTransform};
        }
        static RectTransform[] Cells(BindingMap map)=>Enumerable.Range(1,28).Select(i=>(RectTransform)map.Require<BindingMap>("day"+i).transform).ToArray();
        static RectTransform[] Roles(BindingMap map)
        {
            var own=Own(map);var cells=Cells(map);var all=own.Concat(cells).ToArray();if(all.Length!=36||all.Distinct().Count()!=36||all.Any(r=>!r||!r.IsChildOf(map.transform)))throw new InvalidDataException("Calendar36 identities are not distinct descendants.");
            foreach(var r in own){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(r);if(original&&AssetDatabase.GetAssetPath(original)!=Page)throw new InvalidDataException("Calendar own role changed origin.");}
            var dayRoot=AssetDatabase.LoadAssetAtPath<GameObject>(Day).transform;foreach(var r in cells)if(PrefabUtility.GetCorrespondingObjectFromOriginalSource(r)!=dayRoot)throw new InvalidDataException("Calendar day root no longer references the original shared source.");
            if(cells.Any(r=>r.parent!=cells[0].parent))throw new InvalidDataException("The original28 cells must share their actual paper owner.");int pending=all.Count(r=>!Canonical(r));if(pending!=0&&pending!=36)throw new InvalidDataException("Partial calendar migration: "+pending);return all;
        }
        static Dictionary<RectTransform,Vector2[]> Poses(BindingMap map,RectTransform[] roles)
        {
            var poses=new Dictionary<RectTransform,Vector2[]>();if(roles.Length==0)return poses;var addresses=roles.ToDictionary(r=>r,r=>Address(map.transform,r));var host=new GameObject("CalendarPreview",typeof(RectTransform));host.SetActive(false);((RectTransform)host.transform).sizeDelta=new Vector2(1920,1080);GameObject preview=null;
            try
            {
                preview=Object.Instantiate(map.gameObject,host.transform,false);var root=(RectTransform)preview.transform;root.anchorMin=root.anchorMax=Vector2.one*.5f;root.sizeDelta=new Vector2(1920,1080);root.anchoredPosition=Vector2.zero;
                foreach(var b in preview.GetComponentsInChildren<Behaviour>(true))if(b is AudioSource||b is RawImage||b is Animator||b is Animation||(b.GetType().FullName??"").Contains("Spine"))b.enabled=false;
                var view=new MerurinAttendance();typeof(UIBaseView).GetMethod("Attach",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,new object[]{preview});host.SetActive(true);preview.SetActive(true);LayoutRebuilder.ForceRebuildLayoutImmediate(root);root.ForceUpdateRectTransforms();
                var paper=(RectTransform)preview.GetComponent<BindingMap>().Require<BindingMap>("day1").transform.parent;var composition=(RectTransform)paper.parent;var fit=composition.GetComponent<AspectRatioFitter>();if(!fit||!fit.enabled||fit.aspectMode!=AspectRatioFitter.AspectMode.FitInParent||fit.aspectRatio!=16f/9f||Vector2.Distance(composition.rect.size,new Vector2(1920,1080))>.003f)throw new InvalidDataException("Native calendar16:9 design owner was not resolved positively.");
                typeof(MerurinAttendance).GetMethod("FitCalendarLayout",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,null);
                foreach(var pair in addresses){var r=(RectTransform)At(root,pair.Value);var parent=r.parent as RectTransform;if(r.name!=pair.Key.name||!r.GetComponents<Component>().Select(c=>c.GetType()).SequenceEqual(pair.Key.GetComponents<Component>().Select(c=>c.GetType()))||!parent||parent.rect.width<=0||parent.rect.height<=0||r.rect.width<=0||r.rect.height<=0||!Canonical(r))throw new InvalidDataException("Calendar role design geometry/provenance changed: "+r.name);poses.Add(pair.Key,new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});}
            }
            finally{if(preview)Object.DestroyImmediate(preview);Object.DestroyImmediate(host);}return poses;
        }
        internal static void ConfigureNew(BindingMap map)
        {foreach(var p in Poses(map,Roles(map).Where(r=>!Canonical(r)).ToArray())){var r=p.Key;var v=p.Value;r.anchorMin=v[0];r.anchorMax=v[1];r.anchoredPosition=v[2];r.sizeDelta=v[3];}}
        static string Local(Object o,string path){if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(path))throw new InvalidDataException("Calendar source identity is not local to "+path);return id.ToString(CultureInfo.InvariantCulture);}
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){if(!node)throw new InvalidDataException("Calendar role escaped root.");a.Push(node.GetSiblingIndex());}return a.ToArray();}
        static Transform At(Transform root,int[] address){foreach(int i in address)root=root.GetChild(i);return root;}
        static string Number(float v)=>v.ToString("R",CultureInfo.InvariantCulture);
        static string Vector(Vector2 v)=>"{x: "+Number(v.x)+", y: "+Number(v.y)+"}";
        static void NativeRequire(byte[] bytes,string id,RectTransform r){var saved=new SummonRectPatch.SavedVectors(bytes);saved.Require(id,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);saved.Require(id,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);saved.Require(id,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);saved.Require(id,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
        static byte[] MergeCells(byte[] input,JObject cells,bool verifyOld)
        {
            string text=Encoding.UTF8.GetString(input);foreach(var entry in cells.Properties())
            {
                var info=(JObject)entry.Value;string guid=(string)info["guid"],target=(string)info["target"];
                var doc=Regex.Match(text,@"(?ms)^--- !u!1001 &"+Regex.Escape(entry.Name)+@"\r?\nPrefabInstance:\r?\n.*?(?=^--- !u!|\z)");if(!doc.Success||!Regex.IsMatch(doc.Value,@"(?m)^  m_SourcePrefab: \{fileID: 100100000, guid: "+guid+@", type: 3\}\r?$"))throw new InvalidDataException("Calendar original instance/source root is not unique.");string updated=doc.Value;
                foreach(var property in ((JObject)info["fields"]).Properties())
                {
                    var rx=new Regex(@"(?m)^    - target: \{fileID: "+target+@", guid: "+guid+@", type: 3\}\r?\n      propertyPath: "+Regex.Escape(property.Name)+@"\r?\n      value: ([^\r\n]*)\r?\n      objectReference: \{fileID: 0\}\r?$");var matches=rx.Matches(updated);if(matches.Count!=1)throw new InvalidDataException("Calendar requires exactly one existing original scalar override: "+entry.Name+"/"+property.Name);var found=matches[0];if(verifyOld&&float.Parse(found.Groups[1].Value,CultureInfo.InvariantCulture)!=info["old"][property.Name].Value<float>())throw new InvalidDataException("Calendar original raw/native scalar differed.");int start=found.Groups[1].Index;updated=updated.Substring(0,start)+(string)property.Value+updated.Substring(start+found.Groups[1].Length);
                }
                text=text.Substring(0,doc.Index)+updated+text.Substring(doc.Index+doc.Length);
            }return Encoding.UTF8.GetBytes(text);
        }
        [MenuItem("Tools/UI/迁移签到页面布局")]
        public static void GenerateAttendancePage()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_ATTEND_PAGE_GENERATE");if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use a fresh empty absolute ASTRAL_ATTEND_PAGE_GENERATE.");var before=File.ReadAllBytes(Page);var meta=File.ReadAllBytes(Page+".meta");var dayBytes=File.ReadAllBytes(Day);var dayMeta=File.ReadAllBytes(Day+".meta");var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var map=source.GetComponent<BindingMap>();var roles=Roles(map);bool pending=roles.Any(r=>!Canonical(r));var own=Own(map);var cells=Cells(map);var poses=Poses(map,pending?roles:Array.Empty<RectTransform>());var ownChanges=new Dictionary<string,Vector2[]>();var ownCommands=new JObject();var cellCommands=new JObject();var addresses=roles.ToDictionary(r=>Address(map.transform,r),r=>ReferenceIdentity(r));
            if(pending)
            {
                foreach(var r in own){string id=Local(r,Page);NativeRequire(before,id,r);var v=poses[r];ownChanges.Add(id,v);ownCommands[id]=new JObject(Fields.Select((f,i)=>new JProperty(f,Vector(v[i]))));}
                var shared=AssetDatabase.LoadAssetAtPath<GameObject>(Day).transform;string target=Local(shared,Day),guid=AssetDatabase.AssetPathToGUID(Day);
                foreach(var r in cells){string instance=Local(PrefabUtility.GetPrefabInstanceHandle(r.gameObject),Page);var v=poses[r];var original=new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta};var values=new JObject();var old=new JObject();for(int i=0;i<Fields.Length;i++)for(int axis=0;axis<2;axis++){string name=Fields[i]+(axis==0?".x":".y");values[name]=Number(v[i][axis]);old[name]=original[i][axis];}cellCommands.Add(instance,new JObject{["guid"]=guid,["target"]=target,["fields"]=values,["old"]=old});}
            }
            var after=pending?MergeCells(EnhanceLayoutAuthor.MergeRects(before,ownChanges),cellCommands,true):before;Directory.CreateDirectory(output);File.WriteAllBytes(Path.Combine(output,"BeforePage.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforePage.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(output,"PlannedPage.prefab"),after);File.WriteAllText(Path.Combine(output,"Commands.json"),new JObject{["own"]=ownCommands,["instances"]=cellCommands}.ToString());bool written=false;
            try
            {
                if(pending)
                {
                    if(!File.ReadAllBytes(Page).SequenceEqual(before)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta)||!File.ReadAllBytes(Day).SequenceEqual(dayBytes)||!File.ReadAllBytes(Day+".meta").SequenceEqual(dayMeta))throw new IOException("Calendar sources changed during planning.");File.WriteAllBytes(Page,after);written=true;AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
                    if(!File.ReadAllBytes(Page).SequenceEqual(after)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta)||!File.ReadAllBytes(Day).SequenceEqual(dayBytes)||!File.ReadAllBytes(Day+".meta").SequenceEqual(dayMeta))throw new InvalidDataException("Calendar import exceeded original36 vectors/Day source boundary.");var current=AssetDatabase.LoadAssetAtPath<GameObject>(Page);foreach(var p in addresses){var r=(RectTransform)At(current.transform,p.Key);if(ReferenceIdentity(r)!=p.Value||!Canonical(r))throw new InvalidDataException("Calendar role identity/standard axes changed.");}if(Roles(current.GetComponent<BindingMap>()).Any(r=>!Canonical(r)))throw new InvalidDataException("Calendar36 closure remains noncanonical.");
                }
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=pending?"CalendarEightOwnAndTwentyEightExistingInstanceVectorsGenerated":"AlreadyCanonicalNoAssetWrite",["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["daySHA"]=Hash(dayBytes),["ownCount"]=ownCommands.Count,["instances"]=cellCommands.Count,["newDocuments"]=0,["newOverrides"]=0,["boundary"]="8ownfourvector+28existingPI originalDayRoot8scalar values only. AllUIDs/Map/GUID/meta/ARF/DaySource5layoutroles andothernative/foreignfieldsrawexact. RealView follows actualFitInParent composition withoutscalingfont. NoSave/newnodes/components/artifactIDtable/business/audio/reward changes."}.ToString());
            }
            catch{if(written){File.WriteAllBytes(Page,before);File.WriteAllBytes(Page+".meta",meta);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);}throw;}
        }
        static string ReferenceIdentity(Object o){if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long id))throw new InvalidDataException("Calendar persistent role identity missing.");return guid+":"+id.ToString(CultureInfo.InvariantCulture);}
        static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    }
}
