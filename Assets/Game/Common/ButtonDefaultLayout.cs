using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class ButtonDefaultLayout:UIBehaviour,ILayoutController
    {
        public enum Style{Gold,RoundedGold,GreenCost,Check}
        [SerializeField] private Style style;
        // False until explicitly authored. Local caption/price owners serialize false
        // before activation; ownership never depends on current anchors or call order.
        [SerializeField] private bool ownsDefault;
        private bool applying;
        public bool OwnsDefault=>ownsDefault;
        public void Configure(Style value){style=value;ownsDefault=true;Apply();}
        public void ReleaseDefault(){ownsDefault=false;}
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();
        public void SetLayoutVertical()=>Apply();
        // 将价格限制在单行数字区。amount（GameText）是金额文本，maxSize（float）为设计字号上限，返回 void。
        public static void FitAmount(GameText amount, float maxSize)
        {
            amount.enableWordWrapping=false;
            amount.enableAutoSizing=true;
            amount.fontSizeMin=Mathf.Min(6f,maxSize);
            amount.fontSizeMax=maxSize;
            amount.overflowMode=TMPro.TextOverflowModes.Masking;
        }

        // 按预制体所属样式排布标题和费用区。无参数，返回 void，已接管布局的业务按钮保持原位。
        private void Apply()
        {
            if(applying||!ownsDefault||!DirectoryLayout.CanWrite(this))return;
            var root=(RectTransform)transform;var size=root.rect.size;if(size.x<0||size.y<0)return;
            var map=GetComponent<BindingMap>();if(!map)return;
            applying=true;
            try
            {
                switch(style)
                {
                    case Style.Gold:case Style.RoundedGold:
                    {
                        var label=map.Require<GameText>("label").rectTransform;
                        if(label.parent!=root)throw new InvalidOperationException("Default gold caption requires its original direct parent.");
                        // A centered caption with symmetric responsive side gutters.
                        float inset=style==Style.Gold?.03f:.04f;
                        label.anchorMin=Vector2.zero;label.anchorMax=Vector2.one;
                        label.sizeDelta=new Vector2(-size.x*(inset*2),0);
                        label.anchoredPosition=Vector2.Scale(label.pivot-Vector2.one*.5f,label.sizeDelta);
                        break;
                    }
                    case Style.GreenCost:
                        // Price and default caption occupy separate responsive columns.
                        Price(map.Require<Image>("costPlate").rectTransform,.05f,.18f,.47f,.64f);
                        Price(map.Require<Image>("costIcon").rectTransform,.055f,.15f,.135f,.7f);
                        var amount=map.Require<GameText>("cost");
                        Price(amount.rectTransform,.195f,.215f,.30f,.57f);
                        FitAmount(amount,amount.enableAutoSizing?amount.fontSizeMax:amount.fontSize);
                        Caption(.64f,.02f);
                        break;
                    case Style.Check:
                    {
                        var frame=map.Require<Image>("checkFrame").rectTransform;
                        if(frame.parent!=root)throw new InvalidOperationException("Default checkbox requires its original direct parent.");
                        frame.anchorMin=frame.anchorMax=new Vector2(0,.5f);
                        frame.anchoredPosition=new Vector2(size.x*(30f/243f),0);
                        Caption(54f/243f,0);
                        break;
                    }
                    default:throw new InvalidOperationException("Unknown default button style.");
                }
                void Price(RectTransform rect,float x,float y,float w,float h)
                {if(rect.parent!=root)throw new InvalidOperationException("Default price column escaped its button.");DirectoryLayout.Place(rect,root,x,y,w,h);}
                void Caption(float left,float right)
                {
                    var label=map.Require<GameText>("label").rectTransform;var parent=label.parent as RectTransform;
                    if(!parent||parent.parent!=root)throw new InvalidOperationException("Default caption requires its original layout surface.");
                    var native=parent.GetComponent<HorizontalLayoutGroup>();if(!native)throw new InvalidOperationException("Default caption native layout is missing.");
                    if(native.enabled)return;
                    float width=parent.rect.width;label.anchorMin=Vector2.zero;label.anchorMax=Vector2.one;
                    label.sizeDelta=new Vector2(-width*(left+right),0);
                    label.anchoredPosition=new Vector2(width*(left*(1-label.pivot.x)-right*label.pivot.x),0);
                }
            }
            finally{applying=false;}
        }
    }
}
