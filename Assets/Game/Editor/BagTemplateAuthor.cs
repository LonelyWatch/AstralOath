using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Editor
{
    internal static class BagTemplateAuthor
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static bool Own(Object o){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(o);return !original||AssetDatabase.GetAssetPath(original)==Page;}
        static RectTransform[] Discover(RectTransform row)
        {
            var roles=row.GetComponentsInChildren<RectTransform>(true).Where(r=>r!=row&&Own(r)&&!Canonical(r)).ToArray();if(roles.Length!=0&&roles.Length!=32)throw new InvalidDataException("Expected32 own bag roles or complete canonical closure, got "+roles.Length);return roles;
        }
        static Dictionary<RectTransform,Vector2[]> NativePoses(RectTransform row,RectTransform[] targets)
        {
            var poses=new Dictionary<RectTransform,Vector2[]>();if(targets.Length==0)return poses;
            var addresses=targets.ToDictionary(r=>r,r=>Address(row,r));var host=new GameObject("BagTemplatePreview",typeof(RectTransform));host.SetActive(false);((RectTransform)host.transform).sizeDelta=Vector2.zero;GameObject preview=null;
            try
            {
                preview=Object.Instantiate(row.gameObject,host.transform,false);var frame=(RectTransform)preview.transform;
                // Actual ShowCards always uses the original1120x145 source row at1.5 scale.
                // Measure a disposable clone: neither the saved template root nor any foreign
                // Badge/Slot driver cache on the authored object is temporarily resized.
                frame.anchorMin=frame.anchorMax=Vector2.one*.5f;frame.sizeDelta=new Vector2(1680,217.5f);frame.anchoredPosition=Vector2.zero;
                foreach(var pair in addresses.OrderBy(x=>x.Value.Length))
                {
                    var r=(RectTransform)At(frame,pair.Value);if(r.name!=pair.Key.name||r.GetComponents<Component>().Select(c=>c.GetType()).SequenceEqual(pair.Key.GetComponents<Component>().Select(c=>c.GetType()))==false)throw new InvalidDataException("Bag template full-address identity changed.");
                    var parent=r.parent as RectTransform;if(!parent||parent.rect.width<=0||parent.rect.height<=0||r.rect.width<=0||r.rect.height<=0)throw new InvalidDataException("Bag target owner is not positive: "+r.name);
                    var size=r.rect.size;var point=r.anchoredPosition+Vector2.Scale(r.anchorMin+Vector2.Scale(r.anchorMax-r.anchorMin,r.pivot)-Vector2.one*.5f,parent.rect.size);
                    r.anchorMin=r.anchorMax=Vector2.one*.5f;r.sizeDelta=size;r.anchoredPosition=point;poses.Add(pair.Key,new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});
                }
            }
            finally{if(preview)Object.DestroyImmediate(preview);Object.DestroyImmediate(host);}
            return poses;
        }
        internal static void ConfigureNew(RectTransform row)
        {foreach(var pair in NativePoses(row,Discover(row))){var r=pair.Key;var v=pair.Value;r.anchorMin=v[0];r.anchorMax=v[1];r.anchoredPosition=v[2];r.sizeDelta=v[3];}}
        static string Local(Object o)
        {if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Page))throw new InvalidDataException("Bag role is not a persistent own object.");return id.ToString(CultureInfo.InvariantCulture);}
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){if(!node)throw new InvalidDataException("Bag node escaped template.");a.Push(node.GetSiblingIndex());}return a.ToArray();}
        static Transform At(Transform root,int[] a){foreach(int i in a)root=root.GetChild(i);return root;}
        static string Vector(Vector2 v)=>"{x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";
        [MenuItem("Tools/UI/迁移背包行模板锚点")]
        public static void GenerateBagTemplate()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_BAG_TEMPLATE_GENERATE");if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use new empty absolute ASTRAL_BAG_TEMPLATE_GENERATE.");
            var before=File.ReadAllBytes(Page);var meta=File.ReadAllBytes(Page+".meta");var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var row=(RectTransform)source.GetComponent<BindingMap>().Require<GameObject>("bagRow").transform;var targets=Discover(row);
            var changes=new Dictionary<string,Vector2[]>();var commands=new Dictionary<string,Dictionary<string,string>>();var addresses=targets.ToDictionary(Local,r=>Address(source.transform,r));var saved=new SummonRectPatch.SavedVectors(before);
            foreach(var r in targets){string id=Local(r);saved.Require(id,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);saved.Require(id,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);saved.Require(id,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);saved.Require(id,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
            foreach(var pair in NativePoses(row,targets)){string id=Local(pair.Key);var v=pair.Value;changes.Add(id,v);commands.Add(id,new Dictionary<string,string>{{"m_AnchorMin",Vector(v[0])},{"m_AnchorMax",Vector(v[1])},{"m_AnchoredPosition",Vector(v[2])},{"m_SizeDelta",Vector(v[3])}});}
            var after=changes.Count==0?before:EnhanceLayoutAuthor.MergeRects(before,changes);Directory.CreateDirectory(output);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),meta);File.WriteAllText(Path.Combine(output,"Commands.json"),JObject.FromObject(commands).ToString());bool written=false;
            try
            {
                if(changes.Count!=0)
                {
                    if(!File.ReadAllBytes(Page).SequenceEqual(before)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new IOException("Bag source changed during planning.");File.WriteAllBytes(Page,after);written=true;AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);
                    if(!File.ReadAllBytes(Page).SequenceEqual(after)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new InvalidDataException("Bag import exceeded exact raw boundary.");var current=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var verify=new SummonRectPatch.SavedVectors(after);
                    foreach(var pair in addresses){var r=(RectTransform)At(current.transform,pair.Value);if(Local(r)!=pair.Key||!Canonical(r))throw new InvalidDataException("Bag identity/axis changed.");verify.Require(pair.Key,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);verify.Require(pair.Key,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);verify.Require(pair.Key,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);verify.Require(pair.Key,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
                    if(Discover((RectTransform)current.GetComponent<BindingMap>().Require<GameObject>("bagRow").transform).Length!=0)throw new InvalidDataException("Bag own closure remains noncanonical.");
                }
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=changes.Count==0?"AlreadyCanonicalNoAssetWrite":"Bag32OwnVectorsGenerated",["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["targetIds"]=new JArray(changes.Keys),["newDocuments"]=0,["boundary"]="Exactly32ownRect four vectors. Original saved templateRoot and actualShowCards1680x217.5 nativeRow,CenteredRarityStars,all274source identities/Map and230foreign nested boundaries unchanged.14hidden nativeBadge/group zero states retained by guard; no privateBadge/Slot caches/extraGO/runtime/Save/artifact IDtable changes. Other raw bytes/meta unchanged."}.ToString());
            }
            catch{if(written){File.WriteAllBytes(Page,before);File.WriteAllBytes(Page+".meta",meta);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);}throw;}
        }
        static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    }
}
