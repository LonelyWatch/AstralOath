using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
namespace AstralOath.Editor
{
    internal static class BannerAnchorAuthor
    {
        const string Notice="Assets/Game/Common/Res/Prefab/FeatureNotice.prefab",Confirm="Assets/Game/Common/Res/Prefab/SourceConfirmation.prefab";
        internal static void ConfigureNotice(BindingMap map)=>Configure(map,BannerTextLayout.Section.Notice);
        internal static void ConfigureConfirm(BindingMap map)=>Configure(map,BannerTextLayout.Section.Confirmation);
        static BannerTextLayout Configure(BindingMap map,BannerTextLayout.Section section)
        {
            var owner=section==BannerTextLayout.Section.Notice?map.Require<GameText>("title").transform.parent.gameObject:map.gameObject;
            var layout=owner.GetComponent<BannerTextLayout>()??owner.AddComponent<BannerTextLayout>();layout.Configure(map,section);return layout;
        }
        [MenuItem("Tools/游戏主页/更新通用提示文本锚点")]
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_BANNER_ANCHOR_GEN");if(!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a fresh absolute output directory.");Directory.CreateDirectory(output);
            var paths=new[]{Notice,Confirm};var originals=paths.Select(File.ReadAllBytes).ToArray();var metas=paths.Select(p=>File.ReadAllBytes(p+".meta")).ToArray();var candidates=new byte[2][];
            try
            {
                for(int i=0;i<2;i++)
                {
                    File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab"),originals[i]);File.WriteAllBytes(Path.Combine(output,"Before"+i+".prefab.meta"),metas[i]);
                    var frame=new GameObject("BannerAuthor",typeof(RectTransform)).GetComponent<RectTransform>();frame.sizeDelta=new Vector2(1920,1080);frame.gameObject.SetActive(false);
                    try
                    {
                        var host=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]),frame);var map=host.GetComponent<BindingMap>();var layout=Configure(map,(BannerTextLayout.Section)i);var targets=layout.OwnedRects();if(targets.Length!=(i==0?3:2))throw new InvalidDataException("Banner role count changed.");
                        var changes=targets.ToDictionary(Id,r=>new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});var narrow=EnhanceLayoutAuthor.MergeRects(originals[i],changes);
                        candidates[i]=Append(narrow,Id(layout.gameObject),Id(map),9217422721735357891L+i,i);
                    }
                    finally{Object.DestroyImmediate(frame.gameObject);}
                    File.WriteAllBytes(Path.Combine(output,"Candidate"+i+".prefab"),candidates[i]);
                }
                for(int i=0;i<2;i++)
                {
                    File.WriteAllBytes(paths[i],candidates[i]);AssetDatabase.ImportAsset(paths[i],ImportAssetOptions.ForceSynchronousImport);
                    if(!File.ReadAllBytes(paths[i]).SequenceEqual(candidates[i])||!File.ReadAllBytes(paths[i]+".meta").SequenceEqual(metas[i]))throw new InvalidDataException("Banner import changed undeclared bytes.");
                }
            }
            catch{for(int i=0;i<2;i++){File.WriteAllBytes(paths[i],originals[i]);File.WriteAllBytes(paths[i]+".meta",metas[i]);}throw;}
        }
        static string Id(Object value){var source=PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);if(!source||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string _,out long id))throw new InvalidDataException("Banner source identity missing.");return id.ToString(CultureInfo.InvariantCulture);}
        static byte[] Append(byte[] source,string owner,string map,long component,int section)
        {
            string raw=Encoding.UTF8.GetString(source),nl=raw.Contains("\r\n")?"\r\n":"\n";var heads=Regex.Matches(raw,@"(?m)^--- !u!(\d+) &(-?\d+)[^\r\n]*");if(heads.Cast<Match>().Any(h=>h.Groups[2].Value==component.ToString(CultureInfo.InvariantCulture)))throw new InvalidDataException("Banner component ID already exists.");
            var heading=heads.Cast<Match>().Single(h=>h.Groups[1].Value=="1"&&h.Groups[2].Value==owner);int index=heads.Cast<Match>().ToList().IndexOf(heading),end=index+1<heads.Count?heads[index+1].Index:raw.Length;string go=raw.Substring(heading.Index,end-heading.Index);if(Regex.Matches(go,@"(?m)^  m_Layer:").Count!=1)throw new InvalidDataException("Banner owner schema changed.");var changed=Regex.Replace(go,@"(?m)^  m_Layer:","  - component: {fileID: "+component+"}"+nl+"  m_Layer:");raw=raw.Substring(0,heading.Index)+changed+raw.Substring(end);
            string guid=AssetDatabase.AssetPathToGUID("Assets/Game/Common/BannerTextLayout.cs");if(guid.Length!=32)throw new InvalidDataException("Banner script GUID missing.");
            raw+=string.Join(nl,new[]{"--- !u!114 &"+component,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+owner+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+guid+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  bindings: {fileID: "+map+"}","  section: "+section,""});return new UTF8Encoding(false).GetBytes(raw);
        }
    }
}
