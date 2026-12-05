using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class RoomNoticeTests
    {
        [UnityTest] public IEnumerator HistoryIsSilentWhileLiveMessagesContinueOutsideRoomPage()
        {
            var type=typeof(ArenaApi).Assembly.GetType("AstralOath.Client.Arena.RoomNoticeFeed");Assert.That(type,Is.Not.Null,"Room chat arrival must outlive its page while observing a battle.");
            int calls=0;bool stopped=false;var received=new List<ArenaMessage>();
            Func<long,bool,CancellationToken,Task<ArenaMessage[]>> read=async(after,wait,token)=>
            {
                calls++;
                if(calls==1){Assert.That(after,Is.Zero);Assert.That(wait,Is.False);return new[]{Message(1,"other")};}
                if(calls==2){Assert.That(after,Is.EqualTo(1));Assert.That(wait,Is.True);return new[]{Message(2,"other"),Message(3,"self")};}
                Assert.That(after,Is.EqualTo(3));try{await Task.Delay(Timeout.Infinite,token);}catch(OperationCanceledException){stopped=true;throw;}return Array.Empty<ArenaMessage>();
            };
            using(var feed=(IDisposable)Activator.CreateInstance(type,new object[]{read,new Action<ArenaMessage>(received.Add),new Func<string>(()=>"self"),CancellationToken.None}))
            {
                var run=(Task)type.GetMethod("ObserveAsync").Invoke(feed,Array.Empty<object>());
                for(int i=0;i<60&&calls<3;i++)yield return null;
                Assert.That(calls,Is.EqualTo(3));Assert.That(received.Count,Is.EqualTo(1));Assert.That(received[0].id,Is.EqualTo(2));
                feed.Dispose();while(!run.IsCompleted)yield return null;if(run.IsFaulted)throw run.Exception.InnerException;Assert.That(stopped,Is.True);
            }
        }
        static ArenaMessage Message(long id,string player)=>new ArenaMessage{id=id,kind="text",text="Live",player=new ArenaPlayer{id=player,displayName="Player"}};
    }
}
