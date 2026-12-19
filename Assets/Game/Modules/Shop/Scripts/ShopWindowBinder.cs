using System;
using System.Text;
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
        BindingScope page, rows;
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
            scope.Add(() => { rows?.Dispose(); view.Hide(); });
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
                    if(page==scope&&generation==catalogRead)status.text=locale.Resolve("arena.loading");
                }, scope.Token);
                scope.Token.ThrowIfCancellationRequested();
                if(page!=scope||generation!=catalogRead)return;
                status.text="";
                Render(result);
                view.Get<ScrollRect>("list").horizontalNormalizedPosition=0;
            }
            catch (System.IO.IOException) { if(!scope.Token.IsCancellationRequested&&page==scope&&generation==catalogRead) status.text=locale.Resolve("shop.network"); }
        }

        void Render(ShopPageDto next)
        {
            state=next;
            SetServerClock(next);
            view.Get<GameText>("balance").text=state.balance.ToString("N0");
            rows?.Dispose();
            rows=new BindingScope(page.Token);
            var list=view.Get<ScrollRect>("list");
            var template=view.Get<BindingMap>("item");
            firstListAdornment=null;
            foreach(var offer in state.offers)
            {
                var instance=UnityEngine.Object.Instantiate(template,list.content,false);
                rows.Add(() => { if(instance){instance.gameObject.SetActive(false); UnityEngine.Object.Destroy(instance.gameObject);} });
                var item=new ShopItem(instance);
                if(commerceRead!=null&&ShopPurchaseBinder.IsCrystalPack(offer)&&offer.bonusQuantity>0&&!firstListAdornment)
                    firstListAdornment=(RectTransform)item.Get<GameObject>("cashBonus").transform;
                int discount=ReferenceDiscount(offer.id);
                var badge=discount>0?view.Get<Image>("sale."+discount).sprite:
                    offer.currency=="free"?view.Get<Image>("art.free").sprite:null;
                var product=Product(offer);
                var binder=new ShopItemBinder(item);
                binder.Open(rows,offer,product.icon,badge,locale,
                    ct => offer.period=="directory" ? OpenDirectory(offer) : Confirm(offer),
                    commerceRead!=null ? CurrencyArt(offer.currency) : null,
                    commerceRead!=null ? origin=>Inspect(offer,origin) : (Action<RectTransform>)null, HideInspection, commerceRead!=null,
                    product.stars, commerceCategory=="packs");
                if(commerceCategory=="packs")
                    binder.PackContents(offer,PackIcon,grade=>view.Get<Image>("rewardGrade"+grade).sprite);
                if(!string.IsNullOrEmpty(offer.endsAtUtc))
                    timedItems.Add((offer,binder));
            }
            if(commerceRead!=null)
            {
                PaintCommerce();
                BindTimers(rows);
            }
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

        Task OpenDirectory(ShopOfferDto offer)
        {
            windows.ShowOverlay(Directory, scope =>
            {
                var panel=view.Get<GameObject>("modal");
                var controls=view.Get<BindingMap>("confirmation");
                var close=controls.Require<GameButton>("confirm");
                var cancel=controls.Require<GameButton>("cancel");
                var rect=(RectTransform)close.transform;
                var originalPosition=rect.anchoredPosition;
                rect.anchoredPosition=new Vector2(0,originalPosition.y);
                cancel.gameObject.SetActive(false);
                close.interactable=true;
                PresentModal(scope,Directory);
                controls.Require<GameText>("title").text=offer.name;
                controls.Require<GameText>("confirmLabel").text=locale.Resolve("shop.close");
                var names=new StringBuilder();
                for(int i=0;i<offer.entries.Length;i++)
                {
                    if(i>0) names.Append(i%2==0 ? "\n" : "　　　");
                    names.Append(offer.entries[i]);
                }
                int discount=ReferenceDiscount(offer.id);
                if(discount>0) names.Append('\n').AppendFormat(locale.Resolve("shop.archiveDiscount"),discount);
                controls.Require<GameText>("body").text=names.ToString();
                scope.Add(() =>
                {
                    if(!panel) return;
                    cancel.gameObject.SetActive(true);
                    rect.anchoredPosition=originalPosition;
                });
                close.Bind(scope,_ => closeModal());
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
                        view.Get<GameText>("status").text=string.Format(locale.Resolve("shop.received"),offer.name);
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
