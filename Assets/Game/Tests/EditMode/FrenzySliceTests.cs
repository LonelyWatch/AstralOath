using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class FrenzySliceTests
    {
        [TestCase("Frame", 44, 48, 48, 44)]
        [TestCase("Counter", 15, 16, 15, 15)]
        [TestCase("TitleRule", 32, 4, 32, 4)]
        [TestCase("FooterRule", 5, 1, 5, 1)]
        public void EachOriginalScale9RegionKeepsItsOwnInsets(string role, float left, float bottom, float right, float top)
        {
            var prefab = AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleFrenzy.prefab");
            Assert.That(prefab, Is.Not.Null);
            var map = prefab.GetComponent<BindingMap>();
            var image = role == "Frame" ? map.Require<Image>("frame") :
                role == "Counter" ? (Image)map.Require<GameButton>("toggle").targetGraphic :
                prefab.transform.Find("Layout/Tooltip/Panel/" + role).GetComponent<Image>();
            Assert.That(image.sprite.border, Is.EqualTo(new Vector4(left, bottom, right, top)),
                "OriginalCSB capInsets + exact PNG dimensions; Unity order is left,bottom,right,top.");
            Assert.That(image.type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(image.pixelsPerUnitMultiplier, Is.EqualTo(2f / 3f));
        }
    }
}
