using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Summon
{
    public sealed partial class SummonWindowBinder
    {
        private bool groupShopPowder;
        private float groupShopOffset;

        /// <summary>按本次召唤的个人排期和服务端商品表打开商店。无参数。</summary>
        /// <returns>void，未首抽时只显示提示，已开放时显示余额、截止时间与兑换列表。</returns>
        private void ShowGroupShop()
        {
            var group = Banner?.group;
            if (group == null || !group.locked || group.offers == null || group.offers.Length == 0)
            {
                notice.Show(L(group != null && !group.locked ? "group.shop.unlock" : "group.shop.expired"), screen);
                return;
            }

            var stage = OpenGroupPanel("GroupShop");
            GroupTap(stage.Find("Mask").GetComponent<Image>(), ClosePanel);
            bool hasPowder = !group.shopOnly && group.offers.Any(item => item.currency == "powder");
            groupShopPowder &= hasPowder;
            bool powder = groupShopPowder;
            string currency = powder ? "powder" : "coins";
            var token = powder ? presentation.groupPowder : presentation.groupCoin;
            var balance = powder ? group.powder : group.coins;
            var items = group.offers.Where(item => item.currency == currency).ToArray();
            var title = L("group.shop." + currency);

            // gacha_popup_shop 的左栏为独立立绘位。复用已锁定组合首位英雄的完整插图。
            string hero = group.heroIds?.FirstOrDefault();
            if (!string.IsNullOrEmpty(hero) && heroes.ContainsKey(hero))
            {
                var actorRoot = GroupBox(stage,"Portrait",-436,43,646,744);
                var image = actorRoot.gameObject.AddComponent<RawImage>();
                image.raycastTarget = false;
                var actor = new HeroRosterPortrait(image,832,positionOffset:16000,framing:1.04f,headFocus:.21f,matchSurfaceAspect:true);
                actor.Attach(characterArt,groupScope);
                Canvas.willRenderCanvases += actor.Tick;
                groupScope.Add(() => { Canvas.willRenderCanvases -= actor.Tick; actor.Dispose(); });
                actor.Show(heroes[hero]);
            }
            var info = GroupBox(stage, "ShopInformation", -396, -208, 348, 258);
            // 左栏信息浮在立绘上，按原布局以柔边暗影衬字，避免另一层蓝框切断插图。
            GroupImage(info, "Shade", presentation.groupLight, -3, -29, 482, 539)
                .color = new Color32(0, 0, 0, 216);
            GroupImage(info, "Currency", token, 0, 91, 52, 52).preserveAspect = true;
            GroupLabel(info, "ShopName", title, 21, 0, 53, 320, 31).color = new Color32(166, 204, 210, 255);
            if (ParseServerDate(powder ? group.drawEndUtc : group.shopEndUtc, out var end))
                GroupLabel(info, "Deadline", F("group.shop.until", end.ToLocalTime().ToString("MM-dd HH:mm",
                    CultureInfo.InvariantCulture)), 19, 0, 22, 318, 25);
            GroupImage(info, "Divider", presentation.groupRule, 0, -2, 312, 12).type = Image.Type.Sliced;
            var hint = GroupLabel(info, "Rules", L(powder ? "group.shop.powder_note" : "group.shop.coin_note"),
                18, 0, -59, 292, 102);
            hint.enableWordWrapping = true;
            hint.color = new Color32(185, 198, 213, 255);

            GroupImage(stage,"ShopShade",null,142,-5,705,585).color = new Color32(1,6,14,242);
            var panel = GroupImage(stage, "ShopFrame", presentation.groupFrame, 142, -5, 720, 600);
            panel.type = Image.Type.Sliced;
            panel.raycastTarget = true;
            GroupLabel(stage, "Title", title, 24, -43, 251, 248, 43, TextAlignmentOptions.Left);
            GroupImage(stage, "Rule", presentation.groupRule, 144, 222, 656, 12).type = Image.Type.Sliced;
            GroupImage(stage, "WalletToken", token, 324, 251, 52, 52).preserveAspect = true;
            GroupLabel(stage, "Wallet", balance.ToString("N0", CultureInfo.InvariantCulture),
                21, 402, 251, 104, 36, TextAlignmentOptions.Right);
            if (hasPowder)
            {
                var switchTab = GroupButton(stage, "SwitchCurrency", L(powder ? "group.shop.coin_tab" : "group.shop.powder_tab"),
                    false, 188, 251, 194, 48, _ =>
                    {
                        groupShopPowder = !powder;
                        groupShopOffset = 0;
                        ShowGroupShop();
                        return Task.CompletedTask;
                    });
                switchTab.GetComponentInChildren<GameText>().fontSize = 18;
            }

            var window = GroupImage(stage, "ShopViewport", null, 142, -38, 708, 518);
            window.color = Color.clear;
            window.raycastTarget = true;
            window.gameObject.AddComponent<RectMask2D>();
            var scroll = window.gameObject.AddComponent<ScrollRect>();
            const float pitch = 194;
            float height = Mathf.Max(518, items.Length * pitch);
            float offset = Mathf.Clamp(groupShopOffset, 0f, height - 518);
            groupShopOffset = 0;
            var content = GroupBox(window.transform, "ShopItems", 0, (518 - height) * .5f + offset, 708, height);
            scroll.viewport = window.rectTransform;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 68;

            // shop_card2 的原始行宽为 690，图标、说明与购买区各有独立基线。
            for (int i = 0; i < items.Length; i++)
            {
                var offer = items[i];
                int remaining = Mathf.Max(0, offer.limit - offer.purchased);
                bool limited = offer.limit > 0;
                bool sold = limited && remaining == 0;
                string name = offer.kind == "material" ? L("group.shop." + offer.templateId)
                    : Name(offer.kind, offer.templateId);
                string kind = L(offer.kind == "material" ? "group.shop.material" : "entry." + offer.kind);
                var row = GroupBox(content, "Offer" + i, 0, height * .5f - (i + .5f) * pitch, 690, pitch);
                GroupShopIcon(row, offer, -248, 1);
                var bar = GroupImage(row, "Divider", presentation.groupRule, -160, 0, 145, 8);
                bar.type = Image.Type.Sliced;
                bar.rectTransform.localRotation = Quaternion.Euler(0, 0, 90);
                bar.color = new Color32(177, 154, 111, 124);
                GroupLabel(row, "Kind", kind, 19, -5, 35, 266, 29, TextAlignmentOptions.Left)
                    .color = new Color32(240, 166, 90, 255);
                GroupLabel(row, "Name", name, 24, -5, 1, 266, 36, TextAlignmentOptions.Left);
                GroupLabel(row, "Limit", limited ? F("group.shop.limit", offer.limit) : L("group.shop.unlimited"),
                    18, -5, -36, 266, 29, TextAlignmentOptions.Left).color = new Color32(180, 184, 191, 255);

                GroupImage(row, "PriceBox", presentation.groupBlack, 236, 31, 181, 44).type = Image.Type.Sliced;
                GroupImage(row, "Token", token, 171, 31, 44, 44).preserveAspect = true;
                GroupLabel(row, "UnitPrice", offer.price.ToString("N0", CultureInfo.InvariantCulture), 21,
                    255, 31, 116, 34, TextAlignmentOptions.Right).color = balance < offer.price
                    ? new Color32(255, 121, 104, 255) : Color.white;
                var buy = GroupButton(row, "Buy", L(sold ? "group.shop.sold_out" : "group.shop.buy"),
                    true, 236, -27, 190, 61, _ =>
                    {
                        if (balance < offer.price) notice.Show(L("status.insufficient"), screen);
                        else
                        {
                            scroll.StopMovement();
                            ConfirmGroupExchange(stage, group, offer, name, kind, content);
                        }
                        return Task.CompletedTask;
                    });
                if (limited)
                {
                    var caption = buy.GetComponentInChildren<GameText>().rectTransform;
                    caption.anchorMin = caption.anchorMax = caption.pivot = Vector2.one * .5f;
                    caption.sizeDelta = new Vector2(90, 40);
                    caption.anchoredPosition = new Vector2(39, 1);
                    GroupImage(buy.transform, "RemainingBox", presentation.groupBlack, -44, 0, 76, 40).type = Image.Type.Sliced;
                    GroupLabel(buy.transform, "Remaining", remaining + "/" + offer.limit, 20, -44, 0, 72, 32)
                        .color = new Color32(255, 220, 78, 255);
                }
                buy.interactable = !sold && offer.price > 0;
            }

            var close = Object.Instantiate(view.Button("wishClose"), stage, false);
            var rect = (RectTransform)close.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = new Vector2(324, 66);
            rect.localScale = Vector3.one * (2f / 3f);
            rect.anchoredPosition = new Vector2(0, -333);
            close.onClick.RemoveAllListeners();
            close.onClick.AddListener(() => RunClick(ClosePanel, false));
            close.GetComponentInChildren<GameText>(true).text = L("button.close");
            close.gameObject.SetActive(true);
        }

        /// <summary>让商品行和确认页使用相同的英雄、神器卡或通用品质底框，可查看图鉴。</summary>
        /// <param name="parent">Transform，承载图标的父节点。</param>
        /// <param name="offer">GroupOffer，含商品类型、模板编号与单份数量。</param>
        /// <param name="x">float，图标中心相对父级中心的横坐标。</param>
        /// <param name="y">float，图标中心相对父级中心的纵坐标。</param>
        /// <returns>void，图片与点击响应归父节点管理。</returns>
        private void GroupShopIcon(Transform parent, GroupOffer offer, float x, float y)
        {
            string id = offer.templateId;
            if (offer.kind == "material")
            {
                var sprite = id switch
                {
                    "ma_est6e" => presentation.groupEquipCharm,
                    "ma_est6j" => presentation.groupAccessoryCharm,
                    "leaf" => presentation.groupLeaf,
                    "gold" => presentation.groupGold,
                    _ => null
                };
                var frame = GroupImage(parent, "ItemFrame", view.CurrencyFrame(id == "leaf" ? "leif" : id), x, y, 88, 88);
                GroupImage(frame.transform, "Item", sprite, 0, 0, 84, 84).preserveAspect = true;
                if (offer.quantity > 1)
                    GroupLabel(frame.transform, "Stack", offer.quantity.ToString("N0", CultureInfo.InvariantCulture),
                        20, 0, -40, 98, 28);
                return;
            }

            bool hero = offer.kind == "hero";
            var card = Object.Instantiate(view.WishTemplate, parent, false);
            var rect = (RectTransform)card.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = new Vector2(120, 120);
            rect.anchoredPosition = new Vector2(x, y);
            var map = card.GetComponent<BindingMap>();
            map.Require<Image>("selected").enabled = false;
            map.Require<GameObject>("remove").SetActive(false);
            map.Require<Image>("heroFrame").enabled = hero;
            var icon = map.Require<Image>("icon");
            heroes.TryGetValue(id, out var character);
            if (hero) groupIcons.Thumb(icon, id);
            else SetImage(icon, artifactArt.Find(id)?.combatIcon);
            var role = hero ? character?.role : heroes.Values.FirstOrDefault(entry =>
                entry.heroClass == artifactArt.Find(id)?.template.HeroClass)?.role;
            SetImage(map.Require<Image>("role"), role);
            SetImage(map.Require<Image>("element"), character?.element);
            var button = map.Require<GameButton>("button");
            button.onClick.AddListener(() => RunClick(ct => OpenInformation?.Invoke(hero, id, ct) ?? Task.CompletedTask, false));
            card.SetActive(true);
        }

        /// <summary>确认商品和份数，按限购与现有余额约束数量。实际扣款和发放由服务端完成。</summary>
        /// <param name="stage">RectTransform，商店所在的标准画布。</param>
        /// <param name="group">SummonGroup，打开商店时服务器返回的商品与余额快照。</param>
        /// <param name="offer">GroupOffer，被选中的商品报价。</param>
        /// <param name="name">string，已本地化的商品名称。</param>
        /// <param name="kind">string，已本地化的商品分类。</param>
        /// <param name="content">RectTransform，当前商品列表，用于兑换后恢复浏览位置。</param>
        /// <returns>void，弹出确认框并绑定取消、数量调整和提交。</returns>
        private void ConfirmGroupExchange(RectTransform stage, SummonGroup group, GroupOffer offer,
            string name, string kind, RectTransform content)
        {
            if (!ReferenceEquals(Banner?.group, group))
            {
                notice.Show(L("group.shop.expired"), screen);
                return;
            }
            bool powder = offer.currency == "powder";
            int remaining = offer.limit > 0 ? offer.limit - offer.purchased : int.MaxValue;
            int balance = powder ? group.powder : group.coins;
            // 服务端单笔上限为 1000 份，价格按份计算，到账数量还要乘商品基础数量。
            int maximum = Math.Min(1000, Math.Min(remaining, balance / offer.price));
            if (maximum < 1) return;
            int quantity = 1;

            var shade = GroupImage(stage, "ConfirmGroupExchange", null, 0, 0, 4096, 2048);
            shade.raycastTarget = true;
            shade.color = new Color32(0, 0, 0, 238);
            GroupImage(shade.transform,"Base",null,0,21,4096,450).color=new Color32(2,9,18,221);
            var panel = GroupImage(shade.transform, "PurchaseFrame", presentation.groupPopup, 0, 21, 4096, 460);
            panel.type = Image.Type.Sliced;
            var root = panel.rectTransform;
            GroupLabel(root, "Title", L("group.shop.purchase"), 31, 0, 184, 548, 46);
            GroupImage(root, "TitleRule", presentation.groupRule, 0, 147, 640, 12).type = Image.Type.Sliced;
            GroupLabel(root, "Prompt", L("group.shop.question"), 21, 0, 102, 640, 35)
                .color = new Color32(189, 194, 202, 255);
            GroupImage(root, "Highlight", presentation.groupLight, 0, -13, 1190, 194).color = new Color32(108, 183, 255, 24);
            GroupShopIcon(root, offer, -144, -13);
            var rule = GroupImage(root, "ItemRule", presentation.groupRule, -67, -13, 114, 8);
            rule.type = Image.Type.Sliced;
            rule.rectTransform.localRotation = Quaternion.Euler(0, 0, 90);
            GroupLabel(root, "Kind", kind, 19, 138, 24, 366, 26, TextAlignmentOptions.Left)
                .color = new Color32(166, 204, 210, 255);
            var product = GroupLabel(root, "Name", name, 23, 138, -8, 366, 36, TextAlignmentOptions.Left);
            GroupLabel(root, "Limit", offer.limit > 0 ? F("group.shop.remaining", remaining) : L("group.shop.unlimited"),
                18, 138, -49, 366, 29, TextAlignmentOptions.Left).color = new Color32(189, 194, 202, 255);

            groupBack = () =>
            {
                if (!shade) return;
                shade.gameObject.SetActive(false);
                Object.Destroy(shade.gameObject);
            };
            var cancel = GroupButton(root, "Cancel", L("button.cancel"), false, -158, -171, 206, 68, _ =>
            {
                groupBack?.Invoke();
                groupBack = null;
                return Task.CompletedTask;
            });
            cancel.image.sprite = presentation.groupBrown;
            var purchase = GroupButton(root, "Exchange", L("group.shop.buy"), true, 109, -171, 310, 68, async ct =>
            {
                if (!ReferenceEquals(Banner?.group, group))
                {
                    notice.Show(L("group.shop.expired"), screen);
                    return;
                }
                groupShopOffset = content.anchoredPosition.y + (content.rect.height - 518) * .5f;
                try { await ExchangeGroupAsync(offer, quantity, ct); }
                finally { groupShopOffset = 0; }
            });
            var caption = purchase.GetComponentInChildren<GameText>().rectTransform;
            caption.anchorMin = caption.anchorMax = caption.pivot = Vector2.one * .5f;
            caption.sizeDelta = new Vector2(112, 42);
            caption.anchoredPosition = new Vector2(75, 0);
            GroupImage(purchase.transform, "TotalBox", presentation.groupBlack, -63, 0, 142, 40).type = Image.Type.Sliced;
            GroupImage(purchase.transform, "Token", powder ? presentation.groupPowder : presentation.groupCoin,
                -110, 0, 44, 44).preserveAspect = true;
            var total = GroupLabel(purchase.transform, "Cost", "", 21, -42, 0, 88, 33);
            total.color = new Color32(255, 222, 91, 255);
            total.enableAutoSizing = true;
            total.fontSizeMin = 13;
            total.fontSizeMax = 21;
            string owned = F("group.shop.ownership", L(powder ? "group.shop.powder_tab" : "group.shop.coin_tab"),
                balance.ToString("N0", CultureInfo.InvariantCulture));
            GroupLabel(root, "Wallet", owned, 18, maximum > 1 ? -157 : 0, -110, 352, 28)
                .color = new Color32(182, 199, 218, 255);

            GameButton less = null, more = null, max = null;
            GameText count = null;
            if (maximum > 1)
            {
                less = GroupButton(root, "Less", "-", false, 53, -110, 50, 43, _ => ChangeQuantity(quantity - 1));
                count = GroupLabel(root, "Quantity", "", 21, 116, -110, 68, 36);
                more = GroupButton(root, "More", "+", false, 179, -110, 50, 43, _ => ChangeQuantity(quantity + 1));
                max = GroupButton(root, "Max", L("group.shop.max"), false, 257, -110, 94, 43, _ => ChangeQuantity(maximum));
            }
            _ = ChangeQuantity(1);

            // value 为 int，请求购买的份数。返回 Task，表示数量、总价与按钮可用性已同步刷新。
            Task ChangeQuantity(int value)
            {
                quantity = Mathf.Clamp(value, 1, maximum);
                if (count)
                {
                    count.text = quantity.ToString(CultureInfo.InvariantCulture);
                    less.interactable = quantity > 1;
                    more.interactable = max.interactable = quantity < maximum;
                }
                int amount = quantity * offer.quantity;
                product.text = amount == 1 ? name : F("group.shop.bundle", name,
                    amount.ToString("N0", CultureInfo.InvariantCulture));
                total.text = (quantity * offer.price).ToString("N0", CultureInfo.InvariantCulture);
                return Task.CompletedTask;
            }
        }
    }
}
