#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonWaveWireTests
    {
        const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        static JObject Json(object value)=>JObject.FromObject(value,JsonSerializer.Create(new JsonSerializerSettings{ContractResolver=new CamelCasePropertyNamesContractResolver()}));
        sealed class Fixture:IDisposable
        {
            readonly Type type=typeof(DungeonOnlineTests).GetNestedType("Fixture",BindingFlags.NonPublic);
            readonly object inner;
            internal readonly IDisposable Session;
            internal Fixture(){inner=Activator.CreateInstance(type,true);Session=(IDisposable)type.GetMethod("Session",Flags).Invoke(inner,null);}
            internal JObject Payload()=>(JObject)type.GetMethod("Payload",Flags).Invoke(inner,null);
            internal BattleCatalogData Catalog=>(BattleCatalogData)type.GetField("Catalog",Flags).GetValue(inner);
            internal BattleMatch Match=>(BattleMatch)type.GetField("Match",Flags).GetValue(inner);
            internal void Open(JObject payload)=>type.GetMethod("Open",Flags).Invoke(inner,new object[]{Session,payload});
            internal BattleSnapshot Snapshot=>(BattleSnapshot)Session.GetType().GetProperty("Snapshot",Flags).GetValue(Session);
            internal BattleFlowEvent Read(BattleFlowEvent item)=>(BattleFlowEvent)Session.GetType().GetMethod("ReadEvent",Flags).Invoke(Session,new object[]{Json(item)});
            public void Dispose(){Session.Dispose();((IDisposable)inner).Dispose();}
        }

        // 无参数。返回 void，验证相同模板的对战双方通过真实快照往返后仍保留各自的技能强化。
        [Test]
        public void SkillRanksFollowTheInstanceOnBothSidesOfOnlineSnapshot()
        {
            using var fixture=new Fixture();
            const string id="c1001.s1";
            var first=new BattleOwnedHero("c1001",60,6,6,null,0,null,new System.Collections.Generic.Dictionary<string,int>{{id,2}});
            var second=new BattleOwnedHero("c1001",60,6,6,null,0,null,new System.Collections.Generic.Dictionary<string,int>{{id,1}});
            var match=BattlePreviewFactory.CreateOwnedDuel("dungeon-test",83,fixture.Catalog,new[]{first},new[]{second});
            var payload=fixture.Payload();
            payload["snapshot"]=Json(match.Snapshot);
            payload["events"]=new JArray(match.OpeningEvents.Select(e=>Json(e)));
            fixture.Open(payload);
            foreach(var unit in fixture.Snapshot.Units)
                Assert.That((int?)Json(unit)["skillRanks"]?[id],Is.EqualTo(unit.Slot.Side==BattleSide.Ally?2:1),unit.InstanceId);
        }

        // 无参数。返回 void，确认旧版录像缺少技能等级时仍可读，且不会将任何技能当成已强化。
        [Test]
        public void SnapshotWithoutSkillRanksRemainsReadable()
        {
            using var fixture=new Fixture();
            var payload=fixture.Payload();
            foreach(var row in payload["snapshot"]["units"].OfType<JObject>())row.Remove("skillRanks");
            fixture.Open(payload);
            Assert.That(fixture.Snapshot.Units.All(unit=>unit.SkillRanks==null),Is.True);
        }

        // 无参数，返回 void。逐关检查两波与三波分界、末波原生首领及从预热到战斗的模型、头像和技能资源。
        [Test]
        public void ConfiguredWavesHavePlayableFinalBosses()
        {
            var stages=JObject.Parse(System.IO.File.ReadAllText("Config/Dungeons/Catalog.json"))["stages"];
            var enemies=JObject.Parse(System.IO.File.ReadAllText("Config/Dungeons/Enemies.json"));
            var formations=enemies["formations"].ToDictionary(row=>(string)row["id"],row=>row["waves"]);
            var definitions=enemies["definitions"].ToDictionary(row=>(string)row["id"],row=>(string)row["definitionId"]);
            var bosses=enemies["templates"].Where(row=>(string)row["rank"]=="Boss").Select(row=>(string)row["id"]).ToArray();
            var source=JObject.Parse(System.IO.File.ReadAllText("Assets/Game/Modules/CharacterPresentation/Res/Monsters/MonsterArt.json"));
            var tiers=source["monsters"].Where(row=>(bool)row["playable"]).ToDictionary(row=>(string)row["id"],row=>(string)row["sourceCharacter"]["monster_tier"]);
            var assets=UnityEditor.AssetDatabase.LoadAssetAtPath<global::AstralOath.Client.BattleScene.BattleMonsterAssets>(
                "Assets/Game/Modules/BattleScene/Configs/BattleMonsterAssets.asset");
            var available=assets.entries.ToDictionary(entry=>entry.id);
            foreach(var stage in stages)
            {
                var id=(string)stage["id"];
                var waves=formations[(string)stage["enemyRef"]].ToArray();
                Assert.That(waves.Length,Is.EqualTo((int)stage["unlockRank"]>=40?3:2),id);
                for(int i=0;i<waves.Length;i++)
                {
                    bool final=i==waves.Length-1;
                    Assert.That((bool)waves[i]["isBoss"],Is.EqualTo(final),id);
                    int count=0;
                    foreach(var unit in waves[i]["units"])
                    {
                        var key=definitions[(string)unit["definitionRef"]];
                        bool boss=bosses.Contains((string)unit["templateRef"]);
                        Assert.That(tiers[key]=="boss",Is.EqualTo(boss),id+" / "+key);
                        Assert.That(available.ContainsKey(key),Is.True,id+" / "+key);
                        if(!boss)continue;
                        count++;
                        var art=available[key];
                        Assert.That(art.face && art.turnPortrait && art.model.document,Is.True,key);
                        Assert.That(art.skills.All(skill=>skill.icon && (skill.passive || skill.graph)),Is.True,key);
                    }
                    Assert.That(count,Is.EqualTo(final?1:0),id);
                }
            }
        }

        [Test]
        public void SnapshotRetainsCurrentWaveCountIdentityAndBossMarker()
        {
            using var fixture=new Fixture();var payload=fixture.Payload();
            payload["snapshot"]["wave"]=Json(new BattleWaveSnapshot(2,3,"boss-room",true));
            fixture.Open(payload);
            Assert.That(fixture.Snapshot.Wave,Is.Not.Null);
            Assert.That(fixture.Snapshot.Wave.Index,Is.EqualTo(2));Assert.That(fixture.Snapshot.Wave.Count,Is.EqualTo(3));
            Assert.That(fixture.Snapshot.Wave.Id,Is.EqualTo("boss-room"));Assert.That(fixture.Snapshot.Wave.IsBoss,Is.True);
        }

        [Test]
        public void WaveEventHydratesCompleteCarriedAlliesAndNewEnemySnapshots()
        {
            using var fixture=new Fixture();fixture.Open(fixture.Payload());
            var original=fixture.Match.Snapshot;
            var item=BattlePresentationWire.Event(original.LastEventSequence+1,original.TurnNumber,BattleFlowEventKind.WaveStarted,
                null,null,2,null,null,BattleActionOrigin.Primary,null,null,null,null,BattleHitKind.None,null,false,null,null,
                wave:new BattleWaveSnapshot(2,2,"final",true),waveUnits:original.Units.ToArray());
            var hydrated=fixture.Read(item);
            Assert.That(hydrated.Wave,Is.Not.Null);Assert.That(hydrated.Wave.Index,Is.EqualTo(2));
            Assert.That(hydrated.WaveUnits,Is.Not.Null);Assert.That(hydrated.WaveUnits.Select(u=>u.InstanceId),Is.EqualTo(original.Units.Select(u=>u.InstanceId)));
            Assert.That(hydrated.WaveUnits.Select(u=>u.CurrentHealth),Is.EqualTo(original.Units.Select(u=>u.CurrentHealth)));
        }

        [Test]
        public void AddedMonsterEventHydratesTheWholeDefinitionInsteadOfOnlyAnId()
        {
            using var fixture=new Fixture();fixture.Open(fixture.Payload());
            var original=fixture.Match.Snapshot;var monster=original.Units.First(u=>u.Slot.Side==BattleSide.Enemy);
            var item=BattlePresentationWire.Event(original.LastEventSequence+1,original.TurnNumber,BattleFlowEventKind.UnitAdded,
                monster.InstanceId,monster.InstanceId,0,null,null,BattleActionOrigin.Primary,null,null,null,null,BattleHitKind.None,null,false,null,null,addedUnit:monster);
            var hydrated=fixture.Read(item);
            Assert.That(hydrated.AddedUnit,Is.Not.Null);Assert.That(hydrated.AddedUnit.InstanceId,Is.EqualTo(monster.InstanceId));
            Assert.That(hydrated.AddedUnit.Form.SkillIds,Is.EqualTo(monster.Form.SkillIds));
            Assert.That(hydrated.AddedUnit.Stats.MaxHealth,Is.EqualTo(monster.Stats.MaxHealth));
        }

        [TestCase(0,2)][TestCase(3,2)][TestCase(1,0)][TestCase(1,11)]
        public void InvalidWaveCountersAreRejectedAtTheOnlineBoundary(int index,int count)
        {
            using var fixture=new Fixture();var payload=fixture.Payload();
            payload["snapshot"]["wave"]=new JObject{["index"]=index,["count"]=count,["id"]="invalid",["isBoss"]=true};
            var error=Assert.Throws<TargetInvocationException>(()=>fixture.Open(payload));
            Exception boundary=error;
            while(boundary is TargetInvocationException invocation)boundary=invocation.InnerException;
            Assert.That(boundary,Is.TypeOf<System.IO.InvalidDataException>());
        }

        [Test]
        public void OpeningNpcSummonHistoryMayAddAnActualFreeSlotBeforeTheFirstPlayerInput()
        {
            using var fixture=new Fixture();var payload=fixture.Payload();
            var initial=(JObject)payload["snapshot"].DeepClone();initial["lastCommandSequence"]=0;initial["lastEventSequence"]=0;
            initial["currentActorId"]="ally-1";payload["snapshot"]["currentActorId"]="ally-1";
            var added=((JArray)payload["snapshot"]["units"]).OfType<JObject>().First(u=>(int)u["slot"]["side"]==1);
            ((JArray)initial["units"]).First(u=>(string)u["instanceId"]==(string)added["instanceId"]).Remove();
            payload["snapshot"]["lastEventSequence"]=1;payload["openingSnapshot"]=initial;
            payload["events"]=new JArray(new JObject{["sequence"]=1,["turnNumber"]=1,["kind"]=(int)BattleFlowEventKind.UnitAdded,
                ["sourceId"]="enemy-2",["targetId"]=added["instanceId"].DeepClone(),["amount"]=0,["origin"]=(int)BattleActionOrigin.Primary,
                ["hitKind"]=(int)BattleHitKind.None,["useSoulBurn"]=false,["addedUnit"]=added.DeepClone()});
            Assert.DoesNotThrow(()=>fixture.Open(payload));
            Assert.That(fixture.Snapshot.Units.Count,Is.EqualTo(7),"The entry must show the true pre-summon roster before playing that event.");
        }
    }
}
#endif
