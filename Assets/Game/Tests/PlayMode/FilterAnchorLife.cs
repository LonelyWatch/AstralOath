#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class FilterAnchorLife
    {
        const string FilterPath = "Assets/Game/Modules/Arena/Res/Prefab/HeroRosterFilter.prefab";
        [Serializable] sealed class Node
        {
            public string path, sprite, material, text;
            public Color color, rendererColor;
            public Vector2[] corners;
        }
        [Serializable] sealed class Frame
        {
            public int width, height, refreshes;
            public string group, state, image;
            public float meanPixelDifference;
            public Rect crop;
            public List<Node> nodes = new List<Node>();
        }
        [Serializable] sealed class Receipt
        {
            public string phase, prefabGuid;
            public string method = "Actual saved shared filter and scoped RosterFilterControls callbacks in a controlled Canvas; four aspect ratios, selected/disabled rows, and actual scroll. This is not a full Home/Tower/native page capture. Six saved instances are checked separately in FilterAnchorTests.";
            public List<Frame> frames = new List<Frame>();
        }
        sealed class Texts : ILocaleService
        {
            readonly Dictionary<string, string> rows = Newtonsoft.Json.Linq.JObject.Parse(
                AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json").text)["rows"]
                .ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => rows.TryGetValue(key, out string value) ? value : key;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator ActualEffectButtonsKeepRecordedBoundsPixelsSelectionAndScrollAtFourRatios()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FilterPath);
            var map = prefab.GetComponent<BindingMap>();
            var first = map.Require<BindingMap>("enhance").Require<RectTransform>("options").GetChild(0)
                .GetComponent<BindingMap>().Require<Image>("check").rectTransform;
            bool converted = Centered(first);
            string folder = Environment.GetEnvironmentVariable("ASTRAL_FILTER_ANCHOR_QA");
            if (string.IsNullOrWhiteSpace(folder)) folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/filter-anchor-review/Render"));
            Receipt before = null;
            if (converted)
            {
                string baseline = Path.Combine(folder, "Before", "Rects.json");
                Assert.That(File.Exists(baseline), Is.True, "Keep the actual fractional-anchor Before receipt and PNGs.");
                before = JsonUtility.FromJson<Receipt>(File.ReadAllText(baseline));
            }
            string output = Path.Combine(folder, converted ? "After" : "Before");
            Directory.CreateDirectory(output);
            var receipt = new Receipt { phase = converted ? "AfterFixedCells" : "BeforeFractionalCells", prefabGuid = AssetDatabase.AssetPathToGUID(FilterPath) };
            bool canonical = true;
            try
            {
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(2464, 1200), new Vector2Int(3440, 1440), new Vector2Int(1280, 1024) })
                {
                    GameObject root = null, cameraObject = null, events = null;
                    RenderTexture target = null;
                    using var scope = new BindingScope(CancellationToken.None);
                    try
                    {
                        target = RenderTexture.GetTemporary(size.x, size.y, 24, RenderTextureFormat.ARGB32);
                        cameraObject = new GameObject("FilterCamera", typeof(Camera));
                        var camera = cameraObject.GetComponent<Camera>();
                        camera.targetTexture = target; camera.clearFlags = CameraClearFlags.SolidColor;
                        camera.backgroundColor = new Color32(10, 18, 32, 255); camera.cullingMask = 1 << 31;
                        camera.nearClipPlane = .1f; camera.farClipPlane = 10;
                        root = new GameObject("FilterCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
                        var canvas = root.GetComponent<Canvas>();
                        canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                        canvas.scaleFactor = size.y / 1080f;
                        if (!EventSystem.current) events = new GameObject("FilterEvents", typeof(EventSystem), typeof(StandaloneInputModule));
                        var filter = Object.Instantiate(prefab, root.transform, false).GetComponent<BindingMap>();
                        filter.gameObject.SetActive(false);
                        var toggleObject = new GameObject("FilterToggle", typeof(RectTransform), typeof(Image), typeof(GameButton));
                        toggleObject.transform.SetParent(root.transform, false);
                        var toggle = toggleObject.GetComponent<GameButton>(); toggle.targetGraphic = toggleObject.GetComponent<Image>();
                        var caption = new GameObject("FilterCaption", typeof(RectTransform), typeof(GameText)).GetComponent<GameText>();
                        caption.transform.SetParent(toggle.transform, false); caption.font = filter.Require<GameText>("sort_level_label").font;
                        caption.fontSharedMaterial = caption.font.material;
                        int refreshes = 0;
                        var windows = new WindowCoordinator(scope.Token); scope.Add(windows.Dispose);
                        windows.ShowPageAsync(_ => Task.CompletedTask).GetAwaiter().GetResult();
                        var controls = new RosterFilterControls(filter, toggle, caption, new Texts(), windows, () => refreshes++,
                            "test/filter-anchors", "level", new[] { "stars", "level", "name", "acquired", "power" });
                        controls.Bind(scope); toggle.onClick.Invoke(); yield return new WaitForSecondsRealtime(.35f);
                        foreach (string group in new[] { "enhance", "weaken", "general" })
                        {
                            filter.Require<GameButton>("show_" + group).onClick.Invoke();
                            yield return new WaitForSecondsRealtime(.35f);
                            var content = filter.Require<BindingMap>(group).Require<RectTransform>("options");
                            var scroll = content.GetComponentInParent<ScrollRect>();
                            Assert.That(scroll, Is.Not.Null); scroll.inertia = false; scroll.velocity = Vector2.zero;
                            LayoutRebuilder.ForceRebuildLayoutImmediate(content); scroll.verticalNormalizedPosition = 1;
                            Canvas.ForceUpdateCanvases(); yield return null;
                            foreach (Transform child in content)
                            {
                                var choice = child.GetComponent<BindingMap>();
                                foreach (string part in new[] { "Effect checkbox", "Effect checkmark", "Filter choice icon" })
                                { var rect = child.Find(NodeLabel.Path(part)); if (rect) canonical &= Centered((RectTransform)rect); }
                                if (group == "general") canonical &= Centered(choice.Require<GameText>("label").rectTransform);
                                if (child.gameObject.activeInHierarchy)
                                    Assert.That(Vector2.Distance(((RectTransform)child).rect.size, content.GetComponent<GridLayoutGroup>().cellSize), Is.LessThan(.005f));
                            }
                            var popup = (RectTransform)filter.Require<GameObject>("effectList").transform;
                            SaveFrame("Default");
                            var choices = content.Cast<Transform>().Where(child => child.gameObject.activeSelf).Select(child => child.GetComponent<BindingMap>()).ToArray();
                            var selected = choices.First(choice => choice.Require<GameButton>("button").interactable);
                            int oldRefreshes = refreshes;
                            selected.Require<GameButton>("button").onClick.Invoke();
                            Assert.That(refreshes, Is.EqualTo(oldRefreshes + 1));
                            Assert.That(selected.Require<Image>("check").enabled, Is.True);
                            Assert.That(selected.Require<Image>("on").enabled, Is.True);
                            var unavailable = choices.First(choice => !choice.Require<GameButton>("button").interactable);
                            oldRefreshes = refreshes;
                            unavailable.Require<GameButton>("button").OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                            Assert.That(refreshes, Is.EqualTo(oldRefreshes), "A disabled original slot must not change filtering.");
                            Assert.That(unavailable.Require<Image>("check").enabled, Is.False);
                            yield return null; Canvas.ForceUpdateCanvases(); SaveFrame("Selected");
                            scroll.verticalNormalizedPosition = 0; Canvas.ForceUpdateCanvases(); yield return null;
                            SaveFrame("Bottom");
                            Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(0).Within(.001f));
                            filter.Require<GameButton>("resetEffects").onClick.Invoke();
                            Assert.That(selected.Require<Image>("check").enabled, Is.False);

                            void SaveFrame(string state)
                            {
                                foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 31;
                                Canvas.ForceUpdateCanvases();
                                var row = new Frame { width = size.x, height = size.y, group = group, state = state, refreshes = refreshes };
                                row.image = Path.Combine(output, char.ToUpperInvariant(group[0]) + state.Substring(0, 1) + size.x + "X" + size.y + ".png");
                                foreach (var graphic in popup.GetComponentsInChildren<Graphic>(true).Where(value => value.enabled && value.gameObject.activeInHierarchy))
                                    row.nodes.Add(new Node {
                                        path = RelativePath(graphic.transform, popup), corners = Corners(graphic.rectTransform, camera),
                                        color = graphic.color, rendererColor = graphic.canvasRenderer.GetColor(), material = graphic.material ? graphic.material.name : "",
                                        sprite = graphic is Image image && image.sprite ? image.sprite.name : "",
                                        text = graphic is GameText text ? text.text : ""
                                    });
                                var prior = converted ? before.frames.Find(value => value.width == size.x && value.height == size.y && value.group == group && value.state == state) : null;
                                if (converted) Assert.That(prior, Is.Not.Null);
                                row.crop = prior != null ? prior.crop : Crop(Corners(popup, camera), size);
                                receipt.frames.Add(row);
                                var pixels = Capture(camera, target, row.crop);
                                try
                                {
                                    File.WriteAllBytes(row.image, pixels.EncodeToPNG());
                                    if (prior == null) return;
                                    Assert.That(row.nodes.Count, Is.EqualTo(prior.nodes.Count));
                                    foreach (var node in row.nodes)
                                    {
                                        var old = prior.nodes.Find(value => value.path == node.path); Assert.That(old, Is.Not.Null, node.path);
                                        Assert.That(node.sprite, Is.EqualTo(old.sprite), node.path); Assert.That(node.material, Is.EqualTo(old.material), node.path);
                                        Assert.That(node.text, Is.EqualTo(old.text), node.path); Assert.That(node.color, Is.EqualTo(old.color), node.path);
                                        Assert.That(node.rendererColor, Is.EqualTo(old.rendererColor), node.path);
                                        for (int i = 0; i < 4; i++) Assert.That(Vector2.Distance(node.corners[i], old.corners[i]), Is.LessThanOrEqualTo(.5f), node.path);
                                    }
                                    var oldPixels = new Texture2D(2, 2, TextureFormat.RGB24, false);
                                    try
                                    {
                                        Assert.That(oldPixels.LoadImage(File.ReadAllBytes(prior.image)), Is.True);
                                        Assert.That(oldPixels.width, Is.EqualTo(pixels.width)); Assert.That(oldPixels.height, Is.EqualTo(pixels.height));
                                        var a = oldPixels.GetPixels32(); var b = pixels.GetPixels32(); double delta = 0;
                                        for (int i = 0; i < a.Length; i++) delta += Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
                                        row.meanPixelDifference = (float)(delta / (a.Length * 3));
                                        Assert.That(row.meanPixelDifference, Is.LessThanOrEqualTo(1.5f));
                                    }
                                    finally { Object.DestroyImmediate(oldPixels); }
                                }
                                finally { Object.DestroyImmediate(pixels); }
                            }
                        }
                        controls.Close(); yield return new WaitForSecondsRealtime(.35f);
                        Assert.That(filter.gameObject.activeSelf, Is.False);
                    }
                    finally
                    {
                        scope.Dispose();
                        if (root) Object.DestroyImmediate(root); if (events) Object.DestroyImmediate(events);
                        if (cameraObject) { cameraObject.GetComponent<Camera>().targetTexture = null; Object.DestroyImmediate(cameraObject); }
                        if (target) RenderTexture.ReleaseTemporary(target);
                    }
                }
            }
            finally { File.WriteAllText(Path.Combine(output, "Rects.json"), JsonUtility.ToJson(receipt, true)); }
            Assert.That(receipt.frames.Count, Is.EqualTo(36));
            Assert.That(converted && canonical, Is.True, "Actual Before bounds/pixels were saved; fixed effect-cell graphics still encode their geometry in fractional anchors.");
        }

        static bool Centered(RectTransform rect) => rect.anchorMin == Vector2.one * .5f && rect.anchorMax == Vector2.one * .5f;
        static string RelativePath(Transform node, Transform parent) => node == parent ? "." : node.parent == parent ? node.name : RelativePath(node.parent, parent) + "/" + node.name;
        static Vector2[] Corners(RectTransform rect, Camera camera)
        { var points = new Vector3[4]; rect.GetWorldCorners(points); return points.Select(point => RectTransformUtility.WorldToScreenPoint(camera, point)).ToArray(); }
        static Rect Crop(Vector2[] corners, Vector2Int size)
        {
            int x = Mathf.Clamp(Mathf.FloorToInt(corners.Min(point => point.x)) - 4, 0, size.x - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt(corners.Min(point => point.y)) - 4, 0, size.y - 1);
            return new Rect(x, y, Mathf.Clamp(Mathf.CeilToInt(corners.Max(point => point.x)) + 4, x + 1, size.x) - x,
                Mathf.Clamp(Mathf.CeilToInt(corners.Max(point => point.y)) + 4, y + 1, size.y) - y);
        }
        static Texture2D Capture(Camera camera, RenderTexture target, Rect crop)
        {
            var previous = RenderTexture.active; var pixels = new Texture2D((int)crop.width, (int)crop.height, TextureFormat.RGB24, false);
            try { camera.Render(); RenderTexture.active = target; pixels.ReadPixels(crop, 0, 0); pixels.Apply(); return pixels; }
            finally { RenderTexture.active = previous; }
        }
    }
}
#endif
