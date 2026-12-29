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
        BindingMap unlockQuestion;
        Image unlockFrame;
        GameText heldShards;
        bool effectChanging;

        // 选择按钮仅创建一次。原有档位列表、滚动及外侧关闭沿用同一个效果窗口。
        void BindImprintEffects(BindingScope scope)
        {
            scope.Add(() =>
            {
                if (memoryRelease) Object.Destroy(memoryRelease.gameObject);
                if (memorySelf) Object.Destroy(memorySelf.gameObject);
                memoryRelease = memorySelf = null;
                if (unlockQuestion) Object.Destroy(unlockQuestion.transform.parent.gameObject);
                unlockQuestion = null;
                unlockFrame = null;
                heldShards = null;
                effectChanging = false;
            });
        }

        void HideImprintEffects()
        {
            if (rosterWindows?.IsOverlayOpen(UnlockPrompt) == true) rosterWindows.CloseOverlay(UnlockPrompt);
            growthTooltip?.Hide();
        }

        HeroGrowthItem UnlockMaterial() => HasMemoryQuote
            ? growthState?.items?.FirstOrDefault(x => x.action == "imprintUnlock") : null;

        // releaseCount、focusCount（int）为开放型与自身刻印档位数。返回 void，按当前实例已确认状态绘制标记、行与选择按钮。
        void PaintImprintEffects(int releaseCount, int focusCount)
        {
            if (selected == null || screen == null || !transfer) return;
            var face = G<ScrollRect>("imprintScroll").transform.parent;
            bool loaded = HasMemoryQuote;
            int rank = loaded ? growthState.imprintRank : selected.imprintRank;
            bool active = rank > 0;
            bool unlocked = loaded ? growthState.imprintUnlocked : selected.imprintUnlocked;
            bool self = active && unlocked && MemorySelf;
            if (!memoryRelease)
            {
                var divider = face.Find("SectionDivider").GetComponent<Image>();
                var ornament = ImprintOrnament(inventoryMap);
                divider.sprite = ornament.sprite;
                divider.color = ornament.color;
                memoryRelease = AddChoice("MemoryRelease", false);
                memorySelf = AddChoice("MemorySelf", true);
                view.LayoutGrowthImprint(growth);
            }
            PaintChoice("release", "Release", memoryRelease, active && !self, false, releaseCount);
            PaintChoice("focus", "Focus", memorySelf, self, !unlocked, focusCount);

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
                text.fontSize = text.fontSizeMax = 29;
                text.fontSizeMin = 18;
                text.enableAutoSizing = true;
                text.alignment = TextAlignmentOptions.Center;
                text.raycastTarget = false;
                text.enableWordWrapping = false;
                MemoryPage.Picture("Badge", rect, null, 0, 0, 45, 45).preserveAspect = true;
                var amount = MemoryPage.Rect("BadgeCount", rect, 43, -26, 46, 28, new Vector2(0,.5f))
                    .gameObject.AddComponent<GameText>();
                amount.font = text.font;
                amount.fontSize = 21;
                amount.alignment = TextAlignmentOptions.Center;
                amount.raycastTarget = false;
                amount.text = "1";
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
                var caption = choice.transform.Find("Caption").GetComponent<GameText>();
                caption.text = applied ? ImprintLabels.Applied : locked ? ImprintLabels.Unlock : ImprintLabels.Select;
                caption.color = applied ? Color.black : Color.white;
                var item = active && locked ? UnlockMaterial() : null;
                var badge = choice.transform.Find("Badge").GetComponent<Image>();
                SetSprite(badge, applied ? Tr<Image>("check").sprite : GrowthItemIcon(item));
                badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(applied ? 1 : 0, .5f);
                badge.rectTransform.anchoredPosition = applied ? new Vector2(-35, 0) : new Vector2(43, 5);
                badge.rectTransform.sizeDelta = Vector2.one * (applied ? 49 : 74);
                choice.transform.Find("BadgeCount").gameObject.SetActive(item != null);
                caption.margin = !badge.enabled ? Vector4.zero :
                    applied ? new Vector4(0, 0, 42, 0) : new Vector4(59, 0, 0, 0);
                for (int i = 0; i < rows; ++i)
                {
                    var row = Node(key + "Row" + i);
                    var highlight = row.GetComponent<Image>() ?? row.AddComponent<Image>();
                    highlight.sprite = Tr<Image>("optionOn").sprite;
                    highlight.type = Image.Type.Sliced;
                    highlight.raycastTarget = false;
                    highlight.color = new Color(.63f, .80f, 1f, applied ? .12f : .019f);
                    highlight.enabled = active && i + 1 == rank;
                    var color = MemoryColor(i + 1);
                    if (!applied) color = new Color(color.r * .55f, color.g * .55f, color.b * .55f, 1);
                    G<Image>(key + "Rank" + i).color = applied ? Color.white : new Color(.43f, .43f, .43f, 1);
                    G<Image>(key + "Stat" + i).color = color;
                    G<GameText>(key + "Value" + i).color = color;
                }
            }
        }

        bool SavingImprintEffect => effectChanging || sending;

        // self（bool）指定自身或开放型刻印。返回 Task，直接切换收到回执或解锁确认框已打开时完成。
        Task ChooseImprintEffect(bool self)
        {
            if (SavingImprintEffect || !HasMemoryQuote || growthState.imprintRank < 1 ||
                rosterWindows.IsOverlayOpen(UnlockPrompt)) return Task.CompletedTask;
            var quote = growthState;
            if (!self || quote.imprintUnlocked)
                return quote.imprintSelf == self ? Task.CompletedTask : SaveEffect(false, self);
            var item = UnlockMaterial();
            if (item == null) { actionToast.Show(ImprintLabels.NoShard, screen); return Task.CompletedTask; }
            rosterWindows.ShowOverlay(UnlockPrompt, opening =>
            {
                if (!unlockQuestion) BuildUnlockQuestion(item);
                var question = unlockQuestion;
                heldShards.text = string.Format(ImprintLabels.Held, Num(item.quantity));
                var confirm = question.Require<GameButton>("confirm");
                confirm.interactable = item.quantity > 0;
                panels.OpenScoped(question.transform.parent.gameObject, opening);
                opening.Add(() => growthTooltip?.Hide());
                HoldTooltipBinding.BindItem(opening, unlockFrame.gameObject, unlockFrame.rectTransform,
                    growthBag.Require<BindingMap>("itemTooltip"), GrowthItemIcon(item), RewardItemText.Kind(item.itemId),
                    item.name, item.description ?? RewardItemText.Description(item.itemId),
                    GameText.Format(locale, "bag.growth.owned", item.quantity), unlockFrame.sprite);
                question.Require<GameButton>("cancel").BindForWindow(opening, () => rosterWindows.CloseOverlay(UnlockPrompt));
                confirm.BindBack(opening, () =>
                {
                    if (quote == growthState && HasMemoryQuote) return SaveEffect(true, true);
                    rosterWindows.CloseOverlay(UnlockPrompt);
                    return Task.CompletedTask;
                });
            });
            return Task.CompletedTask;
        }

        // item（HeroGrowthItem）是服务端指定的潜能开发碎片。返回 void，复用确认弹板和通用绿色价格按钮样式。
        // 副本随名册释放。淡出期间保留价格与说明，不改变转送、选择券和升级确认使用的原始弹板。
        void BuildUnlockQuestion(HeroGrowthItem item)
        {
            var template = Inv<GameObject>("transferPrompt");
            var modal = Object.Instantiate(template, template.transform.parent, false);
            modal.name = "ImprintUnlock";
            modal.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
            var original = Inv<BindingMap>("transferQuestion");
            var panel = (RectTransform)modal.transform.GetChild(original.transform.GetSiblingIndex());
            panel.name = "ImprintUnlockQuestion";
            unlockQuestion = panel.GetComponent<BindingMap>();
            BuildUnlockQuestion(unlockQuestion, inventoryMap, item, GrowthItemIcon(item), locale, out heldShards, out unlockFrame);
        }

        // inventory（BindingMap）为名册。返回 Image，复用装备确认弹板中已有的星形分隔线。
        static Image ImprintOrnament(BindingMap inventory) => inventory.Require<BindingMap>("gearBrowser")
            .Require<GameObject>("managementQuote").transform.Find("SourceTitleOrnament").GetComponent<Image>();

        // question（BindingMap）为独立确认弹板，inventory（BindingMap）提供共用样式，item、icon 为解锁材料及图标，
        // locale 提供文案。返回 void，输出持有数文本及长按目标，事件和请求由调用窗口管理。
        public static void BuildUnlockQuestion(BindingMap question, BindingMap inventory, HeroGrowthItem item, Sprite icon,
            ILocaleService locale, out GameText heldShards, out Image unlockFrame)
        {
            var panel = (RectTransform)question.transform;
            var growth = inventory.Require<BindingMap>("growth");
            var growthBag = inventory.Require<BindingMap>("bagGrowth");
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 815);
            panel.anchoredPosition += Vector2.up * 14;
            question.Require<GameText>("title").text = "";
            question.Require<GameText>("body").text = "";
            var details = MemoryPage.Rect("UnlockInfo", panel, 0, 0, 0, 0);
            details.anchorMin = Vector2.zero;
            details.anchorMax = Vector2.one;
            GameText Text(string name, string value, float x, float y, float width, int size, Color color, Transform host = null)
            {
                var label = MemoryPage.Rect(name, host ? host : details, x, y, width, size * 1.7f).gameObject.AddComponent<GameText>();
                label.font = growth.Require<GameText>("imprintSummary").font;
                label.alignment = TextAlignmentOptions.Center;
                label.text = value;
                label.fontSize = size;
                label.raycastTarget = false;
                label.color = color;
                return label;
            }
            var muted = new Color32(195, 195, 196, 255);
            var hint = new Color32(170, 205, 210, 255);
            Text("UnlockHeader", ImprintLabels.UnlockTitle, 0, 335, 980, 45, Color.white).fontStyle = FontStyles.Bold;
            var ornament = ImprintOrnament(inventory);
            MemoryPage.Picture("UnlockDivider", details, ornament.sprite, 0, 275, 960, 16).color = ornament.color;
            var rule = Text("UnlockRule", ImprintLabels.UnlockText, 0, 164, 1400, 27, muted);
            rule.rectTransform.sizeDelta = new Vector2(1400, 72);
            Text("UnlockHint", ImprintLabels.UnlockConfirm, 0, 119, 1240, 27, muted);
            heldShards = Text("OwnedShards", "", 0, 4, 600, 29, hint);
            unlockFrame = MemoryPage.Picture("UnlockShard", details, growthBag.Require<Image>("quality5").sprite,
                -76, -126, 144, 144);
            unlockFrame.raycastTarget = true;
            MemoryPage.Picture("ShardIcon", unlockFrame.transform, icon, 0, 0, 126, 126).enabled = icon;
            Text("ShardKind", RewardItemText.Kind(item.itemId), 174, -89, 334, 27, hint).alignment = TextAlignmentOptions.Left;
            Text("ShardName", item.name, 174, -129, 334, 34, Color.white).alignment = TextAlignmentOptions.Left;
            Text("UsedShardCount", "1", -76, -182, 70, 34, Color.white);

            var cancel = question.Require<GameButton>("cancel");
            cancel.FeedbackSound = GameUiFeedback.Sound.Cancel;
            ((RectTransform)cancel.transform).anchoredPosition = new Vector2(-221, 81);
            question.Require<GameText>("cancelLabel").text = locale.Resolve("arena.cancel");
            var confirm = question.Require<GameButton>("confirm");
            var bounds = (RectTransform)confirm.transform;
            bounds.sizeDelta = new Vector2(436, 101.76f);
            bounds.anchoredPosition = new Vector2(166, 81);
            var green = inventory.Require<BindingMap>("gearBrowser").Require<GameButton>("manageConfirm");
            confirm.image.sprite = green.image.sprite;
            confirm.image.type = green.image.type;
            confirm.image.pixelsPerUnitMultiplier = green.image.pixelsPerUnitMultiplier;
            confirm.spriteState = green.spriteState;
            confirm.transition = green.transition;
            var price = growth.Require<GameButton>("submit");
            var plate = price.GetComponent<BindingMap>().Require<Image>("costPlate");
            var backing = MemoryPage.Picture("UnlockPriceBacking", bounds, plate.sprite, -90, 4, 219, 56);
            backing.pixelsPerUnitMultiplier = plate.pixelsPerUnitMultiplier;
            backing.color = new Color32(135, 135, 135, 213);
            MemoryPage.Picture("UnlockPrice", bounds, icon, -169, 4, 65, 65).enabled = icon;
            Text("UnlockCost", "1", -74, 4, 110, 32, new Color32(255, 217, 63, 255), bounds);
            var label = question.Require<GameText>("confirmLabel");
            label.text = locale.Resolve("arena.confirm");
            label.margin = new Vector4(216, -4, 0, 4);
        }

        // unlock、self（bool）分别标识首次解锁与目标模式。返回 Task，同一界面收到回执并完成刷新时结束。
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
                if (screen == opening && !opening.Token.IsCancellationRequested)
                {
                    effectChanging = false;
                    if (selected?.instanceId == id && growth && Node("imprintModal").activeInHierarchy)
                    {
                        var scroll = G<ScrollRect>("imprintScroll");
                        float position = scroll.verticalNormalizedPosition;
                        PaintImprint(artwork[selected.templateId]);
                        scroll.verticalNormalizedPosition = position;
                    }
                }
            }
        }
    }
}
