#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class BattleSoulGaugeConsumptionTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private Scene scene;
        private BattleHudPreview host;
        private BindingMap map;

        [UnitySetUp]
        public IEnumerator Load()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var roots = scene.GetRootGameObjects();
            host = roots.Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            map = roots.SelectMany(root => root.GetComponentsInChildren<BindingMap>()).Single(candidate => candidate.name == global::AstralOath.Client.Core.NodeLabel.Format("BattleHud"));
            Assert.That(host.SimulationSnapshot.AllySoul, Is.EqualTo(20));
        }

        [UnityTearDown]
        public IEnumerator Unload()
        {
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }

        [UnityTest]
        public IEnumerator ConfirmedSoulBurnDissolvesTheSpentSlotAndRestartClearsIt()
        {
            var burn = map.Require<GameButton>("soulBurn");
            Assert.That(ActiveSlots(), Is.Empty);
            burn.onClick.Invoke();
            Assert.That(ActiveSlots(), Is.Empty);
            burn.onClick.Invoke();
            Assert.That(ActiveSlots(), Is.Empty);
            Assert.That(host.SimulationSnapshot.AllySoul, Is.EqualTo(20));
            burn.onClick.Invoke();
            var enemy = host.SimulationSnapshot.Units.First(unit => unit.Slot.Side == BattleSide.Enemy);
            Assert.That(host.TrySelectBattleTarget(enemy.InstanceId), Is.True);
            Assert.That(ActiveSlots().Select(slot => slot.name), Is.EqualTo(NodeNames("Soul Consume 2")),
                "The confirmed cost starts the effect before the skill's hit or Cut-in.");
            var secondSoul = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Soul Gauge/Soul Indicators/Soul 2"));
            Assert.That(map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Soul Gauge/Soul Indicators/Soul 1")).gameObject.activeSelf, Is.True);
            Assert.That(secondSoul.gameObject.activeSelf, Is.False);
            Assert.That(ActiveSlots()[0].position, Is.EqualTo(secondSoul.position));
            yield return new WaitForSecondsRealtime(.25f);
            var slot = ActiveSlots().Single();
            foreach (string name in new[] { "soul_aura", "was_pati_b" })
            {
                var mesh = slot.Find(global::AstralOath.Client.Core.NodeLabel.Path("HUD particle " + name)).GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh.vertexCount, Is.GreaterThan(0), name);
                Assert.That(mesh.colors.Any(color => color.a > 0f), Is.True, name);
            }
            Assert.That(host.SimulationSnapshot.AllySoul, Is.EqualTo(12));

            host.PauseBattle();
            var aura = slot.Find(global::AstralOath.Client.Core.NodeLabel.Path("HUD particle soul_aura")).GetComponent<MeshFilter>().sharedMesh;
            var frozen = aura.vertices;
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(ActiveSlots().Length, Is.EqualTo(1));
            Assert.That(aura.vertices, Is.EqualTo(frozen));
            host.RestartBattle();
            yield return null;
            Assert.That(ActiveSlots(), Is.Empty);
            Assert.That(host.SimulationSnapshot.AllySoul, Is.EqualTo(20));
        }

        [Test]
        public void OnlyDisappearingWholeSlotsPlayAndAnIncomeUpdatePreservesTheBurst()
        {
            var simulation = typeof(BattleHudPreview).GetField("simulation", PrivateInstance).GetValue(host);
            var gauge = simulation.GetType().GetField("soulGauge", PrivateInstance).GetValue(simulation);
            var show = gauge.GetType().GetMethod("Show", new[] { typeof(int), typeof(bool), typeof(Vector2?) });
            var tick = gauge.GetType().GetMethod("Tick");
            Assert.That(show, Is.Not.Null);
            show.Invoke(gauge, new object[] { 79, false, null });
            show.Invoke(gauge, new object[] { 78, true, null });
            Assert.That(ActiveSlots(), Is.Empty);

            show.Invoke(gauge, new object[] { 57, true, null });
            Assert.That(ActiveSlots().Select(slot => slot.name), Is.EqualTo(NodeNames("Soul Consume 6", "Soul Consume 7")));
            show.Invoke(gauge, new object[] { 60, false, null });
            Assert.That(ActiveSlots().Select(slot => slot.name), Is.EqualTo(NodeNames("Soul Consume 6", "Soul Consume 7")));
            show.Invoke(gauge, new object[] { 10, false, null });
            Assert.That(ActiveSlots().Select(slot => slot.name), Is.EqualTo(NodeNames("Soul Consume 6", "Soul Consume 7")));
            tick.Invoke(gauge, new object[] { 5f });
            Assert.That(ActiveSlots(), Is.Empty);
        }

        [Test]
        public void OpponentRailRestoresAndSpendsOnlyWholeSlotsOnTheRight()
        {
            var railType = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOpponentSoulRail", true);
            var effect = typeof(BattleHudPreview).GetField("soulDisplay", PrivateInstance).GetValue(host);
            var dot = AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Game/Modules/BattleScene/Res/Textures/Hud/game_hud_soul_dot.png");
            using var rail = (IDisposable)Activator.CreateInstance(railType, PrivateInstance, null,
                new object[] { (RectTransform)map.transform.parent, effect, dot }, null);
            var railRoot = (RectTransform)map.transform.parent.Find(global::AstralOath.Client.Core.NodeLabel.Path("Opponent Soul Rail"));
            var show = railType.GetMethod("Show", PrivateInstance);
            var restore = railType.GetMethod("Restore", PrivateInstance);
            // 直接验证最终落点，兼容相对中心锚点和随父级宽度调整的偏移。
            var bounds = ((RectTransform)railRoot.parent).rect;
            Assert.That(railRoot.localPosition.x, Is.EqualTo(bounds.xMin + bounds.width * .82f - 92.4f).Within(.01f));
            Assert.That(railRoot.localPosition.y, Is.EqualTo(bounds.yMax - 120f).Within(.01f));
            Assert.That(railRoot.childCount, Is.EqualTo(8));

            restore.Invoke(rail, new object[] { 29 });
            Assert.That(Occupied(), Is.EqualTo(NodeNames("Soul 1", "Soul 2")));
            Assert.That(railRoot.GetChild(1).localPosition.x, Is.LessThan(railRoot.GetChild(0).localPosition.x));
            show.Invoke(rail, new object[] { 31, true });
            Assert.That(Occupied(), Is.EqualTo(NodeNames("Soul 1", "Soul 2", "Soul 3")));
            show.Invoke(rail, new object[] { 11, true });
            Assert.That(Occupied(), Is.EqualTo(NodeNames("Soul 1")));
            restore.Invoke(rail, new object[] { 9 });
            Assert.That(Occupied(), Is.Empty);
            restore.Invoke(rail, new object[] { 80 });
            Assert.That(Occupied(), Has.Length.EqualTo(8));
            Assert.That(host.SimulationSnapshot.AllySoul, Is.EqualTo(20), "The enemy display does not alter local souls.");

            string[] Occupied() => railRoot.Cast<Transform>().Select(slot => slot.Find(global::AstralOath.Client.Core.NodeLabel.Path("Soul")))
                .Where(mark => mark && mark.gameObject.activeSelf).Select(mark => mark.parent.name).ToArray();
        }

        private static string[] NodeNames(params string[] names) =>
            names.Select(global::AstralOath.Client.Core.NodeLabel.Format).ToArray();

        private Transform[] ActiveSlots()
        {
            var effects = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Soul Gauge/Soul Consumption Effects"));
            return effects ? effects.Cast<Transform>().Where(slot => slot.gameObject.activeSelf).ToArray()
                : Array.Empty<Transform>();
        }
    }
}
#endif
