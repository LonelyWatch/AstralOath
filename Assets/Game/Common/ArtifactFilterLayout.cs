using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class ArtifactFilterLayout:LayoutGroup
    {
        [SerializeField] RectTransform panel,rarityTitle,rarityRule,orderDivider;
        [SerializeField] RectTransform[] rarity=Array.Empty<RectTransform>(),rarityCaptions=Array.Empty<RectTransform>(),options=Array.Empty<RectTransform>(),optionCaptions=Array.Empty<RectTransform>(),boxes=Array.Empty<RectTransform>(),checks=Array.Empty<RectTransform>(),orders=Array.Empty<RectTransform>(),orderCaptions=Array.Empty<RectTransform>();
        bool applying;
        public IEnumerable<RectTransform> OwnedRects=>new[]{panel,rarityTitle,rarityRule,orderDivider}.Concat(rarity).Concat(rarityCaptions).Concat(options).Concat(optionCaptions).Concat(boxes).Concat(checks).Concat(orders).Concat(orderCaptions);
        public void Configure(RectTransform root)
        {
            if(root!=rectTransform)throw new InvalidOperationException("Artifact filter must retain its original full-screen layer.");
            RectTransform Find(string path)=>(RectTransform)root.Find(NodeLabel.Path("Artifact filter panel"+(path==""?"":"/"+path)));
            panel=Find("");rarityTitle=Find("Rarity");rarityRule=Find("Rule below rarity");orderDivider=Find("Order divider");
            rarity=Enumerable.Range(0,6).Select(i=>Find("rarity"+i)).ToArray();rarityCaptions=Enumerable.Range(0,6).Select(i=>Find("rarity"+i+"/Caption")).ToArray();
            options=Enumerable.Range(0,4).Select(i=>Find("option"+i)).ToArray();optionCaptions=Enumerable.Range(0,4).Select(i=>Find("option"+i+"/Caption")).ToArray();boxes=Enumerable.Range(0,4).Select(i=>Find("option"+i+"/Checkbox")).ToArray();checks=Enumerable.Range(0,4).Select(i=>Find("option"+i+"/Checked")).ToArray();
            orders=Enumerable.Range(0,5).Select(i=>Find("order"+i)).ToArray();orderCaptions=Enumerable.Range(0,5).Select(i=>Find("order"+i+"/Caption")).ToArray();
            if(OwnedRects.Count()!=42||OwnedRects.Any(rect=>!rect)||OwnedRects.Distinct().Count()!=42)throw new InvalidOperationException("Artifact filter requires its original42 semantic Rects.");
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
            if(applying||OwnedRects.Count()!=42||OwnedRects.Any(rect=>!rect)||rectTransform.rect.width<=0||rectTransform.rect.height<=0)return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            applying=true;
            try
            {
                m_Tracker.Clear();
                // The same native popup is opened by the bag and replacement picker.
                // Its two columns follow actual canvas width; text keeps its own size.
                Box(panel,.322f,.195f,.495f,.43f);Box(rarityTitle,.035f,.025f,.5f,.13f);Box(rarityRule,.033f,.354f,.56f,.003f);Box(orderDivider,.611f,.046f,.002f,.90f);
                for(int i=0;i<6;i++){Box(rarity[i],.033f+i*.092f,.16f,.087f,.15f);Fill(rarityCaptions[i],.03f,.04f,.94f,.92f);}
                for(int i=0;i<4;i++){Box(options[i],.035f,.38f+i*.146f,.56f,.125f);Fill(optionCaptions[i],.085f,0,.90f,1);Box(boxes[i],.003f,.18f,.062f,.64f);Box(checks[i],.003f,.18f,.062f,.64f);}
                for(int i=0;i<5;i++){Box(orders[i],.628f,.033f+i*.147f,.355f,.141f);Fill(orderCaptions[i],.03f,.04f,.94f,.92f);}
            }
            finally{applying=false;}
        }
        void Box(RectTransform rect,float x,float top,float width,float height)=>Bounds(rect,x,top,width,height,Vector2.one*.5f,Vector2.one*.5f);
        void Fill(RectTransform rect,float x,float top,float width,float height)=>Bounds(rect,x,top,width,height,Vector2.zero,Vector2.one);
        void Bounds(RectTransform rect,float x,float top,float width,float height,Vector2 min,Vector2 max)
        {
            var size=((RectTransform)rect.parent).rect.size;var lower=new Vector2(x,1-top-height);var upper=new Vector2(x+width,1-top);
            var reference=lower+Vector2.Scale(upper-lower,rect.pivot);var anchor=min+Vector2.Scale(max-min,rect.pivot);
            m_Tracker.Add(this,rect,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
            rect.anchorMin=min;rect.anchorMax=max;rect.anchoredPosition=Vector2.Scale(reference-anchor,size);rect.sizeDelta=Vector2.Scale(upper-lower-(max-min),size);
        }
    }
}
