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
    public static class ShopAnchorAuthor
    {
        const string Asset="Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab",SourceGuid="5fcc087e0d53e1842bff1d2bada012fd",Script="fe5be85b43694cdba7abd1a7279f1086",Component="9217422721735357850";
        static readonly Regex Header=new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        public static void Configure(BindingMap map)
        {
            var root=(RectTransform)map.transform;var parent=root.parent;int sibling=root.GetSiblingIndex();var state=(root.anchorMin,root.anchorMax,root.pivot,root.anchoredPosition3D,root.sizeDelta,root.localScale,root.localRotation);GameObject reference=null;
            try
            {
                if(root.rect.width<=0||root.rect.height<=0){reference=new GameObject("ShopAuthorRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);if(root.gameObject.scene.IsValid()&&root.gameObject.scene!=reference.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(reference,root.gameObject.scene);root.SetParent(reference.transform,false);}
                foreach(var r in FixedRects(map))Center(r);
                (root.GetComponent<ShopLayout>()??root.gameObject.AddComponent<ShopLayout>()).Configure(map);
            }
            finally{if(reference){root.SetParent(parent,false);root.SetSiblingIndex(sibling);root.anchorMin=state.Item1;root.anchorMax=state.Item2;root.pivot=state.Item3;root.anchoredPosition3D=state.Item4;root.sizeDelta=state.Item5;root.localScale=state.Item6;root.localRotation=state.Item7;Object.DestroyImmediate(reference);}}
        }
        static RectTransform[] FixedRects(BindingMap map)
        {
            var root=map.transform;var result=new List<RectTransform>();
            void Add(Transform parent,string child,Vector2 expected)
            {
                var r=Role(parent,child);if(!(r.parent is RectTransform p)||Vector2.Distance(p.rect.size,expected)>.003f||result.Contains(r))throw new InvalidOperationException("Shop fixed role no longer has its proven actual parent: "+child);result.Add(r);
            }
            var railSize=new Vector2(390.599976f,118.259995f);
            foreach(string key in new[]{"featured1","featured2","packages","charge","store","exchange","skin","events"}){var rail=Role(root,"Shop rail "+key);Add(rail,"Icon",railSize);Add(rail,"Title",railSize);if(key=="exchange")Add(rail,"Selected exchange",railSize);}
            foreach(string key in new[]{"arena","glory","trials","constellation"})Add(Role(root,"Exchange tab "+key),"Label",new Vector2(270,109.799995f));
            var note=Role(root,"Exchange content/Season information");Add(note,"Information",new Vector2(396,66.6f));Add(note,"Season note",new Vector2(396,66.6f));Add(map.Require<GameButton>("refresh").transform,"Refresh",new Vector2(176.4f,54));
            if(result.Count!=24)throw new InvalidOperationException("Shop fixed24 roles changed.");return result.ToArray();
        }
        static void Center(RectTransform r)
        {
            var p=(RectTransform)r.parent;var size=r.rect.size;var reference=r.anchorMin+Vector2.Scale(r.anchorMax-r.anchorMin,r.pivot);var position=r.anchoredPosition+Vector2.Scale(reference-Vector2.one*.5f,p.rect.size);r.anchorMin=r.anchorMax=Vector2.one*.5f;r.anchoredPosition=position;r.sizeDelta=size;
        }
        public static void Generate()
        {
            string path=AssetNamePaths.ResolveAsset(Asset);byte[] before=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");var docs=Documents(before,out _);
            if(docs.ContainsKey(Component)){var saved=NameAssetDb.LoadAssetAtPath<GameObject>(Asset);var map=saved.GetComponent<BindingMap>();var all=FixedRects(map).Concat(saved.GetComponent<ShopLayout>().OwnedRects()).ToArray();if(all.Length!=30||all.Distinct().Count()!=30||all.Any(r=>!Standard(r.anchorMin)||!Standard(r.anchorMax)))throw new InvalidOperationException("Shop30 migration incomplete.");return;}
            var edits=new Dictionary<string,Vector2[]>();string go=null,target=null;var reference=new GameObject("ShopAuthorRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
            try
            {
                var root=(GameObject)NamePrefabs.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Asset),reference.transform);var map=root.GetComponent<BindingMap>();Configure(map);var layout=root.GetComponent<ShopLayout>();foreach(var r in FixedRects(map).Concat(layout.OwnedRects()))edits.Add(Id(r),new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});go=Id(root);target=Id(map);
                var ids=edits.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();if(ids.Length!=30||Hash(Encoding.UTF8.GetBytes(string.Join("\n",ids)))!="3dc3f8b2887db716582dc5c6318ef1a158999b07dc25ffc5b626a4277f4363bb"||Hash(Encoding.UTF8.GetBytes(string.Concat(ids.Select(id=>docs[id]))))!="1158f9a723823dc27e4eed12a2af8022210ad0d8a60b0f1186dcd4d470b4f0ae")throw new InvalidOperationException("Original Shop30 identities/documents changed.");
            }
            finally{Object.DestroyImmediate(reference);}
            byte[] after=Merge(before,edits,go,target);string folder=Environment.GetEnvironmentVariable("ASTRAL_SHOP_ANCHOR_AUTHOR_QA");
            if(!string.IsNullOrWhiteSpace(folder))
            {
                folder=Path.GetFullPath(folder);string n=folder.Replace('\\','/');if(!n.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||n.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("Shop diagnostics require an explicit D artifacts path.");folder=Path.Combine(folder,"Shop"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);File.WriteAllBytes(Path.Combine(folder,"Original.prefab"),before);File.WriteAllBytes(Path.Combine(folder,"Original.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(folder,"Candidate.prefab"),after);
            }
            try{File.WriteAllBytes(path,after);NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);if(!after.SequenceEqual(File.ReadAllBytes(path))||!meta.SequenceEqual(File.ReadAllBytes(path+".meta")))throw new InvalidOperationException("Shop import changed strict30 transaction bytes/meta.");}
            catch{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);try{NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);}finally{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);}throw;}
        }
        static byte[] Merge(byte[] original,Dictionary<string,Vector2[]> edits,string go,string target)
        {
            var docs=Documents(original,out var order);if(edits.Count!=30||docs.ContainsKey(Component)||!docs.TryGetValue(go,out string owner)||Header.Match(owner).Groups[1].Value!="1"||Regex.Matches(owner,@"(?m)^  m_Layer:").Count!=1||!docs.TryGetValue(target,out string map)||!map.Contains("  entries:")||Header.Match(map).Groups[1].Value!="114")throw new InvalidOperationException("Shop transaction scope changed.");
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            foreach(var edit in edits)
            {
                if(!docs.TryGetValue(edit.Key,out string doc)||Header.Match(doc).Groups[1].Value!="224"||Regex.Matches(doc,fields).Count!=4||edit.Value.Length!=4||!Standard(edit.Value[0])||!Standard(edit.Value[1]))throw new InvalidOperationException("Original Shop Rect schema changed.");
                docs[edit.Key]=Regex.Replace(doc,fields,m=>{var v=edit.Value[m.Groups["field"].Value=="AnchorMin"?0:m.Groups["field"].Value=="AnchorMax"?1:m.Groups["field"].Value=="AnchoredPosition"?2:3];return "  m_"+m.Groups["field"].Value+": {x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";});
            }
            string nl=owner.Contains("\r\n")?"\r\n":"\n";docs[go]=Regex.Replace(owner,@"(?m)^  m_Layer:","  - component: {fileID: "+Component+"}"+nl+"  m_Layer:");string added=string.Join(nl,new[]{"--- !u!114 &"+Component,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+go+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+Script+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  bindings: {fileID: "+target+"}",""});return new UTF8Encoding(false).GetBytes(string.Concat(order.Select(id=>docs[id]))+added);
        }
        static Dictionary<string,string> Documents(byte[] bytes,out string[] order)
        {
            var parts=Regex.Split(new UTF8Encoding(false,true).GetString(bytes),@"(?=^---)",RegexOptions.Multiline);if(!Regex.IsMatch(parts[0],@"\A(?:\uFEFF)?%YAML 1\.1\r?\n%TAG !u! tag:unity3d\.com,2011:\r?\n+\z"))throw new InvalidOperationException("Invalid original Shop header.");var docs=new Dictionary<string,string>{{"Header",parts[0]}};var ids=new List<string>{"Header"};foreach(string part in parts.Skip(1)){var m=Header.Match(part);if(!m.Success||docs.ContainsKey(m.Groups[2].Value))throw new InvalidOperationException("Invalid/duplicate Shop identity.");docs.Add(m.Groups[2].Value,part);ids.Add(m.Groups[2].Value);}order=ids.ToArray();return docs;
        }
        static RectTransform Role(Transform parent,string path){var r=parent.Find(NodeLabel.Path(path)) as RectTransform;if(!r)throw new InvalidOperationException("Missing original Shop role: "+path);return r;}
        static string Id(Object value){var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(value);if(source)value=source;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=SourceGuid)throw new InvalidOperationException("Shop author escaped original ownscope identity.");return id.ToString(CultureInfo.InvariantCulture);}
        static bool Standard(Vector2 v)=>(v.x==0||v.x==.5f||v.x==1)&&(v.y==0||v.y==.5f||v.y==1);
        static string Hash(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
