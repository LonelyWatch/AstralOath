using System.Collections.Generic;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string HelpPanelPath = Home + "Res/Prefab/HelpPanel.prefab";
        private const string HelpCatalogPath = Home + "Configs/HelpCatalog.json";
        private static Sprite HelpArt(string name) => Load<Sprite>(Home + "Res/Help/UI/" + name + ".png");

        public static void GenerateHelp()
        {
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            HelpCatalog.Parse(Load<TextAsset>(HelpCatalogPath).text);
            Save(BuildHelpPanel(), HelpPanelPath);
        }

        // help_base.csb native 1280x720, frame x90/y16/1100x688. The Canvas reference is 1080 high.
        private static GameObject BuildHelpPanel()
        {
            var root = Root("HelpPanel");
            var keys = new List<(string Key, Object Target)>();
            var close = Button(Area(root, "Outside", 0, 0, 1, 1), HelpArt("HelpDim"), Color.white);
            close.transition = Selectable.Transition.None;
            SourceOverlay.Apply(close.image);
            close.FeedbackSound = GameUiFeedback.Sound.Back;
            var frame = Area(root, "Frame", 0, 0, 0, 0);
            frame.anchorMin = frame.anchorMax = frame.pivot = Vector2.one * .5f;
            frame.anchoredPosition = Vector2.zero;
            frame.sizeDelta = new Vector2(1100, 688) * HomeDesignScale;
            var surface = Button(frame, HelpArt("HelpFrame"), Color.white);
            surface.transition = Selectable.Transition.None;
            surface.FeedbackSound = GameUiFeedback.Sound.Silent;
            var plate = (Image)surface.targetGraphic;
            plate.type = Image.Type.Sliced;
            plate.pixelsPerUnitMultiplier = 1f / HomeDesignScale;
            keys.Add(("close", close)); keys.Add(("surface", surface)); keys.Add(("frame", plate));

            var title = HelpText(frame, "Title", 26.5f, 30, 21, 1040, 45, TextAlignmentOptions.Center);
            var titleSlot = (RectTransform)title.transform.parent;
            titleSlot.anchorMin = titleSlot.anchorMax = titleSlot.pivot = new Vector2(.5f,1);
            titleSlot.anchoredPosition = new Vector2(0,-21) * HomeDesignScale;
            title.fontSharedMaterial = HelpInk(true);
            keys.Add(("title", title));
            var rule = Paint(HelpBox(frame, "Rule", 32, 66, 1036, 12), HelpArt("HelpRule"),
                new Color32(255, 255, 255, 127), sliced: true);
            rule.pixelsPerUnitMultiplier = 1f / HomeDesignScale;
            // help_base has one horizontal source strip rotated clockwise, between the two lists.
            var divider = HelpBox(frame, "Divider", 822, 86, 580, 4);
            divider.pivot = new Vector2(0,.5f);
            divider.localEulerAngles = new Vector3(0,0,-90);
            Paint(divider, HelpArt("HelpDivider"), new Color32(255,255,255,102));

            var picture = Paint(HelpBox(frame, "Picture", 52.497f, 91.501f, 511, 287), null, Color.white);
            picture.preserveAspect = true;
            picture.enabled = false;
            keys.Add(("picture", picture));
            var marker = Paint(HelpBox(frame, "TitleMarker", 54, 413.5f, 13, 9), HelpArt("HelpTriangle"),
                new Color32(166,204,210,255));
            marker.rectTransform.localEulerAngles = new Vector3(0,0,-90);
            var pageTitle = HelpText(frame, "PageTitle", 18, 61, 405, 510, 26);
            pageTitle.color = new Color32(166,204,210,255);
            pageTitle.fontSharedMaterial = HelpInk(false);
            keys.Add(("pageTitle", pageTitle));
            var body = HelpScroll(frame, "BodyScroll", 48, 441, 520, 153);
            keys.Add(("bodyScroll", body));
            // The source scroll is populated at runtime. These ink/rhythm values fit the
            // actual 132.817 s hero page; they are not serialized contents_scroll fields.
            var description = Text(body.content, "Description", null, 18 * HomeDesignScale,
                0, 0, 1, 1, new Color32(166,180,194,255), TextAlignmentOptions.TopLeft, true);
            description.lineSpacing = 30; // TMP percent: 18 * 1.30 = 23.4 native baseline units.
            description.overflowMode = TextOverflowModes.Overflow;
            description.richText = false;
            description.gameObject.AddComponent<LayoutElement>().minHeight = 153 * HomeDesignScale;
            keys.Add(("description", description));
            var pageNumber = HelpText(frame, "PageNumber", 17.28f, 191, 624, 110, 26, TextAlignmentOptions.Center);
            pageNumber.color = new Color32(166,204,210,255);
            pageNumber.fontSharedMaterial = HelpInk(false);
            var pageSlot = (RectTransform)pageNumber.transform.parent;
            pageSlot.anchorMin = pageSlot.anchorMax = pageSlot.pivot = Vector2.zero;
            pageSlot.anchoredPosition = new Vector2(191,38) * HomeDesignScale;
            keys.Add(("pageNumber", pageNumber));
            foreach (bool previous in new[] { true, false })
            {
                string key = previous ? "previous" : "next";
                var buttonSlot = HelpBox(frame, previous ? "Previous" : "Next", previous ? 46 : 426, 614, 141, 50);
                buttonSlot.anchorMin = buttonSlot.anchorMax = buttonSlot.pivot = Vector2.zero;
                buttonSlot.anchoredPosition = new Vector2(previous ? 46 : 426,24) * HomeDesignScale;
                var button = Button(buttonSlot, CommonArt("_btn_small_black"), Color.white);
                PressSmallBlack(button);
                ((Image)button.targetGraphic).pixelsPerUnitMultiplier = 1f / HomeDesignScale;
                var caption = Text(buttonSlot, "Caption", null, 16.56f * HomeDesignScale,
                    0, 0, 1, 1, alignment: TextAlignmentOptions.Center);
                HelpPoint(caption.rectTransform, previous ? 81 : 56, 28, 96, 26);
                caption.fontSharedMaterial = HelpInk(false);
                var arrowRect = Area(buttonSlot, "Arrow", 0, 0, 0, 0);
                HelpPoint(arrowRect, previous ? 23 : 115, previous ? 27 : 26, 12, 19.2f);
                var arrow = Paint(arrowRect, HelpArt("HelpArrow"), Color.white);
                if (previous) arrow.rectTransform.localScale = new Vector3(-1,1,1);
                keys.Add((key,button)); keys.Add((key+"Caption",caption));
            }

            var group = HelpScroll(frame, "GroupScroll", 826, 73, 252, 607);
            var category = HelpScroll(frame, "CategoryScroll", 592, 73, 226, 607);
            // The original list opens below its viewport edge: 132.8 s records
            // 34 native units before the first group and 12 before the menu.
            group.content.GetComponent<VerticalLayoutGroup>().padding.top = Mathf.RoundToInt(34 * HomeDesignScale);
            category.content.GetComponent<VerticalLayoutGroup>().padding.top = Mathf.RoundToInt(12 * HomeDesignScale);
            keys.Add(("groupScroll", group)); keys.Add(("categoryScroll", category));
            keys.Add(("groupScrollHint", HelpScrollHint(group)));
            keys.Add(("categoryScrollHint", HelpScrollHint(category)));
            keys.Add(("bodyScrollHint", HelpScrollHint(body)));
            var templates = Area(root, "Templates", 0, 0, 0, 0);
            keys.Add(("groupTemplate", HelpRow(templates, "GroupTemplate", 240, 57, true)));
            keys.Add(("categoryTemplate", HelpRow(templates, "CategoryTemplate", 215, 45, false)));
            var heading = HelpBox(templates, "MenuTemplate", 0, 0, 215, 45);
            var menuCaption = HelpText(heading, "Caption", 24*.79f, 8, 0, 207, 45);
            menuCaption.color = new Color32(166,204,210,255);
            menuCaption.fontSharedMaterial = HelpInk(false);
            heading.gameObject.AddComponent<LayoutElement>().preferredHeight = 45 * HomeDesignScale;
            keys.Add(("menuTemplate", heading));
            templates.gameObject.SetActive(false);
            Bind(root, keys.ToArray());
            return root.gameObject;
        }

        private static BindingMap HelpRow(RectTransform parent, string name, float width, float height, bool group)
        {
            var row = HelpBox(parent, name, 0, 0, width, height);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = height * HomeDesignScale;
            var click = Button(row, null, Color.clear);
            click.transition = Selectable.Transition.None;
            // Fixed source caps must not expand with the ScrollRect's wider content row.
            var selected = Paint(HelpBox(row, "Selected", group ? 3 : 4, group ? 0 : -2,
                group ? 233 : 213, group ? 57 : 48), HelpArt("HelpSelection"), Color.white, sliced:true);
            selected.pixelsPerUnitMultiplier = 1f / HomeDesignScale;
            var caption = Text(row, "Caption", null, (group ? 50*.41f : 24*.75f) * HomeDesignScale,
                0, 0, 1, 1, group ? Color.white : new Color32(180,180,180,255), TextAlignmentOptions.MidlineLeft);
            var captionRect = caption.rectTransform;
            captionRect.anchorMin = captionRect.anchorMax = captionRect.pivot = new Vector2(0,1);
            captionRect.anchoredPosition = new Vector2(group ? 23 : 20,0) * HomeDesignScale;
            captionRect.sizeDelta = new Vector2(width - (group ? 23 : 20) - 4,height) * HomeDesignScale;
            caption.fontSharedMaterial = HelpInk(group);
            Bind(row, ("button",click), ("caption",caption), ("selected",selected));
            return row.GetComponent<BindingMap>();
        }

        private static Material HelpInk(bool white)
        {
            // White .14/0 is fitted to the actual 132.817s video (probe F), not a
            // direct conversion of the CSB's 1px stroke across different rasterizers.
            // Keep the existing dark ink and its face compensation independently.
            float darkWidth = font.faceInfo.pointSize / (24f *
                font.material.GetFloat(ShaderUtilities.ID_GradientScale) *
                font.material.GetFloat(ShaderUtilities.ID_ScaleRatio_A));
            float width = white ? .14f : darkWidth;
            float faceDilate = white ? 0f : darkWidth;
            var ink = FontOutlinePreset(Home + "Res/Materials/" + (white ? "HelpWhiteInk" : "HelpDarkInk") + ".mat",
                font, white ? Color.white : new Color32(26,26,26,255), width, faceDilate);
            ink.SetColor(ShaderUtilities.ID_FaceColor,Color.white);
            ink.DisableKeyword("UNDERLAY_ON");
            ink.DisableKeyword("UNDERLAY_INNER");
            UnityEditor.EditorUtility.SetDirty(ink);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(ink);
            return ink;
        }

        // Button content stays a fixed size at an authored point measured from its lower left edge.
        private static void HelpPoint(RectTransform rect,float x,float y,float width,float height)
        {
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = new Vector2(x,y) * HomeDesignScale;
            rect.sizeDelta = new Vector2(width,height) * HomeDesignScale;
        }

        private static RectTransform HelpBox(RectTransform parent, string name, float x, float top, float width, float height)
        {
            var rect = Area(parent, name, 0, 0, 0, 0);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0,1);
            rect.anchoredPosition = new Vector2(x,-top) * HomeDesignScale;
            rect.sizeDelta = new Vector2(width,height) * HomeDesignScale;
            return rect;
        }

        private static GameText HelpText(RectTransform parent, string name, float size, float x, float top,
            float width, float height, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var rect = HelpBox(parent,name,x,top,width,height);
            return Text(rect,"Text",null,size * HomeDesignScale,0,0,1,1,Color.white,alignment);
        }

        private static ScrollRect HelpScroll(RectTransform parent, string name, float x, float top, float width, float height)
        {
            var box = HelpBox(parent,name,x,top,width,height);
            var scroll = Scroll(box,"Scroll",0,0,1,1);
            var layout = scroll.content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 0;
            layout.childForceExpandWidth = true;
            scroll.scrollSensitivity = 45 * HomeDesignScale;
            return scroll;
        }

        // Cocos ScrollViewBar's original cap/body PNGs are packed without redrawing.
        // Its body length is proportional; the two 6-unit caps extend beyond it.
        private static CanvasGroup HelpScrollHint(ScrollRect scroll)
        {
            // A right-edge track follows only its own viewport height, keeping native 20-unit end margins.
            var track=Area((RectTransform)scroll.transform,"ScrollBar",0,0,0,0);
            track.anchorMin=new Vector2(1,0);track.anchorMax=Vector2.one;
            track.pivot=new Vector2(.5f,.5f);
            track.anchoredPosition=new Vector2(-20*HomeDesignScale,0);
            track.sizeDelta=new Vector2(12,-40)*HomeDesignScale;
            var hint=track.gameObject.AddComponent<CanvasGroup>();
            hint.alpha=0;hint.interactable=false;hint.blocksRaycasts=false;
            var handle=Area(track,"Handle",0,0,1,1);
            var thumb=Paint(Area(handle,"Thumb",0,0,1,1),HelpArt("HelpScrollThumb"),new Color32(52,65,87,102),sliced:true);
            thumb.pixelsPerUnitMultiplier=1f/HomeDesignScale;
            thumb.rectTransform.offsetMin=new Vector2(0,-6*HomeDesignScale);
            thumb.rectTransform.offsetMax=new Vector2(0,6*HomeDesignScale);
            SourceOverlay.Apply(thumb);
            var bar=track.gameObject.AddComponent<Scrollbar>();
            bar.targetGraphic=thumb;bar.handleRect=handle;
            bar.direction=Scrollbar.Direction.BottomToTop;
            bar.transition=Selectable.Transition.None;
            bar.interactable=false;
            scroll.verticalScrollbar=bar;
            scroll.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;
            return hint;
        }
    }
}
