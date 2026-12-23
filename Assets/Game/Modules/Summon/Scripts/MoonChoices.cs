using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Summon
{
    // Use the confirmation overlay's own message surface, typography and press sprites.
    // The original purchase controls remain intact while a choice is being previewed.
    internal sealed class MoonChoices : IDisposable
    {
        internal sealed class Cell
        {
            internal string Id;
            internal BindingMap Avatar;
            internal GameButton Button;
            internal GameText Label;
            internal Image Element;
            internal CanvasGroup Group;
            internal Image Face => Avatar.Require<Image>("face");
        }

        private readonly SummonWindow view;
        private readonly RectTransform original, panel, content;
        private readonly ScrollRect scroll;
        private const float Pitch = 272;
        internal readonly List<Cell> Cells = new();
        internal readonly GameButton Confirm, Cancel;

        internal MoonChoices(SummonWindow view, int count, string title, string message, string remaining, string choose)
        {
            this.view = view;
            var hero = view.Panel("confirmHeroRow").transform;
            original = (RectTransform)hero.parent;
            original.gameObject.SetActive(false);
            panel = Object.Instantiate(original, original.parent, false);
            panel.name = "MoonChoices";
            panel.sizeDelta = new Vector2(0, 759);
            panel.anchoredPosition = Vector2.zero;
            Transform Copy(Transform source) => panel.GetChild(source.GetSiblingIndex());
            Copy(hero).gameObject.SetActive(false);
            Copy(view.Items("confirmPriceRow")).gameObject.SetActive(false);
            var header = Copy(view.Text("confirmTitle").transform.parent);
            var prompt = Copy(view.Text("confirmPrompt").transform.parent);
            header.GetComponentInChildren<GameText>(true).text = title;
            prompt.GetComponentInChildren<GameText>(true).text = message;
            ((RectTransform)header).anchoredPosition = new Vector2(0, -69);
            var divider = (RectTransform)panel.GetChild(header.GetSiblingIndex() + 1);
            divider.anchoredPosition = new Vector2(0, -130);
            ((RectTransform)prompt).anchoredPosition = new Vector2(0, -214);
            var hint = Object.Instantiate((RectTransform)prompt, panel, false);
            hint.name = "Remaining";
            hint.anchoredPosition = new Vector2(0, -539);
            var hintLabel = hint.GetComponentInChildren<GameText>(true);
            hintLabel.richText = true;
            hintLabel.fontSize = 26;
            hintLabel.color = new Color32(175, 207, 216, 255);
            hintLabel.text = remaining;

            GameButton ActionButton(string key, string name)
            {
                var button = Copy(view.Button(key).transform).GetComponent<GameButton>();
                button.name = name;
                var rect = (RectTransform)button.transform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, 78);
                button.onClick.RemoveAllListeners();
                button.interactable = true;
                return button;
            }
            Confirm = ActionButton("confirmYes", "MoonConfirm");
            Cancel = ActionButton("confirmNo", "MoonCancel");
            ApplyConfirmStyle(Confirm, view.Button("next"));
            Confirm.GetComponentInChildren<GameText>(true).text = choose;
            var viewport = new GameObject("Candidates", typeof(RectTransform), typeof(RectMask2D),
                typeof(ScrollRect)).GetComponent<RectTransform>();
            viewport.SetParent(panel, false);
            viewport.sizeDelta = new Vector2((count > 4 ? 3.75f : count) * Pitch, 245);
            viewport.anchoredPosition = new Vector2(0, -26);
            content = new GameObject("Heroes", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(viewport, false);
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(0, .5f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(count * Pitch, 245);
            scroll = viewport.GetComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = count > 4;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = Pitch * .5f;
            panel.gameObject.SetActive(true);
        }

        private static void ApplyConfirmStyle(GameButton button, GameButton green)
        {
            // Keep the message box pill contour and use the green summon action's two press states.
            var edge = button.image;
            var mask = edge.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;
            var fill = new GameObject("ConfirmFill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            fill.rectTransform.SetParent(edge.transform, false);
            fill.rectTransform.SetAsFirstSibling();
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.sizeDelta = Vector2.zero;
            fill.raycastTarget = false;
            fill.type = green.image.type;
            fill.sprite = green.image.sprite;
            fill.pixelsPerUnitMultiplier = green.image.pixelsPerUnitMultiplier;
            button.targetGraphic = fill;
            button.spriteState = green.spriteState;
        }

        internal Cell AddHero(string id)
        {
            var button = Object.Instantiate(view.Button("moonSelect"), content, false);
            button.name = "Pick" + char.ToUpperInvariant(id[0]) + id.Substring(1);
            button.onClick.RemoveAllListeners();
            button.interactable = true;
            button.gameObject.SetActive(true);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
            rect.anchoredPosition = new Vector2((Cells.Count + .5f) * Pitch, 32);
            var avatar = Object.Instantiate(view.MoonAvatar(""), rect, false);
            avatar.name = "Avatar";
            var element = Object.Instantiate(view.Image("moonElement"), rect, false);
            element.name = "Element";
            var label = Object.Instantiate(view.Text("moonName"), rect, false);
            label.name = "HeroName";
            label.rectTransform.anchoredPosition = new Vector2(0, -109);
            label.rectTransform.sizeDelta = new Vector2(Pitch - 8, 45);
            foreach (var image in avatar.GetComponentsInChildren<Graphic>(true)) image.raycastTarget = false;
            var cell = new Cell { Id = id, Avatar = avatar, Element = element, Button = button, Label = label,
                Group = button.gameObject.AddComponent<CanvasGroup>() };
            Cells.Add(cell);
            return cell;
        }

        internal void Highlight(string target, string current)
        {
            Confirm.interactable = target != current && Cells.Exists(c => c.Id == target && c.Button.interactable);
            for (int i = 0; i < Cells.Count; ++i)
            {
                var cell = Cells[i];
                bool active = cell.Id == target;
                cell.Group.alpha = active ? 1f : .65f;
                cell.Label.color = active && Cells.Count > 1 ? new Color32(255, 216, 120, 255) : Color.white;
                if (!active || !scroll.horizontal) continue;
                float start = content.anchoredPosition.x;
                scroll.StopMovement();
                content.anchoredPosition = new Vector2(Mathf.Clamp(start, -i * Pitch, scroll.viewport.rect.width - (i + 1) * Pitch), 0);
            }
        }

        public void Dispose()
        {
            if (original) original.gameObject.SetActive(true);
            if (!panel) return;
            panel.gameObject.SetActive(false);
            Object.Destroy(panel.gameObject);
        }
    }
}
