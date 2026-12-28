using System;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Bootstrap
{
    // 公告位于热更业务启动前，仅使用母包 Entry 图集和启动字体。布局以 2608 × 1200 参考图为基准。
    internal static class ReleaseNotesBinder
    {
        // parent 为启动安全区，scope 随本次弹窗释放。标题、侧栏和正文均来自本地版本文案。
        // 用户主动关闭时才调用 close；窗口销毁或启动取消不能标记已读。
        internal static void Open(Transform parent, BindingScope scope, TMP_FontAsset font,
            string title, string section, string body, Action close)
        {
            scope.Token.ThrowIfCancellationRequested();
            RectTransform root = Node("ReleaseNotes", parent);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.sizeDelta = Vector2.zero;
            Picture(root, "NoticePanel", Color.clear).raycastTarget = true;
            scope.Add(() =>
            {
                if (!root) return;
                root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(root.gameObject);
            });

            RectTransform panel = Node("NoticeWindow", root);
            panel.sizeDelta = new Vector2(1714, 1026);
            Picture(panel, "NoticePanel", new Color32(22, 26, 37, 255));
            void Fit()
            {
                if (!root || !panel) return;
                float scale = Mathf.Min(root.rect.height / 1200f, root.rect.width / 1810f);
                panel.localScale = Vector3.one * scale;
            }
            Fit();
            Canvas.preWillRenderCanvases += Fit;
            scope.Add(() => Canvas.preWillRenderCanvases -= Fit);

            Picture(Box("ReadingArea", panel, 0, 180, 1714, 813), "NoticePanel", new Color32(11, 12, 16, 255));
            var bronze = new Color32(174, 137, 85, 255);
            Picture(Box("RuleLeft", panel, 38, 185, 817, 12), "Divider", bronze);
            Picture(Box("RuleRight", panel, 859, 185, 817, 12), "Divider", bronze);
            ScrollRect scroll = Article(panel, font, body);
            void ShowStart()
            {
                scroll.StopMovement();
                scroll.verticalNormalizedPosition = 1;
            }

            RectTransform tab = Box("NoticeTab", panel, 382, 39, 238, 104);
            var tabFace = Picture(tab, "NoticePanel", new Color32(246, 204, 93, 255));
            Picture(Box("Highlight", tab, 0, 0, 238, 14), "NoticePanel", new Color32(255, 236, 187, 220));
            var shade = Box("GoldShade", tab, 0, 14, 238, 90);
            shade.localRotation = Quaternion.Euler(0, 0, 180);
            Picture(shade, "NoticeFade", new Color(1, 1, 1, .27f));
            Picture(Box("NoticeIcon", tab, 67, -17, 104, 104), "NoticeIcon", Color.white);
            Caption(Box("TabTitle", tab, 6, 64, 226, 37), font, title, 27);
            Bind(tabFace, scope, ShowStart);

            RectTransform side = Box("NoticeSection", panel, 32, 214, 320, 102);
            var sideFace = Picture(side, "ButtonGold", Color.white);
            Caption(Box("SectionTitle", side, 17, 17, 280, 58), font, section, 25);
            Bind(sideFace, scope, ShowStart);

            RectTransform dismiss = Box("Close release notes", panel, 1610, 27, 76, 76);
            var closeFace = Picture(dismiss, "RealmCircle", new Color32(255, 216, 121, 255));
            Picture(Box("CloseIcon", dismiss, 20, 20, 36, 36), "NoticeClose", new Color32(255, 239, 162, 255));
            Bind(closeFace, scope, () =>
            {
                root.gameObject.SetActive(false);
                close();
            }, GameUiFeedback.Sound.Cancel);
        }

        // 正文独立裁剪和滚动，保留角饰、页签与关闭入口。只测量一次，避免滚动时反复重排长文。
        private static ScrollRect Article(RectTransform panel, TMP_FontAsset font, string body)
        {
            var article = Box("Article", panel, 381, 218, 1300, 745);
            Picture(article, "NoticePanel", new Color32(26, 28, 41, 255)).raycastTarget = true;
            Picture(Box("Border", article, 0, 0, 1300, 745), "NoticeBorder", new Color32(171, 155, 127, 255));
            Picture(Box("TopCorner", article, 4, 3, 72, 155), "NoticeCorner", Color.white);
            var corner = Box("BottomCorner", article, 1224, 587, 72, 155);
            corner.localRotation = Quaternion.Euler(0, 0, 180);
            Picture(corner, "NoticeCorner", Color.white);

            var viewport = Box("Viewport", article, 79, 49, 1140, 647);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Node("ArticleBody", viewport);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(.5f, 1);
            var text = content.gameObject.AddComponent<GameText>();
            if (font) text.font = font;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.fontSize = 25;
            // 基准图中的正文字号为 25，行距约 36 像素。
            text.lineSpacing = 44;
            text.margin = new Vector4(0, 10, 0, 0);
            text.enableAutoSizing = false;
            text.enableWordWrapping = true;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            text.richText = true;
            text.text = body ?? "";
            float height = Mathf.Ceil(text.GetPreferredValues(text.text, viewport.rect.width, Mathf.Infinity).y + text.margin.y);
            content.sizeDelta = new Vector2(0, Mathf.Max(height, viewport.rect.height));

            var scroll = article.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 50;
            scroll.viewport = viewport;
            scroll.content = content;
            var track = Box("ScrollTrack", article, 1231, 49, 36, 647);
            Picture(track, "NoticePanel", Color.clear).raycastTarget = true;
            Picture(Box("Track", track, 16, 0, 4, 647), "NoticePanel", new Color32(95, 70, 24, 255));
            var handle = Node("ScrollThumb", track);
            handle.sizeDelta = new Vector2(-32, 0);
            var thumb = Picture(handle, "NoticePanel", new Color32(186, 173, 139, 255));
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.targetGraphic = thumb;
            bar.handleRect = handle;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            scroll.verticalNormalizedPosition = 1f;
            return scroll;
        }

        private static void Bind(Image face, BindingScope scope, Action click,
            GameUiFeedback.Sound sound = GameUiFeedback.Sound.Normal)
        {
            face.raycastTarget = true;
            var button = face.gameObject.AddComponent<GameButton>();
            button.targetGraphic = face;
            button.DimOnPress = true;
            button.FeedbackSound = sound;
            button.BindForWindow(scope, click);
        }

        private static void Caption(RectTransform rect, TMP_FontAsset font, string value, float size)
        {
            var text = rect.gameObject.AddComponent<GameText>();
            if (font) text.font = font;
            text.alignment = TextAlignmentOptions.Center;
            text.fontSize = text.fontSizeMax = size;
            text.fontSizeMin = size * .66f;
            text.enableAutoSizing = true;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            text.richText = false;
            text.text = value;
        }

        private static Image Picture(RectTransform rect, string key, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = Resources.Load<Sprite>("Entry/" + SourceAssetKey.LabelFor(key));
            if (image.sprite && image.sprite.border.sqrMagnitude > 0) image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform Node(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(NodeLabel.Format(name), typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        // x、y 为相对父框左上角的设计坐标，保留中心轴以便角饰旋转和按钮按压。
        private static RectTransform Box(string name, Transform parent, float x, float y, float width, float height)
        {
            var rect = Node(name, parent);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x + width / 2, -y - height / 2);
            return rect;
        }
    }
}
