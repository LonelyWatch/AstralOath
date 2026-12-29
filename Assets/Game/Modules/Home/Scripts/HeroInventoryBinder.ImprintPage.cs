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
                footShade = Shade("FootShade", root, new Vector2(742, 1300), new Vector2(0, -244), new Color(0, 0, 0, .83f), false);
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
                choices = Rect("MemoryGrid", root, 7.5f, -190.5f, 768, 365);
                for (int i = 0; i < slots.Length; ++i)
                {
                    int index = i;
                    var plate = Picture("MemoryChosen" + i, choices, empty,
                        i % 2 == 0 ? -183 : 183, 120 - i / 2 * 120, 400.71f, 124.32f);
                    plates[i] = plate.rectTransform;
                    slots[i] = NewCard(plates[i], () =>
                    {
                        if (!busy && index < chosen.Count) { chosen.RemoveAt(index); PlaySlot(false); Refresh(); }
                    });
                    slots[i].Root.localScale = Vector3.one * 1.11f;
                }
                hint = Label("MemoryHint", root, "", 0, -367, 746, 48, 24);
                hint.alignment = TextAlignmentOptions.Center;
                hint.color = new Color32(190, 221, 248, 255);
                var track = Picture("MemoryMode", root, owner.Tr<Image>("optionOn").sprite, -207, -454, 345, 96);
                track.material = owner.Node("training").transform.Find("TrainingShade").GetComponent<Image>().material;
                track.pixelsPerUnitMultiplier = .4f;
                track.color = new Color32(255, 255, 255, 63);
                track.type = Image.Type.Sliced;
                switchMode = Clickable(track, SwitchMode);
                heroLabel = Label("Heroes", track.transform, ImprintLabels.Hero, -114, 0, 80, 60, 25);
                switchLabel = Label("Materials", track.transform, ImprintLabels.Materials, 93, 0, 134, 79, 25);
                switchLabel.alignment = heroLabel.alignment = TextAlignmentOptions.Center;
                var rail = Picture("SwitchRail", track.transform, owner.Tr<Image>("optionOff").sprite, -26, 0, 92, 28);
                rail.type = Image.Type.Sliced;
                rail.pixelsPerUnitMultiplier = .52f;
                var thumb = Picture("Thumb", track.transform, owner.Node("gainBadge").GetComponent<Image>().sprite, -56, 0, 43, 40);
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

            // 以养成页金色分割线分区。parent 为父节点，y、x 为中心坐标，width 为宽度。无返回值。
            void Divider(Transform parent, float y, float width, float x = 0)
            {
                var rule = Picture("Divider", parent, owner.G<Image>("skillHeadDivider").sprite, x, y, width, 10);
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

            // 复制培养槽，改为刻印装饰和可撤回按钮。无参数，无返回值。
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
                        // 刻印底座保留金色刻纹、蓝色内缘。取 HeroEnchantCircle 的独立外圈，不叠加升星五角星。
                        var centre = new Vector2(13.5f, 4.5f);
                        var inner = Glow(itemIcon.transform.parent, "SlateGlow", 231);
                        inner.uvRect = SoftRingUv;
                        inner.rectTransform.anchoredPosition = centre;
                        inner.color = new Color(.04f, .67f, 1, .83f);
                        var rim = Glow(itemIcon.transform.parent, "SlateRim", 218, true);
                        rim.color = new Color(1, .86f, .36f, 1);
                        rim.rectTransform.anchoredPosition = centre;
                        var engraving = Glow(itemIcon.transform.parent, "SlateEngraving", 210);
                        engraving.uvRect = new Rect(772f / 1396, 2f / 999, 383f / 1396, 383f / 999);
                        engraving.rectTransform.anchoredPosition = centre;
                        engraving.color = new Color(1, .89f, .52f, 1);
                        var edge = Glow(itemIcon.transform.parent, "SlateGold", 205, true);
                        edge.rectTransform.anchoredPosition = centre;
                        edge.color = new Color(1, .89f, .39f, 1);
                    }
                }
                map.Require<RawImage>("light").enabled = false;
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

            readonly List<Card> copies = new();
            readonly List<int> visible = new();
            readonly List<CanvasGroup> badges = new();
            FocusedRosterScroll focus;
            ScrollRect rosterScroll;
            float pitch;
            int front = -1;
            Sprite upMark;
            Material badgeInk;

            // 分别复用培养页底光与技能栏渐变，两个视口按各自标题和底栏留白。无参数，无返回值。
            void BuildLists()
            {
                sources = owner.MemorySources();
                materials = owner.MemoryMaterials();
                var right = Rect("MemoryList", root, -282, 0, 564, 1080, new Vector2(1, .5f));
                // 宽裁剪区为左侧徽记留白，层级低于可撤回的英雄、石板和提交按钮，避免窄屏透明区域截住点击。
                right.SetSiblingIndex(footShade.transform.GetSiblingIndex() + 1);
                sourcesPanel = Rect("MemoryCopies", right, 0, 0, 564, 1080);
                var backing = owner.Node("training").transform.Find("TrainingShade").GetComponent<Image>();
                var halo = Picture("MemoryHalo", sourcesPanel, backing.sprite, 150, -69, 844, 1831);
                halo.material = backing.material;
                halo.color = new Color32(255, 255, 255, 166);
                capacity = Label("RosterCount", sourcesPanel, "", 33, 402, 377, 41, 26);
                capacity.alignment = TextAlignmentOptions.Right;
                capacity.color = new Color32(209, 214, 231, 255);
                rosterScroll = VerticalList(sourcesPanel, "MemoryViewport", "MemoryRows", 0, -12, 564, 771, 771);
                // 公共名册按父容器左边缘修正留白。横向拉伸保证 offsetMin.x 为零，徽记也在裁剪范围内。
                var viewport = rosterScroll.viewport;
                viewport.anchorMin = new Vector2(0, .5f);
                viewport.anchorMax = new Vector2(1, .5f);
                viewport.sizeDelta = new Vector2(0, viewport.sizeDelta.y);
                viewport.GetComponent<Image>().raycastPadding = new Vector4(144, 0, 0, 0);
                // 停稳只吸附，不把滚动解释为选择素材。
                focus = FocusedRosterScroll.Bind(rosterScroll, lifetime, null, _ => { });
                rosterScroll.onValueChanged.AddListener(PlaceCopies);
                lifetime.Add(() => rosterScroll.onValueChanged.RemoveListener(PlaceCopies));
                upMark = owner.Inv<GameButton>("growthOpenimprint").GetComponent<BindingMap>().Require<Image>("icon").sprite;
                for (int i = 0; i < sources.Length; ++i)
                {
                    var source = sources[i];
                    var row = Rect("MemorySource" + i, rosterScroll.content, 0, 0, 361, 112);
                    var group = row.gameObject.AddComponent<CanvasGroup>();
                    availableCards.Add(group);
                    var card = NewCard(row, () =>
                    {
                        if (busy || itemMode || !Eligible(source) || chosen.Contains(source) ||
                            Count >= Remaining || Count >= slots.Length) return;
                        chosen.Add(source);
                        PlaySlot(true);
                        Refresh();
                        if (owner.growthCircle?.page)
                            (rims[Count - 1] ??= new SlotLight(this, Count - 1)).Start();
                    });
                    copies.Add(card);
                    card.Root.pivot = Vector2.one * .5f;
                    card.Root.localScale = Vector3.one;
                    Show(card, source);
                    if (source.locked)
                        Picture("MemoryLock", card.Root, owner.G<Image>("releaseLock").sprite, 121, 18, 28, 28).preserveAspect = true;
                    badges.Add(UpBadge(row, -185, -13, .69f));
                }
                rewards.SetAsLastSibling();
                itemPanel = Rect("MemoryItems", right, 0, 0, 564, 1080);
                var gradient = owner.Node("skillPage").transform.Find(NodeLabel.Path("Right skill column") + "/SkillGradient").GetComponent<Image>();
                var curtain = Picture("MemoryGradient", itemPanel, gradient.sprite, 214.5f, -51, 750, 978);
                curtain.material = gradient.material;
                curtain.color = new Color32(0, 0, 0, 110);
                var edge = Picture("PanelDivider", itemPanel, owner.G<Image>("skillHeadDivider").sprite, -161, -51, 978, 6);
                edge.rectTransform.localRotation = Quaternion.Euler(0, 0, 90);
                edge.color = new Color32(162, 146, 117, 120);
                Divider(itemPanel, 367, 393, 65);
                Label("MemoryStock", itemPanel, ImprintLabels.Stock, 64, 402, 392, 51, 25).color = new Color32(226, 192, 120, 255);
                var items = VerticalList(itemPanel, "ItemViewport", "ItemRows", 66, -89, 423, 904, materials.Length * 183);
                stock = new GameText[materials.Length];
                itemButtons = new GameButton[materials.Length];
                for (int i = 0; i < materials.Length; ++i)
                {
                    var item = materials[i];
                    var frame = Picture("MemoryMaterial" + i, items.content, owner.Inv<GameButton>("growthInspectImprint").image.sprite,
                        0, items.content.rect.height * .5f - 94 - i * 183, 397.5f, 175.5f);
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
                    Picture("ItemIcon", frame.transform, owner.GrowthItemIcon(item), -117, 0, 119, 119).preserveAspect = true;
                    Label("ItemName", frame.transform, item.name, 73, 24, 220, 48, 27).color = new Color32(226, 192, 120, 255);
                    stock[i] = Label("ItemStock", frame.transform, "", 71, -29, 220, 48, 28);
                    stock[i].richText = true;
                }
                itemMode = !sources.Any(Eligible) && materials.Any(item => item.quantity > 0);
                if (badges.Count > 0) _ = PulseBadges();
            }

            // parent 为所在分栏，viewport、rows 为节点名，x、y、width、height、extent 为设计坐标、视口尺寸与内容高度。
            // 返回 ScrollRect，透明区域也可起拖，底部奖励和标题独立于裁剪区。
            static ScrollRect VerticalList(RectTransform parent, string viewport, string rows, float x, float y,
                float width, float height, float extent)
            {
                var area = Picture(viewport, parent, null, x, y, width, height);
                area.color = Color.clear;
                area.raycastTarget = true;
                area.gameObject.AddComponent<RectMask2D>();
                var content = Rect(rows, area.transform, 0, 0, width, Mathf.Max(height, extent), new Vector2(.5f, 1));
                content.pivot = new Vector2(.5f, 1);
                var scroll = area.gameObject.AddComponent<ScrollRect>();
                scroll.content = content;
                scroll.viewport = area.rectTransform;
                scroll.horizontal = false;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.scrollSensitivity = 60;
                return scroll;
            }

            // hero 是待检查的背包实例。返回 bool，只有本次服务端白名单内的实例才可入槽。
            bool Eligible(HeroInventoryItem hero) => owner.growthState.imprintSources?.Contains(hero.instanceId) == true;

            // 无参数，无返回值。保留现有滚动距离，在原位置压紧或展开已选卡片，滚至末尾时仅钳制越界部分。
            void RefreshCopies()
            {
                visible.Clear();
                for (int i = 0; i < sources.Length; ++i)
                {
                    var group = availableCards[i];
                    bool show = !chosen.Contains(sources[i]);
                    group.gameObject.SetActive(show);
                    if (!show) continue;
                    visible.Add(i);
                    group.interactable = Eligible(sources[i]) && chosen.Count < slots.Length && chosen.Count < Remaining;
                }
                pitch = focus.LayoutCards(visible.Count, 1080);
                front = -1;
                PlaceCopies(Vector2.zero);
            }

            // position 为 ScrollRect 通知的归一化位置，排布使用实际像素偏移；无返回值。
            void PlaceCopies(Vector2 position)
            {
                if (pitch <= 0) return;
                float line = rosterScroll.content.anchoredPosition.y / pitch;
                for (int i = 0; i < visible.Count; ++i)
                {
                    int index = visible[i];
                    var row = availableCards[index];
                    float distance = line - i;
                    float opacity = Mathf.Clamp01((2.5f - distance) * 2f);
                    row.alpha = opacity;
                    row.blocksRaycasts = opacity > 0;
                    focus.PlaceCard((RectTransform)row.transform, i);
                    FocusedRosterPresentation.SetDepth(copies[index].Root, distance, !row.interactable);
                }
                if (focus.Nearest == front) return;
                front = focus.Nearest;
                FocusedRosterScroll.RaiseNearest(visible.Count, front, i => availableCards[visible[i]].transform.SetAsLastSibling());
            }

            // 以同一枚四菱徽记组合列表与入槽提示。parent 为所属卡片，x、y 为中心，scale 为相对 80×92 设计图比例。
            // 返回 CanvasGroup，透明度独立于卡片，图层不参与点击。
            CanvasGroup UpBadge(Transform parent, float x, float y, float scale)
            {
                var badge = Rect("MemoryUp", parent, x, y, 80, 92);
                badge.localScale = Vector3.one * scale;
                var group = badge.gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;
                var icon = Picture("Glyph", badge, upMark, 0, 15, 69, 56);
                icon.color = new Color32(255, 167, 22, 255);
                var line = icon.gameObject.AddComponent<UnityEngine.UI.Outline>();
                line.effectColor = new Color32(91, 31, 8, 225);
                line.effectDistance = new Vector2(2, -2);
                var up = Label("Up", badge, ImprintLabels.Up, 0, -24, 90, 57, 42);
                up.fontStyle = FontStyles.Bold | FontStyles.Italic;
                up.alignment = TextAlignmentOptions.Center;
                up.color = new Color32(255, 221, 129, 255);
                if (!badgeInk)
                {
                    up.outlineWidth = .31f;
                    up.outlineColor = new Color32(104, 31, 5, 255);
                    badgeInk = up.fontMaterial;
                    lifetime.Add(() => Object.Destroy(badgeInk));
                }
                else up.fontSharedMaterial = badgeInk;
                var star = Picture("Glint", badge, owner.star, 35, 0, 17, 17);
                star.preserveAspect = true;
                badge.localRotation = Quaternion.Euler(0, 0, -8);
                return group;
            }

            float showCopiesAt = -1;

            // 无参数。页面生命周期内更新可见徽记和已选卡片，关闭或取消后任务结束。
            async Task PulseBadges()
            {
                var token = lifetime.Token;
                float start = Time.unscaledTime;
                while (!token.IsCancellationRequested)
                {
                    if (!itemMode && !busy && !result)
                    {
                        float light = Mathf.Lerp(1, .09f, Mathf.PingPong((Time.unscaledTime - start) * 1.5f, 1));
                        for (int i = Mathf.Max(0, front - 3); i < Mathf.Min(visible.Count, front + 8); i++)
                        {
                            int index = visible[i];
                            badges[index].alpha = light * (availableCards[index].interactable ? 1 : .34f);
                        }
                        if (showCopiesAt >= 0)
                        {
                            float t = Mathf.Clamp01((Time.unscaledTime - showCopiesAt) / .25f);
                            var offset = rosterScroll.content.anchoredPosition;
                            offset.x = 565 * (1 - t) * (1 - t) * (1 - t);
                            rosterScroll.content.anchoredPosition = offset;
                            if (t >= 1) showCopiesAt = -1;
                        }
                    }
                    for (int i = 0; i < rims.Length; ++i)
                    {
                        var rim = rims[i];
                        if (rim == null || !rim.Root.gameObject.activeSelf) continue;
                        if (busy || itemMode || i >= chosen.Count)
                        {
                            rim.Root.gameObject.SetActive(false);
                            rim.Edge.enabled = false;
                        }
                        else rim.Draw(Time.realtimeSinceStartupAsDouble);
                    }
                    await Task.Yield();
                }
            }

            // 每个格子复用各自的光层。连续放入不同英雄时分别计时，不重复创建材质和星点。
            sealed class SlotLight
            {
                public readonly RectTransform Root;
                public readonly Image Edge;
                readonly RawImage glow, streak, spark;
                readonly CanvasGroup badge;
                double litAt;

                // page 为所属刻印页，index 为材料槽序号。构造独立光层，构造函数无返回值。
                internal SlotLight(MemoryPage page, int index)
                {
                    Root = Rect("MemoryBurst", page.plates[index], 0, 0, 362, 107);
                    var mask = page.slots[index].Root.GetComponent<BindingMap>().Require<Image>("portrait").transform.parent.GetComponent<Image>();
                    Edge = Picture("SlotEdge", page.plates[index], mask.sprite, -5, 0, 384, 104);
                    Edge.transform.SetAsFirstSibling();
                    Edge.material = page.Additive;
                    var contour = Edge.gameObject.AddComponent<UnityEngine.UI.Outline>();
                    contour.effectColor = new Color(1, .78f, .34f, .93f);
                    contour.effectDistance = new Vector2(3, -3);
                    contour.useGraphicAlpha = true;
                    glow = page.Glow(Root, "SlotFlash", 248);
                    streak = page.Glow(Root, "Streak", 0);
                    streak.rectTransform.sizeDelta = new Vector2(455, 97);
                    badge = page.UpBadge(Root, -16, -4, .94f);
                    spark = page.Glow(Root, "Spark", 56);
                }

                // 无参数，返回 void。重新点亮此槽，在同一帧内复位上次选择的进度。
                internal void Start()
                {
                    litAt = Time.realtimeSinceStartupAsDouble;
                    Root.gameObject.SetActive(true);
                    Edge.enabled = true;
                    Draw(litAt);
                }

                // now 为 double 非缩放秒数，返回 void。亮芯先闪，徽记上浮后淡出，星点沿边缘循环。
                internal void Draw(double now)
                {
                    float t = (float)(now - litAt);
                    float flare = Ease(0, .1f, t) * (1 - Ease(.2f, .34f, t));
                    float wave = Mathf.PingPong(t * 1.5f, 1);
                    Edge.color = new Color(1, .82f, .56f, .18f + .24f * wave + .46f * (1 - Ease(.3f, 1, t)));
                    glow.color = new Color(1, .87f, .52f, flare * .96f);
                    streak.color = new Color(1, .66f, .28f, .89f * flare);
                    badge.alpha = Ease(.065f, .1f, t) * (1 - Ease(1, 1.33f, t));
                    ((RectTransform)badge.transform).anchoredPosition = new Vector2(-16, -39 + 45 * Ease(.05f, .52f, t) + 62 * Ease(1, 1.33f, t));
                    float u = Mathf.Repeat(t * .67f, 1);
                    spark.color = new Color(1, .85f, .46f, Mathf.Sin(u * Mathf.PI));
                    spark.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-163, 167, u), 48);
                }
            }

            readonly SlotLight[] rims = new SlotLight[6];

            // add 为 bool，放入时为真，撤回时为假。无返回值。
            void PlaySlot(bool add)
            {
                var gear = owner.Inv<BindingMap>("gearEnhancement");
                owner.growthSounds.Play(owner.G<AudioSource>("growthAudio"),
                    gear.Require<AudioSource>(add ? "slotInSound" : "slotOutSound").clip);
            }

            // host 为行或格子的父节点，onClick 为本次实例的选取或撤回动作，返回绑定后的通用名册卡。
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
                row.GetComponent<Image>().raycastPadding = TransferGutter;
                card.Button.BlockedFeedback = true;
                card.Button.FeedbackSound = GameUiFeedback.Sound.Silent;
                card.Button.BindForWindow(lifetime, onClick);
                return card;
            }

            // 同组卡沿用名册的透明边距。整页共用一张橙色选中层，随窗口释放。
            Sprite goldPlate;
            // width、height 为原名册选中纹理像素宽高。返回保留头像遮罩区与斜边的金色卡底精灵。
            Sprite GoldPlate(int width, int height)
            {
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
                    { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                var pixels = new Color32[width * height];
                for (int y = 0; y < height; y++)
                {
                    float v = y - height * .5f;
                    for (int x = 0; x < width; x++)
                    {
                        float u = x - width * .5f;
                        float dx = Mathf.Max(0, Mathf.Abs(u - 4 - .16f * v) - 141), dy = Mathf.Max(0, Mathf.Abs(v) - 29);
                        float distance = 16 - Mathf.Sqrt(dx * dx + dy * dy);
                        Color fill = Color.Lerp(new Color32(239, 119, 0, 255), new Color32(186, 68, 10, 255),
                            Mathf.Clamp01(.16f + Mathf.Abs(u) / 390 + v / 105));
                        fill = Color.Lerp(new Color32(255, 157, 42, 255), fill, Mathf.InverseLerp(.5f, 3, distance));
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

            // card 为名册卡，hero 为持有实例，按实例等级与星级显示。无返回值。
            void Show(Card card, HeroInventoryItem hero)
            {
                owner.artwork.TryGetValue(hero.templateId, out var art);
                card.Display(hero, owner.Name(hero), owner.Level(hero), art, owner.star, owner.awakenedStar, true, hero.level);
                var selection = card.Root.GetComponent<BindingMap>().Require<Image>("selection");
                if (!goldPlate)
                {
                    var bounds = selection.sprite.rect;
                    goldPlate = GoldPlate((int)bounds.width, (int)bounds.height);
                }
                selection.sprite = goldPlate;
            }

            // 在石板和同组英雄之间切换，清除当前报价预选但保留列表位置。无参数，无返回值。
            void SwitchMode()
            {
                if (busy) return;
                itemMode = !itemMode;
                if (!itemMode && sources.Length > 0) showCopiesAt = Time.unscaledTime;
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
                capacity.text = roster?.capacity > 0 ? "+ " + Num(sources.Length - chosen.Count) + "/" + Num(roster.capacity) : "";
                switchLabel.color = itemMode ? ActiveGold : Muted;
                heroLabel.color = itemMode ? Muted : ActiveGold;
                knob.anchoredPosition = new Vector2(itemMode ? 1 : -54, 0);
                RefreshCopies();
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
                    string remaining = Num(item.quantity - used) + (used > 0 ? "(-" + Num(used) + ")" : "");
                    stock[i].text = "<color=" + (item.quantity == 0 ? "#E84F38" : "#A1DE53") + ">" + remaining + "</color> /1";
                    bool eligible = (material == null || material == item) && quantity < item.quantity && quantity < Remaining;
                    var group = itemButtons[i].GetComponent<CanvasGroup>();
                    group.interactable = eligible;
                    group.alpha = item.quantity == 0 || material != null && material != item ? .45f : 1;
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
                    !itemMode && !sources.Any(Eligible) ? ImprintLabels.EmptyHeroes : "";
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
            // HeroEnchantCircle 原始 1396 × 999 图集的 scan_glow2。
            static readonly Rect SoftRingUv = new Rect(1157f / 1396, 233f / 999, 152f / 1396, 152f / 999);
            PenguinLight slatePulse;
            RawImage slateGlow, slateRing;
            Graphic footShade;
            int pulseId;

            // 无参数。返回 Task，石板白芯与青色光环熄灭、重放或离开页面时完成。
            async Task PulseSlate()
            {
                if (!owner.growthCircle?.page) return;
                int id = ++pulseId;
                var token = lifetime.Token;
                if (slatePulse == null)
                {
                    var face = Rect("SlatePulse", itemIcon.transform, 0, 0, 138, 138);
                    slatePulse = new PenguinLight(face, owner.growthCircle.page, Additive) { Strength = 1 };
                    slateGlow = Glow(face, "SlateCentre", 368);
                    slateRing = Glow(face, "SlateEdge", 209, true);
                }
                slateGlow.enabled = slateRing.enabled = true;
                double start = Time.realtimeSinceStartupAsDouble;
                while (!token.IsCancellationRequested && id == pulseId)
                {
                    float t = (float)(Time.realtimeSinceStartupAsDouble - start);
                    if (t >= .69f || !itemMode || busy || quantity == 0)
                    {
                        slatePulse.Hide();
                        slateGlow.enabled = slateRing.enabled = false;
                        return;
                    }
                    // 01:23.5 连续放入石板时，白芯先消退，青蓝边缘保留至约 0.7 秒。
                    float fade = 1 - Ease(.23f, .69f, t);
                    slatePulse.Show(1 - Ease(.12f, .34f, t), fade);
                    slateGlow.color = Color.Lerp(new Color(1, .85f, .55f, fade), new Color(.02f, .61f, 1, fade), Ease(.05f, .26f, t));
                    slateRing.color = new Color(1, .81f, .48f, fade);
                    await Task.Yield();
                }
            }

            Material Additive => owner.G<MerurinClaimEffect>("skillLight").material;

            // parent (Transform) 为所属节点，name (string) 为层名，size (float) 为设计边长，ring (bool) 选择环形区域。返回不拦截输入的 RawImage。
            RawImage Glow(Transform parent, string name, float size, bool ring = false)
            {
                var layer = Rect(name, parent, 0, 0, size, size).gameObject.AddComponent<RawImage>();
                layer.texture = owner.growthCircle.page;
                layer.uvRect = ring ? RingUv : GlowUv;
                layer.material = Additive;
                layer.raycastTarget = false;
                layer.canvasRenderer.cullTransparentMesh = true;
                return layer;
            }

            // from、to (float) 为区间起止，t (float) 为采样值。返回 float，区间内的平滑进度，超出时限制在 0 到 1。
            static float Ease(float from, float to, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, t));

            // UiSkillEnchantEff 帧表中独立的横芒及白芯光点。parent (Transform) 为挂点，name (string) 为层名，
            // size (float) 为设计宽度，ray (bool) 表示横芒。返回 RawImage，与其他光层共用加色材质和生命周期。
            RawImage Glint(Transform parent, string name, float size, bool ray = false)
            {
                var image = Glow(parent, name, size);
                image.texture = owner.G<MerurinClaimEffect>("skillLight").mainTexture;
                image.uvRect = ray ? new Rect(2f / 405, 147f / 339, 199f / 405, 19f / 339)
                    : new Rect(0, 0, 100f / 405, 100f / 339);
                if (ray) image.rectTransform.sizeDelta = new Vector2(size, size * 19 / 199);
                return image;
            }

            // 设计坐标。所有材料汇入同一个点，拖尾按时刻回采曲线，不依赖屏幕刷新率。
            static readonly Vector2 Impact = new Vector2(6, 192);

            sealed class OfferingFlight
            {
                readonly Vector2 start;
                readonly RectTransform orb;
                readonly RawImage halo, ring, core, streak, flare, wash, rim;
                readonly RawImage[] tail = new RawImage[14];
                readonly RawImage[] sparks = new RawImage[30];

                // 构造函数，无返回值。page (MemoryPage) 提供光效资源，trail (Transform) 为本槽容器，slot (RectTransform) 定位材料起点。
                internal OfferingFlight(MemoryPage page, Transform trail, RectTransform slot)
                {
                    start = page.root.InverseTransformPoint(slot.TransformPoint(slot.rect.center));
                    wash = page.Glow(trail, "SlotLight", 0);
                    wash.rectTransform.anchoredPosition = start;
                    wash.rectTransform.sizeDelta = new Vector2(slot.rect.width * 1.96f, slot.rect.height * 2.4f);
                    for (int i = 0; i < sparks.Length; i++)
                        sparks[i] = page.Glow(trail, "Spark" + i, 22 + i % 5 * 8);
                    for (int i = 0; i < tail.Length; i++)
                        tail[i] = page.Glow(trail, "Comet" + i, 0);
                    orb = Rect("MemoryOrb", trail, 0, 0, 80, 80);
                    halo = page.Glow(orb, "Aura", 302);
                    ring = page.Glow(orb, "Ring", 155, true);
                    ring.uvRect = SoftRingUv;
                    rim = page.Glow(orb, "Rim", 99, true);
                    core = page.Glow(orb, "Core", 104);
                    flare = page.Glow(orb, "Flare", 1);
                    flare.rectTransform.sizeDelta = new Vector2(372, 48);
                    streak = page.Glint(orb, "MemoryStreak", 708, true);
                }

                // 02:04.1 至 02:04.8，先在材料上方浮起，向外回摆蓄力，再沿弧线向内加速。
                // start (Vector2) 为槽位中心，t (float) 为该槽演出秒数。返回 Vector2，光球在页面中的设计坐标。
                internal static Vector2 PositionAt(Vector2 start, float t)
                {
                    float side = start.x > 0 ? 1 : -1;
                    var recoil = new Vector2(side * 47, 12);
                    if (t <= .53f)
                    {
                        float rise = Ease(.02f, .235f, t);
                        float dip = Ease(.24f, .51f, t);
                        return start + new Vector2(recoil.x * Ease(.14f, .53f, t), 96 * rise - 84 * dip);
                    }
                    float f = Ease(.53f, .737f, t);
                    var from = start + recoil;
                    var bend = new Vector2(from.x + side * 21, Impact.y - 34);
                    return Vector2.Lerp(Vector2.Lerp(from, bend, f), Vector2.Lerp(bend, Impact, f), f);
                }

                // t (float) 为当前材料演出秒数。返回 void，按同一采样时钟更新光球、拖尾与散射光点。
                internal void Draw(float t)
                {
                    Vector2 head = PositionAt(start, t);
                    orb.anchoredPosition = head;
                    float alpha = Ease(-.012f, .04f, t) * (1 - Ease(.715f, .805f, t));
                    float pulse = 1 - Ease(.04f, .18f, t);
                    float launch = Ease(.51f, .61f, t);
                    orb.localScale = Vector3.one * (1 + 1.25f * pulse + .25f * launch);
                    wash.color = new Color(1, .95f, .64f, Ease(-.012f, .015f, t) * (1 - Ease(.07f, .34f, t)));
                    halo.color = new Color(1, .78f, .26f, alpha * .82f);
                    ring.color = new Color(1, .70f, .28f, alpha);
                    rim.color = new Color(1, .91f, .56f, alpha);
                    core.color = new Color(1, 1, .96f, alpha);
                    float ray = alpha * (1 - Ease(.58f, .68f, t));
                    flare.color = new Color(1, .93f, .58f, ray * (.48f + pulse * .52f));
                    streak.color = new Color(1, .85f, .74f, ray);
                    float trail = launch * (1 - Ease(.705f, .84f, t));
                    for (int i = 0; i < tail.Length; ++i)
                    {
                        float weight = 1 - (float)i / tail.Length;
                        var p = PositionAt(start, Mathf.Max(.53f, t - (i + 1) * .012f));
                        var delta = head - p;
                        var segment = tail[i].rectTransform;
                        segment.anchoredPosition = (p + head) * .5f;
                        segment.sizeDelta = new Vector2(delta.magnitude * 3.7f + 24, 9 + 51 * weight);
                        segment.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
                        tail[i].color = new Color(1, .76f + .24f * weight, .62f + .35f * weight,
                            trail * Ease(0, 6, delta.magnitude) * (.63f + .37f * weight));
                        head = p;
                    }

                    // 光点从整张材料卡上散开，光球离开后逐渐缩小、熄灭。
                    for (int i = 0; i < sparks.Length; i++)
                    {
                        float life = Mathf.Clamp01(t / (.64f + i % 7 * .074f));
                        float x = Mathf.Repeat(i * .618034f, 1) - .5f;
                        float y = Mathf.Repeat(i * .414214f, 1) - .5f;
                        var spark = sparks[i];
                        spark.rectTransform.anchoredPosition = start + new Vector2(x * (310 + 46 * life),
                            y * (91 + 122 * life) + life * (97 - 73 * life));
                        spark.rectTransform.localScale = Vector3.one * (1 - life * .62f);
                        float fade = Ease(-.012f, .015f, t) * (1 - Ease(.49f, 1, life));
                        spark.color = new Color(1, .94f, .72f, fade * (.92f + .08f * Mathf.Sin(i + 13 * t)));
                    }
                }
            }

            // 材料汇聚时只触发一次环形闪光。四个亮点沿环放大并旋转，随后让位给角色和法阵。
            sealed class OfferingBurst
            {
                readonly RectTransform centre;
                readonly RawImage halo, ring, soft;
                readonly RawImage[] rays = new RawImage[2];
                readonly RawImage[] stars = new RawImage[4];
                readonly RawImage[] dust = new RawImage[16];

                // 构造函数，无返回值。page (MemoryPage) 提供光效资源，trail (Transform) 为公共光效容器。
                internal OfferingBurst(MemoryPage page, Transform trail)
                {
                    centre = Rect("MemoryFlash", trail, Impact.x, Impact.y, 0, 0);
                    halo = page.Glow(centre, "FlashCore", 640);
                    ring = page.Glow(centre, "FlashRing", 336, true);
                    soft = page.Glow(centre, "FlashHalo", 488);
                    soft.uvRect = SoftRingUv;
                    for (int i = 0; i < rays.Length; ++i)
                    {
                        rays[i] = page.Glint(centre, "FlashRay" + i, 886, true);
                        rays[i].rectTransform.localRotation = Quaternion.Euler(0, 0, 90 * i);
                    }
                    for (int i = 0; i < stars.Length; ++i)
                    {
                        var star = stars[i] = page.Glow(centre, "FlashStar" + i, 226);
                        star.rectTransform.anchoredPosition = (i < 2 ? Vector2.right : Vector2.up) * (i % 2 == 0 ? -145 : 145);
                    }
                    for (int i = 0; i < dust.Length; ++i)
                        dust[i] = page.Glint(trail, "FlashDust" + i, 131 + i % 4 * 21);
                }

                // t (float) 为确认演出秒数。返回 void，更新汇聚点各层的位置、角度与亮度。
                internal void Draw(float t)
                {
                    float a = Ease(.705f, .784f, t);
                    centre.localScale = Vector3.one * (.18f + .82f * a + .19f * Ease(.78f, 1.05f, t));
                    centre.localRotation = Quaternion.Euler(0, 0, 44 - 68 * Ease(.735f, 1.04f, t));
                    ring.color = new Color(1, .95f, .87f, a * (1 - Ease(.795f, .94f, t)));
                    soft.color = new Color(1, .74f, .49f, a * (1 - Ease(.825f, 1.05f, t)));
                    halo.color = new Color(1, .93f, .76f, a * (1 - Ease(.86f, 1.27f, t)));
                    foreach (var ray in rays)
                        ray.color = new Color(1, .93f, .88f, a * (1 - Ease(.835f, .985f, t)));
                    foreach (var star in stars)
                        star.color = new Color(1, .94f, .74f, a * (1 - Ease(.87f, 1.18f, t)));
                    for (int i = 0; i < dust.Length; ++i)
                    {
                        float life = Mathf.InverseLerp(.76f, 1.05f + i % 5 * .052f, t);
                        float angle = i * 2.4f;
                        float r = 86 + 108 * life;
                        dust[i].rectTransform.anchoredPosition = Impact + new Vector2(r * Mathf.Cos(angle),
                            r * Mathf.Sin(angle) - 91 * life * life);
                        dust[i].color = new Color(1, .91f, .63f, Mathf.Sin(life * Mathf.PI));
                    }
                }
            }

            // 无参数。返回 Task，服务端确认后播放完整演出，正常结束或取消均清除临时光层并恢复人物。
            async Task Animate()
            {
                var circle = owner.growthCircle;
                var trail = Rect("MemoryLight", root, 0, 0, 0, 0);
                var portrait = owner.trainingPortrait;
                var token = lifetime.Token;
                var gradient = footShade as RawImage;
                var originalUv = gradient ? gradient.uvRect : default;
                var originalShade = footShade ? footShade.color : default;
                try
                {
                    var targets = itemMode ? new[] { itemIcon.rectTransform } : plates.Take(Count).ToArray();
                    var flights = circle?.page ? targets.Select((target, i) =>
                        new OfferingFlight(this, Rect("Flight" + i, trail, 0, 0, 0, 0), target)).ToArray()
                        : Array.Empty<OfferingFlight>();
                    var burst = circle?.page ? new OfferingBurst(this, trail) : null;
                    owner.PlayGrowthSound("skillSuccessSound");
                    double start = Time.realtimeSinceStartupAsDouble;
                    bool rising = false, illuminated = false;
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        float t = (float)(Time.realtimeSinceStartupAsDouble - start);
                        if (trail.gameObject.activeSelf)
                        {
                            for (int i = 0; i < flights.Length; i++)
                            {
                                float age = t - i * .012f;
                                flights[i].Draw(age);
                                if (age < .055f) continue;
                                if (itemMode) itemIcon.enabled = false;
                                else if (slots[i].Root.gameObject.activeSelf) slots[i].Root.gameObject.SetActive(false);
                            }
                            burst?.Draw(t);
                            if (t >= 1.27f) trail.gameObject.SetActive(false);
                        }
                        if (t >= .31f && !rising)
                        {
                            rising = true;
                            owner.PlayMemoryRise();
                        }
                        if (t >= .79f && !illuminated)
                        {
                            illuminated = true;
                            portrait.ReplayImprintSweep();
                        }
                        float peak = Ease(.765f, 1.34f, t) * (1 - Ease(1.935f, 2.09f, t));
                        portrait.SetImprintFlash(peak);
                        // 人物下方保持底色。仅调整原有渐变，名称、材料槽和操作按钮不跟随闪白。
                        if (gradient && gradient.texture && gradient.texture.height == 1)
                            gradient.uvRect = new Rect(originalUv.x, originalUv.y, originalUv.width * (1 + 1.48f * peak), originalUv.height);
                        if (footShade) footShade.color = Color.Lerp(originalShade, Color.black, peak * .56f);
                        if (t >= 2.4f) break;
                        await Task.Yield();
                    }
                }
                finally
                {
                    portrait.SetImprintFlash(0);
                    if (gradient) gradient.uvRect = originalUv;
                    if (footShade) footShade.color = originalShade;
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
