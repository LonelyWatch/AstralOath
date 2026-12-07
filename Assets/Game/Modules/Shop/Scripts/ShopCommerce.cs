using System;
using System.Collections.Generic;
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
    public sealed partial class ShopWindowBinder
    {
        ShopIntents commerceIntents;
        Func<string, CancellationToken, Task<ShopPageDto>> commerceRead;
        Func<ShopExchangeDto, CancellationToken, Task<ShopReceiptDto>> commerceSubmit;
        string commerceCategory = "arena";
        int catalogRead;
        RectTransform firstListAdornment;
        readonly Dictionary<string, ShopCurrencyDto> commerceWallet = new Dictionary<string, ShopCurrencyDto>(StringComparer.Ordinal);

        public Func<ShopGrant, Task> PurchaseReceived { private get; set; }

        public void ConfigureCommerce(ShopIntents intents,
            Func<string, CancellationToken, Task<ShopPageDto>> readCatalog,
            Func<ShopExchangeDto, CancellationToken, Task<ShopReceiptDto>> submit, string category = "arena")
        {
            commerceIntents = intents ?? throw new ArgumentNullException(nameof(intents));
            commerceRead = readCatalog ?? throw new ArgumentNullException(nameof(readCatalog));
            commerceSubmit = submit ?? throw new ArgumentNullException(nameof(submit));
            commerceCategory = category;
        }

        Task<ShopPageDto> ReadPage(CancellationToken token) => commerceRead != null ? commerceRead(commerceCategory, token) : read(token);

        public async Task ChangeCategoryAsync(string category, CancellationToken token)
        {
            if (commerceRead == null || page == null) return;
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(page.Token, token);
            int generation = ++catalogRead;
            HideInspection();
            try
            {
                var next = await commerceRead(category, wait.Token);
                wait.Token.ThrowIfCancellationRequested();
                if (generation != catalogRead) return;
                commerceCategory = category;
                Render(next);
                view.Get<ScrollRect>("list").horizontalNormalizedPosition = 0;
                view.Get<GameText>("status").text = "";
            }
            catch (IOException) { if (!wait.IsCancellationRequested && generation == catalogRead) view.Get<GameText>("status").text = locale.Resolve("shop.network"); }
        }

        Task NavigateCommerce(string key, CancellationToken token)
        {
            if (commerceRead != null && (key == "store" || key == "charge" || key == "exchange"))
                return ChangeCategoryAsync(key == "store" ? "normal" : key == "charge" ? "skystones" : "arena", token);
            return Navigate(key, token);
        }

        void BindCommerce(BindingScope scope)
        {
            if (commerceRead == null) return;
            view.Get<GameButton>("exchange").Bind(scope, token => NavigateCommerce("exchange", token));
            view.Get<GameText>("inspectionLabel").text = locale.Resolve("commerce.inspection");
            for (int i = 0; i < 6; i++)
                view.Get<GameText>("catalogTabLabel" + i).text = locale.Resolve("commerce.category." + i);
            scope.Add(HideInspection);
        }

        void BindCategoryActions()
        {
            // Hiding a category intentionally unbinds GameButton. Bind the now-visible
            // controls to this page after SetActive, without changing shared lifecycle.
            foreach (string key in new[] { "glory", "trials", "constellation" })
            {
                var button = view.Get<GameButton>(key);
                if (button.isActiveAndEnabled) button.Bind(page, token => NavigateCommerce(key, token));
            }
            var energy = view.Get<GameButton>("commerceEnergyShop");
            if (energy.isActiveAndEnabled) energy.Bind(page, token => Navigate("energyShop", token));
            var sky = view.Get<GameButton>("commerceSkyShop");
            if (sky.isActiveAndEnabled) sky.Bind(page, token => ChangeCategoryAsync("skystones", token));
            for (int i = 0; i < 6; i++)
            {
                var button = view.Get<GameButton>("catalogTab" + i);
                if (!button.isActiveAndEnabled) continue;
                int index = i;
                button.Bind(page, token =>
                {
                    if (index == 0) return ChangeCategoryAsync("normal", token);
                    view.Get<GameText>("status").text = locale.Resolve("commerce.category.unavailable");
                    return Task.CompletedTask;
                });
            }
        }

        void PaintCommerce()
        {
            PaintMotion();
            foreach (string category in new[] { "arena", "normal", "skystones" })
            {
                bool selected = category == commerceCategory;
                view.Get<GameObject>("selectedRail." + category).SetActive(selected);
                Color tint = selected ? Color.white : (Color)new Color32(159, 164, 177, 160);
                var title = view.Get<GameText>("railTitle." + category);
                title.color = tint;
                title.fontStyle = selected ? title.fontStyle | TMPro.FontStyles.Bold : title.fontStyle & ~TMPro.FontStyles.Bold;
                view.Get<Image>("railIcon." + category).color = tint;
            }
            view.Get<GameObject>("arenaCurrencies").SetActive(commerceCategory == "arena");
            view.Get<GameObject>("commerceCurrencies").SetActive(commerceCategory != "arena");
            view.Get<GameObject>("normalTabs").SetActive(commerceCategory == "normal");
            foreach (string key in new[] { "arena", "glory", "trials", "constellation" })
                view.Get<GameObject>("arenaTab." + key).SetActive(commerceCategory == "arena");
            view.Get<GameObject>("seasonNote").SetActive(commerceCategory == "arena");
            view.Get<GameObject>("seasonLabel").SetActive(commerceCategory == "arena");
            view.Get<GameObject>("inspectionNote").SetActive(commerceCategory == "normal");
            ApplyCommerceCurrencies(state.currencies);
            var scroll = view.Get<ScrollRect>("list");
            var layout = view.Root.GetComponent<ShopLayout>();
            bool cashCatalog = commerceCategory == "skystones";
            // shop_item_short bg232x282, two native rows at290/9; Ref028
            // confirms232 horizontal pitch and281 vertical pitch in720 coordinates.
            float sourceToDesign = ((RectTransform)view.Root.transform).rect.height / 720;
            var cell = ShopItemLayout.CellForFrame(new Vector2(232, 282) * sourceToDesign);
            float scale = cashCatalog ? cell.y / layout.AuthoredCellSize.y : 1;
            layout.SetListDesign(cashCatalog ? cell : Vector2.zero, cashCatalog ? new Vector2(232, 281) * sourceToDesign : Vector2.zero, cashCatalog ? 580 * sourceToDesign : 0);
            foreach (Transform child in scroll.content)
            {
                if (!child.gameObject.activeSelf) continue;
                child.GetComponent<ShopItemLayout>().SetContentReference(cashCatalog ? layout.AuthoredCellSize.y : 0);
                if (!cashCatalog) continue;
                var bonus = (RectTransform)child.GetComponent<BindingMap>().Require<GameObject>("cashBonus").transform;
                // n_flag=(117,274), bg center=(116,141), size166x40*.9.
                bonus.sizeDelta = new Vector2(166, 40) * (.9f * sourceToDesign / scale);
                bonus.anchoredPosition = new Vector2(1, -8) * (sourceToDesign / scale);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)view.Root.transform);
            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            layout.SetListAdornment(cashCatalog ? firstListAdornment : null);
            BindCategoryActions();
        }

        public void ApplyCommerceCurrencies(ShopCurrencyDto[] currencies)
        {
            if (commerceRead == null || currencies == null) return;
            foreach (var currency in currencies)
                if (currency != null && !string.IsNullOrEmpty(currency.id) &&
                    (!commerceWallet.TryGetValue(currency.id, out var current) || currency.revision >= current.revision))
                    commerceWallet[currency.id] = currency;

            foreach (string key in new[] { "friendship", "energy", "leaf", "gold", "skystones" })
            {
                var map = view.Get<BindingMap>("currency." + key);
                map.gameObject.SetActive(commerceCategory == "normal" || key == "gold" || key == "skystones");
                commerceWallet.TryGetValue(key, out var value);
                map.Require<GameText>("value").text = value == null ? "—" : value.naturalCap > 0
                    ? value.balance.ToString("N0") + "/" + value.naturalCap.ToString("N0") : value.balance.ToString("N0");
            }
            if (commerceWallet.TryGetValue("conquest_point", out var conquest))
                view.Get<GameText>("balance").text = conquest.balance.ToString("N0");
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)view.Root.transform);
        }

        Sprite CurrencyArt(string currency) => string.IsNullOrEmpty(currency) || currency == "CNY"
            ? null : view.Get<Image>("art." + currency).sprite;

        Task ConfirmCommerce(ShopOfferDto offer)
        {
            windows.ShowOverlay("shop/purchase", scope =>
            {
                var purchasePage = page;
                string category = commerceCategory;
                int generation = catalogRead;
                var purchase = new ShopPurchase(view.Get<BindingMap>("purchase"));
                if (FadePanel != null) _ = FadePanel(purchase.Root, true);
                closeModal = async () =>
                {
                    if (FadePanel != null && !await FadePanel(purchase.Root, false)) return;
                    if (!scope.Token.IsCancellationRequested) windows.CloseOverlay("shop/purchase");
                };
                scope.Add(() => { closeModal = null; });
                var binder = new ShopPurchaseBinder(purchase, locale, commerceIntents, commerceSubmit, CurrencyArt);
                binder.Open(scope, state, offer, view.Get<Image>("art." + offer.id).sprite, CurrencyArt(offer.currency),
                    closeModal, async receipt =>
                    {
                        if (purchasePage.Token.IsCancellationRequested || page != purchasePage || generation != catalogRead) return;
                        generation = ++catalogRead;
                        var next = await commerceRead(category, purchasePage.Token);
                        purchasePage.Token.ThrowIfCancellationRequested();
                        if (page != purchasePage || generation != catalogRead) return;
                        Render(next);
                        view.Get<GameText>("status").text = string.Format(locale.Resolve("shop.received"), offer.name);
                    }, token => commerceRead(commerceCategory, token),
                    async grant =>
                    {
                        if (purchasePage.Token.IsCancellationRequested || page != purchasePage) return;
                        ApplyCommerceCurrencies(grant.Receipt.page.currencies);
                        if (PurchaseReceived != null) await PurchaseReceived(grant);
                    });
            });
            return Task.CompletedTask;
        }

        void Inspect(ShopOfferDto offer, RectTransform origin)
        {
            var map = view.Get<BindingMap>("itemTooltip");
            map.gameObject.SetActive(true);
            string resource = offer.material;
            string kind = locale.Resolve(offer.period == "directory" ? "commerce.kind.selectbox" : ShopPurchaseBinder.KindKey(resource));
            string name = resource == "energy" || resource == "flags" ? locale.Resolve("commerce.item." + resource)
                : resource == "skystones" ? locale.Resolve("commerce.cash.skystones") : offer.name;
            map.Require<Image>("tooltipIcon").sprite = offer.period == "directory" || string.IsNullOrEmpty(offer.icon)
                ? view.Get<Image>("art." + offer.id).sprite : view.Get<Image>("art." + offer.icon).sprite;
            map.Require<Image>("tooltipItemBackground").sprite = view.Get<Image>(resource == "skystones" ? "art.quality3" : "art.quality1").sprite;
            string description = offer.period == "directory" ? string.Join("\n", offer.entries ?? Array.Empty<string>()) : offer.description;
            ItemTooltipBinder.Show(map, origin, kind, name, description ?? "", 375,
                string.Format(locale.Resolve("commerce.ownedTooltip"), offer.owned), preferRight: false);
        }

        void HideInspection()
        {
            if (commerceRead == null || !view.Root) return;
            view.Get<BindingMap>("itemTooltip").gameObject.SetActive(false);
        }
    }
}
