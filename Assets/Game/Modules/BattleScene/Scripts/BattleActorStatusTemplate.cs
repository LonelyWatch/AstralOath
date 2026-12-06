using System;
using System.Globalization;
using AstralOath.Client.Common;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    /// <summary>Actor-owned authoring data. Visible markers are owned by the battle View under its shared Canvas.</summary>
    [DisallowMultipleComponent]
    public sealed class BattleActorStatusTemplate : MonoBehaviour
    {
        [SerializeField] private RectTransform markerTemplate;
        [SerializeField] private BattleUnitPresentationProfile profile;

        public BattleUnitPresentationProfile Profile => profile;

        public GameObject CreateMarker(Transform team, string slotName)
        {
            if (!markerTemplate || !markerTemplate.IsChildOf(transform) || markerTemplate.gameObject.activeSelf)
                throw new InvalidOperationException("BattleActor requires an inactive child status template.");
            if (!(team is RectTransform) || !team.GetComponentInParent<Canvas>())
                throw new ArgumentException("Actor status markers require the battle's shared Canvas.", nameof(team));
            if (string.IsNullOrWhiteSpace(slotName)) throw new ArgumentException("A slot name is required.", nameof(slotName));

            var marker = Instantiate(markerTemplate.gameObject, team, false);
            marker.name = global::AstralOath.Client.Core.NodeLabel.Format(slotName);
            marker.SetActive(true);
            return marker;
        }
    }

    internal sealed class BattleTargetBadge
    {
        private readonly Image background;
        private readonly GameText digit;
        private readonly GameButton button;
        private readonly UnityAction click;

        internal BattleTargetBadge(RectTransform parent, Vector2 position, Vector2 size, TMP_FontAsset font, UnityAction click = null,
            Vector2? digitOffset = null)
        {
            this.click = click;
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Target Number"), typeof(RectTransform), typeof(Image));
            root.SetActive(false);
            Root = (RectTransform)root.transform;
            Root.SetParent(parent, false);
            Root.anchoredPosition = position;
            Root.sizeDelta = size;
            background = root.GetComponent<Image>();
            background.raycastTarget = click != null;
            background.preserveAspect = true;
            var number = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Number"), typeof(RectTransform), typeof(GameText));
            var numberRect = (RectTransform)number.transform;
            numberRect.SetParent(Root, false);
            numberRect.anchoredPosition = digitOffset ?? new Vector2(0, 1f);
            numberRect.sizeDelta = new Vector2(size.x * .65f, size.y * .68f);
            digit = number.GetComponent<GameText>();
            BitmapDigitLayout.Configure(digit, font);
            var bounds = new Rect[1];
            digit.OnPreRenderText += text =>
            {
                if (text.characterCount == 0) return;
                var glyph = font.characterLookupTable[text.characterInfo[0].character].glyph.glyphRect;
                var available = digit.GetPixelAdjustedRect();
                float scale = Mathf.Min(available.width / glyph.width, available.height / glyph.height);
                var ink = new Vector2(glyph.width, glyph.height) * scale;
                bounds[0] = new Rect(available.center - ink * .5f, ink);
                BitmapDigitLayout.Place(text, bounds);
            };
            if (click == null) return;
            button = root.AddComponent<GameButton>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.FeedbackSound = GameUiFeedback.Sound.Silent;
            button.onClick.AddListener(click);
        }

        internal RectTransform Root { get; }
        internal bool IsShown => Root.gameObject.activeSelf;

        internal void Show(Sprite art, int rank)
        {
            bool visible = art && rank > 0;
            if (visible)
            {
                background.sprite = art;
                digit.text = rank.ToString(CultureInfo.InvariantCulture);
            }
            if (Root.gameObject.activeSelf != visible) Root.gameObject.SetActive(visible);
        }

        internal void RemoveClick()
        {
            if (button) button.onClick.RemoveListener(click);
        }
    }
}
