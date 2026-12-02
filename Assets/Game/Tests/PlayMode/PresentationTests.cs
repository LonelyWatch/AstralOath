using System;
using System.Collections;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class PresentationTests
    {
        private const string Identity="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private sealed class Transport:HttpMessageHandler
        {
            internal string Header;
            internal int Requests;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                ++Requests;
                Header=request.Headers.TryGetValues("X-Astral-Presentation",out var values)?string.Join(",",values):null;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{}")});
            }
        }
        private static IEnumerator Complete(Task task)
        {
            while(!task.IsCompleted)yield return null;
            if(task.IsFaulted)throw task.Exception.InnerException;
            Assert.That(task.IsCanceled,Is.False);
        }
        [UnityTest] public IEnumerator ArenaRequestsUseTheInjectedSignedIdentity()=>Complete(ArenaHeaders());
        private static async Task ArenaHeaders()
        {
            using var transport=new Transport();
            var account=new GameAccountSession("test-token","player","Player","c1001");
            using var api=new ArenaApi(new Uri("http://localhost"),default,account,transport,new CurrentPresentation(Identity));
            await api.GetSessionTokenAsync("Player",default);
            await api.CurrentAsync(default);
            Assert.That(transport.Requests,Is.EqualTo(1));Assert.That(transport.Header,Is.EqualTo(Identity));
        }
        [UnityTest] public IEnumerator LiveBattleRequestsKeepTheSignedIdentityAfterTransportReplacement()=>Complete(LiveHeaders());
        private static async Task LiveHeaders()
        {
            const BindingFlags members=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
            var type=typeof(BattleOnlineLaunch).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession",true);
            using var session=(IDisposable)Activator.CreateInstance(type,members,null,new object[]{new Uri("http://localhost"),"room","battle","hash","test-token",true,
                Enum.Parse(type.GetProperty("Mode",members).PropertyType,"MockArena"),null,new CurrentPresentation(Identity)},null);
            var field=type.GetField("http",members);((IDisposable)field.GetValue(session)).Dispose();
            var transport=new Transport();field.SetValue(session,new HttpClient(transport));
            await (Task)type.GetMethod("FetchOpeningAsync",members).Invoke(session,new object[]{CancellationToken.None});
            Assert.That(transport.Requests,Is.EqualTo(1));Assert.That(transport.Header,Is.EqualTo(Identity));
        }
        [Test] public void UnknownOrMalformedIdentityCannotBeClaimedAsSigned()
        {
            Assert.That(new CurrentPresentation("").ArchiveId,Is.Empty);
            Assert.Throws<ArgumentException>(()=>new CurrentPresentation("foundation-60"));
            Assert.Throws<ArgumentException>(()=>new CurrentPresentation(Identity.ToUpperInvariant()));
        }
    }
}
