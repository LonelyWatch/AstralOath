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
        private readonly GameText caption;
        private readonly Material titleInk;
        private readonly MoonGuides guides;
        private GameObject stage;

        /// <summary>创建月光召唤页签和独立背景，按星云、引导员、底部遮光、标题排列。构造函数无返回值。</summary>
        /// <param name="view">SummonWindow，提供召唤页面与共享控件资源。</param>
        /// <param name="tab">GameButton，由调用方持有的月光页签。</param>
        /// <param name="title">string，当前卡池的本地化名称。</param>
        /// <param name="tagline">string，星级及属性范围。</param>
        /// <param name="guarantee">string，已填入强化召唤周期的说明。</param>
        /// <param name="presentation">SummonPresentation，提供待机骨骼和透明合成材质所需的着色器。</param>
        internal GalaxyStage(SummonWindow view, GameButton tab, string title, string tagline, string guarantee,
            SummonPresentation presentation)
        {
            // The binder owns a copy of the covenant tab, including its original clip and selection rim.
            this.tab = tab;
            selection = tab.transform.GetChild(view.Panel("covenantSelected").transform.GetSiblingIndex()).gameObject;
            var clip = tab.GetComponentInChildren<Mask>(true).transform;
            poster = clip.GetChild(view.Image("covenantPoster").transform.GetSiblingIndex()).GetComponent<Image>();
            poster.sprite = view.Image("lunarTab").sprite;
            caption = clip.GetComponentInChildren<GameText>(true);
            caption.gameObject.name = "GalaxyTabTitle";
            var textStyle = view.Text("pity");
            // The price label's dark edge becomes several pixels wide at title size.
            titleInk = new Material(textStyle.fontSharedMaterial) { hideFlags = HideFlags.HideAndDontSave };
            titleInk.SetFloat("_FaceDilate", 0);
            titleInk.SetFloat("_OutlineWidth", .028f);
            titleInk.SetColor("_OutlineColor", new Color32(32, 25, 91, 255));
            Style(caption, textStyle, title, 37, Color.white);
            Gold(caption);

            stage = new GameObject("GalaxyStage", typeof(RectTransform));
            stage.SetActive(false);
            var root = (RectTransform)stage.transform;
            root.SetParent(view.Panel("mainPage").transform, false);
            root.SetSiblingIndex(view.Panel("upBackdrop").transform.GetSiblingIndex() + 1);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.sizeDelta = Vector2.zero;

            var sky = Object.Instantiate(view.Image("lunarSky"), root, false);
            var cover = sky.gameObject.AddComponent<AspectRatioFitter>();
            cover.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            cover.aspectRatio = sky.sprite.rect.width / sky.sprite.rect.height;
            sky.name = "MoonSky";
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

            var shadow = Line("GalaxyShadow", title, 50, 156, new Color32(27, 17, 80, 206));
            shadow.fontSharedMaterial = titleInk;
            shadow.fontStyle = FontStyles.Bold;
            var heading = Line("GalaxyTitle", title, 55, 156, Color.white);
            Gold(heading);
            // 录像中字高约 47% 处有一道深金色分界。两层共用字号和字形，窄屏缩放时也能对齐。
            var band = new GameObject("GoldBand", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            band.SetParent(heading.transform, false);
            const float highlightEdge = 4.4f;
            band.anchorMin = new Vector2(0f, .5f);
            band.anchorMax = new Vector2(1f, .5f);
            band.pivot = new Vector2(.5f, 1f);
            band.sizeDelta = new Vector2(0f, heading.rectTransform.sizeDelta.y * .5f + highlightEdge);
            band.anchoredPosition = new Vector2(0f, highlightEdge);
            var bronze = new GameObject("GoldBase", typeof(RectTransform), typeof(GameText)).GetComponent<GameText>();
            bronze.rectTransform.SetParent(band, false);
            bronze.rectTransform.anchorMin = Vector2.up;
            bronze.rectTransform.anchorMax = Vector2.one;
            bronze.rectTransform.sizeDelta = new Vector2(0f, heading.rectTransform.sizeDelta.y);
            bronze.rectTransform.anchoredPosition = new Vector2(0f, -highlightEdge);
            Style(bronze, textStyle, title, heading.fontSizeMax, Color.white);
            Gold(bronze);
            var bright = new Color32(255, 183, 54, 255);
            var dark = new Color32(126, 58, 5, 255);
            bronze.colorGradient = new VertexGradient(bright, bright, dark, dark);
            Line("GalaxyTagline", tagline, -73, 34, new Color32(130, 223, 255, 255));
            Line("GalaxyGuarantee", guarantee, -127, 40, Color.white);
            Show(false);

            // 创建居中单行文本。name（string）是节点名，value（string）是文案，y 和 size（float）
            // 分别是相对中心的纵向偏移与最大字号，color（Color）是字色。返回 GameText 供标题追加样式。
            GameText Line(string name, string value, float y, float size, Color color)
            {
                var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
                rect.SetParent(stage.transform, false);
                rect.anchorMin = new Vector2(0, .5f);
                rect.anchorMax = new Vector2(1, .5f);
                rect.sizeDelta = new Vector2(-358, size * 1.4f);
                rect.anchoredPosition = new Vector2(152, y);
                var label = rect.gameObject.AddComponent<GameText>();
                Style(label, textStyle, value, size, color);
                return label;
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

        /// <summary>统一页签和主标题的金色渐变与深色轮廓。</summary>
        /// <param name="label">GameText，要设置的标题控件。</param>
        /// <returns>void，设置共享材质和顶点颜色。</returns>
        private void Gold(GameText label)
        {
            var top = new Color32(255, 252, 160, 255);
            var bottom = new Color32(247, 146, 0, 255);
            label.fontSharedMaterial = titleInk;
            label.fontStyle = FontStyles.Bold;
            label.enableVertexGradient = true;
            label.colorGradient = new VertexGradient(top, top, bottom, bottom);
        }

        /// <summary>同步月光页签选中态和双人待机演出。</summary>
        /// <param name="visible">bool，当前选中月光召唤时传 true，切到其他卡池时传 false。</param>
        /// <returns>void，同步更新可见性及相机开关。</returns>
        internal void Show(bool visible)
        {
            if (!stage) return;
            stage.SetActive(visible);
            guides.Show(visible);
            if (!tab) return;
            selection.SetActive(visible);
            tab.transform.localScale = Vector3.one * (visible ? 1.1f : 1f);
            poster.color = visible ? Color.white : new Color32(160, 160, 160, 255);
            caption.color = visible ? Color.white : new Color32(160, 160, 160, 255);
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
            if (caption) caption.fontSharedMaterial = caption.font.material;
            if (titleInk) Object.Destroy(titleInk);
            stage = null;
        }
    }
}
