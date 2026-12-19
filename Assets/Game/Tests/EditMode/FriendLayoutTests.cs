using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class FriendLayoutTests
    {
        [TestCase(0,"FriendList")]
        [TestCase(1,"FriendSearch")]
        [TestCase(2,"FriendSent")]
        [TestCase(3,"FriendReceived")]
        public void EachTabUsesItsOwnWholeIcon(int index,string name)
        {
            const string root="Assets/Game/Modules/PlayerProfile/Res/";
            var screen=AssetDatabase.LoadAssetAtPath<GameObject>(root+"Prefab/FriendWindow.prefab");
            var tab=screen.GetComponent<BindingMap>().Require<GameButton>("tab"+index);
            var image=tab.transform.Find("Symbol");
            Assert.That(image,Is.Not.Null,name);
            var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(root+"Textures/Controls/"+name+".png");
            Assert.That(sprite,Is.Not.Null,name);
            var icon=image.GetComponent<Image>();
            Assert.That(icon.sprite,Is.SameAs(sprite));
            Assert.That(icon.raycastTarget,Is.False);
            Assert.That(icon.rectTransform.sizeDelta,Is.EqualTo(new Vector2(60,60)));
        }

        [Test]
        public void FriendScreenHasClippedListAndSeparatelyBoundRow()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/PlayerProfile/Res/Prefab/FriendWindow.prefab");
            Assert.That(asset, Is.Not.Null);
            var map = asset.GetComponent<BindingMap>();
            var row = map.Require<BindingMap>("row");
            Assert.IsFalse(row.gameObject.activeSelf);
            Assert.IsFalse(row.Require<GameText>("name").richText);
            Assert.IsFalse(row.Require<GameText>("message").richText);
            Assert.IsFalse(map.Require<TMP_InputField>("query").richText);
            Assert.IsNotNull(map.Require<ScrollRect>("list").viewport.GetComponent<RectMask2D>());
            for(int i=0;i<4;i++) Assert.IsNotNull(map.Require<GameButton>("tab"+i));
        }
    }
}
