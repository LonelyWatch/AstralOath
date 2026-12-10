#if UNITY_EDITOR_WIN
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class CloudReplayTests
    {
        [UnityTest,Timeout(240000)]
        public IEnumerator AnotherClientCloudTapePlaysEveryAdjacentSnapshotAndRewindsTheResult()
        {
            string package=Environment.GetEnvironmentVariable("ASTRAL_CLOUD_REPLAY_PACKAGE");
            if(string.IsNullOrWhiteSpace(package))Assert.Ignore("Requires the verified R67 Foundation package and the exported actual record44 from two independent HTTP clients.");
            var task=Run(package);
            while(!task.IsCompleted)yield return null;
            task.GetAwaiter().GetResult();
        }

        private static async Task Run(string package)
        {
            Assert.That(BattleOnlineLaunch.IsActive,Is.False,"Do not take over an existing battle.");
            string evidence=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/Dec9Replay"));
            var detail=JObject.Parse(File.ReadAllText(Path.Combine(evidence,"Live/demo02Detail.json")));
            var tape=(JArray)JObject.Parse(File.ReadAllText(Path.Combine(evidence,"Live/demo02Tape.json")))["steps"];
            Assert.That((string)detail["record"]["number"],Is.EqualTo("00000044"));
            Assert.That((string)detail["presentation"]["archiveId"],Is.EqualTo("18088aefe2db47279f8e60bfa281d41d"),"This fixture is paired with the actual verified R67 source, not an arbitrary current battle.");
            var data=BattleReplayData.Parse(detail.ToString(),tape.ToString(),(string)detail["presentation"]["archiveId"]);
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(225));
            using var assets=new YooAssetService();
            using var owner=new BindingScope(timeout.Token);
            await assets.InitializeAsync(owner.Token,Path.GetFullPath(package));
            string capture=Path.Combine(evidence,"UnityActual");Directory.CreateDirectory(capture);
            try
            {
                var controls=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/ReplayBar.prefab");
                var labels=JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/BattleRecordText.json").text)["rows"]
                    .ToDictionary(row=>(string)row["key"],row=>(string)row["text"]);
                // Header art belongs to the current UI; the battle still loads from the pinned R67 archive.
                string ally=(string)detail["record"]["ally"]["avatarId"],enemy=(string)detail["record"]["enemy"]["avatarId"];
                var allyFace=global::AstralOath.Editor.TestCharacterArt.Thumb(ally);
                var enemyFace=global::AstralOath.Editor.TestCharacterArt.Thumb(enemy);
                Assert.That(allyFace&&enemyFace,Is.True,"Use actual recorded player faces, not blank test headers.");
                var players=new BattleOnlinePlayers((string)detail["record"]["ally"]["name"],(string)detail["record"]["enemy"]["name"],ally,enemy,allyFace,enemyFace);
                await BattleOnlineLaunch.LoadReplayAsync(assets,assets,data,controls,key=>labels[key],owner.Token,players);
                var scene=SceneManager.GetActiveScene();
                var roots=scene.GetRootGameObjects();
                var hud=roots.SelectMany(root=>root.GetComponentsInChildren<BattleHudPreview>()).Single();
                var bar=roots.SelectMany(root=>root.GetComponentsInChildren<BindingMap>()).Single(map=>map.name=="ReplayBar");
                var pause=bar.Require<GameButton>("pause");
                var previous=bar.Require<GameButton>("previous");var next=bar.Require<GameButton>("next");
                await Until(()=>previous.IsInteractable()||next.IsInteractable());
                if(!hud.IsPaused)pause.onClick.Invoke();
                while(previous.IsInteractable())previous.onClick.Invoke();
                Match(0);
                for(int i=1;i<tape.Count;i++)
                {
                    var button=bar.Require<GameButton>(i%2==0?"nextTurn":"next");
                    Assert.That(button.IsInteractable(),Is.True,"The next recorded operation must be reachable.");
                    button.onClick.Invoke();Match(i);
                    Assert.That(hud.IsPaused,Is.True);
                    await Task.Delay(80,owner.Token);Match(i);
                    if(i==1)await Capture("Record44FirstOperation");
                }
                Assert.That(next.IsInteractable(),Is.False,"Final next must be disabled.");
                await Capture("Record44Complete");
                bar.Require<GameButton>("previousTurn").onClick.Invoke();Match(tape.Count-2);
                Assert.That(hud.SimulationSnapshot.Outcome,Is.EqualTo(AstralOath.Shared.Battle.BattleOutcome.InProgress));
                await Capture("Record44PreviousOperation");
                pause.onClick.Invoke();
                await Until(()=>hud.SimulationSnapshot.LastEventSequence==(ulong)tape.Last["update"]["snapshot"]["lastEventSequence"]&&!hud.IsPlayingSkill);
                Match(tape.Count-1);
                File.WriteAllText(Path.Combine(capture,"Completion.json"),new JObject{
                    ["record"]="00000044",["sourceClient"]="demo02",["frames"]=tape.Count,["everyFullSnapshotMatched"]=true,
                    ["terminalRewindVerified"]=true,["resumeFromPreviousOperationVerified"]=true,["nativePlayer"]=false,["remoteWholeArchiveDownload"]=false,
                    ["media"]="Previously verified R67 signed Foundation offline package",["utc"]=DateTime.UtcNow.ToString("O")}.ToString());

                void Match(int index)
                {
                    var actual=JObject.FromObject(hud.SimulationSnapshot,JsonSerializer.Create(new JsonSerializerSettings{ContractResolver=new CamelCasePropertyNamesContractResolver()}));
                    Assert.That(JToken.DeepEquals(actual,tape[index]["update"]["snapshot"]),Is.True,"Full snapshot differs at recorded operation "+index.ToString(CultureInfo.InvariantCulture));
                }
                async Task Until(Func<bool> ready){while(!ready()){owner.Token.ThrowIfCancellationRequested();await Task.Delay(25,owner.Token);}}
                async Task Capture(string name)
                {
                    var frames=ArenaDraftOnlineTests.CaptureBattle(scene,hud,name,1280,720,captureFolder:capture,checkBackdrop:false);
                    using var dispose=frames as IDisposable;
                    while(frames.MoveNext()){owner.Token.ThrowIfCancellationRequested();await Task.Yield();}
                }
            }
            finally{await BattleOnlineLaunch.ShutdownAsync();}
        }
    }
}
#endif
