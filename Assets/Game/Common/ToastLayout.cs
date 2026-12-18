using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    // The original fitter owns Notice. This owner follows its actual dimensions,
    // preserving the independent animation displacement on the parent content.
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public sealed class ToastLayout : UIBehaviour, ILayoutSelfController
    {
        [SerializeField] private RectTransform content, message, background;
        private bool applying, initialized;
        private Vector2 basePosition, previousRoot, previousNotice;
        internal event Action<Vector2> BaseChanged;
        public Vector2 BasePosition => basePosition;

        public void Configure(RectTransform content, RectTransform message, RectTransform background)
        { this.content=content;this.message=message;this.background=background;EnsureLayout(); }
        public void SetLayoutHorizontal()=>EnsureLayout();
        public void SetLayoutVertical()=>EnsureLayout();
        protected override void OnEnable()
        {
            base.OnEnable();if(!CanWrite)return;
            Canvas.willRenderCanvases+=EnsureLayout;EnsureLayout();
        }
        protected override void OnDisable(){Canvas.willRenderCanvases-=EnsureLayout;base.OnDisable();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();EnsureLayout();}
        protected override void OnDestroy(){Canvas.willRenderCanvases-=EnsureLayout;BaseChanged=null;base.OnDestroy();}
        private bool CanWrite
        {
            get
            {
#if UNITY_EDITOR
                if(UnityEditor.EditorUtility.IsPersistent(this))return false;
#endif
                return gameObject.scene.IsValid();
            }
        }

        // A canvas can round-trip world-space dimensions by a few ten-thousandths
        // of a design pixel on activation. This is not a resize. In particular,
        // do not replace the authored resting pose when only the fitter wakes up.
        private static bool SameSize(Vector2 a, Vector2 b) => (a - b).sqrMagnitude < .001f * .001f;

        public void EnsureLayout()
        {
            if (applying || !content || !message || !background || !CanWrite) return;
            var root = content.parent as RectTransform;
            if (!root) return;
            Vector2 viewport = root.rect.size;
            if (viewport.x <= 0 || viewport.y <= 0) return;
            var notice = (RectTransform)transform;
            bool resized = !initialized || !SameSize(previousRoot, viewport);
            if (!resized && SameSize(previousNotice, notice.rect.size)) return;

            applying = true;
            try
            {
                if (resized)
                {
                    // The 720-unit design puts the bottom 19 units offscreen.
                    var target = new Vector2(0, (-19f + 140f * content.pivot.y) * (viewport.y / 720f));
                    var position = content.anchoredPosition;
                    if (!initialized && SameSize(position, target)) target = position;
                    float motion = initialized ? position.y - basePosition.y : 0f;
                    var size = new Vector2(-.04f * viewport.x, viewport.y * (140f / 720f));
                    if (content.anchorMin != Vector2.zero) content.anchorMin = Vector2.zero;
                    if (content.anchorMax != Vector2.right) content.anchorMax = Vector2.right;
                    if (!SameSize(content.sizeDelta, size)) content.sizeDelta = size;
                    var next = target + Vector2.up * motion;
                    if (content.anchoredPosition != next) content.anchoredPosition = next;
                    bool moved = !initialized || !basePosition.Equals(target);
                    basePosition = target;
                    initialized = true;
                    previousRoot = viewport;
                    if (moved) BaseChanged?.Invoke(target);
                }

                // A fitted width change affects the two children only. Rewriting
                // the animated parent here accumulated offsets across visibility changes.
                var fitted = notice.rect.size;
                if (fitted.x > 0 && fitted.y > 0 && !SameSize(previousNotice, fitted))
                {
                    Point(message, fitted, .08f, 62f / 140f - .445f / 2f, .84f, .445f);
                    float bgLeft = -1f / 624f, bgRight = bgLeft + 1;
                    background.anchorMin = Vector2.zero;
                    background.anchorMax = Vector2.one;
                    background.sizeDelta = new Vector2(fitted.x * (bgRight - bgLeft - 1), 0);
                    background.anchoredPosition = new Vector2(fitted.x * (bgLeft + (bgRight - bgLeft) * background.pivot.x - .5f), 0);
                    previousNotice = fitted;
                }
            }
            finally { applying = false; }
        }
        private static void Point(RectTransform rect,Vector2 parent,float left,float top,float width,float height)
        {
            float right=left+width,bottom=1-top-height,upper=1-top;var span=new Vector2(right-left,upper-bottom);
            rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=Vector2.Scale(parent,span);
            rect.anchoredPosition=Vector2.Scale(parent,new Vector2(left,bottom)+Vector2.Scale(span,rect.pivot)-Vector2.one*.5f);
        }
    }
}
