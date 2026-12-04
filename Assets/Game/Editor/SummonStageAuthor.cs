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
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    internal static class SummonStageAuthor
    {
        const string Page="Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab";
        internal sealed class Target{internal RectTransform Rect;internal bool StretchX;}
        // Summon uses a 1080-high design surface; a detached serialized root has no parent size.
        static RectTransform DesignHost()
        {var host=new GameObject("SummonDesign",typeof(RectTransform)).GetComponent<RectTransform>();host.sizeDelta=new Vector2(1920,1080);host.gameObject.SetActive(false);return host;}
        internal static void ConfigureNew(BindingMap map)
        {
            var root=(RectTransform)map.transform;var parent=root.parent;int index=root.GetSiblingIndex();
            var min=root.anchorMin;var max=root.anchorMax;var pivot=root.pivot;var position=root.anchoredPosition3D;var size=root.sizeDelta;var scale=root.localScale;var rotation=root.localRotation;
            var host=DesignHost();
            try
            {
                root.SetParent(host,false);
                foreach(var target in Discover(map))
                {
                    var rect=target.Rect;var p=(RectTransform)rect.parent;var content=rect.rect.size;var point=rect.anchoredPosition;
                    Vector2 reference=rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot);
                    point.y+=(reference.y-.5f)*p.rect.height;
                    if(target.StretchX)content.x=rect.sizeDelta.x;else point.x+=(reference.x-.5f)*p.rect.width;
                    rect.anchorMin=new Vector2(target.StretchX?0:.5f,.5f);rect.anchorMax=new Vector2(target.StretchX?1:.5f,.5f);rect.sizeDelta=content;rect.anchoredPosition=point;
                }
            }
            finally
            {
                root.SetParent(parent,false);root.SetSiblingIndex(index);root.anchorMin=min;root.anchorMax=max;root.pivot=pivot;root.sizeDelta=size;
                root.anchoredPosition3D=position;root.localScale=scale;root.localRotation=rotation;Object.DestroyImmediate(host.gameObject);
            }
        }
        internal static Target[] Discover(BindingMap map)
        {
            var root=map.transform;
            RectTransform Rect(string key){var target=map.Require<Object>(key);return (RectTransform)(target is GameObject go?go.transform:((Component)target).transform);}
            var wishList=Rect("wishItems").GetComponentInParent<ScrollRect>(true);
            if(!wishList)throw new InvalidDataException("Missing actual wishlist scroll.");
            var exclude=new[]{Rect("rowTemplate"),Rect("wishTemplate"),Rect("resultCardTemplate"),Rect("infoRowTemplate"),Rect("infoRates"),Rect("wishSelectedItems"),(RectTransform)wishList.transform};
            var writers=new HashSet<RectTransform>{Rect("confirmCurrencyCaption"),Rect("revealGrade")};
            bool FixedWidth(RectTransform rect)
            {
                if(!rect||rect==root)return false;
                if(rect.anchorMin.x==rect.anchorMax.x&&rect.sizeDelta.x>0)return true;
                return FixedWidth(rect.parent as RectTransform)&&rect.rect.width>0;
            }
            var targets=new List<Target>();
            foreach(var rect in root.GetComponentsInChildren<RectTransform>(true))
            {
                if(rect==root||Canonical(rect)||writers.Contains(rect)||exclude.Any(r=>rect==r||rect.IsChildOf(r)))continue;
                bool allowed=true;
                for(var node=(Transform)rect;node!=root;node=node.parent)
                {
                    var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(node);string origin=original?AssetDatabase.GetAssetPath(original):"";
                    if(origin!=""&&origin!=Page||node.GetComponent<ScrollRect>()||node.GetComponent<LayoutGroup>()||node.GetComponent<LayoutElement>()||
                        node.GetComponent<ContentSizeFitter>()||node.GetComponent<AspectRatioFitter>()||node.GetComponent<InputField>()||node.GetComponent<TMPro.TMP_InputField>()||
                        node.GetComponent<RawImage>()||node.GetComponent<Animator>()||node.GetComponent<Animation>()){allowed=false;break;}
                }
                var text=rect.GetComponent<GameText>();var image=rect.GetComponent<Image>();
                if(!allowed||text&&text.enableAutoSizing||image&&image.type==Image.Type.Filled||rect.rect.width<=0||rect.rect.height<=0)continue;
                bool center=FixedWidth(rect.parent as RectTransform),stretch=rect.anchorMin.x==0&&rect.anchorMax.x==1;
                if(center||stretch)targets.Add(new Target{Rect=rect,StretchX=!center});
            }
            return targets.ToArray();
        }
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static bool Axis(float a,float b)=>Near(a,b)&&(Near(a,0)||Near(a,.5f)||Near(a,1))||Near(a,0)&&Near(b,1);
        static bool Near(float a,float b)=>Mathf.Abs(a-b)<.00001f;
        internal static Dictionary<string,Dictionary<string,string>> Plan(BindingMap map,byte[] raw,out HashSet<string> stretchIds,out JArray roundTrips)
        {
            var targets=Discover(map);int centers=targets.Count(t=>!t.StretchX),stretches=targets.Length-centers;
            if(targets.Length!=0&&(centers!=84||stretches!=4))throw new InvalidDataException("Summon stage closure changed: "+centers+" center / "+stretches+" stretchX.");
            var commands=new Dictionary<string,Dictionary<string,string>>();stretchIds=new HashSet<string>();roundTrips=new JArray();var saved=new SummonRectPatch.SavedVectors(raw);
            foreach(var target in targets)
            {
                var rect=target.Rect;var parent=(RectTransform)rect.parent;
                if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(Source(rect),out string guid,out long local)||guid!=AssetDatabase.AssetPathToGUID(Page))throw new InvalidDataException("Stage is not an own persistent Rect.");
                if(parent.rect.width<=0||parent.rect.height<=0)throw new InvalidDataException("Stage parent must be positive.");
                string id=local.ToString(CultureInfo.InvariantCulture);var size=rect.rect.size;var position=rect.anchoredPosition;
                Vector2 reference=rect.anchorMin+Vector2.Scale(rect.anchorMax-rect.anchorMin,rect.pivot);
                position.y+=(reference.y-.5f)*parent.rect.height;
                if(target.StretchX){size.x=rect.sizeDelta.x;stretchIds.Add(id);}else position.x+=(reference.x-.5f)*parent.rect.width;
                saved.Require(id,"m_AnchorMin",rect.anchorMin.x,rect.anchorMin.y);saved.Require(id,"m_AnchorMax",rect.anchorMax.x,rect.anchorMax.y);
                saved.Require(id,"m_AnchoredPosition",rect.anchoredPosition.x,rect.anchoredPosition.y);saved.Require(id,"m_SizeDelta",rect.sizeDelta.x,rect.sizeDelta.y);
                // Noncentral parent pivots can round local-position/anchor-reference subtraction.
                // Serialize the actual native setter/getter result; the import guard remains exact.
                Vector2 desired=position;float originalX=rect.anchoredPosition.x;
                rect.anchorMin=new Vector2(target.StretchX?0:.5f,.5f);rect.anchorMax=new Vector2(target.StretchX?1:.5f,.5f);rect.sizeDelta=size;rect.anchoredPosition=position;
                position=rect.anchoredPosition;size=rect.sizeDelta;
                if(target.StretchX&&position.x!=originalX)throw new InvalidDataException("Native roundtrip changed a preserved stretch X value.");
                if(desired.x!=position.x||desired.y!=position.y)roundTrips.Add(new JObject{["id"]=id,["parent"]=Local(parent),["parentPivot"]=new JArray(parent.pivot.x,parent.pivot.y),
                    ["desired"]=new JArray(desired.x,desired.y),["nativeReadback"]=new JArray(position.x,position.y)});
                commands.Add(id,new Dictionary<string,string>{{"m_AnchorMin",V(new Vector2(target.StretchX?0:.5f,.5f))},{"m_AnchorMax",V(new Vector2(target.StretchX?1:.5f,.5f))},
                    {"m_AnchoredPosition",V(position)},{"m_SizeDelta",V(size)}});
            }
            return commands;
        }
        internal static byte[] Merge(byte[] before,Dictionary<string,Dictionary<string,string>> commands,HashSet<string> stretchIds)
        {
            var center=commands.Where(c=>!stretchIds.Contains(c.Key)).ToDictionary(c=>c.Key,c=>c.Value);
            byte[] centered=SummonRectPatch.Merge(before,center);
            if(stretchIds.Count==0)return centered;
            if(stretchIds.Count!=4||stretchIds.Any(id=>!commands.ContainsKey(id)))throw new InvalidDataException("Exactly four declared stretchY roles are required.");
            string raw=Encoding.UTF8.GetString(centered);var spans=new List<(int Start,int Length,string Value)>();
            foreach(string id in stretchIds)
            {
                var docs=Regex.Matches(raw,@"(?ms)^--- !u!224 &"+Regex.Escape(id)+@"([^\n]*)\n.*?(?=^--- !u!|\z)");
                if(docs.Count!=1||docs[0].Groups[1].Value.Contains("stripped")||!docs[0].Value.Contains("m_CorrespondingSourceObject: {fileID: 0}")||!docs[0].Value.Contains("m_PrefabInstance: {fileID: 0}"))
                    throw new InvalidDataException("Stretch target must be a concrete own Rect.");
                var doc=docs[0];var fields=commands[id];
                if(fields.Count!=4||!new HashSet<string>(fields.Keys).SetEquals(new[]{"m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta"}))throw new InvalidDataException("Stretch roles only change four Vector2 fields.");
                foreach(var field in fields)
                {
                    var matches=Regex.Matches(doc.Value,@"(?m)^  "+Regex.Escape(field.Key)+@": ([^\r\n]*)(?:\r?$)");
                    if(matches.Count!=1)throw new InvalidDataException("Missing stretch Vector2.");var original=Parse(matches[0].Groups[1].Value);var desired=Parse(field.Value);
                    if(original.x!=desired.x||field.Key=="m_AnchorMin"&&(desired.x!=0||desired.y!=.5f)||field.Key=="m_AnchorMax"&&(desired.x!=1||desired.y!=.5f)||field.Key=="m_SizeDelta"&&desired.y<=0)
                        throw new InvalidDataException("Stretch must preserve X and center positive Y only.");
                    var group=matches[0].Groups[1];spans.Add((doc.Index+group.Index,group.Length,field.Value));
                }
            }
            var result=new StringBuilder(raw.Length);int previous=0;
            foreach(var span in spans.OrderBy(s=>s.Start)){if(span.Start<previous)throw new InvalidDataException("Overlapping stretch spans.");result.Append(raw,previous,span.Start-previous);result.Append(span.Value);previous=span.Start+span.Length;}
            result.Append(raw,previous,raw.Length-previous);return Encoding.UTF8.GetBytes(result.ToString());
        }
        static Vector2 Parse(string value)
        {
            var match=Regex.Match(value,@"\A\{x: ([-+0-9.eE]+), y: ([-+0-9.eE]+)\}\z");
            if(!match.Success||!float.TryParse(match.Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out float x)||!float.TryParse(match.Groups[2].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out float y)||
                float.IsNaN(x)||float.IsNaN(y)||float.IsInfinity(x)||float.IsInfinity(y))throw new InvalidDataException("Invalid stretch Vector2.");return new Vector2(x,y);
        }
        static string V(Vector2 v)=>"{x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";
        static Object Source(Object value)=>PrefabUtility.GetCorrespondingObjectFromOriginalSource(value)??value;
        static string Local(Object value)
        {if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(Source(value),out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Page))throw new InvalidDataException("Summon stage source identity changed.");return id.ToString(CultureInfo.InvariantCulture);}
        [MenuItem("Tools/UI/迁移召唤固定区与全宽背景锚点")]
        public static void GenerateSummonStages()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_STAGE_GENERATE");
            if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use a new empty absolute ASTRAL_SUMMON_STAGE_GENERATE directory.");
            byte[] before=File.ReadAllBytes(Page),meta=File.ReadAllBytes(Page+".meta");var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);
            Dictionary<string,Dictionary<string,string>> commands;HashSet<string> stretch;JArray roundTrips;var parents=new Dictionary<string,string>();var addresses=new Dictionary<string,int[]>();
            var host=DesignHost();GameObject instance=null;
            try
            {
                instance=(GameObject)PrefabUtility.InstantiatePrefab(source,host);var map=instance.GetComponent<BindingMap>();var targets=Discover(map);commands=Plan(map,before,out stretch,out roundTrips);
                foreach(var target in targets)
                {
                    string id=Local(target.Rect);parents.Add(id,Local(target.Rect.parent));var path=new Stack<int>();
                    for(var node=(Transform)target.Rect;node!=instance.transform;node=node.parent)path.Push(node.GetSiblingIndex());addresses.Add(id,path.ToArray());
                }
            }
            finally{if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(host.gameObject);}
            byte[] after=Merge(before,commands,stretch);Directory.CreateDirectory(output);
            File.WriteAllBytes(Path.Combine(output,"BeforeSummon.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeSummon.prefab.meta"),meta);
            File.WriteAllText(Path.Combine(output,"Commands.json"),JObject.FromObject(commands).ToString());
            File.WriteAllText(Path.Combine(output,"NativeRoundTrips.json"),roundTrips.ToString());
            if(commands.Count==0){Receipt("AlreadyCanonicalNoAssetWrite");return;}
            bool written=false;
            try
            {
                if(!File.ReadAllBytes(Page).SequenceEqual(before)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new IOException("Summon changed during stage planning.");
                File.WriteAllBytes(Page,after);written=true;AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);
                if(!File.ReadAllBytes(Page).SequenceEqual(after)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new InvalidDataException("Stage import exceeded four-vector raw boundary.");
                var updated=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var saved=new SummonRectPatch.SavedVectors(after);
                var live=new JArray();
                foreach(var pair in commands)
                {
                    var node=updated.transform;foreach(int index in addresses[pair.Key])node=node.GetChild(index);var rect=(RectTransform)node;var serialized=new SerializedObject(rect);
                    live.Add(new JObject{["id"]=pair.Key,["expected"]=JObject.FromObject(pair.Value),["apiPosition"]=new JArray(rect.anchoredPosition.x,rect.anchoredPosition.y),
                        ["serializedPosition"]=new JArray(serialized.FindProperty("m_AnchoredPosition").vector2Value.x,serialized.FindProperty("m_AnchoredPosition").vector2Value.y),
                        ["localPosition"]=new JArray(rect.localPosition.x,rect.localPosition.y,rect.localPosition.z),["parentPivot"]=new JArray(((RectTransform)rect.parent).pivot.x,((RectTransform)rect.parent).pivot.y),
                        ["components"]=new JArray(rect.GetComponents<Component>().Select(c=>c.GetType().FullName))});
                }
                File.WriteAllText(Path.Combine(output,"ImportedVectors.json"),live.ToString());
                foreach(var pair in commands)
                {
                    var node=updated.transform;foreach(int index in addresses[pair.Key])node=node.GetChild(index);var rect=(RectTransform)node;
                    if(Local(rect)!=pair.Key||Local(rect.parent)!=parents[pair.Key])throw new InvalidDataException("Stage identity or parent changed.");
                    saved.Require(pair.Key,"m_AnchorMin",rect.anchorMin.x,rect.anchorMin.y);saved.Require(pair.Key,"m_AnchorMax",rect.anchorMax.x,rect.anchorMax.y);
                    saved.Require(pair.Key,"m_AnchoredPosition",rect.anchoredPosition.x,rect.anchoredPosition.y);saved.Require(pair.Key,"m_SizeDelta",rect.sizeDelta.x,rect.sizeDelta.y);
                }
                Receipt("Summon84CenterAnd4StretchYGenerated");
            }
            catch{if(written){File.WriteAllBytes(Page,before);File.WriteAllBytes(Page+".meta",meta);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);}throw;}
            void Receipt(string status)=>File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=status,["count"]=commands.Count,["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["targetIds"]=new JArray(commands.Keys),["stretchXIds"]=new JArray(stretch),["boundary"]="Reuse70merger for84centers; four full-width roles preserve all X values and center positive Y only. Current own source IDs, four Vector2 spans only, no prefab Save or external scope table."}.ToString());
        }
        static string Hash(byte[] value){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(value)).Replace("-","").ToLowerInvariant();}
    }
}
