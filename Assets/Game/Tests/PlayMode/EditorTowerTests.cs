#if UNITY_EDITOR_WIN
using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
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
    public sealed class EditorTowerTests
    {
        private const string HomePath = "Assets/Game/Modules/Home/Scenes/GameHome.unity";
        private static readonly string[] QaEndpoints =
        {
            "http://127.0.0.1:7856", "http://127.0.0.1:7857", "http://127.0.0.1:7858", "http://127.0.0.1:7863"
        };
        private Scene home;

        [UnityTest, Timeout(300000)]
        public IEnumerator PairedEditorPlayEntersAndExitsAuthoritativeTowerBattle()
        {
            if (Environment.GetEnvironmentVariable("ASTRAL_EDITOR_TOWER_QA") != "1")
                Assert.Ignore("Explicit isolated signed Editor and arena API verification.");
            Assert.That(QaEndpoints, Does.Contain(Environment.GetEnvironmentVariable("ASTRAL_FOUNDATION_URL")),
                "This guest-writing fixture must run only against the private paired QA endpoint.");
            Assert.That(Environment.GetEnvironmentVariable("ASTRAL_EDITOR_CONTENT"), Is.Not.Null.And.Not.Empty);
            const string skipEntry = "ASTRAL_TEST_SKIP_ENTRY";
            const string guestName = "ASTRAL_ARENA_PLAYER_NAME";
            string oldSkip = Environment.GetEnvironmentVariable(skipEntry);
            string oldGuest = Environment.GetEnvironmentVariable(guestName);
            Environment.SetEnvironmentVariable(skipEntry, "1");
            Environment.SetEnvironmentVariable(guestName, "TowerQa" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                home = global::AstralOath.Editor.NameScenes.LoadSceneInPlayMode(HomePath, new LoadSceneParameters(LoadSceneMode.Additive));
                yield return Wait(() => home.isLoaded, "The Editor Home scene did not finish loading.");
                Assert.That(SceneManager.SetActiveScene(home), Is.True);
                yield return Wait(() => Map("HomeWindow"), "Signed Home did not open.", 100);
                yield return Click(Map("HomeWindow").Require<GameButton>("arena"), "Home Arena button never became ready.");
                yield return Wait(() => Map("ArenaTower"), "The authoritative tower page did not open.");
                var tower = Map("ArenaTower");
                yield return Click(tower.Require<GameButton>("challenge"), "The new guest could not challenge the first stage.");
                var formation = tower.Require<GameObject>("overlay").GetComponent<BindingMap>();
                var list = formation.Require<ScrollRect>("list").content;
                GameButton[] Roster() => list.Cast<Transform>().Where(item => item.gameObject.activeInHierarchy)
                    .Select(item => item.GetComponent<GameButton>()).Where(button => button).ToArray();
                yield return Wait(() => Roster().Length >= 3, "The new guest's starter roster was not loaded.");
                var starters = Roster().Take(3).ToArray();
                var confirm = formation.Require<GameButton>("confirm");
                Assert.That(confirm.interactable, Is.False, "A new guest begins with an empty saved team.");
                int seatIndex=0;
                foreach (var starter in starters)
                {
                    yield return Click(starter, "A starter roster card never became ready.");
                    yield return Click(formation.Require<GameButton>("rosterAction"), "A selected starter could not be assigned.");
                    yield return Click(formation.Require<GameButton>("change"+seatIndex++), "A starter position could not be selected.");
                }
                yield return Click(confirm, "The assembled team could not start the actual challenge.");
                yield return Wait(() => BattleOnlineLaunch.IsActive && SceneManager.GetActiveScene().path == BattleOnlineLaunch.ScenePath,
                    "The authoritative challenge did not enter BattleScene.", 90);
                var roots = SceneManager.GetActiveScene().GetRootGameObjects();
                var hud = roots.SelectMany(root => root.GetComponentsInChildren<BattleHudPreview>()).Single();
                yield return Wait(() => hud.SimulationSnapshot != null, "The online scene lacks an opening snapshot.");
                var snapshot = hud.SimulationSnapshot;
                StringAssert.StartsWith("tower-", snapshot.BattleId, "The opening snapshot must come from an authoritative tower attempt.");
                var allies = snapshot.Units.Where(unit => unit.Slot.Side == BattleSide.Ally).ToArray();
                var enemies = snapshot.Units.Where(unit => unit.Slot.Side == BattleSide.Enemy).ToArray();
                Assert.That(allies.Select(unit => unit.Slot.Position), Is.EquivalentTo(new[] { 1, 2, 3 }));
                Assert.That(allies.Select(unit => unit.DefinitionId).Distinct().Count(), Is.EqualTo(3));
                Assert.That(enemies, Is.Not.Empty);
                var units = roots.Single(root => root.name == NodeLabel.Format("Units")).transform;
                var allyRoot = units.Find(NodeLabel.Path("Allies"));
                var enemyRoot = units.Find(NodeLabel.Path("Enemies"));
                yield return Wait(() => Rendered(allyRoot, hud.SimulationSnapshot, BattleSide.Ally) &&
                    Rendered(enemyRoot, hud.SimulationSnapshot, BattleSide.Enemy), "Both sides must render real online actor meshes.", 45);
                yield return Wait(() => !formation || !formation.gameObject.activeSelf,
                    "The formation did not close after the completed online transition.");
                Debug.Log($"ASTRAL_EDITOR_TOWER_ONLINE_OK battle={snapshot.BattleId} allies={allies.Length} enemies={enemies.Length}");
                yield return Complete(BattleOnlineLaunch.ExitAsync(), "The authoritative scene did not exit cleanly.");
                Assert.That(BattleOnlineLaunch.IsActive, Is.False);
                Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(home));
                Assert.That(SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath).isLoaded, Is.False);
            }
            finally
            {
                Environment.SetEnvironmentVariable(skipEntry, oldSkip);
                Environment.SetEnvironmentVariable(guestName, oldGuest);
            }
        }

        [UnityTearDown]
        public IEnumerator ReleaseOwnedScenes()
        {
            if (!home.IsValid() || !home.isLoaded) yield break;
            if (BattleOnlineLaunch.IsActive)
                yield return Complete(BattleOnlineLaunch.ShutdownAsync(), "Could not clean up the staged online scene.");
            yield return SceneManager.UnloadSceneAsync(home);
            home = default;
        }

        private BindingMap Map(string name) => home.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BindingMap>())
            .FirstOrDefault(map => map.name == NodeLabel.Format(name) || map.name == NodeLabel.Format(name + "(Clone)"));

        private static bool Rendered(Transform side, BattleSnapshot snapshot, BattleSide team)
        {
            var live = snapshot.Units.Where(unit => unit.Slot.Side == team && unit.IsAlive).ToArray();
            return side && live.Length != 0 && live.All(unit => unit.Slot.Position <= side.childCount &&
                side.GetChild(unit.Slot.Position - 1).GetComponentsInChildren<MeshFilter>().Any(mesh => mesh.sharedMesh && mesh.sharedMesh.vertexCount != 0));
        }

        private static IEnumerator Wait(Func<bool> predicate, string failure, float seconds = 25)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(predicate(), Is.True, failure);
        }

        private static IEnumerator Click(GameButton button, string failure)
        {
            yield return Wait(() => button && button.isActiveAndEnabled && button.IsInteractable(), failure);
            button.onClick.Invoke();
        }

        private static IEnumerator Complete(Task task, string failure)
        {
            yield return Wait(() => task.IsCompleted, failure, 45);
            task.GetAwaiter().GetResult();
        }
    }
}
#endif
