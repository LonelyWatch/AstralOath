#if UNITY_EDITOR
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SharedItemAlignmentTests
    {
        private static GameObject Clone(string name) => Object.Instantiate(
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/" + name + ".prefab"));

        [Test]
        public void HeroOverviewUsesTheSameActionAndSkillPrefabsInEverySlot()
        {
            var home=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var root=home.GetComponent<BindingMap>();
            foreach(string key in new[]{"skill","level","imprint","awakening"})
            {
                var button = root.Require<GameButton>("growthOpen"+key);
                var source = PrefabUtility.GetCorrespondingObjectFromSource(button.gameObject);
                Assert.That(AssetDatabase.GetAssetPath(source), Does.EndWith("/RoundActionButton.prefab"));
                Assert.That(button.GetComponent<BindingMap>().Require<Image>("icon").enabled, Is.True);
            }
            for(int i=0;i<3;i++)
            {
                var button = root.Require<GameButton>("heroGrowthSkill"+i);
                var source = PrefabUtility.GetCorrespondingObjectFromSource(button.gameObject);
                Assert.That(AssetDatabase.GetAssetPath(source), Does.EndWith("/HeroSkillButton.prefab"));
                Assert.That(root.Require<Image>("heroGrowthSkillSoul"+i), Is.Not.Null);
            }
            Assert.That(root.Require<BindingMap>("overviewLevel").Require<Image>("slash").sprite.name,Is.EqualTo("hero_lv_s"));
        }

        [TestCase(1f)]
        [TestCase(1.115625f)]
        public void VisibleStarsStayCenteredWhenRebindingAnyGrade(float scale)
        {
            var root = Clone("HeroAvatar");
            try
            {
                var map = root.GetComponent<BindingMap>();
                var avatar = (RectTransform)root.transform;
                foreach (int grade in new[] { 3, 6, 4, 1, 5, 2, 0 })
                {
                    HeroAvatarBinder.ShowStars(map, grade, 2, scale);
                    float left = float.PositiveInfinity, right = float.NegativeInfinity;
                    for (int i = 0; i < 6; i++)
                    {
                        var star = map.Require<Image>("star" + i);
                        Assert.That(star.enabled, Is.EqualTo(i < grade));
                        if (i >= grade) continue;
                        Assert.That(star.sprite.name, Is.EqualTo(i < 2 ? "cm_icon_star_j" : "cm_icon_star"));
                        var rect = star.rectTransform;
                        left = Mathf.Min(left, avatar.InverseTransformPoint(rect.TransformPoint(rect.rect.min)).x);
                        right = Mathf.Max(right, avatar.InverseTransformPoint(rect.TransformPoint(rect.rect.max)).x);
                    }
                    if (grade > 0) Assert.That((left + right) / 2, Is.EqualTo(avatar.rect.center.x).Within(.01f));
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void OnlyCardsAboveFocusAreShadedAndAnExpandedOrReusedCardClearsItsShade()
        {
            var card = Clone("HeroRosterCard");
            try
            {
                var rect = (RectTransform)card.transform;
                var shade = card.GetComponent<BindingMap>().Require<Image>("focusShade");
                foreach (float depth in new[] { 1f, 2f, 0f, -1f })
                {
                    FocusedRosterPresentation.SetDepth(rect, depth);
                    Assert.That(shade.enabled, Is.EqualTo(depth > 0f));
                    Assert.That(shade.color.a, Is.EqualTo(depth == 2 ? .78f : depth == 1 ? .10f : 0f).Within(.01f));
                    Assert.That(shade.raycastTarget, Is.False);
                }
            }
            finally { Object.DestroyImmediate(card); }
        }

        [Test]
        public void QuantitiesCenterWithoutAnEmptyStatIconAndEquipmentRestoresItsIcon()
        {
            var inventory = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var bag = inventory.GetComponent<BindingMap>().Require<BindingMap>("bagGrowth");
            var canvas = new GameObject("Quantity geometry", typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var root = Object.Instantiate(bag.Require<BindingMap>("item").gameObject,canvas.transform,false);
            try
            {
                root.SetActive(true);
                var itemRect = (RectTransform)root.transform;
                itemRect.anchorMin=itemRect.anchorMax=Vector2.one*.5f;
                var map = root.GetComponent<BindingMap>();
                var label = map.Require<GameText>("stat");
                var icon = map.Require<Image>("statIcon");
                var footer = (RectTransform)label.transform.parent;
                foreach (int amount in new[] { 2, 12345 })
                {
                    EquipmentItemCardBinder.SetQuantity(map, amount);
                    itemRect.sizeDelta = new Vector2(amount == 2 ? 142f : 188f, 177f);
                    LayoutRebuilder.ForceRebuildLayoutImmediate(footer);
                    Assert.That(icon.gameObject.activeSelf, Is.False);
                    Assert.That(label.text, Is.EqualTo(amount == 2 ? "2" : "12,345"));
                    float center = footer.InverseTransformPoint(label.rectTransform.TransformPoint(label.rectTransform.rect.center)).x;
                    Assert.That(center, Is.EqualTo(footer.rect.center.x).Within(.51f));
                    label.ForceMeshUpdate(true);
                    Assert.That(label.textInfo.characterCount, Is.GreaterThan(0));
                    var mesh = label.textBounds;
                    float inkCenter = itemRect.InverseTransformPoint(label.rectTransform.TransformPoint(mesh.center)).x;
                    Assert.That(inkCenter, Is.EqualTo(itemRect.rect.center.x).Within(2f));
                    Assert.That(footer.GetComponent<HorizontalLayoutGroup>().enabled, Is.False);
                }
                var sprite = map.Require<Image>("highlight").sprite;
                new EquipmentItemCardBinder(map).Set(null, null, null, sprite, null, 0, 0, "42");
                Assert.That(footer.GetComponent<HorizontalLayoutGroup>().enabled, Is.True);
                Assert.That(icon.isActiveAndEnabled, Is.True);
                Assert.That(icon.sprite, Is.EqualTo(sprite));
                Assert.That(label.text, Is.EqualTo("42"));
            }
            finally { Object.DestroyImmediate(canvas); }
        }
    }
}
#endif
