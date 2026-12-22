using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class RewardNotice : UIPanelBase
    {
        public const string Address = "common/reward-notice";
        public override string PrefabPath => Address;
        internal BindingMap Map => Bindings;

        // ItemSlot and ItembgStuff include six shadow texels per edge. Give
        // those texels room outside the face while keeping the icon unchanged.
        internal static void FitMaterialFrame(RectTransform frame,RectTransform icon,BindingScope reuse)
        {
            var oldFrame=frame.sizeDelta;
            var oldIcon=icon.sizeDelta;
            var padding=oldFrame*(12f/84f);
            frame.sizeDelta=oldFrame+padding;
            icon.sizeDelta=oldIcon-padding;
            // Grid rows are discarded. The single-item panel is reused.
            reuse?.Add(()=>{if(frame)frame.sizeDelta=oldFrame;if(icon)icon.sizeDelta=oldIcon;});
        }

        // A compact slot has a 126-unit visible face. Keep grouping separators
        // inside it even when the server grants a larger amount.
        internal static void FitAmount(GameText quantity)
        {
            if(string.IsNullOrEmpty(quantity.text))return;
            quantity.enableWordWrapping=false;
            quantity.fontSize=33.5f;
            float width=quantity.preferredWidth;
            if(width>128)quantity.fontSize*=128/width;
        }

        // The short receipt uses the same plate and icons, with its own margins.
        // Restore authored geometry before reusing this window for a full receipt.
        internal void CompactItems(BindingScope owner,bool mailed,bool multiRow)
        {
            var shade=Bindings.Require<GameButton>("dismiss").targetGraphic;
            var original=shade.color;
            shade.color=new Color32(0,0,0,226);
            owner.Add(()=>{if(shade)shade.color=original;});
            var banner=Bindings.Require<Image>("banner").rectTransform;
            void Place(RectTransform rect,float y,float? height=null)
            {
                var position=rect.anchoredPosition;
                var size=rect.sizeDelta;
                rect.anchoredPosition=new Vector2(position.x,y);
                if(height.HasValue)rect.sizeDelta=new Vector2(size.x,height.Value);
                owner.Add(()=>{if(rect){rect.anchoredPosition=position;rect.sizeDelta=size;}});
            }
            void Ink(string key,float size,Color32 color,float leading=0)
            {
                var label=Bindings.Require<GameText>(key);
                var oldSize=label.fontSize;
                var oldMaterial=label.fontSharedMaterial;
                var oldColor=label.color;
                var oldSpacing=label.lineSpacing;
                var oldStyle=label.fontStyle;
                var oldPosition=label.rectTransform.anchoredPosition;
                if(key=="title")label.fontStyle|=TMPro.FontStyles.Bold;
                if(key=="message")label.rectTransform.anchoredPosition=new Vector2(7,0);
                label.fontSharedMaterial=label.font.material;
                label.fontSize=size;
                label.color=color;
                label.lineSpacing=leading;
                owner.Add(()=>
                {
                    if(!label)return;
                    label.fontSharedMaterial=oldMaterial;
                    label.fontSize=oldSize;
                    label.color=oldColor;
                    label.lineSpacing=oldSpacing;
                    label.fontStyle=oldStyle;
                    label.rectTransform.anchoredPosition=oldPosition;
                });
            }
            void Contrast(string child,byte alpha)
            {
                var image=banner.Find(child).GetComponent<Image>();
                var oldColor=image.color;
                var oldMaterial=image.material;
                image.material=null;
                image.color=new Color32(255,255,255,alpha);
                owner.Add(()=>{if(image){image.material=oldMaterial;image.color=oldColor;}});
            }
            // These fine rules already carry low coverage in the texture alpha.
            // The backdrop's gamma blend would attenuate them a second time.
            Contrast("UpperRule",243);
            Contrast("LowerRule",255);
            Contrast("CloseArrow",198);
            Ink("title",47.1f,Color.white);
            Ink("message",mailed?26.35f:27.3f,new Color32(183,183,183,255),5);
            Ink("closeLabel",30,new Color32(255,255,255,62));
            var background=banner.GetComponent<Image>();
            var tint=background.color;
            background.color=new Color32(231,239,244,255);
            owner.Add(()=>{if(background)background.color=tint;});
            // Ordinary receipts span y=119..593 on the 720-high reference, for
            // both one and two rows. A mailed package reserves a second message line.
            Place(banner,mailed?10.5f:6,mailed?720:711);
            Place((RectTransform)Bindings.Require<GameText>("title").transform.parent,mailed?295.5f:284);
            Place((RectTransform)Bindings.Require<GameText>("message").transform.parent,mailed?122:170.5f);
            Place((RectTransform)Bindings.Require<GameText>("closeLabel").transform.parent,mailed?-270:-257.5f);
            Place((RectTransform)banner.Find("UpperRule"),mailed?241.6f:230.1f);
            Place((RectTransform)banner.Find("LowerRule"),mailed?-223.5f:-210);
            Place((RectTransform)banner.Find("CloseArrow"),mailed?-315.5f:-303);
            var gridRoot=(RectTransform)Bindings.Require<GameObject>("gridRoot").transform;
            var content=Bindings.Require<RectTransform>("grid");
            var grid=content.GetComponent<GridLayoutGroup>();
            var gap=grid.spacing;
            var cell=grid.cellSize;
            const float singleHeight=180;
            grid.cellSize=new Vector2(157.5f,multiRow?150:singleHeight);
            grid.spacing=Vector2.zero;
            owner.Add(()=>{if(grid){grid.spacing=gap;grid.cellSize=cell;}});

            float height=2*grid.cellSize.y;
            Place(gridRoot,mailed?-88:-34.5f,multiRow?height:(float?)null);
            gridRoot.anchoredPosition+=Vector2.left*1.7f;
            if(multiRow)
            {
                // Keep each face and count inside its 150-unit cell, so clipping
                // exactly two rows never exposes the next icon at rest.
                var template=Bindings.Require<BindingMap>("itemTemplate");
                var frame=template.Require<Image>("frame").rectTransform;
                var amount=template.Require<GameText>("quantity").rectTransform;
                float shift=(singleHeight-grid.cellSize.y)*.5f;
                Place(frame,frame.anchoredPosition.y-shift);
                Place(amount,amount.anchoredPosition.y-shift);
                var layout=content.GetComponent<LayoutElement>();
                var minHeight=layout.minHeight;
                layout.minHeight=height;
                var scroll=gridRoot.GetComponent<ScrollRect>();
                scroll.StopMovement();
                content.anchoredPosition=Vector2.zero;
                owner.Add(()=>
                {
                    if(layout)layout.minHeight=minHeight;
                    if(scroll)scroll.StopMovement();
                    if(content)content.anchoredPosition=Vector2.zero;
                });
            }
        }

        public override void Validate()
        {
            Bindings.Require<GameButton>("dismiss").KeepBrightnessOnPress = true;
            Bindings.Require<Image>("banner");
            Bindings.Require<BindingMap>("avatar");
            Bindings.Require<BindingMap>("itemTemplate");
            Bindings.Require<AudioSource>("audio");
            foreach(string key in new[]{"title","message","quantity","progress","progressCaption","closeLabel"})
                Bindings.Require<GameText>(key);
        }
    }
}
