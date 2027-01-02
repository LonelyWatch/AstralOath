using System;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    // Owned by the unit's presentation View. Never changes authoritative health or actor transforms.
    internal sealed class BattleUnitStatusPresentation : IDisposable
    {
        // hp_bar.csb uses the neutral 2x6 game_hud_bar_sh strip for both sh and hp_red.
        // The texture itself supplies the 241/220 brightness and single-pixel highlight.
        private static readonly Color32 TrailFlashColor = new Color32(255, 255, 153, 255);
        // hp_bar.csb 的 2×6 hp_dhp 为纯色，unit_plate.csb 的 hp/dhp 在进度纹理上使用相同颜色。
        internal static readonly Color32 InjuryTint = new Color32(129, 50, 45, 255);
        // 1x, 60 Hz reference at 12:53.233 (hero) and 13:14.633 (boss).
        // Use action time even when rendering at a different frame rate.
        // First visible retraction step at frame 30 on the boss, frame 31 overhead.
        private const float HitHold = .5f, BossHitHold = 29f / 60f, HitDrain = 2f / 3f;
        private const float PulsePeriod = 5f / 60f, PulseWidth = 2f / 60f;
        private const float PulseEnd = 2 * PulsePeriod + PulseWidth;
        private readonly RectTransform marker, frame;
        private readonly Image health, trail, shield, injury, frameImage;
        private readonly Sprite normalFrame;
        private readonly bool ownsShield;
        private Image resourceFill;
        private readonly BattleHealthSegments segments;
        private readonly Transform actor;
        private readonly Func<Vector3> worldAnchor;
        private readonly Canvas canvas;
        private readonly Vector3 originalPosition, originalScale;
        private readonly float originalFill, referenceProjection;
        private float target, frontStart, trailStart, frontTime, trailTime;
        private float visibleHealth, visibleTrail, flashElapsed;
        private double shieldTarget, shieldStart, visibleShield;
        private float shieldTime;
        private int maximum, uninjuredMaximum;
        private bool initialized, losingHealth, holdingDamageTrail, retractingDamageTrail, disposed;

        // The boss header uses the same presented hit interval, without the overhead
        // pulse, injury or shield scaling. Never advance a second clock on a HUD repaint.
        internal float LossEnd => Mathf.Clamp01(Mathf.Max(target, visibleTrail));
        // 仅表示裂伤后仍可恢复的区间。护盾压缩与受击尾条不改变此值。
        internal float EffectiveTrack => maximum > 0 && uninjuredMaximum > maximum ? maximum / (float)uninjuredMaximum : 1f;

        // Smooth non-hit corrections (e.g. health costs) and barrier changes independently.
        public float DamageSeconds { get; set; } = .16f;
        public float HealSeconds { get; set; } = .18f;
        public float TrailDelaySeconds { get; set; } = .25f;
        public float TrailSeconds { get; set; } = 1.05f;
        // Reference Canvas units, relative to the source top anchor. This is explicit calibration.
        public Vector2 AnchorOffset { get; set; }
        public Transform ScaleAnchor { get; set; }
        public float ModelScale { get; set; } = 1f;
        public bool UsesBossHeader { get; set; }

        // marker（RectTransform）和 health（Image）为头顶标记与血条，actor（Transform）和 worldAnchor（Func<Vector3>）
        // 提供单位及世界锚点，camera（Camera）为战斗相机，splitSprite（Sprite）和 sectionCount（int）控制分段。
        // 构造函数无返回值，建立与入场时技能镜头无关的投影基准。
        public BattleUnitStatusPresentation(RectTransform marker, Image health, Transform actor,
            Func<Vector3> worldAnchor, Camera camera, Sprite splitSprite, int sectionCount)
        {
            this.marker = marker ? marker : throw new ArgumentNullException(nameof(marker));
            this.health = health ? health : throw new ArgumentNullException(nameof(health));
            this.actor = actor ? actor : throw new ArgumentNullException(nameof(actor));
            this.worldAnchor = worldAnchor ?? throw new ArgumentNullException(nameof(worldAnchor));
            if (!camera) throw new ArgumentNullException(nameof(camera));
            if (sectionCount < 1) throw new ArgumentOutOfRangeException(nameof(sectionCount));
            frame = marker.Find(global::AstralOath.Client.Core.NodeLabel.Path("Frame")) as RectTransform;
            if (!frame) throw new ArgumentException("The unit marker must contain a Frame.", nameof(marker));
            frameImage = frame.GetComponent<Image>();
            if (frameImage) normalFrame = frameImage.sprite;
            canvas = marker.GetComponentInParent<Canvas>()?.rootCanvas;
            if (!canvas) throw new ArgumentException("The unit marker must belong to a Canvas.", nameof(marker));
            originalPosition = marker.localPosition; originalScale = marker.localScale; originalFill = health.fillAmount;
            referenceProjection = ProjectionInCanvasUnits(camera);
            // 增援可能在拉近镜头中创建。还原常态投影作为基准，LateTick 仍实时跟随镜头和动作。
            if (camera.orthographic && camera.TryGetComponent<BattlePreviewViewport>(out var viewport) && viewport.BaselineSize > 0f)
                referenceProjection *= camera.orthographicSize / viewport.BaselineSize;
            var trailObject = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Damage Trail"), typeof(RectTransform), typeof(Image));
            trailObject.transform.SetParent(health.transform, false);
            trail = trailObject.GetComponent<Image>();
            trail.color = Color.red;
            trail.raycastTarget = false;
            trail.enabled = false;
            trail.rectTransform.sizeDelta = Vector2.zero;
            SetHorizontalRange(trail.rectTransform, 0f, 0f, false);
            shield = health.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Shield Fill"))?.GetComponent<Image>();
            ownsShield = !shield;
            if (ownsShield)
            {
                shield = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Shield Fill"), typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                shield.transform.SetParent(health.transform, false);
            }
            shield.raycastTarget = false;
            shield.transform.SetSiblingIndex(trail.transform.GetSiblingIndex() + 1);
            SetShieldSprite(shield.sprite);
            shield.rectTransform.sizeDelta = Vector2.zero;
            SetHorizontalRange(shield.rectTransform, 0f, 0f, false);
            shield.gameObject.SetActive(false);

            injury = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Injury"), typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            injury.transform.SetParent(health.transform, false);
            injury.rectTransform.sizeDelta = Vector2.zero;
            injury.color = InjuryTint;
            injury.raycastTarget = false;
            injury.enabled = false;

            var segmentObject = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Health Segments"), typeof(RectTransform), typeof(BattleHealthSegments));
            segmentObject.transform.SetParent(health.transform, false);
            segments = segmentObject.GetComponent<BattleHealthSegments>();
            segments.rectTransform.sizeDelta = Vector2.zero;
            SetHorizontalRange(segments.rectTransform, 0f, 1f, false);
            segments.SourceSprite = splitSprite; segments.color = splitSprite ? Color.white : new Color(0f, 0f, 0f, 128f / 255f);
            segments.raycastTarget = false;
            segments.UseFixedSections(sectionCount);
        }

        public void UseFixedSections(int count) { if (!disposed) segments.UseFixedSections(count); }
        public void UseHealthIntervals(int healthPerSection) { if (!disposed) segments.UseHealthIntervals(healthPerSection); }

        public void ConfigureResource(Sprite frameSprite, Sprite fill, Sprite divider, int sections)
        {
            if (disposed || resourceFill || !frameImage || !frameSprite || !fill) return;
            frameImage.sprite = frameSprite;
            resourceFill = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Personal Resource"), typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            resourceFill.transform.SetParent(health.transform, false);
            resourceFill.rectTransform.anchorMin = new Vector2(0, .5f);
            resourceFill.rectTransform.anchorMax = new Vector2(1, .5f);
            // hp_bar.csb places HP at y=16 with height 6 and the resource at y=11 with height 4.
            float sourcePixel = health.rectTransform.rect.height / 6f;
            resourceFill.rectTransform.sizeDelta = new Vector2(0, 4f * sourcePixel);
            resourceFill.rectTransform.anchoredPosition = new Vector2(0, -6f * sourcePixel);
            resourceFill.sprite = fill;
            resourceFill.type = Image.Type.Filled;
            resourceFill.fillMethod = Image.FillMethod.Horizontal;
            resourceFill.fillOrigin = health.fillOrigin;
            resourceFill.fillAmount = 0;
            resourceFill.raycastTarget = false;
            if (!divider || sections < 2) return;
            var marks = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Resource Dividers"), typeof(RectTransform), typeof(BattleHealthSegments))
                .GetComponent<BattleHealthSegments>();
            marks.transform.SetParent(resourceFill.transform, false);
            marks.rectTransform.anchorMin = Vector2.zero;
            marks.rectTransform.anchorMax = Vector2.one;
            marks.rectTransform.offsetMin = marks.rectTransform.offsetMax = Vector2.zero;
            marks.SourceSprite = divider;
            marks.UseFixedSections(sections);
            marks.raycastTarget = false;
        }

        public void UpdateResource(int value, int maximum)
        {
            if (!disposed && resourceFill)
                resourceFill.fillAmount = maximum > 0 ? Mathf.Clamp01(value / (float)maximum) : 0f;
        }

        public void SetHealthCapacity(int original, int effective)
        {
            if (disposed) return;
            int previousOriginal = uninjuredMaximum;
            uninjuredMaximum = Math.Max(original, effective);
            if (!initialized || effective <= 0) return;
            if (maximum == effective)
            {
                if (previousOriginal != uninjuredMaximum) RefreshBars();
                return;
            }
            // Percentages inside the playable region change with the cap, while their physical
            // positions and the existing red trail remain in original maximum-HP units.
            float ratio = maximum / (float)effective;
            target = Mathf.Min(1f, target * ratio);
            frontStart = Mathf.Min(1f, frontStart * ratio);
            trailStart *= ratio;
            visibleHealth = Mathf.Min(1f, visibleHealth * ratio);
            visibleTrail *= ratio;
            maximum = effective;
            segments.MaximumHealth = effective;
            RefreshBars();
        }

        public void SetShieldSprite(Sprite sprite)
        {
            if (disposed) return;
            trail.sprite = sprite;
            shield.sprite = sprite;
            shield.color = sprite ? Color.white : new Color(220f / 255f, 220f / 255f, 220f / 255f, 1f);
        }

        public void UpdateHealth(long value, int max, bool immediate)
        {
            if (disposed) return;
            if (max <= 0) throw new ArgumentOutOfRangeException(nameof(max));
            float next = (float)(Math.Max(0L, Math.Min(value, max)) / (double)max);
            bool maximumChanged = maximum != max;
            if (maximumChanged) { maximum = max; segments.MaximumHealth = max; }
            if (next <= 0)
                shieldTarget = shieldStart = visibleShield = 0;
            if (!initialized || immediate || maximumChanged)
            {
                initialized = true; target = frontStart = trailStart = next;
                visibleHealth = visibleTrail = next; frontTime = trailTime = 0;
                losingHealth = holdingDamageTrail = retractingDamageTrail = false;
                flashElapsed = PulseEnd;
                RefreshBars();
                return;
            }
            if (Mathf.Approximately(next, target)) return; // A snapshot refresh must not restart an existing tween.
            losingHealth = next < target;
            target = next; frontStart = visibleHealth; frontTime = 0;
            if (!holdingDamageTrail)
            {
                retractingDamageTrail = false;
                flashElapsed = PulseEnd; trailTime = 0f;
                trailStart = losingHealth ? Mathf.Max(visibleTrail, visibleHealth) : visibleHealth;
                visibleTrail = trailStart;
            }
            RefreshBars();
        }

        public void FinishDamageSequence()
        {
            if (disposed || !holdingDamageTrail) return;
            holdingDamageTrail = false;
            retractingDamageTrail = true;
            trailStart = visibleTrail;
            trailTime = 0f;
        }

        public void ApplyDamageHit(long value, int max, bool lastHit)
        {
            if (disposed) return;
            if (!initialized || maximum != max)
            {
                UpdateHealth(value, max, true);
                return;
            }

            float next = (float)(Math.Max(0L, Math.Min(value, max)) / (double)max);
            if (next < target)
            {
                if (!holdingDamageTrail)
                    visibleTrail = target;
                visibleHealth = target = frontStart = next;
                frontTime = trailTime = 0f;
                losingHealth = holdingDamageTrail = true;
                retractingDamageTrail = false;
                flashElapsed = 0f;
                if (next <= 0f) shieldTarget = shieldStart = visibleShield = 0;
            }
            if (lastHit) FinishDamageSequence();
            RefreshBars();
        }

        public void UpdateShield(long value, int max, bool immediate)
        {
            if (disposed) return;
            if (max <= 0) throw new ArgumentOutOfRangeException(nameof(max));
            double next = Math.Max(0L, value);
            if (!initialized || immediate || maximum != max)
            {
                shieldTarget = shieldStart = visibleShield = next; shieldTime = 0;
                RefreshBars();
                return;
            }
            if (next == shieldTarget) return;
            shieldTarget = next; shieldStart = visibleShield; shieldTime = 0;
        }

        public void Tick(float delta)
        {
            if (disposed || !initialized || delta <= 0) return;
            if (float.IsNaN(delta) || float.IsInfinity(delta)) throw new ArgumentOutOfRangeException(nameof(delta));
            frontTime += delta;
            float duration = losingHealth ? DamageSeconds : HealSeconds;
            float progress = duration <= 0 ? 1 : Mathf.Clamp01(frontTime / duration);
            visibleHealth = Mathf.Lerp(frontStart, target, Smooth(progress));
            if (!holdingDamageTrail)
            {
                if (losingHealth || retractingDamageTrail)
                {
                    trailTime += delta;
                    float hitHold = UsesBossHeader ? BossHitHold : HitHold;
                    float delay = retractingDamageTrail ? hitHold : Mathf.Max(0f, TrailDelaySeconds);
                    float drain = retractingDamageTrail ? HitDrain : TrailSeconds;
                    float fraction = drain <= 0f ? (trailTime >= delay ? 1f : 0f) :
                        Mathf.Clamp01((trailTime - delay) / drain);
                    // Remove the last sub-pixel sliver even after many short deltas.
                    if (Mathf.Approximately(fraction, 1f)) fraction = 1f;
                    float removed = retractingDamageTrail ? fraction : fraction * fraction;
                    visibleTrail = Mathf.Max(visibleHealth, Mathf.Lerp(trailStart, target, removed));
                    if (fraction >= 1f) losingHealth = retractingDamageTrail = false;
                }
                else visibleTrail = visibleHealth;
            }
            flashElapsed = Mathf.Min(PulseEnd, flashElapsed + delta);

            if (visibleShield != shieldTarget)
            {
                shieldTime += delta;
                float shieldDuration = shieldTarget < shieldStart ? DamageSeconds : HealSeconds;
                float shieldProgress = shieldDuration <= 0 ? 1 : Mathf.Clamp01(shieldTime / shieldDuration);
                visibleShield = shieldProgress >= 1f ? shieldTarget : shieldStart + (shieldTarget - shieldStart) * Smooth(shieldProgress);
            }
            RefreshBars();
        }

        private void RefreshBars()
        {
            if (!initialized) return;
            // The source layout has separate HP and shield strips. Fit both into the fixed track,
            // preserving empty HP space until the combined visible amount exceeds maximum HP.
            float combined = visibleHealth + (float)(visibleShield / maximum);
            float effectiveTrack = EffectiveTrack;
            float healthTrack = effectiveTrack / Mathf.Max(1f, combined);
            float healthEnd = visibleHealth * healthTrack;
            float shieldEnd = combined * healthTrack;
            health.fillAmount = healthEnd;
            bool skillTrail = holdingDamageTrail || retractingDamageTrail;
            float trailEnd = Mathf.Clamp01(visibleTrail * (skillTrail ? effectiveTrack : healthTrack));
            bool fromRight = health.fillOrigin == (int)Image.OriginHorizontal.Right;
            injury.enabled = effectiveTrack < 1f;
            if (injury.enabled) SetHorizontalRange(injury.rectTransform, effectiveTrack, 1f, fromRight);
            // An overflowing barrier can compress the green bar without lowering actual HP.
            float trailStartPosition = skillTrail ? visibleHealth * effectiveTrack : healthEnd;
            trail.enabled = trailEnd > trailStartPosition;
            if (trail.enabled)
            {
                // In the source the whole lost segment blinks three times, not the rest of the bar.
                float phase = flashElapsed + .000001f;
                bool pulse = phase < PulseEnd && phase % PulsePeriod < PulseWidth;
                if (trail.sprite)
                    trail.color = pulse ? (Color)TrailFlashColor : Color.red;
                else
                    trail.color = pulse ? new Color32(216, 221, 132, 255) : new Color32(218, 3, 7, 255);
            }
            SetHorizontalRange(trail.rectTransform, trailStartPosition, Mathf.Max(trailStartPosition, trailEnd), fromRight);
            SetHorizontalRange(segments.rectTransform, 0f, healthTrack, fromRight);
            bool showShield = target > 0 && shieldEnd > healthEnd;
            if (shield.gameObject.activeSelf != showShield)
                shield.gameObject.SetActive(showShield);
            if (showShield)
                SetHorizontalRange(shield.rectTransform, healthEnd, shieldEnd, fromRight);
        }

        public void LateTick(Camera camera)
        {
            if (disposed || !marker || !actor || !camera) return;
            // Only cancel the static per-model presentation fit. The top bone still follows
            // the fitted body, and NODE_ANI and camera zoom remain part of the projection.
            float relative = ProjectionInCanvasUnits(camera) / (referenceProjection * ModelScale);
            if (!float.IsFinite(relative) || relative <= .000001f) return;
            marker.localScale = originalScale * relative; // Positive uniform scale keeps text readable after facing flips.
            Vector3 projected = camera.WorldToScreenPoint(worldAnchor());
            var parent = marker.parent as RectTransform;
            if (!parent) return;
            var offset = new Vector3(AnchorOffset.x * originalScale.x * relative,
                AnchorOffset.y * originalScale.y * relative, 0);
            if (canvas.renderMode != RenderMode.WorldSpace)
            {
                // ScreenSpaceCamera updates its root world pose during camera rendering, after
                // LateUpdate. Work entirely within the root Canvas so that later movement does
                // not translate/scale an already projected marker a second time.
                if (!TryCanvasPosition(projected, out var world)) return;
                var desiredLocal = parent.InverseTransformPoint(world);
                var frameLocal = parent.InverseTransformPoint(frame.position);
                desiredLocal.z = frameLocal.z;
                marker.localPosition += desiredLocal + offset - frameLocal;
            }
            else
            {
                if (!RectTransformUtility.ScreenPointToWorldPointInRectangle(parent, projected, UiCamera(), out var desired)) return;
                desired += parent.TransformVector(offset);
                marker.position += desired - frame.position;
            }
        }

        // Captions share the marker's visibility and zoom, but not the top-bone offset.
        internal void PlaceCaptions(RectTransform captions, Vector3 screen)
        {
            Vector3 position;
            if (canvas.renderMode == RenderMode.WorldSpace)
            {
                if (!RectTransformUtility.ScreenPointToWorldPointInRectangle(marker, screen, UiCamera(), out position)) return;
            }
            else if (!TryCanvasPosition(screen, out position)) return;
            captions.position = position;
        }

        private bool TryCanvasPosition(Vector3 projected, out Vector3 position)
        {
            position = default;
            Rect pixels = ScreenRect();
            Rect rect = ((RectTransform)canvas.transform).rect;
            if (pixels.width <= 0f || pixels.height <= 0f) return false;
            var local = new Vector3(rect.xMin + (projected.x - pixels.xMin) * rect.width / pixels.width,
                rect.yMin + (projected.y - pixels.yMin) * rect.height / pixels.height, 0);
            position = canvas.transform.TransformPoint(local);
            return true;
        }

        private float ProjectionInCanvasUnits(Camera camera)
        {
            Vector3 origin = worldAnchor();
            float worldPixels = Vector2.Distance(camera.WorldToScreenPoint(origin),
                camera.WorldToScreenPoint(origin + (ScaleAnchor ? ScaleAnchor : actor).TransformVector(Vector3.up)));
            var parent = marker.parent;
            float canvasPixels;
            if (canvas.renderMode != RenderMode.WorldSpace)
            {
                Rect pixels = ScreenRect();
                Rect rect = ((RectTransform)canvas.transform).rect;
                var localUp = canvas.transform.InverseTransformVector(parent.TransformVector(Vector3.up));
                canvasPixels = new Vector2(localUp.x * pixels.width / Mathf.Max(.000001f, rect.width),
                    localUp.y * pixels.height / Mathf.Max(.000001f, rect.height)).magnitude;
            }
            else
                canvasPixels = Vector2.Distance(RectTransformUtility.WorldToScreenPoint(UiCamera(), parent.position),
                    RectTransformUtility.WorldToScreenPoint(UiCamera(), parent.TransformPoint(Vector3.up)));
            return Mathf.Max(.000001f, worldPixels / Mathf.Max(.000001f, canvasPixels));
        }
        private Rect ScreenRect()
        {
            var uiCamera = UiCamera();
            // Camera rendering to a texture covers the entire texture, ignoring camera.rect.
            if (uiCamera && uiCamera.targetTexture)
                return new Rect(0, 0, uiCamera.targetTexture.width, uiCamera.targetTexture.height);
            return uiCamera ? uiCamera.pixelRect : canvas.pixelRect;
        }
        private Camera UiCamera() => canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        private static float Smooth(float t) => t * t * (3f - 2f * t);
        private static void SetHorizontalRange(RectTransform rect, float start, float end, bool fromRight)
        {
            Vector2 min = new Vector2(fromRight ? 1f - end : start, 0f);
            Vector2 max = new Vector2(fromRight ? 1f - start : end, 1f);
            if (rect.anchorMin != min) rect.anchorMin = min;
            if (rect.anchorMax != max) rect.anchorMax = max;
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Remove(trail ? trail.gameObject : null); Remove(segments ? segments.gameObject : null);
            if (ownsShield) Remove(shield ? shield.gameObject : null);
            else if (shield) shield.gameObject.SetActive(false);
            Remove(resourceFill ? resourceFill.gameObject : null); Remove(injury ? injury.gameObject : null);
            if (frameImage) frameImage.sprite = normalFrame;
            if (health) health.fillAmount = originalFill;
            if (marker) { marker.localPosition = originalPosition; marker.localScale = originalScale; }
        }
        private static void Remove(GameObject item)
        {
            if (!item) return;
            item.SetActive(false); item.transform.SetParent(null, false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(item); else UnityEngine.Object.DestroyImmediate(item);
        }
    }

}
