#if UNITY_EDITOR
using EditorSceneManager = global::AstralOath.Editor.NameScenes;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class BattleDualAttackTimingTests
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private Scene scene;

        // Fixtures here have no cut-ins. Their hit times are source seconds.
        // Tick consumes elapsed seconds, including the health trail and HUD clocks.
        private static float PlaybackSeconds(float source) => source / 1.2f;

        [UnityTest]
        public IEnumerator PillarHitMarkersDoNotTryToPlayNonexistentClips()
        {
            var warnings = new List<string>();
            void Capture(string message,string stack,LogType type)
            {
                if (type==LogType.Warning && message.Contains("aming_skill_02_pillar")) warnings.Add(message);
            }
            Application.logMessageReceived+=Capture;
            try
            {
                scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1008");
                yield return null;
                yield return null;
                Assert.That(warnings,Is.Empty);
            }
            finally { Application.logMessageReceived-=Capture; }
        }

        [UnityTest]
        public IEnumerator AitherShowsEveryGlyphOfHisFirstSkillOnTheHud()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1018");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var map = host.GetComponentInChildren<BindingMap>();
            map.Require<GameButton>("skill1").onClick.Invoke();
            Assert.That(host.TrySelectBattleTarget("enemy-1"), Is.True);
            Call(simulation, "Tick", .16f);
            var banner = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Top Bar/Skill Use Banner"));
            Assert.That(banner.gameObject.activeInHierarchy, Is.True);
            var name = banner.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skill Name")).GetComponent<GameText>();
            Assert.That(banner.Find(global::AstralOath.Client.Core.NodeLabel.Path("Caster Name")).GetComponent<GameText>().text, Is.EqualTo("埃德勒"));
            Assert.That(name.text, Is.EqualTo("精灵的絮语"));
            Canvas.ForceUpdateCanvases();
            name.ForceMeshUpdate();
            var glyphs = name.textInfo.characterInfo.Take(name.textInfo.characterCount).Where(glyph => glyph.isVisible)
                .Select(glyph => glyph.character).ToArray();
            Assert.That(new string(glyphs), Is.EqualTo(name.text), "Each character must produce a visible TMP quad in the second row.");
            Assert.That(banner.GetComponent<Canvas>().sortingOrder, Is.GreaterThan(map.Require<GameButton>("pause").GetComponent<Canvas>().sortingOrder));
            // Hold this action frame while the capture helper switches the camera to its 1080p target.
            Call(simulation, "SetPaused", true);
            yield return BattleActionFeedbackVisualTests.CaptureScene(scene, "aither-skill-banner", Environment.GetEnvironmentVariable("ASTRAL_BATTLE_CAPTURE_DIR"));
            Assert.That(banner.gameObject.activeInHierarchy, Is.True);
        }

        [UnityTest]
        public IEnumerator CelineS3KeepsTheDamageSharerOffStageButUpdatesBothHealthBars()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1103");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var views = (IDictionary)Field(simulation, "views");
            var caster = host.SimulationSnapshot.CurrentActorId;
            Assert.That(host.SimulationSnapshot.GetUnit(caster).DefinitionId, Is.EqualTo("c1103"));
            const string skill = "c1103.s3", victim = "enemy-3", holder = "enemy-1";
            long Health(string id) => (long)views[id].GetType().GetProperty("PresentedHealth", Instance).GetValue(views[id]);
            BattlePreviewActor Body(string id) => (BattlePreviewActor)views[id].GetType().GetProperty("Actor").GetValue(views[id]);
            long victimStart = Health(victim), holderStart = Health(holder);
            queue.Enqueue(Event(BattleFlowEventKind.Damage, caster, skill, null, BattleActionOrigin.Primary,
                amount: 80, target: victim, hitKind: BattleHitKind.Critical));
            // Intrinsic sharing and Aurius both retain the attacker's source ID.
            queue.Enqueue(Event(BattleFlowEventKind.Damage, caster, skill, null, BattleActionOrigin.Primary,
                amount: 20, target: holder, hitKind: BattleHitKind.None));
            Call(simulation, "Present", Event(BattleFlowEventKind.Action, caster, skill, "c_celine_skill_03",
                BattleActionOrigin.Primary, target: victim));
            var presentation = Field(simulation, "skillPresentation");
            var stage = Field(presentation, "cinematic");
            var cast = (Transform[])Field(stage, "targets");
            var directory = Environment.GetEnvironmentVariable("ASTRAL_BATTLE_CAPTURE_DIR");
            float Clock() => (float)presentation.GetType().GetProperty("StageTime", Instance).GetValue(presentation);
            for (int i = 0; i < 300 && Clock() < 1.6f; i++) Call(simulation, "Tick", 1f / 60f);
            if (!string.IsNullOrEmpty(directory))
                BattleScenePreviewTests.Capture(host.GetComponent<Canvas>().worldCamera, directory, "CelineShared.png");
            Assert.That(cast.Length, Is.EqualTo(1), "Shared damage must not add a second cinematic victim.");
            Assert.That(cast[0], Is.SameAs(Body(victim).transform));
            Renderer Sprite(string id) => (Renderer)typeof(BattlePreviewActor).GetProperty("PresentationRenderer", Instance).GetValue(Body(id));
            Assert.That(Sprite(victim).enabled, Is.True, "The direct target is visible during the chase.");
            Assert.That(Sprite(holder).enabled, Is.False, "The protector remains with the hidden bystanders.");
            var lastHit = ((float[])Field(simulation, "hitTimes")).Last();
            for (int i = 0; i < 600 && Clock() < lastHit; i++) Call(simulation, "Tick", 1f / 60f);
            Assert.That(Health(victim), Is.EqualTo(victimStart - 80));
            Assert.That(Health(holder), Is.EqualTo(holderStart - 20));
            for (int i = 0; i < 360 && !Sprite(holder).enabled; i++) Call(simulation, "Tick", 1f / 60f);
            Assert.That(Sprite(holder).enabled, Is.True, "Return the protector to the battlefield after the cinematic.");
        }

        [UnityTest]
        public IEnumerator AreaS3KeepsAProtectorHitDirectlyAndIgnoresOnlyIndirectHits()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c5071");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var caster = host.SimulationSnapshot.CurrentActorId;
            const string skill = "c5071.s3";
            void Damage(string id, BattleHitKind hit, int damage) => queue.Enqueue(Event(BattleFlowEventKind.Damage,
                caster, skill, null, BattleActionOrigin.Primary, amount: damage, target: id, hitKind: hit));
            Damage("enemy-1", BattleHitKind.Normal, 80);
            Damage("enemy-3", BattleHitKind.None, 20);
            Damage("enemy-2", BattleHitKind.Miss, 10);
            Damage("enemy-3", BattleHitKind.Crushing, 0);
            Damage("enemy-4", BattleHitKind.Critical, 100);
            Damage("enemy-3", BattleHitKind.None, 25);
            Call(simulation, "Present", Event(BattleFlowEventKind.Action, caster, skill, "c_bellona_a01_skill_03", BattleActionOrigin.Primary));
            var targets = (Transform[])Field(Field(Field(simulation, "skillPresentation"), "cinematic"), "targets");
            var views = (IDictionary)Field(simulation, "views");
            Transform Actor(object view) => ((BattlePreviewActor)view.GetType().GetProperty("Actor").GetValue(view)).transform;
            Assert.That(targets.Length, Is.EqualTo(4));
            for (int i = 0; i < targets.Length; i++)
                Assert.That(targets[i], Is.SameAs(Actor(views["enemy-" + (i + 1)])),
                    "Use direct hit order even when the protector shares damage first or absorbs the entire hit.");
        }

        [UnityTest]
        public IEnumerator PassiveSupportPresentsAllAuthoritativeRecipients()
        {
            scene = EditorSceneManager.LoadSceneInPlayMode("Assets/Game/Modules/BattleScene/Scenes/BattleScene.unity",
                new LoadSceneParameters(LoadSceneMode.Additive));
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            host.StartBattle();
            var simulation = Field(host, "simulation");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            // A reaction selects the ally that took the critical hit. The resulting barriers go to four allies.
            const string passive = "c1037.s2";
            for (int slot = 1; slot <= 4; slot++)
                queue.Enqueue(Event(BattleFlowEventKind.StatusApplied, "ally-1", passive, null,
                    BattleActionOrigin.Passive, statusKind: BattleStatusKind.Barrier, target: "ally-" + slot));
            Call(simulation, "Present", Event(BattleFlowEventKind.Action, "ally-1", passive, "c_ras_skill_02",
                BattleActionOrigin.Passive, target: "ally-2"));
            var stage = Field(Field(simulation, "skillPresentation"), "cinematic");
            var recipients = (Transform[])Field(stage, "targets");
            Assert.That(recipients.Distinct().Count(), Is.EqualTo(4),
                "EFFECT location 6 must run on each ally granted the passive barrier.");
        }

        [UnityTest]
        public IEnumerator DualAttackBeginsAtLastHitWhileFirstActorRetainsRecovery()
        {
            // The per-hero asset boundary loads only this actual roster, including the dual attacker.
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
            Assert.That(host.SimulationSnapshot.GetUnit("ally-1").DefinitionId, Is.EqualTo("c1001"));
            Assert.That(host.SimulationSnapshot.GetUnit("ally-3").DefinitionId, Is.EqualTo("c1005"));
            var simulation = Field(host, "simulation");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            queue.Enqueue(Event(BattleFlowEventKind.Damage, "ally-1", "c1001.s2", null, BattleActionOrigin.Primary));
            queue.Enqueue(Event(BattleFlowEventKind.Action, "ally-3", "c1005.s1", "c_mercedes_skill_01", BattleActionOrigin.DualAttack));
            queue.Enqueue(Event(BattleFlowEventKind.Damage, "ally-3", "c1005.s1", null, BattleActionOrigin.DualAttack));
            Call(simulation, "Present", Event(BattleFlowEventKind.Action, "ally-1", "c1001.s2", "c_ras_skill_02", BattleActionOrigin.Primary));
            var skillBanner = host.GetComponentInChildren<BindingMap>().transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Top Bar/Skill Use Banner"));
            Assert.That(skillBanner.gameObject.activeInHierarchy, Is.True);
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(skillBanner.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skill Icon")).GetComponent<Image>().sprite), Is.EqualTo("sk_c1001_2"));
            Assert.That(skillBanner.Find(global::AstralOath.Client.Core.NodeLabel.Path("Caster Name")).GetComponent<GameText>().text, Is.Not.Empty);
            Assert.That(skillBanner.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skill Name")).GetComponent<GameText>().text, Is.Not.Empty);
            Assert.That(((GameText)Field(simulation, "banner")).text, Is.Empty);
            var first = Field(simulation, "skillPresentation");
            var hits = (float[])Field(simulation, "hitTimes");
            float lastHit = hits.Last();
            float duration = (float)Field(simulation, "actionDuration");
            Assert.That(duration, Is.GreaterThan(lastHit + .05f), "Fixture has a recovery segment after its final HIT.");
            Call(simulation, "Tick", PlaybackSeconds(lastHit) - .001f);
            Assert.That(Field(simulation, "presentedSkillId"), Is.EqualTo("c1001.s2"));
            Call(simulation, "Tick", .002f);
            Assert.That(Field(simulation, "presentedSkillId"), Is.EqualTo("c1005.s1"), "Dual attacker starts at the last source HIT, without waiting for return and CFX expiry.");
            Assert.That(Field(first, "caster"), Is.Not.Null, "The first actor keeps its recovery instead of teleporting home.");
            Assert.That(Field(simulation, "skillPresentation"), Is.Not.SameAs(first));
            Assert.That(skillBanner.gameObject.activeInHierarchy, Is.True);
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(skillBanner.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skill Icon")).GetComponent<Image>().sprite), Is.EqualTo("sk_c1005_1"));
            Call(simulation, "ShowPrompt");
            Assert.That(skillBanner.gameObject.activeSelf, Is.False, "Returning to the command prompt dismisses the skill banner.");
        }

        [UnityTest]
        public IEnumerator OffensivePassiveWaitsForPrimaryFeedbackAndKeepsControlsHidden()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1007");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var map = host.GetComponentInChildren<BindingMap>();
            var feedback = Field(simulation, "turnHud");
            var caster = host.SimulationSnapshot.CurrentActorId;
            queue.Enqueue(Event(BattleFlowEventKind.Damage, caster, "c1007.s1", null, BattleActionOrigin.Primary));
            queue.Enqueue(Event(BattleFlowEventKind.StatusApplied, caster, "c1007.s1", null, BattleActionOrigin.Primary,
                statusKind: BattleStatusKind.AttackUp));
            queue.Enqueue(Event(BattleFlowEventKind.CooldownChanged, caster, "c1007.s2", null, BattleActionOrigin.Primary, amount: 2, target: caster));
            queue.Enqueue(Event(BattleFlowEventKind.Action, caster, "c1007.s2", "c_wilderd_skill_02", BattleActionOrigin.Passive));
            Call(simulation, "Present", Event(BattleFlowEventKind.Action, caster, "c1007.s1", "c_wilderd_skill_01", BattleActionOrigin.Primary));

            float duration = (float)Field(simulation, "actionDuration");
            Call(simulation, "Tick", PlaybackSeconds(duration) - .001f);
            Assert.That(Field(simulation, "presentedSkillId"), Is.EqualTo("c1007.s1"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front/Frame/Status Icons")).GetChild(0)
                .GetComponent<Image>().sprite), Is.EqualTo("stic_att_up"));
            Assert.That(map.Require<GameButton>("skill2").transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Cooldown Overlay")).gameObject.activeSelf, Is.True);
            Assert.That(map.Require<GameButton>("skill2").interactable, Is.False);
            int hits = (int)Field(feedback, "hitCount");
            Call(simulation, "Tick", .002f);
            Assert.That(Field(simulation, "presentedSkillId"), Is.EqualTo("c1007.s2"));
            Assert.That((int)Field(feedback, "hitCount"), Is.EqualTo(hits), "Passive joins the existing combo.");
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Top Bar/Skill Use Banner/Skill Icon")).GetComponent<Image>().sprite),
                Is.EqualTo("pa_c1007_2"));
            Assert.That(map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skills")).gameObject.activeSelf, Is.False);
        }

        // 无参数，返回 IEnumerator。水扇被动收势至敌方反击前，已回到持续播放的待机，不能在原图等待点定格。
        [UnityTest]
        public IEnumerator SeasideBellonaSettlesBeforeAQueuedCounter()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c5071");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var id = host.SimulationSnapshot.CurrentActorId;
            queue.Enqueue(Event(BattleFlowEventKind.Damage, id, "c5071.s6", null, BattleActionOrigin.ExtraAttack));
            queue.Enqueue(Event(BattleFlowEventKind.Action, "enemy-1", BattlePreviewFactory.SlimeSkillId, null,
                BattleActionOrigin.Counter, target: id));
            queue.Enqueue(Event(BattleFlowEventKind.Damage, "enemy-1", BattlePreviewFactory.SlimeSkillId, null,
                BattleActionOrigin.Counter, target: id));
            Call(simulation, "Present", Event(BattleFlowEventKind.Action, id, "c5071.s6",
                "c_bellona_a01_skill_02", BattleActionOrigin.ExtraAttack));
            var caster = Field(Field(simulation, "skillPresentation"), "caster");
            var player = Field(caster, "player");
            var duration = (float)Field(simulation, "actionDuration");
            Call(simulation, "Tick", PlaybackSeconds(duration - .28f));
            bool stillCasting = (bool)Field(caster, "playingBattleAnimation");
            var capture = Environment.GetEnvironmentVariable("ASTRAL_UNIT_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(capture))
                BattleScenePreviewTests.Capture(host.GetComponent<Canvas>().worldCamera, capture, "FanRecovery.png");
            Call(simulation, "Tick", PlaybackSeconds(.28f) + .001f);
            Assert.That(Field(simulation, "presentedSkillId"), Is.EqualTo(BattlePreviewFactory.SlimeSkillId));
            Assert.That(Field(caster, "playingBattleAnimation"), Is.False);
            Assert.That(stillCasting, Is.False, "An authored delay after skill2 must not freeze its final pose.");
            Assert.That((float)player.GetType().GetProperty("Time", Instance).GetValue(player), Is.GreaterThan(.15f));
            if (!string.IsNullOrEmpty(capture))
                BattleScenePreviewTests.Capture(host.GetComponent<Canvas>().worldCamera, capture, "FanCounterStart.png");
        }

        [UnityTest]
        public IEnumerator AnExtraAttackWaitsForThePreviousCastersIdleBlend() =>
            WaitForPreviousIdle(BattleActionOrigin.ExtraAttack);

        // 无参数，返回 IEnumerator。敌方反击接管施法者时，施法者必须已经完成从攻击到待机的过渡。
        [UnityTest]
        public IEnumerator CounterWaitsForThePreviousCastersIdleBlend() =>
            WaitForPreviousIdle(BattleActionOrigin.Counter);

        // origin 为 BattleActionOrigin 派生行动来源，返回 IEnumerator，检查接棒首帧的姿态而非只检查技能名。
        private IEnumerator WaitForPreviousIdle(BattleActionOrigin origin)
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            queue.Enqueue(Event(BattleFlowEventKind.Damage, "ally-1", "c1001.s2", null, BattleActionOrigin.Primary));
            bool counter = origin == BattleActionOrigin.Counter;
            string next = counter ? "enemy-1" : "ally-3";
            string skill = counter ? BattlePreviewFactory.SlimeSkillId : "c1005.s1";
            string target = counter ? "ally-1" : "enemy-1";
            queue.Enqueue(Event(BattleFlowEventKind.Action, next, skill, counter ? null : "c_mercedes_skill_01", origin, target: target));
            queue.Enqueue(Event(BattleFlowEventKind.Damage, next, skill, null, origin, target: target));
            Call(simulation, "Present", Event(BattleFlowEventKind.Action, "ally-1", "c1001.s2", "c_ras_skill_02", BattleActionOrigin.Primary));
            var caster = Field(Field(simulation, "skillPresentation"), "caster");
            var player = Field(caster, "player");
            float duration = (float)Field(simulation, "actionDuration");
            Call(simulation, "Tick", PlaybackSeconds(duration) + .001f);
            Assert.That(Field(simulation, "presentedSkillId"), Is.EqualTo(skill));
            Assert.That(Field(caster, "playingBattleAnimation"), Is.False);
            Assert.That((float)player.GetType().GetProperty("Time", Instance).GetValue(player), Is.GreaterThanOrEqualTo(.149f),
                "The new attack must not freeze the previous attack's last frame at idle mix time zero.");
        }

        [UnityTest]
        public IEnumerator CrushingDigitsUseTheOrdinaryAtlasAndALargerFootprint()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var hud = Field(Field(host, "simulation"), "turnHud");
            var layer = (RectTransform)Field(hud, "feedbackLayer");
            var kinds = new[] { BattleHitKind.Miss, BattleHitKind.Normal, BattleHitKind.Crushing, BattleHitKind.Critical };
            var numbers = new List<RawImage[]>();
            for (int i = 0; i < kinds.Length; i++)
            {
                var anchor = new GameObject("Probe" + i, typeof(RectTransform)).GetComponent<RectTransform>();
                anchor.SetParent(layer, false);
                anchor.anchoredPosition = new Vector2((i - 1.5f) * 390f, 192f);
                string id = "enemy-" + (i + 1);
                Call(hud, "ShowImpact", Event(BattleFlowEventKind.Damage, "ally-1", "c1001.s1", null,
                    BattleActionOrigin.Primary, amount: 24942, target: id, hitKind: kinds[i]), anchor, Vector3.zero, null);
                var digits = layer.Find(AstralOath.Client.Core.NodeLabel.Format(id)).GetComponentsInChildren<RawImage>();
                Assert.That(digits, Has.Length.EqualTo(5));
                numbers.Add(digits);
            }
            Call(hud, "TickFeedback", .32f);
            Canvas.ForceUpdateCanvases();
            var directory = Environment.GetEnvironmentVariable("ASTRAL_BATTLE_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(directory))
                BattleScenePreviewTests.Capture(host.GetComponent<Canvas>().worldCamera, directory, "ImpactKinds.png");
            for (int i = 0; i < numbers[1].Length; i++)
            {
                var ordinary = numbers[1][i];
                var crush = numbers[2][i];
                Assert.That(crush.texture, Is.SameAs(ordinary.texture));
                Assert.That(crush.uvRect, Is.EqualTo(ordinary.uvRect));
                foreach (string edge in new[] { "top", "bottom" })
                    Assert.That(Field(crush, edge), Is.EqualTo(Field(ordinary, edge)));
                Assert.That(crush.rectTransform.rect.height,
                    Is.EqualTo(ordinary.rectTransform.rect.height * 1.25f).Within(.01f));
                Assert.That(numbers[0][i].rectTransform.rect.height, Is.LessThan(ordinary.rectTransform.rect.height));
                Assert.That(numbers[3][i].rectTransform.rect.height, Is.GreaterThan(crush.rectTransform.rect.height));
                Assert.That(Field(numbers[3][i], "bottom"), Is.Not.EqualTo(Field(crush, "bottom")));
            }
        }

        [UnityTest]
        public IEnumerator VictoryWaitsForTheLastDamageAndComboToFade()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var hud = Field(simulation, "turnHud");
            var marker = host.GetComponentInChildren<BindingMap>().transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front"));
            var match = (BattleMatch)Field(simulation, "match");
            var state = match.Snapshot;
            var terminal = BattlePresentationWire.Snapshot(state.BattleId, state.RulesVersion,
                state.LastCommandSequence, state.LastEventSequence, state.TurnNumber, null,
                BattleOutcome.AllyVictory, state.AllySoul, state.EnemySoul, state.Units.ToArray());
            bool Busy() => (bool)simulation.GetType().GetProperty("Busy", Instance).GetValue(simulation);
            for (int index = 0; index < 2; index++)
                Call(hud, "ShowDamageHit", "enemy-1", 1123, BattleHitKind.Normal, (RectTransform)marker, Vector3.zero, null);
            Call(hud, "HoldDamageFeedback", "enemy-1", .84f);
            Assert.That(Busy(), Is.False, "An ordinary turn does not wait for a lingering damage number.");
            typeof(BattleMatch).GetProperty("Snapshot", Instance).SetValue(match, terminal);
            Call(simulation, "AdvancePresentation", .85f);
            Assert.That(Busy(), Is.True, "CLEAR would freeze the final number and combo mid-fade.");
            Call(simulation, "AdvancePresentation", .25f);
            Assert.That(Busy(), Is.False, "Fully faded impacts must not stall victory.");
        }

        [UnityTest]
        public IEnumerator DamageTrailReleasesBeforeTheExtraAttackHits() =>
            AssertDamageTrailReleases(BattleActionOrigin.ExtraAttack, "ally-1", "c1001.s2", "c_ras_skill_02");

        [UnityTest]
        public IEnumerator DamageTrailReleasesBeforeTheDualAttackHits() =>
            AssertDamageTrailReleases(BattleActionOrigin.DualAttack, "ally-3", "c1005.s1", "c_mercedes_skill_01");

        private IEnumerator AssertDamageTrailReleases(BattleActionOrigin followUp, string source, string skill, string presentation)
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var marker = host.GetComponentInChildren<BindingMap>().transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front"));
            var health = marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP")).GetComponent<Image>();
            var trail = marker.GetComponentsInChildren<Image>(true).Single(image => image.name == global::AstralOath.Client.Core.NodeLabel.Format("Damage Trail"));
            float RedEnd() => trail.rectTransform.anchorMax.x;

            queue.Enqueue(Event(BattleFlowEventKind.Damage, "ally-1", "c1001.s2", null, BattleActionOrigin.Primary, amount: 900));
            queue.Enqueue(Event(BattleFlowEventKind.Action, source, skill, presentation, followUp));
            queue.Enqueue(Event(BattleFlowEventKind.Damage, source, skill, null, followUp, amount: 1100));
            Call(simulation, "Present", Event(BattleFlowEventKind.Action, "ally-1", "c1001.s2", "c_ras_skill_02", BattleActionOrigin.Primary));

            float healthBefore = health.fillAmount;
            float firstDuration = (float)Field(simulation, "actionDuration");
            float firstLastImpact = ((float[])Field(simulation, "hitTimes")).Last();
            float transition = followUp == BattleActionOrigin.DualAttack ? firstLastImpact : firstDuration;
            Call(simulation, "Tick", PlaybackSeconds(transition) + .01f);
            Assert.That(health.fillAmount, Is.LessThan(healthBefore), "The first action already dealt damage.");
            float healthAfterFirst = health.fillAmount;
            float windup = (float)Field(simulation, "impactSeconds") - (float)Field(simulation, "actionElapsed");
            Assert.That(windup, Is.GreaterThan(.01f));
            Call(simulation, "Tick", PlaybackSeconds(windup * .8f));
            Assert.That(health.fillAmount, Is.EqualTo(healthAfterFirst));
            float sinceHit = PlaybackSeconds(transition - firstLastImpact + windup * .8f) + .01f;
            float removed = Mathf.Clamp01((sinceHit - .5f) * 1.5f);
            Assert.That(RedEnd(), Is.EqualTo(Mathf.Lerp(healthBefore, healthAfterFirst, removed)).Within(.001f),
                "The first skill's own clock continues during the follow-up windup.");
            float lastImpact = ((float[])Field(simulation, "hitTimes")).DefaultIfEmpty((float)Field(simulation, "impactSeconds")).Last();
            Call(simulation, "Tick", PlaybackSeconds(lastImpact - (float)Field(simulation, "actionElapsed")));
            Assert.That(health.fillAmount, Is.LessThan(healthAfterFirst));
            Assert.That(RedEnd(), Is.EqualTo(healthAfterFirst).Within(.001f));
            Call(simulation, "Tick", .49f);
            Assert.That(RedEnd(), Is.EqualTo(healthAfterFirst).Within(.001f), "The follow-up holds its own lost interval.");
            // Sample at +.70 s, before the synthetic action ends at +.778 s and
            // refreshes from the unchanged match snapshot.
            Call(simulation, "Tick", .21f);
            Assert.That((float)Field(simulation, "actionElapsed"), Is.LessThan((float)Field(simulation, "actionDuration")));
            Assert.That(RedEnd(), Is.EqualTo(Mathf.Lerp(healthAfterFirst, health.fillAmount, .3f)).Within(.001f),
                "After .5 s of hold and .2 s of retraction the trail should be 30% shorter.");
        }

        [UnityTest]
        public IEnumerator EachVisualHitFlashesOnlyTheTargetsReadinessPortrait()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var map = host.GetComponentInChildren<BindingMap>();
            var simulation = Field(host, "simulation");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var rail = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Portraits"));
            var flash = rail.Find(global::AstralOath.Client.Core.NodeLabel.Path("enemy-1/Hit Flash")).GetComponent<Image>();
            var other = rail.Find(global::AstralOath.Client.Core.NodeLabel.Path("enemy-2/Hit Flash")).GetComponent<Image>();
            queue.Enqueue(Event(BattleFlowEventKind.Damage, "ally-1", "c1001.s2", null, BattleActionOrigin.Primary, amount: 900));
            Call(simulation, "Present", Event(BattleFlowEventKind.Action, "ally-1", "c1001.s2", "c_ras_skill_02", BattleActionOrigin.Primary));
            var hits = (float[])Field(simulation, "hitTimes");
            Assert.That(hits.Length, Is.GreaterThan(1));
            foreach (float hit in hits)
            {
                Call(simulation, "Tick", PlaybackSeconds(hit - (float)Field(simulation, "actionElapsed")) + .001f);
                Assert.That(flash.enabled, Is.True, "Every authored hit flashes the damaged unit.");
                Assert.That(flash.color, Is.EqualTo(Color.red));
                Assert.That(other.enabled, Is.False);
                Call(simulation, "Tick", .2f);
                Assert.That(flash.enabled, Is.False);
            }
        }

        // 无参数，返回 IEnumerator。无外部图鉴的对局仍应解析全部神器名，深渊王冠只在持有者身上提示。
        [UnityTest]
        public IEnumerator ArtifactNamesResolveWithoutAnExternalGalleryAndCrownAppearsOnItsHolder()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var source = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Home/Configs/ArtifactCatalog.json");
            var lookup = (Func<string, (string Name, Sprite Icon)>)Field(simulation, "artifactCue");
            Assert.That(lookup, Is.Not.Null);
            foreach (var row in JsonUtility.FromJson<ArtifactCatalogData>(source.text).templates)
                Assert.That(lookup(row.id).Name, Is.EqualTo(row.name), row.id);
            var map = host.GetComponentInChildren<BindingMap>();
            var holder = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Allies/01 Front/Effect Words"));
            var victim = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front/Effect Words"));
            Call(simulation, "Present", Event(BattleFlowEventKind.ArtifactTriggered, "ally-1", "efm01", null,
                BattleActionOrigin.Primary, amount: 0, target: "ally-1"));
            Call(simulation, "ShowDueFeedback");
            Assert.That(holder.GetComponentsInChildren<GameText>(true).Count(label => label.text == "深渊王冠"), Is.EqualTo(1));
            Assert.That(victim.GetComponentsInChildren<GameText>(true).Any(label => label.text == "深渊王冠"), Is.False);
        }

        // 无参数，返回 IEnumerator。技能免伤在首击消费，普通吸血在末击才计入当前出手人的生命值。
        [UnityTest]
        public IEnumerator NullifiedMultiHitWaitsForTheLastImpactToHeal()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var views = (IDictionary)Field(simulation, "views");
            var map = host.GetComponentInChildren<BindingMap>();
            var hp = map.Require<GameText>("activeHp");
            var words = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front/Effect Words"));
            const string source = "ally-1", skill = "c1001.s2";
            const BattleActionOrigin primary = BattleActionOrigin.Primary;
            var actor = host.SimulationSnapshot.GetUnit(source);
            int max = actor.MaximumHealth;
            Call(simulation, "ShowActorPortrait", actor, true);
            Call(views[source], "SetHealth", (long)max - 800, max);
            var removal = Event(BattleFlowEventKind.StatusRemoved, source, skill, null, primary, BattleStatusKind.SkillNullifier);
            Call(views["enemy-1"], "ApplyStatus", removal.Status);
            queue.Enqueue(removal);
            queue.Enqueue(Event(BattleFlowEventKind.Damage, source, skill, null, primary, BattleStatusKind.SkillNullifier, amount: 0, statusTurns: 0));
            queue.Enqueue(Event(BattleFlowEventKind.Healing, source, skill, null, primary, amount: 374, target: source));
            Call(simulation, "Present", Event(BattleFlowEventKind.Action, source, skill, "c_ras_skill_02", primary));
            var hits = (float[])Field(simulation, "hitTimes");
            Assert.That(hits.Length, Is.GreaterThan(1));
            // 分帧推进，避免首击时直接让文字走完一整段动作的时间。
            const float step = 1f / 60f;
            for (int i = 0; i < 300 && (float)Field(simulation, "actionElapsed") < hits[0]; ++i)
                Call(simulation, "Tick", step);
            Assert.That(words.GetComponentsInChildren<GameText>().Select(w => w.text), Is.EquivalentTo(new[] { "技能伤害无效" }));
            Assert.That(hp.text, Is.EqualTo($"{max - 800}/{max}"), "吸血不应先于末击。");
            string directory = Environment.GetEnvironmentVariable("ASTRAL_ACTION_FEEDBACK_CAPTURE_DIR");
            for (int i = 0; i < 6 && (float)Field(simulation, "actionElapsed") + .04f < hits.Last(); ++i)
                Call(simulation, "Tick", step);
            Call(simulation, "SetPaused", true);
            yield return BattleActionFeedbackVisualTests.CaptureScene(scene, "skill-nullifier", directory);
            Call(simulation, "SetPaused", false);
            for (int i = 0; i < 300 && (float)Field(simulation, "actionElapsed") < hits.Last() + .12f; ++i)
                Call(simulation, "Tick", step);
            Assert.That(hp.text, Is.EqualTo($"{max - 426}/{max}"));
            Assert.That(words.GetComponentsInChildren<GameText>().Count(w => w.text == "技能伤害无效"), Is.LessThanOrEqualTo(1));
            Call(simulation, "SetPaused", true);
            yield return BattleActionFeedbackVisualTests.CaptureScene(scene, "skill-nullifier-heal", directory);
        }

        // 无参数，返回 IEnumerator。多段群攻中的受击前减伤与攻击后扣魂、冷却效果应使用各自的触发帧。
        [UnityTest]
        public IEnumerator ArtifactSideEffectsUseTheirOwnImpact()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var gauge = Field(simulation, "soulGauge");
            var hud = Field(simulation, "turnHud");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var map = host.GetComponentInChildren<BindingMap>();
            var words = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front/Effect Words"));
            const string source = "ally-1", skill = "c1001.s2";
            const BattleActionOrigin primary = BattleActionOrigin.Primary;
            Call(simulation, "ShowActorPortrait", host.SimulationSnapshot.GetUnit(source), true);
            Call(gauge, "Show", 30, false, null);
            Call(hud, "SetCooldown", 2, 4);
            var cooldown = ((IList)Field(hud, "cooldowns"))[2];
            queue.Enqueue(Event(BattleFlowEventKind.Damage, source, skill, null, primary, target: "enemy-2"));
            queue.Enqueue(Event(BattleFlowEventKind.ArtifactTriggered, "enemy-1", "efm15", "artifact.impact", primary, amount: 0));
            queue.Enqueue(Event(BattleFlowEventKind.Damage, source, skill, null, primary));
            queue.Enqueue(Event(BattleFlowEventKind.ArtifactTriggered, "enemy-2", "efk13", null, primary, amount: 0, target: "enemy-2"));
            queue.Enqueue(Event(BattleFlowEventKind.SoulChanged, "enemy-2", null, null, primary, amount: 20, side: BattleSide.Ally));
            queue.Enqueue(Event(BattleFlowEventKind.ArtifactTriggered, source, "efm17", null, primary, amount: 0, target: source));
            queue.Enqueue(Event(BattleFlowEventKind.CooldownChanged, source, "c1001.s3", null, primary, amount: 3, target: source, cooldownReduction: 1));
            Call(simulation, "Present", Event(BattleFlowEventKind.Action, source, skill, "c_ras_skill_02", primary));
            var hits = (float[])Field(simulation, "hitTimes");
            Call(simulation, "Tick", PlaybackSeconds(hits[0]) + .005f);
            Assert.That(Field(gauge, "displayed"), Is.EqualTo(30));
            Assert.That(Field(cooldown, "previousTurns"), Is.EqualTo(4));
            Assert.That(words.GetComponentsInChildren<GameText>().Any(w => w.text.Contains("水晶球")), Is.True);
            Call(simulation, "Tick", PlaybackSeconds(hits.Last() - (float)Field(simulation, "actionElapsed")) + .003f);
            Assert.That(Field(gauge, "displayed"), Is.EqualTo(20));
            Assert.That(Field(cooldown, "previousTurns"), Is.EqualTo(3));
        }

        // 无参数，返回 IEnumerator。跨回合神器等待出手人收尾，叠层用本次触发的绝对层数。
        [UnityTest]
        public IEnumerator TurnArtifactsWaitForHandoffAndDisplayLiveStacks()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var map = host.GetComponentInChildren<BindingMap>();
            var holder = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Allies/01 Front/Effect Words"));
            const BattleActionOrigin primary = BattleActionOrigin.Primary;
            const string source = "ally-1";
            queue.Enqueue(Event(BattleFlowEventKind.Damage, source, "c1001.s2", null, primary, amount: 300));
            var end = Event(BattleFlowEventKind.ArtifactTriggered, source, "efk07", "artifact.turn_end", primary, amount: 0, target: source);
            queue.Enqueue(end);
            queue.Enqueue(Event(BattleFlowEventKind.TurnEnded, source, null, null, primary));
            var start = Event(BattleFlowEventKind.TurnStarted, source, null, null, primary);
            queue.Enqueue(start);
            queue.Enqueue(Event(BattleFlowEventKind.ArtifactTriggered, source, "efh10", null, primary, amount: 0, target: source));
            Call(simulation, "Present", Event(BattleFlowEventKind.Action, source, "c1001.s2", "c_ras_skill_02", primary));
            var hits = (float[])Field(simulation, "hitTimes");
            Call(simulation, "Tick", PlaybackSeconds(hits.Last()) + .015f);
            Assert.That(queue.Contains(end), Is.True, "持有者回合结束神器应等前招收尾。");
            Assert.That(queue.Contains(start), Is.True);
            Assert.That(holder.GetComponentsInChildren<GameText>().Any(label => label.text.Contains("不凋零")), Is.False);
            for (int frame = 0; frame < 300 && queue.Count != 0; frame++) Call(simulation, "Tick", 1f / 60);
            Assert.That(queue, Is.Empty);
            Assert.That(holder.GetComponentsInChildren<GameText>().Count(label => label.text == "不凋零的回忆"), Is.EqualTo(1));
            Call(simulation, "Present", Event(BattleFlowEventKind.ArtifactTriggered, source, "efa08", null, primary, amount: 3, target: source));
            Call(simulation, "Present", Event(BattleFlowEventKind.ArtifactTriggered, source, "efw04", null, primary, amount: 10, target: source));
            Call(simulation, "ShowDueFeedback");
            var words = holder.GetComponentsInChildren<GameText>().Select(label => label.text);
            Assert.That(words, Does.Contain("紫色护身符x3"));
            Assert.That(words, Does.Contain("地狱切割机x10"));
        }

        /// <summary>无参数。主攻、追加攻击各自末击才挂增减益，攻击后神器和附加效果同拍。</summary>
        /// <returns>IEnumerator，等待场景加载后推进主攻击和追加攻击的显示时钟。</returns>
        [UnityTest]
        public IEnumerator MultiHitStatusesWaitForEachActionsFinalImpact()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var queue = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var map = host.GetComponentInChildren<BindingMap>();
            var target = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front/Effect Words"));
            var caster = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Allies/01 Front/Effect Words"));

            // 将一次已结算的单攻及其追加攻击送入现有多段演出，不依赖抽取神器或命中概率。
            const string source = "ally-1", skill = "c1001.s2", graph = "c_ras_skill_02";
            const BattleActionOrigin primary = BattleActionOrigin.Primary, extra = BattleActionOrigin.ExtraAttack;
            queue.Enqueue(Event(BattleFlowEventKind.Damage, source, skill, null, primary, amount: 300));
            queue.Enqueue(Event(BattleFlowEventKind.StatusApplied, source, skill, null, primary, BattleStatusKind.DefenseDown));
            queue.Enqueue(Event(BattleFlowEventKind.ArtifactTriggered, source, "efr02", null, primary, amount: 0, target: source));
            queue.Enqueue(Event(BattleFlowEventKind.StatusApplied, source, skill, null, primary, BattleStatusKind.Targeted));
            queue.Enqueue(Event(BattleFlowEventKind.StatusApplied, source, skill, null, primary, BattleStatusKind.AttackUp, target: source));
            queue.Enqueue(Event(BattleFlowEventKind.Action, source, skill, graph, extra));
            queue.Enqueue(Event(BattleFlowEventKind.Damage, source, skill, null, extra, amount: 300));
            queue.Enqueue(Event(BattleFlowEventKind.StatusApplied, source, skill, null, extra, BattleStatusKind.AttackDown));
            Call(simulation, "Present", Event(BattleFlowEventKind.Action, source, skill, graph, primary));
            var hits = (float[])Field(simulation, "hitTimes");
            Assert.That(hits.Length, Is.GreaterThan(1));
            Call(simulation, "Tick", PlaybackSeconds(hits[0]) - .001f);
            Assert.That(target.GetComponentsInChildren<GameText>(), Is.Empty);
            Call(simulation, "Tick", .003f);
            Assert.That(target.GetComponentsInChildren<GameText>(), Is.Empty, "首击不应提前挂弱化");
            Assert.That(caster.GetComponentsInChildren<GameText>(true).Count(label => label.text == "星辰之歌"), Is.Zero);
            var icons = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front/Frame/Status Icons"));
            Call(simulation, "Tick", PlaybackSeconds(hits.Last() - (float)Field(simulation, "actionElapsed")) - .001f);
            Assert.That(icons.childCount, Is.Zero, "末击前不显示状态图标");
            Assert.That(caster.GetComponentsInChildren<GameText>().Any(label => label.text == "攻击力提升"), Is.False);
            Call(simulation, "Tick", .003f);
            Assert.That(icons.childCount, Is.EqualTo(2));
            Assert.That(caster.GetComponentsInChildren<GameText>(true).Count(label => label.text == "星辰之歌"), Is.EqualTo(1));
            Assert.That(caster.GetComponentsInChildren<GameText>().Count(label => label.text == "攻击力提升"), Is.EqualTo(1));
            var labels = target.GetComponentsInChildren<GameText>();
            Assert.That(labels.Select(label => label.text), Is.EquivalentTo(new[] { "防御力降低", "标靶" }));
            var first = (RectTransform)labels.Single(label => label.text == "防御力降低").transform.parent;
            var latest = (RectTransform)labels.Single(label => label.text == "标靶").transform.parent;
            Assert.That(first.anchoredPosition.y, Is.GreaterThan(latest.anchoredPosition.y));
            Assert.That(latest.GetComponent<CanvasGroup>().alpha, Is.Positive, "触发帧已开始显示文字");
            Assert.That(target.GetComponentsInChildren<GameText>().Count(label => label.text == "标靶"), Is.EqualTo(1));
            Call(simulation, "Tick", PlaybackSeconds((float)Field(simulation, "actionDuration") - (float)Field(simulation, "actionElapsed")) + .001f);
            float windup = (float)Field(simulation, "impactSeconds") - (float)Field(simulation, "actionElapsed");
            Assert.That(windup, Is.Positive);
            Call(simulation, "Tick", PlaybackSeconds(windup) - .001f);
            Assert.That(target.GetComponentsInChildren<GameText>().Any(label => label.text == "攻击力降低"), Is.False);
            Call(simulation, "Tick", .003f);
            Assert.That(target.GetComponentsInChildren<GameText>().Any(label => label.text == "攻击力降低"), Is.False);
            var extraHits = (float[])Field(simulation, "hitTimes");
            Call(simulation, "Tick", PlaybackSeconds(extraHits.Last() - (float)Field(simulation, "actionElapsed")) + .001f);
            Assert.That(target.GetComponentsInChildren<GameText>().Count(label => label.text == "攻击力降低"), Is.EqualTo(1));
        }

        /// <summary>无参数。模拟同一技能先压低敌方、攻击后再推进己方的速攻值，校验两侧的提示时点。</summary>
        /// <returns>IEnumerator，等待场景就绪后分别观察首击和末击。</returns>
        [UnityTest]
        public IEnumerator ReadinessOnHitAndAfterAttackMatchTheirOwnRecipients()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c2003");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var map = host.GetComponentInChildren<BindingMap>();
            var enemy = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/01 Front/Effect Words"));
            var ally = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Allies/01 Front/Effect Words"));
            var type = simulation.GetType();
            type.GetField("presentedSkillId", Instance).SetValue(simulation, "c2003.s3");
            type.GetField("presentedCasterId", Instance).SetValue(simulation, "ally-1");
            type.GetField("impactSeconds", Instance).SetValue(simulation, .1f);
            type.GetField("lastDamageImpact", Instance).SetValue(simulation, .5f);
            var hud = Field(simulation, "turnHud");
            Call(hud, "SetReadiness", "enemy-1", 5000);
            Call(hud, "SetReadiness", "ally-1", 0);
            Call(simulation, "Present", Event(BattleFlowEventKind.ReadinessChanged, "ally-1", null, null,
                BattleActionOrigin.Primary, amount: 2500, target: "enemy-1"));
            Call(simulation, "Present", Event(BattleFlowEventKind.ReadinessChanged, "ally-1", null, null,
                BattleActionOrigin.Primary, amount: 2500, target: "ally-1"));
            type.GetField("actionElapsed", Instance).SetValue(simulation, .1f);
            Call(simulation, "ShowDueFeedback");
            Assert.That(enemy.GetComponentsInChildren<GameText>(true).Length, Is.EqualTo(1), "敌方降速攻随首击出现");
            Assert.That(ally.GetComponentsInChildren<GameText>(true), Is.Empty, "友方加速攻应等本次攻击结束");
            type.GetField("actionElapsed", Instance).SetValue(simulation, .5f);
            Call(simulation, "ShowDueFeedback");
            Assert.That(ally.GetComponentsInChildren<GameText>(true).Single().text, Is.EqualTo("速攻值提升"));
        }

        [UnityTest]
        public IEnumerator OnlyAnExplicitCooldownReductionShowsItsActualTurns()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var words = host.GetComponentInChildren<BindingMap>().transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Allies/01 Front/Effect Words"));
            Assert.That(words, Is.Not.Null);
            string[] Captions() => words.GetComponentsInChildren<TMPro.TMP_Text>(true)
                .Select(caption => caption.text).ToArray();

            Call(simulation, "Present", Event(BattleFlowEventKind.CooldownChanged, "ally-1", "c1074.s3", null,
                BattleActionOrigin.Primary, amount: 4, target: "ally-1"));
            Call(simulation, "ShowDueFeedback");
            Assert.That(Captions().Any(text => text.Contains("冷却") || text.Contains("减少")), Is.False);

            Call(simulation, "Present", Event(BattleFlowEventKind.CooldownChanged, "ally-1", "c1074.s3", null,
                BattleActionOrigin.Primary, amount: 0, target: "ally-1", cooldownReduction: 5));
            Call(simulation, "ShowDueFeedback");
            Assert.That(Captions(), Does.Contain("减少5回合"));
        }

        internal static BattleFlowEvent Event(BattleFlowEventKind kind, string source, string skill, string presentation, BattleActionOrigin origin,
            BattleStatusKind? statusKind = null, int amount = 30, string target = "enemy-1",
            int statusTurns = 2, int statusStrength = 5000, int? remainingHealth = 3000, BattleHitKind hitKind = BattleHitKind.Normal,
            int cooldownReduction = 0, BattleSide? side = null)
        {
            var ctor = typeof(BattleFlowEvent).GetConstructors(Instance).Single();
            var values = ctor.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue : p.ParameterType == typeof(ulong) ? (object)1UL : p.ParameterType == typeof(int) ? 1 : (object)kind).ToArray();
            var status = statusKind.HasValue && statusTurns > 0 ? typeof(BattleStatusSnapshot).GetConstructor(Instance, null,
                new[] { typeof(BattleStatusKind), typeof(int), typeof(int) }, null)
                .Invoke(new object[] { statusKind.Value, statusTurns, statusStrength }) : null;
            var named = new Dictionary<string, object> { ["kind"] = kind, ["sourceId"] = source, ["targetId"] = target, ["skillId"] = skill, ["presentationId"] = presentation, ["origin"] = origin, ["amount"] = amount, ["statusKind"] = statusKind, ["status"] = status, ["hitKind"] = hitKind, ["remainingHealth"] = remainingHealth };
            named["cooldownReduction"] = cooldownReduction;
            named["side"] = side;
            foreach (var p in ctor.GetParameters()) if (named.TryGetValue(p.Name, out var value)) values[p.Position] = value;
            return (BattleFlowEvent)ctor.Invoke(values);
        }
        private static object Field(object value, string field) => value.GetType().GetField(field, Instance).GetValue(value);
        private static object Call(object value, string method, params object[] args) => value.GetType().GetMethod(method, Instance).Invoke(value, args);
        [UnityTearDown] public IEnumerator Cleanup() { if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene); }
    }
}
#endif
