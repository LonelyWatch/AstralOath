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
    internal static class SummonDataAuthor
    {
        const string Page="Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab";
        sealed class Work
        {
            internal Dictionary<Object,string> Existing;
            internal readonly HashSet<RectTransform> Rects=new HashSet<RectTransform>();
            internal readonly HashSet<GameObject> Components=new HashSet<GameObject>();
            internal readonly HashSet<Object> Added=new HashSet<Object>();
            internal readonly HashSet<RectTransform> Structure=new HashSet<RectTransform>();
        }
        internal static void ConfigureNew(BindingMap map)=>Configure(map,new Work());
        static void Configure(BindingMap map,Work work)
        {
            var summary=(RectTransform)map.Require<GameObject>("resultCardTemplate").transform;
            Point(summary,new Vector2(507.830444f,150.12f),Vector2.zero,Vector2.one*.5f,work);
            foreach(var r in summary.GetComponentsInChildren<RectTransform>(true))if(r!=summary&&Own(r,work)&&!Canonical(r))Center(r,work);
            var wish=(RectTransform)map.Require<GameObject>("wishTemplate").transform;
            if(!wish.GetComponent<AuthoredHeightLayout>())
            {
                Point(wish,new Vector2(100,100),Vector2.zero,Vector2.one*.5f,work);work.Structure.Add(wish);
                var children=Enumerable.Range(0,wish.childCount).Select(wish.GetChild).Where(c=>!c.GetComponent<GameText>()).ToArray();
                var content=Node(wish,"NativeImages",work);Point(content,new Vector2(100,100),Vector2.zero,Vector2.one*.5f,work);
                foreach(var child in children){work.Rects.Add((RectTransform)child);work.Structure.Add((RectTransform)child);child.SetParent(content,false);}
                content.SetAsFirstSibling();
                foreach(var r in content.GetComponentsInChildren<RectTransform>(true))if(r!=content&&Own(r,work)&&!Canonical(r))Center(r,work);
                var layout=Add<AuthoredHeightLayout>(wish,work);var serialized=new SerializedObject(layout);
                serialized.FindProperty("content").objectReferenceValue=content;serialized.FindProperty("authoredHeight").floatValue=100;serialized.ApplyModifiedPropertiesWithoutUndo();layout.SetLayoutHorizontal();
            }
            var table=(RectTransform)map.Require<GameObject>("infoRates").transform;Center(table,work);
            foreach(string kind in new[]{"Hero","Artifact"})
            {
                var column=(RectTransform)map.Require<GameText>("info"+kind+"Total").transform.parent;
                if(!Canonical(column))
                {
                    float width=column.rect.width;float x=column.anchoredPosition.x+(column.anchorMin.x+(column.anchorMax.x-column.anchorMin.x)*column.pivot.x-.5f)*((RectTransform)column.parent).rect.width;
                    work.Rects.Add(column);column.anchorMin=new Vector2(.5f,1);column.anchorMax=column.anchorMin;column.sizeDelta=new Vector2(width,column.sizeDelta.y);column.anchoredPosition=new Vector2(x,column.anchoredPosition.y);
                }
                foreach(var r in column.GetComponentsInChildren<RectTransform>(true))if(r!=column&&Own(r,work)&&!Canonical(r)&&r.rect.height>0)Center(r,work);
            }
            foreach(string key in new[]{"wishSelectedItems","wishSelectedHeroes","wishSelectedArtifacts"})Center(map.Require<RectTransform>(key),work);
            Center((RectTransform)map.Require<RectTransform>("wishItems").GetComponentInParent<ScrollRect>(true).transform,work);
            var rate=map.Require<GameObject>("infoRowTemplate").GetComponent<BindingMap>();
            if(!rate.transform.Find("NameLayout"))
            {
                foreach(var field in new[]{("name","NameLayout"),("detail","RateLayout"),("divider","DividerLayout")})
                {
                    var target=Rect(rate.Require<Object>(field.Item1));float left=target.anchorMin.x,right=target.anchorMax.x;
                    var wrapper=Node((RectTransform)rate.transform,field.Item2,work);Fill(wrapper);Horizontal(wrapper,work);
                    Spacer(wrapper,"LeftGap",left,work);Reparent(target,wrapper,work);Element(target,right-left,work);TopLeft(target,work);Spacer(wrapper,"RightGap",1-right,work);
                }
                work.Structure.Add((RectTransform)rate.transform);
            }
            var row=map.Require<GameObject>("rowTemplate").GetComponent<BindingMap>();var rowRoot=(RectTransform)row.transform;
            if(!rowRoot.GetComponent<HorizontalLayoutGroup>())
            {
                work.Rects.Add(rowRoot);work.Structure.Add(rowRoot);rowRoot.anchorMin=new Vector2(0,1);rowRoot.anchorMax=Vector2.one;rowRoot.sizeDelta=new Vector2(0,78);rowRoot.anchoredPosition=Vector2.zero;
                var name=row.Require<GameText>("name").rectTransform;var detail=row.Require<GameText>("detail").rectTransform;var icon=Rect(row.Require<Image>("icon"));
                while(icon.parent!=rowRoot){icon=icon.parent as RectTransform;if(!icon)throw new InvalidDataException("Storage icon has no owned row container.");}
                if(!Own(icon,work))throw new InvalidDataException("Storage layout must own its outer icon container.");
                float nameY=name.anchorMin.y+(name.anchorMax.y-name.anchorMin.y)*name.pivot.y, nameH=name.anchorMax.y-name.anchorMin.y;
                float detailY=detail.anchorMin.y+(detail.anchorMax.y-detail.anchorMin.y)*detail.pivot.y, detailH=detail.anchorMax.y-detail.anchorMin.y;
                Horizontal(rowRoot,work);var left=Spacer(rowRoot,"LeftGap",.034f,work);var text=Node(rowRoot,"TextColumn",work);Element(text,.55f,work);TopLeft(text,work);
                Reparent(name,text,work);StretchText(name,nameY,nameH,work);Reparent(detail,text,work);StretchText(detail,detailY,detailH,work);
                var gap=Spacer(rowRoot,"ImageGap",.03f,work);Element(icon,.381f,work);TopLeft(icon,work);var right=Spacer(rowRoot,"RightGap",.005f,work);
                left.SetSiblingIndex(0);text.SetSiblingIndex(1);gap.SetSiblingIndex(2);icon.SetSiblingIndex(3);right.SetSiblingIndex(4);
            }
            var caption=map.Require<RectTransform>("confirmCurrencyCaption");Center(caption,work);
            var grade=map.Require<RectTransform>("revealGrade");
            if(!Canonical(grade))
            {
                var parent=(RectTransform)grade.parent;float height=grade.rect.height;
                float y=grade.anchoredPosition.y+(grade.anchorMin.y+(grade.anchorMax.y-grade.anchorMin.y)*grade.pivot.y-.5f)*parent.rect.height;
                work.Rects.Add(grade);grade.anchorMin=new Vector2(0,.5f);grade.anchorMax=grade.anchorMin;grade.sizeDelta=new Vector2(grade.sizeDelta.x,height);grade.anchoredPosition=new Vector2(grade.anchoredPosition.x,y);
            }
        }
        static bool Own(Object value,Work work)
        {if(work.Existing!=null)return work.Existing.ContainsKey(value)||work.Added.Contains(value);var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);return !original||AssetDatabase.GetAssetPath(original)==Page;}
        static RectTransform Rect(Object value)=>(RectTransform)(value is GameObject go?go.transform:((Component)value).transform);
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static void Center(RectTransform r,Work w)
        {
            if(Canonical(r))return;var p=(RectTransform)r.parent;if(p.rect.width<=0||p.rect.height<=0)throw new InvalidDataException("Data region requires a positive declared native parent.");
            var reference=r.anchorMin+Vector2.Scale(r.anchorMax-r.anchorMin,r.pivot);var size=r.rect.size;var point=r.anchoredPosition+Vector2.Scale(reference-Vector2.one*.5f,p.rect.size);Point(r,size,point,Vector2.one*.5f,w);
        }
        static void Point(RectTransform r,Vector2 size,Vector2 point,Vector2 anchor,Work w)
        {if(r.anchorMin.x==anchor.x&&r.anchorMin.y==anchor.y&&r.anchorMax.x==anchor.x&&r.anchorMax.y==anchor.y&&r.sizeDelta.x==size.x&&r.sizeDelta.y==size.y&&r.anchoredPosition.x==point.x&&r.anchoredPosition.y==point.y)return;
            w.Rects.Add(r);r.anchorMin=r.anchorMax=anchor;r.sizeDelta=size;r.anchoredPosition=point;}
        static void Fill(RectTransform r){r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.sizeDelta=Vector2.zero;r.anchoredPosition=Vector2.zero;}
        static void TopLeft(RectTransform r,Work w)=>Point(r,Vector2.zero,Vector2.zero,Vector2.up,w);
        static void StretchText(RectTransform r,float y,float height,Work w){w.Rects.Add(r);r.anchorMin=new Vector2(0,.5f);r.anchorMax=new Vector2(1,.5f);r.sizeDelta=new Vector2(0,height*78);r.anchoredPosition=new Vector2(0,(y-.5f)*78);}
        static RectTransform Node(RectTransform parent,string name,Work w){var go=new GameObject(name,typeof(RectTransform));var r=(RectTransform)go.transform;r.SetParent(parent,false);w.Added.Add(go);w.Added.Add(r);return r;}
        static T Add<T>(RectTransform r,Work w)where T:Component{if(r.GetComponent<T>())throw new InvalidDataException("Unexpected existing data layout.");var c=r.gameObject.AddComponent<T>();w.Added.Add(c);w.Components.Add(r.gameObject);return c;}
        static void Horizontal(RectTransform r,Work w){var group=Add<HorizontalLayoutGroup>(r,w);group.childAlignment=TextAnchor.UpperLeft;group.childControlWidth=group.childControlHeight=true;group.childForceExpandWidth=false;group.childForceExpandHeight=true;group.spacing=0;}
        static void Element(RectTransform r,float weight,Work w){var e=Add<LayoutElement>(r,w);e.minWidth=e.minHeight=e.preferredWidth=e.preferredHeight=0;e.flexibleWidth=weight;e.flexibleHeight=1;e.layoutPriority=1;}
        static RectTransform Spacer(RectTransform r,string name,float weight,Work w){var s=Node(r,name,w);Element(s,weight,w);TopLeft(s,w);return s;}
        static void Reparent(RectTransform r,RectTransform parent,Work w){w.Rects.Add(r);w.Structure.Add(r);r.SetParent(parent,false);}

        sealed class Doc{internal string Id,Kind,Raw;}
        static List<Doc> Docs(byte[] data)=>Regex.Matches(Encoding.UTF8.GetString(data),@"(?ms)^--- !u!(\d+) &(-?\d+)[^\n]*\n.*?(?=^--- !u!|\z)").Cast<Match>().Select(m=>new Doc{Kind=m.Groups[1].Value,Id=m.Groups[2].Value,Raw=m.Value}).ToList();
        static string Field(string old,string candidate,string field)
        {
            string pattern=field=="m_Children"?@"(?ms)^  m_Children:.*?(?=^  m_Father:)":field=="m_Component"?@"(?ms)^  m_Component:.*?(?=^  m_Layer:)":@"(?m)^  "+field+@": [^\r\n]*(?:\r?\n|$)";
            var a=Regex.Matches(old,pattern);var b=Regex.Matches(candidate,pattern);if(a.Count!=1||b.Count!=1)throw new InvalidDataException("Data field not unique: "+field);return old.Remove(a[0].Index,a[0].Length).Insert(a[0].Index,b[0].Value);
        }
        static string Local(Object value,Work work)
        {if(work.Existing==null||!work.Existing.TryGetValue(value,out string id))throw new InvalidDataException("No original concrete identity snapshot for "+value.GetType().Name+"/"+value.name);return id;}
        static Dictionary<Object,string> Snapshot(GameObject source,GameObject preview,List<Doc> old)
        {
            var docs=old.ToDictionary(d=>d.Id);var result=new Dictionary<Object,string>();string pageGuid=AssetDatabase.AssetPathToGUID(Page);
            void Capture(Object saved,Object live,string kind)
            {
                if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(saved,out string guid,out long local)||guid!=pageGuid)return;
                string id=local.ToString(CultureInfo.InvariantCulture);if(!docs.TryGetValue(id,out var doc)||doc.Kind!=kind||doc.Raw.Split('\n')[0].Contains("stripped")||
                    !doc.Raw.Contains("m_CorrespondingSourceObject: {fileID: 0}")||!doc.Raw.Contains("m_PrefabInstance: {fileID: 0}"))return;
                result.Add(live,id);
            }
            void Walk(Transform saved,Transform live)
            {
                if(saved.name!=live.name||saved.childCount!=live.childCount||saved.GetType()!=live.GetType()||
                    !saved.GetComponents<Component>().Select(c=>c?c.GetType():null).SequenceEqual(live.GetComponents<Component>().Select(c=>c?c.GetType():null)))
                    throw new InvalidDataException("Persistent/preview full-address hierarchy differs: "+saved.name);
                Capture(saved.gameObject,live.gameObject,"1");Capture(saved,live,"224");
                var a=saved.GetComponent<BindingMap>();var b=live.GetComponent<BindingMap>();
                if(a)
                {
                    var sa=new SerializedObject(a).FindProperty("entries");var sb=new SerializedObject(b).FindProperty("entries");
                    if(sa.arraySize!=sb.arraySize)throw new InvalidDataException("Preview BindingMap length changed.");
                    for(int i=0;i<sa.arraySize;i++)
                    {
                        var x=sa.GetArrayElementAtIndex(i);var y=sb.GetArrayElementAtIndex(i);var sx=x.FindPropertyRelative("component").objectReferenceValue;var sy=y.FindPropertyRelative("component").objectReferenceValue;
                        if(x.FindPropertyRelative("key").stringValue!=y.FindPropertyRelative("key").stringValue||!sx||!sy||sx.GetType()!=sy.GetType())throw new InvalidDataException("Preview BindingMap type/key changed.");
                        if(sx is Component||sx is GameObject)
                        {var tx=sx is GameObject gx?gx.transform:((Component)sx).transform;var ty=sy is GameObject gy?gy.transform:((Component)sy).transform;
                            if(!Address(source.transform,tx).SequenceEqual(Address(preview.transform,ty)))throw new InvalidDataException("Preview BindingMap full address changed.");}
                        else if(sx!=sy)throw new InvalidDataException("Preview BindingMap asset reference changed.");
                    }
                }
                for(int i=0;i<saved.childCount;i++)Walk(saved.GetChild(i),live.GetChild(i));
            }
            Walk(source.transform,preview.transform);return result;
        }
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent)a.Push(node.GetSiblingIndex());return a.ToArray();}
        static Transform At(Transform root,int[] address){foreach(int i in address)root=root.GetChild(i);return root;}
        [MenuItem("Tools/UI/迁移召唤模板与动态文字锚点")]
        public static void GenerateSummonData()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_DATA_GENERATE");
            if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use new empty absolute ASTRAL_SUMMON_DATA_GENERATE.");
            byte[] before=File.ReadAllBytes(Page),meta=File.ReadAllBytes(Page+".meta");var old=Docs(before);var ids=old.Select(d=>d.Id).ToHashSet();var root=PrefabUtility.LoadPrefabContents(Page);var work=new Work();
            var rectIds=new HashSet<string>();var structuralIds=new HashSet<string>();var componentIds=new HashSet<string>();var addedIds=new HashSet<string>();byte[] unity;
            Directory.CreateDirectory(output);File.WriteAllBytes(Path.Combine(output,"BeforeSummon.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeSummon.prefab.meta"),meta);
            bool wrote=false;
            try
            {
                work.Existing=Snapshot(AssetDatabase.LoadAssetAtPath<GameObject>(Page),root,old);
                Configure(root.GetComponent<BindingMap>(),work);
                foreach(var r in work.Rects)if(!work.Added.Contains(r))rectIds.Add(Local(r,work));foreach(var r in work.Structure)if(!work.Added.Contains(r))structuralIds.Add(Local(r,work));
                foreach(var go in work.Components)if(!work.Added.Contains(go))componentIds.Add(Local(go,work));
                var newObjects=work.Added.Select(o=>(Address(root.transform,o is GameObject go?go.transform:((Component)o).transform),o.GetType(),o is GameObject)).ToArray();
                if(rectIds.Count==0&&newObjects.Length==0){File.WriteAllText(Path.Combine(output,"Applied.json"),"{\"status\":\"AlreadyCanonicalNoWrite\"}");return;}
                if(!File.ReadAllBytes(Page).SequenceEqual(before)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new IOException("Data source changed during preflight.");
                wrote=true;PrefabUtility.SaveAsPrefabAsset(root,Page);unity=File.ReadAllBytes(Page);File.WriteAllBytes(Path.Combine(output,"RawUnity.prefab"),unity);
                var saved=AssetDatabase.LoadAssetAtPath<GameObject>(Page);
                foreach(var entry in newObjects)
                {
                    var node=At(saved.transform,entry.Item1);Object value=entry.Item3?node.gameObject:node.GetComponent(entry.Item2);
                    if(!value||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Page)||ids.Contains(id.ToString()))throw new InvalidDataException("New data layout identity is invalid.");addedIds.Add(id.ToString());
                }
                var afterDocs=Docs(unity).ToDictionary(d=>d.Id);var final=new StringBuilder();var text=Encoding.UTF8.GetString(before);final.Append(text,0,text.IndexOf("--- !u!",StringComparison.Ordinal));
                foreach(var doc in old)
                {
                    string raw=doc.Raw;if(!afterDocs.TryGetValue(doc.Id,out var candidate)&&!doc.Raw.Split('\n')[0].Contains("stripped"))throw new InvalidDataException("Original concrete ID replaced: "+doc.Id);
                    if(rectIds.Contains(doc.Id))
                    {
                        if(doc.Kind!="224"||candidate==null)throw new InvalidDataException("Data geometry ID is not own Rect.");foreach(string f in new[]{"m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta"})raw=Field(raw,candidate.Raw,f);
                    }
                    if(structuralIds.Contains(doc.Id)){if(candidate==null||doc.Kind!="224")throw new InvalidDataException("Data structural Rect missing.");raw=Field(Field(raw,candidate.Raw,"m_Father"),candidate.Raw,"m_Children");}
                    if(componentIds.Contains(doc.Id))
                    {
                        if(candidate==null||doc.Kind!="1")throw new InvalidDataException("Data GameObject missing.");
                        string[] Refs(string s)=>Regex.Matches(s,@"(?m)^  - component: \{fileID: (-?\d+)\}").Cast<Match>().Select(m=>m.Groups[1].Value).ToArray();
                        var oldRefs=Refs(raw);var newRefs=Refs(candidate.Raw);
                        if(!newRefs.Where(id=>!addedIds.Contains(id)).SequenceEqual(oldRefs)||newRefs.Except(oldRefs).Any(id=>!addedIds.Contains(id)))throw new InvalidDataException("An original component identity/order changed.");
                        raw=Field(raw,candidate.Raw,"m_Component");
                    }
                    final.Append(raw);
                }
                foreach(var doc in Docs(unity).Where(d=>addedIds.Contains(d.Id)))final.Append(doc.Raw);
                byte[] merged=Encoding.UTF8.GetBytes(final.ToString());
                if(addedIds.Count!=Docs(merged).Count(d=>!ids.Contains(d.Id)))throw new InvalidDataException("New data records outside explicit added-object closure.");
                if(!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new InvalidDataException("Data save changed original meta.");
                File.WriteAllBytes(Page,merged);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);
                if(!File.ReadAllBytes(Page).SequenceEqual(merged)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new InvalidDataException("Data import exceeded raw merge boundary.");
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]="DataTemplatesAndWritersGenerated",["beforeSHA"]=Hash(before),["sha256"]=Hash(merged),["metaSHA"]=Hash(meta),
                    ["rectIds"]=new JArray(rectIds),["structuralIds"]=new JArray(structuralIds),["componentIds"]=new JArray(componentIds),["newIds"]=new JArray(addedIds),
                    ["boundary"]="Original concrete IDs preserved. Old docs original raw except declared four vectors, declared Rect father/children, declared GO component list. Only explicit new UI layout objects/components appended. Map/fonts/styles/other bytes exact."}.ToString());
            }
            catch{if(wrote){File.WriteAllBytes(Page,before);File.WriteAllBytes(Page+".meta",meta);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);}throw;}
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }
        static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    }
}
