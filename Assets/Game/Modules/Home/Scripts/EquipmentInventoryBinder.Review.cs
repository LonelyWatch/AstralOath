using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.UI;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Home
{
    internal sealed partial class EquipmentInventoryBinder
    {
        private EquipmentInventoryItem[] reviewItems=Array.Empty<EquipmentInventoryItem>();

        private Sprite unlockedEquipmentPlate;

        // 仅覆盖显示。所有写操作仍按已确认的库存版本发起，同一件装备在收到回执前不接受第二次切换。
        private readonly Dictionary<string, bool> pendingLocks = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly Queue<string> lockOrder = new Queue<string>();
        private bool CanBrowseEquipment => !busy || pendingLocks.Count != 0;

        // item（EquipmentInventoryItem）为库存中的装备，返回 bool 表示应当显示的锁定状态。
        private bool DisplayLocked(EquipmentInventoryItem item) =>
            pendingLocks.TryGetValue(item.instanceId, out bool desired) ? desired : item.locked;

        // scope（BindingScope）管理监听，column（BindingMap）为当前详情列，read 读取点击时的装备。返回 void。
        private void BindEquipmentLock(BindingScope scope, BindingMap column, Func<EquipmentInventoryItem> read)
        {
            var button = column.Require<GameButton>("lock");
            button.FeedbackSound = GameUiFeedback.Sound.Silent;
            button.KeepBrightnessWhenDisabled = true;
            void Toggle()
            {
                if (!CanBrowseEquipment || loadFailed || organizingBag || requestId != null ||
                    enhancementLifetime.IsCancellationRequested || Get<GameObject>("dialog").activeSelf) return;
                var item = read();
                if (item == null || pendingLocks.ContainsKey(item.instanceId)) return;
                bool start = pendingLocks.Count == 0;
                pendingLocks.Add(item.instanceId, !item.locked);
                lockOrder.Enqueue(item.instanceId);
                busy = true;
                RefreshLockDisplays(item);
                GameUiFeedback.Play(button, GameUiFeedback.Sound.ItemLock);
                // 绑定到整个英雄页，关闭对比弹窗或返回背包时仍要接收回执。
                if (start) _ = DrainEquipmentLocksAsync(enhancementLifetime);
            }
            button.onClick.AddListener(Toggle);
            scope.Add(() => { if (button) button.onClick.RemoveListener(Toggle); });
        }

        // column（BindingMap）为详情列，item（EquipmentInventoryItem）为该列装备。返回 void。
        private void PaintEquipmentLock(BindingMap column, EquipmentInventoryItem item)
        {
            if (column == bagPane) column.Require<GameButton>("delete").interactable = CanSell(item);
            var button = column.Require<GameButton>("lock");
            button.interactable = !loadFailed && CanBrowseEquipment && !pendingLocks.ContainsKey(item.instanceId);
            bool locked = DisplayLocked(item);
            var plate = button.GetComponent<Image>();
            plate.sprite = locked ? page.Require<Image>("artifactDetailSkillActive").sprite : unlockedEquipmentPlate;
            plate.color = Color.white;
            var glyph = (button.transform.Find("Icon") ?? button.transform.Find("LockIcon")).GetComponent<Image>();
            glyph.sprite = page.Require<Image>(locked ? "artifactLockOn" : "artifactLockOff").sprite;
            glyph.color = locked ? Color.black : Color.white;
        }

        // item（EquipmentInventoryItem）为本次切换的装备。返回 void，只重绘关联标记和当前可见按钮，不重建网格。
        private void RefreshLockDisplays(EquipmentInventoryItem item)
        {
            if (itemCards.TryGetValue(item.instanceId, out var card) && card.Select)
                card.ShowProtection(DisplayLocked(item) ? page.Require<Image>("artifactLockOn") : null);
            SetEquipmentReviewItems(reviewItems);
            if (!picker && selected != null) PaintEquipmentLock(bagPane, selected);
            if (showingWornPopup && WornSlotItem() is EquipmentInventoryItem worn)
                PaintEquipmentLock(singleView.Map.Require<BindingMap>("popupItem"), worn);
            if (enhancementWindows.IsOverlayOpen("equipment-review"))
            {
                var view = page.Require<BindingMap>("gearReview");
                for (int i = 0; i < Math.Min(3, reviewItems.Length); ++i)
                    PaintEquipmentLock(view.Require<BindingMap>("column" + i), reviewItems[i]);
            }
        }

        // token（CancellationToken）随英雄页销毁取消。返回 Task，串行使用最新版本，不重发结果不明的写入。
        private async Task DrainEquipmentLocksAsync(CancellationToken token)
        {
            try
            {
                while (lockOrder.Count != 0)
                {
                    token.ThrowIfCancellationRequested();
                    string id = lockOrder.Dequeue();
                    bool desired = pendingLocks[id];
                    var basis = snapshot;
                    var item = Items.FirstOrDefault(row => row.instanceId == id);
                    bool rebuild = item == null;
                    if (item != null && item.locked != desired)
                    {
                        EquipmentInventorySnapshot fresh = null;
                        try
                        {
                            fresh = await api.ChangeLockAsync(basis, item, desired, Guid.NewGuid().ToString("N"), token);
                        }
                        catch (EquipmentRequestException error) when ((int)error.Status >= 400 &&
                            (int)error.Status < 500 && (int)error.Status != 408 && (int)error.Status != 409)
                        {
                            // 明确拒绝，没有提交，移除预览即可恢复原状态。
                        }
                        catch (Exception error) when (error is System.IO.IOException or System.Net.Http.HttpRequestException)
                        {
                            token.ThrowIfCancellationRequested();
                            // InventoryUncertain 通知后，优先复用首页已发起的库存回读。
                            // 未接入通知的调用方可能仍返回原快照，此时才直接查服。
                            fresh = await fetch(token);
                            token.ThrowIfCancellationRequested();
                            if (ReferenceEquals(fresh, basis)) fresh = await api.FetchAsync(token);
                            rebuild = true;
                        }
                        token.ThrowIfCancellationRequested();
                        rebuild |= snapshot.version != basis.version;
                        if (fresh != null) AcceptSnapshot(fresh);
                    }

                    pendingLocks.Remove(id);
                    busy = pendingLocks.Count != 0;
                    var current = Items.FirstOrDefault(row => row.instanceId == id);
                    bool verified = current != null && current.locked == desired;
                    slotVersion = snapshot.version;
                    if (rebuild || current == null)
                    {
                        CloseEquipmentReview();
                        if (ui.gameObject.activeSelf) Refresh();
                        changed();
                    }
                    else
                    {
                        if (selected?.instanceId == id) selected = current;
                        for (int i = 0; i < reviewItems.Length; ++i)
                            if (reviewItems[i].instanceId == id) reviewItems[i] = current;
                        RefreshLockDisplays(current);
                    }
                    SetEquipmentStatus(verified ? "" : L(rebuild ? "conflict" : "failed"));
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (token.IsCancellationRequested) return;
                Debug.LogWarning("Equipment protection could not be verified: " + error.GetType().Name);
                // 回读也失败时停止队列并禁止出售，等待玩家重试同步。
                loadFailed = true;
                pendingLocks.Clear();
                CloseEquipmentReview();
                if (ui.gameObject.activeSelf) Refresh();
            }
            finally
            {
                lockOrder.Clear();
                pendingLocks.Clear();
                busy = false;
            }
        }

        private void BindEquipmentReview(BindingScope scope)
        {
            bagPane.Require<GameButton>("review").BindForWindow(scope, ToggleBagSale);
            bagPane.Require<GameButton>("cleanup").BindBack(scope,()=>{OpenEquipmentReview();return Task.CompletedTask;});
        }
        private void OpenEquipmentReview()
        {
            if(!CanBrowseEquipment||snapshot==null||loadFailed||enhancementLifetime.IsCancellationRequested)return;
            enhancementWindows.ShowOverlay("equipment-review",opening=>
            {
                var view=new EquipmentReview(page.Require<BindingMap>("gearReview"));
                view.Root.transform.SetAsLastSibling();
                var binder=new EquipmentReviewBinder(view,opening,locale,()=>CloseEquipmentReview(),BindSlotArt,
                    ItemName,row=>L(row.grade)+L(row.slot),row=>L(row.kind),StatValue,
                    row=>SetProgress(row),SetArt);
                binder.SetItems(reviewItems);
                for (int i = 0; i < Math.Min(3, reviewItems.Length); ++i)
                {
                    string id = reviewItems[i].instanceId;
                    var column = view.Map.Require<BindingMap>("column" + i);
                    BindEquipmentLock(opening, column, () => Items.FirstOrDefault(row => row.instanceId == id));
                    PaintEquipmentLock(column, reviewItems[i]);
                }
                view.OpenScoped(panels,opening);
            });
        }
        private bool CloseEquipmentReview()
        {
            if(enhancementWindows==null||!enhancementWindows.IsOverlayOpen("equipment-review"))return false;
            enhancementWindows.CloseOverlay("equipment-review");return true;
        }
        private void SetEquipmentReviewItems(EquipmentInventoryItem[] visible)
        {
            reviewItems=visible;
            bagPane.Require<GameButton>("review").interactable=!busy&&snapshot!=null&&!loadFailed;
            bagPane.Require<GameButton>("cleanup").interactable=CanBrowseEquipment&&snapshot!=null&&!loadFailed;
        }
    }
}
