using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Client.FoundationDemo
{
    // Development-only, signed-assets presentation check. No account or game API.
    internal static class RankUpProbe
    {
        internal static bool Requested(GameLaunchContext context)=>!Application.isEditor&&Debug.isDebugBuild&&!context.ShowHome&&
            Array.IndexOf(Environment.GetCommandLineArgs(),"-astral-startup-smoke")>=0&&
            Array.IndexOf(Environment.GetCommandLineArgs(),"-astral-rank-probe")>=0;

        internal static async Task RunAsync(GameLaunchContext context,BindingScope parent)
        {
            if(!Requested(context))throw new InvalidOperationException("Rank probe requires development startup-smoke mode.");
            string folder=Environment.GetEnvironmentVariable("ASTRAL_RANK_PROBE_DIR");
            const string permitted="D:/UnityProjects/AstralOath/.artifacts/RankFix/";
            if(string.IsNullOrWhiteSpace(folder)||!Path.IsPathRooted(folder)||
                !Path.GetFullPath(folder).Replace('\\','/').StartsWith(permitted,StringComparison.OrdinalIgnoreCase)||Directory.Exists(folder))
                throw new InvalidOperationException("Use a fresh absolute RankFix probe output directory.");
            Directory.CreateDirectory(folder);
            var rows=new JArray();
            var receipt=new JObject{["status"]="Running",["appVersion"]=Application.version,["device"]=SystemInfo.graphicsDeviceType.ToString(),
                ["readOnly"]=true,["accountRequests"]=0,["audioAuditioned"]=false,["cases"]=rows};
            void Save()=>File.WriteAllText(Path.Combine(folder,"Receipt.json"),receipt.ToString());
            Save();
            try
            {
                var assets=context.Services.Get<IAssetService>();
                var messages=await DemoMessages.LoadAsync(context.Services.Get<IConfigService>(),parent);
                context.Services.Add<ILocaleService>(new LocaleService(messages,context.TextLocale,context.VoiceLocale,"ja"));
                context.StartupStatus.gameObject.SetActive(false);
                context.OpenButton.gameObject.SetActive(false);
                var views=new UIViewRegistry();views.Register<RankUp>();
                foreach(int rank in new[]{2,70,150})
                {
                    using var owner=new BindingScope(parent.Token);
                    var row=new JObject{["rank"]=rank,["status"]="Loading"};rows.Add(row);Save();
                    var view=await views.CreateAsync<RankUp>(assets,context.ViewRoot,owner);
                    var art=await assets.LoadAsync<RankUpArt>(RankUpArt.Address,owner);
                    view.Energy.gameObject.SetActive(false);view.ContinueLabel.text=SocialLabels.Text("rank.up.continue");
                    view.Continue.interactable=false;
                    view.OpenScoped(new UIPanelBase.Panels(owner.Token),owner);
                    string last="beforeCtor";var phases=new HashSet<string>();
                    var failure=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                    void Log(string condition,string stack,LogType kind)
                    {
                        if(kind==LogType.Exception||kind==LogType.Error||kind==LogType.Assert)
                        {
                            if(failure.TrySetResult(condition+"\n"+stack))row["failurePhase"]=last;
                        }
                    }
                    Application.logMessageReceived+=Log;
                    try
                    {
                        using var playback=new RankUpPlayback(art,view.Background,rank,owner,phase=>
                        {
                            last=phase;
                            if(phases.Add(phase))Debug.Log("ASTRAL_RANK_STAGE rank="+rank+" phase="+phase);
                        });
                        row["status"]="Rendering";Save();
                        await Task.WhenAny(Task.Delay(4500,owner.Token),failure.Task);
                        owner.Token.ThrowIfCancellationRequested();
                        row["lastPhase"]=last;
                        if(failure.Task.IsCompleted)
                        {
                            row["status"]="Failed";row["error"]=await failure.Task;Save();
                            throw new InvalidOperationException("Rank "+rank+" failed at "+last+"; inspect the probe receipt and original stack.");
                        }
                        var target=view.Background.texture as RenderTexture;
                        if(!target||!target.IsCreated())throw new InvalidOperationException("Rank probe did not create a rendered surface.");
                        var previous=RenderTexture.active;
                        var capture=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                        try
                        {
                            RenderTexture.active=target;capture.ReadPixels(new Rect(0,0,target.width,target.height),0,0);capture.Apply();
                            File.WriteAllBytes(Path.Combine(folder,"Rank"+rank+".png"),capture.EncodeToPNG());
                            int bright=0;var pixels=capture.GetPixels32();
                            for(int y=target.height/2;y<target.height;y++)
                            for(int x=target.width/4;x<target.width*3/4;x++)
                            {var p=pixels[y*target.width+x];if(p.r>180&&p.g>180&&p.b>180)bright++;}
                            row["width"]=target.width;row["height"]=target.height;row["brightUpperPixels"]=bright;
                            if(bright<Mathf.Max(20,target.width*target.height/5000))throw new InvalidOperationException("Rank main artwork has no expected bright upper-half geometry.");
                        }
                        finally{RenderTexture.active=previous;Object.Destroy(capture);}
                        row["status"]="Passed";Save();
                    }
                    catch(Exception error)
                    {
                        row["status"]="Failed";row["lastPhase"]=last;row["error"]=error.ToString();Save();throw;
                    }
                    finally{Application.logMessageReceived-=Log;}
                }
                receipt["status"]="Passed";Save();
                Debug.Log("ASTRAL_RANK_PROBE_OK cases=3 accountRequests=0");
            }
            catch(Exception error)
            {
                receipt["status"]="Failed";receipt["error"]=error.ToString();Save();
                throw;
            }
        }
    }
}
