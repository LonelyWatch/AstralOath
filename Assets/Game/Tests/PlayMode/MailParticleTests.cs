#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Mail;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class MailParticleTests
    {
        const string Source = "Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab";
        const string Runtime = "Assets/Game/Modules/Mail/Scripts/MailRewardEffects.cs";
        const string Generator = "Assets/Game/Editor/ArenaUiBuilder.Mail.cs";
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static Type Effects => typeof(MailWindow).Assembly.GetType("AstralOath.Client.Mail.MailRewardEffects", true);

        [Test]
        public void ActualParticlesKeepTheirVisibleQuadsAcrossViewportResizeAndReplay()
        {
            string folder = Environment.GetEnvironmentVariable("ASTRAL_MAIL_PARTICLE_QA");
            Assert.That(string.IsNullOrWhiteSpace(folder), Is.False, "Use the explicit D-drive JSON probe folder.");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            Assert.That(prefab, Is.Not.Null);
            var sourcePool = prefab.GetComponent<BindingMap>().Require<RectTransform>("effectParticles");
            var original = sourcePool.GetComponentsInChildren<Image>(true);
            Assert.That(original.Length, Is.EqualTo(210));
            bool centered = original.All(image => image.rectTransform.anchorMin == Vector2.one * .5f && image.rectTransform.anchorMax == Vector2.one * .5f);
            if (!centered)
            {
                Assert.That(original.All(image => image.rectTransform.anchorMin == new Vector2(.5f,.767f) && image.rectTransform.anchorMax == new Vector2(.5f,.767f)), Is.True);
                Assert.That(Hash(Runtime), Is.EqualTo("298ee42f4d4685dc03b0e4eda33f2f91e7e4afd10166baf227b4b4491add9b8d"));
                Assert.That(Hash(Generator), Is.EqualTo("d94248a8af1cd2b002ebb15e219230cbb6cbc1ab710c062af95235e764fd0e96"));
            }
            var ids = original.ToDictionary(image => image.name, image => Id(image.rectTransform));
            Assert.That(ids.Values.Distinct().Count(), Is.EqualTo(210));
            var proof = new JObject {
                ["phase"] = centered ? "After" : "Before", ["sourceSha256"] = Hash(Source),
                ["runtimeSha256"] = Hash(Runtime), ["generatorSha256"] = Hash(Generator),
                ["emitterDataSha256"] = Hash("Assets/Game/Modules/Mail/Scripts/MailEffectParticleData.Generated.cs"),
                ["metaSha256"] = Hash(Source+".meta"), ["prefabGuid"] = AssetDatabase.AssetPathToGUID(Source),
                ["sourceDocumentsExceptParticleAnchors"] = DocumentHashes(ids.Values),
                ["method"] = "Actual MailWindow pool and MailRewardEffects seed1122. Each of210 particles is sampled at its own emitter delay+half-life by calling the existing Update in one synchronous run. Resize resolves layout before the next FX tick. No camera render, PNG, sound or business binder.",
                ["savedParticles"] = new JArray(original.Select(image => new JObject {
                    ["name"]=image.name,["rectId"]=ids[image.name],["imageId"]=Id(image),
                    ["anchorMin"]=V(image.rectTransform.anchorMin),["anchorMax"]=V(image.rectTransform.anchorMax),["pivot"]=V(image.rectTransform.pivot) })),
                ["stages"] = new JArray()
            };
            var sizes = new[] { new Vector2Int(1920,1080), new Vector2Int(2464,1200), new Vector2Int(3440,1440), new Vector2Int(1280,1024) };
            for (int index = 0; index < 5; index++)
            {
                var size = sizes[index < 4 ? index : 0];
                using var scope = new AnchorRenderScope(size);
                var safe = (RectTransform)new GameObject("MailProbeSafe", typeof(RectTransform)).transform;
                safe.SetParent(scope.Root.transform, false);
                SetSafe(safe, size, index == 4 ? new Rect(32,96,size.x-96,size.y-120) : new Rect(0,0,size.x,size.y));
                var root = Object.Instantiate(prefab, safe, false);
                try
                {
                    var map = root.GetComponent<BindingMap>();
                    map.Require<GameObject>("reward").SetActive(true);
                    var pool = map.Require<RectTransform>("effectParticles");
                    var effect = Activator.CreateInstance(Effects, Flags, null, new object[] {map}, null);
                    Effects.GetMethod("Play", Flags).Invoke(effect, null);
                    Canvas.ForceUpdateCanvases();
                    Sample(proof, scope, pool, effect, ids, index == 4 ? "SafeAreaInset" : "FullSafe");
                    if (index != 0) continue;
                    SetSafe(safe, size, new Rect(96,108,1728,864));
                    Canvas.ForceUpdateCanvases();
                    Sample(proof, scope, pool, effect, ids, "ResizeThenTick");
                    Effects.GetMethod("Stop", Flags).Invoke(effect, null);
                    Assert.That(pool.gameObject.activeSelf, Is.False);
                    Effects.GetMethod("Play", Flags).Invoke(effect, null);
                    Sample(proof, scope, pool, effect, ids, "ReplayAfterResize");
                    Effects.GetMethod("Stop", Flags).Invoke(effect, null);
                }
                finally { Object.DestroyImmediate(root); }
            }
            Directory.CreateDirectory(folder);
            string before = Path.Combine(folder,"Before.json");
            string output = Path.Combine(folder, centered ? "After.json" : File.Exists(before) ? "BeforeRepeat.json" : "Before.json");
            File.WriteAllText(output, proof.ToString(Newtonsoft.Json.Formatting.None));
            if (centered)
            {
                Assert.That(File.Exists(before), Is.True, "Keep the actual old-source Before before changing the pool.");
                Compare(JObject.Parse(File.ReadAllText(before)), proof, original);
            }
            Assert.That(centered, Is.True, "The complete210-particle Before JSON has been written; migrate only particle anchors and the existing FX position writer.");
        }

        static void Sample(JObject proof, AnchorRenderScope scope, RectTransform pool, object effect, Dictionary<string,string> ids, string state)
        {
            var entries = (Array)Effects.GetField("entries", Flags).GetValue(effect);
            Assert.That(entries.Length, Is.EqualTo(210));
            var rows = new JArray();
            foreach (object entry in entries)
            {
                Type type = entry.GetType();
                var image = (Image)type.GetField("image",Flags).GetValue(entry);
                float delay = (float)type.GetField("delay",Flags).GetValue(entry);
                float life = (float)type.GetField("life",Flags).GetValue(entry);
                float target = delay + life * .5f;
                Effects.GetField("started",Flags).SetValue(effect, Time.unscaledTime-target);
                Effects.GetMethod("Update",Flags).Invoke(effect,null);
                Assert.That(image.enabled && image.gameObject.activeInHierarchy, Is.True, image.name+" is sampled while alive, never as an invisible zero-sized placeholder.");
                var rect = image.rectTransform;
                rows.Add(new JObject {
                    ["rectId"]=ids[image.name],["name"]=image.name,["sampleElapsed"]=target,
                    ["parentLocalPivot"]=V((Vector2)pool.InverseTransformPoint(rect.position)),
                    ["anchoredPosition"]=V(rect.anchoredPosition),
                    ["corners"]=new JArray(scope.Corners(rect).Select(point=>(JToken)V(point)))
                });
            }
            ((JArray)proof["stages"]).Add(new JObject {
                ["width"]=scope.Resolution.x,["height"]=scope.Resolution.y,["state"]=state,
                ["actualParentSize"]=V(pool.rect.size),["rows"]=rows
            });
        }

        static void SetSafe(RectTransform rect, Vector2Int size, Rect safe)
        {
            rect.anchorMin = new Vector2(safe.xMin/size.x,safe.yMin/size.y);
            rect.anchorMax = new Vector2(safe.xMax/size.x,safe.yMax/size.y);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        // before、after 为迁移前后完整采样，original 是预制中的粒子图像。返回 void，逐个核对全部粒子组件和运行时顶点。
        static void Compare(JObject before, JObject after, Image[] original)
        {
            // 附件已改为嵌套预制。只对粒子自身的所有节点和组件要求序列化内容不变，邮件行另有布局用例。
            foreach(var particle in original)
            {
                foreach(var part in particle.GetComponents<Component>().Cast<Object>().Append(particle.gameObject))
                {
                    string id=Id(part);
                    string hash=(string)before["sourceDocumentsExceptParticleAnchors"][id];
                    Assert.That(hash,Is.Not.Null,id);
                    Assert.That((string)after["sourceDocumentsExceptParticleAnchors"][id],Is.EqualTo(hash),id);
                }
            }
            Assert.That((string)after["metaSha256"], Is.EqualTo((string)before["metaSha256"]));
            Assert.That((string)after["prefabGuid"], Is.EqualTo((string)before["prefabGuid"]));
            Assert.That((string)after["emitterDataSha256"], Is.EqualTo((string)before["emitterDataSha256"]));
            var a=(JArray)after["stages"];var b=(JArray)before["stages"];
            Assert.That(a.Count, Is.EqualTo(7));Assert.That(a.Count, Is.EqualTo(b.Count));
            double maximum = 0;
            for (int stage = 0; stage < a.Count; stage++)
            {
                foreach (string key in new[] {"width","height","state"})
                    Assert.That(JToken.DeepEquals(a[stage][key],b[stage][key]), Is.True,key);
                var currentParent=(JArray)a[stage]["actualParentSize"];var priorParent=(JArray)b[stage]["actualParentSize"];
                Assert.That(currentParent.Count, Is.EqualTo(2));Assert.That(priorParent.Count, Is.EqualTo(2));
                for (int axis=0;axis<2;axis++)
                    Assert.That(currentParent[axis].Value<float>()==priorParent[axis].Value<float>(), Is.True,"actualParentSize axis "+axis);
                var current=(JArray)a[stage]["rows"];var prior=(JArray)b[stage]["rows"];
                Assert.That(current.Count, Is.EqualTo(210));Assert.That(prior.Count, Is.EqualTo(210));
                for (int index=0;index<210;index++)
                {
                    Assert.That((string)current[index]["rectId"], Is.EqualTo((string)prior[index]["rectId"]));
                    Assert.That((float)current[index]["sampleElapsed"], Is.EqualTo((float)prior[index]["sampleElapsed"]));
                    foreach (string field in new[] {"parentLocalPivot","corners"})
                    {
                        var x=((JContainer)current[index][field]).DescendantsAndSelf().OfType<JValue>().Select(value=>Convert.ToDouble(value.Value)).ToArray();
                        var y=((JContainer)prior[index][field]).DescendantsAndSelf().OfType<JValue>().Select(value=>Convert.ToDouble(value.Value)).ToArray();
                        Assert.That(x.Length, Is.EqualTo(y.Length));
                        for (int axis=0;axis<x.Length;axis++) maximum=Math.Max(maximum,Math.Abs(x[axis]-y[axis]));
                    }
                }
            }
            Assert.That(maximum, Is.LessThanOrEqualTo(.01), "Visible210-particle quads and positions, including actual safe height and live resize.");
            TestContext.WriteLine("Maximum particle corner/position axis difference: "+maximum.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
        }

        static JObject DocumentHashes(IEnumerable<string> particleIds)
        {
            var ids = new HashSet<string>(particleIds);var result=new JObject();
            foreach (Match doc in Regex.Matches(File.ReadAllText(Source),@"(?ms)^--- !u!(\d+) &(-?\d+)\r?\n.*?(?=^--- |\z)").Cast<Match>().OrderBy(match=>match.Groups[2].Value,StringComparer.Ordinal))
            {
                string text=doc.Value;
                if (doc.Groups[1].Value=="224"&&ids.Contains(doc.Groups[2].Value))
                    text=Regex.Replace(text,@"(?m)^  m_Anchor(?:Min|Max):[^\r\n]*\r?\n",string.Empty);
                text=string.Join("\n",text.Replace("\r\n","\n").Split('\n').Select(line=>line.TrimEnd()));
                result[doc.Groups[2].Value]=Hash(System.Text.Encoding.UTF8.GetBytes(text));
            }
            return result;
        }

        static string Id(Object target)
        {
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target,out string _,out long id), Is.True);
            return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        static JArray V(Vector2 value)=>new JArray(value.x,value.y);
        static string Hash(string path)=>Hash(File.ReadAllBytes(path));
        static string Hash(byte[] bytes)
        {using var hash=SHA256.Create();return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
#endif
