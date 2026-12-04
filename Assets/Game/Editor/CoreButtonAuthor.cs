using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class CoreButtonAuthor
    {
        static readonly string[] Pages={"Assets/Game/Modules/Arena/Res/Prefab/ArenaCreateRoom.prefab","Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab","Assets/Game/Modules/Home/Res/Prefab/MerurinAttendance.prefab"};
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        internal static void ConfigureCreate(BindingMap map)=>Preview(map,true);
        internal static void ConfigureAttendance(BindingMap map)=>Preview(map,false);
        internal static void ConfigureDraft(BindingMap map)=>EnhanceLayoutAuthor.WithFrame((RectTransform)map.transform,()=>
        {
            var rect=(RectTransform)map.Require<GameButton>("action").transform;var parent=(RectTransform)rect.parent;
            if(Vector2.Distance(parent.rect.size,new Vector2(1497,1080))>.003f)throw new InvalidDataException("Draft action requires its existing1497x1080 native design parent.");
            AvatarPlaceAuthor.CenterFixed(rect);
        });
        static void Preview(BindingMap map,bool create)
        {
            GameObject host=null,clone=null;
            try
            {
                host=new GameObject("CoreButtonFrame",typeof(RectTransform));if(map.gameObject.scene.IsValid()&&host.scene!=map.gameObject.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host,map.gameObject.scene);((RectTransform)host.transform).sizeDelta=new Vector2(1920,1080);
                clone=Object.Instantiate(map.gameObject,host.transform,false);clone.SetActive(false);var root=(RectTransform)clone.transform;root.anchorMin=root.anchorMax=Vector2.one*.5f;root.sizeDelta=new Vector2(1920,1080);root.anchoredPosition=Vector2.zero;
                foreach(var audio in clone.GetComponentsInChildren<AudioSource>(true)){audio.enabled=false;audio.Stop();audio.clip=null;}
                foreach(var b in clone.GetComponentsInChildren<Behaviour>(true))if(b is Animator||b is Animation||b is RawImage)b.enabled=false;
                clone.SetActive(true);LayoutRebuilder.ForceRebuildLayoutImmediate(root);root.ForceUpdateRectTransforms();var preview=clone.GetComponent<BindingMap>();
                if(create)
                {
                    var owners=clone.GetComponentsInChildren<ArenaDialogLayout>(true);if(owners.Count(x=>x.Part==ArenaDialogLayout.Section.CreateFrame)!=1)throw new InvalidDataException("Original CreateFrame owner must remain unique.");
                    foreach(var owner in owners){owner.SetLayoutHorizontal();owner.SetLayoutVertical();}
                }
                else
                {
                    var composition=(RectTransform)preview.Require<BindingMap>("day1").transform.parent.parent;var fit=composition.GetComponent<AspectRatioFitter>();if(!fit||fit.aspectMode!=AspectRatioFitter.AspectMode.FitInParent||fit.aspectRatio!=16f/9f||Vector2.Distance(composition.rect.size,new Vector2(1920,1080))>.003f)throw new InvalidDataException("Attendance requires its actual positive16:9 composition.");
                    var view=new MerurinAttendance();typeof(UIBaseView).GetMethod("Attach",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,new object[]{clone});typeof(MerurinAttendance).GetMethod("FitCalendarLayout",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,null);
                }
                foreach(string key in create?new[]{"confirm","cancel"}:new[]{"confirm"})
                {
                    var actual=(RectTransform)preview.Require<GameButton>(key).transform;var target=(RectTransform)map.Require<GameButton>(key).transform;var parent=(RectTransform)actual.parent;if(parent.rect.width<=0||parent.rect.height<=0||actual.anchorMin!=Vector2.one*.5f||actual.anchorMax!=Vector2.one*.5f)throw new InvalidDataException("Core button native parent/point geometry was not initialized.");target.anchorMin=actual.anchorMin;target.anchorMax=actual.anchorMax;target.anchoredPosition=actual.anchoredPosition;target.sizeDelta=actual.sizeDelta;
                }
            }
            finally{if(clone)Object.DestroyImmediate(clone);if(host)Object.DestroyImmediate(host);}
        }
        static string Doc(string text,string id){var found=Regex.Matches(text,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(found.Count!=1)throw new InvalidDataException("Core original document missing/duplicate: "+id);return found[0].Value;}
        static string Local(RectTransform rect,string page){var value=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(rect,page);if(!value&&NameAssetDb.GetAssetPath(rect)==page)value=rect;if(!value||!NameAssetDb.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=NameAssetDb.AssetPathToGUID(page))throw new InvalidDataException("Core original local alias missing.");return id.ToString(CultureInfo.InvariantCulture);}
        static JObject Plan(RectTransform rect,string page,string raw,string key)
        {
            string alias=Local(rect,page),instance=Regex.Match(Doc(raw,alias),@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$").Groups[1].Value;string guid=Regex.Match(Doc(raw,instance),@"(?m)^  m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}\r?$").Groups[1].Value;var origin=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(rect,NameAssetDb.GUIDToAssetPath(guid));if(!origin||!NameAssetDb.TryGetGUIDAndLocalFileIdentifier(origin,out string actual,out long uid)||actual!=guid)throw new InvalidDataException("Core exact outer instance/source identity missing.");return new JObject{["role"]=key,["localAlias"]=alias,["instance"]=instance,["guid"]=guid,["target"]=uid.ToString(CultureInfo.InvariantCulture)};
        }
        static JObject Values(RectTransform rect)
        {var values=new JObject();void Add(string key,Vector2 v){values[key+".x"]=v.x.ToString("R",CultureInfo.InvariantCulture);values[key+".y"]=v.y.ToString("R",CultureInfo.InvariantCulture);}Add("m_AnchorMin",rect.anchorMin);Add("m_AnchorMax",rect.anchorMax);Add("m_AnchoredPosition",rect.anchoredPosition);Add("m_SizeDelta",rect.sizeDelta);return values;}
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_CORE_BUTTON_GEN");if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use fresh absolute ASTRAL_CORE_BUTTON_GEN.");Directory.CreateDirectory(output);var paths=Pages.SelectMany(page=>NameAssetDb.GetDependencies(page)).Where(p=>p.StartsWith("Assets/Game/",StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.Ordinal)).Concat(Pages).Distinct();var before=paths.SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,File.ReadAllBytes);var candidates=new Dictionary<string,byte[]>();var receipts=new JArray();var errors=new List<string>();Application.LogCallback observe=(message,stack,type)=>{if(type==LogType.Error||type==LogType.Assert||type==LogType.Exception)errors.Add(message);};Application.logMessageReceived+=observe;
            try
            {
                for(int i=0;i<Pages.Length;i++)
                {
                    string page=Pages[i],raw=Utf8.GetString(before[page]);File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab"),before[page]);File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab.meta"),before[page+".meta"]);var source=NameAssetDb.LoadAssetAtPath<GameObject>(page);var map=source.GetComponent<BindingMap>();string[] keys=i==0?new[]{"confirm","cancel"}:new[]{i==1?"action":"confirm"};var commands=new JArray(keys.Select(key=>Plan((RectTransform)map.Require<GameButton>(key).transform,page,raw,key)));GameObject clone=null;
                    try
                    {
                        clone=(GameObject)PrefabUtility.InstantiatePrefab(source);clone.SetActive(false);var target=clone.GetComponent<BindingMap>();if(i==0)ConfigureCreate(target);else if(i==1)ConfigureDraft(target);else ConfigureAttendance(target);foreach(var command in commands)command["values"]=Values((RectTransform)target.Require<GameButton>((string)command["role"]).transform);
                    }
                    finally{if(clone)Object.DestroyImmediate(clone);}
                    byte[] merged=ReviewPlaceAuthor.Merge(before[page],commands);if(!ReviewPlaceAuthor.Merge(merged,commands).SequenceEqual(merged))throw new InvalidDataException("Core exact raw merge must be idempotent.");candidates.Add(page,merged);File.WriteAllBytes(Path.Combine(output,"Candidate"+i+".prefab"),merged);receipts.Add(new JObject{["asset"]=page,["beforeSHA256"]=Hash(before[page]),["candidateSHA256"]=Hash(merged),["metaSHA256"]=Hash(before[page+".meta"]),["commands"]=commands});
                }
                if(receipts.Sum(r=>r["commands"].Count())!=4||errors.Count!=0)throw new InvalidDataException("Core4 planning count/Unity log contract failed.");foreach(var item in before)if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))throw new InvalidDataException("Core planning changed persistent dependency: "+item.Key);
                foreach(var page in Pages){File.WriteAllBytes(page,candidates[page]);NameAssetDb.ImportAsset(page,ImportAssetOptions.ForceSynchronousImport);foreach(var item in before){byte[] expected=candidates.TryGetValue(item.Key,out var planned)&&Pages.Take(Array.IndexOf(Pages,page)+1).Contains(item.Key)?planned:item.Value;if(!File.ReadAllBytes(item.Key).SequenceEqual(expected))throw new InvalidDataException("Core import changed undeclared bytes: "+item.Key);}}
                File.WriteAllText(Path.Combine(output,"Plan.json"),new JObject{["status"]="Core4ExactOuterConsumerOverridesGenerated",["paths"]=new JArray(Pages),["receipts"]=receipts,["newDocuments"]=0,["newGameObjects"]=0,["boundary"]="Only4 original outer PrefabInstance roots/32 Rect scalar fields. ExistingCommon inner roles, Map/styles/resources/UID/order/meta and all other dependency bytes exact. NativeCreateFrame and AttendanceView callbacks own actual parent dimensions; Draft1497x1080 positive native design is fixed. No SaveAsPrefabAsset."}.ToString());
            }
            catch(Exception operation)
            {
                var failures=new List<Exception>();void Restore(){foreach(var item in before)try{if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))File.WriteAllBytes(item.Key,item.Value);}catch(Exception error){failures.Add(error);}}Restore();try{foreach(var page in Pages)NameAssetDb.ImportAsset(page,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){failures.Add(error);}Restore();if(failures.Count!=0)throw new AggregateException("Core4 generation and rollback failed.",new[]{operation}.Concat(failures));throw;
            }
            finally{Application.logMessageReceived-=observe;}
        }
        static string Hash(byte[] bytes){using var sha=System.Security.Cryptography.SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    }
}
