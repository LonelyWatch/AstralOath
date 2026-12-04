using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
#if !ASTRAL_SUMMON_PATCH_ONLY
using System.Security.Cryptography;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
#endif

namespace AstralOath.Editor
{
#if !ASTRAL_SUMMON_PATCH_ONLY
    internal static class SummonRectAuthor
    {
        const string Page="Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab";
        sealed class Owner
        {
            internal RectTransform Rect;
            internal RectTransform[] Excluded;
            internal Vector2 Design;
        }
        internal static void ConfigureNew(BindingMap map)
        {foreach(var rect in Discover(map))Center(rect);}
        static Owner[] Owners(BindingMap map)
        {
            var wish=(RectTransform)map.Require<GameText>("wishTitle").transform.parent;
            var info=map.Require<RectTransform>("infoSheet");
            var list=map.Require<RectTransform>("wishItems").GetComponentInParent<ScrollRect>(true);
            if(!list)throw new InvalidDataException("Missing actual wishlist scroll owner.");
            var chosen=map.Require<RectTransform>("wishSelectedItems");
            var rates=(RectTransform)map.Require<GameObject>("infoRates").transform;
            return new[]{new Owner{Rect=wish,Design=new Vector2(1696.464f,960.12f),Excluded=new[]{(RectTransform)list.transform,chosen}},
                new Owner{Rect=info,Design=new Vector2(1227,927),Excluded=new[]{rates}}};
        }
        static RectTransform[] Discover(BindingMap map)
        {
            var result=new List<RectTransform>();
            foreach(var owner in Owners(map))
            {
                if(owner.Rect.anchorMin.x!=owner.Rect.anchorMax.x||owner.Rect.anchorMin.y!=owner.Rect.anchorMax.y||
                    owner.Rect.rect.width!=owner.Design.x||owner.Rect.rect.height!=owner.Design.y)
                    throw new InvalidDataException("Summon fixed owner design changed: "+owner.Rect.name);
                foreach(var rect in owner.Rect.GetComponentsInChildren<RectTransform>(true))
                {
                    if(rect==owner.Rect||owner.Excluded.Any(root=>rect==root||rect.IsChildOf(root))||Canonical(rect))continue;
                    bool allowed=true;
                    for(var node=(Transform)rect;node!=owner.Rect;node=node.parent)
                    {
                        var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(node);string path=original?AssetDatabase.GetAssetPath(original):"";
                        if(path!=""&&path!=Page||node.GetComponent<ScrollRect>()||node.GetComponent<ContentSizeFitter>()||node.GetComponent<LayoutGroup>()||
                            node.GetComponent<LayoutElement>()||node.GetComponent<InputField>()||node.GetComponent<TMPro.TMP_InputField>()||node.GetComponent<RawImage>()||
                            node.GetComponent<Animator>()||node.GetComponent<Animation>()){allowed=false;break;}
                    }
                    var text=rect.GetComponent<GameText>();if(text&&text.enableAutoSizing)allowed=false;
                    if(allowed)result.Add(rect);
                }
            }
            return result.ToArray();
        }
        static bool Canonical(RectTransform rect)=>Axis(rect.anchorMin.x,rect.anchorMax.x)&&Axis(rect.anchorMin.y,rect.anchorMax.y);
        static bool Axis(float a,float b)=>Near(a,b)&&(Near(a,0)||Near(a,.5f)||Near(a,1))||Near(a,0)&&Near(b,1);
        static bool Near(float a,float b)=>Mathf.Abs(a-b)<.00001f;
        static (Vector2 Position,Vector2 Size) Geometry(RectTransform rect)
        {
            var parent=(RectTransform)rect.parent;var size=rect.rect.size;
            if(parent.rect.width<=0||parent.rect.height<=0||size.x<=0||size.y<=0)throw new InvalidDataException("Summon static content has no positive actual parent.");
            Vector2 reference=rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot);
            return (rect.anchoredPosition+Vector2.Scale(reference-Vector2.one*.5f,parent.rect.size),size);
        }
        static void Center(RectTransform rect)
        {var geometry=Geometry(rect);rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=geometry.Size;rect.anchoredPosition=geometry.Position;}
        // Pure planning. No persistence/import or external normalized/UID table.
        internal static Dictionary<string,Dictionary<string,string>> Plan(BindingMap map,byte[] currentRaw)
        {
            var targets=Discover(map);if(targets.Length!=0&&targets.Length!=70)throw new InvalidDataException("Summon static role closure changed: "+targets.Length);
            var result=new Dictionary<string,Dictionary<string,string>>();var saved=new SummonRectPatch.SavedVectors(currentRaw);
            foreach(var rect in targets)
            {
                if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Page))
                    throw new InvalidDataException("Summon target is not a persistent own Rect.");
                string key=id.ToString(CultureInfo.InvariantCulture);var geometry=Geometry(rect);
                saved.Require(key,"m_AnchorMin",rect.anchorMin.x,rect.anchorMin.y);saved.Require(key,"m_AnchorMax",rect.anchorMax.x,rect.anchorMax.y);
                saved.Require(key,"m_AnchoredPosition",rect.anchoredPosition.x,rect.anchoredPosition.y);saved.Require(key,"m_SizeDelta",rect.sizeDelta.x,rect.sizeDelta.y);
                result.Add(key,new Dictionary<string,string>{{"m_AnchorMin",Vector(Vector2.one*.5f)},{"m_AnchorMax",Vector(Vector2.one*.5f)},
                    {"m_AnchoredPosition",Vector(geometry.Position)},{"m_SizeDelta",Vector(geometry.Size)}});
            }
            return result;
        }
        static string Vector(Vector2 v)=>"{x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";
        static string Local(Object value)
        {
            if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Page))
                throw new InvalidDataException("Summon target is not an owned persistent object.");return id.ToString(CultureInfo.InvariantCulture);
        }
        [MenuItem("Tools/UI/迁移召唤静态弹板锚点")]
        public static void GenerateSummonRects()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_GENERATE");
            if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())
                throw new InvalidDataException("Use a new empty absolute ASTRAL_SUMMON_GENERATE directory.");
            byte[] before=File.ReadAllBytes(Page),meta=File.ReadAllBytes(Page+".meta");
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var map=source.GetComponent<BindingMap>();
            var targets=Discover(map);var commands=Plan(map,before);var parents=new Dictionary<string,string>();var addresses=new Dictionary<string,int[]>();
            foreach(var rect in targets)
            {
                string id=Local(rect);parents.Add(id,Local(rect.parent));var address=new Stack<int>();
                for(var node=(Transform)rect;node!=source.transform;node=node.parent)address.Push(node.GetSiblingIndex());addresses.Add(id,address.ToArray());
            }
            byte[] after=SummonRectPatch.Merge(before,commands);
            Directory.CreateDirectory(output);File.WriteAllBytes(Path.Combine(output,"BeforeSummon.prefab"),before);
            File.WriteAllBytes(Path.Combine(output,"BeforeSummon.prefab.meta"),meta);
            File.WriteAllText(Path.Combine(output,"Commands.json"),JObject.FromObject(commands).ToString());
            if(commands.Count==0){Receipt("AlreadyCanonicalNoAssetWrite");return;}
            bool written=false;
            try
            {
                if(!File.ReadAllBytes(Page).SequenceEqual(before)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new IOException("Summon source changed during preflight.");
                File.WriteAllBytes(Page,after);written=true;AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);
                if(!File.ReadAllBytes(Page).SequenceEqual(after)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new InvalidDataException("Import exceeded Summon raw boundary.");
                var updated=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var verified=new SummonRectPatch.SavedVectors(after);
                foreach(var command in commands)
                {
                    var node=updated.transform;foreach(int index in addresses[command.Key])node=node.GetChild(index);var rect=(RectTransform)node;
                    if(Local(rect)!=command.Key||Local(rect.parent)!=parents[command.Key])throw new InvalidDataException("Summon identity or parent changed.");
                    verified.Require(command.Key,"m_AnchorMin",rect.anchorMin.x,rect.anchorMin.y);verified.Require(command.Key,"m_AnchorMax",rect.anchorMax.x,rect.anchorMax.y);
                    verified.Require(command.Key,"m_AnchoredPosition",rect.anchoredPosition.x,rect.anchoredPosition.y);verified.Require(command.Key,"m_SizeDelta",rect.sizeDelta.x,rect.sizeDelta.y);
                }
                if(Discover(updated.GetComponent<BindingMap>()).Length!=0)throw new InvalidDataException("Summon static role closure is not fully canonical after import.");
                Receipt("Summon70RectFieldsGenerated");
            }
            catch
            {
                if(written){File.WriteAllBytes(Page,before);File.WriteAllBytes(Page+".meta",meta);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);}
                throw;
            }
            void Receipt(string status)=>File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=status,["targetCount"]=commands.Count,
                ["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["targetIds"]=new JArray(commands.Keys),
                ["boundary"]="Only four Vector2 values in current-start70 owned concrete Rect documents; all other bytes/parent/Map/style/identity preserved; no prefab Save or external UID table."}.ToString());
        }
        static string Hash(byte[] bytes){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    }
#endif

    internal static class SummonRectPatch
    {
        static readonly Regex Docs=new Regex(@"(?ms)^--- !u!(\d+) &(-?\d+)([^\n]*)\n.*?(?=^--- !u!|\z)");
        static readonly string[] Fields={"m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta"};
        internal static byte[] Merge(byte[] before,IDictionary<string,Dictionary<string,string>> commands)
        {
            string text=Encoding.UTF8.GetString(before);var documents=Docs.Matches(text).Cast<Match>().ToDictionary(m=>m.Groups[2].Value);
            var spans=new List<(int Start,int Length,string Value)>();
            foreach(var command in commands)
            {
                if(!documents.TryGetValue(command.Key,out var doc)||doc.Groups[1].Value!="224"||doc.Groups[3].Value.Contains("stripped")||
                    !doc.Value.Contains("m_CorrespondingSourceObject: {fileID: 0}")||!doc.Value.Contains("m_PrefabInstance: {fileID: 0}"))
                    throw new InvalidDataException("Summon target is not a concrete owned Rect: "+command.Key);
                if(command.Value.Count!=4||!new HashSet<string>(command.Value.Keys).SetEquals(Fields))throw new InvalidDataException("Summon patch must contain exactly four declared Vector2 fields.");
                foreach(var field in command.Value)
                {
                    var value=Read(field.Value);
                    if((field.Key=="m_AnchorMin"||field.Key=="m_AnchorMax")&&(value.X!=.5f||value.Y!=.5f)||field.Key=="m_SizeDelta"&&(value.X<=0||value.Y<=0))
                        throw new InvalidDataException("Summon patch must center positive content.");
                    var match=Field(doc.Value,field.Key);var group=match.Groups[1];
                    spans.Add((doc.Index+group.Index,group.Length,field.Value));
                }
            }
            var result=new StringBuilder(text.Length);int previous=0;
            foreach(var span in spans.OrderBy(s=>s.Start))
            {
                if(span.Start<previous)throw new InvalidDataException("Summon value spans overlap.");
                result.Append(text,previous,span.Start-previous);result.Append(span.Value);previous=span.Start+span.Length;
            }
            result.Append(text,previous,text.Length-previous);return Encoding.UTF8.GetBytes(result.ToString());
        }
        internal sealed class SavedVectors
        {
            readonly Dictionary<string,Match> documents;
            internal SavedVectors(byte[] bytes){documents=Docs.Matches(Encoding.UTF8.GetString(bytes)).Cast<Match>().ToDictionary(m=>m.Groups[2].Value);}
            internal void Require(string id,string field,float x,float y)
            {
                if(!documents.TryGetValue(id,out var doc))throw new InvalidDataException("Missing Summon Rect: "+id);
                var value=Read(Field(doc.Value,field).Groups[1].Value);
                if(value.X!=x||value.Y!=y)throw new InvalidDataException("Live/saved Summon Vector2 differs: "+id+"/"+field);
            }
        }
        static Match Field(string doc,string field)
        {
            var matches=Regex.Matches(doc,@"(?m)^  "+Regex.Escape(field)+@": ([^\r\n]*)(?:\r?$)");
            if(matches.Count!=1)throw new InvalidDataException("Missing/duplicate Summon field: "+field);return matches[0];
        }
        static (float X,float Y) Read(string value)
        {
            var match=Regex.Match(value,@"\A\{x: ([-+0-9.eE]+), y: ([-+0-9.eE]+)\}\z");
            if(!match.Success||!float.TryParse(match.Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out float x)||
                !float.TryParse(match.Groups[2].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out float y)||float.IsNaN(x)||float.IsNaN(y)||float.IsInfinity(x)||float.IsInfinity(y))
                throw new InvalidDataException("Invalid Summon Vector2.");return (x,y);
        }
    }
}
