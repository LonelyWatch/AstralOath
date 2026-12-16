using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class RosterFilterUiTests
    {
        const string FilterPath = "Assets/Game/Common/Res/Prefab/HeroRosterFilter.prefab";

        [TestCase("Home", "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab")]
        [TestCase("Draft", "Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab")]
        [TestCase("Tower", "Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab")]
        public void RosterEntrancesNestTheSameSourceGuid(string pageKind, string path)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(FilterPath);
            Assert.That(source, Is.Not.Null);
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)), Is.EqualTo("35a816b11720e7641839f3379fefda41"));
            var page = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<BindingMap>();
            if (pageKind == "Home")
            {
                var actual = page.Require<BindingMap>("rosterTools").Require<GameObject>("filters");
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(actual), Is.SameAs(source), "The main hero filter must share the prefab, not only the potion picker.");
            }
            else if (pageKind == "Tower")
            {
                const string formationPath = "Assets/Game/Common/Res/Prefab/TeamFormation.prefab";
                Assert.That(AssetDatabase.AssetPathToGUID(formationPath), Is.EqualTo("5f5122f56bb138049bac1595594d25c4"));
                var template = AssetDatabase.LoadAssetAtPath<GameObject>(formationPath).GetComponent<BindingMap>();
                var overlay = page.Require<GameObject>("overlay").GetComponent<BindingMap>();
                var formation = overlay.Require<BindingMap>("formation");
                var filters = formation.Require<BindingMap>("filters");
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(formation), Is.SameAs(template));
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(filters), Is.SameAs(template.Require<BindingMap>("filters")));
                Assert.That(overlay.Require<BindingMap>("filters"), Is.SameAs(filters));
            }
            else Assert.That(page.GetComponentsInChildren<BindingMap>(true).Any(map =>
                PrefabUtility.GetCorrespondingObjectFromSource(map.gameObject) == source), Is.True, pageKind);
        }

        [Test]
        public void SourceFilterKeepsVideoSortSlotsAndExplicitUnavailableChoices()
        {
            var map = AssetDatabase.LoadAssetAtPath<GameObject>(FilterPath).GetComponent<BindingMap>();
            foreach (string key in new[] { "stars", "level", "name", "bond", "imprint", "acquired" })
            {
                Assert.That(map.Require<GameButton>("sort_" + key).gameObject.activeSelf, Is.True, key);
                Assert.That(map.Require<GameText>("sort_" + key + "_label").text, Is.Not.Empty, key);
            }
            foreach (string key in new[] { "bond", "imprint" })
                Assert.That(map.Require<GameButton>("sort_" + key).interactable, Is.False, key);
            foreach (string key in new[] { "onlyLocked", "hideBond15", "sameGroup" })
            {
                var control = map.Require<GameButton>(key);
                Assert.That(control.gameObject.activeSelf, Is.True, key);
                Assert.That(control.interactable, Is.False, "Missing account data must not create a fake filter: " + key);
            }
            var choices = map.Require<BindingMap>("rarity").Require<RectTransform>("options");
            CollectionAssert.AreEqual(new[] { "all", "6", "5", "4", "3", "2" },
                choices.Cast<Transform>().Select(child => NodeLabel.Original(child.name)).ToArray());
        }

        [Test]
        public void AbilitySortsLiveInASeparateClosedPopup()
        {
            var map = AssetDatabase.LoadAssetAtPath<GameObject>(FilterPath).GetComponent<BindingMap>();
            Assert.That(map.Require<GameButton>("showAbility"), Is.Not.Null);
            var popup = map.Require<GameObject>("abilityList");
            Assert.That(popup.activeSelf, Is.False);
            foreach (string key in new[] { "power", "attack", "defense", "health", "speed", "critChance", "critDamage", "effectiveness", "resistance" })
                Assert.That(map.Require<GameButton>("sort_" + key).transform.IsChildOf(popup.transform), Is.True, key);
            Assert.That(map.Require<GameButton>("chooseSet"), Is.Not.Null);
            Assert.That(map.Require<GameButton>("resetSet"), Is.Not.Null);
        }

        [Test]
        public void SourceSetsShowAllTwentyOriginalIconsAndDisableUnsupportedRules()
        {
            var map=AssetDatabase.LoadAssetAtPath<GameObject>(FilterPath).GetComponent<BindingMap>();
            string[] keys={"attack","defense","health","speed","critical","destruction","hit","resistance","lifesteal","counter",
                "unity","immunity","rage","penetration","revenge","injury","protection","torrent","riposte","revenant"};
            foreach(string key in keys)
            {
                var button=map.Require<GameButton>("set."+key);
                Assert.That(button.interactable,Is.EqualTo(key=="speed" || key=="critical"),key);
                var icon=button.GetComponentsInChildren<UnityEngine.UI.Image>(true)
                    .Single(image=>image.sprite && SourceAssetKey.Of(image.sprite).StartsWith("icon_set_",System.StringComparison.Ordinal));
                Assert.That(icon.enabled,Is.True,key);
                Assert.That(button.GetComponentInChildren<GameText>(true).text,Is.Not.Empty,key);
            }
        }
    }
}
