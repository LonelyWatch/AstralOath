using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class SlotRowLayout:LayoutGroup
    {
        [SerializeField] RectTransform artwork,statIcon,statValue,title;
        bool applying;
        public IEnumerable<RectTransform> OwnedRects=>new[]{artwork,statIcon,statValue,title};
        public void Configure(RectTransform root)
        {
            if(root!=rectTransform)throw new InvalidOperationException("Slot row must retain its actual factory root.");
            RectTransform Find(string path)=>(RectTransform)root.Find(NodeLabel.Path(path));
            artwork=Find("Square equipment art");statIcon=Find("Main property symbol");statValue=Find("Main property value");title=Find("Candidate name");
            if(OwnedRects.Any(rect=>!rect)||OwnedRects.Distinct().Count()!=4)throw new InvalidOperationException("Slot row requires its four original inner roles.");
            Arrange();SetDirty();
        }
        public override void CalculateLayoutInputHorizontal(){base.CalculateLayoutInputHorizontal();SetLayoutInputForAxis(0,0,0,0);}
        public override void CalculateLayoutInputVertical()=>SetLayoutInputForAxis(0,0,0,1);
        public override void SetLayoutHorizontal()=>Arrange();
        public override void SetLayoutVertical()=>Arrange();
        protected override void OnEnable(){base.OnEnable();Arrange();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Arrange();}
        public void Arrange()
        {
            if(applying||OwnedRects.Any(rect=>!rect)||rectTransform.rect.width<=0||rectTransform.rect.height<=0)return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            applying=true;try
            {
                m_Tracker.Clear();
                // Native VLayout and the existing LayoutElement own the150-high live
                // root. The inactive author template retains its different own height.
                Box(artwork,.011f,.04f,.28f,.92f);Box(statIcon,.304f,.13f,.065f,.24f);
                Box(statValue,.376f,.056f,.604f,.38f);Box(title,.304f,.35f,.669f,.34f);
            }
            finally{applying=false;}
        }
        void Box(RectTransform rect,float x,float top,float width,float height)
        {
            var size=rectTransform.rect.size;var min=new Vector2(x,1-top-height);var max=new Vector2(x+width,1-top);var reference=min+Vector2.Scale(max-min,rect.pivot);
            m_Tracker.Add(this,rect,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
            rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.anchoredPosition=Vector2.Scale(reference-Vector2.one*.5f,size);rect.sizeDelta=Vector2.Scale(max-min,size);
        }
    }
}
