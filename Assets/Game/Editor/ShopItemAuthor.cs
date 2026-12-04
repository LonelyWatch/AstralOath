using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class ShopItemAuthor
    {
        const string Asset="Assets/Game/Modules/Shop/Res/Prefab/ShopItem.prefab",SourceGuid="aa4054cb523a73644aef65fdfa9d3155",Script="0e245656b2e545e1b48a755b70b54f94";
        static readonly string[] Components={"9217422721735357900"};
        static readonly Regex Header=new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        sealed class Plan{public string Id,Go,Target;public int Section;}
        sealed class Placement{public string Role,Instance,Alias,Guid,Root,OriginalGuid,OriginalRoot,BeforeHash;public Vector2[] Values;}
        static List<Placement> Placements()=>new List<Placement>{
            new Placement{Role="Buy",Instance="6150403358992003678",Alias="2810704520099195226",Guid="d59587d2d3247b74bad804f9a7296657",Root="8240249875054107396",OriginalGuid="700d90873afa51740a493645f5870b31",OriginalRoot="1591330926313182969",BeforeHash="719229c11adb9883e09d808af84b074e928534af3b901f6aa02bf9e13640a34c"},
            new Placement{Role="Directory",Instance="5153701706301987758",Alias="3243164051048822889",Guid="ebdcff888c94a5a45a3ba5b52ddb8755",Root="7676289769925551047",OriginalGuid="700d90873afa51740a493645f5870b31",OriginalRoot="1591330926313182969",BeforeHash="304e61387e9ddb02ed7668eac44102393e65b400957111f78774e9abfe65aa56"},
            new Placement{Role="Price",Instance="6150403358992003678",Alias="",Guid="d59587d2d3247b74bad804f9a7296657",Root="1205174677314560404",OriginalGuid="700d90873afa51740a493645f5870b31",OriginalRoot="8428230972827397225",BeforeHash="719229c11adb9883e09d808af84b074e928534af3b901f6aa02bf9e13640a34c"}};
        public static void Configure(BindingMap map)
        {
            if(!map||EditorUtility.IsPersistent(map)||!map.gameObject.scene.IsValid())throw new InvalidOperationException("Room author requires a nonpersistent window clone.");
            var root=(RectTransform)map.transform;var parent=root.parent;int sibling=root.GetSiblingIndex();var state=(root.anchorMin,root.anchorMax,root.pivot,root.anchoredPosition3D,root.sizeDelta,root.localScale,root.localRotation);GameObject reference=null;
            try
            {
                if(root.rect.width<=0||root.rect.height<=0){reference=new GameObject("ShopItemRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);if(root.gameObject.scene!=reference.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(reference,root.gameObject.scene);root.SetParent(reference.transform,false);}
                Part(map,ShopItemLayout.Section.Item);
            }
            finally{if(reference){root.SetParent(parent,false);root.SetSiblingIndex(sibling);root.anchorMin=state.Item1;root.anchorMax=state.Item2;root.pivot=state.Item3;root.anchoredPosition3D=state.Item4;root.sizeDelta=state.Item5;root.localScale=state.Item6;root.localRotation=state.Item7;Object.DestroyImmediate(reference);}}
        }
        static ShopItemLayout Part(BindingMap map,ShopItemLayout.Section section){var layout=map.GetComponent<ShopItemLayout>()??map.gameObject.AddComponent<ShopItemLayout>();layout.Configure(map,section);return layout;}
        static RectTransform Consumer(BindingMap map,string role)=>role=="Price"?map.Require<GameText>("price").rectTransform:(RectTransform)map.Require<GameButton>(role=="Buy"?"action":role=="Directory"?"directory":throw new InvalidOperationException("Unknown item consumer.")).transform;
        public static void Generate()
        {
            string path=AssetNamePaths.ResolveAsset(Asset);byte[] before=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");var docs=Documents(before,out _);
            if(docs.ContainsKey(Components[0])){var source=NameAssetDb.LoadAssetAtPath<GameObject>(Asset);var layouts=source.GetComponentsInChildren<ShopItemLayout>(true);var all=layouts.SelectMany(x=>x.OwnedRects()).ToArray();if(layouts.Length!=1||all.Length!=10||all.Distinct().Count()!=10||all.Any(r=>!Standard(r.anchorMin)||!Standard(r.anchorMax)))throw new InvalidOperationException("ShopItem10 migration incomplete.");return;}
            var edits=new Dictionary<string,Vector2[]>();var placements=Placements();var plans=new List<Plan>();var reference=new GameObject("ShopItemRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
            try
            {
                var root=(GameObject)NamePrefabs.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Asset),reference.transform);var map=root.GetComponent<BindingMap>();var originalPrice=map.Require<GameText>("price").rectTransform;if(originalPrice.anchoredPosition.x!=0||originalPrice.anchoredPosition.y!=0||originalPrice.sizeDelta.x!=0||originalPrice.sizeDelta.y!=0||originalPrice.anchorMin.y!=0||originalPrice.anchorMax.y!=1)throw new InvalidOperationException("Original effective shop price inherited fields changed.");Configure(map);var consumerRects=placements.ToDictionary(p=>p.Role,p=>Consumer(map,p.Role));
                foreach(var p in placements){ValidatePlacement(docs,p,true);var r=consumerRects[p.Role];var original=NamePrefabs.GetCorrespondingObjectFromOriginalSource(r);if(!original||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id)||guid!=p.OriginalGuid||id.ToString(CultureInfo.InvariantCulture)!=p.OriginalRoot)throw new InvalidOperationException("Room consumer source identity changed: "+p.Role);p.Values=Fields(r);}
                foreach(var section in new[]{ShopItemLayout.Section.Item})
                {
                    var binding=map;var layout=binding.GetComponent<ShopItemLayout>();foreach(var r in layout.OwnedRects())if(!consumerRects.Values.Contains(r))edits.Add(Id(r),Fields(r));plans.Add(new Plan{Id=Components[(int)section],Go=Id(binding.gameObject),Target=Id(binding),Section=(int)section});
                }
                var ids=edits.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();if(ids.Length!=7||Hash(Encoding.UTF8.GetBytes(string.Join("\n",ids)))!="d68183a9567c574bfb59393fc3225a2f68c71126d8510f61d94aa1c384efb022"||Hash(Encoding.UTF8.GetBytes(string.Concat(ids.Select(id=>docs[id]))))!="11be0c566e18adb59099933c9a153d027147ec54424c7dfcb983426a88cb110d")throw new InvalidOperationException("Original ShopItem7 identities/documents changed.");
            }
            finally{Object.DestroyImmediate(reference);}
            byte[] after=Merge(before,edits,placements,plans);string folder=Environment.GetEnvironmentVariable("ASTRAL_SHOP_ITEM_AUTHOR_QA");
            if(!string.IsNullOrWhiteSpace(folder))
            {
                folder=Path.GetFullPath(folder);string n=folder.Replace('\\','/');if(!n.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||n.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("Room diagnostics require an explicit D artifacts path.");folder=Path.Combine(folder,"Room"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);File.WriteAllBytes(Path.Combine(folder,"Original.prefab"),before);File.WriteAllBytes(Path.Combine(folder,"Original.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(folder,"Candidate.prefab"),after);
            }
            try{File.WriteAllBytes(path,after);NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);if(!after.SequenceEqual(File.ReadAllBytes(path))||!meta.SequenceEqual(File.ReadAllBytes(path+".meta")))throw new InvalidOperationException("Room import changed strict10 transaction bytes/meta.");}
            catch{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);try{NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);}finally{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);}throw;}
        }
        static Vector2[] Fields(RectTransform r)=>new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta};
        static string PlacementPattern(Placement p)=>@"(?m)(?<prefix>^    - target: \{fileID: "+p.Root+", guid: "+p.Guid+@", type: 3\}\r?\n      propertyPath: m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.(?<axis>[xy])\r?\n      value: )(?<value>[^\r\n]*)";
        static void ValidatePlacement(Dictionary<string,string> docs,Placement p,bool checkBefore)
        {
            var expected=Placements().SingleOrDefault(x=>x.Role==p.Role);if(expected==null||expected.Instance!=p.Instance||expected.Alias!=p.Alias||expected.Guid!=p.Guid||expected.Root!=p.Root||expected.OriginalGuid!=p.OriginalGuid||expected.OriginalRoot!=p.OriginalRoot||!docs.TryGetValue(p.Instance,out string d)||Header.Match(d).Groups[1].Value!="1001")throw new InvalidOperationException("Original item consumer identity changed.");
            if(p.Role!="Price"&&(!docs.TryGetValue(p.Alias,out string alias)||Header.Match(alias).Groups[1].Value!="224"||!alias.Contains("  m_PrefabInstance: {fileID: "+p.Instance+"}")||!alias.Contains("  m_CorrespondingSourceObject: {fileID: "+p.Root+", guid: "+p.Guid+", type: 3}")))throw new InvalidOperationException("Original item consumer alias changed.");
            var fields=p.Role=="Price"?new[]{"AnchorMin.x","AnchorMax.x","AnchorMax.y"}:new[]{"AnchorMin.x","AnchorMin.y","AnchorMax.x","AnchorMax.y","AnchoredPosition.x","AnchoredPosition.y","SizeDelta.x","SizeDelta.y"};var m=Regex.Matches(d,PlacementPattern(p)).Cast<Match>().ToArray();if(!m.Select(x=>x.Groups["field"].Value+"."+x.Groups["axis"].Value).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(fields.OrderBy(x=>x,StringComparer.Ordinal))||checkBefore&&Hash(Encoding.UTF8.GetBytes(d))!=expected.BeforeHash)throw new InvalidOperationException("Original item root/price field schema changed.");
        }
        static byte[] Merge(byte[] original,Dictionary<string,Vector2[]> edits,List<Placement> placements,List<Plan> plans)
        {
            var docs=Documents(original,out var order);if(edits.Count!=7||placements.Count!=3||placements.Select(p=>p.Role).Distinct().Count()!=3||plans.Count!=1||plans.Select(p=>p.Go).Distinct().Count()!=1||!plans.Select(p=>p.Id).SequenceEqual(Components)||plans.Any(p=>docs.ContainsKey(p.Id)))throw new InvalidOperationException("Room transaction scope changed.");
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            int Index(string key)=>key=="AnchorMin"?0:key=="AnchorMax"?1:key=="AnchoredPosition"?2:3;
            foreach(var edit in edits){if(!docs.TryGetValue(edit.Key,out string d)||Header.Match(d).Groups[1].Value!="224"||Regex.Matches(d,fields).Count!=4||edit.Value.Length!=4||!Standard(edit.Value[0])||!Standard(edit.Value[1]))throw new InvalidOperationException("Room own Rect schema changed.");docs[edit.Key]=Regex.Replace(d,fields,m=>{var v=edit.Value[Index(m.Groups["field"].Value)];return "  m_"+m.Groups["field"].Value+": {x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";});}
            foreach(var p in placements)ValidatePlacement(docs,p,true);
            foreach(var p in placements){if(p.Values==null||p.Values.Length!=4||!Standard(p.Values[0])||!Standard(p.Values[1])||p.Role=="Price"&&(p.Values[0].y!=0||p.Values[1].y!=1||p.Values[2].y!=0||p.Values[3].y!=0))throw new InvalidOperationException("Room consumer vector schema changed.");docs[p.Instance]=Regex.Replace(docs[p.Instance],PlacementPattern(p),m=>{var v=p.Values[Index(m.Groups["field"].Value)];return m.Groups["prefix"].Value+(m.Groups["axis"].Value=="x"?v.x:v.y).ToString("R",CultureInfo.InvariantCulture);});if(p.Role=="Price"){
                    string d=docs[p.Instance],nl=d.Contains("\r\n")?"\r\n":"\n";if(Regex.Matches(d,@"(?m)^    m_RemovedComponents:").Count!=1)throw new InvalidOperationException("Item instance trailer changed.");var additions=new StringBuilder();foreach(var field in new[]{"AnchoredPosition","SizeDelta"})additions.Append(string.Join(nl,new[]{"    - target: {fileID: "+p.Root+", guid: "+p.Guid+", type: 3}","      propertyPath: m_"+field+".x","      value: "+p.Values[Index(field)].x.ToString("R",CultureInfo.InvariantCulture),"      objectReference: {fileID: 0}",""}));docs[p.Instance]=Regex.Replace(d,@"(?m)^    m_RemovedComponents:",m=>additions+m.Value);
                }}
            var added=new StringBuilder();for(int i=0;i<plans.Count;i++)
            {
                var p=plans[i];if(p.Section!=i||!docs.TryGetValue(p.Target,out string binding)||!binding.Contains("  entries:")||Header.Match(binding).Groups[1].Value!="114"||!docs.TryGetValue(p.Go,out string owner)||Header.Match(owner).Groups[1].Value!="1"||Regex.Matches(owner,@"(?m)^  m_Layer:").Count!=1)throw new InvalidOperationException("Room component schema changed.");string nl=owner.Contains("\r\n")?"\r\n":"\n";docs[p.Go]=Regex.Replace(owner,@"(?m)^  m_Layer:","  - component: {fileID: "+p.Id+"}"+nl+"  m_Layer:");added.Append(string.Join(nl,new[]{"--- !u!114 &"+p.Id,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+p.Go+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+Script+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  bindings: {fileID: "+p.Target+"}","  section: "+p.Section,""}));
            }
            return new UTF8Encoding(false).GetBytes(string.Concat(order.Select(id=>docs[id]))+added);
        }
        static Dictionary<string,string> Documents(byte[] bytes,out string[] order)
        {
            var parts=Regex.Split(new UTF8Encoding(false,true).GetString(bytes),@"(?=^---)",RegexOptions.Multiline);if(!Regex.IsMatch(parts[0],@"\A(?:\uFEFF)?%YAML 1\.1\r?\n%TAG !u! tag:unity3d\.com,2011:\r?\n+\z"))throw new InvalidOperationException("Invalid original Room header.");var docs=new Dictionary<string,string>{{"Header",parts[0]}};var ids=new List<string>{"Header"};foreach(string part in parts.Skip(1)){var m=Header.Match(part);if(!m.Success||docs.ContainsKey(m.Groups[2].Value))throw new InvalidOperationException("Invalid/duplicate Room identity.");docs.Add(m.Groups[2].Value,part);ids.Add(m.Groups[2].Value);}order=ids.ToArray();return docs;
        }
        static string Id(Object value){var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(value);if(source)value=source;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=SourceGuid)throw new InvalidOperationException("Room author escaped own7 identity.");return id.ToString(CultureInfo.InvariantCulture);}
        static bool Standard(Vector2 v)=>(v.x==0||v.x==.5f||v.x==1)&&(v.y==0||v.y==.5f||v.y==1);
        static string Hash(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
