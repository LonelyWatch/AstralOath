using System;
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
                    old.period!=next.period || old.currency!=next.currency || old.price!=next.price || old.listPrice!=next.listPrice ||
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
        public Func<BindingScope,RectTransform,Action,Task<IShopEquipmentPreview>> PrepareEquipment { get; set; }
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
            view.SeasonLabel.text=locale.Resolve("shop.seasonLabel");
            view.SeasonNote.text=locale.Resolve("shop.seasonNote");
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
            var cards=CatalogCards(next.offers);
            for(int i=cards.Length;i<products.Length;i++)products[i]?.Lifetime.Dispose();
            Array.Resize(ref products,cards.Length);
            for(int i=0;i<cards.Length;i++)
            {
                var offer=cards[i];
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
            var badge=offer.period=="directory"?SaleArt(offer):
                offer.currency=="free"?view.Get<Image>("art.free").sprite:null;
            var product=Product(offer);
            slot.Binder=new ShopItemBinder(new ShopItem(slot.Map));
            slot.Binder.Open(slot.Lifetime,offer,product.icon,badge,locale,
                ct => slot.Offer.period=="directory" ? OpenDirectory() : Confirm(slot.Offer),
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

        // Only the grid groups these offers. The quote and all commands retain the individual ids.
        ShopOfferDto[] seasonPieces;
        ShopOfferDto seasonBox;
        ShopOfferDto[] CatalogCards(ShopOfferDto[] offers)
        {
            seasonBox=null;
            seasonPieces=null;
            if(commerceCategory!="arena")return offers;
            var cards=offers.Where(o=>o.period!="directory" && ShopWindow.SeasonSlot(o.id)<0).ToList();
            var pieces=offers.Where(o=>ShopWindow.SeasonSlot(o.id)>=0).OrderBy(o=>ShopWindow.SeasonSlot(o.id)).ToArray();
            if(pieces.Length==DirectoryOrder.Length && pieces.Select((o,i)=>ShopWindow.SeasonSlot(o.id)==i).All(ok=>ok))
            {
                seasonPieces=pieces;
                seasonBox=new ShopOfferDto {
                    id=ShopWindow.SeasonBox, name=locale.Resolve("shop.season.box"), period="directory",
                    currency=pieces[0].currency, price=pieces[0].price, listPrice=pieces[0].listPrice,
                    entries=pieces.Select(o=>o.name).ToArray()
                };
                cards.Add(seasonBox);
            }
            return cards.ToArray();
        }

        Sprite SaleArt(ShopOfferDto item) =>
            item.listPrice>0 && item.price*10L==item.listPrice*9L ? view.Get<Image>("sale.10").sprite : null;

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

        // A directory and a purchase have different overlay lifetimes. Each owns one
        // preview and invalidates outstanding loads on release, scrolling or close.
        sealed class GearInspection
        {
            readonly ShopWindowBinder shop;
            readonly BindingScope scope;
            readonly RectTransform layer;
            IShopEquipmentPreview preview;
            Task<IShopEquipmentPreview> preparing;
            int request;
            public bool Active { get; private set; }

            public GearInspection(ShopWindowBinder shop,BindingScope scope,RectTransform layer)
            {
                this.shop=shop;
                this.scope=scope;
                this.layer=layer;
                scope.Add(Hide);
            }

            public void Hide()
            {
                request++;
                Active=false;
                preview?.Hide();
            }

            public void Bind(ShopOfferDto piece,RectTransform origin,GameButton button=null,ScrollRect scroll=null)
            {
                if(button)
                {
                    button.KeepBrightnessOnPress=true;
                    button.BindForWindow(scope,()=>_ = InspectAsync(false));
                }
                HoldTooltipBinding.Bind(button?button.gameObject:origin.gameObject,scope,()=>_ = InspectAsync(true),Hide);

                async Task InspectAsync(bool held)
                {
                    if(piece.equipment==null || shop.PrepareEquipment==null)
                    {
                        shop.Feedback(shop.locale.Resolve("shop.network"));
                        return;
                    }
                    if(scroll) scroll.StopMovement();
                    int current=++request;
                    Active=true;
                    try
                    {
                        preparing??=shop.PrepareEquipment(scope,layer,Hide);
                        var ready=await preparing;
                        if(scope.Token.IsCancellationRequested || request!=current)return;
                        preview=ready;
                        preview.Show(piece.equipment,origin,held);
                    }
                    catch(OperationCanceledException) when(scope.Token.IsCancellationRequested) { }
                    catch(Exception error)
                    {
                        if(scope.Token.IsCancellationRequested || request!=current)return;
                        preparing=null;
                        Hide();
                        Debug.LogException(error);
                        shop.Feedback(shop.locale.Resolve("shop.network"));
                    }
                }
            }
        }

        Task OpenDirectory(float scrollY=0)
        {
            if(seasonBox==null)return Task.CompletedTask;
            windows.ShowOverlay(Directory, scope =>
            {
                var dialog=view.Get<BindingMap>("confirmation").gameObject;
                var catalog=view.Get<BindingMap>("seasonDirectory");
                var stock=view.SpeedStock;
                var equipment=catalog.Require<ScrollRect>("equipment");
                var set=stock.Require<Image>("set").sprite;
                var inspection=new GearInspection(this,scope,(RectTransform)catalog.transform);
                dialog.SetActive(false);
                catalog.gameObject.SetActive(true);
                equipment.StopMovement();
                equipment.content.anchoredPosition=new Vector2(0,scrollY);
                void Hide(Vector2 _) => inspection.Hide();
                equipment.onValueChanged.AddListener(Hide);
                scope.Add(() =>
                {
                    if(equipment) equipment.onValueChanged.RemoveListener(Hide);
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
                var dismiss = catalog.Require<GameButton>("dismiss");
                dismiss.KeepBrightnessOnPress = true;
                dismiss.BindBack(scope,()=>
                {
                    if (!inspection.Active) return closeModal();
                    inspection.Hide();
                    return Task.CompletedTask;
                });
                for(int i=0;i<DirectoryOrder.Length;i++)
                {
                    int slot=DirectoryOrder[i];
                    var row=catalog.Require<BindingMap>("piece"+i);
                    var icon=stock.Require<Image>("slot"+slot).sprite;
                    var piece=seasonPieces[slot];
                    string name=piece.name;
                    bool pending=commerceIntents?.Pending(piece.id)!=null;
                    bool sold=piece.remaining<=0 && !pending;
                    var sale=sold?null:SaleArt(piece);
                    row.Require<Image>("icon").sprite=icon;
                    row.Require<Image>("set").sprite=set;
                    row.Require<Image>("sale").sprite=sale;
                    row.Require<Image>("sale").enabled=sale!=null;
                    row.Require<GameText>("kind").text=locale.Resolve("home.hero_inventory.equipment");
                    row.Require<GameText>("name").text=name;
                    row.Require<GameText>("season").text=string.Format(locale.Resolve("shop.season.limit"),piece.limit);
                    row.Require<GameText>("level").text=piece.equipment?.itemLevel.ToString()??string.Empty;
                    row.Require<GameText>("price").text=piece.price.ToString("N0");
                    row.Require<GameText>("stock").text=piece.remaining+"/"+piece.limit;
                    row.Require<GameText>("actionLabel").text=locale.Resolve(sold?"shop.season.owned":pending?"commerce.retry":"commerce.buy");
                    var action=row.Require<GameButton>("action");
                    action.interactable=!sold;
                    action.Bind(scope,_=>
                    {
                        if(sold)return Task.CompletedTask;
                        if(commerceSubmit==null)return Confirm(piece);
                        if(!pending && piece.maxQuantity<1)
                        {
                            Feedback(locale.Resolve(state.balance<piece.price?"shop.insufficient":"shop.season.full"));
                            return Task.CompletedTask;
                        }
                        return ConfirmCommerce(piece,equipment.content.anchoredPosition.y,row);
                    },()=>!sold);
                    inspection.Bind(piece,row.Require<Image>("icon").rectTransform,row.Require<GameButton>("inspect"),equipment);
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
