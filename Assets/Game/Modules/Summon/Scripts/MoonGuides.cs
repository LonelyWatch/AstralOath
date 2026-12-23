using System;
using System.Collections.Generic;
using AstralOath.Client.Skeletons;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Summon
{
    // 两名引导员共享一个透明画面。与抽卡开书特效分离，避免重播开书动作或遮挡标题。
    internal sealed class MoonGuides : IDisposable
    {
        private const int RenderLayer = 30;
        private const float Pixel = .01f;
        private const float DesignHeight = 720f;
        private readonly RawImage output;
        private readonly Material material;
        private readonly SummonPresentation.Layer left, right;
        private GameObject stage;
        private Camera camera;
        private ISkeletonPlayer biblika, bibleo;
        private RenderTexture target;
        private int lastFrame = -1;
        private bool visible, disposed;

        /// <summary>构建引导员合成层，待首次进入月光召唤时创建骨骼与相机。</summary>
        /// <param name="parent">RectTransform，月光召唤的全屏父节点，层级位于天空之上、标题之下。</param>
        /// <param name="left">SummonPresentation.Layer，左侧粉发引导员的待机立绘资源。</param>
        /// <param name="right">SummonPresentation.Layer，右侧紫发引导员的待机立绘资源。</param>
        /// <param name="composite">Shader，召唤演出共用的预乘透明合成着色器。</param>
        /// <returns>构造函数，无返回值。</returns>
        internal MoonGuides(RectTransform parent, SummonPresentation.Layer left, SummonPresentation.Layer right, Shader composite)
        {
            this.left = left ?? throw new ArgumentNullException(nameof(left));
            this.right = right ?? throw new ArgumentNullException(nameof(right));
            material = new Material(composite) { hideFlags = HideFlags.HideAndDontSave };
            output = new GameObject("MoonGuides", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            output.gameObject.SetActive(false);
            output.rectTransform.SetParent(parent, false);
            output.rectTransform.anchorMin = Vector2.zero;
            output.rectTransform.anchorMax = Vector2.one;
            output.rectTransform.sizeDelta = Vector2.zero;
            output.raycastTarget = false;
            output.material = material;
        }

        /// <summary>切换卡池时同步控制待机画面、相机和逐帧更新，复用已解析的骨骼。</summary>
        /// <param name="show">bool，为真时显示月光引导员，为假时暂停并隐藏。</param>
        /// <returns>void，无返回值。</returns>
        internal void Show(bool show)
        {
            if (disposed || visible == show) return;
            if (show)
            {
                try
                {
                    if (!stage)
                    {
                        stage = new GameObject("MoonStage") { layer = RenderLayer, hideFlags = HideFlags.HideAndDontSave };
                        stage.transform.position = new Vector3(34500f, 20000f, 0f);
                        camera = new GameObject("MoonCamera").AddComponent<Camera>();
                        camera.enabled = false;
                        camera.transform.SetParent(stage.transform, false);
                        camera.transform.localPosition = Vector3.back * 10f;
                        camera.orthographic = true;
                        camera.orthographicSize = DesignHeight * Pixel * .5f;
                        camera.nearClipPlane = .1f;
                        camera.farClipPlane = 20f;
                        camera.clearFlags = CameraClearFlags.SolidColor;
                        camera.backgroundColor = Color.clear;
                        camera.cullingMask = 1 << RenderLayer;
                        camera.allowHDR = camera.allowMSAA = false;
                        camera.depth = -110;
                        biblika = Create(left, "Biblika");
                        bibleo = Create(right, "Bibleo");
                    }
                    stage.SetActive(true);
                    output.gameObject.SetActive(true);
                    Resize();
                    camera.enabled = true;
                    Canvas.willRenderCanvases += Update;
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }
            else
            {
                Canvas.willRenderCanvases -= Update;
                output.gameObject.SetActive(false);
                camera.enabled = false;
                stage.SetActive(false);
            }
            visible = show;
        }

        /// <summary>用现有立绘播放器启动原始待机循环，保留头发、衣袖、眼神的独立动画。</summary>
        /// <param name="layer">SummonPresentation.Layer，角色的骨骼文档、图集与纹理页。</param>
        /// <param name="name">string，角色在独立渲染场景中的节点名。</param>
        /// <returns>ISkeletonPlayer，归本窗口持有和释放的角色播放器。</returns>
        private ISkeletonPlayer Create(SummonPresentation.Layer layer, string name)
        {
            var textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
            for (int i = 0; i < layer.pages.Length; ++i) textures.Add(layer.pageNames[i], layer.pages[i]);
            var source = new SkeletonPlayerSource(layer.skeleton.text, layer.atlas.text, textures, true, Pixel);
            var actor = new SkeletonPlayerFactory().Create(source, stage.transform);
            try
            {
                actor.Root.name = name;
                actor.Play(layer.animation, layer.loop);
                return actor;
            }
            catch
            {
                actor.Dispose();
                throw;
            }
        }

        /// <summary>按当前画布像素分配共用画面，并按立绘根骨偏移及可见宽度校准人物站位。无参数。</summary>
        /// <returns>void，无返回值。</returns>
        private void Resize()
        {
            var rect = output.rectTransform.rect;
            float aspect = rect.width > 0 && rect.height > 0 ? rect.width / rect.height : 16f / 9f;
            float scale = output.canvas ? output.canvas.scaleFactor : 1f;
            int limit = Mathf.Min(4096, SystemInfo.maxTextureSize);
            int height = Mathf.Max(1, Mathf.RoundToInt(Mathf.Min(Mathf.Max(DesignHeight, rect.height * scale),
                limit / Mathf.Max(1f, aspect))));
            int width = Mathf.Clamp(Mathf.RoundToInt(aspect * height), 1, limit);
            if (target && target.width == width && target.height == height && target.IsCreated()) return;
            var replacement = new RenderTexture(width, height, 16, RenderTextureFormat.ARGB32)
                { name = "MoonGuides", hideFlags = HideFlags.HideAndDontSave };
            if (!replacement.Create())
            {
                Object.Destroy(replacement);
                throw new InvalidOperationException("Could not allocate the moonlight portrait surface.");
            }
            camera.targetTexture = replacement;
            camera.aspect = aspect;

            // 参考画面扣除左侧黑边为 2464 × 1200。眼部骨骼中点决定横向锚点，
            // 缩放绕初始眼位进行，保留整段待机动画的自然起伏，不逐帧追踪骨骼。
            float span = DesignHeight * aspect;
            float narrow = Mathf.InverseLerp(16f / 9f, 4f / 3f, aspect);
            float fit = 1f - .145f * narrow;
            float leftScale = left.scale * fit;
            float rightScale = right.scale * fit;
            biblika.Root.transform.localScale = Vector3.one * leftScale;
            bibleo.Root.transform.localScale = Vector3.one * rightScale;
            biblika.Root.transform.localPosition = new Vector3(
                -.1583f * span - 2.4f - 11f * narrow - 45f * leftScale, 100f - 612f * leftScale, 0f) * Pixel;
            bibleo.Root.transform.localPosition = new Vector3(
                .3072f * span + 1.8f + 57f * narrow + 21f * rightScale, 133.5f - 578f * rightScale, 0f) * Pixel;

            // 画布改变尺寸可能晚于相机渲染。先绘制再发布，避免闪过未初始化的纹理。
            try { camera.Render(); }
            catch
            {
                camera.targetTexture = target;
                Object.Destroy(replacement);
                throw;
            }
            var previous = target;
            target = replacement;
            output.texture = target;
            output.canvasRenderer.SetTexture(target);
            if (previous) Object.Destroy(previous);
        }

        /// <summary>每帧只推进一次待机动画，父界面隐藏时不继续渲染。无参数。</summary>
        /// <returns>void，无返回值。</returns>
        private void Update()
        {
            if (!visible || !output || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            camera.enabled = output.isActiveAndEnabled;
            if (!camera.enabled) return;
            Resize();
            float delta = Time.unscaledDeltaTime;
            biblika.Tick(delta * left.speed);
            bibleo.Tick(delta * right.speed);
        }

        /// <summary>解绑画布事件，释放本窗口创建的骨骼、相机、合成材质和渲染目标。无参数。</summary>
        /// <returns>void，无返回值。</returns>
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Canvas.willRenderCanvases -= Update;
            if (stage) stage.SetActive(false);
            if (camera) camera.targetTexture = null;
            if (output)
            {
                output.gameObject.SetActive(false);
                output.texture = null;
                output.material = null;
                Object.Destroy(output.gameObject);
            }
            biblika?.Dispose();
            bibleo?.Dispose();
            if (stage) Object.Destroy(stage);
            if (target) Object.Destroy(target);
            if (material) Object.Destroy(material);
        }
    }
}
