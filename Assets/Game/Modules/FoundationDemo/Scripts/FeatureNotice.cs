using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    // Shared artwork lives in Common. This ordinary view stays in the existing hot
    // assembly so adding the banner does not change the stable Common/AOT boundary.
    public sealed class FeatureNotice : UIPanelBase
    {
        public const string Address="common/feature-notice";
        public override string PrefabPath=>Address;
        public GameButton Dismiss=>Bindings.Require<GameButton>("dismiss");
        public GameText Title=>Bindings.Require<GameText>("title");
        public GameText Message=>Bindings.Require<GameText>("message");
        public GameText CloseLabel=>Bindings.Require<GameText>("closeLabel");
        private RectTransform Banner => Bindings.Require<Image>("surface").rectTransform;
        public override void Validate(){_=Dismiss;_=Title;_=Message;_=CloseLabel;_=Banner;}

        // caption 为通用弹板标题。消除按钮排版换行，按横幅宽度单行缩放，复用时从原字号重新适配。
        internal void SetTitle(string caption)
        {
            GameText title = Title;
            // 标题跟随 BannerTextLayout 使用横幅的 76% 宽度，保持横竖比变化时的锚点。
            if (!title.enableAutoSizing)
            {
                title.fontSizeMax = title.fontSize;
                title.fontSizeMin = Mathf.Min(12f, title.fontSizeMax);
                title.enableAutoSizing = true;
            }
            title.enableWordWrapping = false;
            title.text = (caption ?? "").Replace("\r", "").Replace("\n", "")
                .Replace("\u2028", "").Replace("\u2029", "");
        }

        internal BindingMap RankCap=>Bindings.Require<BindingMap>("rankCap");

        internal WindowFade OpenBanner(BindingScope opening,bool rankCap=false)
        {
            // The SourceOverlay material on the prefab already converts coverage to linear light.
            // Reapplying that conversion here would erase the background when the banner opens.
            Banner.gameObject.SetActive(!rankCap);
            RankCap.gameObject.SetActive(rankCap);
            var banner = rankCap ? (RectTransform)RankCap.transform : Banner;
            var scale = banner.localScale;
            var copy = new CanvasGroup[banner.childCount];
            for (int i = 0; i < copy.Length; i++)
            {
                var item = banner.GetChild(i);
                if (!item.TryGetComponent<CanvasGroup>(out var group)) group = item.gameObject.AddComponent<CanvasGroup>();
                copy[i] = group;
            }

            var surface = Root.GetComponent<CanvasGroup>();
            var fade = new WindowFade(surface, opening.Token);
            opening.Token.Register(() =>
            {
                if (!Root) return;
                Root.SetActive(false);
                banner.localScale = scale;
                foreach (var item in copy) item.alpha = 1f;
            });
            Root.SetActive(true);
            _ = fade.EnterAsync(.04f);
            _ = RevealAsync(banner, scale, copy, surface, opening.Token);
            return fade;
        }

        // The backdrop settles within one recorded frame. The banner expands from
        // its centre first, then its type and ornaments appear at their final size.
        private static async Task RevealAsync(RectTransform banner, Vector3 scale, CanvasGroup[] copy,
            CanvasGroup surface, CancellationToken token)
        {
            const float expand = .16f, lettering = .25f;
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            double start = Time.unscaledTimeAsDouble;
            float elapsed = 0f;
            // ExitAsync disables interaction immediately. Keep the last drawn
            // content still during dismissal and let the whole surface fade out.
            while (!token.IsCancellationRequested && surface && surface.interactable && banner)
            {
                float remaining = 1f - Mathf.Clamp01(elapsed / expand);
                banner.localScale = new Vector3(scale.x, scale.y * (1f - .96f * remaining * remaining), scale.z);
                float unread = 1f - Mathf.Clamp01((elapsed - expand) / lettering);
                float ink = 1f - unread * unread;
                float alpha = linear && ink < 1f ? Mathf.GammaToLinearSpace(ink) : ink;
                foreach (var item in copy) item.alpha = alpha;
                if (elapsed >= expand + lettering) return;
                await Task.Yield();
                elapsed = Mathf.Min((float)(Time.unscaledTimeAsDouble - start), elapsed + .05f);
            }
        }

        public static FeatureNotice ForInstance(GameObject instance)
        {
            var view=new FeatureNotice();view.BindTo(instance);return view;
        }
    }
}
