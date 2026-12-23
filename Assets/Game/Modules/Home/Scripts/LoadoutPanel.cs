using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    // Fixed design coordinates on the same safe-area composition as the six equipment slots.
    internal sealed class LoadoutPanel
    {
        internal readonly GameButton Enhance, Recommend;
        internal readonly GameText Current, Proposed, Difference;
        internal readonly Image Direction, PowerArrow, Element, Role, Part;
        internal readonly Image[] StatArrows;
        internal readonly GameText CurrentDual, ProposedDual, DualDelta;
        internal readonly Image DualArrow;
        private readonly RectTransform pane;
        private readonly BindingScope lifetime;
        private readonly Image quoteBacking;

        internal void SetQuoteShade(Image shade, bool managing)
        {
            // White header pixels behind the dialog measure 126/255 (21.4% linear light).
            // Reduce transmission under the gradient only, leaving its own blue ramp intact.
            shade.color = new Color(0,0,0,managing ? .786f : .73f);
            quoteBacking.enabled = managing;
        }
        private readonly Transform header, headerParent;
        private readonly RectTransform help;
        private int headerIndex;
        private Vector2 helpPosition;

        // Move the live account strip, including its existing button and currency bindings.
        // Return the live help button to the original title when the manager closes.
        internal void ShowWallet(bool visible)
        {
            if (!header || !headerParent || visible == (header.parent == pane)) return;
            if (visible)
            {
                headerIndex = header.GetSiblingIndex();
                helpPosition = help.anchoredPosition;
                help.anchoredPosition = new Vector2(369,helpPosition.y);
                header.SetParent(pane,false);
                header.SetSiblingIndex(pane.Find("ManagementHeader").GetSiblingIndex()+1);
            }
            else
            {
                header.SetParent(headerParent,false);
                header.SetSiblingIndex(headerIndex);
                help.anchoredPosition = helpPosition;
            }
        }

        internal LoadoutPanel(BindingMap browser, RectTransform roster, BindingScope lifetime, GameButton enhance, string[] stats,
            string powerTitle, string recommendTitle, string enhanceTitle, Sprite dualIcon, string dualName)
        {
            this.lifetime = lifetime;
            pane = browser.Require<RectTransform>("manageComposition");
            headerParent = roster;
            header = roster.Find("HeaderHero");
            help = (RectTransform)header.GetComponent<BindingMap>().Require<GameButton>("help").transform;
            pane.Find("ManagementHelpGlyph").gameObject.SetActive(false);
            lifetime.Add(() => ShowWallet(false));
            var current = browser.Require<GameObject>("manageCurrentGroup").transform;
            var proposed = browser.Require<BindingMap>("managePreview_attack").transform.parent;
            current.Find("LoadoutHeading").gameObject.SetActive(false);
            proposed.Find("LoadoutHeading").gameObject.SetActive(false);
            var power = current.Find("SetStatusIcon").GetComponent<Image>();
            var symbol = Copy(power,current,"PowerIcon");
            symbol.color = Color.white;
            Place(symbol.rectTransform,10,193,21,21);
            var label = browser.Require<GameText>("manageQuoteBefore");
            var title = Text(label,current,"PowerTitle",36,190,106,28,26);
            title.text = powerTitle;
            Current = Text(label,current,"CurrentPower",142,189,131,30,34);
            Current.alignment = TextAlignmentOptions.MidlineRight;
            Direction = Copy(browser.Require<Image>("manageQuoteDirection"),current,"Direction");
            Place(Direction.rectTransform,302,189,20,23);

            var previewIcon = Copy(power,pane,"PowerIcon");
            previewIcon.color = Color.white;
            Place(previewIcon.rectTransform,397,336,21,21);
            Proposed = Text(label,pane,"ProposedPower",423,332,102,31,34);
            var arrow = browser.Require<Image>("manageQuoteDeltaArrow");
            PowerArrow = Copy(arrow,pane,"PowerArrow");
            Place(PowerArrow.rectTransform,529,343,12,8);
            Difference = Text(label,pane,"PowerDelta",548,334,117,26,24);
            Difference.fontStyle = FontStyles.Normal;
            StatArrows = new Image[stats.Length];
            for (int i = 0; i < stats.Length; i++)
            {
                var change = browser.Require<GameText>("manageDelta_" + stats[i]);
                var mark = StatArrows[i] = Copy(arrow,proposed,"StatArrow" + i);
                var pos = change.rectTransform;
                var value = browser.Require<BindingMap>("managePreview_" + stats[i]).Require<GameText>("value");
                value.alignment = TextAlignmentOptions.MidlineLeft;
                // Follow the authored row centre. Every row has the same anchor but a different offset.
                mark.rectTransform.anchorMin = mark.rectTransform.anchorMax = Vector2.one * .5f;
                mark.rectTransform.sizeDelta = new Vector2(16,10);
                mark.rectTransform.anchoredPosition = new Vector2(2,pos.anchoredPosition.y);
                pos.offsetMin = new Vector2(20,pos.offsetMin.y);
            }

            CurrentDual = DualRow("manageCurrent", current);
            ProposedDual = DualRow("managePreview", proposed);
            DualDelta = Copy(browser.Require<GameText>("manageDelta_resistanceBp"),proposed,"DualDelta");
            DualArrow = Copy(StatArrows[stats.Length-1],proposed,"DualArrow");
            Align(DualDelta.rectTransform);
            Align(DualArrow.rectTransform);

            GameText DualRow(string group, Transform parent)
            {
                var row = Copy(browser.Require<BindingMap>(group+"_resistanceBp"),parent,"DualAttack");
                Align((RectTransform)row.transform);
                row.Require<GameText>("label").text = dualName;
                row.transform.Find("StatIcon").GetComponent<Image>().sprite = dualIcon;
                return row.Require<GameText>("value");
            }

            void Align(RectTransform rect)
            {
                var last = (RectTransform)browser.Require<BindingMap>("managePreview_resistanceBp").transform;
                var pos = rect.anchoredPosition;
                rect.anchoredPosition = new Vector2(pos.x,last.anchoredPosition.y - 33);
            }

            var caption = browser.Require<GameText>("manageHeroName").transform.parent;
            Element = Badge(power,caption,"Element");
            Role = Badge(power,caption,"Role");
            browser.Require<BindingMap>("manageThumbnail").Require<GameButton>("select").KeepBrightnessWhenDisabled = true;
            var quote = (RectTransform)browser.Require<GameObject>("managementQuote").transform;
            quoteBacking = new GameObject("QuoteBacking",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            var backing = quoteBacking.rectTransform;
            backing.SetParent(quote.parent,false);
            backing.SetSiblingIndex(quote.GetSiblingIndex());
            backing.anchorMin = quote.anchorMin;
            backing.anchorMax = quote.anchorMax;
            backing.pivot = quote.pivot;
            backing.anchoredPosition = quote.anchoredPosition;
            backing.sizeDelta = quote.sizeDelta - new Vector2(0,18);
            quoteBacking.raycastTarget = false;
            quoteBacking.color = new Color(0,0,0,.56f);
            quoteBacking.enabled = false;
            lifetime.Add(() => { if (backing) Object.Destroy(backing.gameObject); });
            CalibrateSurface(browser);
            Candidate(browser);
            var prompt = browser.Require<GameText>("managePrompt");
            Place(prompt.rectTransform,391,441,276,75);
            var captionLight = new Color32(142,148,160,255);
            foreach (string key in new[] { "manageCurrentSet", "managePreviewSet" })
            {
                var sets = browser.Require<GameText>(key);
                sets.enableAutoSizing = true;
                sets.fontSizeMin = 16;
                sets.fontSizeMax = 23;
                sets.color = captionLight;
            }
            prompt.richText = true;
            prompt.fontSize = 23;
            prompt.lineSpacing = 3;

            Enhance = Copy(enhance,pane,"EnhanceCandidate");
            Place((RectTransform)Enhance.transform,837,644,240,53);
            var enhanceLabel = Enhance.GetComponentInChildren<GameText>(true);
            enhanceLabel.text = enhanceTitle;
            enhanceLabel.fontSize = 28;
            Part = Copy(browser.Require<GameButton>("filter_weapon").transform.Find("Slot").GetComponent<Image>(),
                Enhance.transform,"Part");
            Place(Part.rectTransform,17,12,28,28);
            Recommend = Copy(browser.Require<GameButton>("manageSort"),pane,"RecommendGear");
            Place((RectTransform)Recommend.transform,457,644,217,53);
            var recommendLabel = Recommend.GetComponentInChildren<GameText>(true);
            recommendLabel.text = recommendTitle;
            recommendLabel.fontSizeMax = 25;
            recommendLabel.alignment = TextAlignmentOptions.Center;
            // Keep all overlays and dropdowns above the actions.
            int actionIndex = browser.Require<GameButton>("apply").transform.GetSiblingIndex();
            Enhance.transform.SetSiblingIndex(actionIndex);
            Recommend.transform.SetSiblingIndex(actionIndex);

            var sort = browser.Require<GameButton>("manageSort");
            var source = browser.Require<BindingMap>("bagPane").Require<GameButton>("sort").transform;
            var glyph = Copy(source.Find(NodeLabel.Path("Sort icon")).GetComponent<Image>(),sort.transform,"SortSymbol");
            glyph.preserveAspect = true;
            Place(glyph.rectTransform,11,10,23,20);
            browser.Require<GameText>("manageSortLabel").margin = new Vector4(42,0,3,0);
        }

        private void CalibrateSurface(BindingMap browser)
        {
            // UGUI converts vertex RGB once. Alpha is coverage, not a fourth sRGB channel.
            pane.Find("LoadoutSourcePanel").GetComponent<Image>().color = new Color32(70,154,232,255);
            pane.Find("CatalogSourGradi8575").GetComponent<Image>().enabled = false;
            var glow = pane.Find("SourceBlueGlow").GetComponent<Image>();
            glow.color = new Color32(0,120,233,34);
            glow.rectTransform.sizeDelta = new Vector2(1984,1125);
            glow.rectTransform.anchoredPosition = new Vector2(87,50);
            // Seven columns at a 168.7 px pitch, three rows at 227 px (1200-high recording).
            // Extend the clip slightly beneath the third footer, above the action buttons.
            var scroll = browser.Require<ScrollRect>("items");
            var clip = scroll.viewport;
            clip.anchorMin = Vector2.zero;
            clip.anchorMax = Vector2.one;
            clip.offsetMin = new Vector2(0,-14);
            clip.offsetMax = new Vector2(0,10);
            var grid = scroll.content.GetComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(12,3,6,3);
            grid.cellSize = new Vector2(138,138 * 111f / 86);
            grid.spacing = new Vector2(151.8f,204.3f) - grid.cellSize;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 7;
        }

        // Source measurements in the 320 x 576 candidate column. The scroll viewport and its
        // thumbnails share that 720-high design space even on a narrower fitted composition.
        private static void Candidate(BindingMap browser)
        {
            var detail = browser.Require<GameObject>("detail").transform;
            Place(browser.Require<Image>("manageDetailPlate").rectTransform,-28,-27,378,636);
            Place((RectTransform)detail.Find("SquareEquipmentArt"),18,13,105,105);
            Place((RectTransform)detail.Find("MainPropertySurface"),17,137,286,45);
            Place((RectTransform)browser.Require<BindingMap>("manageItemStat0").transform,29,137,263,45);
            for(int i=0;i<6;i++)
            {
                var row = browser.Require<BindingMap>(i==5 ? "manageScore" : "manageItemStat"+i);
                var name = row.Require<GameText>("label");
                var value = row.Require<GameText>("value");
                name.fontSize = i==0 ? 32 : i==5 ? 28 : 26;
                value.fontSize = i==0 ? 36 : 30;
                if (i==0) continue;
                value.color = name.color = i==5 ? new Color32(255,226,103,255) : new Color32(204,199,197,255);
                if (i==1) Place((RectTransform)row.transform.parent,29,194,263,147);
                var size = row.GetComponent<LayoutElement>();
                size.layoutPriority = 2;
                size.minHeight = size.preferredHeight = i==5 ? 65 : 39;
                size.flexibleHeight = 0;
            }
            var subtle = new Color32(146,137,139,255);
            var set = browser.Require<GameText>("manageSet");
            set.fontStyle = FontStyles.Bold;
            set.fontSize = 28;
            Place(set.rectTransform,76,350,221,41);
            Place(browser.Require<Image>("manageSetIcon").rectTransform,22,348,46,46);
            var effect = browser.Require<GameText>("manageSetEffect");
            effect.color = subtle;
            Place(effect.rectTransform,27,394,268,75);
            Place((RectTransform)detail.Find("SourceWearerDivider"),24,473,266,4);
            Place((RectTransform)detail.Find("WearerInfoSymbol7DF8"),144,495,32,29);
            var wearer = browser.Require<GameText>("wearer");
            wearer.color = subtle;
            wearer.fontSize = 24;
            Place(wearer.rectTransform,12,518,296,34);
            browser.Require<GameText>("manageDescription").gameObject.SetActive(false);
        }

        internal void FitCaption(BindingMap browser)
        {
            var grade = browser.Require<GameText>("quality");
            grade.alignment = TextAlignmentOptions.TopLeft;
            grade.enableWordWrapping = true;
            grade.fontSize = 26;
            Place(grade.rectTransform,127,16,142,44);
            var name = browser.Require<GameText>("name");
            name.enableAutoSizing = true;
            name.enableWordWrapping = true;
            name.fontSizeMin = 20;
            name.fontSizeMax = 29;
            name.alignment = TextAlignmentOptions.TopLeft;
            bool wrap = grade.GetPreferredValues(grade.text,Mathf.Infinity,Mathf.Infinity).x > grade.rectTransform.rect.width;
            Place(name.rectTransform,127,wrap ? 62 : 43,178,51);
        }

        private T Copy<T>(T source, Transform parent, string name) where T : Component
        {
            var copy = Object.Instantiate(source,parent,false);
            copy.name = name;
            copy.gameObject.SetActive(true);
            if (copy is Graphic graphic) graphic.raycastTarget = false;
            lifetime.Add(() => { if (copy) Object.Destroy(copy.gameObject); });
            return copy;
        }

        private Image Badge(Image source, Transform parent, string name)
        {
            var image = Copy(source,parent,name);
            var layout = image.gameObject.AddComponent<LayoutElement>();
            layout.preferredWidth = layout.preferredHeight = 36;
            image.color = Color.white;
            return image;
        }

        private GameText Text(GameText source,Transform parent,string name,float x,float y,float width,float height,float size)
        {
            var text = Copy(source,parent,name);
            text.enableAutoSizing = true;
            text.fontSizeMin = 18;
            text.fontSizeMax = size;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            Place(text.rectTransform,x,y,width,height);
            return text;
        }

        private static void Place(RectTransform rect,float x,float y,float width,float height)
        {
            var size = ((RectTransform)rect.parent).rect.size;
            rect.anchorMax = rect.anchorMin = Vector2.one * .5f;
            rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = new Vector2(width,height) * 1.5f;
            rect.anchoredPosition = new Vector2(x + width * .5f,-y - height * .5f) * 1.5f
                + new Vector2(-size.x,size.y) * .5f;
        }
    }
}
