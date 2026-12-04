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
    internal static class ManageTailAuthor
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static bool Own(Object o){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(o);return !original||AssetDatabase.GetAssetPath(original)==Page;}
        static RectTransform Rect(Object value)=>value is GameObject go?(RectTransform)go.transform:(RectTransform)((Component)value).transform;
        static RectTransform[] Roles(RectTransform pane,Func<string,Object> get)
        {
            var list=new List<RectTransform>();
            foreach(string group in new[]{"manageCurrent","managePreview"})foreach(string stat in new[]{"attack","defense","health","speed","critChanceBp","critDamageBp","effectivenessBp","resistanceBp"})
            {
                var row=(BindingMap)get(group+"_"+stat);var icon=row.transform.Find(NodeLabel.Path("Stat icon")) as RectTransform;
                if(!icon||!icon.GetComponent<LayoutElement>()||!icon.GetComponent<LayoutElement>().ignoreLayout)throw new InvalidDataException("Management icon lost native ignored-layout ownership.");list.Add(icon);
            }
            for(int i=0;i<6;i++)list.Add(Rect(get("manageHeroStar"+i)));
            list.Add(Rect(get("manageMainStatIcon")));list.Add((RectTransform)Rect(get("manageHeroName")).parent);
            list.Add((RectTransform)Rect(get("manageFilterAllArt")).parent);list.Add((RectTransform)Rect(get("manageDetail_normal")).parent);
            list.Add(Rect(get("items")));list.Add((RectTransform)Rect(get("manageScore")).parent);
            if(list.Count!=28||list.Distinct().Count()!=28||list.Any(r=>!r||!r.IsChildOf(pane)||!Own(r)))throw new InvalidDataException("Expected28 distinct own management tail roles.");
            int pending=list.Count(r=>!Canonical(r));if(pending!=0&&pending!=28)throw new InvalidDataException("Partially migrated management tail.");return list.ToArray();
        }
        static void InNativeStrip(RectTransform strip,Action action)
        {
            var layout=strip.parent.GetComponent<HorizontalLayoutGroup>();var element=strip.GetComponent<LayoutElement>();
            if(!layout||!element||!layout.childControlWidth||!layout.childControlHeight||layout.childForceExpandWidth||layout.childForceExpandHeight||element.preferredWidth<=0||element.preferredHeight<=0)throw new InvalidDataException("Management star rail no longer has its measured native preferred box.");
            // The existing HLayout owns this child; only the six inner stars are migrated.
            // Actual16 Before states measured154.5x37.5. Read that authored LayoutElement,
            // then restore all of its saved vectors instead of persisting driven cache fields.
            var min=strip.anchorMin;var max=strip.anchorMax;var size=strip.sizeDelta;var point=strip.anchoredPosition3D;
            try{strip.anchorMin=strip.anchorMax=Vector2.one*.5f;strip.sizeDelta=new Vector2(element.preferredWidth,element.preferredHeight);strip.anchoredPosition=Vector2.zero;action();}
            finally{strip.anchorMin=min;strip.anchorMax=max;strip.sizeDelta=size;strip.anchoredPosition3D=point;}
        }
        static void Apply(RectTransform pane,RectTransform[] roles,RectTransform strip)
        {
            if(pane.anchorMin!=pane.anchorMax||Vector2.Distance(pane.rect.size,new Vector2(2217.6f,1080))>.003f)throw new InvalidDataException("Management native design frame changed.");
            InNativeStrip(strip,()=>{foreach(var r in roles.Where(n=>!Canonical(n)))
            {
                var parent=r.parent as RectTransform;if(!parent||parent.rect.width<=0||parent.rect.height<=0||r.rect.width<=0||r.rect.height<=0)throw new InvalidDataException("Management tail owner is not positive: "+r.name);
                var size=r.rect.size;var point=r.anchoredPosition+Vector2.Scale(r.anchorMin+Vector2.Scale(r.anchorMax-r.anchorMin,r.pivot)-Vector2.one*.5f,parent.rect.size);
                r.anchorMin=r.anchorMax=Vector2.one*.5f;r.sizeDelta=size;r.anchoredPosition=point;
            }});
        }
        internal static void ConfigureNew(RectTransform pane,List<(string Key,Object Target)> keys)
        {Object Get(string key)=>keys.Single(x=>x.Key==key).Target;var roles=Roles(pane,Get);Apply(pane,roles,(RectTransform)Rect(Get("manageHeroStar0")).parent);}
        static string Local(Object o)
        {if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Page))throw new InvalidDataException("Management tail role is not a persistent own object.");return id.ToString(CultureInfo.InvariantCulture);}
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){if(!node)throw new InvalidDataException("Management tail node escaped root.");a.Push(node.GetSiblingIndex());}return a.ToArray();}
        static Transform At(Transform root,int[] a){foreach(int i in a)root=root.GetChild(i);return root;}
        static string Vector(Vector2 v)=>"{x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";
        [MenuItem("Tools/UI/迁移装备管理余项锚点")]
        public static void GenerateManagementTail()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_MANAGE_TAIL_GENERATE");if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use new empty absolute ASTRAL_MANAGE_TAIL_GENERATE.");
            var before=File.ReadAllBytes(Page);var meta=File.ReadAllBytes(Page+".meta");var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var map=source.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");var pane=map.Require<RectTransform>("manageComposition");var roles=Roles(pane,key=>map.Require<Object>(key));var targets=roles.Where(r=>!Canonical(r)).ToArray();
            var changes=new Dictionary<string,Vector2[]>();var commands=new Dictionary<string,Dictionary<string,string>>();var addresses=targets.ToDictionary(Local,r=>Address(source.transform,r));
            if(targets.Length!=0)
            {
                var saved=new SummonRectPatch.SavedVectors(before);foreach(var r in targets){string id=Local(r);saved.Require(id,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);saved.Require(id,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);saved.Require(id,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);saved.Require(id,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
                var roleAddresses=targets.ToDictionary(Local,r=>Address(pane,r));var strip=(RectTransform)map.Require<Image>("manageHeroStar0").transform.parent;var stripAddress=Address(pane,strip);var host=new GameObject("ManageTailPreview",typeof(RectTransform));host.SetActive(false);((RectTransform)host.transform).sizeDelta=Vector2.zero;GameObject preview=null;
                try
                {
                    preview=Object.Instantiate(pane.gameObject,host.transform,false);var root=(RectTransform)preview.transform;var live=roleAddresses.Values.Select(a=>(RectTransform)At(root,a)).ToArray();Apply(root,live,(RectTransform)At(root,stripAddress));
                    foreach(var pair in roleAddresses){var r=(RectTransform)At(root,pair.Value);if(!Canonical(r)||r.name!=targets.Single(n=>Local(n)==pair.Key).name)throw new InvalidDataException("Management tail native identity/axis differs.");changes.Add(pair.Key,new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});commands.Add(pair.Key,new Dictionary<string,string>{{"m_AnchorMin",Vector(r.anchorMin)},{"m_AnchorMax",Vector(r.anchorMax)},{"m_AnchoredPosition",Vector(r.anchoredPosition)},{"m_SizeDelta",Vector(r.sizeDelta)}});}
                }
                finally{if(preview)Object.DestroyImmediate(preview);Object.DestroyImmediate(host);}
            }
            var after=changes.Count==0?before:EnhanceLayoutAuthor.MergeRects(before,changes);Directory.CreateDirectory(output);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),meta);File.WriteAllText(Path.Combine(output,"Commands.json"),JObject.FromObject(commands).ToString());bool written=false;
            try
            {
                if(changes.Count!=0)
                {
                    if(!File.ReadAllBytes(Page).SequenceEqual(before)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new IOException("Management source changed during planning.");File.WriteAllBytes(Page,after);written=true;AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);
                    if(!File.ReadAllBytes(Page).SequenceEqual(after)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new InvalidDataException("Management import exceeded exact raw boundary.");var current=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var verify=new SummonRectPatch.SavedVectors(after);
                    foreach(var pair in addresses){var r=(RectTransform)At(current.transform,pair.Value);if(Local(r)!=pair.Key||!Canonical(r))throw new InvalidDataException("Management identity/axis changed.");verify.Require(pair.Key,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);verify.Require(pair.Key,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);verify.Require(pair.Key,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);verify.Require(pair.Key,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
                    var liveMap=current.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");if(Roles(liveMap.Require<RectTransform>("manageComposition"),key=>liveMap.Require<Object>(key)).Any(r=>!Canonical(r)))throw new InvalidDataException("Management tail closure remains noncanonical.");
                }
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=changes.Count==0?"AlreadyCanonicalNoAssetWrite":"Management28OwnVectorsGenerated",["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["targetIds"]=new JArray(changes.Keys),["newDocuments"]=0,["boundary"]="Exactly28ownRect four vectors. Existing2217.6x1080 frame,126adopted roles,17sharedStatRows,Card/Slot/nativeHLayout and all Map/IDs/fonts/styles/meta/raw other bytes preserved. Inner6stars use actual existing LayoutElement154.5x37.5 native box; its driven child/root vectors are restored. No runtime owner/newGO/components/Save/artifact table."}.ToString());
            }
            catch{if(written){File.WriteAllBytes(Page,before);File.WriteAllBytes(Page+".meta",meta);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);}throw;}
        }
        static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    }
}
