#if UNITY_EDITOR
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Shop;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class CommercePriceTests
    {
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => key == "common.quantity.count" ? "{0}/{1}" : key == "commerce.owned" ? "持有{0}" : key;
        }
        sealed class Popup : IDisposable
        {
            readonly GameObject canvas;
            internal readonly BindingMap Map;
            internal readonly BindingScope Scope = new BindingScope(default);
            internal Popup(string name)
            {
                var source = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/" + name + ".prefab");
                Assert.That(source, Is.Not.Null);
                canvas = new GameObject("PriceCanvas", typeof(RectTransform), typeof(Canvas)); canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                Map = Object.Instantiate(source, canvas.transform, false).GetComponent<BindingMap>();
                foreach (var button in Map.GetComponentsInChildren<GameButton>(true)) button.FeedbackSound = GameUiFeedback.Sound.Silent;
            }
            public void Dispose() { Scope.Dispose(); Object.DestroyImmediate(canvas); }
        }
        static ShopOfferDto Offer(string id, int price, int quantity, string currency, int maximum = 88) => new ShopOfferDto
        { id = id, name = id, material = "energy", price = price, quantity = quantity, currency = currency, maxQuantity = maximum, payment = "exchange", period = "none" };
        static ShopPageDto Page(string revision, params ShopOfferDto[] offers) => new ShopPageDto
        { revision = revision, offers = offers, currencies = new[] { new ShopCurrencyDto { id = "leaf", balance = 88 }, new ShopCurrencyDto { id = "skystones", balance = 100 } } };
        static Task<ShopReceiptDto> Uncertain(ShopExchangeDto command, CancellationToken token) => Task.FromException<ShopReceiptDto>(new IOException("network"));

        [Test]
        public void ReopenedQuantityPurchaseShowsTheOriginalUnitPriceAndTotal()
        {
            var intents = new ShopIntents();
            var original = Offer("energy.leaf", 1, 80, "leaf");
            using (var first = new Popup("ShopPurchase"))
            {
                new ShopPurchaseBinder(new ShopPurchase(first.Map), new Labels(), intents, Uncertain).Open(first.Scope, Page("first", original), original,
                    null, null, () => Task.CompletedTask, _ => Task.CompletedTask, null);
                first.Map.Require<BindingMap>("quantity").Require<GameButton>("maximum").onClick.Invoke();
                first.Map.Require<GameButton>("confirm").onClick.Invoke();
                Assert.That(intents.Pending(original.id)?.quantity, Is.EqualTo(88));
            }
            // A fresh DTO from a newer server quote. The unresolved command still belongs to the old quote.
            var changed = Offer("energy.leaf", 3, 60, "skystones", 2);
            using (var reopened = new Popup("ShopPurchase"))
            {
                new ShopPurchaseBinder(new ShopPurchase(reopened.Map), new Labels(), intents, Uncertain).Open(reopened.Scope, Page("changed", changed), changed,
                    null, null, () => Task.CompletedTask, _ => Task.CompletedTask, null);
                Assert.That(reopened.Map.Require<GameText>("price").text, Is.EqualTo("88"), "Never show264 for the already-dispatched88-cost intent.");
                Assert.That(reopened.Map.Require<BindingMap>("quantity").Require<GameText>("count").text, Is.EqualTo("88/88"));
                Assert.That(intents.Pending(original.id).revision, Is.EqualTo("first"));
            }
        }

        [Test]
        public void ReopenedWalletChoiceKeepsTheOriginalCostGrantAndCurrency()
        {
            var intents = new ShopIntents();
            var leaf = Offer("energy.leaf", 1, 80, "leaf"); var original = Offer("energy.skystones", 30, 60, "skystones");
            original.entries = new[] { "Original" };
            using (var first = new Popup("WalletBuy"))
            {
                new WalletBuyBinder(new WalletBuy(first.Map), new Labels(), intents, (_, __) => Task.FromResult(Page("first", leaf, original)), Uncertain)
                    .OpenAsync(first.Scope, "energy", () => Task.CompletedTask).GetAwaiter().GetResult();
                first.Map.Require<GameButton>("option1").onClick.Invoke(); first.Map.Require<GameButton>("confirm").onClick.Invoke();
                Assert.That(intents.Pending(original.id), Is.Not.Null);
                // Deliberately mutate the original response object as well: the display snapshot must be a deep copy.
                original.price = 999; original.quantity = 999; original.currency = "leaf";
                original.entries[0] = "MutatedResponse";
            }
            var changed = Offer("energy.skystones", 35, 70, "leaf");
            using (var reopened = new Popup("WalletBuy"))
            {
                new WalletBuyBinder(new WalletBuy(reopened.Map), new Labels(), intents, (_, __) => Task.FromResult(Page("changed", leaf, changed)), Uncertain)
                    .OpenAsync(reopened.Scope, "energy", () => Task.CompletedTask).GetAwaiter().GetResult();
                Assert.That(reopened.Map.Require<GameText>("cost1").text, Is.EqualTo("30"));
                Assert.That(reopened.Map.Require<GameText>("grant1").text, Is.EqualTo("60"));
                Assert.That(reopened.Map.Require<Image>("costIcon1").sprite, Is.SameAs(reopened.Map.Require<Image>("art.skystones").sprite));
                Assert.That(intents.Pending(changed.id).revision, Is.EqualTo("first"));
                var display = intents.DisplayOffer(changed);
                Assert.That(display.entries, Is.EqualTo(new[] { "Original" }));
                display.price = 999; display.entries[0] = "MutatedCaller";
                Assert.That(intents.DisplayOffer(changed).price, Is.EqualTo(30));
                Assert.That(intents.DisplayOffer(changed).entries, Is.EqualTo(new[] { "Original" }));
            }
        }

        [TestCase("quote_changed")]
        [TestCase("request_conflict")]
        public void DefinitiveRejectionClearsTheDisplayTogetherWithTheOriginalCommand(string code)
        {
            var intents = new ShopIntents();
            var original = Offer("energy.leaf", 1, 80, "leaf");
            Assert.Throws<IOException>(() => intents.SubmitOfferAsync(original, 3, "first",
                (_, __) => Task.FromException<ShopReceiptDto>(new IOException(code)), default).GetAwaiter().GetResult());
            Assert.That(intents.Pending(original.id), Is.Null);
            var current = Offer(original.id, 3, 60, "skystones");
            var display = intents.DisplayOffer(current);
            Assert.That(display.price, Is.EqualTo(3));
            Assert.That(display.quantity, Is.EqualTo(60));
            Assert.That(display.currency, Is.EqualTo("skystones"));
        }
    }
}
#endif
