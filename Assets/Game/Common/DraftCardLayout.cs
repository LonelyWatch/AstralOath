using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    // Grid/selected/recent/footer parents supply different actual cell sizes.
    // This controller owns card contents only, never the native root or text scale.
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class DraftCardLayout:UIBehaviour,ILayoutGroup,ILayoutElement
    {
        [SerializeField] bool preban;
        [SerializeField] RectTransform hero,frame,role,element,title,state,grade,guard,stamp,background,strike;
        [SerializeField] RectTransform[] stars=Array.Empty<RectTransform>();
        bool applying,gradeBound;int gradeCount;
        public IEnumerable<RectTransform> OwnedRects=>new[]{hero,frame,role,element,title,state,grade,guard,stamp}.Concat(preban?new[]{background,strike}.Concat(stars):Array.Empty<RectTransform>());
        public float minWidth=>0;public float preferredWidth=>0;public float flexibleWidth=>0;public float minHeight=>0;public float preferredHeight=>0;public float flexibleHeight=>0;public int layoutPriority=>0;
        public void Configure(BindingMap map,bool prebanCard)
        {
            preban=prebanCard;RectTransform Find(string name)=>(RectTransform)transform.Find(NodeLabel.Format(name));hero=map.Require<Image>("portrait").rectTransform;frame=Find("Gold face frame");role=map.Require<Image>("role").rectTransform;element=map.Require<Image>("element").rectTransform;title=map.Require<GameText>("name").rectTransform;state=map.Require<GameText>("state").rectTransform;grade=map.Require<GameText>("stars").rectTransform;guard=map.Require<Image>("guard").rectTransform;stamp=map.Require<Image>("mark").rectTransform;background=preban?Find("Card background"):null;strike=preban?map.Require<RawImage>("prebanEffect").rectTransform:null;stars=preban?Enumerable.Range(0,6).Select(i=>map.Require<Image>("star"+i).rectTransform).ToArray():Array.Empty<RectTransform>();int count=preban?17:9;if(OwnedRects.Count()!=count||OwnedRects.Any(rect=>!rect)||OwnedRects.Distinct().Count()!=count)throw new InvalidOperationException("Draft card semantic role closure changed.");Arrange();if(IsActive())LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);
        }
        public void ShowGrade(int count){gradeBound=true;gradeCount=Mathf.Clamp(count,1,6);Arrange();}
        public void CalculateLayoutInputHorizontal(){}
        public void CalculateLayoutInputVertical(){}
        public void SetLayoutHorizontal()=>Arrange();
        public void SetLayoutVertical()=>Arrange();
        protected override void OnEnable(){base.OnEnable();Arrange();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Arrange();}
        public void Arrange()
        {
            var root=(RectTransform)transform;int count=preban?17:9;if(applying||root.rect.width<=0||root.rect.height<=0||OwnedRects.Count()!=count||OwnedRects.Any(rect=>!rect))return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            applying=true;
            try
            {
                if(preban){Box(hero,.082f,.095f,.84f,.797f);Box(background,.082f,.095f,.84f,.797f);Box(stamp,-.032f,-.111f,1.064f,1.161f);Box(strike,-1f,-1.035f,3,3);const float width=.177f;float stride=width*20f/30f;float first=gradeBound?.5f-(width+stride*(gradeCount-1))/2f:0;for(int i=0;i<6;i++)Box(stars[i],gradeBound?first+i*stride:0,.796f,width,.164f);}
                else{Box(hero,.084f,.06f,.832f,.822f);Box(stamp,.32f,.025f,.66f,.94f);}
                Box(frame,.025f,.008f,.95f,.923f);Box(role,.035f,.052f,.24f,.28f);Box(element,.73f,.047f,.22f,.28f);Box(title,.06f,.337f,.88f,.33f);Box(state,.035f,.10f,.79f,.30f);Box(grade,.033f,.748f,.93f,.242f);Box(guard,.035f,.08f,.18f,.46f);
            }
            finally{applying=false;}
        }
        static void Box(RectTransform rect,float x,float y,float width,float height)
        {
            var size=((RectTransform)rect.parent).rect.size;rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=new Vector2(size.x*width,size.y*height);rect.anchoredPosition=new Vector2(size.x*(x+width*rect.pivot.x-.5f),size.y*(.5f-y-height*(1-rect.pivot.y)));
        }
    }
}
