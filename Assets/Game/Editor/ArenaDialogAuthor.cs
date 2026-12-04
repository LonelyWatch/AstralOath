using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class ArenaDialogAuthor
    {
        const string Script="57525167cf534201a121e1432a6e215e",LineScript="8a05cdf08b084019b9e24c1d7f185785";
        static readonly Regex Header=new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        sealed class Plan{public string Id,Go,Script,Target;public int Section=-1;}
        sealed class Snapshot{public string Name,Guid,Asset,Path,IdsHash,DocsHash;public int Count;public byte[] Before,Meta,After;public List<Plan> Plans=new List<Plan>();}
        public static void ConfigureCreate(BindingMap map)=>WithReference(map,()=>
        {
            Part(map.transform,map,ArenaDialogLayout.Section.CreateRoot);var frame=Role(map.transform,"Create dialog bounds/Create dialog frame");var surface=Role(frame,"Create dialog/Password options/Privacy separator/Decoration");(surface.GetComponent<DirectoryLineLayout>()??surface.gameObject.AddComponent<DirectoryLineLayout>()).Configure(Role(surface,"Vertical rule sprite"));Part(frame,map,ArenaDialogLayout.Section.CreateFrame);surface.GetComponent<DirectoryLineLayout>().SetLayoutHorizontal();
        });
        public static void ConfigurePassword(BindingMap map)=>WithReference(map,()=>
        {Part(map.transform,map,ArenaDialogLayout.Section.PasswordRoot);Part(Role(map.transform,"Password bounds/Password card"),map,ArenaDialogLayout.Section.PasswordCard);Part(Role(map.transform,"Dismiss hint/Centered hint"),map,ArenaDialogLayout.Section.PasswordHint);});
        static ArenaDialogLayout Part(Transform owner,BindingMap map,ArenaDialogLayout.Section section){var layout=owner.GetComponent<ArenaDialogLayout>()??owner.gameObject.AddComponent<ArenaDialogLayout>();layout.Configure(map,section);return layout;}
        static void WithReference(BindingMap map,Action configure)
        {
            var root=(RectTransform)map.transform;var parent=root.parent;int sibling=root.GetSiblingIndex();var state=(root.anchorMin,root.anchorMax,root.pivot,root.anchoredPosition3D,root.sizeDelta,root.localScale,root.localRotation);GameObject reference=null;
            try{if(root.rect.width<=0||root.rect.height<=0){reference=new GameObject("ArenaDialogRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);if(root.gameObject.scene.IsValid()&&root.gameObject.scene!=reference.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(reference,root.gameObject.scene);root.SetParent(reference.transform,false);}configure();}
            finally{if(reference){root.SetParent(parent,false);root.SetSiblingIndex(sibling);root.anchorMin=state.Item1;root.anchorMax=state.Item2;root.pivot=state.Item3;root.anchoredPosition3D=state.Item4;root.sizeDelta=state.Item5;root.localScale=state.Item6;root.localRotation=state.Item7;Object.DestroyImmediate(reference);}}
        }
        public static void Generate()
        {
            var snapshots=new[]{new Snapshot{Name="ArenaCreateRoom",Guid="24b2ea57974e2da40ba0cf7498f7eb7a",Count=41,IdsHash="f0ef4b5865c39133ea9e72b95b5ba718866e2985d3a5d64909e391534a47a39a",DocsHash="056c4f2194314570982e3862e3533a75ceee4b2669e282e5a2e7f79202d93e06"},new Snapshot{Name="ArenaPasswordEntry",Guid="57bf1e4efdce8e04fac08092023361dd",Count=10,IdsHash="d930671573059ebe8a7e93f8e491b915c240378e875a60f113d892bac77ecb16",DocsHash="411ae6952a51ddea8b410050d2fa2bdd0192c74259184342ea48c8a3db2d0ed5"}};
            // Both exact candidates are prepared before either saved asset is written.
            foreach(var s in snapshots){s.Asset="Assets/Game/Modules/Arena/Res/Prefab/"+s.Name+".prefab";s.Path=AssetNamePaths.ResolveAsset(s.Asset);s.Before=File.ReadAllBytes(s.Path);s.Meta=File.ReadAllBytes(s.Path+".meta");Prepare(s);}
            string folder=Environment.GetEnvironmentVariable("ASTRAL_ARENA_DIALOG_AUTHOR_QA");if(!string.IsNullOrWhiteSpace(folder))
            {
                folder=Path.GetFullPath(folder);string n=folder.Replace('\\','/');if(!n.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||n.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("Dialog diagnostics require an explicit D artifacts path.");folder=Path.Combine(folder,"Dialog"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));
                foreach(var s in snapshots){string p=Path.Combine(folder,s.Name);Directory.CreateDirectory(p);File.WriteAllBytes(Path.Combine(p,"Original.prefab"),s.Before);File.WriteAllBytes(Path.Combine(p,"Original.prefab.meta"),s.Meta);File.WriteAllBytes(Path.Combine(p,"Candidate.prefab"),s.After);}
            }
            try
            {foreach(var s in snapshots){if(s.Before.SequenceEqual(s.After))continue;File.WriteAllBytes(s.Path,s.After);NameAssetDb.ImportAsset(s.Asset,ImportAssetOptions.ForceSynchronousImport);if(!s.After.SequenceEqual(File.ReadAllBytes(s.Path))||!s.Meta.SequenceEqual(File.ReadAllBytes(s.Path+".meta")))throw new InvalidOperationException("Dialog import changed strict51 transaction bytes/meta.");}}
            catch
            {
                foreach(var s in snapshots){File.WriteAllBytes(s.Path,s.Before);File.WriteAllBytes(s.Path+".meta",s.Meta);}try{foreach(var s in snapshots)NameAssetDb.ImportAsset(s.Asset,ImportAssetOptions.ForceSynchronousImport);}finally{foreach(var s in snapshots){File.WriteAllBytes(s.Path,s.Before);File.WriteAllBytes(s.Path+".meta",s.Meta);}}throw;
            }
        }
        static void Prepare(Snapshot s)
        {
            var docs=Documents(s.Before,out _);bool create=s.Count==41;string first=create?"9217422721735357820":"9217422721735357830";
            if(docs.ContainsKey(first))
            {var saved=NameAssetDb.LoadAssetAtPath<GameObject>(s.Asset);var rects=saved.GetComponentsInChildren<ArenaDialogLayout>(true).SelectMany(x=>x.OwnedRects()).ToList();if(create)rects.Add(Role(saved.transform,"Create dialog bounds/Create dialog frame/Create dialog/Password options/Privacy separator/Decoration").GetComponent<DirectoryLineLayout>().Line);if(rects.Count!=s.Count||rects.Any(r=>!Standard(r.anchorMin)||!Standard(r.anchorMax)))throw new InvalidOperationException("Dialog51 migration is incomplete.");s.After=s.Before;return;}
            var edits=new Dictionary<string,Vector2[]>();var reference=new GameObject("ArenaDialogRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
            try
            {
                var root=(GameObject)NamePrefabs.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(s.Asset),reference.transform);var map=root.GetComponent<BindingMap>();if(create)ConfigureCreate(map);else ConfigurePassword(map);
                foreach(var layout in root.GetComponentsInChildren<ArenaDialogLayout>(true))foreach(var r in layout.OwnedRects())edits.Add(Id(r,s.Guid),new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});
                void Add(string id,ArenaDialogLayout layout)=>s.Plans.Add(new Plan{Id=id,Go=Id(layout.gameObject,s.Guid),Script=Script,Target=Id(map,s.Guid),Section=(int)layout.Part});
                if(create)
                {Add("9217422721735357820",root.GetComponent<ArenaDialogLayout>());Add("9217422721735357821",Role(root.transform,"Create dialog bounds/Create dialog frame").GetComponent<ArenaDialogLayout>());var line=Role(root.transform,"Create dialog bounds/Create dialog frame/Create dialog/Password options/Privacy separator/Decoration").GetComponent<DirectoryLineLayout>();var r=line.Line;edits.Add(Id(r,s.Guid),new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});s.Plans.Add(new Plan{Id="9217422721735357822",Go=Id(line.gameObject,s.Guid),Script=LineScript,Target=Id(r,s.Guid)});}
                else{Add("9217422721735357830",root.GetComponent<ArenaDialogLayout>());Add("9217422721735357831",Role(root.transform,"Password bounds/Password card").GetComponent<ArenaDialogLayout>());Add("9217422721735357832",Role(root.transform,"Dismiss hint/Centered hint").GetComponent<ArenaDialogLayout>());}
                var ids=edits.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();if(ids.Length!=s.Count||Hash(Encoding.UTF8.GetBytes(string.Join("\n",ids)))!=s.IdsHash||Hash(Encoding.UTF8.GetBytes(string.Concat(ids.Select(id=>docs[id]))))!=s.DocsHash)throw new InvalidOperationException("Original dialog source identities/documents changed.");
            }
            finally{Object.DestroyImmediate(reference);}
            s.After=Merge(s.Before,edits,s.Plans,s.Count);
        }
        static byte[] Merge(byte[] original,Dictionary<string,Vector2[]> edits,List<Plan> plans,int count)
        {
            var docs=Documents(original,out var order);string start=count==41?"921742272173535782":"921742272173535783";
            if((count!=41&&count!=10)||edits.Count!=count||plans.Count!=3||plans.Select(p=>p.Go).Distinct().Count()!=3||plans.Where((p,i)=>p.Id!=start+i).Any()||plans.Any(p=>docs.ContainsKey(p.Id)))throw new InvalidOperationException("Dialog transaction scope changed.");
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            foreach(var edit in edits)
            {if(!docs.TryGetValue(edit.Key,out string doc)||Header.Match(doc).Groups[1].Value!="224"||Regex.Matches(doc,fields).Count!=4)throw new InvalidOperationException("Original dialog Rect schema changed.");docs[edit.Key]=Regex.Replace(doc,fields,m=>{var v=edit.Value[m.Groups["field"].Value=="AnchorMin"?0:m.Groups["field"].Value=="AnchorMax"?1:m.Groups["field"].Value=="AnchoredPosition"?2:3];return "  m_"+m.Groups["field"].Value+": {x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";});}
            var added=new StringBuilder();for(int i=0;i<plans.Count;i++)
            {
                var p=plans[i];bool line=count==41&&i==2;int section=count==41?i:i+2;if(p.Script!=(line?LineScript:Script)||p.Section!=(line?-1:section)||!docs.ContainsKey(p.Target)||!docs.TryGetValue(p.Go,out string owner)||Header.Match(owner).Groups[1].Value!="1"||Regex.Matches(owner,@"(?m)^  m_Layer:").Count!=1)throw new InvalidOperationException("Dialog component schema changed.");
                string nl=owner.Contains("\r\n")?"\r\n":"\n";docs[p.Go]=Regex.Replace(owner,@"(?m)^  m_Layer:","  - component: {fileID: "+p.Id+"}"+nl+"  m_Layer:");var lines=new List<string>{"--- !u!114 &"+p.Id,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+p.Go+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+p.Script+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  "+(line?"line":"bindings")+": {fileID: "+p.Target+"}"};if(!line)lines.Add("  section: "+p.Section);lines.Add(string.Empty);added.Append(string.Join(nl,lines));
            }
            return new UTF8Encoding(false).GetBytes(string.Concat(order.Select(id=>docs[id]))+added);
        }
        static Dictionary<string,string> Documents(byte[] bytes,out string[] order)
        {
            var parts=Regex.Split(new UTF8Encoding(false,true).GetString(bytes),@"(?=^---)",RegexOptions.Multiline);if(!Regex.IsMatch(parts[0],@"\A(?:\uFEFF)?%YAML 1\.1\r?\n%TAG !u! tag:unity3d\.com,2011:\r?\n+\z"))throw new InvalidOperationException("Invalid original dialog header.");var docs=new Dictionary<string,string>{{"Header",parts[0]}};var ids=new List<string>{"Header"};foreach(string part in parts.Skip(1)){var m=Header.Match(part);if(!m.Success||docs.ContainsKey(m.Groups[2].Value))throw new InvalidOperationException("Invalid/duplicate dialog identity.");docs.Add(m.Groups[2].Value,part);ids.Add(m.Groups[2].Value);}order=ids.ToArray();return docs;
        }
        static RectTransform Role(Transform parent,string path){var r=parent.Find(NodeLabel.Path(path)) as RectTransform;if(!r)throw new InvalidOperationException("Missing original dialog role: "+path);return r;}
        static string Id(Object value,string expected){var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(value);if(source)value=source;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=expected)throw new InvalidOperationException("Dialog author escaped original ownscope identity.");return id.ToString(CultureInfo.InvariantCulture);}
        static bool Standard(Vector2 v)=>(v.x==0||v.x==.5f||v.x==1)&&(v.y==0||v.y==.5f||v.y==1);
        static string Hash(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
