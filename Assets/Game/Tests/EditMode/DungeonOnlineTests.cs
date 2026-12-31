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
        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator ReadyRosterProvidesBothBodiesAndEventsWithoutAnotherParse()
        {
            using var stage=new WarmStage();
            var warm=stage.Warm(CancellationToken.None);
            while(!warm.IsCompleted)yield return null;
            warm.GetAwaiter().GetResult();
            // Every pack is local and the editor provider completes synchronously. Occupy
            // the parser slots so a second parse cannot be concealed by a quick worker.
            var slots=stage.HoldWorkers();
            Task install;
            bool ready;
            try
            {
                install=stage.Install();
                ready=install.IsCompleted;
            }
            finally{stage.Workers.Release(slots);}
            while(!install.IsCompleted)yield return null;
            install.GetAwaiter().GetResult();
            Assert.That(ready,Is.True,"The selected roster queued another parser after formation warm-up.");
            var sources=(System.Collections.IDictionary)Type("BattleHudPreview").GetField("onlineModels",Instance).GetValue(stage.Host);
            foreach(var key in new[]{"c1067","characterlab/source/model/tamarinne_t.scsp"})
            {
                var source=sources[key];
                Assert.That(source,Is.Not.Null,key);
                Assert.That(source.GetType().GetField("Events",Instance).GetValue(source),Is.Not.Null,key);
            }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator CancelledFormationParseCanBeRetried()
        {
            using var stage=new WarmStage();
            using var cancel=new CancellationTokenSource();
            var slots=stage.HoldWorkers();
            Task blocked;
            try
            {
                blocked=stage.Warm(cancel.Token);
                cancel.Cancel();
            }
            finally{stage.Workers.Release(slots);}
            while(!blocked.IsCompleted)yield return null;
            Assert.That(blocked.IsCanceled,Is.True,"Warm-up must include the queued models.");
            var retry=stage.Warm(CancellationToken.None);
            while(!retry.IsCompleted)yield return null;
            retry.GetAwaiter().GetResult();
            var install=stage.Install();
            while(!install.IsCompleted)yield return null;
            install.GetAwaiter().GetResult();
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator SameHeroAfterBodyChangeUsesTheCurrentSource()
        {
            using var stage=new WarmStage();
            var warm=stage.Warm(CancellationToken.None);
            while(!warm.IsCompleted)yield return null;
            warm.GetAwaiter().GetResult();
            // Change a private clone only. The logical hero and document are unchanged.
            stage.Pack.model.scale=.0125f;
            var install=stage.Install();
            while(!install.IsCompleted)yield return null;
            install.GetAwaiter().GetResult();
            var sources=(System.Collections.IDictionary)Type("BattleHudPreview").GetField("onlineModels",Instance).GetValue(stage.Host);
            var source=sources["c1067"];
            var body=source.GetType().GetField("Source",Instance).GetValue(source);
            Assert.That(Property(body,"Scale"),Is.EqualTo(.0125f));
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator RebindingCancelsOldWorkBeforeReleasingItsPacks()
        {
            using var stage=new WarmStage();
            var slots=stage.HoldWorkers();
            Task old,enemies,current;
            try
            {
                old=stage.Warm(CancellationToken.None);
                var monsters=UnityEditor.AssetDatabase.LoadAssetAtPath<global::AstralOath.Client.BattleScene.BattleMonsterAssets>(
                    "Assets/Game/Modules/BattleScene/Configs/BattleMonsterAssets.asset");
                stage.Host.GetType().GetField("monsters",Instance).SetValue(stage.Host,monsters);
                enemies=(Task)Invoke(stage.Host,"WarmDungeonAsync",new[]{monsters.entries[0].id},CancellationToken.None);
                stage.Rebind();
                current=stage.Warm(CancellationToken.None);
            }
            finally{stage.Workers.Release(slots);}
            while(!old.IsCompleted||!enemies.IsCompleted||!current.IsCompleted)yield return null;
            current.GetAwaiter().GetResult();
            Assert.That(old.IsCanceled,Is.True);
            Assert.That(enemies.IsCanceled,Is.True,enemies.Exception?.ToString());
            var install=stage.Install();
            while(!install.IsCompleted)yield return null;
            install.GetAwaiter().GetResult();
        }

        private sealed class WarmStage:IDisposable,global::AstralOath.Client.Core.IAssetService
        {
            readonly UnityEngine.SceneManagement.Scene scene=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            readonly global::AstralOath.Client.Core.BindingScope owner=new global::AstralOath.Client.Core.BindingScope(CancellationToken.None);
            readonly global::AstralOath.Client.Core.IAssetService provider;
            internal global::AstralOath.Client.BattleScene.BattleHeroAssets Pack;
            readonly BattleSnapshot opening;
            internal readonly Component Host;
            internal readonly SemaphoreSlim Workers;
            internal WarmStage()
            {
                using var fixture=new Fixture();
                var ids=Enumerable.Repeat("c1067",4).ToArray();
                opening=BattlePreviewFactory.Create("WarmStage",55,fixture.Catalog,ids,ids,true).Snapshot;
                var units=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Units"));
                units.SetActive(false);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(units,scene);
                foreach(var side in new[]{"Allies","Enemies"})
                {
                    var team=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(side));
                    team.transform.SetParent(units.transform,false);
                    for(int i=0;i<4;i++)
                    {
                        var slot=new GameObject("Slot"+i);
                        slot.transform.SetParent(team.transform,false);
                        slot.AddComponent(Type("BattlePreviewActor"));
                    }
                }
                var root=new GameObject("WarmHost",typeof(RectTransform));
                root.SetActive(false);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,scene);
                Host=root.AddComponent(Type("BattleHudPreview"));
                var index=UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/BattleRoster.json");
                Host.GetType().GetField("rosterIndex",Instance).SetValue(Host,index);
                provider=(global::AstralOath.Client.Core.IAssetService)Activator.CreateInstance(Type("BattlePreviewAssets"),Instance,null,new object[]{index},null);
                Invoke(Host,"BindRosterAssets",this,owner);
                Workers=(SemaphoreSlim)Host.GetType().GetField("modelWorkers",Instance).GetValue(Host);
            }
            public async Task<T> LoadAsync<T>(string address,global::AstralOath.Client.Core.BindingScope scope) where T:UnityEngine.Object
            {
                var asset=await provider.LoadAsync<T>(address,scope);
                if(!(asset is global::AstralOath.Client.BattleScene.BattleHeroAssets pack)||pack.heroId!="c1067")return asset;
                var clone=UnityEngine.Object.Instantiate(pack);
                scope.Add(()=>UnityEngine.Object.DestroyImmediate(clone));
                Assert.That(clone.model,Is.Not.SameAs(pack.model));
                Pack=clone;
                return (T)(UnityEngine.Object)clone;
            }
            internal void Rebind()
            {
                Invoke(Host,"OnDisable");
                Assert.That(!Pack,Is.True);
                Invoke(Host,"BindRosterAssets",this,owner);
            }
            internal Task Warm(CancellationToken token)=>(Task)Invoke(Host,"WarmOnlineModelsAsync",new[]{"c1067"},token);
            internal Task Install()=>(Task)Invoke(Host,"ConfigureOnlineRosterAsync",opening,owner.Token);
            internal int HoldWorkers()
            {
                int count=0;
                while(Workers.Wait(0))count++;
                Assert.That(count,Is.Positive);
                return count;
            }
            public void Dispose()
            {
                try{owner.Dispose();}
                finally{UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);}
            }
        }

        [TestCase("spirit_d_b_mon1","skeleton_d_c_mon")]
        [TestCase("undeadcd_d_n_mon1","skeleton_d_c")]
        [TestCase("undeadcd_i_e","skeleton_i_c")]
        [TestCase("undeadcd_w_n","skeleton_w_c")]
        public void SelectedDungeonIncludesOnlyReachableSummons(string caster,string summon)
        {
            var art=UnityEditor.AssetDatabase.LoadAssetAtPath<global::AstralOath.Client.BattleScene.BattleMonsterAssets>(
                "Assets/Game/Modules/BattleScene/Configs/BattleMonsterAssets.asset");
            var rules=JsonConvert.DeserializeObject<BattleMonsterCatalog.Data>(art.catalog.text);
            var available=art.entries.Select(row=>row.id).ToArray();
            var host=Battle.GetType("AstralOath.Client.BattleScene.BattleHudPreview",true);
            var method=host.GetMethod("MonsterRoster",BindingFlags.Static|BindingFlags.NonPublic);
            var args=new object[]{available,new[]{caster},Array.Empty<string>(),rules};
            var chosen=(string[])method.Invoke(null,args);
            Assert.That(chosen,Is.EquivalentTo(new[]{caster,summon}),"Inspection lists the caster but not its future summons.");
        }

        [Test] public void SelectedDungeonWarmsOnlyItsOwnWavesAndTheActualOpening()
        {
            var host=Battle.GetType("AstralOath.Client.BattleScene.BattleHudPreview",true);
            var method=host.GetMethod("MonsterRoster",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.That(method,Is.Not.Null);
            var all=new[]{"opening","otherStage","secondWave","late"};
            string[] Choose(string[] inspected,string[] opening)=> (string[])method.Invoke(null,new object[]{all,inspected,opening,null});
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

        // version 是服务端返回的首帧版本。活跃版本可以续战，后续读帧和提交出招都必须保留首帧版本。返回 void。
        [TestCase(39)]
        [TestCase(40)]
        [TestCase(41)]
        [TestCase(42)]
        [TestCase(43)]
        [TestCase(44)]
        [TestCase(45)]
        [TestCase(46)]
        [TestCase(47)]
        public void LiveBattlePinsOpeningRules(int version)
        {
            using var fixture = new Fixture();
            using var session = fixture.Session();
            var payload = fixture.Payload();
            var state = (JObject)payload["snapshot"];
            state["rulesVersion"] = version;
            state["currentActorId"] = fixture.Match.Snapshot.Units.First(row => row.Slot.Side == BattleSide.Ally).InstanceId;
            fixture.Open(session, payload);
            var snapshot = (BattleSnapshot)Property(session, "Snapshot");
            Assert.That(snapshot.RulesVersion, Is.EqualTo(version));
            var handler = new Transport(payload);
            var field = session.GetType().GetField("http", Instance);
            ((HttpClient)field.GetValue(session)).Dispose();
            field.SetValue(session, new HttpClient(handler));
            Assert.That(Invoke(session, "Submit", "skill", "enemy-1", false), Is.True);
            Assert.That((int)handler.Command["rulesVersion"], Is.EqualTo(version));
            for (int next = 38; next <= (int)BattlePreviewFactory.RulesVersion + 1; next++)
            {
                if (next == version) continue;
                state["rulesVersion"] = next;
                var error = Assert.Throws<TargetInvocationException>(() => Invoke(session, "ReadSnapshot", state));
                Assert.That(error.InnerException, Is.TypeOf<InvalidDataException>(), "Switched to " + next);
            }
        }

        // version 为仅录像可用的历史版本或未知版本。实战首帧必须拒绝，返回 void。
        [TestCase(38)]
        [TestCase((int)BattlePreviewFactory.RulesVersion + 1)]
        public void LiveBattlePinsOpeningRulesRejectUnsupported(int version)
        {
            using var fixture = new Fixture();
            using var session = fixture.Session();
            var payload = fixture.Payload();
            payload["snapshot"]["rulesVersion"] = version;
            var error = Assert.Throws<TargetInvocationException>(() => fixture.Open(session, payload));
            Assert.That(error.InnerException, Is.TypeOf<InvalidDataException>());
        }

        // 旧版和新版即使都可用于实战，也不允许在同一个首包中混用。无参数和返回值。
        [Test]
        public void LiveBattlePinsOpeningRulesBeforeTheFirstAction()
        {
            using var f = new Fixture();
            using var session = f.Session();
            var payload = f.Payload();
            var opening = (JObject)payload["snapshot"].DeepClone();
            opening["lastCommandSequence"] = 0;
            opening["lastEventSequence"] = 0;
            opening["rulesVersion"] = 39;
            payload["openingSnapshot"] = opening;
            payload["snapshot"]["rulesVersion"] = 40;
            payload["snapshot"]["lastCommandSequence"] = 1;
            payload["snapshot"]["lastEventSequence"] = 1;
            payload["events"] = new JArray(new JObject { ["sequence"] = 1, ["turnNumber"] = 1,
                ["kind"] = (int)BattleFlowEventKind.Action, ["sourceId"] = "enemy-1", ["targetId"] = "ally-1",
                ["amount"] = 0, ["skillId"] = BattlePreviewFactory.SlimeSkillId, ["presentationId"] = BattlePreviewFactory.SlimeSkillId,
                ["origin"] = (int)BattleActionOrigin.Primary, ["hitKind"] = (int)BattleHitKind.None, ["useSoulBurn"] = false });
            var error = Assert.Throws<TargetInvocationException>(() => f.Open(session, payload));
            Assert.That(error.InnerException, Is.TypeOf<InvalidDataException>());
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

        // commands 为 int 已完成的操作数。返回 void，只有真正入场才展示初始神器，重连快照不得回灌历史提示。
        [TestCase(0)]
        [TestCase(2)]
        public void OnlyFreshSessionsShowOpeningArtifacts(int commands)
        {
            using var f = new Fixture();
            using var session = f.Session();
            var payload = f.Payload();
            payload["snapshot"]["lastCommandSequence"] = commands;
            payload["snapshot"]["lastEventSequence"] = 1;
            payload["events"] = new JArray(new JObject
            {
                ["sequence"] = 1, ["turnNumber"] = 1, ["kind"] = (int)BattleFlowEventKind.ArtifactTriggered,
                ["sourceId"] = "ally-1", ["targetId"] = "ally-1", ["skillId"] = "efa08", ["amount"] = 3,
                ["origin"] = (int)BattleActionOrigin.Primary, ["hitKind"] = (int)BattleHitKind.None, ["useSoulBurn"] = false
            });
            f.Open(session, payload);
            var cues = (IReadOnlyList<BattleFlowEvent>)Property(session, "OpeningArtifactEvents");
            if (commands > 0) Assert.That(cues, Is.Empty);
            else Assert.That(cues.Single().Amount, Is.EqualTo(3));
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
            internal JObject Command;
            internal readonly List<string> Paths=new List<string>(),Bearers=new List<string>();
            internal Transport(JObject payload)=>this.payload=payload;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                Paths.Add(request.Method+" "+request.RequestUri.PathAndQuery);
                Bearers.Add(request.Headers.Authorization.ToString());
                if (request.Content != null) Command = JObject.Parse(request.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(payload.ToString())});
            }
        }
    }
}
#endif
