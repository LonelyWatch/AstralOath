using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class ShopLayout:UIBehaviour,ILayoutController
    {
        [SerializeField] private BindingMap bindings;
        [SerializeField] private RectTransform commerceCurrencies;
        [SerializeField] private GameObject normalCatalog;
        private bool applying;
        private RectTransform listAdornment;
        private GridLayoutGroup listGrid;
        private int authoredPaddingTop, authoredPaddingLeft;
        private Vector2 authoredCellSize, authoredSpacing, designCellSize, designPitch;
        private float designReferenceHeight, designViewportHeight;
        public Vector2 AuthoredCellSize { get { CacheGrid(bindings.Require<ScrollRect>("list").content.GetComponent<GridLayoutGroup>()); return authoredCellSize; } }
        public void SetListDesign(Vector2 cellSize,Vector2 pitch,float viewportHeight=0)
        {
            if(cellSize!=Vector2.zero&&(cellSize.x<=0||cellSize.y<=0||pitch.x<cellSize.x||pitch.y<cellSize.y))
                throw new ArgumentOutOfRangeException(nameof(cellSize));
            designCellSize=cellSize;designPitch=pitch;designViewportHeight=viewportHeight;
            designReferenceHeight=((RectTransform)transform).rect.height;Apply();
        }
        private void CacheGrid(GridLayoutGroup grid)
        {
            if(!grid)throw new InvalidOperationException("Shop list requires its original native grid.");
            if(grid==listGrid)return;
            listGrid=grid;authoredPaddingTop=grid.padding.top;authoredPaddingLeft=grid.padding.left;authoredCellSize=grid.cellSize;authoredSpacing=grid.spacing;
        }
        public void SetListAdornment(RectTransform adornment)
        {
            var scroll = bindings.Require<ScrollRect>("list");
            if (adornment && !adornment.IsChildOf(scroll.content)) throw new InvalidOperationException("List adornment must belong to the actual native grid.");
            listAdornment = adornment;
            Apply();
        }
        public void Configure(BindingMap map){if(!map||map.transform!=transform)throw new InvalidOperationException("Shop layout requires its actual window map.");bindings=map;OwnedRects();Apply();}
        public void ConfigureCommerce(RectTransform currencies){commerceCurrencies=currencies;Apply();}
        public void ConfigureNormalCatalog(GameObject catalog){normalCatalog=catalog;Apply();}
        public RectTransform[] OwnedRects()=>Layout(false);
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();public void SetLayoutVertical()=>Apply();
        private void Apply()
        {
            if(applying||!bindings||!DirectoryLayout.CanWrite(this)||((RectTransform)transform).rect.width<=0||((RectTransform)transform).rect.height<=0)return;
            applying=true;try{Layout(true);}finally{applying=false;}
        }
        private RectTransform[] Layout(bool write)
        {
            if(write)
            {
                var confirmation=(RectTransform)bindings.Require<BindingMap>("confirmation").transform;
                DirectoryLayout.Place(confirmation,(RectTransform)confirmation.parent,0,.24f,1,.52f,true);
                if(commerceCurrencies && commerceCurrencies.gameObject.activeSelf)
                {
                    var parent=(RectTransform)commerceCurrencies.parent;
                    var occupied=RectTransformUtility.CalculateRelativeRectTransformBounds(parent,bindings.Require<GameButton>("refresh").transform);
                    float right=parent.rect.xMax+commerceCurrencies.anchoredPosition.x;
                    float available=Mathf.Max(0,right-occupied.max.x-20);
                    float width=LayoutUtility.GetPreferredWidth(commerceCurrencies);
                    float scale=width>0?Mathf.Min(1,available/width):1;
                    commerceCurrencies.localScale=new Vector3(scale,scale,1);
                }
            }
            var owned=new List<RectTransform>();void Box(RectTransform r,RectTransform p,float x,float y,float w,float h,bool sx=false,float ay=.5f){if(!r||owned.Contains(r))throw new InvalidOperationException("Original Shop role is missing or duplicated.");owned.Add(r);if(write)DirectoryLayout.Place(r,p,x,y,w,h,sx,false,.5f,ay);}
            var root=(RectTransform)transform;var header=DirectoryLayout.Role(root,"Header");Box(header,root,0,0,1,55f/600,true,1);Box(DirectoryLayout.Role(header,"Bottom rule"),header,0,.984f,1,.016f,true);
            // ExchangeContent keeps its existing457.2 left inset; native2-row Grid owns cell sizes,
            // content extent and item positions. Only its responsive viewport and rules are ours.
            var content=DirectoryLayout.Role(root,"Exchange content");var divider=DirectoryLayout.Role(content,"Tab divider");Box(divider,content,0,115f/600,1,1f/600,true);
            Box((RectTransform)bindings.Require<ScrollRect>("list").transform,content,0,128f/600,1,399f/600,true);var footer=DirectoryLayout.Role(content,"Footer rule");Box(footer,content,0,538f/600,1,1f/600,true);
            Box(bindings.Require<GameText>("status").rectTransform,content,.29f,.912f,.40f,.068f);
            if(write)
            {
                var scroll=bindings.Require<ScrollRect>("list");
                var grid=scroll.content.GetComponent<GridLayoutGroup>();
                CacheGrid(grid);
                // The 16:9 recording starts both grids on the same edge. The
                // wider 2464x1200 reference adds 52 pixels to the normal list.
                bool normal=normalCatalog&&normalCatalog.activeSelf&&designViewportHeight<=0;
                bool packs=grid.constraintCount==1;
                float wide=Mathf.InverseLerp(16f/9f,2464f/1200f,root.rect.width/root.rect.height);
                int left=authoredPaddingLeft+(packs?Mathf.RoundToInt(root.rect.height*6/1080):normal?Mathf.RoundToInt(root.rect.height*52f/1200f*wide):0);
                if(grid.padding.left!=left)
                {
                    var padding=grid.padding;padding.left=left;grid.padding=padding;
                }
                float scale=designReferenceHeight>0?root.rect.height/designReferenceHeight:1;
                grid.cellSize=designCellSize==Vector2.zero?authoredCellSize:designCellSize*scale;
                grid.spacing=designCellSize==Vector2.zero?authoredSpacing:(designPitch-designCellSize)*scale;
                divider.gameObject.SetActive(designViewportHeight<=0);footer.gameObject.SetActive(designViewportHeight<=0);
                var viewport=(RectTransform)scroll.transform;
                if(designViewportHeight>0)
                {
                    float height=designViewportHeight*scale;
                    viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
                    var position=viewport.localPosition;
                    position.y=((RectTransform)viewport.parent).rect.yMin+height*viewport.pivot.y;
                    viewport.localPosition=position;
                }
                // The tall rank card's feather extends above its grid cell.
                int headroom=packs?Mathf.CeilToInt(grid.cellSize.y*.028f):0;
                if(listAdornment&&listAdornment.gameObject.activeInHierarchy)
                {
                    var cell=listAdornment;
                    while(cell.parent&&cell.parent!=scroll.content)cell=(RectTransform)cell.parent;
                    if(cell.parent!=scroll.content)throw new InvalidOperationException("List adornment lost its actual grid cell.");
                    if(cell.rect.height>0)
                    {
                        var bounds=RectTransformUtility.CalculateRelativeRectTransformBounds(cell,listAdornment);
                        headroom=Mathf.CeilToInt(Mathf.Max(0,bounds.max.y-cell.rect.yMax));
                    }
                }
                if(grid.padding.top!=authoredPaddingTop+headroom)
                {
                    var padding=grid.padding;padding.top=authoredPaddingTop+headroom;grid.padding=padding;
                }
                // Expose the native row's overflow without moving the cards: the viewport
                // grows upward by the same amount that the native grid reserves at its top.
                if(headroom>0)
                {
                    viewport.sizeDelta+=new Vector2(0,headroom);
                    viewport.anchoredPosition+=new Vector2(0,headroom*.5f);
                }
            }
            if(owned.Count!=6)throw new InvalidOperationException("Original Shop responsive6 role count changed.");return owned.ToArray();
        }
    }
}
