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
            GameText cost, heroLabel, switchLabel, itemCount, hint, capacity;
            RawImage socketLight;
            readonly GameText[] values = new GameText[10];
            readonly GameText[] bloomCounts = new GameText[3];
            readonly string[] bloomNames = new string[3];
            RectTransform knob, rewards;
            string refund;
            static readonly Color32 ActiveGold = new Color32(255, 204, 111, 255);
            static readonly Color32 Muted = new Color32(175, 174, 183, 255);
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
                if (socketLight && itemMode) owner.trainingPortrait.ShowPromotionStar(null, socketLight);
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

            // 透明度渐变由小尺寸纹理共享，页面回收时一并释放。x 为从透明边缘起的归一化距离。
            Texture2D ramp;
            RawImage Shade(string name, Transform parent, Vector2 size, Vector2 position, Color color, bool horizontal)
            {
                if (!ramp)
                {
                    ramp = new Texture2D(64, 1, TextureFormat.RGBA32, false)
                        { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                    for (int i = 0; i < ramp.width; ++i)
                    {
                        float x = (float)i / (ramp.width - 1);
                        ramp.SetPixel(i, 0, new Color(1, 1, 1, Mathf.SmoothStep(0, 1, x)));
                    }
                    ramp.Apply(false, true);
                    lifetime.Add(() => Object.Destroy(ramp));
                }
                var rect = Rect(name, parent, position.x, position.y, size.x, size.y);
                var shade = rect.gameObject.AddComponent<RawImage>();
                shade.texture = ramp;
                shade.raycastTarget = false;
                shade.color = color;
                if (!horizontal) rect.localRotation = Quaternion.Euler(0, 0, -90);
                return shade;
            }

            // art 为 HomeHeroArt.Hero 英雄资源。创建刻印页，返回 void。
            internal void Build(HomeHeroArt.Hero art)
            {
                Shade("FootShade", root, new Vector2(742, 1300), new Vector2(0, -244), new Color(0, 0, 0, .83f), false);
                var info = Rect("MemoryDetails", root, 257, 0, 438, 962, new Vector2(0, .5f));
                var state = owner.growthState;
                Picture("Element", info, art.element, -191, 387, 34, 36);
                Label("ElementName", info, owner.DetailLabel("element", art.elementId), -141, 387, 63, 39, 26);
                Picture("Role", info, art.role, -86, 387, 37, 37);
                Label("RoleName", info, owner.DetailLabel("role", art.heroClass), -4, 387, 116, 39, 26);
                var name = Label("HeroName", info, art.name, -98, 327, 218, 65, 51);
                name.fontStyle = FontStyles.Bold;
                var grade = Object.Instantiate(owner.G<RectTransform>("currentGrade"), info, false);
                Position(grade, -104 + Mathf.Min(218, name.preferredWidth), 326, 190, 48);
                grade.gameObject.SetActive(true);
                HeroGradeStars.Show(grade, state.stars, state.awakenings, owner.star, owner.awakenedStar);
                Divider(info, 277, 430);
                var levelText = owner.Level(owner.selected) + (state.levelCap > 0 ? "/" + state.levelCap : "");
                var level = Label("CurrentLevel", info, levelText, -35, 228, 349, 54, 45);
                level.color = new Color32(255, 148, 32, 255);
                level.fontStyle = FontStyles.Bold;
                current = Mark(info, "MemoryBefore", -112, 113);
                projected = Mark(info, "MemoryAfter", 104, 113);
                comparison = Picture("MemoryArrow", info, owner.G<Image>("gradeArrow").sprite, -1, 131, 27, 43).rectTransform;
                comparison.GetComponent<Image>().color = level.color;
                var inspectSource = owner.Inv<GameButton>("growthInspectImprint");
                var inspect = Picture("MemoryInspect", info, inspectSource.image.sprite, 0, -55, 418, 66);
                Clickable(inspect, () => { if (!busy) _ = owner.OpenGrowth("imprint"); });
                var lens = inspectSource.GetComponentsInChildren<Image>(true).First(x => x != inspectSource.image);
                Picture("Magnifier", inspect.transform, lens.sprite, -172, 0, 38, 38).color = lens.color;
                var caption = Label("InspectText", inspect.transform, ImprintLabels.Inspect, 28, 0, 328, 47, 25);
                caption.alignment = TextAlignmentOptions.Center;
                Divider(info, -114, 438);
                var power = owner.G<GameText>("powerLabel").transform.parent.Find(NodeLabel.Path("Combat power"));
                if (power) Picture("PowerIcon", info, power.GetComponent<Image>().sprite, -189, -157, 38, 38);
                for (int i = 0; i <= 9; i++)
                {
                    float y = i == 0 ? -157 : -173 - i * 35;
                    var label = Label("StatName" + i, info, owner.GrowthStatTitle(i),
                        i == 0 ? -58 : -101, y, 211, 40, i == 0 ? 33 : 25);
                    var value = values[i] = Label("StatValue" + i, info, "", 112, y, 185, 41, i == 0 ? 38 : 26);
                    value.alignment = TextAlignmentOptions.Right;
                    if (i > 0) label.color = value.color = new Color32(202, 206, 220, 255);
                    else value.fontStyle = label.fontStyle = FontStyles.Bold;
                }

                var empty = owner.Tr<RectTransform>("slot0").GetComponentInChildren<Image>(true).sprite;
                choices = Rect("MemoryGrid", root, 10, -190, 750, 356);
                for (int i = 0; i < slots.Length; ++i)
                {
                    int index = i;
                    var plate = Picture("MemoryChosen" + i, choices, empty,
                        i % 2 == 0 ? -181 : 181, 120 - i / 2 * 120, 362, 107);
                    plates[i] = plate.rectTransform;
                    slots[i] = NewCard(plates[i], () =>
                    {
                        if (!busy && index < chosen.Count) { chosen.RemoveAt(index); PlaySlot(false); Refresh(); }
                    });
                }
                hint = Label("MemoryHint", root, "", 0, -367, 746, 48, 24);
                hint.alignment = TextAlignmentOptions.Center;
                hint.color = new Color32(190, 221, 248, 255);
                var track = Picture("MemoryMode", root, PanelSprite(341, 95, false), -211, -454, 341, 95);
                switchMode = Clickable(track, SwitchMode);
                heroLabel = Label("Heroes", track.transform, ImprintLabels.Hero, -114, 0, 80, 60, 25);
                switchLabel = Label("Materials", track.transform, ImprintLabels.Materials, 93, 0, 134, 79, 25);
                switchLabel.alignment = heroLabel.alignment = TextAlignmentOptions.Center;
                Picture("SwitchRail", track.transform, inspectSource.image.sprite, -26, 0, 89, 23).color = Color.black;
                var thumb = Picture("Thumb", track.transform, inspectSource.image.sprite, -56, 0, 41, 41);
                thumb.color = new Color32(255, 196, 103, 255);
                knob = thumb.rectTransform;
                var dot = Label("GoldDot", knob, "●", 0, 1, 50, 50, 44);
                dot.alignment = TextAlignmentOptions.Center;
                dot.enableVertexGradient = true;
                dot.colorGradient = new VertexGradient(new Color32(255,233,168,255), new Color32(244,208,134,255),
                    new Color32(175,110,51,255), new Color32(225,169,91,255));
                submit = Button("MemorySubmit", root, owner.G<GameButton>("submit"), 188, -454, 426, 96,
                    ImprintLabels.Action, Confirm);
                submit.BlockedFeedback = true;
                var price = submit.GetComponent<BindingMap>();
                price.Require<GameText>("label").text = ImprintLabels.Action;
                cost = price.Require<GameText>("cost");
                cost.name = "MemoryCost";
                BuildRewards();
                BuildOffering();
                BuildLists();
                Refresh();
            }

            // 以现有养成页的金色分割线分区。parent 为父节点，y 为局部高度，width 为宽度。无返回值。
            void Divider(Transform parent, float y, float width)
            {
                var rule = Picture("Divider", parent, owner.G<Image>("skillHeadDivider").sprite, 0, y, width, 10);
                rule.color = new Color32(203, 153, 87, 180);
            }

            // 构建三种精灵之花的返还栏。无参数，无返回值。物品图标与英雄传送共用。
            void BuildRewards()
            {
                rewards = Rect("BloomRewards", root, -220, -448, 400, 122, new Vector2(1, .5f));
                Divider(rewards, 47, 394);
                Label("RewardTitle", rewards, ImprintLabels.Rewards, -134, -16, 122, 48, 25).color = ActiveGold;
                for (int i = 0; i < bloomCounts.Length; ++i)
                {
                    string id = "ma_elemental_" + (i + 1);
                    var detail = owner.growthState.items?.FirstOrDefault(item => item.itemId == id);
                    var reward = owner.TransferItem(id, 0);
                    bloomNames[i] = string.IsNullOrWhiteSpace(detail?.name) ? reward.Name : detail.name;
                    float x = -5 + i * 85;
                    Picture("BloomIcon" + i, rewards, reward.Icon, x, -4, 67, 67).preserveAspect = true;
                    var quantityText = Label("BloomCount" + i, rewards, "0", x, -47, 80, 35, 25);
                    quantityText.alignment = TextAlignmentOptions.Center;
                    bloomCounts[i] = quantityText;
                }
            }

            // 无参数，返回字符串。按选中实例的服务端返还字段汇总，不按目标英雄的星级猜测。
            string RefreshRewards()
            {
                rewards.gameObject.SetActive(!itemMode);
                var lines = new List<string>();
                for (int i = 0; i < bloomCounts.Length; ++i)
                {
                    string id = "ma_elemental_" + (i + 1);
                    int count = chosen.Where(hero => hero.transferFlower == id).Sum(hero => hero.transferFlowers);
                    bloomCounts[i].text = Num(count);
                    if (count > 0) lines.Add(string.Format(ImprintLabels.RewardCount, bloomNames[i], Num(count)));
                }
                return lines.Count == 0 ? "" : string.Format(ImprintLabels.Refund, string.Join("　", lines));
            }

            void BuildOffering()
            {
                // 培养页共用的刻印装饰、圆环与底座，点击已放入的道具撤下一份。
                offered = Rect("MemoryOffering", root, 0, -139, 680, 386);
                var socket = Object.Instantiate(owner.G<Image>("promotionIcon").transform.parent.gameObject,
                    offered, false);
                Position((RectTransform)socket.transform, -13.5f, 6, 780, 412.5f);
                socket.SetActive(true);
                var map = socket.GetComponent<BindingMap>();
                itemIcon = map.Require<Image>("item");
                var decoration = owner.promotionStar?.imprintDecoration;
                if (decoration)
                {
                    // 只替换刻印页副本的升星外框，金环与两侧装饰沿用刻印原图比例。
                    foreach (string name in new[] { "Left ornament", "Right ornament", "Star frame" })
                    {
                        var part = socket.transform.Find(NodeLabel.Path(name));
                        if (part) part.gameObject.SetActive(false);
                    }
                    var border = Picture("ImprintOrnament", offered, decoration, 0, 10,
                        decoration.rect.width * 1.5f, decoration.rect.height * 1.5f);
                    border.transform.SetAsFirstSibling();
                    if (owner.growthCircle?.page)
                    {
                        var rim = Glow(itemIcon.transform.parent, "SlateRim", 191, true);
                        rim.color = new Color(1, .68f, .24f, .83f);
                        rim.rectTransform.anchoredPosition = new Vector2(13.5f, 4.5f);
                    }
                }
                socketLight = map.Require<RawImage>("light");
                socketLight.enabled = false;
                var hit = Picture("MemoryWithdraw", offered, null, 0, 10, 244, 238);
                hit.color = Color.clear;
                removeItem = Clickable(hit, () =>
                {
                    if (busy || quantity <= 0) return;
                    if (--quantity == 0) material = null;
                    Refresh();
                });
                removeItem.FeedbackSound = GameUiFeedback.Sound.Normal;
                itemCount = Label("MemoryQuantity", offered, "", 0, -168, 476, 49, 27);
                itemCount.alignment = TextAlignmentOptions.Center;
            }

            void BuildLists()
            {
                sources = owner.MemorySources();
                materials = owner.MemoryMaterials();
                var right = Rect("MemoryList", root, -220, -35, 424, 906, new Vector2(1, .5f));
                var shade = Picture("PanelShade", right, null,
                    0, -17, 440, 974);
                shade.color = new Color(0, 0, 0, .72f);
                sourcesPanel = Rect("MemoryCopies", right, 0, 22, 424, 718);
                capacity = Label("RosterCount", sourcesPanel, "", -11, 410, 377, 41, 26);
                capacity.alignment = TextAlignmentOptions.Right;
                capacity.color = new Color32(209, 214, 231, 255);
                var area = Picture("MemoryViewport", sourcesPanel, null, 0, 0, 424, 718);
                area.color = Color.clear;
                area.raycastTarget = true;
                area.gameObject.AddComponent<RectMask2D>();
                var content = Rect("MemoryRows", area.transform, 0, 0, 424, Math.Max(718, 169 + sources.Length * 99));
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
                    var row = Rect("MemorySource" + i, content, 0, -215 - i * 99, 400, 117, new Vector2(.5f, 1));
                    availableCards.Add(row.gameObject.AddComponent<CanvasGroup>());
                    var card = NewCard(row, () =>
                    {
                        if (busy || itemMode || chosen.Contains(source) || Count >= Remaining || Count >= slots.Length) return;
                        chosen.Add(source);
                        PlaySlot(true);
                        Refresh();
                    });
                    // 同名材料与普通名册分开高亮，不改变公用卡片预制体。
                    Show(card, source);
                }
                rewards.SetAsLastSibling();
                itemPanel = Rect("MemoryItems", right, 0, 0, 424, 890);
                Divider(itemPanel, 358, 392);
                Label("MemoryStock", itemPanel, ImprintLabels.Stock, -5, 402, 396, 57, 29).color = new Color32(226, 192, 120, 255);
                stock = new GameText[materials.Length];
                itemButtons = new GameButton[materials.Length];
                for (int i = 0; i < materials.Length; ++i)
                {
                    var item = materials[i];
                    var frame = Picture("MemoryMaterial" + i, itemPanel, owner.Inv<GameButton>("growthInspectImprint").image.sprite,
                        0, 264 - i * 188, 390, 165);
                    frame.gameObject.AddComponent<CanvasGroup>();
                    itemButtons[i] = Clickable(frame, () =>
                    {
                        if (busy || !itemMode || quantity >= item.quantity || quantity >= Remaining ||
                            (material != null && material != item)) return;
                        material = item;
                        ++quantity;
                        Refresh();
                        _ = PulseSlate();
                    });
                    itemButtons[i].BlockedFeedback = true;
                    itemButtons[i].FeedbackSound = GameUiFeedback.Sound.Normal;
                    Picture("ItemIcon", frame.transform, owner.GrowthItemIcon(item), -118, 0, 119, 119);
                    Label("ItemName", frame.transform, item.name, 64, 20, 230, 48, 28).color =
                        new Color32(226, 192, 120, 255);
                    stock[i] = Label("ItemStock", frame.transform, "", 64, -24, 230, 48, 27);
                }
                itemMode = sources.Length == 0 && materials.Any(item => item.quantity > 0);
                if (itemMode) owner.trainingPortrait.ShowPromotionStar(owner.promotionStar, socketLight);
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
                card.Button.BlockedFeedback = true;
                card.Button.FeedbackSound = GameUiFeedback.Sound.Silent;
                card.Button.BindForWindow(lifetime, onClick);
                return card;
            }

            // 复用名册原有的外边距。每个页面只生成一张同尺寸的金色底板和一张开关底板。
            Sprite goldPlate;
            Sprite PanelSprite(int width, int height, bool hero)
            {
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
                    { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                var pixels = new Color32[width * height];
                for (int y = 0; y < height; y++)
                {
                    float v = y - height * .5f;
                    float rim = Mathf.Abs(v) - (hero ? 29 : 19);
                    for (int x = 0; x < width; x++)
                    {
                        float u = x - width * .5f;
                        float side = hero ? Mathf.Abs(u - 4 - .16f * v) - 141 : Mathf.Abs(u) - width * .5f + 28;
                        float dx = Mathf.Max(0, side), dy = Mathf.Max(0, rim);
                        float edge = Mathf.Sqrt(dx * dx + dy * dy);
                        float distance = (hero ? 16 : 28) - edge;
                        Color fill = hero
                            ? Color.Lerp(new Color32(255, 139, 19, 255), new Color32(113, 41, 14, 255),
                                Mathf.Clamp01(.48f + u / 265 + v / 148))
                            : new Color32(79, 79, 85, 228);
                        if (hero) fill = Color.Lerp(new Color32(255, 207, 91, 255), fill, Mathf.InverseLerp(1, 2, distance));
                        fill.a *= Mathf.Clamp01(distance + .5f);
                        pixels[y * width + x] = fill;
                    }
                }
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
                lifetime.Add(() => { Object.Destroy(sprite); Object.Destroy(texture); });
                return sprite;
            }

            void Show(Card card, HeroInventoryItem hero)
            {
                owner.artwork.TryGetValue(hero.templateId, out var art);
                card.Display(hero, owner.Name(hero), owner.Level(hero), art, owner.star, owner.awakenedStar, true, hero.level);
                var selection = card.Root.GetComponent<BindingMap>().Require<Image>("selection");
                if (!goldPlate)
                {
                    var bounds = selection.sprite.rect;
                    goldPlate = PanelSprite((int)bounds.width, (int)bounds.height, true);
                }
                selection.sprite = goldPlate;
            }

            void SwitchMode()
            {
                if (busy) return;
                itemMode = !itemMode;
                owner.trainingPortrait.ShowPromotionStar(itemMode ? owner.promotionStar : null, socketLight);
                chosen.Clear();
                quantity = 0;
                material = null;
                Refresh();
            }

            // 无参数，无返回值。重新读取当前已确认的属性，预选材料只改变报价和刻印档位预览。
            internal void Refresh()
            {
                var state = owner.growthState;
                int from = state.imprintRank;
                owner.PaintStatComparison(owner.artwork[owner.selected.templateId], state.level, state.stars, state.level, state.stars);
                for (int i = 0; i < values.Length; i++)
                    values[i].text = owner.G<GameText>(i == 0 ? "powerValues" : "statBefore" + i).text;
                if (!result) refund = RefreshRewards();
                PaintMark(current, from);
                comparison.gameObject.SetActive(Count > 0);
                projected.gameObject.SetActive(Count > 0);
                if (Count > 0) PaintMark(projected, from + Count);
                choices.gameObject.SetActive(!itemMode);
                offered.gameObject.SetActive(itemMode);
                itemPanel.gameObject.SetActive(itemMode);
                sourcesPanel.gameObject.SetActive(!itemMode);
                var roster = owner.snapshot;
                capacity.text = roster?.capacity > 0 ? "+ " + Num(Math.Max(0, roster.used - chosen.Count)) + "/" + Num(roster.capacity) : "";
                switchLabel.color = itemMode ? ActiveGold : Muted;
                heroLabel.color = itemMode ? Muted : ActiveGold;
                knob.anchoredPosition = new Vector2(itemMode ? 1 : -54, 0);
                for (int i = 0; i < availableCards.Count; i++)
                {
                    var group = availableCards[i];
                    if (owner.growthState.imprintSources != null &&
                        !owner.growthState.imprintSources.Contains(sources[i].instanceId))
                    {
                        group.gameObject.SetActive(false);
                        continue;
                    }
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
                    stock[i].text = Num(item.quantity - used) + (used > 0 ? "(-" + Num(used) + ")" : "") + "/1";
                    bool eligible = (material == null || material == item) && quantity < item.quantity && quantity < Remaining;
                    stock[i].color = item.quantity == 0 ? new Color32(232, 79, 56, 255) : ActiveGold;
                    itemButtons[i].GetComponent<CanvasGroup>().interactable = eligible;
                }
                SetSprite(itemIcon, material == null ? null : owner.GrowthItemIcon(material));
                itemCount.text = material == null ? ImprintLabels.AddMaterial : material.name + " × " + quantity;
                itemCount.color = material == null ? Muted : new Color32(161, 222, 83, 255);
                removeItem.gameObject.SetActive(quantity > 0);
                cost.text = Num(Price);
                submit.interactable = Count > 0 && Count <= Remaining && Price <= owner.growthState.gold;
                hint.text = Remaining == 0 ? ImprintLabels.Full :
                    Price > state.gold ? ImprintLabels.NoGold :
                    itemMode && !materials.Any(item => item.quantity > 0) ? ImprintLabels.EmptyItems :
                    !itemMode && sources.Length == 0 ? ImprintLabels.EmptyHeroes : "";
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
                    var y = body.rectTransform.anchoredPosition;
                    float spacing = body.lineSpacing;
                    body.rectTransform.anchoredPosition = y + Vector2.up * 32;
                    body.lineSpacing = 12;
                    scope.Add(() =>
                    {
                        if (!body) return;
                        body.rectTransform.anchoredPosition = y;
                        body.lineSpacing = spacing;
                    });
                    body.richText = false;
                    body.text = string.Format(chosen.Any(hero => hero.stars >= 4) ? ImprintLabels.HighGrade : ImprintLabels.Confirm, itemMode ? material.name : ImprintLabels.Hero,
                        Count, Num(Price), owner.MemoryGrade(owner.growthState.imprintRank + Count));
                    if (!string.IsNullOrEmpty(refund)) body.text += "\n" + refund;
                    question.Require<GameText>("cancelLabel").text = owner.locale.Resolve("arena.cancel");
                    question.Require<GameText>("confirmLabel").text = owner.locale.Resolve("arena.confirm");
                    question.Require<GameButton>("cancel").FeedbackSound = GameUiFeedback.Sound.Cancel;
                    question.Require<GameButton>("cancel").BindForWindow(scope, () => owner.rosterWindows.CloseOverlay(MemoryPrompt));
                    var confirm = question.Require<GameButton>("confirm");
                    var sound = confirm.FeedbackSound;
                    confirm.FeedbackSound = GameUiFeedback.Sound.Silent;
                    scope.Add(() => { if (confirm) confirm.FeedbackSound = sound; });
                    confirm.BindBack(scope, Submit);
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
            // 石板每次放入都从白芯重新点亮。撤下、切页或开始结算时不再延续上一段光效。
            PenguinLight slatePulse;
            int pulseId;

            async Task PulseSlate()
            {
                if (!owner.growthCircle?.page) return;
                int id = ++pulseId;
                var token = lifetime.Token;
                slatePulse ??= new PenguinLight(Rect("SlatePulse", itemIcon.transform, 0, 0, 128, 128),
                    owner.growthCircle.page, Additive) { Strength = 1.08f };
                double start = Time.realtimeSinceStartupAsDouble;
                while (!token.IsCancellationRequested && id == pulseId)
                {
                    float t = (float)(Time.realtimeSinceStartupAsDouble - start);
                    if (t >= .57f || !itemMode || busy || quantity == 0)
                    {
                        slatePulse.Hide();
                        return;
                    }
                    slatePulse.Show(1 - Mathf.InverseLerp(.1f, .33f, t), 1 - Mathf.InverseLerp(.17f, .57f, t));
                    await Task.Yield();
                }
            }

            Material Additive => owner.G<MerurinClaimEffect>("skillLight").material;

            RawImage Glow(Transform parent, string name, float size, bool ring = false)
            {
                var layer = Rect(name, parent, 0, 0, size, size).gameObject.AddComponent<RawImage>();
                layer.texture = owner.growthCircle.page;
                layer.uvRect = ring ? RingUv : GlowUv;
                layer.material = Additive;
                layer.raycastTarget = false;
                return layer;
            }

            // 坐标均为刻印页面的设计单位。按飞行时刻回采曲线，低帧率下拖尾也保持连续。
            sealed class OfferingFlight
            {
                readonly Vector2 start;
                readonly RectTransform orb;
                readonly RawImage halo, ring, core, streak, flare;
                readonly RawImage[] tail = new RawImage[12];
                readonly RawImage[] sparks = new RawImage[12];

                internal OfferingFlight(MemoryPage page, Transform trail, RectTransform slot)
                {
                    start = page.root.InverseTransformPoint(slot.TransformPoint(slot.rect.center));
                    for (int i = 0; i < tail.Length; i++)
                    {
                        tail[i] = page.Glow(trail, "Comet", 0);
                        sparks[i] = page.Glow(trail, "Spark", 16 + (i % 4) * 4);
                    }
                    orb = Rect("MemoryOrb", trail, 0, 0, 80, 80);
                    halo = page.Glow(orb, "Aura", 328);
                    ring = page.Glow(orb, "Ring", 142, true);
                    core = page.Glow(orb, "Core", 158);
                    flare = page.Glow(orb, "Flare", 1);
                    flare.rectTransform.sizeDelta = new Vector2(248, 55);
                    streak = page.Glow(orb, "MemoryStreak", 1);
                    streak.rectTransform.sizeDelta = new Vector2(590, 25);
                }

                Vector2 PositionAt(float t)
                {
                    float f = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.39f, 1.01f, t));
                    var arc = new Vector2(start.x > 0 ? 110 : -110, 133);
                    return Vector2.Lerp(start, new Vector2(0, 74), f) + arc * Mathf.Sin(Mathf.PI * f);
                }

                internal void Draw(float t)
                {
                    Vector2 head = PositionAt(t);
                    orb.anchoredPosition = head;
                    float alpha = Mathf.InverseLerp(0, .09f, t) * (1 - Mathf.InverseLerp(.95f, 1.12f, t));
                    orb.localScale = Vector3.one * Mathf.Lerp(1.56f, .59f, Mathf.InverseLerp(.16f, .4f, t));
                    halo.color = new Color(1, .64f, .025f, alpha);
                    ring.color = new Color(1, .79f, .28f, alpha);
                    core.color = new Color(1, .99f, .87f, alpha);
                    flare.color = new Color(1, .95f, .72f, alpha * (1 - Mathf.InverseLerp(.18f, .36f, t)));
                    streak.color = new Color(1, .92f, .52f, alpha * (1 - Mathf.InverseLerp(.13f, .36f, t)));
                    float trail = Mathf.InverseLerp(.38f, .49f, t) * (1 - Mathf.InverseLerp(.94f, 1.14f, t));
                    for (int i = 0; i < tail.Length; ++i)
                    {
                        float weight = 1 - (float)i / tail.Length;
                        var p = PositionAt(t - (i + 1) * .016f);
                        var delta = head - p;
                        var segment = tail[i].rectTransform;
                        segment.anchoredPosition = (p + head) * .5f;
                        segment.sizeDelta = new Vector2(delta.magnitude * 3.85f + weight * 40, 14 + 53 * weight);
                        segment.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
                        tail[i].color = new Color(1, .53f + .43f * weight, .14f + .49f * weight, trail * weight);
                        head = p;

                        float life = Mathf.InverseLerp(.11f + i * .033f, .78f + i * .034f, t);
                        var drift = new Vector2(Mathf.Cos(i * 2.4f) * 149, Mathf.Sin(i * 2.4f) * 135 - life * 121);
                        sparks[i].rectTransform.anchoredPosition = PositionAt(.11f + i * .033f) + drift * life;
                        sparks[i].color = new Color(1, .78f, .19f, Mathf.Sin(Mathf.PI * life));
                    }
                }
            }

            async Task Animate()
            {
                owner.PlayGrowthSound("skillSuccessSound");
                var circle = owner.growthCircle;
                var trail = Rect("MemoryLight", root, 0, 0, 0, 0);
                var portrait = owner.trainingPortrait;
                var token = lifetime.Token;
                try
                {
                    var targets = itemMode ? new[] { itemIcon.rectTransform } : plates.Take(Count).ToArray();
                    var flights = circle?.page ? targets.Select(t => new OfferingFlight(this, trail, t)).ToArray()
                        : Array.Empty<OfferingFlight>();
                    var flash = circle?.page ? new PenguinLight(Rect("MemoryFlash", trail, 0, 74, 260, 260),
                        circle.page, Additive) { Strength = .64f } : null;
                    double start = Time.realtimeSinceStartupAsDouble;
                    bool rising = false, illuminated = false;
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        float t = (float)(Time.realtimeSinceStartupAsDouble - start);
                        for (int i = 0; i < flights.Length; i++)
                        {
                            float age = t - i * .035f;
                            flights[i].Draw(age);
                            if (age < .24f) continue;
                            if (itemMode) itemIcon.enabled = false;
                            else if (slots[i].Root.gameObject.activeSelf) slots[i].Root.gameObject.SetActive(false);
                        }
                        if (t >= .31f && !rising)
                        {
                            rising = true;
                            owner.PlayMemoryRise();
                        }
                        if (t >= .93f && !illuminated)
                        {
                            illuminated = true;
                            portrait.ReplayPromotionStar();
                        }
                        float glow = Mathf.Sin(Mathf.InverseLerp(.89f, 1.61f, t) * Mathf.PI);
                        flash?.Show(glow, glow * .83f);
                        float peak = Mathf.InverseLerp(.98f, 1.29f, t) * (1 - Mathf.InverseLerp(1.96f, 2.27f, t));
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
                string returned = refund;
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
                strip.sizeDelta = new Vector2(0, 693);
                strip.anchoredPosition = Vector2.zero;
                foreach (var graphic in strip.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
                var band = new Color(.17f, .35f, .54f, .39f);
                Picture("RewardCentre", result, null, 0, -51, 636, 322).color = band;
                Shade("RewardLeft", result, new Vector2(398, 322), new Vector2(-517, -51), band, true);
                Shade("RewardRight", result, new Vector2(398, 322), new Vector2(517, -51), band, true).uvRect =
                    new Rect(1, 0, -1, 1);
                var title = Label("MemoryTitle", result, ImprintLabels.Action, 0, 288, 870, 69, 49);
                title.fontStyle = FontStyles.Bold;
                title.alignment = TextAlignmentOptions.Center;
                var ornament = ImprintOrnament(owner.inventoryMap);
                Picture("ResultRule", result, ornament.sprite, 0, 234, 955, 16).color = ornament.color;
                Label("MemorySuccess", result, ImprintLabels.Done, 0, 172, 1260, 66, 30).alignment = TextAlignmentOptions.Center;
                var from = Mark(result, "ResultFrom", -354, -51);
                var to = Mark(result, "ResultTo", 154, -51);
                PaintMark(from, before);
                PaintMark(to, after);
                if (before==0) from.GetChild(2).GetComponent<GameText>().text=ImprintLabels.Unmarked;
                else AlignValue(from);
                AlignValue(to);
                void AlignValue(RectTransform entry)
                {
                    var label=entry.GetChild(2).GetComponent<GameText>();
                    Position((RectTransform)entry.GetChild(1), 109, 39, 70, 38);
                    Position(label.rectTransform, 193, -9, 222, 52);
                    label.alignment=TextAlignmentOptions.Left;
                    label.fontSize=label.fontSizeMax=30;
                }
                Picture("ResultArrow", result, comparison.GetComponent<Image>().sprite, 0, -25, 29, 40).color =
                    new Color32(255, 158, 50, 255);
                if (!string.IsNullOrEmpty(returned))
                {
                    var text = Label("MemoryRefund", result, returned, 0, -180, 1020, 45, 26);
                    text.alignment = TextAlignmentOptions.Center;
                    text.color = ActiveGold;
                }
                var dismiss = Label("MemoryClose", result, ImprintLabels.Dismiss, 0, -258, 470, 48, 30);
                dismiss.alignment = TextAlignmentOptions.Center;
                dismiss.color = new Color32(172, 192, 215, 255);
                var chevron = Picture("Continue", result, comparison.GetComponent<Image>().sprite, 0, -304, 20, 34);
                chevron.rectTransform.localRotation = Quaternion.Euler(0, 0, -90);
                chevron.color = dismiss.color;
                _ = RevealResult(result.gameObject.AddComponent<CanvasGroup>(), chevron.rectTransform);
            }

            async Task RevealResult(CanvasGroup panel, RectTransform chevron)
            {
                var token = lifetime.Token;
                double opened = Time.realtimeSinceStartupAsDouble;
                while (!token.IsCancellationRequested && panel)
                {
                    float t = (float)(Time.realtimeSinceStartupAsDouble - opened);
                    panel.alpha = Mathf.Clamp01(t / .14f);
                    panel.interactable = panel.alpha >= 1;
                    chevron.anchoredPosition = new Vector2(0, -304 + 6 * Mathf.Cos(t * 5));
                    await Task.Yield();
                }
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
