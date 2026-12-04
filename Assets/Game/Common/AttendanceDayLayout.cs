using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class AttendanceDayLayout : LayoutGroup
    {
        [SerializeField] private RectTransform date, reward, icon, quantity, check;
        private bool applying;

        public void Configure(BindingMap map)
        {
            date = (RectTransform)map.Require<GameText>("day").transform.parent;
            reward = (RectTransform)map.Require<GameButton>("inspect").transform;
            icon = map.Require<Image>("rewardIcon").rectTransform;
            quantity = map.Require<GameText>("quantity").rectTransform;
            var stamp = map.Require<GameObject>("stamp").transform;
            foreach (var image in stamp.GetComponentsInChildren<Image>(true))
                if (image.transform != stamp) check = image.rectTransform;
            Place(date,new Vector2(.5f,1)); Place(reward,new Vector2(.5f,1));
            Place(icon,Vector2.one*.5f); Place(quantity,new Vector2(.5f,0)); Place(check,Vector2.one*.5f);
            ApplyLayout(); SetDirty();
        }

        public override void CalculateLayoutInputHorizontal()
        {
            base.CalculateLayoutInputHorizontal();
            // This owner only arranges an already-sized calendar cell. Its labels must
            // never advertise preferred/flexible dimensions to an outer calendar layout.
            SetLayoutInputForAxis(0,0,0,0);
        }
        public override void CalculateLayoutInputVertical() => SetLayoutInputForAxis(0,0,0,1);
        public override void SetLayoutHorizontal() => ApplyLayout();
        public override void SetLayoutVertical() => ApplyLayout();
        protected override void OnEnable() { base.OnEnable(); ApplyLayout(); }
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); ApplyLayout(); }

        private void ApplyLayout()
        {
            if (applying || !date || !reward || !icon || !quantity || !check) return;
            Vector2 cell = rectTransform.rect.size;
            if (cell.x <= 0 || cell.y <= 0) return; // A detached source has no inferred design size.
            applying = true;
            try
            {
                m_Tracker.Clear();
                const float dateBand = .248f, dateTopOutset = .014f, bandGap = .015f, rewardBand = .75f;
                float dateHeight = cell.y*dateBand;
                float rewardTop = cell.y*(dateBand-dateTopOutset+bandGap);
                Vector2 item = new Vector2(cell.x*.97f,cell.y*rewardBand);
                Box(date,new Vector2(.5f,1),new Vector2(cell.x*1.048f,dateHeight),new Vector2(0,cell.y*dateTopOutset-dateHeight*.5f));
                Box(reward,new Vector2(.5f,1),item,new Vector2(0,-rewardTop-item.y*.5f));
                // The item bitmap shares a centered92% inset box. Its source vertical
                // optical offset and preserveAspect behavior remain independent of text.
                Box(icon,Vector2.one*.5f,item*.92f,new Vector2(0,item.y*.015f));
                Box(quantity,new Vector2(.5f,0),new Vector2(item.x*1.26f,item.y*.32f),new Vector2(0,item.y*.12f));
                Box(check,Vector2.one*.5f,item*.4f,Vector2.zero);
            }
            finally { applying = false; }
        }

        private static void Place(RectTransform target,Vector2 anchor)
        {
            if (!target) return;
            target.anchorMin = target.anchorMax = anchor; target.pivot = Vector2.one*.5f;
        }
        private void Box(RectTransform target,Vector2 anchor,Vector2 size,Vector2 position)
        {
            m_Tracker.Add(this,target,DrivenTransformProperties.Anchors | DrivenTransformProperties.Pivot |
                DrivenTransformProperties.AnchoredPosition | DrivenTransformProperties.SizeDelta);
            Place(target,anchor); target.sizeDelta = size; target.anchoredPosition = position;
        }
    }
}
