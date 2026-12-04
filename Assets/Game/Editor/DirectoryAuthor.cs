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
    public static class DirectoryAuthor
    {
        const string Asset="Assets/Game/Modules/Arena/Res/Prefab/ArenaDirectory.prefab",SourceGuid="158375bb9d3b6fb4893425b8fefb40d0";
        const string PageScript="73135b17a4f746b282af507f8f7b0cde",RowScript="79b50c56b8734f71b259e0fe7c28d2ac",LineScript="8a05cdf08b084019b9e24c1d7f185785";
        static readonly string[] Components={"9217422721735357810","9217422721735357811","9217422721735357812","9217422721735357813"};
        static readonly Regex Header=new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        sealed class Plan{public string Id,Go,Script,Field,Target;}
        public static void Configure(BindingMap map)
        {
            var root=(RectTransform)map.transform;var parent=root.parent;int sibling=root.GetSiblingIndex();var state=(root.anchorMin,root.anchorMax,root.pivot,root.anchoredPosition3D,root.sizeDelta,root.localScale,root.localRotation);GameObject reference=null;
            try
            {
                if(root.rect.width<=0||root.rect.height<=0)
                {reference=new GameObject("DirectoryReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);if(root.gameObject.scene.IsValid()&&root.gameObject.scene!=reference.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(reference,root.gameObject.scene);root.SetParent(reference.transform,false);}
                var row=map.Require<GameObject>("row");var rowSurface=Role(row.transform,"Rule separator/Decoration");ConfigureLine(rowSurface);
                var choice=map.Require<GameObject>("choice").GetComponent<BindingMap>().Require<RectTransform>("body");ConfigureLine(Role(choice,"Column divider/Decoration"));
                (row.GetComponent<DirectoryRowLayout>()??row.AddComponent<DirectoryRowLayout>()).Configure(row.GetComponent<BindingMap>());
                var layout=map.GetComponent<DirectoryLayout>()??map.gameObject.AddComponent<DirectoryLayout>();layout.Configure(map);layout.SetLayoutHorizontal();layout.SetLayoutVertical();
            }
            finally
            {
                if(reference){root.SetParent(parent,false);root.SetSiblingIndex(sibling);root.anchorMin=state.Item1;root.anchorMax=state.Item2;root.pivot=state.Item3;root.anchoredPosition3D=state.Item4;root.sizeDelta=state.Item5;root.localScale=state.Item6;root.localRotation=state.Item7;Object.DestroyImmediate(reference);}
            }
        }
        static void ConfigureLine(RectTransform surface)=>(surface.GetComponent<DirectoryLineLayout>()??surface.gameObject.AddComponent<DirectoryLineLayout>()).Configure(Role(surface,"Vertical rule sprite"));
        static RectTransform Role(Transform parent,string path){var r=parent.Find(NodeLabel.Path(path)) as RectTransform;if(!r)throw new InvalidOperationException("Missing original directory author role: "+path);return r;}
        public static void Generate()
        {
            string path=AssetNamePaths.ResolveAsset(Asset);byte[] original=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");var docs=Documents(original,out _);
            if(docs.ContainsKey(Components[0]))
            {var existing=NameAssetDb.LoadAssetAtPath<GameObject>(Asset).GetComponent<DirectoryLayout>();if(!existing||Components.Any(id=>!docs.ContainsKey(id))||existing.OwnedRects().Any(r=>!Standard(r.anchorMin)||!Standard(r.anchorMax)))throw new InvalidOperationException("Directory88 transaction is incomplete.");return;}
            var edits=new Dictionary<string,Vector2[]>();var plans=new List<Plan>();var reference=new GameObject("DirectoryReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
            try
            {
                var root=(GameObject)NamePrefabs.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Asset),reference.transform);var map=root.GetComponent<BindingMap>();Configure(map);
                foreach(var r in root.GetComponent<DirectoryLayout>().OwnedRects())edits.Add(Id(r),new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});
                var ids=edits.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();if(ids.Length!=88||Hash(Encoding.UTF8.GetBytes(string.Join("\n",ids)))!="b4b762f78b0f6670f239cdcf82012b9d5798b1be2e68ff773ac7c068d93754f0")throw new InvalidOperationException("Original directory88 identities changed.");
                if(Hash(Encoding.UTF8.GetBytes(string.Concat(ids.Select(id=>docs[id]))))!="720db68d59301c22ece1479b484c86caa699c10a31059d701bf2ad797837fed9")throw new InvalidOperationException("Original directory88 document bytes changed.");
                var row=map.Require<GameObject>("row");var rowLine=Role(row.transform,"Rule separator/Decoration").GetComponent<DirectoryLineLayout>();var choice=map.Require<GameObject>("choice").GetComponent<BindingMap>().Require<RectTransform>("body");var choiceLine=Role(choice,"Column divider/Decoration").GetComponent<DirectoryLineLayout>();
                plans.Add(new Plan{Id=Components[0],Go=Id(root),Script=PageScript,Field="bindings",Target=Id(map)});plans.Add(new Plan{Id=Components[1],Go=Id(row),Script=RowScript,Field="bindings",Target=Id(row.GetComponent<BindingMap>())});
                plans.Add(new Plan{Id=Components[2],Go=Id(rowLine.gameObject),Script=LineScript,Field="line",Target=Id(rowLine.Line)});plans.Add(new Plan{Id=Components[3],Go=Id(choiceLine.gameObject),Script=LineScript,Field="line",Target=Id(choiceLine.Line)});
            }
            finally{Object.DestroyImmediate(reference);}
            byte[] merged=Merge(original,edits,plans);string folder=Environment.GetEnvironmentVariable("ASTRAL_DIRECTORY_AUTHOR_QA");
            if(!string.IsNullOrWhiteSpace(folder))
            {
                folder=Path.GetFullPath(folder);string n=folder.Replace('\\','/');if(!n.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||n.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("Directory diagnostics require an explicit D artifacts path.");folder=Path.Combine(folder,"Directory"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);File.WriteAllBytes(Path.Combine(folder,"Original.prefab"),original);File.WriteAllBytes(Path.Combine(folder,"Original.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(folder,"Candidate.prefab"),merged);
            }
            try
            {File.WriteAllBytes(path,merged);NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);if(!merged.SequenceEqual(File.ReadAllBytes(path))||!meta.SequenceEqual(File.ReadAllBytes(path+".meta")))throw new InvalidOperationException("Directory import changed strict88 transaction bytes/meta.");}
            catch
            {File.WriteAllBytes(path,original);File.WriteAllBytes(path+".meta",meta);try{NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);}finally{File.WriteAllBytes(path,original);File.WriteAllBytes(path+".meta",meta);}throw;}
        }
        static byte[] Merge(byte[] original,Dictionary<string,Vector2[]> edits,List<Plan> plans)
        {
            var docs=Documents(original,out var order);if(edits.Count!=88||plans.Count!=4||plans.Select(p=>p.Id).Distinct().Count()!=4||plans.Select(p=>p.Go).Distinct().Count()!=4||!plans.Select(p=>p.Id).SequenceEqual(Components)||plans.Any(p=>docs.ContainsKey(p.Id)))throw new InvalidOperationException("Directory transaction scope changed.");
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            foreach(var edit in edits)
            {
                if(!docs.TryGetValue(edit.Key,out string doc)||Header.Match(doc).Groups[1].Value!="224"||Regex.Matches(doc,fields).Count!=4)throw new InvalidOperationException("Original directory Rect schema changed.");
                docs[edit.Key]=Regex.Replace(doc,fields,m=>{var v=edit.Value[m.Groups["field"].Value=="AnchorMin"?0:m.Groups["field"].Value=="AnchorMax"?1:m.Groups["field"].Value=="AnchoredPosition"?2:3];return "  m_"+m.Groups["field"].Value+": {x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";});
            }
            var added=new StringBuilder();for(int i=0;i<plans.Count;i++)
            {
                var plan=plans[i];string expected=i==0?PageScript:i==1?RowScript:LineScript;if(plan.Script!=expected||plan.Field!=(i<2?"bindings":"line")||!docs.ContainsKey(plan.Target)||!docs.TryGetValue(plan.Go,out string owner)||Header.Match(owner).Groups[1].Value!="1"||Regex.Matches(owner,@"(?m)^  m_Layer:").Count!=1)throw new InvalidOperationException("Directory component schema changed.");
                string nl=owner.Contains("\r\n")?"\r\n":"\n";docs[plan.Go]=Regex.Replace(owner,@"(?m)^  m_Layer:","  - component: {fileID: "+plan.Id+"}"+nl+"  m_Layer:");added.Append(string.Join(nl,new[]{"--- !u!114 &"+plan.Id,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+plan.Go+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+plan.Script+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  "+plan.Field+": {fileID: "+plan.Target+"}",""}));
            }
            return new UTF8Encoding(false).GetBytes(string.Concat(order.Select(id=>docs[id]))+added);
        }
        static Dictionary<string,string> Documents(byte[] bytes,out string[] order)
        {
            var parts=Regex.Split(new UTF8Encoding(false,true).GetString(bytes),@"(?=^---)",RegexOptions.Multiline);if(!Regex.IsMatch(parts[0],@"\A(?:\uFEFF)?%YAML 1\.1\r?\n%TAG !u! tag:unity3d\.com,2011:\r?\n+\z"))throw new InvalidOperationException("Invalid original directory header.");var docs=new Dictionary<string,string>{{"Header",parts[0]}};var ids=new List<string>{"Header"};foreach(string part in parts.Skip(1)){var m=Header.Match(part);if(!m.Success||docs.ContainsKey(m.Groups[2].Value))throw new InvalidOperationException("Invalid/duplicate directory identity.");docs.Add(m.Groups[2].Value,part);ids.Add(m.Groups[2].Value);}order=ids.ToArray();return docs;
        }
        static string Id(Object value){var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(value);if(source)value=source;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=SourceGuid)throw new InvalidOperationException("Directory author escaped original ownscope identity.");return id.ToString(CultureInfo.InvariantCulture);}
        static bool Standard(Vector2 v)=>(v.x==0||v.x==.5f||v.x==1)&&(v.y==0||v.y==.5f||v.y==1);
        static string Hash(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
