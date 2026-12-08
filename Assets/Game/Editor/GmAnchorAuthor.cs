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
    public static class GmAnchorAuthor
    {
        const string Asset="Assets/Game/Modules/FoundationDemo/Res/Prefab/DevelopmentGmWindow.prefab";
        const string SourceGuid="c1a029901a9b35042a270c04b77305cf",ScriptGuid="405ef17fe6f34bc5bccca0ac2053f2ed",ComponentId="9217422721735357800",RowScript="a63cad77625340cd95843cdb03787908",RowComponent="9217422721735357801";
        static readonly Regex Header=new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        public static void Configure(BindingMap map)
        {
            var root=(RectTransform)map.transform;var parent=root.parent;int sibling=root.GetSiblingIndex();var state=(root.anchorMin,root.anchorMax,root.pivot,root.anchoredPosition3D,root.sizeDelta,root.localScale,root.localRotation);
            var active=root.GetComponentsInChildren<Transform>(true).ToDictionary(t=>t.gameObject,t=>t.gameObject.activeSelf);GameObject reference=null;
            try
            {
                if(root.rect.width<=0||root.rect.height<=0)
                {
                    reference=new GameObject("GmReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
                    if(root.gameObject.scene.IsValid()&&root.gameObject.scene!=reference.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(reference,root.gameObject.scene);
                    root.SetParent(reference.transform,false);
                }
                foreach(string key in new[]{"panel","editor","kinds","forgePanel","mailPanel","mailCompose","mailPreview"})map.Require<GameObject>(key).SetActive(true);
                var row=map.Require<GameButton>("row");var caption=row.GetComponentInChildren<GameText>(true).rectTransform;
                (row.GetComponent<GmRowLayout>()??row.gameObject.AddComponent<GmRowLayout>()).Configure(caption);
                var layout=map.GetComponent<GmPanelLayout>()??map.gameObject.AddComponent<GmPanelLayout>();layout.Configure(map);layout.SetLayoutHorizontal();layout.SetLayoutVertical();
            }
            finally
            {
                foreach(var p in active)if(p.Key)p.Key.SetActive(p.Value);
                if(reference){root.SetParent(parent,false);root.SetSiblingIndex(sibling);root.anchorMin=state.Item1;root.anchorMax=state.Item2;root.pivot=state.Item3;root.anchoredPosition3D=state.Item4;root.sizeDelta=state.Item5;root.localScale=state.Item6;root.localRotation=state.Item7;Object.DestroyImmediate(reference);}
            }
        }
        public static void Generate()
        {
            string path=AssetNamePaths.ResolveAsset(Asset);byte[] original=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");var docs=Documents(original,out _);
            if(docs.ContainsKey(ComponentId))
            {
                var existing=NameAssetDb.LoadAssetAtPath<GameObject>(Asset).GetComponent<GmPanelLayout>();if(!existing||!docs.ContainsKey(RowComponent)||!existing.GetComponent<BindingMap>().Require<GameButton>("row").GetComponent<GmRowLayout>()||existing.OwnedRects().Any(r=>!Standard(r.anchorMin)||!Standard(r.anchorMax)))throw new InvalidOperationException("GM139 migration is incomplete.");return;
            }
            var edits=new Dictionary<string,Vector2[]>();string go,mapId,rowGo,captionId;var reference=new GameObject("GmReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
            try
            {
                var root=(GameObject)NamePrefabs.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Asset),reference.transform);var map=root.GetComponent<BindingMap>();Configure(map);
                foreach(var r in root.GetComponent<GmPanelLayout>().OwnedRects())edits.Add(Id(r),new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});
                string[] ids=edits.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();if(ids.Length!=139||Hash(Encoding.UTF8.GetBytes(string.Join("\n",ids)))!="4a4ba81c7a36b0db0b7b07411206d33789c939bac5ab95ea91143e33e6a4a032")throw new InvalidOperationException("Original139 GM role identities changed.");
                if(Hash(Encoding.UTF8.GetBytes(string.Concat(ids.Select(id=>docs[id]))))!="99cddbb01788d0d8f166dc4fbb3b1d9733981c8354b3f9bee8ff9e2278da17cc")throw new InvalidOperationException("Original139 GM document bytes changed.");
                go=Id(root);mapId=Id(map);var row=map.Require<GameButton>("row");rowGo=Id(row.gameObject);captionId=Id(row.GetComponentInChildren<GameText>(true).rectTransform);
            }
            finally{Object.DestroyImmediate(reference);}
            byte[] merged=Merge(original,edits,go,mapId,rowGo,captionId);string folder=Environment.GetEnvironmentVariable("ASTRAL_GM_AUTHOR_QA");
            if(!string.IsNullOrWhiteSpace(folder))
            {
                folder=Path.GetFullPath(folder);string n=folder.Replace('\\','/');if(!n.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||n.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("GM diagnostics require an explicit D artifacts directory.");
                folder=Path.Combine(folder,"Gm"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+System.Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);File.WriteAllBytes(Path.Combine(folder,"Original.prefab"),original);File.WriteAllBytes(Path.Combine(folder,"Original.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(folder,"Candidate.prefab"),merged);
            }
            try
            {
                File.WriteAllBytes(path,merged);NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);
                if(!merged.SequenceEqual(File.ReadAllBytes(path))||!meta.SequenceEqual(File.ReadAllBytes(path+".meta")))throw new InvalidOperationException("GM import changed strict139 transaction bytes/meta.");
            }
            catch
            {
                File.WriteAllBytes(path,original);File.WriteAllBytes(path+".meta",meta);
                try{NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);}finally{File.WriteAllBytes(path,original);File.WriteAllBytes(path+".meta",meta);}throw;
            }
        }
        public static void RefreshLayout()
        {
            string path=AssetNamePaths.ResolveAsset(Asset);byte[] original=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");var docs=Documents(original,out var order);
            if(!docs.ContainsKey(ComponentId)||!docs.ContainsKey(RowComponent))throw new InvalidOperationException("Install the original GM139 layout before refreshing it.");
            var edits=new Dictionary<string,Vector2[]>();var reference=new GameObject("GmReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
            try
            {
                var root=(GameObject)NamePrefabs.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Asset),reference.transform);Configure(root.GetComponent<BindingMap>());
                foreach(var rect in root.GetComponent<GmPanelLayout>().OwnedRects())
                {
                    if(!Standard(rect.anchorMin)||!Standard(rect.anchorMax))throw new InvalidOperationException("GM layout refresh requires standard anchors.");
                    edits.Add(Id(rect),new[]{rect.anchorMin,rect.anchorMax,rect.anchoredPosition,rect.sizeDelta});
                }
                string[] ids=edits.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
                if(ids.Length!=139||Hash(Encoding.UTF8.GetBytes(string.Join("\n",ids)))!="4a4ba81c7a36b0db0b7b07411206d33789c939bac5ab95ea91143e33e6a4a032")throw new InvalidOperationException("Original139 GM role identities changed.");
            }
            finally{Object.DestroyImmediate(reference);}
            RewriteRects(docs,edits);byte[] merged=new UTF8Encoding(false).GetBytes(string.Concat(order.Select(id=>docs[id])));
            string folder=Environment.GetEnvironmentVariable("ASTRAL_GM_AUTHOR_QA");
            if(string.IsNullOrWhiteSpace(folder))folder=Path.Combine(Directory.GetParent(Application.dataPath).FullName,".artifacts/GmLayoutFix/Author");
            folder=Path.GetFullPath(folder);string normalized=folder.Replace('\\','/');
            if(!normalized.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||normalized.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("GM refresh evidence requires an explicit D artifacts directory.");
            folder=Path.Combine(folder,"Gm"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder,"Original.prefab"),original);File.WriteAllBytes(Path.Combine(folder,"Original.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(folder,"Candidate.prefab"),merged);
            if(!original.SequenceEqual(File.ReadAllBytes(path))||!meta.SequenceEqual(File.ReadAllBytes(path+".meta")))throw new InvalidOperationException("GM source changed during layout refresh.");
            try
            {
                File.WriteAllBytes(path,merged);NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);
                if(!merged.SequenceEqual(File.ReadAllBytes(path))||!meta.SequenceEqual(File.ReadAllBytes(path+".meta")))throw new InvalidOperationException("GM refresh import changed strict Rect/meta bytes.");
                File.WriteAllText(Path.Combine(folder,"Receipt.json"),"{\"rectOwners\":139,\"beforeSHA256\":\""+Hash(original)+"\",\"afterSHA256\":\""+Hash(merged)+"\",\"metaSHA256\":\""+Hash(meta)+"\",\"scope\":\"AnchorMin/AnchorMax/AnchoredPosition/SizeDelta only\"}");
                Debug.Log("GM layout refreshed with original139 IDs and unchanged meta: "+folder);
            }
            catch
            {
                File.WriteAllBytes(path,original);File.WriteAllBytes(path+".meta",meta);
                try{NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);}finally{File.WriteAllBytes(path,original);File.WriteAllBytes(path+".meta",meta);}throw;
            }
        }
        static byte[] Merge(byte[] original,Dictionary<string,Vector2[]> edits,string go,string map,string row,string caption)
        {
            var docs=Documents(original,out var order);if(edits.Count!=139||docs.ContainsKey(ComponentId)||docs.ContainsKey(RowComponent)||!docs.TryGetValue(go,out string owner)||Header.Match(owner).Groups[1].Value!="1"||!docs.ContainsKey(map)||!docs.TryGetValue(row,out string rowOwner)||Header.Match(rowOwner).Groups[1].Value!="1"||!edits.ContainsKey(caption))throw new InvalidOperationException("GM transaction identity/scope changed.");
            RewriteRects(docs,edits);
            string nl=owner.Contains("\r\n")?"\r\n":"\n";if(Regex.Matches(owner,@"(?m)^  m_Layer:").Count!=1)throw new InvalidOperationException("Original GM root schema changed.");docs[go]=Regex.Replace(owner,@"(?m)^  m_Layer:","  - component: {fileID: "+ComponentId+"}"+nl+"  m_Layer:");
            if(Regex.Matches(rowOwner,@"(?m)^  m_Layer:").Count!=1)throw new InvalidOperationException("Original GM row schema changed.");docs[row]=Regex.Replace(rowOwner,@"(?m)^  m_Layer:","  - component: {fileID: "+RowComponent+"}"+nl+"  m_Layer:");
            string Component(string id,string gameObject,string script,string field,string target)=>string.Join(nl,new[]{"--- !u!114 &"+id,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+gameObject+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+script+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  "+field+": {fileID: "+target+"}",""});return new UTF8Encoding(false).GetBytes(string.Concat(order.Select(id=>docs[id]))+Component(ComponentId,go,ScriptGuid,"bindings",map)+Component(RowComponent,row,RowScript,"caption",caption));
        }
        static void RewriteRects(Dictionary<string,string> docs,Dictionary<string,Vector2[]> edits)
        {
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            foreach(var edit in edits)
            {
                if(!docs.TryGetValue(edit.Key,out string doc)||Header.Match(doc).Groups[1].Value!="224"||Regex.Matches(doc,fields).Count!=4)throw new InvalidOperationException("Original GM Rect schema changed.");
                docs[edit.Key]=Regex.Replace(doc,fields,m=>{var v=edit.Value[m.Groups["field"].Value=="AnchorMin"?0:m.Groups["field"].Value=="AnchorMax"?1:m.Groups["field"].Value=="AnchoredPosition"?2:3];return "  m_"+m.Groups["field"].Value+": {x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";});
            }
        }
        static Dictionary<string,string> Documents(byte[] bytes,out string[] order)
        {
            var parts=Regex.Split(new UTF8Encoding(false,true).GetString(bytes),@"(?=^---)",RegexOptions.Multiline);if(!Regex.IsMatch(parts[0],@"\A(?:\uFEFF)?%YAML 1\.1\r?\n%TAG !u! tag:unity3d\.com,2011:\r?\n+\z"))throw new InvalidOperationException("Invalid GM source header.");var docs=new Dictionary<string,string>{{"Header",parts[0]}};var ids=new List<string>{"Header"};foreach(string part in parts.Skip(1)){var m=Header.Match(part);if(!m.Success||docs.ContainsKey(m.Groups[2].Value))throw new InvalidOperationException("Invalid/duplicate GM source identity.");docs.Add(m.Groups[2].Value,part);ids.Add(m.Groups[2].Value);}order=ids.ToArray();return docs;
        }
        static string Id(Object value)
        {var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(value);if(source)value=source;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=SourceGuid)throw new InvalidOperationException("GM role escaped original source identity.");return id.ToString(CultureInfo.InvariantCulture);}
        static bool Standard(Vector2 v)=>(v.x==0||v.x==.5f||v.x==1)&&(v.y==0||v.y==.5f||v.y==1);
        static string Hash(byte[] bytes){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
