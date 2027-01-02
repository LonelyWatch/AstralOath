#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Shop;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class CommerceUiTests
    {
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => key switch
            {
                "common.quantity.count" => "{0}/{1}", "commerce.owned" => "持有{0}",
                "commerce.buy" => "购买", "commerce.remaining" => "剩余{0}", _ => key
            };
        }

        sealed class Surface : IDisposable
        {
            internal readonly GameObject Canvas;
            internal readonly BindingMap Map;
            internal readonly BindingScope Scope = new BindingScope(default);
            internal Surface(string name)
            {
                var source = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(
                    "Assets/Game/Modules/Shop/Res/Prefab/" + name + ".prefab");
                Assert.That(source, Is.Not.Null, "The actual commerce popup is missing.");
                Canvas = new GameObject("CommerceCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                Canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var root = Object.Instantiate(source, Canvas.transform, false);
                Map = root.GetComponent<BindingMap>();
            }
            public void Dispose() { Scope.Dispose(); Object.DestroyImmediate(Canvas); }
        }

        static ShopOfferDto Offer(string id, int max = 88) => new ShopOfferDto
        {
            id = id, name = id, material = "energy", payment = "exchange", currency = "leaf",
            price = 1, quantity = 80, maxQuantity = max, period = "none", description = "Fixed local test data"
        };
        static ShopPageDto Page(string revision, params ShopOfferDto[] offers) => new ShopPageDto
        {
            revision = revision, offers = offers,
            currencies = new[] { new ShopCurrencyDto { id = "leaf", balance = 88 }, new ShopCurrencyDto { id = "skystones", balance = 100 } }
        };
        static IEnumerator Until(Func<bool> done)
        {
            float deadline = Time.realtimeSinceStartup + 5;
            while (!done()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline)); yield return null; }
        }

        [UnityTest]
        public IEnumerator ChangingFromEmptyLeafToAffordableStonesRestoresAllCaptionPages()
        {
            using var surface = new Surface("WalletBuy");
            var leaf=Offer("energy.leaf",0);
            var stones=Offer("energy.stones");
            stones.currency="skystones";stones.price=30;
            var page=Page("energy",leaf,stones);page.currencies[0].balance=0;
            var binder=new WalletBuyBinder(new WalletBuy(surface.Map),new Labels(),new ShopIntents(),
                (_,__)=>Task.FromResult(page),(_,__)=>throw new InvalidOperationException());
            var open=binder.OpenAsync(surface.Scope,"energy",()=>Task.CompletedTask);
            yield return Until(()=>open.IsCompleted);
            open.GetAwaiter().GetResult();
            var confirm=surface.Map.Require<GameButton>("confirm");
            var label=surface.Map.Require<GameText>("confirmLabel");
            Assert.That(label.text, Is.EqualTo("购买"));
            yield return null;
            for(int i=0;i<4;i++)
            {
                Assert.That(confirm.interactable,Is.False);
                surface.Map.Require<GameButton>("option1").onClick.Invoke();
                Assert.That(confirm.interactable,Is.True);
                yield return null;
                Canvas.ForceUpdateCanvases();
                foreach(var graphic in label.GetComponentsInChildren<Graphic>())
                    Assert.That(graphic.canvasRenderer.GetColor().r,Is.EqualTo(1f).Within(.01f),graphic.name);
                surface.Map.Require<GameButton>("option0").onClick.Invoke();
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator WalletOptionPressKeepsTheQuoteArtworkBright()
        {
            using var surface = new Surface("WalletBuy");
            var friendship = Offer("flags.friendship");
            friendship.material = "flags";
            friendship.currency = "friendship";
            var skystones = Offer("flags.skystones");
            skystones.material = "flags";
            skystones.currency = "skystones";
            var binder = new WalletBuyBinder(new WalletBuy(surface.Map), new Labels(), new ShopIntents(),
                (_, __) => Task.FromResult(Page("flags", friendship, skystones)),
                (_, __) => throw new InvalidOperationException("Selecting an option must not purchase it."));
            var opening = binder.OpenAsync(surface.Scope, "flags", () => Task.CompletedTask);
            yield return Until(() => opening.IsCompleted);
            opening.GetAwaiter().GetResult();

            var option = surface.Map.Require<GameButton>("option1");
            var payment = surface.Map.Require<Image>("costIcon1");
            var reward = surface.Map.Require<Image>("grantIcon1");
            var pointer = new PointerEventData(null);
            Canvas.ForceUpdateCanvases();
            var paymentColor = payment.canvasRenderer.GetColor();
            var rewardColor = reward.canvasRenderer.GetColor();
            option.OnPointerEnter(pointer);
            option.OnPointerDown(pointer);
            Assert.That(payment.canvasRenderer.GetColor(), Is.EqualTo(paymentColor));
            Assert.That(reward.canvasRenderer.GetColor(), Is.EqualTo(rewardColor));
            Assert.That(surface.Map.Require<GameObject>("selected1").activeSelf, Is.False);

            option.OnPointerUp(pointer);
            option.OnPointerClick(pointer);
            Assert.That(surface.Map.Require<GameObject>("selected1").activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator WalletOptionsUseTheQuoteAndRetainOneUncertainIntentAcrossReopen()
        {
            var leaf = Offer("energy.leaf", 1);
            var sky = Offer("energy.skystones", 3); sky.currency = "skystones"; sky.price = 30; sky.quantity = 60;
            var quote = Page("first", leaf, sky);
            var intents = new ShopIntents();
            var sent = new List<ShopExchangeDto>();
            var reply = new TaskCompletionSource<ShopReceiptDto>();
            Task<ShopReceiptDto> Send(ShopExchangeDto command, CancellationToken _) { sent.Add(command); return reply.Task; }
            using (var first = new Surface("WalletBuy"))
            {
                var binder = new WalletBuyBinder(new WalletBuy(first.Map), new Labels(), intents,
                    (_, __) => Task.FromResult(quote), Send);
                var opening = binder.OpenAsync(first.Scope, "energy", () => Task.CompletedTask);
                yield return Until(() => opening.IsCompleted); opening.GetAwaiter().GetResult();
                Assert.That(first.Map.Require<GameText>("cost0").text, Is.EqualTo("1"));
                Assert.That(first.Map.Require<GameText>("grant0").text, Is.EqualTo("80"));
                Assert.That(first.Map.Require<GameText>("cost1").text, Is.EqualTo("30"));
                Assert.That(first.Map.Require<GameText>("grant1").text, Is.EqualTo("60"));
                first.Map.Require<GameButton>("option1").onClick.Invoke();
                first.Map.Require<GameButton>("confirm").onClick.Invoke();
                first.Map.Require<GameButton>("confirm").onClick.Invoke();
                Assert.That(sent.Count, Is.EqualTo(1), "Busy clicks cannot dispatch a second purchase.");
                Assert.That(sent[0].offerId, Is.EqualTo(sky.id));
                Assert.That(sent[0].quantity, Is.EqualTo(1));
                first.Scope.Dispose();
                reply.SetException(new IOException("network"));
                yield return null;
                Assert.That(intents.Pending(sky.id), Is.Not.Null);
            }
            reply = new TaskCompletionSource<ShopReceiptDto>();
            using (var retry = new Surface("WalletBuy"))
            {
                bool closed = false;
                ShopGrant grant = null;
                var changedSky = Offer(sky.id, 3); changedSky.currency = "skystones"; changedSky.quantity = 90;
                var binder = new WalletBuyBinder(new WalletBuy(retry.Map), new Labels(), intents,
                    (_, __) => Task.FromResult(Page("changed", leaf, changedSky)), Send);
                var opening = binder.OpenAsync(retry.Scope, "energy", () => { closed = true; return Task.CompletedTask; },
                    reward => { grant = reward; return Task.CompletedTask; });
                yield return Until(() => opening.IsCompleted); opening.GetAwaiter().GetResult();
                Assert.That(retry.Map.Require<GameObject>("selected1").activeSelf, Is.True);
                Assert.That(retry.Map.Require<GameButton>("option0").interactable, Is.False);
                retry.Map.Require<GameButton>("confirm").onClick.Invoke();
                Assert.That(sent.Count, Is.EqualTo(2));
                Assert.That(sent[1].requestId, Is.EqualTo(sent[0].requestId));
                Assert.That(sent[1].revision, Is.EqualTo("first"));
                reply.SetResult(new ShopReceiptDto { requestId = sent[1].requestId, offerId = sky.id, quantity = 1, page = quote });
                yield return Until(() => closed && grant != null);
                Assert.That(grant.Quantity, Is.EqualTo(60));
                Assert.That(grant.Receipt.requestId, Is.EqualTo(sent[0].requestId));
                Assert.That(grant.Icon, Is.SameAs(retry.Map.Require<Image>("art.energy").sprite));
                Assert.That(intents.Pending(sky.id), Is.Null);
            }
        }

        // 无参数，返回 IEnumerator。弱网购买时立即出现按键反馈，校验成交后领奖与关闭弹板同时开始。
        [UnityTest]
        public IEnumerator PurchaseAcknowledgesInputBeforeReceiptAndOverlapsClose()
        {
            using var purchase = new Surface("ShopPurchase");
            var item = Offer("energy.leaf");
            var page = Page("first", item);
            var reply = new TaskCompletionSource<ShopReceiptDto>();
            var fade = new TaskCompletionSource<bool>();
            var sent = new List<ShopExchangeDto>();
            bool closing = false, presented = false, refreshed = false;
            new ShopPurchaseBinder(new ShopPurchase(purchase.Map), new Labels(), new ShopIntents(),
                (request, _) => { sent.Add(request); return reply.Task; }).Open(purchase.Scope, page, item, null, null,
                () => { closing = true; return fade.Task; },
                _ => { refreshed = true; return Task.CompletedTask; }, null,
                _ => { presented = true; return Task.CompletedTask; });
            var button = purchase.Map.Require<GameButton>("confirm");
            button.onClick.Invoke();
            button.onClick.Invoke();
            Assert.That(sent.Count, Is.EqualTo(1));
            Assert.That(presented || closing || refreshed, Is.False);
            var feedback = button.GetComponent<CanvasGroup>();
            Assert.That(feedback && feedback.alpha > 0 && feedback.alpha < 1, Is.True, "提交时需有即时动效");
            reply.SetResult(new ShopReceiptDto { requestId = sent[0].requestId, offerId = item.id,
                quantity = sent[0].quantity, page = page });
            yield return Until(() => closing);
            Assert.That(presented, Is.True, "奖励可以与弹板淡出同时开始");
            Assert.That(refreshed, Is.False);
            fade.SetResult(true);
            yield return Until(() => refreshed && feedback.alpha == 1f);
            Assert.That(sent.Count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ShopQuantityRetriesTheOriginalTotalAndCashNeverSubmits()
        {
            var item = Offer("energy.leaf"); var quote = Page("first", item);
            var intents = new ShopIntents(); var sent = new List<ShopExchangeDto>();
            Task<ShopReceiptDto> Send(ShopExchangeDto command, CancellationToken _)
            { sent.Add(command); return Task.FromException<ShopReceiptDto>(new IOException("network")); }
            using (var purchase = new Surface("ShopPurchase"))
            {
                new ShopPurchaseBinder(new ShopPurchase(purchase.Map), new Labels(), intents, Send).Open(
                    purchase.Scope, quote, item, null, null, () => Task.CompletedTask, _ => Task.CompletedTask, null);
                purchase.Map.Require<BindingMap>("quantity").Require<GameButton>("maximum").onClick.Invoke();
                Assert.That(purchase.Map.Require<GameText>("price").text, Is.EqualTo("88"));
                purchase.Map.Require<GameButton>("confirm").onClick.Invoke();
                yield return Until(() => sent.Count == 1);
                Assert.That(sent[0].quantity, Is.EqualTo(88));
            }
            item = Offer("energy.leaf", 3);
            using (var retry = new Surface("ShopPurchase"))
            {
                new ShopPurchaseBinder(new ShopPurchase(retry.Map), new Labels(), intents, Send).Open(
                    retry.Scope, Page("changed", item), item, null, null, () => Task.CompletedTask, _ => Task.CompletedTask, null);
                var quantity = retry.Map.Require<BindingMap>("quantity");
                Assert.That(quantity.Require<GameText>("count").text, Is.EqualTo("88/88"));
                Assert.That(quantity.Require<Slider>("slider").interactable, Is.False);
                retry.Map.Require<GameButton>("confirm").onClick.Invoke();
                yield return Until(() => sent.Count == 2);
                Assert.That(sent[1].quantity, Is.EqualTo(88));
                Assert.That(sent[1].requestId, Is.EqualTo(sent[0].requestId));
                Assert.That(sent[1].revision, Is.EqualTo("first"));
            }
            var cash = Offer("skystones.30", 0); cash.payment = "cash"; cash.displayPrice = "6元";
            cash.material = "skystones"; cash.quantity = cash.bonusQuantity = 30;
            using (var purchase = new Surface("ShopPurchase"))
            {
                new ShopPurchaseBinder(new ShopPurchase(purchase.Map), new Labels(), intents, Send).Open(
                    purchase.Scope, Page("cash", cash), cash, null, null, () => Task.CompletedTask, _ => Task.CompletedTask, null);
                Assert.That(purchase.Map.Require<GameObject>("cash").activeSelf, Is.True);
                Assert.That(purchase.Map.Require<GameObject>("regular").activeSelf, Is.False);
                Assert.That(purchase.Map.Require<GameText>("price").text, Is.EqualTo("6元"));
                purchase.Map.Require<GameButton>("confirm").onClick.Invoke();
                Assert.That(sent.Count, Is.EqualTo(2));
                Assert.That(intents.Pending(cash.id), Is.Null);
                var toast=GameToast.ForInstance(purchase.Map.Require<GameObject>("messageChrome"));
                Assert.That(toast.Root.activeInHierarchy,Is.True);
                Assert.That(toast.Message.text,Is.EqualTo("commerce.cash.unavailable"));
                Assert.That(purchase.Map.Require<GameText>("status").text,Is.Empty);
                Assert.That(toast.Root.transform.GetSiblingIndex(),Is.EqualTo(purchase.Map.transform.childCount-1));
                purchase.Scope.Dispose();
                Assert.That(toast.Root.activeSelf,Is.False);
            }
        }
    }
}
#endif
