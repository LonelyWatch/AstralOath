#if UNITY_EDITOR
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class CommerceVisualTests
    {
        const string Folder = "Assets/Game/Modules/Shop/Res/Prefab/";
        const string Art = "Assets/Game/Modules/Shop/Res/Textures/Commerce/";

        [Test]
        public void WalletForegroundIsDrawnAfterItsBackdrop()
        {
            var root = Assets.LoadAssetAtPath<GameObject>(Folder + "WalletBuy.prefab");
            Assert.That(root, Is.Not.Null);
            var map = root.GetComponent<BindingMap>();
            var backdrop = root.GetComponentsInChildren<Image>(true).Single(image => image.sprite == OriginalSprite("73c86fd30e345e2ebec6cd73b2da247b"));
            Transform foreground = map.Require<GameText>("title").transform;
            while (foreground.parent != root.transform) foreground = foreground.parent;
            Transform background = backdrop.transform;
            while (background.parent != root.transform) background = background.parent;
            Assert.That(background.parent, Is.SameAs(root.transform));
            Assert.That(foreground.GetSiblingIndex(), Is.GreaterThan(background.GetSiblingIndex()),
                "The frame must darken the page behind the wallet, not its foreground text and buttons.");
            Assert.That(root.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1), "No authored foreground fade is being hidden by this check.");
        }

        [TestCase("WalletBuy")]
        [TestCase("ShopPurchase")]
        public void TitleRulesKeepTheirNativeEndcaps(string name)
        {
            var root = Assets.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
            Assert.That(root, Is.Not.Null);
            var rules = root.GetComponentsInChildren<Image>(true).Where(image => image.sprite == OriginalSprite("8ae2947a7bf45c3390b5a4bd30ac4d88")).ToArray();
            Assert.That(rules, Is.Not.Empty);
            foreach (var rule in rules)
            {
                Assert.That(rule.sprite.border.x, Is.GreaterThan(0));
                Assert.That(rule.sprite.border.z, Is.GreaterThan(0));
                Assert.That(rule.type, Is.EqualTo(Image.Type.Sliced), "Simple stretches the original 74px rule's star endcaps across 640/782px.");
                Assert.That(rule.color.a, Is.EqualTo(127 / 255f).Within(.000001f), "The original pvp_config_buy and purchase4 rule opacity is127/255.");
            }
        }

        [TestCase("WalletBuy")]
        [TestCase("ShopPurchase")]
        public void ForegroundLabelsKeepTheReferenceStroke(string name)
        {
            var root = Assets.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
            Assert.That(root, Is.Not.Null);
            var map = root.GetComponent<BindingMap>();
            foreach (string key in name == "WalletBuy" ? new[] { "title", "cost0", "grant0" } : new[] { "title", "cashName0", "cashCount0" })
            {
                var text = map.Require<GameText>(key);
                var ink = text.fontSharedMaterial;
                Assert.That(ink, Is.Not.Null);
                Assert.That(ink.GetFloat(ShaderUtilities.ID_OutlineWidth), Is.GreaterThan(0), key + " loses the stroke visible in Ref004/Frame20.");
                var outline = ink.GetColor(ShaderUtilities.ID_OutlineColor);
                if (key == "title") Assert.That(outline, Is.EqualTo(Color.white), "Both original title tables use a white stroke.");
                else Assert.That(outline.maxColorComponent, Is.LessThan(.25f), key);
                Assert.That(outline.a, Is.EqualTo(1), key);
            }
            Assert.That((map.Require<GameText>("title").fontStyle & FontStyles.Bold) != 0, Is.False, "The source-normal title is selected by the actual six-mode pixel probe, not synthetic bold.");
        }

        [Test]
        public void BonusRightKeepsTheOriginalHorizontalFlipAndRowTint()
        {
            var root = Assets.LoadAssetAtPath<GameObject>(Folder + "ShopPurchase.prefab");
            Assert.That(root, Is.Not.Null);
            var row = root.GetComponent<BindingMap>().Require<GameObject>("bonusRow");
            var right = row.GetComponentsInChildren<Image>(true).Single(image => image.sprite == Assets.LoadAssetAtPath<Sprite>(Art + "BonusRight.png"));
            Assert.That(right.rectTransform.localScale.x, Is.LessThan(0), "shop_popup_purchase4_item.csb deco_r explicitly has flipX=true.");
            Color tint = new Color32(105, 183, 255, 25);
            Assert.That(row.GetComponent<Image>().color, Is.EqualTo(tint), "SourceOverlay consumes the original tint; Canvas already linearizes vertex colors.");
            Assert.That(row.GetComponent<Image>().material.shader.name, Is.EqualTo("AstralOath/UI/SourceOverlay"));
        }

        static Sprite OriginalSprite(string guid) => Assets.LoadAssetAtPath<Sprite>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
    }
}
#endif
