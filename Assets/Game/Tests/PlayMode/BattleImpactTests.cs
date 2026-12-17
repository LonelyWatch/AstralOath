#if UNITY_EDITOR_WIN
using System.Collections;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using AssetDatabase = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class BattleImpactTests
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private Scene scene;

        [UnityTest]
        public IEnumerator RasS1PlaysBothSlashesAndOneHurtVoice() => CheckRas("skill1", 2, 1);

        [UnityTest]
        public IEnumerator RasS3PlaysFiveImpactsEvenWithFourTargets() => CheckRas("skill3", 5, 4);

        [Test]
        public void AuthoredEventsDeduplicatePerActionAndReleaseWithReplay()
        {
            var definition = AssetDatabase.LoadAssetAtPath<BattleSkillPreviewDefinition>(
                "Assets/Game/Modules/Summon/Res/Presentation/RaviSkillLoop/RaviSkillPreview.asset");
            var type = typeof(BattleSkillPreviewSession).Assembly.GetType("AstralOath.Client.BattleScene.BattleVoice", true);
            using var voice = (System.IDisposable)type.GetConstructors().Single().Invoke(new object[]
            {
                definition.AudioCatalog, definition.AudioBanks, null, new[] { definition.HeroId }, true, false, 0u
            });
            var play = type.GetMethod("PlayImpact", Private);
            Assert.That(play, Is.Not.Null);
            int Started() => (int)type.GetProperty("StartedHitCount").GetValue(voice);
            void Hit(int index, string effect) => play.Invoke(voice, new object[] { index, effect });
            Hit(0, null);
            Hit(1, "kylon_hit.cfx");
            Assert.That(Started(), Is.Zero, "A skill can carry its own impacts.");
            Hit(2, "hit_new_pierce_normal.cfx");
            Hit(2, "hit_new_pierce_normal.cfx");
            Hit(3, "hit_new_blunt_mult_normal.cfx");
            Assert.That(Started(), Is.EqualTo(2));
            type.GetMethod("Play").Invoke(voice, new object[] { definition.GraphId });
            Hit(0, "hit_new_slash_normal.cfx");
            Assert.That(Started(), Is.EqualTo(3), "The next action owns a fresh hit clock.");
            type.GetMethod("StopReplaySounds", Private).Invoke(voice, null);
            Assert.That((ICollection)type.GetField("replaySounds", Private).GetValue(voice), Is.Empty);
            Hit(0, "hit_new_blunt_normal.cfx");
            Assert.That(Started(), Is.EqualTo(4));
            voice.Dispose();
            Hit(1, "hit_new_blunt_normal.cfx");
            Assert.That(Started(), Is.EqualTo(4), "A released owner cannot restart an impact.");
        }

        private IEnumerator CheckRas(string button, int expectedHits, int hurtVoices)
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var preview = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(p => p);
            var skill = preview.GetComponentInChildren<BindingMap>().Require<GameButton>(button);
            float deadline = Time.realtimeSinceStartup + 12f;
            while (!skill.IsInteractable() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(skill.IsInteractable(), Is.True);
            var snapshot = preview.SimulationSnapshot;
            Assert.That(snapshot.GetUnit(snapshot.CurrentActorId).DefinitionId, Is.EqualTo("c1001"));
            var target = snapshot.Units.First(unit => unit.IsAlive && unit.Slot.Side == BattleSide.Enemy);
            var simulation = typeof(BattleHudPreview).GetField("simulation", Private).GetValue(preview);
            var type = simulation.GetType();
            var time = type.GetField("actionElapsed", Private);
            var tick = type.GetMethod("Tick");
            int before = preview.StartedHitSounds;
            skill.onClick.Invoke();
            Assert.That(preview.TrySelectBattleTarget(target.InstanceId), Is.True);
            tick.Invoke(simulation, new object[] { 0f });
            var hits = (float[])type.GetField("hitTimes", Private).GetValue(simulation);
            Assert.That(hits.Length, Is.EqualTo(expectedHits));
            Assert.That(preview.StartedHitSounds, Is.EqualTo(before), "No impact at cast time.");
            // Advance the battle clock, including any cut-in, without depending on wall-clock frame rate.
            int due = 0;
            for (int frame = 0; frame < 600 && due < hits.Length; frame++)
            {
                tick.Invoke(simulation, new object[] { 1f / 50f });
                float at = (float)time.GetValue(simulation);
                due = hits.Count(hit => hit <= at);
                int expected = due == 0 ? 0 : hurtVoices + due;
                Assert.That(preview.StartedHitSounds - before, Is.EqualTo(expected),
                    $"At {at:F3}s, {due} distinct impacts plus a single hurt voice per target.");
            }
            Assert.That(due, Is.EqualTo(expectedHits));
        }

        [UnityTearDown]
        public IEnumerator Unload()
        {
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}
#endif
