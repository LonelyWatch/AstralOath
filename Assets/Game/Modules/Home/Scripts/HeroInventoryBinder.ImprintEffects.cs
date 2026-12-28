using System;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Home
{
    public sealed partial class HeroInventoryBinder
    {
        const string UnlockPrompt = "home/imprint-unlock";
        GameButton memoryRelease, memorySelf;
        bool effectChanging;

        // 选择按钮仅创建一次。原有档位列表、滚动及外侧关闭沿用同一个效果窗口。
        void BindImprintEffects(BindingScope scope)
        {
            scope.Add(() =>
            {
                if (memoryRelease) Object.Destroy(memoryRelease.gameObject);
                if (memorySelf) Object.Destroy(memorySelf.gameObject);
                memoryRelease = memorySelf = null;
                effectChanging = false;
            });
        }

        void HideImprintEffects()
        {
            if (rosterWindows?.IsOverlayOpen(UnlockPrompt) == true) rosterWindows.CloseOverlay(UnlockPrompt);
            growthTooltip?.Hide();
        }

        HeroGrowthItem UnlockMaterial() => growthState?.instanceId == selected?.instanceId
            ? growthState?.items?.FirstOrDefault(x => x.action == "imprintUnlock") : null;

        void PaintImprintEffects(int releaseCount, int focusCount)
        {
            if (selected == null || screen == null || !transfer) return;
            var face = G<ScrollRect>("imprintScroll").transform.parent;
            bool active = selected.imprintRank > 0;
            bool self = active && selected.imprintUnlocked && selected.imprintSelf;
            bool loaded = selected.instanceId == growthState?.instanceId;
            if (!memoryRelease)
            {
                memoryRelease = AddChoice("MemoryRelease", false);
                memorySelf = AddChoice("MemorySelf", true);
                view.LayoutGrowthImprint(growth);
            }
            PaintChoice("release", "Release", memoryRelease, active && !self, false, releaseCount);
            PaintChoice("focus", "Focus", memorySelf, self, !selected.imprintUnlocked, focusCount);

            GameButton AddChoice(string name, bool focus)
            {
                var rect = MemoryPage.Rect(name, face, 0, 0, 194, 72);
                var image = rect.gameObject.AddComponent<Image>();
                image.type = Image.Type.Sliced;
                rect.gameObject.AddComponent<CanvasGroup>();
                var button = rect.gameObject.AddComponent<GameButton>();
                button.targetGraphic = image;
                button.KeepBrightnessWhenDisabled = true;
                button.DimOnPress = true;
                button.BindBack(screen, () => ChooseImprintEffect(focus));
                var text = MemoryPage.Rect("Caption", rect, 0, 0, 0, 0).gameObject.AddComponent<GameText>();
                text.rectTransform.anchorMin = Vector2.zero;
                text.rectTransform.anchorMax = Vector2.one;
                text.font = G<GameText>("imprintSummary").font;
                text.fontSize = text.fontSizeMax = 26;
                text.fontSizeMin = 18;
                text.enableAutoSizing = true;
                text.alignment = TextAlignmentOptions.Center;
                text.raycastTarget = false;
                text.enableWordWrapping = false;
                return button;
            }

            void PaintChoice(string key, string prefix, GameButton choice, bool applied, bool locked, int rows)
            {
                bool available = active && !locked;
                var mark = G<Image>(key + "Mark");
                mark.color = available ? Color.white : new Color32(101, 113, 122, 255);
                G<Image>(key + "Lock").enabled = !available;
                face.Find(prefix + "Title").GetComponent<GameText>().color =
                    available ? Color.white : new Color32(110, 119, 128, 255);
                face.Find(prefix + "Description").GetComponent<GameText>().color =
                    available ? new Color32(204, 221, 230, 255) : new Color32(96, 113, 127, 255);
                choice.image.sprite = Tr<Image>(applied ? "optionOn" : "optionOff").sprite;
                choice.GetComponent<CanvasGroup>().interactable =
                    active && !applied && loaded && !SavingImprintEffect && rows > 0;
                var caption = choice.GetComponentInChildren<GameText>(true);
                caption.text = applied ? ImprintLabels.Applied : locked ? ImprintLabels.Unlock : ImprintLabels.Select;
                caption.color = applied ? Color.black : Color.white;
                var item = locked ? UnlockMaterial() : null;
                var badge = choice.transform.Find("Badge")?.GetComponent<Image>() ??
                    MemoryPage.Picture("Badge", choice.transform, null, 0, 0, 45, 45);
                SetSprite(badge, applied ? Tr<Image>("check").sprite : GrowthItemIcon(item));
                badge.preserveAspect = true;
                badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(applied ? 1 : 0, .5f);
                badge.rectTransform.anchoredPosition = Vector2.right * (applied ? -30 : 30);
                caption.margin = !badge.enabled ? Vector4.zero :
                    applied ? new Vector4(0, 0, 47, 0) : new Vector4(47, 0, 0, 0);
                for (int i = 0; i < rows; ++i)
                {
                    var row = Node(key + "Row" + i);
                    var highlight = row.GetComponent<Image>() ?? row.AddComponent<Image>();
                    highlight.sprite = Tr<Image>("optionOn").sprite;
                    highlight.type = Image.Type.Sliced;
                    highlight.raycastTarget = false;
                    highlight.color = new Color(.63f, .80f, 1f, applied ? .115f : .024f);
                    highlight.enabled = active && i + 1 == selected.imprintRank;
                    if (!applied) continue;
                    var color = MemoryColor(i + 1);
                    G<Image>(key + "Rank" + i).color = Color.white;
                    G<Image>(key + "Stat" + i).color = color;
                    G<GameText>(key + "Value" + i).color = color;
                }
            }
        }

        bool SavingImprintEffect => effectChanging || sending;

        Task ChooseImprintEffect(bool self)
        {
            if (SavingImprintEffect || selected == null || selected.imprintRank < 1 ||
                selected.instanceId != growthState?.instanceId || rosterWindows.IsOverlayOpen(UnlockPrompt))
                return Task.CompletedTask;
            if (!self || selected.imprintUnlocked)
                return selected.imprintSelf == self ? Task.CompletedTask : SaveEffect(false, self);
            var item = UnlockMaterial();
            if (item == null) { actionToast.Show(ImprintLabels.NoShard, screen); return Task.CompletedTask; }
            rosterWindows.ShowOverlay(UnlockPrompt, opening =>
            {
                var modal = Inv<GameObject>("transferPrompt");
                var question = Inv<BindingMap>("transferQuestion");
                panels.OpenScoped(modal, opening);
                var panel = (RectTransform)question.transform;
                var oldSize = panel.sizeDelta;
                panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 815);
                question.Require<GameText>("title").text = "";
                question.Require<GameText>("body").text = "";
                var details = MemoryPage.Rect("UnlockInfo", panel, 0, 0, 0, 0);
                details.anchorMin = Vector2.zero;
                details.anchorMax = Vector2.one;
                opening.Add(() =>
                {
                    growthTooltip?.Hide();
                    if (panel) panel.sizeDelta = oldSize;
                    if (details) { details.gameObject.SetActive(false); Object.Destroy(details.gameObject); }
                });
                void Text(string name, string value, float x, float y, float width, int size, Color color)
                {
                    var label = MemoryPage.Rect(name, details, x, y, width, size * 1.7f).gameObject.AddComponent<GameText>();
                    label.font = G<GameText>("imprintSummary").font;
                    label.alignment = x == 0 ? TextAlignmentOptions.Center : TextAlignmentOptions.Left;
                    label.text = value;
                    label.fontSize = size;
                    label.raycastTarget = false;
                    label.color = color;
                }
                var muted = new Color32(176, 198, 209, 255);
                Text("UnlockHeader", ImprintLabels.UnlockTitle, 0, 311, 980, 46, Color.white);
                Text("UnlockRule", ImprintLabels.UnlockText, 0, 156, 1400, 29, muted);
                Text("UnlockHint", ImprintLabels.UnlockConfirm, 0, 112, 1240, 29, muted);
                Text("OwnedShards", L("owned") + " " + Num(item.quantity), 0, 12, 600, 30, muted);
                var icon = GrowthItemIcon(item);
                var frame = MemoryPage.Picture("UnlockShard", details, Quality(item), -110, -128, 127, 127);
                frame.raycastTarget = true;
                MemoryPage.Picture("ShardIcon", frame.transform, icon, 0, 0, 109, 109);
                Text("ShardKind", RewardItemText.Kind(item.itemId), 134, -98, 334, 26, muted);
                Text("ShardName", item.name, 134, -138, 334, 31, Color.white);
                Text("UsedShardCount", "1", -110, -186, 19, 28, Color.white);
                HoldTooltipBinding.BindItem(opening, frame.gameObject, frame.rectTransform, growthBag.Require<BindingMap>("itemTooltip"),
                    icon, RewardItemText.Kind(item.itemId), item.name, item.description ?? RewardItemText.Description(item.itemId),
                    GameText.Format(locale, "bag.growth.owned", item.quantity), Quality(item));
                question.Require<GameText>("cancelLabel").text = locale.Resolve("arena.cancel");
                question.Require<GameText>("confirmLabel").text = locale.Resolve("arena.confirm") + " × 1";
                var confirm = question.Require<GameButton>("confirm");
                confirm.interactable = item.quantity > 0;
                opening.Add(() => { if (confirm) confirm.interactable = true; });
                question.Require<GameButton>("cancel").BindForWindow(opening, () => rosterWindows.CloseOverlay(UnlockPrompt));
                confirm.BindBack(opening, () => SaveEffect(true, true));
            });
            return Task.CompletedTask;
        }

        async Task SaveEffect(bool unlock, bool self)
        {
            if (SavingImprintEffect || selected == null) return;
            var opening = screen;
            var id = selected.instanceId;
            effectChanging = true;
            if (unlock) rosterWindows.CloseOverlay(UnlockPrompt);
            try
            {
                if (await ChangeImprintAsync(unlock, self)) memoryPage?.Refresh();
            }
            finally
            {
                effectChanging = false;
                if (screen == opening && !opening.Token.IsCancellationRequested && selected?.instanceId == id &&
                    growth && Node("imprintModal").activeInHierarchy)
                    PaintImprint(artwork[selected.templateId]);
            }
        }
    }
}
