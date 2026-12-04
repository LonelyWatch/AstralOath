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
    public static class MailAnchorAuthor
    {
        const string Asset="Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab",SourceGuid="31809db8e5279b341b34ecb1fb41e960",Script="8d22ef003b8343258f70ddc70f93a1af";
        static readonly string[] Components={"9217422721735357840","9217422721735357841","9217422721735357842"};
        static readonly Regex Header=new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        sealed class Plan{public string Id,Go,Target;public int Section;}
        public static void Configure(BindingMap map)
        {
            var root=(RectTransform)map.transform;var parent=root.parent;int sibling=root.GetSiblingIndex();var state=(root.anchorMin,root.anchorMax,root.pivot,root.anchoredPosition3D,root.sizeDelta,root.localScale,root.localRotation);GameObject reference=null;
            try
            {
                if(root.rect.width<=0||root.rect.height<=0){reference=new GameObject("MailAuthorRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);if(root.gameObject.scene.IsValid()&&root.gameObject.scene!=reference.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(reference,root.gameObject.scene);root.SetParent(reference.transform,false);}
                Part(map.Require<GameObject>("row").GetComponent<BindingMap>(),MailLayout.Section.Row);Part(map,MailLayout.Section.Reward);Part(map,MailLayout.Section.Page);
            }
            finally{if(reference){root.SetParent(parent,false);root.SetSiblingIndex(sibling);root.anchorMin=state.Item1;root.anchorMax=state.Item2;root.pivot=state.Item3;root.anchoredPosition3D=state.Item4;root.sizeDelta=state.Item5;root.localScale=state.Item6;root.localRotation=state.Item7;Object.DestroyImmediate(reference);}}
        }
        static MailLayout Part(BindingMap map,MailLayout.Section section)
        {
            var owner=section==MailLayout.Section.Reward?map.Require<GameObject>("reward"):map.gameObject;var layout=owner.GetComponent<MailLayout>()??owner.AddComponent<MailLayout>();layout.Configure(map,section);return layout;
        }
        public static void Generate()
        {
            string path=AssetNamePaths.ResolveAsset(Asset);byte[] before=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");var docs=Documents(before,out _);
            if(docs.ContainsKey(Components[0]))
            {
                var saved=NameAssetDb.LoadAssetAtPath<GameObject>(Asset);var layouts=saved.GetComponentsInChildren<MailLayout>(true);var reward=layouts.Single(x=>x.Part==MailLayout.Section.Reward);var all=layouts.SelectMany(x=>x.OwnedRects()).Concat(reward.AuthoredTiles()).ToArray();
                if(layouts.Length!=3||all.Length!=86||all.Distinct().Count()!=86||all.Any(r=>!Standard(r.anchorMin)||!Standard(r.anchorMax)))throw new InvalidOperationException("Mail86 migration is incomplete.");return;
            }
            var edits=new Dictionary<string,Vector2[]>();var plans=new List<Plan>();var reference=new GameObject("MailAuthorRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
            try
            {
                var root=(GameObject)NamePrefabs.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Asset),reference.transform);var map=root.GetComponent<BindingMap>();Configure(map);
                var layouts=root.GetComponentsInChildren<MailLayout>(true);if(layouts.Length!=3)throw new InvalidOperationException("Mail must retain exactly3 existing layout surfaces.");
                foreach(var section in new[]{MailLayout.Section.Page,MailLayout.Section.Row,MailLayout.Section.Reward})
                {
                    var layout=layouts.Single(x=>x.Part==section);foreach(var r in layout.OwnedRects())Add(r);if(section==MailLayout.Section.Reward)foreach(var r in layout.AuthoredTiles())Add(r);
                    var target=section==MailLayout.Section.Row?map.Require<GameObject>("row").GetComponent<BindingMap>():map;plans.Add(new Plan{Id=Components[(int)section],Go=Id(layout.gameObject),Target=Id(target),Section=(int)section});
                }
                void Add(RectTransform r)=>edits.Add(Id(r),new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});
                var ids=edits.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();if(ids.Length!=86||Hash(Encoding.UTF8.GetBytes(string.Join("\n",ids)))!="34e74a1c789cb20fbcaf7120ebd6f3ac326f536146dc5629da01b179136048e2"||Hash(Encoding.UTF8.GetBytes(string.Concat(ids.Select(id=>docs[id]))))!="cc25aea09349a1caa929846a90c65728cbf7f39dd042d2f55ac5e1a400f9f704")throw new InvalidOperationException("Original Mail86 identities/documents changed.");
            }
            finally{Object.DestroyImmediate(reference);}
            byte[] after=Merge(before,edits,plans);string folder=Environment.GetEnvironmentVariable("ASTRAL_MAIL_ANCHOR_AUTHOR_QA");
            if(!string.IsNullOrWhiteSpace(folder))
            {
                folder=Path.GetFullPath(folder);string n=folder.Replace('\\','/');if(!n.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||n.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("Mail diagnostics require an explicit D artifacts path.");folder=Path.Combine(folder,"Mail"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);File.WriteAllBytes(Path.Combine(folder,"Original.prefab"),before);File.WriteAllBytes(Path.Combine(folder,"Original.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(folder,"Candidate.prefab"),after);
            }
            try{File.WriteAllBytes(path,after);NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);if(!after.SequenceEqual(File.ReadAllBytes(path))||!meta.SequenceEqual(File.ReadAllBytes(path+".meta")))throw new InvalidOperationException("Mail import changed strict86 transaction bytes/meta.");}
            catch{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);try{NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);}finally{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);}throw;}
        }
        static byte[] Merge(byte[] original,Dictionary<string,Vector2[]> edits,List<Plan> plans)
        {
            var docs=Documents(original,out var order);if(edits.Count!=86||plans.Count!=3||plans.Select(p=>p.Go).Distinct().Count()!=3||!plans.Select(p=>p.Id).SequenceEqual(Components)||plans.Any(p=>docs.ContainsKey(p.Id)))throw new InvalidOperationException("Mail transaction scope changed.");
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            foreach(var edit in edits)
            {
                if(!docs.TryGetValue(edit.Key,out string doc)||Header.Match(doc).Groups[1].Value!="224"||Regex.Matches(doc,fields).Count!=4||edit.Value.Length!=4||!Standard(edit.Value[0])||!Standard(edit.Value[1]))throw new InvalidOperationException("Original Mail Rect schema changed.");
                docs[edit.Key]=Regex.Replace(doc,fields,m=>{var v=edit.Value[m.Groups["field"].Value=="AnchorMin"?0:m.Groups["field"].Value=="AnchorMax"?1:m.Groups["field"].Value=="AnchoredPosition"?2:3];return "  m_"+m.Groups["field"].Value+": {x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";});
            }
            var added=new StringBuilder();for(int i=0;i<plans.Count;i++)
            {
                var p=plans[i];if(p.Section!=i||!docs.TryGetValue(p.Target,out string target)||Header.Match(target).Groups[1].Value!="114"||!target.Contains("  entries:")||!docs.TryGetValue(p.Go,out string owner)||Header.Match(owner).Groups[1].Value!="1"||Regex.Matches(owner,@"(?m)^  m_Layer:").Count!=1)throw new InvalidOperationException("Mail component schema changed.");
                string nl=owner.Contains("\r\n")?"\r\n":"\n";docs[p.Go]=Regex.Replace(owner,@"(?m)^  m_Layer:","  - component: {fileID: "+p.Id+"}"+nl+"  m_Layer:");added.Append(string.Join(nl,new[]{"--- !u!114 &"+p.Id,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+p.Go+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+Script+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  bindings: {fileID: "+p.Target+"}","  section: "+p.Section,""}));
            }
            return new UTF8Encoding(false).GetBytes(string.Concat(order.Select(id=>docs[id]))+added);
        }
        static Dictionary<string,string> Documents(byte[] bytes,out string[] order)
        {
            var parts=Regex.Split(new UTF8Encoding(false,true).GetString(bytes),@"(?=^---)",RegexOptions.Multiline);if(!Regex.IsMatch(parts[0],@"\A(?:\uFEFF)?%YAML 1\.1\r?\n%TAG !u! tag:unity3d\.com,2011:\r?\n+\z"))throw new InvalidOperationException("Invalid original Mail header.");var docs=new Dictionary<string,string>{{"Header",parts[0]}};var ids=new List<string>{"Header"};foreach(string part in parts.Skip(1)){var m=Header.Match(part);if(!m.Success||docs.ContainsKey(m.Groups[2].Value))throw new InvalidOperationException("Invalid/duplicate Mail identity.");docs.Add(m.Groups[2].Value,part);ids.Add(m.Groups[2].Value);}order=ids.ToArray();return docs;
        }
        static string Id(Object value){var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(value);if(source)value=source;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=SourceGuid)throw new InvalidOperationException("Mail author escaped original ownscope identity.");return id.ToString(CultureInfo.InvariantCulture);}
        static bool Standard(Vector2 v)=>(v.x==0||v.x==.5f||v.x==1)&&(v.y==0||v.y==.5f||v.y==1);
        static string Hash(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
