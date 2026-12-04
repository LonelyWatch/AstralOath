using System;
using System.Collections.Generic;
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
    internal static class OfferingAuthor
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/PromotionOffering.prefab";
        const string Component="9200175045275275001";
        internal static void ConfigureNew(BindingMap map)
        {
            var layout=map.GetComponent<OfferingLayout>();if(!layout)layout=map.gameObject.AddComponent<OfferingLayout>();layout.Configure(map);
        }
        [MenuItem("Tools/游戏主页/更新共用升星图案锚点")]
        public static void Generate()
        {
            string path=AssetNamePaths.ResolveAsset(Page),output=Environment.GetEnvironmentVariable("ASTRAL_OFFERING_GENERATE");
            if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||Directory.Exists(output))throw new InvalidDataException("Use a fresh absolute output.");
            Directory.CreateDirectory(output);byte[] before=File.ReadAllBytes(path),meta=File.ReadAllBytes(path+".meta");
            File.WriteAllBytes(Path.Combine(output,"BeforeOffering.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeOffering.prefab.meta"),meta);
            GameObject host=null;
            try
            {
                var saved=NameAssetDb.LoadAssetAtPath<GameObject>(Page);if(saved.GetComponent<OfferingLayout>())throw new InvalidDataException("Offering source already migrated.");
                string go=PersistentId(saved),binding=PersistentId(saved.GetComponent<BindingMap>());
                host=(GameObject)PrefabUtility.InstantiatePrefab(saved);host.SetActive(false);var rect=(RectTransform)host.transform;
                if(Vector2.Distance(rect.rect.size,new Vector2(520,275))>.003f)throw new InvalidDataException("Offering native source frame changed.");
                var targets=host.GetComponentsInChildren<RectTransform>(true).Where(r=>r!=rect).ToArray();if(targets.Length!=15)throw new InvalidDataException("Offering15 roles changed.");
                ConfigureNew(host.GetComponent<BindingMap>());
                var changes=targets.ToDictionary(r=>PersistentId(PrefabUtility.GetCorrespondingObjectFromOriginalSource(r)),r=>new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});
                byte[] centered=EnhanceLayoutAuthor.MergeRects(before,changes);string text=new UTF8Encoding(false,true).GetString(centered);if(Regex.IsMatch(text,@"(?m)^--- !u!\d+ &"+Component+@"\r?$"))throw new InvalidDataException("Offering component identity collision.");
                string pattern=@"(?ms)^--- !u!1 &"+go+@"\r?\n.*?(?=^--- |\z)";var document=Regex.Match(text,pattern);if(!document.Success)throw new InvalidDataException("Offering root GO lost.");
                string old=document.Value;var list=Regex.Match(old,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!list.Success)throw new InvalidDataException("Offering component list lost.");
                string nl=text.Contains("\r\n")?"\r\n":"\n";string updated=old.Insert(list.Index+list.Length,"  - component: {fileID: "+Component+"}"+nl);text=text.Remove(document.Index,document.Length).Insert(document.Index,updated);
                string guid=NameAssetDb.AssetPathToGUID("Assets/Game/Common/OfferingLayout.cs");if(guid.Length!=32)throw new InvalidDataException("Offering layout GUID missing.");
                text+=string.Join(nl,new[]{"--- !u!114 &"+Component,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+go+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+guid+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  bindings: {fileID: "+binding+"}",""});
                byte[] merged=new UTF8Encoding(false).GetBytes(text);File.WriteAllBytes(path,merged);NameAssetDb.ImportAsset(Page,ImportAssetOptions.ForceSynchronousImport);
                if(!File.ReadAllBytes(path).SequenceEqual(merged)||!File.ReadAllBytes(path+".meta").SequenceEqual(meta))throw new InvalidDataException("Offering import changed undeclared bytes.");
                File.WriteAllBytes(Path.Combine(output,"CandidateOffering.prefab"),merged);
            }
            catch{File.WriteAllBytes(path,before);File.WriteAllBytes(path+".meta",meta);throw;}
            finally{if(host)Object.DestroyImmediate(host);}
        }
        static string PersistentId(Object value)
        {
            if(!value||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string _,out long id))throw new InvalidDataException("Offering source identity lost.");return id.ToString(CultureInfo.InvariantCulture);
        }
    }
}
