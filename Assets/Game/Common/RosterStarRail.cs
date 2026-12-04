using System;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class RosterStarRail : LayoutGroup
    {
        [SerializeField] private Image[] stars=Array.Empty<Image>();
        private bool applying;
        public void Configure(Image[] values)
        {
            if(values==null||values.Length!=6)throw new InvalidOperationException("The original rarity rail requires its six images.");
            foreach(var value in values)if(!value||value.transform.parent!=transform)throw new InvalidOperationException("Rarity image escaped its existing rail.");
            stars=values;Apply();SetDirty();
        }
        public override void CalculateLayoutInputHorizontal(){base.CalculateLayoutInputHorizontal();SetLayoutInputForAxis(0,0,0,0);}
        public override void CalculateLayoutInputVertical()=>SetLayoutInputForAxis(0,0,0,1);
        public override void SetLayoutHorizontal()=>Apply();
        public override void SetLayoutVertical()=>Apply();
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        private void Apply()
        {
            if(applying||stars.Length!=6||!gameObject.scene.IsValid())return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            Vector2 actual=rectTransform.rect.size;if(actual.x<=0||actual.y<=0)return;applying=true;
            try
            {
                m_Tracker.Clear();
                // Fixed six slots do not compact when the image renderer is disabled.
                for(int i=0;i<stars.Length;i++)
                {
                    var target=stars[i].rectTransform;
                    m_Tracker.Add(this,target,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
                    Vector2 size=new Vector2(actual.x*.226f,actual.y*.74f);
                    Vector2 center=rectTransform.rect.min+new Vector2(actual.x*(.113f+i*.139f),actual.y*.52f);
                    target.anchorMin=target.anchorMax=Vector2.one*.5f;target.sizeDelta=size;
                    target.anchoredPosition=center-rectTransform.rect.center+Vector2.Scale(target.pivot-Vector2.one*.5f,size);
                }
            }
            finally{applying=false;}
        }
    }
}
