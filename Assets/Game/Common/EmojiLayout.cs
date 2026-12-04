using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class EmojiLayout:UIBehaviour,ILayoutController
    {
        public enum Section{Frame,Grid}
        [SerializeField] private BindingMap bindings;
        [SerializeField] private Section section;
        private bool applying;
        public Section Part=>section;
        public void Configure(BindingMap map,Section part)
        {
            if(!map||(part==Section.Frame?map.transform!=transform:map.Require<ScrollRect>("choices").content!=transform))throw new InvalidOperationException("Emoji layout requires its actual existing surface map.");
            bindings=map;section=part;OwnedRects();Apply();
        }
        public RectTransform[] OwnedRects()=>Layout(false);
        protected override void OnEnable(){base.OnEnable();Apply();if(bindings&&DirectoryLayout.CanWrite(this))LayoutRebuilder.MarkLayoutForRebuild(bindings.Require<ScrollRect>("choices").content);}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();public void SetLayoutVertical()=>Apply();
        private void Apply()
        {
            if(applying||!bindings||!DirectoryLayout.CanWrite(this)||((RectTransform)transform).rect.width<=0)return;
            applying=true;try{Layout(true);}finally{applying=false;}
        }
        private RectTransform[] Layout(bool write)
        {
            var result=new List<RectTransform>();void Add(RectTransform r){if(!r||result.Contains(r))throw new InvalidOperationException("Original Emoji role is missing or duplicated.");result.Add(r);}
            void Box(RectTransform r,RectTransform p,float x,float y,float w,float h,bool sx=false,bool sy=false,float ax=.5f){Add(r);if(write)DirectoryLayout.Place(r,p,x,y,w,h,sx,sy,ax);}
            var scroll=bindings.Require<ScrollRect>("choices");
            switch(section)
            {
                case Section.Frame:
                {
                    var root=(RectTransform)transform;var panel=DirectoryLayout.Role(root,"Panel");Box(panel,root,.338f,.469f,.258f,.513f);
                    Box((RectTransform)scroll.transform,panel,.025f,.037f,.919f,.951f,true,true);var bar=scroll.verticalScrollbar;
                    if(!bar||bar.direction!=Scrollbar.Direction.BottomToTop||!bar.handleRect)throw new InvalidOperationException("Original Emoji scrollbar ownership changed.");
                    Box((RectTransform)bar.transform,panel,.936f,.035f,.012f,.914f,false,true,1);var slide=DirectoryLayout.Role(bar.transform,"Sliding area");Box(slide,(RectTransform)bar.transform,0,.015f,1,.97f,true,true);
                    if(bar.handleRect.parent!=slide)throw new InvalidOperationException("Original Emoji thumb parent changed.");
                    // The native Scrollbar resets both anchor vectors; it owns the entire live thumb.
                    // Its saved declaration is normalized by the author, never rewritten here.
                    Add(bar.handleRect);break;
                }
                case Section.Grid:
                {
                    if(scroll.content!=transform||transform.childCount!=23)throw new InvalidOperationException("Original Emoji native23 rows changed.");
                    int index=0;foreach(RectTransform row in transform)
                    {
                        int columns=index==22?1:3;var element=row.GetComponent<LayoutElement>();if(!element||element.preferredHeight!=146||row.childCount!=columns)throw new InvalidOperationException("Original Emoji146 native row/3-column roles changed.");
                        for(int column=0;column<columns;column++)
                        {
                            var tile=(RectTransform)row.GetChild(column);var map=tile.GetComponent<BindingMap>();if(!map||!tile.GetComponent<GameButton>())throw new InvalidOperationException("Original Emoji choice identity changed.");
                            var art=map.Require<Image>("art").rectTransform;if(art.parent!=tile)throw new InvalidOperationException("Original Emoji art parent changed.");Add(tile);Add(art);
                            if(write&&row.rect.width>0&&row.rect.height>0){DirectoryLayout.Place(tile,row,column/3f,0,1f/3f,1);DirectoryLayout.Place(art,tile,.060f,.030f,.88f,.93f);}
                        }
                        index++;
                    }
                    break;
                }
                default:throw new InvalidOperationException("Unknown Emoji layout section.");
            }
            if(result.Count!=(section==Section.Frame?5:134))throw new InvalidOperationException("Original Emoji139 role count changed.");return result.ToArray();
        }
    }
}
