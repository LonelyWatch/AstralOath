using System;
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
        readonly ShopWindow view;
        readonly ILocaleService locale;
        readonly WindowCoordinator windows;
        readonly ShopExchangeRequests requests;
        readonly Func<CancellationToken,Task<ShopPageDto>> read;
        readonly Func<string,string,CancellationToken,Task<ShopPageDto>> buy;
        readonly Func<Task> back;
        BindingScope page, timers;
        ProductSlot[] products=Array.Empty<ProductSlot>();
        string displayedCategory;

        // A fresh quote can change ownership and purchasing power for every item
        // without changing the cards. Carry the live controls and effects across it.
        sealed class ProductSlot
        {
            internal BindingScope Lifetime;
            internal ShopOfferDto Offer;
            internal BindingMap Map;
            internal ShopItemBinder Binder;

            internal bool CanDisplay(ShopOfferDto next)
            {
                var old=Offer;
                if(!Map || old.id!=next.id || old.name!=next.name || old.icon!=next.icon ||
                    old.artifactId!=next.artifactId || old.material!=next.material || old.quantity!=next.quantity ||
                    old.period!=next.period || old.currency!=next.currency || old.price!=next.price ||
                    old.payment!=next.payment || old.displayPrice!=next.displayPrice || old.bonusQuantity!=next.bonusQuantity ||
                    old.limit!=next.limit || old.remaining!=next.remaining || old.rankLocked!=next.rankLocked ||
                    old.requiredRank!=next.requiredRank || old.endsAtUtc!=next.endsAtUtc ||
                    old.entries?.Length!=next.entries?.Length || old.extraRewards?.Length!=next.extraRewards?.Length ||
                    (old.currency=="free" && (old.maxQuantity>0)!=(next.maxQuantity>0)))return false;
                for(int i=0;i<(old.extraRewards?.Length??0);i++)
                    if(old.extraRewards[i].id!=next.extraRewards[i].id || old.extraRewards[i].quantity!=next.extraRewards[i].quantity)
                        return false;
                return true;
            }
        }
        GameToastBinder notice;
        ShopPageDto state;
        const string Confirmation = "shop/confirm-exchange";
        const string Directory = "shop/season-directory";
        Func<Task> closeModal;
        public Func<GameObject,bool,Task<bool>> FadePanel { private get; set; }
        public Func<string,CancellationToken,Task> Navigate { get; set; }
        public Func<string,(Sprite icon,int stars)> ArtifactProduct { get; set; }
        public Action<string,RectTransform> InspectArtifact { get; set; }
        public Action HideArtifact { get; set; }
        public Func<string,CancellationToken,Task<(string name,int stars,float chance)[]>> TicketOdds { get; set; }

        public void ShowCurrencies(long? gold,long? crystals)
        {
            view.Get<GameText>("gold").text=gold?.ToString("N0")??"—";
            view.Get<GameText>("crystals").text=crystals?.ToString("N0")??"—";
            if(commerceRead!=null)
                ApplyCommerceCurrencies(new[]
                {
                    gold.HasValue ? new ShopCurrencyDto { id = "gold", balance = gold.Value } : null,
                    crystals.HasValue ? new ShopCurrencyDto { id = "skystones", balance = crystals.Value } : null,
                });
        }

        public ShopWindowBinder(ShopWindow view, ILocaleService locale, WindowCoordinator windows, ShopExchangeRequests requests,
            Func<CancellationToken,Task<ShopPageDto>> read, Func<string,string,CancellationToken,Task<ShopPageDto>> buy,
            Func<Task> back)
        {
            this.view=view; this.locale=locale; this.windows=windows; this.requests=requests; this.read=read;
            this.buy=buy; this.back=back;
        }

        public async Task OpenAsync(BindingScope scope)
        {
            page=scope;
            view.Show();
            notice=new GameToastBinder(GameToast.ForInstance(view.Get<GameObject>("messageChrome")));
            scope.Add(notice.Hide);
            scope.Add(() =>
            {
                timers?.Dispose();
                timers=null;
                foreach(var product in products)product?.Lifetime.Dispose();
                products=Array.Empty<ProductSlot>();
                timedItems.Clear();
                firstListAdornment=null;
                view.Hide();
            });
            view.Get<GameButton>("back").BindBack(scope, () => closeModal?.Invoke() ?? (windows.TryCloseOverlay() ? Task.CompletedTask : back()));
            foreach(string key in new[]{"packages","charge","store","skin","events"})
            {
                var button=view.Get<GameButton>(key);
                button.KeepBrightnessOnPress=true;
                button.Bind(scope,ct=>NavigateCommerce(key,ct));
            }
            if(commerceRead!=null)view.Get<GameButton>("exchange").KeepBrightnessOnPress=true;
            foreach(string key in new[]{"refresh","glory","trials","constellation","bell","bag","more","goldShop","crystalsShop"})
                view.Get<GameButton>(key).Bind(scope,ct=>NavigateCommerce(key,ct));
            BindCommerce(scope);
            var status=view.Get<GameText>("status");
            status.text="";
            int generation=++catalogRead;
            try
            {
                var result=await DelayedLoadingHint.RunAsync(async () =>
                {
                    await OpenMotionAsync(scope);
                    scope.Token.ThrowIfCancellationRequested();
                    return await ReadPage(scope.Token);
                }, () =>
                {
                    if(page==scope&&generation==catalogRead)Feedback(locale.Resolve("arena.loading"));
                }, scope.Token);
                scope.Token.ThrowIfCancellationRequested();
                if(page!=scope||generation!=catalogRead)return;
                notice.Hide();
                Render(result);
                view.Get<ScrollRect>("list").horizontalNormalizedPosition=0;
            }
            catch (System.IO.IOException) { if(!scope.Token.IsCancellationRequested&&page==scope&&generation==catalogRead) Feedback(locale.Resolve("shop.network")); }
        }

        void Feedback(string message)
        {
            view.Get<GameObject>("messageChrome").transform.SetAsLastSibling();
            notice.Show(message,page);
        }

        void Render(ShopPageDto next)
        {
            state=next;
            SetServerClock(next);
            view.Get<GameText>("balance").text=state.balance.ToString("N0");
            timers?.Dispose();
            timers=new BindingScope(page.Token);
            var list=view.Get<ScrollRect>("list");
            var template=view.Get<BindingMap>("item");
            firstListAdornment=null;
            for(int i=state.offers.Length;i<products.Length;i++)products[i]?.Lifetime.Dispose();
            Array.Resize(ref products,state.offers.Length);
            for(int i=0;i<state.offers.Length;i++)
            {
                var offer=state.offers[i];
                var slot=products[i];
                if(slot==null || displayedCategory!=commerceCategory || !slot.CanDisplay(offer))
                {
                    var instance=UnityEngine.Object.Instantiate(template,list.content,false);
                    if(slot?.Map)instance.transform.SetSiblingIndex(slot.Map.transform.GetSiblingIndex());
                    slot?.Lifetime.Dispose();
                    slot=products[i]=new ProductSlot { Map=instance, Offer=offer, Lifetime=new BindingScope(page.Token) };
                    slot.Lifetime.Add(() => { if(instance){instance.gameObject.SetActive(false); UnityEngine.Object.Destroy(instance.gameObject);} });
                    BindProduct(slot);
                }
                else slot.Offer=offer;
                if(commerceRead!=null&&ShopPurchaseBinder.IsCrystalPack(offer)&&offer.bonusQuantity>0&&!firstListAdornment)
                    firstListAdornment=(RectTransform)slot.Map.Require<GameObject>("cashBonus").transform;
                if(!string.IsNullOrEmpty(offer.endsAtUtc))
                    timedItems.Add((offer,slot.Binder));
            }
            displayedCategory=commerceCategory;
            if(commerceRead!=null)
            {
                PaintCommerce();
                BindTimers(timers);
            }
        }

        void BindProduct(ProductSlot slot)
        {
            var offer=slot.Offer;
            int discount=ReferenceDiscount(offer.id);
            var badge=discount>0?view.Get<Image>("sale."+discount).sprite:
                offer.currency=="free"?view.Get<Image>("art.free").sprite:null;
            var product=Product(offer);
            slot.Binder=new ShopItemBinder(new ShopItem(slot.Map));
            slot.Binder.Open(slot.Lifetime,offer,product.icon,badge,locale,
                ct => slot.Offer.period=="directory" ? OpenDirectory(slot.Offer) : Confirm(slot.Offer),
                commerceRead!=null ? CurrencyArt(offer.currency) : null,
                commerceRead!=null ? origin=>Inspect(slot.Offer,origin) : (Action<RectTransform>)null, HideInspection, commerceRead!=null,
                product.stars, commerceCategory=="packs");
            if(commerceCategory=="packs")
                slot.Binder.PackContents(offer,PackIcon,grade=>view.Get<Image>("rewardGrade"+grade).sprite,
                    slot.Lifetime,InspectPackItem,HideInspection);
        }

        (Sprite icon,int stars) Product(ShopOfferDto offer)
        {
            if(string.IsNullOrEmpty(offer.artifactId))return (view.ArtFor(offer),0);
            if(ArtifactProduct==null)throw new System.IO.InvalidDataException("Shop artifact presentation is not configured.");
            return ArtifactProduct(offer.artifactId);
        }

        Sprite PackIcon(string id)=>id=="ma_m8021"
            ?view.Get<GameObject>("catalogArt").transform.Find(NodeLabel.Format("shop_icon_ma_m8021")).GetComponent<Image>().sprite
            :RewardIcon(id);

        Sprite RewardIcon(string id)
        {
            var art=view.Get<GameObject>("catalogArt").transform.Find(NodeLabel.Format("reward_"+id));
            return art?art.GetComponent<Image>().sprite:null;
        }

        // Archival badges observed at 2:13 and 2:16. They do not price a transaction.
        static int ReferenceDiscount(string id) => id switch
        {
            "season0" or "season1" or "season8" or "season9" => 70,
            "season2" => 60, "season3" => 50, "season10" => 40,
            "season4" => 30, "season5" => 20, "season6" => 10, _ => 0
        };

        void PresentModal(BindingScope scope,string name)
        {
            var panel=view.Get<GameObject>("modal");
            panel.SetActive(true);
            if(FadePanel!=null)_=FadePanel(panel,true);
            closeModal=async () =>
            {
                if(FadePanel!=null && !await FadePanel(panel,false))return;
                if(!scope.Token.IsCancellationRequested)windows.CloseOverlay(name);
            };
            scope.Add(()=>{closeModal=null;if(panel)panel.SetActive(false);});
        }

        // Source names arrive in equipment-slot order. The shop lists boots before accessories.
        static readonly int[] DirectoryOrder = {0,2,1,5,3,4};
        static readonly string[] SlotKeys = {"weapon","helmet","armor","necklace","ring","boots"};
        static readonly string[] SeasonSets = {"immunity","counter","penetration","injury","destruction","attack",
            "speed","hit","critical","resistance","health"};

        Task OpenDirectory(ShopOfferDto offer)
        {
            if (offer.entries?.Length != DirectoryOrder.Length || !offer.id.StartsWith("season",StringComparison.Ordinal)
                || !int.TryParse(offer.id.Substring("season".Length),out int season) || season < 0 || season >= SeasonSets.Length)
                throw new InvalidOperationException("Missing season equipment presentation for " + offer.id);
            windows.ShowOverlay(Directory, scope =>
            {
                var dialog=view.Get<BindingMap>("confirmation").gameObject;
                var catalog=view.Get<BindingMap>("seasonDirectory");
                var stock=catalog.Require<BindingMap>(offer.id);
                var detail=catalog.Require<GameObject>("detail");
                var equipment=catalog.Require<ScrollRect>("equipment");
                var set=stock.Require<Image>("set").sprite;
                string setKey="home.gear."+SeasonSets[season]+"Set";
                string setName=locale.Resolve(setKey);
                int discount=ReferenceDiscount(offer.id);
                var sale=discount>0?view.Get<Image>("sale."+discount).sprite:null;
                dialog.SetActive(false);
                catalog.gameObject.SetActive(true);
                detail.SetActive(false);
                equipment.StopMovement();
                equipment.content.anchoredPosition=Vector2.zero;
                void Hide(Vector2 _) => detail.SetActive(false);
                equipment.onValueChanged.AddListener(Hide);
                scope.Add(() =>
                {
                    if(equipment) equipment.onValueChanged.RemoveListener(Hide);
                    if(detail) detail.SetActive(false);
                    if(catalog) catalog.gameObject.SetActive(false);
                    if(dialog) dialog.SetActive(true);
                });
                PresentModal(scope,Directory);
                catalog.Require<GameText>("title").text=locale.Resolve("shop.season.title");
                catalog.Require<GameText>("closeLabel").text=locale.Resolve("shop.season.close");
                var funds=catalog.Require<GameText>("balance");
                funds.text=view.Get<GameText>("balance").text;
                float width=Mathf.Max(36,Mathf.Min(210,funds.preferredWidth+4));
                funds.rectTransform.sizeDelta=new Vector2(width,34);
                funds.rectTransform.anchoredPosition=new Vector2(418-width/2,282);
                catalog.Require<Image>("currency").rectTransform.anchoredPosition=new Vector2(391-width,283);
                catalog.Require<Image>("detailSet").sprite=set;
                catalog.Require<GameText>("detailSetName").text=setName;
                catalog.Require<GameText>("detailSeason").text=offer.name;
                catalog.Require<GameText>("effect").text=locale.Resolve(setKey+"Effect");
                catalog.Require<GameButton>("hideDetail").BindForWindow(scope,()=>detail.SetActive(false));
                var dismiss = catalog.Require<GameButton>("dismiss");
                dismiss.KeepBrightnessOnPress = true;
                dismiss.BindBack(scope,()=>
                {
                    if (!detail.activeSelf) return closeModal();
                    detail.SetActive(false);
                    return Task.CompletedTask;
                });
                for(int i=0;i<DirectoryOrder.Length;i++)
                {
                    int slot=DirectoryOrder[i];
                    var row=catalog.Require<BindingMap>("piece"+i);
                    var icon=stock.Require<Image>("slot"+slot).sprite;
                    string name=offer.entries[slot];
                    row.Require<Image>("icon").sprite=icon;
                    row.Require<Image>("set").sprite=set;
                    row.Require<Image>("sale").sprite=sale;
                    row.Require<Image>("sale").enabled=sale!=null;
                    row.Require<GameText>("kind").text=locale.Resolve("shop.season.gear");
                    row.Require<GameText>("name").text=name;
                    row.Require<GameText>("season").text=offer.name;
                    row.Require<GameText>("setName").text=setName;
                    row.Require<GameText>("actionLabel").text=locale.Resolve("shop.season.inspect");
                    row.Require<GameButton>("action").BindForWindow(scope,Inspect);
                    var inspect = row.Require<GameButton>("inspect");
                    inspect.KeepBrightnessOnPress = true;
                    inspect.BindForWindow(scope,Inspect);

                    void Inspect()
                    {
                        equipment.StopMovement();
                        catalog.Require<Image>("detailIcon").sprite=icon;
                        catalog.Require<GameText>("grade").text=locale.Resolve("home.gear.epic")+locale.Resolve("home.gear."+SlotKeys[slot]);
                        catalog.Require<GameText>("detailName").text=name;
                        var rect=(RectTransform)detail.transform;
                        float y=rect.parent.InverseTransformPoint(row.transform.position).y;
                        rect.anchoredPosition=new Vector2(-84,Mathf.Clamp(y-72,-132,88));
                        detail.SetActive(true);
                    }
                }
            });
            return Task.CompletedTask;
        }

        Task Confirm(ShopOfferDto offer)
        {
            if(commerceSubmit!=null)return ConfirmCommerce(offer);
            windows.ShowOverlay(Confirmation,scope =>
            {
                var controls=view.Get<BindingMap>("confirmation");
                var cancel=controls.Require<GameButton>("cancel");
                var confirm=controls.Require<GameButton>("confirm");
                var body=controls.Require<GameText>("body");
                PresentModal(scope,Confirmation);
                controls.Require<GameText>("title").text=string.Format(locale.Resolve("shop.confirm"),offer.name);
                controls.Require<GameText>("cancelLabel").text=locale.Resolve("arena.cancel");
                controls.Require<GameText>("confirmLabel").text=locale.Resolve("shop.exchange");
                body.text=string.Format(locale.Resolve("shop.cost"),offer.price,state.balance,offer.owned);
                cancel.Bind(scope,_ => closeModal());
                confirm.interactable=state.balance>=offer.price;
                bool sending=false;
                confirm.Bind(scope,async token =>
                {
                    if(sending) return;
                    sending=true;
                    try
                    {
                        var result=await requests.SubmitAsync(offer.id,buy,token);
                        token.ThrowIfCancellationRequested();
                        await closeModal();
                        if(page.Token.IsCancellationRequested)return;
                        Render(result);
                        Feedback(string.Format(locale.Resolve("shop.received"),offer.name));
                    }
                    catch(System.IO.IOException ex)
                    {
                        if(!token.IsCancellationRequested) body.text=locale.Resolve(
                            ex.Message=="shop_limit" ? "shop.limit" : ex.Message=="insufficient_conquest" ? "shop.insufficient" : "shop.network");
                    }
                    finally { sending=false; }
                });
            });
            return Task.CompletedTask;
        }
    }
}
