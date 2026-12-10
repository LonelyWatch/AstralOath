#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ThumbnailRefCapture
    {
        const string Home = "Assets/Game/Modules/Home/Res/Prefab/";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] Sources = { Home + "HeroInventory.prefab", Home + "SingleSlotEquipment.prefab",
            "Assets/Game/Common/Res/Prefab/EquipmentItemCard.prefab", "Assets/Game/Common/Res/Prefab/EquipmentStatRow.prefab" };

        [UnityTest, Timeout(180000)]
        public IEnumerator CaptureAllThreeThumbnailsThroughActualInventoryBinder()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_THUMB_REF_QA");
            Assert.That(output, Is.Not.Null.And.Not.Empty, "Set an explicit new capture directory; do not overwrite older Before evidence.");
            Directory.CreateDirectory(output);
            var hashes = Sources.ToDictionary(path => path, Hash);
            var frames = new JArray();
            foreach (int width in new[] { 1920, 2464, 1280 })
            {
                using var fixture = new Fixture(width);
                yield return Visible(fixture.Single.Require<GameObject>("popup"));
                frames.Add(fixture.Capture(output, "Popup" + width, new[] { "popupItem" }));
                yield return fixture.Compare(output);
                yield return Visible(fixture.Single.Require<GameObject>("comparison"));
                frames.Add(fixture.Capture(output, "Comparison" + width, new[] { "current", "candidate" }));
                Assert.That(fixture.NetworkAttempts, Is.EqualTo(0));
            }
            foreach (var pair in hashes) Assert.That(Hash(pair.Key), Is.EqualTo(pair.Value), "Capture must never save or regenerate source assets.");
            File.WriteAllText(Path.Combine(output, "Receipt.json"), new JObject {
                ["scope"] = "Actual HeroInventory hierarchy, nested SingleSlotEquipment View, full EquipmentInventoryBinder/SingleSlotEquipmentBinder/EquipmentItemCardBinder and production panel entrance. In-memory snapshot, no requests, rewards or live account.",
                ["sourceHashes"] = JObject.FromObject(hashes),
                ["viewports"] = "1920/2464/1280 x1080, matchHeight=1, actual page parent hierarchy and original artwork.",
                ["data"] = "Two controlled real-template training_critical_boots items, Lv85 +3 worn and +15 candidate; real locale catalog and equipment/grade/set assets. The small c1001 portrait is the existing BattleScene/Hud/Faces/C1001S sprite; no HomeHeroArt asset, battle scene or animation is loaded.",
                ["hostProvenance"] = "Editor PrefabUtility instantiation preserves the original source link for identity checks; production parent hierarchy, View/Binder behavior and all visibility assertions remain unchanged. Not a Player capture.",
                ["captureTiming"] = "Record the legacy immediate change/select state and raw render, then wait for sibling Popup and dialog to become inactive through production fades. If the early selection was rejected, select normally once they are closed. Each icon probe flushes Canvas on disable and restore. Raw/Precheck/Probes files remain diagnostic until assertions pass.",
                ["pixelProof"] = "Each actual thumbnail icon must contribute visible pixels: compare the full actual render with only that original icon temporarily disabled in memory, same frame/ROI. Blank, clipped, inactive or fully occluded icons fail. Restore before output. This is a diagnostic visibility probe, not product behavior.",
                ["limits"] = "No original-game equivalence, player server, input raycast, audio, Enhancement thumbnail or signed-player acceptance claimed. Other HeroInventory root branches are hidden in memory, as the equipment page owns this capture.",
                ["frames"] = frames }.ToString());
        }

        static IEnumerator Visible(GameObject root)
        {
            float deadline = Time.realtimeSinceStartup + 4;
            while (Time.realtimeSinceStartup < deadline && (!root.activeInHierarchy ||
                root.GetComponentsInParent<CanvasGroup>(true).Any(group => group.alpha < .999f) ||
                root.GetComponentsInChildren<CanvasGroup>().Any(group => group.alpha < .999f))) yield return null;
            Assert.That(root.activeInHierarchy, Is.True);
            Assert.That(root.GetComponentsInParent<CanvasGroup>(true).All(group => group.alpha >= .999f), Is.True);
            Assert.That(root.GetComponentsInChildren<CanvasGroup>().All(group => group.alpha >= .999f), Is.True);
            Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases();
        }

        sealed class Fixture : IDisposable
        {
            internal readonly BindingMap Single;
            internal int NetworkAttempts;
            readonly GameObject canvasObject, cameraObject, root;
            readonly Camera camera;
            readonly RenderTexture target;
            readonly BindingScope scope = new BindingScope(CancellationToken.None);
            readonly EquipmentInventoryApi api;
            readonly object binder;
            readonly BindingMap browser;
            readonly int width;

            internal Fixture(int width)
            {
                this.width = width;
                canvasObject = new GameObject("ThumbRefCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.planeDistance = 1;
                var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1;
                cameraObject = new GameObject("ThumbRefCamera", typeof(Camera)); camera = cameraObject.GetComponent<Camera>();
                camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(8, 15, 25, 255);
                camera.cullingMask = 1 << 30;
                target = RenderTexture.GetTemporary(width, 1080, 24); camera.targetTexture = target; canvas.worldCamera = camera;
                root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Sources[0]), canvasObject.transform);
                foreach (Transform child in root.transform) child.gameObject.SetActive(false);
                root.SetActive(true);
                var page = root.GetComponent<BindingMap>();
                browser = page.Require<BindingMap>("gearBrowser");
                Single = browser.Require<BindingMap>("singleSlot");
                var hero = new HeroInventoryItem { instanceId = "ThumbRefHero", templateId = "c1001", level = 50, stars = 5 };
                var snapshot = new EquipmentInventorySnapshot { capacity = 500, used = 2, version = 1,
                    items = new[] { Item("ThumbRefWorn", 3, hero.instanceId), Item("ThumbRefCandidate", 15, null) },
                    materials = new EquipmentEnhancementBalances() };
                api = new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"), _ => {
                    NetworkAttempts++; throw new InvalidOperationException("Network is forbidden in the thumbnail reference fixture."); }, scope.Token);
                var portrait = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath("9202a49f69995d947b4cd2718f213774"));
                Assert.That(portrait, Is.Not.Null, "Use the original small c1001 portrait, not a blank placeholder.");
                var type = typeof(HeroInventoryBinder).Assembly.GetType("AstralOath.Client.Home.EquipmentInventoryBinder");
                binder = Activator.CreateInstance(type, Hidden, null, new object[] { page, new Labels(), api,
                    (Func<CancellationToken, Task<EquipmentInventorySnapshot>>)(_ => Task.FromResult(snapshot)),
                    (Func<HeroInventoryItem[]>)(() => new[] { hero }), (Func<HeroInventoryItem>)(() => hero),
                    (Func<string, string>)(_ => "拉斯"), (Func<HeroInventoryItem, BattleStats>)(_ => new BattleStats(100, 1000, 100, 100)),
                    (Func<string, (int attack, int health)>)(_ => (0, 0)), (Action<Image,string>)((image,id)=>{image.sprite=id==null?null:portrait;image.enabled=image.sprite;}),
                    (Action)(() => { }), null, null }, null);
                Call("Bind", scope);
                ((Task)Call("LoadAsync", snapshot, scope.Token)).GetAwaiter().GetResult();
                Call("Show", true, "boots");
            }

            internal IEnumerator Compare(string output)
            {
                SaveState(output, "BeforeChange" + width);
                Single.Require<GameButton>("change").onClick.Invoke();
                SaveState(output, "AfterChange" + width);
                SelectCandidate();
                RawDiagnostic(output, "EarlyComparison" + width);
                yield return ClosedOverlays(output, "AfterEarlySelection" + width);
                if (!string.Equals(Field("candidateId") as string, "ThumbRefCandidate", StringComparison.Ordinal))
                {
                    SaveState(output, "BeforeLateSelection" + width);
                    SelectCandidate();
                    SaveState(output, "AfterLateSelection" + width);
                    yield return ClosedOverlays(output, "AfterLateSelection" + width);
                }
                SaveState(output, "ReadyComparison" + width);
                Assert.That(Field("candidateId") as string, Is.EqualTo("ThumbRefCandidate"), "The real Binder must accept the candidate before final capture.");
            }

            void SelectCandidate()
            {
                var row = Single.Require<ScrollRect>("candidates").content.GetComponentsInChildren<BindingMap>(true)
                    .Single(map => map.name == global::AstralOath.Client.Core.NodeLabel.Format("ThumbRefCandidate"));
                row.Require<GameButton>("select").onClick.Invoke();
            }

            IEnumerator ClosedOverlays(string output, string name)
            {
                var popup = Single.Require<GameObject>("popup");
                var dialog = browser.Require<GameObject>("dialog");
                float deadline = Time.realtimeSinceStartup + 4;
                var samples = new JArray();
                while (popup.activeSelf || dialog.activeSelf)
                {
                    samples.Add(State());
                    if (Time.realtimeSinceStartup >= deadline) break;
                    yield return null;
                }
                samples.Add(State());
                File.WriteAllText(Path.Combine(output, name + "Wait.json"), new JObject {
                    ["diagnosticOnly"] = true, ["samples"] = samples,
                    ["popupClosed"] = !popup.activeSelf, ["dialogClosed"] = !dialog.activeSelf }.ToString());
                if (popup.activeSelf || dialog.activeSelf) RawDiagnostic(output, name + "Timeout");
                Assert.That(popup.activeSelf, Is.False, "Wait for the sibling Popup to finish its real exit, not only for comparison to become active.");
                Assert.That(dialog.activeSelf, Is.False, "Do not select/capture through the production dialog fade.");
                Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases();
            }

            internal JObject Capture(string output, string name, string[] keys)
            {
                foreach (var node in canvasObject.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform); Canvas.ForceUpdateCanvases();
                camera.Render(); var actual = Pixels();
                try
                {
                    var controls = new JArray();
                    // Preserve the complete image and state before any per-control assertion can abort.
                    File.WriteAllBytes(Path.Combine(output, name + "Raw.png"), actual.EncodeToPNG());
                    SaveState(output, name + "Precheck");
                    foreach (string key in keys)
                    {
                        var owner = Single.Require<BindingMap>(key);
                        var card = owner.Require<BindingMap>("card");
                        var icon = card.Require<Image>("icon");
                        var square = (RectTransform)card.transform.parent;
                        Assert.That(square.name, Is.EqualTo("Square"));
                        var aspect = square.GetComponent<AspectRatioFitter>();
                        Assert.That(aspect, Is.Not.Null); Assert.That(aspect.enabled, Is.True);
                        Assert.That(aspect.aspectMode, Is.EqualTo(AspectRatioFitter.AspectMode.FitInParent));
                        Assert.That(icon.sprite, Is.Not.Null); Assert.That(icon.enabled, Is.True); Assert.That(icon.gameObject.activeInHierarchy, Is.True);
                        Assert.That(icon.color.a, Is.GreaterThan(.99f));
                        var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(square);
                        Assert.That(source, Is.Not.Null, "The Editor host must retain prefab provenance for the actual Square.");
                        Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long fileId), Is.True);
                        Assert.That(guid, Is.EqualTo("52b9bcf0fa9d81e418f292935efb04bc"));
                        long expected = key == "current" ? 7257638020105724100L : key == "candidate" ? 7921577845513694474L : 6922759787618088007L;
                        Assert.That(fileId, Is.EqualTo(expected), "Capture must use Main's preserved concrete source, not the divergent regenerated mirror.");
                        RectInt bounds = PixelBox(icon.rectTransform);
                        Assert.That(bounds.width, Is.GreaterThan(20)); Assert.That(bounds.height, Is.GreaterThan(20));
                        Assert.That(bounds.xMin, Is.GreaterThanOrEqualTo(0)); Assert.That(bounds.yMin, Is.GreaterThanOrEqualTo(0));
                        Assert.That(bounds.xMax, Is.LessThanOrEqualTo(width)); Assert.That(bounds.yMax, Is.LessThanOrEqualTo(1080));
                        Texture2D hidden = null;
                        try
                        {
                            icon.enabled = false; Canvas.ForceUpdateCanvases(); camera.Render(); hidden = Pixels();
                            var a = actual.GetPixels32(); var b = hidden.GetPixels32(); int changed = 0, peak = 0;
                            for (int y = bounds.yMin; y < bounds.yMax; y++) for (int x = bounds.xMin; x < bounds.xMax; x++)
                            {
                                int index = y * width + x;
                                int delta = Math.Max(Math.Abs(a[index].r - b[index].r), Math.Max(Math.Abs(a[index].g - b[index].g), Math.Abs(a[index].b - b[index].b)));
                                if (delta > 2) changed++; peak = Math.Max(peak, delta);
                            }
                            controls.Add(new JObject { ["key"] = key, ["path"] = PathOf(square), ["sourceGuid"] = guid, ["sourceFileID"] = fileId,
                                ["square"] = RectInfo(square), ["card"] = RectInfo((RectTransform)card.transform), ["icon"] = RectInfo(icon.rectTransform),
                                ["iconAsset"] = AssetDatabase.GetAssetPath(icon.sprite), ["gradeAsset"] = AssetDatabase.GetAssetPath(card.Require<Image>("gradeFrame").sprite),
                                ["setAsset"] = AssetDatabase.GetAssetPath(card.Require<Image>("setIcon").sprite),
                                ["iconVisibleDeltaPixels"] = changed, ["iconPeakRGBDelta"] = peak,
                                ["visibilityProbeBoxBottomLeft"] = new JArray(bounds.x, bounds.y, bounds.width, bounds.height),
                                ["aspectMode"] = aspect.aspectMode.ToString(), ["aspectRatio"] = aspect.aspectRatio,
                                ["level"] = card.Require<GameText>("level").text });
                            File.WriteAllText(Path.Combine(output, name + "Probes.json"), new JObject {
                                ["diagnosticOnly"] = true, ["stateDuringProbe"] = State(), ["controls"] = controls.DeepClone() }.ToString());
                            var rawCrop = new Texture2D(bounds.width, bounds.height, TextureFormat.RGB24, false);
                            try { rawCrop.SetPixels(actual.GetPixels(bounds.x, bounds.y, bounds.width, bounds.height)); rawCrop.Apply(); File.WriteAllBytes(Path.Combine(output, name + key + "Raw.png"), rawCrop.EncodeToPNG()); }
                            finally { Object.DestroyImmediate(rawCrop); }
                            Assert.That(changed, Is.GreaterThan(30), "The actual icon is blank, clipped or occluded: " + name + "/" + key);
                            Assert.That(peak, Is.GreaterThan(20), "The real artwork must visibly contribute to the rendered page.");
                        }
                        finally { icon.enabled = true; icon.SetAllDirty(); Canvas.ForceUpdateCanvases(); if (hidden) Object.DestroyImmediate(hidden); }
                        var crop = new Texture2D(bounds.width, bounds.height, TextureFormat.RGB24, false);
                        try { crop.SetPixels(actual.GetPixels(bounds.x, bounds.y, bounds.width, bounds.height)); crop.Apply(); File.WriteAllBytes(Path.Combine(output, name + key + ".png"), crop.EncodeToPNG()); }
                        finally { Object.DestroyImmediate(crop); }
                    }
                    camera.Render(); File.WriteAllBytes(Path.Combine(output, name + ".png"), actual.EncodeToPNG());
                    var result = new JObject { ["name"] = name, ["width"] = width, ["height"] = 1080, ["validated"] = true, ["state"] = State(), ["controls"] = controls, ["networkAttempts"] = NetworkAttempts };
                    File.WriteAllText(Path.Combine(output, name + ".json"), result.ToString()); return result;
                }
                finally { Object.DestroyImmediate(actual); }
            }

            object Field(string name) => binder.GetType().GetField(name, Hidden).GetValue(binder);

            JObject State()
            {
                var columns = new JArray();
                foreach (string key in new[] { "current", "candidate", "popupItem" })
                {
                    var owner = Single.Require<BindingMap>(key); var card = owner.Require<BindingMap>("card"); var icon = card.Require<Image>("icon");
                    columns.Add(new JObject { ["key"] = key, ["emptyActive"] = owner.Require<GameObject>("empty").activeSelf,
                        ["detailActive"] = owner.Require<GameObject>("detail").activeSelf, ["iconEnabled"] = icon.enabled,
                        ["iconActive"] = icon.gameObject.activeInHierarchy, ["iconCulled"] = icon.canvasRenderer.cull,
                        ["iconDepth"] = icon.canvasRenderer.absoluteDepth, ["sprite"] = AssetDatabase.GetAssetPath(icon.sprite),
                        ["square"] = RectInfo((RectTransform)card.transform.parent), ["icon"] = RectInfo(icon.rectTransform),
                        ["canvasGroups"] = new JArray(icon.GetComponentsInParent<CanvasGroup>(true).Select(group => new JObject {
                            ["path"] = PathOf(group.transform), ["active"] = group.gameObject.activeInHierarchy, ["alpha"] = group.alpha })) });
                }
                return new JObject { ["diagnosticOnly"] = true, ["frame"] = Time.frameCount, ["unscaledTime"] = Time.unscaledTime,
                    ["realtime"] = Time.realtimeSinceStartup, ["width"] = width, ["busy"] = (bool)Field("busy"),
                    ["slotName"] = Field("slotName") as string, ["candidateId"] = Field("candidateId") as string,
                    ["showingWornPopup"] = (bool)Field("showingWornPopup"), ["requestId"] = Field("requestId") as string,
                    ["popup"] = PanelState(Single.Require<GameObject>("popup")),
                    ["comparison"] = PanelState(Single.Require<GameObject>("comparison")),
                    ["dialog"] = PanelState(browser.Require<GameObject>("dialog")), ["columns"] = columns };
            }

            JObject PanelState(GameObject panel)
            {
                var group = panel.GetComponent<CanvasGroup>();
                return new JObject { ["path"] = PathOf(panel.transform), ["activeSelf"] = panel.activeSelf, ["activeInHierarchy"] = panel.activeInHierarchy,
                    ["alpha"] = group ? group.alpha : 1, ["rect"] = RectInfo((RectTransform)panel.transform),
                    ["activeGraphics"] = new JArray(panel.GetComponentsInChildren<Graphic>(true).Where(graphic => graphic.enabled && graphic.gameObject.activeInHierarchy).Select(graphic => new JObject {
                        ["path"] = PathOf(graphic.transform), ["alpha"] = graphic.color.a, ["depth"] = graphic.canvasRenderer.absoluteDepth,
                        ["culled"] = graphic.canvasRenderer.cull, ["rect"] = RectInfo(graphic.rectTransform) })) };
            }

            void SaveState(string output, string name) => File.WriteAllText(Path.Combine(output, name + ".json"), State().ToString());

            void RawDiagnostic(string output, string name)
            {
                foreach (var node in canvasObject.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
                Canvas.ForceUpdateCanvases(); camera.Render(); var image = Pixels();
                try { File.WriteAllBytes(Path.Combine(output, name + "Raw.png"), image.EncodeToPNG()); SaveState(output, name); }
                finally { Object.DestroyImmediate(image); }
            }

            JObject RectInfo(RectTransform rect)
            {
                var corners = new Vector3[4]; rect.GetWorldCorners(corners);
                return new JObject { ["anchorMin"] = Pair(rect.anchorMin), ["anchorMax"] = Pair(rect.anchorMax), ["size"] = Pair(rect.rect.size),
                    ["position"] = Pair(rect.anchoredPosition), ["pivot"] = Pair(rect.pivot), ["lossyScale"] = new JArray(rect.lossyScale.x, rect.lossyScale.y),
                    ["screenCorners"] = new JArray(corners.Select(corner => Pair(RectTransformUtility.WorldToScreenPoint(camera, corner)))) };
            }
            RectInt PixelBox(RectTransform rect)
            {
                var corners = new Vector3[4]; rect.GetWorldCorners(corners);
                var screen = corners.Select(corner => RectTransformUtility.WorldToScreenPoint(camera, corner)).ToArray();
                return new RectInt(Mathf.FloorToInt(screen.Min(p => p.x)), Mathf.FloorToInt(screen.Min(p => p.y)),
                    Mathf.CeilToInt(screen.Max(p => p.x)) - Mathf.FloorToInt(screen.Min(p => p.x)),
                    Mathf.CeilToInt(screen.Max(p => p.y)) - Mathf.FloorToInt(screen.Min(p => p.y)));
            }
            Texture2D Pixels()
            {
                var previous = RenderTexture.active; var image = new Texture2D(width, 1080, TextureFormat.RGB24, false);
                try { RenderTexture.active = target; image.ReadPixels(new Rect(0, 0, width, 1080), 0, 0); image.Apply(); return image; }
                finally { RenderTexture.active = previous; }
            }
            object Call(string method, params object[] args) => binder.GetType().GetMethod(method, Hidden).Invoke(binder, args);
            public void Dispose()
            {
                scope.Dispose(); api?.Dispose();
                camera.targetTexture = null;
                Object.DestroyImmediate(canvasObject); Object.DestroyImmediate(cameraObject); RenderTexture.ReleaseTemporary(target);
            }
        }

        sealed class Labels : ILocaleService
        {
            [Serializable] sealed class Row { public string key, text; }
            [Serializable] sealed class Rows { public Row[] rows; }
            readonly Dictionary<string, string> values = JsonUtility.FromJson<Rows>(global::AstralOath.Editor.NameFiles.ReadAllText(
                "Assets/Game/Modules/Arena/Configs/arena-zh-hans.json")).rows.ToDictionary(row => row.key, row => row.text);
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => values.TryGetValue(key, out string value) ? value : key;
        }
        static EquipmentInventoryItem Item(string id, int level, string hero) => new EquipmentInventoryItem {
            instanceId = id, templateId = "training_critical_boots", slot = "boots", setId = "critical", grade = "epic", itemLevel = 85,
            equippedHeroId = hero, enhanceLevel = level, enhancementSupported = true, mainStat = new EquipmentStatValue { kind = "healthPct", value = level == 3 ? 1900 : 6000 },
            substats = new[] { new EquipmentStatValue { kind = "attack", value = 34 }, new EquipmentStatValue { kind = "critChanceBp", value = 400 },
                new EquipmentStatValue { kind = "defensePct", value = 1000 }, new EquipmentStatValue { kind = "critDamageBp", value = 700 } } };
        static JArray Pair(Vector2 value) => new JArray(value.x, value.y);
        static string PathOf(Transform rect) => rect.parent ? PathOf(rect.parent) + "/" + rect.name : rect.name;
        static string Hash(string path)
        {
            using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }
    }
}
#endif
