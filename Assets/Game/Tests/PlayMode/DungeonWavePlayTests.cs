#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Real Shared commands, real online decoder/queue, original imported NPCs and actual BattleScene.
    // The transport is an injected accepted batch, not a live server/database or whole-game claim.
    public sealed class DungeonWavePlayTests
    {
        const BindingFlags Members=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        Scene scene;BindingScope owner;IDisposable session;

        // target 表示顶栏实际节点。使用当前输入系统验证最先命中的控制，返回 void。
        internal static void AssertTopHit(Transform target)
        {
            Canvas.ForceUpdateCanvases();
            var input=UnityEngine.EventSystems.EventSystem.current;
            var button=target.GetComponent<GameButton>();
            Assert.That(button&&button.IsInteractable()&&button.targetGraphic.raycastTarget,Is.True,target.name);
            var raycaster=target.GetComponentInParent<UnityEngine.UI.GraphicRaycaster>();
            var pointer=new UnityEngine.EventSystems.PointerEventData(input)
            {
                position=RectTransformUtility.WorldToScreenPoint(raycaster.eventCamera,target.position)
            };
            var hits=new List<UnityEngine.EventSystems.RaycastResult>();
            input.RaycastAll(pointer,hits);
            Assert.That(hits.Count,Is.Positive,target.name);
            Assert.That(hits[0].gameObject.GetComponentInParent<GameButton>(),Is.SameAs(button),
                target.name+" blocked by "+hits[0].gameObject.name);
        }
        static object Field(object target,string name)=>target.GetType().GetField(name,Members).GetValue(target);
        static object Call(object target,string name,params object[] args)=>target.GetType().GetMethod(name,Members).Invoke(target,args);
        static JObject Json(object value)=>JObject.FromObject(value,JsonSerializer.Create(new JsonSerializerSettings{ContractResolver=new CamelCasePropertyNamesContractResolver()}));
        static IEnumerator Done(Task task){while(!task.IsCompleted)yield return null;task.GetAwaiter().GetResult();}

        // 无参数。返回 IEnumerator，驱动真实饰品副本增援，比较同模型士兵在开场和战中创建时的身体与头顶条尺寸。
        [UnityTest,Timeout(120000)]
        public IEnumerator IceGuardSummonKeepsTheOpeningSkeletonAndMarkerSize()
        {
            var data=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json");
            var catalog=JsonConvert.DeserializeObject<BattleCatalogData>(data.text);
            var art=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<BattleMonsterAssets>("Assets/Game/Modules/BattleScene/Configs/BattleMonsterAssets.asset");
            var monsters=new BattleMonsterCatalog(JsonConvert.DeserializeObject<BattleMonsterCatalog.Data>(art.catalog.text));
            var guards=new[]{"skeleton_i_e","undeadcd_i_e","skeleton_i_e"}.Select((id,i)=>BattleUnit.CreateMonster("guard-"+i,
                monsters.GetDefinition(id),new BattleSlot(BattleSide.Enemy,i+1),50,MonsterRank.Normal,
                new BattleStats(1,5000,0,i==1?300:1,0,15000,0,0))).ToArray();
            var allies=new[]{"c1001","c1002","c1005","c2007"}.Select(id=>new BattleOwnedHero(id,60,6,6)).ToArray();
            var match=BattlePreviewFactory.CreateOwnedEncounter("ice-guards",73,catalog,allies,guards,monsters:monsters,
                waves:new[]{new BattleWaveDefinition("guards",guards,false)});
            var initial=match.Snapshot;
            Assert.That(initial.CurrentActorId,Is.EqualTo("guard-1"));
            var cast=match.Submit(new BattleSkillCommand(initial.BattleId,initial.RulesVersion,initial.LastCommandSequence+1,
                "summon",initial.CurrentActorId,"ms_undead_c_i_2",initial.Units.First(u=>u.Slot.Side==BattleSide.Ally).InstanceId,false));
            Assert.That(cast.Status,Is.EqualTo(BattleCommandStatus.Accepted));
            var added=match.Snapshot.Units.Single(u=>u.DefinitionId=="skeleton_i_c");
            Assert.That(added.Slot.Position,Is.EqualTo(4));

            SceneManager.sceneLoaded+=DisablePreview;
            scene=BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            var host=scene.GetRootGameObjects().Select(root=>root.GetComponent<BattleHudPreview>()).Single(value=>value);
            owner=new BindingScope(default);
            if(!Object.FindObjectsOfType<AudioListener>().Any(value=>value.isActiveAndEnabled))
                SceneManager.MoveGameObjectToScene(new GameObject("TestAudio",typeof(AudioListener)),scene);
            var type=typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession",true);
            var provider=type.Assembly.GetType("AstralOath.Client.BattleScene.BattlePreviewAssets",true);
            host.BindRosterAssets((IAssetService)Activator.CreateInstance(provider,Members,null,new[]{Field(host,"rosterIndex")},null),owner);
            using var hash=SHA256.Create();
            string digest=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(data.text.TrimStart('\ufeff').Replace("\r\n","\n")))).Replace("-","");
            var mode=Enum.Parse(type.Assembly.GetType("AstralOath.Client.BattleScene.OnlineBattleMode"),"Dungeon");
            session=(IDisposable)Activator.CreateInstance(type,Members,null,new object[]{new Uri("http://127.0.0.1:1"),initial.BattleId,initial.BattleId,"fixture-rules","fixture",true,mode,digest},null);
            type.GetField("nextPoll",Members).SetValue(session,float.MaxValue);
            var opening=new JObject{["contentHash"]="fixture-rules",["snapshot"]=Json(initial),["events"]=new JArray(match.OpeningEvents.Select(Json)),["snapshotReset"]=false};
            var display=(BattleCatalogData)Call(host,"AcceptOnlineSnapshot",session,(opening,0d,0d));
            yield return Done((Task)Call(host,"ConfigureOnlineRosterAsync",initial,owner.Token));
            var transitions=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            Call(host,"SetDungeonUi",new DungeonBattleUi("饰品",_=>Task.CompletedTask,_=>Task.CompletedTask,"accessory_20"));
            Call(host,"PrepareOnline",session,transitions,display);
            Call(host,"FinishOnlineEntry");
            var simulation=Field(host,"simulation");
            var views=(IDictionary)Field(simulation,"views");
            var updateType=type.GetNestedType("Update",BindingFlags.NonPublic);
            var update=Activator.CreateInstance(updateType,true);
            updateType.GetField("Snapshot",Members).SetValue(update,match.Snapshot);
            updateType.GetField("Events",Members).SetValue(update,cast.Events.ToArray());
            type.GetField("openingActions",Members).SetValue(session,update);
            double deadline=Time.realtimeSinceStartupAsDouble+25;
            while(!views.Contains(added.InstanceId)&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            Assert.That(views.Contains(added.InstanceId),Is.True,"The summoning action must reach the presentation roster.");
            var busy=simulation.GetType().GetProperty("Busy",Members);
            while((bool)busy.GetValue(simulation)&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            Assert.That((bool)busy.GetValue(simulation),Is.False,"Wait for the skill camera to return to the formation.");
            yield return null;

            var sizes=new[]{"guard-0",added.InstanceId,"guard-2"}.Select(id=>{
                var view=views[id];
                var actor=(BattlePreviewActor)view.GetType().GetProperty("Actor",Members).GetValue(view);
                var body=(Renderer)actor.GetType().GetProperty("PresentationRenderer",Members).GetValue(actor);
                var marker=(GameObject)Field(view,"marker");
                Assert.That(marker.activeInHierarchy,Is.True,id);
                return (body:body.transform.lossyScale.y,bar:marker.transform.localScale.x);
            }).ToArray();
            Debug.Log("IceGuards "+string.Join(", ",sizes.Select(s=>$"body={s.body:F5} bar={s.bar:F5}")));
            var output=Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_WAVE_CAPTURE");
            if(!string.IsNullOrEmpty(output))
            {
                yield return Capture("IceGuards");
                yield return BattleActionFeedbackVisualTests.CaptureScene(scene,"IceWide",output,2560,1080);
                yield return BattleActionFeedbackVisualTests.CaptureScene(scene,"IceNarrow",output,1280,960);
            }
            foreach(var other in sizes.Skip(1))
            {
                Assert.That(other.body,Is.EqualTo(sizes[0].body).Within(.001f),"Idle body scale");
                Assert.That(other.bar,Is.EqualTo(sizes[0].bar).Within(.001f),"Idle health bar scale");
            }
        }

        [UnityTest]
        public IEnumerator DungeonPauseKeepsTheConfirmationBoundUntilTheRequestReturns()
        {
            var root=new GameObject("PauseFixture",typeof(Canvas));
            var prefab=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/DungeonPause.prefab");
            var pending=new TaskCompletionSource<bool>();int requests=0;
            System.Threading.CancellationToken request=default;
            var ui=new DungeonBattleUi("test",ct=>{requests++;request=ct;return pending.Task;});
            var type=typeof(DungeonBattleUi).Assembly.GetType("AstralOath.Client.BattleScene.DungeonPauseBinder",true);
            using var menu=(IDisposable)Activator.CreateInstance(type,Members,null,
                new object[]{root.transform,prefab,new Func<string,string>(s=>s),new Action<bool>(_=>{}),ui},null);
            try
            {
                Call(menu,"Show");
                var pause=root.transform.Find("DungeonPause").GetComponent<BindingMap>();
                pause.Require<GameButton>("abandon").onClick.Invoke();
                var overlay=pause.Require<BindingMap>("confirmation");
                var yes=overlay.Require<GameButton>("confirm");var no=overlay.Require<GameButton>("cancel");
                yes.onClick.Invoke();yes.onClick.Invoke();no.onClick.Invoke();
                Assert.That(requests,Is.EqualTo(1));
                Assert.That(request.IsCancellationRequested,Is.False,"An accepted HTTP abandon must not lose its exit continuation.");
                Assert.That(overlay.gameObject.activeSelf,Is.True);
                pending.SetResult(true);yield return null;
                no.onClick.Invoke();
                Assert.That(overlay.gameObject.activeSelf,Is.False);
                // 若上一条战斗指令先一步产生了胜负，则交由自然结算，过期请求不能继续退出。
                bool live=true;
                type.GetProperty("CanExit",Members).SetValue(menu,new Func<bool>(()=>live));
                pending=new TaskCompletionSource<bool>();
                pause.Require<GameButton>("abandon").onClick.Invoke();
                yes.onClick.Invoke();
                Assert.That(requests,Is.EqualTo(2));
                live=false;
                Call(menu,"Hide");
                Assert.That(request.IsCancellationRequested,Is.True);
                Assert.That(pause.gameObject.activeSelf,Is.False);
            }
            finally{pending.TrySetResult(true);Object.Destroy(root);}
        }

        // initial 为顶栏原先的射线开关。返回 void，验证聊天等弹板横跨进场结束时不会留下不可见的点击区。
        [TestCase(true), TestCase(false)]
        public void EntryTopKeepsTheModalInputGateAndRestoresThePriorState(bool initial)
        {
            var root=new GameObject("EntryTopFixture",typeof(RectTransform),typeof(BindingMap));
            try
            {
                foreach(var key in new[]{"Active Unit","Combat Readiness","Unit Status","Soul Gauge","Skills","Top Bar"})
                    new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(key),typeof(RectTransform)).transform.SetParent(root.transform,false);
                var top=root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Top Bar")).gameObject.AddComponent<CanvasGroup>();
                top.blocksRaycasts=initial;
                var type=typeof(DungeonBattleUi).Assembly.GetType("AstralOath.Client.BattleScene.DungeonHudCover",true);
                using var cover=(IDisposable)Activator.CreateInstance(type,Members,null,new object[]{root.GetComponent<BindingMap>()},null);
                Call(cover,"ShowEntryTop",true);
                Assert.That(top.blocksRaycasts,Is.True);
                Call(cover,"Show",false,false,false);
                Call(cover,"ShowEntryTop",false);
                Assert.That(top.blocksRaycasts,Is.False,"进场结束时仍由弹板遮住的顶栏不能截获点击。");
                Call(cover,"Show",true,true,false);
                Assert.That(top.blocksRaycasts,Is.EqualTo(initial),"收起弹板时还原进场前的顶栏设置。");
                Assert.That(top.ignoreParentGroups,Is.False);
                Call(cover,"Show",false,false,false);
                Call(cover,"ShowEntryTop",true);
                Assert.That(top.blocksRaycasts,Is.False,"已有弹板时新进场也不能越过遮罩。");
                cover.Dispose();
                Assert.That(top.blocksRaycasts,Is.EqualTo(initial));
            }
            finally{Object.DestroyImmediate(root);}
        }

        [UnityTest]
        public IEnumerator TheSceneOwnsOneHudGateAcrossCoveredAndReopenedPresentationScopes()
        {
            var root=new GameObject("DungeonGateFixture",typeof(Canvas));root.SetActive(false);
            var host=root.AddComponent<BattleHudPreview>();host.AutoStartBattle=false;
            var child=new GameObject("BattleHud",typeof(RectTransform),typeof(BindingMap));child.transform.SetParent(root.transform,false);
            typeof(BattleHudPreview).GetField("hud",Members).SetValue(host,child.GetComponent<BindingMap>());
            try
            {
                var gate=(CanvasGroup)Call(host,"EnsureHudGate");Assert.That(gate,Is.Not.Null);
                Assert.That((CanvasGroup)Call(host,"EnsureHudGate"),Is.SameAs(gate));
                Call(host,"ClearBinding");yield return null;
                Assert.That(gate&&gate.gameObject==child,Is.True,"Closing a presentation may not schedule destruction of the host-owned group.");
                Assert.That((CanvasGroup)Call(host,"EnsureHudGate"),Is.SameAs(gate));Assert.That(child.GetComponents<CanvasGroup>(),Has.Length.EqualTo(1));
            }
            finally{Object.Destroy(root);}
        }

        [UnityTest,Timeout(90000)]
        public IEnumerator DungeonAudioWarmupIsDeferredRosterBoundAndReleasedWithItsPreparation()
        {
            SceneManager.sceneLoaded+=DisablePreview;
            scene=BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            var host=scene.GetRootGameObjects().Select(root=>root.GetComponent<BattleHudPreview>()).Single(value=>value);
            owner=new BindingScope(default);
            var providerType=typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattlePreviewAssets",true);
            var provider=Activator.CreateInstance(providerType,Members,null,new[]{Field(host,"rosterIndex")},null);
            host.BindRosterAssets((IAssetService)provider,owner);
            Assert.That(host.GetType().GetMethod("WarmDungeonAudioAsync",Members),Is.Not.Null,"The staged scene must offer an asynchronous dungeon audio warmup.");
            object warm=Field(host,"dungeonAudio");
            var catalog=(TextAsset)Field(host,"audioCatalog");
            var banks=(TextAsset[])Field(host,"audioBanks");
            var impact=(TextAsset)Field(host,"impactBank");
            string[] ids={"c1005","c2007","c2011","c2049"};
            Task Start(string[] heroes)=>(Task)Call(host,"WarmDungeonAudioAsync",heroes,owner.Token);
            bool Matches(Scene target,TextAsset source,TextAsset[] assets,TextAsset hit,string[] heroes)=>
                (bool)Call(warm,"Matches",target,source,assets,hit,heroes);
            var first=Start(ids);
            Assert.That(first.IsCompleted,Is.False,"Do not load banks inline in ShowTeam.");
            Assert.That(Start(ids.Reverse().ToArray()),Is.SameAs(first),"A slot reorder must share the pending load.");
            int frame=Time.frameCount;
            yield return Done(first);
            Assert.That(Time.frameCount-frame,Is.GreaterThan(2),"A single yield followed by the entire synchronous bank load still freezes the formation.");
            var voice=Field(warm,"voice");
            Assert.That(voice,Is.Not.Null);
            var audio=(global::AstralOath.Client.Bootstrap.FmodCharacterAudioService)Field(voice,"service");
            Assert.That(audio.IsAvailable,Is.True,audio.Diagnostic);
            Assert.That(Matches(scene,catalog,banks,impact,ids),Is.True);
            Assert.That(Matches(default,catalog,banks,impact,ids),Is.False);
            Assert.That(Matches(scene,banks[0],banks,impact,ids),Is.False);
            Assert.That(Matches(scene,catalog,banks.Reverse().ToArray(),impact,ids),Is.False);
            Assert.That(Matches(scene,catalog,banks,banks[0],ids),Is.False);
            var changed=new[]{"c1001","c2007","c2011","c2049"};
            Assert.That(Matches(scene,catalog,banks,impact,changed),Is.False,"Same bank coverage is not equal hero identity.");
            Assert.That(Start(ids),Is.SameAs(first));
            // Empty squads cannot launch. Browsing one must not unload and reopen the same banks.
            yield return Done(Start(Array.Empty<string>()));
            Assert.That(audio.IsAvailable,Is.True,"Browsing an empty squad tore down the native service.");
            Assert.That(Matches(scene,catalog,banks,impact,Array.Empty<string>()),Is.False);
            Assert.That(Start(ids.Reverse().ToArray()),Is.SameAs(first));
            var swapped=Start(changed);
            Assert.That(audio.IsAvailable,Is.False,"Replacing a warmed roster must release its native service.");
            var newest=Start(ids);
            Assert.That(newest,Is.Not.SameAs(swapped));
            yield return Done(swapped);
            yield return Done(newest);
            Assert.That(Matches(scene,catalog,banks,impact,ids),Is.True,"A late superseded task cannot clear the newer voice.");
            var replacement=Field(warm,"voice");
            Assert.That(replacement,Is.Not.Null.And.Not.SameAs(voice));
            Assert.That(Call(warm,"Take",scene,catalog,banks,impact,changed),Is.Null);
            Assert.That(Field(replacement,"service"),Is.Null,"Never hand off a stale roster at battle start.");
            Assert.That(host.GetType().GetMethod("WarmSquadAudioAsync",Members),Is.Not.Null,
                "Cycling saved dungeon squads should not re-open the same native banks.");
            var saved=ids.Concat(changed).Distinct().ToArray();
            Task Browse(string[] team)=>(Task)Call(host,"WarmSquadAudioAsync",team,saved,owner.Token);
            var shared=Browse(ids);
            Assert.That(Browse(changed),Is.SameAs(shared),"Retarget an in-flight preparation.");
            yield return Done(shared);
            var prepared=Field(warm,"voice");
            Assert.That(prepared,Is.Not.Null);
            Assert.That(Matches(scene,catalog,banks,impact,ids),Is.False);
            Assert.That(Matches(scene,catalog,banks,impact,changed),Is.True);
            Assert.That(Browse(ids.Take(3).ToArray()),Is.SameAs(shared));
            Assert.That(Browse(ids),Is.SameAs(shared));
            Assert.That(Field(warm,"voice"),Is.SameAs(prepared));
            Assert.That(Call(warm,"Take",scene,catalog,banks,impact,changed),Is.Null,
                "A cached bank set must never allow a stale squad to enter battle.");
            Assert.That(Field(prepared,"service"),Is.Null);
            var badCatalog=new TextAsset("{}");
            try
            {
                LogAssert.Expect(LogType.Warning,"ASTRAL_BATTLE_AUDIO_UNAVAILABLE Invalid character audio catalog.");
                yield return Done((Task)Call(warm,"WarmAsync",scene,badCatalog,banks,impact,ids,owner.Token));
                Assert.That(Field(warm,"voice"),Is.Null,"A failed prewarm cannot poison the real launch.");
            }
            finally{Object.Destroy(badCatalog);}
            var cancel=Start(ids);
            yield return null;
            yield return null;
            Assert.That(cancel.IsCompleted,Is.False);
            owner.Dispose();
            yield return Done(cancel);
            Assert.That(Field(warm,"voice"),Is.Null);
            Assert.That(Call(warm,"Take",scene,catalog,banks,impact,ids),Is.Null);
        }

        [UnityTest]
        public IEnumerator DungeonTravelReusesRouteCellsAndReleasesTheHudOnCancellation()
        {
            SceneManager.sceneLoaded+=DisablePreview;
            scene=BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            var host=scene.GetRootGameObjects().Select(root=>root.GetComponent<BattleHudPreview>()).Single(value=>value);
            var hud=(BindingMap)Field(host,"hud");
            var art=(DungeonWaveArt)Field(host,"waveArt");
            var top=hud.transform.Find(NodeLabel.Path("Top Bar"));
            var counter=hud.Require<GameText>("wave");
            var initial=counter.rectTransform.anchoredPosition;
            var gate=counter.GetComponent<CanvasGroup>();
            var priorAlpha=gate?gate.alpha:1f;
            bool priorIgnore=gate&&gate.ignoreParentGroups,priorBlocks=!gate||gate.blocksRaycasts;
            var type=typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.DungeonWaveHud",true);
            var incomplete=Object.Instantiate(art);
            try
            {
                incomplete.mapLight=null;
                var error=Assert.Throws<TargetInvocationException>(()=>
                    Activator.CreateInstance(type,Members,null,new object[]{hud,incomplete},null));
                Assert.That(error.InnerException,Is.TypeOf<InvalidOperationException>());
                Assert.That(counter.rectTransform.anchoredPosition,Is.EqualTo(initial));
            }
            finally { Object.Destroy(incomplete); }
            const int limit=BattleWaveDefinition.MaximumWaves;
            for(int binding=0;binding<3;binding++)
            {
                using(var view=(IDisposable)Activator.CreateInstance(type,Members,null,new object[]{hud,art},null))
                {
                    // PrepareOnline can replace a binding before Unity flushes delayed destruction.
                    if(binding==1)yield return null;
                    Call(view,"SetRoute",limit,limit,true);Call(view,"SetTravel",.5f,false);
                    var map=top.Find("DungeonWaveHud/TravelMap");
                    var track=map.Find("MapTrack");
                    Assert.That(track.childCount,Is.EqualTo(limit+1));
                    var goal=track.GetChild(limit).GetComponent<UnityEngine.UI.Image>();
                    Assert.That(goal.sprite,Is.SameAs(Field(art,"mapGoal")));
                    Assert.That(goal.material,Is.SameAs(Field(art,"counterInk")),"The untouched road is too bright in linear lighting.");
                    Call(view,"SetTravel",1f,false);
                    Assert.That(goal.sprite,Is.SameAs(Field(art,"mapEnd")));
                    Call(view,"SetTravel",-1f,false);
                    Assert.That(map.gameObject.activeSelf,Is.False);
                    Call(view,"SetRoute",1,1,false);Call(view,"SetTravel",.5f,true);
                    Assert.That(track.childCount,Is.EqualTo(limit+1),"Rebinding the route must reuse its tile pool.");
                    Assert.That(track.Cast<Transform>().Count(tile=>tile.gameObject.activeSelf),Is.EqualTo(2));
                    Assert.That(map.Find("MapBoss").gameObject.activeSelf,Is.False);
                    if(binding==0)gate=counter.GetComponent<CanvasGroup>();
                    Assert.That(counter.GetComponent<CanvasGroup>(),Is.SameAs(gate));
                    Assert.That(gate.ignoreParentGroups,Is.True);
                }
                Assert.That(counter.rectTransform.anchoredPosition,Is.EqualTo(initial));
                if(binding==0)continue;
                yield return null;
                Assert.That(counter.GetComponents<CanvasGroup>(),Is.EqualTo(new[]{gate}));
                Assert.That(gate.alpha,Is.EqualTo(priorAlpha));
                Assert.That(gate.blocksRaycasts,Is.EqualTo(priorBlocks));
                Assert.That(gate.ignoreParentGroups,Is.EqualTo(priorIgnore));
                Assert.That(top.Find("DungeonWaveHud")==null,Is.True,"Cancelled route cannot survive into a second battle.");
            }
        }

        [UnityTest]
        public IEnumerator SimultaneousDungeonDeathsShareOneCueAndLaterDeathsCanPlayAgain()
        {
            SceneManager.sceneLoaded+=DisablePreview;
            scene=BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            var host=scene.GetRootGameObjects().Select(root=>root.GetComponent<BattleHudPreview>()).Single(value=>value);
            var hud=(BindingMap)Field(host,"hud");
            var art=(DungeonWaveArt)Field(host,"waveArt");
            var expected=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<AudioClip>(
                "Assets/Game/Modules/BattleScene/Res/DungeonWaves/UnitDeath.wav");
            Assert.That(expected,Is.Not.Null,"The original battle/die event must be available to the dungeon presentation.");
            var type=typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.DungeonWaveTransition",true);
            using var transition=(IDisposable)Activator.CreateInstance(type,Members,null,new object[]{hud.transform,art,null},null);
            Assert.That(type.GetMethod("PlayUnitDeath",Members),Is.Not.Null);
            var shots=(IList)Field(Field(transition,"sounds"),"playing");
            Call(transition,"PlayUnitDeath");
            Call(transition,"PlayUnitDeath");
            Assert.That(shots.Count,Is.EqualTo(1),"An area hit must not stack the identical death sample.");
            var first=(UiAudioPlayback)shots[0];
            Assert.That(first.GetComponent<AudioSource>().clip,Is.SameAs(expected));
            yield return null;
            Call(transition,"PlayUnitDeath");
            Assert.That(shots.Count,Is.Positive);
            var next=(UiAudioPlayback)shots[shots.Count-1];
            Assert.That(next,Is.Not.SameAs(first));
            Assert.That(next.GetComponent<AudioSource>().clip,Is.SameAs(expected));
        }

        // 无参数，返回 IEnumerator。连续走过三波中的两个交界，普通波不触发警告，只有末波播放一次首领演出。
        [UnityTest]
        public IEnumerator BossIntroUsesOneCompositeClipFromWarningThroughReveal()
        {
            SceneManager.sceneLoaded+=DisablePreview;
            scene=BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            var host=scene.GetRootGameObjects().Select(root=>root.GetComponent<BattleHudPreview>()).Single(value=>value);
            var hud=(BindingMap)Field(host,"hud");
            var art=(DungeonWaveArt)Field(host,"waveArt");
            var type=typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.DungeonWaveTransition",true);
            using var transition=(IDisposable)Activator.CreateInstance(type,Members,null,new object[]{hud.transform,art,null},null);
            // Drive the presentation clock within a frame so even short-lived sources are observable.
            var shots=(IList)Field(Field(transition,"sounds"),"playing");
            int completed=0;
            Call(transition,"Begin",Array.Empty<BattlePreviewActor>(),false,(Action)(()=>completed++));
            Call(transition,"Tick",art.runSeconds);
            Assert.That(completed,Is.EqualTo(1),"第二波普通怪在跑动完成后直接入场。");
            Assert.That(shots.Count,Is.Zero,"中间波不能播放首领警报。");
            Call(transition,"Begin",Array.Empty<BattlePreviewActor>(),true,(Action)(()=>completed++));
            Call(transition,"Tick",art.runSeconds);
            Assert.That((int)Field(transition,"phase"),Is.EqualTo(1));
            Assert.That(shots.Count,Is.EqualTo(1));
            var first=(UiAudioPlayback)shots[0];
            var source=first.GetComponent<AudioSource>();
            Assert.That(source.clip,Is.SameAs(art.bossEncounter),"The complete encounter already starts with the warning.");
            Assert.That(source.loop,Is.False);
            Call(transition,"Tick",art.bossRevealSeconds+.01f);
            Assert.That((int)Field(transition,"phase"),Is.EqualTo(2));
            Assert.That(shots.Count,Is.EqualTo(1),"Revealing BOSS must not trigger a second sound.");
            Assert.That(shots[0],Is.SameAs(first));
            Call(transition,"Tick",art.bossEncounter.length);
            Assert.That(shots.Count,Is.EqualTo(1));
            Assert.That(completed,Is.EqualTo(2));
        }

        // 无参数，返回 IEnumerator。验证末击、过场、首领登场、重连和结算按实际波次播放。
        [UnityTest,Timeout(150000)]
        public IEnumerator QueuedLastKillsKeepTheirOldTargetsThenRunWarningAndDisplayTheActualNextBoss() => PlayBossWave(false);

        // 无参数，返回 IEnumerator。换波和火焰精灵王群攻同批到达时，检查起手血量和施法前后的技能充能图。
        [UnityTest,Timeout(150000)]
        public IEnumerator FirstBossCastShowsWaveHealthAndOnlyItsOwnCharges() => PlayBossWave(true);

        // immediateCast（bool）控制是否由火焰精灵王先手。返回 IEnumerator，核对副本入场镜头并驱动真实场景消费共享战斗生成的事件队列。
        IEnumerator PlayBossWave(bool immediateCast)
        {
            var catalogAsset=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json");
            var catalog=JsonConvert.DeserializeObject<BattleCatalogData>(catalogAsset.text);
            var monsterArt=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<BattleMonsterAssets>("Assets/Game/Modules/BattleScene/Configs/BattleMonsterAssets.asset");
            Assert.That(monsterArt,Is.Not.Null,"Generate the reviewed original monster payload first.");
            var monsters=new BattleMonsterCatalog(JsonConvert.DeserializeObject<BattleMonsterCatalog.Data>(monsterArt.catalog.text));
            // 按实例 id、怪物配置 definition、站位 slot、生命 health、品级 rank 和速度 speed 创建测试敌人，返回 BattleUnit。
            BattleUnit Npc(string id,string definition,int slot,int health,MonsterRank rank,int speed=1)=>BattleUnit.CreateMonster(id,monsters.GetDefinition(definition),
                new BattleSlot(BattleSide.Enemy,slot),10,rank,new BattleStats(1,health,0,speed,0,15000,0,0));
            var guards=new[]{Npc("enemy-w1-1","skeleton_d_n_mon1",1,1,MonsterRank.Normal),
                Npc("enemy-w1-2","undeadcd_d_n_mon1",2,1,MonsterRank.Normal,200),Npc("enemy-w1-3","undeadcd_d_n_mon1",3,1,MonsterRank.Normal)};
            var boss=immediateCast ? Npc("enemy-w2-1","spirit_f_b_tue1",1,12229,MonsterRank.Boss,215)
                : Npc("enemy-w2-1","spirit_d_b_mon1",1,2500,MonsterRank.Boss);
            var waves=new[]{new BattleWaveDefinition("guards",guards,false),new BattleWaveDefinition("boss",new[]{boss},true)};
            var allies=new[]{"c1001","c1002","c1005","c2007"}.Select(id=>new BattleOwnedHero(id,60,6,6)).ToArray();
            var match=BattlePreviewFactory.CreateOwnedEncounter("native-waves",73,catalog,allies,guards,monsters:monsters,waves:waves);
            var initial=match.Snapshot;var actions=new List<BattleFlowEvent>();
            var ai=new BattleAiPolicy(catalog,monsters:monsters);
            for(int i=0;i<40 && match.Snapshot.Wave.Index==1;i++)
            {
                var state=match.Snapshot;var choice=ai.ChooseAction(state);Assert.That(choice,Is.Not.Null);
                var reply=match.Submit(new BattleSkillCommand(state.BattleId,state.RulesVersion,state.LastCommandSequence+1,"native-"+i,state.CurrentActorId,choice.SkillId,choice.TargetId,choice.UseSoulBurn));
                Assert.That(reply.Status,Is.EqualTo(BattleCommandStatus.Accepted));actions.AddRange(reply.Events);
            }
            Assert.That(match.Snapshot.Wave.Index,Is.EqualTo(2));Assert.That(match.Snapshot.Outcome,Is.EqualTo(BattleOutcome.InProgress));
            if(immediateCast)
            {
                var state=match.Snapshot;
                Assert.That(state.CurrentActorId,Is.EqualTo("enemy-w2-1"));
                var choice=ai.ChooseAction(state);
                Assert.That(choice.SkillId,Is.EqualTo("sk_m9051_2_1"));
                var cast=match.Submit(new BattleSkillCommand(state.BattleId,state.RulesVersion,state.LastCommandSequence+1,
                    "first-cast",state.CurrentActorId,choice.SkillId,choice.TargetId,choice.UseSoulBurn));
                Assert.That(cast.Status,Is.EqualTo(BattleCommandStatus.Accepted));
                actions.AddRange(cast.Events);
            }
            Assert.That(actions.Any(item=>item.Kind==BattleFlowEventKind.Action && item.SourceId=="enemy-w1-2"),Is.True,
                "This presentation batch must exercise an original NPC skill, not only stationary monster bodies.");
            using var hash=SHA256.Create();string digest=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(catalogAsset.text.TrimStart('\ufeff').Replace("\r\n","\n")))).Replace("-","");
            var type=typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession",true);
            var mode=Enum.Parse(type.Assembly.GetType("AstralOath.Client.BattleScene.OnlineBattleMode"),"Dungeon");
            session=(IDisposable)Activator.CreateInstance(type,Members,null,new object[]{new Uri("http://127.0.0.1:1"),"native-waves","native-waves","fixture-rules","fixture",true,mode,digest},null);
            type.GetField("nextPoll",Members).SetValue(session,float.MaxValue);
            SceneManager.sceneLoaded+=DisablePreview;
            scene=BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            var host=scene.GetRootGameObjects().Select(root=>root.GetComponent<BattleHudPreview>()).Single(value=>value);
            owner=new BindingScope(default);
            if(!Object.FindObjectsOfType<AudioListener>().Any(value=>value.isActiveAndEnabled))
            {
                var audio=new GameObject("DungeonTestAudio",typeof(AudioListener));SceneManager.MoveGameObjectToScene(audio,scene);
                owner.Add(()=>{if(audio)Object.Destroy(audio);});
            }

            var providerType=type.Assembly.GetType("AstralOath.Client.BattleScene.BattlePreviewAssets",true);
            var provider=Activator.CreateInstance(providerType,Members,null,new[]{Field(host,"rosterIndex")},null);
            host.BindRosterAssets((IAssetService)provider,owner);
            Assert.That(host.GetType().GetMethod("WarmDungeonAudioAsync",Members),Is.Not.Null,"Warm the actual accepted dungeon heroes before installing the simulation.");
            var audioWarm=(Task)Call(host,"WarmDungeonAudioAsync",initial.Units.Where(unit=>unit.Slot.Side==BattleSide.Ally).Select(unit=>unit.DefinitionId).ToArray(),owner.Token);
            var opening=new JObject{["contentHash"]="fixture-rules",["snapshot"]=Json(initial),["events"]=new JArray(match.OpeningEvents.Select(Json)),["snapshotReset"]=false};
            var displayCatalog=(BattleCatalogData)Call(host,"AcceptOnlineSnapshot",session,(opening,0d,0d));
            yield return Done((Task)Call(host,"ConfigureOnlineRosterAsync",initial,owner.Token));
            Assert.That(audioWarm.Status,Is.EqualTo(TaskStatus.RanToCompletion));
            var stagedVoice=Field(Field(host,"dungeonAudio"),"voice");
            Assert.That(stagedVoice,Is.Not.Null);
            Assert.That((bool)stagedVoice.GetType().GetProperty("IsAvailable",Members).GetValue(stagedVoice),Is.True);
            var transitions=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            var waveArt=(DungeonWaveArt)Field(host,"waveArt");Assert.That(waveArt.stages,Is.Not.Empty,"Generate the reviewed layered dungeon stage first.");
            int abandoned=0,restarted=0,chatOpened=0,helpOpened=0;
            var chatClosed=new TaskCompletionSource<bool>();
            var helpClosed=new TaskCompletionSource<bool>();
            Func<Transform,System.Threading.CancellationToken,Task> openChat=(root,cancellation)=>
            {
                chatOpened++;return chatClosed.Task;
            };
            Call(host,"SetHudActions",new BattleHudActions{Chat=openChat,Help=(_,__)=>{helpOpened++;return helpClosed.Task;}});
            Call(host,"SetDungeonUi",new DungeonBattleUi("原素材多波验证",_=>{abandoned++;return Task.CompletedTask;},_=>{restarted++;return Task.CompletedTask;},waveArt.stages[0].stageIds[0]));
            Call(host,"PrepareOnline",session,transitions,displayCatalog);
            var simulation=Field(host,"simulation");var hud=(BindingMap)Field(host,"hud");
            Assert.That(Field(simulation,"voice"),Is.SameAs(stagedVoice),"The actual combat simulation must consume the preloaded FMOD system, not build a second one.");
            Assert.That(Field(Field(host,"dungeonAudio"),"voice"),Is.Null,"The simulation is now the only owner.");
            var presentation=Field(simulation,"skillPresentation");
            var cache=Field(presentation,"cache");
            var cues=(IDictionary)Field(cache,"Cues");
            var sources=(IDictionary)Field(cache,"Skeletons");
            var timings=(IDictionary)Field(cache,"Metadata");
            const string largeSource="effect/wildred_m_skeff_sk3_2.scsp";
            bool observedPendingSource=false;
            Assert.That(cues.Count,Is.Zero,"Live dungeon installation must leave skill preparation for the entry frames.");
            var topGroup=hud.transform.Find(NodeLabel.Path("Top Bar")).GetComponent<CanvasGroup>();
            bool previousIgnore=topGroup.ignoreParentGroups,previousRaycasts=topGroup.blocksRaycasts;
            Call(host,"BeginOnlineArrival");
            AssertTravelMap(hud,true,true,0);
            var autoPanel=hud.Require<BindingMap>("dungeonIntro").Require<CanvasGroup>("auto");
            void ManualControls()
            {
                Assert.That(autoPanel.alpha,Is.Zero,"Manual play must not show the four automatic skill toggles.");
                Assert.That(autoPanel.blocksRaycasts,Is.False);
            }
            Assert.That((bool)Field(simulation,"entering"),Is.True);
            Assert.That((bool)simulation.GetType().GetProperty("CanAct",Members).GetValue(simulation),Is.False);
            var enteringActors=scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<BattlePreviewActor>(true)).Where(actor=>actor.gameObject.activeInHierarchy).ToArray();
            var enteringEnemies=enteringActors.Where(actor=>actor.transform.parent.parent.name==NodeLabel.Format("Enemies")).ToArray();
            Assert.That(enteringEnemies.Length,Is.GreaterThan(0));
            foreach(var enemyActor in enteringEnemies)
            {
                Assert.That(enemyActor.gameObject.activeInHierarchy,Is.True,"Do not dispose and rebuild already prepared enemy skeletons to hide an arrival.");
                Assert.That(((Renderer)enemyActor.GetType().GetProperty("PresentationRenderer",Members).GetValue(enemyActor)).forceRenderingOff,Is.True);
            }
            float arrivalClock=0;bool capturedArrival=false;int batches=0,lastCount=0;
            while(!(bool)host.GetType().GetProperty("OnlineArrivalComplete",Members).GetValue(host)&&arrivalClock<8)
            {
                yield return null;arrivalClock+=Time.unscaledDeltaTime;
                Assert.That((bool)simulation.GetType().GetProperty("CanAct",Members).GetValue(simulation),Is.False);
                if(cues.Count>lastCount){batches++;lastCount=cues.Count;}
                if(sources.Contains(largeSource)&&!timings.Contains(largeSource))
                {
                    observedPendingSource=true;
                    Assert.That((bool)host.GetType().GetProperty("OnlineArrivalComplete",Members).GetValue(host),Is.False);
                }
                ManualControls();
                var entryRun=Field(simulation,"waveTransition");
                if(!capturedArrival&&(int)Field(entryRun,"phase")==5 && (float)Field(entryRun,"elapsed")>.2f)
                {
                    AssertTravelMap(hud,true,true,(float)Field(entryRun,"elapsed")/waveArt.entryRunSeconds);
                    Assert.That(topGroup.ignoreParentGroups,Is.True,"The upper controls remain visible over the run.");
                    Assert.That(topGroup.alpha,Is.GreaterThan(.95f));
                    Assert.That(topGroup.blocksRaycasts,Is.True,"开场跑动期间顶栏应能操作，战场仍锁定。");
                    capturedArrival=true;yield return Capture("InitialRunning");
                    foreach (string key in new[]{"Help","Speed","Auto","Chat","Pause"})
                        AssertTopHit(topGroup.transform.Find(key));
                    var chatIcon=topGroup.transform.Find("Chat");
                    var chat=chatIcon.GetComponent<GameButton>();
                    Assert.That(chat,Is.Not.Null,"副本开场右上角的聊天必须是可用入口。");
                    Assert.That(chat.IsInteractable()&&chat.targetGraphic.raycastTarget,Is.True);
                    chat.onClick.Invoke();chat.onClick.Invoke();
                    Assert.That(chatOpened,Is.EqualTo(1));
                    Assert.That(host.IsPaused,Is.False);
                    float beforeChat=(float)Field(entryRun,"entryTime");
                    yield return null;
                    Assert.That((float)Field(entryRun,"entryTime"),Is.GreaterThan(beforeChat),"打开聊天不应冻结跑动。");
                    chatClosed.SetResult(true);
                    yield return null;
                    Assert.That(host.IsPaused,Is.False);
                }
            }
            Assert.That(capturedArrival,Is.True);
            Assert.That((bool)host.GetType().GetProperty("OnlineArrivalComplete",Members).GetValue(host),Is.True);
            Assert.That(batches,Is.GreaterThan(1),"Installation must not simply move the whole stall to one frame of the run.");
            Assert.That(observedPendingSource,Is.True,"Yield to the player while preparing the large c2007 S3 dependency.");
            Assert.That(timings.Contains(largeSource),Is.True,"The worker's metadata must be accepted before play.");
            var entryViews=(IDictionary)Field(simulation,"views");
            var availableGraphs=(IDictionary)Field(presentation,"graphs");
            var entrySkills=displayCatalog.skills.ToDictionary(skill=>skill.id);
            foreach(var unit in initial.Units)
            {
                var view=entryViews[unit.InstanceId];
                var actor=(BattlePreviewActor)view.GetType().GetProperty("Actor",Members).GetValue(view);
                foreach(var id in unit.Form.SkillIds.Concat(displayCatalog.skills.Where(row=>row.hidden&&row.heroId==unit.DefinitionId).Select(row=>row.id)))
                {
                    entrySkills.TryGetValue(id,out var row);
                    foreach(string key in new[]{row?.presentationId??id,row?.speedUpPresentationId,row?.counterPresentationId,row?.alternatePresentationId,row?.burnPresentationId})
                        if(!string.IsNullOrEmpty(key)&&availableGraphs.Contains(key))
                            Assert.That(cues.Contains((actor,key)),Is.True,unit.InstanceId+" needs "+key+" before enabling input.");
                }
            }
            Call(host,"FinishOnlineEntry");
            Assert.That(topGroup.ignoreParentGroups,Is.EqualTo(previousIgnore));
            Assert.That(topGroup.blocksRaycasts,Is.EqualTo(previousRaycasts));
            AssertTravelMap(hud,false,true);
            foreach(var enemyActor in enteringEnemies)
                Assert.That(((Renderer)enemyActor.GetType().GetProperty("PresentationRenderer",Members).GetValue(enemyActor)).forceRenderingOff,Is.False);
            BattleMapTests.AssertCombatFraming(host, true);
            WriteRenderState(hud,"WaveOneRenderState");
            yield return Capture("WaveOne");
            if(immediateCast)
            {
                var toggle=hud.transform.Find(NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details Button")).GetComponent<GameButton>();
                toggle.onClick.Invoke();
                yield return new WaitForSecondsRealtime(.55f);
                yield return Capture("ReadinessHealth");
                toggle.onClick.Invoke();
            }
            AssertStageShade(simulation,true);
            var missing=new List<string>();
            if(!hud.Require<GameButton>("auto").gameObject.activeSelf)missing.Add("Dungeon automatic combat is a visible PvE control.");
            if(!hud.Require<GameButton>("pause").gameObject.activeSelf)missing.Add("Dungeon pause is available.");
            Assert.That(missing,Is.Empty,string.Join("\n",missing));
            Assert.That(hud.transform.Find("DungeonNpcPortrait"),Is.Null,"The active-unit HUD must never spawn an animated monster model.");
            hud.Require<GameButton>("auto").onClick.Invoke();Assert.That((bool)Field(simulation,"autoBattle"),Is.True);
            var arrows=hud.Require<GameButton>("auto").transform.Find("AutoArrows");
            Assert.That(arrows&&arrows.gameObject.activeSelf,Is.True);
            var angle=arrows.localRotation;
            Call(Field(host,"binder"),"Tick",.1f);
            Assert.That(Quaternion.Angle(angle,arrows.localRotation),Is.GreaterThan(5f));
            Assert.That(hud.Require<GameButton>("auto").transform.localRotation,Is.EqualTo(Quaternion.identity));
            yield return Capture("AutoActive");
            Assert.That(autoPanel.alpha,Is.EqualTo(1f));
            Assert.That(autoPanel.blocksRaycasts,Is.True);
            hud.Require<GameButton>("auto").onClick.Invoke();Assert.That((bool)Field(simulation,"autoBattle"),Is.False);
            ManualControls();
            hud.Require<GameButton>("pause").onClick.Invoke();Assert.That(host.IsPaused,Is.False);
            var pause=hud.transform.Find("DungeonPause").GetComponent<BindingMap>();
            Assert.That(pause.gameObject.activeSelf,Is.True);Assert.That(pause.Require<GameButton>("settings").interactable,Is.False);
            Assert.That((bool)Field(simulation,"panelOpen"),Is.True);
            yield return null;
            AssertDungeonHud(hud,false,false);
            AssertStageShade(simulation,true);
            WriteRenderState(hud,"PauseRenderState");
            yield return Capture("Pause");
            pause.Require<GameButton>("abandon").onClick.Invoke();var confirm=pause.Require<BindingMap>("confirmation");
            Assert.That(confirm.gameObject.activeSelf,Is.True);Assert.That(abandoned,Is.Zero);
            Assert.That(host.IsPaused,Is.False);
            yield return Capture("AbandonConfirmation");confirm.Require<GameButton>("cancel").onClick.Invoke();
            Assert.That(confirm.gameObject.activeSelf,Is.False);Assert.That(abandoned,Is.Zero);
            pause.Require<GameButton>("restart").onClick.Invoke();Assert.That(restarted,Is.Zero);
            Assert.That(confirm.gameObject.activeSelf,Is.True,"The reopened menu must retain its scoped bindings while covered by confirmation.");
            yield return Capture("RestartConfirmation");confirm.Require<GameButton>("confirm").onClick.Invoke();
            Assert.That(restarted,Is.EqualTo(1));Assert.That(abandoned,Is.Zero);
            pause.Require<GameButton>("close").onClick.Invoke();pause.Require<GameButton>("resume").onClick.Invoke();
            Assert.That((bool)simulation.GetType().GetProperty("IsPaused",Members).GetValue(simulation),Is.False);
            Assert.That((bool)Field(simulation,"panelOpen"),Is.False);
            yield return null;
            AssertDungeonHud(hud,true,true);
            hud.Require<GameButton>("auto").onClick.Invoke();Assert.That((bool)Field(simulation,"autoBattle"),Is.True,"Covering the HUD must retain its scoped button listeners.");
            hud.Require<GameButton>("auto").onClick.Invoke();Assert.That((bool)Field(simulation,"autoBattle"),Is.False);

            // Reproduce the HUD left by a previous hero. Keep the real NPC commands, views,
            // online queue and authoritative snapshot (which is already on the next wave).
            var previousHero=initial.Units.First(unit=>unit.DefinitionId=="c2007");
            simulation.GetType().GetField("displayedActor",Members).SetValue(simulation,previousHero);
            Call(simulation,"ShowActorPortrait",previousHero,true);
            Assert.That(hud.Require<GameObject>("activeResource").activeSelf,Is.True);
            var guard=initial.GetUnit("enemy-w1-2");
            var guardName=(string)Call(simulation,"Label",guard.NameKey);
            var casterName=(GameText)Field(Field(simulation,"skillBanner"),"casterName");
            bool guardShown=false,heroRestored=false;
            var updateType=type.GetNestedType("Update",BindingFlags.NonPublic);var update=Activator.CreateInstance(updateType,true);
            updateType.GetField("Snapshot",Members).SetValue(update,match.Snapshot);updateType.GetField("Events",Members).SetValue(update,actions.ToArray());
            type.GetField("openingActions",Members).SetValue(session,update);
            var phases=new HashSet<int>();bool ready=false;var queueTrace=new List<object>();
            bool checkedCast=false;
            bool runningWithTail=false;
            var turnHud=Field(simulation,"turnHud");
            bool HasImpacts()=>(bool)turnHud.GetType().GetProperty("HasImpactFeedback",Members).GetValue(turnHud);
            bool healingShown=false;
            const double presentationLimitSeconds=60;
            double queueStart=Time.realtimeSinceStartupAsDouble;float queueDelta=0,nextTraceAt=0;int queueFrames=0;
            for(;queueDelta<presentationLimitSeconds && Time.realtimeSinceStartupAsDouble-queueStart<presentationLimitSeconds;queueFrames++)
            {
                yield return null;queueDelta+=Time.unscaledDeltaTime;
                if(queueDelta>=nextTraceAt){queueTrace.Add(QueueState(simulation,queueFrames,Time.realtimeSinceStartupAsDouble-queueStart,queueDelta));nextTraceAt+=.5f;}
                var transition=Field(simulation,"waveTransition");Assert.That(transition,Is.Not.Null);
                bool running=(bool)transition.GetType().GetProperty("IsRunning",Members).GetValue(transition);
                int phase=(int)Field(transition,"phase");
                var views=(IDictionary)Field(simulation,"views");
                if(!running && casterName.gameObject.activeInHierarchy && (float)Field(simulation,"actionElapsed")>.2f)
                {
                    if(!guardShown && casterName.text==guardName)
                    {
                        guardShown=true;
                        yield return Capture("MonsterTurn");
                        Assert.That(hud.Require<GameText>("activeName").text,Is.EqualTo(guardName),
                            "A queued monster turn must not show the previous hero while the snapshot is ahead.");
                        Assert.That(hud.Require<GameText>("activeHp").text,Is.EqualTo($"{guard.CurrentHealth}/{guard.MaximumHealth}"));
                        Assert.That(hud.Require<GameObject>("activeResource").activeSelf,Is.False);
                        var portrait=hud.Require<UnityEngine.UI.Image>("activePortrait");
                        Assert.That(portrait.enabled,Is.True);
                        Assert.That(portrait.sprite.name,Is.EqualTo("M0285Su"),"The guard uses its original static half-length illustration.");
                    }
                    else if(guardShown && !heroRestored && casterName.text!=guardName)
                    {
                        heroRestored=true;
                        Assert.That(hud.Require<GameText>("activeName").text,Is.EqualTo(casterName.text));
                        Assert.That(hud.Require<UnityEngine.UI.Image>("activePortrait").enabled,Is.True);
                        Assert.That(hud.Require<UnityEngine.UI.Image>("activePortrait").sprite.name,Is.Not.EqualTo("M0285Su"));
                    }
                }
                bool HasDeathTail()=>views.Values.Cast<object>().Any(view=>(bool)view.GetType().GetProperty("IsDying",Members).GetValue(view));
                if(running)ManualControls();
                if(running && phase==0 && !runningWithTail)runningWithTail=HasDeathTail();
                if(!immediateCast && running && phase==0 && !healingShown)
                {
                    // 换波交接帧仍有上一波的治疗跳字。只注入表现，不改变血量、队列和转场时长。
                    var recipient=previousHero.InstanceId;
                    var actor=(BattlePreviewActor)views[recipient].GetType().GetProperty("Actor",Members).GetValue(views[recipient]);
                    var heal=BattleDualAttackTimingTests.Event(BattleFlowEventKind.Healing,recipient,null,null,
                        BattleActionOrigin.Primary,amount:842,target:recipient);
                    Call(turnHud,"ShowImpact",heal,Field(turnHud,"feedbackLayer"),actor.Bounds.center,Field(simulation,"camera"));
                    Assert.That(HasImpacts(),Is.True);
                    healingShown=true;
                }
                float phaseTime=phase==0?(float)Field(transition,"elapsed"):((AstralOath.Client.Skeletons.ISkeletonPlayer)Field(transition,"boss")).Time;
                if(running && !phases.Contains(phase) && phaseTime>(phase==2?1.9f:phase==1?.95f:.5f))
                {
                    AssertDungeonHud(hud,false,true);
                    AssertStageShade(simulation,false);
                    if(phase==0)AssertTravelMap(hud,true,false,phaseTime/waveArt.runSeconds);
                    phases.Add(phase);yield return Capture(phase==0?"Running":phase==1?"Warning":"BossIntro");
                    if(!immediateCast && phase==1)
                    {
                        Assert.That(healingShown,Is.True);
                        Assert.That(HasImpacts(),Is.False,"The previous wave's healing, damage and combo must fade before WARNING.");
                        Assert.That(casterName.gameObject.activeInHierarchy,Is.False,"The previous skill banner must not freeze during travel.");
                    }
                    if(phase==2)
                    {
                        Assert.That(runningWithTail,Is.True,"The first wave must hand off without waiting for every particle.");
                        Assert.That(HasDeathTail(),Is.False,"The previous enemies' smoke must keep fading during movement instead of freezing until the boss arrives.");
                    }
                }
                var roster=Field(simulation,"presentationRoster");var active=(IReadOnlyList<BattleUnitSnapshot>)roster.GetType().GetProperty("ActiveUnits",Members).GetValue(roster);
                if(immediateCast && !checkedCast && !running && active.Any(u=>u.InstanceId=="enemy-w2-1") &&
                    casterName.gameObject.activeInHierarchy && casterName.text==(string)Call(simulation,"Label",boss.Definition.NameKey) &&
                    (float)Field(simulation,"actionElapsed")>.2f)
                {
                    checkedCast=true;
                    var bar=hud.transform.Find("DungeonBossHud");
                    Assert.That(bar.gameObject.activeInHierarchy,Is.True);
                    Assert.That(bar.Find("BossHealthFill").GetComponent<UnityEngine.UI.Image>().fillAmount,Is.EqualTo(1f));
                    Assert.That(hud.Require<GameText>("activeHp").text,Is.EqualTo("12229/12229"));
                    Assert.That(hud.Require<UnityEngine.UI.Image>("activeHpFill").fillAmount,Is.EqualTo(1f));
                    // 被动和普攻无充能条。第三格的群攻在本次施法结束后才切为冷却中。
                    for(int slot=1;slot<=3;slot++)
                    {
                        Assert.That(bar.Find("BossChargeBase"+slot).gameObject.activeSelf,Is.EqualTo(slot==3));
                        Assert.That(bar.Find("BossChargeEnd"+slot).gameObject.activeSelf,Is.EqualTo(slot==3));
                    }
                    foreach(var image in bar.GetComponentsInChildren<UnityEngine.UI.Image>())
                        if(image.name.Contains("Charge"))Assert.That(image.sprite,Is.Not.Null,image.name);
                    yield return Capture("FirstCast");
                }
                if(!running && active.Any(u=>u.InstanceId=="enemy-w2-1") && !(bool)simulation.GetType().GetProperty("Busy",Members).GetValue(simulation))
                {ready=true;break;}
            }
            queueTrace.Add(QueueState(simulation,queueFrames,Time.realtimeSinceStartupAsDouble-queueStart,queueDelta));
            string traceDirectory=CaptureDirectory();Directory.CreateDirectory(traceDirectory);
            File.WriteAllText(Path.Combine(traceDirectory,"WaveQueueTrace.json"),JsonConvert.SerializeObject(new{eventCount=actions.Count,first=actions.First().Sequence,last=actions.Last().Sequence,trace=queueTrace},Formatting.Indented));
            if(!ready)yield return Capture("QueuePending");
            Assert.That(ready,Is.True,"The same event queue must finish all old deaths and enter the next boss.");
            if(immediateCast)
            {
                Assert.That(checkedCast,Is.True);
                Assert.That(hud.transform.Find("DungeonBossHud/BossChargeEnd3").gameObject.activeSelf,Is.False);
                yield return Capture("AfterCast");
                yield break;
            }
            Assert.That(guardShown && heroRestored,Is.True,"The batch must display both the monster's turn and a following hero turn.");
            Assert.That(phases,Is.EquivalentTo(new[]{0,1,2}));
            var world=scene.GetRootGameObjects().Single(root=>root.name==NodeLabel.Format("Units")).transform;
            var enemy=world.Find(NodeLabel.Path("Enemies")).GetChild(0).GetComponentInChildren<BattlePreviewActor>(true);
            Assert.That(enemy.GetType().GetProperty("HeroId",Members).GetValue(enemy),Is.EqualTo("spirit_d_b_mon1"));
            Assert.That(hud.transform.Find("DungeonBossHud").gameObject.activeInHierarchy,Is.True);
            Assert.That(hud.Require<GameText>("wave").text,Is.EqualTo("2/2"));
            AssertTravelMap(hud,false,false);
            yield return new WaitForSecondsRealtime(.35f);
            AssertStageShade(simulation,true);
            yield return Capture("BossWave");
            // Reconnect restores a different saved roster without assuming the old dictionary keys.
            type.GetProperty("Snapshot",Members).SetValue(session,initial);Call(simulation,"RefreshPresentation",true);
            Assert.That(enemy.GetType().GetProperty("HeroId",Members).GetValue(enemy),Is.EqualTo("skeleton_d_n_mon1"));
            yield return Capture("RestoredWaveOne");
            AssertStageShade(simulation,true);
            type.GetProperty("Snapshot",Members).SetValue(session,match.Snapshot);Call(simulation,"RefreshPresentation",true);
            Assert.That(enemy.GetType().GetProperty("HeroId",Members).GetValue(enemy),Is.EqualTo("spirit_d_b_mon1"));
            yield return Capture("RestoredBossWave");
            AssertStageShade(simulation,true);
            CheckDamageBars(simulation, hud, match.Snapshot);
            var terminalEvents=new List<BattleFlowEvent>();
            for(int i=0;i<40 && match.Snapshot.Outcome==BattleOutcome.InProgress;i++)
            {
                var state=match.Snapshot;var choice=ai.ChooseAction(state);Assert.That(choice,Is.Not.Null);
                var reply=match.Submit(new BattleSkillCommand(state.BattleId,state.RulesVersion,state.LastCommandSequence+1,"terminal-"+i,state.CurrentActorId,choice.SkillId,choice.TargetId,choice.UseSoulBurn));
                Assert.That(reply.Status,Is.EqualTo(BattleCommandStatus.Accepted));terminalEvents.AddRange(reply.Events);
            }
            Assert.That(match.Snapshot.Outcome,Is.EqualTo(BattleOutcome.AllyVictory));
            int notifications=0;void Finished(string id,BattleSnapshot state){if(id==match.Snapshot.BattleId)notifications++;}
            BattleOnlineLaunch.DungeonFinished+=Finished;
            try
            {
                // The accepted snapshot already says victory. Only the presented hits may drain the header.
                var bossView=((IDictionary)Field(simulation,"views"))["enemy-w2-1"];
                var marker=(GameObject)Field(bossView,"marker");
                var header=hud.transform.Find("DungeonBossHud");
                var fill=header.Find("BossHealthFill").GetComponent<UnityEngine.UI.Image>();
                var trail=header.Find("BossHealthTrail").GetComponent<UnityEngine.UI.Image>();
                var presented=bossView.GetType().GetProperty("PresentedHealth",Members);
                var dying=bossView.GetType().GetProperty("IsDying",Members);
                var cutinTime=presentation.GetType().GetProperty("CutinRemainingSeconds",Members);
                long previousHealth=(long)presented.GetValue(bossView);
                int maximum=(int)bossView.GetType().GetProperty("PresentedMaximumHealth",Members).GetValue(bossView);
                bool sawCamera=false,sawHit=false,sawDeath=false,checkedCutin=false;
                var bossFailures=new HashSet<string>();
                var terminal=Activator.CreateInstance(updateType,true);
                updateType.GetField("Snapshot",Members).SetValue(terminal,match.Snapshot);updateType.GetField("Events",Members).SetValue(terminal,terminalEvents.ToArray());
                type.GetField("openingActions",Members).SetValue(session,terminal);
                bool clear=false,sawClearHold=false;double finalStart=Time.realtimeSinceStartupAsDouble;float finalDelta=0;
                void TraceBoss(string stage)
                {
                    object Property(object value,string key)=>value.GetType().GetProperty(key,Members).GetValue(value);
                    var snapshot=(BattleSnapshot)Property(simulation,"Snapshot");
                    var transition=Field(simulation,"waveTransition");
                    double timestamp=Time.realtimeSinceStartupAsDouble;
                    Debug.Log("ASTRAL_BOSS_FRAME "+JsonConvert.SerializeObject(new
                    {
                        timestamp,frame=Time.frameCount,stage,notifications,
                        snapshot=new{outcome=snapshot.Outcome.ToString(),snapshot.CurrentActorId,snapshot.LastCommandSequence},
                        camera=Field(simulation,"cinematicVisible"),covered=Property(simulation,"DungeonCombatCovered"),
                        holdingClear=Property(transition,"HoldingClear"),result=Field(simulation,"dungeonResultPresented"),
                        headerActive=header.gameObject.activeInHierarchy,fillActive=fill.isActiveAndEnabled,
                        alpha=header.GetComponentsInParent<CanvasGroup>(true).Select(group=>group.alpha).ToArray(),
                        health=presented.GetValue(bossView),maximum,fill=fill.fillAmount,trail=trail.fillAmount,
                        presentation=QueueState(simulation,Time.frameCount,timestamp-finalStart,finalDelta)
                    }));
                }
                void BossFailure(string message){if(bossFailures.Add(message))TraceBoss(message);}
                while(notifications==0 && finalDelta<presentationLimitSeconds && Time.realtimeSinceStartupAsDouble-finalStart<presentationLimitSeconds)
                {
                    yield return null;finalDelta+=Time.unscaledDeltaTime;
                    var transition=Field(simulation,"waveTransition");
                    bool running=(bool)transition.GetType().GetProperty("IsRunning",Members).GetValue(transition);
                    bool holding=(bool)transition.GetType().GetProperty("HoldingClear",Members).GetValue(transition);
                    if(marker.activeInHierarchy)BossFailure("Boss must not also have an ordinary overhead bar.");
                    // CLEAR can finish its required time a frame before the result callback. Its crest
                    // and shade still own that frame, so the boss header must remain retired.
                    if(holding)
                    {
                        if(!sawClearHold){sawClearHold=true;TraceBoss("ClearHold");}
                        Assert.That((int)Field(transition,"phase"),Is.EqualTo(3));
                        Assert.That(hud.transform.Find("DungeonClear").gameObject.activeInHierarchy,Is.True);
                        Assert.That(hud.transform.Find("DungeonClearShade").gameObject.activeInHierarchy,Is.True);
                        Assert.That(header.gameObject.activeInHierarchy,Is.False,"The header must not return during the CLEAR hold.");
                    }
                    else if((bool)Field(simulation,"rankVisible"))
                    {
                        Assert.That(header.gameObject.activeInHierarchy, Is.False, "The rank notice owns the frame before CLEAR.");
                        Assert.That(notifications, Is.Zero, "MVP must not open under the rank notice.");
                        AssertDungeonHud(hud,false,false);
                    }
                    else if(!running && notifications==0 && (float)cutinTime.GetValue(Field(simulation,"skillPresentation"))>0f)
                    {
                        if (checkedCutin) continue;
                        checkedCutin=true;
                        foreach(string key in new[]{"Help","Speed","Auto","Chat","Pause"})
                            AssertTopHit(topGroup.transform.Find(key));
                    }
                    else if(!running && notifications==0)
                    {
                        bool camera=(bool)Field(simulation,"cinematicVisible");
                        long health=(long)presented.GetValue(bossView);
                        bool hit=health<previousHealth;
                        bool death=health==0 && (bool)dying.GetValue(bossView);
                        bool visible=fill.isActiveAndEnabled && header.GetComponentsInParent<CanvasGroup>(true).All(group=>group.alpha>.001f);
                        if(!visible && !pause.gameObject.activeSelf)BossFailure("Boss header disappeared during "+(death?"defeat":hit?"damage":camera?"a non-cut-in camera move":"ordinary combat")+".");
                        if(Mathf.Abs(fill.fillAmount-health/(float)maximum)>.0001f)
                            BossFailure("Boss fill does not match presented health on the same frame.");
                        if(hit && trail.fillAmount<=fill.fillAmount)
                            BossFailure("Damage must leave a visible red trail, including the lethal hit.");
                        previousHealth=health;
                        if(camera && !sawCamera)
                        {
                            sawCamera=true;
                            foreach(string key in new[]{"Help","Speed","Auto","Chat","Pause"})
                                AssertTopHit(topGroup.transform.Find(key));
                            topGroup.transform.Find("Help").GetComponent<GameButton>().onClick.Invoke();
                            Assert.That(helpOpened,Is.EqualTo(1));
                            Assert.That(host.IsPaused,Is.False);
                            Assert.That((bool)Field(simulation,"panelOpen"),Is.True);
                            helpClosed.SetResult(true);
                            yield return Capture("BossCamera");
                        }
                        if(hit && !sawHit)
                        {
                            sawHit=true;
                            AssertDungeonSkillBanner(hud,waveArt);
                            yield return Capture("BossHit");
                        }
                        if(death && !sawDeath)
                        {
                            sawDeath=true;yield return Capture("BossDeath");
                            foreach(string key in new[]{"Help","Speed","Auto","Chat","Pause"})
                                AssertTopHit(topGroup.transform.Find(key));
                            hud.Require<GameButton>("pause").onClick.Invoke();
                            Assert.That(pause.gameObject.activeSelf,Is.True,"末击仍在播放时可以打开菜单。");
                            Assert.That(host.IsPaused,Is.False);
                            pause.Require<GameButton>("abandon").onClick.Invoke();
                            confirm.Require<GameButton>("confirm").onClick.Invoke();
                            Assert.That(abandoned,Is.Zero,"服务端已结算，不能再弃权。");
                        }
                    }
                    if(running && (int)Field(transition,"phase")==3)
                    {
                        Assert.That(pause.gameObject.activeSelf,Is.False,"结算自动收起菜单。");
                        Assert.That(header.gameObject.activeInHierarchy,Is.False,"CLEAR must retire the boss header.");
                        Assert.That(notifications,Is.Zero,"The reward page must wait for the original CLEAR presentation.");
                        var player=(AstralOath.Client.Skeletons.ISkeletonPlayer)Field(transition,"clear");
                        if(!clear && player.CurrentAnimation==waveArt.clearLoopAnimation && player.Time>.08f)
                        {AssertDungeonHud(hud,false,true);clear=true;yield return Capture("Clear");}
                    }
                }
                Assert.That(clear,Is.True,"The actual original CLEAR mesh must be shown between the final death and MVP.");
                Assert.That(sawClearHold,Is.True,"The CLEAR cover must survive until result delivery.");
                Assert.That(sawCamera && sawHit && sawDeath,Is.True,$"Missing actual boss phases: camera={sawCamera}, damage={sawHit}, death={sawDeath}.");
                Assert.That(bossFailures,Is.Empty);
                Assert.That(notifications,Is.EqualTo(1));
                BattleOnlineLaunch.CompleteDungeonResult(match.Snapshot.BattleId,visible:true);
                Assert.That(hud.transform.Find("DungeonClear").gameObject.activeSelf,Is.False);
                Assert.That(hud.transform.Find("DungeonClearShade").gameObject.activeSelf,Is.False);
                AssertStageShade(simulation,false);
                for(int i=0;i<5;i++)yield return null;
                Assert.That(notifications,Is.EqualTo(1));
            }
            finally{BattleOnlineLaunch.DungeonFinished-=Finished;}
            var retainedGate=hud.GetComponent<CanvasGroup>();Call(host,"ClearBinding");yield return null;
            Assert.That(retainedGate,Is.Not.Null);Assert.That(retainedGate&&retainedGate.gameObject==hud.gameObject,Is.True);
            Assert.That(hud.GetComponents<CanvasGroup>(),Has.Length.EqualTo(1));
            Assert.That((CanvasGroup)Call(host,"EnsureHudGate"),Is.SameAs(retainedGate));

        }
        static void AssertTravelMap(BindingMap hud,bool visible,bool arrival,float progress=0)
        {
            var owner=(RectTransform)hud.transform.Find(NodeLabel.Path("Top Bar")).Find("DungeonWaveHud");
            var wave=hud.Require<GameText>("wave");
            var map=(RectTransform)owner.Find("TravelMap");
            Assert.That(map,Is.Not.Null,"The travelling minimap is missing above the dungeon counter strip.");
            Assert.That(map.gameObject.activeInHierarchy,Is.EqualTo(visible));
            Assert.That(wave.text,Is.EqualTo(arrival?"1/2":"2/2"));
            Assert.That(owner.anchoredPosition.y,Is.EqualTo(visible?-196.11f:0).Within(.01f));
            Assert.That(wave.rectTransform.anchoredPosition.y,Is.EqualTo(owner.anchoredPosition.y-30).Within(.01f));
            foreach(var item in new Transform[]{owner,wave.transform})
            {
                var group=item.GetComponent<CanvasGroup>();
                Assert.That(group&&group.ignoreParentGroups,Is.EqualTo(visible&&arrival),
                    "The travelling entry map and counters must restore parent opacity after the run.");
                if(group)Assert.That(group.blocksRaycasts,Is.False);
            }
            if(!visible)return;
            Assert.That(map.rect.size,Is.EqualTo(new Vector2(336,195)));
            Assert.That(map.GetComponent<UnityEngine.UI.RectMask2D>(),Is.Not.Null);
            var player=(RectTransform)map.Find("MapNow");
            Assert.That(player.anchoredPosition,Is.EqualTo(new Vector2(168,-97.5f)));
            var marker=(RectTransform)map.Find(arrival?"MapBattle":"MapBoss");
            Assert.That(marker.gameObject.activeInHierarchy,Is.EqualTo(!arrival||progress>0),"No battle glyph before the opening run.");
            Assert.That(map.Find("MapDot").gameObject.activeInHierarchy,Is.EqualTo(!arrival));
            var expected=player.anchoredPosition+Vector2.one*(42f/Mathf.Sqrt(2f)*(1-progress));
            Assert.That(Vector2.Distance(marker.anchoredPosition,expected),Is.LessThan(.05f),"The next encounter must follow the real running clock.");
            var target=map.Find(arrival?"MapTrack/MapTile1":"MapTrack/MapTile2");
            Assert.That(Vector3.Distance(marker.position,target.position),Is.LessThan(.05f),"Encounter and track must advance together.");
            foreach(var image in map.GetComponentsInChildren<UnityEngine.UI.Image>())
            {
                Assert.That(image.sprite,Is.Not.Null,image.name);
                Assert.That(image.raycastTarget,Is.False,image.name);
            }
        }
        static void AssertDungeonSkillBanner(BindingMap hud,DungeonWaveArt art)
        {
            var top=hud.transform.Find(NodeLabel.Path("Top Bar"));
            var banner=top.Find(NodeLabel.Path("Skill Use Banner"));
            Assert.That(banner.gameObject.activeInHierarchy,Is.True);
            var wave=hud.Require<GameText>("wave");
            Assert.That(wave.isActiveAndEnabled,Is.True,"Dungeon skills must keep the current wave visible alongside loot.");
            Assert.That(wave.text,Is.EqualTo("2/2"));
            var loot=top.Find("DungeonWaveHud/LootCount").GetComponent<GameText>();
            Assert.That(loot.isActiveAndEnabled,Is.True);
            Assert.That(loot.text,Is.EqualTo("0"),"No drops have been delivered in the controlled battle.");
            Assert.That(wave.font,Is.SameAs(art.counterFont));
            Assert.That(loot.font,Is.SameAs(art.counterFont));
            Assert.That(wave.font.HasCharacter('/'),Is.True);
            wave.ForceMeshUpdate();
            Assert.That(wave.textInfo.characterCount,Is.EqualTo(3));
            Assert.That(wave.textInfo.characterInfo.Take(3).All(character=>character.isVisible),Is.True);
            var plate=art.skillBanner;
            Assert.That(plate,Is.Not.Null,"The original game_eff_skill plate includes both gold rules.");
            var images=banner.GetComponentsInChildren<UnityEngine.UI.Image>(true);
            Assert.That(images.Length,Is.EqualTo(2),"Use the single source plate and the active skill icon.");
            var background=images.Single(image=>image.sprite==plate);
            Assert.That(background.color.a,Is.EqualTo(242f/255f).Within(.001f));
            Assert.That(background.rectTransform.rect.size,Is.EqualTo(new Vector2(540f,186f)));
            var icon=banner.Find(NodeLabel.Path("Skill Icon")).GetComponent<UnityEngine.UI.Image>();
            Assert.That(icon.isActiveAndEnabled && icon.sprite,Is.True);
            var center=icon.rectTransform.anchoredPosition+icon.rectTransform.rect.center;
            Assert.That(center,Is.EqualTo(new Vector2(73.5f,-99f)),
                "The skill centre must follow the original plate without a second offset for sprite padding.");
            foreach(string label in new[]{"Caster Name","Skill Name"})
            {
                var text=banner.Find(NodeLabel.Path(label)).GetComponent<GameText>();
                Assert.That(text.font,Is.Not.SameAs(art.counterFont),"Names must retain the locale font.");
                text.ForceMeshUpdate();
                Assert.That(text.textInfo.characterCount,Is.GreaterThan(0));
                Assert.That(text.isTextTruncated,Is.False,label);
            }
        }
        static void AssertStageShade(object simulation,bool combat)
        {
            var stage=Field(simulation,"dungeonStage");Assert.That(stage,Is.Not.Null);
            var art=(DungeonStageArt)Field(stage,"art");
            var configured=typeof(DungeonStageArt).GetField("combatBrightness",Members);
            Assert.That(configured,Is.Not.Null);
            float value=combat?(float)configured.GetValue(art):1f;
            if(QualitySettings.activeColorSpace==ColorSpace.Linear)value=Mathf.GammaToLinearSpace(value);
            var root=(GameObject)stage.GetType().GetProperty("Background",Members).GetValue(stage);
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var block=new MaterialPropertyBlock();renderer.GetPropertyBlock(block);
                Assert.That(block.GetFloat("_PresentationBrightness"),Is.EqualTo(value).Within(.0001f),
                    "The current presentation phase owns stage brightness independently of CanAct: "+renderer.name);
            }
        }
        static void AssertDungeonHud(BindingMap hud,bool combatVisible,bool topVisible)
        {
            bool Visible(Transform item)=>item.gameObject.activeInHierarchy && item.GetComponentsInParent<CanvasGroup>(true).All(group=>group.alpha>.001f);
            foreach(string name in new[]{"Active Unit","Combat Readiness","Unit Status"})
            {
                var group=hud.transform.Find(NodeLabel.Path(name));Assert.That(group,Is.Not.Null,name);
                Assert.That(Visible(group),Is.EqualTo(combatVisible),
                    name+" must follow the original dungeon presentation cover and restore afterward.");
            }
            Assert.That(Visible(hud.transform.Find(NodeLabel.Path("Top Bar"))),Is.EqualTo(topVisible));
        }
        static void DisablePreview(Scene loaded,LoadSceneMode mode)
        {
            if(loaded.path!=BattleOnlineLaunch.ScenePath)return;
            SceneManager.sceneLoaded-=DisablePreview;
            foreach(var root in loaded.GetRootGameObjects()){var host=root.GetComponent<BattleHudPreview>();if(host)host.AutoStartBattle=false;}
        }
        // Exercise both original graphics at the same instant, after roster restoration.
        // Inject presentation hits only. The next accepted command still starts with the real snapshot.
        void CheckDamageBars(object simulation, BindingMap hud, BattleSnapshot snapshot)
        {
            var views = (IDictionary)Field(simulation, "views");
            var hero = snapshot.Units.First(unit => unit.Slot.Side == BattleSide.Ally && unit.IsAlive);
            var boss = snapshot.GetUnit("enemy-w2-1");
            object heroView = views[hero.InstanceId], bossView = views[boss.InstanceId];
            var hp = (UnityEngine.UI.Image)heroView.GetType().GetProperty("Health", Members).GetValue(heroView);
            var red = (UnityEngine.UI.Image)Field(Field(heroView, "status"), "trail");
            var header = hud.transform.Find("DungeonBossHud");
            var fill = header.Find("BossHealthFill").GetComponent<UnityEngine.UI.Image>();
            var trail = header.Find("BossHealthTrail").GetComponent<UnityEngine.UI.Image>();
            int loss = hero.CurrentHealth * 3 / 10;
            int bossLoss = boss.CurrentHealth * 23 / 100;
            float initialHp = hero.CurrentHealth / (float)hero.MaximumHealth;
            float initialBoss = boss.CurrentHealth / (float)boss.MaximumHealth;
            float finalHp = (hero.CurrentHealth - loss) / (float)hero.MaximumHealth;
            float finalBoss = (boss.CurrentHealth - bossLoss) / (float)boss.MaximumHealth;
            string output = Environment.GetEnvironmentVariable("ASTRAL_HEALTH_CAPTURE_DIR");
            var errors = new List<string>();
            Call(heroView, "ApplyDamageHit", loss, hero.MaximumHealth, true);
            Call(bossView, "ApplyDamageHit", bossLoss, boss.MaximumHealth, true);
            for (int frame = 0; frame <= 70; frame++)
            {
                Call(simulation, "Tick", frame == 0 ? 0f : 1f / 60f);
                float left = Mathf.Clamp01((70 - frame) / 40f);
                // In all three 1x boss samples the first retraction step is visible on frame 30.
                float bossLeft = Mathf.Clamp01((69 - frame) / 40f);
                float heroEnd = red.enabled ? red.rectTransform.anchorMax.x : hp.fillAmount;
                if (Mathf.Abs(fill.fillAmount - finalBoss) > .0001f ||
                    Mathf.Abs(trail.fillAmount - Mathf.Lerp(finalBoss, initialBoss, bossLeft)) > .0001f ||
                    Mathf.Abs(hp.fillAmount - finalHp) > .0001f ||
                    Mathf.Abs(heroEnd - Mathf.Lerp(finalHp, initialHp, left)) > .0001f)
                    errors.Add($"frame {frame}, boss {fill.fillAmount}/{trail.fillAmount}, hero {hp.fillAmount}/{heroEnd}");
                if (!string.IsNullOrWhiteSpace(output) && (frame == 0 || frame == 3 || frame == 10 || frame == 15 || frame >= 30 && frame % 10 == 0))
                {
                    // Step the projection synchronously so no additional game frame advances the hit time.
                    var render = BattleActionFeedbackVisualTests.CaptureScene(scene, "Bars" + frame.ToString("D2"), output, 2348, 1320);
                    try { while (render.MoveNext()) Call(simulation, "Tick", 0f); }
                    finally { (render as IDisposable)?.Dispose(); }
                }
            }
            // Compare both bars in the original 1280x720 design space at the neutral camera.
            // Character-only body enlargement must not leak into the overhead layout.
            var track = hp.rectTransform;
            float width = header.InverseTransformVector(track.TransformVector(Vector3.right * track.rect.width)).magnitude;
            if (Mathf.Abs(width - 56f) > .4f) errors.Add($"Overhead track was {width}, expected 56.");
            if (!red.sprite || red.sprite != track.Find(NodeLabel.Path("Shield Fill")).GetComponent<UnityEngine.UI.Image>().sprite)
                errors.Add("The overhead loss must use the original neutral strip.");
            var backdrop = header.Find("BossHealthBackground")?.GetComponent<UnityEngine.UI.Image>();
            if (!backdrop || backdrop.rectTransform.sizeDelta != new Vector2(557, 22) ||
                backdrop.transform.GetSiblingIndex() >= trail.transform.GetSiblingIndex() ||
                !((Color32)backdrop.color).Equals(new Color32(0, 0, 0, 127)))
                errors.Add("Missing the semi-transparent black track behind the boss.");
            if (trail.color.g < .3f || trail.color.g > .7f)
                errors.Add("The original boss damage has a warm upper edge, neither solid red nor full yellow.");
            var marks = header.Find("BossHealthMarks").GetComponent<BattleHealthSegments>();
            using (var mesh = new UnityEngine.UI.VertexHelper())
            {
                marks.GetType().GetMethod("OnPopulateMesh", Members, null, new[] { typeof(UnityEngine.UI.VertexHelper) }, null)
                    .Invoke(marks, new object[] { mesh });
                Assert.That(mesh.currentVertCount, Is.EqualTo(19 * 4));
                UIVertex lower = default, upper = default, right = default;
                for (int n = 1; n < 20; n++)
                {
                    int first = (n - 1) * 4;
                    mesh.PopulateUIVertex(ref lower, first);
                    mesh.PopulateUIVertex(ref upper, first + 1);
                    mesh.PopulateUIVertex(ref right, first + 2);
                    float length = upper.position.y - lower.position.y;
                    if (Mathf.Abs(length - (n % 5 == 0 ? 16 : 6)) > .1f ||
                        Mathf.Abs(right.position.x - lower.position.x - 2f) > .1f)
                        errors.Add($"Bad boss divider {n}, height {length}, width {right.position.x - lower.position.x}.");
                }
            }
            var skill = (RectTransform)header.Find("BossSkill3");
            var charges = (RectTransform)header.Find("BossChargeBase3");
            if (Vector2.Distance(skill.anchoredPosition, new Vector2(166,281)) > .1f ||
                Vector2.Distance(skill.sizeDelta, new Vector2(56.7f,58.8f)) > .1f ||
                charges.anchoredPosition != new Vector2(168,260) || charges.sizeDelta != new Vector2(60,15))
                errors.Add("Boss skill and charge slots must retain their separate source scale and offset.");
            Assert.That(errors, Is.Empty, "Both tracks must match the source layout and measured action frames.");
            Call(heroView, "SetHealth", (long)hero.CurrentHealth, hero.MaximumHealth);
            Call(bossView, "SetHealth", (long)boss.CurrentHealth, boss.MaximumHealth);
            Call(simulation, "Tick", .25f);
        }

        IEnumerator Capture(string name)
        {
            string output=CaptureDirectory();
            return BattleActionFeedbackVisualTests.CaptureScene(scene,name,output,2348,1320);
        }
        static string CaptureDirectory()=>Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_WAVE_CAPTURE")??Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/DungeonRedo/NativeWaves"));
        static object QueueState(object simulation,int frame,double wall,float delta)
        {
            object Property(object value,string name)=>value.GetType().GetProperty(name,Members).GetValue(value);
            var pending=((IEnumerable)Field(simulation,"playback")).Cast<BattleFlowEvent>().ToArray();
            var stage=Field(simulation,"skillPresentation");var transition=Field(simulation,"waveTransition");
            var roster=Field(simulation,"presentationRoster");var views=(IDictionary)Field(simulation,"views");
            return new{frame,wall,unscaledDelta=delta,currentDelta=Time.unscaledDeltaTime,paused=Property(simulation,"IsPaused"),entering=Field(simulation,"entering"),
                busy=Property(simulation,"Busy"),hasAction=Property(simulation,"HasActionPresentation"),turnEntry=Property(simulation,"IsTurnEntryPlaying"),
                skill=Field(simulation,"presentedSkillId"),actionElapsed=Field(simulation,"actionElapsed"),actionDuration=Field(simulation,"actionDuration"),impact=Field(simulation,"impactSeconds"),
                skipped=Field(simulation,"skippedTurnRemaining"),stageTime=Property(stage,"StageTime"),cutin=Property(stage,"CutinRemainingSeconds"),
                feedback=((ICollection)Field(simulation,"pendingFeedback")).Count,recoveries=((ICollection)Field(simulation,"recoveryStages")).Count,
                queue=pending.Length,next=pending.Take(3).Select(value=>new{sequence=value.Sequence,kind=value.Kind.ToString(),source=value.SourceId,target=value.TargetId,skill=value.SkillId}).ToArray(),
                roster=((IReadOnlyList<BattleUnitSnapshot>)Property(roster,"ActiveUnits")).Select(value=>value.InstanceId).ToArray(),
                views=views.Keys.Cast<string>().Select(id=>new{id,death=Property(views[id],"DeathStarted"),dying=Property(views[id],"IsDying"),blocking=Property(views[id],"BlocksNextAction"),health=Property(views[id],"PresentedHealth")}).ToArray(),
                wave=new{running=Property(transition,"IsRunning"),phase=Field(transition,"phase"),elapsed=Field(transition,"elapsed")}};
        }

        static void WriteRenderState(BindingMap hud,string name)
        {
            string directory=CaptureDirectory();
            float[] R(Transform item){var rect=((RectTransform)item).rect;return new[]{rect.x,rect.y,rect.width,rect.height};}
            float[] S(Transform item){var scale=item.lossyScale;return new[]{scale.x,scale.y,scale.z};}
            int VertexCount(Renderer item)
            {
                var filter=item.GetComponent<MeshFilter>();if(!filter)return 0;
                var mesh=filter.sharedMesh;return mesh?mesh.vertexCount:0;
            }

            var data=new{screen=new{width=Screen.width,height=Screen.height},hud=new{rect=R(hud.transform),scale=S(hud.transform)},canvases=hud.GetComponentInParent<Canvas>().GetComponentsInChildren<Canvas>(true).Select(value=>new{
                name=value.name,active=value.isActiveAndEnabled,order=value.sortingOrder,overridden=value.overrideSorting,layer=value.sortingLayerID,
                root=value.rootCanvas.name,rootOrder=value.rootCanvas.sortingOrder,factor=value.scaleFactor,rect=R(value.transform),scale=S(value.transform),mode=value.renderMode.ToString(),camera=value.worldCamera?value.worldCamera.name:"none"}),
                foreground=hud.gameObject.scene.GetRootGameObjects().Where(value=>value.name=="DungeonStage").SelectMany(value=>value.GetComponentsInChildren<Renderer>(true)).Select(value=>new{
                    name=value.name,order=value.sortingOrder,layer=value.sortingLayerID,queue=value.sharedMaterial?value.sharedMaterial.renderQueue:0,
                    shader=value.sharedMaterial?value.sharedMaterial.shader.name:"none",z=value.transform.position.z,
                    bounds=new[]{value.bounds.min.x,value.bounds.min.y,value.bounds.max.x,value.bounds.max.y},vertices=VertexCount(value)}),
                tracks=((IEnumerable)Field(Field(hud.GetComponentInParent<BattleHudPreview>(),"dungeonStage"),"tracks")).Cast<object>().Select(value=>{
                    var player=(AstralOath.Client.Skeletons.ISkeletonPlayer)Field(value,"Player");return new{name=player.Root.transform.parent.name,active=player.Root.activeInHierarchy,animation=player.CurrentAnimation,time=player.Time,duration=player.Duration};})};
            Directory.CreateDirectory(directory);File.WriteAllText(Path.Combine(directory,name+".json"),JsonConvert.SerializeObject(data,Formatting.Indented));
        }

        [UnityTearDown]public IEnumerator Cleanup()
        {
            SceneManager.sceneLoaded-=DisablePreview;
            if(scene.IsValid()&&scene.isLoaded)yield return SceneManager.UnloadSceneAsync(scene);
            owner?.Dispose();owner=null;session?.Dispose();session=null;
        }
    }
}
#endif
