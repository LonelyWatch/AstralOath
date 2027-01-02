#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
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
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using AstralOath.Client.Skeletons;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Event-fixture visual evidence, not a claim of a live-server or original-video match.
    public sealed class BattleActionFeedbackVisualTests
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private Scene scene;
        private object feedback, onlineHud;

        [UnityTest]
        public IEnumerator TriggeredActionPlaysNativeChainSoundOnce()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var roots = scene.GetRootGameObjects();
            var host = roots.Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var cues = Field(Field(host, "simulation"), "actionFeedback");
            var actor = roots.SelectMany(x => x.GetComponentsInChildren<BattlePreviewActor>()).First();
            var sound = host.GetComponentsInChildren<AudioSource>(true).SingleOrDefault(a => a.clip && global::AstralOath.Client.Common.SourceAssetKey.Of(a.clip) == "ChainFlash");
            Assert.That(sound, Is.Not.Null, "Battle setup must provide the original stse_chain event.");
            Call(cues, "Clear", 100UL);
            ulong sequence = 101;
            foreach (var origin in new[] { BattleActionOrigin.Primary, BattleActionOrigin.ExtraAttack,
                BattleActionOrigin.Counter, BattleActionOrigin.DualAttack, BattleActionOrigin.Passive })
            {
                var action = Event(sequence++, BattleFlowEventKind.Action, origin, false);
                var before = UiAudioLifetimeTests.Playing(sound.clip);
                Call(cues, "PresentAction", action, actor);
                var after = UiAudioLifetimeTests.Playing(sound.clip);
                Assert.That(after.Except(before).Count(), Is.EqualTo(origin == BattleActionOrigin.Primary ? 0 : 1), origin.ToString());
                Call(cues, "PresentAction", action, actor);
                Assert.That(UiAudioLifetimeTests.Playing(sound.clip), Is.EquivalentTo(after), "Replayed events must stay silent.");
            }
            var chain = UiAudioLifetimeTests.Playing(sound.clip);
            Call(cues, "PresentExtraTurn", Event(sequence++, BattleFlowEventKind.ExtraTurnGranted, BattleActionOrigin.Primary, false), actor);
            Assert.That(UiAudioLifetimeTests.Playing(sound.clip), Is.EquivalentTo(chain), "The extra-turn banner has its own effect.");
            Call(cues, "SetPaused", true);
            yield return null;
            Assert.That(UiAudioLifetimeTests.Playing(sound.clip), Is.Empty);
            Call(cues, "SetPaused", false);
            Assert.That(UiAudioLifetimeTests.Playing(sound.clip), Is.EquivalentTo(chain));
        }

        [UnityTest]
        public IEnumerator NativeActionFlashesAndBothSoulBurnAvatarsRenderAndClear()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null; yield return null;
            var roots = scene.GetRootGameObjects();
            var host = roots.Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            Call(simulation, "SetPaused", true);
            var assets = (BattleSkillPresentationAsset[])Field(host, "skillAssets");
            Assert.That(assets.Any(a => a.source == "effect/stse_chain.cfx"), Is.True, "Regenerate BattleScene feedback asset references first.");
            feedback = Create("BattleActionFeedback", assets, null, null);
            var map = roots.SelectMany(x => x.GetComponentsInChildren<BindingMap>()).Single(candidate => candidate.name == global::AstralOath.Client.Core.NodeLabel.Format("BattleHud"));
            var onlineAssets = AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>(
                "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            var copyType = typeof(BattleOnlineTransitionAssets).GetNestedType("Copy", BindingFlags.NonPublic);
            var copy = copyType.GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new[] { Field(onlineAssets, "zhHans") });
            var releaseClip = (AudioClip)Field(onlineAssets, "soulBurnRelease");
            Assert.That(releaseClip, Is.Not.Null, "Online Battle must reference the original release clip.");
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(releaseClip), Is.EqualTo("SoulBurnRelease"));
            Assert.That(releaseClip.length, Is.EqualTo(1.6f).Within(.01f));
            var sprites = ((Sprite[])Field(host, "battleSprites")).GroupBy(s => global::AstralOath.Client.Common.SourceAssetKey.Of(s)).ToDictionary(g => g.Key, g => g.First());
            onlineHud = Create("BattleOnlineHud", map, new BattleOnlinePlayers("本方测试", "对方测试", "c1001", "c1005"), copy, sprites, onlineAssets, assets, true);
            var actor = roots.SelectMany(x => x.GetComponentsInChildren<BattlePreviewActor>()).First(x => global::AstralOath.Client.Core.NodeLabel.Original(x.name).StartsWith("Ras ", StringComparison.Ordinal));
            ulong sequence = 1;
            foreach (BattleSide side in new[] { BattleSide.Ally, BattleSide.Enemy })
            {
                var item = Event(sequence++, BattleFlowEventKind.Action, BattleActionOrigin.Primary, true);
                Assert.That(Call(feedback, "PresentAction", item, actor), Is.True);
                Call(onlineHud, "PlaySoulBurn", side);
                string sideName = side == BattleSide.Ally ? "Local" : "Opponent";
                var anchor = map.transform.parent.Find(global::AstralOath.Client.Core.NodeLabel.Path("Online PvP HUD/" + sideName + " Soul Burn Anchor"));
                Call(onlineHud, "Tick", 1f / 30f);
                yield return Capture("fixture-soul-burn-" + sideName.ToLowerInvariant() + "-onset");
                Call(onlineHud, "Tick", .25f - 1f / 30f);
                Assert.That(anchor.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled && r.GetComponent<MeshFilter>().sharedMesh.vertexCount > 0), Is.True);
                yield return Capture("fixture-soul-burn-" + sideName.ToLowerInvariant());
                // P2 13:41.2, 1920x1080. The white ring provides an independent scale
                // reference even when a beam endpoint already extends outside the camera.
                var ringRadius = SoulBurnAtlasRadius(anchor, new Rect(355, 2, 314, 314)) * .943f;
                Assert.That(ringRadius, Is.InRange(815f, 1100f), "Visible intro ring radius in 1080-high HUD units.");
                Call(onlineHud, "Tick", 2f);
                Assert.That(SoulBurnAtlasRadius(anchor, new Rect(842, 227, 100, 100)), Is.InRange(75f, 120f),
                    "The sustained avatar glow has its own scale after the opening flash.");
                Assert.That(anchor.GetComponentsInChildren<MeshRenderer>(), Is.Not.Empty,
                    "The authored avatar loop lasts until the action chain settles.");
                yield return Capture("fixture-soul-burn-" + sideName.ToLowerInvariant() + "-loop");
                Call(onlineHud, "FinishSoulBurn"); Call(onlineHud, "Tick", .2f);
                // All five authored emitters are was_pati; fallback normalization is intentionally not reversible.
                // Match their actual canonical identity while still requiring a live nonempty particle mesh.
                Assert.That(anchor.GetComponentsInChildren<MeshFilter>().Any(m =>
                    m.gameObject.name == global::AstralOath.Client.Core.NodeLabel.Format("HUD particle was_pati") && m.sharedMesh.vertexCount > 0), Is.True,
                    "Native particles remain visible after the short Spine fade.");
                yield return Capture("fixture-soul-burn-" + sideName.ToLowerInvariant() + "-drain");
                Call(onlineHud, "Tick", 2f);
                Assert.That(anchor.GetComponentsInChildren<MeshRenderer>(), Is.Empty);
            }
            foreach (var kind in new[] { BattleActionOrigin.Counter, BattleActionOrigin.DualAttack, BattleActionOrigin.ExtraAttack, BattleActionOrigin.Passive })
            {
                var item = Event(sequence++, BattleFlowEventKind.Action, kind, false);
                Assert.That(Call(feedback, "PresentAction", item, actor), Is.False);
                if (kind == BattleActionOrigin.Counter)
                {
                    Call(feedback, "Tick", .10f);
                    yield return Capture("fixture-action-counter-onset");
                    Call(feedback, "Tick", .08f);
                }
                else Call(feedback, "Tick", .18f);
                var actionRenderers = actor.GetComponentsInChildren<MeshRenderer>();
                Assert.That(actionRenderers.Any(r => r.transform.parent.name == global::AstralOath.Client.Core.NodeLabel.Format("stse_chain")), Is.True);
                Assert.That(actionRenderers.Any(r => r.transform.parent.name == global::AstralOath.Client.Core.NodeLabel.Format("stse_counter")), Is.False,
                    "Counter action onset uses lightning; the blue fists belong to status application.");
                yield return Capture("fixture-action-" + kind.ToString().ToLowerInvariant());
                Call(feedback, "Clear", 0UL);
            }
            Call(feedback, "PresentExtraTurn", Event(sequence, BattleFlowEventKind.ExtraTurnGranted, BattleActionOrigin.Primary, false), actor);
            Call(feedback, "Tick", .22f);
            yield return Capture("fixture-extra-turn");
            Call(feedback, "Clear", sequence);
            Assert.That(actor.GetComponentsInChildren<MeshRenderer>().Any(r => global::AstralOath.Client.Core.NodeLabel.Original(r.transform.parent.name).StartsWith("stse_", StringComparison.Ordinal)), Is.False);
        }

        // 验证命中时立即出字、人物中心堆叠及层级。无参数，返回 IEnumerator 驱动真实场景与画面采集。
        [UnityTest]
        public IEnumerator OrdinaryGainCuesStackAtImpactAtBodyCenterAboveHud()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            Call(simulation, "SetPaused", true);
            var unit = ((IDictionary)Field(simulation, "views"))["ally-1"];
            var actor = (BattlePreviewActor)unit.GetType().GetProperty("Actor", Instance).GetValue(unit);
            var words = Field(unit, "effectWords");
            var layer = (RectTransform)Field(words, "layer");
            var camera = (Camera)Field(simulation, "camera");
            Call(words, "Clear");
            simulation.GetType().GetField("actionDuration", Instance).SetValue(simulation, .9f);
            simulation.GetType().GetField("impactSeconds", Instance).SetValue(simulation, .4f);
            simulation.GetType().GetField("actionElapsed", Instance).SetValue(simulation, .39f);
            Call(simulation, "Present", Event(501, BattleFlowEventKind.StatusApplied, BattleActionOrigin.Primary, false, status: BattleStatusKind.SpeedUp));
            Call(simulation, "Present", Event(502, BattleFlowEventKind.StatusApplied, BattleActionOrigin.Primary, false, status: BattleStatusKind.Immunity));
            Call(simulation, "ShowDueFeedback");
            var active = (IList)Field(words, "active");
            Assert.That(active.Count, Is.Zero, "尚未命中时不能提前显示。");
            simulation.GetType().GetField("actionElapsed", Instance).SetValue(simulation, .4f);
            Call(simulation, "ShowDueFeedback");
            Call(unit, "TickEffectWords", .18f);
            Call(Field(simulation, "actionFeedback"), "Tick", .18f);
            Call(unit, "LateTick", camera);
            Assert.That(active.Count, Is.EqualTo(2));
            var canvas = layer.GetComponent<Canvas>();
            Assert.That(canvas && canvas.overrideSorting && canvas.sortingOrder > canvas.rootCanvas.sortingOrder, Is.True);
            var point = RectTransformUtility.WorldToScreenPoint(canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null : canvas.rootCanvas.worldCamera, layer.position);
            object[] target = { "target", Vector3.zero };
            Assert.That(Call(actor, "TryGetPresentationAnchor", target), Is.True);
            Assert.That(Vector2.Distance(point, camera.WorldToScreenPoint((Vector3)target[1])), Is.LessThan(3f));
            Assert.That(layer.GetChild(0).position.y, Is.GreaterThan(layer.GetChild(1).position.y));
            foreach (string effect in new[] { "stse_speed_up", "stse_immune_weak" })
            {
                var cue = actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Native Feedback " + effect));
                Assert.That(cue && cue.gameObject.activeInHierarchy, Is.True, effect);
            }
            yield return Capture("body-status-stack");
            simulation.GetType().GetField("actionElapsed", Instance).SetValue(simulation, .9f);
            Call(simulation, "ShowDueFeedback");
            Assert.That(active.Count, Is.EqualTo(2), "技能结束时不能重复出字。");
            // A dungeon boss has no floating health plate, but still shows its effects.
            Call(unit, "SetBossMarkerHidden", true);
            Call(unit, "LateTick", camera);
            Assert.That(layer.gameObject.activeInHierarchy, Is.True);
            Assert.That(layer.GetComponentInParent<Canvas>().overrideSorting, Is.True);
            Call(words,"Clear");
            Call(simulation,"ShowStatusWord",unit,BattleStatusKind.Poison);
            Call(unit,"TickEffectWords",.15f);
            Call(unit,"LateTick",camera);
            yield return Capture("Poison");
            var label=layer.GetComponentInChildren<AstralOath.Client.Common.GameText>();
            var badge=label.transform.parent.GetComponentInChildren<UnityEngine.UI.Image>().rectTransform;
            label.ForceMeshUpdate();
            Assert.That(label.textInfo.characterInfo[0].bottomLeft.x,Is.GreaterThan(badge.anchoredPosition.x+badge.rect.width*.5f+1));
        }

        // 无参数，返回 IEnumerator。分批给实景四人施加强化、回血和移除粒子，验证叠加光不会盖住前排。
        [UnityTest]
        public IEnumerator PartyFeedbackKeepsLocalGlowAndReadableSymbols()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            Call(simulation, "SetPaused", true);
            var views = (IDictionary)Field(simulation, "views");
            var party = Enumerable.Range(1, 4).Select(i => views["ally-" + i]).ToArray();
            var actors = party.Select(view => (BattlePreviewActor)view.GetType().GetProperty("Actor", Instance)
                .GetValue(view)).ToArray();
            var packs = new[] { "Shared", "C3103" }.Select(id => AssetDatabase.LoadAssetAtPath<BattleHeroAssets>(
                "Assets/Game/Modules/BattleScene/Res/Roster/" + id + ".asset"));
            var assets = packs.SelectMany(pack => pack.skillAssets).GroupBy(a => a.source).Select(g => g.First()).ToArray();
            feedback = Create("BattleActionFeedback", assets, null, null);
            var issues = new List<string>();
            ulong sequence = 1200;
            var sets = new[]
            {
                Enumerable.Repeat(BattleStatusKind.AttackUp, 4).ToArray(),
                new[] { BattleStatusKind.DefenseUp, BattleStatusKind.Counter, BattleStatusKind.SpeedUp, BattleStatusKind.Immunity },
                new[] { BattleStatusKind.EvasionUp, BattleStatusKind.Immortality, BattleStatusKind.ReviveBuff, BattleStatusKind.Reflect },
                new[] { BattleStatusKind.CriticalChanceUp, BattleStatusKind.HitChanceUp, BattleStatusKind.GreaterAttackUp, BattleStatusKind.Escort }
            };
            for (int group = 0; group < sets.Length; group++)
            {
                for (int i = 0; i < actors.Length; i++)
                    Call(feedback, "PresentStatusGain", Event(sequence++, BattleFlowEventKind.StatusApplied,
                        BattleActionOrigin.Passive, false, status: sets[group][i]), actors[i]);
                Call(feedback, "Tick", group == 0 ? 1.12f : .42f);
                yield return Capture("party-status-" + group);
                for (int i = 0; i < actors.Length; i++)
                {
                    var actor = actors[i];
                    var body = (Renderer)actor.GetType().GetProperty("PresentationRenderer", Instance).GetValue(actor);
                    var cue = ((string Source, string Bone))feedback.GetType().GetMethod("StatusCue",
                        BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { sets[group][i] });
                    var effect = actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Native Feedback " + cue.Source));
                    Assert.That(effect && effect.gameObject.activeSelf, Is.True, sets[group][i].ToString());
                    foreach (var renderer in effect.GetComponentsInChildren<MeshRenderer>())
                    {
                        if (renderer.sortingOrder != body.sortingOrder) issues.Add(effect.name + " 越过前排层级");
                        if (group != 0) continue;
                        var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                        var colors = mesh.colors;
                        var materials = renderer.sharedMaterials;
                        float solid = 0f, glow = 0f;
                        for (int index = 0; index < mesh.subMeshCount; index++)
                        {
                            float peak = mesh.GetTriangles(index).Select(v => colors[v].a).DefaultIfEmpty(0f).Max();
                            if (materials[index].GetInt("_DstBlend") == (int)UnityEngine.Rendering.BlendMode.One)
                                glow = Mathf.Max(glow, peak);
                            else solid = Mathf.Max(solid, peak);
                        }
                        if (solid < .9f || glow <= 0 || glow > .55f) issues.Add($"剑身和光晕的峰值不合理 {solid:F2} / {glow:F2}");
                    }
                }
                Call(feedback, "Tick", 6f);
            }
            for (int i = 0; i < actors.Length; i++)
            {
                if (i < 2) Call(feedback, "PresentHealing", Event(sequence++, BattleFlowEventKind.Healing,
                    BattleActionOrigin.Primary, false, 120), actors[i]);
                else Call(feedback, "PresentDispel", Event(sequence++, BattleFlowEventKind.StatusRemoved,
                    BattleActionOrigin.Primary, false, status: i == 2 ? BattleStatusKind.AttackUp : BattleStatusKind.DefenseDown),
                    actors[i], i == 2);
            }
            Call(feedback, "Tick", .23f);
            yield return Capture("party-particles");
            foreach (var actor in actors)
            {
                var emitters = actor.GetComponentsInChildren<MeshRenderer>().Where(r =>
                    r.sharedMaterial && r.sharedMaterial.name == "Source particle material").ToArray();
                Assert.That(emitters, Is.Not.Empty);
                foreach (var emitter in emitters)
                {
                    float opacity = emitter.sharedMaterial.GetFloat("_PresentationOpacity");
                    if (emitter.sharedMaterial.GetInt("_DstBlend") == (int)UnityEngine.Rendering.BlendMode.One &&
                        (opacity <= 0f || opacity > .45f)) issues.Add(emitter.name + " 光晕过强或丢失");
                }
            }
            Call(feedback, "Tick", 6f);
            for (int i = 0; i < party.Length; i++)
                Call(party[i], "ApplyStatus", Event(sequence++, BattleFlowEventKind.StatusApplied, BattleActionOrigin.Primary,
                    false, status: i % 2 == 0 ? BattleStatusKind.Barrier : BattleStatusKind.Invincible, statusStrength: 4000).Status);
            foreach (var view in party) Call(view, "SyncStatusEffects", .42f);
            yield return Capture("party-auras");
            Assert.That(issues, Is.Empty, string.Join(", ", issues));
        }

        [UnityTest]
        public IEnumerator RemovingStatusPlaysShortParticleBurstAtRecipient()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            var roots = scene.GetRootGameObjects();
            var host = roots.Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            Call(simulation, "SetPaused", true);
            var cues = Field(simulation, "actionFeedback");
            var views = (IDictionary)Field(simulation, "views");
            var actors = new[] { "ally-1", "enemy-1" }.Select(id =>
                (BattlePreviewActor)views[id].GetType().GetProperty("Actor", Instance).GetValue(views[id])).ToArray();
            Call(simulation, "Present", Event(600, BattleFlowEventKind.StatusRemoved, BattleActionOrigin.Primary,
                false, status: BattleStatusKind.AttackUp, statusTurns: 1));
            Call(simulation, "ShowDueFeedback");
            Assert.That(actors[0].transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Native Feedback stse_del_buff")), Is.Null,
                "Natural expiration must not produce a dispel burst.");
            Call(simulation, "Present", Event(601, BattleFlowEventKind.StatusRemoved, BattleActionOrigin.Primary,
                false, status: BattleStatusKind.AttackUp, sourceId: "enemy-1"));
            Call(simulation, "Present", Event(602, BattleFlowEventKind.StatusRemoved, BattleActionOrigin.Primary,
                false, status: BattleStatusKind.DefenseDown, sourceId: "enemy-2", targetId: "enemy-1"));
            Call(simulation, "ShowDueFeedback");
            Call(cues, "Tick", .18f);
            var bursts = actors.Select((actor, i) => actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path(
                "Native Feedback stse_del_" + (i == 0 ? "buff" : "debuff")))).ToArray();
            foreach (var burst in bursts)
            {
                Assert.That(burst && burst.gameObject.activeInHierarchy, Is.True);
                Assert.That(burst.GetComponentsInChildren<MeshFilter>().Sum(m => m.sharedMesh.vertexCount), Is.GreaterThan(0));
            }
            yield return Capture("dispel-and-cleanse");
            Call(cues, "Tick", .3f);
            yield return Capture("dispel-and-cleanse-tail");
            Call(cues, "Tick", 4f);
            Assert.That(bursts.All(x => !x.gameObject.activeSelf), Is.True);
        }

        // 无参数。返回 IEnumerator，验证被动派生的群攻在发动者头顶只提示一次。
        [UnityTest]
        public IEnumerator PolitisResponseAnnouncesItsPassiveOnce() =>
            CheckPassiveWord("c1112", "c_politis_skill_02", "行星的引导者", "enemy-1");

        // 无参数。返回 IEnumerator，验证群体治疗显示被动名而非派生技能名。
        [UnityTest]
        public IEnumerator ElenaResponseAnnouncesItsPassiveOnce() =>
            CheckPassiveWord("c1091", "c_elena_skill_02", "守护权能", "ally-1");

        // 无参数。返回 IEnumerator，普通技能的派生攻击不应冒充被动。
        [UnityTest]
        public IEnumerator ActiveFollowUpDoesNotAnnounceAPassive() =>
            CheckPassiveWord("c1100", "c_alensia_skill_02", null, "enemy-1");

        // hero、graph、expected、target 分别为英雄、派生演出、被动名与目标标识。返回 IEnumerator。
        private IEnumerator CheckPassiveWord(string hero, string graph, string expected, string target)
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene(hero);
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            var caster = host.SimulationSnapshot.CurrentActorId;
            var unit = ((IDictionary)Field(simulation, "views"))[caster];
            var words = Field(unit, "effectWords");
            Call(words, "Clear");
            Call(simulation, "Present", BattleDualAttackTimingTests.Event(BattleFlowEventKind.Action, caster,
                hero + ".s4", graph, BattleActionOrigin.ExtraAttack, target: target));
            var layer = (RectTransform)Field(words, "layer");
            var labels = layer.GetComponentsInChildren<GameText>(true).Where(t => t.gameObject.activeSelf).ToArray();
            if (expected == null)
            {
                Assert.That(((IList)Field(words, "active")).Count, Is.Zero);
                yield break;
            }
            Assert.That(labels.Select(t => t.text), Does.Contain(expected));
            Assert.That(((IList)Field(words, "active")).Count, Is.EqualTo(1));
            Assert.That(layer.GetComponentsInChildren<Image>(true).Any(i => i.enabled && i.sprite), Is.False);
            Assert.That((Color32)labels.Single(t => t.text == expected).color, Is.EqualTo(new Color32(247, 218, 137, 255)));
            for (int i = 0; i < 12; ++i) Call(simulation, "Tick", 1f / 60f);
            Call(simulation, "SetPaused", true);
            yield return Capture("passive-" + hero);
        }

        // 无参数。返回 IEnumerator。受伤、治疗、生命上限与资源以当前头像所对应的表现值同步，不能串到对方。
        [UnityTest]
        public IEnumerator ActivePanelTracksThePresentedActor()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1004");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            var map = host.GetComponentInChildren<BindingMap>();
            var hp = map.Require<GameText>("activeHp");
            var bar = map.Require<Image>("activeHpFill");
            var actor = host.SimulationSnapshot.GetUnit(host.SimulationSnapshot.CurrentActorId);
            var views = (IDictionary)Field(simulation, "views");
            var view = views[actor.InstanceId];
            int max = actor.MaximumHealth;
            Call(simulation, "ShowActorPortrait", actor, true);
            Call(view, "ApplyDamageHit", 120, max, false);
            Assert.That(hp.text, Is.EqualTo($"{max - 120}/{max}"));
            Assert.That(bar.fillAmount, Is.EqualTo((max - 120f) / max).Within(.0001f));
            yield return Capture("active-health");
            Call(view, "AdjustHealth", 70, max);
            Assert.That(hp.text, Is.EqualTo($"{max - 50}/{max}"));
            Call(view, "SetHealthCapacity", max, max - 80);
            Assert.That(hp.text, Is.EqualTo($"{max - 80}/{max - 80}"));
            Assert.That(bar.fillAmount, Is.EqualTo(1f));
            var resource = map.Require<GameObject>("activeResource");
            var count = map.Require<GameText>("activeResourceCount");
            int cap = actor.Resource.Maximum;
            Call(view, "SetResource", cap);
            Assert.That(count.text, Is.EqualTo($"{cap}/{cap}"));
            Call(view, "SetHealth", 0L, max - 80);
            Assert.That(hp.text, Is.EqualTo($"0/{max - 80}"));
            Assert.That(resource.activeSelf, Is.False);
            Call(view, "SetHealth", 500L, max - 80);
            Assert.That(hp.text, Is.EqualTo($"500/{max - 80}"));
            Assert.That(resource.activeSelf, Is.True);
            Assert.That(count.text, Is.EqualTo($"{cap}/{cap}"));
            var other = host.SimulationSnapshot.GetUnit("enemy-1");
            Call(simulation, "ShowActorPortrait", other, false);
            Call(view, "SetHealth", 0L, max - 80);
            Call(view, "SetResource", 0);
            Assert.That(hp.text, Is.EqualTo($"{other.CurrentHealth}/{other.MaximumHealth}"));
            Assert.That(resource.activeSelf, Is.False);
            Assert.That(count.text, Is.Empty);
        }

        // 无参数。返回 IEnumerator。在末击出现额外回合提示，金环和动作都结束前不能切入新回合。
        [UnityTest]
        public IEnumerator ExtraTurnWaitsForActionAndBlocksTurnStartUntilRingEnds()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            var caster = host.SimulationSnapshot.CurrentActorId;
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var actorView = ((IDictionary)Field(simulation, "views"))[caster];
            var actor = (BattlePreviewActor)actorView.GetType().GetProperty("Actor", Instance).GetValue(actorView);
            // 无参数。返回 Transform，获取当前金环主层，用它而非容器的世界坐标检查对齐。
            Transform RingLayer() => actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Native Feedback stse_addturn/stse_addturn_renew"));
            // 无参数。返回 bool，金环是否实际可见。
            bool Ring() => RingLayer()?.gameObject.activeInHierarchy == true;
            // 无参数。返回 Vector3，当前动作的躯干位置，检查主层和粒子共用的中心。
            Vector3 CheckCenter()
            {
                object[] args = { "target", Vector3.zero };
                Assert.That(Call(actor, "TryGetPresentationAnchor", args), Is.True);
                Vector3 torso = (Vector3)args[1];
                Assert.That(Vector3.Distance(RingLayer().position, torso), Is.LessThan(.001f), "金环中心应随身体移动");
                return torso;
            }
            var start = Event(303, BattleFlowEventKind.TurnStarted, BattleActionOrigin.Primary, false, sourceId: caster);
            queue.Enqueue(Event(301, BattleFlowEventKind.ExtraTurnGranted, BattleActionOrigin.Primary, false, sourceId: caster, targetId: caster));
            queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.Damage, caster, "c1001.s1", null, BattleActionOrigin.Primary));
            queue.Enqueue(Event(302, BattleFlowEventKind.TurnEnded, BattleActionOrigin.Primary, false, sourceId: caster));
            queue.Enqueue(start);
            Call(simulation, "Present", BattleDualAttackTimingTests.Event(BattleFlowEventKind.Action, caster,
                "c1001.s1", "c_ras_skill_01", BattleActionOrigin.Primary));
            const float dt = 1f / 60f;
            for (int frame = 0; frame < 480 && !Ring(); ++frame) Call(simulation, "Tick", dt);
            Assert.That(Ring(), Is.True, "Expected native ONE MORE TURN.");
            float shown = (float)Field(simulation, "actionElapsed");
            float last = ((float[])Field(simulation, "hitTimes")).DefaultIfEmpty((float)Field(simulation, "impactSeconds")).Last();
            Assert.That(shown, Is.InRange(last - .0001f, last + .04f), "金环应紧随最后一击，不能等回到待机位。");
            Assert.That(queue.Contains(start), Is.True);
            var firstCenter = CheckCenter();
            for (int i = 0; i < 12; ++i) Call(simulation, "Tick", dt);
            var pauseCenter = CheckCenter();
            var layer = (RectTransform)Field(Field(actorView, "effectWords"), "layer");
            Assert.That(layer.GetComponentsInChildren<GameText>().Any(label => label.text == "额外回合"), Is.False,
                "原生金环含有提示文字，不能再叠加一行中文。");
            Call(simulation, "SetPaused", true);
            Call(simulation, "Tick", 2f);
            Assert.That(Ring(), Is.True);
            Assert.That(Vector3.Distance(CheckCenter(), pauseCenter), Is.LessThan(.001f));
            yield return Capture("turn-ring");
            Call(simulation, "SetPaused", false);
            float travel = 0f;
            int frames = 12;
            while (Ring() && frames++ < 180)
            {
                travel = Mathf.Max(travel, Vector3.Distance(CheckCenter(), firstCenter));
                Assert.That(queue.Contains(start), Is.True);
                Assert.That(simulation.GetType().GetProperty("CanAct", Instance).GetValue(simulation), Is.False);
                Call(simulation, "Tick", dt);
            }
            Assert.That(Ring(), Is.False);
            Assert.That(travel, Is.GreaterThan(.05f), "须覆盖从末击到归位的移动段");
            Call(simulation, "Tick", dt);
            Assert.That(queue.Contains(start), Is.False);
            Assert.That(frames, Is.InRange(32, 120));
            Debug.Log($"Extra turn cue visible for {frames} frames at 60 fps.");
        }

        // 无参数。返回 IEnumerator。早于派生攻击的授权不得抢在追加伤害前，未交给受益人的回合不播放金环。
        [UnityTest]
        public IEnumerator ExtraTurnWaitsForFollowUpAndAdditionalHitAndCancelsOnDifferentActor()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            string caster = host.SimulationSnapshot.CurrentActorId;
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var cues = Field(simulation, "actionFeedback");
            // 无参数，返回 bool，当前金环是否占用回合交接。
            bool Playing() => (bool)cues.GetType().GetProperty("PlayingExtraTurn", Instance).GetValue(cues);
            const BattleActionOrigin primary = BattleActionOrigin.Primary, extra = BattleActionOrigin.ExtraAttack;
            queue.Enqueue(Event(401, BattleFlowEventKind.ExtraTurnGranted, primary, false, sourceId: caster, targetId: caster));
            queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.Damage, caster, "c1001.s1", null, primary));
            var followUp = BattleDualAttackTimingTests.Event(BattleFlowEventKind.Action, caster, "c1001.s2", "c_ras_skill_02", extra);
            queue.Enqueue(followUp);
            queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.Damage, caster, "c1001.s2", null, extra));
            queue.Enqueue(BattlePresentationWire.Event(405, 1, BattleFlowEventKind.Damage, caster, "enemy-1", 73,
                "c1001.s2", null, extra, null, null, null, null, BattleHitKind.None, null, false, null, null, isAdditionalDamage: true));
            queue.Enqueue(Event(406, BattleFlowEventKind.TurnEnded, primary, false, sourceId: caster));
            var start = Event(407, BattleFlowEventKind.TurnStarted, primary, false, sourceId: caster);
            queue.Enqueue(start);
            Call(simulation, "Present", BattleDualAttackTimingTests.Event(BattleFlowEventKind.Action, caster,
                "c1001.s1", "c_ras_skill_01", primary));
            const float dt = 1f / 60f;
            for (int i = 0; i < 600 && !Playing(); ++i) Call(simulation, "Tick", dt);
            Assert.That(Playing(), Is.True);
            Assert.That(queue.Contains(followUp), Is.False);
            Assert.That(queue.Contains(start), Is.True);
            float final = (float)Field(simulation, "lastDamageImpact");
            Assert.That(final, Is.GreaterThan(((float[])Field(simulation, "hitTimes")).Last()));
            Assert.That((float)Field(simulation, "actionElapsed"), Is.InRange(final - .0001f, final + .04f));
            for (int i = 0; i < 300 && queue.Count > 0; ++i) Call(simulation, "Tick", dt);
            Assert.That(queue, Is.Empty);
            Assert.That(Playing(), Is.False);

            // 在授予后改由其他人接棒，不能沿用旧授权。故意省略 TurnEnded，覆盖从回合开始恢复的事件批次。
            queue.Enqueue(Event(408, BattleFlowEventKind.ExtraTurnGranted, primary, false, sourceId: caster, targetId: caster));
            queue.Enqueue(Event(409, BattleFlowEventKind.TurnStarted, primary, false, sourceId: "enemy-1"));
            Call(simulation, "Tick", dt);
            Assert.That(Playing(), Is.False);
            Assert.That(queue, Is.Empty);
            Assert.That(Field(simulation, "pendingExtraTurn"), Is.Null);
        }

        // 归位仅剩一个浮点单位时，累计舞台时钟可能精度不足。用有界的两步预算重现，不让测试本身空转。
        [UnityTest]
        public IEnumerator HandoffConsumesTheLastFractionOfAFrame()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            var stage = Field(simulation, "skillPresentation");
            stage.GetType().GetField("time", Instance).SetValue(stage, 1.5f);
            simulation.GetType().GetField("actionElapsed", Instance).SetValue(simulation, .249999985f);
            simulation.GetType().GetField("actionDuration", Instance).SetValue(simulation, .25f);
            Call(simulation, "AdvancePresentation", 2e-8f);
            Assert.That((float)Field(simulation, "actionElapsed") == .25f, Is.True,
                "已提供足够时间到达交接点，不得因舞台时钟舍入重复等待。");
        }

        // 无参数。返回 IEnumerator。模拟命中后仍有全屏黑幕，验证恢复可见当帧开始且不会卡在回合交接处。
        [UnityTest]
        public IEnumerator ExtraTurnStartsOnceTheCurtainClearsDuringRecovery()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            string caster = host.SimulationSnapshot.CurrentActorId;
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var cues = Field(simulation, "actionFeedback");
            var stage = Field(Field(simulation, "skillPresentation"), "cinematic");
            var curtain = stage.GetType().GetProperty("CoversActors", Instance);
            var playing = cues.GetType().GetProperty("PlayingExtraTurn", Instance);
            // 模拟刚完成命中且仍有 0.25 秒归位时间的状态。
            simulation.GetType().GetField("actionHasDirectHit", Instance).SetValue(simulation, true);
            simulation.GetType().GetField("actionDuration", Instance).SetValue(simulation, .25f);
            queue.Enqueue(Event(501, BattleFlowEventKind.ExtraTurnGranted, BattleActionOrigin.Primary, false, sourceId: caster, targetId: caster));
            queue.Enqueue(Event(502, BattleFlowEventKind.TurnEnded, BattleActionOrigin.Primary, false, sourceId: caster));
            queue.Enqueue(Event(503, BattleFlowEventKind.TurnStarted, BattleActionOrigin.Primary, false, sourceId: caster));
            curtain.SetValue(stage, true);
            Call(simulation, "PresentReadyEvents");
            Assert.That(playing.GetValue(cues), Is.False);
            Assert.That(queue.Peek().Kind, Is.EqualTo(BattleFlowEventKind.TurnEnded));
            curtain.SetValue(stage, false);
            Call(simulation, "PresentReadyEvents");
            Assert.That(playing.GetValue(cues), Is.True);
            for (int i = 0; i < 180 && queue.Count > 0; ++i) Call(simulation, "Tick", 1f / 60f);
            Assert.That(queue, Is.Empty);
            Assert.That(playing.GetValue(cues), Is.False);
        }

        // 无参数，返回 IEnumerator。实际应用两种挑衅，核对头顶循环、实例解除和复用时的显隐。
        [UnityTest]
        public IEnumerator ProvokeFollowsTheHeadUntilItsLastInstanceLeaves()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            Call(simulation, "SetPaused", true);
            var views = (IDictionary)Field(simulation, "views");
            foreach (var id in new[] { "ally-1", "enemy-1" })
            {
                var view = views[id];
                var actor = (BattlePreviewActor)view.GetType().GetProperty("Actor", Instance).GetValue(view);
                var normal = BattlePresentationWire.Status(BattleStatusKind.Provoke, 2, 0, "enemy-2", 76);
                var redirected = BattlePresentationWire.Status(BattleStatusKind.RedirectedProvoke, 2, 0, "ally-2", 77);
                Call(view, "ApplyStatus", normal);
                Call(view, "SyncStatusEffects", .18f);
                var mark = actor.GetComponentsInChildren<MeshRenderer>().SingleOrDefault(x => x.name == "ProvokeMark");
                Assert.That(mark, Is.Not.Null, "普通挑衅应在目标头顶显示愤怒动画");
                var head = new object[] { "top", Vector2.zero };
                Assert.That(Call(actor, "TryGetSkeletonAnchor", head), Is.True);
                Assert.That(Vector2.Distance(mark.transform.localPosition, (Vector2)head[1] + new Vector2(-.5f, -.6f)), Is.LessThan(.001f));
                yield return Capture("provoke-" + id);
                Call(view, "SyncStatusEffects", 1.2f);
                Assert.That(mark.gameObject.activeInHierarchy, Is.True);
                Call(view, "ApplyStatus", redirected);
                Call(view, "RemoveStatusInstance", normal);
                Assert.That(mark.gameObject.activeInHierarchy, Is.True);
                Call(view, "RemoveStatusInstance", redirected);
                Assert.That(mark.gameObject.activeSelf, Is.False);
                Call(view, "ApplyStatus", redirected);
                Assert.That(mark.gameObject.activeSelf, Is.True);
                Call(view, "RefreshStatuses", host.SimulationSnapshot.Units.Single(unit => unit.InstanceId == id));
                Assert.That(mark.gameObject.activeSelf, Is.False, "回放或重连快照不应遗留旧标记");
            }
        }

        // 无参数。返回 IEnumerator，驱动水扇群攻和独立的追加伤害，检查主击后血条、浮字及连击数。
        [UnityTest]
        public IEnumerator AdditionalDamageFollowsTheFinalHitWithoutJoiningTheCombo() => CheckAdditionalDamage(false);

        // 无参数。返回 IEnumerator，验证二倍速下同目标的两笔追加仍有独立落点。
        [UnityTest]
        public IEnumerator AdditionalDamageKeepsDistinctWavesAtDoubleSpeed() => CheckAdditionalDamage(true);

        // fast 为 bool，决定是否切到二倍速并为首个目标追加第二笔。返回 IEnumerator。
        private IEnumerator CheckAdditionalDamage(bool fast)
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c5071");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            var views = (IDictionary)Field(simulation, "views");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var caster = host.SimulationSnapshot.CurrentActorId;
            const string skill = "c5071.s3";
            var mode = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.OnlineBattleMode", true);
            using var session = (IDisposable)Create("BattleOnlineSession", new Uri("http://127.0.0.1:1"),
                "fixture", "battle", "content", "fixture", true, Enum.Parse(mode, "Replay"), "catalog");
            var victims = new[] { "enemy-1", "enemy-2" };
            // id 为 string 目标标识，返回 long 当前展示血量。
            long Health(string id) => (long)views[id].GetType().GetProperty("PresentedHealth", Instance).GetValue(views[id]);
            var initial = victims.ToDictionary(id => id, Health);
            int sequence = 70;
            for (int wave = 0; wave < (fast ? 3 : 2); ++wave)
            foreach (string id in victims)
            {
                if (wave == 2 && id != victims[0]) continue;
                bool bonus = wave > 0;
                var wire = new Newtonsoft.Json.Linq.JObject
                {
                    ["sequence"] = ++sequence, ["turnNumber"] = 1, ["kind"] = "Damage",
                    ["sourceId"] = caster, ["targetId"] = id, ["amount"] = wave == 2 ? 23 : bonus ? 37 : 123,
                    ["origin"] = "Primary", ["hitKind"] = bonus ? "None" : "Critical", ["useSoulBurn"] = false
                };
                if (bonus) wire["isAdditionalDamage"] = true;
                queue.Enqueue((BattleFlowEvent)Call(session, "ReadEvent", wire));
            }
            Call(simulation, "Present", BattleDualAttackTimingTests.Event(BattleFlowEventKind.Action, caster,
                skill, "c_bellona_a01_skill_03", BattleActionOrigin.Primary));
            var hits = (float[])Field(simulation, "hitTimes");
            var hud = Field(simulation, "turnHud");
            if (fast)
            {
                var speed = Create("DungeonPlaybackSpeed");
                simulation.GetType().GetField("dungeonSpeed", Instance).SetValue(simulation, speed);
                Call(speed, "Toggle");
            }
            const float frameTime = 1f / 60f;
            for (int frame = 0; frame < 900 && (float)Field(simulation, "actionElapsed") < hits.Last(); ++frame)
                Call(simulation, "Tick", frameTime);
            var totals = (IDictionary)Field(hud, "damageTotals");
            int combo = (int)Field(hud, "hitCount");
            // label 为飘字对象，返回控制该笔伤害显隐的 CanvasGroup。
            CanvasGroup Opacity(object label) => (CanvasGroup)label.GetType().GetProperty("Alpha", Instance).GetValue(label);
            var alpha = Opacity(Field(totals[victims[0]], "Label"));
            var sound = Field(simulation, "voice");
            // 无参数，返回 int。读出启动过的受击语音和普通打击音效总数。
            int HitCount() => (int)sound.GetType().GetProperty("StartedHitCount").GetValue(sound);
            // id 是 string 目标实例标识，返回该角色的 BattlePreviewActor。
            BattlePreviewActor Actor(string id) => (BattlePreviewActor)views[id].GetType().GetProperty("Actor", Instance).GetValue(views[id]);
            // id 是目标编号，返回该目标的骨骼播放器。
            ISkeletonPlayer Body(string id) => (ISkeletonPlayer)Field(Actor(id), "player");
            // 无参数，返回 void。手动推演时同步运行通常由角色 Update 驱动的受击和回待机动作。
            void StepBodies()
            {
                foreach (string id in victims) Call(Actor(id), "StepPreviewAmbient", fast ? frameTime * 2f : frameTime);
            }
            int primarySounds = HitCount();
            Assert.That(primarySounds, Is.Positive, "场景需要加载受击音频库");
            int intervalFrames = fast ? 27 : 54;
            for (int frame = 1; frame < intervalFrames; ++frame)
            {
                Call(simulation, "Tick", frameTime);
                StepBodies();
                if (frame == intervalFrames / 3 || frame == intervalFrames - 1)
                {
                    Call(simulation, "SetPaused", true);
                    Call(simulation, "Tick", 1f);
                    if (!fast) yield return Capture(frame == intervalFrames - 1 ? "additional-before" : "additional-early");
                    foreach (var victim in victims) Assert.That(Health(victim), Is.EqualTo(initial[victim] - 123));
                    Call(simulation, "SetPaused", false);
                }
            }
            Assert.That(alpha.gameObject.activeSelf, Is.True);
            Assert.That(alpha.alpha, Is.InRange(.01f, .60f));
            foreach (var victim in victims)
                Assert.That(Body(victim).CurrentAnimation, Is.Not.EqualTo("attacked"), "主击受伤动作必须已结束");
            var service = (FmodCharacterAudioService)Field(sound, "service");
            service.CapturePerformanceDiagnostics = true;
            service.ResetPerformanceDiagnostics();
            Call(simulation, "Tick", frameTime);
            Assert.That(alpha.alpha, Is.LessThan(.40f));
            Assert.That(HitCount(), Is.EqualTo(primarySounds + victims.Length), "每名追加目标仅播放自身受击语音");
            foreach (var id in victims) Assert.That(Body(id).CurrentAnimation, Is.EqualTo("attacked"), id);
            foreach (var victim in victims)
            {
                Assert.That(Health(victim), Is.EqualTo(initial[victim] - 160));
                Assert.That(Field(totals[victim], "Amount"), Is.EqualTo(123));
            }
            Assert.That(Field(hud, "hitCount"), Is.EqualTo(combo));
            var popups = ((IEnumerable)Field(hud, "impactLabels")).Cast<object>();
            var firstWave = popups.Where(p => (int)Field(p, "GlyphCount") == 2).Select(Opacity)
                .Where(group => group.gameObject.activeSelf).ToArray();
            Assert.That(firstWave.Length, Is.EqualTo(2));
            for (int attempt = 0; attempt < 8 && service.ProgrammerCreateSoundCount < victims.Length; ++attempt) service.Tick();
            TestContext.WriteLine("Additional Japanese samples " + service.ProgrammerCreateSoundCount + " " + string.Join(",", service.DiagnosticSoundKeys));
            Assert.That(service.ProgrammerCreateSoundCount, Is.GreaterThanOrEqualTo(victims.Length));
            Assert.That(service.DiagnosticMissingJapaneseKeys, Is.Empty);
            Call(simulation, "SetPaused", true);
            if (!fast) yield return Capture("additional-after-final");
            Call(simulation, "SetPaused", false);
            for (int frame = 1; frame <= 4; ++frame)
            {
                Call(simulation, "Tick", frameTime);
                StepBodies();
            }
            Assert.That(Field(totals[victims[0]], "Label"), Is.Null);
            Assert.That(firstWave.All(group => group.gameObject.activeSelf && group.alpha > .95f), Is.True);
            if (!fast)
            {
                Call(simulation, "SetPaused", true);
                yield return Capture("additional-only");
            }
            else
            {
                for (int frame = 5; frame < intervalFrames; ++frame)
                {
                    Call(simulation, "Tick", frameTime);
                    StepBodies();
                }
                var previous = firstWave.Single(group => group.gameObject.activeSelf);
                Assert.That(previous.alpha, Is.InRange(.01f, .60f));
                Assert.That(Health(victims[0]), Is.EqualTo(initial[victims[0]] - 160));
                Call(simulation, "Tick", frameTime);
                Assert.That(HitCount(), Is.EqualTo(primarySounds + victims.Length + 1));
                Assert.That(Body(victims[0]).CurrentAnimation, Is.EqualTo("attacked"));
                Assert.That(Health(victims[0]), Is.EqualTo(initial[victims[0]] - 183));
                Assert.That(Health(victims[1]), Is.EqualTo(initial[victims[1]] - 160));
                Assert.That(Field(hud, "hitCount"), Is.EqualTo(combo));
            }
        }

        [UnityTest]
        public IEnumerator HealingNumbersAndParticlesUseUncappedAmountsWithoutOverfillingHealth()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            Call(simulation, "SetPaused", true);
            var views = (IDictionary)Field(simulation, "views");
            var numbers = host.GetComponentsInChildren<RectTransform>(true).Single(t =>
                t.name == global::AstralOath.Client.Core.NodeLabel.Format("Battle Feedback"));
            var mode = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.OnlineBattleMode", true);
            using var session = (IDisposable)Create("BattleOnlineSession", new Uri("http://127.0.0.1:1"),
                "fixture", "battle", "content", "fixture", true, Enum.Parse(mode, "Replay"), "catalog");
            int[] applied = { 0, 7, 42 };
            for (int i=0; i<applied.Length; i++)
            {
                var id="ally-"+(i+1);
                var max=host.SimulationSnapshot.GetUnit(id).MaximumHealth;
                Call(views[id],"SetHealth",max-applied[i],max);
                var row = new Newtonsoft.Json.Linq.JObject
                {
                    ["sequence"] = 71 + i, ["turnNumber"] = 1, ["kind"] = "Healing",
                    ["sourceId"] = "ally-1", ["targetId"] = id, ["amount"] = applied[i],
                    ["origin"] = "Primary", ["hitKind"] = "None", ["useSoulBurn"] = false,
                    ["remainingHealth"] = max, ["maximumHealth"] = max
                };
                if (i != 2) row["calculatedHealing"] = 3402; // 第三条为旧回放。
                var item = (BattleFlowEvent)Call(session, "ReadEvent", row);
                Assert.That(item.Amount, Is.EqualTo(applied[i]));
                Assert.That(item.CalculatedHealing, Is.EqualTo(i == 2 ? applied[i] : 3402));
                Call(simulation,"ShowHealing",item);
            }
            Call(Field(simulation,"actionFeedback"),"Tick",.18f);
            Call(Field(simulation,"turnHud"),"TickFeedback",.18f);
            yield return Capture("uncapped-healing");
            for(int i=0; i<applied.Length; i++)
            {
                var id="ally-"+(i+1);
                var view=views[id];
                var actor=(BattlePreviewActor)view.GetType().GetProperty("Actor",Instance).GetValue(view);
                var health=(Image)view.GetType().GetProperty("Health",Instance).GetValue(view);
                Assert.That(health.fillAmount,Is.EqualTo(1f).Within(.001f),id);
                var popup=numbers.Find(global::AstralOath.Client.Core.NodeLabel.Path(id));
                Assert.That(popup,Is.Not.Null,id+" requires healing digits");
                Assert.That(popup.GetComponentsInChildren<RawImage>().Length,Is.EqualTo(i==2 ? 3 : 5),id);
                Assert.That(actor.GetComponentsInChildren<Transform>().Any(t=>t.name==
                    global::AstralOath.Client.Core.NodeLabel.Format("Native Feedback heal_hp_01")),Is.True,id);
            }
        }

        // 无参数，返回 IEnumerator。在真实场景按致死事件顺序验证神器图标、名称、复活交接和最终回收。
        [UnityTest]
        public IEnumerator FatalArtifactCaptionSurvivesDeathAndRevival()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            Call(simulation, "SetPaused", true);
            var icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Artifacts/Combat/Efk01.png");
            Assert.That(icon, Is.Not.Null);
            var gallery = AssetDatabase.LoadAssetAtPath<global::AstralOath.Client.Home.ArtifactArtCatalog>(
                "Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            host.SetArtifactCueLookup(gallery.BattleCue);
            const string id = "ally-1";
            var view = ((IDictionary)Field(simulation, "views"))[id];
            var layer = (RectTransform)Field(Field(view, "effectWords"), "layer");
            var originalParent = layer.parent;
            var camera = Field(simulation, "camera");
            int maximum = host.SimulationSnapshot.GetUnit(id).MaximumHealth;
            ulong sequence = 97;
            // kind 是 BattleFlowEventKind 事件类型，skill 是可空的 string 神器标识。返回 void，投递一次表现事件。
            void Present(BattleFlowEventKind kind, string skill = null)
            {
                Call(simulation, "Present", BattlePresentationWire.Event(++sequence, 1, kind,
                    kind == BattleFlowEventKind.UnitDefeated ? "enemy-1" : id, id, 0, skill, null,
                    BattleActionOrigin.Primary, null, null, null, null, BattleHitKind.None, null, false, maximum / 4, maximum));
            }
            Present(BattleFlowEventKind.UnitDefeated);
            Present(BattleFlowEventKind.ArtifactTriggered, "efk01");
            Call(simulation, "ShowDueFeedback");
            Call(view, "TickDeath", .55f, 0f, float.PositiveInfinity);
            Call(view, "LateTick", camera);
            Call(view, "TickEffectWords", .1f);
            yield return Capture("fatal-artifact");
            Assert.That(layer.GetComponentsInChildren<GameText>().Select(t => t.text), Is.EqualTo(new[] { "神圣牺牲" }));
            Assert.That(layer.GetComponentsInChildren<Image>().Count(t => t.enabled && t.sprite == icon), Is.EqualTo(1));
            Assert.That(layer.parent, Is.Not.SameAs(originalParent));
            Call(view, "TickDeath", 1f, 0f, float.PositiveInfinity);
            Present(BattleFlowEventKind.UnitRevived);
            Call(view, "SetRevivalProgress", .1f);
            Call(view, "LateTick", camera);
            Call(view, "TickEffectWords", .1f);
            Assert.That(layer.parent, Is.Not.SameAs(originalParent), "The fading health marker must not hide the fatal artifact.");
            Assert.That(layer.gameObject.activeInHierarchy, Is.True);
            Call(view, "SetRevivalProgress", .4f);
            Call(view, "LateTick", camera);
            Assert.That(layer.parent, Is.SameAs(originalParent));
            Assert.That(layer.GetComponentsInChildren<GameText>().Select(t => t.text), Is.EquivalentTo(new[] { "神圣牺牲", "复活" }));
            Call(view, "TickEffectWords", 1.2f);
            Assert.That(layer.GetComponentsInChildren<GameText>(), Is.Empty);
        }

        // 用同一末击时间检查施加者阵亡、灭亡双提示和单独的禁复活提示。
        [UnityTest]
        public IEnumerator DefeatFeedbackWaitsForTheHitAndOutlivesTheHealthPlate()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            Call(simulation, "SetPaused", true);
            var views = (IDictionary)Field(simulation, "views");
            var victim = views["ally-1"];
            var provoke = BattlePresentationWire.Status(BattleStatusKind.Provoke, 2, 0, "enemy-1", 77);
            Call(victim, "ApplyStatus", provoke);
            bool Provoked()
            {
                var statuses = new List<BattleStatusSnapshot>();
                Call(victim, "CopyPresentedStatuses", statuses);
                return statuses.Any(status => status.Kind == BattleStatusKind.Provoke);
            }
            ulong sequence = 77;
            void Present(BattleFlowEventKind kind, string id, BattleEffectRejection? reason = null, BattleStatusSnapshot status = null)
            {
                Call(simulation, "Present", BattlePresentationWire.Event(++sequence, 1, kind,
                    status?.SourceId ?? "ally-2", id, 0, null, null, BattleActionOrigin.Primary,
                    status?.Kind, status, null, null, BattleHitKind.None, reason, false, null, null));
            }
            void Advance(float time)
            {
                simulation.GetType().GetField("actionElapsed", Instance).SetValue(simulation, time);
                Call(simulation, "ShowDueFeedback");
            }
            foreach (var id in new[] { "enemy-1", "enemy-2", "enemy-3" })
            {
                Call(simulation, "ScheduleFeedback", 1f, id, (Action)(() => { }));
                Present(BattleFlowEventKind.UnitDefeated, id);
            }
            Present(BattleFlowEventKind.StatusRemoved, "ally-1", status: provoke);
            Present(BattleFlowEventKind.UnitExtinct, "enemy-1");
            Present(BattleFlowEventKind.EffectRejected, "enemy-2", BattleEffectRejection.RevivalBlocked);
            Advance(.5f);
            Assert.That(Provoked(), Is.True, "末击前不应提前解除挑衅");
            Advance(1f);
            Assert.That(Provoked(), Is.False);
            string[] Captions(string id)
            {
                var view = views[id];
                Call(view, "TickDeath", .55f, 0f, float.PositiveInfinity);
                Call(view, "LateTick", Field(simulation, "camera"));
                Call(view, "TickEffectWords", .1f);
                var layer = (RectTransform)Field(Field(view, "effectWords"), "layer");
                return layer.GetComponentsInChildren<GameText>().Where(t => t.isActiveAndEnabled).Select(t => t.text).ToArray();
            }
            Assert.That(Captions("enemy-1"), Is.EquivalentTo(new[] { "灭亡", "无法复活" }));
            Assert.That(Captions("enemy-2"), Is.EqualTo(new[] { "无法复活" }));
            Assert.That(Captions("enemy-3"), Is.Empty);
            yield return Capture("revival-banned");
            foreach (var id in new[] { "enemy-1", "enemy-2" })
            {
                var view = views[id];
                Call(view, "TickEffectWords", 1.2f);
                Assert.That(Captions(id), Is.Empty, "提示应正常回收");
            }
        }

        [UnityTest]
        public IEnumerator CooldownAndRejectedEffectWordsFollowTheActualOutcome()
        {
            scene=BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var roots=scene.GetRootGameObjects();
            var host=roots.Select(x=>x.GetComponent<BattleHudPreview>()).Single(x=>x);
            var simulation=Field(host,"simulation");
            Call(simulation,"SetPaused",true);
            var hud=roots.SelectMany(root=>root.GetComponentsInChildren<BindingMap>()).Single(candidate=>
                candidate.name==global::AstralOath.Client.Core.NodeLabel.Format("BattleHud"));
            var slots=hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies"));
            string[] Words(string id)=>slots.GetChild(host.SimulationSnapshot.GetUnit(id).Slot.Position-1)
                .Find(global::AstralOath.Client.Core.NodeLabel.Path("Effect Words"))
                .GetComponentsInChildren<GameText>().Select(t=>t.text).Where(t=>t.Length>0).ToArray();
            void Show(int seq,string id,int reduction,BattleStatusKind? status=null,BattleEffectRejection? rejection=null)
            {
                var kind=rejection.HasValue ? BattleFlowEventKind.EffectRejected : BattleFlowEventKind.CooldownChanged;
                var evt=BattlePresentationWire.Event((ulong)seq,1,kind,"ally-1",id,0,"skill"+seq,null,
                    BattleActionOrigin.Primary,status,null,null,null,BattleHitKind.None,rejection,false,null,null,
                    cooldownReduction:reduction);
                Call(simulation,"Present",evt);
            }
            Show(61,"enemy-1",0,BattleStatusKind.Unhealable,BattleEffectRejection.HealingPrevented);
            Show(62,"enemy-1",0,BattleStatusKind.AttackUp,BattleEffectRejection.Blocked);
            Show(63,"enemy-2",0,BattleStatusKind.Stun,BattleEffectRejection.Blocked);
            Show(64,"enemy-3",2);
            Show(65,"enemy-1",0);
            Show(66,"enemy-1",0,null,BattleEffectRejection.BuffPrevented);
            Show(67,"enemy-1",0,BattleStatusKind.Immunity,BattleEffectRejection.BuffPrevented);
            simulation.GetType().GetField("actionElapsed",Instance).SetValue(simulation,2f);
            Call(simulation,"ShowDueFeedback");
            foreach(var id in new[]{"enemy-1","enemy-2","enemy-3"})
                Call(((IDictionary)Field(simulation,"views"))[id],"TickEffectWords",.10f);
            yield return Capture("cooldown-and-rejection");
            Assert.That(new[] {string.Join("/",Words("enemy-1")),string.Join("/",Words("enemy-2")),string.Join("/",Words("enemy-3"))},
                Is.EqualTo(new[]{"","免疫","减少2回合"}),"依次为禁疗与禁强化、免疫减益、冷却减少");
            var debuffs = new[] { BattleStatusKind.Unhealable, BattleStatusKind.Unbuffable };
            for (int i = 0; i < debuffs.Length; i++)
            {
                var id = "enemy-" + (i + 1);
                var status = BattlePresentationWire.Status(debuffs[i], 2, 0, "ally-1", (ulong)(66 + i));
                var applied = BattlePresentationWire.Event((ulong)(66 + i), 1, BattleFlowEventKind.StatusApplied,
                    "ally-1", id, 0, null, null, BattleActionOrigin.Primary, debuffs[i], status,
                    null, null, BattleHitKind.None, null, false, null, null);
                Call(simulation, "ShowStatusGain", applied);
                Call(((IDictionary)Field(simulation, "views"))[id], "TickEffectWords", .1f);
            }
            Assert.That(Words("enemy-1"), Does.Contain("无法恢复"));
            Assert.That(Words("enemy-2"), Does.Contain("无法强化"));
            yield return Capture("initial-debuffs");
        }

        // 无参数，复放共享引擎实际产生的全队护盾和转换事件。返回 IEnumerator，逐帧检查四个血条均在动作期间消盾、扣血一次。
        [UnityTest]
        public IEnumerator DesertStormConvertsPartyShieldsOnTheBattleHud()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c2053");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            var views = (IDictionary)Field(simulation, "views");
            var source = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json");
            var catalog = Newtonsoft.Json.JsonConvert.DeserializeObject<BattleCatalogData>(source.text);
            var fast = new EquipmentPiece("speed", new EquipmentStat("health", 10000), new[] { new EquipmentStat("speed", 500) });
            var party = Enumerable.Range(1, 4).Select(i => new BattleOwnedHero("c1008", 60, 6, 6, null, 0,
                i == 1 ? new[] { fast } : null)).ToArray();
            var battle = BattlePreviewFactory.CreateOwnedDuel("storm", 17, catalog,
                new[] { new BattleOwnedHero("c2053", 60, 6, 6) }, party, mode: BattleMode.Pve);
            var result = battle.Submit(new BattleSkillCommand("storm", battle.Snapshot.RulesVersion, 1, "grant",
                "enemy-1", "c1008.s3", null));
            Assert.That(result.Status, Is.EqualTo(BattleCommandStatus.Accepted));
            var action = result.Events.Single(e => e.Kind == BattleFlowEventKind.Action && e.SkillId == "c2053.s7");
            var shields = result.Events.Where(e => e.Kind == BattleFlowEventKind.StatusApplied &&
                e.StatusKind == BattleStatusKind.Barrier).ToDictionary(e => e.TargetId, e => e.Status);
            Assert.That(shields.Count, Is.EqualTo(4));
            var hud = Field(simulation, "turnHud");
            var initial = shields.Keys.ToDictionary(id => id, id => (long)Field(views[id], "presentedHealth"));
            foreach (var pair in shields)
            {
                Call(views[pair.Key], "ApplyStatus", pair.Value);
                Assert.That((long)Field(views[pair.Key], "presentedShield"), Is.EqualTo(pair.Value.Strength));
            }
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            foreach (var item in result.Events.Where(e => e.Sequence > action.Sequence &&
                (e.Kind == BattleFlowEventKind.StatusRemoved || e.Kind == BattleFlowEventKind.Damage)))
                queue.Enqueue(item);
            Call(simulation, "Present", action);
            var words = Field(views[action.SourceId], "effectWords");
            var layer = (RectTransform)Field(words, "layer");
            Assert.That(layer.GetComponentsInChildren<GameText>().Select(t => t.text), Does.Contain("沙漠循环"));
            // 截图会让 Unity 推进一帧。由本用例独占结算时钟，避免宿主以空闲状态刷新这次手动回放。
            Call(simulation, "SetPaused", true);
            yield return Capture("StormBarrier");
            Call(simulation, "SetPaused", false);
            for (int frame = 0; frame < 480; frame++)
            {
                Call(simulation, "Tick", 1f / 60f);
                foreach (var pair in shields)
                {
                    long loss = initial[pair.Key] - (long)Field(views[pair.Key], "presentedHealth");
                    long shield = (long)Field(views[pair.Key], "presentedShield");
                    Assert.That(loss == 0 && shield == pair.Value.Strength || loss == pair.Value.Strength && shield == 0,
                        "转盾应在移盾的同一帧显示完整伤害，不能分段扣血。");
                }
                if (shields.All(pair => (long)Field(views[pair.Key], "presentedHealth") ==
                    initial[pair.Key] - pair.Value.Strength && (long)Field(views[pair.Key], "presentedShield") == 0))
                {
                    Call(simulation, "SetPaused", true);
                    yield return Capture("StormImpact");
                    Assert.That(Field(hud, "hitCount"), Is.EqualTo(0), "转盾应按目标独立扣血，不能沿用攻击动画的连击段数。");
                    Call(simulation, "SetPaused", false);
                    yield break;
                }
            }
            Assert.Fail("实际护盾移除和转换伤害未在四个目标的技能演出中完整呈现。");
        }

        // 无参数，返回 IEnumerator。让派生治疗经过真实动作队列，核对星光、四人同帧恢复与收尾。
        [UnityTest]
        public IEnumerator ElenaHealingUsesTheStageImpactOnceForTheWholeParty()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1091");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            var caster = host.SimulationSnapshot.CurrentActorId;
            var unit = ((IDictionary)Field(simulation, "views"))[caster];
            var words = Field(unit, "effectWords");
            var layer = (RectTransform)Field(Field(simulation, "turnHud"), "feedbackLayer");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            int Count() => layer.GetComponentsInChildren<RawImage>().Length;
            int[] amounts = { 3248, 2768, 2841, 1532 };
            for (int i = 0; i < amounts.Length; ++i)
                queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.Healing, caster, "c1091.s4", null,
                    BattleActionOrigin.ExtraAttack, amount: amounts[i], target: "ally-" + (i + 1), hitKind: BattleHitKind.None));
            Call(simulation, "Present", BattleDualAttackTimingTests.Event(BattleFlowEventKind.Action, caster,
                "c1091.s4", "c_elena_skill_02", BattleActionOrigin.ExtraAttack, target: caster));
            float hit = (float)Field(simulation, "impactSeconds") / 1.2f;
            float clock = 0f;
            IEnumerator Sample(float at, string label)
            {
                Call(simulation, "SetPaused", false);
                while (clock < at)
                {
                    float frame = Mathf.Min(1f / 60f, at - clock);
                    Call(simulation, "Tick", frame);
                    clock += frame;
                }
                Call(simulation, "SetPaused", true);
                yield return Capture("elena-" + label);
            }
            yield return Sample(.16f, "activation");
            Assert.That(((IList)Field(words, "active")).Count, Is.EqualTo(1));
            yield return Sample(1.1f, "stars");
            Assert.That(((IList)Field(words, "active")).Count, Is.Zero);
            yield return Sample(hit - .02f, "before");
            Assert.That(Count(), Is.Zero);
            yield return Sample(hit + .08f, "rise");
            Assert.That(Count(), Is.EqualTo(20));
            yield return Sample(hit + .19f, "wave");
            yield return Sample(hit + .43f, "rest");
            Assert.That(Count(), Is.EqualTo(20));
            yield return Sample(hit + .76f, "tail");
            yield return Sample(hit + 1.02f, "finish");
            Assert.That(Count(), Is.Zero);
        }

        // 无参数，返回 IEnumerator。在同一时钟下比较受击与治疗的起跳、落稳和淡出。
        [UnityTest]
        public IEnumerator CriticalAndHealingNumbersRiseInWavesThenSettleTogether()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1091");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            Call(simulation, "SetPaused", true);
            var hud = Field(simulation, "turnHud");
            var layer = (RectTransform)Field(hud, "feedbackLayer");
            var enemy = ((IDictionary)Field(simulation, "views"))["enemy-1"];
            var actor = (BattlePreviewActor)enemy.GetType().GetProperty("Actor", Instance).GetValue(enemy);
            Call(hud, "ShowDamageHit", "enemy-1", 2768, BattleHitKind.Critical, layer,
                actor.Bounds.center, (Camera)Field(simulation, "camera"));
            Call(simulation, "ShowHealing", Event(501, BattleFlowEventKind.Healing,
                BattleActionOrigin.Primary, false, 3248, targetId: "ally-1"));
            var critical = layer.Find(global::AstralOath.Client.Core.NodeLabel.Path("enemy-1"));
            var healing = layer.Find(global::AstralOath.Client.Core.NodeLabel.Path("ally-1"));
            float Spread(Transform root)
            {
                var heights = root.GetComponentsInChildren<RawImage>().Select(d => d.rectTransform.anchoredPosition.y).ToArray();
                return heights.Max() - heights.Min();
            }
            void Advance(float seconds)
            {
                Call(Field(simulation, "actionFeedback"), "Tick", seconds);
                Call(hud, "TickFeedback", seconds);
            }

            Advance(.09f);
            yield return Capture("wave-rise");
            float healRise = Spread(healing), criticalRise = Spread(critical);
            foreach (var root in new[] { healing, critical })
            {
                var digits = root.GetComponentsInChildren<RawImage>();
                Assert.That(digits.First().rectTransform.anchoredPosition.y,
                    Is.GreaterThan(digits.Last().rectTransform.anchoredPosition.y + 40f));
            }
            var lead = critical.GetComponentsInChildren<RawImage>().First();
            Assert.That(((Color32)Field(lead, "top")).g, Is.LessThan(100));
            Advance(.13f);
            yield return Capture("wave-fall");
            float lateRise = Spread(critical);
            Assert.That(((Color32)Field(lead, "top")).g, Is.GreaterThan(135));
            Advance(.16f);
            yield return Capture("wave-rest");
            Assert.That(Spread(critical), Is.LessThan(.5f));
            Assert.That(((Color32)Field(lead, "top")).g, Is.LessThan(100));
            Assert.That(Spread(healing), Is.LessThan(.5f));
            Advance(.36f);
            yield return Capture("wave-tail");
            Assert.That(healRise, Is.GreaterThan(45f));
            Assert.That(criticalRise, Is.GreaterThan(55f));
            Assert.That(lateRise, Is.GreaterThan(10f));
            Assert.That(healing.gameObject.activeSelf, Is.True);
            Advance(.37f);
            Assert.That(healing.gameObject.activeSelf || critical.gameObject.activeSelf, Is.False);
        }

        // 无参数，返回 IEnumerator。实景同时治疗四人，检查躯干定位、十字上浮和光晕范围，并分阶段截取画面。
        [UnityTest]
        public IEnumerator PartyHealingRisesLocallyAndCentersEachAmountOnItsRecipient()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var simulation = Field(host, "simulation");
            Call(simulation, "SetPaused", true);
            var views = (IDictionary)Field(simulation, "views");
            var cues = Field(simulation, "actionFeedback");
            var hud = Field(simulation, "turnHud");
            var camera = (Camera)Field(simulation, "camera");
            var layer = (RectTransform)Field(hud, "feedbackLayer");
            int[] amounts = { 2492, 1815, 513, 462 };
            for (int i = 0; i < amounts.Length; i++)
                Call(simulation, "ShowHealing", Event((ulong)(501 + i), BattleFlowEventKind.Healing,
                    BattleActionOrigin.Primary, false, amounts[i], targetId: "ally-" + (i + 1)));

            var issues = new List<string>();
            foreach (var (delta, phase) in new[] { (.18f, "rise"), (.19f, "peak"), (.28f, "tail") })
            {
                Call(cues, "Tick", delta);
                Call(hud, "TickFeedback", delta);
                yield return Capture("party-healing-" + phase);
                if (phase != "peak") continue;
                Call(hud, "TickFeedback", 0f);
                for (int i = 0; i < amounts.Length; i++)
                {
                    string id = "ally-" + (i + 1);
                    var view = views[id];
                    var actor = (BattlePreviewActor)view.GetType().GetProperty("Actor", Instance).GetValue(view);
                    var effect = actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Native Feedback heal_hp_01"));
                    var label = layer.Find(global::AstralOath.Client.Core.NodeLabel.Path(id));
                    var digits = label.GetComponentsInChildren<RawImage>();
                    Assert.That(digits.Length, Is.EqualTo(1 + amounts[i].ToString().Length));
                    if (Vector2.Distance(camera.WorldToScreenPoint(effect.position), camera.WorldToScreenPoint(label.position)) > 3f)
                        issues.Add(id + " 回血数字未对齐治疗挂点");
                    if (digits.Any(g => g.rectTransform.rect.height > 68f))
                        issues.Add(id + " 数字过高，遮挡相邻队友");
                    var emitters = effect.GetComponentsInChildren<MeshRenderer>();
                    Assert.That(emitters.Length, Is.EqualTo(4), "治疗不应额外生成防护罩。");
                    var cross = emitters.Single(r => SourceAssetKey.Of(r.sharedMaterial.mainTexture) == "heal_cross_01");
                    var mesh = cross.GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(mesh.vertexCount, Is.GreaterThan(0));
                    if (cross.sharedMaterial.GetFloat("_PresentationOpacity") > .75f)
                        issues.Add(id + " 实心十字过亮");
                    if (mesh.uv2.Length != mesh.vertexCount || mesh.uv2.Any(tint => tint.x <= 0 || tint.y <= tint.x))
                        issues.Add(id + " 治疗十字缺少黄绿色柔边");
                    if (cross.transform.TransformPoint(mesh.bounds.center).y <= effect.position.y)
                        issues.Add(id + " 十字未向躯干上方浮起");
                }
            }
            Assert.That(issues, Is.Empty, string.Join("，", issues));
        }

        // 无参数，返回 IEnumerator。验证治疗和攻击提升分别跟随目标骨骼，截取治疗数字时固定模拟时钟。
        [UnityTest]
        public IEnumerator ActualHealingAndAttackBuffRenderAtTheirOwnSourceBones()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            var roots = scene.GetRootGameObjects();
            var host = roots.Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var assets = (BattleSkillPresentationAsset[])Field(host, "skillAssets");
            Assert.That(assets.Any(a => a.source == "effect/heal_hp_01.cfx"), Is.True);
            feedback = Create("BattleActionFeedback", assets, null, null);
            var actors = roots.SelectMany(x => x.GetComponentsInChildren<BattlePreviewActor>()).ToArray();
            var actor = actors.First(x => global::AstralOath.Client.Core.NodeLabel.Original(x.name).StartsWith("Ras ", StringComparison.Ordinal));
            var other = actors.First(x => x != actor);
            BattleFlowEvent Heal(ulong sequence, int amount) =>
                Event(sequence, BattleFlowEventKind.Healing, BattleActionOrigin.Primary, false, amount);
            Call(feedback, "PresentHealing", Heal(1, 0), actor);
            Transform HealFx(BattlePreviewActor recipient) => recipient.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Native Feedback heal_hp_01"));
            Assert.That(HealFx(actor), Is.Null);
            Call(feedback, "PresentHealing", Heal(2, 123), actor);
            Call(feedback, "PresentHealing", Heal(3, 12), other);
            Call(feedback, "PresentStatusGain", Event(4, BattleFlowEventKind.StatusApplied,
                BattleActionOrigin.Primary, false, status: BattleStatusKind.AttackUp), actor);
            Call(feedback, "Tick", .18f);
            foreach (var recipient in new[] { actor, other })
            {
                var fx = HealFx(recipient);
                Assert.That(fx && fx.gameObject.activeInHierarchy, Is.True);
                Assert.That(fx.GetComponentsInChildren<MeshFilter>().Sum(m => m.sharedMesh.vertexCount), Is.GreaterThan(0));
                AssertAtBone(fx, recipient, "target");
            }
            var sword = actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Native Feedback stse_attackpower_up"));
            Assert.That(sword && sword.gameObject.activeInHierarchy, Is.True);
            AssertAtBone(sword, actor, "top");
            yield return Capture("healing-and-attack-up");
            Call(feedback, "Tick", 4f);
            Assert.That(HealFx(actor).gameObject.activeSelf || sword.gameObject.activeSelf, Is.False);
            Call(feedback, "PresentHealing", Heal(2, 123), actor);
            Assert.That(HealFx(actor).gameObject.activeSelf, Is.False, "Replaying the same event must not flash again.");

            var simulation = Field(host, "simulation");
            Call(simulation, "SetPaused", true);
            var unit = ((IDictionary)Field(simulation, "views"))["ally-1"];
            var health = (Image)unit.GetType().GetProperty("Health", Instance).GetValue(unit);
            Call(simulation, "ShowHealing", Heal(12, 3402));
            Call(Field(simulation, "actionFeedback"), "Tick", .18f);
            Call(Field(simulation, "turnHud"), "TickFeedback", .18f);
            var numbers = host.GetComponentsInChildren<RectTransform>(true).Single(t => t.name == global::AstralOath.Client.Core.NodeLabel.Format("Battle Feedback"));
            var glyphs = numbers.Find(global::AstralOath.Client.Core.NodeLabel.Path("ally-1")).GetComponentsInChildren<RawImage>();
            Assert.That(glyphs.Length, Is.EqualTo(5), "The ordinary healing event must show +3402.");
            Assert.That(glyphs.All(glyph => glyph.canvas.rootCanvas == health.canvas.rootCanvas), Is.True);
            var healedActor = (BattlePreviewActor)unit.GetType().GetProperty("Actor", Instance).GetValue(unit);
            var activeTreatment = healedActor.GetComponentsInChildren<Transform>()
                .Single(t => t.name == global::AstralOath.Client.Core.NodeLabel.Format("Native Feedback heal_hp_01"));
            var treatment = activeTreatment.GetComponentsInChildren<MeshRenderer>();
            Assert.That(treatment.Length, Is.EqualTo(4));
            Assert.That(health.canvas.rootCanvas.sortingOrder, Is.GreaterThan(treatment.Max(renderer => renderer.sortingOrder)),
                "The health and feedback HUD must remain in front of the treatment.");
            yield return Capture("healing-with-hp-and-digits");
            Assert.That(treatment.Any(r => r.sharedMaterial.GetFloat("_PresentationOpacity") < .6f), Is.True,
                "Additive glow must not bleach the recipient.");

            void AssertAtBone(Transform effect, BattlePreviewActor recipient, string bone)
            {
                object[] args = { bone, Vector3.zero };
                Assert.That(Call(recipient, "TryGetPresentationAnchor", args), Is.True);
                Assert.That(Vector3.Distance(effect.position, (Vector3)args[1]), Is.LessThan(.001f));
            }
        }

        [UnityTest]
        public IEnumerator EscortGainUsesNativeDefenseFlashAtTopAndReleasesIt()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var roots = scene.GetRootGameObjects();
            var host = roots.Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            Call(Field(host, "simulation"), "SetPaused", true);
            var assets = (BattleSkillPresentationAsset[])Field(host, "skillAssets");
            var source = assets.SingleOrDefault(a => a.source == "effect/stse_defense_up.cfx");
            Assert.That(source, Is.Not.Null, "The actual scene must already provide the source-140 gain CFX closure.");
            Assert.That(source.document, Is.Not.Null);
            feedback = Create("BattleActionFeedback", assets, null, null);
            var actor = roots.SelectMany(x => x.GetComponentsInChildren<BattlePreviewActor>())
                .First(x => global::AstralOath.Client.Core.NodeLabel.Original(x.name).StartsWith("Ras ", StringComparison.Ordinal));
            var gain = Event(900, BattleFlowEventKind.StatusApplied, BattleActionOrigin.Passive, false,
                status: BattleStatusKind.Escort, statusTurns: 1, statusStrength: 4000);
            Call(feedback, "PresentStatusGain", gain, actor);
            var effect = actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Native Feedback stse_defense_up"));
            Assert.That(effect, Is.Not.Null, "Real Escort StatusApplied must start source cs_player/140 stse_defense_up at top.");
            Call(feedback, "Tick", .18f);
            Assert.That(effect.gameObject.activeInHierarchy, Is.True);
            Assert.That(effect.GetComponentsInChildren<MeshFilter>().Sum(m => m.sharedMesh ? m.sharedMesh.vertexCount : 0),
                Is.GreaterThan(0), "The real native effect must produce geometry, not only a cue identifier.");
            object[] anchor = { "top", Vector3.zero };
            Assert.That(Call(actor, "TryGetPresentationAnchor", anchor), Is.True);
            Assert.That(Vector3.Distance(effect.position, (Vector3)anchor[1]), Is.LessThan(.001f));

            Call(feedback, "Tick", 4f);
            Assert.That(effect.gameObject.activeSelf, Is.False, "The finite gain CFX must expire independently of the skill.");
            Call(feedback, "PresentStatusGain", gain, actor);
            Assert.That(effect.gameObject.activeSelf, Is.False, "Replaying the same status event must not restart the gain effect.");
            Call(feedback, "PresentStatusGain", Event(901, BattleFlowEventKind.StatusApplied,
                BattleActionOrigin.Passive, false, status: BattleStatusKind.Escort, statusTurns: 1, statusStrength: 4000), actor);
            Assert.That(effect.gameObject.activeSelf, Is.True);
            Call(feedback, "Clear", 901UL);
            Assert.That(effect.gameObject.activeSelf, Is.False);
            ((IDisposable)feedback).Dispose();
            feedback = null;
            yield return null;
            Assert.That(effect == null, Is.True, "Disposing the presentation owner must release the native effect object.");
        }

        private static float SoulBurnAtlasRadius(Transform anchor, Rect region)
        {
            var mesh = anchor.GetComponentsInChildren<MeshFilter>().Single(filter =>
                filter.GetComponent<MeshRenderer>().sharedMaterials.Any(material => material.mainTexture &&
                    global::AstralOath.Client.Common.SourceAssetKey.Of(material.mainTexture) == "ui_livepvp_soulburn_eff"));
            var points = mesh.sharedMesh.vertices;
            var uvs = mesh.sharedMesh.uv;
            float cornerDistance = 0;
            for (int i = 0; i < uvs.Length; i++)
            {
                var texel = new Vector2(uvs[i].x * 944, (1f - uvs[i].y) * 398);
                if (texel.x < region.xMin - .1f || texel.x > region.xMax + .1f ||
                    texel.y < region.yMin - .1f || texel.y > region.yMax + .1f) continue;
                var offset = anchor.parent.InverseTransformVector(mesh.transform.TransformPoint(points[i]) - anchor.position);
                cornerDistance = Mathf.Max(cornerDistance, ((Vector2)offset).magnitude);
            }
            return cornerDistance / Mathf.Sqrt(2);
        }

        private IEnumerator Capture(string name) => CaptureScene(scene, name, Environment.GetEnvironmentVariable("ASTRAL_ACTION_FEEDBACK_CAPTURE_DIR"));

        [UnityTest]
        public IEnumerator FrontHeroOccludesHealingFromARearHero()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            var roots = scene.GetRootGameObjects();
            var host = roots.Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var assets = (BattleSkillPresentationAsset[])Field(host, "skillAssets");
            feedback = Create("BattleActionFeedback", assets, null, null);
            var actors = roots.SelectMany(x => x.GetComponentsInChildren<BattlePreviewActor>()).ToArray();
            Renderer Body(BattlePreviewActor actor) => (Renderer)typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Instance).GetValue(actor);
            var rear = actors.First(actor => Body(actor).sortingOrder == 54);
            var front = actors.First(actor => Body(actor).sortingOrder == 55);
            var rearBody = Body(rear);
            var frontBody = Body(front);
            var originalPosition = frontBody.transform.position;
            var sample = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Healing overlap camera"), typeof(Camera)).GetComponent<Camera>();
            var target = RenderTexture.GetTemporary(320, 320, 24);
            var originalTarget = RenderTexture.active;
            var image = new Texture2D(320, 320, TextureFormat.RGBA32, false);
            try
            {
                // Two real adjacent formation depths, with the bodies overlapping as they do on return from an attack.
                frontBody.transform.position += rearBody.bounds.center - frontBody.bounds.center +
                    Vector3.right * rearBody.bounds.extents.x * .35f;
                Call(feedback, "PresentHealing", Event(9, BattleFlowEventKind.Healing, BattleActionOrigin.Primary, false, 3402), rear);
                Call(feedback, "Tick", .24f);
                var fx = rear.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Native Feedback heal_hp_01"));
                var emitters = fx.GetComponentsInChildren<MeshRenderer>();
                Assert.That(emitters.Length, Is.EqualTo(4));
                Assert.That(emitters.All(renderer => renderer.sortingLayerID == rearBody.sortingLayerID &&
                    renderer.sortingOrder == rearBody.sortingOrder), Is.True, "Each track belongs to its recipient's formation depth.");
                var solid = emitters.Single(renderer => global::AstralOath.Client.Common.SourceAssetKey.Of(renderer.sharedMaterial.mainTexture) == "heal_cross_01");
                Assert.That(solid.sharedMaterial.GetInt("_DstBlend"), Is.EqualTo((int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
                Assert.That(emitters.Where(renderer => renderer != solid).All(renderer =>
                    renderer.sharedMaterial.GetInt("_DstBlend") == (int)UnityEngine.Rendering.BlendMode.One &&
                    renderer.transform.position.z > solid.transform.position.z &&
                    renderer.transform.position.z < rearBody.bounds.center.z), Is.True, "Soft light must sit between the filled cross and the recipient.");
                const int layer = 28;
                rearBody.gameObject.layer = frontBody.gameObject.layer = layer;
                foreach (var emitter in emitters) emitter.gameObject.layer = layer;
                sample.enabled = false;
                sample.transform.position = rearBody.bounds.center + Vector3.back * 10;
                sample.orthographic = true;
                sample.orthographicSize = rearBody.bounds.extents.y * 1.22f;
                sample.cullingMask = 1 << layer;
                sample.clearFlags = CameraClearFlags.SolidColor;
                sample.backgroundColor = Color.clear;
                sample.targetTexture = target;
                Color32[] Frame(bool showRear, bool showFront, bool heal, string name = null)
                {
                    rearBody.enabled = showRear;
                    frontBody.enabled = showFront;
                    fx.gameObject.SetActive(heal);
                    sample.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, 320, 320), 0, 0);
                    image.Apply();
                    var dir = Environment.GetEnvironmentVariable("ASTRAL_ACTION_FEEDBACK_CAPTURE_DIR");
                    if (name != null && !string.IsNullOrEmpty(dir))
                    {
                        Directory.CreateDirectory(dir);
                        File.WriteAllBytes(Path.Combine(dir, name + ".png"), image.EncodeToPNG());
                    }
                    return image.GetPixels32();
                }
                var frontOnly = Frame(false, true, false);
                var rearOnly = Frame(true, false, false, "recipient");
                var healedRear = Frame(true, false, true, "healed-recipient");
                var both = Frame(true, true, false, "front-and-rear");
                var healedBoth = Frame(true, true, true, "front-and-healed-rear");
                int Difference(Color32 a, Color32 b) => Math.Max(Math.Abs(a.r - b.r), Math.Max(Math.Abs(a.g - b.g), Math.Abs(a.b - b.b)));
                var lit = Enumerable.Range(0, both.Length).Where(i => Difference(rearOnly[i], healedRear[i]) > 40).ToArray();
                Assert.That(lit.Count(i => rearOnly[i].a >= 250), Is.GreaterThan(200), "The treatment should visibly light the recipient.");
                var covered = lit.Where(i => frontOnly[i].a >= 254).ToArray();
                Assert.That(covered.Length, Is.GreaterThan(200), "The foreground silhouette must intersect the treatment.");
                int leaks = covered.Count(i => Difference(both[i], healedBoth[i]) > 5);
                TestContext.WriteLine($"Rear treatment changed {leaks} of {covered.Length} opaque foreground pixels.");
                Assert.That(leaks, Is.LessThanOrEqualTo(covered.Length / 100), "A rear actor's treatment is drawing onto an opaque nearer hero.");
                Assert.That(emitters.All(renderer => renderer.sortingOrder < host.GetComponent<Canvas>().sortingOrder), Is.True);
            }
            finally
            {
                frontBody.transform.position = originalPosition;
                rearBody.enabled = frontBody.enabled = true;
                RenderTexture.active = originalTarget;
                sample.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(sample.gameObject);
            }
        }

        // scene 为战斗场景，name 和 directory 是截帧名及目录，width 和 height 是输出尺寸。返回 IEnumerator，临时切换分辨率并恢复原视口。
        internal static IEnumerator CaptureScene(Scene scene, string name, string directory,int width=1920,int height=1080)
        {
            if (string.IsNullOrWhiteSpace(directory)) yield break;
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null),
                "Native feedback screenshots require a graphics device, not an interactive Game view.");
            Directory.CreateDirectory(directory);
            var roots = scene.GetRootGameObjects();
            var host = roots.Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            var canvas = host.GetComponent<Canvas>();
            var scaler = host.GetComponent<CanvasScaler>();
            var camera = canvas.worldCamera;
            Assert.That(camera, Is.Not.Null);
            var cameras = roots.SelectMany(x => x.GetComponentsInChildren<Camera>())
                .Where(x => x.enabled && !x.targetTexture).OrderBy(x => x.depth).ToArray();
            Assert.That(cameras, Does.Contain(camera));
            var original = cameras.Select(x => (x.targetTexture, x.rect, x.aspect)).ToArray();
            float originalScale = canvas.scaleFactor;
            bool originalScalerEnabled = scaler.enabled;
            var viewport = camera.GetComponent<BattlePreviewViewport>();
            var apply = typeof(BattlePreviewViewport).GetMethod("ApplyScreen", Instance);
            var target = RenderTexture.GetTemporary(width, height, 24);
            var active = RenderTexture.active;
            Texture2D image = null;
            try
            {
                foreach (var item in cameras)
                {
                    item.targetTexture = target;
                    item.rect = new Rect(0, 0, 1, 1);
                    item.aspect = width / (float)height;
                }
                // A batch Editor does not pump WaitForEndOfFrame. Drive the exact
                // capture projection and render explicitly without a visible Game view.
                scaler.enabled = false;
                canvas.scaleFactor = Mathf.Min(width/1920f,height/1080f);
                apply.Invoke(viewport, new object[] { new Vector2Int(width, height), new Rect(0, 0, width, height) });
                Canvas.ForceUpdateCanvases();
                // One ordinary player-loop tick updates projected status anchors after
                // the viewport change; unlike WaitForEndOfFrame this runs in batchmode.
                yield return null;
                // 暂停时不会自动刷新数字投影。仅按截帧视口重投影，不推进治疗和伤害的时钟。
                var simulation = Field(host, "simulation");
                if (simulation != null && Field(simulation, "turnHud") is object hud)
                    Call(hud, "TickFeedback", 0f);
                Canvas.ForceUpdateCanvases();
                foreach (var item in cameras) item.Render();
                RenderTexture.active = target;
                image = new Texture2D(width, height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply(false, false);
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), image.EncodeToPNG());
                Debug.Log("ASTRAL_ACTION_FEEDBACK_CAPTURE " + name);
            }
            finally
            {
                for (int i = 0; i < cameras.Length; i++)
                {
                    cameras[i].targetTexture = original[i].targetTexture;
                    cameras[i].rect = original[i].rect;
                    cameras[i].aspect = original[i].aspect;
                }
                canvas.scaleFactor = originalScale;
                scaler.enabled = originalScalerEnabled;
                apply.Invoke(viewport, new object[] { new Vector2Int(Screen.width, Screen.height), Screen.safeArea });
                Canvas.ForceUpdateCanvases();
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                if (image) Object.Destroy(image);
            }
        }
        private static BattleFlowEvent Event(ulong sequence, BattleFlowEventKind kind, BattleActionOrigin origin, bool burn,
            int amount = 0, BattleStatusKind? status = null, int statusTurns = 2, int statusStrength = 10,
            string sourceId = "ally-1", string targetId = "ally-1")
        {
            var ctor = typeof(BattleFlowEvent).GetConstructors(Instance).Single();
            var values = ctor.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue : p.ParameterType == typeof(ulong) ? (object)sequence : p.ParameterType == typeof(int) ? 1 : (object)kind).ToArray();
            var named = new Dictionary<string, object> { ["sequence"] = sequence, ["kind"] = kind, ["sourceId"] = sourceId, ["targetId"] = targetId, ["origin"] = origin, ["useSoulBurn"] = burn };
            named["amount"] = amount;
            if (status.HasValue) named["statusKind"] = status.Value;
            if (status.HasValue)
                named["status"] = Activator.CreateInstance(typeof(BattleStatusSnapshot), Instance, null, new object[] { status.Value, statusTurns, statusStrength }, null);
            foreach (var p in ctor.GetParameters()) if (named.TryGetValue(p.Name, out var value)) values[p.Position] = value;
            return (BattleFlowEvent)ctor.Invoke(values);
        }
        private static object Create(string type, params object[] args) => Activator.CreateInstance(Type.GetType("AstralOath.Client.BattleScene." + type + ", AstralOath.Client.BattleScene", true), Instance, null, args, null);
        private static object Field(object value, string name) => value.GetType().GetField(name, Instance).GetValue(value);
        private static object Call(object value, string method, params object[] args) => value.GetType().GetMethod(method, Instance).Invoke(value, args);
        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            (onlineHud as IDisposable)?.Dispose(); (feedback as IDisposable)?.Dispose();
            onlineHud = feedback = null;
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}
#endif
