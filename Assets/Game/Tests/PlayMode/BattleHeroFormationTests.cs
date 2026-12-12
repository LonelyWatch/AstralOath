#if UNITY_EDITOR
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
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class BattleHeroFormationTests
    {
        private const BindingFlags InstancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;
        private Scene scene;

        [UnityTest]
        public IEnumerator DefaultBattlePlaysEightDistinctHeroesAndAnEnemyHeroActsAutomatically()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene(useDefaultRoster: true);
            yield return null;
            yield return null;
            var roots = scene.GetRootGameObjects();
            var host = roots.SelectMany(root => root.GetComponentsInChildren<BattleHudPreview>()).Single();
            var hud = (BindingMap)typeof(BattleHudPreview).GetField("hud",InstancePrivate).GetValue(host);
            var snapshot = host.SimulationSnapshot;
            Assert.That(snapshot, Is.Not.Null);

            var allies = new[] { "c1001", "c1062", "c1005", "c1002" };
            var enemies = new[] { "c1003", "c1004", "c1006", "c1007" };
            var units = roots.Single(root => root.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
            CheckTeam(BattleSide.Ally, allies, "Allies");
            CheckTeam(BattleSide.Enemy, enemies, "Enemies");
            Assert.That(snapshot.Units.Select(unit => unit.DefinitionId).Distinct().Count(), Is.EqualTo(8));

            var simulation = typeof(BattleHudPreview).GetField("simulation", InstancePrivate).GetValue(host);
            var skillField = simulation.GetType().GetField("presentedSkillId", InstancePrivate);
            string skill = null;
            float deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline)
            {
                skill = (string)skillField.GetValue(simulation);
                if (skill != null && enemies.Any(id => skill.StartsWith(id + ".", System.StringComparison.Ordinal)) &&
                    global::AstralOath.Client.Common.SourceAssetKey.Of(hud.Require<Image>("activePortrait").sprite) == skill.Substring(0, 5) + "_su") break;
                yield return null;
            }
            Assert.That(skill, Is.Not.Null, "An enemy must submit an actual hero skill without player input.");
            Assert.That(enemies.Any(id => skill.StartsWith(id + ".", System.StringComparison.Ordinal)), Is.True);
            Assert.That(skill, Does.EndWith(".s3"), "The opening enemy should choose an available ultimate.");
            Assert.That(hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skills")).gameObject.activeSelf, Is.False);
            Assert.That(host.SimulationSnapshot.LastCommandSequence, Is.GreaterThan(0));

            if (skill.StartsWith("c1004.", System.StringComparison.Ordinal))
            {
                var portrait = hud.Require<Image>("activePortrait");
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(portrait.sprite), Is.EqualTo("c1004_su"));
                Assert.That(portrait.rectTransform.rect.size, Is.EqualTo(new Vector2(363, 309)));
                var silkSlot = units.Find(global::AstralOath.Client.Core.NodeLabel.Path("Enemies")).GetChild(1);
                var silkResource = hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Enemies/" + silkSlot.name + "/HP/Personal Resource")).GetComponent<Image>();
                Assert.That(ResourceOf("enemy-2"), Is.EqualTo(1));
                Assert.That(silkResource.fillAmount, Is.EqualTo(1f / 5f).Within(.0001f));
            }

            var swap = units.Find(global::AstralOath.Client.Core.NodeLabel.Path("Allies")).GetChild(3).GetComponentInChildren<BattlePreviewActor>(true);
            typeof(BattlePreviewActor).GetField("heroId", InstancePrivate).SetValue(swap, "c1008");
            host.RestartBattle();
            Assert.That(host.SimulationSnapshot.GetUnit("ally-4").DefinitionId, Is.EqualTo("c1008"));
            Assert.That(swap.name, Does.EndWith(global::AstralOath.Client.Core.NodeLabel.Format("[c1008]")));
            Assert.That(swap.GetComponentInChildren<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));

            typeof(BattlePreviewActor).GetField("heroId", InstancePrivate).SetValue(swap, "c1009");
            host.RestartBattle();
            var swappedMarker = hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Allies/" + swap.transform.parent.name));
            var raviResource = swappedMarker.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP/Personal Resource")).GetComponent<Image>();
            Assert.That(ResourceOf("ally-4"), Is.Zero);
            Assert.That(raviResource.fillAmount, Is.Zero);

            typeof(BattlePreviewActor).GetField("heroId", InstancePrivate).SetValue(swap, "c1008");
            host.RestartBattle();
            swappedMarker = hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/Allies/" + swap.transform.parent.name));
            Assert.That(swappedMarker.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP/Personal Resource")), Is.Null);
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(swappedMarker.Find(global::AstralOath.Client.Core.NodeLabel.Path("Frame")).GetComponent<Image>().sprite), Is.EqualTo("game_hud_bar_bg_n"));

            int ResourceOf(string id)
            {
                var current=typeof(BattleHudPreview).GetField("simulation",InstancePrivate).GetValue(host);
                var currentViews=(IDictionary)current.GetType().GetField("views",InstancePrivate).GetValue(current);
                var currentView=currentViews[id];
                return (int)currentView.GetType().GetProperty("PresentedResource",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(currentView);
            }

            void CheckTeam(BattleSide side, string[] ids, string group)
            {
                var ordered = snapshot.Units.Where(unit => unit.Slot.Side == side).OrderBy(unit => unit.Slot.Position).ToArray();
                CollectionAssert.AreEqual(ids, ordered.Select(unit => unit.DefinitionId));
                for (int slot = 0; slot < ids.Length; slot++)
                {
                    var slotObject = units.Find(global::AstralOath.Client.Core.NodeLabel.Path(group)).GetChild(slot);
                    var actor = slotObject.GetComponentInChildren<BattlePreviewActor>(true);
                    Assert.That(actor.name, Does.EndWith(global::AstralOath.Client.Core.NodeLabel.Format("[" + ids[slot] + "]")));
                    Assert.That(actor.GetComponentInChildren<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
                    Assert.That(typeof(BattlePreviewActor).GetField("heroId", InstancePrivate).GetValue(actor), Is.EqualTo(ids[slot]));
                    Assert.That((float)typeof(BattlePreviewActor).GetProperty("FacingDirection", InstancePrivate).GetValue(actor),
                        Is.EqualTo(side == BattleSide.Enemy ? -1f : 1f));
                    var marker = hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status/" + group + "/" + slotObject.name));
                    Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("Element")).GetComponent<Image>().sprite),
                        Is.EqualTo("game_hud_bar_" + ordered[slot].Element.ToString().ToLowerInvariant()));
                    var resource = marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP/Personal Resource"))?.GetComponent<Image>();
                    bool hasResource = ordered[slot].Resource != null && ordered[slot].Resource.Maximum > 0;
                    Assert.That(resource != null, Is.EqualTo(hasResource), ids[slot]);
                    if (hasResource)
                        Assert.That(resource.fillAmount, Is.EqualTo(ordered[slot].Resource.Amount / (float)ordered[slot].Resource.Maximum).Within(.0001f));
                    Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("Frame")).GetComponent<Image>().sprite), Is.EqualTo(hasResource ? "game_hud_bar_bg" : "game_hud_bar_bg_n"));
                }
            }
        }

        [UnityTearDown]
        public IEnumerator Unload()
        {
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}
#endif
