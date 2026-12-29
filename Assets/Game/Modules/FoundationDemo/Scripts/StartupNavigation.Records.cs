using System;
using AstralOath.Client.CharacterPresentation;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation : IAppShutdown
    {
        private readonly GameObject arenaToastTemplate;

        // parent 为当前页面父节点，scope 控制页面生命周期。返回共用的 GameToastBinder，关闭时收回提示与音效。
        private GameToastBinder CreateArenaToast(Transform parent, BindingScope scope)
        {
            var root = UnityEngine.Object.Instantiate(arenaToastTemplate, parent, false);
            root.SetActive(false);
            scope.Add(() => { if (root) UnityEngine.Object.Destroy(root); });
            var toast = new GameToastBinder(GameToast.ForInstance(root));
            scope.Add(toast.Hide);
            return toast;
        }
        CurrentPresentation currentPresentation;
        IReplayArchives replayArchives;
        IReplayArchiveLease replayLease;
        BindingScope replayScope;
        Task replayLaunch=Task.CompletedTask, replayCleanup=Task.CompletedTask, appShutdown;
        bool returnToRecords, replayStopping, replayInstalled;
        // 回放重建记录页时沿用入口，不能从所选战报的战斗模式反推玩家从哪里来。
        private bool recordsFromSimulation;

        void InstallReplayLifecycle()
        {
            if(replayInstalled)return;
            replayInstalled=true;
            BattleOnlineLaunch.Exited+=ReplayExited;
            lifetime.Add(()=>BattleOnlineLaunch.Exited-=ReplayExited);
            // BindingScope cancels before releasing any asset callbacks. This is
            // the synchronous fallback for forced Editor stop, not normal quit.
            var cancelled=lifetime.Token.Register(()=>
            {
                replayStopping=true;
                BattleOnlineLaunch.HideSceneForShutdown();
                ObserveReplayCleanup(ReleaseReplayAsync());
            });
            lifetime.Add(cancelled.Dispose);
        }

        // request（CancellationToken）控制入口页取消，fromSimulation（bool）标明从模拟战目录进入。返回 Task，完成战报切页与淡入。
        private Task OpenBattleRecords(CancellationToken request, bool fromSimulation) =>
            fade.RunAsync(() => ShowBattleRecordsAsync(request, waitForReadyFrame: true, fromSimulation: fromSimulation), request);

        // request（CancellationToken）控制准备阶段，waitForReadyFrame（bool）决定是否等待首帧，fromSimulation（bool）保留原入口。
        // 返回 Task，加载并绑定记录页。
        private async Task ShowBattleRecordsAsync(CancellationToken request, bool waitForReadyFrame, bool fromSimulation)
        {
            await WaitForPageLoadAsync(replayCleanup ?? Task.CompletedTask, request);
            if(replayStopping)throw new OperationCanceledException(token);
            var preparation = new BindingScope(token);
            try
            {
                var bearerLoad = socialBearer(request);
                var artLoad = towerArt.Get();
                var characterLoad = pages.CharacterArt.Get();
                var windowLoad = views.CreateAsync<BattleRecords>(assets, parent, preparation);
                var labelsLoad = BattleRecordLabels.LoadAsync(assets, preparation, locale.TextLocale, locale.VoiceLocale);
                await WaitForPageLoadAsync(Task.WhenAll(bearerLoad, artLoad, windowLoad, labelsLoad, characterLoad), request);
                var bearer = await bearerLoad;
                var art = await artLoad;
                var page = await windowLoad;
                var labels = await labelsLoad;
                var characterArt = await characterLoad;
                async Task ShowStatistics(JObject result, BindingScope opening)
                {
                    var ids = result["units"].Select(unit => (string)unit["definitionId"]).Distinct().ToArray();
                    var faces = characterArt.AcquireThumbnailsAsync(ids, opening);
                    var transition = assets.LoadAsync<BattleOnlineTransitionAssets>(BattleOnlineTransitionAssets.Address, opening);
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(opening.Token);
                    deadline.CancelAfter(TimeSpan.FromSeconds(15));
                    await WaitForPageLoadAsync(Task.WhenAll(faces, transition), deadline.Token);
                    var artwork = await faces;
                    var resources = await transition;
                    deadline.Token.ThrowIfCancellationRequested();
                    const string key = "BattleStatistics";
                    windows.ShowOverlay(key, layer =>
                    {
                        var panel = BattlePartyStats.OpenRecord(page.Root.transform, resources, result,
                            artwork.Get, () => windows.CloseOverlay(key));
                        layer.Add(opening.Dispose);
                        layer.Add(panel.Dispose);
                        opening.Add(() => windows.CloseOverlay(key));
                    });
                }
                await ShowPageWithMail(async scope =>
                {
                    scope.Add(preparation.Dispose);
                    preparation = null;
                    var client = new BattleRecordApi(endpoint, bearer);
                    scope.Add(client.Dispose);
                    // 目录随启动页常驻，战报页实例化相同通用提示，避免依赖未单独发布的资源地址。
                    var notice = CreateArenaToast(page.Root.transform, scope);
                    bool Available(string id) => !string.IsNullOrEmpty(id) && id == currentPresentation?.ArchiveId;
                    recordsFromSimulation = fromSimulation;
                    var binder = new BattleRecordsBinder(page, client, labels, null, ShowStatistics,
                        () => ReturnToArenaAsync(fromSimulation, api, () => OpenTower(token), OpenSimulationAsync, scope.Token),
                        (detail, tape, ct) => PlayBattleRecord(detail, tape, labels, ct), Available, characterArt, art, notice);
                    await binder.OpenAsync(scope);
                }, waitForReadyFrame);
            }
            finally { preparation?.Dispose(); }
        }

        async Task PlayBattleRecord(JObject detail,string tape,ILocaleService labels,CancellationToken request)
        {
            await (replayCleanup??Task.CompletedTask);
            request.ThrowIfCancellationRequested();
            if(replayStopping)throw new OperationCanceledException(token);
            if(BattleOnlineLaunch.IsActive||replayLaunch!=null&&!replayLaunch.IsCompleted)return;
            replayLaunch=LaunchReplayAsync(detail,tape,labels,request);
            await replayLaunch;
        }

        async Task LaunchReplayAsync(JObject detail,string tape,ILocaleService labels,CancellationToken request)
        {
            using var launching=CancellationTokenSource.CreateLinkedTokenSource(request,token);
            IReplayArchiveLease lease=null;BindingScope owner=null;
            CancellationTokenSource mediaWork=null;
            var errors=new List<Exception>();bool transferred=false,sceneAttempted=false;
            // Cancel preparation without releasing handles still borrowed by an
            // in-flight scene. Actual disposal follows the completed unload.
            using var pageClosed=request.Register(()=>{if(!transferred)mediaWork?.Cancel();});
            try
            {
                launching.Token.ThrowIfCancellationRequested();
                string id=(string)detail["presentation"]?["archiveId"];
                IAssetService media=assets;ISceneAssetService sceneMedia=scenes;
                bool workspace = false;
#if UNITY_EDITOR
                workspace = currentPresentation?.IsWorkspace == true && replayArchives == null &&
                    !string.IsNullOrEmpty(currentPresentation.ArchiveId);
#endif
                if(string.IsNullOrEmpty(id) || id!=currentPresentation?.ArchiveId)
                    throw new InvalidOperationException("record.replay.archiveMismatch");
                if(!workspace && replayArchives!=null)
                {
                    lease=await replayArchives.OpenAsync(id,launching.Token);
                    media=lease.Assets;sceneMedia=lease.Scenes;
                }
                launching.Token.ThrowIfCancellationRequested();
                var data =
#if UNITY_EDITOR
                    workspace ? BattleReplayData.ParseWorkspace(detail.ToString(), tape) :
#endif
                    BattleReplayData.Parse(detail.ToString(),tape,lease?.ArchiveId??currentPresentation.ArchiveId);
                mediaWork=CancellationTokenSource.CreateLinkedTokenSource(token);
                owner=new BindingScope(mediaWork.Token);
                owner.Add(mediaWork.Dispose);
                launching.Token.ThrowIfCancellationRequested();
                var controls=await assets.LoadAsync<GameObject>(ReplayBar.Address,owner);
                // 图标与回放控制栏使用当前客户端资源，录像只提供神器标识。
                var characterArt = await pages.CharacterArt.Get();
                launching.Token.ThrowIfCancellationRequested();
                var artifactArt = await pages.Artifacts.Get();
                launching.Token.ThrowIfCancellationRequested();
                var record=detail["record"];
                string ally=(string)record["ally"]?["avatarId"],enemy=(string)record["enemy"]?["avatarId"];
                var avatarOwner = new BindingScope(CancellationToken.None);
                owner.Add(avatarOwner.Dispose);
                var faces = await characterArt.AcquireThumbnailsAsync(new[] { ally, enemy }.Where(id => !string.IsNullOrEmpty(id)), avatarOwner);
                using var players=new BattleOnlinePlayers((string)record["ally"]?["name"],(string)record["enemy"]?["name"],ally,enemy,faces.Get(ally),faces.Get(enemy)).OwnArtwork(avatarOwner);
                launching.Token.ThrowIfCancellationRequested();sceneAttempted=true;
                await BattleOnlineLaunch.LoadReplayAsync(media,sceneMedia,data,controls,labels.Resolve,launching.Token,players,artifactArt.BattleCue);
                launching.Token.ThrowIfCancellationRequested();
                replayLease=lease;lease=null;replayScope=owner;owner=null;returnToRecords=true;transferred=true;
            }
            catch(Exception error){errors.Add(error);}
            if(!transferred)
            {
                bool unloaded=true;
                if(sceneAttempted&&BattleOnlineLaunch.IsActive)
                {
                    try{await BattleOnlineLaunch.ExitAsync();}
                    catch(Exception error){errors.Add(error);unloaded=!BattleOnlineLaunch.IsActive;}
                }
                if(unloaded)
                {
                    try{owner?.Dispose();}catch(Exception error){errors.Add(error);}
                    if(lease!=null)try{await lease.CloseAsync();}catch(Exception error){errors.Add(error);}
                }
                else
                {
                    // Failed native unload retains its only media owner for an
                    // explicit shutdown/retry; never close the still-used archive.
                    replayScope=owner;replayLease=lease;
                }
            }
            ThrowReplayErrors(errors);
        }

        void ReplayExited()
        {
            returnToRecords=false;
            ObserveReplayCleanup(ReleaseReplayAsync());
        }

        Task ReleaseReplayAsync()
        {
            var scope=replayScope;replayScope=null;var lease=replayLease;replayLease=null;
            if(scope==null&&lease==null)return replayCleanup??Task.CompletedTask;
            return replayCleanup=CloseReplayAsync(replayCleanup??Task.CompletedTask,scope,lease);
        }

        static async Task CloseReplayAsync(Task prior,BindingScope scope,IReplayArchiveLease lease)
        {
            var errors=new List<Exception>();
            try{await prior;}catch(Exception error){errors.Add(error);}
            try{scope?.Dispose();}catch(Exception error){errors.Add(error);}
            if(lease!=null)try{await lease.CloseAsync().ConfigureAwait(false);}catch(Exception error){errors.Add(error);}
            ThrowReplayErrors(errors);
        }

        static void ObserveReplayCleanup(Task cleanup)=>_=cleanup.ContinueWith(
            failed=>Debug.LogException(failed.Exception),CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,TaskScheduler.Default);

        public Task ShutdownAsync()
        {
            if(appShutdown==null||appShutdown.IsFaulted||appShutdown.IsCanceled)
                appShutdown=ShutdownReplayAsync();
            return appShutdown;
        }

        async Task ShutdownReplayAsync()
        {
            replayStopping=true;returnToRecords=false;
            var errors=new List<Exception>();
            // A failed entry may have already cancelled and disposed its owner.
            // The cached token remains readable; still finish every media teardown.
            try{if(!token.IsCancellationRequested)navigationWork?.Cancel();}catch(Exception error){errors.Add(error);}
            BattleOnlineLaunch.HideSceneForShutdown();
            var launch=replayLaunch;
            if(launch!=null&&!launch.IsCompleted)
            {
                try{await launch;}
                catch(OperationCanceledException) when(replayStopping){}
                catch(Exception error){errors.Add(error);}
            }
            bool unloaded=false;
            try{await BattleOnlineLaunch.ShutdownAsync();unloaded=true;}
            catch(Exception error){errors.Add(error);}
            if(unloaded)try{await ReleaseReplayAsync();}catch(Exception error){errors.Add(error);}
            else BattleOnlineLaunch.RestoreHomeAfterFailedShutdown();
            ThrowReplayErrors(errors);
        }

        static void ThrowReplayErrors(List<Exception> errors)
        {
            if(errors.Count==1)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[0]).Throw();
            if(errors.Count>1)throw new AggregateException("Replay shutdown failed; transition and cleanup errors are retained.",errors);
        }
    }
}
