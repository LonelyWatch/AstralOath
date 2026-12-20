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
    public sealed class WalletBuyBinder
    {
        readonly WalletBuy view;
        readonly ILocaleService locale;
        readonly ShopIntents intents;
        readonly Func<string, CancellationToken, Task<ShopPageDto>> read;
        readonly Func<ShopExchangeDto, CancellationToken, Task<ShopReceiptDto>> submit;
        ShopPageDto page;
        ShopOfferDto[] offers;
        BindingScope scope;
        GameToastBinder notice;
        Func<Task> close;
        Func<ShopGrant, Task> received;
        string resource;
        int selected;
        bool sending;
        int readGeneration;

        public WalletBuyBinder(WalletBuy view, ILocaleService locale, ShopIntents intents,
            Func<string, CancellationToken, Task<ShopPageDto>> read,
            Func<ShopExchangeDto, CancellationToken, Task<ShopReceiptDto>> submit)
        {
            this.view = view; this.locale = locale; this.intents = intents;
            this.read = read; this.submit = submit;
        }

        public async Task OpenAsync(BindingScope scope, string resource, Func<Task> close, Func<ShopGrant, Task> received = null)
        {
            if (resource != "flags" && resource != "energy") throw new ArgumentException("Wallet purchase resource must be flags or energy.", nameof(resource));
            this.scope = scope; this.resource = resource; this.close = close; this.received = received;
            int generation = ++readGeneration;
            page = null; offers = null; sending = false;
            scope.Token.ThrowIfCancellationRequested();
            view.Show();
            notice=new GameToastBinder(GameToast.ForInstance(view.Get<GameObject>("messageChrome")));
            scope.Add(notice.Hide);
            scope.Add(() => { if (this.scope != scope) return; page = null; offers = null; this.close = null; this.received = null; this.scope = null; if (view.Root) view.Hide(); });
            view.Get<GameButton>("cancel").BindBack(scope, close);
            view.Get<GameButton>("confirm").Bind(scope, Purchase, () => !sending && offers != null &&
                (intents.Pending(offers[selected].id) != null || offers[selected].maxQuantity > 0));
            for (int i = 0; i < 2; i++)
            {
                int index = i;
                var option = view.Get<GameButton>("option" + i);
                option.KeepBrightnessOnPress = true;
                option.Bind(scope, _ => { Select(index); return Task.CompletedTask; },
                    () => !sending && offers != null && !offers.Any(offer => intents.Pending(offer.id) != null));
            }
            Labels();
            view.Get<GameText>("status").text = "";
            try
            {
                var next = await DelayedLoadingHint.RunAsync(() => read(resource, scope.Token), () =>
                {
                    if (this.scope == scope && generation == readGeneration) notice.Show(locale.Resolve("arena.loading"),scope);
                }, scope.Token);
                scope.Token.ThrowIfCancellationRequested();
                if (this.scope != scope || generation != readGeneration) return;
                Render(next);
                notice.Hide();
            }
            catch (IOException) { if (!scope.Token.IsCancellationRequested && this.scope == scope && generation == readGeneration) notice.Show(locale.Resolve("shop.network"),scope); }
        }

        void Labels()
        {
            view.Get<GameText>("title").text = locale.Resolve("commerce.wallet." + resource);
            view.Get<GameText>("instruction").text = locale.Resolve("commerce.wallet." + resource + ".instruction");
            view.Get<GameText>("footer").text = locale.Resolve("commerce.wallet.sameOffer");
            view.Get<GameText>("cancelLabel").text = locale.Resolve("arena.cancel");
            view.Get<GameText>("confirmLabel").text = locale.Resolve("commerce.buy");
            view.Get<GameButton>("confirm").SetAvailability(false, false);
        }

        void Render(ShopPageDto next)
        {
            if (next?.offers == null || next.currencies == null || string.IsNullOrEmpty(next.revision)) throw new InvalidDataException("invalid_shop_quote");
            var choices = next.offers.Where(offer => offer.material == resource && offer.payment == "exchange").ToArray();
            if (choices.Length != 2) throw new InvalidDataException("invalid_wallet_choices");
            page = next; offers = choices;
            int pending = Array.FindIndex(offers, offer => intents.Pending(offer.id) != null);
            selected = pending >= 0 ? pending : Math.Max(0, Math.Min(selected, offers.Length - 1));
            Paint();
        }

        void Select(int index)
        {
            if (sending || offers == null || offers.Any(offer => intents.Pending(offer.id) != null)) return;
            selected = index;
            Paint();
        }

        void Paint()
        {
            if (offers == null || scope.Token.IsCancellationRequested) return;
            bool uncertain = offers.Any(offer => intents.Pending(offer.id) != null);
            for (int i = 0; i < offers.Length; i++)
            {
                var offer = intents.DisplayOffer(offers[i]);
                int quantity = intents.Pending(offer.id)?.quantity ?? 1;
                long cost = (long)offer.price * quantity;
                long owned = page.currencies.FirstOrDefault(currency => currency.id == offer.currency)?.balance ?? 0;
                view.Get<GameText>("cost" + i).text = cost.ToString();
                view.Get<GameText>("grant" + i).text = ((long)offer.quantity * quantity).ToString();
                var balance = view.Get<GameText>("owned" + i);
                balance.text = string.Format(locale.Resolve("commerce.owned"), owned);
                balance.color = owned >= cost ? new Color32(107, 193, 27, 255) : new Color32(220, 77, 65, 255);
                view.Get<Image>("costFrame" + i).sprite = view.Get<Image>("frame." + offer.currency).sprite;
                view.Get<Image>("grantFrame" + i).sprite = view.Get<Image>("frame." + offer.material).sprite;
                view.Get<Image>("costIcon" + i).sprite = view.Get<Image>("art." + offer.currency).sprite;
                view.Get<Image>("grantIcon" + i).sprite = view.Get<Image>("art." + offer.material).sprite;
                view.Get<GameObject>("selected" + i).SetActive(i == selected);
                view.Get<GameButton>("option" + i).SetAvailability(!uncertain, sending);
            }
            var active = offers[selected];
            bool retry = intents.Pending(active.id) != null;
            view.Get<GameButton>("confirm").SetAvailability(retry || active.maxQuantity > 0, sending);
            view.Get<GameText>("confirmLabel").text = locale.Resolve(retry ? "commerce.retry" : "commerce.buy");
        }

        async Task Purchase(CancellationToken token)
        {
            if (sending || offers == null) return;
            var offer = offers[selected];
            if (intents.Pending(offer.id) == null && offer.maxQuantity < 1) return;
            var quote = intents.DisplayOffer(offer);
            var icon = view.Get<Image>("art." + resource).sprite;
            var present = received;
            sending = true;
            Paint();
            try
            {
                var receipt = await intents.SubmitOfferAsync(offer, 1, page.revision, submit, token);
                token.ThrowIfCancellationRequested();
                Render(receipt.page);
                await close();
                if (present != null) await present(new ShopGrant(receipt, quote, icon, locale));
            }
            catch (IOException error)
            {
                if (token.IsCancellationRequested) return;
                notice.Show(locale.Resolve("commerce.error." + ErrorKey(error.Message)),scope);
                if (intents.Pending(offer.id) == null)
                {
                    try
                    {
                        var current = await read(resource, token);
                        token.ThrowIfCancellationRequested();
                        Render(current);
                    }
                    catch (IOException) { }
                }
            }
            finally { sending = false; if (!token.IsCancellationRequested) Paint(); }
        }

        internal static string ErrorKey(string code) => code is "shop_limit" or "insufficient_currency" or "resource_overflow" or "quote_changed"
            ? code : "network";
    }
}
