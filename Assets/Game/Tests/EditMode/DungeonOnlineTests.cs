#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonOnlineTests
    {
        private static readonly Assembly Battle=Assembly.Load("AstralOath.Client.BattleScene");
        [Test] public void SelectedDungeonWarmsOnlyItsOwnWavesAndTheActualOpening()
        {
            var host=Battle.GetType("AstralOath.Client.BattleScene.BattleHudPreview",true);
            var method=host.GetMethod("MonsterRoster",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.That(method,Is.Not.Null);
            var all=new[]{"opening","otherStage","secondWave","late"};
            string[] Choose(string[] inspected,string[] opening)=> (string[])method.Invoke(null,new object[]{all,inspected,opening});
            Assert.That(Choose(new[]{"opening","secondWave","opening"},new[]{"opening","late","hero"}),Is.EquivalentTo(new[]{"opening","secondWave","late"}));
            Assert.That(Choose(null,new[]{"opening"}),Is.EquivalentTo(all),"Without inspection replay must keep its future monsters.");
            Assert.That(Choose(null,new[]{"hero"}),Is.Empty);
        }
        [Test] public void SceneInstallationTimeDoesNotSkipTheDungeonEntry()
        {
            var host=Battle.GetType("AstralOath.Client.BattleScene.BattleHudPreview",true);
            var method=host.GetMethod("EntryFrameDelta",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.That(method,Is.Not.Null);
            float Delta(float frame,bool entering)=>(float)method.Invoke(null,new object[]{frame,entering});
            Assert.That(Delta(1.2f,true),Is.InRange(.016f,.1f));
            Assert.That(Delta(.016f,true),Is.EqualTo(.016f));
            Assert.That(Delta(1.2f,false),Is.EqualTo(1.2f));
        }
        private const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        private const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        private static Type Type(string name)=>Battle.GetType("AstralOath.Client.BattleScene."+name,true);
        private static object Mode(string name)
        {
            var type=Type("OnlineBattleMode");Assert.That(Enum.GetNames(type),Does.Contain(name),"A dedicated mode must precede its use.");
            return Enum.Parse(type,name);
        }
        private static object Invoke(object target,string method,params object[] args)=>target.GetType().GetMethod(method,Instance).Invoke(target,args);
        private static object Property(object target,string name)=>target.GetType().GetProperty(name,Instance).GetValue(target);
        private static object Await(object value){((Task)value).GetAwaiter().GetResult();return value.GetType().GetProperty("Result").GetValue(value);}
        private static JObject Json(object value)=>JObject.FromObject(value,JsonSerializer.Create(new JsonSerializerSettings{ContractResolver=new CamelCasePropertyNamesContractResolver()}));

        [Test] public void DedicatedModeAppendsWithoutChangingExistingNumericIdentities()
        {
            foreach(var item in new[]{("MockArena",0),("Tower",1),("ArtifactTrial",2),("Replay",3),("Spectator",4),("Dungeon",5)})
                Assert.That(Convert.ToInt32(Mode(item.Item1)),Is.EqualTo(item.Item2));
        }

        [Test] public void DungeonLoadEntryAndOwnedOverlayMountArePublic()
        {
            var launch=Type("BattleOnlineLaunch");
            Assert.That(launch.GetMethod("LoadDungeonAsync",BindingFlags.Public|BindingFlags.Static),Is.Not.Null);
            Assert.That(launch.GetEvent("DungeonFinished",BindingFlags.Public|BindingFlags.Static)?.EventHandlerType,
                Is.EqualTo(typeof(Action<string,BattleSnapshot>)));
            Assert.That(launch.GetProperty("DungeonOverlayRoot",BindingFlags.Public|BindingFlags.Static)?.PropertyType,Is.EqualTo(typeof(RectTransform)));
            Assert.That(launch.GetMethod("SetDungeonOverlayBlocked",BindingFlags.Public|BindingFlags.Static),Is.Not.Null);
        }

        [Test] public void LiveDungeonFetchAndCommandsUseDedicatedRoutesAndNeverReadiness()
        {
            using var f=new Fixture();using var session=f.Session();var handler=new Transport(f.Payload());
            var field=session.GetType().GetField("http",Instance);((HttpClient)field.GetValue(session)).Dispose();field.SetValue(session,new HttpClient(handler));
            Await(Invoke(session,"FetchResponseAsync",null,7UL,CancellationToken.None,false));
            Await(Invoke(session,"FetchResponseAsync",new JObject{["battleId"]="dungeon-test"},7UL,CancellationToken.None,false));
            Assert.That(handler.Paths,Is.EqualTo(new[]{"GET /api/dungeons/battles/room?after=7","POST /api/dungeons/battles/room/commands"}));
            Assert.That(handler.Bearers,Is.All.EqualTo("Bearer fixture"));
            Assert.That(handler.Paths.Any(p=>p.Contains("/arena/")||p.Contains("/ready")||p.Contains("rank-up")),Is.False);
        }

        [Test] public void LiveDungeonHydratesActualSlimeSnapshotWithoutFakeHeroDefinition()
        {
            using var f=new Fixture();using var session=f.Session();f.Open(session,f.Payload());
            var snapshot=(BattleSnapshot)Property(session,"Snapshot");
            Assert.That(snapshot.Mode,Is.EqualTo(BattleMode.Pve));
            var monsters=snapshot.Units.Where(u=>u.Slot.Side==BattleSide.Enemy).ToArray();Assert.That(monsters.Length,Is.EqualTo(4));
            Assert.That(monsters.All(u=>u.DefinitionId=="preview.slime"&&u.NameKey=="battle.preview.slime"&&u.Resource==null),Is.True);
            Assert.That(monsters.Select(u=>u.Stats.MaxHealth),Is.EqualTo(f.Match.Snapshot.Units.Where(u=>u.Slot.Side==BattleSide.Enemy).Select(u=>u.Stats.MaxHealth)));
            Assert.That(Property(session,"ClockUnavailable"),Is.False);
            Assert.That(Property(session,"HasOnlineHeader"),Is.False);
            Assert.That(Property(session,"PresentationMode").ToString(),Is.EqualTo("Dungeon"));
        }

        [TestCase("definitionId","unknown.monster")]
        [TestCase("nameKey","wrong.name")]
        public void DungeonRejectsUnknownMonsterIdentities(string key,string value)
        {
            using var f=new Fixture();using var session=f.Session();var payload=f.Payload();
            ((JObject)((JArray)payload["snapshot"]["units"]).First(u=>(int)u["slot"]["side"]==1))[key]=value;
            var error=Assert.Throws<TargetInvocationException>(()=>f.Open(session,payload));Assert.That(error.InnerException,Is.TypeOf<InvalidDataException>());
        }

        [TestCase(false)] [TestCase(true)] public void DungeonRejectsPvpRulesAndFrenzy(bool frenzy)
        {
            using var f=new Fixture();using var session=f.Session();var payload=f.Payload();
            if(frenzy)payload["snapshot"]["frenzy"]=new JObject();else payload["snapshot"]["mode"]=(int)BattleMode.Pvp;
            var error=Assert.Throws<TargetInvocationException>(()=>f.Open(session,payload));Assert.That(error.InnerException,Is.TypeOf<InvalidDataException>());
        }

        [Test] public void LegacyMonsterSnapshotWithoutRankKeepsUnknownInsteadOfInventingNormal()
        {
            using var f=new Fixture();using var session=f.Session();var payload=f.Payload();
            foreach(var unit in ((JArray)payload["snapshot"]["units"]).OfType<JObject>())unit.Remove("monsterRank");
            f.Open(session,payload);
            Assert.That(((BattleSnapshot)Property(session,"Snapshot")).Units.Where(u=>u.Slot.Side==BattleSide.Enemy)
                .All(u=>u.MonsterRank==null),Is.True);
        }

        [TestCase(BattleElement.Fire,"fire")][TestCase(BattleElement.Ice,"ice")]
        [TestCase(BattleElement.Wind,"wind")][TestCase(BattleElement.Dark,"dark")]
        public void AuthoredSlimeSkinFollowsElementAndReallyPlays(BattleElement element,string expected)
        {
            var type=Type("BattlePreviewActor");var select=type.GetMethod("UseMonsterSkin",Instance);Assert.That(select,Is.Not.Null);
            var root=new GameObject("SlimeTest");root.SetActive(false);var actor=root.AddComponent(type);
            try
            {
                var prefix="Assets/Game/Modules/BattleScene/Res/Units/Slime/";
                type.GetField("skeleton",Instance).SetValue(actor,global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<TextAsset>(prefix+"slime.spine.json"));
                type.GetField("atlas",Instance).SetValue(actor,global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<TextAsset>(prefix+"slime.atlas.txt"));
                type.GetField("page",Instance).SetValue(actor,global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<Texture2D>(prefix+"slime.png"));
                type.GetField("pageName",Instance).SetValue(actor,"slime.sct");
                // A deliberately wrong authored skin proves the selection is not a retained slot convention.
                type.GetField("skin",Instance).SetValue(actor,"light");select.Invoke(actor,new object[]{element});
                Assert.That(type.GetField("skin",Instance).GetValue(actor),Is.EqualTo(expected));
                Invoke(actor,"EnableEditorPreview");Assert.That((float)Invoke(actor,"PlayBattleAnimation","skill1"),Is.GreaterThan(0));
                Invoke(actor,"AdvanceEditorPreview",.05f);
                Assert.That(root.GetComponentsInChildren<MeshFilter>(true).Any(m=>m.sharedMesh&&m.sharedMesh.vertexCount>0),Is.True);
            }
            finally {Invoke(actor,"DisableEditorPreview");UnityEngine.Object.DestroyImmediate(root);}
        }

        [Test] public void HostUnsupportedSlimeElementIsRejectedRatherThanMappedBySlot()
        {
            var type=Type("BattlePreviewActor");var select=type.GetMethod("UseMonsterSkin",Instance);Assert.That(select,Is.Not.Null);
            var root=new GameObject("SlimeInvalid");root.SetActive(false);var actor=root.AddComponent(type);
            try
            {
                var error=Assert.Throws<TargetInvocationException>(()=>select.Invoke(actor,new object[]{BattleElement.Light}));
                Assert.That(error.InnerException,Is.TypeOf<ArgumentOutOfRangeException>());
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }

        [Test] public void DungeonPreservesOpeningNpcActionsInsteadOfSkippingToTheirFinalState()
        {
            using var f=new Fixture();using var session=f.Session();var payload=f.Payload();
            var opening=(JObject)payload["snapshot"].DeepClone();opening["lastEventSequence"]=0;opening["lastCommandSequence"]=0;
            payload["openingSnapshot"]=opening;payload["snapshot"]["lastEventSequence"]=1;payload["snapshot"]["lastCommandSequence"]=1;
            payload["events"]=new JArray(new JObject{["sequence"]=1,["turnNumber"]=1,["kind"]=(int)BattleFlowEventKind.Action,
                ["sourceId"]="enemy-1",["targetId"]="ally-1",["amount"]=0,["skillId"]=BattlePreviewFactory.SlimeSkillId,
                ["presentationId"]=BattlePreviewFactory.SlimeSkillId,["origin"]=(int)BattleActionOrigin.Primary,["hitKind"]=(int)BattleHitKind.None,["useSoulBurn"]=false});
            f.Open(session,payload);
            Assert.That(((BattleSnapshot)Property(session,"Snapshot")).LastEventSequence,Is.Zero);
            Assert.That(Invoke(session,"Tick",true,true),Is.Not.Null);
            Assert.That(((BattleSnapshot)Property(session,"Snapshot")).LastEventSequence,Is.EqualTo(1UL));
        }

        [Test] public void DungeonReplayRemainsPveReadonlyAndPreservesRealAbandonSnapshot()
        {
            using var f=new Fixture();var payload=f.Payload();var snapshot=payload["snapshot"];
            var detail=new JObject{["record"]=new JObject{["mode"]="dungeon",["contentHash"]=f.Hash,["rulesVersion"]=BattlePreviewFactory.RulesVersion,["replayVersion"]=1,["replayAvailable"]=true,["terminalReason"]="abandoned"},
                ["presentation"]=new JObject{["archiveId"]=new string('a',32),["catalogHash"]=f.Hash},["initial"]=snapshot.DeepClone(),["result"]=snapshot.DeepClone()};
            var frames=new JArray(new JObject{["index"]=0,["decisionMilliseconds"]=0,["totalWaitMilliseconds"]=0,["update"]=payload});
            var data=Type("BattleReplayData").GetMethod("Parse",Static).Invoke(null,new object[]{detail.ToString(),frames.ToString(),new string('a',32)});
            using var session=(IDisposable)Type("BattleOnlineSession").GetMethod("ForReplay",Static).Invoke(null,new[]{data});
            Assert.That(Property(session,"PresentationMode").ToString(),Is.EqualTo("Dungeon"));
            Assert.That(Property(session,"CanSubmit"),Is.False);Assert.That(Property(session,"HasOnlineHeader"),Is.False);
            Assert.That((int)detail["result"]["outcome"],Is.EqualTo((int)BattleOutcome.InProgress));
            detail["record"]["mode"]="unknown";
            Assert.Throws<TargetInvocationException>(()=>Type("BattleReplayData").GetMethod("Parse",Static).Invoke(null,new object[]{detail.ToString(),frames.ToString(),new string('a',32)}));
        }

        [Test] public void FinishedCallbackWaitsForPresentationAndFiresOnceWithOwnedInputGate()
        {
            using var f=new Fixture();var launch=Type("BattleOnlineLaunch");
            var bind=launch.GetMethod("BindDungeon",Static);Assert.That(bind,Is.Not.Null);
            var complete=launch.GetMethod("NotifyDungeonFinished",Static);Assert.That(complete,Is.Not.Null);
            var clear=launch.GetMethod("ClearDungeon",Static);Assert.That(clear,Is.Not.Null);
            var root=new GameObject("DungeonTest",typeof(RectTransform));
            int count=0;bool blocked=false;Action<string,BattleSnapshot> onFinished=(id,s)=>{Assert.That(id,Is.EqualTo("dungeon-test"));count++;};
            var signal=launch.GetEvent("DungeonFinished",Static);signal.AddEventHandler(null,onFinished);
            try
            {
                bind.Invoke(null,new object[]{"dungeon-test",(RectTransform)root.transform,new Action<bool>(b=>blocked=b)});
                var snapshot=f.Match.Snapshot;var terminal=BattlePresentationWire.Snapshot(snapshot.BattleId,snapshot.RulesVersion,1,0,1,snapshot.CurrentActorId,
                    BattleOutcome.AllyVictory,0,0,snapshot.Units.ToArray(),mode:BattleMode.Pve);
                complete.Invoke(null,new object[]{terminal,true});Assert.That(count,Is.Zero);
                complete.Invoke(null,new object[]{terminal,false});complete.Invoke(null,new object[]{terminal,false});
                Assert.That(count,Is.EqualTo(1));Assert.That(blocked,Is.True);
                launch.GetMethod("SetDungeonOverlayBlocked",Static).Invoke(null,new object[]{false});Assert.That(blocked,Is.False);
                Assert.That(launch.GetProperty("DungeonOverlayRoot",Static).GetValue(null),Is.SameAs(root.transform));
                clear.Invoke(null,new object[]{"dungeon-test"});Assert.That(launch.GetProperty("DungeonOverlayRoot",Static).GetValue(null),Is.Null);
            }
            finally {signal.RemoveEventHandler(null,onFinished);clear.Invoke(null,new object[]{"dungeon-test"});UnityEngine.Object.DestroyImmediate(root);}
        }

        private sealed class Fixture:IDisposable
        {
            internal readonly TextAsset Asset;
            internal readonly BattleCatalogData Catalog;
            internal readonly BattleMatch Match;
            internal readonly string Hash;
            internal Fixture()
            {
                Asset=new TextAsset(File.ReadAllText(Path.Combine(Application.dataPath,"Game/Modules/BattleScene/Configs/BattleCatalog.json")));
                Catalog=JsonConvert.DeserializeObject<BattleCatalogData>(Asset.text);Match=BattlePreviewFactory.Create("dungeon-test",83,Catalog);
                using var hash=SHA256.Create();Hash=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(Asset.text.TrimStart('\ufeff').Replace("\r\n","\n")))).Replace("-","");
            }
            internal IDisposable Session()=> (IDisposable)Activator.CreateInstance(Type("BattleOnlineSession"),Instance,null,
                new object[]{new Uri("http://127.0.0.1:1"),"room","dungeon-test",Hash,"fixture",true,Mode("Dungeon"),Hash},null);
            internal JObject Payload()=>new JObject{["contentHash"]=Hash,["snapshot"]=Json(Match.Snapshot),["events"]=new JArray(Match.OpeningEvents.Select(e=>Json(e))),["snapshotReset"]=false};
            internal void Open(object session,JObject payload)=>Invoke(session,"Open",Asset,Catalog,(payload,0d,0d));
            public void Dispose()=>UnityEngine.Object.DestroyImmediate(Asset);
        }
        private sealed class Transport:HttpMessageHandler
        {
            private readonly JObject payload;
            internal readonly List<string> Paths=new List<string>(),Bearers=new List<string>();
            internal Transport(JObject payload)=>this.payload=payload;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {Paths.Add(request.Method+" "+request.RequestUri.PathAndQuery);Bearers.Add(request.Headers.Authorization.ToString());return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(payload.ToString())});}
        }
    }
}
#endif
