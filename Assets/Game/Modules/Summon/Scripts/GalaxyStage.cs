using AstralOath.Client.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Summon
{
    internal sealed class GalaxyStage
    {
        private readonly GameButton tab;
        private readonly GameObject selection;
        private readonly Image poster;
        private readonly Graphic caption;
        private readonly GameText pity;
        private readonly Material normalInk, lunarInk;
        private readonly float originalSize, originalMax;
        private readonly Vector2 originalPosition;
        private readonly MoonGuides guides;
        private GameObject stage;

        /// <summary>创建月光召唤页签和独立背景，按星云、引导员、底部遮光、标题排列。构造函数无返回值。</summary>
        /// <param name="view">SummonWindow，提供召唤页面与共享控件资源。</param>
        /// <param name="tab">GameButton，由调用方持有的月光页签。</param>
        /// <param name="title">string，当前卡池的本地化名称。</param>
        /// <param name="tagline">string，星级及属性范围。</param>
        /// <param name="guarantee">string，已填入强化召唤周期的说明。</param>
        /// <param name="titleArt">bool，简中且名称与标题资源一致时启用美术字。</param>
        /// <param name="infoArt">bool，简中且保底周期与说明资源一致时启用美术字。</param>
        /// <param name="presentation">SummonPresentation，提供待机骨骼和透明合成材质所需的着色器。</param>
        internal GalaxyStage(SummonWindow view, GameButton tab, string title, string tagline, string guarantee,
            bool titleArt, bool infoArt, SummonPresentation presentation)
        {
            // The binder owns a copy of the covenant tab, including its original clip and selection rim.
            this.tab = tab;
            selection = tab.transform.GetChild(view.Panel("covenantSelected").transform.GetSiblingIndex()).gameObject;
            var clip = tab.GetComponentInChildren<Mask>(true).transform;
            poster = clip.GetChild(view.Image("covenantPoster").transform.GetSiblingIndex()).GetComponent<Image>();
            var lunarTab = view.Image("lunarTab");
            poster.sprite = lunarTab.sprite;
            poster.material = lunarTab.material;
            pity = view.Text("pity");
            normalInk = pity.fontSharedMaterial;
            originalSize = pity.fontSize;
            originalMax = pity.fontSizeMax;
            originalPosition = pity.rectTransform.anchoredPosition;
            lunarInk = new Material(normalInk) { hideFlags = HideFlags.HideAndDontSave };
            lunarInk.SetFloat("_FaceDilate", .24f);
            lunarInk.SetFloat("_OutlineWidth", .26f);
            // 月光入口复制誓约按钮，直接替换复制出的字图，避免两个池名叠在一起。
            var mark = clip.GetChild(view.Image("covenantMark").transform.GetSiblingIndex()).GetComponent<Image>();
            var label = clip.GetComponentInChildren<GameText>(true);
            mark.gameObject.SetActive(titleArt);
            label.gameObject.SetActive(!titleArt);
            if (titleArt)
            {
                mark.name = "GalaxyTabTitle";
                var tabTitle = view.Image("lunarTitle");
                mark.sprite = tabTitle.sprite;
                mark.material = tabTitle.material;
                mark.overrideSprite = null;
                mark.rectTransform.anchoredPosition = Vector2.zero;
                mark.rectTransform.sizeDelta = mark.sprite.rect.size * (156f / 724);
                caption = mark;
            }
            else
            {
                label.name = "GalaxyTabTitle";
                Style(label, pity, title, 37, Color.white);
                caption = label;
            }

            stage = new GameObject("GalaxyStage", typeof(RectTransform));
            stage.SetActive(false);
            var root = (RectTransform)stage.transform;
            root.SetParent(view.Panel("mainPage").transform, false);
            root.SetSiblingIndex(view.Panel("upBackdrop").transform.GetSiblingIndex() + 1);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.sizeDelta = Vector2.zero;

            // 仅校正独立背景的暗部，双人待机、文字和 HUD 不经过背景曲线。
            var sky = Object.Instantiate(view.Image("lunarSky"), root, false);
            var cover = sky.gameObject.AddComponent<AspectRatioFitter>();
            cover.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            cover.aspectRatio = sky.sprite.rect.width / sky.sprite.rect.height;
            sky.name = "MoonSky";
            sky.color = new Color32(249, 249, 251, 255);
            sky.gameObject.SetActive(true);
            guides = new MoonGuides(root, presentation.Guide(true), presentation.Guide(false), presentation.Composite);

            // 原图从上到下逐渐透明。翻转后只压暗画面底部的按钮区。
            var shade = Object.Instantiate(view.Image("lunarShade"), root, false);
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = Vector2.right;
            shade.rectTransform.pivot = new Vector2(.5f, 1f);
            shade.rectTransform.sizeDelta = new Vector2(0, 203.4f);
            shade.rectTransform.anchoredPosition = Vector2.zero;
            shade.rectTransform.localScale = new Vector3(1, -1, 1);
            shade.color = new Color(1, 1, 1, .6f);
            shade.gameObject.SetActive(true);

            var glow = Object.Instantiate(view.Image("lunarCount"), root, false);
            glow.name = "MoonCount";
            glow.rectTransform.anchorMin = glow.rectTransform.anchorMax = Vector2.right;
            glow.rectTransform.sizeDelta = new Vector2(1458, 559.98f);
            glow.rectTransform.anchoredPosition = new Vector2(-306, 118.7115f);
            glow.gameObject.SetActive(true);

            if (titleArt) Artwork("lunarTitle", "GalaxyTitle", 54);
            else Line("GalaxyTitle", title, 55, 156, new Color32(255, 214, 96, 255));
            if (infoArt) Artwork("lunarInfo", "GalaxyInfo", -108);
            else
            {
                Line("GalaxyTagline", tagline, -73, 34, new Color32(130, 223, 255, 255));
                Line("GalaxyGuarantee", guarantee, -127, 40, Color.white);
            }
            Show(false);

            // 复用透明美术字。key 和 name（string）是模板键与实例名，y（float）为纵向偏移。
            // 返回 void，将字图按录屏高度与设计高度的比例添加到当前舞台。
            void Artwork(string key, string name, float y)
            {
                var image = Object.Instantiate(view.Image(key), root, false);
                image.name = name;
                image.rectTransform.sizeDelta = image.sprite.rect.size * .9f;
                image.rectTransform.anchoredPosition = new Vector2(151.2f, y);
                image.gameObject.SetActive(true);
            }

            // 创建居中单行文本。name（string）是节点名，value（string）是文案，y 和 size（float）
            // 分别是相对中心的纵向偏移与最大字号，color（Color）是字色。返回 void，仅用于非标准文案。
            void Line(string name, string value, float y, float size, Color color)
            {
                var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
                rect.SetParent(stage.transform, false);
                rect.anchorMin = new Vector2(0, .5f);
                rect.anchorMax = new Vector2(1, .5f);
                rect.sizeDelta = new Vector2(-358, size * 1.4f);
                rect.anchoredPosition = new Vector2(152, y);
                var label = rect.gameObject.AddComponent<GameText>();
                Style(label, pity, value, size, color);
            }
        }

        /// <summary>复用召唤字体并限制长文案的宽度。</summary>
        /// <param name="label">GameText，目标控件。</param>
        /// <param name="source">GameText，字体及描边材质来源。</param>
        /// <param name="value">string，本地化显示文本。</param>
        /// <param name="size">float，设计分辨率下的最大字号。</param>
        /// <param name="color">Color，字体基础颜色。</param>
        /// <returns>void，直接设置控件，禁用文本的点击拦截。</returns>
        private static void Style(GameText label, GameText source, string value, float size, Color color)
        {
            label.font = source.font;
            label.fontSharedMaterial = source.fontSharedMaterial;
            label.raycastTarget = false;
            label.richText = false;
            label.enableWordWrapping = false;
            label.alignment = TextAlignmentOptions.Midline;
            label.fontSize = label.fontSizeMax = size;
            label.fontSizeMin = size * .6f;
            label.enableAutoSizing = true;
            label.color = color;
            label.text = value;
        }

        /// <summary>同步月光页签选中态和双人待机演出。</summary>
        /// <param name="visible">bool，当前选中月光召唤时传 true，切到其他卡池时传 false。</param>
        /// <returns>void，同步更新可见性及相机开关。</returns>
        internal void Show(bool visible)
        {
            if (!stage) return;
            if (pity && stage.activeSelf != visible)
            {
                pity.fontSharedMaterial = visible ? lunarInk : normalInk;
                pity.fontSizeMax = visible ? 24.85f : originalMax;
                pity.fontSize = visible ? 24.85f : originalSize;
                pity.rectTransform.anchoredPosition = originalPosition + (visible ? Vector2.up * 1.3f : Vector2.zero);
            }
            stage.SetActive(visible);
            guides.Show(visible);
            if (!tab) return;
            selection.SetActive(visible);
            tab.transform.localScale = Vector3.one * (visible ? 1.1f : 1f);
            poster.color = visible ? Color.white : new Color32(160, 160, 160, 255);
            caption.color = poster.color;
        }

        /// <summary>关闭召唤窗口时释放舞台占用的资源。无参数。</summary>
        /// <returns>void，解除渲染回调并销毁舞台、引导员和临时材质。</returns>
        internal void Dispose()
        {
            if (stage)
            {
                Show(false);
                guides.Dispose();
                Object.Destroy(stage);
            }
            if (lunarInk) Object.Destroy(lunarInk);
            stage = null;
        }
    }
}
