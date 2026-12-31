using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.BattleScene
{
    // 普通提示跟随血条。首领和阵亡提示可独立投影，避免血条隐藏时截断提示。
    internal sealed class BattleEffectWords : IDisposable
    {
        internal const string LayerName = "Effect Words";
        private const float Duration = 1.10f;
        private const float ActivationDuration = .62f;
        private const float FadeIn = .08f;
        private const float MaximumFirstStep = .10f;
        private const float MaximumHiddenSeconds = 4f;
        private const float FadeOut = .24f;
        private const float Spacing = 42f;
        private const float CaptionSize = 36f;
        private const float IconSize = 35f;
        private const float IconGap = 8f;
        private const float Baseline = -10f;
        private const float Rise = 28f;
        private const int Capacity = 8;
        private static readonly Vector2 MarkerOffset = new Vector2(12f, -63f);
        private static readonly Color Gold = new Color32(247, 218, 137, 255);
        private static readonly Color Violet = new Color32(242, 195, 235, 255);
        private readonly RectTransform marker, layer;
        internal RectTransform ActiveLayer => active.Count == 0 ? null : layer;
        private Canvas sortingCanvas;
        private readonly TMP_FontAsset font;
        private readonly Material outlinePreset;
        private readonly bool ownsLayer;
        private readonly List<Word> active = new List<Word>(Capacity);
        private readonly Stack<Word> available = new Stack<Word>(Capacity);
        private Material fallbackOutline;
        private float hiddenSeconds;

        public BattleEffectWords(RectTransform marker, TMP_FontAsset preferredFont, Material preferredOutline)
        {
            this.marker = marker;
            font = preferredFont ? preferredFont : TMP_Settings.defaultFontAsset;
            outlinePreset = font && preferredOutline && preferredOutline.mainTexture == font.atlasTexture ? preferredOutline : null;
            layer = marker.Find(global::AstralOath.Client.Core.NodeLabel.Path(LayerName)) as RectTransform;
            if (!layer)
            {
                // Older authored actors can still use their existing projected marker.
                layer = MakeRect(LayerName, marker);
                layer.anchoredPosition = MarkerOffset;
                ownsLayer = true;
            }
        }

        // detached 为 true 时将提示投影到独立层，不受血条透明度控制。无返回值。
        internal void SetDetached(bool detached)
        {
            // Never add a caption sibling to the team's slot-indexed markers.
            layer.SetParent(detached ? marker.parent.parent : marker, false);
            if (!detached) layer.localScale = Vector3.one;
            layer.gameObject.SetActive(!detached);
        }

        // visible 指本帧投影是否可见，同时沿用单位缩放。无返回值。
        internal void ShowDetachedLayer(bool visible)
        {
            if (layer.gameObject.activeSelf != visible) layer.gameObject.SetActive(visible);
            if (visible) layer.localScale = marker.localScale;
        }

        // 技能发动仅显示金色名称。状态图标和神器图标使用正常的提示时长。
        public void ShowActivation(string text) => Enqueue(text, null, Gold, ActivationDuration);

        public void Show(string text, Sprite icon, bool artifact) =>
            Enqueue(text, icon, artifact ? Violet : Gold, Duration);

        private void Enqueue(string text, Sprite icon, Color color, float lifetime)
        {
            if (!layer || string.IsNullOrWhiteSpace(text)) return;
            if (!sortingCanvas)
            {
                var hud = layer.parent.GetComponentInParent<Canvas>(true);
                if (hud)
                {
                    // Keep the caption group above units, particles and the normal battle HUD.
                    sortingCanvas = layer.gameObject.AddComponent<Canvas>();
                    sortingCanvas.overrideSorting = true;
                    sortingCanvas.sortingLayerID = hud.rootCanvas.sortingLayerID;
                    sortingCanvas.sortingOrder = Mathf.Min(short.MaxValue, hud.rootCanvas.sortingOrder + 1);
                }
            }
            if (active.Count == Capacity) Retire(0);
            var word = available.Count > 0 ? available.Pop() : CreateWord();
            word.Root.SetAsLastSibling();
            word.Root.gameObject.SetActive(true);
            word.Time = 0f;
            word.Text.text = text;
            word.Lifetime = lifetime;
            word.Text.color = color;
            word.Icon.sprite = icon;
            word.Icon.enabled = icon;
            float width = word.Text.GetPreferredValues(text).x;
            if (width <= 0f) width = CaptionSize * text.Length;
            word.Text.rectTransform.sizeDelta = new Vector2(width + 2f, Spacing);
            word.AlignIcon(null);
            word.Text.SetVerticesDirty();
            word.Root.anchoredPosition = Vector2.up * Baseline;
            word.Opacity.alpha = 0f;
            active.Add(word);
        }

        public void Tick(float delta)
        {
            // A skill can mask its unit through the entire impact. Keep the queued words
            // at their current progress until the projected actor marker is visible again.
            if (delta <= 0f || !layer || active.Count == 0) return;
            if (!layer.gameObject.activeInHierarchy)
            {
                hiddenSeconds += delta;
                if (hiddenSeconds >= MaximumHiddenSeconds) Clear();
                return;
            }
            hiddenSeconds = 0f;
            float nextRow = Baseline;
            for (int index = active.Count - 1; index >= 0; index--)
            {
                var word = active[index];
                // A long first frame includes time spent before this event existed.
                float step = word.Time == 0f ? Mathf.Min(delta, MaximumFirstStep) : delta;
                word.Time += step;
                if (word.Time >= word.Lifetime)
                {
                    Retire(index);
                    continue;
                }

                float position = Mathf.Max(nextRow, Baseline + Rise * (word.Time / word.Lifetime));
                word.Root.anchoredPosition = Vector2.up * position;
                nextRow = position + Spacing;
                word.Opacity.alpha = Mathf.Min(1f, Mathf.Min(word.Time / FadeIn, (word.Lifetime - word.Time) / FadeOut));
            }
        }

        public void Clear()
        {
            while (active.Count != 0) Retire(active.Count - 1);
            hiddenSeconds = 0f;
        }

        // 释放缓存和排版监听。无参数，返回 void。
        public void Dispose()
        {
            Clear();
            while (available.Count > 0)
            {
                var word = available.Pop();
                if (word.Text) word.Text.OnPreRenderText -= word.AlignIcon;
                if (word.Root) Destroy(word.Root.gameObject);
            }
            if (fallbackOutline) Destroy(fallbackOutline);
            if (ownsLayer && layer) Destroy(layer.gameObject);
            else
            {
                if (layer && marker && layer.parent != marker) SetDetached(false);
                if (sortingCanvas) Destroy(sortingCanvas);
            }
        }

        private void Retire(int index)
        {
            var word = active[index];
            active.RemoveAt(index);
            if (word.Root) word.Root.gameObject.SetActive(false);
            available.Push(word);
        }

        // 创建可复用的状态行。无参数，返回 Word，仅在文字生成网格时重新定位图标。
        private Word CreateWord()
        {
            var root = MakeRect("Effect Word", layer);
            var opacity = root.gameObject.AddComponent<CanvasGroup>();
            opacity.interactable = opacity.blocksRaycasts = false;
            var icon = MakeRect("Icon", root).gameObject.AddComponent<Image>();
            icon.rectTransform.sizeDelta = Vector2.one * IconSize;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            var text = MakeRect("Caption", root).gameObject.AddComponent<GameText>();
            if (font)
            {
                text.font = font;
                if (!outlinePreset && !fallbackOutline)
                {
                    // Keep older character profiles readable before their authored material is updated.
                    fallbackOutline = new Material(font.material) { name = "Battle Effect Word Outline (Fallback)" };
                    var shader = Shader.Find("TextMeshPro/Distance Field");
                    if (shader) fallbackOutline.shader = shader;
                    fallbackOutline.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
                    fallbackOutline.SetFloat(ShaderUtilities.ID_OutlineWidth, .19f);
                    fallbackOutline.SetFloat(ShaderUtilities.ID_FaceDilate, .29f);
                    if (!shader) fallbackOutline.EnableKeyword(ShaderUtilities.Keyword_Outline);
                }
                text.fontSharedMaterial = outlinePreset ? outlinePreset : fallbackOutline;
                text.UpdateMeshPadding();
            }
            text.fontSize = CaptionSize;
            text.alignment = TextAlignmentOptions.Center;
            text.fontStyle = FontStyles.Normal;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = false;
            text.raycastTarget = false;
            var word = new Word { Root = root, Opacity = opacity, Text = text, Icon = icon };
            text.OnPreRenderText += word.AlignIcon;
            return word;
        }

        private static RectTransform MakeRect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(name), typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        private static void Destroy(Object value)
        {
            if (Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }

        private sealed class Word
        {
            internal RectTransform Root;
            internal CanvasGroup Opacity;
            internal GameText Text;
            internal Image Icon;
            internal float Time, Lifetime;

            // info 为 TMP 完成排版后的网格，首次可为空。按最左字形含描边留出间隔，文字仍位于角色中心，返回 void。
            internal void AlignIcon(TMP_TextInfo info)
            {
                if (!Icon.enabled) return;
                float left = -.5f * Text.rectTransform.rect.width;
                if (info != null)
                    for (int i = 0; i < info.characterCount; i++)
                    {
                        var glyph = info.characterInfo[i];
                        if (!glyph.isVisible) continue;
                        var vertices = info.meshInfo[glyph.materialReferenceIndex].vertices;
                        left = Mathf.Min(left, vertices[glyph.vertexIndex].x);
                    }
                Icon.rectTransform.anchoredPosition = new Vector2(left - IconSize * .5f - IconGap, 0f);
            }
        }
    }
}
