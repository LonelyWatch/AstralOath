using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class FrenzyUiTests
    {
        private const string Path = "Assets/Game/Modules/BattleScene/Res/Prefab/BattleFrenzy.prefab";

        [Test]
        public void DedicatedPrefabKeepsTheNativeCounterAndTooltipDesignGeometry()
        {
            BindingMap map = Prefab();
            RectTransform counter = map.Require<RectTransform>("counter");
            Assert.That(counter.anchorMin, Is.EqualTo(Vector2.one));
            Assert.That(counter.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(counter.sizeDelta, Is.EqualTo(new Vector2(109.5f, 148.5f)), "Native73x99,source-to-design1.5");
            Assert.That(counter.anchoredPosition, Is.EqualTo(new Vector2(-13.5f, -99f)));
            RectTransform panel = map.Require<RectTransform>("panel");
            Assert.That(panel.anchorMin, Is.EqualTo(Vector2.one));
            Assert.That(panel.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(panel.sizeDelta, Is.EqualTo(new Vector2(672f, 867f)), "Native448x578 card;do not stretch its aspect");
        }

        [Test]
        public void CounterAndAllFiveComparisonRowsUseReusableGenericComponents()
        {
            BindingMap map = Prefab();
            map.Validate();
            Assert.That(map.Require<GameButton>("toggle"), Is.Not.Null);
            Assert.That(map.Require<GameText>("remaining"), Is.Not.Null);
            Assert.That(map.Require<GameText>("stage"), Is.Not.Null);
            foreach (string suffix in new[] { "Attack", "Effectiveness", "Health", "Healing", "Barrier" })
            {
                Assert.That(map.Require<GameText>("label" + suffix), Is.Not.Null);
                Assert.That(map.Require<GameText>("current" + suffix), Is.Not.Null);
                Assert.That(map.Require<GameText>("next" + suffix), Is.Not.Null);
            }
            foreach (string key in new[] { "title", "nextTitle", "increase", "decrease", "description" })
                Assert.That(map.Require<GameText>(key), Is.Not.Null);
            Image flame = map.Require<Image>("flame");
            Assert.That(flame.type, Is.EqualTo(Image.Type.Filled));
            Assert.That(flame.fillMethod, Is.EqualTo(Image.FillMethod.Horizontal));
            Assert.That(flame.fillOrigin, Is.EqualTo((int)Image.OriginHorizontal.Left));
            Assert.That(Mathf.DeltaAngle(flame.rectTransform.localEulerAngles.z, 90), Is.EqualTo(0).Within(.001f));
            foreach (MonoBehaviour component in map.GetComponentsInChildren<MonoBehaviour>(true))
                Assert.That(component.GetType().Namespace, Is.Not.EqualTo("AstralOath.Client.BattleScene"),
                    "Prefab holds BindingMap and generic controls,not business View/Binder components");
        }

        [Test]
        public void TooltipHasAnInnerRaycastSurfaceAndASeparateOutsideDismissSurface()
        {
            BindingMap map = Prefab();
            GameButton inside = map.Require<GameButton>("panelBlocker");
            GameButton outside = map.Require<GameButton>("dismiss");
            Assert.That(inside, Is.Not.SameAs(outside));
            Assert.That(inside.targetGraphic.raycastTarget, Is.True);
            Assert.That(outside.targetGraphic.raycastTarget, Is.True);
            Assert.That(inside.transition, Is.EqualTo(Selectable.Transition.None));
            Assert.That(outside.transition, Is.EqualTo(Selectable.Transition.None));
            Assert.That(inside.onClick.GetPersistentEventCount(), Is.Zero, "Binder owns clicks,not prefab callbacks");
            Assert.That(map.Require<GameObject>("tooltip").activeSelf, Is.False);
            Image frame = map.Require<Image>("frame");
            Assert.That(frame.sprite, Is.Not.Null);
            Assert.That(frame.type, Is.EqualTo(Image.Type.Sliced));
            foreach (GameText text in map.GetComponentsInChildren<GameText>(true))
                Assert.That(text.raycastTarget, Is.False);
        }

        private static BindingMap Prefab()
        {
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Assert.That(root, Is.Not.Null, "Missing dedicated BattleFrenzy prefab;source video04:10/native two Csb layouts");
            BindingMap map = root.GetComponent<BindingMap>();
            Assert.That(map, Is.Not.Null);
            return map;
        }
    }
}
