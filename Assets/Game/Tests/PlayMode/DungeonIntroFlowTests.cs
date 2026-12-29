#if UNITY_EDITOR
using System;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonIntroFlowTests
    {
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator AutoPortraitClicksOnlyRestrictTheChosenHeroWhileManualTravelKeepsThemHidden()
        {
            const string root="Assets/Game/Modules/BattleScene/";
            var prefab=Assets.LoadAssetAtPath<GameObject>(root+"Res/Prefab/BattleHud.prefab");
            var art=Assets.LoadAssetAtPath<DungeonWaveArt>(root+"Configs/DungeonWaveArt.asset");
            var catalog=JsonUtility.FromJson<BattleCatalogData>(Assets.LoadAssetAtPath<TextAsset>(root+"Configs/BattleCatalog.json").text);
            var party=new[]{"c1001","c1002","c1003","c1004"}.Select(id=>new BattleOwnedHero(id,60,6,6)).ToArray();
            var first=BattlePreviewFactory.CreateOwned("auto-portraits",73,catalog,party).Snapshot;
            var allies=first.Units.Where(unit=>unit.Slot.Side==BattleSide.Ally).OrderBy(unit=>unit.Slot.Position).ToArray();
            BattleSnapshot Turn(int slot,bool thirdCooling=false)
            {
                var actor=allies[slot];
                var units=first.Units.ToArray();
                if(thirdCooling)
                {
                    var hero=catalog.heroes.Single(row=>row.id==actor.DefinitionId);
                    units[Array.IndexOf(units,actor)]=BattlePresentationWire.Unit(actor.InstanceId,hero,actor.Level,
                        actor.Element,actor.Slot,actor.Form,actor.Stats,actor.CurrentHealth,actor.ReadinessBp,
                        new Dictionary<string,int>{{actor.Form.SkillIds[2],1}},actor.Statuses.ToArray(),
                        actor.Resource?.Amount??0,actor.InjuryAmount,actor.OpeningAttackBonus);
                }
                return BattlePresentationWire.Snapshot(first.BattleId,first.RulesVersion,0,0,1,
                    actor.InstanceId,BattleOutcome.InProgress,0,0,units);
            }
            var state=Turn(0);
            var ai=new BattleAiPolicy(catalog);
            var canvas=new GameObject("AutoPortraitTest",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            var events=EventSystem.current?null:new GameObject("AutoInput",typeof(EventSystem));
            try
            {
                canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
                var scaler=canvas.AddComponent<CanvasScaler>();
                scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution=new Vector2(1920,1080);
                scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
                var map=UnityEngine.Object.Instantiate(prefab.GetComponent<BindingMap>().Require<BindingMap>("dungeonIntro"),canvas.transform,false);
                var group=map.Require<CanvasGroup>("auto");
                var type=typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonAutoSkills",true);
                using var owner=(IDisposable)Activator.CreateInstance(type,Members,null,
                    new object[]{map,art,(Func<BattleSnapshot>)(()=>state),new Dictionary<string,Sprite>()},null);
                var refresh=(Action<bool,bool,bool>)Delegate.CreateDelegate(typeof(Action<bool,bool,bool>),owner,type.GetMethod("Refresh",Members));
                var choose=(Func<BattleAiPolicy,BattleSnapshot,BattleAiChoice>)Delegate.CreateDelegate(
                    typeof(Func<BattleAiPolicy,BattleSnapshot,BattleAiChoice>),owner,type.GetMethod("Choose",Members));
                void Show(bool automatic,bool visible=true,bool interactive=true)=>refresh(automatic,visible,interactive);
                string Choice()=>choose(ai,state).SkillId;
                GameButton Button(int slot)=>map.Require<GameButton>("autoButton"+slot);
                Sprite Tab(int slot)=>map.Require<Image>("autoState"+slot).sprite;
                void Click(int slot)
                {
                    Canvas.ForceUpdateCanvases();
                    var button=Button(slot);
                    var pointer=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,button.transform.position)};
                    var hits=new List<RaycastResult>();
                    canvas.GetComponent<GraphicRaycaster>().Raycast(pointer,hits);
                    Assert.That(hits,Is.Not.Empty,$"slot {slot} at {pointer.position}, screen {Screen.width}x{Screen.height}, depth {button.targetGraphic.depth}, culled {button.targetGraphic.canvasRenderer.cull}");
                    var hit=hits[0].gameObject;
                    Assert.That(ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit),Is.EqualTo(button.gameObject));
                    ExecuteEvents.ExecuteHierarchy(hit,pointer,ExecuteEvents.pointerDownHandler);
                    ExecuteEvents.ExecuteHierarchy(hit,pointer,ExecuteEvents.pointerUpHandler);
                    ExecuteEvents.ExecuteHierarchy(hit,pointer,ExecuteEvents.pointerClickHandler);
                }
                Show(false);
                Assert.That(group.alpha,Is.Zero,"Manual arrival and wave travel must not offer automatic skills.");
                Assert.That(group.blocksRaycasts,Is.False);
                Show(true);
                Assert.That(group.alpha,Is.EqualTo(1f));
                Assert.That(Choice(),Is.EqualTo("c1001.s3"));
                // GraphicRaycaster ignores graphics that have not yet received a rendering depth.
                Canvas.ForceUpdateCanvases();
                yield return null;
                Click(0);
                Assert.That(Tab(0),Is.SameAs(art.autoSkillOff));
                Assert.That(Choice(),Is.EqualTo("c1001.s1"));
                state=Turn(0,thirdCooling:true);
                Show(true);
                Assert.That(ai.ChooseAction(state).SkillId,Is.EqualTo("c1001.s2"));
                Assert.That(Choice(),Is.EqualTo("c1001.s1"),"The disabled portrait also suppresses automatic S2.");
                state=Turn(1);
                Show(true);
                Assert.That(Tab(1),Is.SameAs(art.autoSkillOn));
                Assert.That(Choice(),Is.EqualTo("c1002.s3"));
                Show(false);
                Assert.That(group.interactable,Is.False);
                Assert.That(Button(0).IsInteractable(),Is.False);
                Button(0).onClick.Invoke();
                state=Turn(0);
                Show(true);
                Assert.That(Choice(),Is.EqualTo("c1001.s1"),"A hidden click must not clear the previous per-hero choice.");
                Assert.That(ai.ChooseTarget(state,"c1001.s2"),Is.Not.Null,"Manual S2 must stay legal.");
                yield return null;
                Click(0);
                Assert.That(Choice(),Is.EqualTo("c1001.s3"));
                for(int i=1;i<4;i++){Click(i);Assert.That(Tab(i),Is.SameAs(art.autoSkillOff));}
                Show(true,false);
                Assert.That(group.alpha,Is.Zero);
                Assert.That(group.blocksRaycasts,Is.False);
                Show(true,true,false);
                Assert.That(Button(0).IsInteractable(),Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvas);
                if(events)UnityEngine.Object.DestroyImmediate(events);
            }
        }

        // hero 为上阵模板，opening 为开启自动技能时的首发槽位。返回 void，关闭技能时仍只普攻。
        [TestCase("c1001", 3)]
        [TestCase("c1087", 2)]
        public void DisablingAHeroAutomaticSkillsSelectsItsRealFirstSkillWithoutChangingAuthority(string hero, int opening)
        {
            var source=Assets.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json");
            var catalog=JsonUtility.FromJson<BattleCatalogData>(source.text);
            var snapshot=BattlePreviewFactory.CreateOwned("auto-toggle",73,catalog,new[]{new BattleOwnedHero(hero,60,6,6)}).Snapshot;
            var actor=snapshot.GetUnit(snapshot.CurrentActorId);Assert.That(actor.Slot.Side,Is.EqualTo(BattleSide.Ally));
            var ai=new BattleAiPolicy(catalog);var normal=ai.ChooseAction(snapshot);
            Assert.That(normal.SkillId,Is.EqualTo(hero+".s"+opening));
            var type=typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonAutoSkills",true);
            var choose=type.GetMethod("Choose",BindingFlags.Static|BindingFlags.NonPublic);
            string before=Newtonsoft.Json.JsonConvert.SerializeObject(snapshot);
            var disabled=(BattleAiChoice)choose.Invoke(null,new object[]{ai,snapshot,new HashSet<string>{actor.InstanceId}});
            Assert.That(disabled.SkillId,Is.EqualTo(actor.Form.SkillIds[0]));
            Assert.That(disabled.TargetId,Is.EqualTo(ai.ChooseTarget(snapshot,actor.Form.SkillIds[0]).TargetId));
            var enabled=(BattleAiChoice)choose.Invoke(null,new object[]{ai,snapshot,new HashSet<string>()});
            Assert.That(enabled.SkillId,Is.EqualTo(normal.SkillId));
            Assert.That(Newtonsoft.Json.JsonConvert.SerializeObject(snapshot),Is.EqualTo(before));
        }

        [Test]
        public void ArrivalKeepsCombatCoveredUntilTheOriginalEnemyEncounterBannerFinishes()
        {
            var art=Assets.LoadAssetAtPath<DungeonWaveArt>("Assets/Game/Modules/BattleScene/Configs/DungeonWaveArt.asset");
            Assert.That(art,Is.Not.Null);
            var canvas=new GameObject("IntroFlowFixture",typeof(RectTransform),typeof(Canvas));
            var type=typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonWaveTransition",true);
            var transition=(IDisposable)Activator.CreateInstance(type,Members,null,new object[]{(RectTransform)canvas.transform,art,null,null},null);
            try
            {
                int completed=0;
                type.GetMethod("BeginArrival",Members).Invoke(transition,new object[]{Array.Empty<BattlePreviewActor>(),(Action)(()=>completed++)});
                type.GetMethod("Tick",Members).Invoke(transition,new object[]{2.51f});
                Assert.That(completed,Is.Zero,"Finishing a run must not reveal enemies and release input before the original BATTLE encounter track.");
                Assert.That((bool)type.GetProperty("IsRunning",Members).GetValue(transition),Is.True);
                var banner=canvas.transform.Find("DungeonEncounter");
                Assert.That(banner,Is.Not.Null,"The transition uses the imported global encounter skeleton, not the per-unit warning mark.");
                Assert.That(banner.gameObject.activeSelf,Is.True);
                Assert.That((int)type.GetProperty("EncounterAudioCues",Members).GetValue(transition),Is.EqualTo(1),"The original encounter event has one playback request, even when a tick crosses phase boundaries.");
                type.GetMethod("Tick",Members).Invoke(transition,new object[]{1.2f});
                Assert.That(completed,Is.EqualTo(1));
                Assert.That((bool)type.GetProperty("IsRunning",Members).GetValue(transition),Is.False);
                Assert.That((int)type.GetProperty("EncounterAudioCues",Members).GetValue(transition),Is.EqualTo(1));
            }
            finally{transition.Dispose();UnityEngine.Object.DestroyImmediate(canvas);}
        }
    }
}
#endif
