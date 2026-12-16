using System;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class PanelPressTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void InsetSurfaceKeepsBrightnessForTheSameDisplayedRect(bool fixedAnchors)
        {
            using var fixture = new Fixture();
            var plate = fixture.Button(fixture.Root.transform, "PanelSurface");
            fixture.Size(plate, new Vector2(1440, 864), fixedAnchors);
            var content = fixture.Content(plate.transform);
            var action = fixture.Button(plate.transform, "ConfirmButton");
            action.DimOnPress = true;
            fixture.Size(action, new Vector2(220, 90), true);
            var actionContent = fixture.Content(action.transform);
            fixture.Protect();

            plate.OnPointerEnter(fixture.Pointer);
            plate.OnPointerDown(fixture.Pointer);
            Assert.That(content.canvasRenderer.GetColor(), Is.EqualTo(fixture.Tint),
                "The inset surface owns modal input, not a pressed tint for the whole panel.");
            Assert.That(actionContent.canvasRenderer.GetColor(), Is.EqualTo(fixture.Tint));
            plate.OnPointerUp(fixture.Pointer);

            action.OnPointerEnter(fixture.Pointer);
            action.OnPointerDown(fixture.Pointer);
            Assert.That(action.KeepBrightnessOnPress, Is.False);
            Assert.That(actionContent.canvasRenderer.GetColor().r, Is.LessThan(fixture.Tint.r),
                "The nested ordinary action still owns its local pressed feedback.");
            action.OnPointerUp(fixture.Pointer);
            Assert.That(actionContent.canvasRenderer.GetColor(), Is.EqualTo(fixture.Tint));
        }

        [Test]
        public void FixedCenterFullPageDismissKeepsItsOwnBrightness()
        {
            using var fixture = new Fixture();
            var dismiss = fixture.Button(fixture.Root.transform, "DismissSurface");
            fixture.Size(dismiss, new Vector2(1920, 1080), true);
            dismiss.image.canvasRenderer.SetColor(fixture.Tint);
            fixture.Protect();

            dismiss.OnPointerEnter(fixture.Pointer);
            dismiss.OnPointerDown(fixture.Pointer);
            Assert.That(dismiss.image.canvasRenderer.GetColor(), Is.EqualTo(fixture.Tint),
                "A full-page dismiss remains a surface when expressed with a center anchor and explicit size.");
            dismiss.OnPointerUp(fixture.Pointer);
            Assert.That(dismiss.image.canvasRenderer.GetColor(), Is.EqualTo(fixture.Tint));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SmallActionRetainsPressedTintForTheSameDisplayedRect(bool fixedAnchors)
        {
            using var fixture = new Fixture();
            var action = fixture.Button(fixture.Root.transform, "ActionButton");
            action.DimOnPress = true;
            fixture.Size(action, new Vector2(220, 90), fixedAnchors);
            var content = fixture.Content(action.transform);
            fixture.Protect();

            action.OnPointerEnter(fixture.Pointer);
            action.OnPointerDown(fixture.Pointer);
            Assert.That(content.canvasRenderer.GetColor().r, Is.LessThan(fixture.Tint.r),
                "A small button with stretch anchors and insets must retain its ordinary feedback.");
            Assert.That(action.KeepBrightnessOnPress, Is.False);
            action.OnPointerUp(fixture.Pointer);
            Assert.That(content.canvasRenderer.GetColor(), Is.EqualTo(fixture.Tint));
        }

        private sealed class Panel : UIPanelBase
        {
            public override string PrefabPath => "tests/panel";
            public Panel(GameObject root) => BindTo(root);
        }

        private sealed class Fixture : IDisposable
        {
            private readonly GameObject canvas = new GameObject("PanelCanvas", typeof(RectTransform), typeof(Canvas));
            private readonly GameObject events = new GameObject("PanelEvents", typeof(EventSystem));
            internal readonly GameObject Root;
            internal readonly PointerEventData Pointer;
            internal readonly Color Tint = new Color(.8f, .6f, .4f, .75f);

            internal Fixture()
            {
                Root = new GameObject("PanelRoot", typeof(RectTransform), typeof(BindingMap));
                Root.transform.SetParent(canvas.transform, false);
                var rect = (RectTransform)Root.transform;
                rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
                rect.sizeDelta = new Vector2(1920, 1080);
                Pointer = new PointerEventData(events.GetComponent<EventSystem>());
            }

            internal GameButton Button(Transform parent, string name)
            {
                var root = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(GameButton));
                root.transform.SetParent(parent, false);
                var button = root.GetComponent<GameButton>();
                button.targetGraphic = root.GetComponent<Image>();
                button.transition = Selectable.Transition.None;
                return button;
            }

            internal Image Content(Transform parent)
            {
                var image = new GameObject("ContentGraphic", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                image.transform.SetParent(parent, false);
                image.canvasRenderer.SetColor(Tint);
                return image;
            }

            internal void Size(GameButton button, Vector2 size, bool fixedAnchors)
            {
                var rect = (RectTransform)button.transform;
                rect.anchorMin = fixedAnchors ? Vector2.one * .5f : Vector2.zero;
                rect.anchorMax = fixedAnchors ? Vector2.one * .5f : Vector2.one;
                rect.sizeDelta = fixedAnchors ? size : size - ((RectTransform)rect.parent).rect.size;
                rect.anchoredPosition = Vector2.zero;
                Assert.That(Vector2.Distance(rect.rect.size, size), Is.LessThan(.001f));
            }

            internal void Protect() => new Panel(Root).UseContainerTransition();

            public void Dispose()
            {
                Object.DestroyImmediate(canvas);
                Object.DestroyImmediate(events);
            }
        }
    }
}
