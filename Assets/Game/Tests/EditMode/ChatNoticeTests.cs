using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.ChannelChat;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class ChatNoticeTests
    {
        sealed class Api:IChannelChatApi
        {
            internal readonly List<ChatMessage> items=new List<ChatMessage>();
            public Task<ChatPage> ListAsync(int channel,string after,int waitMs,CancellationToken token)
            {token.ThrowIfCancellationRequested();var found=items.Where(m=>m.channel==channel&&long.Parse(m.id)>long.Parse(after)).ToArray();return Task.FromResult(new ChatPage{channel=channel,messages=found,nextAfter=found.LastOrDefault()?.id??after});}
            public Task<ChatPreferences> PreferencesAsync(CancellationToken token)=>Task.FromResult(new ChatPreferences{notifications=new ChatNotifications(),keywords=Array.Empty<string>()});
            public Task<ChatPreferences> SavePreferencesAsync(ChatPreferenceRequest request,CancellationToken token)=>throw new NotSupportedException();
            public Task<ChatMessage> SendAsync(int channel,ChatSendRequest request,CancellationToken token)=>throw new NotSupportedException();
            public Task WatchAsync(int channel,Action invalidated,CancellationToken token)=>Task.CompletedTask;
            public void Dispose(){}
        }
        static ChatMessage Message(int id,string player="other")=>new ChatMessage{id=id.ToString(),channel=1,kind="text",text="<color=red>plain</color>",player=new ChatSender{id=player,displayName="Sender"}};
        [UnityTest] public IEnumerator OnlyNewRemoteMessagesNotifyOnceWithFullPayload()
        {
            var task=Run();while(!task.IsCompleted)yield return null;if(task.IsFaulted)throw task.Exception.InnerException;
        }
        static async Task Run()
        {
            var changed=typeof(ChannelChatSession).GetEvent("MessageReceived");
            Assert.That(changed,Is.Not.Null,"Online bubble requires a distinct arrival signal, not generic history refresh.");
            var api=new Api();api.items.Add(Message(1));using var session=new ChannelChatSession(api,default,()=>"self");
            var notices=new List<ChatMessage>();Action<ChatMessage> onMessage=message=>notices.Add(message);changed.AddEventHandler(session,onMessage);
            await session.RefreshPreferencesAsync(default);await session.JoinAsync(1,default);Assert.That(notices,Is.Empty);
            api.items.Add(Message(2));api.items.Add(Message(3,"self"));await session.RefreshAsync(default);await session.JoinAsync(1,default);
            Assert.That(notices.Select(m=>m.id),Is.EqualTo(new[]{"2"}));Assert.That(notices[0].text,Is.EqualTo("<color=red>plain</color>"));Assert.That(notices[0].player.displayName,Is.EqualTo("Sender"));
            session.Preferences.notifications.generalChat=false;api.items.Add(Message(4));await session.RefreshAsync(default);Assert.That(notices.Count,Is.EqualTo(1));
            changed.RemoveEventHandler(session,onMessage);
        }
    }
}
