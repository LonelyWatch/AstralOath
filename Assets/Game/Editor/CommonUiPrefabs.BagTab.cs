using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
#if !ASTRAL_BAG_GUARD_ONLY
using System.Security.Cryptography;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
#endif

namespace AstralOath.Editor
{
#if !ASTRAL_BAG_GUARD_ONLY
    internal static partial class CommonUiPrefabs
    {
        const string BagTabPath="Assets/Game/Modules/Home/Res/Prefab/BagFilterTab.prefab";
        static readonly string[] BagKeys={"icon","selected","selectedIcon"};

        // Independent native layout owners keep the button free of ILayoutElement.
        // Weighted rows/columns preserve both 112.5/195px consumers and the full-fill source.
        internal static void ConfigureBagTab(BindingMap map)
        {
            var normal=map.Require<Image>("icon").rectTransform;
            var selected=map.Require<Image>("selected").rectTransform;
            var active=map.Require<Image>("selectedIcon").rectTransform;
            if(normal.parent.name=="NormalColumn") { ValidateBagTab(map); return; }
            if(normal.parent!=map.transform||selected.parent!=map.transform||active.parent!=selected||
                new[]{normal,selected,active}.Any(r=>r.GetComponent<LayoutElement>()))
                throw new InvalidDataException("Unknown bag-tab hierarchy; stop before migration.");
            BagImageLayout((RectTransform)map.transform,normal,"Normal",.28f,.72f,.11206898f,.68103445f);
            BagVerticalLayout((RectTransform)map.transform,selected,"Select",0f,.9310345f);
            BagImageLayout(selected,active,"Active",.28f,.72f,.12037039f,.7314815f);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)map.transform);
            ValidateBagTab(map);
        }

        static void BagImageLayout(RectTransform parent,RectTransform image,string prefix,float left,float right,float bottom,float top)
        {
            int index=image.GetSiblingIndex();var owner=BagNode(parent,prefix+"Layout");owner.SetSiblingIndex(index);BagFill(owner);
            var horizontal=owner.gameObject.AddComponent<HorizontalLayoutGroup>();BagGroup(horizontal);
            BagSpace(owner,prefix+"Left",left,1);
            var column=BagNode(owner,prefix+"Column");BagWeight(column.gameObject.AddComponent<LayoutElement>(),right-left,1);
            var vertical=column.gameObject.AddComponent<VerticalLayoutGroup>();BagGroup(vertical);
            BagSpace(owner,prefix+"Right",1-right,1);
            BagSpace(column,prefix+"Top",1,1-top);
            image.SetParent(column,false);BagDriven(image);BagWeight(image.gameObject.AddComponent<LayoutElement>(),1,top-bottom);
            BagSpace(column,prefix+"Bottom",1,bottom);
        }
        static void BagVerticalLayout(RectTransform parent,RectTransform image,string prefix,float bottom,float top)
        {
            int index=image.GetSiblingIndex();var owner=BagNode(parent,prefix+"Layout");owner.SetSiblingIndex(index);BagFill(owner);
            var vertical=owner.gameObject.AddComponent<VerticalLayoutGroup>();BagGroup(vertical);
            BagSpace(owner,prefix+"Top",1,1-top);
            image.SetParent(owner,false);BagDriven(image);BagWeight(image.gameObject.AddComponent<LayoutElement>(),1,top-bottom);
            BagSpace(owner,prefix+"Bottom",1,bottom);
        }
        static RectTransform BagNode(Transform parent,string name)
        {
            var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();rect.SetParent(parent,false);
            rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=Vector2.zero;return rect;
        }
        static void BagSpace(Transform parent,string name,float width,float height)
        {var rect=BagNode(parent,name);BagWeight(rect.gameObject.AddComponent<LayoutElement>(),width,height);}
        static void BagFill(RectTransform rect)
        {rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;}
        static void BagDriven(RectTransform rect)
        {rect.anchorMin=rect.anchorMax=Vector2.up;rect.anchoredPosition=rect.sizeDelta=Vector2.zero;}
        static void BagWeight(LayoutElement element,float width,float height)
        {
            element.minWidth=element.minHeight=element.preferredWidth=element.preferredHeight=0;
            element.flexibleWidth=width;element.flexibleHeight=height;element.layoutPriority=5;
        }
        static void BagGroup(HorizontalOrVerticalLayoutGroup group)
        {
            group.padding=new RectOffset();group.spacing=0;group.childAlignment=TextAnchor.UpperLeft;
            group.childControlWidth=group.childControlHeight=true;group.childForceExpandWidth=group.childForceExpandHeight=false;
        }
        static void ValidateBagTab(BindingMap map)
        {
            var root=map.transform;var normal=map.Require<Image>("icon").rectTransform;
            var selected=map.Require<Image>("selected").rectTransform;var active=map.Require<Image>("selectedIcon").rectTransform;
            if(normal.parent.name!="NormalColumn"||normal.parent.parent.name!="NormalLayout"||normal.parent.parent.parent!=root||
                selected.parent.name!="SelectLayout"||selected.parent.parent!=root||active.parent.name!="ActiveColumn"||
                active.parent.parent.name!="ActiveLayout"||active.parent.parent.parent!=selected||root.childCount!=2||
                normal.parent.childCount!=3||active.parent.childCount!=3||selected.parent.childCount!=3||selected.childCount!=1)
                throw new InvalidDataException("Bag-tab native owners changed.");
            CheckImage("Normal",root,normal,.28f,.72f,.11206898f,.68103445f);
            CheckImage("Active",selected,active,.28f,.72f,.12037039f,.7314815f);
            var select=(RectTransform)selected.parent;CheckGroup(select.GetComponent<VerticalLayoutGroup>());
            CheckWeight(select.Find("SelectTop").GetComponent<LayoutElement>(),1,1-.9310345f);
            CheckWeight(selected.GetComponent<LayoutElement>(),1,.9310345f);
            CheckWeight(select.Find("SelectBottom").GetComponent<LayoutElement>(),1,0);
            void CheckImage(string prefix,Transform parent,RectTransform image,float left,float right,float bottom,float top)
            {
                var owner=parent.Find(prefix+"Layout");var column=owner.Find(prefix+"Column");
                CheckGroup(owner.GetComponent<HorizontalLayoutGroup>());CheckGroup(column.GetComponent<VerticalLayoutGroup>());
                CheckWeight(owner.Find(prefix+"Left").GetComponent<LayoutElement>(),left,1);
                CheckWeight(column.GetComponent<LayoutElement>(),right-left,1);
                CheckWeight(owner.Find(prefix+"Right").GetComponent<LayoutElement>(),1-right,1);
                CheckWeight(column.Find(prefix+"Top").GetComponent<LayoutElement>(),1,1-top);
                CheckWeight(image.GetComponent<LayoutElement>(),1,top-bottom);
                CheckWeight(column.Find(prefix+"Bottom").GetComponent<LayoutElement>(),1,bottom);
            }
            void CheckWeight(LayoutElement value,float width,float height)
            {
                if(!value||!value.enabled||value.ignoreLayout||value.minWidth!=0||value.minHeight!=0||value.preferredWidth!=0||
                    value.preferredHeight!=0||value.flexibleWidth!=width||value.flexibleHeight!=height||value.layoutPriority!=5)
                    throw new InvalidDataException("Bag-tab layout weights changed.");
            }
            void CheckGroup(HorizontalOrVerticalLayoutGroup value)
            {
                if(!value||!value.enabled||value.spacing!=0||value.padding.left!=0||value.padding.right!=0||value.padding.top!=0||value.padding.bottom!=0||
                    !value.childControlWidth||!value.childControlHeight||value.childForceExpandWidth||value.childForceExpandHeight)
                    throw new InvalidDataException("Bag-tab native layout contract changed.");
            }
        }

        [MenuItem("Tools/UI/迁移背包分类布局")]
        public static void GenerateBagTabLayout()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_BAG_TAB_GENERATE");
            if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())
                throw new InvalidDataException("Use a new empty absolute ASTRAL_BAG_TAB_GENERATE directory.");
            var paths=UnityEditor.AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/Game"}).Select(UnityEditor.AssetDatabase.GUIDToAssetPath)
                .Where(p=>p==BagTabPath||UnityEditor.AssetDatabase.GetDependencies(p,true).Contains(BagTabPath)).OrderBy(p=>p,StringComparer.Ordinal).ToArray();
            var before=paths.ToDictionary(p=>p,p=>System.IO.File.ReadAllBytes(p));
            var meta=paths.ToDictionary(p=>p,p=>System.IO.File.ReadAllBytes(p+".meta"));
            var source=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(BagTabPath);var map=source.GetComponent<BindingMap>();
            var oldMap=BagMap(map);var rootId=BagLocal(source.transform);
            var rectIds=BagKeys.ToDictionary(k=>k,k=>BagLocal(map.Require<Image>(k).rectTransform));
            var objectIds=BagKeys.ToDictionary(k=>k,k=>BagLocal(map.Require<Image>(k).gameObject));
            int count=0;
            foreach(string path in paths)
            {
                var asset=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                count+=asset.GetComponentsInChildren<GameButton>(true).Count(b=>b.gameObject==source||UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(b.gameObject)==source);
                if(path!=BagTabPath)
                    foreach(string id in rectIds.Values)
                        if(Regex.IsMatch(Encoding.UTF8.GetString(before[path]),@"(?ms)target: \{fileID: "+id+@", guid: "+UnityEditor.AssetDatabase.AssetPathToGUID(BagTabPath)+@", type: 3\}\r?\n\s+propertyPath: m_(Anchor|Anchored|Size|Pivot|Local|Father)"))
                            throw new InvalidDataException("Consumer overrides target geometry: "+path);
            }
            if(count!=35||paths.Length!=2)throw new InvalidDataException("Bag-tab consumer closure changed.");
            Directory.CreateDirectory(output);
            foreach(string path in paths)
            {
                string file=Path.Combine(output,"Before",path);Directory.CreateDirectory(Path.GetDirectoryName(file));
                System.IO.File.WriteAllBytes(file,before[path]);System.IO.File.WriteAllBytes(file+".meta",meta[path]);
            }
            if(map.Require<Image>("icon").transform.parent.name=="NormalColumn")
            {
                ValidateBagTab(map);WriteReceipt("AlreadyConfiguredNoAssetWrite");return;
            }
            try
            {
                var instance=UnityEditor.PrefabUtility.LoadPrefabContents(BagTabPath);
                try
                {
                    ConfigureBagTab(instance.GetComponent<BindingMap>());
                    if(!UnityEditor.PrefabUtility.SaveAsPrefabAsset(instance,BagTabPath))throw new IOException(BagTabPath);
                }
                finally{UnityEditor.PrefabUtility.UnloadPrefabContents(instance);}
                byte[] raw=System.IO.File.ReadAllBytes(BagTabPath);
                System.IO.File.WriteAllBytes(Path.Combine(output,"RawBagTab.prefab"),raw);
                var current=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(BagTabPath);var updated=current.GetComponent<BindingMap>();
                ValidateBagTab(updated);
                if(BagMap(updated)!=oldMap)throw new InvalidDataException("Bag-tab bindings changed.");
                var oldIds=BagTabSaveGuard.RecordIds(before[BagTabPath]);var owned=new Dictionary<string,string>();
                foreach(var node in current.GetComponentsInChildren<Transform>(true))
                {
                    Add(node.gameObject);
                    foreach(var component in node.GetComponents<Component>())Add(component);
                }
                void Add(Object value){string id=BagLocal(value);if(!oldIds.Contains(id))owned.Add(id,value.GetType().Name);}
                var expected=new Dictionary<string,int>{{"GameObject",15},{"RectTransform",15},{"HorizontalLayoutGroup",2},{"VerticalLayoutGroup",3},{"LayoutElement",15}};
                if(owned.Count!=50||owned.GroupBy(p=>p.Value).Any(g=>!expected.TryGetValue(g.Key,out int n)||g.Count()!=n))
                    throw new InvalidDataException("Unexpected native bag-tab record closure.");
                var fields=new Dictionary<string,string[]>{{rootId,new[]{"m_Children"}}};
                foreach(string key in BagKeys)
                {
                    fields.Add(rectIds[key],new[]{"m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta","m_LocalPosition","m_Father"}.Concat(key=="selected"?new[]{"m_Children"}:Array.Empty<string>()).ToArray());
                    fields.Add(objectIds[key],new[]{"m_Component"});
                }
                byte[] merged=BagTabSaveGuard.Merge(before[BagTabPath],raw,fields,new HashSet<string>(owned.Keys));
                System.IO.File.WriteAllBytes(BagTabPath,merged);
                UnityEditor.AssetDatabase.ImportAsset(BagTabPath,UnityEditor.ImportAssetOptions.ForceUpdate);
                if(!System.IO.File.ReadAllBytes(BagTabPath).SequenceEqual(merged))throw new InvalidDataException("Import rewrote bag-tab source.");
                foreach(string path in paths)
                {
                    if(!System.IO.File.ReadAllBytes(path+".meta").SequenceEqual(meta[path]))throw new InvalidDataException("Bag-tab meta changed.");
                    if(path!=BagTabPath&&!System.IO.File.ReadAllBytes(path).SequenceEqual(before[path]))throw new InvalidDataException("Consumer asset changed.");
                }
                var verified=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(BagTabPath).GetComponent<BindingMap>();
                ValidateBagTab(verified);if(BagMap(verified)!=oldMap)throw new InvalidDataException("Merged binding identity changed.");
                WriteReceipt("BagTabNativeLayoutGenerated");
            }
            catch
            {
                foreach(string path in paths){System.IO.File.WriteAllBytes(path,before[path]);System.IO.File.WriteAllBytes(path+".meta",meta[path]);}
                UnityEditor.AssetDatabase.Refresh(UnityEditor.ImportAssetOptions.ForceUpdate);throw;
            }
            void WriteReceipt(string status)
            {
                System.IO.File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=status,["consumerPlacements"]=35,
                    ["bindings"]=oldMap,["assets"]=new JArray(paths.Select(p=>new JObject{["path"]=p,["beforeSHA"]=BagHash(before[p]),
                        ["sha256"]=BagHash(System.IO.File.ReadAllBytes(p)),["metaSHA"]=BagHash(meta[p])}))}.ToString());
            }
        }
        static string BagLocal(Object value)
        {
            if(!value||!UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id))throw new InvalidDataException("Missing persistent bag-tab identity.");
            return id.ToString();
        }
        static string BagMap(BindingMap map)=>string.Join("|",new[]{"button","icon","selected","selectedIcon"}.Select(k=>k+":"+BagLocal(map.Require<Component>(k))));
        static string BagHash(byte[] bytes){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    }
#endif

    // Pure raw-document boundary, compiled separately in the small guard proof.
    internal static class BagTabSaveGuard
    {
        static readonly Regex Docs=new Regex(@"(?ms)^--- !u!(\d+) &(-?\d+)[^\n]*\n.*?(?=^--- !u!|\z)");
        internal static HashSet<string> RecordIds(byte[] bytes)=>new HashSet<string>(Docs.Matches(Encoding.UTF8.GetString(bytes)).Cast<Match>().Select(m=>m.Groups[2].Value));
        internal static byte[] Merge(byte[] before,byte[] candidate,IDictionary<string,string[]> fields,HashSet<string> added)
        {
            string oldText=Encoding.UTF8.GetString(before),raw=Encoding.UTF8.GetString(candidate);
            var old=Docs.Matches(oldText).Cast<Match>().ToArray();var next=Docs.Matches(raw).Cast<Match>().ToArray();
            var prior=old.ToDictionary(m=>m.Groups[2].Value);var after=next.ToDictionary(m=>m.Groups[2].Value);
            if(old.Length!=prior.Count||next.Length!=after.Count||oldText.Substring(0,old[0].Index)!=raw.Substring(0,next[0].Index)||
                !prior.Keys.All(after.ContainsKey)||!new HashSet<string>(after.Keys.Except(prior.Keys)).SetEquals(added))
                throw new InvalidDataException("Bag-tab YAML identity/header closure changed.");
            if(fields.Keys.Any(k=>!prior.ContainsKey(k)))throw new InvalidDataException("Unknown old bag-tab target.");
            var result=new StringBuilder(oldText.Substring(0,old[0].Index));
            foreach(var record in old)
            {
                string id=record.Groups[2].Value;var updated=after[id];
                if(record.Groups[1].Value!=updated.Groups[1].Value)throw new InvalidDataException("Bag-tab record type changed.");
                string text=record.Value;
                if(fields.TryGetValue(id,out string[] allowed))
                    foreach(string field in allowed)
                    {
                        var pattern=new Regex(@"(?ms)^  "+Regex.Escape(field)+@":.*?(?=^  [A-Za-z_]|\z)");
                        var source=pattern.Matches(text);var target=pattern.Matches(updated.Value);
                        if(source.Count!=1||target.Count!=1)throw new InvalidDataException("Missing/duplicate bag-tab field: "+field);
                        text=text.Substring(0,source[0].Index)+target[0].Value+text.Substring(source[0].Index+source[0].Length);
                    }
                result.Append(text);
            }
            foreach(var record in next)if(added.Contains(record.Groups[2].Value))result.Append(record.Value);
            return Encoding.UTF8.GetBytes(result.ToString());
        }
    }
}
