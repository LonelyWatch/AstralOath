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
using AstralOath.Client.Skeletons;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AstralOath.Client.FoundationDemo
{
    // Explicit no-auth acceptance of the actual Rank1To2 battle. This input is
    // a read-only MySQL projection, independently pinned from record44 HTTP bytes.
    internal static class RankContextProbe
    {
        const string Archive="18088aefe2db47279f8e60bfa281d41d";
        const string Battle="tower-d58d642eac2046dd9e13daa0aa671661";
        const string DetailSha="20d8122a1574a30f985b424745574974e14db0764ef9588bc06b639529e31207";
        const string TapeSha="6211752e8bc434c75fb38774b8e3f337cafcdf2b2a7bc40146ee1a340799e7c7";
        const string ProvenanceSha="4fd1ac5434cf5402bf684ac409bef31b72743bbaa7aff8b14009a8582afc3e38";
        const string DefaultInput="RankFix/LiveContext";
        const BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;

        internal static async Task<JObject> RunAsync(GameLaunchContext context,IReplayArchiveLease historical,
            GameObject controls,CharacterUiArt characterArt,Func<string,string> label,string output,
            Func<Task> closeHistory,CancellationToken token)
        {
            Require(CloudReplayProbe.Requested(context),"Original Rank context requires the explicit development cloud entry.");
            Require(!BattleOnlineLaunch.IsActive&&historical.ArchiveId==Archive,"Load original43 before another battle, using the verified historical lease.");
            Require(!ReferenceEquals(historical.Assets,context.Services.Get<IAssetService>()),"Original43 must use independent historical assets.");
            string source=Environment.GetEnvironmentVariable("ASTRAL_RANK_CONTEXT_INPUT");
            var input=Read43(string.IsNullOrWhiteSpace(source)?Path.Combine(CloudReplayProbe.ArtifactBase(),DefaultInput):source);
            var detail=(JObject)input["detail"];var tape=(JArray)input["steps"];
            string receipt=Path.Combine(output,"RankContext43.json");
            Require(!File.Exists(receipt),"Never overwrite original Rank context evidence.");
            var proof=new JObject{["status"]="Preparing",["record"]="00000043",["battleId"]=Battle,
                ["inputSource"]=input["source"],["detailSha"]=DetailSha,["tapeSha"]=TapeSha,["provenanceSha"]=ProvenanceSha,
                ["rankReceipt"]=input["provenance"]["rankReceipt"].DeepClone(),["archiveId"]=Archive,
                ["frameCount"]=2,["accountRequests"]=0,["gameApiRequests"]=0,["audioAuditioned"]=false,
                ["naturalPlaybackWithoutStepping"]=true,["rankAfterBattleReceipt"]="RankAfterBattle.json",
                ["startedUtc"]=DateTime.UtcNow.ToString("O")};
            void Save()=>File.WriteAllText(receipt,proof.ToString());
            Save();
            string phase="Load43";var errors=new List<string>();bool passed=false;
            void Log(string message,string stack,LogType kind)
            {
                if(kind!=LogType.Error&&kind!=LogType.Exception&&kind!=LogType.Assert)return;
                if(errors.Count==0)proof["firstErrorPhase"]=phase;
                if(errors.Count<20)errors.Add(message+"\n"+stack);
            }
            Application.logMessageReceived+=Log;
            using var owner=new BindingScope(token);
            try
            {
                var record=detail["record"];
                string ally=(string)record["ally"]["avatarId"],enemy=(string)record["enemy"]["avatarId"];
                var avatarOwner=new BindingScope(CancellationToken.None);
                BattleOnlinePlayers playerOffer = null;
                try
                {
                var faces=await characterArt.AcquireThumbnailsAsync(new[]{ally,enemy},avatarOwner);
                Sprite Face(string id)=>faces.Get(id);
                Require(Face(ally)&&Face(enemy),"Original43 recorded avatars must resolve from current UI assets.");
                var players=playerOffer=new BattleOnlinePlayers((string)record["ally"]["name"],(string)record["enemy"]["name"],ally,enemy,Face(ally),Face(enemy)).OwnArtwork(avatarOwner);
                avatarOwner=null;
                var data=BattleReplayData.Parse(detail.ToString(),tape.ToString(),historical.ArchiveId);
                await BattleOnlineLaunch.LoadReplayAsync(historical.Assets,historical.Scenes,data,controls,label,owner.Token,players);
                }
                finally { playerOffer?.Dispose(); avatarOwner?.Dispose(); }
                var scene=SceneManager.GetActiveScene();
                var roots=scene.GetRootGameObjects();
                var hud=roots.SelectMany(root=>root.GetComponentsInChildren<BattleHudPreview>()).Single();
                var bar=roots.SelectMany(root=>root.GetComponentsInChildren<BindingMap>()).Single(map=>map.name=="ReplayBar");
                var pause=bar.Require<GameButton>("pause");
                var voice=Field(Field(hud,"simulation"),"voice");var audio=Field(voice,"service");
                Require((bool)Property(voice,"IsAvailable"),"Original43 historical voice service is unavailable.");
                audio.GetType().GetProperty("CapturePerformanceDiagnostics").SetValue(audio,true);
                // Both recorded waits are zero. Freeze via the existing bound
                // pause button before yielding, capture opening, then resume the
                // original complete tape at normal speed; no next/previous/seek.
                if(!hud.IsPaused)pause.onClick.Invoke();
                Require(hud.IsPaused,"Original43 opening capture must pause through the real replay control.");
                phase="Initial43";proof["initialSnapshot"]=Match(detail["initial"]);
                proof["initialActors"]=Actors();
                Require(((JArray)proof["initialActors"]).OfType<JObject>().Any(actor=>(string)actor["heroId"]=="c2007"&&(int)actor["liveMeshes"]>0),"Original43 did not instantiate the actual c2007 actor geometry.");
                proof["initialPausedOnlyForScreenshot"]=true;Save();
                await Capture("Record43Initial");Match(detail["initial"]);
                phase="Natural43";pause.onClick.Invoke();Require(!hud.IsPaused,"Original43 must resume natural playback.");
                await Until(()=>hud.SimulationSnapshot.LastEventSequence==(ulong)detail["result"]["lastEventSequence"]&&
                    !hud.IsPlayingSkill&&!hud.IsPlayingAllyDeath,240);
                phase="Terminal43";proof["finalSnapshot"]=Match(detail["result"]);
                await Task.Delay(1500,owner.Token);Match(detail["result"]);
                proof["finalActors"]=Actors();await Capture("Record43Final");
                var keys=((IEnumerable)Field(audio,"diagnosticSoundKeys")).Cast<string>().ToArray();
                var japanese=keys.Where(key=>key.StartsWith("voc_",StringComparison.Ordinal)).ToArray();
                proof["audio"]=new JObject{["allResolvedKeys"]=new JArray(keys),["sourceJapaneseKeys"]=new JArray(japanese),
                    ["programmerCreateSoundCount"]=(int)Field(audio,"<ProgrammerCreateSoundCount>k__BackingField"),
                    ["skillVoiceStarts"]=hud.StartedSkillVoices,["skillEffectStarts"]=hud.StartedSkillSounds,["subjectiveAudition"]=false};
                Require(hud.StartedSkillVoices>0&&japanese.Length>0,"Original43 natural playback did not resolve Japanese source voice keys.");
                Require(errors.Count==0,"Original43 emitted an original Unity error; inspect firstErrorPhase and errors.");
                proof["initialAndFinalFullSnapshotsMatched"]=true;proof["status"]="RankAfter43";Save();
                phase="ReturningRankAfter43";
                proof["rankAfterBattle"]=await RankAfterBattleProbe.RunAsync(context,historical,output,closeHistory,owner.Token);
                Require(!BattleOnlineLaunch.IsActive,"Original43 scene must be unloaded before the next archive mount.");
                passed=true;

                JObject Match(JToken expected)
                {
                    var actual=JObject.FromObject(hud.SimulationSnapshot,JsonSerializer.Create(new JsonSerializerSettings{ContractResolver=new CamelCasePropertyNamesContractResolver()}));
                    Require(JToken.DeepEquals(actual,expected),"Original43 full snapshot mismatch at "+phase);
                    return actual;
                }
                JArray Actors()=>new JArray(roots.Where(root=>root).SelectMany(root=>root.GetComponentsInChildren<BattlePreviewActor>(true)).Select(actor=>
                {
                    var player=Field(actor,"player") as ISkeletonPlayer;
                    return new JObject{["heroId"]=(string)Property(actor,"HeroId"),["active"]=actor.gameObject.activeInHierarchy,
                        ["playerPresent"]=player!=null,["animation"]=player?.CurrentAnimation,["animationTime"]=player?.Time,
                        ["liveMeshes"]=actor.GetComponentsInChildren<MeshFilter>(true).Count(mesh=>mesh.sharedMesh&&mesh.sharedMesh.vertexCount>0)};
                }));
                async Task Until(Func<bool> ready,int seconds)
                {
                    double until=Time.realtimeSinceStartupAsDouble+seconds;
                    while(!ready())
                    {
                        owner.Token.ThrowIfCancellationRequested();Require(errors.Count==0,"Original43 emitted a Unity error.");
                        Require(Time.realtimeSinceStartupAsDouble<until,"Original43 timed out at "+phase);
                        await Task.Delay(25,owner.Token);
                    }
                }
                async Task Capture(string name)
                {
                    await Task.Delay(200,owner.Token);Canvas.ForceUpdateCanvases();string path=Path.Combine(output,name+".png");
                    Require(!File.Exists(path),"Never overwrite original43 capture.");
                    ScreenCapture.CaptureScreenshot(path);
                    await Until(()=>File.Exists(path)&&new FileInfo(path).Length>1024,15);
                }
            }
            catch(Exception error){proof["exceptionPhase"]=phase;proof["error"]=error.ToString();throw;}
            finally
            {
                Application.logMessageReceived-=Log;proof["errors"]=new JArray(errors);
                proof["status"]=passed&&errors.Count==0?"Passed":"Failed";
                proof["endedUtc"]=DateTime.UtcNow.ToString("O");Save();
            }
            Require(errors.Count==0,"Original43 cleanup emitted an error.");
            return proof;
        }

        static JObject Read43(string source)
        {
            Require(!string.IsNullOrWhiteSpace(source)&&Path.IsPathRooted(source),"Use the actual absolute original43 input folder.");
            string folder=Path.GetFullPath(source);string normalized=folder.Replace('\\','/');
            foreach(char character in normalized)Require(character<=127,"Original43 input paths must use ASCII directory names.");
            Require(normalized.StartsWith("D:/AstralOathData/",StringComparison.OrdinalIgnoreCase)||
                normalized.StartsWith(Path.Combine(CloudReplayProbe.ArtifactBase(),"RankFix").Replace('\\','/').TrimEnd('/')+"/",StringComparison.OrdinalIgnoreCase),
                "Original43 input must stay in its configured D drive artifact scope.");
            for(string parent=folder;!string.IsNullOrEmpty(parent);parent=Path.GetDirectoryName(parent))
                if(Directory.Exists(parent)||File.Exists(parent))Require((File.GetAttributes(parent)&FileAttributes.ReparsePoint)==0,"Refuse original43 reparse input.");
            JObject Read(string name,int limit,string expected)
            {
                string file=Path.Combine(folder,name);var info=new FileInfo(file);
                Require(info.Exists&&info.Length>0&&info.Length<=limit&&(info.Attributes&FileAttributes.ReparsePoint)==0,"Original43 input missing or outside its byte bound.");
                var bytes=File.ReadAllBytes(file);
                using var hash=SHA256.Create();
                string sha=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
                Require(sha==expected,"Original43 immutable "+name+" SHA mismatch.");
                return JObject.Parse(System.Text.Encoding.UTF8.GetString(bytes));
            }
            var detail=Read("Detail43.json",4*1024*1024,DetailSha);
            var tape=Read("Tape43.json",2*1024*1024,TapeSha);
            var provenance=Read("Provenance43.json",64*1024,ProvenanceSha);
            Require((string)provenance["status"]=="ActualRank1To2BattleExportedReadOnly"&&
                (string)provenance["sourceType"]=="Direct readonly database snapshot, not HTTP response and not reconstructed gameplay"&&
                (string)provenance["sourceDatabase"]=="astraloath_account_20261208"&&(int?)provenance["sourcePort"]==33591&&
                (string)provenance["battleId"]==Battle&&(int?)provenance["recordId"]==43&&
                (string)provenance["recordNumber"]=="00000043"&&(int?)provenance["liveWrites"]==0&&
                (int?)provenance["rankReceipt"]?["previousRank"]==1&&(int?)provenance["rankReceipt"]?["currentRank"]==2&&
                (int?)provenance["rankReceipt"]?["energyCredit"]==75&&(int?)provenance["frameCount"]==2,
                "Original43 read-only source/receipt identity mismatch.");
            Require((string)detail["record"]?["id"]=="43"&&(string)detail["record"]?["number"]=="00000043"&&
                (string)detail["presentation"]?["archiveId"]==Archive&&(string)provenance["archiveId"]==Archive&&
                (string)detail["initial"]?["battleId"]==Battle&&tape["steps"] is JArray steps&&steps.Count==2,
                "Original43 record/archive/frame identity mismatch.");
            var frames=(JArray)tape["steps"];
            Require(detail["initial"]?["units"] is JArray units&&units.OfType<JObject>().Any(unit=>(string)unit["definitionId"]=="c2007")&&
                (string)frames[1]["update"]?["events"]?[0]?["presentationId"]=="c_wilderd_m_skill_02"&&
                JToken.DeepEquals(frames[0]["update"]?["snapshot"],detail["initial"])&&
                JToken.DeepEquals(frames[1]["update"]?["snapshot"],detail["result"]),"Original43 actor/presentation/snapshot mismatch.");
            Require(BattleReplayData.Parse(detail.ToString(),frames.ToString(),Archive).Count==2,"Original43 parser mismatch.");
            return new JObject{["source"]="ActualReadOnlyDatabaseProjection",["detail"]=detail,["steps"]=frames,
                ["provenance"]=provenance,["detailSha"]=DetailSha,["tapeSha"]=TapeSha,["provenanceSha"]=ProvenanceSha};
        }

        static object Field(object value,string name)=>value?.GetType().GetField(name,Fields)?.GetValue(value);
        static object Property(object value,string name)
        {
            var property=value?.GetType().GetProperty(name,Fields);
            if(property==null)throw new MissingMemberException(value?.GetType().FullName,name);
            return property.GetValue(value);
        }
        static void Require(bool valid,string message){if(!valid)throw new InvalidDataException(message);}
    }
}
