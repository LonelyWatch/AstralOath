using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class AvatarPlaceAuthor
    {
        const string DirectoryPage="Assets/Game/Modules/Arena/Res/Prefab/ArenaDirectory.prefab",Draft="Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab",Card="Assets/Game/Modules/Home/Res/Prefab/ArtifactInventoryCard.prefab",Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        sealed class Role{internal string Key;internal RectTransform Rect;internal bool Fixed;}
        internal static void CenterFixed(RectTransform rect)
        {
            if(rect.anchorMin.Equals(Vector2.one*.5f)&&rect.anchorMax.Equals(Vector2.one*.5f))return;
            var parent=rect.parent as RectTransform;if(!parent||parent.rect.width<=0||parent.rect.height<=0)throw new InvalidDataException("Fixed avatar requires its positive actual design parent.");
            Vector2 size=rect.rect.size,position=rect.anchoredPosition+Vector2.Scale(rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot)-Vector2.one*.5f,parent.rect.size);rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=size;rect.anchoredPosition=position;
        }
        static Role[] Resolve(string asset,BindingMap map)
        {
            Role R(string key,BindingMap value,bool fixedParent=false)=>new Role{Key=key,Rect=(RectTransform)value.transform,Fixed=fixedParent};
            if(asset==DirectoryPage)return new[]{R("Directory",map.Require<GameObject>("row").GetComponent<BindingMap>().Require<BindingMap>("avatar"))};
            if(asset==Draft)return new[]{R("Local",map.Require<BindingMap>("hostAvatar"),true),R("Remote",map.Require<BindingMap>("guestAvatar"),true)};
            if(asset==Card)return new[]{R("Wearer",map.Require<BindingMap>("artifactCardWearer"))};
            if(asset!=Hero)throw new InvalidDataException("Unknown avatar consumer asset.");var growth=map.Require<BindingMap>("growth");var item=map.Require<BindingMap>("bagGrowth").Require<BindingMap>("item");var penguin=item.Require<RectTransform>("art").Find(NodeLabel.Path("Penguin face"))?.GetComponent<BindingMap>();if(!penguin)throw new InvalidDataException("Original Growth roundavatar missing.");return Enumerable.Range(0,3).Select(i=>R("Chosen"+i,growth.Require<BindingMap>("chosenFace"+i),true)).Append(R("Penguin",penguin)).ToArray();
        }
        static void Configure(string asset,GameObject root)
        {
            var map=root.GetComponent<BindingMap>();if(asset==DirectoryPage){var layout=root.GetComponent<DirectoryLayout>();layout.SetLayoutHorizontal();layout.SetLayoutVertical();}
            if(asset==Hero)
            {
                var view=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,new object[]{root});foreach(var method in new[]{"FitEquipmentLayout","FitInventoryLayout"}){var call=typeof(HeroInventory).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic);call.Invoke(view,method=="FitInventoryLayout"?new object[]{false}:null);}var item=map.Require<BindingMap>("bagGrowth").Require<BindingMap>("item");item.GetComponent<EquipmentCardLayout>().SetPenguin(Resolve(asset,map).Single(role=>role.Key=="Penguin").Rect);
            }
            if(asset==Card)root.GetComponent<ArtifactCardLayout>().Arrange();foreach(var role in Resolve(asset,map))if(role.Fixed)CenterFixed(role.Rect);
        }
        static string Local(Object value,string asset)
        {
            var original=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(value,asset);if(!original&&AssetDatabase.GetAssetPath(value)==asset)original=value;if(!original||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id)||guid!=NameAssetDb.AssetPathToGUID(asset))throw new InvalidDataException("Avatar original host alias missing: "+asset+"/"+value.name);return id.ToString(CultureInfo.InvariantCulture);
        }
        static string Doc(string raw,string id){var found=Regex.Matches(raw,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(found.Count!=1)throw new InvalidDataException("Avatar original document missing/duplicate: "+id);return found[0].Value;}
        static JObject Plan(string asset,Role role,string raw)
        {
            string alias=Doc(raw,Local(role.Rect,asset));string instance=Regex.Match(alias,@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$").Groups[1].Value;string doc=Doc(raw,instance);string guid=Regex.Match(doc,@"(?m)^    m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}\r?$").Groups[1].Value;
            if(guid=="")guid=Regex.Match(doc,@"(?m)^  m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}\r?$").Groups[1].Value;var origin=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(role.Rect,AssetDatabase.GUIDToAssetPath(guid));if(!origin||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(origin,out string actual,out long target)||actual!=guid)throw new InvalidDataException("Avatar exact source root identity missing.");return new JObject{["role"]=role.Key,["instance"]=instance,["guid"]=guid,["target"]=target.ToString(CultureInfo.InvariantCulture)};
        }
        static JObject Values(RectTransform rect){var value=new JObject();void Add(string name,Vector2 pair){value[name+".x"]=pair.x.ToString("R",CultureInfo.InvariantCulture);value[name+".y"]=pair.y.ToString("R",CultureInfo.InvariantCulture);}Add("m_AnchorMin",rect.anchorMin);Add("m_AnchorMax",rect.anchorMax);Add("m_AnchoredPosition",rect.anchoredPosition);Add("m_SizeDelta",rect.sizeDelta);return value;}
        static JObject PenguinPlan(GameObject source,string raw)
        {
            var item=source.GetComponent<BindingMap>().Require<BindingMap>("bagGrowth").Require<BindingMap>("item");var alias=Doc(raw,Local(item,Hero));string instance=Regex.Match(alias,@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$").Groups[1].Value;string doc=Doc(raw,instance);string guid=Regex.Match(doc,@"(?m)^  m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}\r?$").Groups[1].Value;var component=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(item.GetComponent<EquipmentCardLayout>(),AssetDatabase.GUIDToAssetPath(guid));if(!component||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(component,out string actual,out long target)||actual!=guid)throw new InvalidDataException("Growth card original geometry owner missing.");string reference=Local(Resolve(Hero,source.GetComponent<BindingMap>()).Single(role=>role.Key=="Penguin").Rect,Hero);Doc(raw,reference);return new JObject{["instance"]=instance,["guid"]=guid,["target"]=target.ToString(CultureInfo.InvariantCulture),["reference"]=reference};
        }
        internal static byte[] MergePenguin(byte[] bytes,JObject plan)
        {
            string raw=Utf8.GetString(bytes),instance=(string)plan["instance"],guid=(string)plan["guid"],target=(string)plan["target"],reference=(string)plan["reference"];string doc=Doc(raw,instance);if(!doc.Contains("m_SourcePrefab: {fileID: 100100000, guid: "+guid+", type: 3}")||!Regex.IsMatch(reference,@"\A\d+\z")||!Regex.IsMatch(target,@"\A\d+\z"))throw new InvalidDataException("Growth card nullable reference identity changed.");Doc(raw,reference);string nl=doc.Contains("\r\n")?"\r\n":"\n";string entry="    - target: {fileID: "+target+", guid: "+guid+", type: 3}"+nl+"      propertyPath: penguin"+nl+"      value: "+nl+"      objectReference: {fileID: "+reference+"}"+nl;string pattern=@"(?m)^    - target: \{fileID: "+target+", guid: "+guid+@", type: 3\}\r?\n      propertyPath: penguin\r?\n      value:[^\r\n]*\r?\n      objectReference:[^\r\n]*\r?\n";var found=Regex.Matches(doc,pattern);if(found.Count>1)throw new InvalidDataException("Duplicate Growth nullable field.");string changed=found.Count==1?Regex.Replace(doc,pattern,entry):doc; if(found.Count==0){var header=Regex.Match(changed,@"(?m)^    m_Modifications:(?: \[\])?\r?\n");if(!header.Success)throw new InvalidDataException("Growth modifications missing.");changed=changed.Remove(header.Index,header.Length).Insert(header.Index,"    m_Modifications:"+nl+entry);}return Utf8.GetBytes(raw.Replace(doc,changed));
        }
        [MenuItem("Tools/游戏主页/更新玩家头像消费框")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_AVATAR_PLACE_GEN");if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use fresh absolute ASTRAL_AVATAR_PLACE_GEN.");Directory.CreateDirectory(output);string[] pages={DirectoryPage,Draft,Card,Hero};var paths=pages.SelectMany(page=>NameAssetDb.GetDependencies(page)).Where(path=>path.StartsWith("Assets/Game/",StringComparison.Ordinal)&&path.EndsWith(".prefab",StringComparison.Ordinal)).Concat(pages).Distinct();var before=paths.SelectMany(path=>new[]{path,path+".meta"}).ToDictionary(path=>path,File.ReadAllBytes);var merged=new Dictionary<string,byte[]>();var report=new JObject();var errors=new List<string>();Application.LogCallback observe=(message,stack,type)=>{if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);};Application.logMessageReceived+=observe;
            try
            {
                foreach(string asset in pages)
                {
                    string name=asset==DirectoryPage?"Directory":asset==Draft?"Draft":asset==Card?"Card":"Hero";File.WriteAllBytes(Path.Combine(output,"Before"+name+".prefab"),before[asset]);File.WriteAllBytes(Path.Combine(output,"Before"+name+".prefab.meta"),before[asset+".meta"]);string raw=Utf8.GetString(before[asset]);var source=NameAssetDb.LoadAssetAtPath<GameObject>(asset);var plans=Resolve(asset,source.GetComponent<BindingMap>()).ToDictionary(role=>role.Key,role=>Plan(asset,role,raw));JObject penguin=asset==Hero?PenguinPlan(source,raw):null;GameObject instance=null,frame=null;
                    try
                    {
                        instance=(GameObject)PrefabUtility.InstantiatePrefab(source);instance.SetActive(false);frame=new GameObject("AvatarDesignFrame",typeof(RectTransform));if(frame.scene!=instance.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(frame,instance.scene);((RectTransform)frame.transform).sizeDelta=new Vector2(1920,1080);instance.transform.SetParent(frame.transform,false);Configure(asset,instance);foreach(var role in Resolve(asset,instance.GetComponent<BindingMap>()))plans[role.Key]["values"]=Values(role.Rect);
                    }
                    finally{if(instance)Object.DestroyImmediate(instance);if(frame)Object.DestroyImmediate(frame);}
                    var plan=new JArray(plans.Values);byte[] bytes=ReviewPlaceAuthor.Merge(before[asset],plan);if(penguin!=null)bytes=MergePenguin(bytes,penguin);if(!ReviewPlaceAuthor.Merge(bytes,plan).SequenceEqual(bytes)||penguin!=null&&!MergePenguin(bytes,penguin).SequenceEqual(bytes))throw new InvalidDataException("Avatar raw merge is not idempotent.");merged.Add(asset,bytes);report[name]=new JObject{["path"]=asset,["roles"]=plan,["penguin"]=penguin};
                }
                foreach(var item in before)if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))throw new InvalidDataException("Avatar scene planning changed persistent bytes: "+item.Key);if(errors.Count!=0)throw new InvalidDataException("Avatar planning emitted Unity error: "+errors[0]);foreach(var item in merged)File.WriteAllBytes(item.Key,item.Value);foreach(string asset in pages)NameAssetDb.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);foreach(var item in before)if(!File.ReadAllBytes(item.Key).SequenceEqual(merged.TryGetValue(item.Key,out var value)?value:item.Value))throw new InvalidDataException("Avatar import changed undeclared raw bytes: "+item.Key);foreach(var item in report.Properties()){string asset=(string)item.Value["path"];File.WriteAllBytes(Path.Combine(output,"Candidate"+item.Name+".prefab"),merged[asset]);}File.WriteAllText(Path.Combine(output,"Applied.json"),report.ToString());
            }
            catch(Exception operation)
            {
                var failures=new List<Exception>();void Restore(){foreach(var item in before)try{if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))File.WriteAllBytes(item.Key,item.Value);}catch(Exception error){failures.Add(error);}}Restore();foreach(string asset in pages)try{NameAssetDb.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){failures.Add(error);}Restore();if(failures.Count!=0)throw new AggregateException("Avatar raw rollback failed.",new[]{operation}.Concat(failures));throw;
            }
            finally{Application.logMessageReceived-=observe;}
        }
    }
}
