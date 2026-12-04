#if UNITY_EDITOR
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorBackTests
    {
        const string Path="Assets/Game/Common/Res/Prefab/HeaderBackButton.prefab";

        [Test]
        public void HeaderBackDeclaresItsNinetyNineUnitHitBoxAndFixedNativeFace()
        {
            Assert.That(AssetDatabase.AssetPathToGUID(Path),Is.EqualTo("5dd9086a88a2bdc4e84b9300976c7703"));
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Path);var root=(RectTransform)prefab.transform;
            var button=prefab.GetComponent<BindingMap>().Require<GameButton>("button");var face=(Image)button.targetGraphic;
            Assert.That(root.anchorMin,Is.EqualTo(Vector2.one*.5f));Assert.That(root.anchorMax,Is.EqualTo(root.anchorMin));
            Assert.That(root.sizeDelta,Is.EqualTo(Vector2.one*99),"The actual shared entry factory declares66*1.5; do not size the hit target from the375-wide face.");
            var rect=face.rectTransform;Assert.That(rect.parent,Is.SameAs(root));
            Assert.That(rect.anchorMin,Is.EqualTo(Vector2.one*.5f));Assert.That(rect.anchorMax,Is.EqualTo(rect.anchorMin));
            Assert.That(rect.pivot,Is.EqualTo(Vector2.one*.5f));Assert.That(rect.sizeDelta,Is.EqualTo(new Vector2(375,99)));
            Assert.That(rect.anchoredPosition,Is.EqualTo(new Vector2(138,0)));
        }

        [Test]
        public void NativeFaceNeverOwnsRaycastsAndTheOriginalSpriteSwapRemains()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Path);var hit=prefab.GetComponent<Image>();
            var button=prefab.GetComponent<BindingMap>().Require<GameButton>("button");var face=(Image)button.targetGraphic;
            Assert.That(hit,Is.Not.SameAs(face));Assert.That(hit.raycastTarget,Is.True);
            Assert.That(hit.color,Is.EqualTo(Color.clear));Assert.That(hit.canvasRenderer.cullTransparentMesh,Is.False);
            Assert.That(face.raycastTarget,Is.False,"The face extends into title/help space; only the root99x99 graphic may receive the click.");
            Assert.That(face.sprite,Is.Not.Null);Assert.That(button.spriteState.pressedSprite,Is.Not.Null.And.Not.EqualTo(face.sprite));
            Assert.That(face.sprite.rect.size,Is.EqualTo(new Vector2(250,66)));
            Assert.That(button.transition,Is.EqualTo(Selectable.Transition.SpriteSwap));
            Assert.That(button.navigation.mode,Is.EqualTo(Navigation.Mode.Automatic));
            Assert.That(button.FeedbackSound,Is.EqualTo(GameUiFeedback.Sound.Back));
        }

        [Test]
        public void NarrowBackGeneratorKeepsTheAlreadyVerifiedTokenAndMetaUntouched()
        {
            var method=typeof(AstralOath.Editor.ArenaUiBuilder).GetMethod("GenerateHeaderBackButton",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Static);
            Assert.That(method,Is.Not.Null,"The back repair needs a narrow entry that never rebuilds the already verified token.");
            string token=System.IO.Path.Combine(Application.dataPath,"Game/Common/Res/Prefab/TopBarToken.prefab");
            var bytes=System.IO.File.ReadAllBytes(token);var meta=System.IO.File.ReadAllBytes(token+".meta");
            method.Invoke(null,null);method.Invoke(null,null);
            CollectionAssert.AreEqual(bytes,System.IO.File.ReadAllBytes(token));CollectionAssert.AreEqual(meta,System.IO.File.ReadAllBytes(token+".meta"));
            Assert.That(AssetDatabase.AssetPathToGUID(Path),Is.EqualTo("5dd9086a88a2bdc4e84b9300976c7703"));
        }
    }
}
#endif
