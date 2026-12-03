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
        public IEnumerator HealthCostUpdatesTheCasterWithoutAttackingOrAbsorbingItsShield()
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
            float beforeHealthFill = healthBar.fillAmount;
            int amount = unit.CurrentHealth / 5;
            int remaining = unit.CurrentHealth - amount;
            var spent = BattlePresentationWire.Event(200, host.SimulationSnapshot.TurnNumber, BattleFlowEventKind.HealthSpent,
                unit.InstanceId, unit.InstanceId, amount, "c2011.s3", null, BattleActionOrigin.Primary,
                null, null, unit.Slot.Side, null, BattleHitKind.None, null, false, remaining, unit.MaximumHealth);

            Call(simulation, "Present", spent);
            Assert.That((long)view.GetType().GetProperty("PresentedHealth", Instance).GetValue(view), Is.EqualTo(remaining));
            Call(Field(view, "status"), "Tick", .5f);
            Assert.That((float)Field(Field(view, "status"), "target"),
                Is.EqualTo(remaining / (float)unit.MaximumHealth).Within(.0001f));
            Assert.That(healthBar.fillAmount, Is.LessThan(beforeHealthFill));
            Assert.That((long)Field(view, "presentedShield"), Is.EqualTo(shield));
            Assert.That((bool)Field(view, "invincible"), Is.True);
            Assert.That(host.StartedHitSounds, Is.EqualTo(hitSounds));
            Assert.That(animation.GetValue(player), Is.EqualTo(beforePose));
            Assert.That(feedback.GetComponentsInChildren<RawImage>().Length, Is.EqualTo(numbers));
            Assert.That(((IList)Field(simulation, "pendingFeedback")).Count, Is.Zero);

            Call(simulation, "Present", spent);
            Assert.That((long)view.GetType().GetProperty("PresentedHealth", Instance).GetValue(view), Is.EqualTo(remaining),
                "Replayed HP snapshots must not subtract the same cost a second time.");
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
