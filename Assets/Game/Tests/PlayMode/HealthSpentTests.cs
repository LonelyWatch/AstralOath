#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class HealthSpentTests
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private Scene scene;

        [UnityTest]
        public IEnumerator HealthCostUpdatesTheCasterWithoutAttackingOrAbsorbingItsShield() => HealthSnapshot(false);

        [UnityTest]
        public IEnumerator BalancedHealthUpdatesTheRecipientWithoutHealDamageOrShieldCallbacks() => HealthSnapshot(true);

        [UnityTest]
        public IEnumerator HealthBalanceWithoutOrdinaryHealingStillSelectsItsActualRecipientForPresentation() => HealthBalanceTargets(false);

        [UnityTest]
        public IEnumerator HealthBalanceAndHealingPresentBothDistinctRecipients() => HealthBalanceTargets(true);

        [UnityTest]
        public IEnumerator KarinKillCombinesTheTwoSelfReadinessWordsAndRetainsTheFullGain()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c2011");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var queue = (System.Collections.Generic.Queue<BattleFlowEvent>)Field(simulation, "playback");
            queue.Clear();
            const string caster = "ally-1";
            var hud = Field(simulation, "turnHud");
            Call(hud, "SetReadiness", caster, 0);
            var view = ((IDictionary)Field(simulation, "views"))[caster];
            var words = (IList)Field(Field(view, "effectWords"), "active");
            int initial = words.Count;
            foreach (int value in new[] { 1500, 5000 })
                queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.ReadinessChanged,
                    caster, null, null, BattleActionOrigin.Primary, amount: value, target: caster));
            Call(simulation, "AdvancePresentation", 0f);
            Assert.That(Call(hud, "ShowReadinessChange", caster, 5000), Is.Zero);
            Assert.That(words.Count - initial, Is.EqualTo(1));
            foreach (int value in new[] { 4000, 5500 })
                queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.ReadinessChanged,
                    caster, null, null, BattleActionOrigin.Primary, amount: value, target: caster));
            Call(simulation, "AdvancePresentation", 0f);
            Assert.That(words.Count - initial, Is.EqualTo(3), "Opposite changes must remain separate.");
        }

        [UnityTest]
        public IEnumerator KarinPaysBeforeTheStageEvenWhenTheFirstImpactIsDelayed()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c2011");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var queue = (System.Collections.Generic.Queue<BattleFlowEvent>)Field(simulation, "playback");
            var map = host.GetComponentInChildren<BindingMap>();
            var skill = map.Require<GameButton>("skill3");
            float deadline = Time.realtimeSinceStartup + 15f;
            while ((!skill.gameObject.activeInHierarchy || !skill.IsInteractable()) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(skill.gameObject.activeInHierarchy && skill.IsInteractable(), Is.True);
            string caster = host.SimulationSnapshot.CurrentActorId;
            var unit = host.SimulationSnapshot.GetUnit(caster);
            var view = ((IDictionary)Field(simulation, "views"))[caster];
            skill.onClick.Invoke();
            Assert.That(host.TrySelectBattleTarget("enemy-1"), Is.True);
            var cost = queue.Single(item => item.Kind == BattleFlowEventKind.HealthSpent);
            Assert.That(cost.SourceId, Is.EqualTo(caster));
            Assert.That(cost.Amount, Is.EqualTo(unit.CurrentHealth / 5));
            int remaining = unit.CurrentHealth - cost.Amount;
            Call(simulation, "AdvancePresentation", .05f);
            Assert.That(view.GetType().GetProperty("PresentedHealth", Instance).GetValue(view), Is.EqualTo(remaining));
            Assert.That(Field(simulation, "presentedSkillId"), Is.Not.EqualTo("c2011.s3"));
            var hud = Field(simulation, "turnHud");
            Assert.That(((IList)Field(hud, "impactLabels")).Count, Is.EqualTo(1));
            Assert.That(Field(hud, "hitCount"), Is.Zero, "Paying HP is not a hit.");
            Assert.That(map.Require<GameText>("activeHp").text,
                Is.EqualTo($"{remaining}/{unit.MaximumHealth}"));
            var capture = System.Environment.GetEnvironmentVariable("ASTRAL_BATTLE_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(capture))
                BattleScenePreviewTests.Capture(host.GetComponent<Canvas>().worldCamera, capture, "c2011-s3-cost.png");
            Call(simulation, "AdvancePresentation", .45f);
            Assert.That(Field(simulation, "presentedSkillId"), Is.EqualTo("c2011.s3"));
            Assert.That(view.GetType().GetProperty("PresentedHealth", Instance).GetValue(view), Is.EqualTo(remaining));
        }

        private IEnumerator HealthBalanceTargets(bool includeHealing)
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c2017");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var queue = (System.Collections.Generic.Queue<BattleFlowEvent>)Field(simulation, "playback");
            queue.Clear();
            // The authority may raise the lower caster by ratio synchronization while ordinary
            // healing is blocked. The selected higher ally is not the balance recipient.
            const string caster = "ally-1", selected = "ally-2";
            var unit = host.SimulationSnapshot.GetUnit(caster);
            queue.Enqueue(BattlePresentationWire.Event(200, host.SimulationSnapshot.TurnNumber,
                BattleFlowEventKind.HealthBalanced, caster, caster, 100, "c2017.s3", "c_acha_m_skill_03",
                BattleActionOrigin.Primary, null, null, unit.Slot.Side, null, BattleHitKind.None, null,
                false, unit.MaximumHealth, unit.MaximumHealth));
            if (includeHealing)
                queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.Healing,
                    caster, "c2017.s3", null, BattleActionOrigin.Primary, target: selected));
            var action = BattleDualAttackTimingTests.Event(BattleFlowEventKind.Action,
                caster, "c2017.s3", "c_acha_m_skill_03", BattleActionOrigin.Primary, target: selected);
            Assert.That(action.SourceId, Is.EqualTo(caster));
            Assert.That(action.TargetId, Is.EqualTo(selected));
            Assert.That(action.SkillId, Is.EqualTo("c2017.s3"));
            Call(simulation, "Present", action);
            var stage = Field(Field(simulation, "skillPresentation"), "cinematic");
            var recipients = (Transform[])Field(stage, "targets");
            var views = (IDictionary)Field(simulation, "views");
            var actor = (BattlePreviewActor)views[caster].GetType().GetProperty("Actor", Instance).GetValue(views[caster]);
            var selectedActor = (BattlePreviewActor)views[selected].GetType().GetProperty("Actor", Instance).GetValue(views[selected]);
            Assert.That(selectedActor.transform.GetInstanceID(), Is.Not.EqualTo(actor.transform.GetInstanceID()), "The selected ally must be a distinct actor.");
            var row = ((IDictionary)Field(simulation, "skills"))["c2017.s3"];
            TestContext.WriteLine("Support targetMode=" + Field(row, "target") + " selected=" + selectedActor.transform.GetInstanceID() +
                " balanced=" + actor.transform.GetInstanceID() + " actual=" + string.Join(",", recipients.Select(t => t.GetInstanceID())));
            // Transform implements IEnumerable; compare native instance ids, not identical child hierarchies.
            var expected = includeHealing ? new[] { actor.transform.GetInstanceID(), selectedActor.transform.GetInstanceID() }
                : new[] { actor.transform.GetInstanceID() };
            Assert.That(recipients.Select(t => t.GetInstanceID()), Is.EquivalentTo(expected),
                "Health ratio recipients participate in the actual presentation even without Healing events.");
        }

        private IEnumerator HealthSnapshot(bool balance)
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var map = host.GetComponentInChildren<BindingMap>();
            var simulation = Field(host, "simulation");
            var unit = host.SimulationSnapshot.GetUnit("ally-1");
            var views = (IDictionary)Field(simulation, "views");
            var view = views[unit.InstanceId];
            foreach (var kind in new[] { BattleStatusKind.Barrier, BattleStatusKind.Invincible })
            {
                var item = BattleDualAttackTimingTests.Event(BattleFlowEventKind.StatusApplied, unit.InstanceId,
                    "c2011.s3", null, BattleActionOrigin.Primary, statusKind: kind, target: unit.InstanceId);
                Call(simulation, "Present", item);
            }
            Call(simulation, "ShowDueFeedback");
            long shield = (long)Field(view, "presentedShield");
            Assert.That(shield, Is.GreaterThan(0));
            Assert.That((bool)Field(view, "invincible"), Is.True);
            var actor = (BattlePreviewActor)view.GetType().GetProperty("Actor", Instance).GetValue(view);
            var player = Field(actor, "player");
            var animation = player.GetType().GetProperty("CurrentAnimation");
            var beforePose = animation.GetValue(player);
            int hitSounds = host.StartedHitSounds;
            var feedback = map.transform.Find(NodeLabel.Path("Battle Feedback"));
            int numbers = feedback.GetComponentsInChildren<RawImage>().Length;
            Call(Field(view, "status"), "Tick", .5f);
            var healthBar = (Image)view.GetType().GetProperty("Health", Instance).GetValue(view);
            if (balance)
            {
                var initial = BattlePresentationWire.Event(199, host.SimulationSnapshot.TurnNumber, BattleFlowEventKind.HealthSpent,
                    unit.InstanceId, unit.InstanceId, unit.MaximumHealth / 2, "c2011.s3", null, BattleActionOrigin.Primary,
                    null, null, unit.Slot.Side, null, BattleHitKind.None, null, false, unit.MaximumHealth / 2, unit.MaximumHealth);
                Call(simulation, "Present", initial);
                Call(Field(view, "status"), "Tick", .5f);
            }
            float beforeHealthFill = healthBar.fillAmount;
            int amount = unit.CurrentHealth / 5;
            int remaining = balance ? unit.MaximumHealth : unit.CurrentHealth - amount;
            var spent = BattlePresentationWire.Event(200, host.SimulationSnapshot.TurnNumber, balance ? BattleFlowEventKind.HealthBalanced : BattleFlowEventKind.HealthSpent,
                unit.InstanceId, unit.InstanceId, amount, balance ? "c2017.s3" : "c2011.s3", null, BattleActionOrigin.Primary,
                null, null, unit.Slot.Side, null, BattleHitKind.None, null, false, remaining, unit.MaximumHealth);

            Call(simulation, "Present", spent);
            Assert.That((long)view.GetType().GetProperty("PresentedHealth", Instance).GetValue(view), Is.EqualTo(remaining));
            Call(Field(view, "status"), "Tick", .5f);
            Assert.That((float)Field(Field(view, "status"), "target"),
                Is.EqualTo(remaining / (float)unit.MaximumHealth).Within(.0001f));
            if (balance) Assert.That(healthBar.fillAmount, Is.GreaterThan(beforeHealthFill));
            else Assert.That(healthBar.fillAmount, Is.LessThan(beforeHealthFill));
            Assert.That((long)Field(view, "presentedShield"), Is.EqualTo(shield));
            Assert.That((bool)Field(view, "invincible"), Is.True);
            Assert.That(host.StartedHitSounds, Is.EqualTo(hitSounds));
            Assert.That(animation.GetValue(player), Is.EqualTo(beforePose));
            Assert.That(feedback.GetComponentsInChildren<RawImage>().Length, Is.EqualTo(numbers));
            Assert.That(((IList)Field(simulation, "pendingFeedback")).Count, Is.Zero);

            Call(simulation, "Present", spent);
            Assert.That((long)view.GetType().GetProperty("PresentedHealth", Instance).GetValue(view), Is.EqualTo(remaining),
                "Replayed absolute HP snapshots must be idempotent.");
        }

        private static object Field(object owner, string name) => owner.GetType().GetField(name, Instance).GetValue(owner);
        private static object Call(object owner, string name, params object[] arguments) =>
            owner.GetType().GetMethod(name, Instance).Invoke(owner, arguments);

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}
#endif
