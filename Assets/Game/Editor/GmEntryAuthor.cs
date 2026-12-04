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
    public static class GmEntryAuthor
    {
        const string Asset="Assets/Game/Modules/FoundationDemo/Res/Prefab/DevelopmentGmWindow.prefab",Entry="6704292642523888929";
        static readonly Regex Fields=new Regex(@"(?m)^  m_(?<field>AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{x: [-+\d.eE]+, y: [-+\d.eE]+\}");
        public static void Generate()
        {
            string path=AssetNamePaths.ResolveAsset(Asset);byte[] original=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");string text=new UTF8Encoding(false,true).GetString(original);
            var matches=Regex.Matches(text,@"(?ms)^--- !u!224 &6704292642523888929\r?\n.*?(?=^--- |\z)");if(matches.Count!=1)throw new InvalidOperationException("Original GM entry identity must be unique.");
            var doc=matches[0];if(Hash(Encoding.UTF8.GetBytes(Fields.Replace(doc.Value,"LAYOUT")))!="ee72efc85f927c0ad34f49f48cac19522ef130ed9145ab90ba187f15dd3490eb")throw new InvalidOperationException("Original GM entry non-layout bytes changed.");
            Vector2[] values;var reference=new GameObject("GmEntryReference",typeof(RectTransform));((RectTransform)reference.transform).sizeDelta=new Vector2(1920,1080);
            try
            {
                var root=(GameObject)NamePrefabs.InstantiatePrefab(NameAssetDb.LoadAssetAtPath<GameObject>(Asset),reference.transform);var map=root.GetComponent<BindingMap>();var layout=root.GetComponent<GmPanelLayout>();
                if(!layout||!map)throw new InvalidOperationException("GM139 existing root display owner is required.");layout.SetLayoutHorizontal();
                var entry=(RectTransform)map.Require<GameButton>("entry").transform;var source=NamePrefabs.GetCorrespondingObjectFromOriginalSource(entry);
                if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long id)||guid!="c1a029901a9b35042a270c04b77305cf"||id.ToString(CultureInfo.InvariantCulture)!=Entry)throw new InvalidOperationException("GM entry escaped its saved identity.");
                if(entry.pivot!=new Vector2(1,.5f)||entry.rect.size!=new Vector2(86,74)||entry.anchorMin!=Vector2.one*.5f||entry.anchorMax!=Vector2.one*.5f)throw new InvalidOperationException("GM entry center/size/pivot contract changed.");
                values=new[]{entry.anchorMin,entry.anchorMax,entry.anchoredPosition,entry.sizeDelta};
            }
            finally{Object.DestroyImmediate(reference);}
            byte[] merged=Merge(original,values);if(original.SequenceEqual(merged))return;
            string folder=Environment.GetEnvironmentVariable("ASTRAL_GM_ENTRY_AUTHOR_QA");
            if(!string.IsNullOrWhiteSpace(folder))
            {
                folder=Path.GetFullPath(folder);string n=folder.Replace('\\','/');if(!n.StartsWith("D:/",StringComparison.OrdinalIgnoreCase)||n.IndexOf("/.artifacts/",StringComparison.OrdinalIgnoreCase)<0)throw new InvalidOperationException("GM entry diagnostics require an explicit D artifacts directory.");
                folder=Path.Combine(folder,"Entry"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff",CultureInfo.InvariantCulture)+System.Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);File.WriteAllBytes(Path.Combine(folder,"Original.prefab"),original);File.WriteAllBytes(Path.Combine(folder,"Original.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(folder,"Candidate.prefab"),merged);
            }
            try
            {
                File.WriteAllBytes(path,merged);NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);
                if(!merged.SequenceEqual(File.ReadAllBytes(path))||!meta.SequenceEqual(File.ReadAllBytes(path+".meta")))throw new InvalidOperationException("GM entry import changed strict single-Rect transaction bytes/meta.");
            }
            catch
            {
                File.WriteAllBytes(path,original);File.WriteAllBytes(path+".meta",meta);try{NameAssetDb.ImportAsset(Asset,ImportAssetOptions.ForceSynchronousImport);}finally{File.WriteAllBytes(path,original);File.WriteAllBytes(path+".meta",meta);}throw;
            }
        }
        static byte[] Merge(byte[] original,Vector2[] values)
        {
            string text=new UTF8Encoding(false,true).GetString(original);var matches=Regex.Matches(text,@"(?ms)^--- !u!224 &6704292642523888929\r?\n.*?(?=^--- |\z)");
            if(matches.Count!=1||values.Length!=4||values[0]!=Vector2.one*.5f||values[1]!=Vector2.one*.5f||values[3]!=new Vector2(86,74))throw new InvalidOperationException("GM entry transaction schema changed.");var doc=matches[0];
            if(Fields.Matches(doc.Value).Count!=4)throw new InvalidOperationException("Original GM entry layout schema changed.");
            string updated=Fields.Replace(doc.Value,m=>{var v=values[m.Groups["field"].Value=="AnchorMin"?0:m.Groups["field"].Value=="AnchorMax"?1:m.Groups["field"].Value=="AnchoredPosition"?2:3];return "  m_"+m.Groups["field"].Value+": {x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";});
            return new UTF8Encoding(false).GetBytes(text.Substring(0,doc.Index)+updated+text.Substring(doc.Index+doc.Length));
        }
        static string Hash(byte[] bytes){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
