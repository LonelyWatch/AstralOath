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
            view.Sticker.sprite=sprite;view.Sticker.gameObject.SetActive(sprite!=null);
            view.Sender.text=(sender??"")+":";view.Body.text=sprite?"":body??"";
            view.Body.gameObject.SetActive(sprite==null);
            float senderWidth=Mathf.Clamp(view.Sender.GetPreferredValues(view.Sender.text).x,24,300);
            float bodyWidth=Mathf.Clamp(view.Body.GetPreferredValues(view.Body.text).x,30,360-senderWidth);
            view.Sender.overflowMode=view.Body.overflowMode=TextOverflowModes.Ellipsis;
            var senderRect=view.Sender.rectTransform;senderRect.sizeDelta=new Vector2(senderWidth,39);
            var bodyRect=view.Body.rectTransform;bodyRect.sizeDelta=new Vector2(bodyWidth,39);
            float width=sprite?Mathf.Max(264,senderWidth+63):Mathf.Max(126,senderWidth+bodyWidth+63);
            view.Surface.sizeDelta=new Vector2(width,sprite?218f:61.5f);
            senderRect.anchoredPosition=new Vector2(42,-27);
            bodyRect.anchoredPosition=new Vector2(42+senderWidth,-27);
            view.Group.alpha=0;
            if(!await Fade(mine,1,.12f))return;
            double until=Time.unscaledTimeAsDouble+2.5;
            while(Alive(mine)&&Time.unscaledTimeAsDouble<until)await Task.Yield();
            if(Alive(mine))await Fade(mine,0,.2f);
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
