#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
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
    public sealed class RosterFilterTests
    {
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            readonly System.Collections.Generic.Dictionary<string,string> labels =
                Newtonsoft.Json.Linq.JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/arena-zh-hans.json").text)["rows"]
                    .ToDictionary(row=>(string)row["key"],row=>(string)row["text"]);
            public string Resolve(string key) => labels.TryGetValue(key,out var value)?value:key;
        }

        sealed class Surface : IDisposable
        {
            public readonly GameObject Root, Events;
            public readonly BindingMap Map;
            public readonly GameButton Toggle;
            public readonly BindingScope Scope = new BindingScope(CancellationToken.None);
            public readonly WindowCoordinator Windows;
            public readonly RosterFilterControls Controls;
            public int Refreshes;

            public Surface()
            {
                Root = new GameObject("FilterCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                Root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = Root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.matchWidthOrHeight = 1;
                Events = EventSystem.current ? null : new GameObject("FilterEvents", typeof(EventSystem), typeof(StandaloneInputModule));
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/HeroRosterFilter.prefab");
                Map = Object.Instantiate(prefab, Root.transform).GetComponent<BindingMap>();
                Map.gameObject.SetActive(false);
                var toggle = new GameObject("FilterToggle", typeof(RectTransform), typeof(Image), typeof(GameButton));
                toggle.transform.SetParent(Root.transform, false);
                Toggle = toggle.GetComponent<GameButton>();
                Toggle.targetGraphic = toggle.GetComponent<Image>();
                var caption = new GameObject("FilterCaption", typeof(RectTransform), typeof(GameText)).GetComponent<GameText>();
                caption.transform.SetParent(toggle.transform, false);
                caption.font = Map.Require<GameText>("sort_level_label").font;
                caption.fontSharedMaterial = caption.font.material;
                Windows = new WindowCoordinator(Scope.Token);
                Scope.Add(Windows.Dispose);
                Windows.ShowPageAsync(_ => Task.CompletedTask).GetAwaiter().GetResult();
                Controls = new RosterFilterControls(Map, Toggle, caption, new Labels(), Windows, () => Refreshes++,
                    "test/roster-filter", "level", new[] { "stars", "level", "name", "acquired", "power" });
                Controls.Bind(Scope);
            }

            public void Open() => Toggle.onClick.Invoke();
            public void Dispose()
            {
                Scope.Dispose();
                if (Root) Object.Destroy(Root);
                if (Events) Object.Destroy(Events);
            }
        }

        [UnityTest]
        public IEnumerator SourceFilterStatesHaveInspectableFrames()
        {
            using var surface=new Surface();
            surface.Open();yield return new WaitForSecondsRealtime(.35f);
            yield return MailPresentationTests.Frame(surface.Root,"filter-default",2464,1200,"ASTRAL_FILTER_CAPTURE_DIR");
            surface.Map.Require<GameButton>("showAbility").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
            yield return MailPresentationTests.Frame(surface.Root,"filter-ability",2464,1200,"ASTRAL_FILTER_CAPTURE_DIR");
            surface.Map.Require<GameButton>("showAbility").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
            surface.Map.Require<GameButton>("chooseSet").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
            yield return MailPresentationTests.Frame(surface.Root,"filter-sets",2464,1200,"ASTRAL_FILTER_CAPTURE_DIR");
            surface.Map.Require<GameButton>("chooseSet").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
            surface.Map.Require<GameButton>("show_general").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
            yield return MailPresentationTests.Frame(surface.Root,"filter-effects",2464,1200,"ASTRAL_FILTER_CAPTURE_DIR");
        }

        [UnityTest]
        public IEnumerator HideMaxHonorsAnInstanceCapAndKeepsDefaultArenaSixty()
        {
            using var surface = new Surface();
            surface.Open();
            yield return new WaitForSecondsRealtime(.35f);
            surface.Map.Require<GameButton>("hideMax").onClick.Invoke();
            var match = typeof(RosterFilterControls).GetMethod("Matches", new[] {
                typeof(string), typeof(string), typeof(int), typeof(int), typeof(string[]), typeof(int) });
            Assert.That(match, Is.Not.Null, "Home must supply the owned hero's current cap instead of silently using 60.");
            bool Matches(int level, int stars, int cap) => (bool)match.Invoke(surface.Controls,
                new object[] { "fire", "knight", level, stars, Array.Empty<string>(), cap });
            Assert.That(Matches(30, 3, 30), Is.False);
            Assert.That(Matches(29, 3, 30), Is.True);
            Assert.That(Matches(60, 6, 60), Is.False);
            Assert.That(Matches(59, 6, 60), Is.True);
            Assert.That(surface.Controls.Matches("fire", "knight", 30, 3, Array.Empty<string>()), Is.True,
                "Existing Arena callers retain their 60-level default when no owned cap is supplied.");
        }

        [UnityTest]
        public IEnumerator RealFilterButtonsKeepStateAcrossReopenAndReleaseTheirListeners()
        {
            using var surface = new Surface();
            surface.Open();
            yield return new WaitForSecondsRealtime(.35f);
            var choices = surface.Map.Require<BindingMap>("element").Require<RectTransform>("options");
            var fire = choices.Cast<Transform>().Single(child => NodeLabel.Original(child.name) == "fire").GetComponent<BindingMap>();
            fire.Require<GameButton>("button").onClick.Invoke();
            Assert.That(surface.Controls.Matches("fire", "knight", 1, 3, Array.Empty<string>()), Is.True);
            Assert.That(surface.Controls.Matches("ice", "knight", 1, 3, Array.Empty<string>()), Is.False);
            surface.Map.Require<GameButton>("showAbility").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            surface.Map.Require<GameButton>("sort_power").onClick.Invoke();
            Assert.That(surface.Controls.Sort, Is.EqualTo("power"));
            Assert.That(surface.Controls.Ascending, Is.False);
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(surface.Map.gameObject.activeInHierarchy,Is.False,"The native ability choice closes its overlay.");
            surface.Open();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(surface.Map.gameObject.activeInHierarchy,Is.True,"Use the actual toggle to reopen before selecting another ability direction.");
            surface.Map.Require<GameButton>("showAbility").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            surface.Map.Require<GameButton>("sort_power").onClick.Invoke();
            Assert.That(surface.Controls.Ascending, Is.True);
            foreach (string key in new[] { "onlyLocked", "hideBond15", "sameGroup", "sort_bond", "sort_imprint" })
            {
                var button = surface.Map.Require<GameButton>(key);
                Assert.That(button.interactable, Is.False, key);
                int before = surface.Refreshes;
                button.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                Assert.That(surface.Refreshes, Is.EqualTo(before), "Disabled account options must not mutate the actual filter.");
            }
            surface.Controls.Close();
            yield return new WaitForSecondsRealtime(.35f);
            surface.Open();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(surface.Controls.Matches("ice", "knight", 1, 3, Array.Empty<string>()), Is.False);
            int changed = surface.Refreshes;
            surface.Map.Require<GameButton>("compact").onClick.Invoke();
            Assert.That(surface.Controls.Compact, Is.True);
            Assert.That(surface.Refreshes, Is.EqualTo(changed + 1), "Reopening must not duplicate scoped listeners.");
            surface.Scope.Dispose();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(surface.Map.gameObject.activeSelf, Is.False);
            changed = surface.Refreshes;
            surface.Map.Require<GameButton>("compact").onClick.Invoke();
            Assert.That(surface.Refreshes, Is.EqualTo(changed));
        }

        [UnityTest]
        public IEnumerator ClickingThePanelInteriorDoesNotDismissItsOverlay()
        {
            using var surface = new Surface();
            surface.Open();
            yield return new WaitForSecondsRealtime(.35f);
            Canvas.ForceUpdateCanvases();
            var rect = surface.Map.Require<RectTransform>("panel");
            var local = new Vector2(rect.rect.x + rect.rect.width * .74f, rect.rect.y + rect.rect.height * .73f);
            var pointer = new PointerEventData(EventSystem.current) {
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(local)) };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.That(hits, Is.Not.Empty);
            ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
            Assert.That(surface.Windows.IsOverlayOpen("test/roster-filter"), Is.True);
            surface.Map.Require<GameButton>("close").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(surface.Map.gameObject.activeSelf, Is.False);
        }
    }
}
#endif
