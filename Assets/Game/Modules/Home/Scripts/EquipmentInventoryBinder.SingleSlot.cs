using System;
using System.Linq;
using System.Threading;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    internal sealed partial class EquipmentInventoryBinder
    {
        private SingleSlotEquipment singleView;
        private SingleSlotEquipmentBinder singleCards;
        private string slotHero, slotName, candidateId;
        private string slotFeedback;
        private long slotVersion = -1;
        private bool showingWornPopup;
        private CancellationToken slotToken;

        private void BindSingleSlot(BindingScope scope)
        {
            singleView = new SingleSlotEquipment(Get<BindingMap>("singleSlot"));
            singleCards = new SingleSlotEquipmentBinder(singleView, BindSlotArt, ItemName, StatArt, StatValue);
            slotToken = scope.Token;
            void Hook(string key, UnityAction handler)
            {
                var button = singleView.Map.Require<GameButton>(key);
                button.onClick.AddListener(handler);
                scope.Add(() => { if (button) button.onClick.RemoveListener(handler); });
            }
            singleView.Map.Require<GameButton>("back").FeedbackSound = GameUiFeedback.Sound.PageBack;
            Hook("back", () => Back());
            Hook("dismiss", () => Back());
            Hook("change", () =>
            {
                if (!CanBrowseEquipment) return;
                showingWornPopup = false;
                candidateId = null;
                SetSingleSlotFeedback("");
                RefreshSingleSlot();
            });
            Hook("equip", () => SubmitSlotItem("equip"));
            Hook("unequip", () => SubmitSlotItem("unequip"));
            Hook("popupRemove", () => SubmitSlotItem("unequip"));
            Hook("retry", () => { if (!busy) _ = RetryAsync(slotToken); });
            scope.Add(ResetSingleSlot);
        }

        private EquipmentInventoryItem WornSlotItem() =>
            Items.FirstOrDefault(item => item.equippedHeroId == slotHero && item.slot == slotName);

        internal bool HasWornItem(string hero, int index) =>
            hero != null && loadouts.TryGetValue(hero, out var worn) && worn[index] != null;

        private EquipmentInventoryItem CandidateSlotItem() =>
            Items.FirstOrDefault(item => item.instanceId == candidateId && item.slot == slotName && item.equippedHeroId != slotHero);

        private bool TryShowSingleSlot(bool fromHero, string slot)
        {
            if (!CanBrowseEquipment) return true;
            ResetSingleSlot();
            string hero = currentHero()?.instanceId;
            if (!fromHero || string.IsNullOrEmpty(slot) || string.IsNullOrEmpty(hero)) return false;
            slotHero = hero;
            slotName = slot;
            picker = true;
            showingWornPopup = WornSlotItem() != null;
            selected = null;
            ui.gameObject.SetActive(true);
            Get<GameObject>("pickerSurface").SetActive(false);
            Get<GameButton>("shade").gameObject.SetActive(false);
            bagPane.gameObject.SetActive(false);
            CloseDialog();
            singleView.Show();
            RefreshSingleSlot();
            return true;
        }

        private void ResetSingleSlot()
        {
            slotHero = slotName = candidateId = null;
            slotVersion = -1;
            slotFeedback = "";
            showingWornPopup = false;
            if (singleView?.Root) singleView.Hide();
            singleCards?.ClearList();
        }

        private bool BackSingleSlot()
        {
            if (slotName == null) return false;
            if (CanBrowseEquipment) Hide();
            return true;
        }

        private void OnSingleSlotApplied()
        {
            if (slotName != null) Hide();
        }

        private void SetSingleSlotFeedback(string message)
        {
            if (slotName == null) return;
            slotFeedback = message;
            singleView.Map.Require<GameText>("feedback").text = message;
        }

        private bool RefreshSingleSlot()
        {
            if (slotName == null) return false;
            long version = snapshot?.version ?? -1;
            if (slotVersion >= 0 && version != slotVersion && (candidateId != null || requestId != null))
            {
                candidateId = null;
                selected = null;
                CloseDialog();
                SetSingleSlotFeedback(L("conflict"));
            }
            slotVersion = version;
            var worn = WornSlotItem();
            var candidate = CandidateSlotItem();
            PaintUpgrade(singleView.Map.Require<GameButton>("currentEnhance"),worn);
            PaintUpgrade(singleView.Map.Require<GameButton>("popupEnhance"),worn);
            PaintUpgrade(singleView.Map.Require<GameButton>("candidateEnhance"),candidate);
            singleView.Map.Require<GameButton>("currentEnhance").gameObject.SetActive(worn != null);
            singleView.Map.Require<GameButton>("candidateEnhance").gameObject.SetActive(candidate != null);
            if (candidate == null) candidateId = null;
            if (worn == null) showingWornPopup = false;
            singleView.Comparison.SetActive(!showingWornPopup);
            _ = panels.SetVisibleAsync(singleView.Popup, showingWornPopup);
            singleView.Map.Require<GameButton>("retry").gameObject.SetActive(loadFailed);
            singleView.Map.Require<GameText>("feedback").text = loadFailed ? L("loadFailed") : slotFeedback;
            if (showingWornPopup)
            {
                slotDetails.PaintPopup(singleView, worn, SetCount(worn));
                PaintEquipmentLock(singleView.Map.Require<BindingMap>("popupItem"), worn);
            }
            else
            {
                singleCards.ShowList(snapshot, slotName, slotHero, candidateId, ChooseSlotItem);
                slotDetails.PaintSlotColumn(singleView, "current", worn, SetCount(worn));
                slotDetails.PaintSlotColumn(singleView, "candidate", candidate, SetCount(candidate));
                singleView.Map.Require<GameButton>("equip").gameObject.SetActive(candidate != null);
                singleView.Map.Require<GameButton>("unequip").gameObject.SetActive(worn != null);
            }
            return true;
        }

        private void ChooseSlotItem(string id)
        {
            if (!CanBrowseEquipment || slotName == null || panels.IsOpen(Get<GameObject>("dialog"))) return;
            if (!Items.Any(i => i.instanceId == id && i.slot == slotName && i.equippedHeroId != slotHero)) return;
            if (candidateId != id) CloseDialog();
            candidateId = id;
            SetSingleSlotFeedback("");
            RefreshSingleSlot();
        }

        private void SubmitSlotItem(string operation)
        {
            if (busy || slotName == null || snapshot == null || loadFailed || panels.IsOpen(Get<GameObject>("dialog"))) return;
            var item = operation == "equip" ? CandidateSlotItem() : WornSlotItem();
            if (item == null) return;
            bool retry = action == operation && selected?.instanceId == item.instanceId && targetId == slotHero
                && requestId != null && quotedVersion == snapshot.version;
            selected = item;
            if (operation == "equip" && !string.IsNullOrEmpty(item.equippedHeroId))
            {
                Prepare(operation);
                return;
            }
            if (!retry)
            {
                action = operation;
                targetId = slotHero;
                quotedVersion = snapshot.version;
                requestId = Guid.NewGuid().ToString("N");
            }
            SetSingleSlotFeedback("");
            _ = SubmitAsync(slotToken);
        }
    }
}
