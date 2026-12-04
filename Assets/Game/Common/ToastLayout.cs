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

        public void EnsureLayout()
        {
            if(applying||!content||!message||!background||!CanWrite)return;
            var root=content.parent as RectTransform;var notice=(RectTransform)transform;
            if(!root||root.rect.width<=0||root.rect.height<=0)return;
            if(initialized&&previousRoot.Equals(root.rect.size)&&previousNotice.Equals(notice.rect.size))return;
            applying=true;
            try
            {
                if(!initialized)basePosition=content.anchoredPosition;
                // This presenter animates only vertically. Keep the horizontal
                // centre exact instead of accumulating the old .02/.98 float asymmetry.
                Vector2 motion=Vector2.up*(content.anchoredPosition.y-basePosition.y);
                float left=.02f,right=left+.96f,top=599f/720f,height=140f/720f;
                float bottom=1-top-height,upper=1-top;var span=new Vector2(right-left,upper-bottom);
                var next=new Vector2(0,root.rect.height*(bottom+span.y*content.pivot.y));
                content.anchorMin=Vector2.zero;content.anchorMax=Vector2.right;
                content.sizeDelta=new Vector2(root.rect.width*(span.x-1),root.rect.height*span.y);
                content.anchoredPosition=next+motion;
                var size=notice.rect.size;
                if(size.x>0&&size.y>0)
                {
                    Point(message,size,.08f,62f/140f-.445f/2f,.84f,.445f);
                    // One source unit to the left, proportional to the fitter's current width.
                    float bgLeft=-1f/624f,bgRight=bgLeft+1;
                    background.anchorMin=Vector2.zero;background.anchorMax=Vector2.one;
                    background.sizeDelta=new Vector2(size.x*(bgRight-bgLeft-1),0);
                    background.anchoredPosition=new Vector2(size.x*(bgLeft+(bgRight-bgLeft)*background.pivot.x-.5f),0);
                }
                bool changed=!initialized||!basePosition.Equals(next);basePosition=next;initialized=true;
                previousRoot=root.rect.size;previousNotice=notice.rect.size;
                if(changed)BaseChanged?.Invoke(next);
            }
            finally{applying=false;}
        }
        private static void Point(RectTransform rect,Vector2 parent,float left,float top,float width,float height)
        {
            float right=left+width,bottom=1-top-height,upper=1-top;var span=new Vector2(right-left,upper-bottom);
            rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=Vector2.Scale(parent,span);
            rect.anchoredPosition=Vector2.Scale(parent,new Vector2(left,bottom)+Vector2.Scale(span,rect.pivot)-Vector2.one*.5f);
        }
    }
}
