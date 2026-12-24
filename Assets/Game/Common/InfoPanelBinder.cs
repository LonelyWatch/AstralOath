using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Common
{
    // A scene or screen owns one binder and reuses both cards.
    public sealed class InfoPanelBinder : IDisposable
    {
        private const float SkillWidth = 630f;
        private const float EffectWidth = 465f;
        // Align the painted edges inside the skill sprite's transparent shadow.
        private const float EffectSideOverlap = 36f;
        private const float EffectTopInset = 29f;
        private const float StackedCardGap = 8f;
        private readonly RectTransform container;
        private readonly Canvas canvas;
        private readonly InfoPanel main;
        private readonly List<SkillEffectPanel> effects = new List<SkillEffectPanel>();
        private readonly List<(GameText Rank, GameText Value)> upgradeRows = new List<(GameText, GameText)>();
        private Material upgradeInk;
        private readonly GameButton close;
        private readonly GraphicRaycaster raycaster;
        private GameLongPress sourceHold;
        private readonly Vector3[] corners = new Vector3[4];
        private RectTransform anchor;
        private Card currentCard;
        private IReadOnlyList<Card> currentEffects = Array.Empty<Card>();
        private Rect lastLimits, lastAnchorBounds;
        private bool opensRight;
        public bool IsOpen => container && container.gameObject.activeSelf;

        public readonly struct Card
        {
            // 构造技能说明卡。icon 为图标，title、description 为名称和说明，effectTint、effectText 控制效果卡底色和字色。
            // soul、cooldown、burnTitle、burnCost、burnDescription 为灵魂、冷却和燃烧文案，upgrades 含标题及逐档说明。
            // upgradeRank 是当前英雄已强化的档数，模板预览默认为零。构造结果为只读 Card。
            public Card(Sprite icon, string title, string description, Color? effectTint = null, Color? effectText = null,
                string soul = null, string cooldown = null, string burnTitle = null, string burnCost = null,
                string burnDescription = null, string upgrades = null, int upgradeRank = 0)
            {
                Icon = icon;
                Title = title;
                Description = description;
                EffectTint = effectTint;
                EffectText = effectText;
                Soul = soul;
                Cooldown = cooldown;
                BurnTitle = burnTitle;
                BurnCost = burnCost;
                BurnDescription = burnDescription;
                Upgrades = upgrades;
                UpgradeRank = Math.Max(0, upgradeRank);
            }

            public Sprite Icon { get; }
            public string Title { get; }
            public string Description { get; }
            public Color? EffectTint { get; }
            public Color? EffectText { get; }
            public string Soul { get; }
            public string Cooldown { get; }
            public string BurnTitle { get; }
            public string BurnCost { get; }
            public string BurnDescription { get; }
            public string Upgrades { get; }
            public int UpgradeRank { get; }

            public static Card Related(Sprite icon,string title,string description,bool isStatus,bool debuff=false)
            {
                var background = !isStatus ? new Color32(64,45,35,250) :
                    debuff ? new Color32(92,41,39,250) : new Color32(27,67,104,255);
                var text = !isStatus ? new Color32(198,156,108,255) :
                    debuff ? new Color32(255,153,146,255) : new Color32(101,190,255,255);
                return new Card(icon,title,description,background,text);
            }
        }

        public InfoPanelBinder(GameObject prefab, RectTransform parent)
        {
            UIViewRegistry.ValidatePrefab<InfoPanel>(prefab);
            canvas = parent.GetComponentInParent<Canvas>();
            container = (RectTransform)new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Battle Inspection"), typeof(RectTransform), typeof(Canvas),
                typeof(GraphicRaycaster)).transform;
            container.SetParent(parent, false);
            Stretch(container);
            var overlay = container.GetComponent<Canvas>();
            raycaster = container.GetComponent<GraphicRaycaster>();
            overlay.overrideSorting = true;
            overlay.sortingLayerID = canvas.sortingLayerID;
            overlay.sortingOrder = canvas.sortingOrder + 20;
            container.gameObject.SetActive(false);
            var surface = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Dismiss Inspection"), typeof(RectTransform), typeof(Image), typeof(GameButton));
            var surfaceRect = (RectTransform)surface.transform;
            surfaceRect.SetParent(container, false);
            Stretch(surfaceRect);
            var image = surface.GetComponent<Image>();
            image.color = Color.clear;
            image.canvasRenderer.cullTransparentMesh = false;
            close = surface.GetComponent<GameButton>();
            close.targetGraphic = image;
            close.transition = Selectable.Transition.None;
            close.onClick.AddListener(Hide);
            main = Create(prefab);
        }

        private InfoPanel Create(GameObject prefab)
        {
            var view = new InfoPanel();
            view.Attach(Object.Instantiate(prefab, container, false));
            view.Hide();
            return view;
        }

        public void Show(RectTransform source, Card content, Card? secondary = null, bool preferRight = false,
            GameLongPress hold = null)
        {
            ShowSkill(source,content,secondary.HasValue ? new[]{secondary.Value} : Array.Empty<Card>(),preferRight,hold);
        }

        public void ShowSkill(RectTransform source,Card content,IReadOnlyList<Card> related,bool preferRight=false,GameLongPress hold=null)
        {
            if (!source) return;
            if (sourceHold) sourceHold.HoldEnded -= Hide;
            sourceHold = hold;
            if (sourceHold) sourceHold.HoldEnded += Hide;
            // Keep the pointer over its original icon while this panel follows a hold.
            raycaster.enabled = !sourceHold;
            anchor = source;
            currentCard = content;
            currentEffects = content.EffectTint.HasValue ? new[]{content} : related ?? Array.Empty<Card>();
            opensRight = preferRight;
            container.SetAsLastSibling();
            container.gameObject.SetActive(true);
            Layout(SafeRect(), AnchorBounds());
        }

        private void Layout(Rect limits, Rect source)
        {
            lastLimits = limits;
            Card content = currentCard;
            while (effects.Count < currentEffects.Count)
            {
                var view=new SkillEffectPanel();
                view.Attach(Object.Instantiate(main.EffectTemplate,container,false));
                effects.Add(view);
            }
            for(int i=0;i<effects.Count;i++)
            {
                if(i<currentEffects.Count) SizeEffect(effects[i],currentEffects[i],Mathf.Min(EffectWidth,limits.width));
                else effects[i].Hide();
            }
            if(content.EffectTint.HasValue) main.Hide();
            else
            {
                float mainWidth=Mathf.Min(SkillWidth,limits.width);
                float height=limits.height*.84f;
                if(currentEffects.Count>0 && mainWidth+effects[0].Frame.sizeDelta.x-EffectSideOverlap>limits.width)
                    height=Mathf.Min(height,Mathf.Max(110f,limits.height-EffectStackHeight()-StackedCardGap));
                SizeCard(main,content,mainWidth,height);
            }
            Place(limits, source);
        }

        private float EffectStackHeight()
        {
            float height=0;
            for(int i=0;i<currentEffects.Count;i++) height+=effects[i].Frame.sizeDelta.y+(i==0?0:StackedCardGap);
            return height;
        }

        private static void SizeEffect(SkillEffectPanel view,Card card,float width)
        {
            view.Show();
            view.Background.color=card.EffectTint.GetValueOrDefault(Color.white);
            view.Icon.enabled=card.Icon;
            view.Icon.sprite=card.Icon;
            Top(view.Icon.rectTransform,22f,19f,50f,50f);
            float left=card.Icon?83f:22f;
            view.Title.text=card.Title;
            float titleHeight=Mathf.Max(36f,view.Title.GetPreferredValues(card.Title,width-left-18f,0f).y);
            Top(view.Title.rectTransform,left,25f,width-left-18f,titleHeight);
            view.Description.color=card.EffectText.GetValueOrDefault(Color.white);
            float bodyTop=Mathf.Max(card.Icon?81f:76f,25f+titleHeight+8f);
            float body=TextSection(view.Description,card.Description,bodyTop,width-42f);
            Top(view.Description.rectTransform,22f,bodyTop,width-42f,body);
            view.Frame.sizeDelta=new Vector2(width,bodyTop+body+17f);
        }

        private void Place(Rect limits, Rect source)
        {
            lastAnchorBounds = source;
            bool effect = currentCard.EffectTint.HasValue;
            Vector2 primary = (effect?effects[0].Frame:main.Frame).sizeDelta;
            if (effect)
            {
                float x = source.xMax + 70f;
                if (x + primary.x > limits.xMax) x = source.xMin - primary.x - 70f;
                effects[0].Frame.anchoredPosition = new Vector2(
                    Mathf.Clamp(x, limits.xMin, limits.xMax - primary.x),
                    Mathf.Clamp(source.center.y + 16f, limits.yMin, limits.yMax - primary.y));
                return;
            }

            bool paired = currentEffects.Count>0;
            Vector2 related=paired?new Vector2(effects[0].Frame.sizeDelta.x,EffectStackHeight()):Vector2.zero;
            bool sideBySide = paired && primary.x + related.x - EffectSideOverlap <= limits.width;
            float extraWidth = sideBySide ? related.x - EffectSideOverlap : 0f;
            float left = opensRight ? source.xMax + 12f : source.xMin - primary.x - 10f;
            float min = limits.xMin + (opensRight ? 0f : extraWidth);
            float max = limits.xMax - primary.x - (opensRight ? extraWidth : 0f);
            left = Mathf.Clamp(left, min, max);

            float stackHeight = paired && !sideBySide ? related.y + StackedCardGap : 0f;
            float above = sideBySide ? Mathf.Max(primary.y, related.y + EffectTopInset) : primary.y + stackHeight;
            float bottom = opensRight ? source.yMin - 12f : limits.yMin;
            bottom = Mathf.Clamp(bottom, limits.yMin, Mathf.Max(limits.yMin, limits.yMax - above));
            main.Frame.anchoredPosition = new Vector2(left, bottom);
            if (paired)
            {
                float px=sideBySide ? (opensRight?left+primary.x-EffectSideOverlap:left-extraWidth)
                    : Mathf.Clamp(left,limits.xMin,limits.xMax-related.x);
                float top=sideBySide ? Mathf.Clamp(bottom+primary.y-EffectTopInset,limits.yMin+related.y,limits.yMax)
                    : bottom+primary.y+StackedCardGap+related.y;
                for(int i=0;i<currentEffects.Count;i++)
                {
                    top-=effects[i].Frame.sizeDelta.y;
                    effects[i].Frame.anchoredPosition=new Vector2(px,top);
                    top-=StackedCardGap;
                }
                main.Frame.SetAsLastSibling();
            }
        }

        private Rect AnchorBounds()
        {
            anchor.GetWorldCorners(corners);
            Vector3 min = container.InverseTransformPoint(corners[0]);
            Vector3 max = container.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private void SizeCard(InfoPanel view, Card card, float width, float maximumHeight)
        {
            view.Show();
            bool effect = card.EffectTint.HasValue;
            view.Background.enabled = !effect;
            view.EffectBackground.enabled = effect;
            view.EffectBackground.color = card.EffectTint.GetValueOrDefault(Color.white);
            view.Icon.sprite = card.Icon;
            view.Icon.enabled = card.Icon;

            float inset = effect ? 22f : 70f;
            float iconSize = effect ? 42f : 123f;
            float titleLeft = card.Icon ? inset + iconSize + 14f : inset;
            Top(view.Icon.rectTransform, inset, effect ? 15f : 47f, iconSize, iconSize);
            view.Title.text = card.Title;
            view.Title.fontSize = effect ? 24f : 31f;
            Top(view.Title.rectTransform, titleLeft, effect ? 20f : 55f, width - titleLeft - inset, 39f);

            bool hasSoul = !string.IsNullOrEmpty(card.Soul);
            bool hasCooldown = !string.IsNullOrEmpty(card.Cooldown);
            view.SoulIcon.enabled = false;
            view.CooldownIcon.enabled = hasCooldown;
            view.Metadata.text = card.Soul;
            view.Cooldown.text = card.Cooldown;
            view.Metadata.gameObject.SetActive(hasSoul);
            view.Cooldown.gameObject.SetActive(hasCooldown);
            float bodyWidth = Mathf.Max(1f, width - inset * 2f);
            float metaAvailable = Mathf.Max(1f, width - titleLeft - inset);
            view.Metadata.fontSize = view.Cooldown.fontSize = 24.5f;
            float soulWidth = hasSoul ? Mathf.Min(view.Metadata.GetPreferredValues().x + 3f, metaAvailable * .48f) : 0f;
            Top(view.Metadata.rectTransform, titleLeft, 121f, soulWidth, 35f);
            float cooldownLeft = titleLeft + (hasSoul ? 10f + soulWidth : 0f);
            float cooldownWidth = hasCooldown
                ? Mathf.Clamp(view.Cooldown.GetPreferredValues().x + 3f, 1f, Mathf.Max(1f, width - inset - cooldownLeft - 29f))
                : 0f;
            Top(view.Cooldown.rectTransform, cooldownLeft, 121f, cooldownWidth, 35f);
            Top(view.CooldownIcon.rectTransform, cooldownLeft + cooldownWidth + 3f, 119f, 26f, 29f);

            float heading = effect ? (card.Icon ? 64f : 60f) : 178f;
            view.Description.fontSize = 26.5f;
            view.Description.color = card.EffectText ?? new Color32(136, 136, 136, 255);
            float bottom = TextSection(view.Description, card.Description, 0f, bodyWidth);
            bool hasBurn = !string.IsNullOrEmpty(card.BurnDescription);
            view.BurnDivider.enabled = hasBurn;
            view.BurnIcon.enabled = hasBurn;
            view.BurnTitle.gameObject.SetActive(hasBurn);
            view.BurnCost.gameObject.SetActive(hasBurn);
            view.BurnDescription.gameObject.SetActive(hasBurn);
            if (hasBurn)
            {
                bottom += 18f;
                Top(view.BurnDivider.rectTransform, 0f, bottom, bodyWidth, 10f);
                bottom += 20f;
                view.BurnTitle.text = card.BurnTitle;
                view.BurnCost.text = card.BurnCost;
                Top(view.BurnTitle.rectTransform, 0f, bottom, bodyWidth * .5f, 32f);
                Top(view.BurnCost.rectTransform, bodyWidth * .5f, bottom, bodyWidth * .5f - 26f, 32f);
                Top(view.BurnIcon.rectTransform, bodyWidth - 21f, bottom - 2f, 21f, 29f);
                bottom += 36f;
                bottom += TextSection(view.BurnDescription, card.BurnDescription, bottom, bodyWidth);
            }
            bool hasUpgrades = !string.IsNullOrEmpty(card.Upgrades);
            view.UpgradeDivider.enabled = hasUpgrades;
            view.Upgrades.gameObject.SetActive(hasUpgrades);
            if (hasUpgrades)
            {
                bottom += 13f;
                Top(view.UpgradeDivider.rectTransform, 0f, bottom, bodyWidth, 10f);
                bottom += 21f;
                var lines=card.Upgrades.Split('\n');
                bottom += TextSection(view.Upgrades, lines[0], bottom, bodyWidth)+4f;
                for(int i=1;i<lines.Length;i++)
                {
                    if(upgradeRows.Count<i)
                    {
                        var rank=Object.Instantiate(view.RankPrototype,view.Scroll.content);
                        var value=Object.Instantiate(view.ValuePrototype,view.Scroll.content);
                        rank.name=global::AstralOath.Client.Core.NodeLabel.Format("Upgrade rank "+i);
                        value.name=global::AstralOath.Client.Core.NodeLabel.Format("Upgrade effect "+i);
                        // 原始技能面板数字使用与正文相同的 Daum 字体。仅给本面板的强化行加细暗边。
                        if (!upgradeInk)
                        {
                            upgradeInk = new Material(rank.fontSharedMaterial) { name = "SkillUpgradeInk", hideFlags = HideFlags.DontSave };
                            upgradeInk.EnableKeyword("OUTLINE_ON");
                            upgradeInk.SetFloat("_FaceDilate", .14f);
                            upgradeInk.SetColor("_OutlineColor", new Color32(0, 0, 0, 192));
                            upgradeInk.SetFloat("_OutlineWidth", .14f);
                            if (view.Upgrades.font == rank.font) view.Upgrades.fontSharedMaterial = upgradeInk;
                        }
                        rank.fontSize = 25f;
                        rank.fontSharedMaterial = upgradeInk;
                        if (value.font == rank.font) value.fontSharedMaterial = upgradeInk;
                        upgradeRows.Add((rank,value));
                    }
                    var row=upgradeRows[i-1];
                    bool enabled = i <= card.UpgradeRank;
                    var inactive = new Color32(136,136,136,255);
                    row.Rank.color = enabled ? new Color32(255,126,0,255) : inactive;
                    row.Value.color = enabled ? new Color32(237,235,227,255) : inactive;
                    int split=lines[i].IndexOf(' ');
                    row.Rank.text=split<0?string.Empty:lines[i].Substring(0,split);
                    row.Value.text=split<0?lines[i]:lines[i].Substring(split).TrimStart();
                    row.Rank.gameObject.SetActive(true);
                    row.Value.gameObject.SetActive(true);
                    float rowHeight=Mathf.Max(35f,row.Value.GetPreferredValues(row.Value.text,bodyWidth-56f,0f).y+3f);
                    Top(row.Rank.rectTransform,0,bottom,53f,rowHeight);
                    Top(row.Value.rectTransform,56f,bottom,bodyWidth-56f,rowHeight);
                    bottom+=rowHeight;
                }
                HideUpgradeRows(lines.Length-1);
            }
            else HideUpgradeRows(0);

            float padding = effect ? 18f : 64f;
            float height = Mathf.Min(maximumHeight, heading + bottom + padding);
            view.Frame.sizeDelta = new Vector2(width, height);
            var scroll = (RectTransform)view.Scroll.transform;
            scroll.offsetMin = new Vector2(inset, padding);
            scroll.offsetMax = new Vector2(-inset, -heading);
            view.Scroll.content.sizeDelta = new Vector2(0f, Mathf.Max(bottom, height - heading - padding));
            view.Scroll.content.anchoredPosition = Vector2.zero;
            view.Scroll.StopMovement();
        }

        private void HideUpgradeRows(int keep)
        {
            for(int i=keep;i<upgradeRows.Count;i++)
            {
                upgradeRows[i].Rank.gameObject.SetActive(false);
                upgradeRows[i].Value.gameObject.SetActive(false);
            }
        }

        private static float TextSection(GameText label, string text, float top, float width)
        {
            label.text = text;
            float height = Mathf.Max(label.fontSize, label.GetPreferredValues(text, width, 0f).y + 4f);
            Top(label.rectTransform, 0f, top, width, height);
            return height;
        }

        private static void Top(RectTransform rect, float x, float top, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(x, -top);
            rect.sizeDelta = new Vector2(Mathf.Max(1f, width), height);
        }

        private Rect SafeRect()
        {
            Rect available = container.rect;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Rect safe = camera && camera.targetTexture ? camera.pixelRect : Screen.safeArea;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(container, safe.min, camera, out var lo) &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(container, safe.max, camera, out var hi))
            {
                available = Rect.MinMaxRect(Mathf.Max(available.xMin, lo.x), Mathf.Max(available.yMin, lo.y),
                    Mathf.Min(available.xMax, hi.x), Mathf.Min(available.yMax, hi.y));
            }
            return Rect.MinMaxRect(available.xMin + 16f, available.yMin + 12f, available.xMax - 16f, available.yMax - 12f);
        }

        public void Tick()
        {
            if (!IsOpen) return;
            if (!anchor || !anchor.gameObject.activeInHierarchy || !IsAnchorVisible())
            {
                Hide();
                return;
            }
            Rect limits = SafeRect();
            Rect source = AnchorBounds();
            if (lastLimits != limits) Layout(limits, source);
            else if ((source.position - lastAnchorBounds.position).sqrMagnitude > .25f ||
                (source.size - lastAnchorBounds.size).sqrMagnitude > .25f)
                Place(limits, source);
        }

        private bool IsAnchorVisible() => !anchor.TryGetComponent<Graphic>(out var graphic) || graphic.isActiveAndEnabled;

        public void Hide()
        {
            if (sourceHold) sourceHold.HoldEnded -= Hide;
            sourceHold = null;
            anchor = null;
            currentCard = default;
            currentEffects = Array.Empty<Card>();
            if (container) container.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            Hide();
            if (upgradeInk)
            {
                if (Application.isPlaying) Object.Destroy(upgradeInk);
                else Object.DestroyImmediate(upgradeInk);
                upgradeInk = null;
            }
            if (!container) return;
            close.onClick.RemoveListener(Hide);
            container.SetParent(null, false);
            if (Application.isPlaying) Object.Destroy(container.gameObject);
            else Object.DestroyImmediate(container.gameObject);
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
