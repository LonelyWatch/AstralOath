using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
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
        static readonly string[] StoreTabs={"normal","sky","transmit","powder"};
        readonly List<(ShopOfferDto offer,ShopItemBinder row)> timedItems=new List<(ShopOfferDto,ShopItemBinder)>();
        DateTimeOffset serverTime;
        double sampledAt;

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

        void SetServerClock(ShopPageDto next)
        {
            timedItems.Clear();
            sampledAt=Time.realtimeSinceStartupAsDouble;
            if(!DateTimeOffset.TryParse(next.serverTimeUtc,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out serverTime))
                serverTime=DateTimeOffset.UtcNow;
        }

        void BindTimers(BindingScope owner)
        {
            if(timedItems.Count==0)return;
            var deadlines=new List<(DateTimeOffset end,ShopOfferDto offer,ShopItemBinder row)>();
            foreach(var item in timedItems)
                if(DateTimeOffset.TryParse(item.offer.endsAtUtc,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var end)
                   && end>serverTime)
                    deadlines.Add((end,item.offer,item.row));
            if(deadlines.Count==0)return;
            var clock=view.Get<GameText>("updateClock");
            double nextTick=0;
            void Tick()
            {
                double now=Time.realtimeSinceStartupAsDouble;
                if(owner.Token.IsCancellationRequested||now<nextTick)return;
                nextTick=now+1;
                var current=serverTime.AddSeconds(now-sampledAt);
                DateTimeOffset? reset=null;
                foreach(var entry in deadlines)
                {
                    TimeSpan left=entry.end-current;
                    if(left<=TimeSpan.Zero)
                    {
                        if(closeModal!=null) return;
                        // The quoted banner or free daily item changed. Never
                        // advance its quota client-side, re-read the catalog.
                        nextTick=now+30;
                        _=RefreshExpired(owner);
                        return;
                    }
                    entry.row.UpdateDeadline(entry.offer,left,locale);
                    if(commerceCategory=="powder"&&entry.offer.period=="rotation"&&(!reset.HasValue||entry.end<reset.Value))
                        reset=entry.end;
                }
                if(!reset.HasValue)return;
                var time=reset.Value-current;
                clock.gameObject.SetActive(true);
                clock.text=time.Days>0?string.Format(locale.Resolve("shop.clock"),time.Days,time.Hours)
                    :string.Format(locale.Resolve("shop.clock.short"),time.Hours,time.Minutes);
            }
            Canvas.willRenderCanvases+=Tick;
            owner.Add(()=>Canvas.willRenderCanvases-=Tick);
            Tick();
        }

        async Task RefreshExpired(BindingScope owner)
        {
            try { await ChangeCategoryAsync(commerceCategory,owner.Token); }
            catch(OperationCanceledException) when(owner.Token.IsCancellationRequested) { }
        }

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
                notice.Hide();
            }
            catch (IOException) { if (!wait.IsCancellationRequested && generation == catalogRead) Feedback(locale.Resolve("shop.network")); }
        }

        Task NavigateCommerce(string key, CancellationToken token)
        {
            if (commerceRead != null && (key == "store" || key == "charge" || key == "exchange" || key == "packages"))
                return ChangeCategoryAsync(key == "store" ? "normal" : key == "charge" ? "skystones" : key=="packages"?"packs":"arena", token);
            return Navigate(key, token);
        }

        void BindCommerce(BindingScope scope)
        {
            if (commerceRead == null) return;
            view.Get<GameButton>("exchange").Bind(scope, token => NavigateCommerce("exchange", token));
            view.Get<GameText>("inspectionLabel").text = locale.Resolve("commerce.inspection");
            for (int i = StoreTabs.Length; i < 6; i++)
                view.Get<GameButton>("catalogTab"+i).gameObject.SetActive(false);
            scope.Add(HideInspection);
        }

        void BindCategoryActions()
        {
            // Hiding a category intentionally unbinds GameButton. Bind the now-visible
            // controls to this page after SetActive, without changing shared lifecycle.
            foreach (string key in new[] { "refresh", "glory", "trials", "constellation" })
            {
                var button = view.Get<GameButton>(key);
                if (button.isActiveAndEnabled) button.Bind(page, token => NavigateCommerce(key, token));
            }
            var energy = view.Get<GameButton>("commerceEnergyShop");
            if (energy.isActiveAndEnabled) energy.Bind(page, token => Navigate("energyShop", token));
            var sky = view.Get<GameButton>("commerceSkyShop");
            if (sky.isActiveAndEnabled) sky.Bind(page, token => ChangeCategoryAsync("skystones", token));
            for (int i = 0; i < StoreTabs.Length; i++)
            {
                var button = view.Get<GameButton>("catalogTab" + i);
                if (!button.isActiveAndEnabled) continue;
                int index = i;
                button.KeepBrightnessOnPress=true;
                button.Bind(page, token => ChangeCategoryAsync(commerceCategory=="packs"?"packs":StoreTabs[index],token));
            }
        }

        void PaintCommerce()
        {
            PaintMotion();
            bool packs=commerceCategory=="packs";
            bool store=Array.IndexOf(StoreTabs,commerceCategory)>=0;
            view.Get<GameButton>("refresh").gameObject.SetActive(commerceCategory=="arena");
            foreach (string category in new[] { "arena", "normal", "skystones", "packs" })
            {
                bool selected = category=="normal"?store:category==commerceCategory;
                view.Get<GameObject>("selectedRail." + category).SetActive(selected);
                Color tint = selected ? Color.white : (Color)new Color32(159, 164, 177, 160);
                var title = view.Get<GameText>("railTitle." + category);
                title.color = tint;
                title.fontStyle = selected ? title.fontStyle | TMPro.FontStyles.Bold : title.fontStyle & ~TMPro.FontStyles.Bold;
                view.Get<Image>("railIcon." + category).color = tint;
            }
            view.Get<GameObject>("arenaCurrencies").SetActive(commerceCategory == "arena");
            view.Get<GameObject>("commerceCurrencies").SetActive(commerceCategory != "arena");
            var tabs=(RectTransform)view.Get<GameObject>("normalTabs").transform;
            tabs.gameObject.SetActive(store||packs);
            var layoutGroup=tabs.GetComponent<HorizontalLayoutGroup>();
            layoutGroup.padding=new RectOffset(12,0,17,0);
            layoutGroup.childForceExpandWidth=false;
            for(int i=0;i<StoreTabs.Length;i++)
            {
                bool active=packs?i==0:commerceCategory==StoreTabs[i];
                var tab=view.Get<GameButton>("catalogTab"+i);
                tab.gameObject.SetActive(!packs||i==0);
                var width=tab.GetComponent<LayoutElement>();
                width.flexibleWidth=0; width.preferredWidth=264; width.minWidth=0;
                view.Get<GameObject>("catalogSelected"+i).SetActive(active);
                var label=view.Get<GameText>("catalogTabLabel"+i);
                label.text=locale.Resolve(packs?"shop.packs.level":"commerce.category."+i);
                label.fontSize=29;
                label.color=active?Color.white:new Color32(220,223,235,255);
            }
            bool free=state.offers.Any(item=>item.currency=="free"&&item.maxQuantity>0&&item.remaining>0&&!item.rankLocked);
            new NotificationBadgeBinder(view.Get<BindingMap>("catalogDot")).Set(free);
            if(packs||commerceCategory=="normal")
                new NotificationBadgeBinder(view.Get<BindingMap>(packs?"packsDot":"storeDot")).Set(free);
            foreach (string key in new[] { "arena", "glory", "trials", "constellation" })
                view.Get<GameObject>("arenaTab." + key).SetActive(commerceCategory == "arena");
            view.Get<GameObject>("seasonNote").SetActive(commerceCategory == "arena");
            view.Get<GameObject>("seasonLabel").SetActive(commerceCategory == "arena");
            view.Get<GameObject>("inspectionNote").SetActive(store);
            view.Get<GameText>("inspectionLabel").text=locale.Resolve(commerceCategory=="powder"?"shop.periodHint":"commerce.inspection");
            view.Get<GameText>("updateClock").gameObject.SetActive(false);
            ApplyCommerceCurrencies(state.currencies);
            var scroll = view.Get<ScrollRect>("list");
            var layout = view.Root.GetComponent<ShopLayout>();
            bool cashCatalog = commerceCategory == "skystones";
            scroll.content.GetComponent<GridLayoutGroup>().constraintCount=packs?1:2;
            // shop_item_short bg232x282, two native rows at290/9; Ref028
            // confirms232 horizontal pitch and281 vertical pitch in720 coordinates.
            float sourceToDesign = ((RectTransform)view.Root.transform).rect.height / 720;
            var cell = ShopItemLayout.CellForFrame(new Vector2(232, 282) * sourceToDesign);
            float scale = cashCatalog ? cell.y / layout.AuthoredCellSize.y : 1;
            if(packs)
                layout.SetListDesign(ShopItemLayout.CellForFrame(new Vector2(295,535)*sourceToDesign),
                    new Vector2(294,535)*sourceToDesign,546*sourceToDesign);
            // Two regular cash rows. ShopLayout reserves the measured protrusion
            // separately, so losing the last first-purchase flag keeps the rows still.
            else layout.SetListDesign(cashCatalog ? cell : Vector2.zero, cashCatalog ? new Vector2(232, 281) * sourceToDesign : Vector2.zero,
                cashCatalog?562*sourceToDesign:0);
            foreach (Transform child in scroll.content)
            {
                if (!child.gameObject.activeSelf) continue;
                child.GetComponent<ShopItemLayout>().SetContentReference(cashCatalog ? layout.AuthoredCellSize.y : 0);
                if (!cashCatalog) continue;
                var map=child.GetComponent<BindingMap>();
                var bonus = (RectTransform)map.Require<GameObject>("cashBonus").transform;
                // The source ribbon is drawn upside down; flip only its artwork.
                // Its transparent edges stay outside the visible 146x30 design box.
                bonus.GetComponent<Image>().type=Image.Type.Simple;
                bonus.localScale=new Vector3(1,-1,1);
                bonus.sizeDelta=new Vector2(166,54)*(sourceToDesign/scale);
                bonus.anchoredPosition=new Vector2(2.2f,-5.3f)*(sourceToDesign/scale);
                var caption=map.Require<GameText>("cashBonusLabel");
                caption.fontSize=19.8f;
                caption.fontStyle|=TMPro.FontStyles.Bold;
                caption.rectTransform.localScale=new Vector3(1,-1,1);
                caption.rectTransform.anchoredPosition=new Vector2(0,-4.1f)*(sourceToDesign/scale);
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

            foreach (string key in new[] { "friendship", "energy", "leaf", "gold", "skystones", "goldTransmitStones","silverTransmitStones","powder","voucher" })
            {
                var map = view.Get<BindingMap>("currency." + key);
                map.gameObject.SetActive(key=="gold"||key=="skystones"||
                    commerceCategory=="normal"&&(key=="friendship"||key=="energy"||key=="leaf")||
                    commerceCategory=="transmit"&&(key=="goldTransmitStones"||key=="silverTransmitStones")||
                    commerceCategory=="powder"&&key=="powder"||commerceCategory=="skystones"&&key=="voucher");
                commerceWallet.TryGetValue(key, out var value);
                map.Require<GameText>("value").text = value == null ? "—" : value.naturalCap > 0
                    ? value.balance.ToString("N0") + "/" + value.naturalCap.ToString("N0") : value.balance.ToString("N0");
            }
            if (commerceWallet.TryGetValue("conquest_point", out var conquest))
                view.Get<GameText>("balance").text = conquest.balance.ToString("N0");
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)view.Root.transform);
        }

        Sprite CurrencyArt(string currency) => string.IsNullOrEmpty(currency) || currency == "CNY" || currency=="free"
            ? null : view.Get<Image>("art." + currency).sprite;

        Task ConfirmCommerce(ShopOfferDto offer,float? directoryY=null,BindingMap directoryRow=null)
        {
            windows.ShowOverlay("shop/purchase", scope =>
            {
                var purchasePage = page;
                string category = commerceCategory;
                int generation = catalogRead;
                var purchase = new ShopPurchase(view.Get<BindingMap>("purchase"));
                var binder = new ShopPurchaseBinder(purchase, locale, commerceIntents, commerceSubmit, CurrencyArt)
                {
                    RewardIcon = RewardIcon,
                    RewardGrade = grade=>view.Get<Image>("rewardGrade"+grade).sprite,
                    TicketOdds = TicketOdds
                };
                if (FadePanel != null) _ = FadePanel(purchase.Root, true);
                async Task ClosePurchase()
                {
                    if (binder.TryCloseChances()) return;
                    if (FadePanel != null && !await FadePanel(purchase.Root, false)) return;
                    if (!scope.Token.IsCancellationRequested) windows.CloseOverlay("shop/purchase");
                }
                closeModal = async () =>
                {
                    await ClosePurchase();
                    if(directoryY.HasValue && scope.Token.IsCancellationRequested && !purchasePage.Token.IsCancellationRequested
                        && page==purchasePage && generation==catalogRead && closeModal==null)
                        await OpenDirectory(directoryY.Value);
                };
                scope.Add(() => { closeModal = null; });
                var product=Product(offer);
                binder.Open(scope, state, offer, product.icon, CurrencyArt(offer.currency),
                    ClosePurchase, async receipt =>
                    {
                        if (purchasePage.Token.IsCancellationRequested || page != purchasePage || generation != catalogRead) return;
                        generation = ++catalogRead;
                        ShopPageDto next;
                        try { next = await commerceRead(category, purchasePage.Token); }
                        catch (IOException) when (directoryY.HasValue && receipt.page.category==category)
                        {
                            // The exchange already committed. Keep the server's post-purchase quota if the refresh fails.
                            next=receipt.page;
                        }
                        purchasePage.Token.ThrowIfCancellationRequested();
                        if (page != purchasePage || generation != catalogRead) return;
                        Render(next);
                        if(directoryY.HasValue && closeModal==null)await OpenDirectory(directoryY.Value);
                        Feedback(string.Format(locale.Resolve("shop.received"), offer.name));
                    }, token => commerceRead(commerceCategory, token),
                    async grant =>
                    {
                        if (purchasePage.Token.IsCancellationRequested || page != purchasePage) return;
                        ApplyCommerceCurrencies(grant.Receipt.page.currencies);
                        if (PurchaseReceived != null) await PurchaseReceived(grant);
                    },product.stars,closeModal);
                if(directoryRow)
                {
                    var card=purchase.ShowDirectoryCard(scope,directoryRow);
                    new GearInspection(this,scope,(RectTransform)purchase.Root.transform).Bind(offer,card);
                }
            });
            return Task.CompletedTask;
        }

        void Inspect(ShopOfferDto offer, RectTransform origin)
        {
            if(!string.IsNullOrEmpty(offer.artifactId)&&InspectArtifact!=null)
            {
                InspectArtifact(offer.artifactId,origin);return;
            }
            var map = ShowInspection();
            string resource = offer.material;
            string kind = locale.Resolve(offer.period == "directory" ? "commerce.kind.selectbox" : ShopPurchaseBinder.KindKey(resource));
            string name = resource == "energy" || resource == "flags" ? locale.Resolve("commerce.item." + resource)
                : resource == "skystones" ? locale.Resolve("commerce.cash.skystones") : offer.name;
            map.Require<Image>("tooltipIcon").sprite = offer.icon=="token_stamina"||offer.icon=="token_pvpkey"||offer.icon=="token_crystal"
                ?view.Get<Image>("art."+offer.icon).sprite:Product(offer).icon;
            map.Require<Image>("tooltipItemBackground").sprite = view.Get<Image>(resource == "skystones" ? "art.quality3" : "art.quality1").sprite;
            string description = offer.period == "directory" ? string.Join("\n", offer.entries ?? Array.Empty<string>()) : offer.description;
            var footer=string.Format(locale.Resolve("commerce.ownedTooltip"),offer.owned);
            ItemTooltipBinder.Show(map, origin, kind, name, description ?? "",
                HoldTooltipBinding.FitDescription(map,description,footer),footer, preferRight: false);
        }

        BindingMap ShowInspection()
        {
            var map = view.Get<BindingMap>("itemTooltip");
            // The press belongs to the product until release. A raycastable tooltip immediately triggers pointer exit.
            foreach (var graphic in map.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget=false;
            map.transform.SetAsLastSibling();
            map.gameObject.SetActive(true);
            return map;
        }

        void InspectPackItem(string id, Image icon, Image frame)
        {
            var map=ShowInspection();
            map.Require<Image>("tooltipIcon").sprite=icon.sprite;
            map.Require<Image>("tooltipItemBackground").sprite=frame.sprite;
            // Only primary offer materials carry an owned count. An extra reward may have a
            // separate wallet entry, but its grant quantity is never the player's balance.
            long? owned = commerceWallet.TryGetValue(id=="leif"?"leaf":id,out var currency)
                ? currency.balance : state.offers.FirstOrDefault(offer=>offer.material==id)?.owned;
            string footer = owned.HasValue ? string.Format(locale.Resolve("commerce.ownedTooltip"),owned.Value) : null;
            string description = RewardItemText.Description(id);
            string kind = RewardItemText.Kind(id);
            ItemTooltipBinder.Show(map,icon.rectTransform,
                string.IsNullOrEmpty(kind)?locale.Resolve(ShopPurchaseBinder.KindKey(id)):kind,
                locale.Resolve("shop.rewardName."+id),description,
                HoldTooltipBinding.FitDescription(map,description,footer),footer,true);
        }

        void HideInspection()
        {
            if (commerceRead == null || !view.Root) return;
            HideArtifact?.Invoke();
            view.Get<BindingMap>("itemTooltip").gameObject.SetActive(false);
        }
    }
}
