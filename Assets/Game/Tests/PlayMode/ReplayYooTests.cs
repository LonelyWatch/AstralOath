using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Updates;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class ReplayYooTests
    {
        [UnityTest]
        public IEnumerator StoppingRuntimeDoesNotLeaveAnArchiveWaitingOnDestroyedOperations()
        {
            using var current=new YooAssetService();
            var create=typeof(YooAssetService).GetMethod("CreateArchive",BindingFlags.Static|BindingFlags.NonPublic);
            var archive=(YooAssetService)create.Invoke(null,create.GetParameters().Length==0?null:new object[]{current});
            var close=(Task)typeof(YooAssetService).GetMethod("CloseAsync",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(archive,null);
            current.Dispose();
            double deadline=Time.realtimeSinceStartupAsDouble+2;
            while(!close.IsCompleted&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            Assert.That(close.IsCompleted,Is.True,"Global runtime shutdown must complete cleanup without another Yoo operation update.");
            close.GetAwaiter().GetResult();
        }
        [UnityTest]
        public IEnumerator CancelledArchiveInitializationCanFinishAndReleaseIndependently()
        {
            string root=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/battle-record-review/YooInit",Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(root);
            using var current=new YooAssetService();
            var archive=(YooAssetService)typeof(YooAssetService).GetMethod("CreateArchive",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{current});
            using var cancel=new System.Threading.CancellationTokenSource();cancel.Cancel();
            var initialize=archive.InitializeAsync(cancel.Token,root);
            Assert.That(initialize.IsCanceled,Is.True,"Caller cancellation must stop waiting for archive initialization.");
            var close=(Task)typeof(YooAssetService).GetMethod("CloseAsync",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(archive,null);
            yield return Wait(close);
            var second=(YooAssetService)typeof(YooAssetService).GetMethod("CreateArchive",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{current});
            var release=(Task)typeof(YooAssetService).GetMethod("CloseAsync",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(second,null);yield return Wait(release);
            if(Directory.Exists(root)&&Path.GetFileName(root).Length==32&&root.Contains(Path.Combine(".artifacts","battle-record-review","YooInit")))Directory.Delete(root,true);
        }
        [UnityTest]
        public IEnumerator ArchiveManifestAndAssetsReleaseWithoutDestroyingCurrentOwner()
        {
            string source=Environment.GetEnvironmentVariable("ASTRAL_REPLAY_TEST_PACKAGE"),root=Environment.GetEnvironmentVariable("ASTRAL_REPLAY_TEST_ARCHIVE");
            if(string.IsNullOrEmpty(source)||string.IsNullOrEmpty(root))Assert.Ignore("Requires signed Foundation and separately namespaced ReplayArchive offline roots; Editor simulation cannot test native bundle isolation.");
            source=Path.GetFullPath(source);root=Path.GetFullPath(root);
            using var current=new YooAssetService();using var currentScope=new BindingScope(default);
            YooAssetService archive=null;
            try
            {
                var initialize=current.InitializeAsync(currentScope.Token,source);yield return Wait(initialize);
                var before=current.LoadAsync<TextAsset>("code/manifest",currentScope);yield return Wait(before);
                string expected=before.Result.text;
                archive=(YooAssetService)typeof(YooAssetService).GetMethod("CreateArchive",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{current});
                var open=archive.InitializeAsync(currentScope.Token,root);yield return Wait(open);
                using(var playback=new BindingScope(default))
                {
                    var old=archive.LoadAsync<TextAsset>("code/manifest",playback);yield return Wait(old);
                    Assert.That(ReferenceEquals(old.Result,before.Result),Is.False,"Historical data must be an independently owned bundle object.");
                    var currentManifest=AstralOath.Shared.Updates.HotUpdateManifest.Parse(before.Result.bytes);
                    AstralOath.Shared.Updates.HotUpdateManifest.Parse(old.Result.bytes).Validate(currentManifest.baselineId,currentManifest.platform,currentManifest.architecture);
                    var scene=archive.LoadAdditiveAsync("battle/online-scene",playback.Token);yield return Wait(scene);
                    Assert.That(scene.Result.Scene.isLoaded,Is.True);
                    var unload=scene.Result.UnloadAsync();yield return Wait(unload);
                }
                var close=(Task)typeof(YooAssetService).GetMethod("CloseAsync",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(archive,null);yield return Wait(close);archive=null;
                var after=current.LoadAsync<TextAsset>("code/manifest",currentScope);yield return Wait(after);
                Assert.That(after.Result&&after.Result.text==expected,Is.True,"Releasing replay must keep the current owner's resources usable.");
            }
            finally
            {
                archive?.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator VerifiedHistoricalMotherCanLoadAndReleaseItsScene()
        {
            string source = Environment.GetEnvironmentVariable("ASTRAL_REPLAY_TEST_PACKAGE");
            string store = Environment.GetEnvironmentVariable("ASTRAL_REPLAY_TEST_HISTORY_STORE");
            string key = Environment.GetEnvironmentVariable("ASTRAL_REPLAY_TEST_PUBLIC_KEY");
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(store) || string.IsNullOrEmpty(key))
                Assert.Ignore("Requires a signed current Foundation package, a signed historical release store and the pinned public key.");
            yield return Wait(OpenHistoricalScene(Path.GetFullPath(source), Path.GetFullPath(store), Path.GetFullPath(key)), 160);
        }

#if UNITY_EDITOR_WIN
        [UnityTest,Timeout(225000)]
        public IEnumerator MountedHistoricalBattleStepsInFlightAndRewindsAfterFinalSnapshot()
        {
            string source=Environment.GetEnvironmentVariable("ASTRAL_REPLAY_TEST_PACKAGE");
            string store=Environment.GetEnvironmentVariable("ASTRAL_REPLAY_TEST_HISTORY_STORE");
            string key=Environment.GetEnvironmentVariable("ASTRAL_REPLAY_TEST_PUBLIC_KEY");
            string tape=Environment.GetEnvironmentVariable("ASTRAL_REPLAY_TEST_TOWER_TAPE");
            string detail=Environment.GetEnvironmentVariable("ASTRAL_REPLAY_TEST_TOWER_DETAIL");
            if(new[]{source,store,key,tape,detail}.Any(string.IsNullOrEmpty))
                Assert.Ignore("Requires the signed historical media and the tape from an actual completed Tower battle.");
            yield return Wait(StepHistoricalBattle(source,store,key,detail,tape),210);
        }

        private static async Task StepHistoricalBattle(string source,string store,string keyPath,string detailPath,string tapePath)
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(202));
            using var scope=new BindingScope(timeout.Token);
            using var current=new YooAssetService();
            await current.InitializeAsync(scope.Token,source);
            var currentManifest=HotUpdateManifest.Parse((await current.LoadAsync<TextAsset>("code/manifest",scope)).bytes);
            var baseline=new PlayerBaseline{baselineId=currentManifest.baselineId,platform=currentManifest.platform,architecture=currentManifest.architecture};
            var active=JsonUtility.FromJson<ArchiveIdentity>(File.ReadAllText(Path.Combine(source,"../../",ReplayArchiveCheck.IdentityFile)));
            var key=JsonUtility.FromJson<PublicKey>(File.ReadAllText(keyPath));
            var publicKey=new RSAParameters{Modulus=Convert.FromBase64String(key.modulus),Exponent=Convert.FromBase64String(key.exponent)};
            string cache=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/ReplayStep",Guid.NewGuid().ToString("N")));
            var detail=JObject.Parse(File.ReadAllText(detailPath));
            var frames=JArray.Parse(File.ReadAllText(tapePath));
            string oldId=(string)detail["presentation"]["archiveId"];
            Assert.That(oldId,Is.Not.EqualTo(active.archiveId));
            using var archives=new ReplayArchives(current,new CurrentPresentation(active.archiveId),store,baseline,publicKey,cache);
            var lease=await archives.OpenAsync(oldId,scope.Token);
            try
            {
                var prefab=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/ReplayBar.prefab");
                var labels=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/BattleRecordText.json");
                var copy=JArray.FromObject(JObject.Parse(labels.text)["rows"]).ToDictionary(row=>(string)row["key"],row=>(string)row["text"]);
                var data=BattleReplayData.Parse(detail.ToString(),frames.ToString(),lease.ArchiveId);
                await BattleOnlineLaunch.LoadReplayAsync(lease.Assets,lease.Scenes,data,prefab,id=>copy[id],scope.Token);
                var battle=SceneManager.GetActiveScene();
                var roots=battle.GetRootGameObjects();
                var hud=roots.SelectMany(root=>root.GetComponentsInChildren<BattleHudPreview>()).Single();
                var bar=roots.SelectMany(root=>root.GetComponentsInChildren<BindingMap>()).Single(map=>map.name=="ReplayBar");
                var previous=bar.Require<GameButton>("previous");
                var next=bar.Require<GameButton>("next");
                var pause=bar.Require<GameButton>("pause");
                var hudBindings=(BindingMap)typeof(BattleHudPreview).GetField("hud",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(hud);
                var pauseMenu=hudBindings.Require<GameButton>("pause");
                var options=roots.SelectMany(root=>root.GetComponentsInChildren<Transform>(true)).Single(item=>item.name=="ReplayOptions");
                GameButton Option(string name)=>options.GetComponentsInChildren<GameButton>(true).Single(button=>button.name==name);
                string capture=Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
                async Task Capture(string name,bool checkBackdrop=false)
                {
                    if(string.IsNullOrEmpty(capture))return;
                    // CaptureBattle turns off the scaler while rendering an explicit target.
                    var framesToRender=ArenaDraftOnlineTests.CaptureBattle(battle,hud,name,1920,1080,
                        captureFolder:capture,checkBackdrop:checkBackdrop);
                    using var enumerator=framesToRender as IDisposable;
                    while(framesToRender.MoveNext())
                    {
                        timeout.Token.ThrowIfCancellationRequested();
                        await Task.Yield();
                    }
                }
                while(!hud.IsPlayingSkill) { timeout.Token.ThrowIfCancellationRequested();await Task.Yield(); }
                Assert.That(pauseMenu.isActiveAndEnabled&&pauseMenu.interactable,Is.True,"The authored top-right Pause stays usable in replay.");
                Assert.That(options.gameObject.activeInHierarchy,Is.False);
                float originalTimeScale=Time.timeScale;
                pauseMenu.onClick.Invoke();
                Assert.That(options.gameObject.activeInHierarchy&&hud.IsPaused,Is.True);
                var speed=Option("ReplayWaitSpeed");
                string SpeedLabel()=>speed.GetComponentInChildren<GameText>(true).text;
                Assert.That(SpeedLabel(),Is.EqualTo(string.Format(CultureInfo.InvariantCulture,copy["record.waitSpeed"],1)));
                foreach(int multiplier in new[]{2,4,1})
                {
                    speed.onClick.Invoke();
                    Assert.That(SpeedLabel(),Is.EqualTo(string.Format(CultureInfo.InvariantCulture,copy["record.waitSpeed"],multiplier)));
                    Assert.That(hud.IsPaused,Is.True);
                }
                Assert.That(Time.timeScale,Is.EqualTo(originalTimeScale));
                await Capture("HistoricalReplayOptions");
                Option("ReplayContinue").onClick.Invoke();
                Assert.That(options.gameObject.activeInHierarchy||hud.IsPaused,Is.False);
                pause.onClick.Invoke();
                pauseMenu.onClick.Invoke();
                Assert.That(options.gameObject.activeInHierarchy,Is.True);
                Option("ReplayContinue").onClick.Invoke();
                Assert.That(hud.IsPaused,Is.True,"Returning to replay preserves the existing bottom-bar pause.");
                await Capture("HistoricalReplayInFlight");
                Assert.That(hud.IsPlayingSkill,Is.True,"Pause must preserve a genuinely in-flight skill.");
                ulong Cursor(int index)=>(ulong)frames[index]["update"]["snapshot"]["lastEventSequence"];
                int action=Enumerable.Range(1,frames.Count-1).First(i=>Cursor(i)==hud.SimulationSnapshot.LastEventSequence);
                next.onClick.Invoke();
                Assert.That(hud.IsPlayingSkill,Is.False,"Single-step immediately ends the current skill presentation.");
                Assert.That(hud.SimulationSnapshot.LastEventSequence,Is.EqualTo(Cursor(action+1)));
                Assert.That(hud.IsPaused,Is.True,"Single-step holds its selected operation until resume.");
                previous.onClick.Invoke();
                Assert.That(hud.SimulationSnapshot.LastEventSequence,Is.EqualTo(Cursor(action)));
                for(int i=action+1;i<frames.Count;i++)
                {
                    next.onClick.Invoke();
                    Assert.That(hud.SimulationSnapshot.LastEventSequence,Is.EqualTo(Cursor(i)));
                }
                Assert.That(hud.SimulationSnapshot.LastEventSequence,Is.EqualTo((ulong)detail["result"]["lastEventSequence"]));
                Assert.That((int)hud.SimulationSnapshot.Outcome,Is.EqualTo((int)detail["result"]["outcome"]));
                Assert.That(next.interactable,Is.False);
                bool ResultVisible()=>battle.GetRootGameObjects().Any(root=>root.GetComponentsInChildren<BindingMap>()
                    .Any(map=>map.isActiveAndEnabled&&map.name==NodeLabel.Format("BattleResult")));
                Assert.That(ResultVisible(),Is.True,"A paused step to the end still presents the recorded result.");
                await Capture("HistoricalReplayTerminal");
                previous.onClick.Invoke();
                Assert.That(hud.SimulationSnapshot.LastEventSequence,Is.EqualTo(Cursor(frames.Count-2)));
                Assert.That(ResultVisible(),Is.False,"Rewind releases the result overlay immediately.");
                await Capture("HistoricalReplayRewind",checkBackdrop:true);
                if(!string.IsNullOrEmpty(capture))
                {
                    Directory.CreateDirectory(capture);
                    File.WriteAllText(Path.Combine(capture,"HistoricalBattleStep.json"),new JObject
                    {
                        ["archiveId"]=lease.ArchiveId,["record"]=(string)detail["record"]["number"],
                        ["recordedFrames"]=frames.Count,["terminalCursor"]=Cursor(frames.Count-1),
                        ["rewindCursor"]=hud.SimulationSnapshot.LastEventSequence,["pausedResultVisible"]=true,
                        ["rewindResultVisible"]=ResultVisible(),["topPauseMenuVerified"]=true
                    }.ToString());
                }
                pauseMenu.onClick.Invoke();
                Option("ReplayExit").onClick.Invoke();
                while(BattleOnlineLaunch.IsActive) { timeout.Token.ThrowIfCancellationRequested();await Task.Yield(); }
            }
            finally
            {
                await BattleOnlineLaunch.ShutdownAsync();
                await lease.CloseAsync();
                if(Directory.Exists(cache))Directory.Delete(cache);
            }
        }
#endif

        private static async Task OpenHistoricalScene(string source, string store, string keyPath)
        {
            string cache = Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/HistoricalReplay", Guid.NewGuid().ToString("N")));
            string pointerPath = Path.Combine(store, "active-release");
            byte[] pointer = File.ReadAllBytes(pointerPath);
            long version = long.Parse(File.ReadAllLines(pointerPath)[0], CultureInfo.InvariantCulture);
            string archiveId = ReplayArchiveCheck.ReadHint(store, version);
            string activeIdentity = Path.Combine(source, "../../", ReplayArchiveCheck.IdentityFile);
            string activeId = JsonUtility.FromJson<ArchiveIdentity>(File.ReadAllText(activeIdentity)).archiveId;
            Assert.That(archiveId, Is.Not.EqualTo(activeId));
            var key = JsonUtility.FromJson<PublicKey>(File.ReadAllText(keyPath));
            var publicKey = new RSAParameters
            {
                Modulus = Convert.FromBase64String(key.modulus),
                Exponent = Convert.FromBase64String(key.exponent)
            };

            using var current = new YooAssetService();
            using var scope = new BindingScope(default);
            await current.InitializeAsync(scope.Token, source);
            var before = await current.LoadAsync<TextAsset>("code/manifest", scope);
            var currentManifest = HotUpdateManifest.Parse(before.bytes);
            var baseline = new PlayerBaseline
            {
                baselineId = currentManifest.baselineId,
                platform = currentManifest.platform,
                architecture = currentManifest.architecture
            };
            using var archives = new ReplayArchives(current, new CurrentPresentation(activeId), store, baseline, publicKey, cache);
            Assert.That(archives.CanOpen(archiveId), Is.True);
            var lease = await archives.OpenAsync(archiveId, scope.Token);
            try
            {
                Assert.That(lease.ArchiveId, Is.EqualTo(archiveId));
                using var playback = new BindingScope(scope.Token);
                var old = await lease.Assets.LoadAsync<TextAsset>("code/manifest", playback);
                Assert.That(HotUpdateManifest.Parse(old.bytes).baselineId, Is.Not.EqualTo(baseline.baselineId));
                var prepared = BattleOnlineLaunch.BeginPreload(lease.Assets, lease.Scenes, playback.Token);
                Assert.That(prepared, Is.Not.Null);
                try
                {
                    double deadline = Time.realtimeSinceStartupAsDouble + 45;
                    var scene = SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath);
                    while (!scene.isLoaded && Time.realtimeSinceStartupAsDouble < deadline)
                    {
                        await Task.Yield();
                        scene = SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath);
                    }
                    Assert.That(scene.isLoaded && scene.GetRootGameObjects().Length > 0, Is.True);
                    Assert.That(scene.GetRootGameObjects().All(root => !root.activeSelf), Is.True,
                        "Prepare the real historical scene without starting the standalone preview.");
                }
                finally { await BattleOnlineLaunch.ShutdownAsync(); }
                Assert.That(SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath).isLoaded, Is.False);
            }
            finally
            {
                await lease.CloseAsync();
                if (Directory.Exists(cache))
                    Directory.Delete(cache);
            }
            var after = await current.LoadAsync<TextAsset>("code/manifest", scope);
            Assert.That(after && after.text == before.text, Is.True);
            Assert.That(File.ReadAllBytes(pointerPath), Is.EqualTo(pointer));
        }

        [Serializable] private sealed class ArchiveIdentity { public string archiveId; }
        [Serializable] private sealed class PublicKey { public string modulus; public string exponent; }

        private static IEnumerator Wait(Task task, double timeoutSeconds = 45)
        {
            double deadline=Time.realtimeSinceStartupAsDouble+timeoutSeconds;
            while(!task.IsCompleted&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            Assert.That(task.IsCompleted,Is.True,"Native archive operation timed out.");task.GetAwaiter().GetResult();
        }
    }
}
