using System;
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

        private void BindEquipmentLock(BindingScope scope, BindingMap column, Func<EquipmentInventoryItem> read)
        {
            var button = column.Require<GameButton>("lock");
            button.FeedbackSound = GameUiFeedback.Sound.Silent;
            button.KeepBrightnessWhenDisabled = true;
            void Toggle() => _ = SetEquipmentLockAsync(column, read(), enhancementLifetime);
            button.onClick.AddListener(Toggle);
            scope.Add(() => { if (button) button.onClick.RemoveListener(Toggle); });
        }

        private void PaintEquipmentLock(BindingMap column, EquipmentInventoryItem item)
        {
            if (column == bagPane) column.Require<GameButton>("delete").interactable = CanSell(item);
            var button = column.Require<GameButton>("lock");
            button.interactable = !loadFailed && !busy;
            var plate = button.GetComponent<Image>();
            plate.sprite = item.locked ? page.Require<Image>("artifactDetailSkillActive").sprite : unlockedEquipmentPlate;
            plate.color = Color.white;
            var glyph = (button.transform.Find("Icon") ?? button.transform.Find("LockIcon")).GetComponent<Image>();
            glyph.sprite = page.Require<Image>(item.locked ? "artifactLockOn" : "artifactLockOff").sprite;
            glyph.color = item.locked ? Color.black : Color.white;
        }

        private async Task SetEquipmentLockAsync(BindingMap column, EquipmentInventoryItem item, CancellationToken token)
        {
            if (busy || item == null || loadFailed || token.IsCancellationRequested || Get<GameObject>("dialog").activeSelf) return;
            var button = column.Require<GameButton>("lock");
            bool desired = !item.locked;
            long version = snapshot.version;
            busy = true;
            button.interactable = false;
            bool verified = false, rebuild = false;
            try
            {
                EquipmentInventorySnapshot fresh;
                try
                {
                    fresh = await api.ChangeAsync(desired ? "lock" : "unlock", Guid.NewGuid().ToString("N"),
                        null, item.instanceId, item.slot, version, token);
                }
                catch (Exception error) when (error is System.IO.IOException or System.Net.Http.HttpRequestException)
                {
                    // A timeout can follow a committed write. Read once without issuing a second toggle.
                    token.ThrowIfCancellationRequested();
                    fresh = await api.FetchAsync(token);
                    rebuild = true;
                }
                token.ThrowIfCancellationRequested();
                rebuild |= snapshot.version != version;
                AcceptSnapshot(fresh);
                var current = Items.FirstOrDefault(row => row.instanceId == item.instanceId);
                verified = current != null && current.locked == desired;
                if (verified && button && button.isActiveAndEnabled)
                    GameUiFeedback.Play(button, GameUiFeedback.Sound.ItemLock);
                if (selected != null) selected = Items.FirstOrDefault(row => row.instanceId == selected.instanceId);
                if (!rebuild && verified)
                {
                    // The only changed field is protection. Keep scroll position, row instances and the open panel.
                    for (int i = 0; i < reviewItems.Length; ++i)
                        if (reviewItems[i].instanceId == current.instanceId) reviewItems[i] = current;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                Debug.LogWarning("Equipment protection could not be verified: " + error.GetType().Name);
            }
            finally
            {
                busy = false;
                if (button) button.interactable = !loadFailed;
            }
            if (token.IsCancellationRequested) return;
            if (rebuild || !verified)
            {
                CloseEquipmentReview();
                if (ui.gameObject.activeSelf) Refresh();
                if (!verified) SetEquipmentStatus(L(rebuild ? "conflict" : "failed"));
                changed();
                return;
            }
            slotVersion = snapshot.version;
            PaintEquipmentLock(column, Items.First(row => row.instanceId == item.instanceId));
            if (!picker && selected != null) PaintEquipmentLock(bagPane, selected);
            if (!picker && itemCards.TryGetValue(item.instanceId, out var card))
                card.ShowProtection(desired ? page.Require<Image>("artifactLockOn") : null);
            SetEquipmentStatus("");
        }

        private void BindEquipmentReview(BindingScope scope)
        {
            bagPane.Require<GameButton>("review").BindForWindow(scope, ToggleBagSale);
            bagPane.Require<GameButton>("cleanup").BindBack(scope,()=>{OpenEquipmentReview();return Task.CompletedTask;});
        }
        private void OpenEquipmentReview()
        {
            if(busy||snapshot==null||loadFailed||enhancementLifetime.IsCancellationRequested)return;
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
            bagPane.Require<GameButton>("cleanup").interactable=!busy&&snapshot!=null&&!loadFailed;
        }
    }
}
