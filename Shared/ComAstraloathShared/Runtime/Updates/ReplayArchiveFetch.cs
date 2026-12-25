using System;
using System.Globalization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Shared.Updates
{
    // URLs come only from the boot-pinned origin. Battle records supply an opaque build ID.
    public sealed class ReplayArchiveFetch:IDisposable
    {
        private readonly string store;
        private readonly Uri origin;
        private readonly RSA key;
        private readonly PlayerBaseline baseline;
        private readonly HttpClient http;
        private readonly Func<string, long> availableBytes;
        private readonly int protocol,schema;
        private readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        private readonly SemaphoreSlim serial=new SemaphoreSlim(1,1);
        private bool disposed;

        public ReplayArchiveFetch(string archiveStore,Uri trustedManifestSource,RSA trustedKey,PlayerBaseline baseline,
            bool allowDevelopmentLoopback=false,int protocolVersion=1,int schemaVersion=3,Func<string, long> availableBytes=null)
        {
            if(trustedManifestSource==null||!trustedManifestSource.IsAbsoluteUri||!string.IsNullOrEmpty(trustedManifestSource.UserInfo)||
                !(trustedManifestSource.Scheme==Uri.UriSchemeHttps||allowDevelopmentLoopback&&trustedManifestSource.Scheme==Uri.UriSchemeHttp&&trustedManifestSource.IsLoopback))
                throw new InvalidDataException("Replay archives require the boot-pinned HTTPS origin.");
            key=trustedKey??throw new ArgumentNullException(nameof(trustedKey));
            if(key.KeySize<2048||baseline==null)throw new ArgumentException("Replay trust context is incomplete.");
            this.baseline=new PlayerBaseline{baselineId=baseline.baselineId,platform=baseline.platform,architecture=baseline.architecture};
            this.availableBytes=availableBytes;
            protocol=protocolVersion;schema=schemaVersion;store=Path.GetFullPath(archiveStore);
            // 同一次双端发布共享战斗归档 ID。只从母包固定的清单地址选择平台，旧地址继续使用站点根目录。
            string platformRoot = trustedManifestSource.AbsolutePath switch
            {
                "/Windows/manifest.json" => "/Windows/",
                "/AndroidEtc2/manifest.json" => "/AndroidEtc2/",
                "/AndroidAstc/manifest.json" => "/AndroidAstc/",
                _ => "/"
            };
            origin = new Uri(trustedManifestSource, platformRoot);
            http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=!origin.IsLoopback}){Timeout=TimeSpan.FromSeconds(20)};
        }

        public async Task<ReplayArchiveInfo> GetAsync(string archiveId,CancellationToken token)
        {
            ReplayArchiveCheck.RequireId(archiveId);if(disposed)throw new ObjectDisposedException(nameof(ReplayArchiveFetch));
            using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(token,lifetime.Token))
            {
                deadline.CancelAfter(TimeSpan.FromMinutes(30));token=deadline.Token;
                await serial.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    RequirePath(store);Directory.CreateDirectory(store);
                    using(var lease=await LockAsync(Path.Combine(store,archiveId+".lock"),token).ConfigureAwait(false))
                    {
                        string target=Path.Combine(store,archiveId);
                        var cached=ReadCached(target,archiveId,token);if(cached!=null)return cached;
                        string pending=Path.Combine(store,"Pending");RequirePath(pending);Directory.CreateDirectory(pending);
                        string staged=Path.GetFullPath(Path.Combine(pending,Guid.NewGuid().ToString("N")));
                        try
                        {
                            Directory.CreateDirectory(staged);
                            var updater=new ContentUpdater(staged,http,key,protocol,schema,
                                availableBytes==null?null:()=>availableBytes(staged));
                            string prefix="archives/"+archiveId+"/";
                            var installed=await updater.InstallAsync(new Uri(origin,prefix+"manifest.json"),new Uri(origin,prefix+"manifest.sig"),token,
                                (candidate,ct)=>{ReplayArchiveCheck.ReadHistoricalVerified(candidate,archiveId,baseline,ct);return Task.CompletedTask;}).ConfigureAwait(false);
                            if(installed==null)throw new InvalidDataException("Replay archive did not install.");
                            var verified=ReplayArchiveCheck.ReadHistoricalVerified(installed,archiveId,baseline,token);
                            token.ThrowIfCancellationRequested();
                            if(Directory.Exists(target))
                            {
                                RequirePath(target);string quarantine=Path.Combine(store,"Quarantine");RequirePath(quarantine);Directory.CreateDirectory(quarantine);
                                string isolated=Path.Combine(quarantine,Guid.NewGuid().ToString("N"));
                                await RetryDirectoryAsync(()=>{RequirePath(target);RequirePath(isolated);Directory.Move(target,isolated);},token).ConfigureAwait(false);
                            }
                            await RetryDirectoryAsync(()=>{RequirePath(staged);RequirePath(target);Directory.Move(staged,target);},token).ConfigureAwait(false);
                            return new ReplayArchiveInfo(verified.ArchiveId,verified.BaselineId,verified.PackageVersion,
                                Path.Combine(target,"releases",installed.Version.ToString(CultureInfo.InvariantCulture),"files","yooasset",ReplayArchiveInfo.PackageName),verified.ManifestHash,store);
                        }
                        finally{await RemoveStagedAsync(staged,pending).ConfigureAwait(false);}
                    }
                }
                finally{serial.Release();}
            }
        }

        private ReplayArchiveInfo ReadCached(string path,string id,CancellationToken token)
        {
            RequirePath(path);if(!Directory.Exists(path))return null;ContentRelease release;
            try{release=new ContentUpdater(path,http,key,protocol,schema).GetActiveRelease(token);}
            catch(IOException){return null;}
            if(release==null)return null;
            var verified=ReplayArchiveCheck.ReadHistoricalVerified(release,id,baseline,token);
            return new ReplayArchiveInfo(verified.ArchiveId,verified.BaselineId,verified.PackageVersion,verified.DirectoryPath,verified.ManifestHash,store);
        }
        private async Task<FileStream> LockAsync(string path,CancellationToken token)
        {
            while(true)
            {
                token.ThrowIfCancellationRequested();RequirePath(path);
                try{return new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
                catch(IOException){await Task.Delay(100,token).ConfigureAwait(false);}
            }
        }
        private Task RemoveStagedAsync(string path,string parent)
        {
            if(Path.GetDirectoryName(Path.GetFullPath(path))!=Path.GetFullPath(parent)||!Guid.TryParseExact(Path.GetFileName(path),"N",out _))throw new InvalidDataException("Archive cleanup escaped its staging scope.");
            return RetryDirectoryAsync(()=>{RequirePath(path);if(Directory.Exists(path)){ContentPathGuard.CheckTree(store,path);Directory.Delete(path,true);}},CancellationToken.None);
        }
        // Same bounded Windows sharing-error policy as rollback. Forward commits remain cancellable;
        // cleanup outlives caller cancellation so a cancelled download does not strand its staging tree.
        private static async Task RetryDirectoryAsync(Action operation,CancellationToken token)
        {
            var elapsed=Stopwatch.StartNew();
            while(true)
            {
                token.ThrowIfCancellationRequested();
                try{operation();return;}
                catch(Exception error)when(IsTemporaryWindowsSharingError(error))
                {
                    token.ThrowIfCancellationRequested();double remaining=1000d-elapsed.Elapsed.TotalMilliseconds;
                    if(remaining<=0d)throw;
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(50d,remaining)),token).ConfigureAwait(false);
                }
            }
        }
        private static bool IsTemporaryWindowsSharingError(Exception error)
        {
            if(!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)||!(error is IOException||error is UnauthorizedAccessException))return false;
            int code=error.HResult&0xffff;return code==5||code==32||code==33;
        }
        private void RequirePath(string path)=>ContentPathGuard.Check(store,path);
        public void Dispose(){if(disposed)return;disposed=true;lifetime.Cancel();http.Dispose();}
    }
}
