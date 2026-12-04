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
    internal static class HomeStageAuthor
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HomeWindow.prefab",Component="9217422721735357860";
        internal static void ConfigureNew(RectTransform root){var owner=root.GetComponent<HomeStageLayout>();if(!owner)owner=root.gameObject.AddComponent<HomeStageLayout>();owner.Configure(root);}
        public static void Generate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_HOME_STAGE_GEN");if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a new absolute home stage output.");Directory.CreateDirectory(output);
            byte[] before=File.ReadAllBytes(Page),meta=File.ReadAllBytes(Page+".meta");File.WriteAllBytes(Path.Combine(output,"BeforeHome.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeHome.prefab.meta"),meta);
            var frame=new GameObject("HomeStageAuthor",typeof(RectTransform));frame.SetActive(false);((RectTransform)frame.transform).sizeDelta=new Vector2(1920,1080);GameObject host=null;
            try
            {
                var saved=AssetDatabase.LoadAssetAtPath<GameObject>(Page);if(saved.GetComponent<HomeStageLayout>())throw new InvalidDataException("Home stage already migrated.");string go=Id(saved);
                host=(GameObject)PrefabUtility.InstantiatePrefab(saved,frame.transform);foreach(var b in host.GetComponentsInChildren<Behaviour>(true))if(b.GetType().FullName=="AstralOath.Client.Bootstrap.UISkeletonPortrait")b.enabled=false;host.SetActive(true);frame.SetActive(true);
                string[] names={"Charlotte portrait","Lobby comic accents","Lobby cloud sticker","Lobby heart sticker"};var roles=names.Select(n=>host.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path(n)) as RectTransform).ToArray();if(roles.Any(r=>!r||r.parent!=host.transform||r.rect.width<=0||r.rect.height<=0))throw new InvalidDataException("Home artwork roles changed.");
                ConfigureNew((RectTransform)host.transform);Canvas.ForceUpdateCanvases();var changes=roles.ToDictionary(r=>Id(PrefabUtility.GetCorrespondingObjectFromOriginalSource(r)),r=>new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});
                string text=new UTF8Encoding(false,true).GetString(EnhanceLayoutAuthor.MergeRects(before,changes));if(Regex.IsMatch(text,@"(?m)^--- !u!\d+ &"+Component+@"\r?$"))throw new InvalidDataException("Home stage component identity collision.");
                string nl=text.Contains("\r\n")?"\r\n":"\n";var doc=Regex.Match(text,@"(?ms)^--- !u!1 &"+go+@"\r?\n.*?(?=^--- |\z)");var list=Regex.Match(doc.Value,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!doc.Success||!list.Success)throw new InvalidDataException("Home root component list lost.");text=text.Remove(doc.Index,doc.Length).Insert(doc.Index,doc.Value.Insert(list.Index+list.Length,"  - component: {fileID: "+Component+"}"+nl));
                string guid=AssetDatabase.AssetPathToGUID("Assets/Game/Common/HomeStageLayout.cs");if(guid.Length!=32)throw new InvalidDataException("Home stage script identity missing.");
                var rows=new[]{"--- !u!114 &"+Component,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+go+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+guid+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  portrait: {fileID: "+Id(PrefabUtility.GetCorrespondingObjectFromOriginalSource(roles[0]))+"}","  comic: {fileID: "+Id(PrefabUtility.GetCorrespondingObjectFromOriginalSource(roles[1]))+"}","  cloud: {fileID: "+Id(PrefabUtility.GetCorrespondingObjectFromOriginalSource(roles[2]))+"}","  heart: {fileID: "+Id(PrefabUtility.GetCorrespondingObjectFromOriginalSource(roles[3]))+"}",""};text+=string.Join(nl,rows);var candidate=new UTF8Encoding(false).GetBytes(text);File.WriteAllBytes(Page,candidate);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);if(!File.ReadAllBytes(Page).SequenceEqual(candidate)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new InvalidDataException("Home stage import changed undeclared bytes.");File.WriteAllBytes(Path.Combine(output,"CandidateHome.prefab"),candidate);
            }
            catch{File.WriteAllBytes(Page,before);File.WriteAllBytes(Page+".meta",meta);throw;}
            finally{if(host)Object.DestroyImmediate(host);Object.DestroyImmediate(frame);}
        }
        static string Id(Object value){if(!value||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string _,out long id))throw new InvalidDataException("Home stage source identity lost.");return id.ToString(CultureInfo.InvariantCulture);}
    }
}
