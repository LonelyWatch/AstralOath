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
    internal static class SummonTailAuthor
    {
        const string Page="Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab";
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static bool FixedWidth(RectTransform r,RectTransform root)
        {
            if(!r||r==root)return false;var fit=r.GetComponent<AspectRatioFitter>();
            return fit&&fit.aspectMode==AspectRatioFitter.AspectMode.HeightControlsWidth||
                r.anchorMin.x==r.anchorMax.x&&r.sizeDelta.x>0||FixedWidth(r.parent as RectTransform,root)&&r.rect.width>0;
        }
        static void Center(RectTransform r)
        {
            var p=(RectTransform)r.parent;if(p.rect.width<=0||p.rect.height<=0)throw new InvalidDataException("A fixed tail role has no positive actual owner: "+r.name+" / "+p.name+" size="+p.rect.size+" active="+p.gameObject.activeInHierarchy);
            var size=r.rect.size;var point=r.anchoredPosition+Vector2.Scale(r.anchorMin+Vector2.Scale(r.anchorMax-r.anchorMin,r.pivot)-Vector2.one*.5f,p.rect.size);
            r.anchorMin=r.anchorMax=Vector2.one*.5f;r.sizeDelta=size;r.anchoredPosition=point;
        }
        internal static void ConfigureNew(BindingMap map)=>Design((RectTransform)map.transform,()=>
        {
            var root=(RectTransform)map.transform;Apply(map,root.GetComponentsInChildren<RectTransform>(true).Where(r=>r!=root&&!Canonical(r)&&Own(r)).ToArray());
        });
        static void Apply(BindingMap map,RectTransform[] remaining)
        {
            var root=(RectTransform)map.transform;
            if(remaining.Length==0)return;
            if(remaining.Length!=44)throw new InvalidDataException("Expected44 declared tail roles after the accepted migrations, got "+remaining.Length);
            var fixedRoles=remaining.Where(r=>FixedWidth(r.parent as RectTransform,root)).ToArray();
            if(fixedRoles.Length!=12)throw new InvalidDataException("The twelve fixed artifact/attribute children changed ownership.");
            foreach(var r in fixedRoles)Center(r);
            var view=Type.GetType("AstralOath.Client.Summon.SummonWindow, AstralOath.Client.Summon",true);
            var layout=view.GetMethod("LayoutTail",BindingFlags.NonPublic|BindingFlags.Static);if(layout==null)throw new InvalidDataException("The actual View semantic tail layout is missing.");
            layout.Invoke(null,new object[]{map});
            if(remaining.Any(r=>!Canonical(r)))throw new InvalidDataException("The View left a declared tail role with nonstandard axes.");
        }
        static bool Own(Object r)
        {var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(r);return !original||AssetDatabase.GetAssetPath(original)==Page;}
        static void Design(RectTransform root,Action action,GameObject previewHost=null)
        {
            var size=root.sizeDelta;var position=root.anchoredPosition3D;var active=new Dictionary<GameObject,bool>();
            var media=root.GetComponentsInChildren<Behaviour>(true).Where(b=>b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0).ToDictionary(b=>b,b=>b.enabled);
            try
            {
                foreach(var b in media.Keys)b.enabled=false;
                // The owned clone host starts inactive to suppress media during Instantiate.
                // Native ASRF.UpdateRect checks IsActive, so activate this host only after suppression.
                if(previewHost){active.Add(previewHost,previewHost.activeSelf);previewHost.SetActive(true);}
                foreach(var fitter in root.GetComponentsInChildren<AspectRatioFitter>(true))for(var node=fitter.transform;node;node=node==root?null:node.parent)
                {if(!active.ContainsKey(node.gameObject))active.Add(node.gameObject,node.gameObject.activeSelf);node.gameObject.SetActive(true);}
                // The actual Summon canvas and the four-viewport Before share this explicit native frame.
                root.sizeDelta=new Vector2(1920,1080);
                var update=typeof(AspectRatioFitter).GetMethod("UpdateRect",BindingFlags.Instance|BindingFlags.NonPublic);
                if(update==null)throw new InvalidDataException("The native aspect fitter update method changed.");
                foreach(var fitter in root.GetComponentsInChildren<AspectRatioFitter>(true))
                {if(!fitter.isActiveAndEnabled)throw new InvalidDataException("Native tail aspect fitter is inactive: "+fitter.name);update.Invoke(fitter,null);}
                action();
            }
            finally{foreach(var p in active)p.Key.SetActive(p.Value);foreach(var p in media)p.Key.enabled=p.Value;root.sizeDelta=size;root.anchoredPosition3D=position;}
        }
        static string Local(Object value)
        {
            if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Page))throw new InvalidDataException("Tail role is not a persistent own object.");
            return id.ToString(CultureInfo.InvariantCulture);
        }
        static int[] Address(Transform root,Transform node){var indices=new Stack<int>();for(;node!=root;node=node.parent){if(!node)throw new InvalidDataException("Tail node escaped owner.");indices.Push(node.GetSiblingIndex());}return indices.ToArray();}
        static Transform At(Transform root,int[] address){foreach(int index in address)root=root.GetChild(index);return root;}
        static string Vector(Vector2 v)=>"{x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";
        static Dictionary<string,Dictionary<string,string>> Plan(GameObject source,byte[] raw)
        {
            var root=source.transform;var targets=source.GetComponentsInChildren<RectTransform>(true).Where(r=>r!=root&&!Canonical(r)&&Own(r)).ToArray();
            if(targets.Length!=0&&targets.Length!=44)throw new InvalidDataException("Expected44 tail source roles after prior migrations, got "+targets.Length);
            var commands=new Dictionary<string,Dictionary<string,string>>();if(targets.Length==0)return commands;
            var saved=new SummonRectPatch.SavedVectors(raw);var addresses=targets.ToDictionary(Local,r=>Address(root,r));
            foreach(var r in targets)
            {string id=Local(r);saved.Require(id,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);saved.Require(id,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);saved.Require(id,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);saved.Require(id,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
            // Clone provenance is the persistent source UID plus its complete sibling address;
            // runtime Instantiate does not promise an OriginalSource link.
            var host=new GameObject("TailPreview",typeof(RectTransform));host.SetActive(false);((RectTransform)host.transform).sizeDelta=Vector2.zero;GameObject preview=null;
            try
            {
                preview=Object.Instantiate(source,host.transform,false);preview.name=source.name;
                foreach(var pair in addresses){var original=targets.Single(r=>Local(r)==pair.Key);var clone=At(preview.transform,pair.Value);if(clone.name!=original.name||clone.GetType()!=original.GetType())throw new InvalidDataException("Tail full-address identity differs.");}
                Design((RectTransform)preview.transform,()=>Apply(preview.GetComponent<BindingMap>(),addresses.Values.Select(a=>(RectTransform)At(preview.transform,a)).ToArray()),host);
                foreach(var pair in addresses)
                {
                    var r=(RectTransform)At(preview.transform,pair.Value);if(!Canonical(r)||r.rect.width<=0||r.rect.height<=0)throw new InvalidDataException("Tail native planning did not produce positive standard rectangles.");
                    commands.Add(pair.Key,new Dictionary<string,string>{{"m_AnchorMin",Vector(r.anchorMin)},{"m_AnchorMax",Vector(r.anchorMax)},{"m_AnchoredPosition",Vector(r.anchoredPosition)},{"m_SizeDelta",Vector(r.sizeDelta)}});
                }
            }
            finally{if(preview)Object.DestroyImmediate(preview);Object.DestroyImmediate(host);}
            return commands;
        }
        [MenuItem("Tools/UI/迁移召唤响应区域锚点")]
        public static void GenerateSummonTail()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_TAIL_GENERATE");
            if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use new empty absolute ASTRAL_SUMMON_TAIL_GENERATE.");
            var before=File.ReadAllBytes(Page);var meta=File.ReadAllBytes(Page+".meta");var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);
            var commands=Plan(source,before);var after=SummonRectPatch.Merge(before,commands);Directory.CreateDirectory(output);
            File.WriteAllBytes(Path.Combine(output,"BeforeSummon.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeSummon.prefab.meta"),meta);
            File.WriteAllText(Path.Combine(output,"Commands.json"),JObject.FromObject(commands).ToString());
            var addresses=source.GetComponentsInChildren<RectTransform>(true).Where(r=>Own(r)&&commands.ContainsKey(Local(r))).ToDictionary(Local,r=>Address(source.transform,r));
            bool written=false;
            try
            {
                if(commands.Count!=0)
                {
                    if(!File.ReadAllBytes(Page).SequenceEqual(before)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new IOException("Tail source changed during preflight.");
                    File.WriteAllBytes(Page,after);written=true;AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);
                    if(!File.ReadAllBytes(Page).SequenceEqual(after)||!File.ReadAllBytes(Page+".meta").SequenceEqual(meta))throw new InvalidDataException("Tail import exceeded exact raw boundary.");
                    var current=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var imported=new SummonRectPatch.SavedVectors(after);
                    foreach(var command in commands){var r=(RectTransform)At(current.transform,addresses[command.Key]);if(Local(r)!=command.Key)throw new InvalidDataException("Tail identity changed.");
                        imported.Require(command.Key,"m_AnchorMin",r.anchorMin.x,r.anchorMin.y);imported.Require(command.Key,"m_AnchorMax",r.anchorMax.x,r.anchorMax.y);imported.Require(command.Key,"m_AnchoredPosition",r.anchoredPosition.x,r.anchoredPosition.y);imported.Require(command.Key,"m_SizeDelta",r.sizeDelta.x,r.sizeDelta.y);}
                }
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=commands.Count==0?"AlreadyCanonicalNoAssetWrite":"Summon44SemanticRegionsGenerated",["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["targetIds"]=new JArray(commands.Keys),["newDocuments"]=0,
                    ["boundary"]="Only44 own concrete Rect four vectors. Existing View resize owns responsive positions; explicit1080 design authoring invokes the same semantic layout. No added node/component, hierarchy/Map/style/IDs/meta/all other bytes exact; no prefab Save."}.ToString());
            }
            catch{if(written){File.WriteAllBytes(Page,before);File.WriteAllBytes(Page+".meta",meta);AssetDatabase.ImportAsset(Page,ImportAssetOptions.ForceUpdate);}throw;}
        }
        static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    }
}
