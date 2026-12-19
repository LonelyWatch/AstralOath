using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    internal sealed partial class ArtifactInventoryBinder
    {
        private const int MaxSaleItems = 400;
        private readonly HashSet<string> saleIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly bool[] saleRarities = { false, true, true, false, false, false };
        private readonly bool[] saleBands = { true, false, false, false };
        private bool organizing;
        private BindingMap saleTools;
        private readonly BindingMap saleRewards;
        private GameObject saleMenu, saleMark;
        private RectTransform saleBar;

        private void BindSale(BindingScope scope)
        {
            saleTools = ui.Get<BindingMap>("SaleTools");
            saleBar = saleTools.Require<RectTransform>("bar");
            saleMenu = saleTools.Require<GameObject>("menu");
            saleMark = saleTools.Require<GameObject>("mark");
            // The sliced plate's centre has its own transparency. Leave the tick fully opaque.
            saleMark.GetComponent<Image>().color = new Color(0,0,0,.755f);
            ui.OrganizeLabel.transform.parent.gameObject.SetActive(false);
            var capacity = ui.Get<GameText>("Capacity");
            capacity.fontSize = 28;
            capacity.color = new Color32(151,151,151,255);
            capacity.margin = new Vector4(10,-3,-10,3);
            var sort = ui.Get<GameText>("SortLabel");
            sort.color = new Color32(165,165,165,255);
            sort.margin = new Vector4(-3,-2,3,2);
            saleTools.Require<GameText>("manageText").margin = new Vector4(-4,0,4,0);
            foreach (string key in new[] { "autoText", "sellText" })
            {
                var text = saleTools.Require<GameText>(key);
                text.fontSize = 31;
                text.fontStyle = FontStyles.Bold;
                text.color = new Color32(243,243,243,255);
                text.margin = new Vector4(0,-4,0,4);
            }
            saleTools.Require<GameText>("autoText").Bind(locale, scope, "home.heroAction.auto");
            saleTools.Require<GameText>("sellText").Bind(locale, scope, Prefix + "sell");
            var prompt = ui.Sale;
            // This sale variant has a heading above the divider, then the question and item cells.
            // Only its instance replaces the standard two-line confirmation layout.
            prompt.GetComponent<BannerTextLayout>().Configure(prompt, BannerTextLayout.Section.Rewards);
            ((RectTransform)prompt.transform).sizeDelta = new Vector2(0, 647);
            var title = prompt.Require<GameText>("title");
            title.color = new Color32(244,244,244,255);
            title.fontSize = 47;
            title.fontStyle = FontStyles.Bold;
            prompt.Require<GameText>("body").fontSize = 30;
            prompt.Require<GameText>("confirmLabel").margin = new Vector4(0,-4,0,4);
            prompt.Require<GameText>("cancelLabel").margin = new Vector4(0,-4,0,4);
            foreach (string key in new[] { "gold", "powder", "count" })
            {
                var text = saleTools.Require<GameText>(key);
                text.enableWordWrapping = false;
                text.enableAutoSizing = true;
                text.fontSizeMin = 16;
                text.fontSizeMax = 29;
            }
            var tooltip = saleRewards.Require<BindingMap>("tooltip");
            tooltip.Require<GameText>("tooltipBody").color = new Color32(107,117,130,255);
            tooltip.Require<GameText>("tooltipKind").margin = new Vector4(0,9,0,-9);
            tooltip.Require<GameText>("tooltipName").margin = new Vector4(0,9,0,-9);
            tooltip.Require<GameText>("tooltipOwned").margin = new Vector4(0,-8,0,8);
            var tiles = (RectTransform)saleRewards.Require<GameButton>("gold").transform.parent;
            tiles.sizeDelta = new Vector2(277,140);
            foreach (var key in new[] { "gold", "powder" })
            {
                var button = saleRewards.Require<GameButton>(key);
                ((RectTransform)button.transform).sizeDelta = new Vector2(13,5);
                var icon = saleRewards.Require<Image>(key + "Icon").rectTransform;
                icon.anchorMin = new Vector2(.05f,.05f);
                icon.anchorMax = new Vector2(.95f,.95f);
                var amount = saleRewards.Require<GameText>(key + "Amount");
                amount.margin = new Vector4(0,-8,0,8);
                amount.overflowMode = TextOverflowModes.Overflow;
                amount.enableWordWrapping = false;
                HoldTooltipBinding.Bind(button.gameObject, scope, () =>
                {
                    if (pending?.Action != "sell") return;
                    _ = panels.SetVisibleAsync(tooltip.gameObject, true);
                    SetImage(tooltip.Require<Image>("tooltipIcon"),saleRewards.Require<Image>(key + "Icon").sprite);
                    SetImage(tooltip.Require<Image>("tooltipItemBackground"),((Image)button.targetGraphic).sprite);
                    var owned = key == "gold" ? snapshot.materials.gold : snapshot.materials.powder;
                    ItemTooltipBinder.Show(tooltip,(RectTransform)button.transform,locale.Resolve("bag.growth.currency"),
                        locale.Resolve("gm.res." + key),locale.Resolve(Prefix + (key == "gold" ? "saleGold" : "salePowder")),
                        357f,GameText.Format(locale,"bag.growth.owned",owned),offset: new Vector2(45,62),width: 470);
                }, () => panels.SetVisibleAsync(tooltip.gameObject,false));
            }

            void Listen(string key, Action callback) => BindAction(scope, saleTools.Require<GameButton>(key), _ =>
            {
                if (active && bag && !busy && pending == null) callback();
                return Task.CompletedTask;
            });
            Listen("manage", () => { SetOrganizing(!organizing); Refresh(false); });
            Listen("reset", () => { saleIds.Clear(); selected = null; Refresh(false); });
            Listen("settings", () => ShowSaleMenu(!saleMenu.activeSelf));
            Listen("dismiss", () => ShowSaleMenu(false));
            for (int i = 1; i <= 5; i++)
            {
                int rarity = i;
                Listen("star" + rarity, () => { saleRarities[rarity] ^= true; PaintSaleRules(); });
            }
            for (int i = 0; i < 4; i++)
            {
                int band = i;
                Listen("band" + band, () => { saleBands[band] ^= true; PaintSaleRules(); });
            }
            Listen("auto", () =>
            {
                saleIds.Clear();
                selected = null;
                foreach (var item in visible)
                {
                    if (saleIds.Count >= MaxSaleItems) break;
                    int stars = art.Find(item.templateId).template.Stars;
                    int band = (item.level + 9) / 10;
                    if (CanSell(item) && stars > 0 && stars < saleRarities.Length && saleRarities[stars] &&
                        band >= 0 && band < saleBands.Length && saleBands[band])
                    {
                        saleIds.Add(item.instanceId);
                        selected = item;
                    }
                }
                if (saleIds.Count == 0) ShowNotice?.Invoke(locale.Resolve(Prefix + "noSaleMatch"));
                Refresh(false);
            });
            Listen("sell", () =>
            {
                var items = SelectedForSale();
                if (items.Length == 0) return;
                pending = new Pending("sell", items[0], null, items);
                failure = null;
                Refresh(false);
            });
            scope.Add(() =>
            {
                if (saleTools) saleTools.gameObject.SetActive(false);
                if (saleRewards) saleRewards.gameObject.SetActive(false);
                if (tooltip) tooltip.gameObject.SetActive(false);
            });
        }

        private static bool CanSell(ArtifactInventoryItem item) => item != null && !item.locked && !HasWearer(item);

        private void SetOrganizing(bool enabled)
        {
            organizing = enabled;
            if (enabled) selected = null;
            saleIds.Clear();
            ShowSaleMenu(false);
        }

        private void ShowSaleMenu(bool open)
        {
            saleMenu.SetActive(open);
            var settings = (Image)saleTools.Require<GameButton>("settings").targetGraphic;
            settings.sprite = open ? ui.Get<Image>("DetailSkillActive").sprite :
                saleTools.Require<GameButton>("reset").GetComponent<Image>().sprite;
            saleTools.Require<Image>("gear").color = open ? Color.black : Color.white;
            if (open) PaintSaleRules();
        }

        private void PaintSaleRules()
        {
            void Paint(string key, bool selected)
            {
                saleTools.Require<GameButton>(key).targetGraphic.color = selected ? new Color32(27,70,24,255) : Color.clear;
                saleTools.Require<Image>(key + "On").enabled = selected;
            }
            for (int i = 1; i <= 5; ++i) Paint("star" + i, saleRarities[i]);
            for (int i = 0; i < 4; ++i)
            {
                Paint("band" + i, saleBands[i]);
                saleTools.Require<GameText>("band" + i + "Text").color = saleBands[i] ? new Color32(143,214,18,255) : Color.gray;
            }
        }

        private void ToggleSaleItem(ArtifactInventoryItem item)
        {
            if (CanSell(item) && !saleIds.Remove(item.instanceId) && saleIds.Count < MaxSaleItems)
                saleIds.Add(item.instanceId);
            if (!saleIds.Contains(item.instanceId))
                selected = visible.LastOrDefault(candidate => saleIds.Contains(candidate.instanceId));
            Refresh(false);
        }

        private ArtifactInventoryItem[] SelectedForSale() =>
            visible.Where(item => CanSell(item) && saleIds.Contains(item.instanceId)).ToArray();

        private void DrawSaleTools(bool show)
        {
            saleTools.gameObject.SetActive(show);
            ui.Get<RectTransform>("ClassStrip").gameObject.SetActive(!show || !organizing);
            if (!show) return;
            var manage = saleTools.Require<GameButton>("manage");
            manage.interactable = !busy && !loading && !failed && snapshot?.used > 0;
            ((Image)manage.targetGraphic).sprite = organizing ? ui.Get<Image>("DetailSkillActive").sprite :
                saleTools.Require<GameButton>("reset").GetComponent<Image>().sprite;
            var caption = saleTools.Require<GameText>("manageText");
            caption.text = locale.Resolve(organizing ? Prefix + "cancel" : "home.hero_inventory.organize");
            caption.color = organizing ? Color.black : Color.white;
            saleBar.gameObject.SetActive(organizing);
            if (!organizing) return;
            var items = SelectedForSale();
            // A filter, lock or fresh inventory snapshot must never leave invisible sale candidates.
            if (items.Length != saleIds.Count) saleIds.IntersectWith(items.Select(item => item.instanceId));
            var (gold, powder) = Proceeds(items);
            saleTools.Require<GameText>("gold").text = "+" + gold;
            saleTools.Require<GameText>("powder").text = "+" + powder;
            saleTools.Require<GameText>("count").text = "[" + items.Length + "]";
            saleTools.Require<GameObject>("proceeds").SetActive(items.Length > 0);
            saleTools.Require<GameButton>("reset").interactable = items.Length != 0;
            saleTools.Require<Image>("arrows").color = items.Length == 0 ? Color.gray : Color.white;
            saleTools.Require<GameButton>("sell").interactable = items.Length != 0 && !busy && !failed;
        }

        private (string Gold, string Powder) Proceeds(IEnumerable<ArtifactInventoryItem> items)
        {
            long gold = 0, powder = 0;
            foreach (var item in items)
            {
                var template = art.Find(item.templateId).template;
                gold += template.SellGold;
                powder += template.SellPowder;
            }
            return (gold.ToString("N0", CultureInfo.InvariantCulture), powder.ToString("N0", CultureInfo.InvariantCulture));
        }

        private void DrawSaleRewards(ArtifactInventoryItem[] items)
        {
            ui.Get<GameButton>("ConfirmShade").targetGraphic.color = new Color(0,0,0,items != null ? .96f : .75f);
            saleRewards.gameObject.SetActive(items != null);
            if (items == null) return;
            var (gold,powder) = Proceeds(items);
            saleRewards.Require<GameText>("goldAmount").text = gold;
            var powderText = saleRewards.Require<GameText>("powderAmount");
            powderText.text = powder;
            powderText.enabled = powder != "1";
        }
    }
}
