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
            "settings", "previewToggle", "settingsClose", "back", "help", "covenant", "iseria", "single", "ten", "free", "epic", "info", "wish", "storage",
            "recovery", "confirmYes", "confirmNo", "infoClose", "wishHero", "wishArtifact", "wishSave",
            "wishDismiss", "wishInfo", "wishFilter", "wishRecommend", "wishClose", "wishUnowned", "storageClose", "resultClose", "resultAgain", "skip", "next"
        };

        internal static readonly string[] LabelKeys =
        {
            "title", "balance", "transmitBalance", "moonBalance", "mysticBalance", "skyBalance", "singlePrice", "tenPrice", "bannerTitle", "featuredHero", "featuredHeroShadow", "featuredArtifact", "pity", "eventCountdown", "status",
            "singleLabel", "tenLabel", "freeLabel", "confirmTitle", "confirmPrompt", "confirmBody", "confirmHeroName", "confirmHeroPity", "confirmCost", "confirmCurrency", "infoTitle", "wishTitle",
            "storageTitle", "resultTitle", "wishCount", "wishButtonLabel", "skipLabel", "nextLabel", "revealName", "revealStars", "revealLabel"
        };

        internal static readonly string[] PanelKeys =
            { "settingsPanel", "confirmPanel", "infoPanel", "wishPanel", "storagePanel", "resultPanel", "revealPanel" };

        private static readonly string[] ListKeys = { "infoItems", "wishItems", "wishSelectedItems", "wishSelectedHeroes", "wishSelectedArtifacts", "storageItems", "resultItems", "wishPortraitStrip", "wishCaptionStrip" };
        private static readonly string[] ImageKeys = { "artifactArt", "artifactEmblem", "artifactRole", "revealArt", "singleCoin", "tenCoin", "confirmCoin", "confirmHeroPortrait", "featuredElement", "featuredRole", "raviBanner", "raviBackdrop" };

        internal GameButton Button(string key) => Bindings.Require<GameButton>(key);
        internal GameText Text(string key) => Bindings.Require<GameText>(key);
        internal GameObject Panel(string key) => Bindings.Require<GameObject>(key);
        internal RectTransform Items(string key) => Bindings.Require<RectTransform>(key);
        internal Image Image(string key) => Bindings.Require<Image>(key);
        internal CanvasGroup Group(string key) => Bindings.Require<CanvasGroup>(key);
        internal RawImage Raw(string key) => Bindings.Require<RawImage>(key);
        internal RawImage Effects => Raw("effectCanvas");
        internal Image PickupPoster(GameButton button, bool selected, bool unowned)
        {
            button.transform.localScale = Vector3.one * (selected ? 1.1f : 1f);
            var mask = button.transform.GetChild(1);
            button.transform.GetChild(0).gameObject.SetActive(selected);
            mask.GetChild(1).gameObject.SetActive(unowned);
            return mask.GetChild(0).GetComponent<Image>();
        }

        internal RectTransform CreatePickupScroll(RectTransform first, Vector2 position, Vector2 pitch)
        {
            var viewport = new GameObject(AstralOath.Client.Core.NodeLabel.Format("Pickup viewport"),
                typeof(RectTransform), typeof(RectMask2D), typeof(ScrollRect)).GetComponent<RectTransform>();
            viewport.SetParent(first.parent, false);
            viewport.SetSiblingIndex(first.GetSiblingIndex());
            viewport.anchorMin = viewport.anchorMax = viewport.pivot = new Vector2(0, 1);
            viewport.anchoredPosition = position - pitch * .5f;
            viewport.sizeDelta = new Vector2(first.sizeDelta.x * 1.12f, -pitch.y * 4);
            var content = new GameObject(AstralOath.Client.Core.NodeLabel.Format("Pickup content"),
                typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(viewport, false);
            content.pivot = content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.anchoredPosition = Vector2.zero;
            var scroll = viewport.GetComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.scrollSensitivity = -pitch.y * .5f;
            first.SetParent(content, false);
            first.anchoredPosition = pitch * .5f;
            return viewport;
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
        internal void LayoutConfirmation(bool featured)
        {
            const float scale = 1080f / 720f;
            var panel = (RectTransform)Panel("confirmHeroRow").transform.parent;
            panel.sizeDelta = new Vector2(0f, (featured ? 571f : 498f) * scale);
            panel.anchoredPosition = new Vector2(0f, (featured ? 0f : 16f) * scale);
            foreach (string key in new[] { "confirmNo", "confirmYes" })
            {
                var rect = (RectTransform)Button(key).transform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, (featured ? 57f : 48f) * scale);
            }
            var price = Items("confirmPriceRow");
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

        internal void BindCardLayout(AstralOath.Client.Core.BindingScope scope)
        {
            var wishDialog = (RectTransform)Text("wishTitle").transform.parent;
            var results = Items("resultItems");
            var groups = new[] { Items("wishPortraitStrip"), Items("wishCaptionStrip"), results, wishDialog };
            var designSize = results.sizeDelta;

            var infoSheet = Items("infoSheet");
            var viewport = (RectTransform)Root.transform;
            Vector2 lastSize = Vector2.zero;
            void Resize()
            {
                Vector2 size = viewport.rect.size;
                if (size == lastSize || size.x <= 0f || size.y <= 0f) return;
                lastSize = size;
                LayoutTail(Bindings);
                float sheetScale = Mathf.Min(size.x / (infoSheet.sizeDelta.x + 24f), size.y / 1080f);
                infoSheet.localScale = new Vector3(sheetScale, sheetScale, 1f);
                float scale = Mathf.Min(size.x / designSize.x, size.y / designSize.y);
                foreach (var group in groups)
                    group.localScale = new Vector3(scale, scale, 1f);
            }
            Resize();
            Canvas.preWillRenderCanvases += Resize;
            scope.Add(() => Canvas.preWillRenderCanvases -= Resize);
        }

        // Responsive regions share the existing View resize lifecycle; authored nodes keep
        // standard point anchors. Fonts, aspect fitters and the original hierarchy stay owned here.
        internal static void LayoutTail(BindingMap map)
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
            Box(R("help"),headerWidth*.029f,58.3199463f,headerWidth*-.3615f,491.4f);
            var status=R("status");float pageWidth=((RectTransform)status.parent).rect.width;
            Box(status,pageWidth*.59f,59.4000244f,pageWidth*-.035f,-284.58f);

            var settingsTitle=R("settingsTitle");var settings=(RectTransform)settingsTitle.parent;
            float windowWidth=((RectTransform)settings.parent).rect.width;
            Box(settings,windowWidth*.58f,691.199951f,0,0);
            float settingsWidth=settings.rect.width;
            Box(settingsTitle,settingsWidth*.8f,82.94403f,0,266.111969f);
            Box((RectTransform)settings.GetChild(settingsTitle.GetSiblingIndex()+1),settingsWidth*.89f,11.0591431f,0,215.6544f);
            Box(R("previewDescription"),settingsWidth*.5f,89.85599f,settingsWidth*-.17f,117.503983f);
            var toggle=R("previewToggle");Box(toggle,settingsWidth*.27f,82.944f,settingsWidth*.275f,117.504f);Label(toggle);
            var recovery=R("recovery");Box(recovery,settingsWidth*.58f,93.312f,0,-60.47998f);Label(recovery);
            var settingsClose=R("settingsClose");Box(settingsClose,settingsWidth*.3f,89.85599f,0,-245.376f);Label(settingsClose);

            var storageTitle=R("storageTitle");var storage=(RectTransform)storageTitle.parent;
            Box(storage,((RectTransform)storage.parent).rect.width*.53f,918,0,0);
            float storageWidth=storage.rect.width;
            Box(storageTitle,storageWidth*.94f,100.062073f,0,386.019f);
            var scroll=R("storageItems").GetComponentInParent<ScrollRect>(true);
            Box((RectTransform)scroll.transform,storageWidth*.88f,646.272f,0,-15.606f);
            var storageClose=R("storageClose");Box(storageClose,storageWidth*.265f,76.194f,storageWidth*-.0015f,-404.379f);Label(storageClose);

            var resultTitle=R("resultTitle");float resultWidth=((RectTransform)resultTitle.parent).rect.width;
            Box(resultTitle,resultWidth*.5f,89.63995f,resultWidth*-.229f,468.180023f);
            Box((RectTransform)resultTitle.parent.GetChild(resultTitle.GetSiblingIndex()+1),resultWidth*.19f,68.03992f,resultWidth*-.384f,378.539978f);
            var wish=(RectTransform)R("wishTitle").parent;
            Box(wish,1696.464f,960.12f,((RectTransform)wish.parent).rect.width*-.0005f,24.2999763f);

            var portrait=R("upPortrait");float posterWidth=((RectTransform)portrait.parent).rect.width;
            Box(portrait,1701*portrait.GetComponent<AspectRatioFitter>().aspectRatio,1701,posterWidth*-.084f,-310.500031f);
            var caption=(RectTransform)R("featuredHero").parent;
            Box(caption,459,210,posterWidth*-.332f,-2.15997219f);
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
            foreach(string key in new[]{"infoClose","infoSurfaceInput","wishDismiss","wishSurfaceInput","revealDismiss"})
                Button(key).KeepBrightnessOnPress=true;
            _ = Panel("noticeToast");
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
