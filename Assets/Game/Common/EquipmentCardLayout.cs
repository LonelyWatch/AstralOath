using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class EquipmentCardLayout : UIBehaviour, ILayoutSelfController
    {
        [SerializeField] private RectTransform artwork, icon, set, level, wearer, badge, outline, footer;
        [SerializeField] private bool squareArtwork, stackOutline;
        [SerializeField] private RectTransform penguin;
        [SerializeField] private bool itemProfile;
        private bool applying;

        public bool SquareArtwork => squareArtwork;
        public bool StackOutline => stackOutline;
        public bool ItemProfile => itemProfile;

        public void Configure(BindingMap map, bool square, bool stack)
        {
            artwork = map.Require<RectTransform>("art");
            icon = map.Require<Image>("icon").rectTransform;
            set = map.Require<Image>("setIcon").rectTransform;
            level = map.Require<GameText>("level").rectTransform;
            wearer = (RectTransform)map.Require<BindingMap>("wearer").transform;
            badge = (RectTransform)map.Require<BindingMap>("badge").transform;
            outline = map.Require<Image>("highlight").rectTransform;
            footer = (RectTransform)map.Require<GameText>("stat").transform.parent;
            squareArtwork = square; stackOutline = stack;
            ApplyLayout();
        }

        public void SetPenguin(RectTransform value) { if(value&&value.parent!=artwork)throw new System.InvalidOperationException("Round avatar must belong to this actual artwork.");penguin=value;ApplyLayout(); }
        public void SetSquareArtwork(bool value) { squareArtwork = value; ApplyLayout(); }
        public void SetStackOutline(bool value) { stackOutline = value; ApplyLayout(); }
        public void SetItemProfile(bool value) { itemProfile = value; ApplyLayout(); }
        public void SetLayoutHorizontal() => ApplyLayout();
        public void SetLayoutVertical() => ApplyLayout();
        protected override void OnEnable() { base.OnEnable(); ApplyLayout(); }
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); ApplyLayout(); }

        private void ApplyLayout()
        {
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(this)) return;
#endif
            if (applying || !artwork || !icon || !set || !level || !wearer || !badge || !outline || !footer) return;
            Vector2 size = ((RectTransform)transform).rect.size;
            // A detached prefab/fitter can legitimately have no concrete parent bounds yet.
            // Keep its authored semantic geometry until the actual parent supplies dimensions.
            if (size.x <= 0 || size.y <= 0) return;
            applying = true;
            try
            {
                if (itemProfile)
                {
                    // Original inventory_card:100x129 shell centered at(57,71.5),96px grade at(55,88),
                    // and quantity at(55,30). This explicit instance profile leaves all equipment defaults intact.
                    var unit = new Vector2(size.x / 100f, size.y / 129f);
                    var itemSize = Vector2.Scale(unit, new Vector2(96,96));
                    Point(artwork,Vector2.one * .5f,itemSize,Vector2.Scale(unit,new Vector2(-2,16.5f)));
                    Fill(icon,itemSize * (6f / 96f),-itemSize * (6f / 96f));
                    Point(footer,Vector2.one * .5f,Vector2.Scale(unit,new Vector2(66 * .6f,50 * .6f)),
                        Vector2.Scale(unit,new Vector2(-2,-41.5f)));
                    return;
                }
                Vector2 artSize = squareArtwork ? size : new Vector2(size.x,size.y * (86f / 111f));
                if (squareArtwork) Fill(artwork,Vector2.zero,Vector2.zero);
                else
                {
                    // Inventory cards reserve the lower 25 of their original111 design units for the stat footer.
                    artwork.anchorMin = new Vector2(0,1); artwork.anchorMax = Vector2.one; artwork.pivot = Vector2.one * .5f;
                    artwork.sizeDelta = new Vector2(0,artSize.y); artwork.anchoredPosition = new Vector2(0,-artSize.y * .5f);
                }
                // The original96px quality frame contains an84px item. Insets follow the frame's actual two axes;
                // Image.preserveAspect and all existing sliced borders retain their own rendering behavior.
                Fill(icon,artSize * (6f / 96f),-artSize * (6f / 96f));
                Point(set,Vector2.right,new Vector2(artSize.x * (44f / 96f),artSize.y * (44f / 96f)),
                    new Vector2(artSize.x * (.628f + 22f / 96f - 1),artSize.y * (1 - .578f - 22f / 96f)));
                Point(level,Vector2.up,new Vector2(artSize.x * .55f,artSize.y * .223f),
                    new Vector2(artSize.x * (.14f + .55f * .5f),-artSize.y * (.094f + .223f * .5f)));
                Point(wearer,Vector2.zero,artSize * .5f,new Vector2(artSize.x * (-.055f + .25f),artSize.y * (1 - .55f - .25f)));
                Point(badge,Vector2.one,new Vector2(artSize.x * .405f,artSize.y * .29f),
                    new Vector2(artSize.x * (.67f + .405f * .5f - 1),artSize.y * (.055f - .29f * .5f)));
                if(penguin)AvatarFrames.Penguin(penguin);
                Vector2 outset = new Vector2(size.x * (stackOutline ? .06f : .033f),size.y * (stackOutline ? .045f : .025f));
                Fill(outline,-outset,outset);
                Point(footer,new Vector2(.5f,0),new Vector2(size.x * .94f,size.y * .215f),new Vector2(0,size.y * (1 - .75f - .215f * .5f)));
            }
            finally { applying = false; }
        }

        private static void Point(RectTransform rect,Vector2 anchor,Vector2 size,Vector2 position)
        {
            rect.anchorMin = rect.anchorMax = anchor; rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = size; rect.anchoredPosition = position;
        }
        private static void Fill(RectTransform rect,Vector2 lower,Vector2 upper)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = upper - lower; rect.anchoredPosition = (lower + upper) * .5f;
        }
    }
}
