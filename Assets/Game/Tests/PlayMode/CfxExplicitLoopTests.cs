#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
namespace AstralOath.Client.Tests
{
    // DERIVED contract: real original male2 fighting(.8s), one explicit TTL field=1600ms.
    // This is not presented as an unchanged original61 or positive-duration authored-TTL source example.
    public sealed class CfxExplicitLoopTests
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static object Call(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Members).Invoke(owner, args);
        static object Field(object owner, string name) => owner.GetType().GetField(name, Members).GetValue(owner);
        [UnityTest] public IEnumerator BattleFiniteOwnTtlLoopsTheActualShorterClip() => Run(false);
        [UnityTest] public IEnumerator LabFiniteOwnTtlLoopsTheActualShorterClip() => Run(true);
        [UnityTest] public IEnumerator ClipLoopCannotResetTheExistingPrimitiveColorStageClock()
        {
            var fixture = new CfxTintContractTests(); fixture.Setup();
            string root = Environment.GetEnvironmentVariable("ASTRAL_CFX_LOOP_DIR");
            if (string.IsNullOrEmpty(root)) root = Path.GetFullPath(".artifacts/TestCaptures/CfxExplicitLoopTests");
            foreach (bool lab in new[] { false, true })
            {
                string folder = Path.Combine(root, lab ? "Lab" : "Battle", "ColorStageClock"); Directory.CreateDirectory(folder); fixture.GetType().GetField("output", Members).SetValue(fixture, folder);
                var original = (JObject)Call(fixture, "Original"); var part = (JObject)original["primitive"][6].DeepClone();
                part["lifeTime"] = "2500"; part.Remove("color");
                var control = (JObject)original.DeepClone(); control["primitive"] = new JArray(original["primitive"][0].DeepClone(), part.DeepClone());
                part["actions"] = new JArray(new JObject { ["action"] = "Color", ["delay"] = "1200", ["interval"] = "0", ["from"] = "128,83,0", ["to"] = "128,83,0" });
                var colored = (JObject)original.DeepClone(); colored["primitive"] = new JArray(original["primitive"][0].DeepClone(), part.DeepClone());
                var evidence = new JArray();
                foreach (float at in new[] { 1.9f, 2.4f })
                {
                    var plain = (Color32[])Call(fixture, "Render", lab, control, at, "Plain" + at);
                    var actual = (Color32[])Call(fixture, "Render", lab, colored, at, "Tinted" + at);
                    int changed = 0; for (int i = 0; i < actual.Length; i++) if (Mathf.Abs(actual[i].r - plain[i].r) > 3 || Mathf.Abs(actual[i].g - plain[i].g) > 3 || Mathf.Abs(actual[i].b - plain[i].b) > 3) changed++;
                    evidence.Add(new JObject { ["globalSeconds"] = at, ["localSecondsSinceBirth"] = at - .665f, ["colorActionDelaySeconds"] = 1.2, ["clipLoopSeconds"] = .8, ["changedActualPixels"] = changed });
                }
                File.WriteAllText(Path.Combine(folder, "Receipt.json"), evidence.ToString());
                foreach (var frame in evidence.OfType<JObject>()) Assert.That((int)frame["changedActualPixels"], Is.GreaterThan(250), "An already-fired Color action must not be lost when the animation loops; the primitive owns a separate stage clock.");
            }
            yield return null;
        }
        IEnumerator Run(bool lab)
        {
            var fixture = new CfxTintContractTests(); fixture.Setup(); var all = new JArray();
            string root = Environment.GetEnvironmentVariable("ASTRAL_CFX_LOOP_DIR");
            if (string.IsNullOrEmpty(root)) root = Path.GetFullPath(".artifacts/TestCaptures/CfxExplicitLoopTests");
            Assert.That(Path.IsPathRooted(root), Is.True);
            foreach (bool parent in new[] { false, true })
            {
                string folder = Path.Combine(root, lab ? "Lab" : "Battle", parent ? "ExplicitTtlWithParent" : "ExplicitOwnOnly"); Directory.CreateDirectory(folder);
                fixture.GetType().GetField("output", Members).SetValue(fixture, folder);
                var original = (JObject)Call(fixture, "Original"); var child = (JObject)original["primitive"][6].DeepClone();
                Assert.That((string)child["source"], Is.EqualTo("magicbook_fire_c_male2")); Assert.That((string)child["ani"], Is.EqualTo("fighting"));
                Assert.That((int)child["loop"], Is.EqualTo(1)); Assert.That((string)child["delay"], Is.EqualTo("665"));
                child["lifeTime"] = "1600"; if (!parent) child.Remove("attach");
                var document = (JObject)original.DeepClone(); document["primitive"] = parent ? new JArray(original["primitive"][0].DeepClone(), child) : new JArray(child);
                var harnessType = typeof(CfxTintContractTests).GetNestedType("Harness", BindingFlags.NonPublic);
                using var h = (IDisposable)Activator.CreateInstance(harnessType, Members, null, new object[] { fixture, lab, document }, System.Globalization.CultureInfo.InvariantCulture);
                object stage = Field(h, "stage");
                MeshRenderer[] Bodies()
                {
                    if (lab)
                    {
                        var borrowed = (ISkeletonPlayer)Field(h, "caster");
                        return ((Dictionary<ISkeletonPlayer, float>)Field(stage, "active")).Keys.Where(player => player != borrowed && player.Root && player.Root.activeInHierarchy)
                            .Select(player => player.Root.GetComponent<MeshRenderer>()).Where(renderer => renderer.enabled && !renderer.forceRenderingOff && renderer.GetComponent<MeshFilter>().sharedMesh.vertexCount > 0).ToArray();
                    }
                    return ((GameObject)Field(h, "world")).GetComponentsInChildren<MeshRenderer>(false).Where(renderer => renderer.name == NodeLabel.Format("magicbook_fire_c_male2") && renderer.enabled && !renderer.forceRenderingOff).ToArray();
                }
                Call(h, "Start"); Call(h, "Tick", .95f); Assert.That(Bodies(), Has.Length.EqualTo(1));
                Call(h, "Capture", Bodies()[0], "BornAndVisible0950");
                Call(h, "Tick", .55f); Assert.That(Bodies(), Has.Length.EqualTo(1)); var first = (Color32[])Call(h, "Capture", Bodies()[0], "AfterFirstClip1500");
                Call(h, "Tick", .5f); Assert.That(Bodies(), Has.Length.EqualTo(1)); var second = (Color32[])Call(h, "Capture", Bodies()[0], "StillLooping2000");
                int changed = 0; for (int i = 0; i < first.Length; i++) if (Mathf.Abs(first[i].r - second[i].r) > 3 || Mathf.Abs(first[i].g - second[i].g) > 3 || Mathf.Abs(first[i].b - second[i].b) > 3) changed++;
                Call(h, "Tick", .3f); int afterOwnTtl = Bodies().Length;
                var row = new JObject { ["derivedContract"] = true, ["hasParent"] = parent, ["rawChildWithOnlyDeclaredFixtureChanges"] = child, ["actualOriginalClipSeconds"] = .8,
                    ["childSourceStartSeconds"] = .665, ["ownExpiresAtSeconds"] = 2.265, ["parentExpiresAtSeconds"] = parent ? (JToken)2.498 : JValue.CreateNull(),
                    ["samplesAtGlobal1500and2000_haveLocalSeconds"] = new JArray(.835, 1.335), ["expectedLoopPhasesApprox"] = new JArray(.035, .535),
                    ["changedActualBodyPixelsAfterClipEnd"] = changed, ["bodyCountAfterOwnTtlAt2300"] = afterOwnTtl };
                all.Add(row); File.WriteAllText(Path.Combine(folder, "Receipt.json"), row.ToString());
                yield return null;
            }
            File.WriteAllText(Path.Combine(root, lab ? "LabExplicitContracts.json" : "BattleExplicitContracts.json"), all.ToString());
            foreach (var row in all.OfType<JObject>())
            {
                Assert.That((int)row["changedActualBodyPixelsAfterClipEnd"], Is.GreaterThan(250), "A finite own TTL controls cutoff, not permission to freeze after the first.8s clip; source loop1 must continue actual poses until1.6s TTL.");
                Assert.That((int)row["bodyCountAfterOwnTtlAt2300"], Is.Zero, "Child own TTL must stop earlier than its longer-lived parent; neither inherited deadline nor loop may extend it.");
            }
            yield return null;
        }
    }
}
#endif
