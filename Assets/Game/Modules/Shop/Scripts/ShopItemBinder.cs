using System;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Shop
{
    internal sealed class ShopItemBinder
    {
        readonly ShopItem view;
        internal ShopItemBinder(ShopItem view) => this.view = view;

        internal void Open(BindingScope owner, ShopOfferDto item, Sprite icon, Sprite discount, ILocaleService locale,
            Func<CancellationToken, Task> select, Sprite currency = null, Action<RectTransform> inspect = null,
            Action hideInspection = null, bool commerce = false,int stars=0,bool pack=false)
        {
            var title=view.Get<GameText>("name");
            title.text = item.name;
            title.enableWordWrapping=false;
            title.enableAutoSizing=true;
            title.fontSizeMax=pack?30:title.fontSize;
            title.fontSizeMin=pack?19:15;
            var free=item.currency=="free";
            bool store=commerce&&item.currency!="conquest_point";
            if(store)title.fontStyle|=TMPro.FontStyles.Bold;
            else title.fontSharedMaterial=title.font.material;
            view.Get<GameObject>("pack").SetActive(pack);
            view.Get<Image>("productFrame").gameObject.SetActive(!pack);
            view.Get<Image>("icon").sprite = icon;
            ShowStars(view.Get<RectTransform>("stars"),stars);
            if (inspect != null)
            {
                var picture = view.Get<Image>("icon");
                picture.raycastTarget = true;
                var hold = picture.GetComponent<GameLongPress>() ?? picture.gameObject.AddComponent<GameLongPress>();
                Action show = () => inspect(picture.rectTransform);
                hold.Held = show;
                hold.HoldEnded += hideInspection;
                owner.Add(() =>
                {
                    if (!hold) return;
                    hold.Cancel(); hold.Held = null; hold.HoldEnded -= hideInspection;
                });
            }
            var badge=view.Get<Image>("sale");
            badge.sprite=discount;
            bool spent=item.limit>0&&item.remaining<=0;
            badge.enabled=discount!=null&&!spent;
            var quota = view.Get<GameText>("quota");
            bool cash = commerce && ShopPurchaseBinder.IsCrystalPack(item);
            bool firstBonus = cash && item.bonusQuantity > 0;
            view.Get<GameObject>("cashBonus").SetActive(firstBonus);
            view.Get<GameText>("cashBonusLabel").text = locale.Resolve("commerce.cash.firstBonus");
            quota.transform.parent.gameObject.SetActive(firstBonus || item.limit > 0);
            quota.text = firstBonus ? "1/1" : item.remaining + "/" + item.limit;
            if(store)
            {
                quota.fontSize=pack?30:26;
                quota.transform.parent.GetComponent<Image>().pixelsPerUnitMultiplier=.82f;
                quota.color=new Color32(30,33,41,255);
            }
            bool directory = item.period == "directory";
            var period=view.Get<GameText>("period");
            period.text = cash ? (firstBonus?locale.Resolve("commerce.cash.account"):"") :
                directory ? string.Format(locale.Resolve("shop.directoryCount"),item.entries.Length)
                : item.limit > 0 ? string.Format(locale.Resolve("shop."+item.period),item.limit) : "";
            if(pack)
            {
                period.fontSize=25;
                if(item.rankLocked)period.text=string.Format(locale.Resolve("shop.pack.rank"),item.requiredRank);
                view.Get<Image>("clock").enabled=false;
            }
            var action = view.Get<GameButton>("action");
            var browse = view.Get<GameButton>("directory");
            action.gameObject.SetActive(!directory);
            browse.gameObject.SetActive(directory);
            if (directory) browse.Bind(owner, select);
            else
            {
                var price=view.Get<GameText>("price");
                price.text = free ? locale.Resolve(spent?(pack?"shop.pack.received":"shop.sold"):"shop.free")
                    :item.payment=="cash"?item.displayPrice:item.price.ToString("N0");
                if(store||free)price.alignment=TMPro.TextAlignmentOptions.Midline;
                if(store&&action.targetGraphic is Image background)
                {
                    background.color=new Color(1,1,.66f,1);
                    background.pixelsPerUnitMultiplier=.9f;
                }
                price.enableAutoSizing=true;price.fontSizeMax=pack?30:price.fontSize;price.fontSizeMin=14;
                if (commerce)
                {
                    var costIcon = view.Get<Image>("currency");
                    costIcon.sprite = currency;
                    costIcon.gameObject.SetActive(currency != null);
                }
                bool available=!spent&&!item.rankLocked;
                action.interactable=available;
                action.Bind(owner,select,()=>available);
            }
            view.Map.GetComponent<ShopItemLayout>().SetProductStyle(pack,free,store);
            new NotificationBadgeBinder(view.Get<BindingMap>("availableDot")).Set(free&&!spent&&!item.rankLocked&&item.maxQuantity>0);
            view.Get<Image>("icon").transform.parent.GetComponent<CanvasGroup>().alpha=spent?.46f:1;
            view.Show();
            ShopProductEffects.Bind(owner,view.Map);
        }

        internal static void ShowStars(RectTransform row,int stars)
        {
            stars=Mathf.Clamp(stars,0,row.childCount);
            row.parent.localScale=Vector3.one*(stars>0?.73f:1f);
            row.gameObject.SetActive(stars>0);
            if(stars==0)return;
            for(int i=0;i<row.childCount;i++)
            {
                var star=(RectTransform)row.GetChild(i);
                star.gameObject.SetActive(i<stars);
                float center=.5f+(i-(stars-1)*.5f)*.19f;
                star.anchorMin=new Vector2(center-.12f,0);
                star.anchorMax=new Vector2(center+.12f,1);
            }
        }

        internal void PackContents(ShopOfferDto offer,Func<string,Sprite> iconFor,Func<int,Sprite> frameFor)
        {
            var extra=offer.extraRewards??Array.Empty<ShopRewardDto>();
            for(int i=0;i<6;i++)
            {
                var frame=view.Get<Image>("rewardFrame"+i);
                frame.gameObject.SetActive(i<=extra.Length);
                if(i>extra.Length)continue;
                string id=i==0?offer.material:extra[i-1].id;
                int amount=i==0?offer.quantity:extra[i-1].quantity;
                var icon=view.Get<Image>("rewardIcon"+i);
                icon.sprite=iconFor(id);
                icon.rectTransform.localScale=Vector3.one*(id=="ma_m8021"?1.66f:1f);
                frame.enabled=id!="ma_m8021";
                frame.sprite=frameFor(Grade(id));
                view.Get<GameText>("rewardCount"+i).text=amount>1?amount.ToString("N0"):"";
            }
        }

        internal static int Grade(string id)=>id switch
        {
            "heroTicket45" or "bottle" => 4,
            "heroTicket5" or "artifactTicket5" or "rookie_hero_choice" or "ma_gradejump_1" or "ma_awakenjump_1"=>5,
            "ma_elemental_1"=>2,"skystones"=>3,_=>1
        };

        internal void UpdateDeadline(ShopOfferDto offer,TimeSpan left,ILocaleService locale)
        {
            if(offer.requiredRank>0&&!offer.rankLocked&&offer.remaining>0)
            {
                var label=view.Get<GameText>("period");
                label.text=string.Format(locale.Resolve("shop.pack.remaining"),left.Days,left.Hours);
                var clock=view.Get<Image>("clock");
                clock.enabled=true;
                clock.rectTransform.anchorMin=clock.rectTransform.anchorMax=new Vector2(.5f,.48f);
                clock.rectTransform.sizeDelta=Vector2.one*29;
                clock.rectTransform.anchoredPosition=new Vector2(-label.preferredWidth*.5f-3,0);
            }
            else if(offer.remaining==0&&offer.period=="day"&&offer.currency=="free")
                view.Get<GameText>("price").text=string.Format(locale.Resolve("shop.returnIn"),left.ToString(@"hh\:mm"));
        }
    }
}
