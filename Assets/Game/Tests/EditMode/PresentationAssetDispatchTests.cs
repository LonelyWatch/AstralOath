using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class PresentationAssetDispatchTests
    {
        const string Assembly = "AstralOath.Client.BattleScene";
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const string Motion = "spani/fixture.scsp";
        const string Direct = "effect/fixture.scsp";
        const string Container = "effect/fixture.cfx";

        GameObject world;
        IDisposable runtime;
        TextAsset rig, skeleton, container, particle;
        Type presentation, actorType;

        [SetUp]
        public void Open()
        {
            Type RuntimeType(string name) => Type.GetType(Assembly + "." + name + ", " + Assembly, true);
            presentation = RuntimeType("BattleSkillPresentation");
            actorType = RuntimeType("BattlePreviewActor");
            var assetType = RuntimeType("BattleSkillPresentationAsset");
            var assets = Array.CreateInstance(assetType, 4);
            var bones = new JArray(new JObject { ["name"] = "root" }, new JObject { ["name"] = "bone", ["parent"] = "root" });
            var tracks = new JObject { ["bone"] = Move() };
            rig = new TextAsset(new JObject { ["bones"] = bones,
                ["animations"] = new JObject { ["animation"] = new JObject { ["bones"] = tracks } } }.ToString());
            skeleton = new TextAsset(rig.text);
            container = new TextAsset(new JObject { ["primitive"] = new JArray(
                new JObject { ["format"] = "spine", ["source"] = "fixture" }) }.ToString());
            void Add(int index, string source, TextAsset document)
            {
                var asset = Activator.CreateInstance(assetType);
                assetType.GetField("source").SetValue(asset, source);
                assetType.GetField("document").SetValue(asset, document);
                assets.SetValue(asset, index);
            }
            Add(0, Motion, rig);
            Add(1, Direct, skeleton);
            Add(2, Container, container);
            particle = new TextAsset(new JObject { ["emitters"] = new JArray(
                new JObject { ["burningType"] = 1, ["particleLifespan"] = .25f }) }.ToString());
            Add(3, "effect/fixture.particle", particle);
            world = new GameObject("Asset dispatch test");
            runtime = (IDisposable)Activator.CreateInstance(presentation,
                world.transform, Array.Empty<TextAsset>(), assets, null, null, null);
        }

        static JObject Move() => new JObject { ["translate"] = new JArray(new JObject { ["time"] = 1, ["x"] = 2 }) };

        [TestCase(null, false, "bone")]
        [TestCase("", false, "bone")]
        [TestCase("  ", false, "bone")]
        [TestCase("root", false, "root")]
        [TestCase(null, true, null)]
        [TestCase("", true, null)]
        public void OptionalBonePreservesUnambiguousInference(string selection, bool movingRoot, string expected)
        {
            var node = new JObject();
            if (selection != null) node["bone"] = selection;
            if (movingRoot)
            {
                var doc = (JObject)presentation.GetMethod("Document", Instance).Invoke(runtime, new object[] { Motion });
                doc["animations"]["animation"]["bones"]["root"] = Move();
            }
            var actual = presentation.GetMethod("NodeAnimationBone", Instance).Invoke(runtime, new object[] { node, Motion });
            Assert.That(actual, Is.EqualTo(expected));
        }

        [TestCase("fixture.scsp", true, 1f)]
        [TestCase("effect/fixture.scsp", false, 1f)]
        [TestCase("fixture", true, 1f)]
        [TestCase("fixture.cfx", true, 1f)]
        [TestCase("fixture.particle", true, .25f)]
        [TestCase("fixture.particle", false, 0f)]
        public void EffectDurationUsesTheReferencedFormat(string source, bool afterglow, float expected)
        {
            var duration = (float)presentation.GetMethod("EffectDuration", Instance).Invoke(runtime, new object[] { source, afterglow });
            Assert.That(duration, Is.EqualTo(expected).Within(.0001f));
        }

        [TestCase("fixture", true)]
        [TestCase("fixture.particle", true)]
        [TestCase("fixture.scsp", true)]
        [TestCase("fixture.cfx", true)]
        [TestCase("missing.scsp", false)]
        public void HitQueuesTheReferencedAssetType(string source, bool exists)
        {
            var caster = world.AddComponent(actorType);
            presentation.GetField("caster", Instance).SetValue(runtime, caster);
            var targets = Array.CreateInstance(actorType, 1);
            targets.SetValue(caster, 0);
            var cfx = presentation.GetMethod("Cfx", Instance);
            object[] args = cfx.GetParameters().Select(p => p.DefaultValue).ToArray();
            args[0] = source;
            args[1] = caster;
            args[2] = targets;
            args[3] = 6;
            args[4] = 1f;
            args[5] = Vector2.zero;
            args[6] = true;
            // Reflection has no boxed value for a default struct argument.
            args[7] = Vector2.zero;
            cfx.Invoke(runtime, args);
            var scheduled = (ICollection)presentation.GetField("pending", Instance).GetValue(runtime);
            var diagnostics = (IEnumerable<string>)presentation.GetProperty("EditorDiagnostics", Instance).GetValue(runtime);
            Assert.That(scheduled.Count, Is.EqualTo(exists ? 1 : 0), string.Join("\n", diagnostics));
            if (exists) Assert.That(diagnostics.Any(d => d.Contains("Missing skill presentation asset")), Is.False);
            else Assert.That(diagnostics, Does.Contain("Missing skill presentation asset effect/" + source));
        }

        [TearDown]
        public void Close()
        {
            runtime?.Dispose();
            if (world) Object.DestroyImmediate(world);
            if (rig) Object.DestroyImmediate(rig);
            if (skeleton) Object.DestroyImmediate(skeleton);
            if (container) Object.DestroyImmediate(container);
            if (particle) Object.DestroyImmediate(particle);
        }
    }
}
