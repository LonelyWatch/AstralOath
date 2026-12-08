#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Mail;
using AstralOath.Client.Shop;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Candidate only. Root owns its adoption and isolated Unity execution.
    // Uses production YooAssetService/Registry/WalletBuyBinder/SingleItemRewardBinder,
    // locally validated receipt DTOs and no HTTP, account, payment or product mutation.
    public sealed class PurchaseIconTests
    {
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => key == "commerce.owned" ? "持有{0}" : key;
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator ConfirmedFlagIconSurvivesTheActualWalletClose()
        {
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null));
            var sdk = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("YooAsset.YooAssets")).First(type => type != null);
            Assert.That((bool)sdk.GetProperty("Initialized").GetValue(null), Is.False, "Use a task-owned isolated test Editor; never take another runtime owner.");
            Assert.That(AssetBundle.GetAllLoadedAssetBundles(), Is.Empty, "This case only releases its own package.");
            string package = Environment.GetEnvironmentVariable("ASTRAL_PURCHASE_PACKAGE");
            string output = Environment.GetEnvironmentVariable("ASTRAL_PURCHASE_OUTPUT");
            Assert.That(package, Is.Not.Null.And.Not.Empty, "Point to the completed R67 Foundation offline package, not EditorSimulate.");
            Assert.That(output, Is.Not.Null.And.Not.Empty);
            Assert.That(Path.GetFullPath(output).StartsWith("D:\\", StringComparison.OrdinalIgnoreCase), Is.True);
            string folder = Path.Combine(output, "Icon" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            bool captureBlue = Environment.GetEnvironmentVariable("ASTRAL_PURCHASE_CAPTURE_BLUE") == "1";
            ILocaleService locale = new Labels();
            if (captureBlue)
            {
                var labels = JObject.Parse(AstralOath.Editor.NameFiles.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"]
                    .ToDictionary(row => (string)row["key"], row => (string)row["text"]);
                locale = new LocaleService(new Dictionary<string, IReadOnlyDictionary<string, string>> { ["zh-Hans"] = labels }, "zh-Hans", "ja", "ja");
            }
            var record = new JObject { ["case"] = nameof(ConfirmedFlagIconSurvivesTheActualWalletClose),
                ["provider"] = "Production Offline YooAssetService", ["httpRequests"] = 0,
                ["forcedAssetDestroy"] = false, ["status"] = "Running" };
            var canvas = new GameObject("PurchaseIconTest", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var cameraObject = new GameObject("PurchaseIconCamera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            camera.enabled = false; camera.targetTexture = target;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            camera.orthographic = true; camera.orthographicSize = 5;
            camera.nearClipPlane = .1f; camera.farClipPlane = 100;
            camera.cullingMask = 1 << 30; camera.transform.position = new Vector3(0, 0, -10);
            var surface = canvas.GetComponent<Canvas>();
            surface.renderMode = RenderMode.ScreenSpaceCamera; surface.worldCamera = camera; surface.planeDistance = 1;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            var registry = new UIViewRegistry();
            registry.Register<WalletBuy>(); registry.Register<SingleItemReward>();
            var service = new YooAssetService();
            var popup = new BindingScope(CancellationToken.None);
            var rewardOwner = new BindingScope(CancellationToken.None);
            var fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var navigationType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("AstralOath.Client.FoundationDemo.StartupNavigation")).First(type => type != null);
            var navigation = FormatterServices.GetUninitializedObject(navigationType);
            navigationType.GetField("parent", fields).SetValue(navigation, canvas.transform);
            navigationType.GetField("views", fields).SetValue(navigation, registry);
            navigationType.GetField("assets", fields).SetValue(navigation, service);
            Task showing = null;
            try
            {
                var initializing = service.InitializeAsync(CancellationToken.None, package);
                yield return Wait(initializing, "Offline package initialization"); initializing.GetAwaiter().GetResult();
                var walletLoad = registry.CreateAsync<WalletBuy>(service, canvas.transform, popup);
                yield return Wait(walletLoad, "Actual wallet prefab");
                var wallet = walletLoad.GetAwaiter().GetResult();
                var map = wallet.Root.GetComponent<BindingMap>();
                Sprite original = map.Require<Image>("art.flags").sprite;
                Assert.That((bool)original, Is.True, "Positive control: the real purchase popup owns its flag sprite.");
                var offers = new[] { Offer("flags.friendship", "friendship"), Offer("flags.skystones", "skystones") };
                var page = new ShopPageDto { revision = "local-validated-quote", offers = offers,
                    currencies = new[] { Currency("friendship"), Currency("skystones"), Currency("flags") } };
                var presented = new TaskCompletionSource<ShopGrant>();
                var binder = new WalletBuyBinder(wallet, locale, new ShopIntents(),
                    (_, __) => Task.FromResult(page),
                    (command, __) => Task.FromResult(new ShopReceiptDto { requestId = command.requestId,
                        offerId = command.offerId, quantity = command.quantity, page = page }));
                var opening = binder.OpenAsync(popup, "flags", () => { popup.Dispose(); return Task.CompletedTask; },
                    grant =>
                    {
                        try
                        {
                            showing = (Task)navigationType.GetMethod("ShowShopRewardAsync", fields)
                                .Invoke(navigation, new object[] { grant, rewardOwner.Token });
                            presented.TrySetResult(grant);
                        }
                        catch (Exception error) { presented.TrySetException(error); }
                        return Task.CompletedTask;
                    });
                yield return Wait(opening, "Wallet binding"); opening.GetAwaiter().GetResult();
                // A real package sprite must draw before the popup lease closes. This controls the
                // camera/readback fixture independently of the production toast and its later lifetime.
                var control = new GameObject("FlagPositiveControl", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                control.transform.SetParent(canvas.transform, false);
                var controlImage = control.GetComponent<Image>(); controlImage.sprite = original; controlImage.preserveAspect = true;
                var controlRect = control.GetComponent<RectTransform>(); controlRect.anchorMin = controlRect.anchorMax = Vector2.one;
                controlRect.anchoredPosition = new Vector2(-80, -80); controlRect.sizeDelta = Vector2.one * 100;
                record["beforeClosePixels"] = CaptureDifference(canvas, camera, target, controlImage, folder, "BeforeClose");
                Assert.That((int)record["beforeClosePixels"]["differentPixels"], Is.GreaterThan(16),
                    "The controlled real flag must produce pixels before testing the product lease.");
                control.SetActive(false); Object.Destroy(control);
                map.Require<GameButton>("confirm").onClick.Invoke();
                yield return Wait(presented.Task, "Actual purchase receipt presentation");
                var grant = presented.Task.GetAwaiter().GetResult();
                BindingMap rewardMap = null;
                float loadDeadline = Time.realtimeSinceStartup + 30;
                while (rewardMap == null)
                {
                    rewardMap = canvas.GetComponentsInChildren<BindingMap>(true).FirstOrDefault(IsReward);
                    if (rewardMap != null) break;
                    Assert.That(showing.IsCompleted, Is.False, "The actual navigation visual ended before it became observable; inspect product warnings, not an icon RED.");
                    Assert.That(Time.realtimeSinceStartup, Is.LessThan(loadDeadline));
                    yield return null;
                }
                record["popupReleased"] = popup.Token.IsCancellationRequested;
                record["grantQuantity"] = grant.Quantity;
                // Observe the actual first toast before any optional cleanup can consume its source duration.
                Canvas.ForceUpdateCanvases();
                Assert.That(rewardMap && rewardMap.gameObject.activeInHierarchy, Is.True,
                    "The real navigation toast must be visible at its first observation.");
                Image icon = rewardMap.Require<Image>("icon");
                icon.Rebuild(CanvasUpdate.PreRender);
                var mesh = icon.canvasRenderer.GetMesh();
                record["originalSpriteStillAlive"] = (bool)original;
                record["iconSpriteAlive"] = (bool)icon.sprite;
                record["iconTextureAlive"] = (bool)icon.sprite && (bool)icon.sprite.texture;
                record["iconEnabled"] = icon.enabled;
                record["iconRect"] = icon.rectTransform.rect.ToString();
                record["iconVertexCount"] = mesh ? mesh.vertexCount : 0;
                record["quantityText"] = rewardMap.Require<GameText>("quantity").text;
                record["kindText"] = rewardMap.Require<GameText>("kind").text;
                record["nameText"] = rewardMap.Require<GameText>("text").text;
                record["toastPixels"] = CaptureDifference(canvas, camera, target, icon, folder, "Toast");
                File.WriteAllText(Path.Combine(folder, "Observation.json"), record.ToString());
                Assert.That(rewardMap.Require<GameText>("quantity").text, Is.EqualTo("5"));
                Assert.That((bool)icon.sprite, Is.True, "The amount/kind/name surviving must not hide a released item sprite.");
                Assert.That(icon.sprite && icon.sprite.texture, Is.True);
                Assert.That(icon.enabled, Is.True);
                Assert.That((int)record["iconVertexCount"], Is.GreaterThan(0));
                Assert.That(icon.rectTransform.rect.width * icon.rectTransform.rect.height, Is.GreaterThan(0));
                Assert.That((int)record["toastPixels"]["differentPixels"], Is.GreaterThan(16),
                    "The active toast's real flag must change pixels inside its screen rectangle; a live Sprite or mesh alone is insufficient.");
                record["initialIconVerified"] = true;
                File.WriteAllText(Path.Combine(folder, "Observation.json"), record.ToString());
                if (captureBlue)
                {
                    double blueAt = Time.unscaledTimeAsDouble + .70;
                    int firstFrame = Time.frameCount;
                    while (Time.unscaledTimeAsDouble < blueAt && rewardMap && rewardMap.gameObject.activeInHierarchy && !showing.IsCompleted) yield return null;
                    Assert.That(rewardMap && rewardMap.gameObject.activeInHierarchy, Is.True, "The source blue bar must still be naturally playing at the requested phase.");
                    record["blueNaturalWaitFrames"] = Time.frameCount - firstFrame;
                    record["blueFrame"] = rewardMap.Require<Image>("effect").sprite.name;
                    record["blueKind"] = rewardMap.Require<GameText>("kind").text;
                    record["blueName"] = rewardMap.Require<GameText>("text").text;
                    record["bluePixels"] = CaptureDifference(canvas, camera, target, rewardMap.Require<Image>("icon"), folder, "ToastBlue");
                    record["blueCapture"] = "Real zh-Hans locale, natural 0.70s progression, same-frame Image enabled/hidden A/B. No style or animation seek.";
                    File.WriteAllText(Path.Combine(folder, "Observation.json"), record.ToString());
                    Assert.That((string)record["blueKind"], Is.EqualTo("入场券"));
                    Assert.That((string)record["blueName"], Is.EqualTo("旗帜"));
                    Assert.That((int)record["bluePixels"]["differentPixels"], Is.GreaterThan(16));
                }
                var cleanup = service.CleanupAsync();
                yield return Wait(cleanup, "Production cleanup after first toast observation"); cleanup.GetAwaiter().GetResult();
                bool stillVisible = rewardMap && rewardMap.gameObject.activeInHierarchy;
                record["toastStillVisibleAfterCleanup"] = stillVisible;
                record["cleanupWithinOriginalDuration"] = stillVisible;
                if (stillVisible)
                {
                    var held = rewardMap.Require<Image>("icon");
                    Assert.That((bool)held.sprite && (bool)held.sprite.texture, Is.True,
                        "A still-visible receipt must retain its item sprite across production cleanup.");
                }
                record["status"] = "Passed";
            }
            finally
            {
                popup.Dispose(); rewardOwner.Dispose(); service.Dispose(); Object.Destroy(canvas);
                camera.targetTexture = null; target.Release(); Object.Destroy(target); Object.Destroy(cameraObject);
                File.WriteAllText(Path.Combine(folder, "Observation.json"), record.ToString());
            }
        }

        static JObject CaptureDifference(GameObject canvas, Camera camera, RenderTexture target, Image icon, string folder, string name)
        {
            foreach (Transform child in canvas.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
            Canvas.ForceUpdateCanvases(); icon.Rebuild(CanvasUpdate.PreRender);
            var corners = new Vector3[4]; icon.rectTransform.GetWorldCorners(corners);
            var points = corners.Select(point => camera.WorldToScreenPoint(point)).ToArray();
            int left = Mathf.Clamp(Mathf.FloorToInt(points.Min(point => point.x)), 0, target.width);
            int bottom = Mathf.Clamp(Mathf.FloorToInt(points.Min(point => point.y)), 0, target.height);
            int right = Mathf.Clamp(Mathf.CeilToInt(points.Max(point => point.x)), left, target.width);
            int top = Mathf.Clamp(Mathf.CeilToInt(points.Max(point => point.y)), bottom, target.height);
            bool enabled = icon.enabled;
            Texture2D a = null, b = null;
            try
            {
                // No frame, animation or gameplay tick occurs between A and B: only this Image is
                // hidden. Thus blue particles, tile art and text cannot account for the difference.
                a = Read(camera, target); icon.enabled = false; Canvas.ForceUpdateCanvases(); b = Read(camera, target);
                File.WriteAllBytes(Path.Combine(folder, name + "Enabled.png"), a.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(folder, name + "Hidden.png"), b.EncodeToPNG());
                var aa = a.GetPixels32(); var bb = b.GetPixels32(); int different = 0; long sum = 0;
                for (int y = bottom; y < top; y++) for (int x = left; x < right; x++)
                {
                    int i = y * target.width + x;
                    int delta = Math.Abs(aa[i].r - bb[i].r) + Math.Abs(aa[i].g - bb[i].g) + Math.Abs(aa[i].b - bb[i].b);
                    if (delta > 12) different++; sum += delta;
                }
                return new JObject { ["differentPixels"] = different, ["rgbDeltaSum"] = sum,
                    ["left"] = left, ["bottom"] = bottom, ["width"] = right - left, ["height"] = top - bottom,
                    ["sprite"] = icon.sprite ? icon.sprite.name : "", ["texture"] = icon.sprite && icon.sprite.texture ? icon.sprite.texture.name : "",
                    ["packed"] = icon.sprite && icon.sprite.packed, ["rendererAlpha"] = icon.canvasRenderer.GetAlpha(),
                    ["canvasGroupAlpha"] = icon.GetComponentsInParent<CanvasGroup>().Aggregate(1f, (value, group) => value * group.alpha),
                    ["interveningFrames"] = 0, ["size"] = "1280x720" };
            }
            finally { icon.enabled = enabled; if (a) Object.Destroy(a); if (b) Object.Destroy(b); Canvas.ForceUpdateCanvases(); }
        }

        static Texture2D Read(Camera camera, RenderTexture target)
        {
            var previous = RenderTexture.active;
            try
            {
                camera.Render(); RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply(); return image;
            }
            finally { RenderTexture.active = previous; }
        }

        static ShopOfferDto Offer(string id, string currency) => new ShopOfferDto { id = id, name = "flags",
            material = "flags", payment = "exchange", currency = currency, price = 1, quantity = 5,
            maxQuantity = 1, period = "none" };
        static ShopCurrencyDto Currency(string id) => new ShopCurrencyDto { id = id, balance = 20, naturalCap = 5 };
        static bool IsReward(BindingMap map)
        {
            if (!map.gameObject.activeInHierarchy) return false;
            try { return map.Require<Image>("effect") && map.Require<Image>("icon") && map.Require<GameText>("kind"); }
            catch (InvalidOperationException) { return false; }
        }
        static IEnumerator Wait(Task task, string phase)
        {
            float end = Time.realtimeSinceStartup + 30;
            while (!task.IsCompleted && Time.realtimeSinceStartup < end) yield return null;
            Assert.That(task.IsCompleted, Is.True, phase + " did not finish within the finite deadline.");
        }
    }
}
#endif
