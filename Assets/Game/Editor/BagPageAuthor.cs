using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    internal static class BagPageAuthor
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static bool Own(Object o){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(o);return !original||AssetDatabase.GetAssetPath(original)==Page;}
        static bool SharedSort(Object o){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(o);return original&&AssetDatabase.GetAssetPath(original)=="Assets/Game/Modules/Home/Res/Prefab/BagSortTrigger.prefab";}
        static RectTransform Field(BindingMap map,string key)
        {var value=map.Require<Object>(key);return (RectTransform)(value is GameObject go?go.transform:((Component)value).transform);}
        static RectTransform Child(Transform parent,string name)=>parent.Find(NodeLabel.Path(name)) as RectTransform??throw new InvalidDataException("BagPage child missing: "+name);
        static RectTransform[] Roles(BindingMap map)
        {
            var roles=new List<RectTransform>();
            void Add(BindingMap fields,params string[] keys){foreach(string key in keys)roles.Add(Field(fields,key));}
            void Caption(RectTransform button)=>roles.Add(Child(button,"Caption"));
            var growth=map.Require<BindingMap>("bagGrowth");var info=Field(growth,"detail");
            Add(growth,"detail","icon","category","name","owned","description","organize","status");
            roles.Add((RectTransform)Field(growth,"icon").parent);roles.Add(Child(info,"Inset detail frame"));roles.Add(Child(info,"Description divider"));roles.Add((RectTransform)growth.Require<UnityEngine.UI.GridLayoutGroup>("grid").transform.parent.parent);Caption(Field(growth,"organize"));
            var gear=map.Require<BindingMap>("gearBrowser");var bag=gear.Require<BindingMap>("bagPane");var detail=Field(bag,"detail");
            Add(bag,"detail","quality","name","description","wearer","setIcon","set","capacity","sort","sortLabel","items","status","retry");
            roles.Add((RectTransform)Field(bag,"thumbnail").parent.parent);roles.Add(Child(detail,"Main stat highlight"));roles.Add((RectTransform)Field(gear,"bagSub0").parent);roles.Add(Child(detail,"Set band"));
            var count=(RectTransform)Field(bag,"capacity").parent;roles.Add(count);roles.Add(Child(count,"Equipment capacity icon"));roles.Add(Child(Field(bag,"sort"),"Sort icon"));roles.Add(Child(bag.transform,"Filter rule"));Caption(Field(bag,"retry"));
            Add(map,"bagSortLabel","bagSortAttack","capacity");roles.Add(Child(Field(map,"bagSortLabel").parent,"Native filter icon"));
            var header=Field(map,"inventoryHeader");var titleBar=Child(header,"Title bar");roles.Add(titleBar);roles.Add(Child(titleBar,"Header rule"));Add(map,"status","retry");Caption(Field(map,"retry"));
            if(roles.Count!=44||roles.Distinct().Count()!=44||roles.Any(r=>!r||!r.IsChildOf(map.transform)||!(Own(r)||SharedSort(r)&&Canonical(r))))throw new InvalidDataException("Expected44 distinct bag page roles.");
            int pending=roles.Count(r=>!Canonical(r));if(pending!=0&&pending!=roles.Count(r=>!SharedSort(r)))throw new InvalidDataException("Partially migrated bag page roles: "+pending);return roles.ToArray();
        }
        static Dictionary<RectTransform,Vector2[]> Poses(BindingMap map,RectTransform[] targets)
        {
            var result=new Dictionary<RectTransform,Vector2[]>();if(targets.Length==0)return result;
            var addresses=targets.ToDictionary(r=>r,r=>Address(map.transform,r));var host=new GameObject("BagPageLayoutPreview",typeof(RectTransform));host.SetActive(false);((RectTransform)host.transform).sizeDelta=new Vector2(1920,1080);GameObject preview=null;
            try
            {
                // The actual View is the only responsive layout author. Clone the page so its
                // native controls and all original templates on the saved asset remain untouched.
                preview=Object.Instantiate(map.gameObject,host.transform,false);var root=(RectTransform)preview.transform;root.anchorMin=root.anchorMax=Vector2.one*.5f;root.sizeDelta=new Vector2(1920,1080);root.anchoredPosition=Vector2.zero;
                foreach(var b in preview.GetComponentsInChildren<Behaviour>(true))if(b is AudioSource||b is Animator||b is Animation||b is UnityEngine.UI.RawImage||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)b.enabled=false;
                var view=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).Invoke(view,new object[]{preview});
                typeof(HeroInventory).GetMethod("LayoutBagPage",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,null);
                foreach(var pair in addresses)
                {
                    var r=(RectTransform)At(preview.transform,pair.Value);var parent=r.parent as RectTransform;
                    if(r.name!=pair.Key.name||!r.GetComponents<Component>().Select(c=>c.GetType()).SequenceEqual(pair.Key.GetComponents<Component>().Select(c=>c.GetType())))throw new InvalidDataException("BagPage full-address identity changed.");
                    if(!parent||parent.rect.width<=0||parent.rect.height<=0||r.rect.width<=0||r.rect.height<=0||!Canonical(r))throw new InvalidDataException("BagPage actual design owner is not positive/canonical: "+r.name);
                    result.Add(pair.Key,new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});
                }
            }
            finally{if(preview)Object.DestroyImmediate(preview);Object.DestroyImmediate(host);}
            return result;
        }
        internal static void ConfigureNew(BindingMap map)
        {foreach(var pair in Poses(map,Roles(map).Where(r=>!Canonical(r)).ToArray())){var r=pair.Key;var v=pair.Value;r.anchorMin=v[0];r.anchorMax=v[1];r.anchoredPosition=v[2];r.sizeDelta=v[3];}}
        static string Local(Object o)
        {if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Page))throw new InvalidDataException("BagPage role is not a persistent own object.");return id.ToString(CultureInfo.InvariantCulture);}
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){if(!node)throw new InvalidDataException("BagPage escaped page root.");a.Push(node.GetSiblingIndex());}return a.ToArray();}
        static Transform At(Transform root,int[] a){foreach(int i in a)root=root.GetChild(i);return root;}
        static string Vector(Vector2 v)=>"{x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";
        [MenuItem("Tools/UI/迁移背包页面布局")]
        public static void GenerateBagPage()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_BAG_PAGE_GENERATE");if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use new empty absolute ASTRAL_BAG_PAGE_GENERATE.");
            var before=File.ReadAllBytes(Page);var meta=File.ReadAllBytes(Page+".meta");var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var targets=Roles(source.GetComponent<BindingMap>()).Where(r=>!Canonical(r)).ToArray();
            var changes=new Dictionary<string,Vector2[]>();var commands=new Dictionary<string,Dictionary<string,string>>();var addresses=targets.ToDictionary(Local,r=>Address(source.transform,r));var saved=new SummonRectPatch.SavedVectors(before);
            foreach(var r in targets){string id=Local(r);saved.Require(id,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);saved.Require(id,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);saved.Require(id,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);saved.Require(id,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
            foreach(var pair in Poses(source.GetComponent<BindingMap>(),targets)){string id=Local(pair.Key);var v=pair.Value;changes.Add(id,v);commands.Add(id,new Dictionary<string,string>{{"m_AnchorMin",Vector(v[0])},{"m_AnchorMax",Vector(v[1])},{"m_AnchoredPosition",Vector(v[2])},{"m_SizeDelta",Vector(v[3])}});}
            var after=changes.Count==0?before:EnhanceLayoutAuthor.MergeRects(before,changes);Directory.CreateDirectory(output);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),meta);File.WriteAllText(Path.Combine(output,"Commands.json"),JObject.FromObject(commands).ToString());bool written=false;
            try
            {
                if(changes.Count!=0)
                {
                    if(!File.ReadAllBytes(Page).SequenceEqual(before)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new IOException("BagPage source changed during planning.");File.WriteAllBytes(Page,after);written=true;AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);
                    if(!File.ReadAllBytes(Page).SequenceEqual(after)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new InvalidDataException("BagPage import exceeded exact raw boundary.");var current=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var verify=new SummonRectPatch.SavedVectors(after);
                    foreach(var pair in addresses){var r=(RectTransform)At(current.transform,pair.Value);if(Local(r)!=pair.Key||!Canonical(r))throw new InvalidDataException("BagPage identity/axis changed.");verify.Require(pair.Key,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);verify.Require(pair.Key,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);verify.Require(pair.Key,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);verify.Require(pair.Key,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
                    if(Roles(current.GetComponent<BindingMap>()).Any(r=>!Canonical(r)))throw new InvalidDataException("BagPage closure remains noncanonical.");
                }
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=changes.Count==0?"AlreadyCanonicalNoAssetWrite":"BagPage44OwnVectorsGenerated",["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["targetIds"]=new JArray(changes.Keys),["newDocuments"]=0,["boundary"]="Only44ownRect fourvectors:Growth13,Equipment22,Toolbar4,Global5. Actual View preserves responsive columns/insets andheader size viaexisting FitEquipmentLayout beforecacheearlyreturn. All35actualnative/parent boundaries,grids/Card/Stat/Slot/templates,styles,Map,IDs/GUID/meta andallotherraw unchanged. No newGO/component,Save,artifact IDtable orbusiness changes."}.ToString());
            }
            catch{if(written){File.WriteAllBytes(Page,before);File.WriteAllBytes(Page+".meta",meta);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);}throw;}
        }
        static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    }
}
