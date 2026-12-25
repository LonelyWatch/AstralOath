using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Common
{
    // 只移动视口，保持 ScrollRect 的滚动位置和复用卡片坐标不变。
    public sealed class ListEntrance
    {
        private readonly BindingScope owner;
        private RectTransform target;
        private CanvasGroup group;
        private Vector2 origin, applied, translation;
        private float opacity, duration, initial, progress;
        private bool blocksRaycasts;
        private int lastFrame;

        // 将动画绑定到页面。owner（BindingScope）是本次打开的作用域，构造函数无返回值。
        public ListEntrance(BindingScope owner)
        {
            this.owner = owner;
            owner.Add(Stop);
        }

        // 播放列表进场。viewport（RectTransform）为视口，offset（Vector2）为起始偏移，
        // seconds（float）为时长秒数，initialOpacity（float）为起始透明度比例。返回 void。
        public void Play(RectTransform viewport, Vector2 offset, float seconds, float initialOpacity = 1f)
        {
            Stop();
            if (!Application.isPlaying || owner.Token.IsCancellationRequested || !viewport ||
                !viewport.gameObject.activeInHierarchy || seconds <= 0f) return;
            target = viewport;
            origin = applied = viewport.anchoredPosition;
            if (!viewport.TryGetComponent(out group)) group = viewport.gameObject.AddComponent<CanvasGroup>();
            opacity = group.alpha;
            blocksRaycasts = group.blocksRaycasts;
            if (offset != Vector2.zero) group.blocksRaycasts = false;
            translation = offset;
            duration = seconds;
            initial = Mathf.Clamp01(initialOpacity);
            progress = 0f;
            lastFrame = Time.frameCount;
            // 确保布局队列先注册。首次激活时同一帧可能因尺寸和字体多次重排。
            UnityEngine.UI.CanvasUpdateRegistry.IsRebuildingLayout();
            Canvas.willRenderCanvases += Present;
            Present();
        }

        // 布局后按当前帧进度覆盖视口，同帧再次渲染只还原偏移。无参数，返回 void。
        private void Present()
        {
            if (!target || !group || !target.gameObject.activeInHierarchy || owner.Token.IsCancellationRequested)
            {
                Stop();
                return;
            }
            if (target.anchoredPosition != applied) origin = target.anchoredPosition;
            if (lastFrame != Time.frameCount)
            {
                lastFrame = Time.frameCount;
                // 首次加载的长帧也需保留过渡，单帧最多推进五分之一。
                progress = Mathf.Min(1f, progress + Mathf.Min(.2f, Time.unscaledDeltaTime / duration));
            }
            if (progress >= 1f) { Stop(); return; }
            float remaining = 1f - Mathf.SmoothStep(0f, 1f, progress);
            // 最后一小段偏移可能落入 RectTransform 的浮点忽略区间，提前精确归位。
            // 保存真正写入的值，避免把引擎舍入误差当成下一轮布局指定的新原点。
            var delta = translation * remaining;
            target.anchoredPosition = delta.sqrMagnitude < .000001f ? origin : origin + delta;
            applied = target.anchoredPosition;
            group.alpha = opacity * Mathf.Lerp(1f, initial, remaining);
        }

        // 切页、完成或销毁时撤销订阅，恢复页面原有坐标、透明度和输入状态。无参数，返回 void。
        public void Stop()
        {
            Canvas.willRenderCanvases -= Present;
            if (target && target.anchoredPosition == applied) target.anchoredPosition = origin;
            if (group)
            {
                group.alpha = opacity;
                group.blocksRaycasts = blocksRaycasts;
            }
            target = null;
            group = null;
        }
    }
}
