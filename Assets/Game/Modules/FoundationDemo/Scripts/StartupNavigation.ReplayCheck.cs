using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Mail;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.Scripting;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        [Serializable, Preserve] private sealed class ReplayCheckInput
        {
            public string bearer,playerId,playerName,output,arenaId,towerId,arenaArchive,towerArchive,currentArchive,isolationDbName,isolationConfigSha256;
            public int relayPort,upstreamPort,isolationProcessId;
        }
        private static ReplayCheckInput replayCheckInput;
        internal static bool ReplayCheckRequested => !Application.isEditor && Debug.isDebugBuild &&
            Array.IndexOf(Environment.GetCommandLineArgs(),"-astral-replay-check")>=0;

        private static GameAccountSession ReadReplayCheckAccount()
        {
            if(!ReplayCheckRequested)return null;
            string value=Environment.GetEnvironmentVariable("ASTRAL_REPLAY_QA_FIXTURE");
            Environment.SetEnvironmentVariable("ASTRAL_REPLAY_QA_FIXTURE",null);
            var f=replayCheckInput=JsonUtility.FromJson<ReplayCheckInput>(value??"");
            if(f==null||string.IsNullOrEmpty(f.bearer)||!Guid.TryParseExact(f.playerId,"N",out _)||
                !(f.playerName?.StartsWith("ReplayQA",StringComparison.Ordinal)==true||f.playerName?.StartsWith("TowerQA",StringComparison.Ordinal)==true))
                throw new InvalidOperationException("Replay verification requires an isolated authenticated ReplayQA or TowerQA fixture.");
            return new GameAccountSession(f.bearer,f.playerId,f.playerName,"c1001");
        }

        internal async void StartReplayCheck(CancellationToken lifetimeToken)
        {
            if(!ReplayCheckRequested)return;
            var f=replayCheckInput;
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
            deadline.CancelAfter(TimeSpan.FromMinutes(30));var ct=deadline.Token;
            var proof=new JObject{["status"]="running",["checks"]=new JArray()};
            var checks=(JArray)proof["checks"];
            string output=null;bool outputAllowed=false;
            try
            {
                if(f==null||!endpoint.IsLoopback||endpoint.Port!=f.relayPort||f.relayPort<7850||f.relayPort>7899||f.relayPort==7852||
                    f.upstreamPort<7850||f.upstreamPort>7899||f.upstreamPort==7852||f.upstreamPort==f.relayPort||f.isolationProcessId<1||
                    !(f.isolationDbName?.StartsWith("replay_qa_",StringComparison.Ordinal)==true||f.isolationDbName?.StartsWith("battle_record_",StringComparison.Ordinal)==true)||f.isolationConfigSha256?.Length!=64||
                    api.Player?.id!=f.playerId||api.Player.displayName!=f.playerName||string.IsNullOrEmpty(currentPresentation?.ArchiveId))
                    throw new InvalidOperationException("Replay verification requires its explicit loopback read-only relay, signed content, and isolated account.");
                output=Path.GetFullPath(f.output??"");
                string workspace=Path.GetFullPath("D:/UnityProjects/AstralOath/.artifacts/");
                string data=Path.GetFullPath("D:/AstralOathData/");
                if(!output.StartsWith(workspace,StringComparison.OrdinalIgnoreCase)&&!output.StartsWith(data,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Replay captures must stay in the D drive artifact workspace.");
                for(string part=output;!string.IsNullOrEmpty(part);part=Path.GetDirectoryName(part))
                    if(Directory.Exists(part)&&(File.GetAttributes(part)&FileAttributes.ReparsePoint)!=0)
                        throw new InvalidOperationException("Linked capture output paths are not allowed.");
                outputAllowed=true;
                if(File.Exists(Path.Combine(output,"ReplayCheck.json")))throw new IOException("Replay verification output already exists.");
                Directory.CreateDirectory(output);Application.runInBackground=true;
                if(f.currentArchive!=currentPresentation.ArchiveId)throw new InvalidDataException("The expected current archive is not the Player's actual signed presentation.");
                string expectedCache=Path.GetFullPath(Path.Combine(output,"ReplayCache"));
                if(replayArchives==null||!string.Equals((string)Field(replayArchives,"cache"),expectedCache,StringComparison.OrdinalIgnoreCase)||Directory.Exists(expectedCache))
                    throw new InvalidDataException("Native history acceptance requires the actual provider to use a fresh isolated output cache.");
                proof["cacheWasFresh"]=true;
                proof["currentArchive"]=currentPresentation.ArchiveId;proof["historicalArchiveExercised"]=false;
                proof["graphics"]=SystemInfo.graphicsDeviceType.ToString();
                if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
                    throw new InvalidOperationException("A graphics Player is required; a null renderer cannot verify replay presentation.");
                await Task.Delay(800,ct);await Until(()=>!openingAttendance);
                if(attendancePanel?.IsOpen==true)
                {
                    var calendar=attendancePanel.Parent.GetComponentsInChildren<BindingMap>()
                        .First(map=>map.name.Split('(')[0]=="MerurinAttendance");
                    await ReplayClickAsync(calendar.Require<GameButton>("confirm"),ct);await Until(()=>attendancePanel?.IsOpen!=true);
                }
                using var records=new BattleRecordApi(endpoint,await socialBearer(ct));
                var arena=await records.DetailAsync(RecordId(f.arenaId),ct);
                var tower=await records.DetailAsync(RecordId(f.towerId),ct);
                if(f.arenaId==f.towerId)throw new InvalidDataException("Two actual source battles are required.");
                VerifySource(arena,"arena",f.arenaArchive);VerifySource(tower,"tower",f.towerArchive);
                if(f.arenaArchive==currentPresentation.ArchiveId&&f.towerArchive==currentPresentation.ArchiveId)
                    throw new InvalidDataException("History acceptance requires at least one actual different signed archive.");
                string arenaTape=await records.TapeAsync(f.arenaId,ct),towerTape=await records.TapeAsync(f.towerId,ct);
                if(!JArray.Parse(arenaTape).OfType<JObject>().Any(x=>(long?)x["decisionMilliseconds"]>=1000))
                    throw new InvalidDataException("The actual arena tape needs a recorded decision of at least one second for visible timing measurement; create a new real battle.");
                var before=await ReadFeature<MailSummary>("/api/mail/summary",null,ct);
                var wallet=JObject.FromObject(before.balances);
                // The relay enforces and records every HTTP method from this point. No write is needed for replay.
                File.WriteAllText(Path.Combine(output,"ReadOnlyArmed.flag"),DateTime.UtcNow.ToString("O"));
                await ReturnToDirectory();
                var directoryMap=parent.GetComponentsInChildren<BindingMap>()
                    .Single(map=>map.gameObject.activeInHierarchy&&map.name.Split('(')[0]=="ArenaDirectory");
                await ReplayClickAsync(directoryMap.Require<GameButton>("records"),ct);await Until(()=>RecordsMap()!=null&&PageReady(RecordsMap()));
                await Capture("RecordsEntry");
                await CheckBattle(arena,arenaTape,"Arena",true);
                await CheckBattle(tower,towerTape,"Tower",false);
                var after=await ReadFeature<MailSummary>("/api/mail/summary",null,ct);
                if(!JToken.DeepEquals(wallet,JObject.FromObject(after.balances)))
                    throw new InvalidDataException("Account wallet changed during read-only replay verification.");
                if(Hash(arena.ToString())!=Hash((await records.DetailAsync(f.arenaId,ct)).ToString())||
                    Hash(tower.ToString())!=Hash((await records.DetailAsync(f.towerId,ct)).ToString())||
                    Hash(arenaTape)!=Hash(await records.TapeAsync(f.arenaId,ct))||Hash(towerTape)!=Hash(await records.TapeAsync(f.towerId,ct)))
                    throw new InvalidDataException("A source result or its authoritative tape changed during playback.");
                proof["walletUnchanged"]=true;proof["sourceTapeUnchanged"]=true;proof["status"]="passed";
                proof["endedUtc"]=DateTime.UtcNow.ToString("O");
                File.WriteAllText(Path.Combine(output,"ReplayCheck.json"),proof.ToString());
                Debug.Log("ASTRAL_REPLAY_CHECK_OK modes=arena,tower sourceImmutable=true walletUnchanged=true");
                Application.Quit(0);

                async Task CheckBattle(JObject detail,string tape,string prefix,bool measure)
                {
                    string number=(string)detail["record"]["number"];
                    var row=await FindRecord(number);await ReplayClickAsync(row.Require<GameButton>("result"),ct);
                    await Until(()=>RecordsMap()?.Require<GameObject>("detail").activeInHierarchy==true);
                    var page=RecordsMap();await Capture(prefix+"Result");
                    var play=page.Require<GameButton>("detailReplay");
                    if(!play.interactable)throw new InvalidDataException("The real record is not available for its exact signed archive.");
                    var previousLaunch=replayLaunch;
                    await ReplayClickAsync(play,ct);
                    await Until(()=>replayLaunch!=null&&replayLaunch!=previousLaunch&&
                        (replayLaunch.IsFaulted||replayLaunch.IsCanceled||(BattleOnlineLaunch.IsActive&&SceneManager.GetActiveScene().path==BattleOnlineLaunch.ScenePath&&
                         ReplayMap()!=null&&returnToRecords&&replayLaunch.IsCompleted)));
                    await replayLaunch;
                    var hud=Hud();var replay=Replay(hud);var clock=(ReplayClock)Field(replay,"Clock");
                    var nativeActors=SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(go=>go.GetComponentsInChildren<BattlePreviewActor>()).ToArray();
                    int meshes=nativeActors.SelectMany(actor=>actor.GetComponentsInChildren<MeshFilter>()).Count(mesh=>mesh.sharedMesh&&mesh.sharedMesh.vertexCount>0);
                    if(meshes==0)throw new InvalidDataException("The native battle loaded no character meshes.");
                    var evidence=new JObject{["characterMeshes"]=meshes,["mode"]=(string)detail["record"]["mode"],["number"]=number,
                        ["archive"]=(string)detail["presentation"]["archiveId"],["detailSha256"]=Hash(detail.ToString()),["tapeSha256"]=Hash(tape)};
                    bool historical=(string)detail["presentation"]["archiveId"]!=currentPresentation.ArchiveId;
                    evidence["historical"]=historical;
                    if(historical)
                    {
                        if(replayLease==null||replayLease.ArchiveId!=(string)detail["presentation"]["archiveId"]||
                            ReferenceEquals(replayLease.Assets,assets)||ReferenceEquals(replayLease.Scenes,scenes)||
                            (string)Field(replayLease.Assets,"packageId")!="ReplayArchive")
                            throw new InvalidDataException("Historical replay did not acquire the actual independent signed ReplayArchive assets and scenes.");
                        evidence["packageNamespace"]="ReplayArchive";
                        evidence["remoteArchiveCached"]=Directory.Exists(Path.Combine(expectedCache,"Archives",replayLease.ArchiveId));
                        proof["historicalArchiveExercised"]=true;
                    }
                    checks.Add(evidence);await Capture(prefix+"Replay");
                    var bar=ReplayMap();
                    if(clock.Speed!=1)throw new InvalidDataException("Replay skipped original waiting by default.");
                    if(measure)
                    {
                        await Until(()=>clock.RemainingSeconds>=.8&&Index(replay)>=1);
                        await ReplayClickAsync(bar.Require<GameButton>("pause"),ct);await Until(()=>clock.Paused&&hud.IsPaused);
                        double held=clock.RemainingSeconds;int index=Index(replay);ulong seq=hud.SimulationSnapshot.LastEventSequence;
                        await Task.Delay(1100,ct);
                        if(Math.Abs(clock.RemainingSeconds-held)>.04||Index(replay)!=index||hud.SimulationSnapshot.LastEventSequence!=seq)
                            throw new InvalidDataException("Pause did not freeze native waiting and event consumption.");
                        evidence["pausedSeconds"]=1.1;await Capture(prefix+"Paused");
                        var options=await OpenReplayOptions(hud);
                        var speed=ReplayOption(options,"ReplayWaitSpeed");
                        await ReplayClickAsync(speed,ct);if(clock.Speed!=2)throw new InvalidDataException("Waiting speed did not become two.");
                        await Capture(prefix+"WaitTwo");await ReplayClickAsync(speed,ct);
                        if(clock.Speed!=4)throw new InvalidDataException("Waiting speed did not become four.");
                        await Capture(prefix+"WaitFour");await ReplayClickAsync(speed,ct);
                        if(clock.Speed!=1)throw new InvalidDataException("Waiting speed did not return to original timing.");
                        await ReplayClickAsync(ReplayOption(options,"ReplayContinue"),ct);
                        if(!clock.Paused||!hud.IsPaused)throw new InvalidDataException("The options menu changed the prior replay pause.");
                        await ReplayClickAsync(bar.Require<GameButton>("pause"),ct);await Until(()=>!clock.Paused&&!hud.IsPaused);
                        double resumed=clock.RemainingSeconds;
                        // The replay clock starts counting only after the archived turn entry finishes.
                        await Until(()=>Index(replay)!=index||clock.RemainingSeconds<resumed-.06);
                        if(Index(replay)!=index||clock.RemainingSeconds<.55)
                            throw new InvalidDataException("The recorded wait ended before its resumed timing sample.");
                        double started=Time.realtimeSinceStartupAsDouble,remaining=clock.RemainingSeconds;
                        await Task.Delay(350,ct);double elapsed=Time.realtimeSinceStartupAsDouble-started,consumed=remaining-clock.RemainingSeconds;
                        if(consumed<.12||consumed>elapsed+.25||Index(replay)!=index)
                            throw new InvalidDataException("Original recorded waiting did not advance with native real time.");
                        evidence["wallSeconds"]=elapsed;evidence["waitConsumedSeconds"]=consumed;
                    }
                    // Fast-forward is explicit and affects only the remaining recorded waits.
                    var fastForward=await OpenReplayOptions(hud);
                    while(clock.Speed!=4)await ReplayClickAsync(ReplayOption(fastForward,"ReplayWaitSpeed"),ct);
                    await ReplayClickAsync(ReplayOption(fastForward,"ReplayContinue"),ct);
                    int count=(int)Property(Field(replay,"Data"),"Count");
                    await Until(()=>Index(replay)==count&&hud.SimulationSnapshot.Outcome!=(AstralOath.Shared.Battle.BattleOutcome)0&&!hud.IsPlayingSkill);
                    await Task.Delay(900,ct);await Capture(prefix+"Complete");
                    evidence["framesConsumed"]=Index(replay);evidence["frameCount"]=count;
                    evidence["skillVoices"]=hud.StartedSkillVoices;evidence["skillSounds"]=hud.StartedSkillSounds;evidence["hitSounds"]=hud.StartedHitSounds;
                    if(hud.SimulationSnapshot.LastEventSequence!=(ulong)detail["result"]["lastEventSequence"]||
                        (int)hud.SimulationSnapshot.Outcome!=(int)detail["result"]["outcome"])
                        throw new InvalidDataException("Native replay did not reach the authoritative final event and outcome.");
                    var nativeSnapshot=JObject.FromObject(hud.SimulationSnapshot,JsonSerializer.Create(new JsonSerializerSettings { ContractResolver=new CamelCasePropertyNamesContractResolver() }));
                    if(!JToken.DeepEquals(nativeSnapshot,detail["result"]))throw new InvalidDataException("The full native final snapshot differs from the recorded authoritative result.");
                    evidence["fullSnapshotMatched"]=true;
                    GameButton leave;
                    if(ReplayHit(ReplayTopPause(hud)))
                        leave=ReplayOption(await OpenReplayOptions(hud),"ReplayExit");
                    else
                    {
                        BindingMap terminal=null;
                        await Until(()=>(terminal=SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(go=>go.GetComponentsInChildren<BindingMap>()).FirstOrDefault(m=>m.name==NodeLabel.Format("BattleResult")))&&ReplayHit(terminal.Require<GameButton>("confirm")));
                        leave=terminal.Require<GameButton>("confirm");
                    }
                    await ReplayClickAsync(leave,ct);await Until(()=>!BattleOnlineLaunch.IsActive&&RecordsMap()!=null&&PageReady(RecordsMap()));
                    await (replayCleanup??Task.CompletedTask);await Capture(prefix+"Returned");
                    row=await FindRecord(number);await ReplayClickAsync(row.Require<GameButton>("replay"),ct);
                    await Until(()=>BattleOnlineLaunch.IsActive&&ReplayMap()!=null&&returnToRecords&&replayLaunch.IsCompleted);
                    var reopened=Replay(Hud());
                    if(ReferenceEquals(replay,reopened)||Index(reopened)>=count&&count>1)
                        throw new InvalidDataException("Reopening reused an exhausted or disposed playback session.");
                    await Capture(prefix+"Reopened");
                    await ReplayClickAsync(ReplayOption(await OpenReplayOptions(Hud()),"ReplayExit"),ct);
                    await Until(()=>!BattleOnlineLaunch.IsActive&&RecordsMap()!=null&&PageReady(RecordsMap()));
                    await (replayCleanup??Task.CompletedTask);evidence["reopened"]=true;
                }
                async Task<BindingMap> FindRecord(string number)
                {
                    for(int page=0;page<50;page++)
                    {
                        var map=RecordsMap();await Until(()=>PageReady(map));
                        var row=map.Require<ScrollRect>("list").content.Cast<Transform>().Where(t=>t.gameObject.activeSelf)
                            .Select(t=>t.GetComponent<BindingMap>()).FirstOrDefault(m=>m&&m.Require<GameText>("number").text.EndsWith(number,StringComparison.Ordinal));
                        if(row)
                        {
                            var scroll=map.Require<ScrollRect>("list");scroll.StopMovement();
                            scroll.verticalNormalizedPosition=1-Mathf.Clamp01((float)row.transform.GetSiblingIndex()/Math.Max(1,scroll.content.childCount-1));
                            Canvas.ForceUpdateCanvases();await Task.Delay(100,ct);return row;
                        }
                        var next=map.Require<GameButton>("next");if(!next.interactable)break;
                        string previous=map.Require<GameText>("page").text;await ReplayClickAsync(next,ct);
                        await Until(()=>map.Require<GameText>("page").text!=previous&&PageReady(map));
                    }
                    throw new InvalidDataException("The actual fixture record was absent from the bounded own-history pages.");
                }
                BindingMap RecordsMap()=>parent.GetComponentsInChildren<BindingMap>().FirstOrDefault(m=>m.gameObject.activeInHierarchy&&m.name.Split('(')[0]=="BattleRecords");
                bool PageReady(BindingMap map)=>map&&map.Require<GameButton>("mine").interactable;
                BindingMap ReplayMap()=>SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(go=>go.GetComponentsInChildren<BindingMap>()).FirstOrDefault(m=>m.gameObject.activeInHierarchy&&m.name=="ReplayBar");
                BattleHudPreview Hud()=>SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(go=>go.GetComponentsInChildren<BattleHudPreview>()).Single();
                GameButton ReplayTopPause(BattleHudPreview hud)=>((BindingMap)Field(hud,"hud")).Require<GameButton>("pause");
                GameButton ReplayOption(Transform options,string name)=>options.GetComponentsInChildren<GameButton>()
                    .Single(button=>button.name==name);
                async Task<Transform> OpenReplayOptions(BattleHudPreview hud)
                {
                    await ReplayClickAsync(ReplayTopPause(hud),ct);
                    Transform options=null;
                    await Until(()=>(options=SceneManager.GetActiveScene().GetRootGameObjects()
                        .SelectMany(go=>go.GetComponentsInChildren<Transform>()).FirstOrDefault(item=>item.name=="ReplayOptions")));
                    return options;
                }
                async Task Until(Func<bool> ready){while(!ready()){ct.ThrowIfCancellationRequested();await Task.Delay(35,ct);}}
                async Task Capture(string name)
                {
                    await Task.Delay(180,ct);Canvas.ForceUpdateCanvases();string path=Path.Combine(output,name+".png");
                    if(File.Exists(path))throw new IOException("Replay capture already exists.");
                    ScreenCapture.CaptureScreenshot(path);await Until(()=>File.Exists(path)&&new FileInfo(path).Length>1024);
                }
            }
            catch(OperationCanceledException)when(lifetimeToken.IsCancellationRequested){}
            catch(Exception e)
            {
                proof["status"]="failed";proof["failureType"]=e.GetType().Name;proof["failure"]=e.Message;
                if(outputAllowed&&output!=null&&Directory.Exists(output))File.WriteAllText(Path.Combine(output,"ReplayCheck.json"),proof.ToString());
                Debug.LogException(e);Application.Quit(1);
            }
            finally{replayCheckInput=null;}
        }
        private static void VerifySource(JObject detail,string mode,string archive)
        {
            if((string)detail["record"]?["mode"]!=mode||(int?)detail["record"]?["outcome"]==0||
                (bool?)detail["record"]?["replayAvailable"]!=true||archive?.Length!=32||
                (string)detail["presentation"]?["archiveId"]!=archive)
                throw new InvalidDataException("The supplied record is not an actual completed battle with its frozen signed archive.");
        }
        private static string RecordId(string id)=>ulong.TryParse(id,NumberStyles.None,CultureInfo.InvariantCulture,out var value)&&value>0?id:throw new InvalidDataException("A real positive battle record ID is required.");
        private static async Task ReplayClickAsync(GameButton button,CancellationToken ct)
        {
            double started=Time.realtimeSinceStartupAsDouble;
            while(!ReplayHit(button))
            {
                if(Time.realtimeSinceStartupAsDouble-started>4)throw new InvalidOperationException("The real UI control is blocked or outside the pointer hit area.");
                await Task.Delay(35,ct);
            }
            var data=ReplayPointer(button);
            ExecuteEvents.Execute<IPointerClickHandler>(button.gameObject,data,ExecuteEvents.pointerClickHandler);
        }
        private static PointerEventData ReplayPointer(GameButton button)
        {
            var canvas=button.GetComponentInParent<Canvas>();var rect=(RectTransform)button.transform;
            var camera=canvas&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
            return new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,
                position=RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center))};
        }
        private static bool ReplayHit(GameButton button)
        {
            if(!button||!button.isActiveAndEnabled||!button.IsInteractable()||EventSystem.current==null)return false;
            Canvas.ForceUpdateCanvases();var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(ReplayPointer(button),hits);
            return hits.Count>0&&hits[0].gameObject.GetComponentInParent<GameButton>()==button;
        }
        private static object Replay(BattleHudPreview hud)=>Property(Field(hud,"online"),"Replay");
        private static int Index(object replay)=>(int)Property(replay,"CurrentIndex");
        private static object Field(object value,string name)=>value.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)?.GetValue(value)??throw new MissingFieldException(name);
        private static object Property(object value,string name)=>value.GetType().GetProperty(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)?.GetValue(value)??throw new MissingMemberException(name);
        private static string Hash(string value){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","").ToLowerInvariant();}
    }
}
