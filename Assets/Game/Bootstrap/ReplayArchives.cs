using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using AstralOath.Shared.Updates;
using UnityEngine;

namespace AstralOath.Client.Bootstrap
{
    // The startup owner injects its pinned key and mother identity. This never activates old code.
    public sealed class ReplayArchives : IReplayArchives,IDisposable
    {
        private readonly YooAssetService current;
        private readonly CurrentPresentation presentation;
        private readonly PlayerBaseline baseline;
        private readonly string store,cache;
        private readonly RSA rsa;
        private readonly HttpClient http=new HttpClient();
        private readonly ContentUpdater updater;
        private readonly ReplayArchiveFetch remote;
        private readonly int protocol,schema;
        private readonly Dictionary<string,long> hints=new Dictionary<string,long>(StringComparer.Ordinal);
        private readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
        private readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        private Lease active;
        private bool disposed;
        public Task Cleanup {get;private set;}=Task.CompletedTask;

        public ReplayArchives(YooAssetService current,CurrentPresentation presentation,string storePath,
            PlayerBaseline baseline,RSAParameters publicKey,string cacheRoot,int protocolVersion=1,int schemaVersion=3,Uri trustedManifestSource=null)
        {
            this.current=current??throw new ArgumentNullException(nameof(current));
            this.presentation=presentation??throw new ArgumentNullException(nameof(presentation));
            if(baseline==null)throw new ArgumentNullException(nameof(baseline));
            this.baseline=new PlayerBaseline{baselineId=baseline.baselineId,platform=baseline.platform,architecture=baseline.architecture};
            store=Path.GetFullPath(storePath);cache=Path.GetFullPath(cacheRoot);protocol=protocolVersion;schema=schemaVersion;
            rsa=RSA.Create();rsa.ImportParameters(new RSAParameters{Modulus=publicKey.Modulus,Exponent=publicKey.Exponent});
            updater=new ContentUpdater(store,http,rsa,protocol,schema);
            if(trustedManifestSource!=null)remote=new ReplayArchiveFetch(Path.Combine(cache,"Archives"),trustedManifestSource,rsa,this.baseline,Debug.isDebugBuild,protocol,schema);
            string releases=Path.Combine(store,"releases");
            if(!Directory.Exists(releases))return;
            RejectLink(releases);
            foreach(string directory in Directory.EnumerateDirectories(releases).Take(257))
            {
                if(hints.Count>=256)break;
                string name=Path.GetFileName(directory);
                if(!long.TryParse(name,NumberStyles.None,CultureInfo.InvariantCulture,out var version)||version<1)continue;
                try
                {
                    RejectLink(directory);string files=Path.Combine(directory,"files");RejectLink(files);
                    string id=ReplayArchiveCheck.ReadHint(Path.Combine(files,ReplayArchiveCheck.IdentityFile));
                    hints[id]=version; // A bounded hint only; Open always verifies the signed release afresh.
                }
                catch(Exception error)when(error is IOException or UnauthorizedAccessException or System.Runtime.Serialization.SerializationException){}
            }
        }

        public bool CanOpen(string archiveId)
        {
            if(disposed)return false;
            try{ReplayArchiveCheck.RequireId(archiveId);}catch(InvalidDataException){return false;}
            return archiveId==presentation.ArchiveId||hints.ContainsKey(archiveId)||remote!=null;
        }

        public async Task<IReplayArchiveLease> OpenAsync(string archiveId,CancellationToken token)
        {
            ReplayArchiveCheck.RequireId(archiveId);
            if(disposed)throw new ObjectDisposedException(nameof(ReplayArchives));
            if(!CanOpen(archiveId))throw new InvalidDataException("Replay archive is not installed.");
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token,lifetime.Token);deadline.CancelAfter(TimeSpan.FromMinutes(remote==null?2:30));
            if(!await gate.WaitAsync(0,deadline.Token))throw new InvalidOperationException("Another replay archive is already owned.");
            string directory=null;YooAssetService assets=null;
            try
            {
                if(archiveId==presentation.ArchiveId)
                    return active=new Lease(archiveId,current,null,null,DeleteOwned,Release);
                ReplayArchiveInfo info;
                if(hints.TryGetValue(archiveId,out var version))
                {
                    try{info=await Task.Run(()=>ReplayArchiveCheck.Read(updater,version,archiveId,baseline,deadline.Token),deadline.Token);}
                    catch(IOException)when(remote!=null){info=await remote.GetAsync(archiveId,deadline.Token);}
                }
                else info=await remote.GetAsync(archiveId,deadline.Token);
                directory=await Task.Run(()=>Stage(info,deadline.Token),deadline.Token);
                var packageRoot=Path.Combine(directory,ReplayArchiveInfo.PackageName);
                assets=YooAssetService.CreateArchive(current);await assets.InitializeAsync(deadline.Token,packageRoot);
                // Read the historical code manifest as data, never prepare/load its assemblies.
                using(var verify=new BindingScope(deadline.Token))
                {
                    var metadata=await assets.LoadAsync<TextAsset>(HotUpdateCodeLoader.ManifestAddress,verify);
                    HotUpdateManifest.Parse(metadata.bytes).Validate(baseline.baselineId,baseline.platform,baseline.architecture);
                }
                deadline.Token.ThrowIfCancellationRequested();
                return active=new Lease(archiveId,assets,assets,directory,DeleteOwned,Release);
            }
            catch
            {
                try{if(assets!=null)await assets.CloseAsync().ConfigureAwait(false);}
                finally{if(directory!=null)DeleteOwned(directory);gate.Release();}
                throw;
            }
        }

        private string Stage(ReplayArchiveInfo info,CancellationToken token)
        {
            RejectAncestors(cache);Directory.CreateDirectory(cache);
            string directory=Path.GetFullPath(Path.Combine(cache,Guid.NewGuid().ToString("N")));
            RequireOwned(directory);Directory.CreateDirectory(directory);
            try
            {
                ReplayArchiveCopy.Copy(info,Path.Combine(directory,ReplayArchiveInfo.PackageName),rsa,token);
                return directory;
            }
            catch{DeleteOwned(directory);throw;}
        }
        private static void RejectLink(string path)
        {if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked archive paths are not allowed.");}
        private static void RejectAncestors(string path)
        {for(string p=path;!string.IsNullOrEmpty(p);p=Path.GetDirectoryName(p))if(Directory.Exists(p)||File.Exists(p))RejectLink(p);}
        private void RequireOwned(string directory)
        {
            string full=Path.GetFullPath(directory),parent=Path.GetDirectoryName(full);
            if(!string.Equals(parent,cache,StringComparison.OrdinalIgnoreCase)||!Guid.TryParseExact(Path.GetFileName(full),"N",out _))
                throw new InvalidDataException("Archive cleanup escaped its owned cache.");
        }
        private void DeleteOwned(string directory)
        {RequireOwned(directory);if(Directory.Exists(directory)){RejectAncestors(directory);Directory.Delete(directory,true);}}
        private void Release(){active=null;gate.Release();}
        public void Dispose()
        {
            if(disposed)return;disposed=true;lifetime.Cancel();remote?.Dispose();
            Cleanup=active?.CloseAsync()??Task.CompletedTask;
            _=Cleanup.ContinueWith(_=>{rsa.Dispose();http.Dispose();lifetime.Dispose();},TaskScheduler.Default);
        }

        private sealed class Lease:IReplayArchiveLease
        {
            public string ArchiveId{get;}
            public IAssetService Assets{get;}
            public ISceneAssetService Scenes{get;}
            private readonly YooAssetService owned;
            private readonly string directory;
            private readonly Action release;
            private readonly Action<string> delete;
            private Task cleanup;
            internal Lease(string id,YooAssetService assets,YooAssetService owned,string directory,Action<string> delete,Action release)
            {ArchiveId=id;Assets=assets;Scenes=assets;this.owned=owned;this.directory=directory;this.delete=delete;this.release=release;}
            public Task CloseAsync()=>cleanup??(cleanup=Close());
            private async Task Close()
            {
                try{if(owned!=null)await owned.CloseAsync().ConfigureAwait(false);}
                finally
                {
                    // The owner validates the exact generated directory again before deletion.
                    try{if(directory!=null)delete(directory);}finally{release();}
                }
            }
        }
    }
}
