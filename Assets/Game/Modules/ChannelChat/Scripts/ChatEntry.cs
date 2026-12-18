using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
namespace AstralOath.Client.ChannelChat
{
    public sealed class ChatEntry:UIBaseView
    {
        public const string Address="chat/header-entry";
        public override string PrefabPath=>Address;
        public GameButton Button=>Bindings.Require<GameButton>("button");
        public AudioSource Source=>Bindings.Require<AudioSource>("source");
        public BindingMap UnreadBadge=>Bindings.Require<BindingMap>("unreadBadge");
        public override void Validate(){_=Button;_=Source;_=UnreadBadge;}
        public static void BindUnread(BindingMap badge,ChannelChatSession session,BindingScope scope)
        {
            var label=badge.Require<GameText>("label");var group=badge.Require<RectTransform>("sourceGroup");
            void Render()
            {
                if(scope.Token.IsCancellationRequested||!badge)return;
                UnreadCounter.Set(badge.gameObject, group, label, session.UnreadCount);
            }
            session.UnreadChanged+=Render;Render();scope.Add(()=>session.UnreadChanged-=Render);
        }
    }
}
