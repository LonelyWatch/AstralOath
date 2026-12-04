using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Editor
{
    internal static class GrowthSkillAuthor
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static RectTransform Rect(Object o)=>(RectTransform)(o is GameObject g?g.transform:((Component)o).transform);
        static bool Own(Object o){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(o);return !original||AssetDatabase.GetAssetPath(original)==Page;}
        static RectTransform Under(RectTransform node,Transform parent)
        {
            if(node==parent)throw new InvalidDataException("Tower graphic has no separate owned anchor.");
            for(;node&&node.parent!=parent;node=node.parent as RectTransform){}
            if(!node||!Own(node))throw new InvalidDataException("Tower graphic ownership changed.");return node;
        }
        // One fixed skill column plus fixed training controls, resolved through actual bindings.
        static RectTransform[] Discover(BindingMap map)
        {
            var result=new HashSet<RectTransform>();
            void Add(RectTransform r){if(!Own(r))throw new InvalidDataException("Growth skill anchor is not owned.");if(!Canonical(r))result.Add(r);}
            var column=(RectTransform)map.Require<GameText>("skillName").transform.parent;
            foreach(var r in column.GetComponentsInChildren<RectTransform>(true))if(r!=column&&Own(r)&&!Canonical(r))result.Add(r);
            foreach(string key in new[]{"trainingElement","trainingRole","trainingImprint","progressRail"})Add(Rect(map.Require<Image>(key)));
            for(int i=0;i<4;i++){var icon=Rect(map.Require<Image>("materialIcon"+i));Add(icon);Add((RectTransform)icon.parent);}
            if(result.Count!=0&&result.Count!=95)throw new InvalidDataException("Expected95 skill and fixed-training roles, got "+result.Count);
            return result.ToArray();
        }
        static void Center(RectTransform r)
        {
            var parent=(RectTransform)r.parent;
            if(parent.rect.width<=0||parent.rect.height<=0||r.rect.width<=0||r.rect.height<=0)throw new InvalidDataException("Tower fixed owner is not positive: "+r.name);
            var size=r.rect.size;var point=r.anchoredPosition+Vector2.Scale(r.anchorMin+Vector2.Scale(r.anchorMax-r.anchorMin,r.pivot)-Vector2.one*.5f,parent.rect.size);
            r.anchorMin=r.anchorMax=Vector2.one*.5f;r.sizeDelta=size;r.anchoredPosition=point;
        }
        static void InNativeFrame(RectTransform root,Action action)
        {
            var size=root.sizeDelta;var point=root.anchoredPosition3D;
            try{root.sizeDelta=new Vector2(1920,1080);action();}
            finally{root.sizeDelta=size;root.anchoredPosition3D=point;}
        }
        static void FitColumn(BindingMap overlay)
        {
            var column=(RectTransform)overlay.Require<GameText>("skillName").transform.parent;
            var fitter=column.GetComponent<AspectRatioFitter>();
            if(!fitter||!fitter.IsActive()||fitter.aspectMode!=AspectRatioFitter.AspectMode.HeightControlsWidth)throw new InvalidDataException("Skill column needs its active native height fitter.");
            typeof(AspectRatioFitter).GetMethod("UpdateRect",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(fitter,null);
            if(column.rect.width<=0||column.rect.height<=0)throw new InvalidDataException("Skill column native owner is not positive.");
        }
        internal static void ConfigureNew(BindingMap overlay)=>InNativeFrame((RectTransform)overlay.transform,()=>{FitColumn(overlay);foreach(var r in Discover(overlay))Center(r);});
        static string Local(Object o)
        {
            if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Page))throw new InvalidDataException("Tower role is not a persistent own object.");
            return id.ToString(CultureInfo.InvariantCulture);
        }
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){if(!node)throw new InvalidDataException("Tower node escaped root.");a.Push(node.GetSiblingIndex());}return a.ToArray();}
        static Transform At(Transform root,int[] a){foreach(int i in a)root=root.GetChild(i);return root;}
        static string Vector(Vector2 v)=>"{x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";
        static Dictionary<string,Dictionary<string,string>> Plan(GameObject source,byte[] raw)
        {
            var overlay=source.GetComponent<BindingMap>().Require<BindingMap>("growth");var targets=Discover(overlay);
            var commands=new Dictionary<string,Dictionary<string,string>>();if(targets.Length==0)return commands;
            var saved=new SummonRectPatch.SavedVectors(raw);var addresses=targets.ToDictionary(Local,r=>Address(source.transform,r));
            foreach(var r in targets){string id=Local(r);saved.Require(id,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);saved.Require(id,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);saved.Require(id,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);saved.Require(id,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
            var host=new GameObject("TowerPreview",typeof(RectTransform));host.SetActive(false);((RectTransform)host.transform).sizeDelta=Vector2.zero;GameObject preview=null;
            try
            {
                preview=Object.Instantiate(source,host.transform,false);preview.name=source.name;
                foreach(var b in preview.GetComponentsInChildren<Behaviour>(true))if(b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)b.enabled=false;
                InNativeFrame((RectTransform)preview.transform,()=>
                {
                    var live=preview.GetComponent<BindingMap>().Require<BindingMap>("growth");live.gameObject.SetActive(true);live.Require<GameObject>("page").SetActive(true);live.Require<GameObject>("skillPage").SetActive(true);host.SetActive(true);
                    FitColumn(live);
                    foreach(var pair in addresses)
                    {
                        var role=(RectTransform)At(preview.transform,pair.Value);var owner=role.parent as RectTransform;
                        if(!owner||owner.rect.width<=0||owner.rect.height<=0||role.rect.width<=0||role.rect.height<=0)throw new InvalidDataException("Skill preview owner must be positive before migration: "+role.name);
                    }
                    foreach(var pair in addresses)
                    {
                        var original=targets.Single(r=>Local(r)==pair.Key);var r=(RectTransform)At(preview.transform,pair.Value);
                        if(r.name!=original.name||r.GetType()!=original.GetType())throw new InvalidDataException("Tower full-address identity differs.");
                        Center(r);commands.Add(pair.Key,new Dictionary<string,string>{{"m_AnchorMin",Vector(r.anchorMin)},{"m_AnchorMax",Vector(r.anchorMax)},{"m_AnchoredPosition",Vector(r.anchoredPosition)},{"m_SizeDelta",Vector(r.sizeDelta)}});
                    }
                });
            }
            finally{if(preview)Object.DestroyImmediate(preview);Object.DestroyImmediate(host);}
            return commands;
        }
        [MenuItem("Tools/UI/迁移技能养成布局锚点")]
        public static void GenerateSkillAnchors()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_GROWTH_SKILL_GENERATE");
            if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use new empty absolute ASTRAL_GROWTH_SKILL_GENERATE.");
            var before=File.ReadAllBytes(Page);var meta=File.ReadAllBytes(Page+".meta");var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);
            var commands=Plan(source,before);var after=SummonRectPatch.Merge(before,commands);Directory.CreateDirectory(output);
            File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),meta);File.WriteAllText(Path.Combine(output,"Commands.json"),JObject.FromObject(commands).ToString());
            var addresses=source.GetComponentsInChildren<RectTransform>(true).Where(r=>Own(r)&&commands.ContainsKey(Local(r))).ToDictionary(Local,r=>Address(source.transform,r));bool written=false;
            try
            {
                if(commands.Count!=0)
                {
                    if(!File.ReadAllBytes(Page).SequenceEqual(before)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new IOException("Tower source changed during planning.");
                    File.WriteAllBytes(Page,after);written=true;AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);
                    if(!File.ReadAllBytes(Page).SequenceEqual(after)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new InvalidDataException("Tower import exceeded exact raw boundary.");
                    var current=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var verified=new SummonRectPatch.SavedVectors(after);
                    foreach(var c in commands){var r=(RectTransform)At(current.transform,addresses[c.Key]);if(Local(r)!=c.Key)throw new InvalidDataException("Tower identity changed.");verified.Require(c.Key,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);verified.Require(c.Key,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);verified.Require(c.Key,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);verified.Require(c.Key,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
                    if(Discover(current.GetComponent<BindingMap>().Require<BindingMap>("growth")).Length!=0)throw new InvalidDataException("Tower fixed closure remains noncanonical.");
                }
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=commands.Count==0?"AlreadyCanonicalNoAssetWrite":"Growth95SkillRectsGenerated",["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["targetIds"]=new JArray(commands.Keys),["newDocuments"]=0,["boundary"]="Only95 own Rect four vectors in the fixed skill column and fixed training controls. Dynamic cost rows and their seven children use the View layout after business renders; source defaults retain the original inactive cache geometry. No prefab Save, new nodes/components, economics/Input/media/nested changes or artifact ID table; original concreteIDs/parent/Map/style/meta/all other bytes exact."}.ToString());
            }
            catch{if(written){File.WriteAllBytes(Page,before);File.WriteAllBytes(Page+".meta",meta);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);}throw;}
        }
        static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    }
}
