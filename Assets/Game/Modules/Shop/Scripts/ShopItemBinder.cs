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
            Action hideInspection = null, bool commerce = false)
        {
            view.Get<GameText>("name").text = item.name;
            view.Get<Image>("icon").sprite = icon;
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
            badge.enabled=discount!=null;
            var quota = view.Get<GameText>("quota");
            bool cash = commerce && item.payment == "cash";
            bool firstBonus = cash && item.bonusQuantity > 0;
            view.Get<GameObject>("cashBonus").SetActive(firstBonus);
            view.Get<GameText>("cashBonusLabel").text = locale.Resolve("commerce.cash.firstBonus");
            quota.transform.parent.gameObject.SetActive(firstBonus || item.limit > 0);
            // This read-only cash directory indicates the configured first-purchase bonus, not a paid receipt.
            quota.text = firstBonus ? "1/1" : item.remaining + "/" + item.limit;
            bool directory = item.period == "directory";
            view.Get<GameText>("period").text = cash ? locale.Resolve("commerce.cash.account") : directory ? string.Format(locale.Resolve("shop.directoryCount"),item.entries.Length)
                : item.limit > 0 ? locale.Resolve("shop."+item.period) : "";
            var action = view.Get<GameButton>("action");
            var browse = view.Get<GameButton>("directory");
            action.gameObject.SetActive(!directory);
            browse.gameObject.SetActive(directory);
            if (directory) browse.Bind(owner, select);
            else
            {
                view.Get<GameText>("price").text = item.payment == "cash" ? item.displayPrice : item.price.ToString("N0");
                if (commerce)
                {
                    var costIcon = view.Get<Image>("currency");
                    costIcon.sprite = currency;
                    costIcon.gameObject.SetActive(currency != null);
                }
                action.interactable = item.limit == 0 || item.remaining > 0;
                action.Bind(owner, select);
            }
            view.Show();
        }
    }
}
