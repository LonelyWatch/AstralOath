#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class QuantityLookTests
    {
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => key switch { "common.quantity.minimum" => "最少", "common.quantity.minus" => "-1",
                "common.quantity.plus" => "+1", "common.quantity.maximum" => "最多", "common.quantity.count" => "{0}/{1}", _ => key };
        }

        [UnityTest]
        public IEnumerator RealSharedInstancesKeepTheSourceThumbToTrackAndButtonRatios()
        {
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null));
            string output = Environment.GetEnvironmentVariable("ASTRAL_QUANTITY_LOOK");
            Assert.That(output, Is.Not.Null.And.Not.Empty); Assert.That(Path.GetFullPath(output).StartsWith("D:", StringComparison.OrdinalIgnoreCase), Is.True);
            string folder = Path.Combine(output, "Quantity" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(folder); var rows = new JArray(); var failures = new List<string>();
            const string sharedPath = "Assets/Game/Common/Res/Prefab/QuantitySelect.prefab";
            string sharedGuid = AssetDatabase.AssetPathToGUID(sharedPath); Assert.That(sharedGuid, Is.Not.Empty);
            string[] paths = { sharedPath, "Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab", "Assets/Game/Modules/Home/Res/Prefab/EquipmentEnhancement.prefab" };
            var ratios = new[] { new Vector2Int(1920, 1080), new Vector2Int(2464, 1200), new Vector2Int(3440, 1440), new Vector2Int(1280, 1024) };
            foreach (string path in paths)
            {
                var source = Assets.LoadAssetAtPath<GameObject>(path); Assert.That(source, Is.Not.Null);
                var sourceMap = source.GetComponent<BindingMap>();
                var quantity = path == sharedPath ? sourceMap : sourceMap.Require<BindingMap>("quantity");
                string actualGuid = path == sharedPath ? AssetDatabase.AssetPathToGUID(Assets.GetAssetPath(quantity)) :
                    AssetDatabase.AssetPathToGUID(Assets.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(quantity)));
                Assert.That(actualGuid, Is.EqualTo(sharedGuid), "Measure the actual nested consumer of the same shared source.");
                foreach (var ratio in ratios)
                {
                    var canvasObject = new GameObject("QuantityLookCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                    var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.planeDistance = 1;
                    var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1;
                    var cameraObject = new GameObject("QuantityLookCamera", typeof(Camera)); var camera = cameraObject.GetComponent<Camera>();
                    camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(9, 24, 40, 255); camera.cullingMask = 1 << 30;
                    var target = RenderTexture.GetTemporary(ratio.x, ratio.y, 24); camera.targetTexture = target; canvas.worldCamera = camera;
                    var scope = new BindingScope(default);
                    try
                    {
                        // Controlled component seam: clone each real resolved quantity instance,
                        // translate its center only. Keep its consumer size, scale and children.
                        var root = Object.Instantiate(quantity.gameObject, canvasObject.transform, false);
                        var rect = (RectTransform)root.transform; var originalSize = rect.sizeDelta; var originalScale = rect.localScale;
                        rect.anchoredPosition = Vector2.zero; root.SetActive(true); Layer(canvasObject.transform);
                        var map = root.GetComponent<BindingMap>();
                        foreach (var button in map.GetComponentsInChildren<GameButton>(true)) button.FeedbackSound = GameUiFeedback.Sound.Silent;
                        var binder = new QuantitySelectBinder(new QuantitySelect(map), new Labels(), scope, _ => { }); binder.SetRange(1, 88, 1);
                        Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases(); camera.Render();
                        var slider = map.Require<Slider>("slider"); var handle = slider.handleRect; var image = handle.GetComponent<Image>();
                        Assert.That(Hash(image.sprite), Is.EqualTo("2f9930f3cb5ac7ddd3b48181acb4642930f75ca51e658b5819dca816a07e1119"));
                        var track = slider.transform.Find("Track") as RectTransform; Assert.That(track, Is.Not.Null);
                        var min = (RectTransform)map.Require<GameButton>("minimum").transform;
                        var bounds = Screen(handle, camera); var buttonBounds = Screen(min, camera);
                        int x = Mathf.FloorToInt(bounds.xMin), y = Mathf.FloorToInt(bounds.yMin);
                        int width = Mathf.CeilToInt(bounds.xMax) - x, height = Mathf.CeilToInt(bounds.yMax) - y;
                        Assert.That(x >= 0 && y >= 0 && x + width <= target.width && y + height <= target.height, Is.True, "The render ROI must be valid before any visual assertion.");
                        var pixels = new Texture2D(width, height, TextureFormat.RGB24, false); var previous = RenderTexture.active;
                        int whiteWidth, whiteHeight, whiteArea;
                        try
                        {
                            RenderTexture.active = target; pixels.ReadPixels(new Rect(x, y, width, height), 0, 0); pixels.Apply();
                            var data = pixels.GetPixels32(); var points = new List<Vector2Int>();
                            for (int yy = 0; yy < height; yy++) for (int xx = 0; xx < width; xx++)
                            {
                                var p = data[yy * width + xx]; if (Math.Min(p.r, Math.Min(p.g, p.b)) > 200 && Math.Max(p.r, Math.Max(p.g, p.b)) - Math.Min(p.r, Math.Min(p.g, p.b)) < 25) points.Add(new Vector2Int(xx, yy));
                            }
                            Assert.That(points.Count, Is.GreaterThan(20), "Invalid black/hidden thumb fixture.");
                            whiteArea = points.Count; whiteWidth = points.Max(p => p.x) - points.Min(p => p.x) + 1; whiteHeight = points.Max(p => p.y) - points.Min(p => p.y) + 1;
                            File.WriteAllBytes(Path.Combine(folder, Path.GetFileNameWithoutExtension(path) + ratio.x + "x" + ratio.y + ".png"), pixels.EncodeToPNG());
                        }
                        finally { RenderTexture.active = previous; Object.DestroyImmediate(pixels); }
                        string key = Path.GetFileNameWithoutExtension(path) + ratio;
                        var buttons = new JArray();
                        foreach (string name in new[] { "minimum", "minus", "plus", "maximum" })
                        {
                            var buttonRect = (RectTransform)map.Require<GameButton>(name).transform;
                            buttons.Add(new JObject { ["role"] = name, ["size"] = new JArray(buttonRect.rect.width, buttonRect.rect.height) });
                            if (Math.Abs(buttonRect.rect.height - 52) > .001f || Math.Abs(buttonRect.rect.width - (name == "minimum" || name == "maximum" ? 82 : 64)) > .001f) failures.Add(key + " original button geometry changed: " + name);
                        }
                        float normalizedWhite = whiteHeight / buttonBounds.height * 52;
                        rows.Add(new JObject { ["consumer"] = path, ["sourceGuid"] = actualGuid, ["width"] = ratio.x, ["height"] = ratio.y,
                            ["instanceSize"] = new JArray(originalSize.x, originalSize.y), ["instanceScale"] = new JArray(originalScale.x, originalScale.y),
                            ["handleDesignSize"] = new JArray(handle.rect.width, handle.rect.height), ["handleScreenSize"] = new JArray(bounds.width, bounds.height),
                            ["trackSize"] = new JArray(track.rect.width, track.rect.height), ["hitHeight"] = ((RectTransform)slider.transform).rect.height,
                            ["whitePixels"] = whiteArea, ["whiteSize"] = new JArray(whiteWidth, whiteHeight), ["whiteHeightNormalizedTo52Button"] = normalizedWhite,
                            ["buttons"] = buttons });
                        if (Math.Abs(handle.rect.width - 40) > .001f || Math.Abs(handle.rect.height - 40) > .001f) failures.Add(key + " full source PNG must be40x40, not its21px white core: " + handle.rect.size);
                        if (Math.Abs(track.rect.width - 299) > .001f || Math.Abs(track.rect.height - 12) > .001f) failures.Add(key + " original299x12 track changed.");
                        if (Math.Abs(((RectTransform)slider.transform).rect.height - 52) > .001f) failures.Add(key + "52px input target changed.");
                        if (normalizedWhite < 19 || normalizedWhite > 23) failures.Add(key + " normalized visible white core must stay near original21/52 ratio: " + normalizedWhite);
                        binder.SetRange(1, 88, 45);
                        Canvas.ForceUpdateCanvases();
                        camera.Render();
                        var area = Screen((RectTransform)slider.transform, camera);
                        var partial = new Texture2D(Mathf.FloorToInt(area.width), Mathf.FloorToInt(area.height), TextureFormat.RGB24, false);
                        try
                        {
                            RenderTexture.active = target;
                            partial.ReadPixels(new Rect(Mathf.Ceil(area.x), Mathf.Ceil(area.y), partial.width, partial.height), 0, 0);
                            partial.Apply();
                            var left = partial.GetPixel(partial.width / 4, partial.height / 2);
                            var right = partial.GetPixel(partial.width * 3 / 4, partial.height / 2);
                            if (left.b < right.b + .4f || left.g < right.g + .3f || left.b < left.r + .25f)
                                failures.Add(key + " expected a blue fill only to the left of the thumb: " + left + " / " + right);
                            File.WriteAllBytes(Path.Combine(folder, Path.GetFileNameWithoutExtension(path) + ratio.x + "x" + ratio.y + "Progress.png"), partial.EncodeToPNG());
                        }
                        finally { RenderTexture.active = previous; Object.DestroyImmediate(partial); }
                    }
                    finally { scope.Dispose(); camera.targetTexture = null; RenderTexture.ReleaseTemporary(target); Object.DestroyImmediate(canvasObject); Object.DestroyImmediate(cameraObject); }
                }
            }
            File.WriteAllText(Path.Combine(folder, "Geometry.json"), new JObject { ["fixture"] = true,
                ["scope"] = "Shared source and two actual nested resolved consumer controls, centered for a controlled component render; not natural full-page geometry. No source/consumer size override.",
                ["source"] = "pvp_config_buy_slidebar Slider nodeScale1; original ball normal/pressed/disabled option_bar_circle40x40, white alpha128core21x21. Native track299x12, fourbuttons82/64x52. Visible ratio measured after actual GPU render, not899crop pixels mixed with native units.",
                ["samples"] = rows }.ToString());
            Assert.That(rows.Count, Is.EqualTo(12));
            Assert.That(failures, Is.Empty, "All12 actual component samples were saved before checking source ratios.\n" + string.Join("\n", failures));
        }

        static void Layer(Transform node) { node.gameObject.layer = 30; foreach (Transform child in node) Layer(child); }
        static Rect Screen(RectTransform rect, Camera camera)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners); var points = corners.Select(p => RectTransformUtility.WorldToScreenPoint(camera, p)).ToArray();
            return Rect.MinMaxRect(points.Min(p => p.x), points.Min(p => p.y), points.Max(p => p.x), points.Max(p => p.y));
        }
        static string Hash(Sprite sprite)
        {
            Assert.That(sprite, Is.Not.Null); using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(Assets.GetAssetPath(sprite)))).Replace("-", "").ToLowerInvariant();
        }
    }
}
#endif
