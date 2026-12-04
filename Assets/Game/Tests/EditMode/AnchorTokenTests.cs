#if UNITY_EDITOR
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorTokenTests
    {
        const string Path="Assets/Game/Common/Res/Prefab/TopBarToken.prefab";

        [Test]
        public void FixedHeaderPlusUsesItsDeclaredIconDesignSpaceAndRetainsItsAssetIdentity()
        {
            Assert.That(AssetDatabase.AssetPathToGUID(Path),Is.EqualTo("b721fc96c35c294478871a241a18747b"));
            var map=AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>();
            var icon=map.Require<Image>("icon");
            var layout=icon.GetComponent<LayoutElement>();
            Assert.That(layout.preferredWidth,Is.EqualTo(60.48f).Within(.001f));
            Assert.That(layout.preferredHeight,Is.EqualTo(60.48f).Within(.001f));
            var plus=map.Require<GameObject>("plus").GetComponent<Image>();
            var rect=plus.rectTransform;
            Assert.That(rect.parent,Is.SameAs(icon.transform));
            Assert.That(plus.sprite,Is.Not.Null);
            Assert.That(plus.raycastTarget,Is.False);
            Assert.That(rect.anchorMin,Is.EqualTo(Vector2.one*.5f),"A fixed plus glyph uses the icon's center; its size is not an anchor span.");
            Assert.That(rect.anchorMax,Is.EqualTo(Vector2.one*.5f));
            Assert.That(rect.pivot,Is.EqualTo(Vector2.one*.5f));
            Assert.That(rect.sizeDelta.x,Is.EqualTo(41.7312f).Within(.001f));
            Assert.That(rect.sizeDelta.y,Is.EqualTo(41.7312f).Within(.001f));
            Assert.That(rect.anchoredPosition.x,Is.EqualTo(19.656f).Within(.001f));
            Assert.That(rect.anchoredPosition.y,Is.EqualTo(10.584f).Within(.001f));
        }
    }
}
#endif
