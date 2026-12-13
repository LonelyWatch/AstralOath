using System;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Dungeons;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonPrefabTests
    {
        const string Path = "Assets/Game/Modules/Dungeons/Res/Prefab/";
        [TestCase("DungeonMenu")][TestCase("DungeonReady")][TestCase("DungeonReward")]
        public void EachRealPageHasCompleteBindingsAndNoBusinessComponent(string name)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path + name + ".prefab");
            Assert.That(prefab, Is.Not.Null, "The actual authored prefab is required.");
            Assert.That(prefab.activeSelf, Is.False);
            if (name == "DungeonMenu") UIViewRegistry.ValidatePrefab<DungeonMenu>(prefab);
            if (name == "DungeonReady") UIViewRegistry.ValidatePrefab<DungeonReady>(prefab);
            if (name == "DungeonReward") UIViewRegistry.ValidatePrefab<DungeonReward>(prefab);
            Assert.That(prefab.GetComponentsInChildren<MonoBehaviour>(true).Where(c => c &&
                c.GetType().Assembly == typeof(DungeonMenu).Assembly), Is.Empty);
        }
        [Test]
        public void OnlyReadyBackdropUsesTheReferenceBlackLevelAndTeamRail()
        {
            var ready = AssetDatabase.LoadAssetAtPath<GameObject>(Path + "DungeonReady.prefab");
            var backdrop = ready.transform.Find("Backdrop").GetComponent<Image>();
            Assert.That(AssetDatabase.GetAssetPath(backdrop.sprite), Does.EndWith("/Formation/BaseReady.png"));
            Assert.That(backdrop.material.IsKeywordEnabled("REFERENCE_BLACK_LEVEL"), Is.True);
            Assert.That(ready.GetComponentsInChildren<Image>(true)
                .Where(i => i.material == backdrop.material), Is.EquivalentTo(new[] { backdrop }));
            var rail = ready.GetComponentsInChildren<Image>(true).Single(i => i.name == "SquadListBackdrop");
            Assert.That(rail.enabled && !rail.raycastTarget, Is.True);
            Assert.That(AssetDatabase.GetAssetPath(rail.sprite), Does.EndWith("/Formation/Controls/TeamShade.png"));
            Assert.That(((Color32)rail.color).a, Is.EqualTo(76));
            foreach (var name in new[] { "DungeonMenu", "DungeonReward" })
                Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(Path + name + ".prefab")
                    .GetComponentsInChildren<Image>(true).Any(i => i.material == backdrop.material), Is.False);
        }
        [Test]
        public void ReadyAndArenaNestTheSameCommonFormationSource()
        {
            const string sharedPath="Assets/Game/Common/Res/Prefab/TeamFormation.prefab";
            var ready=AssetDatabase.LoadAssetAtPath<GameObject>(Path+"DungeonReady.prefab").GetComponent<BindingMap>();
            var arena=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab").GetComponent<BindingMap>();
            var overlay=arena.Require<GameObject>("overlay").GetComponent<BindingMap>();
            foreach(var parent in new[]{ready,overlay})
            {
                var formation=parent.Require<BindingMap>("formation");
                var source=PrefabUtility.GetCorrespondingObjectFromOriginalSource(formation.gameObject);
                Assert.That(AssetDatabase.GetAssetPath(source),Is.EqualTo(sharedPath));
                new TeamFormation(formation).Validate();
            }
            Assert.That(AssetDatabase.GetDependencies(sharedPath,true).Where(path=>path.StartsWith("Assets/Game/Modules/",StringComparison.Ordinal)),Is.Empty,
                "A common prefab must not retain business asset dependencies.");
            foreach(string guid in new[]{"a99b11b4f67acc646add51836857db3b","5dd9086a88a2bdc4e84b9300976c7703",
                "15f320ebca263b143bdebd45eac7f78a","3ec23ddcbd44f4f44baec1359e95dbde"})
                Assert.That(AssetDatabase.GetDependencies(Path+"DungeonReady.prefab",true),Does.Contain(AssetDatabase.GUIDToAssetPath(guid)),guid);
        }
        [Test]
        public void TemplatesAreInactiveAndTheRewardTerminalHasThreeReusableActions()
        {
            var menu = AssetDatabase.LoadAssetAtPath<GameObject>(Path + "DungeonMenu.prefab");
            var ready = AssetDatabase.LoadAssetAtPath<GameObject>(Path + "DungeonReady.prefab");
            var reward = AssetDatabase.LoadAssetAtPath<GameObject>(Path + "DungeonReward.prefab");
            Assert.That(menu && ready && reward, Is.True);
            foreach (var pair in new[] { (menu, "categoryTemplate"), (menu, "stageTemplate"), (ready, "enemyTemplate"), (ready, "rewardTemplate"), (reward, "rewardTemplate") })
                Assert.That(pair.Item1.GetComponent<BindingMap>().Require<BindingMap>(pair.Item2).gameObject.activeSelf, Is.False);
            var formation=ready.GetComponent<BindingMap>().Require<BindingMap>("formation");
            Assert.That(formation.Require<GameObject>("squadRow").activeSelf,Is.False);
            Assert.That(formation.Require<GameObject>("row").activeSelf,Is.False);
            var terminal = reward.GetComponent<BindingMap>().Require<BindingMap>("terminal");
            Assert.That(terminal.gameObject.activeSelf, Is.False);
            foreach (string key in new[] { "leave", "repeat", "next" }) terminal.Require<GameButton>(key);
        }
        [Test]
        public void ReadyReusesTheOriginalFormationNumericBadgesAndPowerFont()
        {
            var ready=AssetDatabase.LoadAssetAtPath<GameObject>(Path+"DungeonReady.prefab");
            var formation=ready.GetComponent<BindingMap>().Require<BindingMap>("formation");
            var canonical=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/HeroLevelBadge.prefab").GetComponent<BindingMap>();
            for(int i=0;i<4;i++)
            {
                var badge=formation.Require<BindingMap>("allyLevel"+i);
                Assert.That(AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(badge.gameObject)),
                    Is.EqualTo("Assets/Game/Common/Res/Prefab/HeroLevelBadge.prefab"));
                Assert.That(badge.Require<GameText>("value").font,Is.SameAs(canonical.Require<GameText>("value").font));
            }
            Assert.That(AssetDatabase.GetAssetPath(formation.Require<GameText>("teamSize").font),
                Is.EqualTo("Assets/Game/Common/Res/Fonts/DinmedNumbers.asset"));
        }
        [Test]
        public void DetachedBackgroundHasFiniteSourceAspectAndRectangles()
        {
            foreach (string name in new[] { "DungeonMenu", "DungeonReady", "DungeonReward" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path + name + ".prefab");
                var fitter = prefab.GetComponentInChildren<AspectRatioFitter>(true);
                Assert.That(fitter, Is.Not.Null);
                var source=fitter.GetComponent<Image>().sprite;
                Assert.That(source,Is.Not.Null);
                Assert.That(fitter.aspectRatio, Is.EqualTo(source.rect.width/source.rect.height).Within(.00001f));
                foreach (var rect in prefab.GetComponentsInChildren<RectTransform>(true))
                    foreach (float number in new[] { rect.sizeDelta.x, rect.sizeDelta.y, rect.anchoredPosition.x, rect.anchoredPosition.y })
                        Assert.That(float.IsNaN(number) || float.IsInfinity(number), Is.False, name + "/" + rect.name);
            }
        }
        [Test]
        public void HeaderProfileRemainsDiscoverableByTheExistingWalletBinder()
        {
            foreach (string page in new[] { "DungeonMenu", "DungeonReady" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path + page + ".prefab");
                var header = prefab.GetComponent<BindingMap>().Require<BindingMap>("header");
                Assert.That(AstralOath.Client.Home.AccountHeader.TryGetPage(header, out var profile), Is.True);
                Assert.That(profile, Is.EqualTo(AstralOath.Client.Home.AccountHeaderPage.Hero));
            }
        }
        [Test]
        public void RewardCellsReuseTheExistingEquipmentLevelAndSetBindings()
        {
            foreach (string page in new[] { "DungeonReady", "DungeonReward" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path + page + ".prefab");
                var row = prefab.GetComponent<BindingMap>().Require<BindingMap>("rewardTemplate");
                row.Require<GameText>("level"); row.Require<Image>("setIcon");
            }
        }
        [Test]
        public void MaterialFramesFollowTheActualSourceGrades()
        {
            var art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
            foreach (var pair in new[] { ("ma_m8011", 1), ("ma_m8021", 2), ("ma_m8031", 3), ("ma_elemental_1", 2),
                ("ma_elemental_2", 3), ("ma_elemental_3", 4), ("ma_est2e", 2), ("ma_est4e", 4), ("ma_est6e", 5),
                ("ma_est2j", 2), ("ma_est4j", 4), ("ma_est6j", 5) })
            {
                Assert.That(art.materialIcons.Single(e => e.id == pair.Item1).grade, Is.EqualTo(pair.Item2), pair.Item1);
                Assert.That(art.FrameForItem(pair.Item1), Is.SameAs(art.Frame("quality" + pair.Item2)), pair.Item1);
            }
            Assert.That(art.FrameForItem("gold"), Is.Null);
            Assert.That(art.FrameForItem("unknown"), Is.Null);
            Assert.That(art.Material("ma_est8e"), Is.Null);
            Assert.That(art.Material("ma_est8j"), Is.Null);
        }
        [Test]
        public void RosterToolsExposeTheExistingNestedSearchAndFilterControls()
        {
            var ready=AssetDatabase.LoadAssetAtPath<GameObject>(Path+"DungeonReady.prefab");
            var shared=ready.GetComponent<BindingMap>().Require<BindingMap>("formation");
            shared.Require<GameButton>("search");shared.Require<GameButton>("sort");shared.Require<GameText>("order");
            Assert.That(AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(shared.Require<BindingMap>("searchPanel").gameObject)),
                Is.EqualTo("Assets/Game/Common/Res/Prefab/HeroSearchPanel.prefab"));
            Assert.That(AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(shared.Require<BindingMap>("filters").gameObject)),
                Is.EqualTo("Assets/Game/Common/Res/Prefab/HeroRosterFilter.prefab"));
        }
        [Test]
        public void AuthoredCategoryStageAndSharedPositionsReceivePointerRaycasts()
        {
            var menu=AssetDatabase.LoadAssetAtPath<GameObject>(Path+"DungeonMenu.prefab").GetComponent<BindingMap>();
            foreach(string key in new[]{"categoryTemplate","stageTemplate"})
                Assert.That(menu.Require<BindingMap>(key).Require<GameButton>("button").targetGraphic.raycastTarget,Is.True,key);
            var shared=AssetDatabase.LoadAssetAtPath<GameObject>(Path+"DungeonReady.prefab").GetComponent<BindingMap>().Require<BindingMap>("formation");
            for(int i=0;i<4;i++)Assert.That(shared.Require<GameButton>("position"+i).targetGraphic.raycastTarget,Is.True,"position"+i);
        }
        [Test]
        public void AuthoredRectanglesHaveSemanticAnchors()
        {
            foreach (string name in new[] { "DungeonMenu", "DungeonReady", "DungeonReward" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path + name + ".prefab");
                Assert.That(prefab, Is.Not.Null);
                foreach (var rect in prefab.GetComponentsInChildren<RectTransform>(true))
                {
                    // Existing nested controls retain their own independently verified layouts.
                    if (PrefabUtility.IsPartOfPrefabInstance(rect.gameObject)) continue;
                    foreach (float value in new[] { rect.anchorMin.x, rect.anchorMin.y, rect.anchorMax.x, rect.anchorMax.y })
                        Assert.That(value, Is.EqualTo(0).Or.EqualTo(.5f).Or.EqualTo(1), name + "/" + rect.name);
                }
            }
        }
    }
}
