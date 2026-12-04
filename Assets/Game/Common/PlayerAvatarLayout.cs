using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class PlayerAvatarLayout : UIBehaviour, ILayoutSelfController
    {
        public const float ReferenceHeight = 126f;

        [SerializeField] private RectTransform content;
        [SerializeField] private RectTransform plate;
        [SerializeField] private RectTransform clip;
        [SerializeField] private RectTransform portrait;
        [SerializeField] private RectTransform frame;
        [SerializeField] private RectTransform owner;
        [SerializeField] private RectTransform badge;
        [SerializeField] private Vector2 frameSize = Vector2.one * ReferenceHeight;
        [SerializeField] private Vector2 framePosition;
        [SerializeField] private float plateSize = 112f;
        [SerializeField] private float clipSize = 110f;
        [SerializeField] private float portraitInset;

        public void Configure(RectTransform artwork, RectTransform background, BindingMap map)
        {
            content = artwork;
            plate = background;
            portrait = map.Require<Image>("portrait").rectTransform;
            clip = (RectTransform)portrait.parent;
            frame = map.Require<Image>("frame").rectTransform;
            owner = map.Require<Image>("owner").rectTransform;
            badge = map.Require<Image>("badge").rectTransform;
            ApplyLayout();
        }

        public void SetFrame(Vector2 size, Vector2 position)
        {
            frameSize = size;
            framePosition = position;
            ApplyLayout();
        }

        public void SetFaceSizes(float backgroundSize, float maskSize)
        {
            plateSize = backgroundSize;
            clipSize = maskSize;
            ApplyLayout();
        }

        public void SetPortraitInset(float inset)
        {
            portraitInset = inset;
            ApplyLayout();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            ApplyLayout();
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            ApplyLayout();
        }

        public void SetLayoutHorizontal() => ApplyLayout();
        public void SetLayoutVertical() => ApplyLayout();

        private void ApplyLayout()
        {
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(this)) return;
#endif
            if (!content || !plate || !clip || !portrait || !frame || !owner || !badge)
                return;
            var bounds = ((RectTransform)transform).rect;
            // AuthoredHeightLayout owns uniform transform scale. Adapt local X bounds
            // so Image.preserveAspect still sees the original non-square rectangle.
            float ratio = bounds.height == 0 ? 0 : bounds.width / bounds.height;
            Center(content, new Vector2(ReferenceHeight * ratio, ReferenceHeight), Vector2.zero);
            Center(plate, new Vector2(plateSize * ratio, plateSize), Vector2.zero);
            Center(clip, new Vector2(clipSize * ratio, clipSize), Vector2.zero);
            Center(frame, new Vector2(frameSize.x * ratio, frameSize.y), new Vector2(framePosition.x * ratio, framePosition.y));
            Center(owner, new Vector2(30.24f * ratio, 26.46f), new Vector2(-47.88f * ratio, 49.77f));
            Center(badge, new Vector2(41.58f * ratio, 41.58f), new Vector2(52.29f * ratio, -35.91f));
            if (portraitInset == 0)
            {
                // The portrait genuinely fills its concrete mask rectangle.
                portrait.anchorMin = Vector2.zero;
                portrait.anchorMax = Vector2.one;
                portrait.pivot = Vector2.one * .5f;
                portrait.sizeDelta = portrait.anchoredPosition = Vector2.zero;
            }
            else
            {
                float size = clipSize * (1 - 2 * portraitInset);
                Center(portrait, new Vector2(size * ratio, size), Vector2.zero);
            }
        }

        private static void Center(RectTransform rect, Vector2 size, Vector2 position)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
        }
    }
}
