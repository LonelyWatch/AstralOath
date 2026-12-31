using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Skeletons;
using AstralOath.Client.CharacterLab;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Tests;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Tests
{
    public sealed class BattleCfxAnimationSelectionTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string Module = "AstralOath.Client.BattleScene";
        private GameObject root, group;
        private IDisposable playback;
        private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        private Type runtime;

        [TearDown]
        public void Cleanup()
        {
            // Runtime visuals normally retire in PlayMode. Remove this EditMode fixture's group first.
            if (group) UnityEngine.Object.DestroyImmediate(group);
            playback?.Dispose(); playback = null;
            if (root) UnityEngine.Object.DestroyImmediate(root);
            foreach (var item in owned) if (item) UnityEngine.Object.DestroyImmediate(item);
            owned.Clear();
        }

        [Test]
        public void RealAngelicaAlternatePrimitiveUsesItsOwnDuration()
        {
            const string prefix = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1062/";
            var effect = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(prefix +
                "Effects/effect/angelica_skill_03_target.cfx.json").text);
            var part = (JObject)effect["primitive"][4];
            Assert.That((string)part["ani"], Is.EqualTo("animation2"));
            Create((string)part["source"], AssetDatabase.LoadAssetAtPath<TextAsset>(prefix +
                "Animations/effect/angelica_sk3eff_target_b.spine.json"));
            Assert.That(Duration(part), Is.EqualTo(2.6333f).Within(.0002f),
                "The source fifth primitive selects animation2, not the shorter animation clip.");
        }

        [TestCase("aming_skill_02")]
        [TestCase("aming_skill_02_ground")]
        [TestCase("aming_skill_02_circle")]
        public void CrimsonArminStanceRecognizesItsAuthoredIntroLoopEnd(string source)
        {
            const string prefix = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c2008/";
            var cfx = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Effects/effect/aming_skill_02.cfx.json").text);
            var part = cfx["primitive"].OfType<JObject>().Single(row => (string)row["source"] == source);
            Assert.That((string)part["ani"], Is.EqualTo("intro,loop,end"));
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Animations/effect/" + source + ".spine.json");
            Assert.That(JObject.Parse(json.text)["animations"].Children<JProperty>().Select(row => row.Name),
                Is.EquivalentTo(new[] { "intro", "loop", "end" }));
            var atlas = AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Atlas/effect/" + source + ".atlas.txt");
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "Textures/effect/" + source + ".png");
            Create(source, json, atlas, texture, source + ".sct", importScale: .01f);
            // Native start/idle/stop entries select phases; this must be recognized before any bounded preview can render it.
            Assert.That(Duration(part), Is.GreaterThan(.6665f), "The native three-phase primitive must not be discarded as an unknown animation.");
            var graph = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Configs/stagept/c_aming_m_skill_02.graph.json").text);
            var effect = graph["source"]["entities"].OfType<JObject>().Single(node => (string)node["etty"] == "EFFECT");
            var stop = graph["source"]["entities"].OfType<JObject>().Single(node => (string)node["etty"] == "STOP");
            Assert.That((string)stop["targetId"], Is.EqualTo((string)effect["id"]));
            var instance = (JObject)part.DeepClone(); instance["$effectId"] = (string)effect["id"];
            Spawn(instance);
            var referenceObject = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Three phase reference"));
            referenceObject.transform.SetParent(root.transform, false);
            using var reference = new SkeletonPlayerFactory().Create(new SkeletonPlayerSource(json.text, atlas.text,
                new Dictionary<string, Texture2D> { [source + ".sct"] = texture }, false, .01f), referenceObject.transform);
            reference.Play("intro", false);
            At(.3f, .3f);
            reference.Play("loop", true);
            At(.4f, .7f - .6666f);
            At(.2f, .2f);
            Assert.That(part["lifeTime"], Is.Null, "This native loop has no authored finite lifetime.");
            At(7f, 7f);
            Assert.That(float.IsFinite((float)runtime.GetProperty("FullDuration", Private).GetValue(playback)), Is.True,
                "An externally stopped loop must not put Infinity into the complete presentation budget.");
            // A source stop transition is external to the start graph. Do not invent its occurrence from the loop duration.
            runtime.GetMethod("StopEffects", Private).Invoke(playback, new object[] { stop });
            reference.Play("end", false);
            At(.25f, .25f);
            runtime.GetMethods(Private).Single(method => method.Name == "EndAction" && method.GetParameters().Length == 2)
                .Invoke(playback, new object[] { false, true });
            Assert.That((bool)group, Is.True, "A stopped finite end clip may finish while the next action takes control.");
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .251f });
            Assert.That(!group, Is.True, "The end clip releases the CFX at its own half-second completion.");
            Assert.That(((System.Collections.IDictionary)runtime.GetField("effectStops", Private).GetValue(playback)).Count,
                Is.Zero, "No source stop subscription can survive its visual.");
            group = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Held CFX cancellation"));
            group.transform.SetParent(root.transform, false);
            runtime.GetMethod("SpawnSpine", Private).Invoke(playback,
                new object[] { source, instance, group.transform, 1f, 55, 1f, (Action)(() => { }), true });
            runtime.GetMethods(Private).Single(method => method.Name == "EndAction" && method.GetParameters().Length == 2)
                .Invoke(playback, new object[] { false, true });
            Assert.That(!group, Is.True, "A held loop is owned by the action and cannot survive it as an infinite afterglow.");
            Assert.That(((System.Collections.IDictionary)runtime.GetField("effectStops", Private).GetValue(playback)).Count, Is.Zero);

            void At(float stageDelta, float localDelta)
            {
                runtime.GetMethod("Tick").Invoke(playback, new object[] { stageDelta });
                reference.Tick(localDelta);
                Assert.That((bool)group, Is.True, "The source loop remains alive until its explicit stop or owner cancellation, including after one loop cycle.");
                var actual = group.GetComponentInChildren<MeshFilter>().sharedMesh.vertices;
                var expected = reference.Root.GetComponent<MeshFilter>().sharedMesh.vertices;
                Assert.That(actual.Length, Is.EqualTo(expected.Length));
                Assert.That(actual, Is.Not.Empty, "Every native phase must have visible geometry.");
                for (int index = 0; index < actual.Length; index++)
                    Assert.That(Vector3.Distance(actual[index], expected[index]), Is.LessThan(.0002f), "Native phase vertex " + index);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CrimsonArminExplicitLifetimeRemainsAnUpperBoundEvenWhenStopped(bool stop)
        {
            const string prefix = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c2008/";
            const string source = "aming_skill_02";
            var cfx = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Effects/effect/aming_skill_02.cfx.json").text);
            var part = (JObject)cfx["primitive"][0].DeepClone();
            part["lifeTime"] = 1100; part["$effectId"] = "$eff01";
            Create(source, AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Animations/effect/" + source + ".spine.json"),
                AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Atlas/effect/" + source + ".atlas.txt"),
                AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "Textures/effect/" + source + ".png"), source + ".sct", importScale: .01f);
            Assert.That(Duration(part), Is.EqualTo(1.1f).Within(.0001f));
            Spawn(part);
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .9f });
            if (stop) runtime.GetMethod("StopEffects", Private).Invoke(playback,
                new object[] { new JObject { ["targetId"] = "$eff01" } });
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .201f });
            Assert.That(!group, Is.True, "The authored finite lifetime takes precedence over the loop and stop-end phase.");
            Assert.That(((System.Collections.IDictionary)runtime.GetField("effectStops", Private).GetValue(playback)).Count, Is.Zero);
        }

        [TestCase("2.1.25")]
        [TestCase("3.8.99")]
        public void ExplicitAnimationControlsPoseAndLifetime(string version)
        {
            CreateSynthetic(version);
            var part = JObject.Parse("{ 'format':'spine','source':'fixture','ani':'animation2' }");
            Spawn(part);
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .5f });
            Assert.That(group.GetComponentInChildren<MeshFilter>().sharedMesh.bounds.center.x,
                Is.EqualTo(10f).Within(.001f), "ani must select the requested native runtime animation.");
            Assert.That(Duration(part), Is.EqualTo(2f).Within(.001f));
        }

        [TestCase("2.1.25")]
        [TestCase("3.8.99")]
        public void ExplicitZeroDurationPoseRendersForItsDeclaredLifetime(string version)
        {
            CreateSynthetic(version);
            var part = JObject.Parse("{ 'format':'spine','source':'fixture','ani':'static','lifeTime':800 }");
            Assert.That(Duration(part), Is.EqualTo(.8f).Within(.001f),
                "A declared static clip exists even when its natural duration is zero.");
            Spawn(part);
            Assert.That(group.GetComponentInChildren<MeshFilter>().sharedMesh.bounds.center.x,
                Is.EqualTo(25f).Within(.001f));
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .79f });
            var mesh = group.GetComponentInChildren<MeshFilter>();
            Assert.That(mesh, Is.Not.Null, "The explicit lifetime keeps the static visual alive.");
            Assert.That(mesh.sharedMesh.bounds.center.x, Is.EqualTo(25f).Within(.001f));
        }

        [TestCase("2.1.25")]
        [TestCase("3.8.99")]
        public void DelayedActionCanSwitchToAZeroDurationPose(string version)
        {
            CreateSynthetic(version);
            var part = JObject.Parse("{ 'format':'spine','source':'fixture','lifeTime':800,'actions':[{'action':'static','delay':300}] }");
            Spawn(part);
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .2f });
            Assert.That(group.GetComponentInChildren<MeshFilter>().sharedMesh.bounds.center.x,
                Is.EqualTo(2f).Within(.001f), "The initial clip remains active before the declared delay.");
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .11f });
            Assert.That(group.GetComponentInChildren<MeshFilter>().sharedMesh.bounds.center.x,
                Is.EqualTo(25f).Within(.001f), "The action must select a real zero-duration pose at its delay.");
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .4f });
            Assert.That(group.GetComponentInChildren<MeshFilter>().sharedMesh.bounds.center.x,
                Is.EqualTo(25f).Within(.001f));
            Assert.That(Duration(part), Is.EqualTo(.8f).Within(.001f));
        }

        [Test]
        public void ExplicitMissingAnimationIsDiagnosedAndNeverFallsBack()
        {
            CreateSynthetic("2.1.25");
            var part = JObject.Parse("{ 'format':'spine','source':'fixture','ani':'missing' }");
            LogAssert.Expect(LogType.Warning, "fixture_skill: Unknown CFX animation 'missing' in 'effect/fixture.scsp'.");
            Assert.That(Duration(part), Is.Zero);
            var failure = Assert.Throws<TargetInvocationException>(() => Spawn(part));
            Assert.That(failure.InnerException, Is.TypeOf<FormatException>());
            Assert.That(failure.InnerException.Message, Does.Contain("missing"));
            Assert.That(group.GetComponentInChildren<MeshFilter>(), Is.Null);
        }

        [Test]
        public void DelayedActionKeepsItsSeparateAnimationSwitchAndLifetimeOverride()
        {
            CreateSynthetic("2.1.25");
            var part = JObject.Parse("{ 'format':'spine','source':'fixture','actions':[{'action':'animation2','delay':300}] }");
            Assert.That(Duration(part), Is.EqualTo(2.3f).Within(.001f));
            Spawn(part);
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .5f });
            Assert.That(group.GetComponentInChildren<MeshFilter>().sharedMesh.bounds.center.x,
                Is.EqualTo(4f).Within(.001f), "actions remain delayed transitions from the selected initial clip.");
            part["lifeTime"] = 420;
            Assert.That(Duration(part), Is.EqualTo(.42f).Within(.001f));
        }

        [Test]
        public void OpacityActionFadesTheExistingSpineClipOnTheEffectClock()
        {
            CreateSynthetic("2.1.25");
            const string path = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1066/Effects/effect/lunabianca_skill_03_sky.cfx.json";
            var source = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(path).text);
            var primitive = ((JArray)source["primitive"]).OfType<JObject>()
                .Single(row => (string)row["source"] == "lunabianca_skill_03_cloudscroll_f");
            var part = new JObject { ["source"] = "fixture", ["format"] = "spine", ["actions"] = primitive["actions"].DeepClone() };
            Assert.That(Duration(part), Is.EqualTo(1.9f).Within(.001f));
            Spawn(part);
            var renderer = group.GetComponentInChildren<MeshRenderer>();
            var block = new MaterialPropertyBlock();
            runtime.GetMethod("Tick").Invoke(playback, new object[] { 1.75f });
            renderer.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_PresentationOpacity"), Is.EqualTo(1f).Within(.001f));
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .1f });
            renderer.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_PresentationOpacity"), Is.EqualTo(.5f).Within(.001f));
        }

        // stage 为技能图相对路径，folder 为特效目录，effect 和 rig 为 CFX 与骨骼文件名，rigFolder 为跨目录骨骼位置，均为 string。
        // 返回 void，核对源图独立 HIT、原动画时长及 Fire 标记诊断，其他未知动作仍须告警。
        [TestCase("C2013/Configs/Stagept/CCartujMSki03Gra0229", "Characters/C2013", "KartuaMSkill0302Cfx", "KartuaMSk3EffSpine")]
        [TestCase("C2013/Configs/Stagept/CCartujMSki03Gra0229", "Characters/C2013", "KartuaMSkill0303Cfx", "KartuaMSk3EffSpine")]
        [TestCase("C3003/Configs/Stagept/COnehandWiSk03GrEAFB", "Characters/C3003", "OnehandeEfSki05C6322", "OnehandeADaS5Spi1CA8")]
        [TestCase("C3063/Configs/Stagept/CBowWindSkill01Graph", "Shared", "Archer3HitCfx", "Archer3HitSpine")]
        [TestCase("C3063/Configs/Stagept/CBowWindSkill02Graph", "Shared", "Archer3HitCfx", "Archer3HitSpine")]
        [TestCase("C3022/Configs/Stagept/CAxeIceSkill03Graph", "Shared", "Axe3Skill03Cfx", "AxeSk3EffSpine")]
        [TestCase("C3023/Configs/Stagept/CAxeWindSkill03Graph", "Shared", "Axe3Skill03Cfx", "AxeSk3EffSpine")]
        [TestCase("C3013/Configs/Stagept/CDoubleswWSk02GrEAAC", "Shared", "TwohandedSkill04Cfx", "TwohandedSk4Spine")]
        [TestCase("C3034/Configs/Stagept/CSpeaLigSki01Gra6848", "Shared", "Spear3Skill01Cfx", "Spear3Sk1EffFSpine")]
        [TestCase("C3034/Configs/Stagept/CSpeaLigSki02GraF341", "Shared", "Spear3Skill03FCfx", "Spear3Sk3EffFSpine")]
        [TestCase("C3034/Configs/Stagept/CSpeaLigSki03Gra02B0", "Characters/C3034", "Spear3Skill06BlueCfx", "Spear3Sk6EffSpine", "Shared")]
        [TestCase("C3051/Configs/Stagept/CStafFirSki03Gra3C78", "Characters/C3051", "EffMagicFire1Cfx", "EffMagicFireSpine", "Characters/C1029")]
        public void AuthoredHitMarkersKeepSpineClip(string stage, string folder, string effect, string rig, string rigFolder = null)
        {
            const string rootPath = "Assets/Game/Modules/CharacterPresentation/Res/";
            var graph = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(rootPath + "Characters/" + stage + ".json").text);
            var cfx = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(rootPath + folder + "/Effects/Effect/" + effect + ".json").text);
            var document = AssetDatabase.LoadAssetAtPath<TextAsset>(rootPath + (rigFolder ?? folder) + "/Animations/Effect/" + rig + ".json");
            var part = cfx["primitive"].OfType<JObject>().Single(item => (string)item["format"] == "spine"
                && item["actions"]?.Any(action => (string)action["action"] == "Fire") == true);
            var source = (string)part["source"];
            Assert.That(graph["source"]["entities"].Any(node => (string)node["etty"] == "HIT"), Is.True);
            Assert.That(JObject.Parse(document.text)["animations"]["Fire"], Is.Null);
            Create(source, document);
            var initial = (JObject)part.DeepClone();
            initial.Remove("actions");
            float seconds = Duration(initial);
            Assert.That(seconds, Is.Positive);
            Assert.That(Duration(part), Is.EqualTo(seconds));
            Assert.That((IReadOnlyCollection<string>)runtime.GetProperty("EditorDiagnostics", Private).GetValue(playback), Is.Empty);
            initial["actions"] = new JArray(new JObject { ["action"] = "Unexpected", ["delay"] = 10000 });
            LogAssert.Expect(LogType.Warning, $"fixture_skill: Unmapped CFX action 'Unexpected' in 'effect/{source}.scsp'.");
            Assert.That(Duration(initial), Is.EqualTo(seconds));
        }

        [Test]
        public void UnmappedActionDoesNotInventAnAnimationOrExtendDuration()
        {
            CreateSynthetic("2.1.25");
            var part = JObject.Parse("{ 'format':'spine','source':'fixture','actions':[{'action':'Fire','delay':10000}] }");
            LogAssert.Expect(LogType.Warning, "fixture_skill: Unmapped CFX action 'Fire' in 'effect/fixture.scsp'.");
            Assert.That(Duration(part), Is.EqualTo(1f).Within(.001f));
        }

        [TestCase(1.6f)]
        [TestCase(.8f)]
        [TestCase(.5f)]
        public void ClarissaS2RepeatedLayersSampleTheirAuthoredLocalFrame(float speed)
        {
            const string prefix = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1028/";
            var cfx = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(prefix +
                "Effects/effect/clarisa_skill_02.cfx.json").text);
            var part = cfx["primitive"].OfType<JObject>().Single(row =>
                (string)row["source"] == "clarisa_sk2_eff_b" && (float?)row["timeScale"] == speed);
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Animations/effect/clarisa_sk2_eff_b.spine.json");
            var atlas = AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Atlas/effect/clarisa_sk2_eff_b.atlas.txt");
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "Textures/effect/clarisa_sk2eff.png");
            const string pageName = "clarisa_sk2eff.sct";
            Create((string)part["source"], json, atlas, texture, pageName);
            using var reference = new SkeletonPlayerFactory().Create(new SkeletonPlayerSource(json.text, atlas.text,
                new Dictionary<string, Texture2D> { [pageName] = texture }, true, 1f), root.transform);
            reference.Play("animation", false);
            Spawn(part);
            const float elapsed = .2f;
            reference.Tick(elapsed * speed);
            runtime.GetMethod("Tick").Invoke(playback, new object[] { elapsed });
            var expected = reference.Root.GetComponent<MeshFilter>().sharedMesh.vertices;
            Assert.That(expected, Is.Not.Empty);
            Assert.That(group.GetComponentInChildren<MeshFilter>().sharedMesh.vertices, Is.EqualTo(expected),
                "At one stage instant, the visible geometry must match the source rig at its local clip time.");
            Assert.That(Duration(part), Is.EqualTo(reference.Duration / speed).Within(.0001f));
        }

        [Test]
        public void TenebriaReadyIdlePairMatchesItsSourcePosesUntilTheNamedTimelineRemove()
        {
            PrepareTenebriaReadyIdle(out var part, out var json, out var atlas, out var texture);
            const float readySeconds = .66659999f, idleSeconds = 1.53330004f;
            Assert.That(Duration(part), Is.EqualTo(readySeconds + idleSeconds).Within(.0002f),
                "The finite completion budget uses the source entry and one idle cycle; it must not be Infinity.");
            Assert.That(texture.width, Is.EqualTo(441), "This shared C1050 texture belongs to C2050's full-quality closure.");
            Assert.That(texture.height, Is.EqualTo(173));
            Spawn(part);
            var referenceRoot = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Tenebria two phase reference"));
            referenceRoot.transform.SetParent(root.transform, false);
            using var reference = new SkeletonPlayerFactory().Create(new SkeletonPlayerSource(json.text, atlas.text,
                new Dictionary<string, Texture2D> { ["tenebria_idle_eff.sct"] = texture }, false, .01f), referenceRoot.transform);
            reference.Play("b_idle_ready", false);
            reference.Tick(.3f);
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .3f });
            ComparePose();
            // The source pair names are arbitrary clip names; the switch is exactly after b_idle_ready.
            reference.Play("idle", true);
            reference.Tick(.025f);
            runtime.GetMethod("Tick").Invoke(playback, new object[] { readySeconds - .3f + .025f });
            ComparePose();
            reference.Tick(2f * idleSeconds + .137f);
            runtime.GetMethod("Tick").Invoke(playback, new object[] { 2f * idleSeconds + .137f });
            ComparePose();
            Assert.That(float.IsFinite((float)runtime.GetProperty("FullDuration", Private).GetValue(playback)), Is.True);
            // The model timeline removes b_idle_orb on idle/skill1/skill2, and at 500ms in skill3.
            runtime.GetMethod("StopEffects", Private).Invoke(playback, new object[] { new JObject { ["targetId"] = "b_idle_orb" } });
            Assert.That(!group, Is.True, "There is no authored end clip; named removal releases the two-phase visual.");
            runtime.GetMethod("Tick").Invoke(playback, new object[] { 3f });
            Assert.That(((System.Collections.IDictionary)runtime.GetField("effectStops", Private).GetValue(playback)).Count, Is.Zero);
            Assert.That(root.GetComponentsInChildren<MeshFilter>().Length, Is.EqualTo(reference.Root.GetComponentsInChildren<MeshFilter>().Length), "Only the independent reference may remain.");

            void ComparePose()
            {
                Assert.That((bool)group, Is.True, "The named source loop must survive more than one idle cycle until removed.");
                var actual = group.GetComponentInChildren<MeshFilter>().sharedMesh;
                var expected = reference.Root.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(expected.vertexCount, Is.GreaterThan(0));
                Assert.That(actual.vertexCount, Is.EqualTo(expected.vertexCount));
                var a = actual.vertices; var b = expected.vertices;
                for (int index = 0; index < a.Length; index++)
                    Assert.That(Vector3.Distance(a[index], b[index]), Is.LessThan(.0002f), "Two-phase native pose vertex " + index);
                Assert.That(actual.colors32, Is.EqualTo(expected.colors32), "Source colour curves must use the same local phase clock.");
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TenebriaReadyIdlePairHonoursFiniteLifetimeAndEarlyOwnerCancellation(bool cancel)
        {
            PrepareTenebriaReadyIdle(out var part, out _, out _, out _);
            part["lifeTime"] = 420;
            Assert.That(Duration(part), Is.EqualTo(.42f).Within(.0001f));
            Spawn(part);
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .2f });
            Assert.That((bool)group, Is.True);
            if (cancel)
                runtime.GetMethods(Private).Single(method => method.Name == "EndAction" && method.GetParameters().Length == 2)
                    .Invoke(playback, new object[] { false, true });
            else runtime.GetMethod("Tick").Invoke(playback, new object[] { .221f });
            Assert.That(!group, Is.True);
            runtime.GetMethod("Tick").Invoke(playback, new object[] { 2f });
            Assert.That(root.GetComponentsInChildren<MeshFilter>(), Is.Empty, "A delayed idle transition cannot revive a released owner.");
            Assert.That(((System.Collections.IDictionary)runtime.GetField("effectStops", Private).GetValue(playback)).Count, Is.Zero);
        }

        [Test]
        public void TenebriaReadyIdlePairRemovedBeforeReadyNeverStartsItsIdleLoop()
        {
            PrepareTenebriaReadyIdle(out var part, out _, out _, out _);
            Spawn(part);
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .2f });
            runtime.GetMethod("StopEffects", Private).Invoke(playback, new object[] { new JObject { ["targetId"] = "b_idle_orb" } });
            Assert.That(!group, Is.True);
            runtime.GetMethod("Tick").Invoke(playback, new object[] { 2f });
            Assert.That(root.GetComponentsInChildren<MeshFilter>(), Is.Empty);
            Assert.That(((System.Collections.IDictionary)runtime.GetField("effectStops", Private).GetValue(playback)).Count, Is.Zero);
        }

        private void PrepareTenebriaReadyIdle(out JObject part, out TextAsset json, out TextAsset atlas, out Texture2D texture)
        {
            // The resource is shared by C1050 and C2050. Use the actual asset owner and full atlas size,
            // never an arbitrary old-character thumbnail or a synthetic texture for the native comparison.
            const string prefix = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1050/";
            var cfx = AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Effects/effect/tenebria_b_idle_orb.cfx.json");
            Assert.That(cfx, Is.Not.Null);
            part = JObject.Parse(cfx.text)["primitive"].OfType<JObject>().Single(row => (string)row["format"] == "spine");
            Assert.That((string)part["ani"], Is.EqualTo("b_idle_ready,idle"));
            Assert.That((int)part["loop"], Is.EqualTo(1));
            Assert.That(part["lifeTime"], Is.Null);
            part["$effectId"] = "b_idle_orb";
            json = AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Animations/effect/tenebria_idle_eff.spine.json");
            atlas = AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Atlas/effect/tenebria_idle_eff.atlas.txt");
            texture = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "Textures/effect/tenebria_idle_eff.png");
            Assert.That(json, Is.Not.Null); Assert.That(atlas, Is.Not.Null); Assert.That(texture, Is.Not.Null);
            var animations = JObject.Parse(json.text)["animations"].Children<JProperty>().Select(row => row.Name).ToArray();
            Assert.That(animations, Is.EquivalentTo(new[] { "b_idle_ready", "idle" }));
            Create("tenebria_idle_eff", json, atlas, texture, "tenebria_idle_eff.sct", importScale: .01f);
        }

        [Test]
        public void TenebriaLabReadyIdlePairUsesTheExactTransitionAndSafeNamedRemoval()
        {
            WithTenebriaLab((stage, reference, part, diagnostics) =>
            {
                var type = typeof(CharacterEffectStage);
                const float ready = .66659999f, idle = 1.53330004f;
                Assert.That((double)type.GetMethod("PrimitiveLifetime", Private).Invoke(stage, new object[] { part }),
                    Is.EqualTo((double)ready + idle).Within(.0002), "Lab selection must recognize both real source names.");
                type.GetMethod("Spawn", Private).Invoke(stage, new object[] { part, root.transform, "b_idle_orb", 1f });
                var active = (Dictionary<ISkeletonPlayer, float>)type.GetField("active", Private).GetValue(stage);
                var effect = active.Keys.Single();
                reference.Play("b_idle_ready", false); reference.Tick(.3f); stage.Tick(.3f);
                CompareLabPose(effect, reference);
                reference.Play("idle", true); reference.Tick(.025f); stage.Tick(ready - .3f + .025f);
                CompareLabPose(effect, reference);
                reference.Tick(idle * 2f + .137f); stage.Tick(idle * 2f + .137f);
                CompareLabPose(effect, reference);
                type.GetMethod("Remove", Private).Invoke(stage, new object[] { "b_idle_orb" });
                Assert.That(active, Is.Empty);
                Assert.That(!effect.Root || !effect.Root.activeSelf, Is.True);
                stage.Tick(3f);
                Assert.That(active, Is.Empty, "A cancelled loop must not be reactivated by a delayed transition.");
                Assert.That(diagnostics, Is.Empty);
            });
        }

        [Test]
        public void TenebriaLabPendingClockSamplesARealClipOnlySinceItsScheduledSpawn()
        {
            WithTenebriaLab((stage, reference, part, diagnostics) =>
            {
                // Keep a real, directly supported single clip to isolate the existing pending-clock defect
                // from the separate two-name selection failure. This does not change single-clip lifetime policy.
                part["ani"] = "b_idle_ready"; part["loop"] = 0; part["delay"] = 200;
                var type = typeof(CharacterEffectStage);
                var docs = (Dictionary<string, JObject>)type.GetField("documents", Private).GetValue(stage);
                docs.Add("effect/tenebria_clock_fixture.cfx", new JObject { ["primitive"] = new JArray(part.DeepClone()) });
                stage.Effect(new JObject { ["source"] = "tenebria_clock_fixture", ["id"] = "clock", ["location"] = 1 });
                stage.Tick(.3f);
                var effect = ((Dictionary<ISkeletonPlayer, float>)type.GetField("active", Private).GetValue(stage)).Keys.Single();
                reference.Play("b_idle_ready", false); reference.Tick(.1f);
                CompareLabPose(effect, reference);
                type.GetMethod("Remove", Private).Invoke(stage, new object[] { "clock" });
                stage.Tick(1f);
                Assert.That(!effect.Root || !effect.Root.activeSelf, Is.True);
                Assert.That(diagnostics, Is.Empty);
            });
        }

        [Test]
        public void TenebriaLabStopNodeReleasesTheNamedSpineBeforeItsLoopStarts()
        {
            WithTenebriaLab((stage, reference, part, diagnostics) =>
            {
                var type = typeof(CharacterEffectStage);
                type.GetMethod("Spawn", Private).Invoke(stage, new object[] { part, root.transform, "b_idle_orb", 1f });
                stage.Tick(.3f);
                var active = (Dictionary<ISkeletonPlayer, float>)type.GetField("active", Private).GetValue(stage);
                var effect = active.Keys.Single();
                Assert.That(effect.Root.activeSelf, Is.True);
                stage.Effect(new JObject { ["etty"] = "STOP", ["targetId"] = "b_idle_orb" });
                Assert.That(active, Is.Empty, "A real STG STOP must use the same named Spine removal as the model timeline.");
                Assert.That(!effect.Root || !effect.Root.activeSelf, Is.True);
                stage.Tick(3f);
                Assert.That(active, Is.Empty, "The queued entry-to-idle transition must not revive a stopped owner.");
                Assert.That(!effect.Root || !effect.Root.activeSelf, Is.True);
                Assert.That(diagnostics, Is.Empty);
            });
        }

        private void WithTenebriaLab(Action<CharacterEffectStage, ISkeletonPlayer, JObject, List<string>> run)
        {
            PrepareTenebriaReadyIdle(out var part, out var json, out var atlas, out var texture);
            var source = new SkeletonPlayerSource(json.text, atlas.text,
                new Dictionary<string, Texture2D> { ["tenebria_idle_eff.sct"] = texture }, false, .01f);
            var factory = new SkeletonPlayerFactory();
            using var caster = factory.Create(source, root.transform);
            using var reference = factory.Create(source, root.transform);
            using var scope = new BindingScope(default);
            using var services = new ServiceRegistry(default);
            services.AddBorrowed<IAssetService>(new CfxUnloadedAssets());
            var cameraObject = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Lab CFX camera"));
            cameraObject.transform.SetParent(root.transform, false);
            var camera = cameraObject.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 5;
            var context = new CharacterLabLaunchContext(services, scope, root.transform, root.transform, camera, factory, new CfxSilentAudio());
            var diagnostics = new List<string>();
            using var stage = new CharacterEffectStage(context, scope, caster, "native-clock-fixture", true, diagnostics.Add, null);
            ((Dictionary<string, SkeletonPlayerSource>)typeof(CharacterEffectStage).GetField("skeletons", Private).GetValue(stage))
                .Add("effect/tenebria_idle_eff.scsp", source);
            run(stage, reference, part, diagnostics);
        }

        private static void CompareLabPose(ISkeletonPlayer actual, ISkeletonPlayer reference)
        {
            Assert.That(actual.Root && actual.Root.activeSelf, Is.True, "The named source visual must still be active.");
            var mesh = actual.Root.GetComponent<MeshFilter>().sharedMesh;
            var expected = reference.Root.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(expected.vertexCount, Is.GreaterThan(0));
            Assert.That(mesh.vertexCount, Is.EqualTo(expected.vertexCount));
            var a = mesh.vertices; var b = expected.vertices;
            for (int index = 0; index < a.Length; index++)
                Assert.That(Vector3.Distance(a[index], b[index]), Is.LessThan(.0002f), "Lab source clock vertex " + index);
            Assert.That(mesh.colors32, Is.EqualTo(expected.colors32), "Lab colour curves must not advance a whole delta across pending boundaries.");
        }

        private sealed class CfxUnloadedAssets : IAssetService
        {
            public System.Threading.Tasks.Task<T> LoadAsync<T>(string address, BindingScope scope) where T : UnityEngine.Object =>
                System.Threading.Tasks.Task.FromException<T>(new NotSupportedException("This native fixture injects its exact source rig."));
        }
        private sealed class CfxSilentAudio : ICharacterAudioService
        {
            public bool IsAvailable => false;
            public string Diagnostic => "source CFX fixture";
            public ICharacterAudioPlayback PlayEvent(string path) => throw new NotSupportedException();
            public ICharacterAudioPlayback PlayVoice(string key) => throw new NotSupportedException();
        }

        private void CreateSynthetic(string version)
        {
            var json = JObject.Parse(SkeletonPlayerTests.Json(version));
            json["animations"] = JObject.Parse(@"{
                'animation':{'bones':{'root':{'translate':[{'time':0},{'time':1,'x':10}]}}},
                'animation2':{'bones':{'root':{'translate':[{'time':0},{'time':2,'x':40}]}}},
                'static':{'bones':{'root':{'translate':[{'time':0,'x':25}]}}}} ");
            var document = new TextAsset(json.ToString()); owned.Add(document);
            Create("fixture", document);
        }

        // hero、stage 选择技能图，layer 为全屏余波前景。seconds 是回到战场后的采样时刻，right 表示施法阵营。
        // 返回 void。V16 赛瑞丝 0087、蒂姬 0119 中全队均受前景覆盖，不能有单个更靠下的角色穿透余波。
        [TestCase("c1081", "c_ceris_skill_03", "ceris_sk3eff_final", 5.342f, false)]
        [TestCase("c1081", "c_ceris_skill_03", "ceris_sk3eff_final", 5.342f, true)]
        [TestCase("c1094", "c_dizzy_skill_03", "dizzy_skill_03_hookup", 7.448f, false)]
        [TestCase("c1094", "c_dizzy_skill_03", "dizzy_skill_03_hookup", 7.448f, true)]
        [TestCase("c2024", "c_iseria_m_skill_03", "iseria_m_sk3eff_final", 6.696f, false)]
        [TestCase("c2024", "c_iseria_m_skill_03", "iseria_m_sk3eff_final", 6.696f, true)]
        [TestCase("c2070", "c_krau_m_skill_03", "krau_m_sk3eff_final", 5.818f, false)]
        [TestCase("c2070", "c_krau_m_skill_03", "krau_m_sk3eff_final", 5.818f, true)]
        [TestCase("c2072", "c_secrete_m_skill_03", "secrete_m_sk3eff_final", 6.761f, false)]
        [TestCase("c2072", "c_secrete_m_skill_03", "secrete_m_sk3eff_final", 6.761f, true)]
        [TestCase("c5050", "c_tenebria_a01_skill_03", "tenebria_a01_sk3eff_final", 6.018f, false)]
        [TestCase("c5050", "c_tenebria_a01_skill_03", "tenebria_a01_sk3eff_final", 6.018f, true)]
        public void FinaleWashCoversEntireFormation(string hero, string stage, string layer, float seconds, bool right)
        {
            using var shot = new BattleStageContactTests.Shot(hero, stage, right, 960, true, "preview.slime");
            shot.SeekStage(seconds);
            var effect = shot.Effect(layer);
            var bodies = shot.Targets.Concat(new[] { shot.Caster })
                .Select(unit => (Renderer)unit.GetType().GetProperty("PresentationRenderer", Private).GetValue(unit)).ToArray();
            Assert.That(bodies.Length, Is.EqualTo(5), "按四目标与一名施法者验收");
            string sample = $"{hero} right={right} stage={seconds:F3} wash={effect.sortingOrder} bodies={string.Join(",", bodies.Select(body => body.sortingOrder))}";
            TestContext.WriteLine(sample);
            Assert.That(effect.sortingOrder, Is.GreaterThan(bodies.Max(body => body.sortingOrder)), sample);
        }

        // right 指定克劳乌的施法阵营。返回 void。盾击的地面划痕和命中闪光应在受击者被推离队列后按其当前模型取点。
        [TestCase(false)]
        [TestCase(true)]
        public void KrauImpactTracksDisplacedTarget(bool right)
        {
            using var shot = new BattleStageContactTests.Shot("c1070", "c_krau_skill_02", right, 960);
            var target = shot.Targets.Single();
            var body = (Renderer)target.GetType().GetProperty("PresentationRenderer", Private).GetValue(target);
            const string slide = "krau_skill_02_slade.cfx";
            float impact = shot.Cues.First(c => (string)c.Node["source"] == slide).At;
            var hit = shot.Cues.First(c => Mathf.Abs(c.At - impact) < .001f && c.Node["effect"] != null).Node;
            shot.SeekStage(impact + .001f);
            var groups = shot.World.GetComponentsInChildren<Transform>(true);
            float x = body.transform.position.x;
            float shift = x - target.transform.position.x;
            float slideError = Distance(slide);
            float sparkError = Distance((string)hit["effect"]);
            TestContext.WriteLine($"right={right} time={impact:F3} displacement={shift:F3} slide={slideError:F3} spark={sparkError:F3}");
            Assert.That(Mathf.Abs(shift), Is.GreaterThan(.30f), "盾击采样时刻应已发生模型位移");
            Assert.That(slideError, Is.LessThan(.30f), "划痕应从受击模型落点生成");
            Assert.That(sparkError, Is.LessThan(.30f + Mathf.Abs((float?)hit["rand_x"] ?? 0f) * .01f), "命中闪光应限制在受击者周围的原始散布范围");

            // source 为原始特效名。返回最近一层特效距当前模型的横向世界距离。
            float Distance(string source) => groups.Where(t => t.name == NodeLabel.Format("Skill CFX " + source))
                .Select(t => Mathf.Abs(t.position.x - x)).DefaultIfEmpty(float.PositiveInfinity).Min();
        }

        // hero、stage 选取雅拉敏塔两种演出。right 切换施法阵营，all 指定四人或单人目标。
        // 返回 void，核对 V32 980.69 秒的火圈。只剩右侧单个目标时，火圈仍横跨战场，中心在地面中线。
        [TestCase("c1048", "c_araminta_skill_02", false, true)]
        [TestCase("c1048", "c_araminta_skill_02", true, true)]
        [TestCase("c2048", "c_araminta_m_skill_02", false, false)]
        [TestCase("c2048", "c_araminta_m_skill_02", true, false)]
        public void AraminthaFireRingCoversStageFloor(string hero, string stage, bool right, bool all)
        {
            using var shot = new BattleStageContactTests.Shot(hero, stage, right, 960, all);
            shot.SeekStage(1.125f);
            var front = shot.Effect("arameenta_sk2_f");
            var back = shot.Effect("arameenta_sk2_b");
            Vector2 center = shot.View(front.transform.parent.position);
            Vector2 other = shot.View(back.transform.parent.position);
            Bounds combined = front.bounds;
            combined.Encapsulate(back.bounds);
            float width = shot.View(combined.max).x - shot.View(combined.min).x;
            TestContext.WriteLine($"{hero} right={right} all={all} ring={center:F3} back={other:F3} width={width:F3}");
            Assert.That(Vector2.Distance(center, other), Is.LessThan(.005f), "火圈前后两层须共用同一中心");
            Assert.That(center.x, Is.EqualTo(.5f).Within(.04f), "不得按第一个受击者偏移");
            Assert.That(center.y, Is.InRange(.20f, .36f), "圆心应落在战场地面");
            Assert.That(width, Is.GreaterThan(.7f), "火圈需覆盖双方交战区域");
            Assert.That(shot.Notes.Where(n => n.Contains("no confirmed default location")), Is.Empty);
        }

        // hero、stage 选择正式演出。right 为施法阵营，seconds 是采样时刻，emitter 为发射器，direction 表示源空间横向位置。
        // 返回 void，验证模型挂件与命中特效的局部发射坐标及速度随阵营翻转，明确禁翻的卫星保持朝向。
        [TestCase("c1006", "c_kise_skill_02", false, 2.5f, "lightingpati1", 1)]
        [TestCase("c1006", "c_kise_skill_02", true, 2.5f, "lightingpati1", 1)]
        [TestCase("c2006", "c_kise_m_skill_02", true, 2.5f, "lightingpati1", 1)]
        // burst_shot2 为半径模式。位置 = 原点 − 方向 × 半径，源角度为 180°，横坐标为正。
        [TestCase("c1107", "c_kizunaai_skill_01", false, .90f, "burst_shot2", 1)]
        [TestCase("c1107", "c_kizunaai_skill_01", true, .90f, "burst_shot2", 1)]
        [TestCase("c1030", "c_yuna_skill_03", true, 1.95f, "was_pati", 0)]
        public void DetachedParticleFacingMatchesStage(string hero, string stage, bool right, float seconds, string emitter, int direction)
        {
            using var shot = new BattleStageContactTests.Shot(hero, stage, right, 960, hero != "c1107");
            shot.SeekStage(seconds);
            var filter = shot.World.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m =>
                m.name == NodeLabel.Format("HUD particle " + emitter) && m.gameObject.activeInHierarchy &&
                m.sharedMesh && m.sharedMesh.vertexCount > 0);
            Assert.That(filter, Is.Not.Null, emitter);
            Vector3 axis = filter.transform.TransformVector(Vector3.right);
            Vector3 offset = filter.transform.TransformVector(filter.sharedMesh.bounds.center);
            int expected = right && direction != 0 ? -1 : 1;

            // 复制当前网格和材质到独立渲染层，保留实际缩放方向，确保负缩放不会造成背面剔除。
            root = new GameObject(NodeLabel.Format("CFX particle check"));
            var copy = new GameObject(NodeLabel.Format("CFX particle mesh")).AddComponent<MeshFilter>();
            copy.transform.SetParent(root.transform, false);
            copy.sharedMesh = filter.sharedMesh;
            copy.gameObject.AddComponent<MeshRenderer>().sharedMaterial = filter.GetComponent<MeshRenderer>().sharedMaterial;
            copy.transform.localScale = new Vector3(axis.x, filter.transform.TransformVector(Vector3.up).y, 1f);
            var center = RenderLayerCenters(new List<MeshFilter> { copy })[0];
            TestContext.WriteLine($"{hero} right={right} stage={seconds:F2} emitter={emitter} axis={axis.x:F5} offset={offset.x:F3} pixelX={center.x:F2}");
            Assert.That(axis.x * expected, Is.GreaterThan(0f), "粒子层的局部朝向");
            if (direction == 0) return;
            Assert.That(offset.x * expected * direction, Is.GreaterThan(.05f), "粒子网格相对发射点的位置");
            Assert.That(center.x * expected * direction, Is.GreaterThan(1f), "粒子可见像素相对发射点的位置");
        }

        // victim 指定受击模型，right 指定施法阵营。返回 void。参考帧 0066、0078 的攻击交汇点和目标在屏幕中部。
        [TestCase("preview.slime", false)]
        [TestCase("preview.slime", true)]
        [TestCase("c1001", false)]
        [TestCase("c1001", true)]
        public void HasteImpactMeetsSuspendedTarget(string victim, bool right)
        {
            using var shot = new BattleStageContactTests.Shot("c2039", "c_haste_m_skill_03", right, 960, targetId: victim);
            var target = shot.Targets.Single();
            var body = (Renderer)target.GetType().GetProperty("PresentationRenderer", Private).GetValue(target);
            Vector3 initialBody = body.transform.localPosition;
            var errors = new List<string>();
            // 原图 energy_star、energyball1 的纵向中心分别为 470.33、450.97 源像素。
            Sample(3.8f, "haste_m_sk3_spider", 4.7033f);
            Sample(3.97f, "haste_m_sk3_spider", 4.7033f);
            Sample(4.13f, "haste_m_sk3_boom1", 4.5097f);
            // 5.20 秒恢复战场，屏幕挂点必须释放，模型应回到自身槽位。
            shot.SeekStage(5.30f);
            Assert.That(Vector2.Distance(body.transform.localPosition, initialBody), Is.LessThan(.05f), "目标未归位");
            Assert.That(errors, Is.Empty, string.Join("\n", errors));

            void Sample(float at, string layer, float localY)
            {
                shot.SeekStage(at);
                var effect = shot.Effect(layer);
                Vector2 point = shot.View(effect.transform.TransformPoint(Vector3.up * localY));
                Vector2 actor = shot.View(body.bounds.center);
                string sample = $"{victim} right={right} stage={at:F2} effect={point:F3} target={actor:F3}";
                TestContext.WriteLine(sample);
                if (Mathf.Abs(point.x - .50f) > .05f || Mathf.Abs(point.y - .52f) > .05f ||
                    Mathf.Abs(point.x - actor.x) > .08f || Mathf.Abs(point.y - actor.y) > .08f)
                    errors.Add(sample);
            }
        }

        // hero、stage 选取技能图，layer 是实渲染网格，seconds 为刚出现烟尘或闪光的时间，right 切换阵营。
        // 返回 void，验证枪口烟与武器、瞬移烟雾和冲刺扬尘与施法者的空间关系。另测目标端命中层不受改动。
        [TestCase("c3101", "c_cyborg_fire_skill_01", "eff_cyborg_sk1_gunsmoke", 1.03f, false)]
        [TestCase("c3102", "c_cyborg_ice_skill_01", "eff_cyborg_sk1_gunsmoke", 1.03f, true)]
        [TestCase("c3103", "c_cyborg_wind_skill_01", "eff_cyborg_sk1_gunsmoke", 1.03f, false)]
        [TestCase("c3104", "c_cyborg_light_skill_01", "eff_cyborg_sk2", .78f, true)]
        [TestCase("c3105", "c_cyborg_dark_skill_01", "eff_cyborg_sk2", .78f, false)]
        [TestCase("c1019", "c_ravi_skill_03", "ravie_sk3_dash", 2.01f, false)]
        [TestCase("c1019", "c_ravi_skill_03", "ravie_sk3_dash", 2.01f, true)]
        [TestCase("c1073", "c_kaweric_skill_01", "kaweric_skeff_sk1_self", .3f, true)]
        [TestCase("c1073", "c_kaweric_skill_01", "kaweric_skeff_back", 1.68f, false)]
        public void ReleaseLayerAlignsWithCaster(string hero, string stage, string layer, float seconds, bool right)
        {
            bool dash = hero == "c1019";
            using var shot = new BattleStageContactTests.Shot(hero, stage, right, 960, dash);
            // 罗菲在 1.967 秒冲出，取冲刺前的起步点。卡威利的出发和回程层都在开场时建立。
            shot.SeekStage(dash ? 1.95f : .01f);
            Vector2 origin = shot.Caster.transform.position;
            if (layer == "kaweric_skeff_back")
            {
                shot.SeekStage(1f);
                var hit = shot.Effect("kaweric_skeff_sk1_attack");
                Assert.That(Vector2.Distance(hit.transform.parent.position, shot.Targets.Single().transform.position),
                    Is.LessThan(.1f), "独立命中层须保留目标位置");
            }
            shot.SeekStage(seconds);
            var effect = shot.Effect(layer);
            Assert.That(effect.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0), layer);
            Vector2 actual = effect.bounds.center;
            Vector2 expected = origin;
            if (hero.StartsWith("c31", StringComparison.Ordinal))
            {
                Assert.That(shot.Model.TryGetBoneSkeletonPosition("weapon_l", out var left), Is.True);
                Assert.That(shot.Model.TryGetBoneSkeletonPosition("weapon_r", out var rightGun), Is.True);
                expected = new[] { left, rightGun }
                    .Select(point => (Vector2)shot.Model.Root.transform.TransformPoint(point))
                    .OrderBy(point => Vector2.Distance(actual, point)).First();
            }
            float delta = Vector2.Distance(actual, expected);
            float target = shot.Targets.Min(t => Vector2.Distance(actual, t.transform.position));
            string sample = $"{hero} {layer} t={seconds:F2} origin={origin} effect={actual} reference={expected} " +
                $"distance={delta:F3} nearestOpponent={target:F3}";
            TestContext.WriteLine(sample);
            Assert.That(delta, Is.LessThan(target), sample);
            Assert.That(Vector2.Distance(effect.transform.parent.position, origin), Is.LessThan(.1f), sample);
        }

        // 参数为镜像方向、目标角色、施法者、技能图、图层、预期躯干骨骼与原始纵向偏移。返回 void。
        // 科尔布思的 hit 在武器前方，席可没有 hit。塔玛林尔在有 center 的角色身上仍保留原挂点。
        [TestCase(false, "c1012", "c1112", "c_politis_skill_01", "poli_skeff_sk1_doll2", "target", -.8f)]
        [TestCase(true, "c1004", "c1112", "c_politis_skill_01", "poli_skeff_sk1_doll2", "target", -.8f)]
        [TestCase(false, "c1001", "c1067", "c_tamarinne_skill_01_1", "tamarinne_t_sk1eff_target_b", "target", 0f)]
        [TestCase(true, "c1012", "c1067", "c_tamarinne_skill_01_1", "tamarinne_t_sk1eff_target_b", "center", 0f)]
        public void OpeningTargetLayerUsesBodyAnchor(bool right, string victim, string hero, string stage,
            string layer, string bone, float offsetY)
        {
            using var shot = new BattleStageContactTests.Shot(hero, stage, right, 960, targetId: victim);
            shot.SeekStage(.01f);
            var target = shot.Targets.Single();
            var args = new object[] { bone, Vector3.zero };
            Assert.That(target.GetType().GetMethod("TryGetPresentationAnchor", Private).Invoke(target, args), Is.True);
            Vector3 expected = (Vector3)args[1] + Vector3.up * offsetY;
            var effect = shot.World.GetComponentsInChildren<MeshRenderer>(true)
                .Single(r => r.name == global::AstralOath.Client.Core.NodeLabel.Format(layer));
            Assert.That(Vector2.Distance(effect.transform.parent.position, expected), Is.LessThan(.05f),
                $"{victim} {bone} {expected} / {effect.transform.parent.position}");
        }

        // hero、stage 和秒数选定已施放技能，source 和 unavailable 是不应落到脚下的特效及挂点。返回 void。
        [TestCase("c1015", "c_baal_skill_02", 1.2f, "baalcezanne_skill2.cfx", "0")]
        [TestCase("c2015", "c_baal_m_skill_02", 1.2f, "baalcezanne_skill2.cfx", "0")]
        [TestCase("c4071", "c_banshee_fire_c_skill_03", 1.1f, "banshee_fire_c_skill3_1_target.cfx", "center")]
        [TestCase("c4071", "c_banshee_fire_c_skill_03", 2.67f, "banshee_fire_c_skill3_2_target.cfx", "center")]
        public void TargetLayerResolvesMissingBone(string hero, string stage, float seconds, string source,
            string unavailable)
        {
            using var shot = new BattleStageContactTests.Shot(hero, stage, false, 960, targetId: "c1001");
            shot.SeekStage(seconds);
            Assert.That(shot.World.GetComponentsInChildren<Transform>(true).Any(t =>
                t.name == global::AstralOath.Client.Core.NodeLabel.Format("Skill CFX " + source)), Is.True, source);
            Assert.That(shot.Notes.Where(n => n.Contains(source) && n.Contains($"locationParam '{unavailable}'")), Is.Empty);
        }

        // hero、stage、guid 读取正式演出节点，count 为实际受击者数，perRecipient 区分逐人特效与施法或全景。
        // 返回 void，检查最终生成的每个特效实例及其位置，避免误复制施法层。
        // 暗安洁莉卡的施法者轨迹和首段前后层共享 6 个平移关键帧，选择其他队友不能改写施法原点。
        [TestCase("c2062", "c_angelica_m_skill_03", 7, 4, false)]
        [TestCase("c1112", "c_politis_skill_01", 1, 1, false)]
        [TestCase("c1073", "c_kaweric_skill_02", 1, 1, false)]
        [TestCase("c1105", "c_elphelt_skill_01", 2, 1, false)]
        [TestCase("c1107", "c_kizunaai_skill_01", 2, 1, false)]
        [TestCase("c2004", "c_silk_m_skill_03", 12, 1, false)]
        [TestCase("c1042", "c_tywin_skill_03", 8, 4, false)]
        [TestCase("c3071", "m_banshee_fire_skill_02", 4, 1, false)]
        [TestCase("c4071", "c_banshee_fire_c_skill_02", 6, 1, false)]
        [TestCase("c3102", "c_cyborg_ice_skill_02", 10, 4, false)]
        [TestCase("c3104", "c_cyborg_light_skill_02", 8, 1, false)]
        [TestCase("c1015", "c_baal_skill_01", 8, 2, false)]
        [TestCase("c1015", "c_baal_skill_01", 9, 2, false)]
        [TestCase("c1015", "c_baal_skill_02", 5, 4, false)]
        [TestCase("c1015", "c_baal_skill_02", 6, 4, false)]
        [TestCase("c2015", "c_baal_m_skill_01", 5, 1, false)]
        [TestCase("c2015", "c_baal_m_skill_01", 8, 1, false)]
        [TestCase("c2015", "c_baal_m_skill_02", 13, 4, false)]
        [TestCase("c2015", "c_baal_m_skill_02", 14, 4, false)]
        [TestCase("c1050", "c_tenebria_skill_01", 8, 2, true)]
        [TestCase("c1050", "c_tenebria_skill_01", 8, 1, true)]
        [TestCase("c2050", "c_tenebria_m_skill_01", 8, 2, true)]
        [TestCase("c2050", "c_tenebria_m_skill_01", 8, 1, true)]
        [TestCase("c1007", "c_wilderd_skill_01", 5, 2, true)]
        [TestCase("c2007", "c_wilderd_m_skill_01", 11, 2, true)]
        [TestCase("c1007", "c_wilderd_skill_01", 4, 2, false)]
        [TestCase("c2007", "c_wilderd_m_skill_01", 8, 2, false)]
        [TestCase("c1005", "c_mercedes_skill_01", 3, 2, true)]
        [TestCase("c2005", "c_mercedes_m_skill_01", 11, 2, true)]
        [TestCase("c1015", "c_baal_skill_01", 6, 2, true)]
        [TestCase("c2010", "c_jerato_m_skill_01", 5, 2, true)]
        [TestCase("c1082", "c_luluka_skill_03", 30, 3, true)]
        [TestCase("c1110", "c_flan_skill_03", 25, 4, true)]
        [TestCase("c1110", "c_flan_skill_03", 4, 4, false)]
        [TestCase("c1050", "c_tenebria_skill_02", 11, 3, false)]
        public void TargetEffectsMatchDirectRecipientsAndCasterEffectsStaySingle(string hero, string stage, int guid,
            int count, bool perRecipient)
        {
            string path = $"Assets/Game/Modules/CharacterPresentation/Res/Characters/{hero}/Configs/stagept/{stage}.graph.json";
            var graph = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(path).text);
            var node = graph["source"]["entities"].OfType<JObject>().Single(row => (int)row["guid"] == guid);
            Assert.That((string)node["etty"], Is.EqualTo("EFFECT"));
            // 固定骨骼和材质，只测试该节点的接收者分发。无骨骼的演员以自身原点代替挂点。
            node.Remove("locationParam");
            CreateSynthetic("3.8.99");
            runtime.GetField("currentPresentationId", Private).SetValue(playback, stage);
            var documents = (Dictionary<string, JObject>)runtime.GetProperty("documents", Private).GetValue(playback);
            documents.Add("effect/" + (string)node["source"],
                JObject.Parse(@"{'primitive':[{'format':'spine','source':'fixture','ani':'animation'}]}"));
            var actorType = Type.GetType(Module + ".BattlePreviewActor, " + Module, true);
            Component Actor(float x)
            {
                var go = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Actor"));
                go.transform.SetParent(root.transform, false);
                go.transform.position = Vector3.right * x;
                return go.AddComponent(actorType);
            }
            runtime.GetField("caster", Private).SetValue(playback, Actor(-4));
            var recipients = Array.CreateInstance(actorType, count);
            for (int i = 0; i < count; i++) recipients.SetValue(Actor(2 + i), i);
            runtime.GetMethod("Effect", Private).Invoke(playback, new object[] { node, recipients.GetValue(0), recipients });
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .1f });
            var positions = root.GetComponentsInChildren<MeshFilter>()
                .Where(mesh => mesh.name == global::AstralOath.Client.Core.NodeLabel.Format("fixture"))
                .Select(mesh => mesh.transform.parent.position.x).ToArray();
            // 卡麦萝兹在自身左侧 70 像素施法，沿用演出节点的原始偏移。
            float singleX = ((int?)node["location"] == 42 ? 3f : -4f) + ((float?)node["x"] ?? 0f) * .01f;
            var expected = perRecipient ? Enumerable.Range(2, count).Select(x => (float)x).ToArray() : new[] { singleX };
            Assert.That(positions, Is.EquivalentTo(expected));
        }

        // 对照组仅在内存中将目标节点设为主目标挂点 5，重现修正前位置 12 的单人行为。正式组保留原图和全部受术者。
        [TestCase("c1050", "c_tenebria_skill_01", 8, "tenebria_skill_01_target_front", 2)]
        [TestCase("c1007", "c_wilderd_skill_01", 5, "wildred_sk1_target", 2)]
        [TestCase("c1110", "c_flan_skill_03", 25, "flan_skill_03_target_pil", 4)]
        public void RecipientLayersRenderOnTheSelectedActors(string hero, string stage, int guid, string layer, int count)
        {
            string path = $"Assets/Game/Modules/CharacterPresentation/Res/Characters/{hero}/Configs/stagept/{stage}.graph.json";
            var graph = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(path).text);
            var node = graph["source"]["entities"].OfType<JObject>().Single(row => (int)row["guid"] == guid);
            Assert.That((int)node["location"], Is.EqualTo(12));
            foreach (bool control in new[] { true, false })
            {
                node["location"] = control ? 5 : 12;
                using var shot = new BattleStageContactTests.Shot(hero, stage, false, 960, count == 4,
                    targetTwo: count == 2, graphJson: graph.ToString());
                Assert.That(shot.Targets.Length, Is.EqualTo(count));
                int seen = 0;
                for (int i = 0; i < 100 && seen < 14; i++)
                {
                    shot.SeekStage(i * .1f);
                    var copies = shot.World.GetComponentsInChildren<MeshRenderer>()
                        .Where(r => r.enabled && r.name == global::AstralOath.Client.Core.NodeLabel.Format(layer)).ToArray();
                    if (copies.Length == 0)
                    {
                        if (seen > 0) break;
                        continue;
                    }
                    Assert.That(copies.Length, Is.EqualTo(control ? 1 : count));
                    Assert.That(copies.Select(r => r.transform.position).Distinct().Count(), Is.EqualTo(copies.Length));
                    shot.Capture(hero + (control ? "Primary" : "Recipients"), i);
                    seen++;
                }
                Assert.That(seen, Is.Positive, "未检测到目标特效 " + layer);
            }
        }

        // right 指定镜像阵营，width 指定 540 高度的视窗宽度。返回 void，逐帧检查天空图块，排除前景火花和光效的包围盒。
        [TestCase(false, 960), TestCase(true, 960)]
        [TestCase(false, 1260), TestCase(true, 1260)]
        public void AlenciaSkyCoversTheLateThirdSkillShot(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c1100", "c_alensia_skill_03", right, width, true);
            var atlas = new Vector2(255, 1436);
            var sky = new Rect(2, 2, 238, 515); // bg_sky_alen 在图集中旋转了 90 度。
            int samples = 0;
            float margin = float.PositiveInfinity;
            float cloudMargin = float.PositiveInfinity;
            var cloudAtlas = new Vector2(983, 1393);
            var clouds = new[] { new Rect(2, 2, 341, 239), new Rect(666, 2, 288, 239),
                new Rect(345, 2, 319, 239), new Rect(104, 1023, 199, 239) };
            for (int i = 0; i <= 66; i++)
            {
                float t = 3.4f + i / 60f;
                shot.SeekStage(t);
                var layer = shot.World.GetComponentsInChildren<MeshRenderer>()
                    .FirstOrDefault(r => r.enabled && r.name == global::AstralOath.Client.Core.NodeLabel.Format("alencia_sk3_2eff_b"));
                if (!layer) continue;
                var corners = shot.AtlasCorners(layer.transform, atlas, sky);
                if (corners.Length == 0) continue;
                Assert.That(corners.Length, Is.EqualTo(4));
                float left = corners.Min(p => p.x), rightEdge = corners.Max(p => p.x);
                float bottom = corners.Min(p => p.y), top = corners.Max(p => p.y);
                margin = Mathf.Min(margin, Mathf.Min(-left, rightEdge - 1), Mathf.Min(-bottom, top - 1));
                var foreground = shot.Effect("alencia_sk3_2eff_f").transform;
                for (int j = 0; j < clouds.Length; j++)
                {
                    // 前层 4、5 组各两块变形云，逐块检查朝向视窗外部的边界。第 5 组在 2.1 秒已透明。
                    if (j >= 2 && samples >= 12) break;
                    var part = shot.AtlasCorners(foreground, cloudAtlas, clouds[j]);
                    Assert.That(part, Is.Not.Empty);
                    float xMin = part.Min(p => p.x), xMax = part.Max(p => p.x);
                    float yMin = part.Min(p => p.y), yMax = part.Max(p => p.y);
                    if (samples % 6 == 0)
                        TestContext.WriteLine($"Cloud {j} {t:F3}s [{xMin:F3},{xMax:F3}] [{yMin:F3},{yMax:F3}]");
                    bool onLeft = (j % 2 == 0) != right;
                    cloudMargin = Mathf.Min(cloudMargin, onLeft ? -xMin : xMax - 1f, -yMin);
                    if (j == 0)
                    {
                        // 左半层向右下旋转至 0.81°，只看最上方顶点会遗漏斜边露出的细缝。
                        var seam = shot.AtlasCorners(foreground, cloudAtlas, new Rect(2, 2, 341, .1f));
                        cloudMargin = Mathf.Min(cloudMargin, seam.Min(p => p.y) - 1f);
                    }
                }
                if (samples % 6 == 0)
                {
                    TestContext.WriteLine($"Sky {t:F3}s bounds [{left:F3},{rightEdge:F3}] [{bottom:F3},{top:F3}]");
                    if (!right) shot.Capture("AlenciaSky" + width, i);
                }
                samples++;
            }
            Assert.That(samples, Is.GreaterThanOrEqualTo(25), "未采集到完整天空段");
            Assert.That(margin, Is.GreaterThanOrEqualTo(-.001f), "天空贴图边缘进入画面");
            Assert.That(cloudMargin, Is.GreaterThanOrEqualTo(-.001f), "云层贴图边缘进入画面");
        }

        // right 指定镜像方向，width 为 540 高视窗的宽度。返回 void，分别断言龙首、龙爪段的可见底图覆盖范围。
        [TestCase(false, 960), TestCase(true, 960)]
        [TestCase(false, 1260), TestCase(true, 1260)]
        public void MortBackgroundCoversBothDragonShots(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c1104", "c_mort_skill_03", right, width, true);
            var names = new[] { "mort_skeff_sk3_1_bg", "mort_skeff_sk3_2_bg" };
            var atlas = new[] { new Vector2(1700, 483), new Vector2(1034, 566) };
            var region = new[] { new Rect(2, 2, 1029, 475), new Rect(2, 2, 1030, 562) };
            var samples = new int[2];
            float margin = float.PositiveInfinity;
            for (int i = 0; i <= 110; i++)
            {
                float t = 3f + i / 20f;
                shot.Seek(t);
                var layers = shot.World.GetComponentsInChildren<MeshRenderer>();
                for (int j = 0; j < names.Length; j++)
                {
                    var layer = layers.FirstOrDefault(r => r.enabled &&
                        r.name == global::AstralOath.Client.Core.NodeLabel.Format(names[j]));
                    if (!layer) continue;
                    var corners = shot.AtlasCorners(layer.transform, atlas[j], region[j]);
                    if (corners.Length == 0) continue;
                    Assert.That(corners.Length, Is.EqualTo(j == 0 ? 12 : 4), "第一段为沿两侧分片的变形网格");
                    float left = corners.Min(p => p.x), rightEdge = corners.Max(p => p.x);
                    float bottom = corners.Min(p => p.y), top = corners.Max(p => p.y);
                    margin = Mathf.Min(margin, Mathf.Min(-left, rightEdge - 1), Mathf.Min(-bottom, top - 1));
                    if (samples[j]++ % 8 != 0) continue;
                    TestContext.WriteLine($"{names[j]} {t:F3}s [{left:F3},{rightEdge:F3}] [{bottom:F3},{top:F3}]");
                    if (!right) shot.Capture("MortSky" + width, i);
                }
            }
            Assert.That(samples, Has.All.GreaterThan(5), "两个分镜均需采集到底图");
            Assert.That(margin, Is.GreaterThanOrEqualTo(-.001f), "魔勒龙形演出背景露边");
        }

        [TestCase(false, true, 1)]
        [TestCase(true, true, 1)]
        [TestCase(true, false, -1)]
        public void KenLetteringKeepsItsSourceOrientationOnEitherTeam(bool enemy, bool sourceFlag, int expectedSign)
        {
            PrepareKenLettering(enemy, sourceFlag, out var node, out var actor);
            runtime.GetMethod("Effect", Private).Invoke(playback, new object[] { node, actor, Array.CreateInstance(actor.GetType(), 0) });
            runtime.GetMethod("Tick").Invoke(playback, new object[] { 1.2f });
            var mesh = root.GetComponentsInChildren<MeshFilter>().Single(item => item.name == global::AstralOath.Client.Core.NodeLabel.Format("ken_nbg_tx"));
            Assert.That(mesh.sharedMesh.vertexCount, Is.GreaterThan(0));
            Assert.That(Math.Sign(mesh.transform.TransformVector(Vector3.right).x), Is.EqualTo(expectedSign),
                "Ken's authored lettering must keep the same reading direction when the caster is on the right.");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void KenLetteringProjectionDuringSourceZoomPulse(bool confirmedLayer)
        {
            var cameraObject = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Ken pulse camera"));
            owned.Add(cameraObject);
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5.4f;
            camera.aspect = 16f / 9f;
            camera.transform.position = Vector3.back * 10f;
            PrepareKenLettering(false, true, out var node, out var actor, camera);
            if (!confirmedLayer) node["location"] = 1;
            actor.transform.position = new Vector3(2.8f, -2f);
            actor.transform.localScale = Vector3.one * .6f;
            var cinematic = runtime.GetField("cinematic", Private).GetValue(playback);
            var stage = cinematic.GetType();
            stage.GetMethod("Begin").Invoke(cinematic, new object[] { actor.transform, new[] { actor.transform }, false });
            var graph = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1047/Configs/stagept/c_ken_skill_03.graph.json").text);
            var nodes = graph["source"]["entities"].OfType<JObject>().ToDictionary(n => (int)n["guid"]);
            stage.GetMethod("Play").Invoke(cinematic, new object[] { nodes[19] });
            stage.GetMethod("Play").Invoke(cinematic, new object[] { nodes[20] });
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .2f });
            runtime.GetMethod("Effect", Private).Invoke(playback, new object[] { node, actor, Array.CreateInstance(actor.GetType(), 0) });
            runtime.GetMethod("Tick").Invoke(playback, new object[] { 1.2f });
            var mesh = root.GetComponentsInChildren<MeshFilter>().Single(item => item.name == global::AstralOath.Client.Core.NodeLabel.Format("ken_nbg_tx"));
            var vertex = Array.FindIndex(mesh.sharedMesh.colors32, c => c.a > 200);
            Assert.That(vertex, Is.GreaterThanOrEqualTo(0));
            Vector2 Project() => camera.WorldToViewportPoint(mesh.transform.TransformPoint(mesh.sharedMesh.vertices[vertex]));
            float Width() => Mathf.Abs(camera.WorldToViewportPoint(mesh.transform.TransformPoint(Vector3.right * 100f)).x -
                camera.WorldToViewportPoint(mesh.transform.position).x);
            float originalWidth = Width();
            var originalVertex = Project();
            Assert.That(camera.orthographicSize, Is.EqualTo(9f).Within(.001f));
            float referenceSize = confirmedLayer ? 5.4f : camera.orthographicSize;
            Assert.That(originalWidth, Is.EqualTo(100f * (float)node["scale"] * .6f /
                (2f * referenceSize * camera.aspect)).Within(.0001f));
            foreach (int id in new[] { 22, 23 })
            {
                stage.GetMethod("Play").Invoke(cinematic, new object[] { nodes[id] });
                runtime.GetMethod("Tick").Invoke(playback, new object[] { .05f });
                Assert.That(camera.orthographicSize, Is.EqualTo(5.4f / (id == 22 ? .65f : .6f)).Within(.001f));
                float expectedRatio = !confirmedLayer && id == 22 ? .65f / .6f : 1f;
                Assert.That(Width() / originalWidth, Is.EqualTo(expectedRatio).Within(.0001f));
                if (confirmedLayer)
                    Assert.That(Vector2.Distance(Project(), originalVertex), Is.LessThan(.0002f));
            }
        }

        private void PrepareKenLettering(bool enemy, bool sourceFlag, out JObject node, out Component actor,
            Camera camera = null)
        {
            const string prefix = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1047/";
            const string source = "ken_nbg_tx";
            var graph = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(prefix +
                "Configs/stagept/c_ken_skill_03.graph.json").text);
            node = graph["source"]["entities"].OfType<JObject>().Single(n => (int)n["guid"] == 18);
            Assert.That((bool)node["disableAutoFlipX"], Is.True);
            if (!sourceFlag) node.Remove("disableAutoFlipX");
            Create(source, AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Animations/effect/" + source + ".spine.json"),
                AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Atlas/effect/" + source + ".atlas.txt"),
                AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "Textures/effect/ken_nbgeff.png"), "ken_nbgeff.sct",
                camera: camera, importScale: .01f);
            var documents = (Dictionary<string, JObject>)runtime.GetProperty("documents", Private).GetValue(playback);
            documents.Add("effect/ken_skill_03_tx.cfx", JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(prefix +
                "Effects/effect/ken_skill_03_tx.cfx.json").text));
            var actorType = Type.GetType(Module + ".BattlePreviewActor, " + Module, true);
            var actorObject = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Actor"));
            actorObject.transform.SetParent(root.transform, false);
            actor = actorObject.AddComponent(actorType);
            actorType.GetField("faceLeft", Private).SetValue(actor, enemy);
            runtime.GetField("caster", Private).SetValue(playback, actor);
        }

        [TestCase("c1060", "c_schniel_skill_02", "schniel_skeff_sk2_3_ground_glow", 9, -1.7f, false)]
        [TestCase("c1060", "c_schniel_skill_02", "schniel_skeff_sk2_3_ground_glow", 9, -1.7f, true)]
        [TestCase("c1088", "c_vivian_skill_03", "vivian_skeff_sk3_ph3_f_1", 4, -1f, false)]
        [TestCase("c1088", "c_vivian_skill_03", "vivian_skeff_sk3_ph3_f_1", 4, -1f, true)]
        public void FormationEffectDrawsOneVisibleLayerAtTheAlliedCenter(string hero, string graphName,
            string source, int layerCount, float expectedY, bool enemy)
        {
            string prefix = $"Assets/Game/Modules/CharacterPresentation/Res/Characters/{hero}/";
            var graph = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(prefix +
                $"Configs/stagept/{graphName}.graph.json").text);
            var node = graph["source"]["entities"].OfType<JObject>()
                .Single(n => (string)n["etty"] == "EFFECT" && (int?)n["location"] == 32);
            string cfxPath = "effect/" + (string)node["source"];
            var cfx = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(prefix +
                "Effects/" + cfxPath + ".json").text);
            Assert.That(cfx["primitive"].Count(), Is.EqualTo(layerCount));
            var layer = cfx["primitive"].Single(n => (string)n["source"] == source);
            cfx["primitive"] = new JArray(layer.DeepClone());
            Create(source, AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Animations/effect/" + source + ".spine.json"),
                AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Atlas/effect/" + source + ".atlas.txt"),
                AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "Textures/effect/" + source + ".png"), source + ".sct",
                importScale:.01f);
            ((Dictionary<string, JObject>)runtime.GetProperty("documents", Private).GetValue(playback))
                .Add(cfxPath, cfx);
            var actors = Type.GetType(Module + ".BattlePreviewActor, " + Module, true);
            float facing = enemy ? -1f : 1f;
            Component Actor(float x, float y, bool otherTeam)
            {
                var go = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Actor"));
                go.transform.SetParent(root.transform,false);
                go.transform.position = new Vector3(x*facing,y,0f);
                var unit = go.AddComponent(actors);
                actors.GetField("faceLeft",Private).SetValue(unit, otherTeam != enemy);
                return unit;
            }
            var caster = Actor(-2,-3,false);
            var groupMembers = new[] { caster, Actor(-4,-1,false), Actor(-6,1,false), Actor(-8,-1,false) };
            var opponent = Actor(4,0,true);
            var inactive = Actor(20,0,false);
            inactive.gameObject.SetActive(false);
            var defeated = Actor(30,0,false);
            actors.GetField("defeatPose",Private).SetValue(defeated,true);
            var formation = Array.CreateInstance(actors, 7);
            for (int i = 0; i < groupMembers.Length; i++) formation.SetValue(groupMembers[i],i);
            formation.SetValue(opponent,4);
            formation.SetValue(inactive,5);
            formation.SetValue(defeated,6);
            runtime.GetField("participants",Private).SetValue(playback,formation);
            runtime.GetField("caster",Private).SetValue(playback,caster);
            var recipients = Array.CreateInstance(actors,1);
            recipients.SetValue(caster,0);
            runtime.GetMethod("Effect",Private).Invoke(playback,new object[]{node,caster,recipients});
            runtime.GetMethod("Tick").Invoke(playback,new object[]{.666f});
            var layers = root.GetComponentsInChildren<MeshFilter>().Where(m => m.name == global::AstralOath.Client.Core.NodeLabel.Format(source)).ToArray();
            Assert.That(layers.Length, Is.EqualTo(1));
            Assert.That(layers[0].sharedMesh.colors32.Any(c => c.a > 0), Is.True);
            Assert.That(layers[0].transform.parent.position.x, Is.EqualTo(-5f * facing).Within(.001f));
            Assert.That(layers[0].transform.parent.position.y, Is.EqualTo(expectedY).Within(.001f));
        }

        [TestCase(false, true)]
        [TestCase(true, true)]
        [TestCase(false, false)]
        public void CerisePlacesHerOpeningMagicCircleAtHerOwnCast(bool mirrored, bool paired)
        {
            const string directory = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1081/";
            const string layer = "ceris_sk3_1eff_b";
            var graph = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(directory + "Configs/stagept/c_ceris_skill_03.graph.json").text);
            var node = graph["source"]["entities"].OfType<JObject>().Single(row => (int)row["guid"] == 21);
            if (!paired) graph["source"]["connections"].Single(edge => (int)edge["to"] == 22)["delay"] = 100;
            var cfx = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(directory + "Effects/effect/ceris_skill_03_01.cfx.json").text);
            cfx["primitive"] = new JArray(cfx["primitive"].Single(row => (string)row["source"] == layer).DeepClone());
            Create(layer, AssetDatabase.LoadAssetAtPath<TextAsset>(directory + "Animations/effect/" + layer + ".spine.json"),
                AssetDatabase.LoadAssetAtPath<TextAsset>(directory + "Atlas/effect/" + layer + ".atlas.txt"),
                AssetDatabase.LoadAssetAtPath<Texture2D>(directory + "Textures/effect/" + layer + ".png"), layer + ".sct", importScale: .01f);
            ((Dictionary<string, JObject>)runtime.GetProperty("documents", Private).GetValue(playback)).Add("effect/ceris_skill_03_01.cfx", cfx);
            var actorType = Type.GetType(Module + ".BattlePreviewActor, " + Module, true);
            Component Actor(bool caster)
            {
                var go = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(caster ? "Caster" : "Opponent"));
                go.transform.SetParent(root.transform, false);
                go.transform.position = Vector3.right * (caster == mirrored ? 4 : -4);
                var actor = go.AddComponent(actorType);
                actorType.GetField("faceLeft", Private).SetValue(actor, caster == mirrored);
                return actor;
            }
            var source = Actor(true);
            var target = Actor(false);
            runtime.GetField("caster", Private).SetValue(playback, source);
            var recipients = Array.CreateInstance(actorType, 1);
            recipients.SetValue(target, 0);
            runtime.GetMethod("Effect", Private).Invoke(playback, new object[] { node, target, recipients });
            runtime.GetMethod("Tick").Invoke(playback, new object[] { 1.6f });
            var circle = root.GetComponentsInChildren<MeshFilter>().Single(item => item.name == global::AstralOath.Client.Core.NodeLabel.Format(layer));
            Assert.That(circle.sharedMesh.vertexCount, Is.GreaterThan(0));
            Assert.That(circle.transform.parent.position.x, Is.EqualTo((paired ? source : target).transform.position.x).Within(.001f));
        }

        [Test]
        public void TenebriaDomeDrawsTheSameVisibleSourceVerticesInFourQuadrants()
        {
            const string prefix = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1050/";
            const string source = "tenebria_skill_03_up_doom_L";
            var cfx = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Effects/effect/tenebria_skill_03.cfx.json").text);
            var parts = cfx["primitive"].OfType<JObject>().Where(part => (string)part["source"] == source).ToArray();
            Assert.That(parts.Length, Is.EqualTo(4));
            Create(source, AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Animations/effect/" + source + ".spine.json"),
                AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Atlas/effect/" + source + ".atlas.txt"),
                AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "Textures/effect/" + source + ".png"), source + ".sct");
            var meshes = new List<MeshFilter>();
            for (int index = 0; index < parts.Length; index++)
            {
                var parsed = (JObject)runtime.GetMethod("ReadPrimitive", Private).Invoke(playback, new object[] { parts[index] });
                Assert.That(parsed, Is.Not.Null, "Missing source layer " + index);
                string label = "dome" + index;
                runtime.GetMethod("Spawn", Private).Invoke(playback, new object[] { "effect/" + label, parsed,
                    (Func<Vector3>)(() => Vector3.zero), null, 1f, Vector2.zero, 1f, false, null, false, false, false, null });
                meshes.Add(root.GetComponentsInChildren<Transform>().Single(item => item.name == global::AstralOath.Client.Core.NodeLabel.Format("Skill CFX " + label)).GetComponentInChildren<MeshFilter>());
            }
            runtime.GetMethod("Tick").Invoke(playback, new object[] { 2.55f });
            var mesh = meshes[0].sharedMesh;
            var colors = mesh.colors32;
            var vertices = mesh.vertices;
            int vertex = Array.FindIndex(colors, color => color.a > 0);
            Assert.That(vertex, Is.GreaterThanOrEqualTo(0), "The test frame must contain a visible, off-axis source vertex.");
            Vector3 p = meshes[0].transform.TransformPoint(vertices[vertex]);
            Assert.That(Mathf.Min(Mathf.Abs(p.x), Mathf.Abs(p.y)), Is.GreaterThan(1f));
            var signs = new[] { Vector2.one, new Vector2(-1, 1), -Vector2.one, new Vector2(1, -1) };
            for (int i = 0; i < meshes.Count; i++)
            {
                Vector3 world = meshes[i].transform.TransformPoint(meshes[i].sharedMesh.vertices[vertex]);
                Assert.That(world.x, Is.EqualTo(signs[i].x * p.x).Within(.001f));
                Assert.That(world.y, Is.EqualTo(signs[i].y * p.y).Within(.001f));
            }
            var projected = RenderLayerCenters(meshes);
            Assert.That(Mathf.Min(Mathf.Abs(projected[0].x), Mathf.Abs(projected[0].y)), Is.GreaterThan(2f));
            for (int i = 1; i < projected.Length; i++)
            {
                Vector2 expected = Vector2.Scale(projected[0], signs[i]);
                Assert.That(Vector2.Distance(projected[i], expected), Is.LessThan(2f),
                    "Each source layer must produce mirrored visible pixels, including the single-axis windings.");
            }
        }

        private Vector2[] RenderLayerCenters(List<MeshFilter> meshes)
        {
            const int pixels = 256, layer = 29;
            var renders = meshes.Select(mesh => mesh.GetComponent<MeshRenderer>()).ToArray();
            float extent = 1f;
            foreach (var item in renders)
            {
                item.gameObject.layer = layer;
                extent = Mathf.Max(extent, Mathf.Abs(item.bounds.min.x), Mathf.Abs(item.bounds.max.x),
                    Mathf.Abs(item.bounds.min.y), Mathf.Abs(item.bounds.max.y));
                item.enabled = false;
            }
            var cameraObject = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("CFX frame")); cameraObject.transform.SetParent(root.transform, false);
            var camera = cameraObject.AddComponent<Camera>();
            camera.transform.position = new Vector3(0, 0, -20);
            camera.orthographic = true; camera.orthographicSize = 1.05f * extent; camera.aspect = 1f;
            camera.cullingMask = 1 << layer; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            var target = new RenderTexture(pixels, pixels, 24);
            var image = new Texture2D(pixels, pixels, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            var centers = new Vector2[renders.Length];
            try
            {
                camera.targetTexture = target;
                for (int i = 0; i < renders.Length; i++)
                {
                    renders[i].enabled = true;
                    camera.Render(); RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, pixels, pixels), 0, 0);
                    var colors = image.GetPixels32();
                    Vector2 sum = Vector2.zero;
                    int count = 0;
                    for (int j = 0; j < colors.Length; j++)
                    {
                        if (colors[j].r + colors[j].g + colors[j].b < 30) continue;
                        sum += new Vector2(j % pixels, j / pixels); count++;
                    }
                    Assert.That(count, Is.GreaterThan(15), "Source layer " + i + " must contribute visible pixels.");
                    centers[i] = sum / count - Vector2.one * ((pixels - 1f) / 2f);
                    renders[i].enabled = false;
                }
            }
            finally
            {
                camera.targetTexture = null; RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(image); UnityEngine.Object.DestroyImmediate(target);
            }
            return centers;
        }

        [Test]
        public void SezS3BurstAdvancesTenLocalFramesPerStageFrame()
        {
            const string prefix = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1038/Effects/effect/";
            var cfx = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "sez_gaien_skill_03_target.cfx.json").text);
            var parts = cfx["primitive"].OfType<JObject>().Where(part => (string)part["format"] == "particle").ToArray();
            Assert.That(parts.Length, Is.EqualTo(5));
            Assert.That(parts.All(part => (float)part["timeScale"] == 10f), Is.True);
            string source = (string)parts[0]["source"];
            var definition = AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + source + ".particle.json");
            Create(source, definition, particle: true);
            var texture = new Texture2D(2, 2); owned.Add(texture);
            var textures = (Dictionary<string, Texture2D>)runtime.GetProperty("textures", Private).GetValue(playback);
            textures.Add("particle/pati_01.sct", texture);
            var particleRuntime = runtime.Assembly.GetType(Module + ".BattleHudParticles", true);
            var referenceRoot = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Source burst")); referenceRoot.transform.SetParent(root.transform);
            using var reference = (IDisposable)Activator.CreateInstance(particleRuntime, definition, textures,
                referenceRoot.transform, Vector2.zero, .01f, 55);
            particleRuntime.GetMethod("Play").Invoke(reference, null);
            runtime.GetMethod("SpawnParticles", Private).Invoke(playback,
                new object[] { source, parts[0], group.transform, 1f, 55, (Action)(() => { }), false });
            particleRuntime.GetMethod("Tick").Invoke(reference, new object[] { .01f * 10f });
            runtime.GetMethod("Tick").Invoke(playback, new object[] { .01f });
            var expected = referenceRoot.GetComponentInChildren<MeshFilter>().sharedMesh.vertices;
            Assert.That(expected, Is.Not.Empty);
            Assert.That(group.GetComponentInChildren<MeshFilter>().sharedMesh.vertices, Is.EqualTo(expected));
            Assert.That(Duration(parts[0]), Is.EqualTo(.04f).Within(.0001f),
                "The burst's 0.2 ± 0.2s local lifespan occupies at most 40ms of stage time.");
            parts[0]["lifeTime"] = 150;
            Assert.That(Duration(parts[0]), Is.EqualTo(.15f).Within(.0001f));
        }

        [Test]
        public void HasteHitUsesOneAndAHalfTimesLocalSpineTime()
        {
            const string prefix = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1039/";
            var cfx = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Effects/effect/haste_hit.cfx.json").text);
            var part = (JObject)cfx["primitive"][0];
            Assert.That((float)part["timeScale"], Is.EqualTo(1.5f));
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + "Animations/effect/hiteff_dark.spine.json");
            Create((string)part["source"], json);
            var unscaled = (JObject)part.DeepClone();
            unscaled.Remove("timeScale");
            Assert.That(Duration(unscaled), Is.GreaterThan(0f));
            Assert.That(Duration(part), Is.EqualTo(Duration(unscaled) / 1.5f).Within(.0001f));
        }

        private void Create(string source, TextAsset document, TextAsset atlas = null, Texture2D texture = null,
            string pageName = "page.png", bool particle = false, Camera camera = null, float importScale = 1f)
        {
            runtime = Type.GetType(Module + ".BattleSkillPresentation, " + Module, true);
            var assetType = Type.GetType(Module + ".BattleSkillPresentationAsset, " + Module, true);
            root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("CFX selection fixture"));
            group = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("CFX group")); group.transform.SetParent(root.transform, false);
            if (!atlas) { atlas = new TextAsset(SkeletonPlayerTests.Atlas); owned.Add(atlas); }
            if (!texture) { texture = new Texture2D(16, 16); owned.Add(texture); }
            var asset = Activator.CreateInstance(assetType);
            assetType.GetField("source").SetValue(asset, "effect/" + source + (particle ? ".particle" : ".scsp"));
            assetType.GetField("document").SetValue(asset, document);
            assetType.GetField("atlas").SetValue(asset, atlas);
            assetType.GetField("pageNames").SetValue(asset, new[] { pageName });
            assetType.GetField("pages").SetValue(asset, new[] { texture });
            assetType.GetField("scale").SetValue(asset, importScale);
            var assets = Array.CreateInstance(assetType, 1); assets.SetValue(asset, 0);
            playback = (IDisposable)Activator.CreateInstance(runtime,
                new object[] { root.transform, Array.Empty<TextAsset>(), assets, camera, null, null });
            runtime.GetField("currentPresentationId", Private).SetValue(playback, "fixture_skill");
        }

        private float Duration(JObject part) => (float)runtime.GetMethod("PrimitiveDuration", Private).Invoke(playback, new object[] { part });
        private void Spawn(JObject part) => runtime.GetMethod("SpawnSpine", Private).Invoke(playback,
            new object[] { (string)part["source"], part, group.transform, 1f, 55, 1f, (Action)(() => { }), false });
    }
}
