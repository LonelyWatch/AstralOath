using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace AstralOath.Client.BattleScene
{
    public static class BattleOnlineLaunch
    {
        public const string ScenePath = "Assets/Game/Modules/BattleScene/Scenes/BattleScene.unity";
        private static readonly List<Behaviour> SuspendedHome = new List<Behaviour>();
        private static bool loading, stagingScene;
        // 进场等待器只由本次加载持有，成功、异常及取消都会在 finally 交还控制权。
        private static TaskCompletionSource<bool> entryReleased;
        private static bool exitDuringEntry;
        public const string SceneAddress = "battle/online-scene";
        private static Scene onlineScene, home;
        private static ILoadedScene sceneHandle;
        private static IDisposable playerArtwork;

        private static Preparation pendingPreparation, activePreparation;
        private static IAssetCleanup pendingAssetCleanup;

        public static event Func<Task> Returning;
        public static event Action Exited;
        public static event Action<string,BattleSnapshot> DungeonFinished;
        private static string dungeonBattleId;
        private static RectTransform dungeonOverlayRoot;
        private static Action<bool> dungeonInputBlocker;
        private static Action releaseDungeonClear;
        private static Action<float> fadeDungeonOutcome;
        private static bool dungeonFinished;
        private static Action<string> dungeonVictoryPlayer;
        private static bool dungeonVictoryPlayed;
        public static RectTransform DungeonOverlayRoot=>dungeonOverlayRoot;

        public static void SetDungeonOverlayBlocked(bool blocked)
        {
            if(!dungeonOverlayRoot || dungeonInputBlocker==null)throw new InvalidOperationException("No dungeon scene owns the overlay.");
            if(!blocked && dungeonFinished)ReleaseDungeonClear();
            dungeonInputBlocker(blocked);
        }

        internal static void BindDungeon(string battleId,RectTransform root,Action<bool> block)
        {
            if(string.IsNullOrEmpty(battleId)||!root||block==null)throw new ArgumentException("A dungeon overlay requires a scene owner.");
            if(dungeonOverlayRoot)throw new InvalidOperationException("A dungeon overlay is already owned.");
            dungeonBattleId=battleId;dungeonOverlayRoot=root;dungeonInputBlocker=block;dungeonFinished=false;
            releaseDungeonClear=null;fadeDungeonOutcome=null;
            dungeonVictoryPlayer=null;dungeonVictoryPlayed=false;
        }

        internal static void HoldDungeonClear(string battleId,Action release,Action<float> fade)
        {
            if(battleId!=dungeonBattleId || release==null)throw new InvalidOperationException("The dungeon scene does not own CLEAR.");
            releaseDungeonClear=release;
            fadeDungeonOutcome=fade;
        }

        public static void FadeDungeonResult(string battleId,float progress)
        {
            if(dungeonFinished && battleId==dungeonBattleId && dungeonOverlayRoot)fadeDungeonOutcome?.Invoke(progress);
        }

        // The scene owns the crest; the composition layer knows when its complete
        // result can take over, or when a failed load must give input back.
        public static void CompleteDungeonResult(string battleId,bool visible)
        {
            if(!dungeonFinished || battleId!=dungeonBattleId || !dungeonOverlayRoot)return;
            if(visible)ReleaseDungeonClear();
            else SetDungeonOverlayBlocked(false);
        }

        private static void ReleaseDungeonClear()
        {
            var release=releaseDungeonClear;releaseDungeonClear=null;fadeDungeonOutcome=null;release?.Invoke();
        }

        internal static void BindDungeonVictory(string battleId,Action<string> play)
        {
            if(battleId!=dungeonBattleId || play==null)throw new InvalidOperationException("The dungeon scene does not own victory audio.");
            dungeonVictoryPlayer=play;
        }
        public static void PlayDungeonVictory(string heroId)
        {
            if(!dungeonFinished || dungeonVictoryPlayed || dungeonVictoryPlayer==null || string.IsNullOrEmpty(heroId))return;
            dungeonVictoryPlayed=true;dungeonVictoryPlayer(heroId);
        }

        internal static void NotifyDungeonFinished(BattleSnapshot snapshot,bool presenting)
        {
            if(snapshot==null||snapshot.BattleId!=dungeonBattleId||presenting||snapshot.Outcome==BattleOutcome.InProgress||dungeonFinished)return;
            dungeonFinished=true;SetDungeonOverlayBlocked(true);DungeonFinished?.Invoke(snapshot.BattleId,snapshot);
        }

        internal static void ClearDungeon(string battleId)
        {
            if(battleId!=dungeonBattleId)return;
            dungeonBattleId=null;dungeonOverlayRoot=null;dungeonInputBlocker=null;dungeonFinished=false;
            releaseDungeonClear=null;fadeDungeonOutcome=null;
            dungeonVictoryPlayer=null;dungeonVictoryPlayed=false;
        }

        // 无参数，返回 void。关闭旧预热的优先级覆盖，清除本次运行的场景引用和事件。
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            pendingPreparation?.UseForeground();
            loading = stagingScene = false;
            onlineScene = default;
            home = default;
            sceneHandle = null;
            ReleasePlayerArtwork();
            pendingPreparation = activePreparation = null;
            pendingAssetCleanup = null;
            SuspendedHome.Clear();
            Returning = null;
            Exited = null;
            DungeonFinished=null;dungeonBattleId=null;dungeonOverlayRoot=null;dungeonInputBlocker=null;dungeonFinished=false;
            releaseDungeonClear=null;fadeDungeonOutcome=null;
            dungeonVictoryPlayer=null;dungeonVictoryPlayed=false;
        }

        public static bool IsActive => loading || sceneHandle != null || activePreparation != null || pendingAssetCleanup != null || onlineScene.IsValid() && onlineScene.isLoaded;

        // 无参数，返回 void。关闭前先交回监听器，再趁应用仍持有材质时隐藏叠加场景的 TMP 子网格。
        public static void HideSceneForShutdown()
        {
            RestoreHomeAudio();
            if (!onlineScene.IsValid() || !onlineScene.isLoaded) return;
            foreach (var root in onlineScene.GetRootGameObjects())
                if (root.activeSelf) root.SetActive(false);
        }

        internal static bool IsStaging(Scene scene) => stagingScene && scene.path == ScenePath;

        // The serialized battle input starts disabled: sceneLoaded is too late to
        // prevent EventSystem.OnEnable while the home page still owns input.
        internal static void EnableSceneInput(Scene scene)
        {
            if (!scene.IsValid() || IsStaging(scene)) return;
            var current = EventSystem.current;
            if (current && current.isActiveAndEnabled && current.gameObject.scene != scene) return;
            var input = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<EventSystem>(true)).SingleOrDefault();
            if (input) input.enabled = true;
        }

        // assets、scenes 分别提供资源与场景，token 随所属页面取消，requireDecisionClock 控制计时资源。
        // background 仅供已展示的编队页低优先级预读。返回 Preparation 租约，已有场景或已取消则返回 null。
        public static Preparation BeginPreload(IAssetService assets, ISceneAssetService scenes, CancellationToken token,
            bool requireDecisionClock=true, bool background=false)
        {
            if (assets == null || scenes == null || token.IsCancellationRequested || IsActive ||
                pendingPreparation != null || SceneManager.GetSceneByPath(ScenePath).isLoaded) return null;
            return pendingPreparation = new Preparation(assets, scenes, token, requireDecisionClock, background);
        }

        // token 为本次开战按钮的生命周期。返回 Task，只等待已关闭页面留下的释放流程，
        // 不等当前队伍的加载。取消只终止本次等待，既有租约继续负责原生场景和资源回收。
        public static async Task WaitForRetiredPreloadAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var retired = pendingPreparation;
            if (retired?.IsDisposed != true) return;
            if (retired.Cleanup.IsFaulted) retired.Dispose();
            var cleanup = retired.Cleanup;
            if (!cleanup.IsCompleted)
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
                var timeout = Task.Delay(TimeSpan.FromSeconds(30), limit.Token);
                await Task.WhenAny(cleanup, timeout);
                limit.Cancel();
                token.ThrowIfCancellationRequested();
                if (!cleanup.IsCompleted) throw new TimeoutException("Battle scene cleanup timed out.");
            }
            await cleanup;
        }

        // The draft or formation owns this lease until launch consumes it or that screen closes.
        public sealed class Preparation : IDisposable
        {
            private readonly BindingScope scope;
            private Task<StagedScene> scene;
            private ILoadedScene retainedScene;
            private bool sceneTaken, disposed;
            internal Task<BattleOnlineTransitionAssets> Assets { get; private set; }
            internal IAssetCleanup AssetCleanup { get; }
            internal Task Cleanup { get; private set; } = Task.CompletedTask;
            internal bool IsDisposed => disposed;
            internal bool Failed => scene is { IsFaulted: true } or { IsCanceled: true } ||
                Assets is { IsFaulted: true } or { IsCanceled: true };
            internal double SceneLoadSeconds { get; private set; }

            private UnityEngine.ThreadPriority? previousPriority;

            // assets、scenes 为资源服务，token 跟随预热页面，requireDecisionClock 指示计时资源，
            // background 为编队预读开关。构造无返回值，实际开战与模拟战维持项目原优先级。
            internal Preparation(IAssetService assets, ISceneAssetService scenes, CancellationToken token,
                bool requireDecisionClock = true, bool background = false)
            {
                scope = new BindingScope(token);
                AssetCleanup = assets as IAssetCleanup;
                Assets = BattleOnlineTransitionAssets.LoadAsync(assets, scope, requireDecisionClock);
                scene = StageSceneAsync(assets, scenes, background);
                ObserveFault(Assets);
                ObserveFault(scene);
            }

            // 无参数，返回 void。恢复原异步加载预算，后续取消、旧回调或异常不会覆盖其他页面的设置。
            public void UseForeground()
            {
                if (!previousPriority.HasValue) return;
                var prior = previousPriority.Value;
                previousPriority = null;
                if (Application.backgroundLoadingPriority == UnityEngine.ThreadPriority.Low)
                    Application.backgroundLoadingPriority = prior;
            }

            // assets、scenes 为战斗资源和场景服务，background 控制真机后台整合预算。
            // 返回 Task<StagedScene>，持有尚未激活的场景，成功或失败都解除优先级覆盖。
            private async Task<StagedScene> StageSceneAsync(IAssetService assets, ISceneAssetService scenes, bool background)
            {
                double started = Time.realtimeSinceStartupAsDouble;
                BattleHudPreview host = null;
                GameObject[] activeRoots = null;
                void HideScene(Scene loaded, LoadSceneMode mode)
                {
                    if (mode != LoadSceneMode.Additive || loaded.path != ScenePath) return;
                    activeRoots = loaded.GetRootGameObjects().Where(root => root.activeSelf).ToArray();
                    foreach (var root in activeRoots)
                    {
                        var preview = root.GetComponentInChildren<BattleHudPreview>(true);
                        if (preview) { host = preview; host.AutoStartBattle = false; }
                        root.SetActive(false);
                    }
                }

                CancellationTokenRegistration restore = default;
                stagingScene = true;
                SceneManager.sceneLoaded += HideScene;
                try
                {
                    if (background)
                    {
                        var ui = SynchronizationContext.Current;
                        var mainThread = Thread.CurrentThread.ManagedThreadId;
                        previousPriority = Application.backgroundLoadingPriority;
                        Application.backgroundLoadingPriority = UnityEngine.ThreadPriority.Low;
                        restore = scope.Token.Register(() =>
                        {
                            if (Thread.CurrentThread.ManagedThreadId == mainThread) UseForeground();
                            else ui?.Post(_ => UseForeground(), null);
                        });
                    }
                    var handle = await scenes.LoadAdditiveAsync(SceneAddress, scope.Token);
                    retainedScene = handle;
                    scope.Token.ThrowIfCancellationRequested();
                    if (!host)
                    {
                        throw new InvalidOperationException("The battle scene has no active battle host.");
                    }
                    host.BindRosterAssets(assets, scope);
                    SceneLoadSeconds = Time.realtimeSinceStartupAsDouble - started;
                    return new StagedScene(handle, host, activeRoots);
                }
                finally
                {
                    restore.Dispose();
                    UseForeground();
                    SceneManager.sceneLoaded -= HideScene;
                    stagingScene = false;
                }
            }

            private bool dungeonInspected;
            private string[] squadAudio;
            private int rosterSelection;
            // 提交当前队伍的预热意图。IEnumerable<string> heroIds 为参战模板列表，返回 void，正式开战仍按服务端阵容加载。
            public void WarmRoster(IEnumerable<string> heroIds)
            {
                if (disposed || sceneTaken) return;
                var roster = heroIds.ToArray();
                int selection = ++rosterSelection;
                if (roster.Length > 0 || dungeonInspected)
                    ObserveFault(WarmRosterAsync(roster, selection));
            }

            // heroId 为已锁定英雄编号，token 控制本手语音加载。返回独立播放器，不取走预载场景的所有权。
            public async Task<BattleSkillPreviewDefinition.PreviewAudio> PreparePickAudioAsync(string heroId, CancellationToken token)
            {
                if (disposed || sceneTaken) return null;
                var staged = await scene;
                token.ThrowIfCancellationRequested();
                if (disposed || sceneTaken || !staged.Host) return null;
                return await staged.Host.PreparePickAudioAsync(heroId, token);
            }

            public void WarmDungeon(IEnumerable<string> enemies, IEnumerable<string> savedHeroes = null)
            {
                if (disposed || sceneTaken) return;
                squadAudio = savedHeroes?.Distinct(StringComparer.Ordinal).ToArray();
                dungeonInspected = true;
                ObserveFault(WarmDungeonAsync(enemies.Distinct(StringComparer.Ordinal).ToArray()));
            }

            private async Task WarmDungeonAsync(string[] enemies)
            {
                var staged=await scene;
                if(!disposed&&!sceneTaken)await staged.Host.WarmDungeonAsync(enemies,scope.Token);
            }

            // 合并连续切队。string[] roster 是本次模板快照，int selection 是递增选择序号，返回 Task 表示预热完成或请求已失效。
            private async Task WarmRosterAsync(string[] roster, int selection)
            {
                // 首队与场景并行。仅在已就绪的场景中等待选择稳定，避免中间队伍挤掉可用资源。
                if (selection > 1 && scene.IsCompleted)
                    await Task.Delay(180, scope.Token);
                var staged = await scene;
                if (disposed || sceneTaken || selection != rosterSelection) return;
                if (dungeonInspected)
                    ObserveFault(staged.Host.WarmSquadAudioAsync(roster, squadAudio, scope.Token));
                if (roster.Length > 0)
                    await staged.Host.WarmOnlineModelsAsync(roster, scope.Token);
            }

            internal async Task<StagedScene> TakeSceneAsync()
            {
                if (disposed) throw new ObjectDisposedException(nameof(Preparation));
                var staged = await scene;
                if (disposed) throw new ObjectDisposedException(nameof(Preparation));
                scope.Token.ThrowIfCancellationRequested();
                sceneTaken = true;
                retainedScene = null;
                return staged;
            }

            internal bool IsSceneReady => scene != null && scene.IsCompleted;

            internal Task PrepareResultAsync(BattleOnlineTransitionAssets assets) =>
                assets.resultEmblem.PrepareResultAsync(scope);

            public void Dispose()
            {
                if (disposed)
                {
                    if (retainedScene != null && Cleanup.IsCompleted)
                    {
                        Cleanup = DiscardAsync();
                        ObserveFault(Cleanup);
                    }
                    return;
                }
                disposed = true;
                try { scope.Dispose(); }
                finally { Cleanup = DiscardAsync(); ObserveFault(Cleanup); }
            }

            // 无参数，返回 Task。未接管的场景及资源清理全部完成之后才允许下一次入场。
            private async Task DiscardAsync()
            {
                try
                {
                    try { await scene; }
                    catch (Exception) when (scene.IsCanceled || scene.IsFaulted) { }
                    if (!sceneTaken && retainedScene != null)
                    {
                        await retainedScene.UnloadAsync();
                        retainedScene = null;
                    }
                }
                finally
                {
                    if (retainedScene == null)
                    {
                        // A disposed Preparation must not keep completed task
                        // results (transition art or staged host) rooted.
                        Assets = null;
                        scene = null;
                    }
                }
                try
                {
                    if (!sceneTaken && retainedScene == null && AssetCleanup != null)
                    {
                        pendingAssetCleanup = AssetCleanup;
                        // 已接管的战斗由入场流程在释放幕布后统一回收。
                        if (activePreparation != this) await FinishAssetCleanupAsync();
                    }
                }
                finally
                {
                    if (pendingPreparation == this) pendingPreparation = null;
                }
            }
        }

        internal sealed class StagedScene
        {
            internal readonly ILoadedScene Handle;
            internal readonly BattleHudPreview Host;
            private readonly GameObject[] activeRoots;

            internal StagedScene(ILoadedScene handle, BattleHudPreview host, GameObject[] activeRoots)
            {
                Handle = handle; Host = host; this.activeRoots = activeRoots;
            }

            internal void Activate()
            {
                SceneManager.SetActiveScene(Handle.Scene);
                foreach (var root in activeRoots) root.SetActive(true);
            }
        }

        public static Task LoadAsync(IAssetService assets, ISceneAssetService scenes, Uri endpoint,
            string roomId, string battleId, string contentHash, string arenaBearer, bool localIsHost,
            CancellationToken cancellationToken, BattleOnlinePlayers players = null, Preparation prepared = null, CurrentPresentation presentation = null,
            BattleHudActions actions = null) =>
            LoadCoreAsync(assets, scenes, endpoint, roomId, battleId, contentHash, arenaBearer, localIsHost,
                cancellationToken, players, prepared, OnlineBattleMode.MockArena, battleContentHash: null, artifactCueLookup: null, presentation: presentation, actions: actions);

        public static Task LoadSpectatorAsync(IAssetService assets, ISceneAssetService scenes, SpectatorSession spectator,
            CancellationToken cancellationToken, BattleOnlinePlayers players = null)
        {
            var state = spectator?.Current;
            if (state?.Phase != "battle" || state.Battle == null)
            {
                players?.Dispose();
                throw new ArgumentException("A current observed battle is required.");
            }
            return LoadCoreAsync(assets, scenes, spectator.Endpoint, spectator.RoomId, state.DraftId, state.ContentHash,
                "observer", true, cancellationToken, players, null, OnlineBattleMode.Spectator, state.ContentHash, null,
                spectator: spectator);
        }

        public static Task LoadOwnedTrialAsync(IAssetService assets, ISceneAssetService scenes, Uri endpoint,
            string roomId, string battleId, string contentHash, string battleContentHash, string allyToken, CancellationToken cancellationToken,
            Func<string, (string Name, Sprite Icon)> artifactCueLookup) =>
            LoadCoreAsync(assets, scenes, endpoint, roomId, battleId, contentHash, allyToken, true,
                cancellationToken, null, null, OnlineBattleMode.ArtifactTrial, battleContentHash ?? throw new ArgumentNullException(nameof(battleContentHash)), artifactCueLookup);

        public static async Task LoadTowerAsync(IAssetService assets, ISceneAssetService scenes, Uri endpoint,
            string roomId, string battleId, string contentHash, string battleContentHash, string allyToken, CancellationToken cancellationToken,
            Func<string, (string Name, Sprite Icon)> artifactCueLookup, BattleOnlinePlayers players, CurrentPresentation presentation = null,
            Preparation prepared = null, BattleHudActions actions = null)
        {
            try
            {
                if (battleContentHash == null) throw new ArgumentNullException(nameof(battleContentHash));
                // A speculative load may have failed long before confirm. Release its
                // scene before retrying the normal path with the same invitation.
                if (prepared != null && pendingPreparation == prepared && prepared.Failed)
                {
                    prepared.Dispose();
                    await prepared.Cleanup;
                    prepared = null;
                }
                await LoadCoreAsync(assets, scenes, endpoint, roomId, battleId, contentHash, allyToken, true,
                    cancellationToken, players, prepared, OnlineBattleMode.Tower, battleContentHash, artifactCueLookup,
                    presentation: presentation, actions: actions);
            }
            finally
            {
                // Validation can fail before LoadCoreAsync accepts the offered leases.
                if (prepared != null && pendingPreparation == prepared) prepared.Dispose();
                players?.Dispose();
            }
        }

        // The requester owns this scope even if the server rejects the invitation.
        public sealed class DungeonCurtain : IDisposable
        {
            internal BattleEntryTransition Gate { get; }
            internal Task Dimming { get; }

            public DungeonCurtain(CancellationToken token)
            {
                Gate = new BattleEntryTransition(null, true, token);
                Dimming = Gate.DimAsync();
                ObserveFault(Dimming);
            }

            public void Dispose() => Gate.Dispose();
        }

        public static Task LoadDungeonAsync(IAssetService assets,ISceneAssetService scenes,Uri endpoint,
            string roomId,string battleId,string contentHash,string battleContentHash,string bearer,CancellationToken cancellationToken,
            Func<string,(string Name,Sprite Icon)> artifactCueLookup=null,CurrentPresentation presentation=null,DungeonBattleUi dungeonUi=null,Preparation prepared=null,
            DungeonCurtain curtain=null, BattleHudActions actions=null) =>
            LoadCoreAsync(assets,scenes,endpoint,roomId,battleId,contentHash,bearer,true,cancellationToken,null,prepared,
                OnlineBattleMode.Dungeon,battleContentHash??throw new ArgumentNullException(nameof(battleContentHash)),artifactCueLookup,presentation:presentation,dungeonUi:dungeonUi,curtain:curtain,actions:actions);

        public static Task LoadReplayAsync(IAssetService assets,ISceneAssetService scenes,BattleReplayData replay,
            GameObject controlPrefab,Func<string,string> label,CancellationToken token,BattleOnlinePlayers players=null,
            Func<string, (string Name, Sprite Icon)> artifactCueLookup=null)
        {
            if(replay==null||!controlPrefab||label==null)
            {
                players?.Dispose();
                throw new ArgumentException("Replay requires validated data and owned controls.");
            }
            return LoadCoreAsync(assets,scenes,new Uri("http://replay.invalid"),replay.BattleId,replay.BattleId,replay.ContentHash,
                "readonly",true,token,players,null,OnlineBattleMode.Replay,replay.CatalogHash,artifactCueLookup,replay,controlPrefab,label,
                dungeonUi:replay.IsDungeon?new DungeonBattleUi(replay.DungeonStageTitle,stageId:replay.DungeonStageId):null);
        }

        private static async Task LoadCoreAsync(IAssetService assets, ISceneAssetService scenes, Uri endpoint,
            string roomId, string battleId, string contentHash, string bearer, bool localIsHost,
            CancellationToken cancellationToken, BattleOnlinePlayers players, Preparation prepared, OnlineBattleMode mode, string battleContentHash,
            Func<string, (string Name, Sprite Icon)> artifactCueLookup,BattleReplayData replay=null,
            GameObject replayControls=null,Func<string,string> replayLabel=null,CurrentPresentation presentation=null,
            SpectatorSession spectator=null,DungeonBattleUi dungeonUi=null,DungeonCurtain curtain=null,
            BattleHudActions actions=null)
        {
            // Validation can reject this offer while a different battle remains active.
            using var offeredPlayers = players;
            cancellationToken.ThrowIfCancellationRequested();
            if (assets == null || scenes == null)
                throw new ArgumentException("The active Foundation package must supply battle assets and scenes.");
            if (prepared?.IsDisposed == true)
                throw new ObjectDisposedException(nameof(prepared));
            if (IsActive || pendingPreparation != prepared || (prepared == null && SceneManager.GetSceneByPath(ScenePath).isLoaded))
                throw new InvalidOperationException("A battle scene is already active or being prepared.");
            loading = true;
            BattleOnlineSession session = null;
            BattleEntryTransition gate = null;
            BattleOnlineTransitionAssets transition = null;
            double started = Time.realtimeSinceStartupAsDouble;
            try
            {
                home = SceneManager.GetActiveScene();
                activePreparation = prepared ?? new Preparation(assets, scenes, cancellationToken, requireDecisionClock: mode != OnlineBattleMode.Replay && mode != OnlineBattleMode.Dungeon);
                pendingPreparation = null;
                AcceptPlayerArtwork(players);
                session = spectator != null ? BattleOnlineSession.ForSpectator(spectator) :
                    replay==null?new BattleOnlineSession(endpoint, roomId, battleId, contentHash, bearer, localIsHost, mode, battleContentHash, presentation):BattleOnlineSession.ForReplay(replay);
                session.Players=players;
                var opening = session.FetchOpeningAsync(cancellationToken);
                ObserveFault(opening);
                transition = await activePreparation.Assets;
                var result = session.PresentationMode == OnlineBattleMode.Dungeon || mode == OnlineBattleMode.ArtifactTrial
                    ? Task.CompletedTask : activePreparation.PrepareResultAsync(transition);
                ObserveFault(result);
                gate = curtain?.Gate ?? new BattleEntryTransition(transition, mode == OnlineBattleMode.Dungeon || replay?.IsDungeon == true, cancellationToken);
                await gate.CloseAsync(cancellationToken);
                double closed = Time.realtimeSinceStartupAsDouble;
                SuspendHome(gate);
                while (!activePreparation.IsSceneReady || !opening.IsCompleted || !result.IsCompleted)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (opening.IsFaulted || opening.IsCanceled) await opening;
                    if (result.IsFaulted || result.IsCanceled) await result;
                    gate.TickClosed();
                    await Task.Yield();
                }
                await result;
                var response = await opening;
                var staged = await activePreparation.TakeSceneAsync();
                sceneHandle = staged.Handle;
                onlineScene = sceneHandle.Scene;
                cancellationToken.ThrowIfCancellationRequested();
                double installing = Time.realtimeSinceStartupAsDouble;
                if (artifactCueLookup != null) staged.Host.SetArtifactCueLookup(artifactCueLookup);
                var catalog = staged.Host.AcceptOnlineSnapshot(session, response);
                double authenticated = Time.realtimeSinceStartupAsDouble;
                var roster = session.IsReplay
                    ? staged.Host.ConfigureReplayRosterAsync(session.Snapshot, cancellationToken)
                    : staged.Host.ConfigureOnlineRosterAsync(session.Snapshot, cancellationToken);
                ObserveFault(roster);
                while (!roster.IsCompleted)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    gate.TickClosed();
                    await Task.Yield();
                }
                await roster;
                double rosterReady = Time.realtimeSinceStartupAsDouble;
                // No asynchronous work between the last home frame and activation.
                // An overlay by itself does not supply a camera for Display 1.
                SuspendHomeCameras();
                staged.Activate();
                double activated = Time.realtimeSinceStartupAsDouble;
                staged.Host.SetDungeonUi(dungeonUi);
                staged.Host.SetHudActions(actions);
                staged.Host.PrepareOnline(session, transition, catalog);
                if (spectator != null) staged.Host.FinishOnlineEntry();
                if(session.IsReplay)staged.Host.InstallReplayControls(replayControls,session.Replay,replayLabel);
                session = null;
                if (Debug.isDebugBuild)
                {
                    static string Ms(double seconds) => (seconds * 1000).ToString("F0", System.Globalization.CultureInfo.InvariantCulture);
                    double installed = Time.realtimeSinceStartupAsDouble;
                    string loadingLabel=mode==OnlineBattleMode.Dungeon||replay?.IsDungeon==true?"ASTRAL_DUNGEON_LOADING":"ASTRAL_ARENA_LOADING";
                    Debug.Log(loadingLabel+" preloaded=" + (prepared != null) +
                        " sceneMs=" + Ms(activePreparation.SceneLoadSeconds) + " openingRequestMs=" + Ms(response.ReceivedAt - response.SentAt) +
                        " postCloseWaitMs=" + Ms(installing - closed) + " installMs=" + Ms(installed - installing) +
                        " snapshotMs=" + Ms(authenticated - installing) + " modelWaitMs=" + Ms(rosterReady - authenticated) +
                        " activationMs=" + Ms(activated - rosterReady) +
                        " gateClosedMs=" + Ms(installed - closed) + " launchToOpenMs=" + Ms(installed - started) + " mode=" + mode);
                }
                if(mode is OnlineBattleMode.Dungeon or OnlineBattleMode.Tower || replay?.IsDungeon==true)
                {
                    exitDuringEntry = false;
                    entryReleased = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                }
                if(mode==OnlineBattleMode.Dungeon || replay?.IsDungeon==true)
                {
                    staged.Host.BeginOnlineArrival();
                    await gate.OpenAsync(cancellationToken);
                    if (mode == OnlineBattleMode.Dungeon) gate.ReleaseInput();
                    double revealed=Time.realtimeSinceStartupAsDouble;
                    if(Debug.isDebugBuild)Debug.Log("ASTRAL_DUNGEON_REVEAL elapsedMs="+((revealed-started)*1000d).ToString("F0",System.Globalization.CultureInfo.InvariantCulture));
                    while (!staged.Host.OnlineArrivalComplete && !exitDuringEntry)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await Task.Yield();
                    }
                    if (exitDuringEntry) return;
                    staged.Host.FinishOnlineEntry();
                    if(Debug.isDebugBuild)Debug.Log("ASTRAL_DUNGEON_INPUT_READY arrivalMs="+((Time.realtimeSinceStartupAsDouble-revealed)*1000d).ToString("F0",System.Globalization.CultureInfo.InvariantCulture));
                    return;
                }
                await gate.OpenAsync(cancellationToken);
                if (spectator != null) return;
                if (mode == OnlineBattleMode.Tower) gate.ReleaseInput();
                staged.Host.BeginOnlineArrival();
                while (!staged.Host.OnlineArrivalIgnitionReady && !exitDuringEntry)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await Task.Yield();
                }
                if (exitDuringEntry) return;
                await gate.IgniteAsync(cancellationToken);
                while (!staged.Host.OnlineArrivalComplete && !exitDuringEntry)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await Task.Yield();
                }
                if (exitDuringEntry) return;
                staged.Host.FinishOnlineEntry();
            }
            catch
            {
                session?.Dispose();
                await UnloadAsync(false);
                throw;
            }
            finally
            {
                try
                {
                    gate?.Dispose();
                    gate = null;
                    transition = null;
                    await FinishAssetCleanupAsync();
                }
                finally
                {
                    loading = false;
                    var pending = entryReleased;
                    entryReleased = null;
                    exitDuringEntry = false;
                    pending?.TrySetResult(true);
                }
            }
        }

        private static void ObserveFault(Task task) =>
            _ = task.ContinueWith(failed => { _ = failed.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        // 无参数，返回退出任务。副本或普通竞技场进场中已确认退出时，先交还加载权再卸载。
        public static async Task ExitAsync()
        {
            if (loading && entryReleased != null)
            {
                if (exitDuringEntry) throw new InvalidOperationException("Battle exit already pending.");
                exitDuringEntry = true;
                var ready = entryReleased.Task;
                using var timeout = new CancellationTokenSource();
                if (await Task.WhenAny(ready, Task.Delay(TimeSpan.FromSeconds(30), timeout.Token)) != ready)
                    throw new TimeoutException("Battle entry did not release the transition.");
                timeout.Cancel();
            }
            if (loading) throw new InvalidOperationException("The battle is still loading.");
            loading = true;
            var errors = new List<Exception>();
            bool unloaded = false;
            try
            {
                var returning = Returning;
                if (returning != null)
                    foreach (Func<Task> selectDestination in returning.GetInvocationList())
                        try { await selectDestination(); }
                        catch (Exception error) { errors.Add(error); }
            }
            finally
            {
                try { await UnloadAsync(); unloaded = true; }
                catch (Exception error) { errors.Add(error); }
                finally { loading = false; }
            }
            // Returning can fail independently of unload. Notify every owner only
            // after successful unload; an unload failure keeps its handle for retry.
            if (unloaded && Exited != null)
                foreach (Action released in Exited.GetInvocationList())
                    try { released(); }
                    catch (Exception error) { errors.Add(error); }
            if (errors.Count == 1) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[0]).Throw();
            if (errors.Count > 1) throw new AggregateException("Battle exit and cleanup failed.", errors);
        }

        public static async Task ShutdownAsync()
        {
            HideSceneForShutdown();
            if (entryReleased != null) exitDuringEntry = true;
            double deadline = Time.realtimeSinceStartupAsDouble + 30;
            while (loading)
            {
                if (Time.realtimeSinceStartupAsDouble >= deadline)
                    throw new TimeoutException("Battle startup did not cancel before application shutdown.");
                await Task.Yield();
            }
            var pending = pendingPreparation;
            if (pending != null)
            {
                pending.Dispose();
                await pending.Cleanup;
                if (pendingPreparation == pending) pendingPreparation = null;
            }
            if (sceneHandle != null || activePreparation != null || pendingAssetCleanup != null || onlineScene.IsValid() && onlineScene.isLoaded)
                await ExitAsync();
        }

        // 无参数，返回 void。关闭失败时恢复大厅显示与音频，保留原场景和资源句柄供重试。
        public static void RestoreHomeAfterFailedShutdown()
        {
            RestoreHomeAudio();
            foreach (var item in SuspendedHome)
                if (item) item.enabled = true;
        }

        // BattleEntryTransition gate 为入场幕布，返回 void。等待阵容时只停用大厅交互和非幕布画布。
        private static void SuspendHome(BattleEntryTransition gate)
        {
            if (!home.IsValid() || !home.isLoaded) return;
            var curtain = gate.Curtain;
            foreach (var root in home.GetRootGameObjects())
            {
                Suspend(root.GetComponentsInChildren<Canvas>().Where(canvas => canvas != curtain));
                Suspend(root.GetComponentsInChildren<EventSystem>());
            }
        }

        // 无参数，返回 void。在战斗根对象激活的同一帧交接画面和音频，避免加载期间没有监听器。
        private static void SuspendHomeCameras()
        {
            if (!home.IsValid() || !home.isLoaded) return;
            foreach (var root in home.GetRootGameObjects())
            {
                Suspend(root.GetComponentsInChildren<Camera>());
                Suspend(root.GetComponentsInChildren<AudioListener>());
            }
        }

        // 无参数，返回 void。隐藏或异步卸载前把音频交回先前启用的大厅监听器，不提前恢复大厅画面与输入。
        private static void RestoreHomeAudio()
        {
            var listener = SuspendedHome.OfType<AudioListener>().FirstOrDefault(item => item && item.gameObject.activeInHierarchy);
            if (!listener || listener.enabled) return;
            if (onlineScene.IsValid() && onlineScene.isLoaded)
                foreach (var root in onlineScene.GetRootGameObjects())
                    foreach (var battleListener in root.GetComponentsInChildren<AudioListener>())
                        if (battleListener.isActiveAndEnabled) battleListener.enabled = false;
            listener.enabled = true;
        }

        private static void Suspend(IEnumerable<Behaviour> components)
        {
            foreach (var item in components)
            {
                if (!item.enabled) continue;
                SuspendedHome.Add(item);
                item.enabled = false;
            }
        }

        private static void AcceptPlayerArtwork(BattleOnlinePlayers players)
        {
            if (playerArtwork != null) throw new InvalidOperationException("The previous battle still owns its HUD art.");
            playerArtwork = players?.TakeArtwork();
        }

        private static void ReleasePlayerArtwork()
        {
            var owned = playerArtwork;
            playerArtwork = null;
            owned?.Dispose();
        }

        // bool finishAssets 表示是否等待资源清理，返回 Task 表示场景卸载及所选清理阶段完成。
        private static async Task UnloadAsync(bool finishAssets = true)
        {
            RestoreHomeAudio();
            if (home.IsValid() && home.isLoaded) SceneManager.SetActiveScene(home);
            if (sceneHandle != null)
                await sceneHandle.UnloadAsync();
            // Never erase a failed native unload's only handle or release its
            // preparation/assets. A later explicit exit can retry that owner.
            onlineScene = default;
            sceneHandle = null;
            ReleasePlayerArtwork();
            foreach (var item in SuspendedHome)
                if (item) item.enabled = true;
            SuspendedHome.Clear();
            home = default;
            var preparation = activePreparation;
            if (preparation != null)
            {
                preparation.Dispose();
                await preparation.Cleanup;
                if (activePreparation == preparation) activePreparation = null;
                pendingAssetCleanup = preparation.AssetCleanup;
            }
            preparation = null;
            if (finishAssets) await FinishAssetCleanupAsync();
        }

        private static async Task FinishAssetCleanupAsync()
        {
            var owner = pendingAssetCleanup;
            if (owner == null) return;
            // Keep this owner as the entry gate and explicit retry target if
            // cleanup fails. It must not clear a failed scene unload's handle.
            await owner.CleanupAsync();
            if (ReferenceEquals(pendingAssetCleanup, owner)) pendingAssetCleanup = null;
        }
    }
}
