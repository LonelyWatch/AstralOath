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
