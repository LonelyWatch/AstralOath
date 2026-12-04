using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class GmRowLayout:UIBehaviour,ILayoutController
    {
        [SerializeField] private RectTransform caption;
        public void Configure(RectTransform value)
        {
            if(!value||value.parent!=transform)throw new InvalidOperationException("GM row caption must belong to its actual template.");
            caption=value;Apply();
        }
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();
        public void SetLayoutVertical()=>Apply();
        private void Apply()
        {
            if(!caption||!gameObject.scene.IsValid())return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this)||UnityEditor.EditorUtility.IsPersistent(caption))return;
#endif
            var size=((RectTransform)transform).rect.size;if(size.x<=0||size.y<=0)return;
            // The existing list groups own row width/height; its caption follows their final result.
            var margins=Vector2.Scale(size,new Vector2(.06f,.08f));
            caption.anchorMin=Vector2.zero;caption.anchorMax=Vector2.one;
            caption.sizeDelta=margins*-1;caption.anchoredPosition=Vector2.Scale(Vector2.one*.5f-caption.pivot,margins);
        }
    }
}
