using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class BannerTextLayout:UIBehaviour,ILayoutController
    {
        public enum Section { Notice,Confirmation,Rewards }
        [SerializeField] private BindingMap bindings;
        [SerializeField] private Section section;
        private bool applying;
        public void Configure(BindingMap map,Section value)
        {
            if(!map)throw new ArgumentNullException(nameof(map));
            var owner=value==Section.Notice?map.Require<GameText>("title").transform.parent:map.transform;
            if(owner!=transform)throw new InvalidOperationException("Banner text layout must own the original text column.");
            bindings=map;section=value;Apply();
        }
        public RectTransform[] OwnedRects()=>section==Section.Notice?
            new[]{bindings.Require<GameText>("title").rectTransform,bindings.Require<GameText>("message").rectTransform,bindings.Require<GameText>("closeLabel").rectTransform}:
            new[]{bindings.Require<GameText>("title").rectTransform,bindings.Require<GameText>("body").rectTransform};
        protected override void OnEnable(){base.OnEnable();Apply();if(bindings&&DirectoryLayout.CanWrite(this)&&IsActive())LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();
        public void SetLayoutVertical()=>Apply();
        private void Apply()
        {
            if(applying||!bindings||!DirectoryLayout.CanWrite(this))return;
            var size=((RectTransform)transform).rect.size;if(size.x<=0||size.y<=0)return;
            applying=true;
            try
            {
                var texts=OwnedRects();
                if(section==Section.Notice)
                {
                    Place(texts[0],size.x*.24f,76,214.2f);
                    Place(texts[1],size.x*.24f,136,0);
                    Place(texts[2],size.x*.24f,54,-178.5f);
                }
                else if(section==Section.Rewards)
                {
                    // Leave the middle of the surface free for the item row below the question.
                    Place(texts[0],size.x*.30f,size.y*.14f,size.y*.377f);
                    Place(texts[1],size.x*.20f,size.y*.20f,size.y*.151f);
                }
                else
                {
                    Place(texts[0],size.x*.30f,size.y*.14f,size.y*.25f);
                    Place(texts[1],size.x*.30f,size.y*.29f,size.y*.005f);
                }
            }
            finally{applying=false;}
        }
        private void Place(RectTransform rect,float horizontalMargins,float height,float y)
        {
            if(rect.parent!=transform)throw new InvalidOperationException("Banner text has left its original surface.");
            rect.anchorMin=new Vector2(0,.5f);rect.anchorMax=new Vector2(1,.5f);
            rect.anchoredPosition=new Vector2(0,y);rect.sizeDelta=new Vector2(-horizontalMargins,height);
        }
    }
}
