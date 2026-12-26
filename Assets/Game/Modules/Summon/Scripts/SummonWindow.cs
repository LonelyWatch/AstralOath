using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Summon
{
    public sealed class SummonWindow : UIBaseView
    {
        public const string Address = "summon/window";
        public override string PrefabPath => Address;

        internal static readonly string[] ButtonKeys =
        {
            "inspectFeatured", "inspectArtifact", "settings", "previewToggle", "settingsClose", "back", "help", "covenant", "iseria", "single", "ten", "free", "epic", "info", "wish", "storage",
            "recovery", "confirmYes", "confirmNo", "infoClose", "wishHero", "wishArtifact", "wishSave",
            "wishDismiss", "wishInfo", "wishFilter", "wishRecommend", "wishClose", "wishUnowned", "storageClose", "resultClose", "resultAgain", "skip", "next"
        };

        internal static readonly string[] LabelKeys =
        {
            "title", "balance", "transmitBalance", "moonBalance", "mysticBalance", "skyBalance", "singlePrice", "tenPrice", "bannerTitle", "featuredHero", "featuredHeroShadow", "featuredArtifact", "pity", "eventCountdown", "status",
            "singleLabel", "tenLabel", "freeLabel", "confirmTitle", "confirmPrompt", "confirmBody", "confirmHeroName", "confirmHeroPity", "confirmCost", "confirmCurrency", "infoTitle", "wishTitle",
            "storageTitle", "resultTitle", "resultGuarantee", "resultPickup", "wishCount", "wishButtonLabel", "skipLabel", "nextLabel", "revealName", "revealStars", "revealLabel"
        };

        internal static readonly string[] PanelKeys =
            { "settingsPanel", "confirmPanel", "infoPanel", "wishPanel", "storagePanel", "resultPanel", "revealPanel" };

        private static readonly string[] ListKeys = { "infoItems", "wishItems", "wishSelectedItems", "wishSelectedHeroes", "wishSelectedArtifacts", "storageItems", "resultItems", "wishPortraitStrip", "wishCaptionStrip" };
        private static readonly string[] ImageKeys = { "artifactArt", "artifactEmblem", "artifactRole", "revealArt", "singleCoin", "tenCoin", "confirmCoin", "confirmFrame", "confirmHeroPortrait", "featuredElement", "featuredRole", "raviBanner", "raviBackdrop" };

        internal GameButton Button(string key) => Bindings.Require<GameButton>(key);
        internal GameText Text(string key) => Bindings.Require<GameText>(key);
        internal GameObject Panel(string key) => Bindings.Require<GameObject>(key);
        internal RectTransform Items(string key) => Bindings.Require<RectTransform>(key);
        internal Image Image(string key) => Bindings.Require<Image>(key);
        internal CanvasGroup Group(string key) => Bindings.Require<CanvasGroup>(key);
        internal RawImage Raw(string key) => Bindings.Require<RawImage>(key);
        internal RawImage Effects => Raw("effectCanvas");
        // button 是页签，selected、unowned、moon 为选中、尚未获得和神秘池状态。
        // scene 为人物下方的场景（完整横幅传空），origin 为预制原点。返回待绑定的海报图层。
        internal Image PickupPoster(GameButton button, bool selected, bool unowned, bool moon, Sprite scene, Vector2 origin)
        {
            button.transform.localScale = Vector3.one * (selected ? 1.1f : 1f);
            var mask = button.transform.GetChild(1);
            button.transform.GetChild(0).gameObject.SetActive(selected);
            var background = mask.GetChild(0).GetComponent<Image>();
            bool ordinary = scene && !moon;
            background.gameObject.SetActive(scene);
            if (scene) background.sprite = scene;
            background.raycastTarget = false;
            background.rectTransform.localScale = ordinary
                ? new Vector3(1.05f, Mathf.Max(1f, 2.15f * scene.rect.height / scene.rect.width), 1f)
                : Vector3.one;
            background.color = selected ? Color.white : new Color32(160, 160, 160, 255);
            var portrait = mask.GetChild(1).GetComponent<Image>();
            portrait.preserveAspect = scene;
            portrait.rectTransform.anchoredPosition = origin + (ordinary
                ? Vector2.right * (((RectTransform)mask).rect.width * .155f) : Vector2.zero);
            portrait.rectTransform.localScale = Vector3.one * (moon ? 1.32f : ordinary ? .94f : 1f);
            mask.GetChild(2).gameObject.SetActive(unowned);
            return portrait;
        }

        private ScrollRect bannerScroll;
        private RectTransform lastTab, selectedTab;
        internal Vector2 BannerPitch { get; private set; }

        // scope 为 BindingScope，关闭召唤页时还原两个原始页签。返回 void，在顶栏以下创建整列滚动区。
        internal void BindBannerScroll(AstralOath.Client.Core.BindingScope scope)
        {
            var first = (RectTransform)Button("iseria").transform;
            var normal = (RectTransform)Button("covenant").transform;
            var position = first.anchoredPosition;
            var normalPosition = normal.anchoredPosition;
            var rule = (RectTransform)Button("help").transform.parent.Find("NativeTopBarRule");
            var viewport = new GameObject(AstralOath.Client.Core.NodeLabel.Format("Pickup viewport"),
                typeof(RectTransform), typeof(Image), typeof(ScrollRect)).GetComponent<RectTransform>();
            viewport.SetParent(first.parent, false);
            viewport.SetSiblingIndex(first.GetSiblingIndex());
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = viewport.pivot = Vector2.up;
            viewport.anchoredPosition = new Vector2(0, rule.anchoredPosition.y);
            viewport.sizeDelta = new Vector2(position.x + first.rect.width * 1.12f, rule.anchoredPosition.y);
            // 留白和页签间距也可起滑。左侧留出限定角标的空间，保留原按钮的裁剪和点击范围。
            var hit = viewport.GetComponent<Image>();
            hit.color = Color.clear;
            hit.raycastTarget = true;
            // 窄屏仅裁掉工具按钮背后的画面，手势范围保持贯通整列。
            var clip = new GameObject("BannerClip", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            clip.SetParent(viewport, false);
            clip.anchorMin = Vector2.zero;
            clip.anchorMax = Vector2.one;
            clip.sizeDelta = Vector2.zero;
            var content = new GameObject(AstralOath.Client.Core.NodeLabel.Format("Pickup content"),
                typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(clip, false);
            content.pivot = content.anchorMin = Vector2.up;
            content.anchorMax = Vector2.one;
            content.anchoredPosition = Vector2.zero;
            bannerScroll = viewport.GetComponent<ScrollRect>();
            bannerScroll.content = content;
            bannerScroll.viewport = viewport;
            bannerScroll.horizontal = false;
            bannerScroll.movementType = ScrollRect.MovementType.Clamped;
            bannerScroll.scrollSensitivity = -BannerPitch.y * .5f;
            first.SetParent(content, false);
            first.anchoredPosition = position - viewport.anchoredPosition;
            normal.SetParent(content, false);
            scope.Add(() =>
            {
                lastTab = selectedTab = null;
                bannerScroll = null;
                if (!viewport) return;
                first.SetParent(viewport.parent, false);
                first.SetSiblingIndex(viewport.GetSiblingIndex());
                first.anchoredPosition = position;
                normal.SetParent(viewport.parent, false);
                normal.SetSiblingIndex(viewport.GetSiblingIndex());
                normal.anchoredPosition = normalPosition;
                viewport.gameObject.SetActive(false);
                Object.Destroy(viewport.gameObject);
            });
        }

        // last、selected 为 RectTransform，分别指最后一项和当前选中项。resized 为 bool，指示视口尺寸变化。
        // 返回 void，刷新滚动范围，重排时确保选中项仍可见，普通刷新不打断用户浏览。
        internal void LayoutBannerScroll(RectTransform last, RectTransform selected, bool resized = false)
        {
            if (!bannerScroll) return;
            var viewport = bannerScroll.viewport;
            var content = bannerScroll.content;
            var info = (RectTransform)Button("info").transform;
            // 窄屏下工具按钮会移入左栏，留出尾部空白让最后一个卡池能滑到工具按钮上方。
            float footer = info.anchoredPosition.x < viewport.rect.width
                ? info.anchoredPosition.y + info.rect.height * info.localScale.y : 0f;
            float bottom = last.rect.height * .6f;
            float height = -last.anchoredPosition.y + bottom + footer;
            if (!resized && lastTab == last && selectedTab == selected && Mathf.Approximately(height, content.rect.height)) return;
            lastTab = last;
            selectedTab = selected;
            bannerScroll.StopMovement();
            var clip = (RectTransform)content.parent;
            // 选中时横幅放大到 1.1 倍。向左扩出半枚限定角标，反向补偿内容，避免挪动页签或手势区。
            const float badgeMargin = 36f;
            clip.offsetMin = new Vector2(-badgeMargin, footer);
            content.sizeDelta = new Vector2(-badgeMargin, height);
            float offset = content.anchoredPosition.y;
            if (selected)
            {
                float center = -selected.anchoredPosition.y;
                offset = Mathf.Clamp(offset, center + bottom + footer - viewport.rect.height,
                    center + ((RectTransform)Button("iseria").transform).anchoredPosition.y);
            }
            content.anchoredPosition = new Vector2(badgeMargin, Mathf.Clamp(offset, 0, Mathf.Max(0, height - viewport.rect.height)));
        }

        private const float PickupCaptionY = -2.15997219f;
        private Sprite pickupTag;
        private bool moonVisible;
        internal BindingMap MoonAvatar(string suffix) => Bindings.Require<BindingMap>("moonAvatar" + suffix);

        private GameText fiveHint, fourHint;

        internal void ShowChoiceHint(bool four, string message)
        {
            ref GameText hint = ref (four ? ref fourHint : ref fiveHint);
            if (!hint && message == null) return;
            if (!hint)
            {
                var name = Text(four ? "moonName2" : "moonName");
                var background = Object.Instantiate(Button("single").transform.GetChild(0).GetComponent<Image>(),
                    name.transform.parent, false);
                background.name = "ChoiceBackground";
                background.rectTransform.anchoredPosition = new Vector2(0, 119);
                background.rectTransform.sizeDelta = new Vector2(198, 45);
                background.raycastTarget = false;
                hint = Object.Instantiate(name, background.transform, false);
                hint.name = "ChoiceHint";
                hint.rectTransform.anchoredPosition = Vector2.zero;
                hint.rectTransform.sizeDelta = new Vector2(194, 42);
                hint.fontSizeMax = 24;
                hint.color = new Color32(255, 231, 151, 255);
                hint.raycastTarget = false;
            }
            hint.text = message;
            hint.transform.parent.gameObject.SetActive(message != null);
        }

        internal void ShowMoon(bool visible, bool pair)
        {
            moonVisible = visible;
            Panel("moonPanel").SetActive(visible);
            Panel("moonDivider").SetActive(pair);
            Group("moonSlot2").gameObject.SetActive(pair);
            var first = (RectTransform)Group("moonSlot").transform;
            first.anchoredPosition = new Vector2(pair ? -590f : -408f, first.anchoredPosition.y);
            CoverMoonBackdrop();
            var tag = Text("bannerTitle").transform.parent.GetComponent<Image>();
            if (!pickupTag) pickupTag = tag.sprite;
            tag.sprite = visible ? Image("moonTag").sprite : pickupTag;
            PositionPickupCaption();
        }

        private void CoverMoonBackdrop()
        {
            if (!moonVisible) return;
            var image = Raw("featuredBackdropImage");
            if (!image.texture || image.texture != Image("moonBackdrop").sprite.texture) return;
            var area = image.rectTransform.rect;
            if (area.width <= 0 || area.height <= 0) return;
            float ratio = area.width * image.texture.height / (area.height * image.texture.width);
            float w = Mathf.Min(ratio, 1), h = Mathf.Min(1 / ratio, 1);
            image.uvRect = new Rect((1 - w) * .5f, (1 - h) * .5f, w, h);
        }

        // The atlas importer verifies the linear ring_2 keys against gacha_special_ceiling_select.scsp.
        private static float MoonRotation(float t)
        {
            if (t < .3333f) return Mathf.Lerp(0, 90, t / .3333f);
            if (t < .6666f) return Mathf.Lerp(90, 190, (t - .3333f) / .3333f);
            if (t < 1f) return Mathf.Lerp(190, 270, (t - .6666f) / .3334f);
            return Mathf.Lerp(270, 360, (t - 1f) / .3333f);
        }

        // 无参数，返回 void。让分类、英雄名与星级避开侧栏，保留宽屏原位。
        private void PositionPickupCaption()
        {
            var caption = (RectTransform)Text("featuredHero").transform.parent;
            var area = ((RectTransform)caption.parent).rect;
            float minimum = moonVisible ? 340f : 0f;
            if (bannerScroll && selectedTab)
            {
                // 顶部的选中页签只能向上滑，未触及标题高度时无需为放大效果额外让位。
                float lowerEdge = -bannerScroll.viewport.anchoredPosition.y - selectedTab.anchoredPosition.y
                    + selectedTab.rect.height * selectedTab.localScale.y * .5f;
                float scale = lowerEdge >= area.height * .5f ? selectedTab.localScale.x : 1f;
                var tag = (RectTransform)Text("bannerTitle").transform.parent;
                float inset = caption.InverseTransformPoint(tag.TransformPoint(tag.rect.min)).x;
                minimum = Mathf.Max(minimum, selectedTab.anchoredPosition.x + selectedTab.rect.width * scale - inset + 1f);
            }
            float x = Mathf.Max(area.width * -.332f, minimum - area.width * .5f);
            caption.anchoredPosition = new Vector2(x, moonVisible ? -170f : PickupCaptionY);
        }

        internal void LayoutRates(bool pickup, string noteCaption, bool ratesFirst = false)
        {
            Panel("infoPickup").SetActive(pickup);
            var rates = (RectTransform)Button("infoRatesTab").transform;
            var notes = (RectTransform)Button("infoNotesTab").transform;
            Button("infoNotesTab").GetComponentInChildren<GameText>(true).text = noteCaption;
            var a = rates.anchoredPosition;
            var b = notes.anchoredPosition;
            if ((pickup || ratesFirst) != (a.x < b.x))
            {
                rates.anchoredPosition = b;
                notes.anchoredPosition = a;
            }
            var offset = pickup ? -((RectTransform)Panel("infoPickup").transform).rect.height : 0;
            foreach (string key in new[] { "infoHeroTotal", "infoArtifactTotal" })
            {
                var column = (RectTransform)Text(key).transform.parent;
                column.anchoredPosition = new Vector2(column.anchoredPosition.x, offset);
            }
        }

        internal void SetFeaturedGrade(int stars)
        {
            var badges = Panel("featuredBadges").transform;
            // Existing banner prefab stores five original star images after the two role badges.
            for (int index = 0; index < 5; index++)
                badges.GetChild(index + 2).gameObject.SetActive(index < stars);
        }

        internal AudioSource FeaturedSkillAudio => Bindings.Require<AudioSource>("featuredSkillAudio");
        internal Sprite Coin(bool epic) => Image(epic ? "epicCoin" : "normalCoin").sprite;

        /// <summary>从本页预制体读取通用物品底框，无需在点击确认时另外加载资源。</summary>
        /// <param name="id">string，通用物品编号。</param>
        /// <returns>Sprite，对应物品品质的底图。</returns>
        internal Sprite CurrencyFrame(string id) => ItemFrames.Resolve(Bindings, id);

        internal void LayoutSingle(bool bonus, bool singleOnly)
        {
            var price = Text("singlePrice").rectTransform;
            price.sizeDelta = new Vector2(bonus ? 128f : 72f, price.sizeDelta.y);
            var single = (RectTransform)Button("single").transform;
            var batch = (RectTransform)Button("ten").transform;
            single.anchoredPosition = singleOnly ? batch.anchoredPosition :
                new Vector2(batch.anchoredPosition.x - 385.5f, batch.anchoredPosition.y);
        }

        internal void LayoutConfirmation(bool featured, bool bonus = false)
        {
            const float scale = 1080f / 720f;
            var panel = (RectTransform)Panel("confirmHeroRow").transform.parent;
            panel.sizeDelta = new Vector2(0f, (bonus ? 284f : featured ? 571f : 498f) * scale);
            panel.anchoredPosition = new Vector2(0f, (featured ? 0f : 16f) * scale);
            foreach (string key in new[] { "confirmNo", "confirmYes" })
            {
                var rect = (RectTransform)Button(key).transform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, (featured ? 57f : 48f) * scale);
            }
            var price = Items("confirmPriceRow");
            price.gameObject.SetActive(!bonus);
            price.anchoredPosition = (featured ? new Vector2(0, -356) : new Vector2(124, -266)) * scale;
            Panel("confirmPriceDivider").SetActive(featured);
            var caption = Items("confirmCurrencyCaption");
            const float currencyCenter=500f*(.254f+.735f*.5f-.5f);
            caption.anchoredPosition = new Vector2(currencyCenter+(featured ? 0f : -26f), -3f) * scale;
            var owned = Text("confirmBody");
            var ownedBox = (RectTransform)owned.transform.parent;
            ownedBox.anchoredPosition = (featured ? new Vector2(125, -76) : new Vector2(-124, -132)) * scale;
            owned.alignment = featured ? TMPro.TextAlignmentOptions.MidlineLeft : TMPro.TextAlignmentOptions.Center;
        }
        internal AudioSource Audio => Bindings.Require<AudioSource>("audio");
        internal AudioSource Music => Bindings.Require<AudioSource>("music");
        internal GameObject WishTemplate => Bindings.Require<GameObject>("wishTemplate");
        internal GameObject RowTemplate => Bindings.Require<GameObject>("rowTemplate");

        private void FitWishPortraits(RectTransform stage, AstralOath.Client.Core.BindingScope owner)
        {
            // The seven slanted slots have different face anchors. Fit their rotated
            // upper corners inside the stage, leaving the account controls clear.
            float ceiling = stage.rect.yMax - stage.rect.height * (66f / 720f);
            var corners = new Vector3[4];
            for (int i = 0; i < 7; i++)
            {
                var frame = Raw("wishHero" + i).rectTransform;
                frame.GetWorldCorners(corners);
                float top = Mathf.Max(stage.InverseTransformPoint(corners[1]).y,
                    stage.InverseTransformPoint(corners[2]).y);
                if (top <= ceiling) continue;
                float face = stage.InverseTransformPoint(frame.position).y;
                var position = frame.anchoredPosition;
                var scale = frame.localScale;
                // Preserve the face pivot as far as possible. Tall slots travel down
                // their own slant instead of allowing the figure to become too small.
                float fit = Mathf.Clamp((ceiling - face) / (top - face), .90f, 1f);
                frame.localScale = new Vector3(scale.x * fit, scale.y * fit, scale.z);
                float excess = face + (top - face) * fit - ceiling;
                float rise = stage.InverseTransformVector(frame.parent.TransformVector(Vector3.up)).y;
                if (excess > 0f && rise > 0f) frame.anchoredPosition = position - Vector2.up * (excess / rise);
                owner.Add(() =>
                {
                    if (!frame) return;
                    frame.anchoredPosition = position;
                    frame.localScale = scale;
                });
            }
        }

        // scope 为 BindingScope，管理自适应布局的订阅。返回 void，按可见画布尺寸刷新页面内容。
        internal void BindCardLayout(AstralOath.Client.Core.BindingScope scope)
        {
            // 在任何移位之前记录预制间距，静态测量和动态滚动使用同一份布局。
            BannerPitch = ((RectTransform)Button("covenant").transform).anchoredPosition
                - ((RectTransform)Button("iseria").transform).anchoredPosition;
            scope.Add(() =>
            {
                if (fiveHint) Object.Destroy(fiveHint.transform.parent.gameObject);
                if (fourHint) Object.Destroy(fourHint.transform.parent.gameObject);
                fiveHint = fourHint = null;
            });
            var poster = Raw("upPortrait").GetComponent<AspectRatioFitter>();
            float authoredAspect = poster.aspectRatio;
            scope.Add(() => { if (poster) poster.aspectRatio = authoredAspect; });
            var wishDialog = (RectTransform)Text("wishTitle").transform.parent;
            var results = Items("resultItems");
            var portraits = Items("wishPortraitStrip");
            var captions = Items("wishCaptionStrip");
            FitWishPortraits(portraits, scope);

            var infoSheet = Items("infoSheet");
            var viewport = (RectTransform)Root.transform;
            Vector2 lastSize = Vector2.zero;
            var firstSpin = Items("moonSpin");
            var secondSpin = Items("moonSpin2");
            var offer = Group("featuredOfferLayer");
            var panel = Panel("moonPanel");
            var left = Group("moonSlot");
            var right = Group("moonSlot2");
            int lastFrame = -1;
            void Resize()
            {
                if (moonVisible && panel.activeInHierarchy)
                {
                    bool visible = offer.alpha > .01f;
                    if (left.interactable != visible)
                    {
                        left.interactable = right.interactable = visible;
                        left.blocksRaycasts = right.blocksRaycasts = visible;
                    }
                    if (visible && lastFrame != Time.frameCount)
                    {
                        lastFrame = Time.frameCount;
                        var selected = firstSpin.gameObject.activeInHierarchy ? firstSpin : secondSpin;
                        selected.localRotation = Quaternion.Euler(0, 0, MoonRotation((float)(Time.unscaledTimeAsDouble % 1.3333d)));
                    }
                }
                Vector2 size = viewport.rect.size;
                if (size == lastSize || size.x <= 0f || size.y <= 0f) return;
                lastSize = size;
                LayoutTail(Bindings, authoredAspect);
                if (lastTab) LayoutBannerScroll(lastTab, selectedTab, resized: true);
                PositionPickupCaption();
                CoverMoonBackdrop();
                float sheetScale = Mathf.Min(size.x / (infoSheet.sizeDelta.x + 24f), size.y / 1080f);
                infoSheet.localScale = new Vector3(sheetScale, sheetScale, 1f);
                // gacha_wish and gacha_summary use a centred 1280 × 720 stage.
                // The result template includes empty margins from a wider authoring
                // viewport. Fitting those margins reduced both rosters by 13% at 16:9.
                float scale = Mathf.Min(size.x / captions.sizeDelta.x, size.y / captions.sizeDelta.y);
                portraits.localScale = captions.localScale = results.localScale = new Vector3(scale, scale, 1f);
                float dialogScale = Mathf.Min(size.x / results.sizeDelta.x, size.y / results.sizeDelta.y);
                wishDialog.localScale = new Vector3(dialogScale, dialogScale, 1f);
            }
            Resize();
            Canvas.preWillRenderCanvases += Resize;
            scope.Add(() => Canvas.preWillRenderCanvases -= Resize);
        }

        // Responsive regions share the existing View resize lifecycle; authored nodes keep
        // standard point anchors. Fonts, aspect fitters and the original hierarchy stay owned here.
        internal static void LayoutTail(BindingMap map, float authoredAspect)
        {
            RectTransform R(string key)
            {
                var value=map.Require<UnityEngine.Object>(key);
                return (RectTransform)(value is GameObject go?go.transform:((Component)value).transform);
            }
            void Box(RectTransform rect,float width,float height,float x,float y)
            {
                rect.anchorMin=rect.anchorMax=Vector2.one*.5f;
                rect.sizeDelta=new Vector2(width,height);
                rect.anchoredPosition=new Vector2(x,y);
            }
            void Label(RectTransform button)
            {
                var label=button.GetComponentInChildren<GameText>(true).rectTransform;
                Box(label,button.rect.width*.92f,button.rect.height*.91f,0,0);
            }
            var title=R("title");var header=(RectTransform)title.parent;
            float headerWidth=header.rect.width;
            Box(title,headerWidth*.13f,74.51996f,headerWidth*-.383f,488.699951f);
            // Keep the help glyph aligned with the back arrow, even on a tall display.
            Box(R("help"),88,88,-headerWidth*.5f+298f,490f);
            var status=R("status");float pageWidth=((RectTransform)status.parent).rect.width;
            Box(status,pageWidth*.59f,59.4000244f,pageWidth*-.035f,-284.58f);

            // Preserve the gap between the utility row and the two right-anchored draw buttons.
            // Their original combined extent is 913.5 + 792, before adding the gap.
            float left = Mathf.Min(375, pageWidth - 792 - 24 - 538.5f);
            float spacing = Mathf.Clamp((left + 538.5f - 18) / 538.5f, .65f, 1f);
            void Utility(string key, float offset)
            {
                var rect = R(key);
                rect.anchoredPosition = new Vector2(Mathf.Max(18, left) + offset * spacing, 28.5f);
                rect.localScale = Vector3.one * spacing;
            }
            Utility("info", 0);
            Utility("storage", 138);
            Utility("settings", 280.5f);
            Utility("epic", 424.5f);

            var settingsTitle=R("settingsTitle");var settings=(RectTransform)settingsTitle.parent;
            float windowWidth=((RectTransform)settings.parent).rect.width;
            Box(settings,1336,748,0,-7);
            settings.localScale=Vector3.one*Mathf.Min(1f, (windowWidth - 32f) / 1336f);
            Box(settingsTitle,1090,70,0,331);
            Box((RectTransform)settings.GetChild(settingsTitle.GetSiblingIndex()+1),1248,11,0,293);
            var settingsClose=R("settingsClose");Box(settingsClose,532,65,0,-490);Label(settingsClose);

            var storageTitle=R("storageTitle");var storage=(RectTransform)storageTitle.parent;
            const float px=1080f/1320f;
            Box(storage,1746*px,1022*px,-15*px,7*px);
            float fit=Mathf.Min(1, (windowWidth-32)/storage.rect.width);
            storage.localScale=new Vector3(fit,fit,1);
            Box(storageTitle,505*px,90*px,-555*px,435*px);
            map.Require<GameText>("storageTitle").alignment=TMPro.TextAlignmentOptions.MidlineLeft;
            var scroll=R("storageItems").GetComponentInParent<ScrollRect>(true);
            Box((RectTransform)scroll.transform,994*px,749*px,-328*px,-103*px);
            var storageClose=R("storageClose");
            Box(storageClose,245,64,0,-500);
            Box(storageClose.GetComponentInChildren<GameText>(true).rectTransform,167,54,38,0);

            var resultTitle=R("resultTitle");float resultWidth=((RectTransform)resultTitle.parent).rect.width;
            Box(resultTitle,resultWidth*.5f,89.63995f,resultWidth*-.229f,468.180023f);
            Box((RectTransform)resultTitle.parent.GetChild(resultTitle.GetSiblingIndex()+1),resultWidth*.19f,68.03992f,resultWidth*-.384f,378.539978f);
            var wish=(RectTransform)R("wishTitle").parent;
            Box(wish,1696.464f,960.12f,((RectTransform)wish.parent).rect.width*-.0005f,24.2999763f);

            var portrait=R("upPortrait");float posterWidth=((RectTransform)portrait.parent).rect.width;
            float offset=posterWidth*-.084f;
            // 相机跟随画布宽高比。用原始宽高比作下限，旋转后也可缩回，头部位置和身高不变。
            var fitter=portrait.GetComponent<AspectRatioFitter>();
            fitter.aspectRatio=Mathf.Max(authoredAspect,(posterWidth+2f*Mathf.Abs(offset)+2f)/1701f);
            Box(portrait,1701*fitter.aspectRatio,1701,offset,-310.500031f);
            var caption=(RectTransform)R("featuredHero").parent;
            Box(caption,459,210,posterWidth*-.332f,PickupCaptionY);
            var artifact=R("artifactFrame");
            Box(artifact,408.24f,645.839966f,((RectTransform)artifact.parent).rect.width*.482f,63.7200012f);

            var skip=R("skip");float revealWidth=((RectTransform)skip.parent).rect.width;
            Box(skip,revealWidth*.083f,84.23987f,revealWidth*.4485f,484.919983f);
            Box(R("skipLabel"),skip.rect.width*.65f,84.23987f,skip.rect.width*-.175f,0);
            Box((RectTransform)skip.GetChild(1),skip.rect.width*.2f,40.4351349f,skip.rect.width*.28f,0);
            var art=R("revealArt");Box(art,revealWidth*.435f,885.6f,revealWidth*.2705f,27.0000267f);
            Box(R("revealHero"),1673.78394f,1673.78394f,art.rect.width*.145f,-154.97998f);
            var speaker=R("revealSpeaker");float speechWidth=((RectTransform)speaker.parent).rect.width;
            Box(speaker,speechWidth*.7f,105.753586f,0,112.36319f);
            var quote=R("revealQuote");Box(quote,speechWidth*.74f,161.9352f,0,-21.4811916f);
            Box((RectTransform)quote.parent.GetChild(quote.GetSiblingIndex()+1),speechWidth*.02f,26.4383926f,0,-135.4968f);
        }

        public override void Validate()
        {
            // Dismiss backdrops and blank-space blockers are pointer surfaces, not action buttons.
            // Transition.None alone still permits GameButton's child-graphic press tint.
            foreach(string key in new[]{"infoClose","infoSurfaceInput","wishDismiss","wishSurfaceInput","revealDismiss",
                "storageClose","storageDismiss","storageSurface","storageBatch"})
                Button(key).KeepBrightnessOnPress=true;
            _ = Items("storageSlots");
            _ = Button("storageConfirm");
            _ = Button("storageClear");
            _ = Button("storageAll");
            _ = Panel("noticeToast");
            _ = Panel("resultHint");
            foreach (string key in ButtonKeys) Button(key);
            foreach (string key in LabelKeys) Text(key);
            _ = Panel("mainPage");
            _ = Items("infoSheet");
            _ = Items("infoHeroColumn");
            _ = Items("infoArtifactColumn");
            _ = Panel("infoRowTemplate");
            _ = Button("infoNotesTab");
            _ = Button("infoRatesTab");
            foreach (string key in PanelKeys) Panel(key);
            foreach (string key in ListKeys) Items(key);
            foreach (string key in ImageKeys) Image(key);
            foreach (string key in new[] { "covenantBackdrop", "upBackdrop", "wishRoster", "heroCaption", "artifactCaption", "artifactFrame", "featuredBadges", "confirmHeroRow", "covenantSelected", "iseriaSelected" }) _ = Panel(key);
            _ = Group("featuredActorLayer");
            _ = Group("featuredOfferLayer");
            _ = Panel("moonPanel");
            _ = Image("moonTag");
            _ = Image("moonGradient");
            _ = Image("moonBackdrop");
            _ = Image("moonBanner");
            _ = Panel("moonDivider");
            foreach (var suffix in new[] { "", "2" })
            {
                _ = Group("moonSlot" + suffix);
                _ = Panel("moonLight" + suffix);
                _ = Items("moonSpin" + suffix);
                _ = Button("moonSelect" + suffix);
                _ = Button("moonInspect" + suffix);
                _ = Text("moonName" + suffix);
                _ = Image("moonElement" + suffix);
                MoonAvatar(suffix).Validate();
            }
            _ = Group("featuredScenery");
            _ = Raw("featuredBackdropImage");
            _ = Raw("featuredSkillCanvas");
            _ = FeaturedSkillAudio;
            _ = Items("confirmPriceRow");
            _ = Items("confirmCurrencyCaption");
            _ = Panel("confirmPriceDivider");
            _ = Text("confirmType");
            _ = Coin(false);
            _ = Coin(true);
            _ = Image("mysticCoin");
            _ = Raw("upPortrait");
            for (int star = 0; star < 6; star++) _ = Panel("artifactStar" + star);
            _ = Raw("revealHero");
            foreach (string key in new[] { "revealVoice", "revealDetails", "revealDismiss" }) _ = Button(key);
            foreach (string key in new[] { "revealElement", "revealRole", "revealZodiac" })
            {
                _ = Image(key);
                _ = Text(key + "Text");
            }
            foreach (string key in new[] { "revealCV", "revealSpeaker", "revealQuote" }) _ = Text(key);
            foreach (string key in new[] { "revealNew", "revealCaption", "revealSpeech" }) _ = Panel(key);
            _ = Items("revealGrade");
            _ = Group("revealCaptionFade");
            for (int star = 0; star < 6; star++) _ = Panel("revealStar" + star);
            for (int index = 0; index < 7; index++)
            {
                string key = "wishHero" + index;
                _ = Panel(key + "Card");
                _ = Raw(key);
                _ = Text(key + "Owned");
                _ = Text(key + "Name");
                _ = Image(key + "Role");
                _ = Image(key + "Element");
            }
            _ = Effects;
            _ = Audio;
            _ = Music;
            var wish = WishTemplate.GetComponent<BindingMap>();
            _ = wish.Require<GameButton>("button");
            _ = wish.Require<Image>("icon");
            _ = wish.Require<Image>("selected");
            _ = wish.Require<Image>("role");
            _ = wish.Require<Image>("element");
            _ = wish.Require<GameObject>("remove");
            _ = wish.Require<GameText>("name");
            var template = RowTemplate.GetComponent<BindingMap>();
            _ = template.Require<GameButton>("button");
            _ = template.Require<GameText>("name");
            _ = template.Require<GameText>("detail");
            _ = template.Require<Image>("icon");
        }
    }
}
