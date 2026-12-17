#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
using System.Collections;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class PanelLifecycleTests
    {
        private sealed class TestPanel : UIPanelBase
        {
            public override string PrefabPath => "tests/panel";
            public TestPanel(GameObject root) => BindTo(root);
        }

        [UnityTest]
        public IEnumerator TypedViewsFadeOnShowAndHideUnlessTheirContainerOwnsTheTransition()
        {
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Typed panel"), typeof(RectTransform), typeof(BindingMap));
            try
            {
                var panel = new TestPanel(root);
                root.SetActive(false);
                panel.Show();
                var group = root.GetComponent<CanvasGroup>();
                Assert.That(group.alpha, Is.Zero);
                yield return new WaitForSecondsRealtime(.23f);
                Assert.That(group.alpha, Is.EqualTo(1f));
                panel.Hide();
                Assert.That(root.activeSelf && !group.interactable);
                yield return new WaitForSecondsRealtime(.22f);
                Assert.That(root.activeSelf, Is.False);
                // An independently loaded view inside a portal has one opacity owner.
                var hosted = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Hosted content"), typeof(RectTransform), typeof(BindingMap));
                hosted.transform.SetParent(root.transform, false);
                var content = new TestPanel(hosted);
                content.UseContainerTransition();
                content.Show();
                Assert.That(hosted.GetComponent<CanvasGroup>(), Is.Null);
                content.Hide();
                Assert.That(hosted.activeSelf, Is.False);
            }
            finally { Object.Destroy(root); }
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator HoldingTheShippedImprintSurfaceKeepsTheCardAndItsTextBright()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var source=prefab.GetComponent<BindingMap>().Require<BindingMap>("growth").Require<GameObject>("imprintModal");
            var canvas=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Imprint canvas"),typeof(Canvas));
            var input=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Input"),typeof(EventSystem));
            using var page=new BindingScope(default);
            try
            {
                var root=Object.Instantiate(source,canvas.transform,false);
                var panels=new UIPanelBase.Panels(page.Token);
                var opening=panels.SetVisibleAsync(root,true);
                yield return new WaitUntil(()=>opening.IsCompleted);
                Canvas.ForceUpdateCanvases();
                var button=root.GetComponent<GameButton>();
                var plate=root.transform.GetChild(0).GetComponent<Image>();
                var title=root.GetComponentInChildren<GameText>();
                Assert.That(plate && title);
                var plateTint=plate.canvasRenderer.GetColor();
                var textTint=title.canvasRenderer.GetColor();
                var press=new PointerEventData(input.GetComponent<EventSystem>());
                button.OnPointerDown(press);
                Assert.That(button.KeepBrightnessOnPress);
                Assert.That(plate.canvasRenderer.GetColor(),Is.EqualTo(plateTint));
                Assert.That(title.canvasRenderer.GetColor(),Is.EqualTo(textTint));
                button.OnPointerUp(press);
            }
            finally { Object.Destroy(canvas); Object.Destroy(input); }
        }
#endif

        [UnityTest]
        public IEnumerator HoldingAFullPanelDoesNotTintItsContentsOrChangeItsFade()
        {
            using var owner = new BindingScope(default);
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Canvas"), typeof(Canvas));
            var events = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Input"), typeof(EventSystem));
            try
            {
                var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Panel"), typeof(RectTransform), typeof(Image), typeof(GameButton));
                root.transform.SetParent(canvas.transform, false);
                ((RectTransform)root.transform).sizeDelta = new Vector2(1920, 1080);
                var label = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Contents"), typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                label.transform.SetParent(root.transform, false);
                var confirm = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Confirm"), typeof(RectTransform), typeof(Image), typeof(GameButton)).GetComponent<GameButton>();
                confirm.transform.SetParent(root.transform, false);
                ((RectTransform)confirm.transform).sizeDelta = new Vector2(220, 90);
                var card = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Inset panel"), typeof(RectTransform), typeof(Image), typeof(GameButton)).GetComponent<GameButton>();
                card.transform.SetParent(root.transform, false);
                var inset = (RectTransform)card.transform;
                inset.anchorMin = new Vector2(.13f,.04f);
                inset.anchorMax = new Vector2(.87f,.94f);
                card.transition = Selectable.Transition.None;
                label.transform.SetParent(card.transform, false);
                root.SetActive(false);
                var panels = new UIPanelBase.Panels(owner.Token);
                var opened = panels.SetVisibleAsync(root, true);
                var group = root.GetComponent<CanvasGroup>();
                Assert.That(group.alpha, Is.Zero);
                yield return new WaitForSecondsRealtime(.07f);
                Assert.That(group.alpha, Is.InRange(.001f,.999f));
                Assert.That(panels.SetVisibleAsync(root, true), Is.SameAs(opened));
                yield return new WaitUntil(() => opened.IsCompleted);
                var button = root.GetComponent<GameButton>();
                var held = new PointerEventData(events.GetComponent<EventSystem>());
                button.OnPointerDown(held);
                Assert.That(label.canvasRenderer.GetColor(), Is.EqualTo(Color.white));
                Assert.That(group.alpha, Is.EqualTo(1f));
                Assert.That(confirm.KeepBrightnessOnPress, Is.False);
                Assert.That(card.KeepBrightnessOnPress, Is.True);
                card.OnPointerDown(held);
                Assert.That(label.canvasRenderer.GetColor(), Is.EqualTo(Color.white));
                card.OnPointerUp(held);
                button.OnPointerUp(held);
                var closing = panels.SetVisibleAsync(root, false);
                Assert.That(group.interactable, Is.False);
                Assert.That(group.blocksRaycasts, Is.True);
                Assert.That(root.activeSelf, Is.True);
                yield return new WaitUntil(() => closing.IsCompleted);
                Assert.That(root.activeSelf, Is.False);
            }
            finally
            {
                Object.Destroy(canvas);
                Object.Destroy(events);
            }
        }

        [UnityTest]
        public IEnumerator ScopedPanelStillDrawsIntermediateFramesAfterLayoutStalls()
        {
            using var owner = new BindingScope(default);
            var root = new GameObject("Panel", typeof(RectTransform), typeof(CanvasGroup));
            try
            {
                var panels = new UIPanelBase.Panels(owner.Token);
                var layer = root.GetComponent<CanvasGroup>();
                var show = panels.SetVisibleAsync(root, true);
                // Simulate a slow first layout, longer than the entire entrance.
                System.Threading.Thread.Sleep(210);
                for (int i = 0; i < 8 && layer.alpha == 0; i++) yield return null;
                Assert.That(layer.alpha, Is.InRange(.001f, .5f), "First rendered step cannot skip straight to full opacity.");
                float intermediate = layer.alpha;
                var hide = panels.SetVisibleAsync(root, false);
                Assert.That(layer.alpha, Is.EqualTo(intermediate));
                Assert.That(layer.interactable, Is.False);
                Assert.That(layer.blocksRaycasts, Is.True);
                yield return new WaitUntil(() => hide.IsCompleted && show.IsCompleted);
                Assert.That(show.Result, Is.False);
                Assert.That(hide.Result, Is.True);
                Assert.That(root.activeSelf, Is.False);
            }
            finally { Object.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator ClosingAnOldOpeningCannotDismissItsReplacement()
        {
            using var owner = new BindingScope(default);
            using var first = new BindingScope(owner.Token);
            using var next = new BindingScope(owner.Token);
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Reusable panel"), typeof(RectTransform));
            try
            {
                var panels = new UIPanelBase.Panels(owner.Token);
                panels.OpenScoped(root, first);
                panels.OpenScoped(root, next);
                first.Dispose();
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(root.activeSelf, Is.True);
                Assert.That(root.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1));
                next.Dispose();
                yield return new WaitForSecondsRealtime(.22f);
                Assert.That(root.activeSelf, Is.False);
            }
            finally { Object.Destroy(root); }
        }
    }
}
