using System;
using AstralOath.Client.CharacterPresentation;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    // Explicit development acceptance only. Reads immutable HTTP exports; never signs in or calls a game API.
    internal static class CloudReplayProbe
    {
        private const string Archive="18088aefe2db47279f8e60bfa281d41d";
        private const string DetailSha="a089c6739b07d55b18d281d6e2ac390ce26441fd5de1949b047b4378d1706b66";
        private const string TapeSha="753f5f036eaf729075efc36d356f2e22d86e01d03608a7aa462ac662250629f4";
        private const long MinimumFreeBytes=12L*1024*1024*1024;
        private const string ArtifactRoot="Dec9Replay";

        internal static bool Requested(GameLaunchContext context)=>!Application.isEditor&&Debug.isDebugBuild&&!context.ShowHome&&
            Array.IndexOf(Environment.GetCommandLineArgs(),"-astral-startup-smoke")>=0&&
            Array.IndexOf(Environment.GetCommandLineArgs(),"-astral-cloud-replay-probe")>=0;

        internal static async Task RunAsync(GameLaunchContext context,BindingScope parent)
        {
            if(!Requested(context))throw new InvalidOperationException("Cloud replay probe requires development startup-smoke mode.");
            var input=ReadInput(Environment.GetEnvironmentVariable("ASTRAL_CLOUD_REPLAY_INPUT"));
            string output=RequireFreshDirectory(Environment.GetEnvironmentVariable("ASTRAL_CLOUD_REPLAY_OUTPUT"));
            string cache=RequireFreshDirectory(Environment.GetEnvironmentVariable("ASTRAL_REPLAY_CACHE"));
            Require(string.Equals(cache,Path.Combine(output,"ReplayCache"),StringComparison.OrdinalIgnoreCase),"Use this run's own fresh ReplayCache.");
            Require(!BattleOnlineLaunch.IsActive,"Do not take over an existing battle.");
            var current=context.Services.Get<CurrentPresentation>();
            Require(!string.IsNullOrEmpty(current.ArchiveId)&&current.ArchiveId!=Archive,"Historical acceptance must use a different current signed presentation.");
            var provider=context.Services.Get<IReplayArchives>();
            Require(provider.GetType().FullName=="AstralOath.Client.Bootstrap.ReplayArchives","Use the startup-owned production archive provider.");
            Require(string.Equals(Path.GetFullPath((string)Field(provider,"cache")),cache,StringComparison.OrdinalIgnoreCase),"Provider did not use the requested fresh cache.");
            Require(Field(provider,"remote")!=null&&!((IDictionary)Field(provider,"hints")).Contains(Archive),"Cold acceptance must download this history, not borrow an installed release hint.");
            long free=ReadAvailableSpace(provider,cache);
            Require(free>=MinimumFreeBytes,"Cold historical replay needs at least 12 GiB free, separate from current content installation.");
            Directory.CreateDirectory(output);
            var proof=new JObject{["status"]="Preparing",["appVersion"]=Application.version,["currentArchive"]=current.ArchiveId,
                ["historicalArchive"]=Archive,["record"]="00000044",["input"]=new JObject{["detailSha"]=DetailSha,["tapeSha"]=TapeSha,["receiptSha"]=input["receiptSha"]},["accountRequests"]=0,["gameApiRequests"]=0,
                ["cacheWasAbsent"]=true,["availableBytesAtStart"]=free,["audioAuditioned"]=false,["checks"]=new JArray(),
                ["startedUtc"]=DateTime.UtcNow.ToString("O")};
            proof["bootPinnedHistoryOrigin"]=Field(Field(provider,"remote"),"origin").ToString();
            void Save()=>File.WriteAllText(Path.Combine(output,"Receipt.json"),proof.ToString());
            Save();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(parent.Token);
            timeout.CancelAfter(TimeSpan.FromMinutes(40));var ct=timeout.Token;
            IReplayArchiveLease lease=null;BindingScope owner=null;bool sceneAttempted=false;
            var failures=new List<Exception>();var renderErrors=new List<string>();
            void Log(string text,string stack,LogType kind)
            {if((kind==LogType.Error||kind==LogType.Exception||kind==LogType.Assert)&&renderErrors.Count<20)renderErrors.Add(text+"\n"+stack);}
            Application.logMessageReceived+=Log;
            try
            {
                var assets=context.Services.Get<IAssetService>();
                var messages=await DemoMessages.LoadAsync(context.Services.Get<IConfigService>(),parent);
                context.Services.Add<ILocaleService>(new LocaleService(messages,context.TextLocale,context.VoiceLocale,"ja"));
                context.StartupStatus.gameObject.SetActive(false);context.OpenButton.gameObject.SetActive(false);
                Application.runInBackground=true;
                Require(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null,"A graphics Player is required.");
                proof["status"]="DownloadingHistory";Save();
                double downloadStarted=Time.realtimeSinceStartupAsDouble;
                lease=await provider.OpenAsync(Archive,ct);
                proof["historyOpenMilliseconds"]=(Time.realtimeSinceStartupAsDouble-downloadStarted)*1000;
                Require(lease.ArchiveId==Archive&&!ReferenceEquals(lease.Assets,assets)&&
                    (string)Field(lease.Assets,"packageId")=="ReplayArchive","The old battle must use an independent signed historical package.");
                var mount=Directory.GetDirectories(cache).Where(path=>Guid.TryParseExact(Path.GetFileName(path),"N",out _)).Single();
                proof["mountDirectory"]=mount;
                proof["download"]=ReadColdCache(cache);
                proof["firstHistoricalOpenForRecord"]="00000043";
                proof["sharedHistoricalDownloadRecords"]=new JArray("00000043","00000044");
                ((JObject)proof["download"])["sharedArchiveForRecords"]=new JArray("00000043","00000044");
                ((JObject)proof["download"])["measurementStage"]="After first cold Open for original43, before either scene";
                proof["status"]="RenderingHistory";Save();
                owner=new BindingScope(ct);
                var labels=await BattleRecordLabels.LoadAsync(assets,owner,context.TextLocale,context.VoiceLocale);
                var controls=await assets.LoadAsync<GameObject>(ReplayBar.Address,owner);
                var artLifetime = new BindingScope(CancellationToken.None);
                owner.Add(artLifetime.Dispose);
                var characterArt=await CharacterUiArt.CreateAsync(assets,artLifetime);
                sceneAttempted=true;
                proof["rankContext43"]=await RankContextProbe.RunAsync(context,lease,controls,characterArt,labels.Resolve,output,
                    async()=>{await lease.CloseAsync();lease=null;},ct);
                Require(lease==null&&!BattleOnlineLaunch.IsActive,"Original43 must close its scene and history lease before record44.");
                double reopened=Time.realtimeSinceStartupAsDouble;
                lease=await provider.OpenAsync(Archive,ct);
                Require(lease.ArchiveId==Archive&&!ReferenceEquals(lease.Assets,assets)&&
                    (string)Field(lease.Assets,"packageId")=="ReplayArchive","Record44 must remount the same independently verified historical archive.");
                proof["record44HistoricalReopen"]=new JObject{["milliseconds"]=(Time.realtimeSinceStartupAsDouble-reopened)*1000,
                    ["archiveId"]=lease.ArchiveId,["cacheState"]="Archive downloaded for record43; same cache reused",["isSecondColdDownloadClaim"]=false};
                Save();
                var detail=(JObject)input["detail"];var tape=(JArray)input["steps"];
                var data=BattleReplayData.Parse(detail.ToString(),tape.ToString(),lease.ArchiveId);
                var record=detail["record"];string ally=(string)record["ally"]["avatarId"],enemy=(string)record["enemy"]["avatarId"];
                var avatarOwner=new BindingScope(CancellationToken.None);
                owner.Add(avatarOwner.Dispose);
                var faces=await characterArt.AcquireThumbnailsAsync(new[]{ally,enemy},avatarOwner);
                Sprite Face(string id)=>faces.Get(id);
                Require(Face(ally)&&Face(enemy),"Both recorded player avatars must resolve.");
                using var players=new BattleOnlinePlayers((string)record["ally"]["name"],(string)record["enemy"]["name"],ally,enemy,Face(ally),Face(enemy)).OwnArtwork(avatarOwner);
                sceneAttempted=true;
                await BattleOnlineLaunch.LoadReplayAsync(lease.Assets,lease.Scenes,data,controls,labels.Resolve,ct,players);
                var scene=SceneManager.GetActiveScene();
                var hud=scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<BattleHudPreview>()).Single();
                var bar=scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<BindingMap>()).Single(map=>map.name=="ReplayBar");
                var pause=bar.Require<GameButton>("pause");var previous=bar.Require<GameButton>("previous");var next=bar.Require<GameButton>("next");
                var simulation=Field(hud,"simulation");var voice=Field(simulation,"voice");var audio=Field(voice,"service");
                Require((bool)Property(voice,"IsAvailable"),"Historical scene audio is not available.");
                audio.GetType().GetProperty("CapturePerformanceDiagnostics").SetValue(audio,true);
                var meshes=scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<BattlePreviewActor>())
                    .SelectMany(actor=>actor.GetComponentsInChildren<MeshFilter>()).Count(mesh=>mesh.sharedMesh&&mesh.sharedMesh.vertexCount>0);
                Require(meshes>0,"Historical actors have no native mesh geometry.");proof["characterMeshes"]=meshes;
                await Until(()=>previous.IsInteractable()||next.IsInteractable());
                if(!hud.IsPaused)await Click(pause);
                while(previous.IsInteractable())await Click(previous);
                VerifyHeader("Local",players.LocalName,players.LocalAvatar);
                VerifyHeader("Opponent",players.OpponentName,players.OpponentAvatar);
                Match(0);await Capture("Record44Opening");
                for(int i=1;i<tape.Count;i++)
                {
                    await Click(bar.Require<GameButton>(i%2==0?"nextTurn":"next"));Match(i);
                    Require(hud.IsPaused,"Adjacent step must remain paused.");await Task.Delay(150,ct);Match(i);
                    if(i==1)await Capture("Record44NextOperation");
                }
                Require(!next.IsInteractable()&&!bar.Require<GameButton>("nextTurn").IsInteractable(),"Both final forward controls must be disabled.");
                await Capture("Record44CompletedSnapshot");
                await Click(bar.Require<GameButton>("previousTurn"));Match(tape.Count-2);
                Require(hud.SimulationSnapshot.Outcome==AstralOath.Shared.Battle.BattleOutcome.InProgress,"Terminal rewind must restore the previous operation.");
                await Capture("Record44PreviousOperation");
                // Rewind to the first saved frame and exercise the actual recorded waiting/presentation path.
                while(previous.IsInteractable())await Click(previous);
                Match(0);await Click(pause);
                await Until(()=>hud.SimulationSnapshot.LastEventSequence==(ulong)tape.Last["update"]["snapshot"]["lastEventSequence"]&&!hud.IsPlayingSkill,240);
                Match(tape.Count-1);await Task.Delay(1500,ct);await Capture("Record44NaturalResult");
                var keys=((IEnumerable)Field(audio,"diagnosticSoundKeys")).Cast<string>().ToArray();
                proof["audio"]=new JObject{["sourceJapaneseKeys"]=new JArray(keys.Where(key=>key.StartsWith("voc_",StringComparison.Ordinal))),["allResolvedKeys"]=new JArray(keys),["programmerCreateSoundCount"]=(int)Field(audio,"<ProgrammerCreateSoundCount>k__BackingField"),
                    ["skillVoiceStarts"]=hud.StartedSkillVoices,["skillEffectStarts"]=hud.StartedSkillSounds,["subjectiveAudition"]=false};
                Require(hud.StartedSkillVoices>0&&keys.Any(key=>key.StartsWith("voc_",StringComparison.Ordinal)),"Natural playback did not resolve source Japanese audio keys.");
                Require(renderErrors.Count==0,"Rendering logged an error; inspect the original errors.");
                proof["everyFullSnapshotMatched"]=true;proof["bothArrowPairsVerified"]=true;proof["terminalRewindVerified"]=true;
                proof["naturalResumeVerified"]=true;proof["recordedHeadersVerified"]=true;
                Save();

                async Task Until(Func<bool> ready,int seconds=90)
                {
                    double until=Time.realtimeSinceStartupAsDouble+seconds;
                    while(!ready())
                    {ct.ThrowIfCancellationRequested();Require(Time.realtimeSinceStartupAsDouble<until,"Timed out waiting for native replay state.");Require(renderErrors.Count==0,"Native replay emitted an error.");await Task.Delay(25,ct);}
                }
                async Task Click(GameButton button)
                {
                    await Until(()=>Hit(button),5);
                    ExecuteEvents.Execute<IPointerClickHandler>(button.gameObject,Pointer(button),ExecuteEvents.pointerClickHandler);
                    await Task.Yield();
                }
                void Match(int index)
                {
                    var actual=JObject.FromObject(hud.SimulationSnapshot,JsonSerializer.Create(new JsonSerializerSettings{ContractResolver=new CamelCasePropertyNamesContractResolver()}));
                    Require(JToken.DeepEquals(actual,tape[index]["update"]["snapshot"]),"Full snapshot differs at operation "+index);
                    ((JArray)proof["checks"]).Add(new JObject{["operation"]=index,["sequence"]=hud.SimulationSnapshot.LastEventSequence,["paused"]=hud.IsPaused});
                }
                void VerifyHeader(string side,string name,Sprite face)
                {
                    var children=scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<Transform>(true)).ToArray();
                    var label=children.Single(node=>node.name==NodeLabel.Format(side+" Player Name")).GetComponent<GameText>();
                    var image=children.Single(node=>node.name==NodeLabel.Format(side+" Player Avatar")).GetComponent<Image>();
                    Require(label.text==name&&image.sprite==face,"The recorded player header was not rendered.");
                }
                async Task Capture(string name)
                {
                    await Task.Delay(200,ct);Canvas.ForceUpdateCanvases();string path=Path.Combine(output,name+".png");
                    Require(!File.Exists(path),"A native capture already exists.");
                    ScreenCapture.CaptureScreenshot(path);await Until(()=>File.Exists(path)&&new FileInfo(path).Length>1024,15);
                }
            }
            catch(Exception error){failures.Add(error);}
            finally
            {
                bool unloaded=!sceneAttempted;
                try{if(sceneAttempted)await BattleOnlineLaunch.ShutdownAsync();unloaded=!BattleOnlineLaunch.IsActive;proof["sceneUnloaded"]=unloaded;Require(unloaded,"Native battle still owns its scene after shutdown.");}
                catch(Exception error){failures.Add(error);}
                if(unloaded)
                {
                    try{owner?.Dispose();}catch(Exception error){failures.Add(error);}
                    try{if(lease!=null)await lease.CloseAsync();proof["leaseClosed"]=true;}
                    catch(Exception error){failures.Add(error);}
                }
                Application.logMessageReceived-=Log;
                proof["renderErrors"]=new JArray(renderErrors);
                if(renderErrors.Count>0&&failures.Count==0)failures.Add(new InvalidDataException("Native replay or cleanup emitted an error."));
                proof["remainingMounts"]=Directory.Exists(cache)?Directory.GetDirectories(cache).Count(path=>Guid.TryParseExact(Path.GetFileName(path),"N",out _)):0;
                if((int)proof["remainingMounts"]!=0)failures.Add(new InvalidDataException("A historical mount remained after shutdown."));
                proof["status"]=failures.Count==0?"Passed":"Failed";proof["endedUtc"]=DateTime.UtcNow.ToString("O");
                proof["errors"]=new JArray(failures.Select(error=>error.ToString()));Save();
            }
            if(failures.Count>0)throw new AggregateException("Native cloud replay acceptance failed.",failures);
            Debug.Log("ASTRAL_CLOUD_REPLAY_PROBE_OK record=00000044 historical=true gameApiRequests=0");
        }

        private static long ReadAvailableSpace(object provider,string cache)
        {
            var remote=Field(provider,"remote");
            var available=remote==null?null:Field(remote,"availableBytes") as Func<string,long>;
            Require(available!=null,"Use the startup-owned platform disk-space implementation.");
            string directory=Path.GetFullPath(cache);
            while(!Directory.Exists(directory))
            {
                directory=Path.GetDirectoryName(directory);
                Require(!string.IsNullOrEmpty(directory),"A real parent directory is required for the disk budget.");
            }
            return available(directory);
        }

        private static JObject ReadInput(string path)
        {
            string folder=RequireArtifactPath(path);Require(Directory.Exists(folder),"Missing actual HTTP export folder.");
            var receipt=JObject.Parse(Read("CloudReceipt.json",8192));
            Require((bool?)receipt["SameServerBytes"]==true&&(int?)receipt["BattleWrites"]==0&&receipt["Clients"] is JArray clients&&clients.Count==2,"Cloud provenance receipt is incomplete.");
            foreach(string client in new[]{"demo01","demo02"})
            {
                var entry=((JArray)receipt["Clients"]).OfType<JObject>().Single(row=>(string)row["Client"]==client);
                Require((string)entry["Record"]=="00000044"&&(string)entry["Archive"]==Archive&&(int?)entry["FrameCount"]==4&&
                    (bool?)entry["ReplayAvailable"]==true&&EqualSha((string)entry["DetailSha"],DetailSha)&&EqualSha((string)entry["TapeSha"],TapeSha),"The cloud receipt does not match the pinned actual record.");
                Read(client+"Detail.json",4*1024*1024);Read(client+"Tape.json",2*1024*1024);
                Require(Hash(File.ReadAllBytes(Path.Combine(folder,client+"Detail.json")))==DetailSha&&Hash(File.ReadAllBytes(Path.Combine(folder,client+"Tape.json")))==TapeSha,"An actual HTTP response was changed after capture.");
            }
            var detail=JObject.Parse(Read("demo02Detail.json",4*1024*1024));var steps=JObject.Parse(Read("demo02Tape.json",2*1024*1024))["steps"] as JArray;
            Require((string)detail["record"]?["number"]=="00000044"&&(string)detail["presentation"]?["archiveId"]==Archive&&steps?.Count==4,"Only the complete pinned cloud record is allowed.");
            return new JObject{["archive"]=Archive,["frameCount"]=4,["detailSha"]=DetailSha,["tapeSha"]=TapeSha,
                ["receiptSha"]=Hash(File.ReadAllBytes(Path.Combine(folder,"CloudReceipt.json"))),["detail"]=detail,["steps"]=steps};
            string Read(string name,int limit)
            {string file=RequireArtifactPath(Path.Combine(folder,name));Require(new FileInfo(file).Length<=limit,"Cloud input is too large.");return File.ReadAllText(file);}
        }
        private static JObject ReadColdCache(string cache)
        {
            string archive=Path.Combine(cache,"Archives",Archive);
            var release=Directory.GetDirectories(Path.Combine(archive,"releases")).Single();
            var manifest=JObject.Parse(File.ReadAllText(Path.Combine(release,"manifest.json")));
            var entries=(JArray)manifest["files"];long bytes=0;
            foreach(var entry in entries)
            {
                string path=Path.GetFullPath(Path.Combine(release,"files",((string)entry["path"]).Replace('/',Path.DirectorySeparatorChar)));
                Require(path.StartsWith(Path.Combine(release,"files")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"Unexpected cold payload path.");
                var file=new FileInfo(path);Require(file.Exists&&file.Length==(long)entry["size"],"Cold payload is incomplete.");bytes+=file.Length;
            }
            return new JObject{["completedPayloadBytes"]=bytes,["payloadFiles"]=entries.Count,
                ["manifestBytes"]=new FileInfo(Path.Combine(release,"manifest.json")).Length,["signatureBytes"]=new FileInfo(Path.Combine(release,"manifest.sig")).Length,
                ["manifestSha"]=Hash(File.ReadAllBytes(Path.Combine(release,"manifest.json"))),["historicalIdentity"]=JObject.Parse(File.ReadAllText(Path.Combine(release,"files","ReplayIdentity.json"))),
                ["measurement"]="New empty cache completed HTTP payload file lengths; excludes retries, HTTP headers and temporary mount duplication.",
                ["source"]="Production ReplayArchives.OpenAsync boot-pinned origin; RSA/identity/platform/tree/size/SHA verification unchanged."};
        }
        // Explicit development configuration or the already-supplied immutable Cloud input chooses the workspace.
        internal static string ArtifactBase()
        {
            string configured=Environment.GetEnvironmentVariable("ASTRAL_PROBE_ARTIFACTS");
            string value=string.IsNullOrWhiteSpace(configured)?Environment.GetEnvironmentVariable("ASTRAL_CLOUD_REPLAY_INPUT"):configured;
            Require(!string.IsNullOrWhiteSpace(value)&&Path.IsPathRooted(value),"Configure an absolute D drive artifact root or Cloud input.");
            string root=Path.GetFullPath(value).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            if(string.IsNullOrWhiteSpace(configured))
                while(!string.IsNullOrEmpty(root)&&Path.GetFileName(root)!=".artifacts")root=Path.GetDirectoryName(root);
            Require(!string.IsNullOrEmpty(root)&&Path.GetFileName(root)==".artifacts"&&root.Replace('\\','/').StartsWith("D:/",StringComparison.OrdinalIgnoreCase),
                "Development probe roots must be explicit D drive .artifacts directories.");
            return root;
        }
        private static string RequireFreshDirectory(string path)
        {string folder=RequireArtifactPath(path);Require(!Directory.Exists(folder)&&!File.Exists(folder),"Cold probe directories must not already exist.");return folder;}
        private static string RequireArtifactPath(string path)
        {
            Require(!string.IsNullOrWhiteSpace(path)&&Path.IsPathRooted(path),"Use an absolute D drive probe path.");
            string full=Path.GetFullPath(path),normal=full.Replace('\\','/');
            foreach(char character in normal)Require(character<=127,"Probe paths must use ASCII directory names.");
            Require(normal.StartsWith("D:/AstralOathData/",StringComparison.OrdinalIgnoreCase)||normal.StartsWith(
                Path.Combine(ArtifactBase(),ArtifactRoot).Replace('\\','/').TrimEnd('/')+"/",StringComparison.OrdinalIgnoreCase),
                "Probe paths must stay in the configured D drive task artifacts.");
            for(string part=full;!string.IsNullOrEmpty(part);part=Path.GetDirectoryName(part))
                if(File.Exists(part)||Directory.Exists(part))Require((File.GetAttributes(part)&FileAttributes.ReparsePoint)==0,"Linked probe paths are not allowed.");
            return full;
        }
        private static PointerEventData Pointer(GameButton button)
        {
            var canvas=button.GetComponentInParent<Canvas>();var rect=(RectTransform)button.transform;
            return new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,
                position=RectTransformUtility.WorldToScreenPoint(canvas&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null,rect.TransformPoint(rect.rect.center))};
        }
        private static bool Hit(GameButton button)
        {
            if(!button||!button.isActiveAndEnabled||!button.IsInteractable()||EventSystem.current==null)return false;
            Canvas.ForceUpdateCanvases();var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(Pointer(button),hits);
            return hits.Count>0&&hits[0].gameObject.GetComponentInParent<GameButton>()==button;
        }
        private static object Field(object value,string name)=>value.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)?.GetValue(value);
        private static object Property(object value,string name)=>value.GetType().GetProperty(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)?.GetValue(value)??throw new MissingMemberException(name);
        private static void Require(bool condition,string message){if(!condition)throw new InvalidDataException(message);}
        private static bool EqualSha(string left,string right)=>string.Equals(left,right,StringComparison.OrdinalIgnoreCase);
        private static string Hash(byte[] bytes){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    }
}
