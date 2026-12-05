using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class FrenzyInsetTests
    {
        [Test]
        public void OnlyTheNativeInnerSurfaceBlocksDismissalNotTheTransparentFramePadding()
        {
            var prefab = AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleFrenzy.prefab");
            Assert.That(prefab, Is.Not.Null);
            var map = prefab.GetComponent<BindingMap>();
            var inner = (RectTransform)map.Require<GameButton>("panelBlocker").transform;
            Assert.That(inner, Is.Not.SameAs(map.Require<RectTransform>("panel")), "Native n_ignore is a separate child, not the sprite's transparent shadow bounds.");
            Assert.That(inner.anchorMin, Is.EqualTo(Vector2.one));
            Assert.That(inner.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(inner.pivot, Is.EqualTo(new Vector2(0, 1)));
            Assert.That(inner.anchoredPosition, Is.EqualTo(new Vector2(-621, -45)));
            Assert.That(inner.sizeDelta, Is.EqualTo(new Vector2(567, 765)), "Native n_ignore378x510 at source-to-design1.5.");
        }
    }
}
