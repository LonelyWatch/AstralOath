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
    public static class CommonButtonAuthor
    {
        const string Styles="Assets/Game/Common/Res/Prefab/Styles/",Script="2c412fb00e864fb9bf5f45edf309c829";
        const string GoldGuid="64f146090b2d6904ca7c24b83dafb587",CostGuid="3ec23ddcbd44f4f44baec1359e95dbde";
        sealed class StylePlan
        {
            internal string Asset,Hash,Component,Alias;internal ButtonDefaultLayout.Style Style;internal string[] Rects;
        }
        static StylePlan[] Plans()=>new[]{
            new StylePlan{Asset=Styles+"Gold/CancelButton.prefab",Hash="a5eb77a92d7a3e5826a564aafeb3427bd2bba7c761ac855ebb4bb1ccd8a084a3",Style=ButtonDefaultLayout.Style.Gold,Component="9217422721735358000",Alias="468557070034195229",Rects=Array.Empty<string>()},
            new StylePlan{Asset=Styles+"RoundedGold/CancelButton.prefab",Hash="bae61e4af426b0e2968d7b7801fbfe62c90c62d8cfa3eae0385e8e0c6bfd7bd8",Style=ButtonDefaultLayout.Style.RoundedGold,Component="9217422721735358001",Alias="4886196976276527532",Rects=Array.Empty<string>()},
            new StylePlan{Asset=Styles+"GreenCost/ConfirmButton.prefab",Hash="28fd27d4e250fd5bba2fa94ff69f6d3a1aed23ee974dd8dd9870e71645259a2e",Style=ButtonDefaultLayout.Style.GreenCost,Component="9217422721735358002",Alias="3585595813425411719",Rects=new[]{"7024617306070921131","1842888605740086899","2362528017543857363"}},
            new StylePlan{Asset=Styles+"Check/ConfirmButton.prefab",Hash="c036555da6c545522ce81876ea8f86b4f48d84b36e0746aa689a973c068c5540",Style=ButtonDefaultLayout.Style.Check,Component="9217422721735358003",Alias="5824710309351454543",Rects=new[]{"7671400822879906899"}}};
        public static void ConfigureStyle(BindingMap map,string style)
        {
            if(style!="Gold"&&style!="RoundedGold"&&style!="GreenCost"&&style!="Check")return;
            if(!map||EditorUtility.IsPersistent(map))throw new InvalidDataException("Default button author requires its nonpersistent original map.");
            var owner=map.GetComponent<ButtonDefaultLayout>()??map.gameObject.AddComponent<ButtonDefaultLayout>();owner.Configure((ButtonDefaultLayout.Style)Enum.Parse(typeof(ButtonDefaultLayout.Style),style));
        }
        public static void ExcludeDefault(GameButton button)
        {
            // A pre-migration style has no default controller to release.
            var owner=button.GetComponent<ButtonDefaultLayout>();if(!owner)return;owner.ReleaseDefault();PrefabUtility.RecordPrefabInstancePropertyModifications(owner);
        }
        public static void Generate()
        {
            var styles=Plans();var consumers=new[]{("Assets/Game/Modules/BattleScene/Res/Prefab/ReplayBar.prefab",GoldGuid,styles[0].Component,5),("Assets/Game/Modules/Home/Res/Prefab/EquipmentReview.prefab",GoldGuid,styles[0].Component,1),("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab",CostGuid,styles[2].Component,1)};
            var paths=styles.Select(p=>p.Asset).Concat(consumers.Select(c=>c.Item1)).ToArray();var originals=paths.ToDictionary(p=>p,File.ReadAllBytes);var metas=paths.ToDictionary(p=>p, p=>File.ReadAllBytes(p+".meta"));var candidates=new Dictionary<string,byte[]>();var receipts=new JArray();
            foreach(var plan in styles)
            {
                byte[] raw=originals[plan.Asset];string text=Encoding.UTF8.GetString(raw);var savedStyle=AssetDatabase.LoadAssetAtPath<GameObject>(plan.Asset);
                if(!savedStyle||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(savedStyle,out string styleGuid,out long existingRootGo)||styleGuid!=AssetDatabase.AssetPathToGUID(plan.Asset)||existingRootGo.ToString(CultureInfo.InvariantCulture)!=plan.Alias)throw new InvalidDataException("Default style must retain its pre-existing root GameObject identity: "+plan.Asset);
                if(DocumentOrNull(text,plan.Component)!=null){if(!text.Contains("guid: "+Script)||DocumentOrNull(text,plan.Alias)==null)throw new InvalidDataException("Unknown default style identity.");candidates.Add(plan.Asset,raw);continue;}
                if(Hash(raw)!=plan.Hash)throw new InvalidDataException("Original default style document changed: "+plan.Asset);
                var pi=Regex.Matches(text,@"(?ms)^--- !u!1001 &(-?\d+)\r?\n.*?(?=^---|\z)");if(pi.Count!=1)throw new InvalidDataException("Default variant must retain one original base instance.");
                string instance=pi[0].Groups[1].Value,sourceGuid=Regex.Match(pi[0].Value,@"m_SourcePrefab: \{fileID: 100100000, guid: ([a-f0-9]{32}), type: 3\}").Groups[1].Value;var parent=AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(sourceGuid));if(!parent||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(parent,out string parentGuid,out long parentGo)||parentGuid!=sourceGuid)throw new InvalidDataException("Default style base root identity missing.");
                if((parentGo^long.Parse(instance,CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture)!=plan.Alias)throw new InvalidDataException("Default style original implicit root identity changed.");
                var root=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(plan.Asset));
                try
                {
                    var map=root.GetComponent<BindingMap>();ConfigureStyle(map,plan.Style.ToString());var changes=new Dictionary<string,Vector2[]>();
                    foreach(string id in plan.Rects){var rect=root.GetComponentsInChildren<RectTransform>(true).Single(r=>OriginalId(r)==id);changes.Add(id,Fields(rect));}
                    byte[] merged=changes.Count==0?raw:EnhanceLayoutAuthor.MergeRects(raw,changes);
                    if(plan.Rects.Length==0)merged=MergeLabel(merged,Fields(map.Require<GameText>("label").rectTransform));
                    merged=AppendOwner(merged,plan,instance,sourceGuid,parentGo.ToString(CultureInfo.InvariantCulture));candidates.Add(plan.Asset,merged);
                    receipts.Add(new JObject{["asset"]=plan.Asset,["style"]=(int)plan.Style,["component"]=plan.Component,["rootGoAlias"]=plan.Alias,["instance"]=instance,["baseGuid"]=sourceGuid,["baseGo"]=parentGo.ToString(CultureInfo.InvariantCulture),["ownRects"]=new JArray(plan.Rects),["beforeSha256"]=Hash(raw),["candidateSha256"]=Hash(merged)});
                }
                finally{Object.DestroyImmediate(root);}
            }
            foreach(var consumer in consumers)
            {
                string text=Encoding.UTF8.GetString(originals[consumer.Item1]);var matches=Regex.Matches(text,@"(?ms)^--- !u!1001 &(-?\d+)\r?\n.*?(?=^---|\z)").Cast<Match>().Where(m=>m.Value.Contains("m_SourcePrefab: {fileID: 100100000, guid: "+consumer.Item2+", type: 3}")).ToArray();if(matches.Length!=consumer.Item4)throw new InvalidDataException("Explicit default opt-out scope changed: "+consumer.Item1);
                string nl=text.Contains("\r\n")?"\r\n":"\n";
                foreach(var match in matches)
                {
                    if(consumer.Item2==GoldGuid)RequireGoldCaptionOverrides(match.Value);
                    string target="    - target: {fileID: "+consumer.Item3+", guid: "+consumer.Item2+", type: 3}";string record=string.Join(nl,new[]{target,"      propertyPath: ownsDefault","      value: 0","      objectReference: {fileID: 0}",""});
                    if(match.Value.Contains(target)){if(!match.Value.Contains(record))throw new InvalidDataException("Unknown default ownership override.");continue;}
                    const string marker="    m_RemovedComponents:";if(Regex.Matches(match.Value,"(?m)^"+Regex.Escape(marker)).Count!=1)throw new InvalidDataException("Default opt-out instance schema changed.");text=text.Replace(match.Value,match.Value.Replace(marker,record+marker));
                    receipts.Add(new JObject{["consumer"]=consumer.Item1,["instance"]=match.Groups[1].Value,["sourceGuid"]=consumer.Item2,["component"]=consumer.Item3,["onlyNewField"]="ownsDefault=0"});
                }
                byte[] candidate=new UTF8Encoding(false).GetBytes(text);
                if(consumer.Item2==CostGuid)
                {
                    candidate=ProtectPriceInheritance(candidate,originals[styles[2].Asset],out var added);
                    foreach(string id in added)receipts.Add(new JObject{["consumer"]=consumer.Item1,["inheritedRect"]=id,["addedFields"]=new JArray("m_AnchoredPosition.x","m_AnchoredPosition.y","m_SizeDelta.x","m_SizeDelta.y"),["resolvedOldValue"]=0});
                }
                candidates.Add(consumer.Item1,candidate);
            }
            string folder=Environment.GetEnvironmentVariable("ASTRAL_COMMON_BUTTON_AUTHOR_QA");if(string.IsNullOrWhiteSpace(folder)||!Path.GetFullPath(folder).Replace('\\','/').StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||folder.Replace('\\','/').IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidDataException("Use an explicit D artifacts directory for default button diagnostics.");folder=Path.Combine(folder,"Buttons"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture));Directory.CreateDirectory(folder);
            for(int i=0;i<paths.Length;i++){string p=paths[i];File.WriteAllBytes(Path.Combine(folder,"Before"+i+".prefab"),originals[p]);File.WriteAllBytes(Path.Combine(folder,"Before"+i+".prefab.meta"),metas[p]);File.WriteAllBytes(Path.Combine(folder,"Candidate"+i+".prefab"),candidates[p]);}
            File.WriteAllText(Path.Combine(folder,"Plan.json"),new JObject{["paths"]=new JArray(paths),["receipts"]=receipts}.ToString());
            try
            {
                AssetDatabase.StartAssetEditing();try{foreach(string p in consumers.Select(c=>c.Item1).Concat(styles.Select(p=>p.Asset)))File.WriteAllBytes(p,candidates[p]);}finally{AssetDatabase.StopAssetEditing();}
                foreach(string p in paths)AssetDatabase.ImportAsset(p,ImportAssetOptions.ForceSynchronousImport);
                foreach(string p in paths)if(!File.ReadAllBytes(p).SequenceEqual(candidates[p])||!File.ReadAllBytes(p+".meta").SequenceEqual(metas[p]))throw new InvalidDataException("Default button import exceeded exact raw/meta scope: "+p);
            }
            catch
            {
                foreach(string p in paths){File.WriteAllBytes(p,originals[p]);File.WriteAllBytes(p+".meta",metas[p]);}
                try{foreach(string p in paths)AssetDatabase.ImportAsset(p,ImportAssetOptions.ForceSynchronousImport);}finally{foreach(string p in paths){File.WriteAllBytes(p,originals[p]);File.WriteAllBytes(p+".meta",metas[p]);}}throw;
            }
        }
        static byte[] MergeLabel(byte[] raw,Vector2[] fields)
        {
            if(fields.Length!=4||fields[0].x!=0||fields[1].x!=1)throw new InvalidDataException("Unknown default caption transaction.");
            string text=Encoding.UTF8.GetString(raw);var values=new Dictionary<string,float>{{"m_AnchorMin.x",fields[0].x},{"m_AnchorMax.x",fields[1].x},{"m_SizeDelta.x",fields[3].x},{"m_AnchoredPosition.y",fields[2].y}};
            if(fields[0].y!=0||fields[1].y!=1||fields[2].x!=0||fields[3].y!=0)throw new InvalidDataException("Default caption inherited axes changed.");
            foreach(var value in values){string pattern=@"(?m)(^    - target: \{fileID: 8949492793430205776, guid: a8855626cc6bd78459301f428f3768fb, type: 3\}\r?\n      propertyPath: "+Regex.Escape(value.Key)+@"\r?\n      value: )[^\r\n]*";if(Regex.Matches(text,pattern).Count!=1)throw new InvalidDataException("Original default caption scalar schema changed.");text=Regex.Replace(text,pattern,m=>m.Groups[1].Value+value.Value.ToString("R",CultureInfo.InvariantCulture));}return new UTF8Encoding(false).GetBytes(text);
        }
        static void RequireGoldCaptionOverrides(string instance)
        {
            string pattern=@"(?m)^    - target: \{fileID: 8025349575253680655, guid: "+GoldGuid+@", type: 3\}\r?\n      propertyPath: (m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.[xy])\r?\n      value: [^\r\n]*";
            var fields=Regex.Matches(instance,pattern).Cast<Match>().Select(m=>m.Groups[1].Value).ToArray();if(fields.Length!=8||fields.Distinct().Count()!=8)throw new InvalidDataException("Foreign Gold caption must explicitly own all eight scalar axes before default source geometry changes.");
        }
        static byte[] ProtectPriceInheritance(byte[] raw,byte[] oldStyle,out string[] changed)
        {
            string text=Encoding.UTF8.GetString(raw),source=Encoding.UTF8.GetString(oldStyle),nl=text.Contains("\r\n")?"\r\n":"\n";var matches=Regex.Matches(text,@"(?ms)^--- !u!1001 &(-?\d+)\r?\n.*?(?=^---|\z)").Cast<Match>().Where(m=>m.Value.Contains("m_SourcePrefab: {fileID: 100100000, guid: "+CostGuid+", type: 3}")).ToArray();if(matches.Length!=1||matches[0].Groups[1].Value!="5157007677609380523")throw new InvalidDataException("Tower price inheritance opt-out identity changed.");string doc=matches[0].Value;var added=new List<string>();
            foreach(string id in new[]{"2362528017543857363","7024617306070921131","1842888605740086899"})
            {
                string original=DocumentOrNull(source,id);if(original==null)throw new InvalidDataException("Original price source identity missing.");bool appended=false;
                foreach(string field in new[]{"m_AnchoredPosition.x","m_AnchoredPosition.y","m_SizeDelta.x","m_SizeDelta.y"})
                {
                    string pattern=@"(?m)^    - target: \{fileID: "+id+", guid: "+CostGuid+@", type: 3\}\r?\n      propertyPath: "+Regex.Escape(field)+@"\r?\n      value: ([^\r\n]*)";var values=Regex.Matches(doc,pattern);if(values.Count>1)throw new InvalidDataException("Duplicate local price scalar.");
                    if(values.Count==1){if(float.Parse(values[0].Groups[1].Value,CultureInfo.InvariantCulture)!=0)throw new InvalidDataException("Original local resolved price axis changed.");continue;}
                    int axis=field.EndsWith(".x",StringComparison.Ordinal)?0:1;string name=field.Substring(0,field.Length-2);var vector=Regex.Match(original,@"(?m)^  "+name+@": \{x: ([-+\d.eE]+), y: ([-+\d.eE]+)\}");if(!vector.Success||float.Parse(vector.Groups[axis+1].Value,CultureInfo.InvariantCulture)!=0)throw new InvalidDataException("Missing local price override no longer inherits its original zero axis.");
                    string record=string.Join(nl,new[]{"    - target: {fileID: "+id+", guid: "+CostGuid+", type: 3}","      propertyPath: "+field,"      value: 0","      objectReference: {fileID: 0}",""});const string marker="    m_RemovedComponents:";if(Regex.Matches(doc,"(?m)^"+Regex.Escape(marker)).Count!=1)throw new InvalidDataException("Local price override schema changed.");doc=doc.Replace(marker,record+marker);appended=true;
                }
                if(appended)added.Add(id);
            }
            changed=added.ToArray();text=text.Replace(matches[0].Value,doc);return new UTF8Encoding(false).GetBytes(text);
        }
        static byte[] AppendOwner(byte[] raw,StylePlan plan,string instance,string guid,string rootGo)
        {
            string text=Encoding.UTF8.GetString(raw),nl=text.Contains("\r\n")?"\r\n":"\n";if(DocumentOrNull(text,plan.Alias)!=null||DocumentOrNull(text,plan.Component)!=null||Regex.Matches(text,@"(?m)^    m_AddedComponents: \[\]").Count!=1)throw new InvalidDataException("Default owner schema/identity collision.");
            text=text.Replace("    m_AddedComponents: []",string.Join(nl,new[]{"    m_AddedComponents:","    - targetCorrespondingSourceObject: {fileID: "+rootGo+", guid: "+guid+", type: 3}","      insertIndex: -1","      addedObject: {fileID: "+plan.Component+"}"}));
            text+=string.Join(nl,new[]{"--- !u!1 &"+plan.Alias+" stripped","GameObject:","  m_CorrespondingSourceObject: {fileID: "+rootGo+", guid: "+guid+", type: 3}","  m_PrefabInstance: {fileID: "+instance+"}","  m_PrefabAsset: {fileID: 0}","--- !u!114 &"+plan.Component,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+plan.Alias+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+Script+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  style: "+(int)plan.Style,"  ownsDefault: 1",""});return new UTF8Encoding(false).GetBytes(text);
        }
        static string DocumentOrNull(string text,string id){var m=Regex.Matches(text,@"(?ms)^--- !u!\d+ &"+Regex.Escape(id)+@"(?: stripped)?\r?\n.*?(?=^---|\z)");if(m.Count>1)throw new InvalidDataException("Duplicate default owner identity.");return m.Count==0?null:m[0].Value;}
        static string OriginalId(Object value){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);if(original)value=original;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string _,out long id))throw new InvalidDataException("Original default member identity missing.");return id.ToString(CultureInfo.InvariantCulture);}
        static Vector2[] Fields(RectTransform r)=>new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta};
        static string Hash(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
