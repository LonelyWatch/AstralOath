using System;
using System.Collections.Generic;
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
        const string MemoryPrompt = "home/imprint-confirm";
        MemoryPage memoryPage;

        // 养成窗口拥有刻印页。退出时清理候选栏、临时头像和正在播放的光效。
        void BindMemoryPage(BindingScope owner) => owner.Add(HideMemoryPage);

        void HideMemoryPage()
        {
            var page = memoryPage;
            memoryPage = null;
            page?.Dispose();
        }

        // 优先关闭弹窗；消耗已提交时阻止在回执和结果之间离开。
        bool CloseMemoryOverlay() => memoryPage?.Back() == true;

        void PaintMemoryPage(HomeHeroArt.Hero art)
        {
            if (memoryPage != null) return;
            Node("training").SetActive(false);
            Node("skillPage").SetActive(false);
            Node("awakeningPage").SetActive(false);
            var stage = G<RectTransform>("artLayer");
            stage.gameObject.SetActive(true);
            var layout = view.Root.GetComponent<HeroOwnLayout>();
            if (layout) layout.SetPortrait(false);
            else HeroOwnLayout.PortraitFrame(stage, false);
            trainingPortrait.FrameToStage((RectTransform)Node("page").transform, 720, new Vector2(.5f, 0), new Vector2(11, 0));
            trainingPortrait.ShowWithFallback(art, images, G<Image>("portrait"));
            trainingPortrait.ShowPromotionStar(null, G<RawImage>("promotionLight"));
            memoryPage = new MemoryPage(this);
            memoryPage.Build(art);
        }

        // 一次打开仅持有一份选择。材料页和英雄页互斥，计价来自服务端本次返回的报价。
        sealed class MemoryPage : IDisposable
        {
            readonly HeroInventoryBinder owner;
            readonly BindingScope lifetime;
            readonly List<HeroInventoryItem> chosen = new();
            readonly List<CanvasGroup> availableCards = new();
            readonly List<Card> cards = new();
            readonly Card[] slots = new Card[6];
            readonly RectTransform[] plates = new RectTransform[6];
            readonly RectTransform root;
            readonly CanvasGroup gate;
            readonly TMP_FontAsset font;
            HeroInventoryItem[] sources;
            HeroGrowthItem[] materials;
            HeroGrowthItem material;
            int quantity;
            bool itemMode, busy;
            GameButton submit, switchMode, removeItem;
            GameText cost, switchLabel, itemCount, hint;
            RectTransform current, projected, comparison, choices, offered, sourcesPanel, itemPanel, result;
            Image itemIcon;
            GameText[] stock;
            GameButton[] itemButtons;
            int Count => itemMode ? quantity : chosen.Count;
            int Remaining => Math.Max(0, owner.MemoryLimit() - owner.growthState.imprintRank);
            long Price => (long)Count * (itemMode ? material?.gold ?? 0 : owner.MemoryHeroGold());

            internal MemoryPage(HeroInventoryBinder owner)
            {
                this.owner = owner;
                lifetime = new BindingScope(owner.screen.Token);
                root = Rect("MemoryPage", owner.Node("page").transform, 0, 0, 0, 0);
                gate = root.gameObject.AddComponent<CanvasGroup>();
                root.anchorMin = Vector2.zero;
                root.anchorMax = Vector2.one;
                root.SetSiblingIndex(owner.Node("training").transform.GetSiblingIndex());
                font = owner.G<GameText>("name").font;
            }

            public void Dispose()
            {
                lifetime.Dispose();
                foreach (var card in cards) if (card.Root) card.ClearArt();
                if (root) { root.gameObject.SetActive(false); Object.Destroy(root.gameObject); }
            }

            internal bool Back()
            {
                if (busy) return true;
                if (result) { Dismiss(); return true; }
                if (!owner.rosterWindows.IsOverlayOpen(MemoryPrompt)) return false;
                owner.rosterWindows.CloseOverlay(MemoryPrompt);
                return true;
            }

            internal void Build(HomeHeroArt.Hero art)
            {
                // 左列的数值复用养成页的装备、神器和觉醒计算，不单独推演属性。
                var info = Rect("MemoryDetails", root, 248, -42, 444, 866, new Vector2(0, .5f));
                var state = owner.growthState;
                Picture("Element", info, art.element, -194, 418, 34, 36);
                Label("ElementName", info, owner.DetailLabel("element", art.elementId), -126, 418, 98, 39, 25);
                Picture("Role", info, art.role, -52, 418, 37, 37);
                Label("RoleName", info, owner.DetailLabel("role", art.heroClass), 34, 418, 120, 39, 25);
                Picture("Zodiac", info, art.zodiacIcon, 98, 418, 34, 36);
                Label("ZodiacName", info, owner.DetailLabel("zodiac", art.zodiac), 175, 418, 112, 39, 25);
                Label("HeroName", info, art.name, -105, 366, 212, 56, 45).fontStyle = FontStyles.Bold;
                var grade = Object.Instantiate(owner.G<RectTransform>("currentGrade"), info, false);
                Position(grade, 96, 364, 184, 45);
                grade.gameObject.SetActive(true);
                HeroGradeStars.Show(grade, state.stars, state.awakenings, owner.star, owner.awakenedStar);
                var levelText = owner.Level(owner.selected) + (state.levelCap > 0 ? "/" + state.levelCap : "");
                var level = Label("CurrentLevel", info, levelText, -35, 292, 353, 54, 43);
                level.color = new Color32(255, 148, 32, 255);
                level.fontStyle = FontStyles.Bold;
                current = Mark(info, "MemoryBefore", -110, 159);
                projected = Mark(info, "MemoryAfter", 102, 159);
                comparison = Picture("MemoryArrow", info, owner.G<Image>("gradeArrow").sprite, -5, 167, 33, 55).rectTransform;
                comparison.GetComponent<Image>().color = level.color;
                var inspect = Button("MemoryInspect", info, owner.G<GameButton>("clear"), -6, 15, 410, 63,
                    ImprintLabels.Inspect, () =>
                    {
                        if (!busy) _ = owner.OpenGrowth("imprint");
                    });
                inspect.FeedbackSound = GameUiFeedback.Sound.Normal;
                owner.PaintStatComparison(art, state.level, state.stars, state.level, state.stars);
                for (int i = 0; i <= 9; i++)
                {
                    float y = i == 0 ? -71 : -90 - i * 34;
                    var label = Label("StatName" + i, info, owner.G<GameText>(i == 0 ? "powerLabel" : "statName" + i).text,
                        -105, y, 212, 41, i == 0 ? 34 : 25);
                    var value = Label("StatValue" + i, info, owner.G<GameText>(i == 0 ? "powerValues" : "statBefore" + i).text,
                        106, y, 186, 41, i == 0 ? 35 : 26);
                    value.alignment = TextAlignmentOptions.Right;
                    if (i > 0) label.color = value.color = new Color32(202, 206, 220, 255);
                }

                var empty = owner.Tr<RectTransform>("slot0").GetComponentInChildren<Image>(true).sprite;
                choices = Rect("MemoryGrid", root, 0, -136, 750, 333);
                for (int i = 0; i < slots.Length; ++i)
                {
                    int index = i;
                    var plate = Picture("MemoryChosen" + i, choices, empty,
                        i % 2 == 0 ? -181 : 181, 110 - i / 2 * 110, 357, 109);
                    plates[i] = plate.rectTransform;
                    slots[i] = NewCard(plates[i], () =>
                    {
                        if (!busy && index < chosen.Count) { chosen.RemoveAt(index); PlaySlot(false); Refresh(); }
                    });
                }
                hint = Label("MemoryHint", root, "", 0, -361, 746, 52, 24);
                hint.alignment = TextAlignmentOptions.Center;
                hint.color = new Color32(190, 221, 248, 255);
                switchMode = Button("MemoryMode", root, owner.G<GameButton>("clear"), -228, -455, 345, 94,
                    "", SwitchMode);
                switchLabel = switchMode.GetComponentInChildren<GameText>(true);
                submit = Button("MemorySubmit", root, owner.G<GameButton>("submit"), 176, -455, 437, 94,
                    ImprintLabels.Action, Confirm);
                var price = submit.GetComponent<BindingMap>();
                price.Require<GameText>("label").text = ImprintLabels.Action;
                cost = price.Require<GameText>("cost");
                cost.name = "MemoryCost";
                BuildOffering();
                BuildLists();
                Refresh();
            }

            void BuildOffering()
            {
                // 培养页共用的刻印装饰、圆环与底座，点击已放入的道具撤下一份。
                offered = Rect("MemoryOffering", root, 0, -139, 680, 386);
                var socket = Object.Instantiate(owner.G<Image>("promotionIcon").transform.parent.gameObject,
                    offered, false);
                Position((RectTransform)socket.transform, 0, 39, 626, 262);
                socket.transform.localScale = Vector3.one * 1.26f;
                socket.SetActive(true);
                var map = socket.GetComponent<BindingMap>();
                itemIcon = map.Require<Image>("item");
                map.Require<RawImage>("light").enabled = false;
                var hit = Picture("MemoryWithdraw", offered, null, 0, 28, 244, 238);
                hit.color = Color.clear;
                removeItem = Clickable(hit, () =>
                {
                    if (busy || quantity <= 0) return;
                    if (--quantity == 0) material = null;
                    Refresh();
                });
                removeItem.FeedbackSound = GameUiFeedback.Sound.Cancel;
                itemCount = Label("MemoryQuantity", offered, "", 0, -168, 476, 49, 27);
                itemCount.alignment = TextAlignmentOptions.Center;
                itemCount.color = new Color32(161, 222, 83, 255);
            }

            void BuildLists()
            {
                sources = owner.MemorySources();
                materials = owner.MemoryMaterials();
                var right = Rect("MemoryList", root, -220, -70, 424, 890, new Vector2(1, .5f));
                sourcesPanel = Rect("MemoryCopies", right, 0, 0, 424, 890);
                var area = Picture("MemoryViewport", sourcesPanel, null, 0, 0, 424, 890);
                area.color = Color.clear;
                area.raycastTarget = true;
                area.gameObject.AddComponent<RectMask2D>();
                var content = Rect("MemoryRows", area.transform, 0, 0, 424, Math.Max(890, sources.Length * 129));
                content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, 1);
                content.anchoredPosition = Vector2.zero;
                var scroll = area.gameObject.AddComponent<ScrollRect>();
                scroll.content = content;
                scroll.viewport = area.rectTransform;
                scroll.horizontal = false;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.scrollSensitivity = 60;
                for (int i = 0; i < sources.Length; ++i)
                {
                    var source = sources[i];
                    var row = Rect("MemorySource" + i, content, 0, -65 - i * 129, 410, 122, new Vector2(.5f, 1));
                    availableCards.Add(row.gameObject.AddComponent<CanvasGroup>());
                    var card = NewCard(row, () =>
                    {
                        if (busy || itemMode || chosen.Contains(source) || Count >= Remaining || Count >= slots.Length) return;
                        chosen.Add(source);
                        PlaySlot(true);
                        Refresh();
                    });
                    Show(card, source);
                }
                itemPanel = Rect("MemoryItems", right, 0, 0, 424, 890);
                Label("MemoryStock", itemPanel, ImprintLabels.Stock, -5, 402, 396, 57, 29).color = new Color32(226, 192, 120, 255);
                stock = new GameText[materials.Length];
                itemButtons = new GameButton[materials.Length];
                for (int i = 0; i < materials.Length; ++i)
                {
                    var item = materials[i];
                    var frame = Picture("MemoryMaterial" + i, itemPanel, owner.G<GameButton>("row0").image.sprite,
                        0, 285 - i * 161, 405, 152);
                    frame.gameObject.AddComponent<CanvasGroup>();
                    itemButtons[i] = Clickable(frame, () =>
                    {
                        if (busy || !itemMode || quantity >= item.quantity || quantity >= Remaining ||
                            (material != null && material != item)) return;
                        material = item;
                        ++quantity;
                        Refresh();
                    });
                    itemButtons[i].FeedbackSound = GameUiFeedback.Sound.Confirm;
                    Picture("ItemIcon", frame.transform, owner.GrowthItemIcon(item), -118, 0, 119, 119);
                    Label("ItemName", frame.transform, item.name, 64, 20, 230, 48, 28).color =
                        new Color32(226, 192, 120, 255);
                    stock[i] = Label("ItemStock", frame.transform, "", 64, -24, 230, 48, 27);
                }
                itemMode = sources.Length == 0 && materials.Length > 0;
            }

            void PlaySlot(bool add)
            {
                var gear = owner.Inv<BindingMap>("gearEnhancement");
                owner.growthSounds.Play(owner.G<AudioSource>("growthAudio"),
                    gear.Require<AudioSource>(add ? "slotInSound" : "slotOutSound").clip);
            }

            Card NewCard(RectTransform host, Action onClick)
            {
                var row = Object.Instantiate(owner.view.RosterRow, host, false);
                var card = new Card(row, true) { Images = owner.images };
                cards.Add(card);
                card.Root.anchorMin = card.Root.anchorMax = Vector2.one * .5f;
                card.Root.pivot = new Vector2((TransferGutter.x + TransferPlate.x * .5f) / FocusedRosterScroll.CardSize.x,
                    (TransferGutter.y + TransferPlate.y * .5f) / FocusedRosterScroll.CardSize.y);
                card.Root.sizeDelta = FocusedRosterScroll.CardSize;
                card.Root.anchoredPosition = Vector2.zero;
                card.Root.localScale = Vector3.one * Mathf.Min(host.rect.width / TransferPlate.x, host.rect.height / TransferPlate.y);
                row.GetComponent<Image>().raycastPadding = TransferGutter;
                card.Button.FeedbackSound = GameUiFeedback.Sound.Silent;
                card.Button.BindForWindow(lifetime, onClick);
                return card;
            }

            void Show(Card card, HeroInventoryItem hero)
            {
                owner.artwork.TryGetValue(hero.templateId, out var art);
                card.Display(hero, owner.Name(hero), owner.Level(hero), art, owner.star, owner.awakenedStar, false, hero.level);
            }

            void SwitchMode()
            {
                if (busy) return;
                itemMode = !itemMode;
                chosen.Clear();
                quantity = 0;
                material = null;
                Refresh();
            }

            internal void Refresh()
            {
                int from = owner.growthState.imprintRank;
                PaintMark(current, from);
                comparison.gameObject.SetActive(Count > 0);
                projected.gameObject.SetActive(Count > 0);
                if (Count > 0) PaintMark(projected, from + Count);
                choices.gameObject.SetActive(!itemMode);
                offered.gameObject.SetActive(itemMode);
                itemPanel.gameObject.SetActive(itemMode);
                sourcesPanel.gameObject.SetActive(!itemMode);
                switchLabel.text = itemMode ? ImprintLabels.UseHeroes : ImprintLabels.UseMaterials;
                for (int i = 0; i < availableCards.Count; i++)
                {
                    var group = availableCards[i];
                    group.interactable = chosen.Count < slots.Length && chosen.Count < Remaining && !chosen.Contains(sources[i]);
                    group.alpha = group.interactable ? 1 : .36f;
                }
                for (int i = 0; i < slots.Length; ++i)
                {
                    var card = slots[i];
                    if (i < chosen.Count) Show(card, chosen[i]);
                    else if (card.Root.gameObject.activeSelf)
                    {
                        card.ClearArt();
                        card.Root.gameObject.SetActive(false);
                    }
                }
                for (int i = 0; i < materials.Length; ++i)
                {
                    var item = materials[i];
                    int used = item == material ? quantity : 0;
                    stock[i].text = Num(item.quantity) + (used > 0 ? "(-" + Num(used) + ")" : "");
                    bool eligible = (material == null || material == item) && quantity < item.quantity && quantity < Remaining;
                    stock[i].color = eligible ? new Color32(164, 214, 79, 255) : Color.gray;
                    itemButtons[i].GetComponent<CanvasGroup>().interactable = eligible;
                }
                SetSprite(itemIcon, material == null ? null : owner.GrowthItemIcon(material));
                itemCount.text = material == null ? "" : material.name + " × " + quantity;
                removeItem.gameObject.SetActive(quantity > 0);
                cost.text = Num(Price);
                submit.interactable = Count > 0 && Count <= Remaining && Price <= owner.growthState.gold;
                hint.text = Remaining == 0 ? ImprintLabels.Full :
                    Price > owner.growthState.gold ? ImprintLabels.NoGold :
                    Count > 0 ? "" : itemMode ? ImprintLabels.ItemHint : ImprintLabels.HeroHint;
            }

            RectTransform Mark(Transform parent, string key, float x, float y)
            {
                var cell = Rect(key, parent, x, y, 207, 188);
                Picture("Mark", cell, null, -8, 20, 120, 110).preserveAspect = true;
                Picture("Grade", cell, null, 50, -9, 61, 37).preserveAspect = true;
                Label(key + "Value", cell, "", 0, -67, 204, 43, 26).alignment = TextAlignmentOptions.Center;
                return cell;
            }

            void PaintMark(RectTransform cell, int rank)
            {
                var mark = cell.GetChild(0).GetComponent<Image>();
                var grade = cell.GetChild(1).GetComponent<Image>();
                var value = cell.GetChild(2).GetComponent<GameText>();
                string letter = owner.MemoryGrade(rank);
                SetSprite(mark, owner.MemoryMark(rank));
                SetSprite(grade, rank > 0 && !string.IsNullOrEmpty(letter)
                    ? owner.G<Image>("rankArt" + letter).sprite : owner.G<Image>("releaseLock").sprite);
                mark.color = value.color = owner.MemoryColor(rank);
                value.text = owner.MemoryBonus(rank);
            }

            void Confirm()
            {
                if (busy || Count == 0 || Count > Remaining || Price > owner.growthState.gold ||
                    owner.rosterWindows.IsOverlayOpen(MemoryPrompt)) return;
                var question = owner.Inv<BindingMap>("transferQuestion");
                owner.rosterWindows.ShowOverlay(MemoryPrompt, scope =>
                {
                    var prompt = owner.Inv<GameObject>("transferPrompt");
                    owner.panels.OpenScoped(prompt, scope);
                    question.Require<GameText>("title").text = "";
                    var body = question.Require<GameText>("body");
                    body.richText = false;
                    body.text = string.Format(ImprintLabels.Confirm, itemMode ? material.name : ImprintLabels.Hero,
                        Count, Num(Price), owner.MemoryGrade(owner.growthState.imprintRank + Count));
                    question.Require<GameText>("cancelLabel").text = owner.locale.Resolve("arena.cancel");
                    question.Require<GameText>("confirmLabel").text = owner.locale.Resolve("arena.confirm");
                    question.Require<GameButton>("cancel").FeedbackSound = GameUiFeedback.Sound.Cancel;
                    question.Require<GameButton>("cancel").BindForWindow(scope, () => owner.rosterWindows.CloseOverlay(MemoryPrompt));
                    question.Require<GameButton>("confirm").BindBack(scope, Submit);
                });
            }

            async Task Submit()
            {
                if (busy || lifetime.Token.IsCancellationRequested) return;
                busy = true;
                owner.rosterWindows.CloseOverlay(MemoryPrompt);
                int before = owner.growthState.imprintRank;
                gate.interactable = false;
                try
                {
                    bool success = await owner.SubmitMemoryAsync(chosen.Select(x => x.instanceId).ToArray(), material, quantity);
                    lifetime.Token.ThrowIfCancellationRequested();
                    if (!success) return;
                    // 回执确定消耗后才播放特效。表现层不扣除材料，不修改英雄档位。
                    await Animate();
                    lifetime.Token.ThrowIfCancellationRequested();
                    owner.PlayGrowthSound("levelSuccessSound");
                    Result(before, owner.growthState.imprintRank);
                }
                catch (OperationCanceledException) when (lifetime.Token.IsCancellationRequested) { }
                finally
                {
                    busy = false;
                    if (gate) gate.interactable = true;
                }
            }

            // 回执后先点亮材料，金色光球飞向人物，再扫过法阵并短暂照白角色轮廓。
            // 角色闪白与法阵扫光独立驱动，离开页面或取消任务时均还原。
            async Task Animate()
            {
                owner.PlayGrowthSound("skillSuccessSound");
                var circle = owner.growthCircle;
                if (!circle?.page) return;
                var ink = owner.G<MerurinClaimEffect>("skillLight").material;
                var targets = itemMode ? new[] { itemIcon.rectTransform } : plates.Take(Count).ToArray();
                var trail = Rect("MemoryLight", root, 0, 0, 0, 0);
                var points = targets.Select(t => (Vector2)root.InverseTransformPoint(t.TransformPoint(t.rect.center))).ToArray();
                RawImage Glow(Transform parent, string name, float size, bool ring = false)
                {
                    var layer = Rect(name, parent, 0, 0, size, size).gameObject.AddComponent<RawImage>();
                    layer.texture = circle.page;
                    layer.uvRect = ring ? RingUv : GlowUv;
                    layer.material = ink;
                    layer.raycastTarget = false;
                    return layer;
                }
                var orbs = targets.Select(t => Rect("MemoryOrb", trail, 0, 0, 80, 80)).ToArray();
                var halo = orbs.Select(o => Glow(o, "Aura", 287)).ToArray();
                var ring = orbs.Select(o => Glow(o, "Ring", 150, true)).ToArray();
                var core = orbs.Select(o => Glow(o, "Core", 113)).ToArray();
                var flash = new PenguinLight(Rect("MemoryFlash", trail, 0, 65, 345, 345), circle.page, ink) { Strength = 1f };
                var portrait = owner.trainingPortrait;
                var token = lifetime.Token;
                try
                {
                    double start = Time.realtimeSinceStartupAsDouble;
                    bool rising = false, illuminated = false;
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        float t = (float)(Time.realtimeSinceStartupAsDouble - start);
                        for (int i = 0; i < orbs.Length; i++)
                        {
                            float age = t - i * .035f;
                            float flight = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.39f, .95f, age));
                            var position = Vector2.Lerp(points[i], new Vector2(0, 75), flight);
                            position.y += Mathf.Sin(flight * Mathf.PI) * 95;
                            orbs[i].anchoredPosition = position;
                            float alpha = Mathf.InverseLerp(0, .15f, age) * (1 - Mathf.InverseLerp(.90f, 1.15f, age));
                            float size = Mathf.Lerp(1.4f, .55f, Mathf.InverseLerp(.22f, .5f, age));
                            orbs[i].localScale = Vector3.one * size;
                            halo[i].color = new Color(1, .68f, .08f, alpha);
                            ring[i].color = new Color(1, .83f, .43f, alpha);
                            core[i].color = new Color(1, .98f, .83f, alpha);
                            if (age >= .28f)
                            {
                                if (itemMode) itemIcon.enabled = false;
                                else slots[i].Root.gameObject.SetActive(false);
                            }
                        }
                        if (t >= .31f && !rising)
                        {
                            rising = true;
                            owner.PlayMemoryRise();
                        }
                        if (t >= .93f && !illuminated)
                        {
                            illuminated = true;
                            owner.trainingPortrait.ReplayPromotionStar();
                        }
                        float glow = Mathf.Sin(Mathf.InverseLerp(.88f, 1.8f, t) * Mathf.PI);
                        flash.Show(glow, glow * .86f);
                        float peak = Mathf.InverseLerp(1.13f, 1.38f, t) * (1 - Mathf.InverseLerp(1.86f, 2.33f, t));
                        portrait.SetImprintFlash(peak);
                        if (t >= 2.4f) break;
                        await Task.Yield();
                    }
                }
                finally
                {
                    portrait.SetImprintFlash(0);
                    if (trail) Object.Destroy(trail.gameObject);
                }
            }

            void Result(int before, int after)
            {
                // 成功回执已到达，底层名额、材料和报价不再显示本次消耗。
                chosen.Clear();
                material = null;
                quantity = 0;
                var balances=owner.MemoryMaterials();
                foreach (var item in materials)
                    item.quantity=balances.FirstOrDefault(x=>x.itemId==item.itemId)?.quantity ?? 0;
                Refresh();
                hint.text = "";
                foreach (var group in availableCards) group.interactable=false;
                result = Rect("MemoryResult", root, 0, 0, 0, 0);
                result.anchorMin = Vector2.zero;
                result.anchorMax = Vector2.one;
                var dim = Picture("MemoryDismiss", result, null, 0, 0, 0, 0);
                dim.rectTransform.anchorMin = Vector2.zero;
                dim.rectTransform.anchorMax = Vector2.one;
                dim.color = new Color(0, 0, 0, .62f);
                Clickable(dim, Dismiss).KeepBrightnessOnPress = true;
                var source = owner.Node("result").transform.Find("ResultStrip");
                var strip = Object.Instantiate((RectTransform)source, result, false);
                strip.anchorMin = new Vector2(0, .5f);
                strip.anchorMax = new Vector2(1, .5f);
                strip.sizeDelta = new Vector2(0, 736);
                strip.anchoredPosition = Vector2.zero;
                foreach (var graphic in strip.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
                var title = Label("MemoryTitle", result, ImprintLabels.Action, 0, 246, 870, 69, 49);
                title.fontStyle = FontStyles.Bold;
                title.alignment = TextAlignmentOptions.Center;
                Picture("ResultRule",result,owner.G<Image>("skillHeadDivider").sprite,0,211,945,13).color =
                    new Color32(203,199,193,135);
                Label("MemorySuccess", result, ImprintLabels.Done, 0, 156, 1260, 66, 30).alignment = TextAlignmentOptions.Center;
                var from = Mark(result, "ResultFrom", -354, -60);
                var to = Mark(result, "ResultTo", 160, -60);
                PaintMark(from, before);
                PaintMark(to, after);
                if (before==0) from.GetChild(2).GetComponent<GameText>().text=ImprintLabels.Unmarked;
                else AlignValue(from);
                AlignValue(to);
                void AlignValue(RectTransform entry)
                {
                    var label=entry.GetChild(2).GetComponent<GameText>();
                    Position(label.rectTransform,190,1,222,52);
                    label.alignment=TextAlignmentOptions.Left;
                    label.fontSize=label.fontSizeMax=30;
                }
                Picture("ResultArrow", result, comparison.GetComponent<Image>().sprite, 0, -49, 36, 48).color =
                    new Color32(255, 158, 50, 255);
                var dismiss = Label("MemoryClose", result, owner.L("close"), 0, -267, 470, 48, 30);
                dismiss.alignment = TextAlignmentOptions.Center;
                dismiss.color = new Color32(172, 192, 215, 255);
            }

            void Dismiss()
            {
                if (!result || busy) return;
                owner.HideMemoryPage();
                owner.PaintMemoryPage(owner.artwork[owner.selected.templateId]);
            }

            GameButton Button(string name, Transform parent, GameButton original, float x, float y,
                float width, float height, string title, Action click)
            {
                var button = Object.Instantiate(original, parent, false);
                button.name = name;
                Position((RectTransform)button.transform, x, y, width, height);
                button.gameObject.SetActive(true);
                button.interactable = true;
                button.GetComponentInChildren<GameText>(true).text = title;
                button.BindForWindow(lifetime, click);
                return button;
            }

            GameButton Clickable(Image target, Action click)
            {
                target.raycastTarget = true;
                var button = target.gameObject.AddComponent<GameButton>();
                button.targetGraphic = target;
                button.DimOnPress = true;
                button.BindForWindow(lifetime, click);
                return button;
            }

            GameText Label(string name, Transform parent, string text, float x, float y,
                float width, float height, float size)
            {
                var label = Rect(name, parent, x, y, width, height).gameObject.AddComponent<GameText>();
                label.font = font;
                label.text = text;
                label.raycastTarget = false;
                label.alignment = TextAlignmentOptions.Left;
                label.enableWordWrapping = false;
                label.richText = false;
                label.fontSize = label.fontSizeMax = size;
                label.fontSizeMin = size * .62f;
                label.enableAutoSizing = true;
                return label;
            }

            internal static Image Picture(string name, Transform parent, Sprite sprite, float x, float y, float width, float height)
            {
                var image = Rect(name, parent, x, y, width, height).gameObject.AddComponent<Image>();
                image.sprite = sprite;
                if (sprite && sprite.border.sqrMagnitude > 0) image.type = Image.Type.Sliced;
                image.raycastTarget = false;
                return image;
            }

            internal static RectTransform Rect(string name, Transform parent, float x, float y, float width, float height,
                Vector2? anchor = null)
            {
                var rect = (RectTransform)new GameObject(NodeLabel.Format(name), typeof(RectTransform)).transform;
                rect.SetParent(parent, false);
                rect.gameObject.layer = parent.gameObject.layer;
                Position(rect, x, y, width, height, anchor);
                return rect;
            }

            static void Position(RectTransform rect, float x, float y, float width, float height, Vector2? anchor = null)
            {
                rect.anchorMin = rect.anchorMax = anchor ?? Vector2.one * .5f;
                rect.pivot = Vector2.one * .5f;
                rect.localScale = Vector3.one;
                rect.sizeDelta = new Vector2(width, height);
                rect.anchoredPosition = new Vector2(x, y);
            }
        }
    }
}
