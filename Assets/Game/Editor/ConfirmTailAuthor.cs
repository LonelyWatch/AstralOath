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
    internal static class ConfirmTailAuthor
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static bool Own(Object o){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(o);return !original||AssetDatabase.GetAssetPath(original)==Page;}
        static RectTransform Field(BindingMap map,string key)
        {var value=map.Require<Object>(key);return (RectTransform)(value is GameObject go?go.transform:((Component)value).transform);}
        static RectTransform Child(Transform parent,string name)=>parent.Find(NodeLabel.Path(name)) as RectTransform??throw new InvalidDataException("Confirmation child missing: "+name);
        static RectTransform[] Roles(BindingMap map)
        {
            var gear=map.Require<BindingMap>("gearBrowser");var roles=new List<RectTransform>();
            void Add(BindingMap fields,params string[] keys){foreach(string key in keys)roles.Add(Field(fields,key));}
            void Control(BindingMap fields,string key){var button=Field(fields,key);roles.Add(button);roles.Add(Child(button,"Caption"));}
            Add(gear,"ordinaryQuote","summary","targets","change");Control(gear,"cancel");Control(gear,"confirm");
            Add(gear,"manageQuoteTitle","manageSummary","manageQuoteBefore","manageQuoteAfter","manageChange");
            roles.Add(Child(Field(gear,"managementQuote"),"Source title ornament"));roles.Add((RectTransform)Field(gear,"manageQuoteBefore").parent);
            Control(gear,"manageCancel");Control(gear,"manageConfirm");
            roles.Add((RectTransform)Field(map,"artifactConfirmTitle").parent);Add(map,"artifactConfirmTitle","artifactConfirmText","artifactMaterials");
            foreach(string suffix in new[]{"lesserCharm","greaterCharm","epicCharm","bottle","chooseCopy","cancel","confirm"})Control(map,"artifactAction_"+suffix);
            var notice=(RectTransform)Field(map,"artifactCapacityOk").parent;roles.Add(notice);foreach(string name in new[]{"Title","Source title divider","Limit"})roles.Add(Child(notice,name));Control(map,"artifactCapacityOk");
            if(roles.Count!=43||roles.Distinct().Count()!=43||roles.Any(r=>!r||!r.IsChildOf(map.transform)||!Own(r)))throw new InvalidDataException("Expected43 distinct own confirmation roles.");
            int pending=roles.Count(r=>!Canonical(r));if(pending!=0&&pending!=43)throw new InvalidDataException("Partially migrated confirmation roles: "+pending);return roles.ToArray();
        }
        static Dictionary<RectTransform,Vector2[]> Poses(BindingMap map,RectTransform[] targets)
        {
            var result=new Dictionary<RectTransform,Vector2[]>();if(targets.Length==0)return result;
            var addresses=targets.ToDictionary(r=>r,r=>Address(map.transform,r));var host=new GameObject("ConfirmLayoutPreview",typeof(RectTransform));host.SetActive(false);((RectTransform)host.transform).sizeDelta=new Vector2(1920,1080);GameObject preview=null;
            try
            {
                // The actual View is the only responsive layout author. Clone the page so its
                // native controls and all original templates on the saved asset remain untouched.
                preview=Object.Instantiate(map.gameObject,host.transform,false);var root=(RectTransform)preview.transform;root.anchorMin=root.anchorMax=Vector2.one*.5f;root.sizeDelta=new Vector2(1920,1080);root.anchoredPosition=Vector2.zero;
                foreach(var b in preview.GetComponentsInChildren<Behaviour>(true))if(b is AudioSource||b is Animator||b is Animation||b is UnityEngine.UI.RawImage||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)b.enabled=false;
                var view=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).Invoke(view,new object[]{preview});
                typeof(HeroInventory).GetMethod("LayoutConfirmations",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,null);
                foreach(var pair in addresses)
                {
                    var r=(RectTransform)At(preview.transform,pair.Value);var parent=r.parent as RectTransform;
                    if(r.name!=pair.Key.name||!r.GetComponents<Component>().Select(c=>c.GetType()).SequenceEqual(pair.Key.GetComponents<Component>().Select(c=>c.GetType())))throw new InvalidDataException("Confirmation full-address identity changed.");
                    if(!parent||parent.rect.width<=0||parent.rect.height<=0||r.rect.width<=0||r.rect.height<=0||!Canonical(r))throw new InvalidDataException("Confirmation actual design owner is not positive/canonical: "+r.name);
                    result.Add(pair.Key,new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});
                }
            }
            finally{if(preview)Object.DestroyImmediate(preview);Object.DestroyImmediate(host);}
            return result;
        }
        internal static void ConfigureNew(BindingMap map)
        {foreach(var pair in Poses(map,Roles(map).Where(r=>!Canonical(r)).ToArray())){var r=pair.Key;var v=pair.Value;r.anchorMin=v[0];r.anchorMax=v[1];r.anchoredPosition=v[2];r.sizeDelta=v[3];}}
        static string Local(Object o)
        {if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Page))throw new InvalidDataException("Confirmation role is not a persistent own object.");return id.ToString(CultureInfo.InvariantCulture);}
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){if(!node)throw new InvalidDataException("Confirmation escaped page root.");a.Push(node.GetSiblingIndex());}return a.ToArray();}
        static Transform At(Transform root,int[] a){foreach(int i in a)root=root.GetChild(i);return root;}
        static string Vector(Vector2 v)=>"{x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";
        [MenuItem("Tools/UI/迁移装备确认布局")]
        public static void GenerateConfirmTail()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_CONFIRM_TAIL_GENERATE");if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use new empty absolute ASTRAL_CONFIRM_TAIL_GENERATE.");
            var before=File.ReadAllBytes(Page);var meta=File.ReadAllBytes(Page+".meta");var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var targets=Roles(source.GetComponent<BindingMap>()).Where(r=>!Canonical(r)).ToArray();
            var changes=new Dictionary<string,Vector2[]>();var commands=new Dictionary<string,Dictionary<string,string>>();var addresses=targets.ToDictionary(Local,r=>Address(source.transform,r));var saved=new SummonRectPatch.SavedVectors(before);
            foreach(var r in targets){string id=Local(r);saved.Require(id,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);saved.Require(id,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);saved.Require(id,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);saved.Require(id,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
            foreach(var pair in Poses(source.GetComponent<BindingMap>(),targets)){string id=Local(pair.Key);var v=pair.Value;changes.Add(id,v);commands.Add(id,new Dictionary<string,string>{{"m_AnchorMin",Vector(v[0])},{"m_AnchorMax",Vector(v[1])},{"m_AnchoredPosition",Vector(v[2])},{"m_SizeDelta",Vector(v[3])}});}
            var after=changes.Count==0?before:EnhanceLayoutAuthor.MergeRects(before,changes);Directory.CreateDirectory(output);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),meta);File.WriteAllText(Path.Combine(output,"Commands.json"),JObject.FromObject(commands).ToString());bool written=false;
            try
            {
                if(changes.Count!=0)
                {
                    if(!File.ReadAllBytes(Page).SequenceEqual(before)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new IOException("Confirmation source changed during planning.");File.WriteAllBytes(Page,after);written=true;AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);
                    if(!File.ReadAllBytes(Page).SequenceEqual(after)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new InvalidDataException("Confirmation import exceeded exact raw boundary.");var current=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var verify=new SummonRectPatch.SavedVectors(after);
                    foreach(var pair in addresses){var r=(RectTransform)At(current.transform,pair.Value);if(Local(r)!=pair.Key||!Canonical(r))throw new InvalidDataException("Confirmation identity/axis changed.");verify.Require(pair.Key,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);verify.Require(pair.Key,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);verify.Require(pair.Key,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);verify.Require(pair.Key,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
                    if(Roles(current.GetComponent<BindingMap>()).Any(r=>!Canonical(r)))throw new InvalidDataException("Confirmation closure remains noncanonical.");
                }
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=changes.Count==0?"AlreadyCanonicalNoAssetWrite":"Confirmation43OwnVectorsGenerated",["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["targetIds"]=new JArray(changes.Keys),["newDocuments"]=0,["boundary"]="Only43ownRect fourvectors:equipment19,artifact18,capacity6. Actual View handles responsive overlays via existing FitEquipmentLayout beforecacheearlyreturn. Original2herochoice sourceprototypes/allnativeclones and11canonicalcontext/3outerparents retain geometry,styles,Map,IDs/GUID/meta andallotherraw. No newGO/component,Save,artifact IDtable or business changes."}.ToString());
            }
            catch{if(written){File.WriteAllBytes(Page,before);File.WriteAllBytes(Page+".meta",meta);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);}throw;}
        }
        static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    }
}
