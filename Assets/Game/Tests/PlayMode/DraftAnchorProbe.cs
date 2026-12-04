#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DraftAnchorProbe
    {
        const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;

        [Test]
        public void CompleteDraftLayoutProvesFrozenParentsAtFourRatios()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_DRAFT_ANCHOR_QA");
            Assert.That(string.IsNullOrWhiteSpace(folder),Is.False);
            string phase=Environment.GetEnvironmentVariable("ASTRAL_DRAFT_ANCHOR_PHASE")??"Before";
            Assert.That(phase=="Before"||phase=="After",Is.True);
            var contract=JObject.Parse(File.ReadAllText(Path.Combine(folder,"Contract.json")));
            string source=(string)contract["source"];
            if(phase=="Before")Assert.That(Hash(source),Is.EqualTo((string)contract["sourceSha256"]));
            Assert.That(Hash(source+".meta"),Is.EqualTo((string)contract["metaSha256"]));
            foreach(var pin in contract["readOnlySourcePins"])
                Assert.That(Hash((string)pin["path"]),Is.EqualTo((string)pin["sha256"]),(string)pin["path"]);
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(source);
            Assert.That(prefab,Is.Not.Null);
            var targets=(JArray)contract["targets"];
            Assert.That(targets.Count,Is.EqualTo(262));
            foreach(var target in targets)
            {
                var rect=(RectTransform)prefab.transform.Find((string)target["path"]);
                Assert.That(rect,Is.Not.Null,(string)target["path"]);
                Assert.That(Id(rect),Is.EqualTo((string)target["id"]));
                Assert.That(rect.parent,Is.SameAs(prefab.transform.Find((string)target["parentPath"])));
            }
            foreach(var reference in contract["runtimeBindingsResolvedToActualRects"])
            {
                string[] keys=((string)reference["binding"]).Split('.');
                var map=prefab.GetComponent<BindingMap>();
                if(keys.Length==2)map=map.Require<BindingMap>(keys[0]);
                Object bound=map.Require<Object>(keys[keys.Length-1]);
                var rect=(bound is GameObject go?go.transform:((Component)bound).transform) as RectTransform;
                string relative=((string)reference["path"]).Substring(prefab.name.Length+1);
                Assert.That(rect,Is.SameAs(prefab.transform.Find(relative)),"Runtime variable must resolve to the frozen actual Rect: "+reference["binding"]);
                if(((string)reference["nodeKey"]).StartsWith("local:",StringComparison.Ordinal))
                    Assert.That(Id(rect),Is.EqualTo((string)reference["rectSourceId"]));
            }

            var proof=new JObject {
                ["phase"]=phase,["sourceSha256"]=Hash(source),["metaSha256"]=Hash(source+".meta"),
                ["contractSha256"]=Hash(Path.Combine(folder,"Contract.json")),["targetCount"]=targets.Count,
                ["method"]="Complete actual ArenaDraft prefab under a Canvas matching production height scaling; real ArenaDraft.Attach/Validate and FitLayout, then full Canvas/layout rebuild. Saved prefab state only; no Binder/gameplay/FX execution or images.",
                ["sourceDocumentsExceptTargetLayout"]=Documents(source,targets),["frames"]=new JArray()
            };
            foreach(var size in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1024)})
            {
                using var scope=new AnchorRenderScope(size);
                var root=Object.Instantiate(prefab,scope.Root.transform,false);
                try
                {
                    var view=new ArenaDraft();
                    typeof(UIBaseView).GetMethod("Attach",Flags).Invoke(view,new object[]{root});
                    var layout=root.GetComponent<BindingMap>().Require<RectTransform>("layout");
                    Canvas.ForceUpdateCanvases();
                    typeof(ArenaDraft).GetMethod("FitLayout",Flags).Invoke(view,null);
                    LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform);
                    Canvas.ForceUpdateCanvases();
                    var rows=new JArray();
                    foreach(var target in targets)
                    {
                        var rect=(RectTransform)root.transform.Find((string)target["path"]);
                        var parent=(RectTransform)rect.parent;
                        rows.Add(new JObject {
                            ["id"]=target["id"],["path"]=target["path"],["parentPath"]=target["parentPath"],
                            ["parentSize"]=V(parent.rect.size),["rectSize"]=V(rect.rect.size),
                            ["nativePosition"]=V((Vector2)layout.InverseTransformPoint(rect.position)),
                            ["corners"]=new JArray(scope.Corners(rect).Select(point=>(JToken)V(point))),
                            ["activeSelf"]=rect.gameObject.activeSelf,["activeInHierarchy"]=rect.gameObject.activeInHierarchy
                        });
                    }
                    ((JArray)proof["frames"]).Add(new JObject {
                        ["width"]=size.x,["height"]=size.y,["nativeSize"]=V(layout.rect.size),
                        ["nativeScale"]=new JArray(layout.localScale.x,layout.localScale.y),["rows"]=rows
                    });
                }
                finally{Object.DestroyImmediate(root);}
            }
            Directory.CreateDirectory(folder);
            string baseline=Path.Combine(folder,"Before.json");
            string output=Path.Combine(folder,phase=="After"?"After.json":File.Exists(baseline)?"BeforeRepeat.json":"Before.json");
            File.WriteAllText(output,proof.ToString(Newtonsoft.Json.Formatting.None));
            ProveParents(proof);
            if(phase=="After")
            {
                Assert.That(File.Exists(baseline),Is.True);
                Compare(JObject.Parse(File.ReadAllText(baseline)),proof);
            }
        }

        static void ProveParents(JObject proof)
        {
            var frames=(JArray)proof["frames"];
            Assert.That(frames.Count,Is.EqualTo(4));
            foreach(var frame in frames)
            {
                Assert.That(frame["nativeSize"][0].Value<float>()==1920f&&frame["nativeSize"][1].Value<float>()==1080f,Is.True);
                var rows=(JArray)frame["rows"];var first=(JArray)frames[0]["rows"];
                Assert.That(rows.Count,Is.EqualTo(262));
                for(int index=0;index<rows.Count;index++)
                {
                    Assert.That((string)rows[index]["id"],Is.EqualTo((string)first[index]["id"]));
                    for(int axis=0;axis<2;axis++)
                    {
                        float actual=rows[index]["parentSize"][axis].Value<float>();
                        Assert.That(actual,Is.GreaterThan(0),"Unresolved/zero parent: "+rows[index]["path"]);
                        Assert.That(actual==first[index]["parentSize"][axis].Value<float>(),Is.True,"Parent must be proven constant across four actual layouts: "+rows[index]["path"]);
                    }
                }
            }
        }

        static void Compare(JObject before,JObject after)
        {
            Assert.That(JToken.DeepEquals(before["sourceDocumentsExceptTargetLayout"],after["sourceDocumentsExceptTargetLayout"]),Is.True,"Only four layout fields of the frozen262 local Rect IDs may change; dynamic/shared nodes and pivots remain exact.");
            double maximum=0;
            var a=(JArray)after["frames"];var b=(JArray)before["frames"];
            Assert.That(a.Count,Is.EqualTo(b.Count));
            for(int frame=0;frame<a.Count;frame++)
            {
                Assert.That((int)a[frame]["width"],Is.EqualTo((int)b[frame]["width"]));
                Assert.That((int)a[frame]["height"],Is.EqualTo((int)b[frame]["height"]));
                var current=(JArray)a[frame]["rows"];var prior=(JArray)b[frame]["rows"];
                Assert.That(current.Count,Is.EqualTo(prior.Count));
                for(int index=0;index<current.Count;index++)
                {
                    Assert.That((string)current[index]["id"],Is.EqualTo((string)prior[index]["id"]));
                    Assert.That((bool)current[index]["activeSelf"],Is.EqualTo((bool)prior[index]["activeSelf"]));
                    foreach(string field in new[]{"parentSize","rectSize","nativePosition","corners"})
                    {
                        var x=((JContainer)current[index][field]).DescendantsAndSelf().OfType<JValue>().Select(value=>Convert.ToDouble(value.Value)).ToArray();
                        var y=((JContainer)prior[index][field]).DescendantsAndSelf().OfType<JValue>().Select(value=>Convert.ToDouble(value.Value)).ToArray();
                        Assert.That(x.Length,Is.EqualTo(y.Length));
                        for(int axis=0;axis<x.Length;axis++)maximum=Math.Max(maximum,Math.Abs(x[axis]-y[axis]));
                    }
                }
            }
            Assert.That(maximum,Is.LessThanOrEqualTo(.003),"Four-ratio static Draft geometry.");
            TestContext.WriteLine("Draft maximum corner/position/size axis difference: "+maximum.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
        }

        static JObject Documents(string path,JArray targets)
        {
            var ids=targets.Select(target=>(string)target["id"]).ToHashSet();var result=new JObject();
            foreach(Match doc in Regex.Matches(File.ReadAllText(path),@"(?ms)^--- !u!(\d+) &(-?\d+)\r?\n.*?(?=^--- |\z)").Cast<Match>().OrderBy(match=>match.Groups[2].Value,StringComparer.Ordinal))
            {
                string text=doc.Value;
                if(doc.Groups[1].Value=="224"&&ids.Contains(doc.Groups[2].Value))
                    text=Regex.Replace(text,@"(?m)^  m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta):[^\r\n]*\r?\n",string.Empty);
                text=string.Join("\n",text.Replace("\r\n","\n").Split('\n').Select(line=>line.TrimEnd()));
                result[doc.Groups[2].Value]=Hash(System.Text.Encoding.UTF8.GetBytes(text));
            }
            return result;
        }
        static string Id(Object target)
        {
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target,out string _,out long id),Is.True);
            return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        static JArray V(Vector2 value)=>new JArray(value.x,value.y);
        static string Hash(string path)=>Hash(File.ReadAllBytes(path));
        static string Hash(byte[] bytes)
        {using var hash=SHA256.Create();return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
#endif
