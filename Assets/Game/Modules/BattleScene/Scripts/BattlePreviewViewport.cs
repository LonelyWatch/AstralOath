using System.Collections.Generic;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    [DefaultExecutionOrder(-200)]
    [RequireComponent(typeof(Camera))]
    public sealed class BattlePreviewViewport : MonoBehaviour
    {
        private const float DesignAspect = 16f / 9f;
        private const float MaximumHorizontalExpansion = 1.12f;
        // 副本和竞技场共享常态推近倍率，保留两种场地原有的取景差异。
        private const float CombatCameraScale = .95f;
        private const float MinimumDungeonAspectFit = .84f;
        // 副本左侧的行动头像会沿轨道上下移动，为后排外伸武器保留整段轨道。
        private const float DungeonAllyRailInset = .03f;
        private const float OnlineBattleCameraScale = .90f * CombatCameraScale;
        private const float OnlineBattleActorScale = 1.17f;
        private const float OnlineBorderMargin = .02f;
        private const float ArenaBackdropHorizontalZoom = 1.65f;
        private const float ArenaBackdropVerticalZoom = 1.55f;
        private const float ArenaBackdropCenterY = .674f;
        private const float ArenaEntryVerticalOffset = .043f;
        // Feet in the 16:9 battle view, ordered front, lower, upper, rear.
        private static readonly Vector2[] OnlineAllyFeet =
        {
            new Vector2(.334f, .273f),
            new Vector2(.226f, .172f),
            new Vector2(.221f, .387f),
            // 推近时保持原后排脚点至武器安全边界的世界距离。
            new Vector2(OnlineBorderMargin + (.107f - OnlineBorderMargin) / CombatCameraScale, .285f)
        };
        private static readonly Vector2 DesignSize = new Vector2(1920f, 1080f);
        private static readonly Rect FullViewport = new Rect(0, 0, 1, 1);
        private Camera stageCamera;
        private float designSize, appliedScale;
        private Vector2Int appliedSize;
        private Rect appliedSafeArea;
        private Canvas canvas;
        private RectTransform hud, top, rail, active, soul, skills, detailsClose, detailsBackdrop;
        private readonly List<(RectTransform Item, Vector2 Position)> topRight = new List<(RectTransform, Vector2)>();
        private Backdrop sky, ground;
        private Transform dungeonUnits;
        private float dungeonLift;
        private SpriteRenderer onlineBackdrop;
        private Rect? onlineBackdropFrame;
        private float onlineBackdropScale = 1f;
        private Vector2 railPosition, railScale, layoutScreen;
        internal float BaselineSize { get; private set; }
        internal int LayoutRevision { get; private set; }

        private sealed class Backdrop
        {
            internal readonly Transform Transform;
            internal readonly Bounds Bounds;
            internal readonly Vector3 Position, Scale;
            internal Backdrop(SpriteRenderer renderer)
            {
                Transform = renderer.transform;
                Bounds = renderer.bounds;
                Position = Transform.position;
                Scale = Transform.localScale;
            }
        }

        private void OnEnable()
        {
            if (!stageCamera)
            {
                stageCamera = GetComponent<Camera>();
                designSize = stageCamera.orthographicSize;
                BaselineSize = designSize;
            }
            appliedSize = default;
            appliedScale = 0f;
            ApplyViewport();
        }

        private void Update() => ApplyViewport();
        private void LateUpdate() => ApplyViewport();

        private void ApplyViewport()
        {
            // Offscreen capture tools set their own size and projection for the render.
            if (stageCamera.targetTexture) return;
            ApplyScreen(new Vector2Int(Screen.width, Screen.height), Screen.safeArea);
        }

        internal void ApplyScreen(Vector2Int size, Rect safe)
        {
            if (size.x <= 0 || size.y <= 0) return;
            safe = ClampSafeArea(safe, size);
            if (size != appliedSize)
            {
                LayoutRevision++;
                float aspect = size.x / (float)size.y;
                stageCamera.rect = FullViewport;
                stageCamera.aspect = aspect;
                UpdateBaseline(aspect);
                ResizeBackdrop();
            }

            if (FindHud())
            {
                // Screen Space Camera updates its logical rect and plane transform at render.
                // The displayed frame always uses the scale computed from the screen.
                Vector2 pixelsToCanvas = Vector2.one / Mathf.Max(.001f, canvas.scaleFactor);
                float canvasScale = Mathf.Max(.001f, canvas.scaleFactor);
                if (size != appliedSize || safe != appliedSafeArea || canvasScale != appliedScale)
                {
                    LayoutHud(size, safe, pixelsToCanvas);
                    appliedScale = canvasScale;
                }
                LayoutReadinessClose();
            }
            appliedSize = size;
            appliedSafeArea = safe;
        }

        // units（Transform）为副本双方共用的站位根，传 null 退出。返回 void，统一设置镜头及宽屏脚点基准。
        internal void SetDungeonFraming(Transform units)
        {
            if (dungeonUnits) dungeonUnits.position -= Vector3.up * dungeonLift;
            dungeonUnits = units;
            dungeonLift = 0f;
            if (units) onlineBackdrop = null;
            UpdateBaseline(stageCamera.aspect);
            ResizeBackdrop();
        }

        // aspect（float）为屏幕宽高比。返回 void，按基准比例更新镜头并保留入场和技能的临时缩放。
        private void UpdateBaseline(float aspect)
        {
            float previous = BaselineSize;
            float framing = designSize * (onlineBackdrop ? OnlineBattleCameraScale : dungeonUnits ? CombatCameraScale : 1f);
            float aspectFit = aspect < DesignAspect ? DesignAspect / aspect : 1f;
            if (!onlineBackdrop && aspect >= DesignAspect)
                aspectFit = Mathf.Clamp(DesignAspect * MaximumHorizontalExpansion / aspect, dungeonUnits ? MinimumDungeonAspectFit : 0f, 1f);
            BaselineSize = framing * aspectFit;
            if (dungeonUnits)
            {
                // 宽屏沿用副本的推近基准，按被裁掉的高度整体抬升阵位。
                // 保持下排脚点，同时避免改写技能运镜的世界原点、受击位移及镜头回落轨迹。
                float lift = Mathf.Max(0f, framing - BaselineSize) * 2f * (.5f - OnlineAllyFeet[1].y);
                dungeonUnits.position += Vector3.up * (lift - dungeonLift);
                dungeonLift = lift;
            }
            if (stageCamera.orthographic && previous > 0)
                stageCamera.orthographicSize *= BaselineSize / previous;
        }

        private static Rect ClampSafeArea(Rect safe, Vector2Int size)
        {
            float left = Mathf.Clamp(safe.xMin, 0, size.x);
            float bottom = Mathf.Clamp(safe.yMin, 0, size.y);
            float right = Mathf.Clamp(safe.xMax, 0, size.x);
            float top = Mathf.Clamp(safe.yMax, 0, size.y);
            return right > left && top > bottom
                ? Rect.MinMaxRect(left, bottom, right, top) : new Rect(0, 0, size.x, size.y);
        }

        private bool FindHud()
        {
            if (hud) return true;
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                var candidate = root.GetComponent<Canvas>();
                if (!candidate || candidate.worldCamera != stageCamera || !root.GetComponent<BattleHudPreview>()) continue;
                var map = root.GetComponentInChildren<BindingMap>(true);
                if (!map) return false;
                canvas = candidate;
                hud = (RectTransform)map.transform;
                top = FindGroup("Top Bar");
                rail = FindGroup("Combat Readiness");
                active = FindGroup("Active Unit");
                soul = FindGroup("Soul Gauge");
                skills = FindGroup("Skills");
                topRight.Clear();
                if (top)
                    foreach (RectTransform item in top)
                        if (item.anchoredPosition.x > DesignSize.x * .5f)
                            topRight.Add((item, item.anchoredPosition));
                appliedScale = 0;
                return true;
            }
            return false;
        }

        private RectTransform FindGroup(string name) => hud.Find(global::AstralOath.Client.Core.NodeLabel.Path(name)) as RectTransform;

        private void LayoutHud(Vector2Int size, Rect safe, Vector2 pixelsToCanvas)
        {
            layoutScreen = Vector2.Scale(new Vector2(size.x, size.y), pixelsToCanvas);
            var layoutSafe = new Rect(Vector2.Scale(safe.position, pixelsToCanvas), Vector2.Scale(safe.size, pixelsToCanvas));
            float designToPixels = Mathf.Min(safe.width / DesignSize.x, safe.height / DesignSize.y);
            var groupScale = pixelsToCanvas * designToPixels;
            var safeMin = layoutSafe.min;
            var safeMax = layoutSafe.max;
            float designWidth = DesignSize.x * groupScale.x;
            float topY = safeMax.y - DesignSize.y * groupScale.y;
            float right = safeMax.x - designWidth;
            railPosition = new Vector2(safeMin.x, topY);
            railScale = groupScale;
            SetGroup(top, railPosition, groupScale);
            float topSpan = (right - safeMin.x) / groupScale.x;
            foreach (var (item, position) in topRight)
                if (item) item.anchoredPosition = position + Vector2.right * topSpan;
            SetGroup(rail, railPosition, groupScale);
            SetGroup(active, safeMin, groupScale);
            SetGroup(soul, new Vector2(layoutSafe.center.x - designWidth * .5f, safeMin.y), groupScale);
            SetGroup(skills, new Vector2(right, safeMin.y), groupScale);
            LayoutReadinessClose();
        }

        private static void SetGroup(RectTransform group, Vector2 origin, Vector2 scale)
        {
            if (!group) return;
            group.anchorMin = group.anchorMax = group.pivot = Vector2.zero;
            group.sizeDelta = DesignSize;
            group.anchoredPosition = origin;
            group.localScale = new Vector3(scale.x, scale.y, 1f);
        }

        private void LayoutReadinessClose()
        {
            if (!rail || railScale.x <= 0 || railScale.y <= 0) return;
            // The rail is docked to the safe area. Its close surface still covers the physical screen.
            if (!detailsClose)
            {
                detailsClose = rail.Find(global::AstralOath.Client.Core.NodeLabel.Path("Live Readiness/Readiness Details/Close Surface")) as RectTransform;
                detailsBackdrop = rail.Find(global::AstralOath.Client.Core.NodeLabel.Path("Live Readiness/Readiness Details/Details Background")) as RectTransform;
            }
            if (!detailsClose) return;
            var origin = new Vector2(-railPosition.x / railScale.x, -railPosition.y / railScale.y);
            var size = new Vector2(layoutScreen.x / railScale.x, layoutScreen.y / railScale.y);
            if (detailsClose.anchorMax == Vector2.zero && detailsClose.anchoredPosition == origin && detailsClose.sizeDelta == size) return;
            detailsClose.anchorMin = detailsClose.anchorMax = detailsClose.pivot = Vector2.zero;
            detailsClose.anchoredPosition = origin;
            detailsClose.sizeDelta = size;
            if (detailsBackdrop)
            {
                // The source gradient is rotated ninety degrees. Its local width spans the physical screen height.
                float width = detailsBackdrop.sizeDelta.y;
                detailsBackdrop.sizeDelta = new Vector2(size.y, width);
                detailsBackdrop.anchoredPosition = origin + new Vector2(width, size.y) * .5f;
            }
        }

        internal void UseOnlineBackdrop(SpriteRenderer renderer, Rect? referenceFrame = null)
        {
            if (referenceFrame.HasValue)
            {
                var frame = referenceFrame.Value;
                if (!(frame.width > 0 && frame.height > 0 && frame.xMin >= 0 && frame.yMin >= 0 &&
                    frame.xMax <= 1 && frame.yMax <= 1))
                    throw new System.ArgumentOutOfRangeException(nameof(referenceFrame));
            }
            onlineBackdropFrame = referenceFrame;
            onlineBackdrop = renderer;
            UpdateBaseline(stageCamera.aspect);
            ResizeBackdrop();
        }

        internal void PositionOnlineFormation(IReadOnlyList<BattlePreviewActor> allies, IReadOnlyList<BattlePreviewActor> enemies)
        {
            float halfHeight = designSize * OnlineBattleCameraScale;
            float width = halfHeight * 2f * DesignAspect;
            foreach (var actor in allies) SetSlot(actor, 1f);
            foreach (var actor in enemies) SetSlot(actor, -1f);

            void SetSlot(BattlePreviewActor actor, float direction)
            {
                var slot = actor.transform.parent;
                var feet = OnlineAllyFeet[slot.GetSiblingIndex()];
                slot.position = new Vector3(direction * (feet.x - .5f) * width, (feet.y - .5f) * halfHeight * 2f, slot.position.z);
            }
        }

        // team 为 IReadOnlyList<BattlePreviewActor> 单方阵容。返回 void，仅在进场时按待机画面左右留边约束倍率。
        internal void ApplyOnlineActorScale(IReadOnlyList<BattlePreviewActor> team)
        {
            // Startup idle bounds are evaluated once. Larger silhouettes keep their
            // authored composition as camera or attachments move during skills.
            float cameraScale = dungeonUnits ? CombatCameraScale : OnlineBattleCameraScale;
            float halfWidth = designSize * cameraScale * DesignAspect * (1f - 2f * OnlineBorderMargin);
            foreach (var actor in team)
            {
                actor.SetBattleDisplayScale(1f);
                var bounds = actor.Bounds;
                float feet = actor.transform.position.x;
                float left = bounds.min.x, right = bounds.max.x;
                if (feet + (left - feet) * OnlineBattleActorScale < -halfWidth ||
                    feet + (right - feet) * OnlineBattleActorScale > halfWidth)
                    RefineActorEdges(actor.PresentationRenderer, ref left, ref right);
                float scale = OnlineBattleActorScale;
                if (left < feet)
                    scale = Mathf.Min(scale, (feet + halfWidth) / (feet - left));
                if (right > feet)
                    scale = Mathf.Min(scale, (halfWidth - feet) / (right - feet));
                actor.SetBattleDisplayScale(Mathf.Max(1f, scale));
            }
        }

        // body 为 Renderer 角色骨骼，left、right 为 ref float 世界横坐标。返回 void，仅在将要缩小时剔除无面积的面片。
        private static void RefineActorEdges(Renderer body, ref float left, ref float right)
        {
            if (!body || !body.TryGetComponent<MeshFilter>(out var filter)) return;
            var mesh = filter.sharedMesh;
            if (!mesh || !mesh.isReadable) return;
            // 末日萝菲待机时 w_axe_bar_02 收缩成远离斧头的一个点。Mesh.bounds 仍包含这些不绘制的顶点。
            var vertices = mesh.vertices;
            var indices = mesh.triangles;
            var matrix = body.localToWorldMatrix;
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                var a = vertices[indices[i]];
                var b = vertices[indices[i + 1]];
                var c = vertices[indices[i + 2]];
                if ((b.x - a.x) * (c.y - a.y) == (b.y - a.y) * (c.x - a.x)) continue;
                float ax = matrix.MultiplyPoint3x4(a).x;
                float bx = matrix.MultiplyPoint3x4(b).x;
                float cx = matrix.MultiplyPoint3x4(c).x;
                min = Mathf.Min(min, Mathf.Min(ax, Mathf.Min(bx, cx)));
                max = Mathf.Max(max, Mathf.Max(ax, Mathf.Max(bx, cx)));
            }
            if (min < max) { left = min; right = max; }
        }

        // actor（BattlePreviewActor）为站位演员，slot（BattleSlot）为阵位，boss（bool）区分首领，
        // sourceScale（float）为原始模型倍率。返回 void，开场及增援均按同一副本镜头放置脚点。
        internal void PositionDungeonActor(BattlePreviewActor actor,BattleSlot slot,bool boss,float sourceScale=1f)
        {
            // Dungeon reference12:40: the single boss stays on the right, rather than in the PvP front slot.
            var feet=boss?new Vector2(.84f,.25f):OnlineAllyFeet[slot.Position-1];
            if (slot.Side == BattleSide.Ally) feet.x += DungeonAllyRailInset;
            else if (!boss) feet.x = 1f - feet.x;
            float height=designSize*CombatCameraScale*2f,width=height*DesignAspect;
            var position=actor.transform.parent.position;
            actor.transform.parent.position=new Vector3((feet.x-.5f)*width,(feet.y-.5f)*height+dungeonLift,position.z);
            actor.SetBattleDisplayScale(OnlineBattleActorScale*sourceScale);
        }

        internal void BeginOnlineEntry(float wideScale)
        {
            onlineBackdropScale = wideScale;
            ResizeBackdrop();
            SetOnlineEntryScale(wideScale);
        }

        internal void SetOnlineEntryScale(float scale)
        {
            stageCamera.orthographicSize = BaselineSize * scale;
            if (!onlineBackdrop) return;
            float wide = Mathf.InverseLerp(1f, onlineBackdropScale, scale);
            var position = stageCamera.transform.position;
            position.y = OnlineEntryCameraY * wide;
            stageCamera.transform.position = position;
        }

        private float OnlineEntryCameraY => designSize * OnlineBattleCameraScale * 2f * ArenaEntryVerticalOffset;

        internal float OnlineEntryRightEdge(Vector3 worldPoint)
        {
            float depth = stageCamera.WorldToViewportPoint(worldPoint).z;
            return stageCamera.ViewportToWorldPoint(new Vector3(1f, .5f, depth)).x;
        }

        internal void ResizeBackdrop()
        {
            if (onlineBackdrop)
            {
                float frameHeight = designSize * OnlineBattleCameraScale * 2f;
                var source = onlineBackdrop.sprite.bounds.size;
                if (onlineBackdropFrame.HasValue)
                {
                    // Mock-only authored reference frame, with native-art overscan for entry and resize.
                    // Existing Arena/Tower composition continues through its original branch below.
                    var frame = onlineBackdropFrame.Value;
                    float nativeScale = frameHeight / (source.y * frame.height);
                    var offset = new Vector2((.5f - frame.center.x) * source.x,
                        (.5f - frame.center.y) * source.y) * nativeScale;
                    float entryHeight = BaselineSize * onlineBackdropScale;
                    float entryY = onlineBackdropScale > 1f ? OnlineEntryCameraY : 0f;
                    float visibleHalfWidth = source.x * nativeScale * .5f - Mathf.Abs(offset.x);
                    float visibleHalfHeight = source.y * nativeScale * .5f - Mathf.Abs(offset.y);
                    float fit = Mathf.Max(1f, entryHeight * stageCamera.aspect / visibleHalfWidth,
                        (entryHeight + Mathf.Abs(entryY)) / visibleHalfHeight);
                    onlineBackdrop.transform.localScale = Vector3.one * (nativeScale * fit);
                    onlineBackdrop.transform.position = new Vector3(offset.x * fit, offset.y * fit,
                        onlineBackdrop.transform.position.z);
                    return;
                }
                // Register the curtains and floor to the 16:9 reference, then allow room for the wide entry view.
                float centerY = (ArenaBackdropCenterY - .5f) * frameHeight;
                float scaleX = frameHeight * ArenaBackdropHorizontalZoom / source.y;
                float scaleY = frameHeight * ArenaBackdropVerticalZoom / source.y;
                float entryHalfHeight = BaselineSize * onlineBackdropScale;
                float entryCenterY = onlineBackdropScale > 1f ? OnlineEntryCameraY : 0f;
                float halfHeight = Mathf.Max(BaselineSize + Mathf.Abs(centerY),
                    entryHalfHeight + Mathf.Abs(centerY - entryCenterY));
                float coverage = Mathf.Max(1f,
                    2f * entryHalfHeight * stageCamera.aspect / (source.x * scaleX),
                    2f * halfHeight / (source.y * scaleY));
                onlineBackdrop.transform.localScale = new Vector3(scaleX * coverage, scaleY * coverage, 1f);
                onlineBackdrop.transform.position = new Vector3(0f, centerY, onlineBackdrop.transform.position.z);
                return;
            }
            if (sky == null || !sky.Transform || ground == null || !ground.Transform)
                foreach (var root in gameObject.scene.GetRootGameObjects())
                {
                    var skyLayer = root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Sky"));
                    var groundLayer = root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Ground"));
                    if (!skyLayer || !groundLayer || !skyLayer.TryGetComponent<SpriteRenderer>(out var skyRenderer) ||
                        !groundLayer.TryGetComponent<SpriteRenderer>(out var groundRenderer)) continue;
                    sky = new Backdrop(skyRenderer);
                    ground = new Backdrop(groundRenderer);
                    break;
                }
            if (sky == null || !sky.Transform || ground == null || !ground.Transform) return;
            float width = 2 * BaselineSize * stageCamera.aspect;
            // Extend only continuous sky/ground, keeping the horizon and actor feet in world space.
            ResizeLayer(sky, width, Mathf.Max(sky.Bounds.size.y, BaselineSize - sky.Bounds.min.y), true);
            ResizeLayer(ground, width, Mathf.Max(ground.Bounds.size.y, ground.Bounds.max.y + BaselineSize), false);
        }

        private static void ResizeLayer(Backdrop layer, float width, float height, bool fixBottom)
        {
            float x = Mathf.Max(1, width / layer.Bounds.size.x);
            float y = Mathf.Max(1, height / layer.Bounds.size.y);
            layer.Transform.localScale = Vector3.Scale(layer.Scale, new Vector3(x, y, 1));
            layer.Transform.position = layer.Position + Vector3.up * (height - layer.Bounds.size.y) * (fixBottom ? .5f : -.5f);
        }
    }
}
