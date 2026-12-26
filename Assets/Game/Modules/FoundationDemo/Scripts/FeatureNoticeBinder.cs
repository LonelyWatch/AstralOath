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

        public void OpenRankCap(BindingScope scope,long previous,long current,Action close)
        {
            var cap=view.RankCap;
            cap.Require<GameText>("title").text=SocialLabels.Text("rank.up.cap");
            cap.Require<GameText>("copy").text=SocialLabels.Text("rank.up.cap.body");
            cap.Require<GameText>("close").text=SocialLabels.Text("dismiss");
            cap.Require<GameText>("before").text=previous.ToString(System.Globalization.CultureInfo.InvariantCulture);
            cap.Require<GameText>("after").text=current.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Show(scope,close,true);
        }

        public void Open(BindingScope scope,string title,string message,string closeLabel,Action close)
        {
            view.Title.richText=view.Message.richText=view.CloseLabel.richText=false;
            view.SetTitle(title);
            view.Message.text=message??"";view.CloseLabel.text=closeLabel??"";
            Show(scope,close,false);
        }

        private void Show(BindingScope scope,Action close,bool rankCap)
        {
            if(scope==null)throw new ArgumentNullException(nameof(scope));
            if(close==null)throw new ArgumentNullException(nameof(close));
            scope.Token.ThrowIfCancellationRequested();
            opening?.Dispose();
            var owner=new BindingScope(scope.Token);
            opening=owner;
            int mine=++generation;
            owner.Add(scope.Add(owner.Dispose));
            var fade=view.OpenBanner(owner,rankCap);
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
            if(!rankCap)GameUiFeedback.Play(view.Dismiss,GameUiFeedback.Sound.Blocked);
        }
    }
}
