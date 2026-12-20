#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class QuantitySelectTests
    {
        const string Prefab = "Assets/Game/Common/Res/Prefab/QuantitySelect.prefab";
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => key switch
            {
                "common.quantity.minimum" => "最少", "common.quantity.minus" => "-1",
                "common.quantity.plus" => "+1", "common.quantity.maximum" => "最多",
                "common.quantity.count" => "{0}/{1}", _ => key
            };
        }

        [UnityTest]
        public IEnumerator SharedQuantityUsesRealDragAndClampedIntegerButtons()
        {
            var prefab = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(Prefab);
            Assert.That(prefab, Is.Not.Null, "The reusable quantity selector prefab is missing.");
            var canvas = new GameObject("QuantityCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var events = new GameObject("QuantityEvents", typeof(EventSystem));
            var scope = new BindingScope(default);
            GameObject root = null;
            try
            {
                root = Object.Instantiate(prefab, canvas.transform, false);
                root.SetActive(true);
                var map = root.GetComponent<BindingMap>();
                Assert.That(map, Is.Not.Null);
                var viewType = Type("QuantitySelect");
                var binderType = Type("QuantitySelectBinder");
                var view = Activator.CreateInstance(viewType, new object[] { map });
                Assert.That(((UIBaseView)view).Root, Is.SameAs(root), "The fixture must invoke the BindingMap constructor.");
                var changed = new List<int>();
                var binder = Activator.CreateInstance(binderType, view, new Labels(), scope, (Action<int>)changed.Add);
                void Range(int min, int max, int value) => binderType.GetMethod("SetRange").Invoke(binder, new object[] { min, max, value });
                int Value() => (int)binderType.GetProperty("Value").GetValue(binder);
                void Click(string key) => map.Require<GameButton>(key).onClick.Invoke();
                Range(1, 88, 1);
                Assert.That(Value(), Is.EqualTo(1));
                Assert.That(map.Require<GameText>("count").text, Is.EqualTo("1/88"));
                Assert.That(changed, Is.Empty, "Initial rendering must not mutate the consumer selection.");
                Click("minus");
                Assert.That(Value(), Is.EqualTo(1));
                Click("plus");
                Assert.That(Value(), Is.EqualTo(2));
                Click("maximum");
                Assert.That(Value(), Is.EqualTo(88));
                Click("plus");
                Assert.That(Value(), Is.EqualTo(88));
                Click("minimum");
                Assert.That(Value(), Is.EqualTo(1));
                Assert.That(changed, Is.EqualTo(new[] { 2, 88, 1 }));
                yield return null;
                Canvas.ForceUpdateCanvases();
                var slider = map.Require<Slider>("slider");
                Assert.That(slider.fillRect, Is.Not.Null);
                var fill = slider.fillRect.GetComponent<Image>();
                Assert.That(fill.fillAmount, Is.Zero);
                Assert.That(fill.raycastTarget, Is.False);
                Assert.That(slider.handleRect.rect.width, Is.GreaterThan(10));
                Assert.That(slider.handleRect.rect.height, Is.EqualTo(slider.handleRect.rect.width).Within(.001f),
                    "The rendered thumb must stay circular after Slider drives its anchors.");
                Assert.That(((RectTransform)slider.transform).rect.height, Is.EqualTo(52), "The drag target stays taller than the thumb.");
                var track = slider.handleRect.parent as RectTransform;
                Assert.That(track, Is.Not.Null);
                var bounds = new Vector3[4];
                track.GetWorldCorners(bounds);
                var pointer = new PointerEventData(events.GetComponent<EventSystem>())
                {
                    button = PointerEventData.InputButton.Left,
                    position = RectTransformUtility.WorldToScreenPoint(null, Vector3.Lerp(bounds[0], bounds[3], .75f))
                };
                slider.OnPointerDown(pointer);
                slider.OnDrag(pointer);
                slider.OnPointerUp(pointer);
                Assert.That(Value(), Is.EqualTo(66).Within(1), "A real UGUI track drag must select an integer near three quarters.");
                Assert.That(fill.fillAmount, Is.EqualTo((Value() - 1) / 87f).Within(.001f));
                Assert.That(map.Require<GameText>("count").text, Is.EqualTo(Value() + "/88"));
                Range(1, 4, 88);
                Assert.That(fill.fillAmount, Is.EqualTo(1));
                Assert.That(Value(), Is.EqualTo(4));
                Assert.That(map.Require<GameText>("count").text, Is.EqualTo("4/4"));
                Range(1, 1, 1);
                Assert.That(fill.fillAmount, Is.Zero);
                Click("plus"); Click("minus");
                Assert.That(Value(), Is.EqualTo(1));
                Assert.That(slider.interactable, Is.False);
                Range(0, 0, 0);
                Assert.That(map.Require<GameText>("count").text, Is.EqualTo("0/0"));
                Range(1, 88, 2);
                binderType.GetMethod("SetInteractable").Invoke(binder, new object[] { false });
                int count = changed.Count;
                Click("plus"); slider.value = 50;
                Assert.That(Value(), Is.EqualTo(2));
                Assert.That(changed.Count, Is.EqualTo(count));
                scope.Dispose();
                Click("maximum"); slider.value = 70;
                Assert.That(changed.Count, Is.EqualTo(count), "Closing the consumer must detach quantity listeners.");
            }
            finally
            {
                scope.Dispose();
                if (root) Object.DestroyImmediate(root);
                Object.DestroyImmediate(events);
                Object.DestroyImmediate(canvas);
            }
        }

        static Type Type(string name)
        {
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("AstralOath.Client.Common." + name)).FirstOrDefault(value => value != null);
            Assert.That(type, Is.Not.Null, "Missing shared quantity type " + name);
            return type;
        }
    }
}
#endif
