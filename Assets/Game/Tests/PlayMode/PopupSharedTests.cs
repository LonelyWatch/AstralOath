#if UNITY_EDITOR
using System;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class PopupSharedTests
    {
        const string Common = "Assets/Game/Common/Res/Prefab/";
        const string Shop = "Assets/Game/Modules/Shop/Res/Prefab/";

        [Test]
        public void CommonBackdropAndRuleOwnTheirSlicingAndSourceComposition()
        {
            foreach (string name in new[] { "PopupBackdrop", "PopupRule" })
            {
                var prefab = Load(Common + name + ".prefab");
                foreach (var node in prefab.GetComponentsInChildren<Transform>(true))
                {
                    Assert.That(node.name.Length, Is.LessThanOrEqualTo(20), node.name);
                    Assert.That(node.name, Does.Match("^[A-Z][A-Za-z0-9]*$"));
                }
                foreach (string dependency in AssetDatabase.GetDependencies(Assets.GetAssetPath(prefab), true))
                    Assert.That(dependency.StartsWith("Assets/Game/Modules/Shop/", StringComparison.Ordinal), Is.False, dependency);
                var map = prefab.GetComponent<BindingMap>();
                var image = map.Require<Image>(name == "PopupBackdrop" ? "surface" : "image");
                Assert.That(image.type, Is.EqualTo(Image.Type.Sliced));
                Assert.That(image.material.shader.name, Is.EqualTo("AstralOath/UI/SourceOverlay"));
                Assert.That(image.pixelsPerUnitMultiplier, Is.EqualTo(name == "PopupBackdrop" ? 1 / 1.5f : 1).Within(.000001f));
                if (name == "PopupRule")
                {
                    Assert.That(image.sprite.border, Is.EqualTo(new Vector4(30, 4, 30, 4)));
                    Assert.That(image.color.a, Is.EqualTo(127 / 255f).Within(.000001f));
                }
            }
        }

        [Test]
        public void WalletAndRegularEmbedOneSharedBackdropAndThreeSharedRules()
        {
            var wallet = Load(Shop + "WalletBuy.prefab");
            var purchase = Load(Shop + "ShopPurchase.prefab");
            var backdropGuid = AssetDatabase.AssetPathToGUID(Common + "PopupBackdrop.prefab");
            var ruleGuid = AssetDatabase.AssetPathToGUID(Common + "PopupRule.prefab");
            Assert.That(backdropGuid, Is.Not.Empty, "The shared backdrop has an actual source GUID.");
            Assert.That(ruleGuid, Is.Not.Empty);
            Assert.That(Count(wallet, backdropGuid), Is.EqualTo(1));
            Assert.That(Count(purchase, backdropGuid), Is.EqualTo(1), "Cash keeps its separate original frame.");
            Assert.That(Count(wallet, ruleGuid), Is.EqualTo(1));
            Assert.That(Count(purchase, ruleGuid), Is.EqualTo(2));
        }

        [TestCase("WalletBuy", "cancel", "PopupGold", "CancelButton", "RoundedGold")]
        [TestCase("WalletBuy", "confirm", "PopupGreen", "ConfirmButton", "Green")]
        [TestCase("ShopPurchase", "cancel", "PopupGold", "CancelButton", "RoundedGold")]
        [TestCase("ShopPurchase", "confirm", "PopupCost", "ConfirmButton", "GreenCost")]
        public void PopupButtonsUseNativeScaleVariantsWithoutReplacingTheirSharedControl(string page, string key, string style, string file, string originalStyle)
        {
            var button = Load(Shop + page + ".prefab").GetComponent<BindingMap>().Require<GameButton>(key);
            string variantPath = Common + "Styles/" + style + "/" + file + ".prefab";
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(button), Is.EqualTo(variantPath));
            var variant = Load(variantPath);
            Assert.That(PrefabUtility.GetPrefabAssetType(variant), Is.EqualTo(PrefabAssetType.Variant));
            var map = variant.GetComponent<BindingMap>();
            var native = map.Require<GameButton>("button");
            Assert.That(AssetDatabase.GetDependencies(variantPath, false), Does.Contain(Common + "Styles/" + originalStyle + "/" + file + ".prefab"));
            var image = (Image)native.targetGraphic;
            Assert.That(image.type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(image.pixelsPerUnitMultiplier, Is.EqualTo(1 / .53f).Within(.000001f));
            Assert.That(native.transition, Is.EqualTo(Selectable.Transition.SpriteSwap));
            Assert.That(native.spriteState.pressedSprite, Is.Not.Null);
            Assert.That(variant.GetComponentsInChildren<GameButton>(true).Length, Is.EqualTo(1));
            foreach (var sliced in variant.GetComponentsInChildren<Image>(true).Where(item => item.type == Image.Type.Sliced))
                Assert.That(sliced.pixelsPerUnitMultiplier, Is.EqualTo(1 / .53f).Within(.000001f), sliced.name);
        }

        static int Count(GameObject prefab, string guid) => prefab.GetComponentsInChildren<BindingMap>(true).Count(map =>
        {
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(map);
            return source && AssetDatabase.AssetPathToGUID(Assets.GetAssetPath(source)) == guid;
        });

        [Test]
        public void PopupTitlesUseOneRealSourceAndTheChosenCocosProfile()
        {
            var source = Load(Common + "PopupTitle.prefab");
            var text = source.GetComponent<BindingMap>().Require<GameText>("title");
            Assert.That(text.fontSize, Is.EqualTo(31.5f));
            Assert.That((text.fontStyle & TMPro.FontStyles.Bold) != 0, Is.False);
            Assert.That(text.rectTransform.localScale.x, Is.EqualTo(31 / 31.5f).Within(.000001f));
            string guid = AssetDatabase.AssetPathToGUID(Assets.GetAssetPath(source));
            Assert.That(Count(Load(Shop + "WalletBuy.prefab"), guid), Is.EqualTo(1));
            Assert.That(Count(Load(Shop + "ShopPurchase.prefab"), guid), Is.EqualTo(1));
        }

        static GameObject Load(string path)
        {
            var prefab = Assets.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, "Missing actual shared popup prefab: " + path);
            return prefab;
        }
    }
}
#endif
