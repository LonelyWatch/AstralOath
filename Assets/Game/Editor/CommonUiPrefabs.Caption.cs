using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    internal static partial class CommonUiPrefabs
    {
        sealed class CaptionRect
        {
            internal Vector2 Min, Max, Size, Position, Pivot;
            internal Vector3 Scale;
            internal Quaternion Rotation;
            internal CaptionRect(RectTransform rect) { Min=rect.anchorMin; Max=rect.anchorMax; Size=rect.sizeDelta; Position=rect.anchoredPosition; Pivot=rect.pivot; Scale=rect.localScale; Rotation=rect.localRotation; }
            internal void Apply(RectTransform rect) { rect.anchorMin=Min; rect.anchorMax=Max; rect.sizeDelta=Size; rect.anchoredPosition=Position; rect.pivot=Pivot; rect.localScale=Scale; rect.localRotation=Rotation; }
            internal JObject Json() => new JObject { ["min"]=new JArray(Min.x,Min.y),["max"]=new JArray(Max.x,Max.y),["size"]=new JArray(Size.x,Size.y),["position"]=new JArray(Position.x,Position.y),["pivot"]=new JArray(Pivot.x,Pivot.y),["scale"]=new JArray(Scale.x,Scale.y,Scale.z),["rotation"]=new JArray(Rotation.x,Rotation.y,Rotation.z,Rotation.w) };
            internal bool Same(RectTransform rect) => (Min-rect.anchorMin).sqrMagnitude<1e-10f && (Max-rect.anchorMax).sqrMagnitude<1e-10f && (Size-rect.sizeDelta).sqrMagnitude<.000009f && (Position-rect.anchoredPosition).sqrMagnitude<.000009f && (Pivot-rect.pivot).sqrMagnitude<1e-10f && (Scale-rect.localScale).sqrMagnitude<1e-10f && Quaternion.Angle(Rotation,rect.localRotation)<.0001f;
        }
        sealed class CaptionTarget
        {
            internal int[] Address; internal float Inset; internal CaptionRect RootRect, LabelRect;
            internal string Map, Ink;
        }

        internal static void CreateCaptionOwner(BindingMap map)
        {
            var label=map.Require<GameText>("label");
            if (label.transform.parent.name=="CaptionLayout") return;
            if (label.transform.parent!=map.transform) throw new InvalidDataException("Unexpected caption parent: "+map.name);
            var saved=new CaptionRect(label.rectTransform); int index=label.transform.GetSiblingIndex();
            var owner=new GameObject("CaptionLayout",typeof(RectTransform)).GetComponent<RectTransform>();
            owner.SetParent(map.transform,false); owner.SetSiblingIndex(index); Fill(owner);
            var layout=owner.gameObject.AddComponent<HorizontalLayoutGroup>(); layout.enabled=false;
            layout.padding=new RectOffset(); layout.spacing=0; layout.childAlignment=TextAnchor.MiddleCenter;
            layout.childControlWidth=layout.childControlHeight=true;
            layout.childForceExpandWidth=layout.childForceExpandHeight=false;
            Space(owner,"LeftSpace"); label.transform.SetParent(owner,false); saved.Apply(label.rectTransform);
            var element=label.GetComponent<LayoutElement>() ?? label.gameObject.AddComponent<LayoutElement>();
            Element(element,94); Space(owner,"RightSpace");
        }

        // Zero means preserve the explicit legacy geometry. Only the three ordinary roles opt in.
        internal static void ConfigureCaption(GameButton button,float inset)
        {
            if (inset!=0 && !Near(inset,.03f) && !Near(inset,.025f) && !Near(inset,.04f)) throw new InvalidDataException("Unknown caption role.");
            var label=button.GetComponent<BindingMap>().Require<GameText>("label");
            var owner=label.transform.parent as RectTransform;
            if (!owner || owner.name!="CaptionLayout" || owner.parent!=button.transform) throw new InvalidDataException("Caption base must be migrated first.");
            var layout=owner.GetComponent<HorizontalLayoutGroup>(); if (!layout) throw new InvalidDataException("Missing owned caption layout.");
            var saved=new CaptionRect(label.rectTransform); Fill(owner);
            layout.enabled=inset>0;
            if (inset>0)
            {
                Element(owner.GetChild(0).GetComponent<LayoutElement>(),inset*100);
                Element(label.GetComponent<LayoutElement>(),100-inset*200);
                Element(owner.GetChild(2).GetComponent<LayoutElement>(),inset*100);
                Fill(label.rectTransform);
                LayoutRebuilder.ForceRebuildLayoutImmediate(owner);
            }
            else saved.Apply(label.rectTransform);
            Record(owner); Record(layout); Record(label.rectTransform); Record(label.GetComponent<LayoutElement>());
            Record(owner.GetChild(0).GetComponent<LayoutElement>()); Record(owner.GetChild(2).GetComponent<LayoutElement>());
        }
        static void Fill(RectTransform rect) { rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one; rect.offsetMin=rect.offsetMax=Vector2.zero; rect.localScale=Vector3.one; rect.localRotation=Quaternion.identity; }
        static void Space(Transform parent,string name) { var node=new GameObject(name,typeof(RectTransform),typeof(LayoutElement)); node.transform.SetParent(parent,false); var rect=(RectTransform)node.transform; rect.anchorMin=rect.anchorMax=Vector2.one*.5f; rect.sizeDelta=Vector2.zero; Element(node.GetComponent<LayoutElement>(),3); }
        static void Element(LayoutElement value,float width) { if(!value)throw new InvalidDataException("Missing caption sizing element."); value.minWidth=value.preferredWidth=value.minHeight=value.preferredHeight=0; value.flexibleWidth=width; value.flexibleHeight=1; value.layoutPriority=5; }
        static void Record(Object value) { if (value && UnityEditor.PrefabUtility.IsPartOfPrefabInstance(value)) UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(value); }
        static bool Near(float a,float b) => Mathf.Abs(a-b)<.00001f;

        [MenuItem("Tools/UI/迁移普通按钮文字布局")]
        public static void GenerateCaptionLayout()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_CAPTION_GENERATE");
            if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any()) throw new InvalidDataException("Use a new empty absolute ASTRAL_CAPTION_GENERATE directory.");
            var baseAsset=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ButtonPath);
            if(!baseAsset)throw new InvalidDataException(ButtonPath);
            var baseLabel=baseAsset.GetComponent<BindingMap>().Require<GameText>("label");
            var targetPaths=UnityEditor.AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/Game"}).Select(UnityEditor.AssetDatabase.GUIDToAssetPath)
                .Where(p=>p==ButtonPath||UnityEditor.AssetDatabase.GetDependencies(p,true).Contains(ButtonPath)).OrderBy(p=>p,StringComparer.Ordinal).ToArray();
            var targets=new Dictionary<string,List<CaptionTarget>>();
            var before=new Dictionary<string,byte[]>(); var meta=new Dictionary<string,byte[]>();
            foreach(string path in targetPaths)
            {
                var asset=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path); var entries=new List<CaptionTarget>();
                foreach(var button in asset.GetComponentsInChildren<GameButton>(true))
                {
                    var original=UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(button.gameObject);
                    if(button.gameObject!=baseAsset && original!=baseAsset)continue;
                    var map=button.GetComponent<BindingMap>(); var label=map.Require<GameText>("label");
                    var originalLabel=UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(label);
                    if(label!=baseLabel&&originalLabel!=baseLabel)throw new InvalidDataException("Unexpected source label: "+path);
                    entries.Add(new CaptionTarget{Address=Address(asset.transform,button.transform),Inset=ReadInset(label),RootRect=new CaptionRect((RectTransform)button.transform),LabelRect=new CaptionRect(label.rectTransform),Map=MapInk(map),Ink=Ink(label)});
                }
                if(entries.Count==0)continue;
                targets.Add(path,entries); before.Add(path,File.ReadAllBytes(path)); meta.Add(path,File.ReadAllBytes(path+".meta"));
            }
            if(targets.Values.Sum(v=>v.Count)!=128||targets.Values.SelectMany(v=>v).Count(v=>v.Inset>0)!=101)throw new InvalidDataException("Caption role closure changed; stop before writes.");
            Directory.CreateDirectory(output);
            var snapshot=new JArray();
            foreach(var pair in targets)
            {
                string backup=Path.Combine(output,"Before",pair.Key); Directory.CreateDirectory(Path.GetDirectoryName(backup)); File.WriteAllBytes(backup,before[pair.Key]); File.WriteAllBytes(backup+".meta",meta[pair.Key]);
                snapshot.Add(new JObject{["asset"]=pair.Key,["sha256"]=Hash(before[pair.Key]),["metaSha256"]=Hash(meta[pair.Key]),["targets"]=new JArray(pair.Value.Select(t=>new JObject{["address"]=new JArray(t.Address),["inset"]=t.Inset,["root"]=t.RootRect.Json(),["label"]=t.LabelRect.Json(),["bindings"]=t.Map,["ink"]=t.Ink}))});
            }
            File.WriteAllText(Path.Combine(output,"SourceSnapshot.json"),snapshot.ToString());
            var ordered=new List<string>(); var visited=new HashSet<string>();
            Action<string> visit=null; visit=p=>{if(!visited.Add(p))return;foreach(string dep in UnityEditor.AssetDatabase.GetDependencies(p,true))if(dep!=p&&targets.ContainsKey(dep))visit(dep);ordered.Add(p);};
            foreach(string path in targets.Keys)visit(path);
            var guard=new CaptionSaveGuard(ButtonPath,UnityEditor.AssetDatabase.AssetPathToGUID(ButtonPath),LocalId(baseAsset.transform),LocalId(baseLabel.rectTransform),LocalId(baseLabel.gameObject),before,targets.Keys.ToDictionary(p=>p,p=>UnityEditor.AssetDatabase.AssetPathToGUID(p)));
            try
            {
              foreach(string path in ordered)
              {
                var root=UnityEditor.PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if(path==ButtonPath)CreateCaptionOwner(root.GetComponent<BindingMap>());
                    foreach(var target in targets[path])
                    {
                        var button=At(root.transform,target.Address).GetComponent<GameButton>(); if(!button)throw new InvalidDataException("Caption address no longer resolves.");
                        var label=button.GetComponent<BindingMap>().Require<GameText>("label");
                        if(!target.RootRect.Same((RectTransform)button.transform))throw new InvalidDataException("Button root moved: "+path);
                        if(target.Inset==0)target.LabelRect.Apply(label.rectTransform);
                        ConfigureCaption(button,target.Inset);
                    }
                    if(!UnityEditor.PrefabUtility.SaveAsPrefabAsset(root,path))throw new IOException(path);
                }
                finally{UnityEditor.PrefabUtility.UnloadPrefabContents(root);}
                if(!File.ReadAllBytes(path+".meta").SequenceEqual(meta[path]))throw new InvalidDataException("Meta changed: "+path);
                var savedBase=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ButtonPath);
                byte[] merged=guard.Merge(path,File.ReadAllBytes(path),CaptionRoles(savedBase));
                if(!File.ReadAllBytes(path).SequenceEqual(merged))
                {
                    File.WriteAllBytes(path,merged);
                    UnityEditor.AssetDatabase.ImportAsset(path,UnityEditor.ImportAssetOptions.ForceUpdate);
                    if(!File.ReadAllBytes(path).SequenceEqual(merged))throw new InvalidDataException("Import changed caption-owned bytes: "+path);
                }
                var oldRecords=Records(before[path]); var newRecords=Records(File.ReadAllBytes(path));
                foreach(var record in oldRecords)if(!newRecords.TryGetValue(record.Key,out int type)||type!=record.Value)throw new InvalidDataException("Existing concrete identity changed: "+path+"/"+record.Key);
                var asset=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach(var target in targets[path])
                {
                    var button=At(asset.transform,target.Address).GetComponent<GameButton>();var map=button.GetComponent<BindingMap>();var label=map.Require<GameText>("label");
                    if(!target.RootRect.Same((RectTransform)button.transform)||target.Map!=MapInk(map)||target.Ink!=Ink(label))throw new InvalidDataException("Root/bindings/ink changed: "+path);
                }
              }
              File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]="CaptionLayoutGenerated",["enabled"]=101,["disabled"]=27,["assets"]=new JArray(ordered.Select(p=>new JObject{["path"]=p,["sha256"]=Hash(File.ReadAllBytes(p))}))}.ToString());
            }
            catch
            {
                // A partial migration must never become the next source baseline.
                foreach(string path in targets.Keys){File.WriteAllBytes(path,before[path]);File.WriteAllBytes(path+".meta",meta[path]);}
                UnityEditor.AssetDatabase.Refresh(UnityEditor.ImportAssetOptions.ForceUpdate);
                throw;
            }
        }

        static string LocalId(Object value) { string id=Id(value);return id.Substring(id.IndexOf(':')+1); }
        static Dictionary<string,string> CaptionRoles(GameObject asset)
        {
            var label=asset.GetComponent<BindingMap>().Require<GameText>("label"); var owner=label.transform.parent;
            if(owner.name!="CaptionLayout"||owner.parent!=asset.transform||owner.childCount!=3||owner.GetChild(0).name!="LeftSpace"||owner.GetChild(1)!=label.transform||owner.GetChild(2).name!="RightSpace")throw new InvalidDataException("Caption wrapper topology changed.");
            var result=new Dictionary<string,string>();
            Action<Object,string> add=(value,role)=>result.Add(LocalId(value),role);
            add(owner.gameObject,"OwnerGameObject");add(owner,"OwnerRect");add(owner.GetComponent<HorizontalLayoutGroup>(),"LayoutGroup");
            add(owner.GetChild(0).gameObject,"LeftGameObject");add(owner.GetChild(0),"LeftRect");add(owner.GetChild(0).GetComponent<LayoutElement>(),"LeftElement");
            add(owner.GetChild(2).gameObject,"RightGameObject");add(owner.GetChild(2),"RightRect");add(owner.GetChild(2).GetComponent<LayoutElement>(),"RightElement");
            add(label.GetComponent<LayoutElement>(),"LabelElement");return result;
        }

        static float ReadInset(GameText label)
        {
            var r=label.rectTransform; var h=r.parent.GetComponent<HorizontalLayoutGroup>();
            if(r.parent.name=="CaptionLayout"&&h&&h.enabled)
            {
                float inset=r.parent.GetChild(0).GetComponent<LayoutElement>().flexibleWidth/100;
                if(Near(inset,.03f)||Near(inset,.025f)||Near(inset,.04f))return inset;
                throw new InvalidDataException("Unknown caption layout weights.");
            }
            if(r.sizeDelta.sqrMagnitude<1e-10f&&r.anchoredPosition.sqrMagnitude<1e-10f&&Near(r.anchorMin.y,0)&&Near(r.anchorMax.y,1))
            {
                foreach(float inset in new[]{.03f,.025f,.04f})if(Near(r.anchorMin.x,inset)&&Near(r.anchorMax.x,1-inset))return inset;
                foreach(var pair in new[]{new Vector2(.22222222f,1),new Vector2(.64f,.98f),new Vector2(.455f,.971f),new Vector2(.3f,.98f),new Vector2(.47f,.95f),new Vector2(.25f,.9f),new Vector2(0,1)})if(Near(r.anchorMin.x,pair.x)&&Near(r.anchorMax.x,pair.y))return 0;
            }
            if(r.anchorMin==Vector2.zero&&r.anchorMax==Vector2.one&&r.sizeDelta==new Vector2(-40,0)&&Near(r.anchoredPosition.x,0)&&Mathf.Abs(r.anchoredPosition.y-5.49f)<.003f)return 0;
            if(Near(r.anchorMin.x,.06f)&&Near(r.anchorMin.y,.07f)&&Near(r.anchorMax.x,.94f)&&Near(r.anchorMax.y,.54f)&&r.sizeDelta.sqrMagnitude<1e-10f&&r.anchoredPosition.sqrMagnitude<1e-10f)return 0;
            throw new InvalidDataException("Unknown saved caption geometry: "+label.name);
        }
        static int[] Address(Transform root,Transform child) { var values=new Stack<int>();for(var node=child;node!=root;node=node.parent){if(!node)throw new InvalidDataException("Outside caption owner.");values.Push(node.GetSiblingIndex());}return values.ToArray(); }
        static Transform At(Transform root,int[] address) { foreach(int index in address)root=root.GetChild(index);return root; }
        static string Id(Object value) { if(!value)return "null";if(!UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id))throw new InvalidDataException("Missing persistent identity.");return guid+":"+id; }
        static string MapInk(BindingMap map) { var entries=new SerializedObject(map).FindProperty("entries");var values=new List<string>();for(int i=0;i<entries.arraySize;i++){var e=entries.GetArrayElementAtIndex(i);values.Add(e.FindPropertyRelative("key").stringValue+"="+Id(e.FindPropertyRelative("component").objectReferenceValue));}return string.Join("|",values); }
        static string Ink(GameText text) => string.Join("|",Id(text),Id(text.font),Id(text.fontSharedMaterial),text.text,text.fontSize,text.fontStyle,text.alignment,text.color,text.enableAutoSizing,text.margin,text.characterSpacing,text.wordSpacing,text.lineSpacing);
        static Dictionary<string,int> Records(byte[] bytes) => Regex.Matches(System.Text.Encoding.UTF8.GetString(bytes),@"(?m)^--- !u!(\d+) &(-?\d+)( stripped)?\s*$").Cast<Match>().Where(m=>!m.Groups[3].Success).ToDictionary(m=>m.Groups[2].Value,m=>int.Parse(m.Groups[1].Value));
        static string Hash(byte[] bytes) { using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant(); }
    }
}
