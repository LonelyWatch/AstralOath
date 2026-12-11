#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using AstralOath.Client.BattleScene;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonReplayTests
    {
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        static JObject Json(object value)=>JObject.FromObject(value,JsonSerializer.Create(new JsonSerializerSettings{ContractResolver=new CamelCasePropertyNamesContractResolver()}));

        [Test]
        public void AdjacentReadonlyStepsRestoreBothRecordedWaveRostersAndThenTheTerminalResult()
        {
            // A small historical payload fixture tests the real parser and replay boundary, not current-rule simulation.
            var asset=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json");
            var catalog=JsonConvert.DeserializeObject<BattleCatalogData>(asset.text);
            var source=BattlePreviewFactory.Create("replay-waves",83,catalog);
            var initial=Json(source.Snapshot);initial["lastCommandSequence"]=0;initial["lastEventSequence"]=0;initial["currentActorId"]="ally-1";
            initial["wave"]=Json(new BattleWaveSnapshot(1,2,"guards",false));
            var second=(JObject)initial.DeepClone();second["lastCommandSequence"]=1;second["lastEventSequence"]=1;second["turnNumber"]=2;
            second["wave"]=Json(new BattleWaveSnapshot(2,2,"boss",true));
            var units=(JArray)second["units"];
            var boss=(JObject)units.OfType<JObject>().First(u=>(int)u["slot"]["side"]==1).DeepClone();
            foreach(var enemy in units.OfType<JObject>().Where(u=>(int)u["slot"]["side"]==1).ToArray())enemy.Remove();
            boss["instanceId"]="enemy-w2-1";boss["slot"]["position"]=1;boss["monsterRank"]=(int)MonsterRank.Boss;units.Add(boss);
            var final=(JObject)second.DeepClone();final["lastCommandSequence"]=2;final["lastEventSequence"]=2;
            final["outcome"]=(int)BattleOutcome.AllyVictory;final["currentActorId"]=null;
            ((JArray)final["units"]).OfType<JObject>().Single(u=>(string)u["instanceId"]=="enemy-w2-1")["currentHealth"]=0;
            JObject Event(BattleFlowEventKind kind,int sequence)=>new JObject
            { ["sequence"]=sequence,["turnNumber"]=2,["kind"]=(int)kind,["amount"]=0,["origin"]=(int)BattleActionOrigin.Primary,
                ["hitKind"]=(int)BattleHitKind.None,["useSoulBurn"]=false };
            var wave=Event(BattleFlowEventKind.WaveStarted,1);wave["amount"]=2;wave["wave"]=second["wave"].DeepClone();wave["waveUnits"]=second["units"].DeepClone();
            var end=Event(BattleFlowEventKind.BattleEnded,2);end["outcome"]=(int)BattleOutcome.AllyVictory;
            using var digest=SHA256.Create();string hash=BitConverter.ToString(digest.ComputeHash(Encoding.UTF8.GetBytes(asset.text.TrimStart('\ufeff').Replace("\r\n","\n")))).Replace("-","");
            JObject Update(JObject snapshot,JArray events)=>new JObject{["contentHash"]=hash,["snapshotReset"]=false,["snapshot"]=snapshot,["events"]=events};
            var tape=new JArray(new JObject{["index"]=0,["decisionMilliseconds"]=0,["totalWaitMilliseconds"]=0,["update"]=Update(initial,new JArray())},
                new JObject{["index"]=1,["decisionMilliseconds"]=800,["totalWaitMilliseconds"]=800,["update"]=Update(second,new JArray(wave))},
                new JObject{["index"]=2,["decisionMilliseconds"]=1200,["totalWaitMilliseconds"]=2000,["update"]=Update(final,new JArray(end))});
            string archive=new string('a',32);
            var detail=new JObject{["record"]=new JObject{["mode"]="dungeon",["contentHash"]=hash,["rulesVersion"]=source.Snapshot.RulesVersion,["replayVersion"]=1,["replayAvailable"]=true},
                ["presentation"]=new JObject{["archiveId"]=archive,["catalogHash"]=hash},["initial"]=initial.DeepClone(),["result"]=final.DeepClone()};
            var data=BattleReplayData.Parse(detail.ToString(),tape.ToString(),archive);
            var type=typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession",true);
            using var session=(IDisposable)type.GetMethod("ForReplay",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{data});
            type.GetMethod("Open",Members).Invoke(session,new object[]{asset,catalog,((JObject)tape[0]["update"],0d,0d)});
            BattleSnapshot Snapshot()=>(BattleSnapshot)type.GetProperty("Snapshot",Members).GetValue(session);
            void Step(int direction){Assert.That(type.GetMethod("StepReplay",Members).Invoke(session,new object[]{direction,true}),Is.True);}
            Assert.That(Snapshot().Wave.Index,Is.EqualTo(1));
            Step(1);Assert.That(Snapshot().Wave.Index,Is.EqualTo(2));Assert.That(Snapshot().GetUnit("enemy-w2-1"),Is.Not.Null);Assert.That(Snapshot().Units.Count,Is.EqualTo(5));
            Step(-1);Assert.That(Snapshot().Wave.Index,Is.EqualTo(1));Assert.That(Snapshot().GetUnit("enemy-w2-1"),Is.Null);Assert.That(Snapshot().Units.Count,Is.EqualTo(8));
            Step(1);Assert.That(Snapshot().LastCommandSequence,Is.EqualTo(1));Assert.That(Snapshot().Outcome,Is.EqualTo(BattleOutcome.InProgress));
            Step(1);Assert.That(Snapshot().LastCommandSequence,Is.EqualTo(2));Assert.That(Snapshot().Outcome,Is.EqualTo(BattleOutcome.AllyVictory));
            Assert.That(type.GetProperty("CanSubmit",Members).GetValue(session),Is.False);
        }
    }
}
#endif
