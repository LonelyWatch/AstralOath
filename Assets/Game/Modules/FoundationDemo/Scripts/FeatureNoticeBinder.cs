using System;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.FoundationDemo
{
    public sealed class FeatureNoticeBinder
    {
        private readonly FeatureNotice view;
        private BindingScope opening;
        private int generation;
        public FeatureNoticeBinder(FeatureNotice view)=>this.view=view??throw new ArgumentNullException(nameof(view));

        public void Open(BindingScope scope,string title,string message,string closeLabel,Action close)
        {
            if(scope==null)throw new ArgumentNullException(nameof(scope));
            if(close==null)throw new ArgumentNullException(nameof(close));
            scope.Token.ThrowIfCancellationRequested();
            opening?.Dispose();
            var owner=new BindingScope(scope.Token);
            opening=owner;
            int mine=++generation;
            owner.Add(scope.Add(owner.Dispose));
            var group=view.Root.GetComponent<CanvasGroup>();
            if(!group)group=view.Root.AddComponent<CanvasGroup>();
            var fade=new WindowFade(group,owner.Token);
            group.blocksRaycasts=true;
            group.interactable=true;
            view.Title.richText=view.Message.richText=view.CloseLabel.richText=false;
            view.Title.text=title??"";view.Message.text=message??"";view.CloseLabel.text=closeLabel??"";
            view.Dismiss.FeedbackSound=GameUiFeedback.Sound.Cancel;
            view.Dismiss.KeepBrightnessOnPress=true;
            bool consumed=false;
            view.Dismiss.Bind(owner,async ignored=>
            {
                if(consumed)return;
                consumed=true;
                await fade.ExitAsync();
                if(mine!=generation || owner.Token.IsCancellationRequested)return;
                owner.Dispose();
                close();
            });
            owner.Add(()=>{if(mine==generation&&view.Root){group.alpha=0;view.Hide();}});
            view.Show();
            _=fade.EnterAsync();
            GameUiFeedback.Play(view.Dismiss,GameUiFeedback.Sound.Blocked);
        }
    }
}
