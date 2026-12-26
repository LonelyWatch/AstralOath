using System;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.Mail;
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
        private readonly HeaderRecovery recovery;
        private BindingMap tip;
        private GameObject active;
        private int generation;

        // scope 管理顶栏事件与临时材质，load 提供通用提示预制体，resolve 解析文案。构造无返回值。
        public HeaderItemBinder(BindingScope scope, Func<Task<GameObject>> load, Func<string, string> resolve)
            : this(scope, load, resolve, null) { }

        // session 提供本次登录的钱包时钟；未登录时保留普通物品提示。
        public HeaderItemBinder(BindingScope scope, Func<Task<GameObject>> load, Func<string, string> resolve, MailSession session)
        {
            recovery = session == null ? null : new HeaderRecovery(session, resolve, scope);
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

        // summon 为召唤页绑定表，readSharedItem 在长按时读取复用格当前的物品 ID。返回 void，绑定五个资源格。
        public void BindSummon(BindingMap summon, Func<string> readSharedItem)
        {
            BindAmount(summon, "transmitBalance", "goldTransmitStones");
            BindAmount(summon, "moonBalance", "galaxyBookmarks");
            var shared = summon.Require<GameText>("mysticBalance").transform.parent.GetComponent<BindingMap>();
            BindToken(shared, readSharedItem);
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

        // bag（BindingMap）为背包绑定表。返回 void，给装备和神器强化页的金币数字添加阴影和物品提示。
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
                    Bind(target.gameObject, icon, value, () => "gold");
                }
            }
        }

        private void BindAmount(BindingMap map, string key, string id) =>
            BindToken(map.Require<GameText>(key).transform.parent.GetComponent<BindingMap>(), id);

        // token（BindingMap）为通用顶栏资源格，key（string）为固定资源标识。返回 void，统一换算旧标识后绑定提示。
        private void BindToken(BindingMap token, string key)
        {
            string id = key switch {
                "leaf" => "leif", "crystals" => "skystones", "mola" => "ma_moragora1", _ => key
            };
            BindToken(token, () => id);
            if (id == "flags" || id == "energy") recovery?.Bind(token.Require<GameText>("value"), id);
        }

        // token（BindingMap）为顶栏资源格，readId（Func<string>）返回当前物品标识。返回 void，为主按钮和快捷入口绑定同一份提示。
        private void BindToken(BindingMap token, Func<string> readId)
        {
            var icon = token.Require<Image>("icon");
            var label = token.Require<GameText>("value");
            balances.Bind(label);
            Bind(token.Require<GameButton>("button").gameObject, icon, label, readId);
            // Some shop icons have a child shortcut which receives the press instead of the token.
            foreach (var shortcut in icon.GetComponentsInChildren<GameButton>(true))
                Bind(shortcut.gameObject, icon, label, readId);
        }

        // source（GameObject）接收长按，icon（Image）与 label（GameText）提供图标和余额，readId（Func<string>）提供物品标识。
        // 返回 void，绑定手势并在释放时使未完成的展示请求失效。
        private void Bind(GameObject source, Image icon, GameText label, Func<string> readId)
        {
            // 无参数，返回 void。结束当前入口的长按并关闭其弹板。
            void Hide()
            {
                if (source != active) return;
                active = null;
                ++generation;
                recovery?.Hide();
                if (tip) tip.gameObject.SetActive(false);
            }
            HoldTooltipBinding.Bind(source, scope, () =>
            {
                active = source;
                _ = ShowAsync(++generation, icon, label, readId);
            }, Hide);
        }

        // version（int）标识当前长按，icon（Image）为资源图标，label（GameText）为持有量，readId（Func<string>）读取实际物品标识。
        // 返回 Task，通用弹板加载后同步刷新图标、品质、名称、说明与余额；长按结束或页面关闭则放弃本次展示。
        private async Task ShowAsync(int version, Image icon, GameText label, Func<string> readId)
        {
            string id = null;
            try
            {
                var source = tip ? null : await load();
                if (scope.Token.IsCancellationRequested || version != generation || !active || !active.activeInHierarchy) return;
                id = readId();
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
                tip.Require<Image>("tooltipItemBackground").sprite = ItemFrames.Resolve(tip, id, icon.sprite);
                var nameKey = id switch {
                    "goldTransmitStones" or "powder" => "gm.res." + id,
                    "flags" => "commerce.item.flags",
                    _ => "shop.rewardName." + id
                };
                string description = RewardItemText.Description(id);
                string amount = label.text.Split('<', '/')[0].Trim();
                string footer = string.IsNullOrEmpty(amount) || amount == "—" ? null :
                    string.Format(resolve("commerce.ownedTooltip"), amount);
                float height = HoldTooltipBinding.FitDescription(tip, description, footer);
                if (recovery != null) height = recovery.Prepare(tip, id, description, height);
                ItemTooltipBinder.Show(tip, icon.rectTransform, RewardItemText.Kind(id), resolve(nameKey),
                    description, height, footer);
            }
            catch (OperationCanceledException) when (scope.Token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (version != generation || scope.Token.IsCancellationRequested) return;
                recovery?.Hide();
                if (tip) tip.gameObject.SetActive(false);
                Debug.LogWarning("Header tooltip " + id + ": " + error.Message);
            }
        }
    }
}
