using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine.SceneManagement;
using YooAsset;

namespace AstralOath.Client.Bootstrap
{
    public sealed class YooAssetService : IAssetService, ISceneAssetService, IAssetCleanup, IDisposable
    {
        public const string PackageName = "Foundation";
        internal string PackageVersion { get; private set; }
        private readonly ResourcePackage package;
        private readonly string packageId;
        private readonly bool ownsRuntime;
        private readonly YooAssetService runtimeOwner;
        private readonly TaskCompletionSource<bool> runtimeStopped=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> closing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly HashSet<Task> cancelledLoads = new HashSet<Task>();
        private readonly Dictionary<ILoadedScene, Task> sceneRollbacks = new Dictionary<ILoadedScene, Task>();
        private Task resourceCleanup;
        private AsyncOperationBase packageUnload;
#if UNITY_EDITOR
        private bool editorSimulate;
        private UnityEngine.AsyncOperation resourceUnload;
#endif
        private bool disposed;
        private Task cleanup;
        private AsyncOperationBase initialization;

        public YooAssetService(string packageName = PackageName)
        {
            if (YooAssets.Initialized)
                throw new InvalidOperationException("YooAsset already has an owner.");
            if (string.IsNullOrWhiteSpace(packageName)) throw new ArgumentException("Package name is required.", nameof(packageName));
            packageId = packageName;
            ownsRuntime = true;
            runtimeOwner=this;
            YooAssets.Initialize();
            package = YooAssets.CreatePackage(packageId);
        }

        private YooAssetService(YooAssetService owner)
        {
            if(owner==null||!owner.ownsRuntime||owner.disposed||!YooAssets.Initialized||YooAssets.ContainsPackage("ReplayArchive"))
                throw new InvalidOperationException("Replay package requires an active owner and no other archive lease.");
            packageId="ReplayArchive";ownsRuntime=false;runtimeOwner=owner;package=YooAssets.CreatePackage(packageId);
        }
        internal static YooAssetService CreateArchive(YooAssetService owner)=>new YooAssetService(owner);

        public async Task InitializeAsync(CancellationToken token, string verifiedPackageRoot)
        {
            using var deadline = WithDeadline(token);
            InitializeParameters parameters;
            if (verifiedPackageRoot != null)
            {
                var files = FileSystemParameters.CreateDefaultBuildinFileSystemParameters(packageRoot: verifiedPackageRoot);
                files.AddParameter(FileSystemParametersDefine.DISABLE_CATALOG_FILE, true);
                parameters = new OfflinePlayModeParameters
                {
                    BuildinFileSystemParameters = files,
                    AutoUnloadBundleWhenUnused = true
                };
            }
            else
            {
#if UNITY_EDITOR
                var build = EditorSimulateModeHelper.SimulateBuild(packageId);
                parameters = new EditorSimulateModeParameters
                {
                    EditorFileSystemParameters = FileSystemParameters.CreateDefaultEditorFileSystemParameters(build.PackageRootDirectory),
                    AutoUnloadBundleWhenUnused = true
                };
#else
                parameters = new OfflinePlayModeParameters
                {
                    BuildinFileSystemParameters = FileSystemParameters.CreateDefaultBuildinFileSystemParameters(),
                    AutoUnloadBundleWhenUnused = true
                };
#endif
            }

#if UNITY_EDITOR
            editorSimulate = parameters is EditorSimulateModeParameters;
#endif
            initialization=package.InitializeAsync(parameters);
            await WaitAsync(initialization, deadline.Token);
            var version = package.RequestPackageVersionAsync(timeout: 15);
            await WaitAsync(version, deadline.Token);
            await WaitAsync(package.UpdatePackageManifestAsync(version.PackageVersion, 15), deadline.Token);
            PackageVersion = version.PackageVersion;
            if (ownsRuntime && packageId == PackageName) UiAudioPlayback.AcquireClipLease = RetainUiClip;
        }

        private Action RetainUiClip(UnityEngine.AudioClip clip)
        {
            string address = UiAudioPlayback.ClipAddress(SourceAssetKey.Of(clip));
            if (!package.CheckLocationValid(address)) return null; // Runtime clips and built-in entry sounds can have no package entry.
            if (package.IsNeedDownloadFromRemote(address))
                throw new InvalidOperationException("UI audio was not prepared locally: " + address);
            var handle = package.LoadAssetSync<UnityEngine.AudioClip>(address);
            if (handle.Status != EOperationStatus.Succeed)
            {
                string error = handle.LastError;
                handle.Release();
                throw new InvalidOperationException($"Cannot retain UI audio {address}: {error}");
            }
            if (handle.AssetObject == clip) return () => { if (handle.IsValid) handle.Release(); };
            // A Resources clip can share its name with a packaged clip, e.g. the startup confirm button.
            handle.Release();
            return null;
        }

        public async Task<T> LoadAsync<T>(string address, BindingScope scope) where T : UnityEngine.Object
        {
            if(disposed)throw new ObjectDisposedException(nameof(YooAssetService));
            using var deadline = WithDeadline(scope.Token);
            deadline.Token.ThrowIfCancellationRequested();
            await WaitForCleanupAsync(deadline.Token);
            if (!package.CheckLocationValid(address))
                throw new InvalidOperationException($"YooAsset {address}: The location is invalid : {address}");
            var handle = package.LoadAssetAsync<T>(address);
            try
            {
                while (handle.IsValid && !handle.IsDone)
                {
                    deadline.Token.ThrowIfCancellationRequested();
                    await Task.Yield();
                }

                deadline.Token.ThrowIfCancellationRequested();
                if (handle.Status != EOperationStatus.Succeed || !(handle.AssetObject is T asset))
                    throw new InvalidOperationException($"YooAsset {address}: {handle.LastError}");
                scope.Add(handle.Release);
                return asset;
            }
            catch
            {
                if (handle.IsValid)
                {
                    // Releasing during IsLoading cannot unload the bundle yet. Keep
                    // the SDK completion task, rather than a released/invalid handle.
                    Task completion = handle.IsDone ? null : handle.Task;
                    handle.Release();
                    if (completion != null && cancelledLoads.Add(completion))
                        _ = DrainCancelledLoadAsync(completion);
                }
                throw;
            }
        }

        private async Task DrainCancelledLoadAsync(Task completion)
        {
            try
            {
                // The caller's twenty-second deadline has ended. The native load
                // itself is not cancellable; its completion or this owner's close
                // now owns cleanup, without keeping a caller BindingScope alive.
                if (await Task.WhenAny(completion, closing.Task, runtimeOwner.closing.Task) != completion || disposed || runtimeOwner.disposed)
                    return;
                await completion;
                if (disposed || runtimeOwner.disposed) return;
                using var deadline = WithDeadline(CancellationToken.None);
                await WaitAsync(package.UnloadUnusedAssetsAsync(), deadline.Token);
            }
            catch (Exception error)
            {
                if (!disposed && !runtimeOwner.disposed) UnityEngine.Debug.LogException(error);
            }
            finally { cancelledLoads.Remove(completion); }
        }

        public Task CleanupAsync()
        {
            if (resourceCleanup != null && !resourceCleanup.IsCompleted) return resourceCleanup;
            if (disposed || runtimeOwner.disposed) return Task.CompletedTask;
            return resourceCleanup = CleanupResourcesAsync();
        }

        private async Task CleanupResourcesAsync()
        {
            // Give scope-cancelled LoadAsync continuations one main-thread pump
            // to register their late loads before examining this owner's set.
            await Task.Yield();
            using var deadline = WithDeadline(CancellationToken.None);
            while (sceneRollbacks.Count != 0)
            {
                if (disposed || runtimeOwner.disposed) return;
                using var pending = sceneRollbacks.Keys.GetEnumerator();
                pending.MoveNext();
                await RollbackSceneAsync(pending.Current);
            }
            while (cancelledLoads.Count != 0)
            {
                if (disposed || runtimeOwner.disposed) return;
                deadline.Token.ThrowIfCancellationRequested();
                await Task.Yield();
            }
            if (disposed || runtimeOwner.disposed) return;
            // Retain a timed-out operation so an explicit retry joins it.
            if (packageUnload == null) packageUnload = package.UnloadUnusedAssetsAsync();
            try { await WaitAsync(packageUnload, deadline.Token); }
            catch (Exception) when (disposed || runtimeOwner.disposed)
            { packageUnload = null; return; } // Destroy owns this package; no native unused has started.
            packageUnload = null;
            if (disposed || runtimeOwner.disposed) return;
#if UNITY_EDITOR
            // Editor Offline/ReplayArchive uses real bundles, not AssetDatabase.
            if (editorSimulate)
            {
                if (resourceUnload == null) resourceUnload = UnityEngine.Resources.UnloadUnusedAssets();
                // Native unused is not cancellable. Retain it and do not report
                // completion, admit a new scene, or start another pass early.
                while (!resourceUnload.isDone) await Task.Yield();
                resourceUnload = null;
            }
#endif
        }

        private async Task WaitForCleanupAsync(CancellationToken token)
        {
            if (disposed || runtimeOwner.disposed) throw new ObjectDisposedException(nameof(YooAssetService));
            var pending = resourceCleanup;
            if (pending == null) return;
            while (!pending.IsCompleted)
            {
                token.ThrowIfCancellationRequested();
                if (disposed || runtimeOwner.disposed) throw new ObjectDisposedException(nameof(YooAssetService));
                await Task.Yield();
            }
            await pending;
            token.ThrowIfCancellationRequested();
            if (disposed || runtimeOwner.disposed) throw new ObjectDisposedException(nameof(YooAssetService));
        }

        public async Task<ILoadedScene> LoadAdditiveAsync(string address, CancellationToken token)
        {
            if(disposed)throw new ObjectDisposedException(nameof(YooAssetService));
            using var deadline = WithDeadline(token);
            deadline.Token.ThrowIfCancellationRequested();
            await WaitForCleanupAsync(deadline.Token);
            if (sceneRollbacks.Count != 0)
            {
                _ = CleanupAsync();
                await WaitForCleanupAsync(deadline.Token);
            }
            var handle = package.LoadSceneAsync(address, LoadSceneMode.Additive);
            // Unity cannot cancel a scene load in flight. Finish it before rolling back.
            while (handle.IsValid && !handle.IsDone)
                await Task.Yield();

            if (!handle.IsValid || handle.Status != EOperationStatus.Succeed)
            {
                string error = handle.IsValid ? handle.LastError : "invalid scene handle";
                if (handle.IsValid) handle.Release();
                deadline.Token.ThrowIfCancellationRequested();
                throw new InvalidOperationException($"YooAsset scene {address}: {error}");
            }

            var loaded = new LoadedScene(handle);
            if (deadline.IsCancellationRequested)
            {
                await RollbackSceneAsync(loaded);
                deadline.Token.ThrowIfCancellationRequested();
            }
            return loaded;
        }

        private Task RollbackSceneAsync(ILoadedScene loaded)
        {
            if (sceneRollbacks.TryGetValue(loaded, out var pending) && !pending.IsCompleted) return pending;
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            // Register before invoking native work, including synchronous failure.
            sceneRollbacks[loaded] = completion.Task;
            _ = FinishRollbackAsync(loaded, completion);
            return completion.Task;
        }

        private async Task FinishRollbackAsync(ILoadedScene loaded, TaskCompletionSource<bool> completion)
        {
            try
            {
                await loaded.UnloadAsync();
                sceneRollbacks.Remove(loaded);
                completion.TrySetResult(true);
            }
            catch (Exception error)
            {
                // The caller never received this scene lease. Retain it until an
                // explicit cleanup retry succeeds; never run unused passes first.
                completion.TrySetException(error);
            }
        }

        private sealed class LoadedScene : ILoadedScene
        {
            private readonly SceneHandle handle;
            public Scene Scene { get; }

            internal LoadedScene(SceneHandle handle)
            {
                this.handle = handle;
                Scene = handle.SceneObject;
            }

            public async Task UnloadAsync()
            {
                if (handle.IsValid)
                    await WaitAsync(handle.UnloadAsync(), CancellationToken.None);
            }
        }

        private static CancellationTokenSource WithDeadline(CancellationToken parent)
        {
            var source = CancellationTokenSource.CreateLinkedTokenSource(parent);
            source.CancelAfter(TimeSpan.FromSeconds(20));
            return source;
        }

        private static async Task WaitAsync(AsyncOperationBase operation, CancellationToken token)
        {
            while (!operation.IsDone)
            {
                token.ThrowIfCancellationRequested();
                await Task.Yield();
            }

            token.ThrowIfCancellationRequested();
            if (operation.Status != EOperationStatus.Succeed)
                throw new InvalidOperationException(operation.Error);
        }

        public void Dispose()
        {
            if (disposed)
                return;
            if(!ownsRuntime)
            {
                var task=CloseAsync();
                _=task.ContinueWith(done=>UnityEngine.Debug.LogException(done.Exception),TaskContinuationOptions.OnlyOnFaulted);
                return;
            }
            disposed = true;
            closing.TrySetResult(true);
            if (packageId == PackageName) UiAudioPlayback.AcquireClipLease = null;
            try{YooAssets.Destroy();}
            finally{runtimeStopped.TrySetResult(true);}
        }

        internal Task CloseAsync()
        {
            if(ownsRuntime){Dispose();return Task.CompletedTask;}
            if(cleanup!=null)return cleanup;
            disposed=true;closing.TrySetResult(true);return cleanup=CloseArchiveAsync();
        }
        private async Task CloseArchiveAsync()
        {
            if(runtimeOwner.disposed){await runtimeOwner.runtimeStopped.Task.ConfigureAwait(false);return;}
            if(!YooAssets.Initialized)return;
            var result=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            AsyncOperationBase operation=null;
            Action<AsyncOperationBase> initialized=null;
            Action<AsyncOperationBase> finished=done=>
            {
                // Runtime shutdown owns global unloading; complete only after its synchronous unload is finished.
                if(runtimeOwner.disposed)return;
                if(done.Status!=EOperationStatus.Succeed)result.TrySetException(new InvalidOperationException(done.Error));
                else if(!YooAssets.RemovePackage(package))result.TrySetException(new InvalidOperationException("Replay package did not release independently."));
                else result.TrySetResult(true);
            };
            void BeginDestroy()
            {
                if(runtimeOwner.disposed)return;
                operation=package.DestroyAsync();operation.Completed+=finished;
            }
            if(initialization!=null&&!initialization.IsDone)
            {
                initialized=_=>{initialization.Completed-=initialized;BeginDestroy();};
                initialization.Completed+=initialized;
            }
            else BeginDestroy();
            var completed=await Task.WhenAny(result.Task,runtimeOwner.runtimeStopped.Task).ConfigureAwait(false);
            if(initialized!=null)initialization.Completed-=initialized;
            if(operation!=null)operation.Completed-=finished;
            if(completed==result.Task)await result.Task.ConfigureAwait(false);
        }
    }
}
