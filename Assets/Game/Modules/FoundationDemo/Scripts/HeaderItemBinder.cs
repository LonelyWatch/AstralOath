using System;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    // Page-scoped. All tokens share a tooltip and read the currently displayed amount on hold.
    public sealed class HeaderItemBinder
    {
        private readonly BindingScope scope;
        private readonly Func<Task<GameObject>> load;
        private readonly Func<string, string> resolve;
        private readonly SoftTextShadow balances;
        private BindingMap tip;
        private GameObject active;
        private int generation;

        // scope 管理顶栏事件与临时材质，load 提供通用提示预制体，resolve 解析文案。构造无返回值。
        public HeaderItemBinder(BindingScope scope, Func<Task<GameObject>> load, Func<string, string> resolve)
        {
            this.scope = scope;
            balances = new SoftTextShadow(scope);
            this.load = load;
            this.resolve = resolve;
            scope.Add(() => { if (tip) UnityEngine.Object.Destroy(tip.gameObject); });
        }

        public void BindAccount(BindingMap header)
        {
            foreach (string key in AccountHeader.WalletKeys)
                BindToken(header.Require<GameObject>(key + "Token").GetComponent<BindingMap>(), key);
        }

        public void BindMail(BindingMap mail)
        {
            foreach (string key in new[] { "flags", "energy", "gold", "crystals" })
                BindAmount(mail, key, key);
        }

        public void BindSummon(BindingMap summon)
        {
            BindAmount(summon, "transmitBalance", "goldTransmitStones");
            BindAmount(summon, "moonBalance", "galaxyBookmarks");
            BindAmount(summon, "mysticBalance", "mysticMedals");
            BindAmount(summon, "balance", "bookmarks");
            BindAmount(summon, "skyBalance", "skystones");
        }

        public void BindShop(BindingMap shop)
        {
            BindAmount(shop, "balance", "conquest");
            BindAmount(shop, "gold", "gold");
            BindAmount(shop, "crystals", "crystals");
            foreach (string key in new[] { "friendship", "energy", "leaf", "gold", "skystones",
                "goldTransmitStones", "silverTransmitStones", "powder", "voucher" })
                BindToken(shop.Require<BindingMap>("currency." + key), key);
        }

        // bag 为背包绑定表。返回 void，给装备和神器强化页的金币数字添加阴影和物品提示。
        public void BindEnhancement(BindingMap bag)
        {
            // Both enhancement pages predate TopBarToken. Give the number and icon the same gesture.
            foreach (string key in new[] { "gearEnhancement", "artifactEnhancement" })
            {
                var value = bag.Require<BindingMap>(key).Require<GameText>("balance");
                balances.Bind(value);
                var icon = value.transform.parent.Find(key == "gearEnhancement" ? "Gold" : "GoldIcon").GetComponent<Image>();
                foreach (Graphic target in new Graphic[] { icon, value })
                {
                    bool original = target.raycastTarget;
                    target.raycastTarget = true;
                    scope.Add(() => { if (target) target.raycastTarget = original; });
                    Bind(target.gameObject, icon, value, "gold");
                }
            }
        }

        private void BindAmount(BindingMap map, string key, string id) =>
            BindToken(map.Require<GameText>(key).transform.parent.GetComponent<BindingMap>(), id);

        // token 为通用顶栏资源格，key 为资源标识。返回 void，统一绑定数量阴影、长按与快捷入口。
        private void BindToken(BindingMap token, string key)
        {
            var icon = token.Require<Image>("icon");
            var label = token.Require<GameText>("value");
            balances.Bind(label);
            string id = key switch {
                "leaf" => "leif", "crystals" => "skystones", "mola" => "ma_moragora1", _ => key
            };
            Bind(token.Require<GameButton>("button").gameObject, icon, label, id);
            // Some shop icons have a child shortcut which receives the press instead of the token.
            foreach (var shortcut in icon.GetComponentsInChildren<GameButton>(true))
                Bind(shortcut.gameObject, icon, label, id);
        }

        private void Bind(GameObject source, Image icon, GameText label, string id)
        {
            void Hide()
            {
                if (source != active) return;
                active = null;
                ++generation;
                if (tip) tip.gameObject.SetActive(false);
            }
            HoldTooltipBinding.Bind(source, scope, () =>
            {
                active = source;
                _ = ShowAsync(++generation, icon, label, id);
            }, Hide);
        }

        private async Task ShowAsync(int version, Image icon, GameText label, string id)
        {
            try
            {
                var source = tip ? null : await load();
                if (scope.Token.IsCancellationRequested || version != generation || !active || !active.activeInHierarchy) return;
                var canvas = active.GetComponentInParent<Canvas>();
                if (!canvas) return;
                while (!canvas.isRootCanvas && !canvas.overrideSorting)
                    canvas = canvas.transform.parent.GetComponentInParent<Canvas>();
                if (!tip)
                {
                    tip = UnityEngine.Object.Instantiate(source, canvas.transform, false).GetComponent<BindingMap>();
                    foreach (var graphic in tip.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
                }
                if (tip.transform.parent != canvas.transform) tip.transform.SetParent(canvas.transform, false);
                tip.transform.SetAsLastSibling();
                tip.gameObject.SetActive(true);
                tip.Require<Image>("tooltipIcon").sprite = icon.sprite;
                var nameKey = id switch {
                    "goldTransmitStones" or "powder" => "gm.res." + id,
                    "flags" => "commerce.item.flags",
                    _ => "shop.rewardName." + id
                };
                string description = RewardItemText.Description(id);
                string amount = label.text.Split('<', '/')[0].Trim();
                string footer = string.IsNullOrEmpty(amount) || amount == "—" ? null :
                    string.Format(resolve("commerce.ownedTooltip"), amount);
                ItemTooltipBinder.Show(tip, icon.rectTransform, RewardItemText.Kind(id), resolve(nameKey),
                    description, HoldTooltipBinding.FitDescription(tip, description, footer), footer);
            }
            catch (OperationCanceledException) when (scope.Token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (version != generation || scope.Token.IsCancellationRequested) return;
                if (tip) tip.gameObject.SetActive(false);
                Debug.LogWarning("Header tooltip " + id + ": " + error.Message);
            }
        }
    }
}
