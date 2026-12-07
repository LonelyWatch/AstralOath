#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
namespace AstralOath.Client.Tests
{
    // Reuse the frozen real Lab/Battle contract harness, no replacement product API.
    public sealed class CfxTintDelayTests
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Members).Invoke(target, args);
        static object Field(object target, string name) => target.GetType().GetField(name, Members).GetValue(target);
        static JObject Document(CfxTintContractTests fixture, JObject part) => (JObject)Call(fixture, "Document", new object[] { new[] { part } });
        static object Create(CfxTintContractTests fixture, bool lab, JObject document)
        {
            var type = typeof(CfxTintContractTests).GetNestedType("Harness", BindingFlags.NonPublic);
            return Activator.CreateInstance(type, Members, null, new object[] { fixture, lab, document }, System.Globalization.CultureInfo.InvariantCulture);
        }
        [UnityTest] public IEnumerator LabMalformedColorDelayRetainsTheOriginalVisiblePrimitive()
        {
            var fixture = new CfxTintContractTests(); fixture.Setup();
            foreach (string invalid in new[] { "bad", "NaN" })
            {
                var part = (JObject)Call(fixture, "Part", 45); var control = (JObject)part.DeepClone(); control.Remove("actions");
                // Render the valid same-rig/clip/tick reference first, ruling out missing assets or off-camera source.
                var expected = (Color32[])Call(fixture, "Render", true, Document(fixture, control), .2f, "DelayValid" + invalid);
                ((JObject)part["actions"][0])["delay"] = invalid;
                using var owner = (IDisposable)Create(fixture, true, Document(fixture, part));
                Call(owner, "Start"); Call(owner, "Tick", .2f);
                var renderers = (MeshRenderer[])Call(owner, "FxBodies");
                var diagnostics = (string[])owner.GetType().GetProperty("Diagnostics").GetValue(owner);
                string output = (string)Field(fixture, "output");
                File.WriteAllText(Path.Combine(output, "MalformedDelay" + invalid + ".json"), new JObject { ["delay"] = invalid, ["liveVisibleBodyCount"] = renderers.Length, ["diagnostics"] = new JArray(diagnostics), ["validReferencePixels"] = expected.Length }.ToString());
                Assert.That(renderers.Length, Is.EqualTo(1), "Only unsupported Color is ignored; its delay must not make the whole original primitive disappear before the tint parser.");
                var actual = (Color32[])Call(owner, "Capture", renderers[0], "DelayUnsupported" + invalid);
                int difference = 0; for (int i = 0; i < actual.Length; i++) if (Mathf.Abs(actual[i].r - expected[i].r) > 3 || Mathf.Abs(actual[i].g - expected[i].g) > 3 || Mathf.Abs(actual[i].b - expected[i].b) > 3) difference++;
                Assert.That(difference, Is.LessThanOrEqualTo(4));
                Assert.That(diagnostics.Any(d => d.Contains("Unsupported CFX Color action")), Is.True, "Malformed Color delay must reach its dedicated, visible-preserving source diagnostic.");
            }
            yield return null;
        }
        [UnityTest] public IEnumerator BattleStopRetiresTheActualVisualAndPendingClosures()
        {
            var fixture = new CfxTintContractTests(); fixture.Setup(); var part = (JObject)Call(fixture, "Part", 45);
            using var owner = (IDisposable)Create(fixture, false, Document(fixture, part));
            for (int i = 0; i < 20; i++)
            {
                Call(owner, "Start"); Call(owner, "Tick", .2f);
                if (i == 0) Call(owner, "Capture", ((MeshRenderer[])Call(owner, "FxBodies")).Single(), "BattleClosureBeforeStop");
                Call(owner, "Stop"); Call(owner, "Tick", 1f);
                var stage = Field(owner, "stage");
                Assert.That(((ICollection)Field(stage, "active")).Count, Is.Zero, "Tint sampling closure is owned by the actual active visual; none may survive STOP.");
                Assert.That(((ICollection)Field(stage, "pending")).Count, Is.Zero, "No action callback or pending owner may survive STOP.");
                Assert.That((MeshRenderer[])Call(owner, "FxBodies"), Is.Empty);
            }
            Assert.That((int)Call(owner, "CaptureBackground", "BattleClosureAfterStops"), Is.Zero);
            yield return null;
        }
    }
}
#endif
