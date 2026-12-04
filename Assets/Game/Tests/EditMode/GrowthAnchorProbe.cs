#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GrowthAnchorProbe
    {
        const string HeroPath="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        sealed class Entry
        {
            internal string Id,Owner,Path;internal int[] Address;internal JObject Source;
        }
        [Test]
        public void Measure103OwnedRectsAndParentsAtFourViewportsWithoutGrowthBusiness()
        {
            string scopePath=Environment.GetEnvironmentVariable("ASTRAL_GROWTH_SCOPE");
            string output=Environment.GetEnvironmentVariable("ASTRAL_GROWTH_PROBE");
            Assert.That(scopePath,Is.Not.Null.And.Not.Empty);Assert.That(output,Is.Not.Null.And.Not.Empty);
            Assert.That(Path.IsPathRooted(output),Is.True);
            Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=JObject.Parse(File.ReadAllText(scopePath));
            Assert.That((string)scope["sourceAsset"],Is.EqualTo(HeroPath));
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(HeroPath);
            string guid=AssetDatabase.AssetPathToGUID(HeroPath);
            var sourceRects=source.GetComponentsInChildren<RectTransform>(true);
            var lookup=sourceRects.GroupBy(r=>Reference(r)).ToDictionary(g=>g.Key,g=>g.ToArray());
            RectTransform Find(string id)
            {
                Assert.That(lookup.TryGetValue(guid+":"+id,out var found),Is.True,"Source Rect missing: "+id);
                Assert.That(found.Length,Is.EqualTo(1),"Source ID must be unique: "+id);return found[0];
            }
            var owners=((JArray)scope["owners"]).OfType<JObject>().ToDictionary(o=>(string)o["name"],o=>Find((string)o["id"]));
            var cases=new List<Entry>();
            foreach(var candidate in ((JArray)scope["candidates"]).OfType<JObject>())
            {
                string id=(string)candidate["id"];var rect=Find(id);
                Assert.That(Reference(rect.parent),Is.EqualTo(guid+":"+(string)candidate["parentSourceId"]),"Frozen direct parent changed: "+id);
                Assert.That(rect.GetComponent<RawImage>(),Is.Null);Assert.That(rect.GetComponent<LayoutGroup>(),Is.Null);
                Assert.That(rect.GetComponent<LayoutElement>(),Is.Null);Assert.That(rect.GetComponent<ContentSizeFitter>(),Is.Null);Assert.That(rect.GetComponent<AspectRatioFitter>(),Is.Null);
                Assert.That(rect.parent.GetComponent<LayoutGroup>(),Is.Null,"Do not freeze a layout-driven child.");
                var text=rect.GetComponent<GameText>();if(text)Assert.That(text.enableAutoSizing,Is.False,"Auto-size belongs to a later scope.");
                var image=rect.GetComponent<Image>();if(image)Assert.That(image.type,Is.Not.EqualTo(Image.Type.Filled),"Dynamic filled progress is excluded.");
                cases.Add(new Entry{Id=id,Owner=(string)candidate["owner"],Path=(string)candidate["path"],Address=Address(source.transform,rect),
                    Source=new JObject{["id"]=id,["parent"]=Reference(rect.parent),["rect"]=Saved(rect),["appearance"]=Appearance(rect)}});
            }
            Assert.That(cases.Count,Is.EqualTo(103));Assert.That(cases.Select(c=>c.Id).Distinct().Count(),Is.EqualTo(103));
            bool WithinOwners(Transform node)=>owners.Values.Any(o=>node==o||node.IsChildOf(o));
            string OriginalPath(RectTransform rect)=>rect?AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect)):"";
            var nested=sourceRects.Where(r=>WithinOwners(r)&&OriginalPath(r)!=""&&OriginalPath(r)!=HeroPath&&OriginalPath(r)!=OriginalPath(r.parent as RectTransform)).ToArray();
            nested=nested.Where(r=>!nested.Any(parent=>parent!=r&&r.IsChildOf(parent))).ToArray();
            Assert.That(nested.Length,Is.GreaterThanOrEqualTo(7),"Four material and three selected-penguin nested roots must be observed, not silently omitted.");
            var boundaries=nested.Select(r=>new Entry{Id=Reference(r),Path=Relative(source.transform,r),Address=Address(source.transform,r),
                Source=new JObject{["id"]=Reference(r),["original"]=Reference(PrefabUtility.GetCorrespondingObjectFromOriginalSource(r)),["rect"]=Saved(r)}}).ToArray();
            var paths=new HashSet<string>{HeroPath,HeroPath+".meta",scopePath};
            foreach(var root in nested)
            {
                string path=AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(root));
                if(!string.IsNullOrEmpty(path)){paths.Add(path);paths.Add(path+".meta");}
            }
            var hashes=paths.ToDictionary(p=>p,Hash);var rows=new JArray();var ownerRows=new JArray();var nestedRows=new JArray();
            var firstSizes=new Dictionary<string,Vector2>();var unstable=new JArray();
            foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
            {
                float scale=viewport.y/1080f;
                var surface=new GameObject("GrowthMeasure",typeof(RectTransform)).GetComponent<RectTransform>();
                surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);surface.gameObject.SetActive(false);
                try
                {
                    var instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);
                    try
                    {
                        foreach(var audio in instance.GetComponentsInChildren<AudioSource>(true))audio.enabled=false;
                        foreach(var raw in instance.GetComponentsInChildren<RawImage>(true))raw.enabled=false;
                        foreach(var entry in cases)Activate(At(instance.transform,entry.Address),surface);
                        surface.gameObject.SetActive(true);
                        var view=new HeroInventory();Invoke(typeof(UIBaseView),view,"Attach",instance);
                        Invoke(typeof(HeroInventory),view,"FitInventoryLayout",true);Invoke(typeof(HeroInventory),view,"FitInventoryLayout",false);
                        Invoke(typeof(HeroInventory),view,"FitEquipmentLayout");
                        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();
                        foreach(var pair in owners)
                        {
                            var rect=(RectTransform)At(instance.transform,Address(source.transform,pair.Value));
                            ownerRows.Add(new JObject{["owner"]=pair.Key,["width"]=viewport.x,["height"]=viewport.y,["rect"]=Measure(rect,surface,viewport)});
                            Stable("Owner:"+pair.Key,rect.rect.size,viewport);
                            var expected=((JArray)scope["owners"]).OfType<JObject>().Single(o=>(string)o["name"]==pair.Key)["savedDesignSize"];
                            Assert.That(Bits(rect.rect.width),Is.EqualTo(Bits(expected[0].Value<float>())));Assert.That(Bits(rect.rect.height),Is.EqualTo(Bits(expected[1].Value<float>())));
                        }
                        foreach(var entry in cases)
                        {
                            var rect=(RectTransform)At(instance.transform,entry.Address);var parent=(RectTransform)rect.parent;
                            Assert.That(Reference(PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect)),Is.EqualTo(guid+":"+entry.Id));
                            Assert.That(rect.rect.width,Is.GreaterThan(0));Assert.That(rect.rect.height,Is.GreaterThan(0));
                            Assert.That(parent.rect.width,Is.GreaterThan(0));Assert.That(parent.rect.height,Is.GreaterThan(0));
                            Stable("Parent:"+entry.Id,parent.rect.size,viewport);
                            rows.Add(new JObject{["id"]=entry.Id,["owner"]=entry.Owner,["path"]=entry.Path,["width"]=viewport.x,["height"]=viewport.y,
                                ["canvasScale"]=scale,["rect"]=Measure(rect,surface,viewport),["parent"]=Measure(parent,surface,viewport),["withinParent"]=Measure(rect,parent,viewport),["appearance"]=Appearance(rect)});
                        }
                        foreach(var entry in boundaries)
                        {
                            var rect=(RectTransform)At(instance.transform,entry.Address);
                            nestedRows.Add(new JObject{["id"]=entry.Id,["path"]=entry.Path,["width"]=viewport.x,["height"]=viewport.y,
                                ["rect"]=Measure(rect,surface,viewport),["parent"]=Measure((RectTransform)rect.parent,surface,viewport)});
                        }
                    }
                    finally{Object.DestroyImmediate(instance);}
                }
                finally{Object.DestroyImmediate(surface.gameObject);}
            }
            Assert.That(rows.Count,Is.EqualTo(412));
            foreach(var hash in hashes)Assert.That(Hash(hash.Key),Is.EqualTo(hash.Value),"Probe cannot save any source.");
            Directory.CreateDirectory(output);
            var result=new JObject{["status"]=unstable.Count==0?"Measured412PositiveStableOwnedRects":"CapturedUnstableParentEvidence",
                ["sourceHashes"]=JObject.FromObject(hashes),["baselineScopeSourceSHA"]=scope["sourceAssetSHA"],["savedSources"]=new JArray(cases.Select(c=>c.Source)),
                ["owners"]=ownerRows,["rows"]=rows,["nestedSourceBoundaries"]=new JArray(boundaries.Select(c=>c.Source)),["nestedBounds"]=nestedRows,["unstable"]=unstable,
                ["excluded"]=scope["excluded"],["scope"]="Four authored fixed panels; actual complete HeroInventory View Attach/FitInventoryLayout(true,false)/FitEquipmentLayout and native layouts. No Binder/commands/network, portrait classes, render/mesh/PNG/input/audio. Clone RawImage/AudioSource disabled before activation. Nested roots only observed, never migrated.",
                ["comparison"]="Saved/source identity and parent sizes compare exact Single bits; future target anchors may change but corners retain .003 tolerance. No JToken.DeepEquals for floating geometry."};
            File.WriteAllText(Path.Combine(output,"Geometry.json"),result.ToString());
            Assert.That(unstable.Count,Is.EqualTo(0),"Actual direct parents changed size; JSON preserves cases requiring exclusion rather than a forced migration.");
            void Stable(string key,Vector2 size,Vector2Int viewport)
            {
                if(!firstSizes.TryGetValue(key,out var first)){firstSizes.Add(key,size);return;}
                if(Bits(size.x)!=Bits(first.x)||Bits(size.y)!=Bits(first.y))unstable.Add(new JObject{["key"]=key,["width"]=viewport.x,["height"]=viewport.y,
                    ["first"]=new JArray(first.x,first.y),["current"]=new JArray(size.x,size.y)});
            }
        }
        static JObject Appearance(RectTransform rect)
        {
            var result=new JObject{["active"]=rect.gameObject.activeSelf};var text=rect.GetComponent<GameText>();var image=rect.GetComponent<Image>();var button=rect.GetComponent<GameButton>();
            if(text)result["text"]=new JObject{["value"]=text.text,["font"]=Reference(text.font),["material"]=Reference(text.fontSharedMaterial),["fontSize"]=text.fontSize,
                ["style"]=text.fontStyle.ToString(),["alignment"]=text.alignment.ToString(),["autoSize"]=text.enableAutoSizing,["spacing"]=new JArray(text.characterSpacing,text.wordSpacing,text.lineSpacing),["color"]=Color(text.color)};
            if(image)result["image"]=new JObject{["sprite"]=Reference(image.sprite),["enabled"]=image.enabled,["color"]=Color(image.color),["type"]=image.type.ToString(),["aspect"]=image.preserveAspect,["raycast"]=image.raycastTarget};
            if(button)result["button"]=new JObject{["enabled"]=button.enabled,["interactable"]=button.interactable};return result;
        }
        static JArray Color(Color c)=>new JArray(c.r,c.g,c.b,c.a);
        static JObject Saved(RectTransform r)=>new JObject{["min"]=new JArray(r.anchorMin.x,r.anchorMin.y),["max"]=new JArray(r.anchorMax.x,r.anchorMax.y),
            ["size"]=new JArray(r.sizeDelta.x,r.sizeDelta.y),["position"]=new JArray(r.anchoredPosition.x,r.anchoredPosition.y),["pivot"]=new JArray(r.pivot.x,r.pivot.y),
            ["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w)};
        static JObject Measure(RectTransform rect,Transform relative,Vector2Int viewport)
        {
            var corners=new Vector3[4];rect.GetWorldCorners(corners);
            return new JObject{["size"]=new JArray(rect.rect.width,rect.rect.height),["scale"]=new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),
                ["physicalCanvasCorners"]=new JArray(corners.Select(p=>new JArray(p.x+viewport.x*.5f,p.y+viewport.y*.5f,p.z))),
                ["relativeCorners"]=new JArray(corners.Select(p=>{var q=relative.InverseTransformPoint(p);return new JArray(q.x,q.y,q.z);}))};
        }
        static string Reference(Object value)
        {if(!value)return "null";return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)?guid+":"+id:value.GetType().Name+":"+value.name;}
        static int[] Address(Transform root,Transform node){var values=new Stack<int>();for(;node!=root;node=node.parent){Assert.That(node,Is.Not.Null);values.Push(node.GetSiblingIndex());}return values.ToArray();}
        static Transform At(Transform root,int[] address){foreach(int index in address)root=root.GetChild(index);return root;}
        static void Activate(Transform node,Transform stop){for(;node&&node!=stop;node=node.parent)node.gameObject.SetActive(true);}
        static string Relative(Transform root,Transform node){var names=new Stack<string>();for(;node!=root;node=node.parent)names.Push(node.name);return root.name+"/"+string.Join("/",names);}
        static int Bits(float value)=>BitConverter.SingleToInt32Bits(value);
        static void Invoke(Type owner,object target,string name,params object[] args){var method=owner.GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);Assert.That(method,Is.Not.Null);method.Invoke(target,args);}
        static string Hash(string path){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
