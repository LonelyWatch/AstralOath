using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class EquipmentActionTests
    {
        private const string HeroPath = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        private const string RoundPath = "Assets/Game/Common/Res/Prefab/RoundActionButton.prefab";
        private const string InkPath = "Assets/Game/Common/Res/Materials/RoundCaption.mat";
        private static readonly string[] Actions = { "roster_manage_equipment", "roster_auto_equip", "roster_remove_all" };

        [TestCase("roster_manage_equipment", "icon_menu_equip")]
        [TestCase("roster_auto_equip", "icon_menu_equip_auto")]
        [TestCase("roster_remove_all", "icon_menu_unequip_auto")]
        public void EquipmentActionsNestTheSameRoundButtonAsHeroGrowth(string key, string iconKey)
        {
            var page = Load();
            var action = FindAction(page, key);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(RoundPath);
            Assert.That(source, Is.Not.Null);
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)),
                Is.EqualTo("2e94421ed673b6548935b924019b7b71"));
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(action.gameObject), Is.SameAs(source), key);
            var map = action.GetComponent<BindingMap>();
            Assert.That(map, Is.Not.Null, key);
            var button = map.Require<GameButton>("button");
            Assert.That(button.transform, Is.SameAs(action));
            Assert.That(action.GetComponents<GameButton>().Length, Is.EqualTo(1));
            Assert.That(SourceAssetKey.Of(((Image)button.targetGraphic).sprite), Is.EqualTo("_btn_blue_r"));
            Assert.That(SourceAssetKey.Of(map.Require<Image>("icon").sprite), Is.EqualTo(iconKey));
            Assert.That(map.Require<Image>("icon").enabled, Is.True, "Assigning an icon must also enable the formerly empty shared Image.");
            Assert.That(map.Require<GameText>("caption").text, Is.Not.Empty);
            Assert.That(button.onClick.GetPersistentEventCount(), Is.Zero, "Business listeners belong to the existing Binder.");
            if (key == "roster_manage_equipment")
                Assert.That(page.Require<GameButton>("gearManage"), Is.SameAs(button));
        }

        [TestCase("roster_manage_equipment")]
        [TestCase("roster_auto_equip")]
        [TestCase("roster_remove_all")]
        public void EquipmentCaptionsShareTheSourceDarkOutlineAndNoShadow(string key)
        {
            var caption = FindAction(Load(), key).GetComponentsInChildren<GameText>(true).Single();
            var ink = AssetDatabase.LoadAssetAtPath<Material>(InkPath);
            Assert.That(ink, Is.Not.Null);
            Assert.That(caption.fontSharedMaterial, Is.SameAs(ink), key);
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(ink)),
                Is.EqualTo("6b94f04f8c1821a4b814a808561b928b"));
            // unit_detail.csb equipment captions: white, 1px RGB 26 outline,
            // no shadow, same font/outline treatment as center_hero's four actions.
            var edge = (Color32)ink.GetColor("_OutlineColor");
            Assert.That(edge, Is.EqualTo(new Color32(26, 26, 26, 255)));
            Assert.That(ink.GetFloat("_OutlineWidth"), Is.GreaterThan(0));
            Assert.That(ink.IsKeywordEnabled("OUTLINE_ON"), Is.True);
            Assert.That(ink.IsKeywordEnabled("UNDERLAY_ON"), Is.False);
            Assert.That(caption.color, Is.EqualTo(Color.white));
            Assert.That(caption.fontStyle, Is.EqualTo(FontStyles.Normal));
            Assert.That(ink.mainTexture, Is.SameAs(caption.font.atlasTexture));
        }

        [Test]
        public void SharedActionsKeepTheirExistingEquipmentPlacementAndManageEntry()
        {
            var page = Load();
            float[] centers = { .4565f, .5275f, .5985f };
            for (int index = 0; index < Actions.Length; index++)
            {
                var action = (RectTransform)FindAction(page, Actions[index]);
                // The fixed center anchors preserve the original 1920 x 1080 authoring positions.
                Assert.That(action.anchorMin, Is.EqualTo(Vector2.one * .5f));
                Assert.That(action.anchorMax, Is.EqualTo(action.anchorMin));
                Assert.That(action.pivot, Is.EqualTo(new Vector2(.5f, .5f)));
                Assert.That(action.anchoredPosition.x + 960, Is.EqualTo(centers[index] * 1920).Within(.01f));
                Assert.That(action.anchoredPosition.y + 540, Is.EqualTo(89f * 1.5f).Within(.01f));
                Assert.That(action.sizeDelta, Is.EqualTo(new Vector2(142.5f, 145.5f)));
                var icon = action.GetComponentsInChildren<Image>(true).Single(image => image.transform != action);
                // Source icon center (47,51), 100x100 scaled .65, in the 95x97 plate.
                Assert.That(icon.rectTransform.anchorMin, Is.EqualTo(Vector2.one * .5f));
                Assert.That(icon.rectTransform.anchorMax, Is.EqualTo(icon.rectTransform.anchorMin));
                Assert.That(icon.rectTransform.pivot, Is.EqualTo(Vector2.one * .5f));
                Assert.That(icon.rectTransform.sizeDelta, Is.EqualTo(Vector2.one * 97.5f));
                Assert.That(icon.rectTransform.anchoredPosition, Is.EqualTo(new Vector2(-.75f,3.75f)));
            }
            Assert.That(page.Require<GameButton>("gearManage").transform, Is.SameAs(FindAction(page, Actions[0])));
        }

        [Test]
        public void BothHeroTabsKeepTheSourceFooterFadeInFrontOfThePortraitAndBehindActions()
        {
            var page = Load();
            var detail = page.Require<RectTransform>("rosterDetail");
            var footer = detail.Find(NodeLabel.Path("Hero footer fade"));
            Assert.That(footer, Is.Not.Null, "The footer fade must cover the portrait, rather than sit in rosterShading behind it.");
            var shade = footer.GetComponent<Image>();
            Assert.That(shade, Is.Not.Null);
            Assert.That(shade.sprite, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Game/Modules/Arena/Res/Textures/_grow_s.png")), "Use the raw original gradient, not an opacity-baked summary copy.");
            Assert.That(shade.sprite.rect.size, Is.EqualTo(new Vector2(20, 113)));
            Assert.That((Color32)shade.color, Is.EqualTo(new Color32(255, 255, 255, 204)));
            Assert.That(shade.raycastTarget, Is.False);
            var rect = shade.rectTransform;
            // hero_detail_base.csb /Layer/_grow_s_bottom: scale(90,-1.67),
            // pos(640,0), anchor(.5,1), alpha204; the project design scale is1.5.
            Assert.That(rect.anchorMin, Is.EqualTo(new Vector2(.5f, 0)));
            Assert.That(rect.anchorMax, Is.EqualTo(rect.anchorMin));
            Assert.That(rect.pivot, Is.EqualTo(new Vector2(.5f, .5f)));
            Assert.That(rect.sizeDelta.x, Is.EqualTo(2700f).Within(.01f));
            Assert.That(rect.sizeDelta.y, Is.EqualTo(283.065f).Within(.01f));
            Assert.That(rect.anchoredPosition.x, Is.EqualTo(0).Within(.01f));
            Assert.That(rect.anchoredPosition.y, Is.EqualTo(141.5325f).Within(.01f));
            Assert.That(rect.localScale, Is.EqualTo(new Vector3(1, -1, 1)));
            var portraitBranch = page.Require<RawImage>("detailPortrait").transform;
            while (portraitBranch.parent != detail) portraitBranch = portraitBranch.parent;
            Assert.That(footer.GetSiblingIndex(), Is.GreaterThan(portraitBranch.GetSiblingIndex()));
            Assert.That(footer.GetSiblingIndex(), Is.GreaterThan(page.Require<Image>("detailIllustration").transform.GetSiblingIndex()));
            foreach (string key in Actions)
                Assert.That(footer.GetSiblingIndex(), Is.LessThan(FindAction(page, key).GetSiblingIndex()));
            var overview = page.Require<GameObject>("growthOverview").transform;
            Assert.That(overview.parent, Is.SameAs(detail));
            Assert.That(footer.GetSiblingIndex(), Is.LessThan(overview.GetSiblingIndex()), "Both tabs use this footer, while their buttons remain bright.");
        }

        private static BindingMap Load()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HeroPath);
            Assert.That(prefab, Is.Not.Null);
            return prefab.GetComponent<BindingMap>();
        }

        private static Transform FindAction(BindingMap page, string key)
        {
            var action = page.Require<RectTransform>("rosterDetail").Find(NodeLabel.Path(key));
            Assert.That(action, Is.Not.Null, key);
            return action;
        }
    }
}
