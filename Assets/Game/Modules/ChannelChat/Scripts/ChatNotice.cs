using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.ChannelChat
{
    public sealed class ChatNotice:UIBaseView
    {
        public override string PrefabPath=>"chat/notice";
        public CanvasGroup Group=>Bindings.Require<CanvasGroup>("group");
        public RectTransform Surface=>Bindings.Require<RectTransform>("surface");
        public RectTransform Arrow=>Bindings.Require<RectTransform>("arrow");
        public RectTransform Talk=>Bindings.Require<RectTransform>("talk");
        public GameText Sender=>Bindings.Require<GameText>("sender");
        public GameText Body=>Bindings.Require<GameText>("body");
        public Image Sticker=>Bindings.Require<Image>("sticker");
        public RectTransform StickerArt=>Bindings.Require<RectTransform>("stickerArt");
        public override void Validate(){_=Group;_=Surface;_=Arrow;_=Talk;_=Sender;_=Body;_=Sticker;_=StickerArt;}
    }
}
