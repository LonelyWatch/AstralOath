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
        private readonly RectTransform pane;
        private readonly BindingScope lifetime;

        internal LoadoutPanel(BindingMap browser, BindingScope lifetime, GameButton enhance, string[] stats,
            string powerTitle, string recommendTitle, string enhanceTitle)
        {
            this.lifetime = lifetime;
            pane = browser.Require<RectTransform>("manageComposition");
            var current = browser.Require<GameObject>("manageCurrentGroup").transform;
            var proposed = browser.Require<BindingMap>("managePreview_attack").transform.parent;
            current.Find("LoadoutHeading").gameObject.SetActive(false);
            proposed.Find("LoadoutHeading").gameObject.SetActive(false);
            var power = current.Find("SetStatusIcon").GetComponent<Image>();
            var symbol = Copy(power,current,"PowerIcon");
            symbol.color = Color.white;
            Place(symbol.rectTransform,10,190,21,21);
            var label = browser.Require<GameText>("manageQuoteBefore");
            var title = Text(label,current,"PowerTitle",36,187,106,28,26);
            title.text = powerTitle;
            Current = Text(label,current,"CurrentPower",142,186,131,30,34);
            Current.alignment = TextAlignmentOptions.MidlineRight;
            Direction = Copy(browser.Require<Image>("manageQuoteDirection"),current,"Direction");
            Place(Direction.rectTransform,302,189,20,23);

            var previewIcon = Copy(power,pane,"PowerIcon");
            previewIcon.color = Color.white;
            Place(previewIcon.rectTransform,397,332,21,21);
            Proposed = Text(label,pane,"ProposedPower",423,328,102,31,34);
            var arrow = browser.Require<Image>("manageQuoteDeltaArrow");
            PowerArrow = Copy(arrow,pane,"PowerArrow");
            Place(PowerArrow.rectTransform,529,339,12,8);
            Difference = Text(label,pane,"PowerDelta",548,330,117,26,24);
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

            var caption = browser.Require<GameText>("manageHeroName").transform.parent;
            Element = Badge(power,caption,"Element");
            Role = Badge(power,caption,"Role");
            browser.Require<BindingMap>("manageThumbnail").Require<GameButton>("select").KeepBrightnessWhenDisabled = true;
            var grade = browser.Require<GameText>("quality");
            grade.alignment = TextAlignmentOptions.MidlineLeft;
            grade.fontSize = 26;
            var name = browser.Require<GameText>("name");
            name.enableAutoSizing = true;
            name.fontSizeMin = 20;
            name.fontSizeMax = 29;
            Place(grade.rectTransform,126,15,182,38);
            Place(name.rectTransform,126,54,182,42);
            browser.Require<GameText>("manageDescription").gameObject.SetActive(false);
            var detail = browser.Require<GameObject>("detail").transform;
            Place((RectTransform)detail.Find("SquareEquipmentArt"),21,18,96,96);
            var wearer = browser.Require<GameText>("wearer");
            Place(wearer.rectTransform,12,517,296,34);
            var prompt = browser.Require<GameText>("managePrompt");
            Place(prompt.rectTransform,391,441,276,75);
            var glow = pane.Find("SourceBlueGlow").GetComponent<Image>();
            glow.color = new Color(.008f,.228f,.80f,.116f);
            var captionLight = new Color32(186,192,201,255);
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
