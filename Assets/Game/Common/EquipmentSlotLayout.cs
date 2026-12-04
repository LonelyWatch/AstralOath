using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class EquipmentSlotLayout : UIBehaviour,ILayoutSelfController
    {
        public enum Profile { Default,HeroLeft,HeroRight,HeroArtifact,Manage,BagGear,BagArtifact,BagExclusive }
        [SerializeField] private RectTransform physicalItem,placeholder;
        [SerializeField] private Profile profile;
        [SerializeField] private int index;
        private bool applying;
        public void Configure(RectTransform physicalItem,RectTransform placeholder,Profile profile,int index=0)
        {this.physicalItem=physicalItem;this.placeholder=placeholder;this.profile=profile;this.index=index;EnsureLayout();}
        protected override void OnEnable(){base.OnEnable();if(!CanWrite)return;Canvas.willRenderCanvases+=EnsureLayout;EnsureLayout();}
        protected override void OnDisable(){Canvas.willRenderCanvases-=EnsureLayout;base.OnDisable();}
        protected override void OnDestroy(){Canvas.willRenderCanvases-=EnsureLayout;base.OnDestroy();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();EnsureLayout();}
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
        public void SetLayoutHorizontal()=>EnsureLayout();
        public void SetLayoutVertical()=>EnsureLayout();
        public void EnsureLayout()
        {
            if(applying||!physicalItem||!placeholder||!CanWrite)return;applying=true;
            try
            {
                var root=(RectTransform)transform;var parent=root.parent as RectTransform;
                if(parent&&parent.rect.width>0&&parent.rect.height>0)
                {
                    if(profile==Profile.HeroLeft)
                    {
                        float y=index==0?397:index==1?292:188;float x=index==0?449f:450f;root.anchorMin=root.anchorMax=Vector2.one*.5f;
                        root.anchoredPosition=new Vector2(parent.rect.width*(x/1280f-.5f),parent.rect.height*(y/720f-.5f));
                    }
                    else if(profile==Profile.BagGear)
                    {
                        float x=index==0?268:index==1?367:index==2?466:index==3?715:index==4?814:913;
                        Region(root,(x-45f)/1120f,12.95f/145f,90f/1120f,116.1f/145f);
                    }
                    else if(profile==Profile.BagArtifact)NativeRegion(root,533.65f/1120f,10.35f/145f,110.7f/1120f,123.3f/145f);
                    else if(profile==Profile.BagExclusive)Region(root,984.4f/1120f,12.58f/145f,101.2f/1120f,116.84f/145f);
                }
                if(root.rect.width<=0||root.rect.height<=0)return;
                // This is the dormant original Image, never a rebound BindingMap.item card icon.
                bool artifactBag=profile==Profile.BagArtifact;Region(physicalItem,.04f,artifactBag?.04f:.05f,.92f,artifactBag?.92f:.90f);
                switch(profile)
                {
                    case Profile.HeroLeft:Symbol(98,99,23,28,33);break;
                    case Profile.HeroRight:Symbol(98,99,71,28,33);break;
                    case Profile.HeroArtifact:Symbol(123,137,61,32,33);break;
                    case Profile.Manage:Region(placeholder,.12f,.53f,.36f,.36f);break;
                    case Profile.BagGear:
                        float x=index==0||index==2?73:index==1?71:index==3?72:70;
                        Region(placeholder,(x-16.5f)/100f,4.5f/129f,.33f,33f/129f);break;
                    case Profile.BagArtifact:Region(placeholder,69.5f/123f,23.5f/137f,33f/123f,33f/137f);break;
                    case Profile.BagExclusive:Region(placeholder,36f/110f,13f/127f,34f/110f,34f/127f);break;
                }
            }
            finally{applying=false;}
        }
        private void Symbol(float width,float height,float x,float y,float size)=>Region(placeholder,(x-size*.5f)/width,1-(y+size*.5f)/height,size/width,size/height);
        private static void NativeRegion(RectTransform r,float left,float top,float width,float height)
        {
            // The bag artifact's native45-height badge depends on the original local-edge
            // subtraction. Multiplying the span first changes its scale by one float bit.
            var bounds=((RectTransform)r.parent).rect;var lower=new Vector2(left,1-top-height);var upper=new Vector2(left+width,1-top);
            var lowerEdge=bounds.min+Vector2.Scale(bounds.size,lower);var upperEdge=bounds.min+Vector2.Scale(bounds.size,upper);var size=upperEdge-lowerEdge;
            r.anchorMin=r.anchorMax=Vector2.one*.5f;r.sizeDelta=size;r.anchoredPosition=lowerEdge+Vector2.Scale(size,r.pivot)-bounds.center;
        }
        private static void Region(RectTransform r,float left,float top,float width,float height)
        {
            var size=((RectTransform)r.parent).rect.size;float right=left+width,bottom=1-top-height,upper=1-top;var span=new Vector2(right-left,upper-bottom);
            r.anchorMin=r.anchorMax=Vector2.one*.5f;r.sizeDelta=Vector2.Scale(size,span);r.anchoredPosition=Vector2.Scale(size,new Vector2(left,bottom)+Vector2.Scale(span,r.pivot)-Vector2.one*.5f);
        }
    }
}
