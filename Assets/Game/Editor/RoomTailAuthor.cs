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
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class RoomTailAuthor
    {
        const string Asset="Assets/Game/Modules/Arena/Res/Prefab/ArenaRoom.prefab",SourceGuid="45f8a0dc03e3c5547b870dcf1ed8258d",Script="be6eb89356e248dfa1357e088558a636";
        static readonly string[] Components={"9217422721735357870","9217422721735357871"};
        static readonly Regex Header=new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        sealed class Plan{public string Id,Go,Target;public int Section;}
        sealed class Placement{public string Role,Instance,Alias,Guid,Root,BeforeHash;public Vector2[] Values;}
        static List<Placement> Placements()=>new List<Placement>{
            new Placement{Role="Host",Instance="1314205346015447443",Alias="7442676239789072749",Guid="71327706d39b11d429430a2fbaec4aba",Root="8463755015317989630",BeforeHash="188cc6ef36c7bfc52631ad8254b5669a06daac6413a36994b2c7a17775401caa"},
            new Placement{Role="Guest",Instance="3073726504731760546",Alias="6907780411582644060",Guid="71327706d39b11d429430a2fbaec4aba",Root="8463755015317989630",BeforeHash="c2f6b648f0e02b28048dd8549888fa6353938e42ac3ddfb4ff7de2b47b15ad3f"},
            new Placement{Role="Member",Instance="3983710593660597810",Alias="4773173465910615756",Guid="71327706d39b11d429430a2fbaec4aba",Root="8463755015317989630",BeforeHash="88e603ca4b5f1d649217bed41003c4e3bf41d9e5c35de91d290c99bec98609ff"},
            new Placement{Role="Start",Instance="7004880539323887603",Alias="8584950193979390218",Guid="700d90873afa51740a493645f5870b31",Root="1591330926313182969",BeforeHash="72ae461ac0b1397d07c909ec42c9b9a9079064784b0fe15a43c881d7904bbf27"}};
        public static void Configure(BindingMap map)
        {
            if(!map||EditorUtility.IsPersistent(map)||!map.gameObject.scene.IsValid())throw new InvalidOperationException("Room author requires a nonpersistent window clone.");
            var root=(RectTransform)map.transform;var parent=root.parent;int sibling=root.GetSiblingIndex();var state=(root.anchorMin,root.anchorMax,root.pivot,root.anchoredPosition3D,root.sizeDelta,root.localScale,root.localRotation);GameObject reference=null;
            try
            {
                if(root.rect.width<=0||root.rect.height<=0){reference=new GameObject("RoomTailRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);if(root.gameObject.scene!=reference.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(reference,root.gameObject.scene);root.SetParent(reference.transform,false);}
                Part(map.Require<GameObject>("memberRow").GetComponent<BindingMap>(),RoomLayout.Section.Member);Part(map,RoomLayout.Section.Page);
            }
            finally{if(reference){root.SetParent(parent,false);root.SetSiblingIndex(sibling);root.anchorMin=state.Item1;root.anchorMax=state.Item2;root.pivot=state.Item3;root.anchoredPosition3D=state.Item4;root.sizeDelta=state.Item5;root.localScale=state.Item6;root.localRotation=state.Item7;Object.DestroyImmediate(reference);}}
        }
        static RoomLayout Part(BindingMap map,RoomLayout.Section section){var layout=map.GetComponent<RoomLayout>()??map.gameObject.AddComponent<RoomLayout>();layout.Configure(map,section);return layout;}
        static RectTransform Consumer(BindingMap map,string role)=>role=="Start"?(RectTransform)map.Require<GameButton>("start").transform:role=="Member"?(RectTransform)map.Require<GameObject>("memberRow").GetComponent<BindingMap>().Require<BindingMap>("avatar").transform:(RectTransform)map.Require<BindingMap>(role=="Host"?"host":"guest").transform;
        public static void Generate()
        {
            string path=AssetNamePaths.ResolveAsset(Asset);byte[] before=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");var docs=Documents(before,out _);
            if(docs.ContainsKey(Components[0])){var source=NameAssetDb.LoadAssetAtPath<GameObject>(Asset);var layouts=source.GetComponentsInChildren<RoomLayout>(true);var all=layouts.SelectMany(x=>x.OwnedRects()).ToArray();if(layouts.Length!=2||all.Length!=59||all.Distinct().Count()!=59||all.Any(r=>!Standard(r.anchorMin)||!Standard(r.anchorMax)))throw new InvalidOperationException("Room59 migration incomplete.");return;}
            var edits=new Dictionary<string,Vector2[]>();var placements=Placements();var plans=new List<Plan>();var reference=new GameObject("RoomTailRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
            try
            {
                var root=(GameObject)NamePrefabs.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Asset),reference.transform);var map=root.GetComponent<BindingMap>();Configure(map);var consumerRects=placements.ToDictionary(p=>p.Role,p=>Consumer(map,p.Role));
                foreach(var p in placements){ValidatePlacement(docs,p,true);var r=consumerRects[p.Role];var original=NamePrefabs.GetCorrespondingObjectFromOriginalSource(r);if(!original||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id)||guid!=p.Guid||id.ToString(CultureInfo.InvariantCulture)!=p.Root)throw new InvalidOperationException("Room consumer source identity changed: "+p.Role);p.Values=Fields(r);}
                foreach(var section in new[]{RoomLayout.Section.Page,RoomLayout.Section.Member})
                {
                    var binding=section==RoomLayout.Section.Page?map:map.Require<GameObject>("memberRow").GetComponent<BindingMap>();var layout=binding.GetComponent<RoomLayout>();foreach(var r in layout.OwnedRects())if(!consumerRects.Values.Contains(r))edits.Add(Id(r),Fields(r));plans.Add(new Plan{Id=Components[(int)section],Go=Id(binding.gameObject),Target=Id(binding),Section=(int)section});
                }
                var ids=edits.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();if(ids.Length!=55||Hash(Encoding.UTF8.GetBytes(string.Join("\n",ids)))!="aa326d7d58e2302de09fe02322836e55cab84e1a9544982816f45e9a963462aa"||Hash(Encoding.UTF8.GetBytes(string.Concat(ids.Select(id=>docs[id]))))!="7134b9553d7d357fd820c1f6661096fb12dcf4c1f08220bceb18f9c44f430426")throw new InvalidOperationException("Original Room55 identities/documents changed.");
            }
            finally{Object.DestroyImmediate(reference);}
            byte[] after=Merge(before,edits,placements,plans);string folder=Environment.GetEnvironmentVariable("ASTRAL_ROOM_TAIL_AUTHOR_QA");
            if(!string.IsNullOrWhiteSpace(folder))
            {
                folder=Path.GetFullPath(folder);string n=folder.Replace('\\','/');if(!n.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||n.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("Room diagnostics require an explicit D artifacts path.");folder=Path.Combine(folder,"Room"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);File.WriteAllBytes(Path.Combine(folder,"Original.prefab"),before);File.WriteAllBytes(Path.Combine(folder,"Original.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(folder,"Candidate.prefab"),after);
            }
            try{File.WriteAllBytes(path,after);NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);if(!after.SequenceEqual(File.ReadAllBytes(path))||!meta.SequenceEqual(File.ReadAllBytes(path+".meta")))throw new InvalidOperationException("Room import changed strict59 transaction bytes/meta.");}
            catch{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);try{NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);}finally{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);}throw;}
        }
        static Vector2[] Fields(RectTransform r)=>new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta};
        static string PlacementPattern(Placement p)=>@"(?m)(?<prefix>^    - target: \{fileID: "+p.Root+", guid: "+p.Guid+@", type: 3\}\r?\n      propertyPath: m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.(?<axis>[xy])\r?\n      value: )(?<value>[^\r\n]*)";
        static void ValidatePlacement(Dictionary<string,string> docs,Placement p,bool checkBefore)
        {
            var expected=Placements().SingleOrDefault(x=>x.Role==p.Role);if(expected==null||expected.Instance!=p.Instance||expected.Alias!=p.Alias||expected.Guid!=p.Guid||expected.Root!=p.Root||!docs.TryGetValue(p.Instance,out string d)||Header.Match(d).Groups[1].Value!="1001"||!docs.TryGetValue(p.Alias,out string alias)||Header.Match(alias).Groups[1].Value!="224"||!alias.Contains("  m_PrefabInstance: {fileID: "+p.Instance+"}")||!alias.Contains("  m_CorrespondingSourceObject: {fileID: "+p.Root+", guid: "+p.Guid+", type: 3}"))throw new InvalidOperationException("Room exact consumer/strippedalias changed.");
            var m=Regex.Matches(d,PlacementPattern(p)).Cast<Match>().ToArray();if(m.Length!=8||m.Select(x=>x.Groups["field"].Value+"."+x.Groups["axis"].Value).Distinct().Count()!=8||checkBefore&&Hash(Encoding.UTF8.GetBytes(d))!=expected.BeforeHash)throw new InvalidOperationException("Room consumer root8 existing layout fields changed.");
        }
        static byte[] Merge(byte[] original,Dictionary<string,Vector2[]> edits,List<Placement> placements,List<Plan> plans)
        {
            var docs=Documents(original,out var order);if(edits.Count!=55||placements.Count!=4||placements.Select(p=>p.Role).Distinct().Count()!=4||plans.Count!=2||plans.Select(p=>p.Go).Distinct().Count()!=2||!plans.Select(p=>p.Id).SequenceEqual(Components)||plans.Any(p=>docs.ContainsKey(p.Id)))throw new InvalidOperationException("Room transaction scope changed.");
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            int Index(string key)=>key=="AnchorMin"?0:key=="AnchorMax"?1:key=="AnchoredPosition"?2:3;
            foreach(var edit in edits){if(!docs.TryGetValue(edit.Key,out string d)||Header.Match(d).Groups[1].Value!="224"||Regex.Matches(d,fields).Count!=4||edit.Value.Length!=4||!Standard(edit.Value[0])||!Standard(edit.Value[1]))throw new InvalidOperationException("Room own Rect schema changed.");docs[edit.Key]=Regex.Replace(d,fields,m=>{var v=edit.Value[Index(m.Groups["field"].Value)];return "  m_"+m.Groups["field"].Value+": {x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";});}
            foreach(var p in placements){ValidatePlacement(docs,p,true);if(p.Values==null||p.Values.Length!=4||!Standard(p.Values[0])||!Standard(p.Values[1]))throw new InvalidOperationException("Room consumer vector schema changed.");docs[p.Instance]=Regex.Replace(docs[p.Instance],PlacementPattern(p),m=>{var v=p.Values[Index(m.Groups["field"].Value)];return m.Groups["prefix"].Value+(m.Groups["axis"].Value=="x"?v.x:v.y).ToString("R",CultureInfo.InvariantCulture);});}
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
        static string Id(Object value){var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(value);if(source)value=source;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=SourceGuid)throw new InvalidOperationException("Room author escaped own55 identity.");return id.ToString(CultureInfo.InvariantCulture);}
        static bool Standard(Vector2 v)=>(v.x==0||v.x==.5f||v.x==1)&&(v.y==0||v.y==.5f||v.y==1);
        static string Hash(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
