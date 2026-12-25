using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class HeroFormViewTests
    {
        private const string Common = "Assets/Game/Common/Res/Prefab/";

        private static BindingMap Inventory()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            return root.GetComponent<BindingMap>();
        }

        [Test]
        public void SpecialtyActionUsesTheInventoryButtonUnderTheGrowthShortcut()
        {
            var map = Inventory();
            var button = map.Require<GameButton>("specialtyButton");
            var caption = map.Require<GameText>("specialtyLabel");
            var overview = map.Require<GameObject>("growthOverview");
            var row = overview.transform.Find(NodeLabel.Path("Growth sanctuary"));
            var rect = (RectTransform)button.transform;
            Assert.That(row, Is.Not.Null);
            Assert.That(rect.parent, Is.SameAs(row));
            Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(rect.anchorMax, Is.EqualTo(Vector2.right));
            Assert.That(rect.anchoredPosition.y + rect.sizeDelta.y * .5f, Is.LessThan(0));
            Assert.That(button.gameObject.activeSelf, Is.False);
            Assert.That(button.interactable, Is.True);
            Assert.That(button.GetComponent<BindingMap>().Require<GameText>("label"), Is.SameAs(caption));
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(button.gameObject),
                Is.EqualTo(Common + "Styles/Blue/ConfirmButton.prefab"));
            Assert.That(button.targetGraphic.raycastTarget, Is.True);
            Assert.That(((Image)button.targetGraphic).type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(button.transition, Is.EqualTo(Selectable.Transition.SpriteSwap));
            Assert.That(button.spriteState.pressedSprite, Is.Not.Null);
        }

        // 无参数，返回 void。核对转职确认覆盖主操作区，且上层的传送弹窗与提示不会抢占点击。
        [Test]
        public void UnlockPromptUsesTheOriginalConfirmationAboveAClosedFullScreenBlocker()
        {
            var map = Inventory();
            var modal = map.Require<GameObject>("specialtyModal");
            var panel = map.Require<BindingMap>("specialtyConfirm");
            var blocker = modal.GetComponent<Image>();
            Assert.That(modal.activeSelf, Is.False);
            Assert.That(modal.transform.parent, Is.SameAs(map.transform));
            var transfer = map.Require<GameObject>("transferPrompt");
            var toast = map.Require<GameObject>("heroToast");
            Assert.That(transfer.activeSelf, Is.False);
            Assert.That(toast.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
            for (int i = modal.transform.GetSiblingIndex() + 1; i < map.transform.childCount; i++)
                Assert.That(map.transform.GetChild(i).gameObject, Is.SameAs(transfer).Or.SameAs(toast));
            Assert.That(blocker.raycastTarget, Is.True);
            Assert.That(blocker.rectTransform.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(blocker.rectTransform.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(blocker.rectTransform.sizeDelta, Is.EqualTo(Vector2.zero));
            Assert.That(panel.transform.parent, Is.SameAs(modal.transform));
            Assert.That(panel.gameObject.activeSelf, Is.True);
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(panel.gameObject),
                Is.EqualTo(Common + "SourceConfirmation.prefab"));
            var image = panel.Require<Image>("surface");
            Assert.That(image.type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(image.rectTransform.anchorMin, Is.EqualTo(new Vector2(0, .5f)));
            Assert.That(image.rectTransform.anchorMax, Is.EqualTo(new Vector2(1, .5f)));
            Assert.That(image.rectTransform.sizeDelta.x, Is.Zero);
            foreach (string key in new[] { "title", "body", "cancelLabel", "confirmLabel" })
                Assert.That(panel.Require<GameText>(key).font, Is.Not.Null);
            foreach (string key in new[] { "cancel", "confirm" })
                Assert.That(panel.Require<GameButton>(key).interactable, Is.True);
        }
    }
}
