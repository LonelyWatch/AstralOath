using System;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;

namespace AstralOath.Client.ChannelChat
{
    public sealed class ChatNoticeBinder:IDisposable
    {
        readonly ChatNotice view;
        readonly BindingScope scope;
        int generation;
        public ChatNoticeBinder(ChatNotice view,BindingScope scope)
        {
            this.view=view;this.scope=scope;
            view.Group.blocksRaycasts=false;view.Group.interactable=false;view.Group.alpha=0;
            view.Sender.richText=view.Body.richText=false;
            scope.Add(Dispose);
        }
        public async Task ShowAsync(string sender,string body)
        {
            if(scope.Token.IsCancellationRequested)return;
            int mine=++generation;
            view.Sender.text=(sender??"")+":";view.Body.text=body??"";
            float senderWidth=Mathf.Min(300,view.Sender.GetPreferredValues(view.Sender.text).x);
            float bodyWidth=Mathf.Min(360-senderWidth,view.Body.GetPreferredValues(view.Body.text).x);
            view.Sender.overflowMode=view.Body.overflowMode=TextOverflowModes.Ellipsis;
            var senderRect=view.Sender.rectTransform;senderRect.sizeDelta=new Vector2(senderWidth,39);
            var bodyRect=view.Body.rectTransform;bodyRect.sizeDelta=new Vector2(Mathf.Max(30,bodyWidth),39);
            float width=Mathf.Max(126,Mathf.Min(600,senderWidth+Mathf.Max(30,bodyWidth)+63));
            view.Surface.sizeDelta=new Vector2(width,61.5f);
            senderRect.anchoredPosition=new Vector2(42,-30.75f);
            bodyRect.anchoredPosition=new Vector2(42+senderWidth,-30.75f);
            view.Group.alpha=0;
            if(!await Fade(mine,1,.12f))return;
            double until=Time.unscaledTimeAsDouble+2.5;
            while(Alive(mine)&&Time.unscaledTimeAsDouble<until)await Task.Yield();
            if(Alive(mine))await Fade(mine,0,.2f);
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
