#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class BagTabLayoutProbe
    {
        const string TabPath="Assets/Game/Modules/Home/Res/Prefab/BagFilterTab.prefab";
        const string HeroPath="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string TabGuid="40311bc7989dd1540a723592d205988e";
        static readonly string[] Keys={"icon","selected","selectedIcon"};
        static readonly long[] OriginalRects={8836732319010915515,4660805251919651367,9213493231288240083};
        sealed class Placement
        {
            internal int[] Address;
            internal string Identity, Path, Host;
            internal JObject SavedRoot, SavedBindings;
        }

        [Test]
        public void Measure35PlacementsAtFourViewportsWithRealInventoryLayout()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_BAG_TAB_PROBE");
            Assert.That(output,Is.Not.Null.And.Not.Empty,"Set a new empty absolute ASTRAL_BAG_TAB_PROBE directory.");
            Assert.That(Path.IsPathRooted(output),Is.True);
            Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var paths=AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/Game"}).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p=>p==TabPath||AssetDatabase.GetDependencies(p,true).Contains(TabPath)).OrderBy(p=>p,StringComparer.Ordinal).ToArray();
            Assert.That(paths,Is.EquivalentTo(new[]{TabPath,HeroPath}),"A new consumer needs an explicit real-owner fixture.");
            var pins=paths.SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,Hash);
            Assert.That(AssetDatabase.AssetPathToGUID(TabPath),Is.EqualTo(TabGuid));
            var tab=AssetDatabase.LoadAssetAtPath<GameObject>(TabPath);
            var source=tab.GetComponent<BindingMap>();
            AssertSourceIdentity(source);
            var sourceRoot=(RectTransform)tab.transform;
            Assert.That(sourceRoot.anchorMin,Is.EqualTo(Vector2.zero),"Bare source remains a full-fill template, not a fabricated 112.5px game placement.");
            Assert.That(sourceRoot.anchorMax,Is.EqualTo(Vector2.one));
            Assert.That(sourceRoot.sizeDelta,Is.EqualTo(Vector2.zero));
            var cases=new List<Placement>();
            foreach(string path in paths)
            {
                var host=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach(var button in host.GetComponentsInChildren<GameButton>(true))
                {
                    var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(button.gameObject);
                    if(button.gameObject!=tab&&original!=tab)continue;
                    var map=button.GetComponent<BindingMap>(); AssertSourceIdentity(map);
                    cases.Add(new Placement{Address=Address(host.transform,button.transform),Identity=Id(button.transform),
                        Path=Relative(host.transform,button.transform),Host=path,SavedRoot=Saved((RectTransform)button.transform),SavedBindings=Bindings(map)});
                }
            }
            Assert.That(cases.Count,Is.EqualTo(35));
            Assert.That(cases.Select(c=>c.Host+"|"+string.Join("/",c.Address)).Distinct().Count(),Is.EqualTo(35));
            Assert.That(cases.Count(c=>c.Host==HeroPath),Is.EqualTo(34));
            var consumerWidths=cases.Where(c=>c.Host==HeroPath).Select(c=>(float)c.SavedRoot["size"][0]).ToArray();
            Assert.That(consumerWidths.Count(w=>w==112.5f),Is.EqualTo(29));
            Assert.That(consumerWidths.Count(w=>w==195f),Is.EqualTo(5));
            Assert.That(cases.Where(c=>c.Host==HeroPath).All(c=>(float)c.SavedRoot["size"][1]==87f),Is.True);
            var saved=new JArray(cases.Select(c=>new JObject{["host"]=c.Host,["identity"]=c.Identity,["path"]=c.Path,
                ["address"]=new JArray(c.Address),["root"]=c.SavedRoot,["bindings"]=c.SavedBindings}));
            var buttons=JObject.FromObject(paths.ToDictionary(p=>p,ButtonRecords));
            var rows=new JArray();
            foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
            {
                float scale=viewport.y/1080f;
                var surface=new GameObject("BagTabMeasure",typeof(RectTransform)).GetComponent<RectTransform>();
                surface.sizeDelta=new Vector2(viewport.x/scale,1080);
                surface.localScale=new Vector3(scale,scale,1);
                try
                {
                    foreach(string path in paths)
                    {
                        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                        var instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab,surface);
                        try
                        {
                            var entries=cases.Where(c=>c.Host==path).ToArray();
                            foreach(var entry in entries)
                            {
                                var map=At(instance.transform,entry.Address).GetComponent<BindingMap>();
                                ActivateParents(map.transform,surface);
                            }
                            HeroInventory view=null;
                            if(path==HeroPath)
                            {
                                view=new HeroInventory();
                                Invoke(typeof(UIBaseView),view,"Attach",instance);
                                // Exercise the actual resize/reentry code, without network/Binder/art loading.
                                Invoke(typeof(HeroInventory),view,"FitInventoryLayout",true);
                                Invoke(typeof(HeroInventory),view,"FitInventoryLayout",false);
                                Invoke(typeof(HeroInventory),view,"FitEquipmentLayout");
                            }
                            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);
                            Canvas.ForceUpdateCanvases();
                            foreach(var entry in entries)
                            {
                                var map=At(instance.transform,entry.Address).GetComponent<BindingMap>();
                                var root=(RectTransform)map.transform;
                                AssertSourceIdentity(map);
                                Assert.That(root.rect.width,Is.GreaterThan(0));Assert.That(root.rect.height,Is.GreaterThan(0));
                                var selected=map.Require<Image>("selected").gameObject;
                                bool selectedBefore=selected.activeSelf;
                                var states=new JObject();
                                foreach(bool enabled in new[]{false,true})
                                {
                                    selected.SetActive(enabled);
                                    LayoutRebuilder.ForceRebuildLayoutImmediate(root);
                                    Canvas.ForceUpdateCanvases();
                                    var controls=new JObject();
                                    foreach(string key in Keys)
                                    {
                                        var image=map.Require<Image>(key);
                                        controls[key]=new JObject{["rect"]=Rect(image.rectTransform,root,viewport),["image"]=ImageState(image)};
                                    }
                                    states[enabled?"selected":"normal"]=new JObject{["root"]=Rect(root,surface,viewport),
                                        ["parent"]=Rect((RectTransform)root.parent,surface,viewport),["controls"]=controls};
                                }
                                selected.SetActive(selectedBefore);
                                rows.Add(new JObject{["host"]=path,["identity"]=entry.Identity,["path"]=entry.Path,
                                    ["width"]=viewport.x,["height"]=viewport.y,["canvasScale"]=scale,
                                    ["logicalCanvas"]=new JArray(surface.rect.width,surface.rect.height),
                                    ["kind"]=path==TabPath?"StandaloneFullFillControlNotGameEntry":"ActualHeroInventoryNestedPlacement",
                                    ["realLayout"]=path==HeroPath?"HeroInventory.Attach;FitInventoryLayout(true,false);FitEquipmentLayout;UGUILayout":"SourceStandaloneFullFill",
                                    ["button"]=new JObject{["enabled"]=map.Require<GameButton>("button").enabled,["interactable"]=map.Require<GameButton>("button").interactable},
                                    ["sourceSelectedActive"]=selectedBefore,["states"]=states});
                            }
                        }
                        finally{Object.DestroyImmediate(instance);}
                    }
                }
                finally{Object.DestroyImmediate(surface.gameObject);}
            }
            Assert.That(rows.Count,Is.EqualTo(140));
            foreach(var pin in pins)Assert.That(Hash(pin.Key),Is.EqualTo(pin.Value),"Read-only geometry probe modified a source: "+pin.Key);
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output,"Geometry.json"),new JObject{["status"]="Measured140PlacementsTwoSelectionStates",
                ["gamePlacements"]=34,["standaloneControls"]=1,["viewports"]=4,["rows"]=rows,["savedSources"]=saved,
                ["sourceHashes"]=JObject.FromObject(pins),["buttonRecordHashes"]=buttons,
                ["scope"]="34 real nested placements + 1 explicit full-fill standalone control; CanvasScaler height-match model; real View resize/layout methods. No renderer, PNG, raycaster, audio, network, business Binder, glyph mesh or pixel-match claim.",
                ["comparison"]="Geometry compare per numeric axis <=.003; never JToken.DeepEquals on Single/Double geometry. Persistent IDs/buttons/sprites/states compare exact; source saved Root vectors compare Value<float>() on both sides."}.ToString());
        }

        static void AssertSourceIdentity(BindingMap map)
        {
            Component Original(Component value)=>EditorUtility.IsPersistent(value)&&AssetDatabase.GetAssetPath(value)==TabPath?value:PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);
            for(int i=0;i<Keys.Length;i++)Assert.That(Id(Original(map.Require<Image>(Keys[i]).rectTransform)),Is.EqualTo(TabGuid+":"+OriginalRects[i]));
            Assert.That(Id(Original(map.Require<GameButton>("button"))),Is.EqualTo(TabGuid+":4391850646744855106"));
        }
        static JObject ImageState(Image image)=>new JObject{["sprite"]=image.sprite?Id(image.sprite):"null",["enabled"]=image.enabled,
            ["raycast"]=image.raycastTarget,["preserveAspect"]=image.preserveAspect,["type"]=image.type.ToString(),
            ["color"]=new JArray(image.color.r,image.color.g,image.color.b,image.color.a)};
        static JObject Bindings(BindingMap map)=>new JObject{["button"]=Id(map.Require<GameButton>("button")),["icon"]=Id(map.Require<Image>("icon")),
            ["selected"]=Id(map.Require<Image>("selected")),["selectedIcon"]=Id(map.Require<Image>("selectedIcon"))};
        static JObject Saved(RectTransform r)=>new JObject{["min"]=new JArray(r.anchorMin.x,r.anchorMin.y),["max"]=new JArray(r.anchorMax.x,r.anchorMax.y),
            ["position"]=new JArray(r.anchoredPosition.x,r.anchoredPosition.y),["size"]=new JArray(r.sizeDelta.x,r.sizeDelta.y),
            ["pivot"]=new JArray(r.pivot.x,r.pivot.y),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),
            ["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w)};
        static JObject Rect(RectTransform r,Transform relative,Vector2Int viewport)
        {
            var corners=new Vector3[4];r.GetWorldCorners(corners);
            return new JObject{["size"]=new JArray(r.rect.width,r.rect.height),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),
                ["physicalCanvasCorners"]=new JArray(corners.Select(p=>new JArray(p.x+viewport.x*.5f,p.y+viewport.y*.5f,p.z))),
                ["relativeCorners"]=new JArray(corners.Select(p=>{var q=relative.InverseTransformPoint(p);return new JArray(q.x,q.y,q.z);}))};
        }
        static void Invoke(Type owner,object target,string name,params object[] args)
        {
            var method=owner.GetMethod(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
            Assert.That(method,Is.Not.Null,name);method.Invoke(target,args);
        }
        static int[] Address(Transform root,Transform node){var path=new Stack<int>();for(;node!=root;node=node.parent){Assert.That(node,Is.Not.Null);path.Push(node.GetSiblingIndex());}return path.ToArray();}
        static Transform At(Transform root,int[] path){foreach(int index in path)root=root.GetChild(index);return root;}
        static string Relative(Transform root,Transform node){var path=new Stack<string>();for(;node!=root;node=node.parent)path.Push(node.name);return root.name+"/"+string.Join("/",path);}
        static void ActivateParents(Transform node,Transform stop){for(;node&&node!=stop;node=node.parent)node.gameObject.SetActive(true);}
        static string Id(Object value){Assert.That(value,Is.Not.Null);Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id),Is.True);return guid+":"+id;}
        static string Hash(string path){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
        static Dictionary<string,string> ButtonRecords(string path)
        {
            string text=File.ReadAllText(path);var result=new Dictionary<string,string>();
            foreach(Match doc in Regex.Matches(text,@"(?ms)^--- !u!114 &(-?\d+)[^\n]*\n.*?(?=^--- !u!|\z)"))
                if(doc.Value.Contains("guid: c49dca4843b409241804ed1fd43689e2"))
                {using var sha=SHA256.Create();result.Add(doc.Groups[1].Value,BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(doc.Value))).Replace("-","").ToLowerInvariant());}
            return result;
        }
    }
}
#endif
