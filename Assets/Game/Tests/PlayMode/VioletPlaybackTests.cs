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
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class VioletPlaybackTests
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private Scene scene;

        /// <summary>无参数。用真实五段技能验证起手增益、逐段伤害和明确攻击后的速攻值提示。</summary>
        /// <returns>IEnumerator，等待演示场景与技能就绪后逐段校验演出。</returns>
        [UnityTest]
        public IEnumerator VioletSlashShowsTwoCumulativeHitsBeforeTheThreeFinishingHits()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c2074");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var hud = Field(simulation, "turnHud");
            var skill = host.GetComponentInChildren<BindingMap>().Require<GameButton>("skill3");
            float deadline = Time.realtimeSinceStartup + 15f;
            while ((!skill.gameObject.activeInHierarchy || !skill.IsInteractable()) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(skill.gameObject.activeInHierarchy && skill.IsInteractable(), Is.True);

            const string target = "enemy-1";
            var view = ((IDictionary)Field(simulation, "views"))[target];
            long start = (long)Property(view, "PresentedHealth");
            skill.onClick.Invoke();
            Assert.That(host.TrySelectBattleTarget(target), Is.True);
            var events = (Queue<BattleFlowEvent>)Field(simulation, "playback");
            var actor = events.First(item => item.Kind == BattleFlowEventKind.Action).SourceId;
            var actorView = ((IDictionary)Field(simulation, "views"))[actor];
            var words = host.GetComponentInChildren<BindingMap>().transform
                .Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Allies"))
                .GetChild(host.SimulationSnapshot.GetUnit(actor).Slot.Position - 1)
                .Find(global::AstralOath.Client.Core.NodeLabel.Path("Effect Words"));
            var portrait = ((IDictionary)Field(hud, "portraits"))[actor];
            var push = events.First(item => item.Kind == BattleFlowEventKind.ReadinessChanged && item.TargetId == actor);
            Assert.That(events.Any(item => item.Kind == BattleFlowEventKind.StatusApplied &&
                item.TargetId == actor && item.StatusKind == BattleStatusKind.AttackUp), Is.True);
            int damage = events.First(item => item.Kind == BattleFlowEventKind.Damage && item.TargetId == target).Amount;
            Assert.That(damage, Is.Positive);
            var advance = simulation.GetType().GetMethod("Tick", Instance);
            var output = Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
            for (int i = 0; i < 9; i++) advance.Invoke(simulation, new object[] { 1f / 60f });
            var statuses = new List<BattleStatusSnapshot>();
            actorView.GetType().GetMethod("CopyPresentedStatuses", Instance).Invoke(actorView, new object[] { statuses });
            Assert.That(statuses.Any(status => status.Kind == BattleStatusKind.AttackUp), Is.True,
                "Awakened S3 must display its accepted attack buff before the first slash.");
            Assert.That(words.GetComponentsInChildren<GameText>(true).Count(word => word.text == "攻击力提升"), Is.EqualTo(1),
                "起手给自身施加的增益在第一击前已提示");
            if (!string.IsNullOrWhiteSpace(output))
                BattleScenePreviewTests.Capture(host.GetComponent<Canvas>().worldCamera, output, "VioletAttackUp.png");
            var observations = new List<int>();
            var numbers = new List<long>();
            var losses = new List<long>();
            float[] checkpoints = { 2.02f, 2.13f, 2.82f, 3.52f, 4.61f, 5.33f, 5.74f, 6.15f, 6.25f, 6.36f };
            bool held = false;
            foreach (float time in checkpoints)
            {
                float elapsed = 0f;
                for (int tick = 0; tick < 600 && elapsed < time; tick++)
                {
                    advance.Invoke(simulation, new object[] { 1f / 60f });
                    elapsed = (float)Field(simulation, "actionElapsed");
                }
                Assert.That(elapsed, Is.InRange(time, time + .02f));
                int count = (int)Field(hud, "hitCount");
                observations.Add(count);
                Assert.That(Property(portrait, "ReadinessBp"), Is.EqualTo(count < 5 ? 0 : push.Amount),
                    "The acting hero gains readiness on the fifth hit, never during the two opening slashes.");
                Assert.That(words.GetComponentsInChildren<GameText>(true).Count(word => word.text == "速攻值提升"),
                    Is.EqualTo(count < 5 ? 0 : 1), "明确攻击后的效果只在第五击触发一次，不等回位");
                var total = ((IDictionary)Field(hud, "damageTotals"))[target];
                long cumulative = (long)Field(total, "Amount");
                long healthLoss = start - (long)Property(view, "PresentedHealth");
                TestContext.WriteLine($"{time:F2}s: combo={count}, number={cumulative}/{damage}, HP lost={healthLoss}");
                if (time == 2.82f)
                {
                    var combo = Field(hud, "hitCombo");
                    var label = Field(total, "Label");
                    held = combo != null && label != null && ((RectTransform)Property(combo, "Root")).gameObject.activeInHierarchy &&
                        ((RectTransform)Property(label, "Root")).gameObject.activeInHierarchy;
                }
                if (time <= 2.13f || time >= 6.15f)
                {
                    numbers.Add(cumulative);
                    losses.Add(healthLoss);
                }
                if (!string.IsNullOrWhiteSpace(output))
                    BattleScenePreviewTests.Capture(host.GetComponent<Canvas>().worldCamera, output, $"Violet{Mathf.RoundToInt(time * 100)}.png");
            }
            Assert.That(observations, Is.EqualTo(new[] { 1, 2, 2, 2, 2, 2, 2, 3, 4, 5 }));
            Assert.That(numbers.Last(), Is.EqualTo(damage));
            // The 100-damage demonstration shows 13, 29, 49, 72 and 100.
            var progress = new[] { 13, 29, 49, 72, 100 };
            for (int i = 0; i < progress.Length; i++)
            {
                Assert.That(numbers[i], Is.EqualTo(damage * (long)progress[i] / 100).Within(1), "Hit " + (i + 1));
                Assert.That(losses[i], Is.EqualTo(Math.Min(start, numbers[i])));
            }
            Assert.That(held, Is.True, "Both the second impact and its counter remain visible through the gold slash.");
        }

        private static object Field(object owner, string name) => owner.GetType().GetField(name, Instance).GetValue(owner);
        private static object Property(object owner, string name) => owner.GetType().GetProperty(name, Instance).GetValue(owner);

        [UnityTearDown]
        public IEnumerator UnloadScene()
        {
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}
#endif
