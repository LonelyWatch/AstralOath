using System;
using System.Collections.Generic;
using System.Globalization;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    internal sealed partial class BattleTurnHud
    {
        private const float OrdinaryScale = 1.08f;
        private const float HealingScale = .90f;
        private const float GlyphBounce = 0.16f;
        private const float GlyphStagger = 0.036f;
        // 在 60 帧下每隔约 3 帧弹起一位。长数字压缩间隔，避免末位拖到下一击。
        private const float WaveBounce = .15f;
        private const float WaveStep = .052f;
        private const float MaximumWaveDelay = .208f;
        private const float HealingHold = .46f;
        private const float NumberHold = 0.29f;
        private const float NumberFade = 0.14f;
        // 实战样本末击至追加约 0.87～0.97 秒。下一笔跳出时，上一笔只保留四分之一的不透明度。
        internal const float AdditionalDamageInterval = .90f;
        internal const float FadeBeforeAdditional = AdditionalDamageInterval - NumberFade * .75f;
        private const float ComboHold = 0.46f;
        private const float ComboFade = 0.19f;
        private static readonly Color CriticalTop = new Color32(255, 68, 58, 255);
        private static readonly Color CriticalBottom = new Color32(255, 255, 99, 255);
        private static readonly Color DamageBottom = new Color32(139, 139, 139, 255);
        private static readonly Color HealingTop = new Color32(228, 255, 215, 255);
        private static readonly Color HealingBottom = new Color32(39, 234, 36, 255);
        private readonly List<Feedback> impactLabels = new List<Feedback>();
        private readonly Dictionary<string, DamageTotal> damageTotals = new Dictionary<string, DamageTotal>(StringComparer.Ordinal);
        private int hitCount;
        private HitCombo hitCombo;

        internal bool HasImpactFeedback => hitCombo != null && hitCombo.Root.gameObject.activeSelf ||
            impactLabels.Exists(item => item.Root.gameObject.activeSelf);

        internal void BeginFeedbackAction() => damageTotals.Clear();

        internal void ResetFeedbackCombo()
        {
            hitCount = 0;
            if (hitCombo != null)
                hitCombo.Root.gameObject.SetActive(false);
        }

        internal void ShowImpact(BattleFlowEvent item, RectTransform anchor, Vector3 targetWorld, Camera worldCamera)
        {
            if (item.Kind == BattleFlowEventKind.Damage)
                ShowDamageHit(item.TargetId, item.Amount, item.HitKind, anchor, targetWorld, worldCamera);
            else if (item.Kind == BattleFlowEventKind.Healing && anchor && item.CalculatedHealing > 0)
                ShowNumber(AcquireFeedback(), item.TargetId, item.CalculatedHealing, BattleHitKind.None, true, anchor, targetWorld, worldCamera);
        }

        internal void ShowStandaloneLoss(BattleFlowEvent item, RectTransform anchor, Vector3 targetWorld, Camera worldCamera,
            bool followedByAdditional = false)
        {
            if (!anchor || item.Amount <= 0) return;
            var popup = AcquireFeedback();
            ShowNumber(popup, item.TargetId, item.Amount, BattleHitKind.None, false, anchor, targetWorld, worldCamera);
            if (followedByAdditional) popup.FadeStart = Mathf.Max(popup.FadeStart, FadeBeforeAdditional);
        }

        internal void ShowDamageHit(string targetId, int amount, BattleHitKind hitKind,
            RectTransform anchor, Vector3 targetWorld, Camera worldCamera)
        {
            if (!anchor || amount < 0)
                return;
            RecordComboHit();
            if (amount == 0)
                return;
            if (!damageTotals.TryGetValue(targetId, out var total))
            {
                total = new DamageTotal();
                damageTotals.Add(targetId, total);
            }

            total.Amount += amount;
            if ((int)hitKind > (int)total.Kind)
                total.Kind = hitKind;
            if (total.Label == null)
            {
                total.Label = AcquireFeedback();
                total.Label.Total = total;
            }

            ShowNumber(total.Label, targetId, total.Amount, total.Kind, false, anchor, targetWorld, worldCamera);
        }

        internal void HoldDamageFeedback(string targetId, float seconds)
        {
            if (damageTotals.TryGetValue(targetId, out var total) && total.Label != null)
                total.Label.FadeStart = Mathf.Max(total.Label.FadeStart, seconds);
            if (hitCombo != null) hitCombo.Hold = Mathf.Max(hitCombo.Hold, seconds);
        }

        private Feedback AcquireFeedback()
        {
            var popup = impactLabels.Find(candidate => !candidate.Root.gameObject.activeSelf);
            if (popup != null)
                return popup;

            var root = Rect(feedbackLayer, "Feedback", Vector2.zero, Vector2.zero);
            var amount = Text(root, "Impact", "", Vector2.zero, new Vector2(450f, 110f), 54f, numberSource, material: numberSource.font.material);
            if (damageFont)
            {
                amount.font = damageFont;
                amount.fontSharedMaterial = damageFont.material;
            }
            popup = new Feedback(root, amount, AddFeedbackAlpha(root));
            impactLabels.Add(popup);
            return popup;
        }

        // popup 为复用的数字节点，targetId、amount、kind、healing 为目标、数值、命中类型和治疗标记。
        // anchor 为备用界面挂点，targetWorld、worldCamera 为世界坐标和投影相机。返回 void，重置字号、渐变及动画。
        private void ShowNumber(Feedback popup, string targetId, long amount, BattleHitKind kind, bool healing,
            RectTransform anchor, Vector3 targetWorld, Camera worldCamera)
        {
            popup.Root.name = global::AstralOath.Client.Core.NodeLabel.Format(targetId);
            popup.Root.SetAsLastSibling();
            popup.Anchor = anchor;
            popup.WorldPoint = targetWorld;
            popup.Camera = worldCamera;
            popup.Elapsed = 0f;

            bool critical = kind == BattleHitKind.Critical;
            // A crushing hit keeps the ordinary white/gray gradient. Only its footprint changes.
            float scale = healing ? HealingScale : kind switch
            {
                BattleHitKind.Miss => .88f,
                BattleHitKind.Crushing => OrdinaryScale * 1.25f,
                BattleHitKind.Critical => 1.5f,
                _ => OrdinaryScale
            };
            popup.BounceHeight = healing ? 74f : critical ? 110f : 64f;
            popup.Healing = healing;
            popup.Critical = critical;
            popup.Top = healing ? HealingTop : critical ? CriticalTop : Color.white;
            popup.Bottom = healing ? HealingBottom : critical ? CriticalBottom : DamageBottom;
            string digits = (healing ? "+" : "") + amount.ToString(CultureInfo.InvariantCulture);
            popup.GlyphCount = digits.Length != 0 && LayoutGlyphs(popup, digits, scale) ? digits.Length : 0;
            for (int index = popup.GlyphCount; index < popup.Glyphs.Count; index++)
                popup.Glyphs[index].gameObject.SetActive(false);

            float lastDigitDelay = Mathf.Max(DigitDelay(0, popup), DigitDelay(popup.GlyphCount - 1, popup));
            popup.FadeStart = popup.BounceSeconds + lastDigitDelay + (healing ? HealingHold : NumberHold);
            popup.Amount.gameObject.SetActive(popup.GlyphCount == 0 && digits.Length != 0);
            popup.Amount.text = popup.GlyphCount == 0 ? digits : "";
            popup.Amount.fontSize = 54f * scale;
            popup.Amount.color = Color.white;
            popup.Amount.enableVertexGradient = true;
            popup.Amount.colorGradient = new TMPro.VertexGradient(popup.Top, popup.Top, popup.Bottom, popup.Bottom);
            popup.Root.gameObject.SetActive(true);
            AnimateFeedback(popup);
        }

        private bool LayoutGlyphs(Feedback popup, string digits, float scale)
        {
            if (!damageFont || !damageFont.atlasTexture)
                return false;

            var characters = damageFont.characterLookupTable;
            float width = 0f;
            for (int index = 0; index < digits.Length; index++)
            {
                if (!characters.TryGetValue(digits[index], out var character))
                    return false;
                var metrics = character.glyph.metrics;
                width += index < digits.Length - 1 ? metrics.horizontalAdvance : metrics.horizontalBearingX + metrics.width;
            }

            var atlas = damageFont.atlasTexture;
            float x = -width * 0.5f;
            for (int index = 0; index < digits.Length; index++)
            {
                if (index == popup.Glyphs.Count)
                {
                    var rect = Rect(popup.Root, "Damage Glyph", Vector2.zero, Vector2.zero);
                    var graphic = rect.gameObject.AddComponent<DamageFeedbackGlyph>();
                    graphic.raycastTarget = false;
                    popup.Glyphs.Add(graphic);
                }

                var glyph = characters[digits[index]].glyph;
                var image = popup.Glyphs[index];
                var bounds = glyph.glyphRect;
                var metrics = glyph.metrics;
                image.texture = atlas;
                image.uvRect = new UnityEngine.Rect((float)bounds.x / atlas.width, (float)bounds.y / atlas.height,
                    (float)bounds.width / atlas.width, (float)bounds.height / atlas.height);
                image.rectTransform.sizeDelta = new Vector2(metrics.width, metrics.height) * scale;
                image.RestPosition = new Vector2((x + metrics.horizontalBearingX + metrics.width * 0.5f) * scale, 0f);
                image.gameObject.SetActive(true);
                x += metrics.horizontalAdvance;
            }
            return true;
        }

        // delta 为战斗表现秒数。换波行进时只推进飘字和连击，不推进隐藏的行动条。
        internal void TickFeedback(float delta)
        {
            foreach (var popup in impactLabels)
            {
                if (!popup.Root.gameObject.activeSelf)
                    continue;
                popup.Elapsed += delta;
                if (popup.Elapsed >= popup.FadeStart + NumberFade)
                {
                    popup.Root.gameObject.SetActive(false);
                    if (popup.Total != null)
                        popup.Total.Label = null;
                    popup.Total = null;
                    popup.Anchor = null;
                    popup.Camera = null;
                    continue;
                }
                AnimateFeedback(popup);
            }
            if (hitCombo != null && hitCombo.Root.gameObject.activeSelf)
            {
                hitCombo.Elapsed += delta;
                hitCombo.Alpha.alpha = 1f - Mathf.InverseLerp(hitCombo.Hold, hitCombo.Hold + ComboFade, hitCombo.Elapsed);
                hitCombo.Root.localScale = Vector3.one * Mathf.Lerp(1.13f, 1f, hitCombo.Elapsed / 0.10f);
                if (hitCombo.Elapsed >= hitCombo.Hold + ComboFade)
                    hitCombo.Root.gameObject.SetActive(false);
            }
        }

        private void AnimateFeedback(Feedback popup)
        {
            if (popup.Camera && RectTransformUtility.ScreenPointToWorldPointInRectangle(feedbackLayer,
                popup.Camera.WorldToScreenPoint(popup.WorldPoint), popup.Camera, out var uiPoint))
                popup.Root.position = uiPoint;
            else if (popup.Anchor)
                popup.Root.position = popup.Anchor.position;

            popup.Alpha.alpha = 1f - Mathf.InverseLerp(popup.FadeStart, popup.FadeStart + NumberFade, popup.Elapsed);
            // 暴击先显示红黄渐变，末位起跳时整组短暂提亮。多段累计命中会重置同一组的时钟。
            float flash = 0f;
            if (popup.Critical)
            {
                float peak = DigitDelay(popup.GlyphCount - 1, popup) + .056f;
                flash = .68f * Mathf.Clamp01(1f - Mathf.Abs(popup.Elapsed - peak) / .05f);
            }
            for (int index = 0; index < popup.GlyphCount; index++)
            {
                var image = popup.Glyphs[index];
                float phase = Mathf.Clamp01((popup.Elapsed - DigitDelay(index, popup)) / popup.BounceSeconds);
                float y;
                if (popup.Critical || popup.Healing)
                {
                    // 未起跳的字形留在基线上，先亮出完整数值，再从左到右逐位弹起。
                    y = popup.BounceHeight * (4f * phase * (1f - phase));
                    image.rectTransform.localScale = Vector3.one * (1f + .10f * Mathf.Sin(phase * Mathf.PI));
                }
                else
                {
                    float rise = Mathf.InverseLerp(0f, 0.40f, phase);
                    float fall = Mathf.InverseLerp(0.40f, 1f, phase);
                    y = phase < 0.40f
                        ? Mathf.Lerp(-12f, popup.BounceHeight, rise * (2f - rise))
                        : Mathf.Lerp(popup.BounceHeight, 0f, fall * (2f - fall));
                    image.rectTransform.localScale = Vector3.one * (Mathf.Lerp(0.86f, 1f, phase) + 0.17f * Mathf.Sin(phase * Mathf.PI));
                }
                image.rectTransform.anchoredPosition = image.RestPosition + Vector2.up * y;
                image.SetGradient(Color.Lerp(popup.Top, Color.white, flash), Color.Lerp(popup.Bottom, Color.white, flash));
            }
        }

        // index 为字形在数字中的下标，popup 为所属提示。返回 float，表示该字形相对首字形的延迟秒数。
        private static float DigitDelay(int index, Feedback popup)
        {
            int count = popup.GlyphCount;
            if (count <= 1)
                return 0f;
            if (popup.Healing || popup.Critical)
                return index * Mathf.Min(WaveStep, MaximumWaveDelay / (count - 1));
            float distanceFromCenter = Mathf.Abs(index - (count - 1) * 0.5f);
            float outsideDelay = Mathf.Min(4f, Mathf.Floor(distanceFromCenter)) * GlyphStagger;
            return outsideDelay + (index % 2 == 0 ? 0f : GlyphStagger * 0.55f);
        }

        private void RecordComboHit()
        {
            hitCount++;
            if (hitCount < 2 || !sprites.TryGetValue("game_eff_dmg_hits", out var caption) || !caption)
                return;
            if (hitCombo == null)
            {
                Sprite[] archivedDigits = null;
                if (!comboFont)
                {
                    // Old signed HUD art stores each digit as a sprite.
                    archivedDigits = new Sprite[10];
                    for (int index = 0; index < archivedDigits.Length; index++)
                        if (!sprites.TryGetValue("game_eff_dmg_p" + index, out archivedDigits[index]) || !archivedDigits[index])
                            return;
                }
                var root = Rect(feedbackLayer, "Hit Combo", Vector2.zero, Vector2.zero);
                root.anchorMin = root.anchorMax = Vector2.up;
                root.anchoredPosition = new Vector2(0f, -276f);
                var backdrop = ComboImage(root, "Combo Backdrop", new Vector2(205f, 50f));
                SetComboSprite(backdrop, sprites.GetValueOrDefault("ef_blood03"));
                SetComboSprite(ComboImage(root, "Combo Caption", new Vector2(215f, 42f)), caption);
                GameText digits = null;
                if (comboFont)
                {
                    digits = Rect(root, "Combo Digits", Vector2.zero, Vector2.zero).gameObject.AddComponent<GameText>();
                    BitmapDigitLayout.Configure(digits, comboFont);
                    // The original creates the ones Sprite first, then draws the tens over it.
                    digits.geometrySortingOrder = VertexSortingOrder.Reverse;
                }
                hitCombo = new HitCombo(root, AddFeedbackAlpha(root), digits, archivedDigits);
            }

            string number = hitCount.ToString(CultureInfo.InvariantCulture);
            if (hitCombo.Digits)
            {
                for (int index = 0; index < number.Length; index++)
                {
                    int fromRight = number.Length - index - 1;
                    var center = new Vector2(130f - fromRight * 40f, 42f) * SourceScale;
                    var glyph = comboFont.characterLookupTable[number[index]].glyph.glyphRect;
                    var size = new Vector2(glyph.width, glyph.height) * SourceScale;
                    hitCombo.Positions[index] = new Rect(center - size * .5f, size);
                }
                hitCombo.Digits.text = number;
            }
            else hitCombo.ShowArchivedDigits(number);
            hitCombo.Elapsed = 0f;
            hitCombo.Hold = ComboHold;
            hitCombo.Alpha.alpha = 1f;
            hitCombo.Root.localScale = Vector3.one * 1.13f;
            hitCombo.Root.SetAsLastSibling();
            hitCombo.Root.gameObject.SetActive(true);
        }

        private static Image ComboImage(RectTransform root, string name, Vector2 sourcePosition)
        {
            var image = Rect(root, name, sourcePosition * SourceScale, Vector2.zero).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        private static void SetComboSprite(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.enabled = sprite;
            if (sprite)
                image.rectTransform.sizeDelta = sprite.rect.size * SourceScale;
        }

        private static CanvasGroup AddFeedbackAlpha(RectTransform root)
        {
            var alpha = root.gameObject.AddComponent<CanvasGroup>();
            alpha.blocksRaycasts = false;
            alpha.interactable = false;
            return alpha;
        }

        private sealed class DamageTotal
        {
            internal long Amount;
            internal BattleHitKind Kind;
            internal Feedback Label;
        }

        private sealed class Feedback
        {
            internal Feedback(RectTransform root, GameText amount, CanvasGroup alpha)
            {
                Root = root;
                Amount = amount;
                Alpha = alpha;
            }

            internal RectTransform Root { get; }
            internal GameText Amount { get; }
            internal CanvasGroup Alpha { get; }
            internal List<DamageFeedbackGlyph> Glyphs { get; } = new List<DamageFeedbackGlyph>();
            internal RectTransform Anchor;
            internal Vector3 WorldPoint;
            internal Camera Camera;
            internal DamageTotal Total;
            internal int GlyphCount;
            internal float Elapsed;
            internal float FadeStart;
            internal float BounceSeconds => Healing || Critical ? WaveBounce : GlyphBounce;
            internal float BounceHeight;
            internal bool Healing, Critical;
            internal Color Top;
            internal Color Bottom;
        }

        private sealed class HitCombo
        {
            private readonly Sprite[] archivedDigits;
            private readonly List<Image> archivedImages = new List<Image>();

            internal HitCombo(RectTransform root, CanvasGroup alpha, GameText digits, Sprite[] archivedDigits)
            {
                Root = root;
                Alpha = alpha;
                Digits = digits;
                this.archivedDigits = archivedDigits;
                if (digits) digits.OnPreRenderText += text => BitmapDigitLayout.Place(text, Positions);
            }

            internal RectTransform Root { get; }
            internal CanvasGroup Alpha { get; }
            internal GameText Digits { get; }
            internal Rect[] Positions { get; } = new Rect[10];
            internal float Elapsed;
            internal float Hold;

            internal void ShowArchivedDigits(string number)
            {
                for (int index = 0; index < number.Length; index++)
                {
                    if (index == archivedImages.Count)
                        archivedImages.Add(ComboImage(Root, "Combo Digit", new Vector2(130f - index * 40f, 42f)));
                    var image = archivedImages[index];
                    SetComboSprite(image, archivedDigits[number[number.Length - index - 1] - '0']);
                    image.gameObject.SetActive(true);
                }
                for (int index = number.Length; index < archivedImages.Count; index++)
                    archivedImages[index].gameObject.SetActive(false);
            }
        }
    }
}
