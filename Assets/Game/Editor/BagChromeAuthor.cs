using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Editor
{
    internal static class BagChromeAuthor
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static bool Own(Object o){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(o);return !original||AssetDatabase.GetAssetPath(original)==Page;}
        static bool SharedSort(Object o){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(o);return original&&AssetDatabase.GetAssetPath(original)=="Assets/Game/Modules/Home/Res/Prefab/BagSortTrigger.prefab";}
        static RectTransform Find(Transform root,string name)=>root.Find(NodeLabel.Path(name)) as RectTransform??throw new InvalidDataException("Bag chrome role missing: "+name);
        static RectTransform[] Roles(BindingMap map)
        {
            var roles=new List<RectTransform>();foreach(string suffix in new[]{"Heroes","Equipment","Artifacts","Materials","Tools"})
            {
                var button=map.Require<GameButton>("tab"+suffix);var active=map.Require<Image>("tabActive_"+suffix.ToLowerInvariant()).rectTransform;roles.Add(Find(button.transform,"Category icon"));roles.Add(active);roles.Add(Find(active,"Active icon"));
            }
            foreach(string suffix in new[]{"Equipment","Artifact"})
            {
                var label=map.Require<GameText>("bag"+suffix+"SortLabel").rectTransform;roles.Add(label);roles.Add(Find(label.parent,"Native filter icon"));
                var empty=map.Require<GameText>("bag"+suffix+"EmptyLabel").rectTransform;roles.Add(empty);roles.Add(Find(empty.parent,"Empty information icon"));
                var chrome=map.Require<GameObject>(suffix=="Equipment"?"emptyEquipmentChrome":"emptyArtifactChrome");roles.Add(Find(chrome.transform,"Empty capacity/Capacity icon"));
            }
            roles.Add(map.Require<GameText>("artifactCapacity").rectTransform);
            if(roles.Count!=26||roles.Distinct().Count()!=26||roles.Any(r=>!r||!r.IsChildOf(map.transform)||!(Own(r)||SharedSort(r)&&Canonical(r))))throw new InvalidDataException("Expected26 distinct fixed bag chrome roles.");
            int pending=roles.Count(r=>!Canonical(r));if(pending!=0&&pending!=roles.Count(r=>!SharedSort(r)))throw new InvalidDataException("Partially migrated bag chrome.");return roles.ToArray();
        }
        static Vector2[] Pose(RectTransform r)
        {
            var parent=r.parent as RectTransform;if(!parent||parent.rect.width<=0||parent.rect.height<=0||r.rect.width<=0||r.rect.height<=0)throw new InvalidDataException("Bag chrome owner is not positive: "+r.name);
            var size=r.rect.size;var point=r.anchoredPosition+Vector2.Scale(r.anchorMin+Vector2.Scale(r.anchorMax-r.anchorMin,r.pivot)-Vector2.one*.5f,parent.rect.size);return new[]{Vector2.one*.5f,Vector2.one*.5f,point,size};
        }
        internal static void ConfigureNew(BindingMap map)
        {
            // All26 roles have fixed BagArea/BagRightArea parents at every measured viewport.
            // Existing selected plates/buttons and11parent boundaries keep their own identities.
            foreach(var r in Roles(map).Where(x=>!Canonical(x)).OrderBy(x=>Address(map.transform,x).Length)){var v=Pose(r);r.anchorMin=v[0];r.anchorMax=v[1];r.anchoredPosition=v[2];r.sizeDelta=v[3];}
        }
        static string Local(Object o)
        {if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Page))throw new InvalidDataException("Bag chrome role is not a persistent own object.");return id.ToString(CultureInfo.InvariantCulture);}
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){if(!node)throw new InvalidDataException("Bag chrome escaped page root.");a.Push(node.GetSiblingIndex());}return a.ToArray();}
        static Transform At(Transform root,int[] a){foreach(int i in a)root=root.GetChild(i);return root;}
        static string Vector(Vector2 v)=>"{x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";
        [MenuItem("Tools/UI/迁移背包分类固定内件")]
        public static void GenerateBagChrome()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_BAG_CHROME_GENERATE");if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use new empty absolute ASTRAL_BAG_CHROME_GENERATE.");
            var before=File.ReadAllBytes(Page);var meta=File.ReadAllBytes(Page+".meta");var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var targets=Roles(source.GetComponent<BindingMap>()).Where(r=>!Canonical(r)).ToArray();
            var changes=new Dictionary<string,Vector2[]>();var commands=new Dictionary<string,Dictionary<string,string>>();var addresses=targets.ToDictionary(Local,r=>Address(source.transform,r));var saved=new SummonRectPatch.SavedVectors(before);
            foreach(var r in targets)
            {
                string id=Local(r);saved.Require(id,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);saved.Require(id,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);saved.Require(id,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);saved.Require(id,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);var v=Pose(r);changes.Add(id,v);commands.Add(id,new Dictionary<string,string>{{"m_AnchorMin",Vector(v[0])},{"m_AnchorMax",Vector(v[1])},{"m_AnchoredPosition",Vector(v[2])},{"m_SizeDelta",Vector(v[3])}});
            }
            var after=changes.Count==0?before:EnhanceLayoutAuthor.MergeRects(before,changes);Directory.CreateDirectory(output);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),meta);File.WriteAllText(Path.Combine(output,"Commands.json"),JObject.FromObject(commands).ToString());bool written=false;
            try
            {
                if(changes.Count!=0)
                {
                    if(!File.ReadAllBytes(Page).SequenceEqual(before)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new IOException("Bag chrome source changed during planning.");File.WriteAllBytes(Page,after);written=true;AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);
                    if(!File.ReadAllBytes(Page).SequenceEqual(after)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new InvalidDataException("Bag chrome import exceeded exact raw boundary.");var current=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var verify=new SummonRectPatch.SavedVectors(after);
                    foreach(var pair in addresses){var r=(RectTransform)At(current.transform,pair.Value);if(Local(r)!=pair.Key||!Canonical(r))throw new InvalidDataException("Bag chrome identity/axis changed.");verify.Require(pair.Key,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);verify.Require(pair.Key,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);verify.Require(pair.Key,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);verify.Require(pair.Key,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
                    if(Roles(current.GetComponent<BindingMap>()).Any(r=>!Canonical(r)))throw new InvalidDataException("Bag chrome closure remains noncanonical.");
                }
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=changes.Count==0?"AlreadyCanonicalNoAssetWrite":"BagChrome26OwnVectorsGenerated",["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["targetIds"]=new JArray(changes.Keys),["newDocuments"]=0,["boundary"]="Only26ownRect four vectors:5category innertriples15+EmptyEquipment5+EmptyArtifact6. Existing native5selected states/11parents andallstyles/Map/oldIDs/GUID/meta/raw otherbytes preserved.2deferredinfo roles were provenfixed598.5x867 parents inactual888Before; distinctArtifactBrowser.Detail remains outside scope. No newGO/component/runtime/Save/artifact IDtable."}.ToString());
            }
            catch{if(written){File.WriteAllBytes(Page,before);File.WriteAllBytes(Page+".meta",meta);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);}throw;}
        }
        static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    }
}
