#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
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
    public sealed class B08Move32Tests
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const string Module = "AstralOath.Client.BattleScene";
        GameObject root;
        IDisposable playback;
        Type runtime, actorType;
        Component caster;
        readonly List<Component> allies = new List<Component>();
        readonly List<Component> enemies = new List<Component>();

        [TearDown] public void Cleanup()
        {
            // The motion-only EditMode fixture creates no model or GPU asset. Retire its runtime root first.
            if (playback != null)
            {
                var child = (Transform)runtime.GetField("root", Members).GetValue(playback);
                if (child) Object.DestroyImmediate(child.gameObject);
            }
            playback?.Dispose(); playback = null;
            if (root) Object.DestroyImmediate(root);
            allies.Clear(); enemies.Clear(); caster = null;
        }

        JObject ActualNode()
        {
            var manifest = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json").text);
            string path = (string)manifest["entries"].Single(row => (string)row["source"] == "stagept/c_spear_light_c_skill_03.stg" && (string)row["type"] == "graph")["path"];
            var graph = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(path).text);
            var node = (JObject)graph["source"]["entities"].Single(row => (int)row["guid"] == 30);
            Assert.That((string)node["etty"], Is.EqualTo("MOVE"));
            Assert.That((int)node["location"], Is.EqualTo(32));
            Assert.That((int)node["style"], Is.EqualTo(3));
            Assert.That((float)node["x"], Is.EqualTo(826f));
            Assert.That((float)node["y"], Is.EqualTo(-150f));
            return (JObject)node.DeepClone();
        }

        void Setup(bool mirrored, int targetCount)
        {
            actorType = Type.GetType(Module + ".BattlePreviewActor, " + Module, true);
            runtime = Type.GetType(Module + ".BattleSkillPresentation, " + Module, true);
            var assetType = Type.GetType(Module + ".BattleSkillPresentationAsset, " + Module, true);
            root = new GameObject("Move32Root");
            float side = mirrored ? -1f : 1f;
            Component Actor(float x, float y, bool opponent, string name)
            {
                var slot = new GameObject(name + "Slot"); slot.transform.SetParent(root.transform, false);
                slot.transform.position = new Vector3(x * side, y, 0);
                var go = new GameObject(name); go.transform.SetParent(slot.transform, false);
                var actor = go.AddComponent(actorType);
                actorType.GetField("faceLeft", Members).SetValue(actor, opponent != mirrored);
                return actor;
            }
            caster = Actor(-2, -3, false, "Caster"); allies.Add(caster);
            allies.Add(Actor(-4, -1, false, "AllyA"));
            allies.Add(Actor(-6, 1, false, "AllyB"));
            allies.Add(Actor(-8, -1, false, "AllyC"));
            var inactive = Actor(40, 10, false, "Inactive"); inactive.gameObject.SetActive(false);
            var defeated = Actor(50, 20, false, "Defeated"); actorType.GetField("defeatPose", Members).SetValue(defeated, true);
            for (int index = 0; index < targetCount; index++) enemies.Add(Actor(5 + index * 2, index, true, "Enemy" + index));
            playback = (IDisposable)Activator.CreateInstance(runtime, Members, null,
                new object[] { root.transform, Array.Empty<TextAsset>(), Array.CreateInstance(assetType, 0), null, null, null, null }, CultureInfo.InvariantCulture);
            runtime.GetField("caster", Members).SetValue(playback, caster);
            runtime.GetField("home", Members).SetValue(playback, caster.transform.localPosition);
        }

        void Move(JObject node)
        {
            var targets = Array.CreateInstance(actorType, enemies.Count);
            for (int index = 0; index < enemies.Count; index++) targets.SetValue(enemies[index], index);
            runtime.GetMethod("PlayMove", Members).Invoke(playback,
                new object[] { node, enemies.FirstOrDefault(), targets, 0f });
        }

        string[] Diagnostics() => ((IEnumerable<string>)runtime.GetProperty("EditorDiagnostics", Members).GetValue(playback)).ToArray();

        [TestCase(false, 0)] [TestCase(false, 3)] [TestCase(false, 4)]
        [TestCase(true, 0)] [TestCase(true, 3)] [TestCase(true, 4)]
        public void ActualMove32UsesItsOwnOccupiedFormationRegardlessOfEnemyCount(bool mirrored, int targetCount)
        {
            Setup(mirrored, targetCount);
            Vector3 center = allies.Aggregate(Vector3.zero, (sum, actor) => sum + actor.transform.position) / allies.Count;
            float side = mirrored ? -1f : 1f;
            Vector3 expected = center + new Vector3(8.26f * side, -1.5f, 0);
            Move(ActualNode());
            Assert.That(Vector3.Distance(caster.transform.position, expected), Is.LessThan(.0001f),
                "The node must keep its authored 826/-150 source-pixel offsets and source-facing mirror; target list cannot stand in for its own formation.");
            Assert.That(Diagnostics(), Is.Empty, "The actual MOVE32 must execute, not be silently discarded.");
        }

        [TestCase(false, 0)] [TestCase(false, 3)] [TestCase(false, 4)]
        [TestCase(true, 0)] [TestCase(true, 3)] [TestCase(true, 4)]
        public void SharedSourcePhaseKeepsItsActionOriginAfterAnEarlierMove42(bool mirrored,int targetCount)
        {
            Setup(mirrored,targetCount);
            Vector3 original=allies.Aggregate(Vector3.zero,(sum,actor)=>sum+actor.transform.position)/allies.Count;
            // FullS3 drives Begin and selects the actual source context. This motion-only
            // fixture sets the same context and reuses the real captured caster home.
            runtime.GetField("hasFormationHome",Members).SetValue(playback,true);
            caster.transform.position+=new Vector3(mirrored?-12f:12f,.75f,0);
            Vector3 expected=original+new Vector3(mirrored?-8.26f:8.26f,-1.5f,0);
            Move(ActualNode());
            Assert.That(Vector3.Distance(caster.transform.position,expected),Is.LessThan(.0001f),"Earlier caster displacement must not contaminate the shared action origin.");
            Move(ActualNode());
            Assert.That(Vector3.Distance(caster.transform.position,expected),Is.LessThan(.0001f),"Repeated evaluation must not feed the moved caster back into its own origin.");
            Assert.That(Diagnostics(),Is.Empty);
        }

        [TestCase(false)] [TestCase(true)]
        public void Camera32KeepsRecipientSemanticsUntilExplicitSharedSourceContext(bool mirrored)
        {
            Setup(mirrored,3);
            var stage=runtime.GetField("cinematic",Members).GetValue(playback);var type=stage.GetType();
            type.GetField("caster",Members).SetValue(stage,caster.transform);
            type.GetField("targets",Members).SetValue(stage,enemies.Select(actor=>actor.transform).ToArray());
            type.GetField("originalPosition",Members).SetValue(stage,new Vector3(0,2,-10));
            Vector3 Anchor(int location)=>(Vector3)type.GetMethod("Anchor",Members).Invoke(stage,new object[]{location});
            float Ground(int location)=>(float)type.GetMethod("GroundOffset",Members).Invoke(stage,new object[]{location});
            Vector3 recipients=enemies.Aggregate(Vector3.zero,(sum,actor)=>sum+actor.transform.position)/enemies.Count;
            Assert.That(Anchor(32),Is.EqualTo(recipients),"Other existing CAM32 actions retain the recipient formation.");
            Vector3 original=allies.Aggregate(Vector3.zero,(sum,actor)=>sum+actor.transform.position)/allies.Count;
            type.GetProperty("SharedFormationOrigin",Members).SetValue(stage,(Func<Vector3?>)(()=>original));
            caster.transform.position+=new Vector3(15,5,0);
            Assert.That(Anchor(32),Is.EqualTo(original),"Explicit shared source context must use its original occupied caster formation.");
            Assert.That(Ground(32),Is.EqualTo(2f-original.y).Within(.0001f),"Ground framing must use the same origin as the camera and FX.");
            Assert.That(Anchor(42),Is.EqualTo(recipients),"Other location enums keep their existing recipient semantics.");
            type.GetProperty("SharedFormationOrigin",Members).SetValue(stage,null);
            Assert.That(Anchor(32),Is.EqualTo(recipients),"Clearing the action context restores the existing CAM32 branch.");
        }

        [TestCase(false)] [TestCase(true)]
        public void RealModelEffectsResetAndDisposeDoNotRequireACinematicStage(bool resetFirst)
        {
            Setup(false,3);
            // Use the real production factory and its model-only runtime constructor,
            // as BattlePreviewActor does. A full presentation's stage is not borrowed.
            var effects=runtime.GetMethod("CreateModelEffects",Members).Invoke(playback,new object[]{caster});
            var model=effects.GetType().GetField("runtime",Members).GetValue(effects);
            var effectRoot=(Transform)runtime.GetField("root",Members).GetValue(model);
            Assert.That((bool)runtime.GetField("modelOnly",Members).GetValue(model),Is.True);
            Assert.That(runtime.GetField("cinematic",Members).GetValue(model),Is.Null,"The actual lightweight runtime intentionally has no cinematic.");
            try
            {
                if(resetFirst)
                {
                    Assert.DoesNotThrow(()=>effects.GetType().GetMethod("Reset",Members).Invoke(effects,null),"Real autonomous model Reset must release safely without a stage.");
                    Assert.That(runtime.GetField("caster",Members).GetValue(model),Is.SameAs(caster),"Reset must retain the model owner's actor for its next animation.");
                    Assert.DoesNotThrow(()=>effects.GetType().GetMethod("Reset",Members).Invoke(effects,null),"Repeated model Reset remains safe.");
                }
                Assert.DoesNotThrow(()=>((IDisposable)effects).Dispose(),"Real autonomous model Dispose must release safely without a stage.");
                Assert.That(!effectRoot,Is.True,"Dispose must actually remove the model-effect root.");
                Assert.DoesNotThrow(()=>((IDisposable)effects).Dispose(),"Model Dispose remains idempotent.");
            }
            finally
            {
                // Preserve the original assertion if the RED product throws before its
                // normal cleanup. Never call the same broken Dispose from test teardown.
                if(effectRoot)Object.DestroyImmediate(effectRoot.gameObject);
            }
        }

        [TestCase(false)] [TestCase(true)]
        public void EmptyOwnFormationKeepsTheDiagnosticAndDoesNotInventAnAnchor(bool mirrored)
        {
            Setup(mirrored, 3);
            foreach (var actor in allies) actor.gameObject.SetActive(false);
            Vector3 before = caster.transform.position;
            Move(ActualNode());
            Assert.That(caster.transform.position, Is.EqualTo(before));
            Assert.That(Diagnostics().Any(message => message.EndsWith("Unsupported or unoccupied MOVE location 32", StringComparison.Ordinal)), Is.True);
        }

        [Test] public void AnotherUnsupportedLocationStillReportsItsOwnDiagnostic()
        {
            Setup(false, 3);
            var node = ActualNode(); node["location"] = 97;
            Vector3 before = caster.transform.position;
            Move(node);
            Assert.That(caster.transform.position, Is.EqualTo(before));
            Assert.That(Diagnostics().Any(message => message.EndsWith("Unsupported or unoccupied MOVE location 97", StringComparison.Ordinal)), Is.True);
        }
    }
}
#endif
