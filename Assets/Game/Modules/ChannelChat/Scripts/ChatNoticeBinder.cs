using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.ChannelChat
{
    public sealed class ChatNoticeBinder:IDisposable
    {
        readonly ChatNotice view;
        readonly BindingScope scope;
        Dictionary<string,Sprite> stickers;
        int generation;
        public ChatNoticeBinder(ChatNotice view,BindingScope scope)
        {
            this.view=view;this.scope=scope;
            view.Group.blocksRaycasts=false;view.Group.interactable=false;view.Group.alpha=0;
            view.Sender.richText=view.Body.richText=false;
            scope.Add(Dispose);
        }
        public Task ShowAsync(string sender,string body)=>ShowAsync(sender,body,null);
        public async Task ShowAsync(string sender,string body,string stickerId)
        {
            if(scope.Token.IsCancellationRequested)return;
            int mine=++generation;
            var sprite=FindSticker(stickerId);
            bool hasSticker=sprite!=null;
            var sticker=view.Sticker;
            var senderLabel=view.Sender;
            var bodyLabel=view.Body;
            sticker.sprite=sprite;
            sticker.gameObject.SetActive(hasSticker);
            senderLabel.text=hasSticker?(sender??"")+":":sender??"";
            bodyLabel.text=hasSticker?"":":"+(body??"");
            bodyLabel.gameObject.SetActive(!hasSticker);
            float senderWidth=Mathf.Clamp(senderLabel.GetPreferredValues(senderLabel.text).x,24,300);
            float bodyWidth=Mathf.Clamp(bodyLabel.GetPreferredValues(bodyLabel.text).x,30,360-senderWidth);
            senderLabel.overflowMode=bodyLabel.overflowMode=TextOverflowModes.Ellipsis;
            var senderRect=senderLabel.rectTransform;senderRect.sizeDelta=new Vector2(senderWidth,39);
            var bodyRect=bodyLabel.rectTransform;bodyRect.sizeDelta=new Vector2(bodyWidth,39);

            // Measured visible bounds at 1200px, including the surface sprite's transparent padding after slicing.
            const float headerY=-25.2f;
            float textLeft=hasSticker?45.3f:52.3f;
            float width=hasSticker?Mathf.Max(275.4f,senderWidth+62.3f):Mathf.Max(126,senderWidth+bodyWidth+79.5f);
            view.Surface.sizeDelta=new Vector2(width,hasSticker?223.8f:62.1f);
            view.Surface.anchoredPosition=hasSticker?new Vector2(57.9f,-12.6f):new Vector2(72.7f,-13.5f);
            view.Arrow.anchoredPosition=hasSticker?new Vector2(-2.25f,-18.3f):new Vector2(9.9f,-18.75f);
            view.Talk.anchoredPosition=hasSticker?new Vector2(10.3f,-27):new Vector2(17.4f,-26.1f);
            senderRect.anchoredPosition=new Vector2(textLeft,headerY);
            bodyRect.anchoredPosition=new Vector2(textLeft+senderWidth,headerY);

            view.Group.alpha=1;
            double until=Time.unscaledTimeAsDouble+(hasSticker?3:2.5);
            while(Alive(mine)&&Time.unscaledTimeAsDouble<until)await Task.Yield();
            if(Alive(mine))await Fade(mine,0,.17f);
        }
        Sprite FindSticker(string id)
        {
            if(string.IsNullOrEmpty(id))return null;
            if(stickers==null)
            {
                stickers=new Dictionary<string,Sprite>(StringComparer.Ordinal);
                foreach(var image in view.StickerArt.GetComponentsInChildren<Image>(true))
                    if(image.sprite)stickers.Add(SourceAssetKey.Of(image.sprite),image.sprite);
            }
            return stickers.TryGetValue(id,out var sprite)?sprite:null;
        }
        bool Alive(int mine)=>mine==generation&&!scope.Token.IsCancellationRequested&&view.Group;
        async Task<bool> Fade(int mine,float to,float seconds)
        {
            float from=view.Group.alpha;double start=Time.unscaledTimeAsDouble;
            while(Alive(mine))
            {
                float t=Mathf.Clamp01((float)((Time.unscaledTimeAsDouble-start)/seconds));
                view.Group.alpha=Mathf.Lerp(from,to,t);if(t>=1)return true;await Task.Yield();
            }
            return false;
        }
        public void Dispose(){generation++;if(view.Group)view.Group.alpha=0;}
        public void Hide()=>Dispose();
    }
}
