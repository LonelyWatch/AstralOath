using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class SourceVignettesTests
    {
        const string Art = "Assets/Game/Modules/Home/Res/Textures/Inventory/Growth/";
        const float ColumnWidth = 518.4f;

        static BindingMap Growth()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            Assert.That(prefab, Is.Not.Null);
            return prefab.GetComponent<BindingMap>().Require<BindingMap>("growth");
        }

        static Image ImageAt(Transform parent, string path)
        {
            var child = parent.Find(NodeLabel.Path(path));
            Assert.That(child, Is.Not.Null, path + " must use the original image rather than a flat substitute.");
            var image = child.GetComponent<Image>();
            Assert.That(image, Is.Not.Null, path);
            return image;
        }

        [Test]
        public void SkillDescriptionUsesBothNativeGradientImagesAndTheCreviceEdge()
        {
            var column = Growth().Require<GameObject>("skillPage").transform.Find(NodeLabel.Path("Right skill column"));
            var gradient = ImageAt(column, "SkillGradient");
            var panel = ImageAt(column, "SkillBackdrop");
            var edge = ImageAt(column, "SkillEdge");
            Assert.That(gradient.sprite, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(Art + "SkillPanelGradient.png")));
            Assert.That(panel.sprite, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(Art + "SkillPanelRamp.png")));
            Assert.That(edge.sprite, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(Art + "SkillPanelEdge.png")));
            Assert.That(gradient.sprite, Is.Not.Null);
            Assert.That(panel.sprite, Is.Not.Null);
            Assert.That(edge.sprite, Is.Not.Null);
            Assert.That((Color32)gradient.color, Is.EqualTo(new Color32(0, 0, 0, 76)));
            Assert.That((Color32)panel.color, Is.EqualTo(new Color32(8, 14, 23, 153)));
            Assert.That((Color32)edge.color, Is.EqualTo(new Color32(255, 255, 255, 127)));
            Assert.That(panel.type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(panel.sprite.border, Is.EqualTo(new Vector4(36, 6, 141, 6)),
                "unit_skill_renewal bg capInsets XYWH=(36,6,33,8), original 210x20 pixels.");
            Assert.That(panel.pixelsPerUnitMultiplier, Is.EqualTo(1f / 1.5f).Within(.00001f),
                "The native border pixels must follow the same 720-to-1080 design scale as the panel.");
            Assert.That(gradient.type, Is.EqualTo(Image.Type.Simple));
            Assert.That(gradient.raycastTarget || panel.raycastTarget || edge.raycastTarget, Is.False);
            Assert.That(gradient.transform.GetSiblingIndex(), Is.LessThan(panel.transform.GetSiblingIndex()));
            Assert.That(panel.transform.GetSiblingIndex(), Is.LessThan(edge.transform.GetSiblingIndex()));
            Assert.That(column.Find(NodeLabel.Path("Skill description backing")), Is.Null,
                "Remove the previous solid black replacement after installing the source layers.");
        }

        [Test]
        public void NativeSkillBackdropRectsKeepTheSourceRightAnchorAndFullHeight()
        {
            var column = Growth().Require<GameObject>("skillPage").transform.Find(NodeLabel.Path("Right skill column"));
            // RIGHT is at viewportWidth-30. The panels begin another 373 source units left.
            Rect(ImageAt(column, "SkillGradient").rectTransform, -403, 0, 450, 654);
            Rect(ImageAt(column, "SkillBackdrop").rectTransform, -403, 0, 400, 655);
            Rect(ImageAt(column, "SkillEdge").rectTransform, -404, 0, 1, 655);
        }

        static void Rect(RectTransform rect, float x, float y, float width, float height)
        {
            // The fixed-design migration replaced fractional anchors. Check the same
            // original edges in the 1080-high authored space, including its 982.8 high column.
            Assert.That(rect.anchorMin, Is.EqualTo(Vector2.one * .5f));
            Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one * .5f));
            Assert.That(rect.pivot, Is.EqualTo(Vector2.one * .5f));
            float cx = (ColumnWidth * .5f + x + width * .5f) * 1.5f;
            float cy = ((y + height * .5f) / 655f - .5f) * 982.8f;
            Assert.That(rect.anchoredPosition.x, Is.EqualTo(cx).Within(.001f));
            Assert.That(rect.anchoredPosition.y, Is.EqualTo(cy).Within(.001f));
            Assert.That(rect.sizeDelta.x, Is.EqualTo(width * 1.5f).Within(.001f));
            Assert.That(rect.sizeDelta.y, Is.EqualTo(height / 655f * 982.8f).Within(.001f));
        }

        [Test]
        public void SharedPeripheralVignetteAndHeaderGlowStayBehindTheUnshadedActor()
        {
            var growth = Growth();
            var page = growth.Require<GameObject>("page").transform;
            var backdrop = page.Find("SourceVignettes");
            Assert.That(backdrop, Is.Not.Null);
            var portrait = growth.Require<RectTransform>("artLayer");
            Assert.That(backdrop.GetSiblingIndex(), Is.LessThan(portrait.GetSiblingIndex()),
                "The general vignette must not shade the actor or circle that was already fixed.");
            var left = ImageAt(backdrop, "LeftNativeStage/LeftSourceShade");
            var header = ImageAt(backdrop, "HeaderNativeStage/GrowthHeaderGlow");
            Assert.That((Color32)left.color, Is.EqualTo(new Color32(255, 255, 255, 178)));
            Assert.That(header.sprite, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(Art + "GrowthHeaderGlow.png")));
            Assert.That(header.sprite, Is.Not.Null);
            Assert.That((Color32)header.color, Is.EqualTo(new Color32(19, 27, 40, 191)));
            var footer = ImageAt(page, "FootShade");
            Assert.That(footer.transform.GetSiblingIndex(), Is.GreaterThan(portrait.GetSiblingIndex()));
            Assert.That((Color32)footer.color, Is.EqualTo(new Color32(255, 255, 255, 204)),
                "Only the existing original feet ramp remains in the foreground.");
            var training = growth.Require<GameObject>("training").transform;
            Assert.That(training.Find(NodeLabel.Path("Growth comparison/Training left vignette")), Is.Null,
                "The old training-only opaque copy must not compound the shared native vignette.");
        }
    }
}
