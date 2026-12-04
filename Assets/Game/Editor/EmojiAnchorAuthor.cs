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
    public static class EmojiAnchorAuthor
    {
        const string Asset="Assets/Game/Modules/Arena/Res/Prefab/ArenaRoom.prefab",SourceGuid="45f8a0dc03e3c5547b870dcf1ed8258d",Script="112e3cdcf22745f1a9fbdeceb41f5539";
        static readonly string[] Components={"9217422721735357860","9217422721735357861"};
        static readonly Regex Header=new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        sealed class Plan{public string Id,Go,Target;public int Section;}
        public static void Configure(BindingMap map)
        {
            if(!map||EditorUtility.IsPersistent(map)||!map.gameObject.scene.IsValid()||map.gameObject.activeSelf||!(map.transform.parent is RectTransform page))throw new InvalidOperationException("Emoji author requires a closed nonpersistent picker clone under its room.");
            var parent=page.parent;int sibling=page.GetSiblingIndex();bool pageActive=page.gameObject.activeSelf;var state=(page.anchorMin,page.anchorMax,page.pivot,page.anchoredPosition3D,page.sizeDelta,page.localScale,page.localRotation);GameObject reference=null;var scroll=map.Require<ScrollRect>("choices");
            try
            {
                if(page.rect.width<=0||page.rect.height<=0){reference=new GameObject("EmojiAuthorRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);if(page.gameObject.scene.IsValid()&&page.gameObject.scene!=reference.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(reference,page.gameObject.scene);page.SetParent(reference.transform,false);}
                // Native VLG must allocate its real146 rows before converting their children.
                // This only activates the isolated author clone; no Binder is a prefab component.
                if(!pageActive)page.gameObject.SetActive(true);map.gameObject.SetActive(true);LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
                Part(map,EmojiLayout.Section.Grid);Part(map,EmojiLayout.Section.Frame);LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            }
            finally
            {
                map.gameObject.SetActive(false);if(!pageActive)page.gameObject.SetActive(false);
                // Actual Before proves Scrollbar replaces both anchor vectors with fullX/liveY.
                // Store its neutral standard declaration after disabling the native tracker.
                var thumb=scroll.verticalScrollbar.handleRect;thumb.anchorMin=Vector2.zero;thumb.anchorMax=Vector2.one;thumb.anchoredPosition=Vector2.zero;thumb.sizeDelta=Vector2.zero;
                if(reference){page.SetParent(parent,false);page.SetSiblingIndex(sibling);page.anchorMin=state.Item1;page.anchorMax=state.Item2;page.pivot=state.Item3;page.anchoredPosition3D=state.Item4;page.sizeDelta=state.Item5;page.localScale=state.Item6;page.localRotation=state.Item7;Object.DestroyImmediate(reference);}
            }
        }
        static EmojiLayout Part(BindingMap map,EmojiLayout.Section section){var owner=section==EmojiLayout.Section.Frame?map.gameObject:map.Require<ScrollRect>("choices").content.gameObject;var layout=owner.GetComponent<EmojiLayout>()??owner.AddComponent<EmojiLayout>();layout.Configure(map,section);return layout;}
        public static void Generate()
        {
            string path=AssetNamePaths.ResolveAsset(Asset);byte[] before=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");var docs=Documents(before,out _);
            if(docs.ContainsKey(Components[0])){var saved=NameAssetDb.LoadAssetAtPath<GameObject>(Asset);var layouts=saved.GetComponentsInChildren<EmojiLayout>(true);var all=layouts.SelectMany(x=>x.OwnedRects()).ToArray();if(layouts.Length!=2||all.Length!=139||all.Distinct().Count()!=139||all.Any(r=>!Standard(r.anchorMin)||!Standard(r.anchorMax)))throw new InvalidOperationException("Emoji139 migration incomplete.");return;}
            var edits=new Dictionary<string,Vector2[]>();var plans=new List<Plan>();var reference=new GameObject("EmojiAuthorRef",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
            try
            {
                var root=(GameObject)NamePrefabs.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Asset),reference.transform);var picker=root.GetComponent<BindingMap>().Require<GameObject>("emojiPicker").GetComponent<BindingMap>();Configure(picker);
                foreach(var section in new[]{EmojiLayout.Section.Frame,EmojiLayout.Section.Grid}){var layout=(section==EmojiLayout.Section.Frame?picker.gameObject:picker.Require<ScrollRect>("choices").content.gameObject).GetComponent<EmojiLayout>();foreach(var r in layout.OwnedRects())edits.Add(Id(r),new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});plans.Add(new Plan{Id=Components[(int)section],Go=Id(layout.gameObject),Target=Id(picker),Section=(int)section});}
                var ids=edits.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();if(ids.Length!=139||Hash(Encoding.UTF8.GetBytes(string.Join("\n",ids)))!="d04e56766a36575b18de06f1c5d36f1623996f079d3e19f9a082be5b2618f874"||Hash(Encoding.UTF8.GetBytes(string.Concat(ids.Select(id=>docs[id]))))!="3c993b1e6b037c90f96f25f6c93f1ac17f99d17f41c45c5b91de4c63c273ae9d")throw new InvalidOperationException("Original Emoji139 identities/documents changed.");
            }
            finally{Object.DestroyImmediate(reference);}
            byte[] after=Merge(before,edits,plans);string folder=Environment.GetEnvironmentVariable("ASTRAL_EMOJI_ANCHOR_AUTHOR_QA");
            if(!string.IsNullOrWhiteSpace(folder))
            {
                folder=Path.GetFullPath(folder);string n=folder.Replace('\\','/');if(!n.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||n.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("Emoji diagnostics require an explicit D artifacts path.");folder=Path.Combine(folder,"Emoji"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);File.WriteAllBytes(Path.Combine(folder,"Original.prefab"),before);File.WriteAllBytes(Path.Combine(folder,"Original.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(folder,"Candidate.prefab"),after);
            }
            try{File.WriteAllBytes(path,after);NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);if(!after.SequenceEqual(File.ReadAllBytes(path))||!meta.SequenceEqual(File.ReadAllBytes(path+".meta")))throw new InvalidOperationException("Emoji import changed strict139 transaction bytes/meta.");}
            catch{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);try{NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);}finally{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);}throw;}
        }
        static byte[] Merge(byte[] original,Dictionary<string,Vector2[]> edits,List<Plan> plans)
        {
            var docs=Documents(original,out var order);if(edits.Count!=139||plans.Count!=2||plans.Select(p=>p.Go).Distinct().Count()!=2||!plans.Select(p=>p.Id).SequenceEqual(Components)||plans.Any(p=>docs.ContainsKey(p.Id)))throw new InvalidOperationException("Emoji transaction scope changed.");
            const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";
            foreach(var edit in edits)
            {
                if(!docs.TryGetValue(edit.Key,out string doc)||Header.Match(doc).Groups[1].Value!="224"||Regex.Matches(doc,fields).Count!=4||edit.Value.Length!=4||!Standard(edit.Value[0])||!Standard(edit.Value[1]))throw new InvalidOperationException("Original Emoji Rect schema changed.");
                docs[edit.Key]=Regex.Replace(doc,fields,m=>{var v=edit.Value[m.Groups["field"].Value=="AnchorMin"?0:m.Groups["field"].Value=="AnchorMax"?1:m.Groups["field"].Value=="AnchoredPosition"?2:3];return "  m_"+m.Groups["field"].Value+": {x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";});
            }
            var added=new StringBuilder();for(int i=0;i<plans.Count;i++)
            {
                var p=plans[i];if(p.Section!=i||!docs.TryGetValue(p.Target,out string target)||!target.Contains("  entries:")||Header.Match(target).Groups[1].Value!="114"||!docs.TryGetValue(p.Go,out string owner)||Header.Match(owner).Groups[1].Value!="1"||Regex.Matches(owner,@"(?m)^  m_Layer:").Count!=1)throw new InvalidOperationException("Emoji component schema changed.");
                string nl=owner.Contains("\r\n")?"\r\n":"\n";docs[p.Go]=Regex.Replace(owner,@"(?m)^  m_Layer:","  - component: {fileID: "+p.Id+"}"+nl+"  m_Layer:");added.Append(string.Join(nl,new[]{"--- !u!114 &"+p.Id,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+p.Go+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+Script+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  bindings: {fileID: "+p.Target+"}","  section: "+p.Section,""}));
            }
            return new UTF8Encoding(false).GetBytes(string.Concat(order.Select(id=>docs[id]))+added);
        }
        static Dictionary<string,string> Documents(byte[] bytes,out string[] order)
        {
            var parts=Regex.Split(new UTF8Encoding(false,true).GetString(bytes),@"(?=^---)",RegexOptions.Multiline);if(!Regex.IsMatch(parts[0],@"\A(?:\uFEFF)?%YAML 1\.1\r?\n%TAG !u! tag:unity3d\.com,2011:\r?\n+\z"))throw new InvalidOperationException("Invalid original Emoji header.");var docs=new Dictionary<string,string>{{"Header",parts[0]}};var ids=new List<string>{"Header"};foreach(string part in parts.Skip(1)){var m=Header.Match(part);if(!m.Success||docs.ContainsKey(m.Groups[2].Value))throw new InvalidOperationException("Invalid/duplicate Emoji identity.");docs.Add(m.Groups[2].Value,part);ids.Add(m.Groups[2].Value);}order=ids.ToArray();return docs;
        }
        static string Id(Object value){var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(value);if(source)value=source;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=SourceGuid)throw new InvalidOperationException("Emoji author escaped original ownscope identity.");return id.ToString(CultureInfo.InvariantCulture);}
        static bool Standard(Vector2 v)=>(v.x==0||v.x==.5f||v.x==1)&&(v.y==0||v.y==.5f||v.y==1);
        static string Hash(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
