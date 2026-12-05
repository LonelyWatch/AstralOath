using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using AstralOath.Shared.Updates;
using Xunit;

namespace AstralOath.Server.Tests;

public sealed class StateFileTests
{
    [Fact]
    public void First1175RetriesTheSameRealPairAndPublishesNewBytes()
    {
        using var files=new StateFiles();int calls=0;
        Action<string,string> io=(source,destination)=>
        {
            Assert.Equal(files.Source,source);Assert.Equal(files.Destination,destination);
            if(++calls==1)throw Failure(1175);
            File.Replace(source,destination,null);
        };
        if(!OperatingSystem.IsWindows()){Assert.Throws<IOException>(()=>Replace(files,default,io));Assert.Equal(1,calls);return;}
        Replace(files,default,io);
        Assert.InRange(calls,2,11);Assert.False(File.Exists(files.Source));
        Assert.Equal("new9",File.ReadAllText(files.Destination));
    }

    [Fact]
    public void Persistent1175IsBoundedAndPreservesBothOriginalFiles()
    {
        using var files=new StateFiles();int calls=0;var watch=Stopwatch.StartNew();
        var failure=Failure(1175);
        Assert.Same(failure,Assert.Throws<IOException>(()=>Replace(files,default,(_,_)=>{calls++;throw failure;})));
        Assert.InRange(calls,OperatingSystem.IsWindows()?2:1,11);
        if(OperatingSystem.IsWindows())Assert.InRange(watch.ElapsedMilliseconds,800,2500);
        files.AssertOriginals();
    }

    [Fact]
    public void CancellationWhileWaitingDoesNotPublishOrConsumeEitherFile()
    {
        using var files=new StateFiles();using var stop=new CancellationTokenSource();
        using var finish=new CancellationTokenSource();using var ready=new ManualResetEventSlim();
        using var firstIo=new ManualResetEventSlim();object ordering=new();
        int calls=0,callsWhenCancelled=-1,callsAfterCancellation=0;bool cancellationPublished=false;
        Action<string,string> io=(_,_)=>
        {
            lock(ordering){calls++;if(cancellationPublished)callsAfterCancellation++;}
            firstIo.Set();throw Failure(1175);
        };
        if(!OperatingSystem.IsWindows()){Assert.Throws<IOException>(()=>Replace(files,stop.Token,io));files.AssertOriginals();return;}
        Exception? cancellationError=null;var replacingThread=Thread.CurrentThread;
        // Cancellation must not depend on Timer/ThreadPool dispatch within the first100ms.
        var canceller=new Thread(()=>
        {
            try
            {
                ready.Set();
                if(!firstIo.Wait(TimeSpan.FromSeconds(5),finish.Token))throw new TimeoutException("No first replacement attempt.");
                var waiting=Stopwatch.StartNew();
                while((replacingThread.ThreadState&System.Threading.ThreadState.WaitSleepJoin)==0)
                {
                    finish.Token.ThrowIfCancellationRequested();
                    if(waiting.Elapsed>TimeSpan.FromSeconds(5))throw new TimeoutException("No managed retry wait observed.");
                    Thread.Yield();
                }
                lock(ordering)
                {
                    // Cleanup Join is not a product retry wait and cannot trigger cancellation.
                    finish.Token.ThrowIfCancellationRequested();
                    callsWhenCancelled=calls;stop.Cancel();cancellationPublished=true;
                }
            }
            catch(OperationCanceledException)when(finish.IsCancellationRequested) { }
            catch(Exception error){cancellationError=error;}
        }){IsBackground=true};
        canceller.Start();
        try
        {
            Assert.True(ready.Wait(TimeSpan.FromSeconds(5)),"The independent canceller must be ready before replacement starts.");
            Assert.Throws<OperationCanceledException>(()=>Replace(files,stop.Token,io));
        }
        finally
        {
            finish.Cancel();firstIo.Set();
            Assert.True(canceller.Join(TimeSpan.FromSeconds(5)),"The canceller must finish before its fixture is deleted.");
        }
        Assert.Null(cancellationError);Assert.True(cancellationPublished&&stop.IsCancellationRequested);
        Assert.True(callsWhenCancelled>=1,"Cancellation is ordered after an injected1175, not before the operation.");
        Assert.Equal(0,callsAfterCancellation);Assert.Equal(callsWhenCancelled,calls);files.AssertOriginals();
    }

    [Fact]
    public void PreCancellationDoesNotStartAnIoAttempt()
    {
        using var files=new StateFiles();using var stop=new CancellationTokenSource();stop.Cancel();int calls=0;
        Assert.Throws<OperationCanceledException>(()=>Replace(files,stop.Token,(_,_)=>calls++));
        Assert.Equal(0,calls);files.AssertOriginals();
    }

    [Theory]
    [InlineData(true)][InlineData(false)]
    public void ChangedBytesAfter1175AreNeverRetried(bool sourceChanged)
    {
        using var files=new StateFiles();int calls=0;
        Action<string,string> io=(source,destination)=>{calls++;File.WriteAllText(sourceChanged?source:destination,"evil");throw Failure(1175);};
        if(!OperatingSystem.IsWindows())Assert.Throws<IOException>(()=>Replace(files,default,io));
        else Assert.Throws<InvalidDataException>(()=>Replace(files,default,io));
        Assert.Equal(1,calls);
        Assert.Equal(sourceChanged?"evil":"new9",File.ReadAllText(files.Source));
        Assert.Equal(sourceChanged?"old7":"evil",File.ReadAllText(files.Destination));
    }

    [Theory]
    [InlineData(true)][InlineData(false)]
    public void MissingOriginalNameAfter1175IsNeverRetried(bool sourceMoved)
    {
        using var files=new StateFiles();int calls=0;string moved=files.Destination+".retained";
        Action<string,string> io=(source,destination)=>{calls++;File.Move(sourceMoved?source:destination,moved);throw Failure(1175);};
        if(!OperatingSystem.IsWindows())Assert.Throws<IOException>(()=>Replace(files,default,io));
        else Assert.Throws<InvalidDataException>(()=>Replace(files,default,io));
        Assert.Equal(1,calls);Assert.Equal(sourceMoved?"new9":"old7",File.ReadAllText(moved));
    }

    [Fact]
    public void ChangedBytesDuringTheRetryWaitAreNotOverwritten()
    {
        if(!OperatingSystem.IsWindows())return;
        using var files=new StateFiles();using var stop=new CancellationTokenSource();
        using var ready=new ManualResetEventSlim();using var firstFailure=new ManualResetEventSlim();
        object ordering=new();int calls=0,callsWhenChanged=-1,callsAfterChange=0;bool changed=false;
        Exception? writerError=null;var replacingThread=Thread.CurrentThread;
        // A dedicated, ready worker cannot be delayed behind the test runner's ThreadPool work.
        // The IO seam does not expose "begin retry wait", so observe that managed wait rather
        // than assuming a 25ms task must run before the first 100ms interval expires.
        var writer=new Thread(()=>
        {
            try
            {
                ready.Set();
                if(!firstFailure.Wait(TimeSpan.FromSeconds(5),stop.Token))throw new TimeoutException("No first replacement attempt.");
                var waiting=Stopwatch.StartNew();
                while((replacingThread.ThreadState&System.Threading.ThreadState.WaitSleepJoin)==0)
                {
                    stop.Token.ThrowIfCancellationRequested();
                    if(waiting.Elapsed>TimeSpan.FromSeconds(5))throw new TimeoutException("No managed retry wait observed.");
                    Thread.Yield();
                }
                lock(ordering)
                {
                    // Never mistake the test's cleanup Join for the product's retry wait.
                    stop.Token.ThrowIfCancellationRequested();
                    File.WriteAllText(files.Destination,"evil");
                    callsWhenChanged=calls;changed=true;
                }
            }
            catch(OperationCanceledException)when(stop.IsCancellationRequested) { }
            catch(Exception error){writerError=error;}
        }){IsBackground=true};
        Action<string,string> io=(_,_)=>
        {
            lock(ordering){calls++;if(changed)callsAfterChange++;}
            firstFailure.Set();throw Failure(1175);
        };
        writer.Start();
        try
        {
            Assert.True(ready.Wait(TimeSpan.FromSeconds(5)),"The independent writer must be ready before replacement starts.");
            Assert.Throws<InvalidDataException>(()=>Replace(files,default,io));
        }
        finally
        {
            stop.Cancel();firstFailure.Set();
            Assert.True(writer.Join(TimeSpan.FromSeconds(5)),"The only writer must finish before its fixture is deleted.");
        }
        Assert.Null(writerError);Assert.True(changed,"The original retrying operation must observe an actual external write.");
        Assert.True(callsWhenChanged>=1,"The write is ordered after an injected1175, not before the operation.");
        Assert.Equal(0,callsAfterChange);Assert.Equal(callsWhenChanged,calls);
        Assert.Equal("evil",File.ReadAllText(files.Destination));
        Assert.Equal("new9",File.ReadAllText(files.Source));
    }

    [Theory]
    [InlineData(1176)][InlineData(1177)][InlineData(5)][InlineData(32)][InlineData(33)]
    public void OtherIoFailuresAreNotRetried(int code)
    {
        using var files=new StateFiles();int calls=0;var error=Failure(code);
        Assert.Same(error,Assert.Throws<IOException>(()=>Replace(files,default,(_,_)=>{calls++;throw error;})));
        Assert.Equal(1,calls);files.AssertOriginals();
    }

    [Fact]
    public void StateSizeLimitFailsWithoutCallingTheReplacement()
    {
        using var files=new StateFiles();File.WriteAllBytes(files.Source,new byte[1024*1024+1]);int calls=0;
        Assert.Throws<InvalidDataException>(()=>Replace(files,default,(_,_)=>calls++));
        Assert.Equal(0,calls);Assert.Equal("old7",File.ReadAllText(files.Destination));
        Assert.Equal(1024*1024+1,new FileInfo(files.Source).Length);
    }

    private static IOException Failure(int code)=>new("Injected state replacement error",unchecked((int)0x80070000)|code);
    private static void Replace(StateFiles files,CancellationToken token,Action<string,string> io)
    {
        var type=typeof(ContentUpdater).Assembly.GetType("AstralOath.Shared.Updates.StateFileReplace");
        Assert.NotNull(type);var method=type.GetMethod("Replace",BindingFlags.Static|BindingFlags.NonPublic);
        Assert.NotNull(method);
        try{method.Invoke(null,new object[]{files.Source,files.Destination,token,io});}
        catch(TargetInvocationException error)when(error.InnerException!=null){ExceptionDispatchInfo.Capture(error.InnerException).Throw();}
    }

    private sealed class StateFiles:IDisposable
    {
        private readonly string root;
        public string Source {get;}
        public string Destination {get;}
        public StateFiles()
        {
            string repo=AppContext.BaseDirectory;
            while(!File.Exists(Path.Combine(repo,"Tools/ProjectEnvironment.ps1")))repo=Directory.GetParent(repo)?.FullName??throw new DirectoryNotFoundException("Project root not found.");
            root=Path.GetFullPath(Path.Combine(repo,".artifacts/battle-record-review/StateReplaceTests",Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(root);Source=Path.Combine(root,"State.pending");Destination=Path.Combine(root,"State");
            File.WriteAllText(Source,"new9");File.WriteAllText(Destination,"old7");
        }
        public void AssertOriginals(){Assert.Equal("new9",File.ReadAllText(Source));Assert.Equal("old7",File.ReadAllText(Destination));}
        public void Dispose(){Directory.Delete(root,true);}
    }
}
