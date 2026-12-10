using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Tests
{
    public sealed class BattleCfxLifetimeTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const string RuntimeName = "AstralOath.Client.BattleScene.BattleSkillPresentation, AstralOath.Client.BattleScene";
        const string AssetName = "AstralOath.Client.BattleScene.BattleSkillPresentationAsset, AstralOath.Client.BattleScene";
        const string PreviewName = "AstralOath.Client.BattleScene.Editor.SkillTimelinePreviewSession, AstralOath.Client.BattleScene.Editor";

        [Test]
        public void SeasideBellonaAttachedShotCompletesWhenItsFiniteSpineParentsEnd()
        {
            var type = Type.GetType(PreviewName, true);
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("Load", Instance).Invoke(session,
                new object[] { "c5071", "c_bellona_a01_skill_03", null, "preview.slime", false, true, false });
            var cues = (IReadOnlyList<(float At, JObject Node, float Duration, JObject[] Modulators)>)
                type.GetProperty("Cues", Instance).GetValue(session);
            var shot = cues.Single(c => (int?)c.Node["guid"] == 16);
            Assert.That(shot.Duration, Is.EqualTo(1.5f).Within(.001f),
                "Both unique parent Spine clips end at 1.5s. Their bound burst particles cannot delay this shot to 14.7s.");
            foreach (int next in new[] { 17, 21, 24 })
                Assert.That(cues.Single(c => (int?)c.Node["guid"] == next).At,
                    Is.EqualTo(shot.At + 1.5f).Within(.001f), "Preserve the source completion edge for node " + next);
        }

        [Test]
        public void ExpiredBoundParticlesCannotIncreaseThePreparedFullPreviewRange()
        {
            var type = Type.GetType(PreviewName, true);
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("Load", Instance).Invoke(session,
                new object[] { "c5071", "c_bellona_a01_skill_03", null, "preview.slime", false, true, false });
            float planned = (float)type.GetProperty("StageDuration", Instance).GetValue(session);
            var cues = (IReadOnlyList<(float At, JObject Node, float Duration, JObject[] Modulators)>)
                type.GetProperty("Cues", Instance).GetValue(session);
            float shotStart = cues.Single(c => (int?)c.Node["guid"] == 16).At;
            type.GetMethod("SeekStage", Instance).Invoke(session, new object[] { shotStart + 1.6f });
            var runtime = type.GetField("playback", Instance).GetValue(session);
            float actual = (float)runtime.GetType().GetProperty("FullDuration", Instance).GetValue(runtime);
            Assert.That(actual, Is.LessThanOrEqualTo(planned + .001f),
                "Spawning a particle that is already bounded by its finite parent must not restore the discarded independent tail budget.");
        }

        [Test]
        public void UniqueFiniteParentBoundsTheAttachedParticleCompletion()
        {
            using var fixture = new EffectFixture();
            Assert.That(fixture.Duration(), Is.EqualTo(1.5f).Within(.001f));
        }

        [TestCase("missing_parent", 14.7f)]
        [TestCase("duplicate_parent", 14.7f)]
        [TestCase("missing_bone", 14.7f)]
        [TestCase("cyclic_parent", 14.7f)]
        [TestCase("parent_starts_later", 14.7f)]
        [TestCase("same_time_child_first", 14f)]
        [TestCase("unverified_loop", 14.7f)]
        [TestCase("invalid_parent_field", 14.7f)]
        [TestCase("zero_parent_speed", 14.7f)]
        [TestCase("range_parent_delay", 14.7f)]
        [TestCase("range_child_delay", 14.9f)]
        [TestCase("axes_parent_scale", 14.7f)]
        [TestCase("bad_parent_loop", 14.7f)]
        [TestCase("bad_parent_loop_with_explicit", 14.7f)]
        public void UnprovenAttachmentsRetainTheIndependentCompletionUpperBound(string variant, float expected)
        {
            using var fixture = new EffectFixture(variant);
            Assert.That(fixture.Duration(), Is.EqualTo(expected).Within(.001f),
                "Do not infer a finite attachment lifetime for " + variant);
        }

        [Test]
        public void IndependentExplicitLifetimeIsNotReplacedByAnotherPrimitiveEnd()
        {
            using var fixture = new EffectFixture("independent_explicit");
            Assert.That(fixture.Duration(), Is.EqualTo(12.7f).Within(.001f));
        }

        [Test]
        public void IndependentParticleTailStillDefinesItsOwnCompletion()
        {
            using var fixture = new EffectFixture("independent");
            Assert.That(fixture.Duration(), Is.EqualTo(14.7f).Within(.001f));
        }

        [Test]
        public void IndependentlyAuthoredArminCompletionStillSchedulesItsHitAtTenSeconds()
        {
            var type = Type.GetType(PreviewName, true);
            var source = AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1008/Configs/stagept/c_aming_skill_03.graph.json");
            Assert.That(source, Is.Not.Null);
            var graph = JObject.Parse(source.text);
            var nodes = (JArray)graph["source"]["entities"];
            var edges = (JArray)graph["source"]["connections"];
            nodes.Add(new JObject { ["guid"] = 900, ["etty"] = "EFFECT", ["source"] = "aming_skill_03_front", ["location"] = 1 });
            nodes.Add(new JObject { ["guid"] = 901, ["etty"] = "HIT" });
            edges.Add(new JObject { ["from"] = (int)graph["source"]["entrypoint"]["start"], ["to"] = 900, ["when"] = 1 });
            edges.Add(new JObject { ["from"] = 900, ["to"] = 901 });
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("Load", Instance).Invoke(session,
                new object[] { "c1008", "c_aming_skill_03", graph.ToString(), "preview.slime", false, true, false });
            Assert.That(((IReadOnlyList<float>)type.GetProperty("HitTimes", Instance).GetValue(session)).Last(),
                Is.EqualTo(10f).Within(.001f));
            Assert.That((float)type.GetProperty("MainStageDuration", Instance).GetValue(session),
                Is.EqualTo(10.15f).Within(.001f));
            Assert.That(JObject.Parse(source.text)["source"]["entities"].OfType<JObject>().Any(n => (int?)n["guid"] == 900), Is.False);
        }

        sealed class EffectFixture : IDisposable
        {
            readonly Type runtimeType = Type.GetType(RuntimeName, true);
            readonly GameObject world = new GameObject("CFX lifetime test world");
            readonly List<TextAsset> documents = new List<TextAsset>();
            readonly IDisposable runtime;

            public EffectFixture(string variant = "valid")
            {
                var parent = new JObject { ["source"] = "lifetime_parent", ["format"] = "spine" };
                var child = new JObject { ["source"] = "lifetime_child", ["format"] = "particle",
                    ["delay"] = 700, ["attach"] = "lifetime_parent/root" };
                var parts = new JArray(parent, child);
                switch (variant)
                {
                    case "missing_parent": child["attach"] = "absent/root"; break;
                    case "duplicate_parent": parts.Insert(1, parent.DeepClone()); break;
                    case "missing_bone": child["attach"] = "lifetime_parent/absent"; break;
                    case "cyclic_parent": parent["attach"] = "lifetime_child/root"; break;
                    case "parent_starts_later": parent["delay"] = 1000; break;
                    case "same_time_child_first": child["delay"] = 0; parts = new JArray(child, parent); break;
                    case "unverified_loop": parent["loop"] = 1; break;
                    case "invalid_parent_field": parent["scale"] = "unparsed"; break;
                    case "zero_parent_speed": parent["timeScale"] = 0; break;
                    case "range_parent_delay": parent["delay"] = "0~200"; break;
                    case "range_child_delay": child["delay"] = "700~900"; break;
                    case "axes_parent_scale": parent["scale"] = "1,1"; break;
                    case "bad_parent_loop": parent["loop"] = "bad"; break;
                    case "bad_parent_loop_with_explicit": parent["loop"] = "bad"; parent["lifeTime"] = 1000; break;
                    case "independent_explicit": child.Remove("attach"); child["lifeTime"] = 12000; break;
                    case "independent": child.Remove("attach"); break;
                }
                var rig = JObject.Parse(@"{'bones':[{'name':'root'}],'animations':{'animation':{'bones':{'root':{'translate':[{'time':0},{'time':1.5,'x':1}]}}}}}");
                var particle = JObject.Parse(@"{'emitters':[{'burningType':1,'repeat':1,'duration':-1,'particleLifespan':14,'particleLifespanVariance':0}]}");
                var sources = new[] {
                    ("effect/lifetime_parent.scsp", rig),
                    ("effect/lifetime_child.particle", particle),
                    ("effect/lifetime_test.cfx", new JObject { ["primitive"] = parts })
                };
                Type assetType = Type.GetType(AssetName, true);
                var assets = Array.CreateInstance(assetType, sources.Length);
                for (int i = 0; i < sources.Length; i++)
                {
                    var text = new TextAsset(sources[i].Item2.ToString());
                    documents.Add(text);
                    object asset = Activator.CreateInstance(assetType);
                    assetType.GetField("source").SetValue(asset, sources[i].Item1);
                    assetType.GetField("document").SetValue(asset, text);
                    assets.SetValue(asset, i);
                }
                runtime = (IDisposable)Activator.CreateInstance(runtimeType,
                    new object[] { world.transform, Array.Empty<TextAsset>(), assets, null, null, null });
            }

            public float Duration() => (float)runtimeType.GetMethod("EffectDuration", Instance)
                .Invoke(runtime, new object[] { "lifetime_test", true });

            public void Dispose()
            {
                runtime?.Dispose();
                foreach (var document in documents) if (document) Object.DestroyImmediate(document);
                if (world) Object.DestroyImmediate(world);
            }
        }
    }
}
