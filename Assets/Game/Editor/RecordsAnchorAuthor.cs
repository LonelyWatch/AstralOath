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
    public static class RecordsAnchorAuthor
    {
        const string Asset="Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab",SourceGuid="fdc2c4f2bbbfc154b874d49cec45e164",Script="3e54695dce2c44adbcbd9d5cafc956e9";
        static readonly string[] Components={"9217422721735357890","9217422721735357891"};
        static readonly Regex Header=new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        sealed class Plan{public string Id,Go,Target;public int Section;}
        sealed class Placement{public string Role,Instance,Alias,Guid,Root,OriginalGuid,OriginalRoot,BeforeHash;public Vector2[] Values;}
        static List<Placement> Placements()=>new List<Placement>{
            new Placement{Role="DetailBody",Instance="2865334639920743118",Alias="6877669198767148096",Guid="d897096f176cc07418ca407783ccc1f8",Root="8696966680727801486",OriginalGuid="d897096f176cc07418ca407783ccc1f8",OriginalRoot="8696966680727801486",BeforeHash="24a4acabd95863a0b44330b4c3f6afaf67d70e7adfd163119e7e1ad18b416436"},
            new Placement{Role="AllyAvatar",Instance="3716295967446525984",Alias="5109231702692610270",Guid="71327706d39b11d429430a2fbaec4aba",Root="8463755015317989630",OriginalGuid="71327706d39b11d429430a2fbaec4aba",OriginalRoot="8463755015317989630",BeforeHash="4b573700ed1abe11c3ab8fa6912418ef78708d16e03b0857cf9aa0016bf9c5d8"},
            new Placement{Role="EnemyAvatar",Instance="3276019736274003363",Alias="6342069656092822877",Guid="71327706d39b11d429430a2fbaec4aba",Root="8463755015317989630",OriginalGuid="71327706d39b11d429430a2fbaec4aba",OriginalRoot="8463755015317989630",BeforeHash="dfc0f78d71fe9809058d4455dd56a77a4233d0e3c3b9c016aa4522e04e6d6a1d"},
            new Placement{Role="Previous",Instance="6031367655624854064",Alias="6562694731410904886",Guid="64f146090b2d6904ca7c24b83dafb587",Root="621735322004217094",OriginalGuid="a8855626cc6bd78459301f428f3768fb",OriginalRoot="2003504075317926489",BeforeHash="e92e58675876bc5e50f14d95c3f5512f3aa166c726e156c79c893e06f70b2d91"},
            new Placement{Role="Next",Instance="7164583734229462501",Alias="7767985919064682723",Guid="64f146090b2d6904ca7c24b83dafb587",Root="621735322004217094",OriginalGuid="a8855626cc6bd78459301f428f3768fb",OriginalRoot="2003504075317926489",BeforeHash="66d64eab5e9b69a118f1eeb53bbf51529ab4b7a2228b6683c487edb530a8d5a3"},
            new Placement{Role="Result",Instance="6317924224645709487",Alias="6849164010051888041",Guid="64f146090b2d6904ca7c24b83dafb587",Root="621735322004217094",OriginalGuid="a8855626cc6bd78459301f428f3768fb",OriginalRoot="2003504075317926489",BeforeHash="5d6414598c1ee50afd20e87633583fc20ef5d4c48630f8543d676ecd97aa0b1d"},
            new Placement{Role="Replay",Instance="6135090710242740357",Alias="2846002168440279937",Guid="d59587d2d3247b74bad804f9a7296657",Root="8240249875054107396",OriginalGuid="700d90873afa51740a493645f5870b31",OriginalRoot="1591330926313182969",BeforeHash="c98a181f212d4184a58f50508f10f3c8228d77e0ba670664a7d19a98a63194c3"},
            new Placement{Role="DetailReplay",Instance="9071963363710801765",Alias="1134107792992996449",Guid="d59587d2d3247b74bad804f9a7296657",Root="8240249875054107396",OriginalGuid="700d90873afa51740a493645f5870b31",OriginalRoot="1591330926313182969",BeforeHash="ea593e0b67a99a4bef03dbe91473cf0969cc3f488bdd6578e0fd673c1e2a5005"}};
        public static void Configure(BindingMap map)
        {
            if(!map||EditorUtility.IsPersistent(map)||!map.gameObject.scene.IsValid())throw new InvalidOperationException("Room author requires a nonpersistent window clone.");
            var root=(RectTransform)map.transform;var parent=root.parent;int sibling=root.GetSiblingIndex();var state=(root.anchorMin,root.anchorMax,root.pivot,root.anchoredPosition3D,root.sizeDelta,root.localScale,root.localRotation);GameObject reference=null;
            try
            {
                if(root.rect.width<=0||root.rect.height<=0){reference=new GameObject("RecordsRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);if(root.gameObject.scene!=reference.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(reference,root.gameObject.scene);root.SetParent(reference.transform,false);}
                Part(map.Require<GameObject>("row").GetComponent<BindingMap>(),RecordsLayout.Section.Row);Part(map,RecordsLayout.Section.Page);
            }
            finally{if(reference){root.SetParent(parent,false);root.SetSiblingIndex(sibling);root.anchorMin=state.Item1;root.anchorMax=state.Item2;root.pivot=state.Item3;root.anchoredPosition3D=state.Item4;root.sizeDelta=state.Item5;root.localScale=state.Item6;root.localRotation=state.Item7;Object.DestroyImmediate(reference);}}
        }
        static RecordsLayout Part(BindingMap map,RecordsLayout.Section section){var layout=map.GetComponent<RecordsLayout>()??map.gameObject.AddComponent<RecordsLayout>();layout.Configure(map,section);return layout;}
        static RectTransform Consumer(BindingMap map,string role)
        {
            var row=map.Require<GameObject>("row").GetComponent<BindingMap>();return role switch{"DetailBody"=>map.Require<GameObject>("detail").GetComponent<BindingMap>().Require<RectTransform>("body"),"AllyAvatar"=>(RectTransform)row.Require<Image>("allyFace").GetComponentInParent<BindingMap>(true).transform,"EnemyAvatar"=>(RectTransform)row.Require<Image>("enemyFace").GetComponentInParent<BindingMap>(true).transform,"Previous"=>(RectTransform)map.Require<GameButton>("previous").transform,"Next"=>(RectTransform)map.Require<GameButton>("next").transform,"Result"=>(RectTransform)row.Require<GameButton>("result").transform,"Replay"=>(RectTransform)row.Require<GameButton>("replay").transform,"DetailReplay"=>(RectTransform)map.Require<GameButton>("detailReplay").transform,_=>throw new InvalidOperationException("Unknown records consumer.")};
        }
        public static void Generate()
        {
            string path=AssetNamePaths.ResolveAsset(Asset);byte[] before=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");var docs=Documents(before,out _);
            if(docs.ContainsKey(Components[0])){var source=NameAssetDb.LoadAssetAtPath<GameObject>(Asset);var layouts=source.GetComponentsInChildren<RecordsLayout>(true);var all=layouts.SelectMany(x=>x.OwnedRects()).ToArray();if(layouts.Length!=2||all.Length!=30||all.Distinct().Count()!=30||all.Any(r=>!Standard(r.anchorMin)||!Standard(r.anchorMax)))throw new InvalidOperationException("Records layout migration incomplete.");return;}
            var edits=new Dictionary<string,Vector2[]>();var placements=Placements();var plans=new List<Plan>();var reference=new GameObject("RecordsRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
            try
            {
                var root=(GameObject)NamePrefabs.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Asset),reference.transform);var map=root.GetComponent<BindingMap>();Configure(map);var consumerRects=placements.ToDictionary(p=>p.Role,p=>Consumer(map,p.Role));
                foreach(var p in placements){ValidatePlacement(docs,p,true);var r=consumerRects[p.Role];var original=NamePrefabs.GetCorrespondingObjectFromOriginalSource(r);if(!original||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id)||guid!=p.OriginalGuid||id.ToString(CultureInfo.InvariantCulture)!=p.OriginalRoot)throw new InvalidOperationException("Room consumer source identity changed: "+p.Role);if(p.Role=="DetailBody"&&original is RectTransform bodySource&&(bodySource.anchoredPosition.x!=0||bodySource.anchoredPosition.y!=0))throw new InvalidOperationException("Original records body must inherit zero anchored position.");p.Values=Fields(r);}
                foreach(var section in new[]{RecordsLayout.Section.Page,RecordsLayout.Section.Row})
                {
                    var binding=section==RecordsLayout.Section.Page?map:map.Require<GameObject>("row").GetComponent<BindingMap>();var layout=binding.GetComponent<RecordsLayout>();foreach(var r in layout.OwnedRects())if(!consumerRects.Values.Contains(r))edits.Add(Id(r),Fields(r));plans.Add(new Plan{Id=Components[(int)section],Go=Id(binding.gameObject),Target=Id(binding),Section=(int)section});
                }
                var ids=edits.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();if(ids.Length!=19||Hash(Encoding.UTF8.GetBytes(string.Join("\n",ids)))!="f80f2d1b3801d70ad868097ab42f912c3583d2a52565a7672745e85fb56ce97f"||Hash(Encoding.UTF8.GetBytes(string.Concat(ids.Select(id=>docs[id]))))!="645279182b685d05d51e51e119635dbd489a6ea269ac0adefb63cda547938a22")throw new InvalidOperationException("Original Records19 identities/documents changed.");
            }
            finally{Object.DestroyImmediate(reference);}
            byte[] after=Merge(before,edits,placements,plans);string folder=Environment.GetEnvironmentVariable("ASTRAL_RECORDS_AUTHOR_QA");
            if(!string.IsNullOrWhiteSpace(folder))
            {
                folder=Path.GetFullPath(folder);string n=folder.Replace('\\','/');if(!n.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||n.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("Room diagnostics require an explicit D artifacts path.");folder=Path.Combine(folder,"Room"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);File.WriteAllBytes(Path.Combine(folder,"Original.prefab"),before);File.WriteAllBytes(Path.Combine(folder,"Original.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(folder,"Candidate.prefab"),after);
            }
            try{File.WriteAllBytes(path,after);NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);if(!after.SequenceEqual(File.ReadAllBytes(path))||!meta.SequenceEqual(File.ReadAllBytes(path+".meta")))throw new InvalidOperationException("Room import changed strict27 transaction bytes/meta.");}
            catch{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);try{NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);}finally{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);}throw;}
        }
        static Vector2[] Fields(RectTransform r)=>new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta};
        static string PlacementPattern(Placement p)=>@"(?m)(?<prefix>^    - target: \{fileID: "+p.Root+", guid: "+p.Guid+@", type: 3\}\r?\n      propertyPath: m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.(?<axis>[xy])\r?\n      value: )(?<value>[^\r\n]*)";
        static void ValidatePlacement(Dictionary<string,string> docs,Placement p,bool checkBefore)
        {
            var expected=Placements().SingleOrDefault(x=>x.Role==p.Role);if(expected==null||expected.Instance!=p.Instance||expected.Alias!=p.Alias||expected.Guid!=p.Guid||expected.Root!=p.Root||expected.OriginalGuid!=p.OriginalGuid||expected.OriginalRoot!=p.OriginalRoot||!docs.TryGetValue(p.Instance,out string d)||Header.Match(d).Groups[1].Value!="1001"||!docs.TryGetValue(p.Alias,out string alias)||Header.Match(alias).Groups[1].Value!="224"||!alias.Contains("  m_PrefabInstance: {fileID: "+p.Instance+"}")||!alias.Contains("  m_CorrespondingSourceObject: {fileID: "+p.Root+", guid: "+p.Guid+", type: 3}"))throw new InvalidOperationException("Room exact consumer/strippedalias changed.");
            var m=Regex.Matches(d,PlacementPattern(p)).Cast<Match>().ToArray();var fields=(p.Role=="DetailBody"?new[]{"AnchorMin","AnchorMax","SizeDelta"}:new[]{"AnchorMin","AnchorMax","AnchoredPosition","SizeDelta"}).SelectMany(field=>new[]{field+".x",field+".y"}).OrderBy(x=>x,StringComparer.Ordinal);if(!m.Select(x=>x.Groups["field"].Value+"."+x.Groups["axis"].Value).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(fields)||checkBefore&&Hash(Encoding.UTF8.GetBytes(d))!=expected.BeforeHash)throw new InvalidOperationException("Room consumer root8 existing layout fields changed.");
        }
        static byte[] Merge(byte[] original,Dictionary<string,Vector2[]> edits,List<Placement> placements,List<Plan> plans)
        {
            var docs=Documents(original,out var order);if(edits.Count!=19||placements.Count!=8||placements.Select(p=>p.Role).Distinct().Count()!=8||plans.Count!=2||plans.Select(p=>p.Go).Distinct().Count()!=2||!plans.Select(p=>p.Id).SequenceEqual(Components)||plans.Any(p=>docs.ContainsKey(p.Id)))throw new InvalidOperationException("Room transaction scope changed.");
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            int Index(string key)=>key=="AnchorMin"?0:key=="AnchorMax"?1:key=="AnchoredPosition"?2:3;
            foreach(var edit in edits){if(!docs.TryGetValue(edit.Key,out string d)||Header.Match(d).Groups[1].Value!="224"||Regex.Matches(d,fields).Count!=4||edit.Value.Length!=4||!Standard(edit.Value[0])||!Standard(edit.Value[1]))throw new InvalidOperationException("Room own Rect schema changed.");docs[edit.Key]=Regex.Replace(d,fields,m=>{var v=edit.Value[Index(m.Groups["field"].Value)];return "  m_"+m.Groups["field"].Value+": {x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";});}
            foreach(var p in placements){ValidatePlacement(docs,p,true);if(p.Values==null||p.Values.Length!=4||!Standard(p.Values[0])||!Standard(p.Values[1])||p.Role=="DetailBody"&&(p.Values[2].x!=0||p.Values[2].y!=0))throw new InvalidOperationException("Room consumer vector schema changed.");docs[p.Instance]=Regex.Replace(docs[p.Instance],PlacementPattern(p),m=>{var v=p.Values[Index(m.Groups["field"].Value)];return m.Groups["prefix"].Value+(m.Groups["axis"].Value=="x"?v.x:v.y).ToString("R",CultureInfo.InvariantCulture);});}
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
        static string Id(Object value){var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(value);if(source)value=source;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=SourceGuid)throw new InvalidOperationException("Room author escaped own19 identity.");return id.ToString(CultureInfo.InvariantCulture);}
        static bool Standard(Vector2 v)=>(v.x==0||v.x==.5f||v.x==1)&&(v.y==0||v.y==.5f||v.y==1);
        static string Hash(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
