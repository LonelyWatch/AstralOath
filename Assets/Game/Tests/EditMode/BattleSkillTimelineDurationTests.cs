using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Tests
{
    public sealed class BattleSkillTimelineDurationTests
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const string PreviewTypeName =
            "AstralOath.Client.BattleScene.Editor.SkillTimelinePreviewSession, AstralOath.Client.BattleScene.Editor";

        [Test]
        public void RandomCriticalTimelineUsesTheAlternateSkillName()
        {
            var type = Type.GetType("AstralOath.Client.BattleScene.Editor.SkillTimelineWindow, AstralOath.Client.BattleScene.Editor", true);
            var window = ScriptableObject.CreateInstance(type);
            try
            {
                var skills = ((Array)type.GetField("skills", Instance).GetValue(window)).Cast<object>();
                var roll = skills.Single(row => (string)row.GetType().GetField("Hero", Instance).GetValue(row) == "c3093"
                    && (string)row.GetType().GetField("Id", Instance).GetValue(row) == "c_ains_skill_02");
                Assert.That(roll.GetType().GetField("SlotLabel", Instance).GetValue(roll), Is.EqualTo("S1 · 会心一击"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(window);
            }
        }

        [Test]
        public void BulletCutinFollowsTheFlowerAnimationWhileTheLastPetalsCanStillFade()
        {
            var type = Type.GetType(PreviewTypeName, throwOnError: true);
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("Load", Instance).Invoke(session,
                new object[] { "c1105", "c_elphelt_skill_03", null, "c1001", false, false, false });
            var cues = (IReadOnlyList<(float At, JObject Node, float Duration, JObject[] Modulators)>)
                type.GetProperty("Cues", Instance).GetValue(session);
            var bullet = cues.Single(cue => (string)cue.Node["source"] == "elphelt_skeff_sk3_bullet.cfx");
            var cutin = cues.Single(cue => (string)cue.Node["args"] == "sk_c1105_3_2");
            var camera = cues.Single(cue => (string)cue.Node["etty"] == "CAM" && (int?)cue.Node["guid"] == 33);
            Assert.That(camera.At + camera.Duration - bullet.At, Is.EqualTo(4.066f).Within(.002f));
            Assert.That(cutin.At, Is.EqualTo(camera.At + camera.Duration).Within(.002f),
                "The flower animation and the last camera pan finish together.");
            Assert.That(bullet.Duration, Is.EqualTo(7.566f).Within(.002f),
                "Time-scaled particles keep their full lifetime independently of the cutin.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BloodMoonHasteReturnsToHisSlotBeforeTheWhiteCoverLifts(bool casterOnRight)
        {
            var type = Type.GetType(PreviewTypeName, throwOnError: true);
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("Load", Instance).Invoke(session,
                new object[] { "c2039", "c_haste_m_skill_03", null, "c1001", casterOnRight, false, false });
            var cues = (IReadOnlyList<(float At, JObject Node, float Duration, JObject[] Modulators)>)
                type.GetProperty("Cues", Instance).GetValue(session);
            var flight = cues.Single(cue => (string)cue.Node["etty"] == "NODE_ANI" &&
                (int?)cue.Node["target_node"] == 5 && (bool?)cue.Node["disable_restore"] == true);
            var reset = cues.Single(cue => (string)cue.Node["etty"] == "LAYOUT" && (int?)cue.Node["mode"] == 1);
            var lift = cues.Single(cue => (string)cue.Node["etty"] == "STOP" && (string)cue.Node["targetId"] == "dk");
            var caster = type.GetField("caster", Instance).GetValue(session);
            var body = (Renderer)caster.GetType().GetProperty("PresentationRenderer", Instance).GetValue(caster);
            var camera = (Camera)type.GetField("camera", Instance).GetValue(session);
            var home = body.transform.localPosition;
            var rotation = body.transform.localRotation;
            var scale = body.transform.localScale;
            void Seek(float at) => type.GetMethod("SeekStage", Instance).Invoke(session, new object[] { at });
            Seek(flight.At + flight.Duration * .5f);
            Assert.That(Vector3.Distance(body.transform.localPosition, home), Is.GreaterThan(.01f),
                "The caster must actually leave the slot for the moon shot.");
            TestContext.WriteLine($"Flight {flight.At:F4} + {flight.Duration:F4}, reset {reset.At:F4}, lift {lift.At:F4}, " +
                $"main {type.GetProperty("MainStageDuration", Instance).GetValue(session)}, " +
                $"full {type.GetProperty("StageDuration", Instance).GetValue(session)}, " +
                $"moon shot body center {camera.WorldToViewportPoint(body.bounds.center).ToString("F4")}.");
            Assert.That(lift.At, Is.GreaterThan(reset.At + .02f));
            foreach (float at in new[] { reset.At + .02f, lift.At + .51f })
            {
                Seek(at);
                Assert.That(Vector3.Distance(body.transform.localPosition, home), Is.LessThan(.001f),
                    $"LAYOUT restore must release the held screen pose before the white cover fades. Stage {at:F4}.");
                Assert.That(Quaternion.Angle(body.transform.localRotation, rotation), Is.LessThan(.01f));
                Assert.That(Vector3.Distance(body.transform.localScale, scale), Is.LessThan(.001f));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BloodMoonHasteHidesHisBodyOnlyDuringTheReplacementAttack(bool casterOnRight)
        {
            var type = Type.GetType(PreviewTypeName, throwOnError: true);
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("Load", Instance).Invoke(session,
                new object[] { "c2039", "c_haste_m_skill_03", null, "c1001", casterOnRight, false, false });
            var cues = (IReadOnlyList<(float At, JObject Node, float Duration, JObject[] Modulators)>)
                type.GetProperty("Cues", Instance).GetValue(session);
            var hide = cues.Single(cue => (string)cue.Node["id"] == "self_cb2");
            var release = cues.Single(cue => (string)cue.Node["targetId"] == "self_cb2");
            var caster = type.GetField("caster", Instance).GetValue(session);
            var body = (Renderer)caster.GetType().GetProperty("PresentationRenderer", Instance).GetValue(caster);
            var block = new MaterialPropertyBlock();
            float Opacity(float at)
            {
                type.GetMethod("SeekStage", Instance).Invoke(session, new object[] { at });
                body.GetPropertyBlock(block);
                return block.HasFloat("_SkillBodyOpacity") ? block.GetFloat("_SkillBodyOpacity") : 1f;
            }
            Assert.That(Opacity(hide.At - .25f), Is.EqualTo(1f).Within(.001f), "The moon shot shows the caster.");
            Assert.That(Opacity(hide.At + .25f), Is.EqualTo(0f).Within(.001f), "The downstroke uses its own silhouette.");
            Assert.That(Opacity(release.At - .25f), Is.EqualTo(0f).Within(.001f));
            Assert.That(Opacity(release.At + .02f), Is.EqualTo(1f).Within(.001f), "STOP releases self_cb2 for the return.");
        }

        [TestCase("c1017", "c_acha_skill_02", 3.733f)]
        [TestCase("c1008", "c_aming_skill_03", 6.0666f)]
        [TestCase("c1023", "c_kylon_skill_01", 2.7f)]
        [TestCase("c1023", "c_kylon_skill_03", 8.5f)]
        [TestCase("c1024", "c_iseria_skill_03", 10.1006f)]
        [TestCase("c1055", "c_jenua_skill_03", 6.0667f)]
        public void ActionBoundaryUsesSourceChoreographyInsteadOfWorstCaseAmbientParticleLifetime(
            string heroId, string graphId, float expectedActionEnd)
        {
            var type = Type.GetType(PreviewTypeName, throwOnError: true);
            var graph = AssetDatabase.LoadAssetAtPath<TextAsset>(
                $"Assets/Game/Modules/CharacterPresentation/Res/Characters/{heroId}/Configs/stagept/{graphId}.graph.json");
            Assert.That(graph, Is.Not.Null);
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("Load", Instance).Invoke(session,
                new object[] { heroId, graphId, graph.text, null, false, true, true });
            var cues = (IReadOnlyList<(float At, JObject Node, float Duration, JObject[] Modulators)>)
                type.GetProperty("Cues", Instance).GetValue(session);
            float end = (float)type.GetProperty("MainStageDuration", Instance).GetValue(session);
            TestContext.Progress.WriteLine($"DURATION {graphId}: actual={end:F4}, expected={expectedActionEnd:F4}");
            foreach (var cue in cues.OrderByDescending(cue => cue.At + cue.Duration).Take(8))
                TestContext.Progress.WriteLine($"TAIL {cue.Node["etty"]} {cue.Node["source"]} #{cue.Node["guid"]}: at={cue.At:F4}, duration={cue.Duration:F4}");
            Assert.That(end, Is.EqualTo(expectedActionEnd).Within(.015f),
                "The editor main range must not wait for ambient particle maxima after the authored return choreography.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void KayronEnhancedFirstSkillRestoresTheBattlefieldWhenTheSlashBackdropEnds(bool casterOnRight)
        {
            var type = Type.GetType(PreviewTypeName, throwOnError: true);
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("Load", Instance).Invoke(session,
                new object[] { "c1023", "c_kylon_skill_02", null, "c1001", casterOnRight, true, false });
            var cues = (IReadOnlyList<(float At, JObject Node, float Duration, JObject[] Modulators)>)
                type.GetProperty("Cues", Instance).GetValue(session);
            var body = cues.Single(cue => (string)cue.Node["ani"] == "skill2" && (string)cue.Node["etty"] == "ANI");
            var reveal = cues.Single(cue => (string)cue.Node["etty"] == "BGSHOW" && (bool?)cue.Node["show"] == true);
            Assert.That(reveal.At, Is.EqualTo(body.At + body.Duration).Within(.002f),
                "The caster and backdrop finish together. Camera return must not wait for the last red particle to disappear.");
            Assert.That(reveal.Duration, Is.EqualTo(.2f).Within(.001f));
            Assert.That((float)type.GetProperty("MainStageDuration", Instance).GetValue(session),
                Is.EqualTo(3.5f + .7666f).Within(.005f), "The final slash still plays its entire Spine clip.");
            Assert.That((float)type.GetProperty("StageDuration", Instance).GetValue(session), Is.EqualTo(8f).Within(.005f));
            Assert.That((IReadOnlyList<float>)type.GetProperty("HitTimes", Instance).GetValue(session),
                Is.EqualTo(new[] { 1.534f, 1.934f, 2.8f, 2.934f, 3.068f }).Within(.001f));
        }

        [Test]
        public void AmbientTailRemainsVisibleAfterReleasingTheCasterAndRewinds()
        {
            var type = Type.GetType(PreviewTypeName, throwOnError: true);
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("Load", Instance).Invoke(session,
                new object[] { "c1008", "c_aming_skill_03", null, null, false, true, true });
            float main = (float)type.GetProperty("MainStageDuration", Instance).GetValue(session);
            float full = (float)type.GetProperty("StageDuration", Instance).GetValue(session);
            Assert.That(main, Is.EqualTo(6.0666f).Within(.015f));
            Assert.That(full, Is.EqualTo(11.552f).Within(.015f), "Preserve the original full CFX simulation lifetime.");
            var world = (Transform)type.GetField("world", Instance).GetValue(session);
            var seek = type.GetMethod("SeekStage", Instance);
            int TailVertices()
            {
                var meshes = world.GetComponentsInChildren<MeshFilter>(true)
                    .Where(mesh => mesh.gameObject.name == global::AstralOath.Client.Core.NodeLabel.Format("HUD particle bubble") && mesh.gameObject.activeInHierarchy)
                    .ToArray();
                Assert.That(meshes, Has.Length.GreaterThan(0));
                return meshes.Sum(mesh => mesh.sharedMesh.vertexCount);
            }
            seek.Invoke(session, new object[] { 7f });
            int vertices = TailVertices();
            Assert.That(vertices, Is.GreaterThan(0), "The full range still renders real ambient particles after the main end.");
            var caster = type.GetField("caster", Instance).GetValue(session);
            Assert.That(caster.GetType().GetField("presentationControlCount", Instance).GetValue(caster), Is.Zero,
                "Returning to the original slot should release the caster while the source particles finish.");
            seek.Invoke(session, new object[] { full });
            Assert.That(world.GetComponentsInChildren<MeshFilter>(true)
                .Any(mesh => mesh.gameObject.name == global::AstralOath.Client.Core.NodeLabel.Format("HUD particle bubble")), Is.False, "Full playback releases the expired CFX.");
            seek.Invoke(session, new object[] { 7f });
            Assert.That(TailVertices(), Is.EqualTo(vertices), "Scrubbing back into the tail rebuilds the same particle state.");
        }

        [TestCase("c1076", "c_diene_skill_02", "wh", 3.92f)]
        [TestCase("c1030", "c_yuna_skill_03", "final", 13.90f)]
        public void BattlefieldReappearsThroughAuthoredWhiteFade(string hero, string graph, string layer, float midpoint)
        {
            var type = Type.GetType(PreviewTypeName, throwOnError: true);
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("Load", Instance).Invoke(session, new object[] { hero, graph, null, null, false, false, false });
            type.GetMethod("SeekStage", Instance).Invoke(session, new object[] { midpoint });
            var camera = (Camera)type.GetField("camera", Instance).GetValue(session);
            var overlay = camera.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("DARK " + layer));
            Assert.That(overlay, Is.Not.Null, "The fade must still be rendering half way through its source interval.");
            Assert.That(overlay.GetComponent<MeshFilter>().sharedMesh.colors[0].a, Is.InRange(.38f, .62f),
                "The white layer should already be revealing the battlefield.");
        }

        [Test]
        public void ExplicitGraphEffectCompletionStillDelaysItsDownstreamHitAndMainRange()
        {
            var type = Type.GetType(PreviewTypeName, throwOnError: true);
            var source = AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1008/Configs/stagept/c_aming_skill_03.graph.json");
            var graph = JObject.Parse(source.text);
            var nodes = (JArray)graph["source"]["entities"];
            var edges = (JArray)graph["source"]["connections"];
            nodes.Add(new JObject { ["guid"] = 900, ["etty"] = "EFFECT", ["source"] = "aming_skill_03_front", ["location"] = 1 });
            nodes.Add(new JObject { ["guid"] = 901, ["etty"] = "HIT" });
            edges.Add(new JObject { ["from"] = (int)graph["source"]["entrypoint"]["start"], ["to"] = 900, ["when"] = 1 });
            edges.Add(new JObject { ["from"] = 900, ["to"] = 901 });
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("Load", Instance).Invoke(session,
                new object[] { "c1008", "c_aming_skill_03", graph.ToString(), null, false, true, true });
            var hits = (IReadOnlyList<float>)type.GetProperty("HitTimes", Instance).GetValue(session);
            Assert.That(hits.Last(), Is.EqualTo(10f).Within(.001f));
            Assert.That((float)type.GetProperty("MainStageDuration", Instance).GetValue(session),
                Is.EqualTo(10.15f).Within(.001f), "A graph completion edge is an authored wait, not an optional ambient tail.");
            Assert.That(JObject.Parse(source.text)["source"]["entities"].OfType<JObject>().Any(node => (int?)node["guid"] == 900), Is.False);
        }

        [Test]
        public void MainPreviewRangeIncludesOriginalCutinWallClockHolds()
        {
            var type = Type.GetType(PreviewTypeName, throwOnError: true);
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("Load", Instance).Invoke(session,
                new object[] { "c1005", "c_mercedes_skill_03", null, null, false, true, false });
            float stage = (float)type.GetProperty("MainStageDuration", Instance).GetValue(session);
            float wall = (float)type.GetProperty("MainDuration", Instance).GetValue(session);
            var cutins = (IReadOnlyList<(float At, float Duration)>)type.GetProperty("Cutins", Instance).GetValue(session);
            Assert.That(cutins.Count, Is.GreaterThan(0));
            Assert.That(wall, Is.EqualTo(stage + cutins.Where(hold => hold.At <= stage + .00001f).Sum(hold => hold.Duration)).Within(.0001f));
            Assert.That((float)type.GetMethod("WallToStageTime", Instance).Invoke(session, new object[] { wall }),
                Is.EqualTo(stage).Within(.0001f));
        }
        [Test]
        public void MainEffectRangeKeepsSpineAnimationsEmissionWindowsAndExplicitLifetimes()
        {
            var type = Type.GetType(PreviewTypeName, throwOnError: true);
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("Load", Instance).Invoke(session,
                new object[] { "c1008", "c_aming_skill_03", null, null, false, true, true });
            var playback = type.GetField("playback", Instance).GetValue(session);
            var runtime = playback.GetType();
            float Main(string key) => (float)runtime.GetMethod("EffectDuration", Instance)
                .Invoke(playback, new object[] { key, false });
            Assert.That(Main("aming_skill_03_front"), Is.EqualTo(3.1f).Within(.001f),
                "Keep the original 3.1s Spine layer and 3s emission, excluding only the 7s particle drift.");
            Assert.That(Main("aming_skill_03_back"), Is.EqualTo(3.2f).Within(.001f),
                "Pure Spine model-timeline effects remain part of the main preview.");
            var declared = JObject.Parse("{'format':'particle','source':'aming_skill_03_patis','lifeTime':12000}");
            Assert.That((float)runtime.GetMethod("ChoreographyPrimitiveDuration", Instance)
                .Invoke(playback, new object[] { declared }), Is.EqualTo(12f));
        }

        [Test]
        public void CorvusThirdSkillRendersAllOriginalParticleEmittersAfterTheCutinAndRewinds()
        {
            const string effectPath = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1012/Effects/effect/corvus_skill_03_pati1.particle.json";
            var definition = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(effectPath).text);
            int expectedEmitters = definition["emitters"].OfType<JObject>().Count(emitter => (bool?)emitter["disable"] != true);
            Assert.That(expectedEmitters, Is.EqualTo(6));
            Assert.That(definition["emitters"].Count(emitter => ((JArray)emitter["colorBlends"]).Count > 1), Is.EqualTo(5));
            var type = Type.GetType(PreviewTypeName, throwOnError: true);
            using var session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            type.GetMethod("LoadScenario", Instance).Invoke(session,
                new object[] { "c1012", "c_corvus_skill_03", null, null, false, false, false, true, false });
            var seekStage = type.GetMethod("SeekStage", Instance);
            var world = (Transform)type.GetField("world", Instance).GetValue(session);
            MeshFilter[] SourceMeshes() => world.GetComponentsInChildren<MeshFilter>(true)
                .Where(mesh => mesh.gameObject.name == global::AstralOath.Client.Core.NodeLabel.Format("HUD particle was_pati") && mesh.gameObject.activeInHierarchy)
                .ToArray();
            // Native CFX starts at stage 0; this primitive starts at 1.85s and its last emitter at +0.4s.
            // SeekStage includes the authored Cut-in hold rather than assuming wall time equals source time.
            seekStage.Invoke(session, new object[] { 2.4f });
            type.GetMethod("Render", Instance).Invoke(session, null);
            var meshes = SourceMeshes();
            Assert.That(meshes, Has.Length.EqualTo(expectedEmitters));
            foreach (var mesh in meshes)
            {
                Assert.That(mesh.sharedMesh.vertexCount, Is.GreaterThan(0));
                Assert.That(mesh.sharedMesh.colors.Any(color => color.a > .001f), Is.True,
                    "The source emitter must contain visible vertices, not just an empty placeholder mesh.");
            }
            var counts = meshes.Select(mesh => mesh.sharedMesh.vertexCount).ToArray();
            var colors = meshes.Select(mesh => mesh.sharedMesh.colors).ToArray();
            Assert.That(((IReadOnlyCollection<string>)type.GetProperty("Diagnostics", Instance).GetValue(session))
                .Any(message => message.Contains("Unordered HUD particle color key")), Is.False);
            float wall = (float)type.GetProperty("Time", Instance).GetValue(session);
            Assert.That(wall, Is.GreaterThan(2.4f), "The sample must include the actual Cut-in wall-clock suspension.");
            TestContext.Progress.WriteLine($"CORVUS_S3_PARTICLES stage=2.4s wall={wall:F4}s emitters={meshes.Length} vertices={counts.Sum()}");
            type.GetMethod("Seek", Instance).Invoke(session,
                new object[] { (float)type.GetProperty("Duration", Instance).GetValue(session) });
            seekStage.Invoke(session, new object[] { 2.4f });
            var replay = SourceMeshes();
            Assert.That(replay.Select(mesh => mesh.sharedMesh.vertexCount), Is.EqualTo(counts));
            for (int index = 0; index < replay.Length; index++)
                Assert.That(replay[index].sharedMesh.colors, Is.EqualTo(colors[index]));
        }
    }
}
