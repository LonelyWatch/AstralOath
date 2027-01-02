#if UNITY_EDITOR
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
namespace AstralOath.Client.Tests
{
    public sealed class BattleUnitPresentationIntegrationTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        Scene scene; BattleHudPreview host; BindingMap map;
        [UnitySetUp] public IEnumerator Load()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null; yield return null;
            host = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<BattleHudPreview>()).Single();
            map = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<BindingMap>()).Single(candidate => candidate.name == global::AstralOath.Client.Core.NodeLabel.Format("BattleHud"));
        }
        [UnityTearDown] public IEnumerator Unload() { if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene); }
        [UnityTest]
        public IEnumerator FrostbitePlaysOnlyOnApplicationAtTheSourceTargetBone()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            simulation.GetType().GetMethod("SetPaused").Invoke(simulation, new object[] { true });
            var match = (BattleMatch)simulation.GetType().GetField("match", Private).GetValue(simulation);
            var state = match.Snapshot.GetUnit(match.Snapshot.CurrentActorId);
            var views = (IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation);
            var view = views[state.InstanceId];
            var actor = (BattlePreviewActor)view.GetType().GetProperty("Actor").GetValue(view);
            var body = (Renderer)typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Private).GetValue(actor);
            var effect = (BattleStatusSnapshot)Activator.CreateInstance(typeof(BattleStatusSnapshot), Private, null,
                new object[] { BattleStatusKind.Frostbite, 1, 0 }, null);
            void Call(string method, params object[] args) => view.GetType().GetMethod(method).Invoke(view, args);
            Transform Burst() => body.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Battle frostbite application"));

            var mutableActor = match.GetType().GetField("actor", Private).GetValue(match);
            var statuses = (IList)mutableActor.GetType().GetProperty("Statuses").GetValue(mutableActor);
            statuses.Add(effect);
            var snapshot = (BattleSnapshot)match.GetType().GetMethod("Capture", Private).Invoke(match, null);
            Call("RefreshStatuses", snapshot.GetUnit(state.InstanceId));
            Assert.That(Burst(), Is.Null, "A restored active status must not replay its application.");

            var flowEvent = BattleDualAttackTimingTests.Event(BattleFlowEventKind.StatusApplied, "enemy-1", null, null,
                BattleActionOrigin.Primary, BattleStatusKind.Frostbite, 0, state.InstanceId, statusTurns: 1, statusStrength: 0,
                remainingHealth: null, hitKind: BattleHitKind.None);
            simulation.GetType().GetField("impactSeconds", Private).SetValue(simulation, .5f);
            simulation.GetType().GetMethod("Present", Private).Invoke(simulation, new[] { flowEvent });
            void AdvanceFeedback(float seconds)
            {
                simulation.GetType().GetField("actionElapsed", Private).SetValue(simulation, seconds);
                simulation.GetType().GetMethod("ShowDueFeedback", Private).Invoke(simulation, null);
            }
            AdvanceFeedback(.49f);
            Assert.That(Burst(), Is.Null, "The debuff effect starts at the scheduled impact.");
            AdvanceFeedback(.5f);
            var burst = Burst();
            Assert.That(burst, Is.Not.Null, "A fresh Frostbite event must play its original finite CFX.");
            Call("TickVisual", .18f);
            var renderer = burst.GetComponent<MeshRenderer>();
            Assert.That(renderer.enabled && burst.gameObject.activeInHierarchy, Is.True);
            Assert.That(burst.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.Positive);
            object[] point = { "target", Vector2.zero };
            Assert.That(typeof(BattlePreviewActor).GetMethod("TryGetSkeletonAnchor", Private).Invoke(actor, point), Is.True);
            Assert.That(Vector3.Distance(burst.localPosition, (Vector3)(Vector2)point[1] + new Vector3(-.1f,.3f,0)), Is.LessThan(.001f));
            Assert.That(renderer.sortingOrder, Is.EqualTo(body.sortingOrder+30));
            Capture("frostbite-application", new Vector2Int(1920, 1080));
            Call("TickVisual", 1.64f);
            Assert.That(Burst(), Is.Not.Null, "The source animation lasts 1.8333 seconds.");
            Call("TickVisual", .03f);
            Assert.That(Burst(), Is.Null);
            Call("RefreshStatuses", snapshot.GetUnit(state.InstanceId));
            Assert.That(Burst(), Is.Null);

            Call("ApplyStatus", effect);
            Call("ClearTransientFeedback");
            Call("RefreshStatuses", snapshot.GetUnit(state.InstanceId));
            Assert.That(Burst(), Is.Null, "An online reset discards an in-flight application burst.");
            Call("ApplyStatus", effect);
            Assert.That(Burst(), Is.Not.Null);
            Call("BeginDeath");
            Call("TickVisual", 0f);
            Assert.That(Burst(), Is.Null, "Leaving battle releases an outstanding application effect.");
            yield return null;
        }

        [UnityTest] public IEnumerator RealAnimatedTopDrivesMarkerPositionAndCameraScale()
        {
            var actor = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<BattlePreviewActor>()).Single(x => x.name == global::AstralOath.Client.Core.NodeLabel.Format("Ras [c1001]"));
            var marker = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Allies/01 Front"));
            var frame = (RectTransform)marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("Frame"));
            var camera = map.GetComponentInParent<Canvas>().worldCamera;
            float width = Width(frame, camera);
            Capture("idle");
            actor.transform.position += Vector3.right * 1.5f;
            actor.transform.localScale *= 1.2f; camera.orthographicSize *= .8f;
            // NODE_ANI scales the renderer child rather than its parent actor.
            actor.GetComponentInChildren<MeshRenderer>().transform.localScale *= 1.1f;
            actor.PlayBattleAnimation("attacked");
            for (int i = 0; i < 12; i++)
            {
                yield return null;
                var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
                simulation.GetType().GetMethod("Tick").Invoke(simulation, new object[] { 0f });
                Canvas.ForceUpdateCanvases();
                object[] args = { "top", Vector3.zero };
                Assert.That((bool)typeof(BattlePreviewActor).GetMethod("TryGetPresentationAnchor", Private).Invoke(actor, args), Is.True);
                var target = (Vector2)camera.WorldToScreenPoint((Vector3)args[1]);
                var actual = RectTransformUtility.WorldToScreenPoint(camera, frame.TransformPoint(frame.rect.center));
                Assert.That(Vector2.Distance(actual, target), Is.LessThan(2f), "Status must follow the animated top bone, not the original canvas slot.");
                Assert.That(Width(frame, camera) / width, Is.EqualTo(1.65f).Within(.03f));
                if (i == 11) Capture("moved-scaled-attacked");
            }
        }
        [UnityTest] public IEnumerator DefeatKeepsTheActorForBlackeningAndPauseFreezesTheFade()
        {
            var actor = scene.GetRootGameObjects().Single(x => x.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform
                .Find(global::AstralOath.Client.Core.NodeLabel.Path("Enemies")).GetChild(0).GetComponentInChildren<BattlePreviewActor>();
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var defeat = BattleDualAttackTimingTests.Event(BattleFlowEventKind.UnitDefeated, "ally-1", "c1001.s1", null, BattleActionOrigin.Primary);
            simulation.GetType().GetMethod("Present", Private).Invoke(simulation, new object[] { defeat });
            simulation.GetType().GetMethod("ShowDueFeedback", Private).Invoke(simulation, null);
            Assert.That(actor.gameObject.activeInHierarchy, Is.True, "Accepted defeat starts a visual lifecycle; it cannot immediately deactivate the actor.");
            var tick = simulation.GetType().GetMethod("Tick");
            var profile = actor.GetComponent<BattleActorStatusTemplate>().Profile;
            tick.Invoke(simulation, new object[] { profile.DeathDarkenSeconds / 2f });
            var body = typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Private);
            var renderer = (Renderer)body.GetValue(actor);
            var block = new MaterialPropertyBlock(); renderer.GetPropertyBlock(block);
            float shade = block.GetFloat("_PresentationBrightness");
            Assert.That(shade, Is.InRange(.001f, .999f));
            host.PauseBattle();
            tick.Invoke(simulation, new object[] { .15f });
            renderer.GetPropertyBlock(block); Assert.That(block.GetFloat("_PresentationBrightness"), Is.EqualTo(shade).Within(.01f));
            host.ResumeBattle();
            tick.Invoke(simulation, new object[] { profile.DeathDarkenSeconds / 2f + profile.DeathHoldSeconds + profile.DeathFadeSeconds / 2f });
            renderer.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_PresentationOpacity"), Is.LessThan(1f), "The body fades after blackening.");
            host.RestartBattle(); yield return null;
            Assert.That(actor.gameObject.activeInHierarchy, Is.True);
            renderer = (Renderer)body.GetValue(actor); renderer.GetPropertyBlock(block);
            Assert.That(!block.HasFloat(Shader.PropertyToID("_PresentationOpacity")) || block.GetFloat("_PresentationOpacity") == 1f, Is.True);
        }
        [UnityTest] public IEnumerator DefeatPreservesAnExistingSkillKnockdownAndReleasesItOnRevival()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var victim = ((IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation))["enemy-1"];
            var actor = (BattlePreviewActor)victim.GetType().GetProperty("Actor").GetValue(victim);
            var player = (AstralOath.Client.Skeletons.ISkeletonPlayer)typeof(BattlePreviewActor)
                .GetField("player", Private).GetValue(actor);
            Assert.That(actor.PlayBattleAnimation("knock_down"), Is.GreaterThan(.3f));
            player.Tick(.08f);
            victim.GetType().GetMethod("BeginDeath").Invoke(victim, null);
            victim.GetType().GetMethod("TickVisual").Invoke(victim, new object[] { .2f });
            Assert.That(player.CurrentAnimation, Is.EqualTo("knock_down"));
            Assert.That(player.Time, Is.EqualTo(.28f).Within(.001f));
            victim.GetType().GetMethod("Show").Invoke(victim, new object[] { true });
            Assert.That(player.CurrentAnimation, Is.Not.EqualTo("knock_down").And.Not.EqualTo("groggy"));
            yield break;
        }

        [UnityTest] public IEnumerator DefeatWaitsForTheForegroundFlashThenDarkensAndFadesInView()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            simulation.GetType().GetMethod("SetPaused").Invoke(simulation, new object[] { true });
            var views = (IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation);
            var victim = views["enemy-1"];
            var actor = (BattlePreviewActor)victim.GetType().GetProperty("Actor").GetValue(victim);
            var body = (Renderer)typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Private).GetValue(actor);
            var presentation = simulation.GetType().GetField("skillPresentation", Private).GetValue(simulation);
            var stage = (BattleCinematicStage)presentation.GetType().GetField("cinematic", Private).GetValue(presentation);
            var props = new MaterialPropertyBlock();
            void Tick(float seconds)
            {
                simulation.GetType().GetMethod("AdvancePresentation", Private).Invoke(simulation, new object[] { seconds });
                body.GetPropertyBlock(props);
            }
            // Full-screen foreground DARK covers the terminal hit for longer than the entire death.
            stage.Begin(actor.transform, Array.Empty<Transform>(), false);
            stage.Play(new Newtonsoft.Json.Linq.JObject
            {
                ["etty"] = "DARK", ["color"] = "255,255,255,255", ["globalZ"] = 1, ["duration"] = 1000
            });
            victim.GetType().GetMethod("SetHealth").Invoke(victim, new object[] { 0L, 1000 });
            actor.PlayBattleAnimation("attacked");
            victim.GetType().GetMethod("BeginDeath").Invoke(victim, null);
            victim.GetType().GetMethod("Show").Invoke(victim, new object[] { false });
            Tick(.8f);
            Assert.That(props.GetFloat("_PresentationBrightness"), Is.EqualTo(1f));
            Assert.That(props.GetFloat("_PresentationOpacity"), Is.EqualTo(1f));
            stage.Reset();
            var size = new Vector2Int(1280, 720);
            Capture("defeat-after-flash-000", size);
            Tick(.1f);
            Assert.That(props.GetFloat("_PresentationBrightness"), Is.InRange(.01f, .95f));
            Capture("defeat-after-flash-010", size);
            Tick(.15f);
            Capture("defeat-after-flash-025", size);
            var player = (AstralOath.Client.Skeletons.ISkeletonPlayer)typeof(BattlePreviewActor)
                .GetField("player", Private).GetValue(actor);
            string reaction = player.CurrentAnimation;
            float reactionTime = player.Time;
            float midReaction = props.GetFloat("_PresentationBrightness");
            Tick(.23f);
            Capture("defeat-after-flash-048", size);
            float darkness = props.GetFloat("_PresentationBrightness");
            float silhouetteTime = player.Time;
            float hold = props.GetFloat("_PresentationOpacity");
            Tick(.12f);
            Capture("defeat-after-flash-060", size);
            Tick(.08f);
            Capture("defeat-after-flash-068", size);
            float fading = props.GetFloat("_PresentationOpacity");
            Tick(.22f);
            Capture("defeat-after-flash-090", size);
            Assert.That(reaction, Is.EqualTo("groggy"), "Fatal damage leaves a standing, slumped silhouette.");
            Assert.That(silhouetteTime, Is.GreaterThan(reactionTime), "The pose advances through blackening.");
            Assert.That(player.Time, Is.EqualTo(silhouetteTime).Within(.001f), "Smoke must not restart the reaction.");
            Assert.That(midReaction, Is.InRange(.025f, .7f), "Keep the hit recovery visible before it goes black.");
            Assert.That(darkness, Is.LessThan(.025f));
            Assert.That(hold, Is.EqualTo(1f), "Hold the dark pose before the fade begins.");
            Assert.That(fading, Is.InRange(.15f, .8f), "The body must fade gradually.");
            Assert.That(props.GetFloat("_PresentationOpacity"), Is.Zero);
            yield break;
        }

        [UnityTest] public IEnumerator TurnRefreshLeavesRetiredSkeletonsAsleepUntilRevival()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var match = (BattleMatch)simulation.GetType().GetField("match", Private).GetValue(simulation);
            var views = (IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation);
            var victim = views["enemy-1"];
            var actor = (BattlePreviewActor)victim.GetType().GetProperty("Actor").GetValue(victim);
            var roster = match.Snapshot.Units;
            var fallen = roster.Single(u => u.InstanceId == "enemy-1");
            typeof(BattleUnitSnapshot).GetField("<CurrentHealth>k__BackingField", Private).SetValue(fallen, 0);
            void Call(string method, params object[] args) => victim.GetType().GetMethod(method).Invoke(victim, args);
            Call("BeginDeath");
            Call("TickVisual", 10f);
            var player = typeof(BattlePreviewActor).GetField("player", Private);
            Assert.That(player.GetValue(actor), Is.Null);
            for (int i = 0; i < 2; i++)
            {
                simulation.GetType().GetMethod("ReconcileRoster", Private).Invoke(simulation, new object[] { roster, false });
                Assert.That(player.GetValue(actor), Is.Null, "A retained dead slot must not parse its skeleton for each new turn.");
            }
            Call("PrepareRevivalTarget");
            var renderer = (Renderer)typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Private).GetValue(actor);
            Assert.That(renderer.forceRenderingOff, Is.True, "A resurrection skill may sample a bone before the hero appears.");
            Call("Show", true);
            Assert.That(player.GetValue(actor), Is.Not.Null);
            Assert.That(renderer.forceRenderingOff, Is.False);
            yield break;
        }

        [UnityTest]
        public IEnumerator FatalHitsShowFullDamageWhileTheHealthBarStopsAtZero()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var type = simulation.GetType();
            var target = ((IDictionary)type.GetField("views", Private).GetValue(simulation))["enemy-1"];
            var hp = (Image)target.GetType().GetProperty("Health").GetValue(target);
            var snapshot = host.SimulationSnapshot;
            void Call(string method, params object[] args) => target.GetType().GetMethod(method).Invoke(target, args);
            Call("SetHealthCapacity", 1000, 1000);
            Call("SetHealth", 1000L, 1000);
            Call("TickVisual", 1f);
            type.GetField("hitTimes", Private).SetValue(simulation, new[] { .1f, .2f, .3f });
            var hit = BattlePresentationWire.Event(1, snapshot.TurnNumber, BattleFlowEventKind.Damage,
                snapshot.CurrentActorId, "enemy-1", 1234, null, null, BattleActionOrigin.Primary,
                null, null, null, null, BattleHitKind.Normal, null, false, 0, 1000, false);
            type.GetMethod("Present", Private).Invoke(simulation, new object[] { hit });
            void Verify(float time, string amount, long remaining)
            {
                type.GetField("actionElapsed", Private).SetValue(simulation, time);
                type.GetMethod("ShowDueFeedback", Private).Invoke(simulation, null);
                Assert.That(target.GetType().GetProperty("PresentedHealth", Private).GetValue(target), Is.EqualTo(remaining));
                var label = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Battle Feedback/enemy-1/Impact"))
                    .GetComponent<GameText>();
                var digits = label.transform.parent.GetComponentsInChildren<RawImage>();
                Assert.That(digits.Length, Is.EqualTo(amount.Length));
                for (int i = 0; i < digits.Length; i++)
                {
                    var rect = label.font.characterLookupTable[amount[i]].glyph.glyphRect;
                    Assert.That(digits[i].texture, Is.SameAs(label.font.atlasTexture));
                    Assert.That(digits[i].uvRect.x * digits[i].texture.width, Is.EqualTo(rect.x).Within(.01f));
                    Assert.That(digits[i].uvRect.y * digits[i].texture.height, Is.EqualTo(rect.y).Within(.01f));
                }
            }
            Verify(.1f, "411", 589);
            Verify(.2f, "822", 178);
            Verify(.3f, "1234", 0);
            Call("TickVisual", 1f);
            Assert.That(hp.fillAmount, Is.Zero);
            Capture("fatal-hit-1234", new Vector2Int(1280, 720));
            yield break;
        }

        [UnityTest] public IEnumerator RealSceneDamageTailDeathRemovalAndSameFrameRevival()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            simulation.GetType().GetMethod("SetPaused").Invoke(simulation, new object[] { true });
            var views = (IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation);
            var view = views["enemy-1"];
            var actor = (BattlePreviewActor)view.GetType().GetProperty("Actor").GetValue(view);
            var marker = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front"));
            var hp = marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP")).GetComponent<Image>();
            var trail = hp.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Damage Trail")).GetComponent<Image>();
            void Call(string method, params object[] args) => view.GetType().GetMethod(method).Invoke(view, args);
            Call("SetHealthCapacity", 1000, 1000);
            Call("SetHealth", 1000L, 1000); Call("SetHealth", 350L, 1000);
            Call("TickVisual", .1f);
            Assert.That(hp.fillAmount, Is.InRange(.35f, 1f));
            Assert.That(trail.rectTransform.rect.width, Is.GreaterThan(0f));
            Capture("damage-010");
            Call("TickVisual", 1.25f);
            Assert.That(hp.fillAmount, Is.EqualTo(.35f).Within(.001f));
            Assert.That(trail.enabled, Is.False);
            Capture("damage-settled");
            Call("ApplyStatus", Activator.CreateInstance(typeof(BattleStatusSnapshot),
                Private, null, new object[] { BattleStatusKind.DefenseDown, 2, 0 }, null));
            var player = (AstralOath.Client.Skeletons.ISkeletonPlayer)typeof(BattlePreviewActor)
                .GetField("player", Private).GetValue(actor);
            Assert.That(actor.PlayBattleAnimation("attacked"), Is.GreaterThan(.2f));
            var body = (Renderer)typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Private).GetValue(actor);
            var deathBlock = new MaterialPropertyBlock();
            var camera = map.GetComponentInParent<Canvas>().worldCamera;
            Call("SetHealth", 0L, 1000);
            Call("BeginDeath"); Call("Show", false); Call("TickVisual", .1f); Call("LateTick", camera);
            Assert.That(player.CurrentAnimation, Is.EqualTo("attacked"));
            Assert.That(player.Time, Is.EqualTo(.1f).Within(.001f), "The final source reaction continues into blackening.");
            Assert.That(marker.gameObject.activeInHierarchy, Is.True);
            Capture("death-010");
            typeof(BattlePreviewActor).GetMethod("PlayBattleIdle", Private).Invoke(actor, null);
            Call("TickVisual", .1f); Call("LateTick", camera);
            body.GetPropertyBlock(deathBlock);
            Assert.That(player.CurrentAnimation, Is.EqualTo("groggy"), "Action cleanup must not replace the upright defeat pose.");
            Assert.That(deathBlock.GetFloat("_PresentationBrightness"), Is.InRange(.05f,.65f));
            Assert.That(deathBlock.GetFloat("_PresentationOpacity"), Is.EqualTo(1f));
            Assert.That(hp.fillAmount, Is.Zero.Within(.001f));
            var particles = actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Battle death particles"));
            Assert.That(particles.GetComponentsInChildren<MeshRenderer>(), Is.Empty,
                "The particle burst must leave the opaque black silhouette unobscured.");
            Capture("death-020");
            Call("TickVisual", .08f); Call("LateTick", camera);
            body.GetPropertyBlock(deathBlock);
            Assert.That(deathBlock.GetFloat("_PresentationOpacity"), Is.EqualTo(1f));
            Assert.That(particles.GetComponentsInChildren<MeshRenderer>(), Is.Empty);
            float landing = player.Time;
            Capture("death-028");
            Call("TickVisual", .11f); Call("LateTick", camera);
            body.GetPropertyBlock(deathBlock);
            Assert.That(player.Time, Is.GreaterThan(landing), "The original fall continues as the silhouette settles.");
            Assert.That(deathBlock.GetFloat("_PresentationBrightness"), Is.LessThan(.025f));
            Assert.That(marker.gameObject.activeInHierarchy, Is.False, "The defeated silhouette has no overhead HUD.");
            Assert.That(marker.GetComponent<CanvasGroup>().alpha, Is.Zero.Within(.001f));
            Assert.That(deathBlock.GetFloat("_PresentationOpacity"), Is.EqualTo(1f).Within(.01f));
            Assert.That(particles.GetComponentsInChildren<MeshRenderer>(), Is.Empty);
            Capture("death-039");
            Call("TickVisual", .16f); Capture("death-055");
            Assert.That(particles.GetComponentsInChildren<MeshRenderer>(), Is.Not.Empty);
            Call("TickVisual", .1f); Call("LateTick", camera);
            body.GetPropertyBlock(deathBlock);
            Assert.That(deathBlock.GetFloat("_PresentationOpacity"), Is.InRange(.1f,.9f));
            Call("TickVisual", .25f);
            Assert.That(marker.gameObject.activeSelf, Is.False, "Only the particle tail remains after the body fades.");
            Call("TickVisual", 10f);
            Assert.That(actor.gameObject.activeInHierarchy, Is.False, "The physical slot is removed after the visual tail.");
            Call("Show", true);
            Assert.That(actor.gameObject.activeInHierarchy, Is.True);
            // Revival in the same frame must bind only the new skeleton, never deferred-destroy objects.
            Call("BeginDeath"); Call("TickVisual", .695f);
            var current = (Renderer)typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Private).GetValue(actor);
            var block = new MaterialPropertyBlock(); current.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_PresentationOpacity"), Is.EqualTo(.5f).Within(.025f));
            host.RestartBattle(); yield return null;
            Assert.That(actor.gameObject.activeInHierarchy, Is.True);
        }
        // 无参数。返回协程，在真实战斗场景中消费两次真实阵亡与群体复活事件，检查退场后模型、生命和行动条。
        // 无参数。返回 IEnumerator，用实战事件验证同批两人同时起光、恢复头像和起身，并只等待一段演出。
        [UnityTest] public IEnumerator TeamRevivalReturnsBothRetiredActorsAndTheirTurnPortraits()
        {
            typeof(BattleHudPreview).GetField("allyHeroIds", Private).SetValue(host,
                new[] { "c2022", "c1001", "c1018", "c1002" });
            host.RestartBattle();
            yield return null;
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var type = simulation.GetType();
            type.GetMethod("SetPaused").Invoke(simulation, new object[] { true });
            var views = (IDictionary)type.GetField("views", Private).GetValue(simulation);
            var hud = type.GetField("turnHud", Private).GetValue(simulation);
            var portraits = (IDictionary)hud.GetType().GetField("portraits", Private).GetValue(hud);
            var catalog = Newtonsoft.Json.JsonConvert.DeserializeObject<BattleCatalogData>(
                File.ReadAllText("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json"));
            var match = BattlePreviewFactory.CreateOwnedDuel("group-revival", 17, catalog,
                new[] { new BattleOwnedHero("c2022", 60, 6, 6), new BattleOwnedHero("c1001", 1, 3, 0),
                    new BattleOwnedHero("c1018", 1, 3, 0) },
                new[] { new BattleOwnedHero("c1007", 60, 6, 6) }, mode: BattleMode.Pvp);
            string[] fallen = { "ally-2", "ally-3" };
            var queue = (Queue<BattleFlowEvent>)type.GetField("playback", Private).GetValue(simulation);
            queue.Clear();
            void Advance(float seconds) => type.GetMethod("AdvancePresentation", Private).Invoke(simulation, new object[] { seconds });
            bool Busy() => (bool)type.GetProperty("Busy", Private).GetValue(simulation);
            // 只向场景提交对应的表现事件，战斗的生死和生命值全部由 BattleMatch 判定。
            void Present(string skill, string target, BattleFlowEventKind kind)
            {
                var state = match.Snapshot;
                var result = match.Submit(new BattleSkillCommand(state.BattleId, state.RulesVersion,
                    state.LastCommandSequence + 1, skill, state.CurrentActorId, skill, target));
                Assert.That(result.Status, Is.EqualTo(BattleCommandStatus.Accepted));
                var events = result.Events.Where(e => e.Kind == kind).ToArray();
                Assert.That(events.Select(e => e.TargetId), Is.EquivalentTo(fallen));
                if (kind == BattleFlowEventKind.UnitRevived)
                {
                    foreach (var item in events) queue.Enqueue(item);
                    return;
                }
                foreach (var item in events)
                    type.GetMethod("Present", Private).Invoke(simulation, new object[] { item });
                type.GetField("actionElapsed", Private).SetValue(simulation, 20f);
                type.GetMethod("ShowDueFeedback", Private).Invoke(simulation, null);
            }
            bool Visible(string id) => (bool)portraits[id].GetType().GetProperty("Visible", Private).GetValue(portraits[id]);
            BattlePreviewActor Actor(object view) => (BattlePreviewActor)view.GetType().GetProperty("Actor").GetValue(view);
            // 场景样例角色为 60 级，回归对局的两位队友为 1 级。同步真实上限，避免把等级差显示成受伤。
            foreach (string id in fallen)
            {
                var target = views[id];
                target.GetType().GetMethod("PresentSnapshot", Private).Invoke(target, new object[] { match.Snapshot.GetUnit(id) });
                foreach (var kind in new[] { BattleStatusKind.Immunity, BattleStatusKind.Poison })
                {
                    var old = Activator.CreateInstance(typeof(BattleStatusSnapshot), Private, null,
                        new object[] { kind, 2, 500, id, kind == BattleStatusKind.Immunity ? 61UL : 62UL }, null);
                    target.GetType().GetMethod("ApplyStatus").Invoke(target, new[] { old });
                }
            }
            Present("c1007.s3", "ally-2", BattleFlowEventKind.UnitDefeated);
            foreach (string id in fallen)
            {
                var view = views[id];
                view.GetType().GetMethod("Show").Invoke(view, new object[] { false });
                view.GetType().GetMethod("TickVisual").Invoke(view, new object[] { 10f });
                Assert.That(Actor(view).gameObject.activeInHierarchy, Is.False);
                Assert.That(Visible(id), Is.False);
            }
            yield return null;
            var action = new BattleAiPolicy(catalog).ChooseAction(match.Snapshot);
            Assert.That(action.SkillId, Is.EqualTo("c2022.s3"));
            Present(action.SkillId, action.TargetId, BattleFlowEventKind.UnitRevived);
            string first = queue.Peek().TargetId;
            string second = queue.Last().TargetId;
            // 两人之间夹有复活保护时，仍需同帧起光，保护本身不能越过复活动画。
            var firstRevival = queue.Dequeue();
            var lastRevival = queue.Dequeue();
            queue.Enqueue(firstRevival);
            var benefit = BattleDualAttackTimingTests.Event(BattleFlowEventKind.StatusApplied, "ally-1", null,
                null, BattleActionOrigin.Primary, BattleStatusKind.Immunity, target: first);
            typeof(BattleFlowEvent).GetField("<TurnNumber>k__BackingField", Private).SetValue(benefit, firstRevival.TurnNumber);
            queue.Enqueue(benefit);
            var cleanup = BattleDualAttackTimingTests.Event(BattleFlowEventKind.StatusRemoved, "ally-1", null,
                null, BattleActionOrigin.Primary, BattleStatusKind.Poison, target: second);
            typeof(BattleFlowEvent).GetField("<TurnNumber>k__BackingField", Private).SetValue(cleanup, lastRevival.TurnNumber);
            queue.Enqueue(cleanup);
            queue.Enqueue(lastRevival);
            bool HasProtection()
            {
                var statuses = new List<BattleStatusSnapshot>();
                views[first].GetType().GetMethod("CopyPresentedStatuses").Invoke(views[first], new object[] { statuses });
                return statuses.Any(s => s.Kind == BattleStatusKind.Immunity);
            }
            type.GetField("actionDuration", Private).SetValue(simulation, 21f);
            Advance(0f);
            Assert.That(queue.Count, Is.EqualTo(4), "Both revivals and protection wait for the skill's recovery.");
            type.GetField("actionElapsed", Private).SetValue(simulation, 21f);
            Advance(.04f);
            var delayed = (Queue<BattleFlowEvent>)type.GetField("revivalBenefits", Private).GetValue(simulation);
            CollectionAssert.AreEqual(new[] { benefit }, delayed, "Previous-life cleanup cannot play as a dispel after rising.");
            var returned = Actor(views[first]);
            var effect = returned.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Native Feedback stse_revive"));
            Assert.That(effect && effect.gameObject.activeInHierarchy, Is.True, "The revival effect belongs to the fallen hero.");
            var skeleton = (AstralOath.Client.Skeletons.ISkeletonPlayer)typeof(BattlePreviewActor).GetField("player", Private).GetValue(returned);
            Assert.That(skeleton.CurrentAnimation, Is.EqualTo("rise"));
            var body = (Renderer)typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Private).GetValue(returned);
            var marker = (CanvasGroup)views[first].GetType().GetField("markerGroup", Private).GetValue(views[first]);
            var opacity = new MaterialPropertyBlock();
            // 无参数。返回 float，读取正在复活的身体透明度，未覆盖着色器时默认不透明。
            float BodyAlpha()
            {
                body.GetPropertyBlock(opacity);
                return opacity.HasFloat("_PresentationOpacity") ? opacity.GetFloat("_PresentationOpacity") : 1f;
            }
            Assert.That(BodyAlpha(), Is.Zero, "Light must lead the hero's reappearance.");
            Assert.That(marker.alpha, Is.Zero);
            Assert.That(Visible(first), Is.True);
            Assert.That(Visible(second), Is.True, "Both portraits must return on the first frame.");
            var voice = type.GetField("voice", Private).GetValue(simulation);
            Assert.That(voice.GetType().GetProperty("StartedRevivalCount").GetValue(voice), Is.EqualTo(1),
                "One FMOD cue for the entire revival group.");
            var partner = Actor(views[second]);
            var otherLight = partner.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Native Feedback stse_revive"));
            Assert.That(otherLight && otherLight.gameObject.activeInHierarchy, Is.True);
            // 最靠前的复活目标也必须把扩光绘在其他存活角色后面。
            foreach (var fx in new[] { effect, otherLight })
                foreach (var r in fx.GetComponentsInChildren<Renderer>(true))
                    Assert.That(r.sortingOrder, Is.LessThan(body.sortingOrder), "The bloom must not cover teammates.");
            var otherPose = (AstralOath.Client.Skeletons.ISkeletonPlayer)typeof(BattlePreviewActor).GetField("player", Private).GetValue(partner);
            var otherBody = (Renderer)typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Private).GetValue(partner);
            var otherMarker = (CanvasGroup)views[second].GetType().GetField("markerGroup", Private).GetValue(views[second]);
            Assert.That(queue, Is.Empty);
            Assert.That(otherPose.CurrentAnimation, Is.EqualTo("rise"));
            Assert.That(otherMarker.alpha, Is.EqualTo(marker.alpha).Within(.001f));
            foreach (string id in fallen)
            {
                var effects = new List<BattleStatusSnapshot>();
                views[id].GetType().GetMethod("CopyPresentedStatuses").Invoke(views[id], new object[] { effects });
                Assert.That(effects, Is.Empty, id + " must start rising without previous-life statuses.");
            }
            Assert.That(Busy(), Is.True);
            float paused = skeleton.Time;
            yield return null;
            Assert.That(skeleton.Time, Is.EqualTo(paused).Within(.001f));
            Assert.That(BodyAlpha(), Is.Zero);
            var size = new Vector2Int(1280, 720);
            var words = views[first].GetType().GetMethod("TickEffectWords");
            void AdvanceWords(float seconds)
            {
                foreach (var id in fallen) words.Invoke(views[id], new object[] { seconds });
            }
            AdvanceWords(.04f);
            Capture("revival-004", size);
            Advance(.36f);
            Assert.That(marker.alpha, Is.GreaterThan(.95f));
            Assert.That(BodyAlpha(), Is.Zero, "Health appears before the hero.");
            Assert.That(HasProtection(), Is.False);
            var health = views[first].GetType().GetField("status", Private).GetValue(views[first]);
            var actual = match.Snapshot.GetUnit(first);
            Assert.That((float)health.GetType().GetProperty("LossEnd", Private).GetValue(health),
                Is.EqualTo((float)actual.CurrentHealth / actual.MaximumHealth).Within(.001f),
                "The previous life must not leave a red trail over the restored health.");
            Assert.That(skeleton.Time, Is.InRange(.23f, .34f), "The rise starts behind the light.");
            Assert.That(otherMarker.alpha, Is.EqualTo(marker.alpha).Within(.001f));
            AdvanceWords(.36f);
            Capture("revival-040", size);
            Advance(.34f);
            Assert.That(BodyAlpha(), Is.GreaterThan(.95f), "The standing hero must be visible as the beam recedes.");
            var warmth = opacity.GetVector("_PresentationTint");
            Assert.That(warmth.x, Is.GreaterThan(1.05f), "The gold light should still catch the hero as the column recedes.");
            Assert.That(warmth.x, Is.GreaterThan(warmth.y));
            Assert.That(warmth.y, Is.GreaterThan(warmth.z));
            Assert.That(skeleton.Time, Is.GreaterThan(.55f));
            otherBody.GetPropertyBlock(opacity);
            float secondAlpha = opacity.GetFloat("_PresentationOpacity");
            Assert.That(secondAlpha, Is.EqualTo(BodyAlpha()).Within(.001f));
            Assert.That(skeleton.CurrentAnimation, Is.EqualTo("rise"));
            Assert.That(otherPose.CurrentAnimation, Is.EqualTo("rise"));
            Assert.That(otherPose.Time, Is.EqualTo(skeleton.Time).Within(.001f));
            AdvanceWords(.34f);
            Capture("revival-074", size);
            Advance(.35f);
            Assert.That(BodyAlpha(), Is.EqualTo(1f).Within(.001f));
            var hp = (Image)views[first].GetType().GetProperty("Health").GetValue(views[first]);
            var revived = match.Snapshot.GetUnit(first);
            Assert.That(hp.fillAmount, Is.EqualTo((float)revived.CurrentHealth / revived.MaximumHealth).Within(.01f));
            AdvanceWords(.35f);
            Assert.That(opacity.GetVector("_PresentationTint"), Is.EqualTo(Vector4.one), "Do not tint the next action.");
            Capture("revival-109", size);
            Assert.That(Visible(second), Is.True);
            Assert.That(Busy(), Is.True, "The group must block input until the last pose finishes.");
            Advance(.4f);
            Assert.That(Busy(), Is.False, "Do not wait one full animation per fallen ally.");
            Assert.That(HasProtection(), Is.True);
            Assert.That(otherPose.CurrentAnimation, Is.Not.EqualTo("rise"));
            Assert.That(otherLight.gameObject.activeSelf || effect.gameObject.activeSelf, Is.False);
            Assert.That(skeleton.CurrentAnimation, Is.Not.EqualTo("rise"));
            yield return null;
            foreach (string id in fallen)
            {
                var view = views[id];
                var unit = match.Snapshot.GetUnit(id);
                Assert.That(Actor(view).gameObject.activeInHierarchy, Is.True);
                Assert.That(Actor(view).Bounds.size.y, Is.GreaterThan(0f));
                Assert.That(Visible(id), Is.True);
                Assert.That(view.GetType().GetProperty("PresentedHealth", Private).GetValue(view), Is.EqualTo(unit.CurrentHealth));
                Assert.That(view.GetType().GetProperty("PresentedMaximumHealth", Private).GetValue(view), Is.EqualTo(unit.MaximumHealth));
            }
        }

        // 无参数。返回 IEnumerator，验证自体复活不覆盖死亡动画，且复活结束前不会进入下一事件。
        [UnityTest] public IEnumerator SelfRevivalWaitsForDefeatAndBlocksTheNextEventUntilItEnds()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var type = simulation.GetType();
            type.GetMethod("SetPaused").Invoke(simulation, new object[] { true });
            var queue = (Queue<BattleFlowEvent>)type.GetField("playback", Private).GetValue(simulation);
            var views = (IDictionary)type.GetField("views", Private).GetValue(simulation);
            var victim = views["ally-1"];
            var status = Activator.CreateInstance(typeof(BattleStatusSnapshot), Private, null,
                new object[] { BattleStatusKind.ReviveBuff, 2, 3000, "ally-1", 100UL }, null);
            victim.GetType().GetMethod("ApplyStatus").Invoke(victim, new[] { status });
            var shown = new List<BattleStatusSnapshot>();
            victim.GetType().GetMethod("CopyPresentedStatuses").Invoke(victim, new object[] { shown });
            Assert.That(shown.Any(s => s.Kind == BattleStatusKind.ReviveBuff), Is.True);
            bool Dead() => (bool)victim.GetType().GetProperty("DeathStarted").GetValue(victim);
            void Advance(float seconds) => type.GetMethod("AdvancePresentation", Private).Invoke(simulation, new object[] { seconds });
            queue.Clear();
            queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.UnitDefeated, "enemy-1", null,
                null, BattleActionOrigin.Primary, target: "ally-1"));
            var restore = BattleDualAttackTimingTests.Event(BattleFlowEventKind.UnitRevived, "ally-1", null,
                null, BattleActionOrigin.Primary, target: "ally-1", remainingHealth: 300);
            typeof(BattleFlowEvent).GetField("<MaximumHealth>k__BackingField", Private).SetValue(restore, 1000);
            queue.Enqueue(restore);
            // 旧顺序在复活后紧跟移除。清理必须同时消费，不能等动画结束再补一次驱散。
            queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.StatusRemoved, "ally-1", null,
                null, BattleActionOrigin.Primary, BattleStatusKind.ReviveBuff, target: "ally-1"));
            queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.TurnEnded, "enemy-1", null,
                null, BattleActionOrigin.Primary));
            Advance(.05f);
            Assert.That(Dead(), Is.True, "Auto revive must not cancel the fatal pose.");
            victim.GetType().GetMethod("CopyPresentedStatuses").Invoke(victim, new object[] { shown });
            Assert.That(shown, Is.Empty, "A fallen unit must retire its status icons before its slot can be reactivated.");
            Assert.That(queue.Count, Is.EqualTo(3));
            for (int i = 0; i < 60 && Dead(); i++) Advance(.05f);
            Assert.That(Dead(), Is.False);
            var voice = type.GetField("voice", Private).GetValue(simulation);
            Assert.That(voice.GetType().GetProperty("StartedRevivalCount").GetValue(voice), Is.EqualTo(1));
            Assert.That(queue.Count, Is.EqualTo(1), "The event after self revival cannot interrupt the light.");
            victim.GetType().GetMethod("CopyPresentedStatuses").Invoke(victim, new object[] { shown });
            Assert.That(shown.Any(s => s.Kind == BattleStatusKind.ReviveBuff), Is.False,
                "The consumed buff must not reappear with the revived health bar.");
            Assert.That(victim.GetType().GetProperty("PresentedHealth", Private).GetValue(victim), Is.EqualTo(300));
            Advance(.2f);
            Assert.That(queue.Count, Is.EqualTo(1));
            Advance(4f);
            Assert.That(queue, Is.Empty);
            yield return null;
        }

        // 无参数，返回 IEnumerator。仅显式设置录制目录时导出实际战斗画面，普通测试不写文件。
        [UnityTest, Timeout(240000)]
        public IEnumerator RecordRevivalSequences()
        {
            string root = Environment.GetEnvironmentVariable("ASTRAL_REVIVAL_RECORD_DIR");
            if (string.IsNullOrWhiteSpace(root)) yield break;
            var catalog = Newtonsoft.Json.JsonConvert.DeserializeObject<BattleCatalogData>(
                File.ReadAllText("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json"));
            var hudType = typeof(BattleHudPreview);
            // 预览器首次按四个槽位取得场景资源。后续直接安装与回归测试一致的真实对局。
            hudType.GetField("allyHeroIds", Private).SetValue(host, new[] { "c2022", "c1001", "c1018", "c1002" });
            hudType.GetField("enemyHeroIds", Private).SetValue(host, new[] { "c1007", "c1002", "c1001", "c1018" });
            host.RestartBattle();
            yield return null;
            var units = scene.GetRootGameObjects().Single(go => go.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
            // side 为 string 队伍节点名，count 为 int 实际上阵人数，返回 BattlePreviewActor[]。
            BattlePreviewActor[] Formation(string side, int count)
            {
                var team = units.Find(global::AstralOath.Client.Core.NodeLabel.Path(side));
                for (int i = 0; i < team.childCount; i++) team.GetChild(i).gameObject.SetActive(i < count);
                return Enumerable.Range(0, count).Select(i => team.GetChild(i).GetComponentInChildren<BattlePreviewActor>(true)).ToArray();
            }

            foreach (bool self in new[] { false, true })
            {
                var allies = new[] { new BattleOwnedHero("c2022", 60, 6, 6), new BattleOwnedHero("c1001", 1, 3, 0),
                    new BattleOwnedHero("c1018", 1, 3, 0) }.Take(self ? 2 : 3).ToArray();
                var enemies = new[] { new BattleOwnedHero("c1007", 60, 6, 6) };
                var match = BattlePreviewFactory.CreateOwnedDuel("group-revival", 17, catalog, allies, enemies, mode: BattleMode.Pvp);
                if (self)
                {
                    // 只在初始状态给第二位队员挂苏醒。伤害、阵亡和恢复时点均由战斗规则决定。
                    var state = ((IDictionary)typeof(BattleMatch).GetField("byId", Private).GetValue(match))["ally-2"];
                    var statuses = (IList)state.GetType().GetProperty("Statuses").GetValue(state);
                    statuses.Add(Activator.CreateInstance(typeof(BattleStatusSnapshot), Private, null,
                        new object[] { BattleStatusKind.ReviveBuff, 2, 3000, "ally-2", 100UL }, null));
                    typeof(BattleMatch).GetProperty("Snapshot").SetValue(match, typeof(BattleMatch).GetMethod("Capture", Private).Invoke(match, null));
                }

                hudType.GetMethod("ClearBinding", Private).Invoke(host, null);
                var left = Formation("Allies", allies.Length);
                var right = Formation("Enemies", enemies.Length);
                hudType.GetMethod("InstallBattle", Private).Invoke(host, new object[] { catalog, left, right,
                    allies.Select(x => x.HeroId).ToArray(), enemies.Select(x => x.HeroId).ToArray(), match, null });
                var simulation = hudType.GetField("simulation", Private).GetValue(host);
                simulation.GetType().GetProperty("IsPaused").SetValue(simulation, true);
                var actors = left.Concat(right).ToArray();
                foreach (var actor in actors)
                    typeof(BattlePreviewActor).GetField("externallyClocked", Private).SetValue(actor, true);
                yield return RecordRevivalBattle(simulation, actors, match, self, Path.Combine(root, self ? "self" : "team"));
            }
        }

        // simulation 为场景模拟器，actors 为 BattlePreviewActor[]，match 为真实 BattleMatch。
        // self 为 bool，区分苏醒与技能复活。folder 为 string 帧目录。返回 IEnumerator。
        IEnumerator RecordRevivalBattle(object simulation, BattlePreviewActor[] actors, BattleMatch match, bool self, string folder)
        {
            const int fps = 30;
            const float step = 1f / fps;
            var type = simulation.GetType();
            var paused = type.GetProperty("IsPaused");
            var tick = type.GetMethod("Tick");
            var busy = type.GetProperty("Busy", Private);
            var ambient = typeof(BattlePreviewActor).GetMethod("StepPreviewAmbient", Private);
            var queue = (Queue<BattleFlowEvent>)type.GetField("playback", Private).GetValue(simulation);
            var camera = map.GetComponentInParent<Canvas>().worldCamera;
            var viewport = camera.GetComponent<BattlePreviewViewport>();
            var apply = typeof(BattlePreviewViewport).GetMethod("ApplyScreen", Private);
            var size = new Vector2Int(1280, 720);
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            var oldRect = camera.rect;
            float oldAspect = camera.aspect;
            Directory.CreateDirectory(folder);
            var target = RenderTexture.GetTemporary(size.x, size.y, 24);
            var image = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
            try
            {
                // 禁止宿主在让出帧期间额外推进一次时钟，暂停标志仅在手动驱动时放开。
                camera.targetTexture = target;
                apply.Invoke(viewport, new object[] { size, new Rect(Vector2.zero, size) });
                yield return null;
                camera.Render();
                apply.Invoke(viewport, new object[] { size, new Rect(Vector2.zero, size) });
                int commands = 0, idle = 0;
                bool checkedBeam = false, checkedRim = false, checkedFade = false;
                var elapsed = type.GetField("revivalElapsed", Private);
                for (int frame = 0; frame < fps * 35; frame++)
                {
                    paused.SetValue(simulation, false);
                    if (!(bool)busy.GetValue(simulation))
                    {
                        if (commands == 0 || (!self && commands == 1))
                        {
                            string skill = commands == 0 ? "c1007.s3" : "c2022.s3";
                            string recipient = commands == 0 ? "ally-2" : "ally-1";
                            Assert.That(type.GetMethod("Submit", Private).Invoke(simulation, new object[] { skill, recipient, false }),
                                Is.True, skill);
                            if (commands == 0) Assert.That(queue.Any(e => e.Kind == BattleFlowEventKind.UnitDefeated), Is.True);
                            if (self || commands == 1)
                                Assert.That(queue.Count(e => e.Kind == BattleFlowEventKind.UnitRevived), Is.EqualTo(self ? 1 : 2));
                            commands++;
                        }
                        else
                        {
                            // 最后一个动作自然结束后留一小段待机，不让下一位 AI 自动出招。
                            type.GetField("rejectedAutoSequence", Private).SetValue(simulation, match.Snapshot.LastCommandSequence);
                            if (++idle > fps)
                            {
                                if (self) Assert.That(checkedBeam && checkedRim && checkedFade, Is.True, "Missing the single-target revival flash or recovery.");
                                yield break;
                            }
                        }
                    }
                    foreach (var actor in actors)
                        if (actor.isActiveAndEnabled) ambient.Invoke(actor, new object[] { step });
                    tick.Invoke(simulation, new object[] { step });
                    paused.SetValue(simulation, true);
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0, false);
                    RenderTexture.active = oldActive;
                    // 固定的 1280×720 苏醒录制中，站位中心 x=340，人物高约 160 像素。右侧有存活队友，仅测左半边。
                    File.WriteAllBytes(Path.Combine(folder, frame.ToString("D4") + ".png"), image.EncodeToPNG());
                    if (self && !checkedFade && (float)elapsed.GetValue(simulation) >= .35f)
                    {
                        // top 为距画面上缘的像素行。返回 int，从站位中心向左计算连续白芯的像素半宽。
                        int HalfWidth(int top)
                        {
                            int width = 0;
                            while (width < 210)
                            {
                                Color32 pixel = image.GetPixel(340 - width, size.y - 1 - top);
                                if (Math.Min(pixel.r, Math.Min(pixel.g, pixel.b)) < 240) break;
                                width++;
                            }
                            return width;
                        }
                        if (!checkedBeam)
                        {
                            checkedBeam = true;
                            Assert.That(HalfWidth(400), Is.InRange(140, 200), "The brief flare should span about two hero heights.");
                            Assert.That(HalfWidth(490), Is.InRange(85, 170), "The lower half should also open out.");
                            Assert.That(HalfWidth(550), Is.InRange(100, 150), "The base must stay wide at the feet.");
                            Assert.That(HalfWidth(565), Is.InRange(60, 130), "The lower edge should curve under the feet.");
                            Assert.That(HalfWidth(590), Is.Zero, "Do not extend the white core into the foreground.");
                        }
                        else if (!checkedRim && (float)elapsed.GetValue(simulation) >= .55f)
                        {
                            checkedRim = true;
                            Assert.That(HalfWidth(400), Is.LessThan(75), "Clear the bloom before the hero stands up.");
                            // 血条左上方的树叶底色为绿色，显形时仍应有一圈暖金色余光。
                            Color32 rim = image.GetPixel(255, size.y - 1 - 340);
                            Assert.That(rim.r, Is.GreaterThan(165));
                            Assert.That(rim.r - rim.b, Is.GreaterThan(45));
                        }
                        else if ((float)elapsed.GetValue(simulation) >= .85f)
                        {
                            checkedFade = true;
                            Color32 leaves = image.GetPixel(255, size.y - 1 - 340);
                            Assert.That(leaves.r, Is.LessThan(110), "The warm rim should recede after the hero stands up.");
                        }
                    }
                    yield return null;
                }
                Assert.Fail("Revival presentation did not settle within 35 seconds.");
            }
            finally
            {
                camera.targetTexture = oldTarget;
                apply.Invoke(viewport, new object[] { new Vector2Int(Screen.width, Screen.height), Screen.safeArea });
                camera.rect = oldRect;
                camera.aspect = oldAspect;
                RenderTexture.active = oldActive;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(image);
            }
        }

        [UnityTest] public IEnumerator KiseBarrierTracksAnimatedShadowBoneOnBothFacings()
        {
            typeof(BattleHudPreview).GetField("allyHeroIds", Private)
                .SetValue(host, new[] { "c1001", "c1062", "c1005", "c1006" });
            typeof(BattleHudPreview).GetField("enemyHeroIds", Private)
                .SetValue(host, new[] { "c1006", "c1008", "c1008", "c1008" });
            host.RestartBattle();
            yield return null;
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var views = (IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation);
            var camera = map.GetComponentInParent<Canvas>().worldCamera;
            var barrier = (BattleStatusSnapshot)Activator.CreateInstance(typeof(BattleStatusSnapshot),
                Private, null, new object[] { BattleStatusKind.Barrier, 3, 2000 }, null);

            foreach (string id in new[] { "ally-4", "enemy-1" })
            {
                var view = views[id];
                var actor = (BattlePreviewActor)view.GetType().GetProperty("Actor").GetValue(view);
                var body = (Renderer)typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Private).GetValue(actor);
                var player = (AstralOath.Client.Skeletons.ISkeletonPlayer)typeof(BattlePreviewActor)
                    .GetField("player", Private).GetValue(actor);
                var shadow = (Transform)typeof(BattlePreviewActor).GetProperty("PresentationShadow", Private).GetValue(actor);
                Vector3 groundPosition = shadow.position;
                void Sample(string clip, float time)
                {
                    player.Play(clip, false);
                    player.Seek(time);
                    view.GetType().GetMethod("LateTick").Invoke(view, new object[] { camera });
                }

                Sample("b_idle", 0f);
                view.GetType().GetMethod("ApplyStatus").Invoke(view, new object[] { barrier });
                var aura = body.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Battle shield aura"));
                Assert.That(aura, Is.Not.Null, id);
                AssertAnchor(.7405f);
                if (id == "ally-4") Capture("kise-barrier-waiting");

                Sample("b_idle_ready", 0f);
                AssertAnchor(-.368f);
                Sample("b_idle_ready", 1f);
                AssertAnchor(.7405f);

                body.transform.localPosition += new Vector3(.45f, .7f, 0f);
                body.transform.localScale *= 1.18f;
                camera.orthographicSize *= .9f;
                Sample("b_idle", 0f);
                AssertAnchor(.7405f);
                Assert.That(shadow.position, Is.EqualTo(groundPosition), "The separate ground shadow stays in place.");
                if (id == "enemy-1") Capture("kise-barrier-both-facings");

                void AssertAnchor(float authoredX)
                {
                    Assert.That(player.TryGetBoneSkeletonPosition("shadow", out var foot), Is.True, id);
                    Assert.That(foot.x, Is.EqualTo(authoredX).Within(.001f), id);
                    var expected = body.transform.TransformPoint((Vector3)foot + Vector3.up * .2f);
                    Assert.That(Vector3.Distance(aura.position, expected), Is.LessThan(.001f), id);
                }
            }
        }

        // 无参数。返回 IEnumerator，依次验证护盾承伤、逐段掉血、末击增益及自然到期。
        [UnityTest] public IEnumerator StatusIconsFollowTheBarAndBarrierUsesAcceptedHitEvents()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var marker = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front"));
            var view = ((IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation))["enemy-1"];
            var actor = (BattlePreviewActor)view.GetType().GetProperty("Actor").GetValue(view);
            var body = (Renderer)typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Private).GetValue(actor);
            var frame = (RectTransform)marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("Frame"));
            var camera = map.GetComponentInParent<Canvas>().worldCamera;
            float health = marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP")).GetComponent<Image>().fillAmount;
            void Call(string method, params object[] args) => simulation.GetType().GetMethod(method, Private).Invoke(simulation, args);
            simulation.GetType().GetMethod("SetPaused").Invoke(simulation, new object[] { true });
            void Present(BattleFlowEventKind kind, int amount = 0, BattleStatusKind? statusKind = null, int turns = 0,
                string source = "ally-1", string target = "enemy-1")
            {
                Call("Present", BattleDualAttackTimingTests.Event(kind, source, null, null, BattleActionOrigin.Primary,
                    statusKind, amount, target, statusTurns: turns, statusStrength: amount, remainingHealth: 2000));
            }

            Present(BattleFlowEventKind.StatusApplied, 5000, BattleStatusKind.AttackUp, 1);
            Present(BattleFlowEventKind.StatusApplied, 2000, BattleStatusKind.Barrier, 3);
            Present(BattleFlowEventKind.StatusApplied, 5000, BattleStatusKind.DefenseDown, 3);
            Call("ShowDueFeedback");
            var icons = frame.Find(global::AstralOath.Client.Core.NodeLabel.Path("Status Icons"));
            Assert.That(icons, Is.Not.Null, "The scene needs status icon Images under the projected marker.");
            string[] VisibleIcons() => icons.Cast<Transform>().Where(x => x.gameObject.activeSelf)
                .Select(x => global::AstralOath.Client.Common.SourceAssetKey.Of(x.GetComponent<Image>().sprite)).ToArray();
            CollectionAssert.AreEqual(new[] { "stic_protect", "stic_att_up", "stic_def_dn" }, VisibleIcons());
            var digit = icons.GetChild(0).Find(global::AstralOath.Client.Core.NodeLabel.Path("Remaining Turns")).GetComponent<GameText>();
            Assert.That(digit.text, Is.EqualTo("3"));
            Present(BattleFlowEventKind.StatusApplied, 5000, BattleStatusKind.AttackUp, 4);
            Call("ShowDueFeedback");
            CollectionAssert.AreEqual(new[] { "stic_protect", "stic_att_up", "stic_def_dn" }, VisibleIcons());
            var shield = marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP/Shield Fill")).GetComponent<Image>();
            view.GetType().GetMethod("TickVisual").Invoke(view, new object[] { .25f });
            Assert.That(shield.gameObject.activeSelf, Is.True);
            var aura = body.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Battle shield aura"));
            Assert.That(aura, Is.Not.Null);
            Assert.That(aura.gameObject.activeInHierarchy, Is.True);
            var shadow = (Transform)typeof(BattlePreviewActor).GetProperty("PresentationShadow", Private).GetValue(actor);
            var skeletonPlayer = (AstralOath.Client.Skeletons.ISkeletonPlayer)typeof(BattlePreviewActor)
                .GetField("player", Private).GetValue(actor);
            Assert.That(skeletonPlayer.TryGetBoneSkeletonPosition("shadow", out var foot), Is.True);
            Vector3 expectedAura = body.transform.TransformPoint((Vector3)foot + Vector3.up * .2f);
            Assert.That(Vector2.Distance(aura.position, expectedAura), Is.LessThan(.001f));
            Capture("status-barrier-full");

            var first = (RectTransform)icons.GetChild(0);
            float originalWidth = Width(first, camera);
            Vector2 originalPosition = first.position;
            Vector3 ground = shadow.position;
            actor.transform.position += new Vector3(.7f, 1.25f, 0f);
            actor.transform.localScale *= 1.25f;
            shadow.position = ground; // The actual MOVE driver keeps the child shadow on its ground path.
            view.GetType().GetMethod("LateTick").Invoke(view, new object[] { camera });
            Assert.That((Vector2)first.position, Is.Not.EqualTo(originalPosition));
            Assert.That(Width(first, camera) / originalWidth, Is.EqualTo(1.25f).Within(.03f));
            Assert.That(skeletonPlayer.TryGetBoneSkeletonPosition("shadow", out foot), Is.True);
            Assert.That(Vector2.Distance(aura.position, body.transform.TransformPoint((Vector3)foot + Vector3.up * .2f)), Is.LessThan(.001f),
                "A jump moves the shield with the body even while its ground shadow stays behind.");
            Assert.That(Vector2.Distance(aura.position, shadow.position), Is.GreaterThan(.7f));
            Assert.That(first.IsChildOf(frame.parent), Is.True);
            body.enabled = false;
            view.GetType().GetMethod("LateTick").Invoke(view, new object[] { camera });
            Assert.That(icons.gameObject.activeInHierarchy, Is.False);
            Assert.That(aura.gameObject.activeInHierarchy, Is.False);
            body.enabled = true;
            view.GetType().GetMethod("LateTick").Invoke(view, new object[] { camera });
            Assert.That(icons.gameObject.activeInHierarchy, Is.True);
            Assert.That(aura.gameObject.activeInHierarchy, Is.True);

            Present(BattleFlowEventKind.BarrierAbsorbed, 2000);
            Present(BattleFlowEventKind.StatusRemoved, statusKind: BattleStatusKind.Barrier);
            Present(BattleFlowEventKind.Damage);
            Call("ShowDueFeedback");
            view.GetType().GetMethod("TickVisual").Invoke(view, new object[] { .5f });
            Assert.That(shield.gameObject.activeSelf, Is.False);
            Assert.That(aura.gameObject.activeInHierarchy, Is.False);
            Assert.That(marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP")).GetComponent<Image>().fillAmount, Is.EqualTo(health).Within(.001f));
            CollectionAssert.AreEqual(new[] { "stic_att_up", "stic_def_dn" }, VisibleIcons());
            Capture("status-barrier-consumed");

            Present(BattleFlowEventKind.StatusApplied, 1100, BattleStatusKind.Barrier, 2);
            Call("ShowDueFeedback");
            var healthImage = marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP")).GetComponent<Image>();
            var red = marker.GetComponentsInChildren<Image>(true).Single(image => image.name == global::AstralOath.Client.Core.NodeLabel.Format("Damage Trail"));
            float RedWidth() => red.enabled ? red.rectTransform.rect.width : 0f;
            simulation.GetType().GetField("impactSeconds", Private).SetValue(simulation, 1f);
            simulation.GetType().GetField("hitTimes", Private).SetValue(simulation, new[] { 1f, 2f, 3f });
            Present(BattleFlowEventKind.BarrierAbsorbed, 1100);
            Present(BattleFlowEventKind.StatusRemoved, statusKind: BattleStatusKind.Barrier);
            Present(BattleFlowEventKind.Damage, 1800);
            Present(BattleFlowEventKind.StatusApplied, 5000, BattleStatusKind.DefenseUp, 2, target: "ally-1");
            Present(BattleFlowEventKind.StatusRemoved, statusKind: BattleStatusKind.AttackUp, source: "enemy-1");
            var friendlyIcons = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Allies/01 Front/Frame/Status Icons"));
            var healthValue = view.GetType().GetField("presentedHealth", Private);
            long previousHealth = (long)healthValue.GetValue(view);

            void ShowAt(float at)
            {
                simulation.GetType().GetField("actionElapsed", Private).SetValue(simulation, at);
                Call("ShowDueFeedback");
            }

            var player = (AstralOath.Client.Skeletons.ISkeletonPlayer)typeof(BattlePreviewActor)
                .GetField("player", Private).GetValue(actor);
            void AssertReactionRestart(string hit)
            {
                Assert.That(player.CurrentAnimation, Is.EqualTo("attacked"), hit);
                Assert.That(player.Time, Is.Zero, hit);
                player.Tick(player.Duration * .25f);
                Assert.That(player.Time, Is.GreaterThan(0f), "Advance the real reaction clock before the next impact.");
            }

            ShowAt(.99f);
            Assert.That(friendlyIcons.childCount, Is.Zero, "尚未命中不能提前显示增益。");
            ShowAt(1f);
            AssertReactionRestart("A shield-only hit still plays the reaction.");
            Assert.That(aura.gameObject.activeSelf, Is.True, "The first hit only spends part of the shield.");
            Assert.That(RedWidth(), Is.Zero, "A shield-only hit cannot start the HP damage trail.");
            Assert.That(healthValue.GetValue(view), Is.EqualTo(previousHealth));
            Assert.That(friendlyIcons.childCount, Is.Zero, "仅消耗护盾的首击不应提前挂增益。");
            CollectionAssert.Contains(VisibleIcons(), "stic_att_up");
            ShowAt(2f);
            AssertReactionRestart("The second hit restarts the reaction even while the first animation is playing.");
            Assert.That(aura.gameObject.activeSelf, Is.False);
            float redAtFirstHpHit = RedWidth();
            Assert.That(redAtFirstHpHit, Is.GreaterThan(0f), "The first hit that removes HP must immediately show red.");
            Assert.That(healthImage.fillAmount, Is.LessThan(health));
            Assert.That(shield.gameObject.activeSelf, Is.False, "The depleted shield cannot obscure the red segment.");
            Capture("damage-trail-first-hit", new Vector2Int(1920, 1080));
            view.GetType().GetMethod("TickVisual").Invoke(view, new object[] { .5f });
            Assert.That(RedWidth(), Is.EqualTo(redAtFirstHpHit).Within(.001f), "The red range holds until the last hit.");
            Capture("damage-trail-first-hit-settled", new Vector2Int(1920, 1080));

            Assert.That(friendlyIcons.childCount, Is.Zero, "击穿护盾的中间段也不应提前挂增益。");
            CollectionAssert.Contains(VisibleIcons(), "stic_att_up");
            ShowAt(3f);
            AssertReactionRestart("The third hit restarts the reaction at its own cue.");
            Assert.That(friendlyIcons.childCount, Is.EqualTo(1), "末击挂一次增益。");
            float redAtLastHpHit = RedWidth();
            Assert.That(redAtLastHpHit, Is.GreaterThan(redAtFirstHpHit), "The last hit extends the red range.");
            Capture("damage-trail-last-hit", new Vector2Int(1920, 1080));
            view.GetType().GetMethod("TickVisual").Invoke(view, new object[] { .7f });
            Assert.That(RedWidth(), Is.InRange(.001f, redAtLastHpHit - .001f), "Red retracts after the last hit.");
            Capture("damage-trail-retracting", new Vector2Int(1920, 1080));
            view.GetType().GetMethod("TickVisual").Invoke(view, new object[] { 1.05f });
            Assert.That(RedWidth(), Is.Zero, "The red segment is cleared after the transition.");
            Assert.That(healthValue.GetValue(view), Is.EqualTo(previousHealth - 1800));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(friendlyIcons.GetChild(0).GetComponent<Image>().sprite), Is.EqualTo("stic_def_up"));
            CollectionAssert.DoesNotContain(VisibleIcons(), "stic_att_up");
            yield return null;
        }

        [UnityTest]
        public IEnumerator StealthFollowsTheShadowWithTwoMistEmittersAndLeavesTheBodyOpaque()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            simulation.GetType().GetMethod("SetPaused").Invoke(simulation, new object[] { true });
            var view = ((IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation))["enemy-1"];
            var actor = (BattlePreviewActor)view.GetType().GetProperty("Actor").GetValue(view);
            var body = (Renderer)typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Private).GetValue(actor);
            var block = new MaterialPropertyBlock();
            var opacity = Shader.PropertyToID("_PresentationOpacity");
            var constructor = typeof(BattleStatusSnapshot).GetConstructor(Private, null,
                new[] { typeof(BattleStatusKind), typeof(int), typeof(int) }, null);
            var stealth = constructor.Invoke(new object[] { BattleStatusKind.Stealth, 2, 0 });

            float ReadOpacity()
            {
                body.GetPropertyBlock(block);
                return block.HasFloat(opacity) ? block.GetFloat(opacity) : 1f;
            }

            void Call(string method, params object[] args) => view.GetType().GetMethod(method).Invoke(view, args);
            var size = new Vector2Int(1920, 1080);
            Capture("stealth-before", size);
            Call("ApplyStatus", stealth);
            Call("TickVisual", .4f);
            Capture("stealth-040", size);
            Call("TickVisual", 1.4f);
            Capture("stealth-180", size);
            Assert.That(ReadOpacity(), Is.EqualTo(1f), "Stealth must not write the body opacity used by death and skill presentation.");
            Assert.That(body.enabled, Is.True);
            var mist = body.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Battle stealth mist"));
            Assert.That(mist && mist.gameObject.activeInHierarchy, Is.True);
            object[] shadow = { "shadow", Vector2.zero };
            Assert.That(typeof(BattlePreviewActor).GetMethod("TryGetSkeletonAnchor", Private).Invoke(actor, shadow), Is.True);
            Assert.That(Vector3.Distance(mist.localPosition, (Vector3)(Vector2)shadow[1]), Is.LessThan(.001f));
            var clouds = mist.GetComponentsInChildren<MeshRenderer>();
            CollectionAssert.AreEquivalent(new[] { "aura_02", "aura_03" },
                clouds.Select(r => SourceAssetKey.Of(r.sharedMaterial.mainTexture)).ToArray());
            foreach (var cloud in clouds)
            {
                Assert.That(cloud.sortingOrder, Is.EqualTo(body.sortingOrder + 3));
                Assert.That(cloud.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.Positive);
            }
            // An extended status must keep the existing particles and their visual clock.
            Call("ApplyStatus", stealth);
            Call("TickVisual", 3.6f);
            Capture("stealth-540", size);
            Assert.That(clouds.All(r => r && r.GetComponent<MeshFilter>().sharedMesh.vertexCount > 0), Is.True);
            Assert.That(body.GetComponentsInChildren<Transform>(true).Count(t => t.name == mist.name), Is.EqualTo(1));
            body.enabled = false;
            Call("TickVisual", .1f);
            Assert.That(mist.gameObject.activeSelf, Is.False, "A skill layout may hide the actor.");
            body.enabled = true;
            Call("TickVisual", .1f);
            Assert.That(mist.gameObject.activeInHierarchy, Is.True);
            Call("RemoveStatus", BattleStatusKind.Stealth);
            Assert.That(mist.gameObject.activeSelf, Is.False);
            Assert.That(ReadOpacity(), Is.EqualTo(1f));
            Capture("stealth-removed", size);
            Call("ApplyStatus", stealth);
            Call("TickVisual", .45f);
            Assert.That(mist.gameObject.activeInHierarchy, Is.True);
            Call("BeginDeath");
            Assert.That(mist.gameObject.activeSelf, Is.False);
            Assert.That(ReadOpacity(), Is.EqualTo(1f), "Death owns its own opacity once it starts.");
            view.GetType().GetMethod("TickVisual").Invoke(view, new object[] { .65f });
            Assert.That(ReadOpacity(), Is.InRange(.05f,.95f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ProvokedPlayerAutomaticallyAttacksTheSourceWithoutExposingControls()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var match = (BattleMatch)simulation.GetType().GetField("match", Private).GetValue(simulation);
            var actor = match.Snapshot.GetUnit(match.Snapshot.CurrentActorId);
            Assert.That(actor.Slot.Side, Is.EqualTo(BattleSide.Ally));
            var mutableActor = match.GetType().GetField("actor", Private).GetValue(match);
            var statuses = (IList)mutableActor.GetType().GetProperty("Statuses").GetValue(mutableActor);
            var makeStatus = typeof(BattleStatusSnapshot).GetConstructor(Private, null,
                new[] { typeof(BattleStatusKind), typeof(int), typeof(int), typeof(string), typeof(ulong) }, null);
            const string provokerId = "enemy-2";
            statuses.Add(makeStatus.Invoke(new object[] { BattleStatusKind.Provoke, 1, 0, provokerId, 0UL }));
            var snapshot = match.GetType().GetMethod("Capture", Private).Invoke(match, null);
            match.GetType().GetProperty("Snapshot").SetValue(match, snapshot);

            simulation.GetType().GetMethod("Refresh", Private).Invoke(simulation, null);
            Assert.That(map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skills")).gameObject.activeSelf, Is.False);
            Assert.That(host.TrySelectBattleTarget("enemy-1"), Is.False);
            Assert.That(match.Snapshot.LastCommandSequence, Is.Zero);
            simulation.GetType().GetMethod("Tick").Invoke(simulation, new object[] { 0f });
            Assert.That(match.Snapshot.LastCommandSequence, Is.EqualTo(1UL));
            var events = (System.Collections.Generic.Queue<BattleFlowEvent>)simulation.GetType().GetField("playback", Private)
                .GetValue(simulation);
            var action = events.First(item => item.Kind == BattleFlowEventKind.Action);
            Assert.That(action.TargetId, Is.EqualTo(provokerId));
            Assert.That(action.SkillId, Is.EqualTo(actor.Form.SkillIds[0]));
            Assert.That(action.UseSoulBurn, Is.False);
            simulation.GetType().GetMethod("PresentReadyEvents", Private).Invoke(simulation, null);
            Assert.That(map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skills")).gameObject.activeSelf, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ProvokeUsesNativeIconAndDurationChangesFollowTheirPlaybackCue()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var present = simulation.GetType().GetMethod("Present", Private);
            var showDue = simulation.GetType().GetMethod("ShowDueFeedback", Private);
            var elapsed = simulation.GetType().GetField("actionElapsed", Private);
            simulation.GetType().GetMethod("SetPaused").Invoke(simulation, new object[] { true });
            var icons = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front/Frame/Status Icons"));
            var kind = (BattleStatusKind)Enum.Parse(typeof(BattleStatusKind), "Provoke");
            var durationChanged = (BattleFlowEventKind)Enum.Parse(typeof(BattleFlowEventKind), "StatusDurationChanged");
            void Deliver(BattleFlowEventKind eventKind, int turns)
            {
                var item = BattleDualAttackTimingTests.Event(eventKind, "ally-1", null, null, BattleActionOrigin.Primary,
                    kind, 0, "enemy-1", statusTurns: turns, statusStrength: 0, remainingHealth: null, hitKind: BattleHitKind.None);
                present.Invoke(simulation, new object[] { item });
            }

            Deliver(BattleFlowEventKind.StatusApplied, 2);
            showDue.Invoke(simulation, null);
            var icon = icons.GetChild(0).GetComponent<Image>();
            var digit = icon.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Remaining Turns")).GetComponent<GameText>();
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(icon.sprite), Is.EqualTo("stic_provoke"));
            Assert.That(digit.text, Is.EqualTo("2"));
            simulation.GetType().GetField("hitTimes", Private).SetValue(simulation, new[] { 0.5f, 1f });
            Deliver(durationChanged, 1);
            elapsed.SetValue(simulation, 0.75f);
            showDue.Invoke(simulation, null);
            Assert.That(digit.text, Is.EqualTo("2"));
            elapsed.SetValue(simulation, 1f);
            showDue.Invoke(simulation, null);
            Assert.That(icons.GetChild(0).GetComponent<Image>(), Is.SameAs(icon));
            Assert.That(digit.text, Is.EqualTo("1"));
            yield return null;
        }

        [UnityTest]
        public IEnumerator HitComboPaintsTheWholeCountWithOneBitmapLabel()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var turnHud = simulation.GetType().GetField("turnHud", Private).GetValue(simulation);
            var feedback = (RectTransform)turnHud.GetType().GetField("feedbackLayer", Private).GetValue(turnHud);
            var record = turnHud.GetType().GetMethod("RecordComboHit", Private);
            var reset = turnHud.GetType().GetMethod("ResetFeedbackCombo", Private);
            reset.Invoke(turnHud, null);
            for (int i = 0; i < 12; i++) record.Invoke(turnHud, null);
            var combo = feedback.Find(global::AstralOath.Client.Core.NodeLabel.Path("Hit Combo"));
            Assert.That(combo, Is.Not.Null);
            Assert.That(combo.GetComponentsInChildren<Image>().Length, Is.EqualTo(2));
            var count = combo.GetComponentsInChildren<GameText>().Single();
            Assert.That(count.text, Is.EqualTo("12"));
            Assert.That(count.font.name, Is.EqualTo("BattleComboDigits"));
            reset.Invoke(turnHud, null);
            Assert.That(combo.gameObject.activeSelf, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ArchivedHitComboUsesTheOriginalDigitSpritesAndPlacement()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var turnHud = simulation.GetType().GetField("turnHud", Private).GetValue(simulation);
            var type = turnHud.GetType();
            var feedback = (RectTransform)type.GetField("feedbackLayer", Private).GetValue(turnHud);
            var sprites = (Dictionary<string, Sprite>)type.GetField("sprites", Private).GetValue(turnHud);
            var record = type.GetMethod("RecordComboHit", Private);
            var reset = type.GetMethod("ResetFeedbackCombo", Private);
            float scale = (float)type.GetField("SourceScale", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
            var texture = new Texture2D(16, 18);
            var archived = new Sprite[10];
            try
            {
                type.GetField("comboFont", Private).SetValue(turnHud, null);
                for (int index = 0; index < archived.Length; index++)
                {
                    archived[index] = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * .5f);
                    sprites["game_eff_dmg_p" + index] = archived[index];
                }
                string path = global::AstralOath.Client.Core.NodeLabel.Path("Hit Combo");
                record.Invoke(turnHud, null);
                Assert.That(feedback.Find(path), Is.Null, "The first hit must not open the combo.");
                for (int index = 1; index < 12; index++) record.Invoke(turnHud, null);
                var combo = feedback.Find(path);
                Assert.That(combo, Is.Not.Null, "The historical sprite set predates the bitmap font.");
                Assert.That(combo.GetComponentsInChildren<GameText>(), Is.Empty);
                var digits = combo.GetComponentsInChildren<Image>().Where(image => archived.Contains(image.sprite)).ToArray();
                Assert.That(digits.Select(image => image.sprite), Is.EqualTo(new[] { archived[2], archived[1] }));
                Assert.That(digits[0].rectTransform.anchoredPosition, Is.EqualTo(new Vector2(130, 42) * scale));
                Assert.That(digits[1].rectTransform.anchoredPosition, Is.EqualTo(new Vector2(90, 42) * scale));
                Assert.That(digits[0].rectTransform.sizeDelta, Is.EqualTo(new Vector2(16, 18) * scale));
                reset.Invoke(turnHud, null);
                Assert.That(combo.gameObject.activeSelf, Is.False);
                record.Invoke(turnHud, null);
                record.Invoke(turnHud, null);
                Assert.That(combo.GetComponentsInChildren<Image>().Where(image => archived.Contains(image.sprite)).Single(), Is.SameAs(digits[0]));
            }
            finally
            {
                reset.Invoke(turnHud, null);
                foreach (var sprite in archived) if (sprite) UnityEngine.Object.Destroy(sprite);
                UnityEngine.Object.Destroy(texture);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator FiveOverheadStatusIconsWrapAfterThreeAndCompactWhenRemoved()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var view = ((IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation))["enemy-1"];
            var icons = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front/Frame/Status Icons"));
            var apply = view.GetType().GetMethod("ApplyStatus");
            foreach (var item in new[]
            {
                (BattleStatusKind.SpeedUp, 2), (BattleStatusKind.Barrier, 2), (BattleStatusKind.Immunity, 1),
                (BattleStatusKind.AttackUp, 1), (BattleStatusKind.DefenseUp, 1)
            })
            {
                var status = Activator.CreateInstance(typeof(BattleStatusSnapshot), Private, null,
                    new object[] { item.Item1, item.Item2, 1000 }, null);
                apply.Invoke(view, new[] { status });
            }

            AssertLayout(new[] { "stic_speed_up", "stic_protect", "stic_debuf_impossible", "stic_att_up", "stic_def_up" });
            Capture("status-wrap-three");
            view.GetType().GetMethod("RemoveStatus").Invoke(view, new object[] { BattleStatusKind.Immunity });
            AssertLayout(new[] { "stic_speed_up", "stic_protect", "stic_att_up", "stic_def_up" });
            yield return null;

            void AssertLayout(string[] expected)
            {
                var visible = icons.Cast<RectTransform>().Where(item => item.gameObject.activeSelf)
                    .OrderBy(item => item.anchoredPosition.y).ThenBy(item => item.anchoredPosition.x).ToArray();
                CollectionAssert.AreEqual(expected, visible.Select(item => global::AstralOath.Client.Common.SourceAssetKey.Of(item.GetComponent<Image>().sprite)));
                Assert.That(visible[3].GetSiblingIndex(), Is.LessThan(visible[0].GetSiblingIndex()),
                    "Upper row tiles must render behind the overlapping turn digits of the lower row.");
                float step = visible[0].rect.width;
                for (int index = 0; index < visible.Length; index++)
                {
                    Vector2 position = visible[index].anchoredPosition;
                    Assert.That(position.x, Is.EqualTo(index % 3 * step).Within(.01f), $"Column for {expected[index]}");
                    Assert.That(position.y, Is.EqualTo(index / 3 * step).Within(.01f), $"Row for {expected[index]}");
                }
            }
        }

        [UnityTest]
        public IEnumerator PoisonIconsKeepIndependentStacksAndRemoveOnlyTheExpiredOne()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var view = ((IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation))["enemy-1"];
            var icons = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front/Frame/Status Icons"));
            var apply = view.GetType().GetMethod("ApplyStatus");
            var remove = view.GetType().GetMethod("RemoveStatusInstance");
            var early = NewStatus(10, 1);
            var late = NewStatus(11, 2);
            apply.Invoke(view, new object[] { early });
            apply.Invoke(view, new object[] { late });
            CollectionAssert.AreEqual(new[] { "1", "2" }, Digits());
            remove.Invoke(view, new object[] { early });
            CollectionAssert.AreEqual(new[] { "2" }, Digits());
            yield return null;

            BattleStatusSnapshot NewStatus(ulong id, int turns) =>
                (BattleStatusSnapshot)Activator.CreateInstance(typeof(BattleStatusSnapshot), Private, null,
                    new object[] { BattleStatusKind.Poison, turns, 500, "ally-1", id }, null);
            string[] Digits() => icons.Cast<RectTransform>().Where(item => item.gameObject.activeSelf)
                .OrderBy(item => item.anchoredPosition.x)
                .Select(item => item.Find(global::AstralOath.Client.Core.NodeLabel.Path("Remaining Turns")).GetComponent<GameText>().text).ToArray();
        }

        [UnityTest]
        public IEnumerator NativeInvincibilityAuraFollowsItsStatusWithoutShowingShieldHealth()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var view = ((IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation))["ally-1"];
            var actor = (BattlePreviewActor)view.GetType().GetProperty("Actor").GetValue(view);
            var body = (Renderer)typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Private).GetValue(actor);
            var status = Activator.CreateInstance(typeof(BattleStatusSnapshot), Private, null,
                new object[] { BattleStatusKind.Invincible, 1, 0 }, null);
            view.GetType().GetMethod("ApplyStatus").Invoke(view, new[] { status });
            var aura = body.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Battle invincibility aura"));
            Assert.That(aura && aura.gameObject.activeSelf, Is.True);
            Assert.That(aura.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
            Assert.That(body.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Battle shield aura")), Is.Null);
            var previous = aura.position;
            body.transform.position += Vector3.right;
            Assert.That(aura.position.x - previous.x, Is.EqualTo(1f).Within(.001f));
            body.enabled = false;
            var tick = view.GetType().GetMethod("LateTick");
            var camera = map.GetComponentInParent<Canvas>().worldCamera;
            tick.Invoke(view, new object[] { camera });
            Assert.That(aura.gameObject.activeSelf, Is.False);
            body.enabled = true;
            tick.Invoke(view, new object[] { camera });
            Assert.That(aura.gameObject.activeSelf, Is.True);
            view.GetType().GetMethod("RemoveStatus").Invoke(view, new object[] { BattleStatusKind.Invincible });
            Assert.That(aura.gameObject.activeSelf, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator InjuryUsesTheOriginalTrackAndDoesNotResetTheRedTrail()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var view = ((IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation))["enemy-1"];
            var hp = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front/HP")).GetComponent<Image>();
            var injury = hp.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Injury")).GetComponent<Image>();
            var trail = hp.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Damage Trail")).GetComponent<Image>();
            void Call(string method, params object[] args) => view.GetType().GetMethod(method).Invoke(view, args);

            Call("SetHealthCapacity", 1000, 1000);
            Call("SetHealth", 1000L, 1000);
            Call("ApplyDamageHit", 400, 1000, true);
            Call("SetHealthCapacity", 1000, 800);
            Assert.That(hp.fillAmount, Is.EqualTo(.6f).Within(.001f));
            Assert.That(injury.enabled, Is.True);
            Assert.That((Color32)injury.color, Is.EqualTo(new Color32(129, 50, 45, 255)));
            Assert.That(injury.rectTransform.anchorMax.x - injury.rectTransform.anchorMin.x, Is.EqualTo(.2f).Within(.001f));
            Assert.That(trail.enabled, Is.True);
            Call("TickVisual", 1.35f);
            Assert.That(trail.enabled, Is.False);
            Assert.That(injury.enabled, Is.True);
            yield return null;
        }

        // 无参数。返回 IEnumerator。检查当前角色生命网格的裂伤占位，覆盖满血、治疗、叠加、换人和初始快照。
        [UnityTest]
        public IEnumerator InjuryPersistsInTheActiveHealthMeshUntilTheCapResets()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var view = ((IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation))["enemy-1"];
            var bar = map.Require<Image>("activeHpFill");
            var redraw = bar.GetType().GetMethod("OnPopulateMesh", Private, null, new[] { typeof(VertexHelper) }, null);
            var actor = host.SimulationSnapshot.GetUnit("enemy-1");
            void Select(BattleUnitSnapshot unit) => simulation.GetType().GetMethod("ShowActorPortrait", Private)
                .Invoke(simulation, new object[] { unit, true });
            void Call(string name, params object[] args) => view.GetType().GetMethod(name).Invoke(view, args);
            void Check(float green, float damaged)
            {
                using var mesh = new VertexHelper();
                redraw.Invoke(bar, new object[] { mesh });
                var rect = bar.GetPixelAdjustedRect();
                float width = rect.width - Mathf.Min(rect.width * .25f, rect.height * .36f);
                float first = 1f, last = 0f, greenEnd = 0f;
                var vertex = new UIVertex();
                for (int i = 0; i < mesh.currentVertCount; i++)
                {
                    mesh.PopulateUIVertex(ref vertex, i);
                    if (Mathf.Abs(vertex.position.y - rect.yMin) > .001f) continue;
                    float fraction = (vertex.position.x - rect.xMin) / width;
                    var tint = vertex.color;
                    if (tint.r == 129 && tint.g == 50 && tint.b == 45)
                    {
                        first = Mathf.Min(first, fraction);
                        last = Mathf.Max(last, fraction);
                    }
                    if (tint.g > tint.r) greenEnd = Mathf.Max(greenEnd, fraction);
                }
                Assert.That(first, Is.EqualTo(1f - damaged).Within(.001f), "裂伤起点");
                Assert.That(last, Is.EqualTo(damaged > 0 ? 1f : 0f).Within(.001f), "裂伤终点");
                Assert.That(greenEnd, Is.EqualTo(green).Within(.001f), "可恢复区间中的当前生命");
            }
            Select(actor);
            Check(1f, 0f);
            Call("SetHealthCapacity", 1000, 1000);
            Call("SetHealth", 600L, 1000);
            Call("SetHealthCapacity", 1000, 800);
            Check(.6f, .2f);
            Call("SetHealth", 800L, 800);
            Check(.8f, .2f);
            Assert.That(map.Require<GameText>("activeHp").text, Is.EqualTo("800/800"));
            Call("SetHealthCapacity", 1000, 650);
            Check(.65f, .35f);
            Select(host.SimulationSnapshot.GetUnit("ally-1"));
            Check(1f, 0f);
            Select(actor);
            Check(.65f, .35f);
            Call("SetHealthCapacity", 1000, 1000);
            Check(.65f, 0f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PoisonDamageUsesOneHealthChangeWithoutAuthoredHitFeedback()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var view = ((IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation))["enemy-1"];
            var health = view.GetType().GetField("presentedHealth", Private);
            int maximum = host.SimulationSnapshot.GetUnit("enemy-1").Stats.MaxHealth;
            view.GetType().GetMethod("SetHealth").Invoke(view, new object[] { 1000L, maximum });
            simulation.GetType().GetField("hitTimes", Private).SetValue(simulation, new[] { .1f, .4f, .8f });
            var damage = BattleDualAttackTimingTests.Event(BattleFlowEventKind.Damage, "ally-1", null, null,
                BattleActionOrigin.Primary, BattleStatusKind.Poison, amount: 80);
            int hitSounds = host.StartedHitSounds;
            var queue = (Queue<BattleFlowEvent>)simulation.GetType().GetField("playback", Private).GetValue(simulation);
            queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.Damage, "ally-1", null, null,
                BattleActionOrigin.Primary, BattleStatusKind.Bleed, amount: 10, target: "enemy-2"));

            simulation.GetType().GetMethod("Present", Private).Invoke(simulation, new object[] { damage });
            var trail = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front/HP/Damage Trail")).GetComponent<Image>();
            float start = trail.rectTransform.anchorMax.x;
            view.GetType().GetMethod("TickVisual").Invoke(view, new object[] { .5f });
            Assert.That(trail.rectTransform.anchorMax.x, Is.EqualTo(start).Within(.0001f));
            view.GetType().GetMethod("TickVisual").Invoke(view, new object[] { .2f });
            Assert.That(trail.rectTransform.anchorMax.x, Is.LessThan(start - .0001f),
                "Another target's pending bleed cannot hold this target's poison trail.");
            queue.Clear();
            Assert.That(health.GetValue(view), Is.EqualTo(920L));
            Assert.That(host.StartedHitSounds, Is.EqualTo(hitSounds));
            var feedback = (IList)simulation.GetType().GetField("pendingFeedback", Private).GetValue(simulation);
            Assert.That(feedback, Is.Empty, "Poison uses its own feedback instead of the previous skill's HIT sequence.");
            var hud = simulation.GetType().GetField("turnHud", Private).GetValue(simulation);
            Assert.That(hud.GetType().GetField("hitCount", Private).GetValue(hud), Is.EqualTo(0));
            yield return null;
        }

        [UnityTest]
        public IEnumerator SkillAndOverheadStatusHoldShowDetailsWithoutCasting()
        {
            var eventSystem = scene.GetRootGameObjects().Select(root => root.GetComponent<UnityEngine.EventSystems.EventSystem>())
                .Single(item => item);
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
            var ras = host.SimulationSnapshot.GetUnit("ally-1");
            simulation.GetType().GetField("displayedActor", Private).SetValue(simulation, ras);
            var s2 = map.Require<GameButton>("skill2");
            var pointer = new UnityEngine.EventSystems.PointerEventData(eventSystem)
            {
                pointerId = 4,
                button = UnityEngine.EventSystems.PointerEventData.InputButton.Left
            };
            var skillHold = s2.GetComponent<GameLongPress>();
            Assert.That(skillHold, Is.Not.Null);
            skillHold.OnPointerDown(pointer);
            yield return new WaitForSecondsRealtime(.55f);
            var inspection = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Battle Inspection"));
            var binder = (InspectionPanel)simulation.GetType().GetField("inspection", Private).GetValue(simulation);
            Assert.That(inspection.gameObject.activeSelf, Is.True);
            var labels = inspection.GetComponentsInChildren<GameText>();
            Assert.That(labels.Any(label => label.text.Contains("获得灵魂") && label.font.faceInfo.familyName == "EpicSeven"), Is.True);
            Assert.That(labels.Any(label => label.text.Contains("冷却时间3回合")), Is.True);
            var skillCard = inspection.GetComponentsInChildren<BindingMap>().Single(item => item.Require<GameText>("title").text == "指挥一击");
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(skillCard.Require<Image>("background").sprite), Is.EqualTo("_box_equip_0"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(skillCard.Require<Image>("burnDivider").sprite), Is.EqualTo("_bar_2"));
            var primary = (RectTransform)skillCard.transform;
            Assert.That(inspection.GetComponent<Canvas>().overrideSorting, Is.True);
            var secondary = (RectTransform)inspection.GetComponentsInChildren<BindingMap>()
                .Single(item => item.Require<GameText>("title").text == "夹攻").transform;
            Assert.That(primary.anchoredPosition.x, Is.GreaterThan(secondary.anchoredPosition.x));
            var primaryBounds = BoundsIn(primary, (RectTransform)inspection);
            var relatedBounds = BoundsIn(secondary, (RectTransform)inspection);
            Assert.That(primaryBounds.yMax - relatedBounds.yMax, Is.InRange(26f, 32f),
                "The associated card starts at the main card's top edge.");
            var viewport = skillCard.Require<ScrollRect>("scroll").viewport;
            var contentBounds = BoundsIn(viewport, primary);
            Assert.That(contentBounds.xMin - primary.rect.xMin, Is.GreaterThanOrEqualTo(56f));
            Assert.That(primary.rect.xMax - contentBounds.xMax, Is.GreaterThanOrEqualTo(56f));
            Assert.That(contentBounds.yMin - primary.rect.yMin, Is.GreaterThanOrEqualTo(42f));
            Assert.That(skillCard.Require<Image>("background").material.name, Is.EqualTo("InfoPanelSkill"),
                "Skill panel must use reference alpha transfer with soft edges.");
            var heldSkill = (RectTransform)s2.transform;
            float heldSkillCenter = ((RectTransform)inspection).InverseTransformPoint(heldSkill.position).x;
            Assert.That(primary.anchoredPosition.x + primary.rect.width, Is.InRange(heldSkillCenter - 135f, heldSkillCenter),
                "Keep the skill card to the left of the selected skill.");
            Assert.That(labels.Any(label => label.text.Contains("灵魂燃烧效果")), Is.True);
            Assert.That(labels.Any(label => label.text == "夹攻"), Is.True);
            Assert.That(labels.Any(label => label.text.Contains("强化技能")), Is.True);
            yield return new WaitForSecondsRealtime(.20f);
            Capture("long-press-skill", new Vector2Int(2608, 1200));
            skillHold.OnPointerUp(pointer);
            s2.OnPointerClick(pointer);
            Assert.That(host.SimulationSnapshot.LastCommandSequence, Is.Zero);
            var release=VerifyReleased();
            while(release.MoveNext())yield return release.Current;

            var view = ((IDictionary)simulation.GetType().GetField("views", Private).GetValue(simulation))["ally-1"];
            var status = (BattleStatusSnapshot)Activator.CreateInstance(typeof(BattleStatusSnapshot),
                Private, null, new object[] { BattleStatusKind.DefenseUp, 2, 6000 }, null);
            view.GetType().GetMethod("ApplyStatus").Invoke(view, new object[] { status });
            var icon = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Allies/01 Front/Frame/Status Icons")).GetChild(0);
            var buffHold = icon.GetComponent<GameLongPress>();
            Assert.That(buffHold, Is.Not.Null);
            buffHold.OnPointerDown(pointer);
            yield return new WaitForSecondsRealtime(.55f);
            Assert.That(inspection.gameObject.activeSelf, Is.True);
            labels = inspection.GetComponentsInChildren<GameText>();
            Assert.That(labels.Any(label => label.text == "防御力提升"), Is.True);
            Assert.That(labels.Any(label => label.text.Contains("60%") && label.font.faceInfo.familyName == "EpicSeven"), Is.True);
            Assert.That(labels.Any(label => label.text.Contains("剩余")), Is.False);
            var effectCard = inspection.GetComponentsInChildren<BindingMap>().Single();
            var effectBounds = BoundsIn((RectTransform)effectCard.transform, (RectTransform)inspection);
            var iconBounds = BoundsIn((RectTransform)icon, (RectTransform)inspection);
            Assert.That(effectBounds.xMin - iconBounds.xMax, Is.InRange(60f, 85f));
            Assert.That(effectBounds.yMin - iconBounds.center.y, Is.InRange(0f, 34f));
            var iconRect = (RectTransform)icon;
            Vector2 originalIconPosition = iconRect.anchoredPosition;
            iconRect.anchoredPosition += new Vector2(25f, 14f);
            binder.Tick();
            var movedEffect = BoundsIn((RectTransform)effectCard.transform, (RectTransform)inspection);
            var movedIcon = BoundsIn(iconRect, (RectTransform)inspection);
            Assert.That(movedEffect.xMin - effectBounds.xMin, Is.EqualTo(movedIcon.xMin - iconBounds.xMin).Within(.1f));
            Assert.That(movedEffect.yMin - effectBounds.yMin, Is.EqualTo(movedIcon.yMin - iconBounds.yMin).Within(.1f));
            iconRect.anchoredPosition = originalIconPosition;
            binder.Tick();
            yield return new WaitForSecondsRealtime(.20f);
            Capture("long-press-status", new Vector2Int(2608, 1200));
            buffHold.OnPointerExit(pointer);
            release=VerifyReleased();
            while(release.MoveNext())yield return release.Current;
            buffHold.OnPointerUp(pointer);

            IEnumerator VerifyReleased()
            {
                var opacity=inspection.GetComponent<CanvasGroup>();
                Assert.That(binder.IsOpen,Is.False,"Releasing the hold must immediately stop blocking battle input.");
                Assert.That(opacity.interactable,Is.False);
                Assert.That(inspection.gameObject.activeSelf,Is.True,"Keep the visual surface alive for its exit.");
                Assert.That(opacity.alpha,Is.GreaterThan(0f));
                yield return new WaitForSecondsRealtime(.16f);
                // Unity coroutines and the Task continuations of the fade run in different player-loop phases.
                for(int frame=0;frame<3 && inspection.gameObject.activeSelf;frame++)yield return null;
                Assert.That(opacity.alpha,Is.EqualTo(0f));
                Assert.That(inspection.gameObject.activeSelf,Is.False);
            }
        }

        private static Rect BoundsIn(RectTransform rect, RectTransform space)
        {
            var min = space.InverseTransformPoint(rect.TransformPoint(rect.rect.min));
            var max = space.InverseTransformPoint(rect.TransformPoint(rect.rect.max));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        void Capture(string name, Vector2Int? requestedSize = null)
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_UNIT_CAPTURE_DIR") ??
                Environment.GetEnvironmentVariable("ASTRAL_BATTLE_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(output)) return;
            Directory.CreateDirectory(output);
            var camera = map.GetComponentInParent<Canvas>().worldCamera;
            var size = requestedSize ?? new Vector2Int(camera.pixelWidth, camera.pixelHeight);
            int width = size.x, height = size.y;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            var previous = camera.targetTexture; var previousActive = RenderTexture.active;
            var rect = camera.rect; var aspect = camera.aspect;
            var viewport = camera.GetComponent<BattlePreviewViewport>();
            var apply = typeof(BattlePreviewViewport).GetMethod("ApplyScreen", Private);
            try
            {
                camera.targetTexture = target;
                if (requestedSize.HasValue) apply.Invoke(viewport, new object[] { size, new Rect(Vector2.zero, size) });
                camera.Render();
                if (requestedSize.HasValue) apply.Invoke(viewport, new object[] { size, new Rect(Vector2.zero, size) });
                Canvas.ForceUpdateCanvases();
                var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(host);
                simulation.GetType().GetMethod("Tick").Invoke(simulation, new object[] { 0f });
                Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height),0,0); image.Apply(false,false);
                File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previous;
                if (requestedSize.HasValue)
                    apply.Invoke(viewport, new object[] { new Vector2Int(Screen.width, Screen.height), Screen.safeArea });
                camera.rect = rect; camera.aspect = aspect;
                RenderTexture.active = previousActive; RenderTexture.ReleaseTemporary(target); UnityEngine.Object.Destroy(image);
            }
        }
        static float Width(RectTransform rect, Camera camera)
        {
            var a = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(new Vector3(rect.rect.xMin, 0, 0)));
            var b = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(new Vector3(rect.rect.xMax, 0, 0)));
            return Vector2.Distance(a,b);
        }
    }
}
#endif
