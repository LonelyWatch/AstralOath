using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ButtonDisableLife
    {
        [UnityTest]
        public IEnumerator TmpAtlasPageInheritingDisabledColorReturnsToOriginalInk()
        {
            using var f = new Fixture();
            var original = f.Label.canvasRenderer.GetColor();
            f.Button.interactable = false;
            var reference = new MaterialReference(1, f.Label.font, null, f.Label.fontSharedMaterial, 0);
            var submesh = TMP_SubMeshUI.AddSubTextObject(f.Label, reference);
            // TMP 3.0.7 copies the parent renderer colour to each atlas page after generating a line.
            var inherited = f.Label.canvasRenderer.GetColor();
            submesh.canvasRenderer.SetColor(inherited);
            Canvas.ForceUpdateCanvases();
            yield return null;
            Assert.That(submesh.canvasRenderer.GetColor(), Is.EqualTo(inherited));
            f.Button.interactable = true;
            Assert.That(submesh.canvasRenderer.GetColor(), Is.EqualTo(original));
        }

        [UnityTest]
        public IEnumerator LateTmpSubmeshDimsOnceAndRestoresAcrossPoolAndDestroy()
        {
            using var f=new Fixture();f.Button.interactable=false;
            Assert.That(f.Label.font,Is.Not.Null);
            var reference=new MaterialReference(1,f.Label.font,null,f.Label.fontSharedMaterial,0);
            var submesh=TMP_SubMeshUI.AddSubTextObject(f.Label,reference);
            var original=new Color(.68f,.57f,.43f,.65f);
            submesh.canvasRenderer.SetColor(original);
            yield return null;Canvas.ForceUpdateCanvases();
            var dim=submesh.canvasRenderer.GetColor();
            Assert.That(dim.r,Is.LessThan(original.r*.9f),"TMP creates fallback/atlas graphics after the business state was already disabled.");
            Assert.That(dim.a,Is.EqualTo(original.a).Within(.005f));
            yield return null;Canvas.ForceUpdateCanvases();Canvas.ForceUpdateCanvases();
            Assert.That(submesh.canvasRenderer.GetColor(),Is.EqualTo(dim),"Render callbacks must never multiply an existing graphic again.");
            f.Button.interactable=true;
            Assert.That(submesh.canvasRenderer.GetColor(),Is.EqualTo(original));
            f.Button.interactable=false;
            Assert.That(submesh.canvasRenderer.GetColor(),Is.EqualTo(dim));
            f.Root.SetActive(false);
            Assert.That(submesh.canvasRenderer.GetColor(),Is.EqualTo(original));
            f.Root.SetActive(true);yield return null;Canvas.ForceUpdateCanvases();
            Assert.That(submesh.canvasRenderer.GetColor(),Is.EqualTo(dim));
            Object.Destroy(submesh.gameObject);yield return null;
            Canvas.ForceUpdateCanvases();f.Button.interactable=true;f.AssertNeutral();
        }

        [UnityTest]
        public IEnumerator CanvasGroupInputGateDoesNotAddBusinessDimming()
        {
            using var f=new Fixture(Selectable.Transition.ColorTint);
            var gate=f.Canvas.AddComponent<CanvasGroup>();gate.alpha=.35f;
            gate.interactable=false;
            yield return null;
            Assert.That(f.Button.interactable,Is.True);
            Assert.That(f.Button.IsInteractable(),Is.False);
            f.AssertNeutral();
            f.Button.interactable=false;
            f.AssertDim();var dim=f.Label.canvasRenderer.GetColor();
            gate.interactable=true;yield return null;
            Assert.That(f.Label.canvasRenderer.GetColor(),Is.EqualTo(dim));
            f.Button.interactable=true;f.AssertNeutral();
            Assert.That(gate.alpha,Is.EqualTo(.35f));
        }

        [UnityTest]
        public IEnumerator DisableDuringPressUsesOneDisabledTintAndReleaseRestoresAuthoring()
        {
            using var f=new Fixture();using var baseline=new Fixture();
            f.Button.DimOnPress=true;
            baseline.Button.interactable=false;
            var disabled=baseline.Label.canvasRenderer.GetColor();
            var events=new GameObject("PressEvents",typeof(EventSystem));
            try
            {
                var pointer=new PointerEventData(events.GetComponent<EventSystem>());
                f.Button.OnPointerEnter(pointer);f.Button.OnPointerDown(pointer);
                f.Button.interactable=false;
                Assert.That(f.Label.canvasRenderer.GetColor(),Is.EqualTo(disabled),"Pressed RGB must be restored before availability tint is applied.");
                f.AssertDim();
                f.Button.OnPointerUp(pointer);
                Assert.That(f.Label.canvasRenderer.GetColor(),Is.EqualTo(disabled));
                f.Button.interactable=true;f.AssertNeutral();
                yield return null;
            }
            finally{Object.Destroy(events);}
        }

        [UnityTest]
        public IEnumerator AsyncBusyAndEnabledAfterStayDimUntilTheBindingReleases()
        {
            using var f=new Fixture();using var owner=new BindingScope(default);
            var pending=new TaskCompletionSource<bool>();int calls=0;
            try
            {
                f.Button.Bind(owner,_=>{calls++;return pending.Task;},()=>false);
                f.Button.onClick.Invoke();f.Button.onClick.Invoke();
                Assert.That(calls,Is.EqualTo(1));f.AssertDim();
                var dim=f.Label.canvasRenderer.GetColor();
                pending.SetResult(true);yield return null;
                Assert.That(f.Button.interactable,Is.False);
                Assert.That(f.Label.canvasRenderer.GetColor(),Is.EqualTo(dim));
                owner.Dispose();f.AssertNeutral();
            }
            finally{pending.TrySetResult(true);}
        }

        [UnityTest]
        public IEnumerator BusinessDisabledPoolRestoresThenReappliesExactlyOnce()
        {
            using var f=new Fixture();f.Button.interactable=false;f.AssertDim();
            var disabled=f.Label.canvasRenderer.GetColor();
            for(int i=0;i<3;i++)
            {
                f.Root.SetActive(false);f.AssertNeutral();
                Assert.That(f.Button.interactable,Is.False);
                f.Root.SetActive(true);yield return null;
                Assert.That(f.Label.canvasRenderer.GetColor(),Is.EqualTo(disabled));
            }
            f.Button.enabled=false;f.AssertNeutral();
            f.Button.enabled=true;f.AssertDim();
            f.Button.interactable=true;f.AssertNeutral();
        }

        [UnityTest]
        public IEnumerator PoolRebindAndLateCompletionDoNotLeakOrStackDisabledTint()
        {
            using var f=new Fixture();using var owner=new BindingScope(default);
            var old=new TaskCompletionSource<bool>();var next=new TaskCompletionSource<bool>();
            CancellationToken cancelled=default;
            try
            {
                f.Button.Bind(owner,token=>{cancelled=token;return old.Task;});
                f.Button.onClick.Invoke();f.AssertDim();
                f.Root.SetActive(false);
                Assert.That(cancelled.IsCancellationRequested,Is.True);f.AssertNeutral();
                f.Root.SetActive(true);f.AssertNeutral();
                f.Button.Bind(owner,_=>next.Task);f.Button.onClick.Invoke();f.AssertDim();
                var dim=f.Label.canvasRenderer.GetColor();
                old.SetResult(true);yield return null;
                Assert.That(f.Button.interactable,Is.False);
                Assert.That(f.Label.canvasRenderer.GetColor(),Is.EqualTo(dim),"The old handler must not restore a new binding's tint.");
                next.SetResult(true);yield return null;f.AssertNeutral();
                f.Root.SetActive(false);f.Root.SetActive(true);f.AssertNeutral();
            }
            finally{old.TrySetResult(true);next.TrySetResult(true);}
        }

        [UnityTest]
        public IEnumerator LargeDismissKeepsBrightnessOnPressAndInputGate()
        {
            using var f=new Fixture();f.Button.DimOnPress=true;f.Button.KeepBrightnessOnPress=true;
            var events=new GameObject("DismissEvents",typeof(EventSystem));
            try
            {
                var pointer=new PointerEventData(events.GetComponent<EventSystem>());
                f.Button.OnPointerEnter(pointer);f.Button.OnPointerDown(pointer);f.AssertNeutral();
                f.Button.OnPointerUp(pointer);f.AssertNeutral();
                f.Canvas.AddComponent<CanvasGroup>().interactable=false;yield return null;
                f.AssertNeutral();
            }
            finally{Object.Destroy(events);}
        }

        [UnityTest]
        public IEnumerator InspectionLocksClicksWithoutFlashingThePortraitOrDescendants()
        {
            using var f = new Fixture(Selectable.Transition.ColorTint);
            using var owner = new BindingScope(CancellationToken.None);
            var pending = new TaskCompletionSource<bool>();
            int calls = 0;
            f.Button.KeepBrightnessOnPress = true;
            f.Button.Bind(owner, _ => { calls++; return pending.Task; }, () => false);
            f.Button.onClick.Invoke();
            f.Button.onClick.Invoke();
            Assert.AreEqual(1, calls);
            Assert.False(f.Button.IsInteractable());
            f.AssertNeutral();
            yield return null;
            f.AssertNeutral();
            pending.SetResult(true);
            yield return null;
            f.AssertDim();
        }

        private sealed class Fixture : IDisposable
        {
            public readonly GameObject Canvas=new GameObject("DisableCanvas",typeof(RectTransform),typeof(Canvas));
            public readonly GameObject Root;
            public readonly GameButton Button;
            public readonly GameText Label;
            private readonly Image icon;
            private readonly Color labelTint=new Color(.8f,.6f,.4f,.75f);
            private readonly Color iconTint=new Color(.6f,.8f,.3f,.55f);
            public Fixture(Selectable.Transition transition=Selectable.Transition.None)
            {
                Root=new GameObject("Action",typeof(RectTransform),typeof(Image),typeof(GameButton));
                Root.transform.SetParent(Canvas.transform,false);
                Button=Root.GetComponent<GameButton>();Button.targetGraphic=Root.GetComponent<Image>();
                Button.transition=transition;
                var colors=Button.colors;colors.fadeDuration=0;Button.colors=colors;
                Label=new GameObject("PriceLabel",typeof(RectTransform),typeof(GameText)).GetComponent<GameText>();
                Label.transform.SetParent(Root.transform,false);
                icon=new GameObject("CostIcon",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
                icon.transform.SetParent(Root.transform,false);
                Label.canvasRenderer.SetColor(labelTint);icon.canvasRenderer.SetColor(iconTint);
            }
            public void AssertDim()
            {
                Assert.That(Button.image.canvasRenderer.GetColor().r,Is.LessThan(.9f));
                Assert.That(Label.canvasRenderer.GetColor().r,Is.LessThan(labelTint.r*.9f));
                Assert.That(icon.canvasRenderer.GetColor().g,Is.LessThan(iconTint.g*.9f));
                Assert.That(Label.canvasRenderer.GetColor().a,Is.EqualTo(labelTint.a).Within(.005f));
            }
            public void AssertNeutral()
            {
                Assert.That(Button.image.canvasRenderer.GetColor(),Is.EqualTo(Color.white));
                Assert.That(Label.canvasRenderer.GetColor(),Is.EqualTo(labelTint));
                Assert.That(icon.canvasRenderer.GetColor(),Is.EqualTo(iconTint));
            }
            public void Dispose()=>Object.DestroyImmediate(Canvas);
        }
    }
}
