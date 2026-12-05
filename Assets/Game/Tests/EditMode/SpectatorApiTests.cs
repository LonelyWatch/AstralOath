#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class SpectatorApiTests
    {
        const string Draft="11111111111111111111111111111111";
        static Type Api=>Assembly.Load("AstralOath.Client.BattleScene").GetType("AstralOath.Client.BattleScene.SpectatorApi");
        static IDisposable Open(Transport transport){Assert.That(Api,Is.Not.Null,"Dedicated spectator transport must exist; player command session is not an observer.");return(IDisposable)Activator.CreateInstance(Api,new object[]{new Uri("http://127.0.0.1:1"),"fixture-token","fixture-archive",transport});}
        static async Task<object>Read(IDisposable api,string expected,CancellationToken token){var task=(Task)Api.GetMethod("ReadAsync").Invoke(api,new object[]{"room",expected,0UL,token});await task;return task.GetType().GetProperty("Result").GetValue(task);}
        [Test]public void ObserverTransportUsesOnlyTheDedicatedAuthenticatedGet()
        {
            var transport=new Transport();using var api=Open(transport);var state=Read(api,null,CancellationToken.None).GetAwaiter().GetResult();Assert.That(transport.Method,Is.EqualTo(HttpMethod.Get));Assert.That(transport.Path,Does.StartWith("/api/arena/rooms/room/spectate"));Assert.That(transport.Archive,Is.EqualTo("fixture-archive"));Assert.That(transport.Authorized,Is.True);Assert.That(state.GetType().GetProperty("ViewerRole").GetValue(state),Is.EqualTo("spectator"));Assert.That(state.GetType().GetProperty("CanCommand").GetValue(state),Is.False);Assert.That(state.GetType().GetProperty("CanReady").GetValue(state),Is.False);
        }
        [Test]public void ASeatedReplyCannotBeAcceptedAsAnObserver()
        {var transport=new Transport{Role="guest"};using var api=Open(transport);Reject<InvalidDataException>(()=>Read(api,null,CancellationToken.None)).GetAwaiter().GetResult();}
        [Test]public void PinnedDraftIdentityCannotSilentlySwitchToAnotherMatch()
        {var transport=new Transport();using var api=Open(transport);Reject<InvalidDataException>(()=>Read(api,"22222222222222222222222222222222",CancellationToken.None)).GetAwaiter().GetResult();}
        [Test]public void CancelBeforeReadDoesNotStartAnyNetworkRequest()
        {var transport=new Transport();using var api=Open(transport);using var stop=new CancellationTokenSource();stop.Cancel();Reject<OperationCanceledException>(()=>Read(api,null,stop.Token)).GetAwaiter().GetResult();Assert.That(transport.Calls,Is.Zero);}
        [UnityTest]public IEnumerator ClosingTheApiCancelsItsInflightRead()
        {
            var transport=new Transport{WaitForever=true};using var api=Open(transport);
            var pending=Read(api,null,CancellationToken.None);Assert.That(transport.Calls,Is.EqualTo(1));
            Assert.That(pending.IsCompleted,Is.False,"The transport must really be in flight before closing.");
            api.Dispose();
            float deadline=Time.realtimeSinceStartup+3f;
            while(!pending.IsCompleted)
            {
                Assert.That(Time.realtimeSinceStartup,Is.LessThan(deadline),"Closing the API must cancel its actual pending read.");
                yield return null;
            }
            Assert.Catch<OperationCanceledException>(()=>pending.GetAwaiter().GetResult());
        }
        [Test]public void OnlyAnExplicitSeatedDenialCanSelectThePlayerPath()
        {
            var transport=new Transport{Seated=true};using var api=Open(transport);
            try{Read(api,null,CancellationToken.None).GetAwaiter().GetResult();}
            catch(InvalidOperationException error){Assert.That(error.GetType().Name,Is.EqualTo("SpectatorSeatException"));return;}
            Assert.Fail("A seated account must be identified explicitly before any player API is used.");
        }
        static async Task Reject<T>(Func<Task<object>> action)where T:Exception
        {try{await action();}catch(T){return;}Assert.Fail("Expected "+typeof(T).Name);}
        sealed class Transport:HttpMessageHandler
        {
            internal string Role="spectator",Path,Archive;internal HttpMethod Method;internal bool Authorized;internal int Calls;internal bool WaitForever,Seated;
            protected override Task<HttpResponseMessage>SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                token.ThrowIfCancellationRequested();Calls++;Method=request.Method;Path=request.RequestUri.PathAndQuery;Archive=string.Join("",request.Headers.GetValues("X-Astral-Presentation"));Authorized=request.Headers.Authorization?.Scheme=="Bearer";
                if(WaitForever)return Pending(token);
                if(Seated)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden){Content=new StringContent("{\"code\":\"spectator_seated\"}")});
                string json="{\"protocolVersion\":1,\"viewerRole\":\""+Role+"\",\"canCommand\":false,\"canReady\":false,\"roomId\":\"room\",\"draftId\":\""+Draft+"\",\"phase\":\"pick\",\"version\":1,\"presentationArchiveId\":\"fixture-archive\",\"contentHash\":\"fixture-content\",\"host\":{\"id\":\"host\",\"displayName\":\"Host\",\"avatarId\":\"c1001\",\"pvpRankId\":null,\"guildName\":null},\"guest\":{\"id\":\"guest\",\"displayName\":\"Guest\",\"avatarId\":\"c1002\",\"pvpRankId\":null,\"guildName\":null},\"draft\":{\"id\":\""+Draft+"\",\"roomId\":\"room\",\"phase\":\"pick\",\"version\":1,\"mySide\":\"spectator\",\"host\":{\"prebans\":[],\"picks\":[],\"formation\":[]},\"guest\":{\"prebans\":[],\"picks\":[],\"formation\":[]}},\"battle\":null,\"winnerSide\":null}";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json)});
            }
            static async Task<HttpResponseMessage>Pending(CancellationToken token)
            {await Task.Delay(Timeout.Infinite,token).ConfigureAwait(false);throw new InvalidOperationException("Unreachable pending transport.");}
        }
    }
}
#endif
