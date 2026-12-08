using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace AstralOath.Client.FoundationDemo
{
    // Candidate only: append to the explicit no-auth cloud replay acceptance.
    // The standalone 68 probe already passed. This adds actual Returning/unload/
    // old-package-close context, and does not assert a particular scene handle.
    internal static class RankAfterBattleProbe
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;

        internal static async Task<JObject> RunAsync(GameLaunchContext context,
            IReplayArchiveLease historical,string folder,Func<Task> closeHistory,CancellationToken token)
        {
            Require(CloudReplayProbe.Requested(context),"Rank-after-battle requires the explicit development cloud replay entry.");
            Require(BattleOnlineLaunch.IsActive,"A real historical battle must still be active.");
            Require(closeHistory!=null,"The caller must retain the real history-lease owner.");
            var current=context.Services.Get<IAssetService>();
            Require(!ReferenceEquals(current,historical.Assets),"Rank must borrow current UI assets, never historical battle assets.");
            var row=new JObject{["status"]="Preparing",["rank"]=2,["accountRequests"]=0,
                ["historicalArchive"]=historical.ArchiveId,["currentArchive"]=context.Services.Get<CurrentPresentation>().ArchiveId,
                ["currentUiScopeIndependent"]=true,["binderUsed"]=false,["actualSocialPanel"]=true,
                ["sceneHandleIsTelemetryOnly"]=true,["startedUtc"]=DateTime.UtcNow.ToString("O")};
            string path=Path.Combine(folder,"RankAfterBattle.json");
            Require(!File.Exists(path)&&!File.Exists(Path.Combine(folder,"RankAfterBattle.png")),"Never overwrite Rank-after-battle evidence.");
            void Save()=>File.WriteAllText(path,row.ToString());
            Save();
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(90));
            using var owner=new BindingScope(deadline.Token);
            var errors=new List<string>();var failures=new List<Exception>();
            var phaseSet=new HashSet<string>();string phase="BeforeReturning";
            var firstError=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            RankUp view=null;RankUpPlayback playback=null;SocialPanel panel=null;
            GameObject stage=null;Camera camera=null;MeshFilter[] meshes=null;
            bool returned=false,historyClosed=false;
            void Log(string message,string stack,LogType kind)
            {
                if(kind!=LogType.Error&&kind!=LogType.Exception&&kind!=LogType.Assert)return;
                if(errors.Count<20)errors.Add(message+"\n"+stack);
                if(firstError.TrySetResult(true))row["failurePhase"]=phase;
            }
            void Trace(string value)
            {
                phase=value;
                if(phaseSet.Add(value))Debug.Log("ASTRAL_RANK_AFTER_BATTLE_STAGE phase="+value);
            }
            async Task Returning()
            {
                Require(!returned,"The return callback must execute exactly once.");returned=true;
                Require(BattleOnlineLaunch.IsActive,"Rank must be constructed before the battle unload.");
                row["activeSceneInReturning"]=SceneManager.GetActiveScene().name;
                row["activeSceneHandleInReturning"]=SceneManager.GetActiveScene().handle;
                var registry=new UIViewRegistry();registry.Register<RankUp>();
                panel=new SocialPanel(context.ViewRoot,180,owner.Token,false);
                await panel.OpenAsync(async scope=>
                {
                    view=await panel.CreateViewAsync<RankUp>(registry,current,scope);
                    var art=await current.LoadAsync<RankUpArt>(RankUpArt.Address,scope);
                    view.Energy.gameObject.SetActive(false);
                    view.ContinueLabel.text=SocialLabels.Text("rank.up.continue");
                    view.Continue.interactable=false;
                    // Preserve the diagnostic callback used by standalone 68.
                    // This one helper does not claim to exercise RankUpBinder's sound/continue logic.
                    playback=new RankUpPlayback(art,view.Background,2,scope,Trace);
                    view.OpenScoped(new UIPanelBase.Panels(scope.Token),scope);
                    stage=(GameObject)Field(playback,"stage");camera=(Camera)Field(playback,"camera");
                    meshes=stage.GetComponentsInChildren<MeshFilter>(true);
                    row["constructedWhileBattleActive"]=BattleOnlineLaunch.IsActive;
                    row["beforeUnload"]=Observe();Save();
                });
            }
            Application.logMessageReceived+=Log;
            BattleOnlineLaunch.Returning+=Returning;
            try
            {
                row["status"]="ReturningAndUnloading";Save();
                await BattleOnlineLaunch.ShutdownAsync();
                Require(returned&&!BattleOnlineLaunch.IsActive,"The real Returning callback/unload did not finish.");
                row["afterUnload"]=Observe();row["sceneUnloaded"]=true;Save();
                await closeHistory();historyClosed=true;
                row["historyLeaseClosed"]=true;row["afterHistoryClose"]=Observe();
                row["status"]="RenderingAfterHistoryClose";Save();
                await Task.WhenAny(Task.Delay(3500,owner.Token),firstError.Task);
                owner.Token.ThrowIfCancellationRequested();
                row["afterObservation"]=Observe();row["lastPhase"]=phase;
                Require(errors.Count==0,"Rank emitted an original Unity error; inspect failurePhase and errors.");
                Require(stage&&camera&&meshes!=null&&Array.TrueForAll(meshes,mesh=>mesh),"Rank render objects did not survive the completed battle cleanup.");
                var emblem=(ISkeletonPlayer)Field(playback,"emblem");
                row["animation"]=emblem.CurrentAnimation;row["animationTime"]=emblem.Time;
                Require(emblem.CurrentAnimation=="loop","Rank did not cross intro into its actual source loop.");
                var target=view.Background.texture as RenderTexture;
                Require(target&&target.IsCreated(),"Rank did not retain a real output surface after cleanup.");
                var previous=RenderTexture.active;
                var image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                try
                {
                    RenderTexture.active=target;image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();
                    int bright=0;var pixels=image.GetPixels32();
                    for(int y=target.height/2;y<target.height;y++)for(int x=target.width/4;x<target.width*3/4;x++)
                    {var p=pixels[y*target.width+x];if(p.r>180&&p.g>180&&p.b>180)bright++;}
                    row["width"]=target.width;row["height"]=target.height;row["brightUpperPixels"]=bright;
                    File.WriteAllBytes(Path.Combine(folder,"RankAfterBattle.png"),image.EncodeToPNG());
                    Require(bright>=Mathf.Max(20,target.width*target.height/5000),"Rank main geometry is absent after battle cleanup.");
                }
                finally{RenderTexture.active=previous;Object.Destroy(image);}
            }
            catch(Exception error){failures.Add(error);}
            finally
            {
                BattleOnlineLaunch.Returning-=Returning;
                try{panel?.Dispose();}catch(Exception error){failures.Add(error);}
                try{owner.Dispose();}catch(Exception error){failures.Add(error);}
                try{playback?.Dispose();}catch(Exception error){failures.Add(error);}
                await Task.Yield();
                Application.logMessageReceived-=Log;
                row["errors"]=new JArray(errors);row["lastPhase"]=phase;row["historyLeaseClosed"]=historyClosed;
                row["ownedStageReleased"]=!stage;row["ownedCameraReleased"]=!camera;
                if(stage||camera)failures.Add(new InvalidDataException("The probe's independent current UI scope left a render object alive."));
                if(errors.Count>0&&failures.Count==0)failures.Add(new InvalidDataException("Rank-after-battle emitted Unity errors."));
                row["status"]=failures.Count==0?"Passed":"Failed";row["endedUtc"]=DateTime.UtcNow.ToString("O");
                row["failures"]=new JArray(failures.ConvertAll(error=>error.ToString()));Save();
            }
            if(failures.Count>0)throw new AggregateException("Rank-after-battle acceptance failed.",failures);
            return row;

            JObject Observe()
            {
                var image=view?.Background;var canvas=image?image.canvas:null;var root=canvas?canvas.rootCanvas:null;
                int alive=0;if(meshes!=null)foreach(var mesh in meshes)if(mesh)alive++;
                return new JObject{["battleActive"]=BattleOnlineLaunch.IsActive,["imageEnabled"]=image&&image.isActiveAndEnabled,
                    ["canvasPresent"]=!!canvas,["canvasEnabled"]=canvas&&canvas.enabled,["rootCanvasPresent"]=!!root,
                    ["rootCanvasEnabled"]=root&&root.enabled,["canvasName"]=canvas?canvas.name:null,
                    ["rootCanvasName"]=root?root.name:null,["stageAlive"]=!!stage,["stageSceneHandle"]=stage?stage.scene.handle:0,
                    ["cameraAlive"]=!!camera,["liveMeshes"]=alive,["phase"]=phase};
            }
        }

        static object Field(object value,string name)=>value?.GetType().GetField(name,Hidden)?.GetValue(value);
        static void Require(bool valid,string message){if(!valid)throw new InvalidDataException(message);}
    }
}
