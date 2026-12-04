using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Editor
{
    internal static class PotionRectAuthor
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static bool Own(Object o){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(o);return !original||AssetDatabase.GetAssetPath(original)==Page;}
        static RectTransform[] Discover(BindingMap map)
        {
            RectTransform Field(string key){var o=map.Require<Object>(key);return (RectTransform)(o is GameObject g?g.transform:((Component)o).transform);}
            var page=(RectTransform)Field("title").parent;var hero=(RectTransform)Field("name").parent;
            var roles=new List<RectTransform>{page,hero,Field("title"),Field("hint"),Field("illustration"),(RectTransform)Field("live").parent,Field("name"),Field("intro"),Field("sort"),Field("filterGlyph"),Field("order"),Field("message")};
            foreach(string name in new[]{"TitleRule","OwnedHeroes"})roles.Add((RectTransform)page.Find(name));
            foreach(string name in new[]{"Traits","DetailLine","PowerDivider","CombatPower"})roles.Add((RectTransform)hero.Find(name));
            var sky=hero.Find("SkyViewport");foreach(string name in new[]{"HeroBackdrop","HeroBackdropVignette","BackdropRight","BackdropLowerLeft","BackdropLeft"})roles.Add((RectTransform)sky.Find(name));
            var foreground=hero.Find("PortraitShading");foreach(string name in new[]{"OuterRight","LowerBlue","RightCentre","LowerRight","BottomBlue","TopRight","BehindHeroName"})roles.Add((RectTransform)foreground.Find(name));
            var stars=Field("stars");if(stars.childCount!=6)throw new InvalidDataException("Potion rarity child closure changed.");for(int i=0;i<6;i++)roles.Add((RectTransform)stars.GetChild(i));
            for(int i=0;i<3;i++)roles.Add(Field("skillAnchor"+i));
            if(roles.Count!=39||roles.Distinct().Count()!=39||roles.Any(n=>!n||!Own(n)))throw new InvalidDataException("Expected39 unique own potion roles.");
            var targets=roles.Where(n=>!Canonical(n)).ToArray();if(targets.Length!=0&&targets.Length!=39)throw new InvalidDataException("Potion layout is only partly migrated.");return targets;
        }
        static void Apply(BindingMap map)
        {
            var method=typeof(HeroInventory).GetMethod("LayoutPotionPicker",BindingFlags.Instance|BindingFlags.NonPublic);
            if(method==null)throw new MissingMethodException("HeroInventory.LayoutPotionPicker");
            method.Invoke(new HeroInventory(),new object[]{map});
        }
        static void NativeFrame(RectTransform root,Action action)
        {
            var min=root.anchorMin;var max=root.anchorMax;var size=root.sizeDelta;var point=root.anchoredPosition3D;
            try{root.anchorMin=root.anchorMax=Vector2.one*.5f;root.sizeDelta=new Vector2(1920,1080);root.anchoredPosition=Vector2.zero;action();}
            finally{root.anchorMin=min;root.anchorMax=max;root.sizeDelta=size;root.anchoredPosition3D=point;}
        }
        internal static void ConfigureNew(BindingMap map)=>NativeFrame((RectTransform)map.transform,()=>Apply(map));
        static string Local(Object o)
        {
            if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Page))throw new InvalidDataException("Potion role is not a persistent own object.");
            return id.ToString(CultureInfo.InvariantCulture);
        }
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){if(!node)throw new InvalidDataException("Potion node escaped root.");a.Push(node.GetSiblingIndex());}return a.ToArray();}
        static Transform At(Transform root,int[] a){foreach(int i in a)root=root.GetChild(i);return root;}
        static string Vector(Vector2 v)=>"{x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";
        static Dictionary<string,Dictionary<string,string>> Plan(GameObject source,byte[] raw,out Dictionary<string,Vector2[]> changes)
        {
            var map=source.GetComponent<BindingMap>().Require<BindingMap>("bagPotionPicker");var targets=Discover(map);
            var native=new Dictionary<string,Vector2[]>();changes=native;
            var commands=new Dictionary<string,Dictionary<string,string>>();if(targets.Length==0)return commands;
            var saved=new SummonRectPatch.SavedVectors(raw);var addresses=targets.ToDictionary(Local,r=>Address(source.transform,r));
            foreach(var r in targets){string id=Local(r);saved.Require(id,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);saved.Require(id,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);saved.Require(id,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);saved.Require(id,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
            var host=new GameObject("PotionPreview",typeof(RectTransform));host.SetActive(false);((RectTransform)host.transform).sizeDelta=Vector2.zero;GameObject preview=null;
            try
            {
                preview=Object.Instantiate(source,host.transform,false);preview.name=source.name;
                foreach(var b in preview.GetComponentsInChildren<Behaviour>(true))if(b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)b.enabled=false;
                NativeFrame((RectTransform)preview.transform,()=>
                {
                    var live=preview.GetComponent<BindingMap>().Require<BindingMap>("bagPotionPicker");Apply(live);
                    foreach(var pair in addresses)
                    {
                        var original=targets.Single(r=>Local(r)==pair.Key);var r=(RectTransform)At(preview.transform,pair.Value);var parent=r.parent as RectTransform;
                        if(r.name!=original.name||r.GetType()!=original.GetType())throw new InvalidDataException("Potion full-address identity differs.");
                        if(!parent||parent.rect.width<=0||parent.rect.height<=0||r.rect.width<=0||r.rect.height<=0)throw new InvalidDataException("Potion owner is not positive: "+r.name);
                        if(!Canonical(r))throw new InvalidDataException("Potion role remains noncanonical: "+r.name);
                        native.Add(pair.Key,new[]{r.anchorMin,r.anchorMax,r.anchoredPosition,r.sizeDelta});
                        commands.Add(pair.Key,new Dictionary<string,string>{{"m_AnchorMin",Vector(r.anchorMin)},{"m_AnchorMax",Vector(r.anchorMax)},{"m_AnchoredPosition",Vector(r.anchoredPosition)},{"m_SizeDelta",Vector(r.sizeDelta)}});
                    }
                });
            }
            finally{if(preview)Object.DestroyImmediate(preview);Object.DestroyImmediate(host);}
            return commands;
        }
        [MenuItem("Tools/UI/迁移魔药选择布局锚点")]
        public static void GeneratePotionAnchors()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_POTION_ANCHOR_GENERATE");
            if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use new empty absolute ASTRAL_POTION_ANCHOR_GENERATE.");
            var before=File.ReadAllBytes(Page);var meta=File.ReadAllBytes(Page+".meta");var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);
            var commands=Plan(source,before,out var changes);var after=changes.Count==0?before:EnhanceLayoutAuthor.MergeRects(before,changes);Directory.CreateDirectory(output);
            File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeHero.prefab.meta"),meta);File.WriteAllText(Path.Combine(output,"Commands.json"),JObject.FromObject(commands).ToString());
            var addresses=source.GetComponentsInChildren<RectTransform>(true).Where(r=>Own(r)&&commands.ContainsKey(Local(r))).ToDictionary(Local,r=>Address(source.transform,r));bool written=false;
            try
            {
                if(commands.Count!=0)
                {
                    if(!File.ReadAllBytes(Page).SequenceEqual(before)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new IOException("Potion source changed during planning.");
                    File.WriteAllBytes(Page,after);written=true;AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);
                    if(!File.ReadAllBytes(Page).SequenceEqual(after)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new InvalidDataException("Potion import exceeded exact raw boundary.");
                    var current=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var verified=new SummonRectPatch.SavedVectors(after);
                    foreach(var c in commands){var r=(RectTransform)At(current.transform,addresses[c.Key]);if(Local(r)!=c.Key)throw new InvalidDataException("Potion identity changed.");verified.Require(c.Key,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);verified.Require(c.Key,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);verified.Require(c.Key,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);verified.Require(c.Key,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
                    if(Discover(current.GetComponent<BindingMap>().Require<BindingMap>("bagPotionPicker")).Length!=0)throw new InvalidDataException("Potion closure remains noncanonical.");
                }
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=commands.Count==0?"AlreadyCanonicalNoAssetWrite":"Potion39RectsGenerated",["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["targetIds"]=new JArray(commands.Keys),["newDocuments"]=0,["boundary"]="Only39 own Rect four vectors. View sizes33 responsive Panel/Hero roles plus6 original stars under186x50 rarity. Original15 own boundaries plus3 shared skill roots retain saved fields; native rarity preferred-width writer,3-column Grid,SkillStageLayout,metadata,IDs,parent,Map,styles/media and every other raw byte remain unchanged. No prefab Save or artifact ID table."}.ToString());
            }
            catch{if(written){File.WriteAllBytes(Page,before);File.WriteAllBytes(Page+".meta",meta);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);}throw;}
        }
        static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    }
}
