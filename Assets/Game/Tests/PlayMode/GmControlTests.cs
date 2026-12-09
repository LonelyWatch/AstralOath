#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GmControlTests
    {
        static Type Control(string name)
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("AstralOath.Client.Common." + name)).FirstOrDefault(t => t != null);
            Assert.That(type, Is.Not.Null, name + " must provide the common GM interaction.");
            return type;
        }
        static void Call(object target, string method, params object[] args) => target.GetType().GetMethod(method).Invoke(target, args);
        static object View(string name, Transform parent)
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/" + name + ".prefab");
            Assert.That(prefab, Is.Not.Null, "The shared control must be an authored nested prefab.");
            return Activator.CreateInstance(Control(name), new object[] { Object.Instantiate(prefab, parent, false).GetComponent<BindingMap>() });
        }
        static GameButton Button(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(GameButton));
            go.transform.SetParent(parent, false);
            var button = go.GetComponent<GameButton>(); button.targetGraphic = go.GetComponent<Image>();
            var caption = new GameObject("Caption", typeof(RectTransform), typeof(GameText));
            caption.transform.SetParent(go.transform, false);
            caption.GetComponent<GameText>().raycastTarget = false;
            return button;
        }

        [UnityTest]
        public IEnumerator StepperPreservesTypingClampsCommitsAndStopsAtBounds()
        {
            var canvas = new GameObject("StepperCanvas", typeof(RectTransform), typeof(Canvas));
            var fieldObject = new GameObject("Value", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            fieldObject.transform.SetParent(canvas.transform, false);
            var field = fieldObject.GetComponent<TMP_InputField>();
            var style = Button(canvas.transform, "Style");
            using var scope = new BindingScope(CancellationToken.None);
            try
            {
                var type = Control("NumberStepperBinder");
                var control = View("NumberStepper", field.transform);
                var binder = Activator.CreateInstance(type, control, field, scope);
                Call(binder, "SetRange", 1, 10, 1);
                field.SetTextWithoutNotify("5");
                var minus = field.transform.Find("NumberStepper(Clone)/Decrease").GetComponent<GameButton>();
                var plus = field.transform.Find("NumberStepper(Clone)/Increase").GetComponent<GameButton>();
                plus.onClick.Invoke(); Assert.That(field.text, Is.EqualTo("6"));
                field.text = ""; Assert.That(field.text, Is.Empty, "Typing intermediate state remains available.");
                field.onEndEdit.Invoke(""); Assert.That(field.text, Is.EqualTo("1"));
                field.text = "99"; field.onEndEdit.Invoke("99"); Assert.That(field.text, Is.EqualTo("10"));
                Assert.That(plus.interactable, Is.False);
                minus.onClick.Invoke(); Assert.That(field.text, Is.EqualTo("9"));
                Call(binder, "SetRange", 2, 8, 2);
                Assert.That(field.text, Is.EqualTo("8"));
                minus.onClick.Invoke(); Assert.That(field.text, Is.EqualTo("6"));
                Call(binder, "SetRange", 2, 7, 2);
                Assert.That(plus.interactable, Is.False, "The final legal value is 6 when the upper bound 7 is not a multiple of the step.");
                field.interactable = false;
                plus.onClick.Invoke(); Assert.That(field.text, Is.EqualTo("6"), "No bypass of pending-request lock.");
                scope.Dispose();
                yield return null;
                field.interactable = true; plus.onClick.Invoke();
                Assert.That(field.text, Is.EqualTo("6"), "Closed scope removes both button actions.");
            }
            finally { Object.DestroyImmediate(canvas); }
        }

        [UnityTest]
        public IEnumerator DropdownOpensWithoutChangingAndChoosesDirectlyThenBlocksOutsideClick()
        {
            var canvas = new GameObject("DropdownCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(1440, 1080);
            var anchor = Button(canvas.transform, "Choice");
            var events = EventSystem.current ? null : new GameObject("DropdownEvents", typeof(EventSystem));
            ((RectTransform)anchor.transform).sizeDelta = new Vector2(240, 60);
            string selected = "b";
            using var scope = new BindingScope(CancellationToken.None);
            try
            {
                var type = Control("OptionDropdownBinder");
                var control = View("OptionDropdown", anchor.transform);
                var binder = Activator.CreateInstance(type, control, anchor, (RectTransform)canvas.transform, scope,
                    (Func<string[]>)(() => new[] { "a", "b", "c" }),
                    (Func<string, string>)(x => x.ToUpperInvariant()), (Func<string>)(() => selected), (Action<string>)(x => selected = x));
                anchor.onClick.Invoke(); yield return null;
                Assert.That(selected, Is.EqualTo("b"));
                var popup = canvas.transform.Find("DropdownOverlay"); Assert.That(popup, Is.Not.Null);
                var choices = popup.GetComponentsInChildren<GameButton>().Where(b => b.name.StartsWith("Option", StringComparison.Ordinal)).ToArray();
                Assert.That(choices, Has.Length.EqualTo(3));
                choices[2].onClick.Invoke(); yield return null;
                Assert.That(selected, Is.EqualTo("c")); Assert.That(canvas.transform.Find("DropdownOverlay"), Is.Null);
                anchor.onClick.Invoke(); yield return null;
                popup = canvas.transform.Find("DropdownOverlay");
                Assert.That(popup.GetComponent<Image>().raycastTarget, Is.True, "Outside catcher must block the page.");
                var pointer = new PointerEventData(EventSystem.current) { position = new Vector2(2, 2), button = PointerEventData.InputButton.Left };
                var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
                Assert.That(hits.Count, Is.GreaterThan(0));
                Assert.That(hits[0].gameObject, Is.EqualTo(popup.gameObject), "Actual raycast reaches the catcher before the page.");
                ExecuteEvents.Execute(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler); yield return null;
                Assert.That(selected, Is.EqualTo("c")); Assert.That(canvas.transform.Find("DropdownOverlay"), Is.Null);
                scope.Dispose(); anchor.onClick.Invoke(); yield return null;
                Assert.That(canvas.transform.Find("DropdownOverlay"), Is.Null);
            }
            finally { Object.DestroyImmediate(canvas); if (events) Object.DestroyImmediate(events); }
        }

        [UnityTest]
        public IEnumerator CancelledParentStopsOpenChoiceAndStepperBeforeScopeDisposal()
        {
            var canvas = new GameObject("CancelCanvas", typeof(RectTransform), typeof(Canvas));
            var fieldObject = new GameObject("Value", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            fieldObject.transform.SetParent(canvas.transform, false);
            var field = fieldObject.GetComponent<TMP_InputField>();
            var anchor = Button(canvas.transform, "Choice");
            using var parent = new CancellationTokenSource();
            using var scope = new BindingScope(parent.Token);
            string selected = "a";
            try
            {
                var stepper = Activator.CreateInstance(Control("NumberStepperBinder"), View("NumberStepper", field.transform), field, scope);
                Call(stepper, "SetRange", 1, 10, 1); field.SetTextWithoutNotify("5");
                var dropdown = Activator.CreateInstance(Control("OptionDropdownBinder"), View("OptionDropdown", anchor.transform), anchor,
                    (RectTransform)canvas.transform, scope, (Func<string[]>)(() => new[] { "a", "b" }),
                    (Func<string, string>)(value => value), (Func<string>)(() => selected), (Action<string>)(value => selected = value));
                anchor.onClick.Invoke(); yield return null;
                var popup = canvas.transform.Find("DropdownOverlay");
                Assert.That(popup, Is.Not.Null);
                parent.Cancel(); // The owner may dispose its cleanup scope on a later continuation.
                popup.GetComponentsInChildren<GameButton>().Single(button => button.name == "Option1").onClick.Invoke();
                string selectedAfterCancel = selected;
                var plus = field.transform.Find("NumberStepper(Clone)/Increase").GetComponent<GameButton>();
                plus.onClick.Invoke();
                string clickedAfterCancel = field.text;
                field.SetTextWithoutNotify("99"); field.onEndEdit.Invoke("99");
                string endedAfterCancel = field.text;
                Call(dropdown, "Close"); anchor.onClick.Invoke(); yield return null;
                CollectionAssert.AreEqual(new[] { true, true, true, true }, new[]
                {
                    selectedAfterCancel == "a", clickedAfterCancel == "5", endedAfterCancel == "99",
                    canvas.transform.Find("DropdownOverlay") == null
                }, "Cancellation must stop option, step, EndEdit, and reopening before Dispose. Observed: " +
                    selectedAfterCancel + ", " + clickedAfterCancel + ", " + endedAfterCancel);
            }
            finally { scope.Dispose(); Object.DestroyImmediate(canvas); }
        }

        [UnityTest]
        public IEnumerator RestoringFocusMayDisposeTheScopeBeforeOptionChanged()
        {
            var canvas = new GameObject("FocusCanvas", typeof(RectTransform), typeof(Canvas));
            var events = EventSystem.current ? null : new GameObject("FocusEvents", typeof(EventSystem));
            var anchor = Button(canvas.transform, "Choice");
            using var scope = new BindingScope(CancellationToken.None);
            string selected = "a";
            try
            {
                var dropdown = Activator.CreateInstance(Control("OptionDropdownBinder"), View("OptionDropdown", anchor.transform), anchor,
                    (RectTransform)canvas.transform, scope, (Func<string[]>)(() => new[] { "a", "b" }),
                    (Func<string, string>)(value => value), (Func<string>)(() => selected), (Action<string>)(value => selected = value));
                EventSystem.current.SetSelectedGameObject(anchor.gameObject);
                anchor.onClick.Invoke(); yield return null;
                var popup = canvas.transform.Find("DropdownOverlay");
                var option = popup.GetComponentsInChildren<GameButton>().Single(button => button.name == "Option1");
                EventSystem.current.SetSelectedGameObject(option.gameObject);
                var trigger = anchor.gameObject.AddComponent<EventTrigger>();
                var restore = new EventTrigger.Entry { eventID = EventTriggerType.Select };
                restore.callback.AddListener(_ => scope.Dispose()); trigger.triggers.Add(restore);
                option.onClick.Invoke(); yield return null;
                Assert.That(scope.Token.IsCancellationRequested, Is.True);
                Assert.That(selected, Is.EqualTo("a"), "Focus restoration can close the owner before selection is committed.");
                Assert.That(canvas.transform.Find("DropdownOverlay"), Is.Null);
            }
            finally { scope.Dispose(); Object.DestroyImmediate(canvas); if (events) Object.DestroyImmediate(events); }
        }

        [UnityTest]
        public IEnumerator ForgeUsesLegalChoicesPreservesInputsAndRendersAtTwoAspectRatios()
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var labels = JObject.Parse(UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json").text)["rows"]
                .ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            var locale = new LocaleService(new Dictionary<string, IReadOnlyDictionary<string, string>> { ["zh-Hans"] = labels }, "zh-Hans", "ja", "ja");
            string output = Environment.GetEnvironmentVariable("ASTRAL_GM_CONTROL_QA") ?? Path.Combine(Directory.GetParent(Application.dataPath).FullName, ".artifacts/GmControls");
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1440, 1080) })
            {
                using var render = new AnchorRenderScope(size);
                using var scope = new BindingScope(CancellationToken.None);
                GameObject host = null;
                try
                {
                    host = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/FoundationDemo/Res/Prefab/DevelopmentGmWindow.prefab"), render.Root.transform, false);
                    var map = host.GetComponent<BindingMap>();
                    var view = new DevelopmentGmWindow(); typeof(UIBaseView).GetMethod("Attach", hidden).Invoke(view, new object[] { host });
                    var binder = new DevelopmentGmWindowBinder(view, null, null, locale, (_, key) => key, () => { }, () => System.Threading.Tasks.Task.CompletedTask);
                    var rules = JsonUtility.FromJson<GmForgeRules>(DevelopmentGmForgeChecks.Rules);
                    rules.tiers = rules.tiers.Concat(new[] { new GmForgeRules.Tier { itemLevel = 90, minEnhance = 15, maxEnhance = 15, stats = rules.tiers[0].stats } }).ToArray();
                    typeof(DevelopmentGmWindowBinder).GetField("snapshot", hidden).SetValue(binder, new GmSnapshot { forgeRules = rules });
                    typeof(DevelopmentGmWindowBinder).GetField("kind", hidden).SetValue(binder, "forgeEquipment");
                    foreach (string method in new[] { "BindGmControls", "BindForge" }) typeof(DevelopmentGmWindowBinder).GetMethod(method, hidden).Invoke(binder, new object[] { scope });
                    map.Require<GameObject>("panel").SetActive(true); map.Require<GameObject>("editor").SetActive(false); map.Require<GameObject>("forgePanel").SetActive(true);
                    map.Require<GameObject>("mailPanel").SetActive(false); map.Require<GameText>("report").gameObject.SetActive(false); map.Require<GameButton>("copy").gameObject.SetActive(false);
                    void Draw() => typeof(DevelopmentGmWindowBinder).GetMethod("DrawForge", hidden).Invoke(binder, null);
                    void Pick(string key, int index)
                    {
                        map.Require<GameButton>(key).onClick.Invoke();
                        map.Require<GameObject>("panel").transform.Find("DropdownOverlay").GetComponentsInChildren<GameButton>().Single(b => b.name == "Option" + index).onClick.Invoke();
                    }
                    Draw(); render.Layer(); Canvas.ForceUpdateCanvases(); yield return null;
                    map.Require<TMP_InputField>("forgeCount").text = "7";
                    Pick("forgeSet", 1);
                    Assert.That(map.Require<TMP_InputField>("forgeCount").text, Is.EqualTo("7"));
                    map.Require<GameButton>("forgeGrade").onClick.Invoke();
                    Assert.That((string)typeof(DevelopmentGmWindowBinder).GetField("forgeGrade", hidden).GetValue(binder), Is.EqualTo("epic"));
                    render.Layer(); Canvas.ForceUpdateCanvases(); yield return null;
                    var frame = new AnchorRenderScope.Frame { width = size.x, height = size.y, state = "GradeDropdown", crop = new Rect(0, 0, size.x, size.y) };
                    render.Capture(frame, output, null);
                    map.Require<GameObject>("panel").transform.Find("DropdownOverlay").GetComponent<GameButton>().onClick.Invoke();
                    Pick("forgeTier", 1);
                    Assert.That(map.Require<TMP_InputField>("forgeEnhance").text, Is.EqualTo("15"));
                    var enhance = map.Require<BindingMap>("forgeEnhanceControl");
                    Assert.That(enhance.Require<GameButton>("decrease").interactable, Is.False);
                    Assert.That(enhance.Require<GameButton>("increase").interactable, Is.False);
                    Assert.That(map.Require<TMP_InputField>("forgeCount").text, Is.EqualTo("7"));
                    map.Require<GameButton>("forgeSub0").onClick.Invoke();
                    var options = map.Require<GameObject>("panel").transform.Find("DropdownOverlay").GetComponentsInChildren<GameButton>().Where(b => b.name.StartsWith("Option", StringComparison.Ordinal)).ToArray();
                    Assert.That(options, Has.Length.EqualTo(1), "Other occupied stats and the main stat are excluded.");
                    options[0].onClick.Invoke();
                    var value = map.Require<TMP_InputField>("forgeCount"); value.text = "999"; value.onEndEdit.Invoke(value.text);
                    Assert.That(value.text, Is.EqualTo("10"));
                    render.Layer(); Canvas.ForceUpdateCanvases(); yield return null;
                    frame.state = "ForgeSteppers"; render.Capture(frame, output, null);
                }
                finally { scope.Dispose(); if (host) Object.DestroyImmediate(host); }
            }
        }
    }
}
#endif
