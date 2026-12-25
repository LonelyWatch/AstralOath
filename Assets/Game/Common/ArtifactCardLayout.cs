using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    // One shared native owner, measured through actual bag/material/picker factories.
    // No wrapper, font or transform scaling.
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public sealed class ArtifactCardLayout : LayoutGroup
    {
        [SerializeField] RectTransform emblem, banner, rim, role, level, nameLabel, experience, count, locked, selection;
        [SerializeField] RectTransform[] stars = Array.Empty<RectTransform>(), slots = Array.Empty<RectTransform>(), breaks = Array.Empty<RectTransform>();
        RectTransform wearer;
        float previousWidth;
        bool applying;
        // Set on every reuse before Arrange. Material and replacement lists use the standard face.
        public bool FullBag { get; set; }
        public IEnumerable<RectTransform> OwnedRects => new[] { emblem, banner, rim, role, level, nameLabel, experience, count, locked, selection }.Concat(stars).Concat(slots).Concat(breaks);

        public void Configure(BindingMap map)
        {
            RectTransform Image(string key) => map.Require<UnityEngine.UI.Image>(key).rectTransform;
            emblem = Image("artifactCardPortrait"); banner = Image("artifactCardBanner"); role = Image("artifactCardRole");
            level = map.Require<GameText>("artifactCardLimit").rectTransform; nameLabel = map.Require<GameText>("artifactCardName").rectTransform;
            experience = Image("materialExp"); count = map.Require<GameText>("materialCount").rectTransform;
            locked = Image("artifactCardLock"); selection = Image("artifactCardSelection");
            rim = map.GetComponentsInChildren<RectTransform>(true).Single(rect => rect.parent == map.transform && rect.name == "ArtifactBannerRim");
            stars = Enumerable.Range(0, 5).Select(i => Image("star" + i)).ToArray();
            slots = Enumerable.Range(0, 5).Select(i => Image("breakSlot" + i)).ToArray();
            breaks = Enumerable.Range(0, 5).Select(i => Image("break" + i)).ToArray();
            if (OwnedRects.Count() != 25 || OwnedRects.Distinct().Count() != 25 || OwnedRects.Any(rect => !rect)) throw new InvalidOperationException("神器卡25原生角色不完整。");
            wearer=(RectTransform)map.Require<BindingMap>("artifactCardWearer").transform;
            Arrange(); SetDirty();
        }
        public override void CalculateLayoutInputHorizontal() { base.CalculateLayoutInputHorizontal(); SetLayoutInputForAxis(0, 0, 0, 0); }
        public override void CalculateLayoutInputVertical() => SetLayoutInputForAxis(0, 0, 0, 1);
        public override void SetLayoutHorizontal() => Arrange();
        public override void SetLayoutVertical() => Arrange();
        protected override void OnEnable() { base.OnEnable(); Arrange(); }
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); Arrange(); }
        // 无参数，返回 void。按卡片尺寸摆放徽章、星星和横幅，并保留已居中的星列。
        public void Arrange()
        {
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(this)) return;
#endif
            if (applying || OwnedRects.Count() != 25 || OwnedRects.Any(rect => !rect)) return;
            Vector2 size = rectTransform.rect.size; if (size.x <= 0 || size.y <= 0) return;
            applying = true;
            try
            {
                m_Tracker.Clear();
                // The 358x135 source face has a116x128 left emblem and a260x92 banner.
                // These are actual card-space rectangles, not a scaled text hierarchy.
                float bannerTop = size.y * (FullBag ? 19 : 24) / 135;
                float labelLeft = size.x * (FullBag ? .344f : .347f);
                float slotTop = size.y * (FullBag ? .72f : .825f);
                float bannerLeft = size.x * (FullBag ? 84 : 88) / 358;
                Box(emblem, new Vector2(size.x * 116 / 358, size.y * 128 / 135), FullBag ? size.x * .01f : 0, size.y * .012f);
                Box(banner, new Vector2(size.x * 260 / 358, size.y * 92 / 135), bannerLeft, bannerTop);
                Box(rim, new Vector2(size.x * 272 / 358, size.y * 114 / 135), bannerLeft, bannerTop - size.y * 10 / 135);
                Box(role, new Vector2(size.x * .077f, size.y * .206f), labelLeft + size.x * .004f, size.y * .163f);
                Box(level, new Vector2(size.x * .63f, size.y * .223f), labelLeft + (FullBag ? size.x * .007f : 0), size.y * (FullBag ? .321f : .385f));
                Box(nameLabel, new Vector2(size.x * .63f, size.y * .229f), labelLeft, size.y * (FullBag ? .507f : .603f));
                Box(experience, new Vector2(size.x * .267f, size.y * .238f), size.x * .022f, -size.y * .004f);
                Box(count, new Vector2(size.x * .297f, size.y * .221f), size.x * .011f, size.y * .723f);
                Box(locked, new Vector2(size.x * .083f, size.y * .22f), size.x * .005f, size.y * (FullBag ? .097f : .062f));
                for (int i = 0; i < 5; i++)
                {
                    float x = labelLeft + size.x * (.003f + i * .084f);
                    Box(slots[i], new Vector2(size.x * .088f, size.y * .075f), x, slotTop);
                    Box(breaks[i], new Vector2(size.x * .088f, size.y * .075f), x, slotTop);
                    var star = stars[i];
                    // Prepare real metrics before the helper ctor. Subsequent same-width
                    // layout passes retain Show's X state and every enabled/hidden flag.
                    // A changed parent width reprojects that existing state, including
                    // hidden stars that formerly followed their proportional anchors.
                    float starX = previousWidth > 0 ? star.anchoredPosition.x * (size.x / previousWidth) : size.x * (.014f + i * .059f + .071f * star.pivot.x - .5f);
                    m_Tracker.Add(this, star, DrivenTransformProperties.Anchors | DrivenTransformProperties.AnchoredPositionY | DrivenTransformProperties.SizeDelta);
                    star.anchorMin = star.anchorMax = Vector2.one * .5f;
                    star.sizeDelta = FullBag ? new Vector2(size.x * .065f, size.y * .170f) : new Vector2(size.x * .071f, size.y * .185f);
                    star.anchoredPosition = new Vector2(starX, size.y * (.5f - (FullBag ? .756f : .787f)) - star.sizeDelta.y * (1 - star.pivot.y));
                }
                // The sliced selection is a genuine card-following background with a
                // small authored outset. Its sprite, PPU and transform scale stay intact.
                m_Tracker.Add(this, selection, DrivenTransformProperties.Anchors | DrivenTransformProperties.AnchoredPosition | DrivenTransformProperties.SizeDelta);
                selection.anchorMin = Vector2.zero; selection.anchorMax = Vector2.one;
                selection.sizeDelta = FullBag ? new Vector2(0, -size.y * .08f) : new Vector2(size.x * .044f, size.y * .018f);
                selection.anchoredPosition = FullBag ? new Vector2(-size.x * .004f, size.y * .025f) : new Vector2(size.x * (-.018f + .044f * selection.pivot.x), size.y * (-.008f + .018f * selection.pivot.y));
                if(!wearer)wearer=(RectTransform)GetComponent<BindingMap>().Require<BindingMap>("artifactCardWearer").transform;
                AvatarFrames.ArtifactWearer(wearer);
                previousWidth = size.x;
            }
            finally { applying = false; }
        }
        void Box(RectTransform rect, Vector2 size, float left, float top)
        {
            m_Tracker.Add(this, rect, DrivenTransformProperties.Anchors | DrivenTransformProperties.AnchoredPosition | DrivenTransformProperties.SizeDelta);
            rect.anchorMin = rect.anchorMax = Vector2.one * .5f; rect.sizeDelta = size;
            Vector2 parent = ((RectTransform)rect.parent).rect.size;
            rect.anchoredPosition = new Vector2(left + size.x * rect.pivot.x - parent.x * .5f, parent.y * .5f - top - size.y * (1 - rect.pivot.y));
        }
    }
}
