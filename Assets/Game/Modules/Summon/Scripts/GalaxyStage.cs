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
        private GameObject stage;

        internal GalaxyStage(SummonWindow view, GameButton tab, string title, string tagline, string guarantee)
        {
            // The binder owns a copy of the covenant tab, including its original clip and selection rim.
            this.tab = tab;
            selection = tab.transform.GetChild(view.Panel("covenantSelected").transform.GetSiblingIndex()).gameObject;
            var clip = tab.GetComponentInChildren<Mask>(true).transform;
            poster = clip.GetChild(view.Image("covenantPoster").transform.GetSiblingIndex()).GetComponent<Image>();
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

            // The covenant portrait slots are baked into its background. Retain only its cover layout.
            stage = Object.Instantiate(view.Panel("covenantBackdrop"), view.Panel("mainPage").transform, false);
            stage.name = "GalaxyStage";
            stage.SetActive(false);
            stage.transform.SetSiblingIndex(view.Panel("upBackdrop").transform.GetSiblingIndex() + 1);
            var sky = stage.GetComponentInChildren<Image>(true);
            sky.gameObject.name = "VioletSky";
            sky.sprite = view.Image("moonBackdrop").sprite;
            sky.GetComponent<AspectRatioFitter>().aspectRatio = sky.sprite.rect.width / sky.sprite.rect.height;
            sky.raycastTarget = false;
            // The star field on the summon banner is free of those slots. Bleed its rounded edges off screen.
            var stars = Object.Instantiate(sky, stage.transform, false);
            stars.gameObject.name = "Starlight";
            stars.sprite = poster.sprite;
            stars.GetComponent<AspectRatioFitter>().aspectRatio = stars.sprite.rect.width / stars.sprite.rect.height;
            stars.rectTransform.localScale = Vector3.one * 1.22f;
            stars.color = new Color32(210, 104, 225, 65);

            // 1080-high canvas. Centre the three lines in the space beside the 310-unit sidebar.
            var shadow = Line("GalaxyShadow", title, 50, 156, new Color32(27, 17, 80, 206));
            shadow.fontSharedMaterial = titleInk;
            var heading = Line("GalaxyTitle", title, 55, 156, Color.white);
            Gold(heading);
            Line("GalaxyTagline", tagline, -73, 32, new Color32(130, 223, 255, 255));
            Line("GalaxyGuarantee", guarantee, -127, 33, Color.white);
            Show(false);

            GameText Line(string name, string value, float y, float size, Color color)
            {
                var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
                rect.SetParent(stage.transform, false);
                rect.anchorMin = new Vector2(0, .5f);
                rect.anchorMax = new Vector2(1, .5f);
                rect.sizeDelta = new Vector2(-358, size * 1.4f);
                rect.anchoredPosition = new Vector2(155, y);
                var label = rect.gameObject.AddComponent<GameText>();
                Style(label, textStyle, value, size, color);
                return label;
            }
        }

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

        private void Gold(GameText label)
        {
            var top = new Color32(255, 253, 133, 255);
            var bottom = new Color32(236, 126, 0, 255);
            label.fontSharedMaterial = titleInk;
            label.fontStyle = FontStyles.Normal;
            label.enableVertexGradient = true;
            label.colorGradient = new VertexGradient(top, top, bottom, bottom);
        }

        internal void Show(bool visible)
        {
            if (!stage) return;
            stage.SetActive(visible);
            if (!tab) return;
            selection.SetActive(visible);
            tab.transform.localScale = Vector3.one * (visible ? 1.1f : 1f);
            poster.color = visible ? new Color32(227, 60, 215, 255) : new Color32(142, 38, 135, 255);
            caption.color = visible ? Color.white : new Color32(160, 160, 160, 255);
        }

        internal void Dispose()
        {
            if (stage)
            {
                Show(false);
                Object.Destroy(stage);
            }
            if (caption) caption.fontSharedMaterial = caption.font.material;
            if (titleInk) Object.Destroy(titleInk);
            stage = null;
        }
    }
}
