using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class RoundCaptionTests
    {
        [Test]
        public void SharedHeroActionsUseTheSourcesDarkOutlineInsteadOfWhiteInflation()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/RoundActionButton.prefab");
            Assert.That(prefab, Is.Not.Null);
            var label = prefab.GetComponent<BindingMap>().Require<GameText>("caption");
            var ink = label.fontSharedMaterial;
            Assert.That(ink, Is.Not.Null);
            // unit_detail.csb: all four center_hero action captions use outline RGB 26,26,26.
            var edge = (Color32)ink.GetColor("_OutlineColor");
            Assert.That(edge.r, Is.InRange(24, 28));
            Assert.That(edge.g, Is.InRange(24, 28));
            Assert.That(edge.b, Is.InRange(24, 28));
            Assert.That(edge.a, Is.EqualTo(255));
            Assert.That(ink.GetFloat("_OutlineWidth"), Is.GreaterThan(0));
            Assert.That(ink.mainTexture, Is.SameAs(label.font.atlasTexture));
            Assert.That(label.color, Is.EqualTo(Color.white));
        }
    }
}
