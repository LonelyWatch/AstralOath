using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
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
    [Theory]
    [InlineData("root")]
    [InlineData("pending")]
    [InlineData("lock")]
    [InlineData("installed")]
    public async Task FetchRejectsLinksWithinItsOwnedBoundary(string component)
    {
        using var f = new Fixture();
        using var tree = new ReplayBoundsTests.JunctionTree(f.Root);
        using var feed = new Feed(f);
        string store = tree.PhysicalStore;
        string outside = Path.Combine(tree.Physical, "Outside");
        Directory.CreateDirectory(outside);
        string sentinel = Path.Combine(outside, "Sentinel");
        File.WriteAllText(sentinel, "keep");
        if (component != "root")
            Directory.CreateDirectory(store);
        string path = component switch
        {
            "root" => store,
            "pending" => Path.Combine(store, "Pending"),
            "lock" => Path.Combine(store, f.Id + ".lock"),
            _ => Path.Combine(store, f.Id)
        };
        tree.Link(path, outside);
        using var key = RSA.Create();
        key.ImportParameters(f.PublicKey);
        using var fetch = new ReplayArchiveFetch(store, feed.Manifest, key, f.Baseline, true);
        await Assert.ThrowsAsync<InvalidDataException>(() => fetch.GetAsync(f.Id, CancellationToken.None));
        Assert.Equal(0, feed.Hits);
        Assert.Equal("keep", File.ReadAllText(sentinel));
    }

    [Fact]
    public async Task CancellingAnOwnedStoreLockWaitLeavesRetryUsable()
    {
        using var f=new Fixture();using var feed=new Feed(f);using var key=RSA.Create();key.ImportParameters(f.PublicKey);
        string store=Path.Combine(f.Root,"History");Directory.CreateDirectory(store);using var fetch=new ReplayArchiveFetch(store,feed.Manifest,key,f.Baseline,true);
        using(var held=new FileStream(Path.Combine(store,f.Id+".lock"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
        using(var cancel=new CancellationTokenSource(TimeSpan.FromMilliseconds(150)))
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>fetch.GetAsync(f.Id,cancel.Token));
        Assert.Equal(0,feed.Hits);Assert.Equal(f.Id,(await fetch.GetAsync(f.Id,CancellationToken.None)).ArchiveId);
    }
    [Fact]
    public async Task DisposingFetchCancelsItsWorkButDoesNotDisposeBorrowedTrustKey()
    {
        using var f=new Fixture();using var feed=new Feed(f){DelayPayload=true};using var key=RSA.Create();key.ImportParameters(f.PublicKey);
        using var fetch=Create(f,feed,key);var task=fetch.GetAsync(f.Id,CancellationToken.None);
        await feed.PayloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));fetch.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>task);
        Assert.False(Directory.Exists(Path.Combine(f.Root,"History",f.Id)));
        Assert.NotNull(key.ExportParameters(false).Modulus);
        await Assert.ThrowsAsync<ObjectDisposedException>(()=>fetch.GetAsync(f.Id,CancellationToken.None));
    }
    // 按启动清单而非战斗记录决定归档前缀。manifest 为启动清单路径，prefix 为服务端唯一开放的前缀。
    // 返回 Task，完成时已通过本地 HTTP 取得并校验完整归档，旧地址仍走根目录。
    [Theory]
    [InlineData("/Windows/manifest.json", "/Windows")]
    [InlineData("/AndroidEtc2/manifest.json", "/AndroidEtc2")]
    [InlineData("/AndroidAstc/manifest.json", "/AndroidAstc")]
    [InlineData("/manifest.json", "")]
    [InlineData("/old/Windows/manifest.json", "")]
    [InlineData("/Windows/other.json", "")]
    public async Task ArchivePrefixIsPinnedByThePlatformManifest(string manifest, string prefix)
    {
        bool android = prefix.StartsWith("/Android", StringComparison.Ordinal);
        using var f = new Fixture(android ? "android" : null);
        if (android) { f.Baseline.platform = "Android"; f.Baseline.architecture = "ARM64"; }
        using var feed = new Feed(f) { PlatformPrefix = prefix };
        using var key = RSA.Create();
        key.ImportParameters(f.PublicKey);
        using var fetch = new ReplayArchiveFetch(Path.Combine(f.Root, "History"), new Uri(feed.Manifest, manifest),
            key, f.Baseline, true);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Assert.Equal(f.Id, (await fetch.GetAsync(f.Id, deadline.Token)).ArchiveId);
    }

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
    [WindowsArchiveFact]
    public async Task VerifiedPromotionSurvivesAShortDirectoryReadLease()
    {
        using var f=new Fixture();using var feed=new Feed(f){DelayPayload=true};using var key=RSA.Create();key.ImportParameters(f.PublicKey);using var fetch=Create(f,feed,key);
        var scope=new object();LeaseReadScope.Value=scope;var read=fetch.GetAsync(f.Id,CancellationToken.None);await feed.PayloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        string staged=Assert.Single(Directory.GetDirectories(Path.Combine(f.Root,"History","Pending")));
        using var lease=DirectoryReadLease(staged);int conflicts=0;
        EventHandler<FirstChanceExceptionEventArgs> observe=(_,e)=>
        {
            if(!IsDirectorySharingError(e.Exception,scope))return;
            Interlocked.Increment(ref conflicts);lease.Dispose();
        };
        AppDomain.CurrentDomain.FirstChanceException+=observe;
        try
        {
            feed.ReleasePayload.TrySetResult();var info=await read.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(conflicts>0,"The controlled directory lease must actually reject a filesystem operation.");
            Assert.Equal(f.Id,info.ArchiveId);Assert.True(Directory.Exists(Path.Combine(f.Root,"History",f.Id)));
            Assert.Empty(Directory.GetDirectories(Path.Combine(f.Root,"History","Pending")));
        }
        finally{AppDomain.CurrentDomain.FirstChanceException-=observe;lease.Dispose();LeaseReadScope.Value=null;}
    }
    [WindowsArchiveFact]
    public async Task VerifiedPayloadPromotionSurvivesAReadLeaseOnItsInnerStagingDirectory()
    {
        using var f=new Fixture();using var feed=new Feed(f){DelayPayload=true};using var key=RSA.Create();key.ImportParameters(f.PublicKey);using var fetch=Create(f,feed,key);
        var scope=new object();LeaseReadScope.Value=scope;var read=fetch.GetAsync(f.Id,CancellationToken.None);
        SafeFileHandle? lease=null;EventHandler<FirstChanceExceptionEventArgs>? observe=null;int conflicts=0;
        try
        {
            await feed.PayloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            string root=Assert.Single(Directory.GetDirectories(Path.Combine(f.Root,"History","Pending")));
            string staged=Assert.Single(Directory.GetDirectories(Path.Combine(root,"staging")));
            lease=DirectoryReadLease(staged);
            observe=(_,e)=>{if(IsDirectorySharingError(e.Exception,scope)){Interlocked.Increment(ref conflicts);lease.Dispose();}};
            AppDomain.CurrentDomain.FirstChanceException+=observe;
            feed.ReleasePayload.TrySetResult();var info=await read.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(conflicts>0);Assert.Equal(f.Id,info.ArchiveId);Assert.True(Directory.Exists(Path.Combine(f.Root,"History",f.Id)));
        }
        finally
        {
            if(observe!=null)AppDomain.CurrentDomain.FirstChanceException-=observe;lease?.Dispose();LeaseReadScope.Value=null;
            feed.ReleasePayload.TrySetResult();fetch.Dispose();try{await read;}catch{ /* Preserve the primary assertion/operation error. */ }
        }
    }
    [WindowsArchiveFact]
    public async Task SignatureRejectionIsNotReplacedByATemporaryCleanupSharingError()
    {
        using var f=new Fixture();using var feed=new Feed(f){DelaySignature=true,BadSignature=true};using var key=RSA.Create();key.ImportParameters(f.PublicKey);using var fetch=Create(f,feed,key);
        var scope=new object();LeaseReadScope.Value=scope;var read=fetch.GetAsync(f.Id,CancellationToken.None);await feed.SignatureStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        string staged=Assert.Single(Directory.GetDirectories(Path.Combine(f.Root,"History","Pending")));
        using var lease=DirectoryReadLease(staged);int conflicts=0;
        EventHandler<FirstChanceExceptionEventArgs> observe=(_,e)=>
        {
            if(!IsDirectorySharingError(e.Exception,scope))return;
            Interlocked.Increment(ref conflicts);lease.Dispose();
        };
        AppDomain.CurrentDomain.FirstChanceException+=observe;
        try
        {
            feed.ReleaseSignature.TrySetResult();await Assert.ThrowsAsync<InvalidDataException>(()=>read);
            Assert.True(conflicts>0);Assert.False(Directory.Exists(Path.Combine(f.Root,"History",f.Id)));
            Assert.Empty(Directory.GetDirectories(Path.Combine(f.Root,"History","Pending")));
        }
        finally{AppDomain.CurrentDomain.FirstChanceException-=observe;lease.Dispose();LeaseReadScope.Value=null;}
    }
    [WindowsArchiveFact]
    public async Task CancellationWhilePromotionWaitsForADirectoryLeaseNeverCommits()
    {
        using var f=new Fixture();using var feed=new Feed(f){DelayPayload=true};using var key=RSA.Create();key.ImportParameters(f.PublicKey);using var fetch=Create(f,feed,key);using var cancel=new CancellationTokenSource();
        var scope=new object();LeaseReadScope.Value=scope;var read=fetch.GetAsync(f.Id,cancel.Token);await feed.PayloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        string staged=Assert.Single(Directory.GetDirectories(Path.Combine(f.Root,"History","Pending")));
        using var lease=DirectoryReadLease(staged);var blocked=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<FirstChanceExceptionEventArgs> observe=(_,e)=>{if(IsDirectorySharingError(e.Exception,scope)){cancel.Cancel();lease.Dispose();blocked.TrySetResult();}};
        AppDomain.CurrentDomain.FirstChanceException+=observe;
        try
        {
            feed.ReleasePayload.TrySetResult();await blocked.Task.WaitAsync(TimeSpan.FromSeconds(10));cancel.Cancel();lease.Dispose();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>read);Assert.False(Directory.Exists(Path.Combine(f.Root,"History",f.Id)));
            Assert.Empty(Directory.GetDirectories(Path.Combine(f.Root,"History","Pending")));
        }
        finally{AppDomain.CurrentDomain.FirstChanceException-=observe;lease.Dispose();LeaseReadScope.Value=null;}
    }
    private sealed class WindowsArchiveFactAttribute:FactAttribute
    {
        public WindowsArchiveFactAttribute(){if(!OperatingSystem.IsWindows())Skip="Windows directory sharing semantics required.";}
    }
    [DllImport("kernel32.dll",EntryPoint="CreateFileW",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern SafeFileHandle OpenDirectory(string path,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
    private static SafeFileHandle DirectoryReadLease(string path)
    {
        string native=Path.GetFullPath(path);
        if(!native.StartsWith(@"\\?\",StringComparison.Ordinal))native=@"\\?\"+native;
        var handle=OpenDirectory(native,0x80000000,3,IntPtr.Zero,3,0x02000000,IntPtr.Zero);
        Assert.False(handle.IsInvalid,"Cannot acquire the test directory lease: "+Marshal.GetLastWin32Error());return handle;
    }
    private static readonly AsyncLocal<object?> LeaseReadScope=new();
    private static bool IsDirectorySharingError(Exception error,object scope)
    {
        int code=error.HResult&0xffff;
        // Windows MoveDirectory can omit the path; the unique GetAsync execution context owns this lease.
        return ReferenceEquals(LeaseReadScope.Value,scope)&&(error is IOException or UnauthorizedAccessException)&&(code is 5 or 32 or 33);
    }
    private static ReplayArchiveFetch Create(Fixture f,Feed feed,RSA key)=>new(Path.Combine(f.Root,"History"),feed.Manifest,key,f.Baseline,true);

    private sealed class Feed:IDisposable
    {
        private readonly TcpListener listener=new(IPAddress.Loopback,0);private readonly CancellationTokenSource stop=new();private readonly Task loop;private readonly Fixture source;
        private readonly ConcurrentBag<Task> requests=new();
        internal readonly TaskCompletionSource PayloadStarted=new(TaskCreationOptions.RunContinuationsAsynchronously),ReleasePayload=new(TaskCreationOptions.RunContinuationsAsynchronously),
            SignatureStarted=new(TaskCreationOptions.RunContinuationsAsynchronously),ReleaseSignature=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Hits,TrapHits;internal bool Redirect,BadSignature,BadPayload,DelayPayload,DelaySignature;
        internal string PlatformPrefix { get; init; } = "";
        internal Uri Manifest{get;}
        internal Uri? RedirectTarget;
        internal Feed(Fixture source)
        {
            this.source=source;listener.Start();int number=((IPEndPoint)listener.LocalEndpoint).Port;
            Manifest=new Uri("http://127.0.0.1:"+number+"/manifest.json");loop=Serve();
        }
        private async Task Serve()
        {
            try{while(!stop.IsCancellationRequested){var client=await listener.AcceptTcpClientAsync(stop.Token);requests.Add(Reply(client));}}
            catch(Exception e)when(stop.IsCancellationRequested&&(e is SocketException or ObjectDisposedException or OperationCanceledException)){}
        }
        private async Task Reply(TcpClient client)
        {
            using(client)
            try
            {
                using var stream=client.GetStream();using var reader=new StreamReader(stream,System.Text.Encoding.ASCII,false,1024,true);
                string? first=await reader.ReadLineAsync(stop.Token);if(first==null)return;
                while(!string.IsNullOrEmpty(await reader.ReadLineAsync(stop.Token))){}
                Interlocked.Increment(ref Hits);string path=new Uri(Manifest,first.Split(' ')[1]).AbsolutePath;
                int status=200;string location="";byte[] data=Array.Empty<byte>();
                string directory = PlatformPrefix + "/archives/" + source.Id + "/";
                if(path=="/trap"){Interlocked.Increment(ref TrapHits);status=500;}
                else if(!path.StartsWith(directory,StringComparison.Ordinal))status=404;
                else
                {
                    string name=path[directory.Length..];
                    if(Redirect&&name=="manifest.json"){status=302;location="Location: "+(RedirectTarget??new Uri(Manifest,"/trap")).AbsoluteUri+"\r\n";}
                    else
                    {
                        if(name=="manifest.sig"&&DelaySignature){SignatureStarted.TrySetResult();await ReleaseSignature.Task.WaitAsync(stop.Token);}
                        if(name.EndsWith("sample.bundle",StringComparison.Ordinal)&&DelayPayload){PayloadStarted.TrySetResult();await ReleasePayload.Task.WaitAsync(stop.Token);}
                        data=name=="manifest.json"||name=="manifest.sig"?await File.ReadAllBytesAsync(Path.Combine(source.Root,"releases/7",name),stop.Token):await File.ReadAllBytesAsync(Path.Combine(source.Payload,name),stop.Token);
                        if(BadSignature&&name=="manifest.sig")data=new byte[256];if(BadPayload&&name.EndsWith("sample.bundle",StringComparison.Ordinal))data=new byte[]{1,2,4};
                    }
                }
                byte[] header=System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 "+status+" Test\r\n"+location+"Content-Length: "+data.Length+"\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(header,stop.Token);await stream.WriteAsync(data,stop.Token);
            }
            catch(Exception e)when(e is IOException or SocketException or ObjectDisposedException or OperationCanceledException){}
        }
        public void Dispose(){stop.Cancel();ReleasePayload.TrySetResult();ReleaseSignature.TrySetResult();listener.Stop();loop.GetAwaiter().GetResult();Task.WhenAll(requests).GetAwaiter().GetResult();stop.Dispose();}
    }
}
