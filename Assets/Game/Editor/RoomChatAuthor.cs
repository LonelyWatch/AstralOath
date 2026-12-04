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
    public static class RoomChatAuthor
    {
        const string Asset="Assets/Game/Modules/Arena/Res/Prefab/ArenaRoom.prefab",SourceGuid="45f8a0dc03e3c5547b870dcf1ed8258d",Script="3359b3e0d09a4f1cb4b9ad9b07da9869";
        static readonly string[] Components={"9217422721735357880","9217422721735357881","9217422721735357882"};
        static readonly Regex Header=new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        sealed class Plan{public string Id,Go,Target;public int Section;}
        sealed class Placement{public string Role,Instance,Alias,Guid,Root,BeforeHash;public Vector2[] Values;}
        static List<Placement> Placements()=>new List<Placement>{
            new Placement{Role="Send",Instance="2591235003682324042",Alias="3882210124444952755",Guid="700d90873afa51740a493645f5870b31",Root="1591330926313182969",BeforeHash="e9fddfd61396e4d6a20124083b011ee4d87cd798770bf76e03c534f3c0b10f92"},
            new Placement{Role="Sender",Instance="7809521556024531110",Alias="1807546733772451928",Guid="71327706d39b11d429430a2fbaec4aba",Root="8463755015317989630",BeforeHash="ad431d281cb7f6b021a72a469c716f0b6e079420e804305508789c78f485b17a"}};
        public static void Configure(BindingMap map)
        {
            if(!map||EditorUtility.IsPersistent(map)||!map.gameObject.scene.IsValid())throw new InvalidOperationException("Room author requires a nonpersistent window clone.");
            var root=(RectTransform)map.transform;var parent=root.parent;int sibling=root.GetSiblingIndex();var state=(root.anchorMin,root.anchorMax,root.pivot,root.anchoredPosition3D,root.sizeDelta,root.localScale,root.localRotation);GameObject reference=null;
            try
            {
                if(root.rect.width<=0||root.rect.height<=0){reference=new GameObject("RoomChatRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);if(root.gameObject.scene!=reference.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(reference,root.gameObject.scene);root.SetParent(reference.transform,false);}
                Part(map.Require<GameObject>("chatRow").GetComponent<BindingMap>(),RoomChatLayout.Section.Chat);Part(map.Require<GameObject>("systemRow").GetComponent<BindingMap>(),RoomChatLayout.Section.System);Part(map,RoomChatLayout.Section.Page);
            }
            finally{if(reference){root.SetParent(parent,false);root.SetSiblingIndex(sibling);root.anchorMin=state.Item1;root.anchorMax=state.Item2;root.pivot=state.Item3;root.anchoredPosition3D=state.Item4;root.sizeDelta=state.Item5;root.localScale=state.Item6;root.localRotation=state.Item7;Object.DestroyImmediate(reference);}}
        }
        static RoomChatLayout Part(BindingMap map,RoomChatLayout.Section section){var layout=map.GetComponent<RoomChatLayout>()??map.gameObject.AddComponent<RoomChatLayout>();layout.Configure(map,section);return layout;}
        static RectTransform Consumer(BindingMap map,string role)=>role=="Send"?(RectTransform)map.Require<GameButton>("send").transform:role=="Sender"?(RectTransform)map.Require<GameObject>("chatRow").GetComponent<BindingMap>().Require<BindingMap>("avatar").transform:throw new InvalidOperationException("Unknown chat consumer.");
        public static void Generate()
        {
            string path=AssetNamePaths.ResolveAsset(Asset);byte[] before=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");var docs=Documents(before,out _);
            if(docs.ContainsKey(Components[0])){var source=NameAssetDb.LoadAssetAtPath<GameObject>(Asset);var layouts=source.GetComponentsInChildren<RoomChatLayout>(true);var all=layouts.SelectMany(x=>x.OwnedRects()).ToArray();if(layouts.Length!=3||all.Length!=32||all.Distinct().Count()!=32||all.Any(r=>!Standard(r.anchorMin)||!Standard(r.anchorMax)))throw new InvalidOperationException("Chat32 migration incomplete.");return;}
            var edits=new Dictionary<string,Vector2[]>();var placements=Placements();var plans=new List<Plan>();var reference=new GameObject("RoomChatRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
            try
            {
                var root=(GameObject)NamePrefabs.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Asset),reference.transform);var map=root.GetComponent<BindingMap>();Configure(map);var consumerRects=placements.ToDictionary(p=>p.Role,p=>Consumer(map,p.Role));
                foreach(var p in placements){ValidatePlacement(docs,p,true);var r=consumerRects[p.Role];var original=NamePrefabs.GetCorrespondingObjectFromOriginalSource(r);if(!original||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id)||guid!=p.Guid||id.ToString(CultureInfo.InvariantCulture)!=p.Root)throw new InvalidOperationException("Room consumer source identity changed: "+p.Role);p.Values=Fields(r);}
                foreach(var section in new[]{RoomChatLayout.Section.Page,RoomChatLayout.Section.Chat,RoomChatLayout.Section.System})
                {
                    var binding=section==RoomChatLayout.Section.Page?map:map.Require<GameObject>(section==RoomChatLayout.Section.Chat?"chatRow":"systemRow").GetComponent<BindingMap>();var layout=binding.GetComponent<RoomChatLayout>();foreach(var r in layout.OwnedRects())if(!consumerRects.Values.Contains(r))edits.Add(Id(r),Fields(r));plans.Add(new Plan{Id=Components[(int)section],Go=Id(binding.gameObject),Target=Id(binding),Section=(int)section});
                }
                var ids=edits.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();if(ids.Length!=30||Hash(Encoding.UTF8.GetBytes(string.Join("\n",ids)))!="c0c43137019f3c0d1e89262bb13c550c724b990254d8bbe4e07404b177e665e3"||Hash(Encoding.UTF8.GetBytes(string.Concat(ids.Select(id=>docs[id]))))!="488ce008fa147746114e6ba6880df2b488831096c6a95a8d465ff7b39f1b9bc2")throw new InvalidOperationException("Original Chat30 identities/documents changed.");
            }
            finally{Object.DestroyImmediate(reference);}
            byte[] after=Merge(before,edits,placements,plans);string folder=Environment.GetEnvironmentVariable("ASTRAL_CHAT_ANCHOR_AUTHOR_QA");
            if(!string.IsNullOrWhiteSpace(folder))
            {
                folder=Path.GetFullPath(folder);string n=folder.Replace('\\','/');if(!n.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||n.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("Room diagnostics require an explicit D artifacts path.");folder=Path.Combine(folder,"Room"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);File.WriteAllBytes(Path.Combine(folder,"Original.prefab"),before);File.WriteAllBytes(Path.Combine(folder,"Original.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(folder,"Candidate.prefab"),after);
            }
            try{File.WriteAllBytes(path,after);NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);if(!after.SequenceEqual(File.ReadAllBytes(path))||!meta.SequenceEqual(File.ReadAllBytes(path+".meta")))throw new InvalidOperationException("Room import changed strict32 transaction bytes/meta.");}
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
            var docs=Documents(original,out var order);if(edits.Count!=30||placements.Count!=2||placements.Select(p=>p.Role).Distinct().Count()!=2||plans.Count!=3||plans.Select(p=>p.Go).Distinct().Count()!=3||!plans.Select(p=>p.Id).SequenceEqual(Components)||plans.Any(p=>docs.ContainsKey(p.Id)))throw new InvalidOperationException("Room transaction scope changed.");
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            int Index(string key)=>key=="AnchorMin"?0:key=="AnchorMax"?1:key=="AnchoredPosition"?2:3;
            foreach(var edit in edits){if(!docs.TryGetValue(edit.Key,out string d)||Header.Match(d).Groups[1].Value!="224"||Regex.Matches(d,fields).Count!=4||edit.Value.Length!=4||!Standard(edit.Value[0])||!Standard(edit.Value[1]))throw new InvalidOperationException("Chat own Rect schema changed.");docs[edit.Key]=Regex.Replace(d,fields,m=>{var v=edit.Value[Index(m.Groups["field"].Value)];return "  m_"+m.Groups["field"].Value+": {x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";});}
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
        static string Id(Object value){var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(value);if(source)value=source;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=SourceGuid)throw new InvalidOperationException("Room author escaped own30 identity.");return id.ToString(CultureInfo.InvariantCulture);}
        static bool Standard(Vector2 v)=>(v.x==0||v.x==.5f||v.x==1)&&(v.y==0||v.y==.5f||v.y==1);
        static string Hash(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
