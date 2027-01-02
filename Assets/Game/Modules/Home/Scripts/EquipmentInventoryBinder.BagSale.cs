using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Home
{
    internal sealed partial class EquipmentInventoryBinder
    {
        private BindingScope bagCardScope;
        private BindingMap bagTools, saleRewards;
        private Image emptySale;
        private Sprite managePlate;
        private bool organizingBag;
        private string beforeSale;
        private readonly List<string> bagChoices = new List<string>();
        private readonly Dictionary<string, GameObject> checkedMarks = new Dictionary<string, GameObject>();
        private static readonly string[] BagGrades = { "normal", "good", "rare", "heroic", "epic" };
        private readonly bool[] autoGrades = { true, true, false, false, false };
        private readonly bool[] autoBands = { true, false, false, false };
        private readonly GameButton[] rewardButtons = new GameButton[3];

        /// <summary>首次整理时复用神器背包工具条及条件弹层，绑定当前窗口事件。无参数，返回 void，不改动神器页的按钮或筛选状态。</summary>
        private void BindBagSale()
        {
            bagTools = Object.Instantiate(page.Require<BindingMap>("artifactSaleTools"), bagPane.transform, false);
            bagTools.name = NodeLabel.Format("BagSaleTools");
            bagTools.Require<GameButton>("manage").gameObject.SetActive(false);
            bagTools.Require<GameObject>("proceeds").SetActive(false);
            bagTools.Require<RectTransform>("bar").gameObject.SetActive(true);
            bagTools.Require<GameButton>("sell").name = NodeLabel.Format("BagSell");
            bagTools.Require<GameButton>("reset").name = NodeLabel.Format("BagReset");
            bagTools.Require<GameText>("count").name = NodeLabel.Format("BagSaleCount");
            bagTools.Require<GameText>("autoText").text = locale.Resolve("home.heroAction.auto");
            bagTools.Require<GameText>("sellText").text = L("sellTitle");
            var extract = Object.Instantiate(bagTools.Require<GameButton>("sell"), bagTools.Require<RectTransform>("bar"), false);
            extract.name = NodeLabel.Format("BagExtract");
            extract.GetComponentInChildren<GameText>(true).text = L("review.extract");
            extract.interactable = false;
            managePlate = bagPane.Require<GameButton>("review").image.sprite;
            emptySale = Object.Instantiate(page.Require<Image>("artifactEmptyPlate"), bagTools.transform, false);
            emptySale.name = NodeLabel.Format("BagSaleEmpty");
            emptySale.transform.SetAsFirstSibling();
            foreach (var label in emptySale.GetComponentsInChildren<GameText>(true))
            {
                label.text = locale.Resolve("home.artifacts.noSelection");
                label.gameObject.SetActive(true);
            }
            foreach (var child in emptySale.GetComponentsInChildren<Image>(true)) child.gameObject.SetActive(true);

            // key 指向工具条按钮，handler 是本页动作。返回 void，窗口关闭时一并注销。
            void Listen(string key, UnityEngine.Events.UnityAction handler)
            {
                bagTools.Require<GameButton>(key).BindForWindow(dialogScope, () =>
                {
                    if (organizingBag && !busy && requestId == null) handler();
                });
            }
            Listen("sell", () => Prepare("sell"));
            Listen("reset", () => { bagChoices.Clear(); selected = null; PaintDetail(); });
            Listen("settings", () => SetSaleRules(!bagTools.Require<GameObject>("menu").activeSelf));
            Listen("dismiss", () => SetSaleRules(false));
            for (int i = 0; i < autoGrades.Length; ++i)
            {
                int index = i;
                string key = "star" + (index + 1);
                var row = bagTools.Require<GameButton>(key).transform;
                foreach (Transform child in row)
                    if (child != bagTools.Require<Image>(key + "On").transform && child.GetSiblingIndex() >= 2)
                        child.gameObject.SetActive(false);
                var label = Object.Instantiate(bagTools.Require<GameText>("band0Text"), row, false);
                label.text = L(BagGrades[index]);
                label.color = Color.white;
                label.alignment = TextAlignmentOptions.Left;
                Listen(key, () => { autoGrades[index] ^= true; SetSaleRules(true); });
            }
            string[] ranges = { "+0", "+1–5", "+6–10", "+11–15" };
            for (int i = 0; i < autoBands.Length; ++i)
            {
                int index = i;
                bagTools.Require<GameText>("band" + i + "Text").text = ranges[i];
                Listen("band" + i, () => { autoBands[index] ^= true; SetSaleRules(true); });
            }
            var limits = EquipmentBagLayout.AddSaleLimits(bagTools, page.Require<TMP_InputField>("search"), locale);
            // field（TMP_InputField）为空时采用 fallback（int）；value（out int）为非负边界。返回 bool，非法输入不能扩大选择范围。
            bool Read(TMP_InputField field, int fallback, out int value)
            {
                value = fallback;
                return field.text.Length == 0 || int.TryParse(field.text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
            }

            // _（string）为本次输入的值。返回 void，联动两端校验，编辑期间不改动玩家已有的选择。
            void RefreshLimits(string _)
            {
                bool valid = Read(limits.min, 0, out int low) && Read(limits.max, int.MaxValue, out int high) && low <= high;
                limits.title.text = L(valid ? "sortItemLevel" : "saleRangeError");
                limits.title.color = valid ? Color.white : new Color32(255, 128, 100, 255);
                limits.clear.interactable = limits.min.text.Length + limits.max.text.Length + limits.score.text.Length > 0;
            }

            foreach (var input in new[] { limits.min, limits.max, limits.score })
            {
                input.contentType = TMP_InputField.ContentType.IntegerNumber;
                input.keyboardType = TouchScreenKeyboardType.NumberPad;
                input.characterLimit = 3;
                input.onValidateInput = (_, __, ch) => ch >= '0' && ch <= '9' ? ch : '\0';
                input.onValueChanged.AddListener(RefreshLimits);
                dialogScope.Add(() =>
                {
                    if (!input) return;
                    input.onValueChanged.RemoveListener(RefreshLimits);
                    input.onValidateInput = null;
                });
            }
            limits.clear.BindForWindow(dialogScope, () =>
            {
                limits.min.text = limits.max.text = limits.score.text = string.Empty;
            });
            RefreshLimits(string.Empty);
            Listen("auto", () =>
            {
                bagChoices.Clear();
                selected = null;
                if (!Read(limits.min, 0, out int low) || !Read(limits.max, int.MaxValue, out int high) ||
                    low > high || !Read(limits.score, int.MaxValue, out int score))
                {
                    PaintDetail();
                    SetSaleRules(true);
                    return;
                }
                foreach (var item in reviewItems)
                {
                    int grade = Array.IndexOf(BagGrades, item.grade);
                    if (!CanSell(item) || grade < 0 || !autoGrades[grade] || !autoBands[(item.enhanceLevel + 4) / 5]) continue;
                    if (item.itemLevel < low || item.itemLevel > high || (score != int.MaxValue && ItemScore(item) > score)) continue;
                    bagChoices.Add(item.instanceId);
                    selected = item;
                }
                if (selected == null) ShowNotice?.Invoke(locale.Resolve("home.artifacts.noSaleMatch"));
                PaintDetail();
            });
        }

        /// <summary>按 open（bool，是否展开条件）刷新品级和强化档位的勾选。返回 void，不自动发起销售。</summary>
        private void SetSaleRules(bool open)
        {
            bagTools.Require<GameObject>("menu").SetActive(open);
            var settings = bagTools.Require<GameButton>("settings").image;
            settings.sprite = open ? page.Require<Image>("artifactDetailSkillActive").sprite : bagTools.Require<GameButton>("reset").image.sprite;
            bagTools.Require<Image>("gear").color = open ? Color.black : Color.white;
            if (!open) return;
            for (int i = 0; i < autoGrades.Length + autoBands.Length; i++)
            {
                int band = i - autoGrades.Length;
                string key = band < 0 ? "star" + (i + 1) : "band" + band;
                bool active = band < 0 ? autoGrades[i] : autoBands[band];
                bagTools.Require<GameButton>(key).targetGraphic.color = active ? new Color32(27,70,24,255) : Color.clear;
                bagTools.Require<Image>(key + "On").enabled = active;
            }
        }

        /// <summary>切换背包整理模式。无参数，返回 void，保留原部位筛选和原先查看的实例，复用已有格子和滚动位置。</summary>
        private void ToggleBagSale()
        {
            if (busy || picker || requestId != null || snapshot == null || loadFailed) return;
            if (organizingBag) ResetBagSale();
            else
            {
                if (!bagTools) BindBagSale();
                beforeSale = selected?.instanceId;
                selected = null;
                organizingBag = true;
                bagTools.gameObject.SetActive(true);
                SetSaleRules(false);
                ShowBagControls(false);
                foreach (var item in reviewItems)
                {
                    var card = itemCards[item.instanceId];
                    card.SetSelected(false);
                    card.Select.gameObject.SetActive(CanSell(item));
                }
            }
            PaintDetail();
        }

        /// <summary>退出整理，清掉所有待售标记并还原可见装备。无参数，返回 void，不发出任何网络请求。</summary>
        private void ResetBagSale()
        {
            if (!organizingBag) return;
            organizingBag = false;
            bagChoices.Clear();
            foreach (var marker in checkedMarks.Values) if (marker) marker.SetActive(false);
            foreach (var card in itemCards.Values) if (card.Select) card.Select.gameObject.SetActive(true);
            selected = reviewItems.FirstOrDefault(row => row.instanceId == beforeSale) ?? reviewItems.FirstOrDefault();
            beforeSale = null;
            bagTools.gameObject.SetActive(false);
            ShowBagControls(true);
        }

        /// <summary>根据 ordinary（bool，是否为普通背包）切换筛选、单件操作和管理按钮。返回 void，沿用原有控件与布局。</summary>
        private void ShowBagControls(bool ordinary)
        {
            foreach (var key in new[] { "cleanup", "share", "lock", "delete", "extract", "keep", "remove", "apply", "enhance" })
                bagPane.Require<GameButton>(key).gameObject.SetActive(ordinary);
            bagPane.Require<GameButton>("filter_all").transform.parent.gameObject.SetActive(ordinary);
            var review = bagPane.Require<GameButton>("review");
            review.image.sprite = ordinary ? managePlate : page.Require<Image>("artifactDetailSkillActive").sprite;
            review.GetComponent<BindingMap>().Require<GameText>("label").text = L(ordinary ? "review.open" : "cancel");
            EquipmentBagLayout.Apply(bagPane);
        }

        /// <summary>刷新待售数量、最后查看的详情以及选中格的遮罩。无参数，返回 void，勾选时不重建列表或改变滚动位置。</summary>
        private void PaintBagSale()
        {
            var active = new HashSet<string>(bagChoices);
            // 只改动勾选发生变化的格子。满背包逐个点选时避免重复写入整页的 Image.enabled。
            foreach (var pair in checkedMarks)
            {
                if (active.Contains(pair.Key) || !pair.Value.activeSelf) continue;
                pair.Value.SetActive(false);
                itemCards[pair.Key].SetSelected(false);
            }
            foreach (var id in active)
            {
                if (!checkedMarks.TryGetValue(id, out var marker))
                {
                    marker = Object.Instantiate(bagTools.Require<GameObject>("mark"), itemCards[id].Select.transform, false);
                    marker.name = NodeLabel.Format("BagChecked");
                    checkedMarks.Add(id, marker);
                    EquipmentBagLayout.FitCheck((RectTransform)marker.transform);
                }
                else if (marker.activeSelf) continue;
                itemCards[id].SetSelected(true);
                marker.SetActive(true);
            }
            emptySale.gameObject.SetActive(active.Count == 0);
            bagTools.Require<GameText>("count").text = "[ " + Num(active.Count) + " ]";
            bagTools.Require<GameButton>("sell").interactable = active.Count > 0 && !loadFailed;
            bagTools.Require<GameButton>("reset").interactable = active.Count > 0;
        }

        /// <summary>初次使用通用确认弹板时，绑定金币、饰品粉末和装备粉末格。无参数，返回 void，长按显示库存持有量。</summary>
        private void BindSaleProceeds()
        {
            var original = page.Require<BindingMap>("artifactSaleRewards");
            saleRewards = Object.Instantiate(original, transferPrompt.transform, false);
            var frame = (RectTransform)saleRewards.transform;
            frame.anchorMin = new Vector2(0,.5f);
            frame.anchorMax = new Vector2(1,.5f);
            frame.sizeDelta = new Vector2(0,1080);
            frame.anchoredPosition = Vector2.zero;
            var divider = (RectTransform)frame.GetChild(0);
            divider.anchorMin = divider.anchorMax = divider.pivot = Vector2.one * .5f;
            divider.sizeDelta = new Vector2(960,18);
            divider.anchoredPosition = new Vector2(0,210);
            var gold = saleRewards.Require<GameButton>("gold");
            var accessory = saleRewards.Require<GameButton>("powder");
            rewardButtons[0] = gold;
            rewardButtons[1] = accessory;
            rewardButtons[2] = Object.Instantiate(accessory, gold.transform.parent, false);
            var art = page.Require<BindingMap>("gearEnhancement");
            var tip = saleRewards.Require<BindingMap>("tooltip");
            tip.gameObject.SetActive(false);
            for (int i = 0; i < rewardButtons.Length; i++)
            {
                var tile = rewardButtons[i];
                var icon = tile.transform.GetChild(0).GetComponent<Image>();
                icon.rectTransform.anchorMin = Vector2.zero;
                icon.rectTransform.anchorMax = Vector2.one;
                icon.rectTransform.offsetMin = Vector2.one * 5f;
                icon.rectTransform.offsetMax = Vector2.one * -5f;
                string kind = i == 0 ? "gold" : i == 1 ? "ma_est1j" : "ma_est1e";
                string description = i == 0 ? "home.artifacts.saleGold" : Prefix + (i == 1 ? "saleAccessory" : "salePowder");
                tile.GetComponentInChildren<GameText>(true).enabled = true;
                tile.image.sprite = gold.image.sprite;
                if (i != 0) icon.sprite = art.Require<Image>(i == 1 ? "materialArt_acce_0" : "materialArt_equip_0").sprite;
                HoldTooltipBinding.Bind(tile.gameObject, dialogScope, () =>
                {
                    if (action != "sell" || busy) return;
                    var balances = snapshot.materials;
                    long owned = kind == "gold" ? balances?.gold ?? 0 : balances?.items?.FirstOrDefault(row => row.kind == kind)?.quantity ?? 0;
                    _ = panels.SetVisibleAsync(tip.gameObject, true);
                    tip.Require<Image>("tooltipIcon").sprite = icon.sprite;
                    tip.Require<Image>("tooltipItemBackground").sprite = tile.image.sprite;
                    ItemTooltipBinder.Show(tip, (RectTransform)tile.transform,
                        locale.Resolve(kind == "gold" ? "bag.growth.currency" : "bag.growth.enhance"),
                        locale.Resolve("gm.res." + kind), locale.Resolve(description), 357f,
                        GameText.Format(locale,"bag.growth.owned",owned), preferRight: true, offset: new Vector2(45,62), width: 470);
                }, () => panels.SetVisibleAsync(tip.gameObject,false));
            }
        }

        /// <summary>汇总已冻结的逐件报价。无参数，返回 void，只显示非零收益，客户端不参与服务端结算。</summary>
        private void ShowSaleProceeds()
        {
            long[] totals = new long[3];
            foreach (var item in saleItems)
            {
                totals[0] += item.saleGold;
                totals[item.salePowderKind == "ma_est1j" ? 1 : 2] += item.salePowder;
            }
            float x = totals.Count(total => total > 0) == 3 ? -162 : -81;
            for (int i = 0; i < totals.Length; ++i)
            {
                var tile = rewardButtons[i];
                tile.gameObject.SetActive(totals[i] > 0);
                if (totals[i] == 0) continue;
                var amount = tile.GetComponentInChildren<GameText>(true);
                amount.text = totals[i].ToString("N0", CultureInfo.InvariantCulture);
                amount.enableWordWrapping = false;
                amount.enableAutoSizing = true;
                amount.fontSizeMax = 31;
                amount.fontSizeMin = 16;
                amount.overflowMode = TextOverflowModes.Overflow;
                var rect = (RectTransform)tile.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
                rect.sizeDelta = new Vector2(130,130);
                rect.anchoredPosition = new Vector2(x, 28);
                x += 162;
            }
        }
    }
}
