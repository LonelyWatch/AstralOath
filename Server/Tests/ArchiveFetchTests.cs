using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using AstralOath.Shared.Updates;
using Xunit;
using Fixture=AstralOath.Server.Tests.ReplayArchiveTests.Fixture;

namespace AstralOath.Server.Tests;

public sealed class ArchiveFetchTests
{
    [Fact]
    public async Task DownloadsPinnedArchiveToIndependentStoreAndReusesItWithoutMainActivation()
    {
        using var f=new Fixture();using var feed=new Feed(f);using var key=RSA.Create();key.ImportParameters(f.PublicKey);
        using var fetch=Create(f,feed,key);byte[] main=File.ReadAllBytes(Path.Combine(f.Root,"active-release"));
        var info=await fetch.GetAsync(f.Id,CancellationToken.None);Assert.Equal(f.Id,info.ArchiveId);Assert.Equal("foundation-7",info.PackageVersion);
        int hits=feed.Hits;Assert.Equal(f.Id,(await fetch.GetAsync(f.Id,CancellationToken.None)).ArchiveId);Assert.Equal(hits,feed.Hits);
        Assert.Equal(main,File.ReadAllBytes(Path.Combine(f.Root,"active-release")));
    }
    [Theory]
    [InlineData("../outside")][InlineData("https://other.invalid/manifest.json")][InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaA")]
    public async Task RecordInputCannotBecomeAnArbitraryPathOrUrl(string id)
    {using var f=new Fixture();using var feed=new Feed(f);using var key=RSA.Create();key.ImportParameters(f.PublicKey);using var fetch=Create(f,feed,key);await Assert.ThrowsAsync<InvalidDataException>(()=>fetch.GetAsync(id,CancellationToken.None));Assert.Equal(0,feed.Hits);}
    [Fact]
    public async Task UnknownArchiveAndRedirectNeverLoadAnotherOrigin()
    {
        using var f=new Fixture();using var feed=new Feed(f);using var trap=new Feed(f);using var key=RSA.Create();key.ImportParameters(f.PublicKey);using var fetch=Create(f,feed,key);
        feed.RedirectTarget=new Uri(trap.Manifest,"/trap");
        await Assert.ThrowsAsync<HttpRequestException>(()=>fetch.GetAsync(new string('b',32),CancellationToken.None));
        feed.Redirect=true;await Assert.ThrowsAsync<HttpRequestException>(()=>fetch.GetAsync(f.Id,CancellationToken.None));Assert.Equal(0,feed.TrapHits);Assert.Equal(0,trap.Hits);
        feed.Redirect=false;Assert.Equal(f.Id,(await fetch.GetAsync(f.Id,CancellationToken.None)).ArchiveId);
    }
    [Theory]
    [InlineData("signature")][InlineData("payload")][InlineData("identity")][InlineData("mother")]
    public async Task BadRemoteEvidenceNeverCommitsAndAUserRetryCanSucceed(string kind)
    {
        using var f=new Fixture();using var feed=new Feed(f);using var key=RSA.Create();key.ImportParameters(f.PublicKey);using var fetch=Create(f,feed,key);
        if(kind=="signature")feed.BadSignature=true;else if(kind=="payload")feed.BadPayload=true;else if(kind=="identity")f.Write(new string('b',32));else f.Write(mother:"other");
        await Assert.ThrowsAsync<InvalidDataException>(()=>fetch.GetAsync(f.Id,CancellationToken.None));
        Assert.False(Directory.Exists(Path.Combine(f.Root,"History",f.Id)));
        feed.BadSignature=feed.BadPayload=false;f.Write();Assert.Equal(f.Id,(await fetch.GetAsync(f.Id,CancellationToken.None)).ArchiveId);
    }
    [Fact]
    public async Task CancellingDownloadLeavesNoInstalledArchiveAndDoesNotPoisonRetry()
    {
        using var f=new Fixture();using var feed=new Feed(f){DelayPayload=true};using var key=RSA.Create();key.ImportParameters(f.PublicKey);using var fetch=Create(f,feed,key);using var cancel=new CancellationTokenSource();
        var read=fetch.GetAsync(f.Id,cancel.Token);await feed.PayloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>read);Assert.False(Directory.Exists(Path.Combine(f.Root,"History",f.Id)));
        feed.DelayPayload=false;feed.ReleasePayload.TrySetResult();Assert.Equal(f.Id,(await fetch.GetAsync(f.Id,CancellationToken.None)).ArchiveId);
    }
    [Fact]
    public void PlainHttpIsAllowedOnlyForExplicitDevelopmentLoopback()
    {
        using var f=new Fixture();using var feed=new Feed(f);using var key=RSA.Create();key.ImportParameters(f.PublicKey);
        Assert.Throws<InvalidDataException>(()=>new ReplayArchiveFetch(Path.Combine(f.Root,"History"),feed.Manifest,key,f.Baseline));
        Assert.Throws<InvalidDataException>(()=>new ReplayArchiveFetch(Path.Combine(f.Root,"History"),new Uri("http://example.com/manifest.json"),key,f.Baseline,true));
    }
    private static ReplayArchiveFetch Create(Fixture f,Feed feed,RSA key)=>new(Path.Combine(f.Root,"History"),feed.Manifest,key,f.Baseline,true);

    private sealed class Feed:IDisposable
    {
        private readonly HttpListener listener=new();private readonly CancellationTokenSource stop=new();private readonly Task loop;private readonly Fixture source;
        private readonly ConcurrentBag<Task> requests=new();
        internal readonly TaskCompletionSource PayloadStarted=new(TaskCreationOptions.RunContinuationsAsynchronously),ReleasePayload=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Hits,TrapHits;internal bool Redirect,BadSignature,BadPayload,DelayPayload;
        internal Uri Manifest{get;}
        internal Uri? RedirectTarget;
        internal Feed(Fixture source)
        {
            this.source=source;var port=new TcpListener(IPAddress.Loopback,0);port.Start();int number=((IPEndPoint)port.LocalEndpoint).Port;port.Stop();
            Manifest=new Uri("http://127.0.0.1:"+number+"/manifest.json");listener.Prefixes.Add(new Uri(Manifest,"/").AbsoluteUri);listener.Start();loop=Serve();
        }
        private async Task Serve()
        {
            try{while(!stop.IsCancellationRequested){var context=await listener.GetContextAsync();requests.Add(Reply(context));}}
            catch(Exception e)when(stop.IsCancellationRequested&&(e is HttpListenerException or ObjectDisposedException)){}
        }
        private async Task Reply(HttpListenerContext context)
        {
            Interlocked.Increment(ref Hits);
            try
            {
                string path=context.Request.Url!.AbsolutePath;
                if(path=="/trap"){Interlocked.Increment(ref TrapHits);context.Response.StatusCode=500;return;}
                if(!path.StartsWith("/archives/"+source.Id+"/",StringComparison.Ordinal)){context.Response.StatusCode=404;return;}
                string name=path[("/archives/"+source.Id+"/").Length..];
                if(Redirect&&name=="manifest.json"){context.Response.StatusCode=302;context.Response.RedirectLocation=(RedirectTarget??new Uri(Manifest,"/trap")).AbsoluteUri;return;}
                if(name.EndsWith("sample.bundle",StringComparison.Ordinal)&&DelayPayload){PayloadStarted.TrySetResult();await ReleasePayload.Task.WaitAsync(stop.Token);}
                byte[] data=name=="manifest.json"||name=="manifest.sig"?await File.ReadAllBytesAsync(Path.Combine(source.Root,"releases/7",name),stop.Token):await File.ReadAllBytesAsync(Path.Combine(source.Payload,name),stop.Token);
                if(BadSignature&&name=="manifest.sig")data=new byte[256];if(BadPayload&&name.EndsWith("sample.bundle",StringComparison.Ordinal))data=new byte[]{1,2,4};
                context.Response.ContentLength64=data.Length;await context.Response.OutputStream.WriteAsync(data,stop.Token);
            }
            catch(Exception e)when(e is HttpListenerException or IOException or ObjectDisposedException or OperationCanceledException){}
            finally{context.Response.Close();}
        }
        public void Dispose(){stop.Cancel();ReleasePayload.TrySetResult();listener.Stop();loop.GetAwaiter().GetResult();Task.WhenAll(requests).GetAwaiter().GetResult();listener.Close();stop.Dispose();}
    }
}
