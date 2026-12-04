#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class BagTabCycleProbe
    {
        [Test]
        public void VisibleRectsReturnWithoutManualLayoutRebuildOrSelectionPrewarm()
        {
            string before=Environment.GetEnvironmentVariable("ASTRAL_BAG_TAB_BEFORE");
            string output=Environment.GetEnvironmentVariable("ASTRAL_BAG_TAB_CYCLE");
            Assert.That(before,Is.Not.Null.And.Not.Empty);Assert.That(output,Is.Not.Null.And.Not.Empty);
            Assert.That(Path.IsPathRooted(output),Is.True);
            Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var data=JObject.Parse(File.ReadAllText(before));
            var examples=((JArray)data["rows"]).OfType<JObject>().GroupBy(r=>
                ((float)r["states"]["selected"]["root"]["size"][0],(float)r["states"]["selected"]["root"]["size"][1],(float)r["canvasScale"]))
                .Select(g=>g.First()).ToArray();
            Assert.That(examples.Length,Is.EqualTo(8));
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/BagFilterTab.prefab");
            var rows=new JArray();
            foreach(var reference in examples)
            {
                float width=(float)reference["states"]["selected"]["root"]["size"][0];
                float height=(float)reference["states"]["selected"]["root"]["size"][1];
                float scale=(float)reference["canvasScale"];
                var owner=new GameObject("BagCycleCanvas",typeof(RectTransform),typeof(Canvas));
                owner.SetActive(false);owner.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;
                var surface=(RectTransform)owner.transform;surface.sizeDelta=new Vector2(width,height);surface.localScale=new Vector3(scale,scale,1);
                try
                {
                    var instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab,surface);
                    var map=instance.GetComponent<BindingMap>();var root=(RectTransform)instance.transform;
                    var selected=map.Require<Image>("selected").gameObject;
                    // A fresh, never-selected instance must lay out its visible icon first.
                    selected.SetActive(false);owner.SetActive(true);
                    for(int step=0;step<9;step++)
                    {
                        bool active=(step&1)==1;selected.SetActive(active);
                        Canvas.ForceUpdateCanvases(); // normal Canvas layout phase only
                        var controls=new JObject();
                        foreach(string key in active?new[]{"icon","selected","selectedIcon"}:new[]{"icon"})
                        {
                            var rect=map.Require<Image>(key).rectTransform;var corners=new Vector3[4];rect.GetWorldCorners(corners);
                            var actual=new JArray(corners.Select(p=>{var q=root.InverseTransformPoint(p);return new JArray(q.x,q.y,q.z);}));
                            var expected=(JArray)reference["states"][active?"selected":"normal"]["controls"][key]["rect"]["relativeCorners"];
                            for(int corner=0;corner<4;corner++)for(int axis=0;axis<3;axis++)
                                Assert.That(Mathf.Abs(actual[corner][axis].Value<float>()-expected[corner][axis].Value<float>()),
                                    Is.LessThanOrEqualTo(.003f),width+"x"+height+" step "+step+" "+key);
                            controls[key]=actual;
                        }
                        Assert.That(root.rect.width,Is.EqualTo(width));Assert.That(root.rect.height,Is.EqualTo(height));
                        rows.Add(new JObject{["width"]=width,["height"]=height,["scale"]=scale,["step"]=step,["selected"]=active,["visibleControls"]=controls});
                    }
                }
                finally{Object.DestroyImmediate(owner);}
            }
            Assert.That(rows.Count,Is.EqualTo(72));Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output,"Cycles.json"),new JObject{["status"]="Passed72NativeCanvasTransitions",
                ["scope"]="Eight real root-size/scale profiles from the untouched Before140; fresh normal first, four complete selection cycles, visible controls only. Canvas.ForceUpdateCanvases without ForceRebuildLayoutImmediate, no selection prewarm, renderer, input or sound.",["rows"]=rows}.ToString());
        }
    }
}
#endif
