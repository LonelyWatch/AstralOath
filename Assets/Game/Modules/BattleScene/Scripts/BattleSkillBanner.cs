using System.Collections.Generic;
using AstralOath.Client.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    internal sealed class BattleSkillBanner
    {
        private const float EntranceSeconds = .13f;
        private const float VisibleSeconds = 1.8f;
        private const float ExitSeconds = .18f;
        private readonly Vector2 home;
        private readonly RectTransform root;
        private readonly CanvasGroup visibility;
        private readonly Image icon;
        private readonly GameText casterName;
        private readonly GameText skillName;
        private readonly GameObject waveLabel, wavePlate;
        private bool restoreWaveLabel, restoreWavePlate;
        private float elapsed;

        internal BattleSkillBanner(RectTransform topBar, GameText style, IReadOnlyDictionary<string, Sprite> sprites)
            : this(topBar, style, sprites, null) { }

        internal BattleSkillBanner(RectTransform topBar, GameText style, IReadOnlyDictionary<string, Sprite> sprites, DungeonWaveArt dungeon)
        {
            var dungeonPlate = dungeon ? dungeon.skillBanner : null;
            // game_eff_skill.csb at 1.5 design units per source pixel. Its two gold rules
            // are already in the sprite, and the dungeon counters stay above the top rule.
            home = dungeonPlate ? new Vector2(-1.5f, -21f) : new Vector2(12f, dungeon ? -96f : -51f);
            root = Rect(topBar, "Skill Use Banner", home, dungeonPlate ? new Vector2(540f, 186f) : new Vector2(360f, 80f));
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            var parentCanvas = topBar.GetComponentInParent<Canvas>(true);
            if (parentCanvas) canvas.sortingLayerID = parentCanvas.sortingLayerID;
            canvas.sortingOrder = BattleHud.SkillBannerOrder;
            visibility = root.gameObject.AddComponent<CanvasGroup>();
            visibility.blocksRaycasts = false;
            visibility.interactable = false;

            if (dungeonPlate)
            {
                var plate = Art(root, "Skill Plate", dungeonPlate, Vector2.zero, root.sizeDelta);
                plate.color = new Color32(255, 255, 255, 242);
                // Keep the node centre at (48,80) in the original top-left coordinates;
                // the transparent padding belongs to each individual skill sprite.
                icon = Art(root, "Skill Icon", null, new Vector2(13.5f, -36f), new Vector2(120f, 126f));
                // The localized TMP glyphs sit one source pixel higher than the original text.
                casterName = Label(root, style, "Caster Name", new Vector2(135f, -55f), 29.16f, new Color32(196, 153, 99, 255));
                skillName = Label(root, style, "Skill Name", new Vector2(133.5f, -91f), 27f, Color.white);
            }
            else
            {
                if (!dungeon)
                {
                    waveLabel = topBar.Find(global::AstralOath.Client.Core.NodeLabel.Path("Wave"))?.gameObject;
                    wavePlate = topBar.Find(global::AstralOath.Client.Core.NodeLabel.Path("Wave Plate"))?.gameObject;
                }
                var plate = Art(root, "Black Gold Plate", sprites.GetValueOrDefault("_box_black_gold"),
                    new Vector2(-65f, 35f), new Vector2(432f, 150f));
                if (plate.sprite && plate.sprite.border.sqrMagnitude > 0f) plate.type = Image.Type.Sliced;
                var line = sprites.GetValueOrDefault("_bar_1");
                var warm = new Color32(203, 168, 106, 160);
                Art(root, "Top Rule", line, new Vector2(74f, 4f), new Vector2(222f, 15f)).color = warm;
                Art(root, "Bottom Rule", line, new Vector2(74f, -74f), new Vector2(222f, 15f)).color = warm;
                icon = Art(root, "Skill Icon", null, new Vector2(0f, -1f), new Vector2(79f, 79f));
                casterName = Label(root, style, "Caster Name", new Vector2(96f, -6f), 22f, new Color32(215, 183, 124, 255));
                skillName = Label(root, style, "Skill Name", new Vector2(96f, -37f), 25f, Color.white);
            }
            icon.preserveAspect = true;
            Hide();
        }

        internal void Show(string caster, string skill, Sprite image)
        {
            if (!root.gameObject.activeSelf)
            {
                restoreWaveLabel = HideIfVisible(waveLabel);
                restoreWavePlate = HideIfVisible(wavePlate);
            }
            casterName.text = caster;
            skillName.text = skill;
            icon.sprite = image;
            icon.enabled = image;
            elapsed = 0f;
            visibility.alpha = 1f;
            root.anchoredPosition = home + Vector2.left * 22f;
            root.gameObject.SetActive(true);
        }

        internal void Tick(float delta, bool cutin)
        {
            if (!root.gameObject.activeSelf) return;
            elapsed += delta;
            float exit = Mathf.Clamp01((elapsed - VisibleSeconds) / ExitSeconds);
            if (exit >= 1f)
            {
                Hide();
                return;
            }
            float entry = Mathf.Clamp01(elapsed / EntranceSeconds);
            root.anchoredPosition = home + Vector2.left * (22f * (1f - entry) + 32f * exit);
            visibility.alpha = cutin ? 0f : 1f - exit;
        }

        internal void Hide()
        {
            root.gameObject.SetActive(false);
            if (restoreWaveLabel && waveLabel) waveLabel.SetActive(true);
            if (restoreWavePlate && wavePlate) wavePlate.SetActive(true);
            restoreWaveLabel = restoreWavePlate = false;
        }

        private static bool HideIfVisible(GameObject item)
        {
            if (!item || !item.activeSelf) return false;
            item.SetActive(false);
            return true;
        }

        internal void Dispose()
        {
            if (!root) return;
            Hide();
            root.SetParent(null, false);
            Object.Destroy(root.gameObject);
        }

        private static RectTransform Rect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(name), typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Image Art(Transform parent, string name, Sprite sprite, Vector2 position, Vector2 size)
        {
            var image = Rect(parent, name, position, size).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.enabled = sprite;
            image.raycastTarget = false;
            return image;
        }

        private static GameText Label(Transform parent, GameText style, string name, Vector2 position, float size, Color color)
        {
            // TMP uses the font's ascent/descent for ellipsis. A 32-unit row can elide even a short CJK name.
            var text = Rect(parent, name, position, new Vector2(258f, 40f)).gameObject.AddComponent<GameText>();
            text.font = style.font;
            text.fontSharedMaterial = style.fontSharedMaterial;
            text.fontSize = size;
            text.enableAutoSizing = true;
            text.fontSizeMin = 14f;
            text.fontSizeMax = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            return text;
        }
    }
}
