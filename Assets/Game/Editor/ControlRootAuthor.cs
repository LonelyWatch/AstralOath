using System;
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
    internal static class ControlRootAuthor
    {
        static readonly string[] Defaults={"Assets/Game/Common/Res/Prefab/HeroLevelBadge.prefab","Assets/Game/Common/Res/Prefab/SourceConfirmation.prefab","Assets/Game/Modules/ChannelChat/Res/Prefab/ChatEntry.prefab","Assets/Game/Modules/Mail/Res/Prefab/MailEntry.prefab"};
        static readonly string[] Consumers={"Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab","Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab","Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"};
        const string Card="Assets/Game/Common/Res/Prefab/HeroRosterCard.prefab",Script="Assets/Game/Common/RosterTemplateLayout.cs";
        internal static void ConfigureTemplate(RectTransform parent,RectTransform template)
        {
            var owner=parent.GetComponent<RosterTemplateLayout>()??parent.gameObject.AddComponent<RosterTemplateLayout>();owner.Configure(template);
            if(PrefabUtility.IsPartOfPrefabInstance(template))PrefabUtility.RecordPrefabInstancePropertyModifications(template);
        }
        static RectTransform Template(GameObject root,int i)
        {
            var map=root.GetComponent<BindingMap>();var card=i==0?map.Require<GameObject>("row"):i==1?map.Require<GameObject>("overlay").GetComponent<BindingMap>().Require<GameObject>("row"):map.Require<GameObject>("rosterRow");
            var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(card);if(!original||AssetDatabase.GetAssetPath(original)!=Card||card.activeSelf)throw new InvalidDataException("Original inactive shared roster template required.");return (RectTransform)card.transform;
        }
        static string Id(Object o,string path){if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(path))throw new InvalidDataException("Expected original local identity: "+path);return id.ToString(CultureInfo.InvariantCulture);}
        static string N(float v)=>v.ToString("R",CultureInfo.InvariantCulture);
        static string V(Vector2 v)=>"{x: "+N(v.x)+", y: "+N(v.y)+"}";
        static string Hash(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
        static Match Doc(string raw,int type,string id){var m=Regex.Match(raw,@"(?ms)^--- !u!"+type+" &"+id+@"(?: stripped)?\r?\n.*?(?=^--- !u!|\z)");if(!m.Success)throw new InvalidDataException("Missing original document: "+id);return m;}
        static string Field(string doc,string name){var m=Regex.Matches(doc,@"(?m)^  "+name+@": ([^\r\n]*)\r?$");if(m.Count!=1)throw new InvalidDataException("Expected unique field: "+name);return m[0].Groups[1].Value;}
        static string ReplaceField(string doc,string name,string value){var m=Regex.Matches(doc,@"(?m)^  "+name+@": ([^\r\n]*)\r?$");if(m.Count!=1)throw new InvalidDataException("Expected unique field: "+name);var g=m[0].Groups[1];return doc.Substring(0,g.Index)+value+doc.Substring(g.Index+g.Length);}
        static byte[] CenterDefault(byte[] before,string id)
        {
            string raw=Encoding.UTF8.GetString(before);var d=Doc(raw,224,id);string next=ReplaceField(ReplaceField(d.Value,"m_AnchorMin",V(Vector2.one*.5f)),"m_AnchorMax",V(Vector2.one*.5f));return Encoding.UTF8.GetBytes(raw.Substring(0,d.Index)+next+raw.Substring(d.Index+d.Length));
        }
        static byte[] TemplatePatch(byte[] before,string pi,string sourceGuid,string sourceRoot,string scriptGuid,long component,Vector2 cachedSize,out JObject proof)
        {
            string raw=Encoding.UTF8.GetString(before),nl=raw.Contains("\r\n")?"\r\n":"\n";var p=Doc(raw,1001,pi);if(!p.Value.Contains("m_SourcePrefab: {fileID: 100100000, guid: "+sourceGuid+", type: 3}"))throw new InvalidDataException("Wrong roster source.");
            var aliases=Regex.Matches(raw,@"(?ms)^--- !u!224 &(-?\d+) stripped\r?\n.*?(?=^--- !u!|\z)").Cast<Match>().Where(m=>m.Value.Contains("m_CorrespondingSourceObject: {fileID: "+sourceRoot+", guid: "+sourceGuid+", type: 3}")&&m.Value.Contains("m_PrefabInstance: {fileID: "+pi+"}")).ToArray();if(aliases.Length!=1)throw new InvalidDataException("Unique original roster Rect alias required.");string alias=aliases[0].Groups[1].Value;
            var parentRef=Regex.Match(p.Value,@"(?m)^    m_TransformParent: \{fileID: (-?\d+)\}");if(!parentRef.Success)throw new InvalidDataException("Template parent reference missing.");string parent=parentRef.Groups[1].Value;var parentDoc=Doc(raw,224,parent);if(!parentDoc.Value.Contains("  - {fileID: "+alias+"}"))throw new InvalidDataException("Template must remain its original parent's child.");string parentGo=Regex.Match(Field(parentDoc.Value,"m_GameObject"),@"fileID: (-?\d+)").Groups[1].Value;
            var values=new JObject{["m_AnchorMin.x"]="0.5",["m_AnchorMin.y"]="0.5",["m_AnchorMax.x"]="0.5",["m_AnchorMax.y"]="0.5",["m_AnchoredPosition.x"]="0",["m_AnchoredPosition.y"]="0",["m_SizeDelta.x"]=N(cachedSize.x),["m_SizeDelta.y"]=N(cachedSize.y)};string changed=p.Value;var added=new StringBuilder();
            foreach(var f in values.Properties())
            {
                string rx=@"(?m)^    - target: \{fileID: "+sourceRoot+", guid: "+sourceGuid+@", type: 3\}\r?\n      propertyPath: "+Regex.Escape(f.Name)+@"\r?\n      value: ([^\r\n]*)\r?\n      objectReference: \{fileID: 0\}";var hits=Regex.Matches(changed,rx);if(hits.Count>1)throw new InvalidDataException("Duplicate template override.");if(hits.Count==1){var g=hits[0].Groups[1];changed=changed.Substring(0,g.Index)+(string)f.Value+changed.Substring(g.Index+g.Length);}else added.Append("    - target: {fileID: ").Append(sourceRoot).Append(", guid: ").Append(sourceGuid).Append(", type: 3}").Append(nl).Append("      propertyPath: ").Append(f.Name).Append(nl).Append("      value: ").Append((string)f.Value).Append(nl).Append("      objectReference: {fileID: 0}").Append(nl);
            }
            var end=Regex.Match(changed,@"(?m)^    m_RemovedComponents:");if(!end.Success)throw new InvalidDataException("Template modifications boundary missing.");changed=changed.Insert(end.Index,added.ToString());raw=raw.Substring(0,p.Index)+changed+raw.Substring(p.Index+p.Length);
            string cid=component.ToString(CultureInfo.InvariantCulture);if(Regex.IsMatch(raw,@"(?m)^--- !u!\d+ &"+cid+@"(?: |\r?$)"))throw new InvalidDataException("Roster owner component ID collision.");var go=Doc(raw,1,parentGo);var components=Regex.Match(go.Value,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!components.Success)throw new InvalidDataException("Original staging parent component list missing.");raw=raw.Insert(go.Index+components.Index+components.Length,"  - component: {fileID: "+cid+"}"+nl);
            string mono=string.Join(nl,new[]{"--- !u!114 &"+cid,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+parentGo+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+scriptGuid+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  template: {fileID: "+alias+"}",""});raw+=mono;
            proof=new JObject{["instance"]=pi,["sourceGuid"]=sourceGuid,["sourceRoot"]=sourceRoot,["templateAlias"]=alias,["parentRect"]=parent,["parentGameObject"]=parentGo,["newComponent"]=cid,["values"]=values,["componentDocument"]=mono};return Encoding.UTF8.GetBytes(raw);
        }
        [MenuItem("Tools/UI/迁移通用控件默认根")]
        public static void GenerateControlRoots()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_CONTROL_ROOT_GENERATE");if(!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use fresh absolute ASTRAL_CONTROL_ROOT_GENERATE.");string[] paths=Defaults.Concat(Consumers).ToArray();var before=paths.ToDictionary(p=>p,File.ReadAllBytes);var metas=paths.ToDictionary(p=>p,p=>File.ReadAllBytes(p+".meta"));var originals=paths.ToDictionary(p=>p,AssetDatabase.LoadAssetAtPath<GameObject>);var templates=Consumers.Select((p,i)=>Template(originals[p],i)).ToArray();bool centered=Defaults.All(p=>((RectTransform)originals[p].transform).anchorMin==Vector2.one*.5f&&((RectTransform)originals[p].transform).anchorMax==Vector2.one*.5f);
            if(centered&&templates.All(t=>t.anchorMin==Vector2.one*.5f&&t.anchorMax==Vector2.one*.5f&&t.parent.GetComponent<RosterTemplateLayout>()))
            {
                foreach(var t in templates){var owners=t.parent.GetComponents<RosterTemplateLayout>();if(owners.Length!=1||new SerializedObject(owners[0]).FindProperty("template").objectReferenceValue!=t)throw new InvalidDataException("Partial staging owner.");}Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]="AlreadyCanonicalNoWriteOrImport",["targets"]=7}.ToString());return;
            }
            if(templates.Any(t=>t.parent.GetComponent<RosterTemplateLayout>()))throw new InvalidDataException("Partial default-root migration.");var card=AssetDatabase.LoadAssetAtPath<GameObject>(Card);if(((RectTransform)card.transform).rect.size!=FocusedRosterScroll.CardSize)throw new InvalidDataException("Original shared card dimensions changed.");string sourceGuid=AssetDatabase.AssetPathToGUID(Card),sourceRoot=Id(card.transform,Card),scriptGuid=AssetDatabase.AssetPathToGUID(Script);if(scriptGuid.Length!=32)throw new InvalidDataException("Roster owner script GUID missing.");var after=new System.Collections.Generic.Dictionary<string,byte[]>();var commands=new JArray();
            foreach(string p in Defaults){var root=(RectTransform)originals[p].transform;if(root.parent||root.rect.width<=0||root.rect.height<=0||root.anchoredPosition!=Vector2.zero)throw new InvalidDataException("Default must retain its actual positive detached source rect.");string id=Id(root,p);after[p]=CenterDefault(before[p],id);commands.Add(new JObject{["path"]=p,["root"]=id,["defaultOnly"]=true});}
            for(int i=0;i<Consumers.Length;i++)
            {
                string p=Consumers[i];var t=templates[i];if(t.rect.width<=0||t.rect.height<=0||t.pivot!=Vector2.one*.5f||t.anchoredPosition!=Vector2.zero)throw new InvalidDataException("Read the original positive template rect; do not infer from detached parent dimensions.");string pi=Id(PrefabUtility.GetPrefabInstanceHandle(t.gameObject),p);after[p]=TemplatePatch(before[p],pi,sourceGuid,sourceRoot,scriptGuid,7812917840012368101L+i,t.rect.size,out var proof);proof["path"]=p;proof["defaultOnly"]=false;proof["cachedActualPersistentSize"]=new JArray(t.rect.width,t.rect.height);commands.Add(proof);
            }
            Directory.CreateDirectory(output);for(int i=0;i<paths.Length;i++){File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab"),before[paths[i]]);File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab.meta"),metas[paths[i]]);File.WriteAllBytes(Path.Combine(output,"Candidate"+i+".prefab"),after[paths[i]]);}File.WriteAllText(Path.Combine(output,"Commands.json"),new JObject{["paths"]=new JArray(paths),["commands"]=commands,["scriptGuid"]=scriptGuid,["boundary"]="Four detached root AnchorMin/Max only; three original roster-root PFI four-vector overrides, three existingparentGO componentrefs andthree newMono. Persistent actualrect sizes are preserved; runtime positiveparent owner maintains inactive staging cache.0GO/0reparent/0newaliases, original sourceGUID/Map/IDs/meta andallotherraw exact."}.ToString());var written=new System.Collections.Generic.List<string>();
            try
            {
                foreach(string p in paths)if(!File.ReadAllBytes(p).SequenceEqual(before[p])||!File.ReadAllBytes(p+".meta").SequenceEqual(metas[p]))throw new IOException("Default-root inputs changed during planning.");foreach(string p in paths){File.WriteAllBytes(p,after[p]);written.Add(p);AssetDatabase.ImportAsset(p,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);}foreach(string p in paths)if(!File.ReadAllBytes(p).SequenceEqual(after[p])||!File.ReadAllBytes(p+".meta").SequenceEqual(metas[p]))throw new InvalidDataException("Default-root import exceeded declared raw boundary.");File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["targets"]=7,["newParentComponents"]=3,["sourceHashes"]=new JObject(paths.Select(p=>new JProperty(p,Hash(after[p]))))}.ToString());
            }
            catch{foreach(string p in written){File.WriteAllBytes(p,before[p]);File.WriteAllBytes(p+".meta",metas[p]);AssetDatabase.ImportAsset(p,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);}throw;}
        }
    }
}
