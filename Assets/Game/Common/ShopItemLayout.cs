using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class ShopItemLayout:UIBehaviour,ILayoutController
    {
        public enum Section{Item}
        [SerializeField] private BindingMap bindings;
        [SerializeField] private Section section;
        private bool applying;
        private float contentReferenceHeight;
        private bool levelPack,free,store;
        private float priceWidth;
        public void SetProductStyle(bool pack,bool freePurchase,bool storeCard=false)
        {
            levelPack=pack;free=freePurchase;store=storeCard;
            priceWidth=store&&!free&&!levelPack?bindings.Require<GameText>("price").preferredWidth:0;
            Apply();
        }
        public static Vector2 CellForFrame(Vector2 frameSize)=>new Vector2(frameSize.x/1.058f,frameSize.y/1.056f);
        public void SetContentReference(float height)
        {
            if(height<0||float.IsNaN(height)||float.IsInfinity(height))throw new ArgumentOutOfRangeException(nameof(height));
            contentReferenceHeight=height;Apply();
        }
        public void Configure(BindingMap map,Section part){if(!map||map.transform!=transform||part!=Section.Item)throw new InvalidOperationException("Shop item requires its existing item map.");bindings=map;section=part;OwnedRects();Apply();}
        public RectTransform[] OwnedRects()=>Layout(false);
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();public void SetLayoutVertical()=>Apply();
        private void Apply(){if(applying||!bindings||!DirectoryLayout.CanWrite(this)||((RectTransform)transform).rect.width<=0||((RectTransform)transform).rect.height<=0)return;applying=true;try{Layout(true);}finally{applying=false;}}
        private RectTransform[] Layout(bool write)
        {
            if(section!=Section.Item)throw new InvalidOperationException("Unknown shop item section.");var owned=new List<RectTransform>();void Box(RectTransform r,RectTransform p,float x,float y,float w,float h,bool sx=false,bool sy=false){if(!r||owned.Contains(r))throw new InvalidOperationException("Original shop item role missing or duplicated.");owned.Add(r);if(write)DirectoryLayout.Place(r,p,x,y,w,h,sx,sy);}
            var root=(RectTransform)transform;var face=DirectoryLayout.Role(root,"Card artwork");
            if(levelPack)
            {
                // The level pack uses a 295 x 535 plate including source feather.
                Box(face,root,-.029f,-.028f,1.058f,1.056f,true,true);
                Box(bindings.Require<GameText>("name").rectTransform,face,.045f,.045f,.91f,.078f);
                Box(bindings.Require<Image>("icon").rectTransform,face,.215f,.181f,.57f,.299f);
                Box(bindings.Require<Image>("sale").rectTransform,face,.065f,.15f,.175f,.096f);
                Box((RectTransform)bindings.Require<GameText>("quota").transform.parent,face,.725f,.157f,.208f,.059f);
                Box(bindings.Require<GameText>("period").rectTransform,face,.11f,.499f,.84f,.05f,true);
                var button=(RectTransform)bindings.Require<GameButton>("action").transform;
                Box(button,face,.089f,.864f,.826f,.099f);
                Box(bindings.Require<GameText>("price").rectTransform,(RectTransform)bindings.Require<GameText>("price").transform.parent,0,0,1,1,true,true);
                return owned.ToArray();
            }
            // Preserve the original feather outside each actual root. The inactive
            // prototype spans the window; native Grid instances have their own cell.
            Box(face,root,-.029f,-.028f,1.058f,store&&contentReferenceHeight==0?1.052f:1.056f,true,true);
            if(write)
            {
                float contentScale=contentReferenceHeight>0?root.rect.height/contentReferenceHeight:1;
                // Reuse the existing authored face as design content. No wrapper or
                // per-label sizing: its glyphs scale with this one instance profile.
                face.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,face.rect.width/contentScale);
                face.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,face.rect.height/contentScale);
                face.localScale=Vector3.one*contentScale;
            }
            Box(bindings.Require<GameText>("name").rectTransform,face,14f/232,(store&&contentReferenceHeight>0?12:14)/282f,204f/232,30f/282);
            Box(bindings.Require<Image>("icon").rectTransform,face,47.4f/232,68f/282,135.3f/232,128f/282);
            Box(bindings.Require<Image>("sale").rectTransform,face,17f/232,47f/282,48f/232,48f/282);
            Box((RectTransform)bindings.Require<GameText>("quota").transform.parent,face,151.5f/232,49f/282,65f/232,34f/282);
            Box(bindings.Require<GameText>("period").rectTransform,face,.04f,195f/282,.92f,26f/282,true);
            var buy=(RectTransform)bindings.Require<GameButton>("action").transform;
            if(store&&contentReferenceHeight>0)Box(buy,face,22f/232,218f/282,192f/232,48f/282);
            else if(store)Box(buy,face,21f/232,220f/282,192f/232,48f/282);
            else Box(buy,face,20.2f/232,219.2f/282,193.6f/232,49.6f/282);
            float iconLeft=store&&!free&&buy.rect.width>0?Mathf.Clamp(.343f-.5f*priceWidth/buy.rect.width,.025f,.33f):.237f;
            Box(DirectoryLayout.Role(buy,"Conquest points"),buy,iconLeft,.025f,.205f,.95f);
            Box((RectTransform)bindings.Require<GameButton>("directory").transform,face,20.462f/232,219.4f/282,193.6f/232,49.6f/282);
            var price=bindings.Require<GameText>("price").rectTransform;
            var caption=price.parent as RectTransform;
            var native=caption?caption.GetComponent<HorizontalLayoutGroup>():null;
            if(!caption||caption.parent!=buy||!native||native.enabled)throw new InvalidOperationException("Shop price requires its original explicit caption geometry with native HLG disabled.");
            Box(price,caption,free?0:store?.31f:.47f,0,free?1:.48f,1,true,true);
            if(owned.Count!=10)throw new InvalidOperationException("Original shop item10 count changed.");return owned.ToArray();
        }
    }
}
