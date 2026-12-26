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
        const string FormationPath = "Assets/Game/Common/Res/Prefab/TeamFormation.prefab";

        // actual 为页面上的控件，source 为公共编队内同一控件，guid 为独立通用预制标识。
        // 返回 void，检查展开后每个绑定仍指向公共编队中的同一对象，并与独立预制的键和组件类型一致。
        static void AssertFormationControl(BindingMap actual, BindingMap source, string guid)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            Assert.That(prefab, Is.Not.Null, guid);
            var original = prefab.GetComponent<BindingMap>();
            original.Validate();
            source.Validate();
            actual.Validate();
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(actual), Is.SameAs(source), prefab.name);
            using var contract = new SerializedObject(original);
            using var bindings = new SerializedObject(actual);
            var entries = contract.FindProperty("entries");
            Assert.That(bindings.FindProperty("entries").arraySize, Is.EqualTo(entries.arraySize), prefab.name);
            for (int i = 0; i < entries.arraySize; i++)
            {
                string key = entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue;
                var target = actual.Require<UnityEngine.Object>(key);
                Assert.That(target.GetType(), Is.EqualTo(original.Require<UnityEngine.Object>(key).GetType()), key);
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(target),
                    Is.SameAs(source.Require<UnityEngine.Object>(key)), key);
            }
        }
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
        // 无参数。返回 void，核对副本与竞技场共用编队、名册卡和带消费栏的开战按钮。
        [Test]
        public void ReadyAndArenaNestTheSameCommonFormationSource()
        {
            var template=AssetDatabase.LoadAssetAtPath<GameObject>(FormationPath).GetComponent<BindingMap>();
            var ready=AssetDatabase.LoadAssetAtPath<GameObject>(Path+"DungeonReady.prefab").GetComponent<BindingMap>();
            var arena=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab").GetComponent<BindingMap>();
            var overlay=arena.Require<GameObject>("overlay").GetComponent<BindingMap>();
            foreach(var parent in new[]{ready,overlay})
            {
                var formation=parent.Require<BindingMap>("formation");
                var source=PrefabUtility.GetCorrespondingObjectFromOriginalSource(formation.gameObject);
                Assert.That(source,Is.SameAs(template.gameObject));
                new TeamFormation(formation).Validate();
                AssertFormationControl(formation.Require<GameObject>("row").GetComponent<BindingMap>(),
                    template.Require<GameObject>("row").GetComponent<BindingMap>(), "15f320ebca263b143bdebd45eac7f78a");
                var start=formation.Require<GameButton>("confirm").GetComponent<BindingMap>();
                AssertFormationControl(start,template.Require<GameButton>("confirm").GetComponent<BindingMap>(),
                    "3ec23ddcbd44f4f44baec1359e95dbde");
                Assert.That(start.Require<GameButton>("button"), Is.SameAs(formation.Require<GameButton>("confirm")));
                Assert.That(start.Require<GameText>("label"), Is.SameAs(formation.Require<GameText>("startLabel")));
                Assert.That(start.Require<GameText>("cost"), Is.SameAs(formation.Require<GameText>("flagCost")));
            }
            Assert.That(AssetDatabase.GetDependencies(FormationPath,true).Where(path=>path.StartsWith("Assets/Game/Modules/",StringComparison.Ordinal)),Is.Empty,
                "A common prefab must not retain business asset dependencies.");
            foreach(string guid in new[]{"a99b11b4f67acc646add51836857db3b","5dd9086a88a2bdc4e84b9300976c7703",
                "5f5122f56bb138049bac1595594d25c4"})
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
        // 无参数，返回 void。核对背包比例、备战与结算通用奖励格的内容边距、数量样式和装备专属标记。
        [Test]
        public void ReadyRewardsUseSharedItemsAndSourceBagProportions()
        {
            var ready = AssetDatabase.LoadAssetAtPath<GameObject>(Path + "DungeonReady.prefab").GetComponent<BindingMap>();
            var title = ready.Require<GameText>("rewardTitle").rectTransform;
            var bag = title.parent.Find("RewardIcon").GetComponent<Image>();
            Assert.That(bag.rectTransform.sizeDelta.x, Is.EqualTo(36 * .75f * 1.5f).Within(.01f));
            Assert.That(bag.rectTransform.sizeDelta.y, Is.EqualTo(33 * .65f * 1.5f).Within(.01f));
            Assert.That(title.anchoredPosition.x - title.rect.width / 2 - bag.rectTransform.anchoredPosition.x,
                Is.EqualTo(25.5f).Within(.01f));
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/RewardItem.prefab")
                .GetComponent<BindingMap>().Require<GameText>("quantity");
            var settlement = AssetDatabase.LoadAssetAtPath<GameObject>(Path + "DungeonReward.prefab").GetComponent<BindingMap>();
            foreach (var row in new[] { ready.Require<BindingMap>("rewardTemplate"),
                ready.Require<BindingMap>("bossPanel").Require<BindingMap>("rewardTemplate"),
                settlement.Require<BindingMap>("itemTemplate") })
            {
                var tile = row.Require<BindingMap>("item");
                var frame = tile.Require<Image>("frame").rectTransform;
                var icon = tile.Require<Image>("icon").rectTransform;
                Assert.That(icon.parent, Is.SameAs(frame));
                Assert.That(icon.anchoredPosition, Is.EqualTo(Vector2.zero));
                Assert.That(icon.rect.width, Is.EqualTo(frame.rect.width * 80f / 96f).Within(.01f));
                Assert.That(icon.rect.height, Is.EqualTo(frame.rect.height * 80f / 96f).Within(.01f));
                var count = tile.Require<GameText>("quantity");
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(count), Is.SameAs(source));
                Assert.That(count.font, Is.SameAs(source.font));
                Assert.That(count.fontSharedMaterial, Is.SameAs(source.fontSharedMaterial));
                Assert.That(count.fontSizeMax, Is.EqualTo(source.fontSize));
                Assert.That(count.enableAutoSizing, Is.True);
                Assert.That(count.enableWordWrapping, Is.False);
                Assert.That(tile.Require<GameText>("caption").gameObject.activeSelf, Is.False);
                Assert.That(row.Require<GameButton>("button").targetGraphic.raycastTarget, Is.True);
                Assert.That(row.GetComponentInChildren<EquipmentCardLayout>(true), Is.Null);
            }
            var result = settlement.Require<BindingMap>("rewardTemplate");
            result.Require<GameText>("level");
            result.Require<Image>("setIcon");
        }
        // 无参数。核对通用材料在副本和邮件使用同一份 84 像素图标，无返回值。
        [Test]
        public void ReforgeIconIsSharedAndNativeSize()
        {
            var art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
            var rewards = AssetDatabase.LoadAssetAtPath<AstralOath.Client.Home.RookieRewardArt>("Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset");
            var icon = art.Material("reforge_crystal");
            Assert.That(icon, Is.Not.Null);
            Assert.That(icon.rect.size, Is.EqualTo(new Vector2(84, 84)));
            Assert.That(art.FrameForItem("reforge_crystal"), Is.SameAs(art.Frame("quality5")));
            Assert.That(rewards.Icon("reforge_crystal"), Is.SameAs(icon));
            Assert.That(RewardItemText.Description("reforge_crystal"), Does.Contain("90"));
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
        // 无参数。返回 void，核对公共编队搜索、筛选和实际输入框的来源与绑定。
        [Test]
        public void RosterToolsExposeTheExistingNestedSearchAndFilterControls()
        {
            var ready=AssetDatabase.LoadAssetAtPath<GameObject>(Path+"DungeonReady.prefab");
            var shared=ready.GetComponent<BindingMap>().Require<BindingMap>("formation");
            var template=AssetDatabase.LoadAssetAtPath<GameObject>(FormationPath).GetComponent<BindingMap>();
            shared.Require<GameButton>("search");shared.Require<GameButton>("sort");shared.Require<GameText>("order");
            var search=shared.Require<BindingMap>("searchPanel");
            AssertFormationControl(search, template.Require<BindingMap>("searchPanel"), "8c55ed311f216ca4e9a93b2285e571fa");
            AssertFormationControl(shared.Require<BindingMap>("filters"), template.Require<BindingMap>("filters"),
                "35a816b11720e7641839f3379fefda41");
            Assert.That(shared.Require<TMPro.TMP_InputField>("query"),Is.SameAs(search.Require<TMPro.TMP_InputField>("input")));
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
