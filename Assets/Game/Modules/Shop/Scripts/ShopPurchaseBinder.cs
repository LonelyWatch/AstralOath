using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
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
        GameToastBinder notice;
        bool sending;
        BindingScope contents;
        internal Func<string,Sprite> RewardIcon { get; set; }
        internal Func<int,Sprite> RewardGrade { get; set; }
        internal Func<string,CancellationToken,Task<(string name,int stars,float chance)[]>> TicketOdds { get; set; }

        public ShopPurchaseBinder(ShopPurchase view, ILocaleService locale, ShopIntents intents,
            Func<ShopExchangeDto, CancellationToken, Task<ShopReceiptDto>> submit, Func<string, Sprite> currencyArt = null)
        {
            this.view = view; this.locale = locale; this.intents = intents; this.submit = submit; this.currencyArt = currencyArt;
        }

        public void Open(BindingScope scope, ShopPageDto quote, ShopOfferDto offer, Sprite product, Sprite currency,
            Func<Task> close, Func<ShopReceiptDto, Task> received, Func<CancellationToken, Task<ShopPageDto>> refresh,
            Func<ShopGrant, Task> present = null,int stars=0,Func<Task> cancel=null)
        {
            owner = scope; page = quote; this.offer = offer;
            scope.Token.ThrowIfCancellationRequested();
            quantity = new QuantitySelectBinder(new QuantitySelect(view.Get<BindingMap>("quantity")), locale, scope, _ => Paint());
            view.Show();
            notice=new GameToastBinder(GameToast.ForInstance(view.Get<GameObject>("messageChrome")));
            scope.Add(notice.Hide);
            scope.Add(() => { contents?.Dispose(); contents=null; });
            view.Get<GameButton>("chanceClose").BindForWindow(scope,()=>TryCloseChances());
            scope.Add(() =>
            {
                this.offer = null;
                page = null;
                quantity = null;
                if (!view.Root) return;
                view.Hide();
                // The next purchase creates a new view wrapper on the same prefab instance.
                view.SetPresentation(false, false);
            });
            view.Get<GameButton>("cancel").BindBack(scope, cancel ?? close);
            var confirm = view.Get<GameButton>("confirm");
            var feedback = new ListEntrance(scope);
            bool originalBrightness = confirm.KeepBrightnessWhenDisabled;
            scope.Add(() => { if (confirm) confirm.KeepBrightnessWhenDisabled = originalBrightness; });
            view.Get<GameButton>("confirm").Bind(scope, async token =>
            {
                if (sending || this.offer == null) return;
                var confirmedQuote = intents.DisplayOffer(this.offer);
                if (confirmedQuote.payment == "cash")
                {
                    notice.Show(locale.Resolve("commerce.cash.unavailable"),scope);
                    return;
                }
                if (intents.Pending(this.offer.id) == null && this.offer.maxQuantity < 1) return;
                sending = true;
                Paint();
                // 提交时只让购买键短暂回亮。服务端确认成交后，领奖与弹板退场并行，不提前关闭重试入口。
                feedback.Play((RectTransform)confirm.transform, Vector2.zero, .18f, .72f);
                try
                {
                    var receipt = await intents.SubmitOfferAsync(this.offer, Math.Max(1, quantity.Value), page.revision, submit, token);
                    token.ThrowIfCancellationRequested();
                    var closing = close();
                    if (present == null) await closing;
                    else await Task.WhenAll(closing, present(new ShopGrant(receipt, confirmedQuote, product, locale)));
                    await received(receipt);
                }
                catch (IOException error)
                {
                    if (token.IsCancellationRequested) return;
                    notice.Show(locale.Resolve(error.Message=="equipment_inventory_full" ? "shop.season.full" :
                        "commerce.error." + WalletBuyBinder.ErrorKey(error.Message)),scope);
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
            ShopItemBinder.ShowStars(view.Get<RectTransform>("stars"),stars);
            view.Get<Image>("cashProduct").sprite = product;
            view.Get<Image>("currencyIcon").sprite = currency;
            view.Get<GameText>("cancelLabel").text = locale.Resolve("arena.cancel");
            view.Get<GameText>("instruction").text = locale.Resolve("commerce.confirm");
            view.Get<GameText>("status").text = "";
            Range();
        }

        void Range()
        {
            BindContents(intents.DisplayOffer(offer));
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
            bool bundle = IsBundle(display);
            bool cash = IsCrystalPack(display)||bundle;
            bool free=display.currency=="free";
            var pending = intents.Pending(offer.id);
            bool multiple = !cash && (display.maxQuantity > 1 || (pending?.quantity ?? 0) > 1);
            bool artifact = !string.IsNullOrEmpty(display.artifactId);
            view.SetPresentation(cash, multiple, display.currency == "voucher", free, artifact);
            quantity.SetInteractable(!sending && pending == null);
            view.Get<GameText>("title").text = cash ? display.name : locale.Resolve("commerce.purchase");
            view.Get<GameText>("name").text = display.name;
            var kind=view.Get<GameText>("kind");
            bool equipment=ShopWindow.SeasonSlot(display.id)>=0;
            kind.text=locale.Resolve(equipment?"shop.season.gear":artifact?"commerce.kind.artifact":display.requiredRank>0?"shop.nav.packages":KindKey(display.material));
            kind.color=artifact||equipment?new Color32(217,77,36,255):new Color32(179,202,196,255);
            view.Get<GameText>("description").text = equipment ? "" : display.description ?? "";
            view.Get<GameText>("remaining").text = display.limit > 0 ? string.Format(locale.Resolve("commerce.remaining"), display.remaining) : "";
            view.Get<GameText>("price").text=free?locale.Resolve("shop.free"):display.payment=="cash"?
                display.displayPrice:((long)display.price*Math.Max(1,quantity.Value)).ToString("N0");
            if (currencyArt != null) view.Get<Image>("currencyIcon").sprite = currencyArt(display.currency);
            view.Get<GameText>("confirmLabel").text = locale.Resolve(pending != null ? "commerce.retry" : "commerce.buy");
            var confirm = view.Get<GameButton>("confirm");
            // A short balance still shows the quoted currency and price at full intensity.
            confirm.KeepBrightnessWhenDisabled = !cash && !sending && (display.limit == 0 || display.remaining > 0);
            confirm.interactable = !sending && (display.payment=="cash" || pending != null || offer.maxQuantity > 0);
            if (cash)
            {
                var description=view.Get<GameText>("cashDescription");
                description.text = display.requiredRank > 0 ? locale.Resolve("shop.pack.mail") :
                    display.currency == "voucher" ? locale.Resolve("shop.voucher.delivery") :
                    bundle ? display.description : locale.Resolve("commerce.cash.description");
                description.enableWordWrapping=bundle||display.currency=="voucher";
                description.alignment=description.enableWordWrapping?TMPro.TextAlignmentOptions.Top:TMPro.TextAlignmentOptions.TopLeft;
                view.Get<GameText>("cashKind0").text = view.Get<GameText>("cashKind1").text = locale.Resolve("commerce.kind.currency");
                view.Get<GameText>("cashName0").text = view.Get<GameText>("cashName1").text = locale.Resolve("commerce.cash.skystones");
                view.Get<GameText>("cashCount0").text = display.bonusQuantity.ToString("N0");
                view.Get<GameText>("cashCount1").text = display.quantity.ToString("N0");
                view.Get<GameObject>("bonusRow").SetActive(display.bonusQuantity > 0);
                // The bonus belongs to this quote. The server removes it after the first purchase.
                bool hasBonus = display.bonusQuantity > 0;
                string cashRemaining = display.limit > 0 ? string.Format(locale.Resolve("commerce.remaining"), display.remaining)
                    : hasBonus ? string.Format(locale.Resolve("commerce.remaining"), 1) : "";
                view.SetCashMetadata(bundle?display.remaining+"/"+display.limit:
                    hasBonus?string.Format(locale.Resolve("commerce.cash.bonusCounter"),1,1):"",cashRemaining,hasBonus||bundle&&display.limit>0);
            }
        }

        static bool IsBundle(ShopOfferDto item)=>item.requiredRank>0||item.extraRewards?.Length>0;

        void BindContents(ShopOfferDto item)
        {
            contents?.Dispose();
            contents=null;
            bool bundle=IsBundle(item);
            var list=view.Get<ScrollRect>("packRewards");
            list.gameObject.SetActive(bundle);
            view.Get<GameText>("cashName1").transform.parent.gameObject.SetActive(!bundle);
            TryCloseChances();
            if(!bundle)return;
            contents=new BindingScope(owner.Token);
            var extra=item.extraRewards??Array.Empty<ShopRewardDto>();
            list.StopMovement();
            list.content.anchoredPosition=Vector2.zero;
            list.content.sizeDelta=new Vector2(0,105*(1+extra.Length));
            var prototype=view.Get<BindingMap>("packPrototype");
            for(int i=0;i<=extra.Length;i++)
            {
                string id=i==0?item.material:extra[i-1].id;
                int amount=i==0?item.quantity:extra[i-1].quantity;
                var row=UnityEngine.Object.Instantiate(prototype,list.content,false);
                contents.Add(()=>{if(row){row.gameObject.SetActive(false);UnityEngine.Object.Destroy(row.gameObject);}});
                ((RectTransform)row.transform).anchoredPosition=new Vector2(0,-52-105*i);
                ShopPurchase.SetRewardFrame(row, RewardGrade(ShopItemBinder.Grade(id)), id == "ma_m8021");
                row.Require<Image>("icon").sprite=RewardIcon(id);
                row.Require<GameText>("count").text=amount.ToString("N0");
                row.Require<GameText>("name").text=locale.Resolve("shop.rewardName."+id);
                var kind = id switch
                {
                    "ma_m8021" => "shop.kind.promotion",
                    "ma_elemental_1" => "shop.kind.grade",
                    _ => KindKey(id)
                };
                row.Require<GameText>("kind").text = locale.Resolve(kind);
                var button=row.Require<GameButton>("chance");
                bool ticket=TicketOdds!=null&&(id is "heroTicket45" or "heroTicket5" or "artifactTicket5");
                button.gameObject.SetActive(ticket);
                row.gameObject.SetActive(true);
                if(ticket)button.Bind(contents,ct=>ShowChances(id,ct));
            }
        }

        internal bool TryCloseChances()
        {
            var overlay=view.Get<GameButton>("chanceClose").gameObject;
            if(!overlay.activeSelf)return false;
            overlay.SetActive(false);
            return true;
        }

        async Task ShowChances(string id,CancellationToken token)
        {
            try
            {
                var choices=await TicketOdds(id,token);
                token.ThrowIfCancellationRequested();
                if(choices==null||choices.Length==0)throw new IOException();
                string kind=locale.Resolve(id=="artifactTicket5"?"shop.chance.artifact":"shop.chance.hero");
                var groups=choices.GroupBy(c=>c.stars).OrderByDescending(g=>g.Key).ToArray();
                // Keep the two columns aligned even when an individual name falls
                // back to a CJK font with different ascent/descent metrics.
                var names = new StringBuilder();
                var amounts = new StringBuilder();
                string Percent(double value) => value.ToString("0.#####", CultureInfo.InvariantCulture) + "%";
                for (int i = 0; i < groups.Length; i++)
                {
                    var group = groups[i];
                    string spacing = i == groups.Length - 1 ? "<line-height=34>" : "<line-height=30>";
                    names.Append(spacing).AppendLine("<color=#F3F5F8>" + group.Key + "★" + kind + "</color>");
                    amounts.Append(spacing).AppendLine("<color=#F3F5F8>" + Percent(Math.Round(group.Sum(x => (double)x.chance), 4)) + "</color>");
                }
                names.Append("<line-height=25><size=17>");
                amounts.Append("<line-height=25><size=17>");
                foreach (var group in groups)
                {
                    names.AppendLine("<color=#F3F5F8>" + group.Key + "★" + kind + "</color>");
                    amounts.AppendLine();
                    foreach (var choice in group)
                    {
                        names.AppendLine(choice.name);
                        amounts.AppendLine(Percent(choice.chance));
                    }
                }
                view.Get<GameText>("chanceTitle").text=locale.Resolve("shop.chance.title");
                view.Get<GameText>("chanceSummary").text=kind+" : "+Percent(Math.Round(choices.Sum(x=>(double)x.chance),4));
                view.Get<GameText>("chanceNamesTitle").text=locale.Resolve("shop.chance.rank");
                view.Get<GameText>("chanceAmountsTitle").text=locale.Resolve("shop.chance.probability");
                view.Get<GameButton>("chanceClose").gameObject.SetActive(true);
                var label = view.Get<GameText>("chanceNames");
                var rates = view.Get<GameText>("chanceAmounts");
                label.text = names.ToString();
                rates.text = amounts.ToString();
                var list = view.Get<ScrollRect>("chances");
                list.StopMovement();
                view.Get<Image>("chanceSeparator").rectTransform.anchoredPosition = new Vector2(0, -7.5f - 30 * groups.Length);
                float height = Mathf.Max(label.preferredHeight, rates.preferredHeight) + 18;
                list.content.sizeDelta = new Vector2(0, Mathf.Max(list.viewport.rect.height, height));
                list.content.anchoredPosition = Vector2.zero;
            }
            catch(IOException)
            {
                if(!token.IsCancellationRequested)notice.Show(locale.Resolve("shop.network"),owner);
            }
        }

        internal static bool IsCrystalPack(ShopOfferDto item)=>item.payment=="cash"||
            item.currency=="voucher"&&item.material=="skystones"&&item.requiredRank==0;

        public static string KindKey(string material) => material switch
        {
            "energy" or "flags"=>"commerce.kind.ticket",
            "skystones" or "gold"=>"commerce.kind.currency",
            "ma_moragora1"=>"commerce.kind.skill",
            "heroTicket45" or "heroTicket5"=>"shop.kind.heroTicket",
            "artifactTicket5"=>"shop.kind.artifactTicket",
            "ma_elemental_1" or "ma_gradejump_1"=>"shop.kind.promotion",
            "ma_m8021"=>"shop.kind.grade",
            "ma_awakenjump_1"=>"shop.kind.awaken",
            "bookmarks" or "epicBookmarks" or "galaxyBookmarks" or "mysticMedals"=>"shop.kind.bookmark",
            "rookie_hero_choice"=>"commerce.kind.selectbox",
            _=>material!=null&&material.StartsWith("ma_est",StringComparison.Ordinal)?"commerce.kind.stone":"commerce.kind.material"
        };
    }
}
