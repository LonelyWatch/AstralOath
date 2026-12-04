using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    internal static class ReviewPlaceAuthor
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/EquipmentReview.prefab";
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        sealed class Role { internal string Key;internal Component Component;internal RectTransform Rect; }
        sealed class Command { internal string Role,Instance,Guid,Target;internal Dictionary<string,string> Values; }
        static bool Axis(float min,float max)=>min==max&&(min==0||min==.5f||min==1)||min==0&&max==1;
        static bool Standard(RectTransform rect)=>Axis(rect.anchorMin.x,rect.anchorMax.x)&&Axis(rect.anchorMin.y,rect.anchorMax.y);
        static Role[] Resolve(BindingMap map)
        {
            var body=map.Require<RectTransform>("body");if(Vector2.Distance(body.rect.size,new Vector2(1560,1005))>.003f)throw new InvalidDataException("Review placement owner must retain1560x1005.");
            var result=new List<Role>();
            void Add(BindingMap owner,string key,string role,Transform parent)
            {
                var component=owner.Require<Component>(key);var rect=(RectTransform)component.transform;
                if(rect.parent!=parent||!parent||!(parent is RectTransform container)||container.rect.width<=0||container.rect.height<=0)throw new InvalidDataException("Review placement lost its actual positive parent: "+role);
                var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);if(original&&AssetDatabase.GetAssetPath(original)==Page)throw new InvalidDataException("Existing Review-owned36 must remain outside this consumer closure.");
                result.Add(new Role{Key=role,Component=component,Rect=rect});
            }
            for(int i=0;i<3;i++)
            {
                var column=map.Require<BindingMap>("column"+i);if(column.transform.parent!=body||Vector2.Distance(((RectTransform)column.transform).rect.size,new Vector2(436.8f,683.4f))>.003f)throw new InvalidDataException("Review column design owner changed.");
                foreach(string key in new[]{"card","main","sub0","sub1","sub2","sub3","score","lock","remove","delete","extract","keep"})Add(column,key,"column"+i+"/"+key,column.transform);
            }
            Add(map,"close","close",body);Add(map,"refresh","refresh",body);Add(map,"refreshLabel","refreshLabel",map.Require<GameButton>("refresh").transform);
            if(result.Count!=39||result.Select(role=>role.Rect).Distinct().Count()!=39)throw new InvalidDataException("Review requires39 unique original consumer roles.");return result.ToArray();
        }
        internal static void ConfigureNew(BindingMap map)
        {
            foreach(var role in Resolve(map))
            {
                var rect=role.Rect;if(Standard(rect))continue;var parent=(RectTransform)rect.parent;Vector2 size=rect.rect.size;
                Vector2 position=rect.anchoredPosition+Vector2.Scale(rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot)-Vector2.one*.5f,parent.rect.size);
                rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=size;rect.anchoredPosition=position;
            }
        }
        static string Local(Object value)
        {
            var reference=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(value,Page);if(!reference&&AssetDatabase.GetAssetPath(value)==Page)reference=value;
            if(!reference||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(reference,out string guid,out long id)||guid!=NameAssetDb.AssetPathToGUID(Page))throw new InvalidDataException("Review persistent binding alias missing.");return id.ToString(CultureInfo.InvariantCulture);
        }
        static string Document(string text,string id)
        {
            var found=Regex.Matches(text,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(found.Count!=1)throw new InvalidDataException("Review raw document identity missing/duplicate: "+id);return found[0].Value;
        }
        static Command Plan(Role role,string raw)
        {
            string alias=Document(raw,Local(role.Component));var instance=Regex.Match(alias,@"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$");if(!instance.Success||instance.Groups[1].Value=="0")throw new InvalidDataException("Review consumer must retain its original source instance: "+role.Key);
            string doc=Document(raw,instance.Groups[1].Value);if(!doc.StartsWith("--- !u!1001 &",StringComparison.Ordinal))throw new InvalidDataException("Review consumer alias no longer names a PrefabInstance.");var source=Regex.Match(doc,@"(?m)^  m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}\r?$");if(!source.Success)throw new InvalidDataException("Review source prefab reference missing.");string path=AssetDatabase.GUIDToAssetPath(source.Groups[1].Value);var rect=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(role.Rect,path);
            if(!rect||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect,out string guid,out long target)||guid!=source.Groups[1].Value)throw new InvalidDataException("Review exact instance-local Rect target missing: "+role.Key);
            return new Command{Role=role.Key,Instance=instance.Groups[1].Value,Guid=guid,Target=target.ToString(CultureInfo.InvariantCulture)};
        }
        static Dictionary<string,string> Fields(RectTransform rect)
        {
            var result=new Dictionary<string,string>();void Add(string name,Vector2 value){result.Add(name+".x",value.x.ToString("R",CultureInfo.InvariantCulture));result.Add(name+".y",value.y.ToString("R",CultureInfo.InvariantCulture));}Add("m_AnchorMin",rect.anchorMin);Add("m_AnchorMax",rect.anchorMax);Add("m_AnchoredPosition",rect.anchoredPosition);Add("m_SizeDelta",rect.sizeDelta);return result;
        }
        static readonly Regex Entries=new Regex(@"(?m)^(?<head>    - target: \{fileID: (?<target>-?\d+), guid: (?<guid>[a-f0-9]{32}), type: 3\}\r?\n      propertyPath: (?<field>[^\r\n]+)\r?\n      value: )(?<value>[^\r\n]*)(?<tail>\r?\n      objectReference: (?<reference>[^\r\n]+)\r?\n)");
        internal static byte[] Merge(byte[] before,JArray plan)
        {
            string text=Utf8.GetString(before);
            foreach(var group in plan.GroupBy(command=>(string)command["instance"]))
            {
                string doc=Document(text,group.Key);if(!doc.StartsWith("--- !u!1001 &",StringComparison.Ordinal))throw new InvalidDataException("Review override owner is not a PrefabInstance.");var edits=new Dictionary<string,string>();
                foreach(var command in group)
                {
                    string guid=(string)command["guid"],id=(string)command["target"];if(!Regex.IsMatch(guid,@"\A[a-f0-9]{32}\z")||!Regex.IsMatch(id,@"\A-?\d+\z")||!doc.Contains("m_SourcePrefab: {fileID: 100100000, guid: "+guid+", type: 3}"))throw new InvalidDataException("Review original instance/source pairing changed.");
                    var values=(JObject)command["values"];if(values.Properties().Count()!=8)throw new InvalidDataException("Review placement must declare exactly8 Rect axes.");foreach(var value in values.Properties()){if(!Regex.IsMatch(value.Name,@"\Am_(AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.[xy]\z")||!float.TryParse((string)value.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out float number)||float.IsNaN(number)||float.IsInfinity(number))throw new InvalidDataException("Review override field/value is outside the Rect contract.");edits.Add(guid+"/"+id+"/"+value.Name,(string)value.Value);}
                }
                var seen=new HashSet<string>();string changed=Entries.Replace(doc,entry=>
                {
                    string key=entry.Groups["guid"].Value+"/"+entry.Groups["target"].Value+"/"+entry.Groups["field"].Value;if(!edits.TryGetValue(key,out string value))return entry.Value;if(!seen.Add(key)||entry.Groups["reference"].Value!="{fileID: 0}")throw new InvalidDataException("Review Rect override is duplicated or contains an object reference.");return entry.Groups["head"].Value+value+entry.Groups["tail"].Value;
                });
                string newline=doc.Contains("\r\n")?"\r\n":"\n";var missing=edits.Where(pair=>!seen.Contains(pair.Key)).ToArray();if(missing.Length!=0)
                {
                    var marker=Regex.Match(changed,@"(?m)^    m_RemovedComponents:");if(!marker.Success||!Regex.IsMatch(changed,@"(?m)^    m_Modifications:\r?$"))throw new InvalidDataException("Review original modification list boundary missing.");var additions=new StringBuilder();foreach(var pair in missing){var key=pair.Key.Split('/');additions.Append("    - target: {fileID: "+key[1]+", guid: "+key[0]+", type: 3}"+newline+"      propertyPath: "+key[2]+newline+"      value: "+pair.Value+newline+"      objectReference: {fileID: 0}"+newline);}changed=changed.Insert(marker.Index,additions.ToString());
                }
                text=text.Replace(doc,changed);
            }
            return Utf8.GetBytes(text);
        }
        [MenuItem("Tools/游戏主页/更新装备整理消费锚点")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_REVIEW39_GEN"),path=AssetNamePaths.ResolveAsset(Page);if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a fresh absolute ASTRAL_REVIEW39_GEN.");Directory.CreateDirectory(output);
            var paths=NameAssetDb.GetDependencies(Page).Where(p=>p.StartsWith("Assets/Game/",StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.Ordinal)).Concat(new[]{path}).Distinct();var original=paths.SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,File.ReadAllBytes);byte[] before=original[path];File.WriteAllBytes(Path.Combine(output,"BeforeReview.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeReview.prefab.meta"),original[path+".meta"]);GameObject instance=null;
            try
            {
                var source=NameAssetDb.LoadAssetAtPath<GameObject>(Page);var roles=Resolve(source.GetComponent<BindingMap>());var commands=roles.Select(role=>Plan(role,Utf8.GetString(before))).ToDictionary(command=>command.Role);instance=(GameObject)PrefabUtility.InstantiatePrefab(source);instance.SetActive(false);ConfigureNew(instance.GetComponent<BindingMap>());var authored=Resolve(instance.GetComponent<BindingMap>()).ToDictionary(role=>role.Key);var plan=new JArray();foreach(var command in commands.Values){command.Values=Fields(authored[command.Role].Rect);plan.Add(new JObject{["role"]=command.Role,["instance"]=command.Instance,["guid"]=command.Guid,["target"]=command.Target,["values"]=JObject.FromObject(command.Values)});}byte[] merged=Merge(before,plan);if(!Merge(merged,plan).SequenceEqual(merged))throw new InvalidDataException("Review exact override merge is not idempotent.");File.WriteAllText(Path.Combine(output,"Commands.json"),plan.ToString());
                foreach(var item in original)if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))throw new IOException("Review source/dependency changed while planning: "+item.Key);
                File.WriteAllBytes(path,merged);NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);foreach(var item in original)if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Key==path?merged:item.Value))throw new InvalidDataException("Review import changed undeclared raw bytes: "+item.Key);foreach(var role in Resolve(NameAssetDb.LoadAssetAtPath<GameObject>(Page).GetComponent<BindingMap>()))if(!Standard(role.Rect))throw new InvalidDataException("Review placement remains nonstandard: "+role.Key);
                File.WriteAllBytes(Path.Combine(output,"CandidateReview.prefab"),merged);File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=before.SequenceEqual(merged)?"AlreadyCanonicalNoRawChange":"Review39ConsumerOverridesGenerated",["beforeSHA256"]=Hash(before),["candidateSHA256"]=Hash(merged),["metaSHA256"]=Hash(original[path+".meta"]),["roles"]=39,["instances"]=commands.Values.Select(command=>command.Instance).Distinct().Count(),["newDocuments"]=0,["boundary"]="Only39 original inherited Rect placements, their8 scalar overrides in existing source-specific PrefabInstance documents. All source own36, original docs/Map/styles/resources/Common/dependency/meta bytes preserved; no SavePrefabAssets or new runtime owner."}.ToString());
            }
            catch(Exception operation)
            {
                var failures=new List<Exception>();foreach(var item in original)try{if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))File.WriteAllBytes(item.Key,item.Value);}catch(Exception error){failures.Add(error);}try{NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);}catch(Exception error){failures.Add(error);}foreach(var item in original)try{if(!File.ReadAllBytes(item.Key).SequenceEqual(item.Value))File.WriteAllBytes(item.Key,item.Value);}catch(Exception error){failures.Add(error);}if(failures.Count!=0)throw new AggregateException("Review migration and exact rollback failed.",new[]{operation}.Concat(failures));throw;
            }
            finally{if(instance)Object.DestroyImmediate(instance);}
        }
        static string Hash(byte[] bytes){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    }
}
