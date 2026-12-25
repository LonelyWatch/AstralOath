using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Dungeons
{
    // UI closures are local to the opening. Only the original command survives a page change.
    internal sealed class DungeonSweep
    {
        readonly DungeonUiServices services;
        readonly ILocaleService locale;
        readonly DungeonPageDto page;
        readonly DungeonStageDto stage;
        readonly BindingScope owner;
        readonly Action refresh, close;
        bool unlockRejected;
        public bool Busy { get; private set; }

        internal DungeonSweep(DungeonUiServices services, ILocaleService locale, DungeonPageDto page,
            DungeonStageDto stage, BindingScope owner, Action refresh, Action close)
        {
            this.services = services;
            this.locale = locale;
            this.page = page;
            this.stage = stage;
            this.owner = owner;
            this.refresh = refresh;
            this.close = close;
        }

        string Text(string key, params object[] values) =>
            string.Format(CultureInfo.InvariantCulture, locale.Resolve("dungeon.sweep." + key), values);

        // A pending receipt stays reachable even after the original spend depleted the wallet.
        internal bool Available => services.PendingSweeps.ContainsKey(stage.id) || BlockedReason() == null;

        // 检查关卡本身是否开放、服务端永久资格及体力。无参数，返回 string 提示或 null 表示可扫荡。
        string BlockedReason()
        {
            if (page.sweepRequiredWins <= 0 || page.sweepLimit <= 0 || page.revision == 0 || stage.energyCost <= 0 ||
                !DungeonSelection.CanEnter(stage, page.rank)) return Text("unavailable");
            if (unlockRejected) return Text("locked", page.sweepRequiredWins);
            if (!stage.sweepUnlocked) return Text("requirements", stage.sweepStreak, page.sweepRequiredWins);
            if (page.energy < stage.energyCost) return Text("energy");
            return null;
        }

        internal void Open(BindingMap panel, BindingScope scope) => BindPanel(panel, scope, null);

        internal void OpenInventoryWarning(BindingMap panel, BindingScope scope) =>
            BindPanel(panel, scope, Text("inventory"));

        // 绑定扫荡提示、选量和回执重试。panel（BindingMap）为弹板，scope（BindingScope）为本次打开的作用域，
        // startWarning（string）为开战时的可选警告。返回 void，关闭后解绑并取消尚未完成的等待。
        void BindPanel(BindingMap panel, BindingScope scope, string startWarning)
        {
            var summary = panel.Require<GameText>("summary");
            var cost = panel.Require<GameText>("cost");
            var quantity = panel.Require<BindingMap>("quantity");
            var cancel = panel.Require<GameButton>("cancel");
            var confirm = panel.Require<GameButton>("confirm");
            var confirmLabel = panel.Require<GameText>("confirmLabel");
            services.PendingSweeps.TryGetValue(stage.id, out var pending);
            // A completed debit can leave less energy than even one run. Its old receipt
            // is still retrievable by id, regardless of the current price or catalog.
            var blocked = startWarning ?? (pending == null ? BlockedReason() : null);
            panel.Require<GameText>("title").text = startWarning == null ? Text("title") : stage.displayName;
            var banner = (RectTransform)panel.Require<BindingMap>("banner").transform;
            var cancelRect = (RectTransform)cancel.transform;
            var confirmRect = (RectTransform)confirm.transform;
            void ShowActions(bool purchase)
            {
                banner.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, purchase ? 680 : 478);
                quantity.gameObject.SetActive(purchase);
                cost.gameObject.SetActive(purchase);
                confirm.gameObject.SetActive(purchase);
                // Preserve the shared controls' bottom inset, including when the panel is reused.
                cancelRect.anchoredPosition = new Vector2(purchase ? -confirmRect.anchoredPosition.x : 0,
                    cancelRect.anchoredPosition.y);
                panel.Require<GameText>("cancelLabel").text = locale.Resolve(purchase ? "dungeon.cancel" : "dungeon.confirm");
            }
            summary.text = blocked ?? stage.displayName;
            ShowActions(blocked == null);
            cancel.interactable = true;
            cancel.BindBack(scope, () => { if (!Busy) close(); return Task.CompletedTask; });
            if (blocked != null) return;

            int maximum = pending?.count ?? (int)Math.Min(page.sweepLimit, page.energy / stage.energyCost);
            void Resolve()
            {
                if (services.PendingSweeps.TryGetValue(stage.id, out var current) && ReferenceEquals(current, pending))
                    services.PendingSweeps.Remove(stage.id);
                pending = null;
            }
            void Paint(int count)
            {
                cost.text = Text("cost", (long)count * stage.energyCost, page.energy);
                if (!Busy && pending == null) summary.text = stage.displayName;
            }
            var picker = new QuantitySelectBinder(new QuantitySelect(quantity), locale, scope, Paint);
            picker.SetRange(1, maximum, pending?.count ?? 1);
            Paint(picker.Value);
            confirm.interactable = true;
            void Ready()
            {
                if (pending != null)
                {
                    summary.text = Text("retry");
                    cost.text = Text("original", pending.count, pending.expectedEnergyCost);
                }
                confirmLabel.text = Text(pending == null ? "action" : "retryAction");
                picker.SetInteractable(pending == null);
                cancel.interactable = true;
            }
            Ready();
            confirm.Bind(scope, async ct =>
            {
                if (Busy || ct.IsCancellationRequested) return;
                if (services.Sweep == null) { summary.text = Text("unavailable"); return; }
                services.PendingSweeps.TryGetValue(stage.id, out var current);
                if (!ReferenceEquals(pending, current)) { close(); return; }
                Busy = true;
                picker.SetInteractable(false);
                cancel.interactable = false;
                summary.text = Text("busy");
                bool retry = pending != null;
                if (!retry)
                {
                    pending = new DungeonSweepRequest
                    {
                        requestId = Guid.NewGuid().ToString("N"), revision = page.revision, count = picker.Value,
                        expectedEnergyCost = (long)stage.energyCost * picker.Value
                    };
                    services.PendingSweeps.Add(stage.id, pending);
                }
                try
                {
                    var result = await services.Sweep(stage, pending, ct);
                    ct.ThrowIfCancellationRequested();
                    // A recovered receipt proves the old grant, not the current balance.
                    // Keep the request pending until its live balance can be read too.
                    var live = retry ? await services.ReadPage(ct) : null;
                    ct.ThrowIfCancellationRequested();
                    Resolve();
                    page.rank = live?.rank ?? result.rank;
                    page.energy = live?.energy ?? result.energy;
                    page.naturalEnergyCap = live?.naturalEnergyCap ?? result.naturalEnergyCap;
                    refresh();
                    close();
                    // Closing the quantity panel cancels ct. The receipt belongs to the page.
                    await result.ShowRewards(owner);
                }
                catch (IOException error) when (!ct.IsCancellationRequested)
                {
                    string message = error.Message switch
                    {
                        "dungeon_sweep_locked" => Text("locked", page.sweepRequiredWins),
                        "energy_insufficient" => Text("energy"),
                        "equipment_inventory_full" => Text("inventory"),
                        "resource_overflow" => Text("overflow"),
                        "dungeon_stage_locked" or "dungeon_config_changed" or "request_conflict" or
                        "dungeon_equipment_unavailable" or "dungeon_battle_unavailable" or "invalid_dungeon_stage" or
                            "invalid_dungeon_sweep" => Text("unavailable"),
                        _ => null
                    };
                    if (message != null)
                    {
                        Resolve();
                        summary.text = message;
                        // 目录快照已失效，服务端未返回最新进度，留在当前页时不再用旧资格发起购买。
                        if (error.Message == "dungeon_sweep_locked") unlockRejected = true;
                        if (retry || unlockRejected)
                        {
                            // A rejected retry ends the old order. Never turn the retry button
                            // into a new purchase using an obsolete quantity range.
                            ShowActions(false);
                        }
                    }
                }
                finally
                {
                    Busy = false;
                    if (!scope.Token.IsCancellationRequested) Ready();
                }
            });
        }
    }
}
