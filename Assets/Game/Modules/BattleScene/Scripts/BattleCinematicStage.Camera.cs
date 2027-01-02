using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace AstralOath.Client.BattleScene
{
    public sealed partial class BattleCinematicStage
    {
        private sealed class HandoffState
        {
            internal Vector3 Position;
            internal float Size;
            internal Color Clear;
            internal bool Background;
            internal BackgroundTransition Transition;
            internal SpriteRenderer Backdrop;
            internal Vector3 BackdropPosition, BackdropScale;
            internal Bounds BackdropBounds, MapBounds;
            internal bool HasMapBounds;
        }
        private HandoffState pendingHandoff;

        // Transfer ownership once. The retiring stage may still receive source cues, but no longer
        // has authority to move the camera, show overlays or restore the incoming action's state.
        public void HandoffTo(BattleCinematicStage next)
        {
            if (next == null) throw new ArgumentNullException(nameof(next));
            if (next == this || next.camera != camera || next.background != background)
                throw new ArgumentException("Camera handoff requires another stage on the same scene.", nameof(next));
            if (next.running || next.pendingHandoff != null)
                throw new InvalidOperationException("The receiving stage already owns a presentation.");
            if (!running || !camera) return;
            var inherited = new HandoffState
            {
                Position = originalPosition, Size = originalSize, Clear = originalClear,
                Background = originalBackground, Transition = backgroundTransition, Backdrop = farBackdrop,
                BackdropPosition = backdropPosition, BackdropScale = backdropScale,
                BackdropBounds = backdropBounds, MapBounds = mapBounds, HasMapBounds = hasMapBounds
            };
            Vector3 position = camera.transform.position;
            float size = camera.orthographicSize;
            Color clear = camera.backgroundColor;
            bool visible = background && background.activeSelf;
            var backdrop = farBackdrop;
            Vector3 displayedPosition = backdrop ? backdrop.transform.position : Vector3.zero;
            Vector3 displayedScale = backdrop ? backdrop.transform.localScale : Vector3.one;
            backgroundTransition = null; // The receiving stage resumes an in-flight BGSHOW fade.
            Reset();
            camera.transform.position = position;
            camera.orthographicSize = size;
            camera.backgroundColor = clear;
            if (background) background.SetActive(visible);
            if (backdrop)
            {
                backdrop.transform.position = displayedPosition;
                backdrop.transform.localScale = displayedScale;
            }
            next.pendingHandoff = inherited;
        }

        private void AdoptBackdrop(HandoffState inherited)
        {
            farBackdrop = inherited.Backdrop;
            backdropPosition = inherited.BackdropPosition;
            backdropScale = inherited.BackdropScale;
            backdropBounds = inherited.BackdropBounds;
            mapBounds = inherited.MapBounds;
            hasMapBounds = inherited.HasMapBounds;
        }

        // seconds 为 float 复位秒数。返回 void，原图未指定镜头回程时平移并缩放至战场基准，不再跟随施法者。
        public void ReturnToBaseline(float seconds)
        {
            if (!running || !camera) return;
            float duration = Mathf.Max(0f, seconds);
            hasFocus = false;
            pan = (camera.transform.position - shakeOffset, 0, Vector3.zero, 0f, time, duration, "0.42,0,0.58,1", false);
            zoom = (camera.orthographicSize, originalSize, time, duration, "0.42,0,0.58,1");
            if (duration <= 0f) Tick(0f);
        }

        private sealed class CameraShake
        {
            internal ISkeletonPlayer Player;
            internal float Until;
            internal float Speed;
            internal float Facing;
        }
        private readonly List<CameraShake> cameraShakes = new List<CameraShake>();
        private Vector3 shakeOffset;
        private SpriteRenderer farBackdrop;
        private Vector3 backdropPosition;
        private Vector3 backdropScale;
        private Bounds backdropBounds;
        private BattlePreviewViewport viewport;
        private int viewportRevision;
        private float viewportBaseline;
        // Charles and Seaside Bellona frame the 720-unit action in 960 design pixels.
        // Their horizon stays 30% below centre, independent of the caster's formation slot.
        private const float CastHeight = 960f;
        internal const float CastCrop = CastHeight / 1080f;
        internal bool FrameSourceCast { get; set; }
        // 演唱会舞台的地平线按镜头高度固定，不能跟随施法者在阵型中的行高。
        // 观众席的最短下沿只有约 0.38 屏，高度取 84% 给横移与镜像构图留出余量。
        internal bool FrameConcert { get; set; }
        private const float ConcertCrop = .84f;
        internal bool FrameFormationWithCaster { get; set; }
        private const float TargetReach = .88f;
        private const float CasterPadding = .34f;
        private (BattlePreviewActor Caster, BattlePreviewActor Victim)? closingPair;

        // node 为 JObject 镜头，actor、victim 为 BattlePreviewActor。返回 void，让同框镜头的推近终点适应画幅。
        internal void PlayPairCloseup(JObject node, BattlePreviewActor actor, BattlePreviewActor victim)
        {
            Play(node);
            closingPair = (actor, victim);
        }

        internal float ReturnFrameAt { get; set; }
        private (float Start, float Duration, string Curve, float IdleAt)? wideStrike;
        private const float StrikeAspect = 20f / 9f;

        // node 为 JObject 拉远节点，idleAt 为 float 待机开始秒数。返回 void，按原曲线保留横向追击的可见宽度。
        internal void PlayWideStrike(JObject node, float idleAt)
        {
            wideStrike = (time, Number(node, "time") / 1000f, (string)node["curve"], idleAt);
            Play(node);
        }
        private float objectShotCrop = 1f;
        internal Func<Vector2> OpeningPlateRange { get; set; }
        private BattlePreviewActor[] horizonFormation;

        internal void FrameFormationHorizon(BattlePreviewActor[] actors)
        {
            horizonFormation = actors;
            HideCasterOutsideTargetFormation();
        }

        // World-space CFX objects are composed against a 720-high source frame.
        // The project camera frames its normal combat layout at 1080 design pixels.
        internal void FrameSourceObject()
        {
            objectShotCrop = 720f / 1080f;
            HideCasterOutsideTargetFormation();
        }

        private void HideCasterOutsideTargetFormation()
        {
            if (!caster || targets.Contains(caster)) return;
            var casterSlot = participants?.FirstOrDefault(slot => slot && ContainsActor(slot, caster));
            HideLayoutParticipant(casterSlot ? casterSlot : caster);
        }

        // start 为 float 跟拍起点秒数，offsetX 为 float 镜头相对阵型的水平偏移。返回 void，使横幅结束前镜头适配回场构图。
        private void EaseReturningShot(float start, float offsetX)
        {
            float blend = Mathf.SmoothStep(0f, 1f, Progress(start, ReturnFrameAt - start));
            float halfWidth = camera.orthographicSize * camera.aspect;
            // 仅向施法者侧展开。中心平移和半宽增量相同，保留横幅另一端的位置。
            float grow = .5f * Mathf.Max(0f, originalSize * (16f / 9f) - halfWidth);
            float center = basePosition.x - Mathf.Sign(offsetX) * grow;
            // 宽屏提前进入地图允许的范围，避免 BGSHOW 启用的首帧被强制横移。
            if (hasMapBounds)
            {
                float radius = Mathf.Min(halfWidth + grow, mapBounds.extents.x);
                center = Mathf.Clamp(center, mapBounds.min.x + radius, mapBounds.max.x - radius);
            }
            basePosition.x = Mathf.Lerp(basePosition.x, center, blend);
            requestedSize += grow * blend / camera.aspect;
        }

        private void CaptureViewport()
        {
            viewport = camera.GetComponent<BattlePreviewViewport>();
            viewportRevision = viewport ? viewport.LayoutRevision : 0;
            viewportBaseline = viewport ? viewport.BaselineSize : 0f;
        }

        private void UpdateViewport()
        {
            if (!viewport || viewportRevision == viewport.LayoutRevision || viewportBaseline <= 0) return;
            float factor = viewport.BaselineSize / viewportBaseline;
            originalSize *= factor;
            requestedSize *= factor;
            if (zoom is { } scale)
                zoom = (scale.From * factor, scale.To * factor, scale.Start, scale.Duration, scale.Curve);
            CaptureViewport();
            viewport.ResizeBackdrop();
            CaptureBackdrop();
        }

        private Vector3 Framed(Vector3 anchor, float groundOffset) =>
            anchor + Vector3.up * (groundOffset * camera.orthographicSize / originalSize);

        // location 为 int 取景位置编号，offset 为 Vector3 镜头偏移。返回 Vector3，按画幅和角色位置修正的世界焦点。
        private Vector3 FocusPoint(int location, Vector3 offset)
        {
            if (FrameSourceCast) offset *= CastHeight / 720f;
            // 偶像近景 CAM 13 以 720 高的演出画面为基准上移 100，镜头裁切后同步换算以保留头饰。
            if (FrameConcert && location == 11) offset *= ConcertCrop * 1080f / 720f;
            var point = Anchor(location) + offset;
            if (FrameFormationWithCaster && caster && location is 1 or 2 or 32 or 41 or 42)
            {
                // 在插值终点修正构图，保留起点、曲线与独立震屏。以演员根节点留出背侧动作空间，
                // 不追逐每帧摆动的弓弦和披风。角色锚定镜头的落点固定，避免快速连续推拉时左右摇摆。
                float half = camera.orthographicSize * camera.aspect;
                float reach = location == 1 ? originalSize * camera.aspect * .5f
                    : half - Mathf.Min(originalSize * .5f, half * CasterPadding);
                float center = Mathf.Clamp(point.x, caster.position.x - reach, caster.position.x + reach);
                // 受击队列始终优先。只约束向施法者一侧的调整，不把准备或退场特写拉向目标。
                if (center != point.x)
                {
                    foreach (var target in targets)
                    {
                        if (!target) continue;
                        float limit = half * TargetReach;
                        if (center < point.x) center = Mathf.Min(point.x, Mathf.Max(center, target.position.x - limit));
                        else center = Mathf.Max(point.x, Mathf.Min(center, target.position.x + limit));
                    }
                    point.x = center;
                }
            }
            point.z = originalPosition.z;
            return point;
        }
        internal float SourceScreenScale => camera && originalSize > 0f ? camera.orthographicSize / originalSize : 1f;

        internal Vector3 SourceScreenPoint(Vector3 depthReference, Vector3 offset)
        {
            float depth = camera.WorldToViewportPoint(depthReference).z;
            Vector3 center = camera.ViewportToWorldPoint(new Vector3(.5f, .5f, depth));
            // Keep the source camera shake visible in this coordinate space too.
            return center - shakeOffset + camera.transform.rotation * (offset * SourceScreenScale);
        }

        // 无参数。返回正交半高。仅在指定同框镜头放不下施法者和最远目标时退焦，避免平移挤出另一侧。
        private float EffectiveSize()
        {
            float size = requestedSize;
            if (FrameFormationWithCaster && caster &&
                (pan?.Location ?? (hasFocus ? activeFocusLocation : 0)) is 2 or 32 or 41 or 42)
            {
                float span = 0f;
                foreach (var target in targets)
                    if (target) span = Mathf.Max(span, Mathf.Abs(caster.position.x - target.position.x));
                // 对应 FocusPoint 中施法者背侧留白的两个分支，取满足视野的最小半宽。
                float half = Mathf.Min((span + originalSize * .5f) / (1f + TargetReach),
                    span / (1f - CasterPadding + TargetReach));
                size = Mathf.Max(size, half / camera.aspect);
            }
            if (!background || !background.activeSelf || !hasMapBounds) return size;
            return Mathf.Max(.01f, Mathf.Min(size, mapBounds.size.y * .5f, mapBounds.size.x / (2f * camera.aspect)));
        }
        private float GroundOffset(int location)
        {
            if (location == 0) return 0f;
            if (FrameConcert) return originalSize * .5f;
            if (FrameSourceCast) return originalSize * CastCrop * .6f;
            if (location == 32 && SharedFormationOrigin != null)
            {
                Vector3? center = SharedFormationOrigin();
                return center.HasValue ? originalPosition.y - center.Value.y : 0f;
            }
            float Offset(Transform item) => item && groundOffsets.TryGetValue(item, out float offset) ? offset : 0f;
            if (location == 1 || location == 11) return Offset(caster);
            var live = targets.Where(item => item).ToArray();
            if (live.Length == 0) return Offset(caster);
            if (location == 31) return (Offset(caster) + Offset(live[0])) * .5f;
            if (location == 32 || location == 41 || location == 42) return live.Average(Offset);
            return Offset(live[0]);
        }

        private void CaptureBackdrop()
        {
            hasMapBounds = false;
            farBackdrop = null;
            if (!background) return;
            var layers = background.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(renderer => renderer.enabled && renderer.sprite).ToArray();
            foreach (var renderer in layers)
            {
                if (!hasMapBounds) { mapBounds = renderer.bounds; hasMapBounds = true; }
                else mapBounds.Encapsulate(renderer.bounds);
            }
            if (!hasMapBounds) return;
            // The authored initial frame is the accepted baseline, including the lower HUD-covered band.
            mapBounds.Encapsulate(originalPosition + new Vector3(originalSize * camera.aspect, originalSize, 10f));
            mapBounds.Encapsulate(originalPosition + new Vector3(-originalSize * camera.aspect, -originalSize, 10f));
            // Use a single continuous wide layer for horizontal coverage, not a union of sparse tree crowns.
            var wide = layers.OrderByDescending(renderer => renderer.bounds.size.x).First().bounds;
            mapBounds.SetMinMax(new Vector3(Mathf.Min(wide.min.x, originalPosition.x - originalSize * camera.aspect), mapBounds.min.y, mapBounds.min.z),
                new Vector3(Mathf.Max(wide.max.x, originalPosition.x + originalSize * camera.aspect), mapBounds.max.y, mapBounds.max.z));
            if (layers.Length <= 1) return;
            farBackdrop = layers.OrderBy(renderer => renderer.sortingOrder).First();
            backdropPosition = farBackdrop.transform.position;
            backdropScale = farBackdrop.transform.localScale;
            backdropBounds = farBackdrop.bounds;
        }

        // 无参数。返回 void，叠加跟拍、震屏和宽屏补偿，在地图允许范围内应用镜头。
        private void ApplyCameraPose()
        {
            if (!running || !camera) return;
            camera.orthographicSize = EffectiveSize();
            if (hasFocus && !pan.HasValue)
                basePosition = Framed(FocusPoint(activeFocusLocation, activeFocusOffset),
                    FrameConcert ? GroundOffset(activeFocusLocation) : activeGroundOffset);
            if (wideStrike is { } strike)
            {
                // 只改变投影，不改角色、火花、追击的世界锚点。待机混合期间恢复原焦距。
                float strength = time <= strike.IdleAt ? Curve(Progress(strike.Start, strike.Duration), strike.Curve)
                    : Mathf.SmoothStep(1f, 0f, Progress(strike.IdleAt, BattlePreviewActor.IdleRecoveryMixSeconds));
                camera.orthographicSize *= Mathf.Lerp(1f, Mathf.Max(1f, StrikeAspect / camera.aspect), strength);
            }
            Vector3 requested = basePosition + shakeOffset;
            if (closingPair is { } pair && pair.Caster && pair.Victim && pan is { } closeup)
            {
                // 花海终段的目标向外移，镜头同时推近三倍。用实际身体边界计算终点，保留原推近曲线和子骨动作。
                Bounds both = pair.Caster.Bounds;
                both.Encapsulate(pair.Victim.Bounds);
                float half = Mathf.Max(camera.orthographicSize * camera.aspect, both.extents.x * 1.04f);
                camera.orthographicSize = half / camera.aspect;
                float reach = half * .98f;
                float x = Mathf.Lerp(closeup.From.x, both.center.x, Curve(Progress(closeup.Start, closeup.Duration), closeup.Curve));
                requested.x = Mathf.Clamp(x, both.max.x - reach, both.min.x + reach) + shakeOffset.x;
            }
            if (activeFocusLocation == 42 && hasFocus && horizonFormation?.Length > 0)
            {
                Vector3 center = Vector3.zero;
                int count = 0;
                foreach (var actor in horizonFormation)
                {
                    if (!actor) continue;
                    center += actor.Bounds.center;
                    count++;
                }
                if (count > 0) requested.y = center.y / count + shakeOffset.y;
            }
            if (background && background.activeSelf && hasMapBounds)
            {
                float x = camera.orthographicSize * camera.aspect;
                float y = camera.orthographicSize;
                requested.x = Mathf.Clamp(requested.x, mapBounds.min.x + x, mapBounds.max.x - x);
                requested.y = Mathf.Clamp(requested.y, mapBounds.min.y + y, mapBounds.max.y - y);
                // A distant, non-interactive background covers lateral pans; foreground keeps its world coordinates.
                if (farBackdrop)
                {
                    float factor = Mathf.Max(1f, x * 2.02f / backdropBounds.size.x,
                        (requested.y + y - backdropBounds.min.y) / backdropBounds.size.y);
                    farBackdrop.transform.localScale = backdropScale * factor;
                    Vector3 shift = new Vector3(requested.x - backdropBounds.center.x,
                        backdropBounds.size.y * (factor - 1f) * .5f, 0f);
                    farBackdrop.transform.position = backdropPosition + shift;
                }
            }
            // The narrower of the two sky plates covers 1202 px at 540 px high.
            // Crop only beyond that width, keeping the artwork and actors in one space.
            camera.orthographicSize *= FrameSourceCast || FrameConcert
                ? (FrameConcert ? ConcertCrop : CastCrop) * Mathf.Min(1f, (20f / 9f) / camera.aspect)
                : objectShotCrop;
            if (OpeningPlateRange != null)
            {
                var limits = OpeningPlateRange();
                if (limits.x < limits.y)
                {
                    float halfWidth = Mathf.Min(camera.orthographicSize * (720f / 1080f) * camera.aspect,
                        (limits.y - limits.x) * .499f);
                    camera.orthographicSize = halfWidth / camera.aspect;
                    requested.x = Mathf.Clamp(requested.x, limits.x + halfWidth, limits.y - halfWidth);
                }
            }
            camera.transform.position = requested;
        }

        public void PlayShake(JObject node, SkeletonPlayerSource source)
        {
            if (!running || !camera || source == null) return;
            float speed = Number(node, "timeScale", 1f);
            if (speed <= 0f) throw new ArgumentOutOfRangeException(nameof(node), "SHAKE timeScale must be positive.");
            var player = new SkeletonPlayerFactory().Create(source, camera.transform);
            try
            {
                string animation = player.Animations.FirstOrDefault(item => item.Name == "animation")?.Name ?? player.Animations.FirstOrDefault()?.Name;
                if (animation == null) throw new InvalidOperationException("Camera skeleton has no animation.");
                player.Play(animation, false);
                if (!player.TryGetBoneSkeletonPosition("camera", out _)) throw new InvalidOperationException("Camera skeleton has no camera bone.");
                float duration = Number(node, "duration", -1f);
                float facing = caster && caster.TryGetComponent<BattlePreviewActor>(out var actor) ? actor.FacingDirection : 1f;
                cameraShakes.Add(new CameraShake { Player = player, Speed = speed, Facing = facing,
                    Until = time + (duration < 0f ? player.Duration / speed : duration / 1000f) });
            }
            catch { player.Dispose(); throw; }
        }

        private void TickShakes(float delta)
        {
            shakeOffset = Vector3.zero;
            foreach (var shake in cameraShakes.ToArray())
            {
                if (time >= shake.Until) { shake.Player.Dispose(); cameraShakes.Remove(shake); continue; }
                shake.Player.Tick(Mathf.Max(0f, delta) * shake.Speed);
                if (shake.Player.TryGetBoneSkeletonPosition("camera", out var position))
                    shakeOffset += new Vector3(position.x * shake.Facing, position.y, 0f);
            }
        }

        // 无参数。返回 void，释放震屏对象，清除跟拍构图并恢复远景层。
        private void ReleaseCameraMotion()
        {
            foreach (var shake in cameraShakes) shake.Player.Dispose();
            cameraShakes.Clear(); shakeOffset = Vector3.zero; hasFocus = false;
            FrameSourceCast = false;
            FrameConcert = false;
            FrameFormationWithCaster = false;
            closingPair = null;
            ReturnFrameAt = 0f;
            wideStrike = null;
            objectShotCrop = 1f;
            OpeningPlateRange = null;
            horizonFormation = null;
            if (farBackdrop)
            {
                farBackdrop.transform.position = backdropPosition;
                farBackdrop.transform.localScale = backdropScale;
            }
            farBackdrop = null; hasMapBounds = false; groundOffsets.Clear();
        }
    }
}
