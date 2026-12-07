using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Shop
{
    public sealed class ShopPurchaseBinder
    {
        readonly ShopPurchase view;
        readonly ILocaleService locale;
        readonly ShopIntents intents;
        readonly Func<ShopExchangeDto, CancellationToken, Task<ShopReceiptDto>> submit;
        readonly Func<string, Sprite> currencyArt;
        ShopOfferDto offer;
        ShopPageDto page;
        QuantitySelectBinder quantity;
        BindingScope owner;
        bool sending;

        public ShopPurchaseBinder(ShopPurchase view, ILocaleService locale, ShopIntents intents,
            Func<ShopExchangeDto, CancellationToken, Task<ShopReceiptDto>> submit, Func<string, Sprite> currencyArt = null)
        {
            this.view = view; this.locale = locale; this.intents = intents; this.submit = submit; this.currencyArt = currencyArt;
        }

        public void Open(BindingScope scope, ShopPageDto quote, ShopOfferDto offer, Sprite product, Sprite currency,
            Func<Task> close, Func<ShopReceiptDto, Task> received, Func<CancellationToken, Task<ShopPageDto>> refresh,
            Func<ShopGrant, Task> present = null)
        {
            owner = scope; page = quote; this.offer = offer;
            scope.Token.ThrowIfCancellationRequested();
            quantity = new QuantitySelectBinder(new QuantitySelect(view.Get<BindingMap>("quantity")), locale, scope, _ => Paint());
            view.Show();
            scope.Add(() => { this.offer = null; page = null; quantity = null; if (view.Root) view.Hide(); });
            view.Get<GameButton>("cancel").BindBack(scope, close);
            view.Get<GameButton>("confirm").Bind(scope, async token =>
            {
                if (sending || this.offer == null) return;
                var confirmedQuote = intents.DisplayOffer(this.offer);
                if (confirmedQuote.payment == "cash")
                {
                    view.Get<GameText>("status").text = locale.Resolve("commerce.cash.unavailable");
                    return;
                }
                if (intents.Pending(this.offer.id) == null && this.offer.maxQuantity < 1) return;
                sending = true;
                Paint();
                try
                {
                    var receipt = await intents.SubmitOfferAsync(this.offer, Math.Max(1, quantity.Value), page.revision, submit, token);
                    token.ThrowIfCancellationRequested();
                    await close();
                    if (present != null) await present(new ShopGrant(receipt, confirmedQuote, product, locale));
                    await received(receipt);
                }
                catch (IOException error)
                {
                    if (token.IsCancellationRequested) return;
                    view.Get<GameText>("status").text = locale.Resolve("commerce.error." + WalletBuyBinder.ErrorKey(error.Message));
                    if (intents.Pending(this.offer.id) == null && refresh != null)
                    {
                        try
                        {
                            var current = await refresh(token);
                            token.ThrowIfCancellationRequested();
                            var updated = current.offers.FirstOrDefault(item => item.id == this.offer.id);
                            if (updated == null) { await close(); return; }
                            page = current; this.offer = updated;
                            Range();
                        }
                        catch (IOException) { }
                    }
                }
                finally { sending = false; if (!token.IsCancellationRequested) Paint(); }
            }, () => !sending && this.offer != null && (this.offer.payment == "cash" || intents.Pending(this.offer.id) != null || this.offer.maxQuantity > 0));
            view.Get<Image>("icon").sprite = product;
            view.Get<Image>("cashProduct").sprite = product;
            view.Get<Image>("currencyIcon").sprite = currency;
            view.Get<GameText>("cancelLabel").text = locale.Resolve("arena.cancel");
            view.Get<GameText>("instruction").text = locale.Resolve("commerce.confirm");
            view.Get<GameText>("status").text = "";
            Range();
        }

        void Range()
        {
            var pending = intents.Pending(offer.id);
            if (pending != null) quantity.SetRange(pending.quantity, pending.quantity, pending.quantity);
            else if (offer.maxQuantity > 0) quantity.SetRange(1, offer.maxQuantity, 1);
            else quantity.SetRange(0, 0, 0);
            Paint();
        }

        void Paint()
        {
            if (owner.Token.IsCancellationRequested || offer == null) return;
            var display = intents.DisplayOffer(offer);
            bool cash = display.payment == "cash";
            var pending = intents.Pending(offer.id);
            bool multiple = !cash && (display.maxQuantity > 1 || (pending?.quantity ?? 0) > 1);
            view.SetPresentation(cash, multiple);
            quantity.SetInteractable(!sending && pending == null);
            view.Get<GameText>("title").text = cash ? display.name : locale.Resolve("commerce.purchase");
            view.Get<GameText>("name").text = display.name;
            view.Get<GameText>("kind").text = locale.Resolve(KindKey(display.material));
            view.Get<GameText>("description").text = display.description ?? "";
            view.Get<GameText>("remaining").text = display.limit > 0 ? string.Format(locale.Resolve("commerce.remaining"), display.remaining) : "";
            view.Get<GameText>("price").text = cash ? display.displayPrice : ((long)display.price * Math.Max(1, quantity.Value)).ToString("N0");
            if (currencyArt != null) view.Get<Image>("currencyIcon").sprite = currencyArt(display.currency);
            view.Get<GameText>("confirmLabel").text = locale.Resolve(pending != null ? "commerce.retry" : "commerce.buy");
            view.Get<GameButton>("confirm").interactable = !sending && (cash || pending != null || offer.maxQuantity > 0);
            if (cash)
            {
                view.Get<GameText>("cashDescription").text = locale.Resolve("commerce.cash.description");
                view.Get<GameText>("cashKind0").text = view.Get<GameText>("cashKind1").text = locale.Resolve("commerce.kind.currency");
                view.Get<GameText>("cashName0").text = view.Get<GameText>("cashName1").text = locale.Resolve("commerce.cash.skystones");
                view.Get<GameText>("cashCount0").text = display.bonusQuantity.ToString("N0");
                view.Get<GameText>("cashCount1").text = display.quantity.ToString("N0");
                view.Get<GameObject>("bonusRow").SetActive(display.bonusQuantity > 0);
                // First-purchase bonus metadata is a display state, never an economic limit.
                // Base cash remains unlimited when limit==0 and cannot submit a payment here.
                bool hasBonus = display.bonusQuantity > 0;
                string cashRemaining = display.limit > 0 ? string.Format(locale.Resolve("commerce.remaining"), display.remaining)
                    : hasBonus ? string.Format(locale.Resolve("commerce.remaining"), 1) : "";
                view.SetCashMetadata(hasBonus ? string.Format(locale.Resolve("commerce.cash.bonusCounter"), 1, 1) : "", cashRemaining, hasBonus);
            }
        }

        internal static string KindKey(string material) => material == "energy" || material == "flags" ? "commerce.kind.ticket"
            : material == "skystones" ? "commerce.kind.currency" : material == "ma_moragora1" ? "commerce.kind.skill"
            : material != null && material.StartsWith("ma_est", StringComparison.Ordinal) ? "commerce.kind.stone" : "commerce.kind.material";
    }
}
