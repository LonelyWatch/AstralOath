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
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Editor
{
    public static class ChannelAnchorAuthor
    {
        const string Asset="Assets/Game/Modules/ChannelChat/Res/Prefab/ChannelChat.prefab",SourceGuid="27762c722f0cc8546a19a9b0d64b5d4d",IdsHash="697e7cc776783f6c479c422d1b43c4421f02a2d67a9e72b245e9690c206b2008",DocsHash="d259fa46dbbb1228e911a40d8bdf365b93d108782f196879466f1dcca7cbbcd2";
        static readonly Regex Header=new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        sealed class Target{internal RectTransform Rect;internal Vector2 Parent;internal bool Viewport;}
        static List<Target> Targets(BindingMap map)
        {
            var list=new List<Target>();void Add(RectTransform rect,Vector2 parent,bool viewport){if(!rect||list.Any(x=>x.Rect==rect))throw new InvalidOperationException("Original channel role missing or duplicated.");list.Add(new Target{Rect=rect,Parent=parent,Viewport=viewport});}
            Add(map.Require<TMP_InputField>("input").textViewport,new Vector2(339.9f,59.4f)*1.5f,true);foreach(var key in new[]{"favoriteInput","channelInput"})Add(map.Require<TMP_InputField>(key).textViewport,new Vector2(281,55)*1.5f,true);for(int i=0;i<5;i++)Add(map.Require<TMP_InputField>("keyword"+i).textViewport,new Vector2(320,51)*1.5f,true);
            var row=map.Require<GameObject>("row").GetComponent<BindingMap>();Add(row.Require<Image>("face").rectTransform,new Vector2(63,63)*1.5f,false);foreach(var key in new[]{"rewardHeroBase","rewardIcon","rewardHeroRing"})Add(row.Require<Image>(key).rectTransform,new Vector2(53,54)*1.5f,false);var reward=row.Require<GameButton>("rewardButton").transform;for(int i=0;i<5;i++){var star=reward.Find(NodeLabel.Path("Star "+i));if(!star||!star.GetComponent<Image>())throw new InvalidOperationException("Original channel star role missing.");Add((RectTransform)star,new Vector2(53,54)*1.5f,false);}if(list.Count!=17)throw new InvalidOperationException("Original channel17 role count changed.");return list;
        }
        static void ParentContract(Target target)
        {
            var parent=target.Rect.parent as RectTransform;if(!parent||parent.anchorMin.x!=parent.anchorMax.x||parent.anchorMin.y!=parent.anchorMax.y||!Standard(parent.anchorMin)||parent.sizeDelta.x!=target.Parent.x||parent.sizeDelta.y!=target.Parent.y||parent.rect.width!=target.Parent.x||parent.rect.height!=target.Parent.y||parent.GetComponent<LayoutGroup>()||parent.GetComponent<AspectRatioFitter>()||parent.GetComponent<ContentSizeFitter>())throw new InvalidOperationException("Channel fixed logical parent contract changed.");
        }
        static Vector2[] ConvertFields(Vector2 min,Vector2 max,Vector2 position,Vector2 size,Vector2 pivot,Vector2 parent,bool viewport)
        {
            var nextMin=viewport?Vector2.zero:Vector2.one*.5f;var nextMax=viewport?Vector2.one:nextMin;var span=max-min;var nextSpan=nextMax-nextMin;return new[]{nextMin,nextMax,position+Vector2.Scale(parent,min+Vector2.Scale(span,pivot)-nextMin-Vector2.Scale(nextSpan,pivot)),size+Vector2.Scale(parent,span-nextSpan)};
        }
        static Vector2[] Values(Target target){ParentContract(target);var r=target.Rect;return ConvertFields(r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta,r.pivot,target.Parent,target.Viewport);}
        public static void Configure(BindingMap map)
        {
            if(!map||EditorUtility.IsPersistent(map)||!map.gameObject.scene.IsValid())throw new InvalidOperationException("Channel author requires a nonpersistent source clone.");foreach(var t in Targets(map)){var v=Values(t);t.Rect.anchorMin=v[0];t.Rect.anchorMax=v[1];t.Rect.anchoredPosition=v[2];t.Rect.sizeDelta=v[3];NamePrefabs.RecordPrefabInstancePropertyModifications(t.Rect);}
        }
        public static void Generate()
        {
            string path=AssetNamePaths.ResolveAsset(Asset);byte[] original=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");var docs=Documents(original,out _);var source=NameAssetDb.LoadAssetAtPath<GameObject>(Asset);var map=source.GetComponent<BindingMap>();var targets=Targets(map);foreach(var t in targets)ParentContract(t);
            var face=map.Require<GameObject>("row").GetComponent<BindingMap>().Require<Image>("face");
            var faceSource=NamePrefabs.GetCorrespondingObjectFromOriginalSource(face);
            if(faceSource&&AssetDatabase.GetAssetPath(faceSource)==CommonUiPrefabs.AvatarPath)
            {
                if(targets.Any(t=>!Standard(t.Rect.anchorMin)||!Standard(t.Rect.anchorMax)))throw new InvalidOperationException("Shared channel face has a noncanonical role.");
                return;
            }
            var ids=targets.Select(t=>Id(t.Rect)).OrderBy(x=>x,StringComparer.Ordinal).ToArray();if(ids.Length!=17||Hash(Encoding.UTF8.GetBytes(string.Join("\n",ids)))!=IdsHash)throw new InvalidOperationException("Original channel17 identities changed.");if(targets.All(t=>Standard(t.Rect.anchorMin)&&Standard(t.Rect.anchorMax)))return;if(Hash(Encoding.UTF8.GetBytes(string.Concat(ids.Select(id=>docs[id]))))!=DocsHash)throw new InvalidOperationException("Original channel17 documents changed.");
            var edits=targets.ToDictionary(t=>Id(t.Rect),Values);byte[] candidate=Merge(original,edits);string folder=Environment.GetEnvironmentVariable("ASTRAL_CHANNEL_AUTHOR_QA");if(!string.IsNullOrWhiteSpace(folder)){folder=Path.GetFullPath(folder);string n=folder.Replace('\\','/');if(!n.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||n.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("Channel diagnostics require D artifacts.");folder=Path.Combine(folder,"Channel"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);File.WriteAllBytes(Path.Combine(folder,"Original.prefab"),original);File.WriteAllBytes(Path.Combine(folder,"Original.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(folder,"Candidate.prefab"),candidate);}
            try{File.WriteAllBytes(path,candidate);NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);if(!candidate.SequenceEqual(File.ReadAllBytes(path))||!meta.SequenceEqual(File.ReadAllBytes(path+".meta")))throw new InvalidOperationException("Channel import changed strict17 transaction bytes/meta.");}catch{File.WriteAllBytes(path,original);File.WriteAllBytes(path+".meta",meta);try{NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);}finally{File.WriteAllBytes(path,original);File.WriteAllBytes(path+".meta",meta);}throw;}
        }
        static byte[] Merge(byte[] original,Dictionary<string,Vector2[]> edits)
        {
            var docs=Documents(original,out var order);if(edits.Count!=17||Hash(Encoding.UTF8.GetBytes(string.Join("\n",edits.Keys.OrderBy(x=>x,StringComparer.Ordinal))))!=IdsHash)throw new InvalidOperationException("Channel transaction identities changed.");const string fields=@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}";foreach(var edit in edits){if(!docs.TryGetValue(edit.Key,out string d)||Header.Match(d).Groups[1].Value!="224"||Regex.Matches(d,fields).Count!=4||edit.Value.Length!=4||!Standard(edit.Value[0])||!Standard(edit.Value[1]))throw new InvalidOperationException("Channel Rect schema changed.");docs[edit.Key]=Regex.Replace(d,fields,m=>{int index=m.Groups["field"].Value=="AnchorMin"?0:m.Groups["field"].Value=="AnchorMax"?1:m.Groups["field"].Value=="AnchoredPosition"?2:3;var v=edit.Value[index];return "  m_"+m.Groups["field"].Value+": {x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";});}return new UTF8Encoding(false).GetBytes(string.Concat(order.Select(id=>docs[id])));
        }
        static Dictionary<string,string> Documents(byte[] raw,out string[] order)
        {
            var parts=Regex.Split(new UTF8Encoding(false,true).GetString(raw),@"(?=^---)",RegexOptions.Multiline);if(!Regex.IsMatch(parts[0],@"\A(?:\uFEFF)?%YAML 1\.1\r?\n%TAG !u! tag:unity3d\.com,2011:\r?\n+\z"))throw new InvalidOperationException("Channel header changed.");var docs=new Dictionary<string,string>{{"Header",parts[0]}};var ids=new List<string>{"Header"};foreach(var part in parts.Skip(1)){var m=Header.Match(part);if(!m.Success||docs.ContainsKey(m.Groups[2].Value))throw new InvalidOperationException("Channel duplicate/unknown identity.");docs.Add(m.Groups[2].Value,part);ids.Add(m.Groups[2].Value);}order=ids.ToArray();return docs;
        }
        static string Id(Object value){var original=NamePrefabs.GetCorrespondingObjectFromOriginalSource(value);if(original)value=original;if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=SourceGuid)throw new InvalidOperationException("Channel author escaped own17.");return id.ToString(CultureInfo.InvariantCulture);}
        static bool Standard(Vector2 v)=>(v.x==0||v.x==.5f||v.x==1)&&(v.y==0||v.y==.5f||v.y==1);
        static string Hash(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
