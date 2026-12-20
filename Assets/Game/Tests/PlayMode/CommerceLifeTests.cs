#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Shop;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class CommerceLifeTests
    {
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => key == "common.quantity.count" ? "{0}/{1}" : key;
        }

        sealed class Assets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope owner) where T : Object
            {
                Assert.That(address, Is.EqualTo(ShopWindow.Address));
                var prefab = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<T>("Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab");
                Assert.That(prefab, Is.Not.Null);
                return Task.FromResult(prefab);
            }
        }

        sealed class Fixture : IDisposable
        {
            readonly GameObject canvas;
            readonly BindingScope lifetime = new BindingScope(default);
            internal readonly WindowCoordinator Windows;
            internal readonly BindingMap Map;
            internal readonly ShopWindowBinder Binder;
            internal readonly List<string> Reads = new List<string>();
            internal readonly List<string> Navigation = new List<string>();
            internal readonly TaskCompletionSource<ShopPageDto> Refresh = new TaskCompletionSource<ShopPageDto>();
            internal int Submits;
            internal bool HoldRefresh;
            internal ShopPageDto ReceiptQuote;

            internal Fixture(string category)
            {
                Windows = new WindowCoordinator(lifetime.Token);
                canvas = new GameObject("CommerceLifeCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = canvas.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1;
                Canvas.ForceUpdateCanvases();
                var registry = new UIViewRegistry(); registry.Register<ShopWindow>();
                var creating = registry.CreateAsync<ShopWindow>(new Assets(), canvas.transform, lifetime);
                Assert.That(creating.IsCompleted, Is.True, "The local prefab source is synchronous; no asset or network wait is allowed.");
                var view = creating.GetAwaiter().GetResult(); Map = view.Root.GetComponent<BindingMap>();
                foreach (var button in Map.GetComponentsInChildren<GameButton>(true)) button.FeedbackSound = GameUiFeedback.Sound.Silent;
                Binder = new ShopWindowBinder(view, new Labels(), Windows, new ShopExchangeRequests(),
                    _ => throw new InvalidOperationException("Legacy catalog is forbidden."),
                    (_, __, ___) => throw new InvalidOperationException("Legacy purchase is forbidden."), () => Task.CompletedTask);
                Binder.Navigate = (key, _) => { Navigation.Add(key); return Task.CompletedTask; };
                Binder.ConfigureCommerce(new ShopIntents(), Read, Submit, category);
            }

            Task<ShopPageDto> Read(string category, CancellationToken token)
            {
                Reads.Add(category);
                if (HoldRefresh && category == "normal" && Reads.Count(value => value == category) == 2) return Refresh.Task;
                return Task.FromResult(Quote(category));
            }

            Task<ShopReceiptDto> Submit(ShopExchangeDto command, CancellationToken token)
            {
                Submits++;
                Assert.That(command.offerId, Is.EqualTo("normal.energy")); Assert.That(command.quantity, Is.EqualTo(1));
                return Task.FromResult(new ShopReceiptDto { requestId = command.requestId, offerId = command.offerId,
                    quantity = command.quantity, page = ReceiptQuote ?? Quote("normal") });
            }

            internal Task Open() => Windows.ShowPageAsync(Binder.OpenAsync);
            internal void Click(string key)
            {
                var button = Map.Require<GameButton>(key);
                Assert.That(button.isActiveAndEnabled && button.IsInteractable(), Is.True, "Click the actually available control: " + key);
                button.onClick.Invoke();
            }
            internal BindingMap Item() => Map.Require<ScrollRect>("list").content.Cast<Transform>()
                .Single(child => child.gameObject.activeSelf).GetComponent<BindingMap>();
            internal string ItemName => Item().Require<GameText>("name").text;
            internal void BeginPurchase()
            {
                Item().Require<GameButton>("action").onClick.Invoke();
                Assert.That(Windows.IsOverlayOpen("shop/purchase"), Is.True);
                Map.Require<BindingMap>("purchase").Require<GameButton>("confirm").onClick.Invoke();
            }
            public void Dispose()
            {
                Windows.Dispose(); lifetime.Dispose();
                Refresh.TrySetResult(Quote("normal"));
                Object.DestroyImmediate(canvas);
            }
        }

        static ShopPageDto Quote(string category, string name = null)
        {
            var offer = new ShopOfferDto { id = "normal.energy", name = name ?? "LocalNormal", material = "energy",
                quantity = 40, price = 1, currency = "friendship", period = "none", payment = "exchange", maxQuantity = 1 };
            if (category == "skystones") offer = new ShopOfferDto { id = "skystones.30", name = "LocalSky", material = "skystones",
                quantity = 30, bonusQuantity = 30, price = 600, displayPrice = "6", currency = "CNY", period = "none", payment = "cash" };
            else if (category == "arena") { offer.id = "season0"; offer.name = "LocalArena"; offer.currency = "conquest_point"; }
            return new ShopPageDto { revision = "LocalRevision", category = category, balance = 100, offers = new[] { offer },
                currencies = new[] { new ShopCurrencyDto { id = "friendship", balance = 100 }, new ShopCurrencyDto { id = "gold", balance = 100 },
                    new ShopCurrencyDto { id = "skystones", balance = 100 }, new ShopCurrencyDto { id = "energy", balance = 100, naturalCap = 150 },
                    new ShopCurrencyDto { id = "leaf", balance = 88 } } };
        }

        [UnityTest]
        public IEnumerator HeldItemKeepsThePointerUntilRelease()
        {
            using var fixture = new Fixture("normal");
            yield return Wait(fixture.Open());
            var hold = fixture.Item().Require<Image>("icon").GetComponent<GameLongPress>();
            var pointer = new UnityEngine.EventSystems.PointerEventData(null) { pointerId = 1, eligibleForClick = true };
            hold.OnPointerDown(pointer);
            yield return new WaitForSecondsRealtime(.2f);
            var tip = fixture.Map.Require<BindingMap>("itemTooltip");
            Assert.That(tip.gameObject.activeInHierarchy);
            Assert.That(tip.GetComponentsInChildren<Graphic>(true).Any(g => g.raycastTarget), Is.False,
                "The tooltip must never become the pointer target and cancel its own hold.");
            hold.OnPointerUp(pointer);
            Assert.That(tip.gameObject.activeSelf, Is.False);
            Assert.That(pointer.eligibleForClick, Is.False);
            Assert.That(fixture.Submits, Is.Zero);
        }

        [UnityTest]
        public IEnumerator PurchaseReceiptUpdatesEnergyAndLeafBeforeTheCatalogReturns()
        {
            using var fixture = new Fixture("normal");
            fixture.HoldRefresh = true;
            fixture.ReceiptQuote = Quote("normal");
            var energy = fixture.ReceiptQuote.currencies.Single(currency => currency.id == "energy");
            var leaf = fixture.ReceiptQuote.currencies.Single(currency => currency.id == "leaf");
            energy.balance = 140;
            leaf.balance = 87;
            energy.revision = leaf.revision = 2;

            yield return Wait(fixture.Open());
            fixture.BeginPurchase();
            yield return Until(() => fixture.Reads.Count == 2);
            Assert.That(fixture.Refresh.Task.IsCompleted, Is.False);
            Assert.That(Value("energy"), Is.EqualTo("140/150"));
            Assert.That(Value("leaf"), Is.EqualTo("87"));

            fixture.Refresh.SetResult(Quote("normal", "Old catalog"));
            yield return Until(() => fixture.ItemName == "Old catalog");
            var toast=GameToast.ForInstance(fixture.Map.Require<GameObject>("messageChrome"));
            Assert.That(toast.Root.activeInHierarchy, Is.True);
            Assert.That(toast.Message.text, Is.EqualTo("shop.received"));
            Assert.That(fixture.Map.Require<GameText>("status").text, Is.Empty);
            Assert.That(Value("energy"), Is.EqualTo("140/150"));
            Assert.That(Value("leaf"), Is.EqualTo("87"));

            string Value(string key) => fixture.Map.Require<BindingMap>("currency." + key).Require<GameText>("value").text;
        }

        [UnityTest]
        public IEnumerator NormalButtonsStillHandleClicksAfterTheCashRoundTrip()
        {
            using var fixture = new Fixture("normal"); yield return Wait(fixture.Open());
            fixture.Click("commerceEnergyShop");
            Assert.That(fixture.Navigation, Is.EqualTo(new[] { "energyShop" }), "The original handler must execute before hiding it.");
            fixture.Click("catalogTab1");
            yield return Until(() => fixture.Reads.Count(key => key == "sky") == 1);
            Assert.That(fixture.Map.Require<GameObject>("catalogSelected1").activeSelf, Is.True);
            int normalReads = fixture.Reads.Count(value => value == "normal");
            for (int click = 0; click < 2; click++)
            {
                fixture.Click("catalogTab0");
                yield return Until(() => fixture.Reads.Count(value => value == "normal") == normalReads + click + 1);
                Assert.That(fixture.Map.Require<GameButton>("catalogTab0").interactable, Is.True, "Rebinding the currently busy tab must restore its pre-click availability.");
            }
            fixture.Click("charge"); yield return Until(() => fixture.ItemName == "LocalSky");
            int skyReads = fixture.Reads.Count(value => value == "skystones");
            for (int click = 0; click < 2; click++)
            {
                fixture.Click("commerceSkyShop");
                yield return Until(() => fixture.Reads.Count(value => value == "skystones") == skyReads + click + 1);
                Assert.That(fixture.Map.Require<GameButton>("commerceSkyShop").interactable, Is.True, "The active sky header must accept the next same-category click after its own render.");
            }
            fixture.Click("store"); yield return Until(() => fixture.ItemName == "LocalNormal");
            fixture.Click("commerceEnergyShop"); fixture.Click("catalogTab1");
            Assert.That(fixture.Navigation, Is.EqualTo(new[] { "energyShop", "energyShop" }), "SetActive(false) must not permanently remove the reopened category action.");
            yield return Until(() => fixture.Reads.Count(key => key == "sky") == 2);
            Assert.That(fixture.Map.Require<GameObject>("catalogSelected1").activeSelf, Is.True);
            Assert.That(fixture.Map.Require<GameText>("status").text, Is.Empty);
            Assert.That(fixture.Submits, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ArenaTabsStillHandleClicksAfterTheNormalRoundTrip()
        {
            using var fixture = new Fixture("arena"); yield return Wait(fixture.Open());
            foreach (string key in new[] { "glory", "trials", "constellation" }) fixture.Click(key);
            Assert.That(fixture.Navigation, Is.EqualTo(new[] { "glory", "trials", "constellation" }));
            fixture.Click("store"); yield return Until(() => fixture.ItemName == "LocalNormal");
            fixture.Click("exchange"); yield return Until(() => fixture.ItemName == "LocalArena");
            foreach (string key in new[] { "glory", "trials", "constellation" }) fixture.Click(key);
            Assert.That(fixture.Navigation, Is.EqualTo(new[] { "glory", "trials", "constellation", "glory", "trials", "constellation" }),
                "Each real tab needs its category handler after being disabled and shown again.");
            Assert.That(fixture.Submits, Is.Zero);
        }

        [UnityTest]
        public IEnumerator LatePurchaseRefreshCannotOverwriteTheNewlyClickedCashCategory()
        {
            using var fixture = new Fixture("normal") { HoldRefresh = true }; yield return Wait(fixture.Open());
            fixture.BeginPurchase(); yield return Until(() => fixture.Reads.Count == 2);
            Assert.That(fixture.Submits, Is.EqualTo(1)); Assert.That(fixture.Windows.IsOverlayOpen("shop/purchase"), Is.False);
            fixture.Click("charge"); yield return Until(() => fixture.ItemName == "LocalSky");
            Assert.That(fixture.Map.Require<GameObject>("selectedRail.skystones").activeSelf, Is.True);
            fixture.Refresh.SetResult(Quote("normal", "LateNormal")); yield return null;
            Assert.That(fixture.ItemName, Is.EqualTo("LocalSky"), "The already-closed purchase's old read cannot replace the newer category's actual rows.");
            Assert.That(fixture.Map.Require<GameObject>("selectedRail.skystones").activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator PurchaseRefreshStillUpdatesTheCurrentCategoryWithoutNavigation()
        {
            using var fixture = new Fixture("normal") { HoldRefresh = true }; yield return Wait(fixture.Open());
            fixture.BeginPurchase(); yield return Until(() => fixture.Reads.Count == 2);
            Assert.That(fixture.Windows.IsOverlayOpen("shop/purchase"), Is.False);
            fixture.Refresh.SetResult(Quote("normal", "CurrentRefreshed")); yield return Until(() => fixture.ItemName == "CurrentRefreshed");
            Assert.That(fixture.Submits, Is.EqualTo(1)); Assert.That(fixture.Map.Require<GameObject>("selectedRail.normal").activeSelf, Is.True);
        }

        static IEnumerator Wait(Task task) { yield return Until(() => task.IsCompleted); task.GetAwaiter().GetResult(); }
        static IEnumerator Until(Func<bool> done)
        {
            float end = Time.realtimeSinceStartup + 5;
            while (!done()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), "Local controlled action did not finish."); yield return null; }
        }
    }
}
#endif
