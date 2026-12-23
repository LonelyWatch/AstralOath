#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Assets=global::AstralOath.Editor.NameAssetDb;
using Object=UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    // Actual Ready + shared filter prefab/Binder. Network/models are explicitly local display inputs.
    public sealed class RosterLayerTests
    {
        GameObject host,ownedEvents;BindingScope scope;BindingMap page,formation,panel;EventSystem events;
        /// <summary>通过真实射线命中连续切换名册，检查交叉淡入期间和结束后的输入归属。无参数。</summary>
        /// <returns>IEnumerator，等待页面准备和每次 0.16 秒过渡。</returns>
        [UnityTest] public IEnumerator RosterCanOpenAndCloseTwiceThroughItsVisibleButton()
        {
            var opening=Open();while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();
            var toggle=page.Require<GameButton>("rosterToggle");
            var info=page.Require<GameObject>("infoPanel").GetComponent<CanvasGroup>();
            var roster=formation.Require<ScrollRect>("list").transform.parent.GetComponent<CanvasGroup>();
            yield return null;
            for(int i=0;i<4;i++)
            {
                Canvas.ForceUpdateCanvases();
                var pointer=new PointerEventData(events){position=RectTransformUtility.WorldToScreenPoint(null,toggle.transform.position)};
                var hits=new List<RaycastResult>();events.RaycastAll(pointer,hits);
                Assert.That(hits,Is.Not.Empty);
                var target=ExecuteEvents.GetEventHandler<IPointerDownHandler>(hits[0].gameObject);
                Assert.That(target,Is.EqualTo(toggle.gameObject));
                ExecuteEvents.Execute(target,pointer,ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(target,pointer,ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(target,pointer,ExecuteEvents.pointerClickHandler);
                bool showInfo=i%2==1;
                float targetAlpha=showInfo?1f:0f;
                double deadline=Time.realtimeSinceStartupAsDouble+1d;
                bool crossed=false;
                // 输入在点击时切换。透明度按页面约定逐帧变化，不能将一次 yield 当作整段过渡。
                while(true)
                {
                    Assert.That(info.interactable,Is.EqualTo(showInfo));
                    Assert.That(info.blocksRaycasts,Is.EqualTo(showInfo));
                    Assert.That(roster.interactable,Is.EqualTo(!showInfo));
                    Assert.That(roster.blocksRaycasts,Is.EqualTo(!showInfo));
                    Assert.That(info.alpha+roster.alpha,Is.EqualTo(1f).Within(.001f));
                    if(info.alpha==targetAlpha || Time.realtimeSinceStartupAsDouble>=deadline)break;
                    crossed|=info.alpha>0f && info.alpha<1f;
                    yield return null;
                }
                Assert.That(crossed,Is.True,"应经历交叉淡入的中间帧。");
                Assert.That(info.alpha,Is.EqualTo(targetAlpha));
                Assert.That(roster.alpha,Is.EqualTo(1f-targetAlpha));
                Assert.That(toggle.IsInteractable(),Is.True,"Roster must still be usable after click "+(i+1));
            }
        }
        [UnityTest] public IEnumerator RosterHeaderControlsHaveSeparateHitAreas()
        {
            var opening=Open();while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();
            page.Require<GameButton>("rosterToggle").onClick.Invoke();yield return null;Canvas.ForceUpdateCanvases();
            Rect Bounds(GameButton button)
            {
                var points=new Vector3[4];((RectTransform)button.transform).GetWorldCorners(points);
                return Rect.MinMaxRect(points[0].x,points[0].y,points[2].x,points[2].y);
            }
            var toggle=Bounds(page.Require<GameButton>("rosterToggle"));
            var sort=Bounds(formation.Require<GameButton>("sort"));var search=Bounds(formation.Require<GameButton>("search"));
            Assert.That(toggle.Overlaps(search)||toggle.Overlaps(sort)||sort.Overlaps(search),Is.False);
        }
        [UnityTest] public IEnumerator RosterViewportEndsBeforeStartButton()
        {
            var opening=Open();while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();
            page.Require<GameButton>("rosterToggle").onClick.Invoke();yield return null;Canvas.ForceUpdateCanvases();
            var list=new Vector3[4];var start=new Vector3[4];
            ((RectTransform)formation.Require<ScrollRect>("list").transform).GetWorldCorners(list);
            ((RectTransform)formation.Require<GameButton>("confirm").transform).GetWorldCorners(start);
            Assert.That(list[0].y,Is.GreaterThan(start[1].y));
        }
        [UnityTest] public IEnumerator FiveDigitEnergyRemainsReadableInStartButton()
        {
            var opening=Open();while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();
            yield return null;Canvas.ForceUpdateCanvases();
            var cost=formation.Require<GameText>("flagCost");cost.ForceMeshUpdate();
            Assert.That(cost.text,Is.EqualTo("4/10000"));
            Assert.That(cost.isTextTruncated||cost.isTextOverflowing,Is.False);
            Assert.That(cost.textInfo.lineCount,Is.EqualTo(1));
        }
        [UnityTest] public IEnumerator SharedFilterDrawsAboveLaterPageArtworkWithoutLeavingItsOwner()
        {
            var opening=Open();while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();
            yield return ShowFilter();
            var canvas=panel.GetComponent<Canvas>();
            Assert.That(canvas&&canvas.overrideSorting,Is.True,"The shared filter's local draw order cannot cover later page siblings without an effective modal canvas.");
            var owner=panel.transform.parent.GetComponentInParent<Canvas>();
            Assert.That(canvas.sortingLayerID,Is.EqualTo(owner.sortingLayerID));Assert.That(canvas.sortingOrder,Is.GreaterThan(owner.sortingOrder));
            Assert.That(panel.GetComponent<GraphicRaycaster>()?.isActiveAndEnabled,Is.True);
            Assert.That(panel.transform.IsChildOf(formation.transform),Is.True,"BindingMap ownership and the original shared prefab identity must remain intact.");
        }
        [UnityTest] public IEnumerator SharedFilterInterceptsTheExternalGuardianHitAndClosesInItsOriginalHierarchy()
        {
            var opening=Open();while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();
            yield return ShowFilter();Canvas.ForceUpdateCanvases();
            var guardian=page.Require<GameButton>("guardian");Vector2 point=RectTransformUtility.WorldToScreenPoint(null,guardian.transform.position);
            var hits=new List<RaycastResult>();events.RaycastAll(new PointerEventData(events){position=point},hits);
            Assert.That(hits,Is.Not.Empty);Assert.That(hits[0].gameObject.transform.IsChildOf(panel.transform),Is.True,
                "Actual external Guardian must stay behind the original shared filter surface; top hit="+hits[0].gameObject.name);
            formation.Require<GameButton>("sort").onClick.Invoke();yield return new WaitForSecondsRealtime(.25f);
            Assert.That(panel.gameObject.activeSelf,Is.False);Assert.That(panel.transform.IsChildOf(formation.transform),Is.True);
            LogAssert.NoUnexpectedReceived();
        }
        IEnumerator ShowFilter()
        {
            page.Require<GameButton>("rosterToggle").onClick.Invoke();yield return null;
            Assert.That(formation.Require<GameButton>("sort").IsInteractable(),Is.True);
            formation.Require<GameButton>("sort").onClick.Invoke();yield return new WaitForSecondsRealtime(.25f);
            panel=formation.Require<BindingMap>("filters");Assert.That(panel.gameObject.activeInHierarchy,Is.True);
        }
        async Task Open()
        {
            if(Debug.isDebugBuild)LogAssert.Expect(LogType.Log,new System.Text.RegularExpressions.Regex(@"^ASTRAL_DUNGEON_READY dataMs=\d+ artMs=\d+ bindingMs=\d+ totalMs=\d+$"));
            events=EventSystem.current;if(!events){ownedEvents=new GameObject("RosterEvents",typeof(EventSystem));events=ownedEvents.GetComponent<EventSystem>();}
            host=new GameObject("RosterLayerFixture",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));host.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=host.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
            scope=new BindingScope(default);page=Object.Instantiate(Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab"),host.transform,false).GetComponent<BindingMap>();formation=page.Require<BindingMap>("formation");
            var stage=new DungeonStageDto{id="fixture",typeId="gold",displayName="Fixture",energyCost=4,unlocked=true,battleAvailable=true,unlockRank=1};
            var squads=new DungeonSquadsDto{selectedSquad=1,squads=new[]{new DungeonSquadDto{number=1,name="Team1",heroInstanceIds=new[]{"a","","",""}}}};
            var art=Assets.LoadAssetAtPath<ArenaDraftArt>("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset");Assert.That(art,Is.Not.Null);
            var services=new DungeonUiServices{Art=Assets.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset"),ReadPage=_=>Task.FromResult(new DungeonPageDto{rank=10,energy=10000,stages=new[]{stage}}),
                ReadHeroes=_=>Task.FromResult(new[]{new DungeonHeroDto{instanceId="a",templateId="c1001",name="A",level=1,stars=3}}),ReadSquads=_=>Task.FromResult(squads),SelectSquad=(_,__)=>Task.FromResult(squads),SaveSquad=(_,__)=>Task.FromResult(squads),
                BindFormationFilter=(map,windows,owner,changed)=>FormationPresenter.BindFilter(map,art,new Locale(),windows,owner,changed),
                CreateFormationRendering=(_,__,___)=>Task.FromResult(new FormationRendering{ShowTeam=_=>{}}),Start=(_,__,___)=>Task.CompletedTask};
            await new DungeonReadyBinder(new DungeonReady(page),new Locale(),services,()=>Task.CompletedTask).OpenAsync(scope,stage);
        }
        [UnityTearDown] public IEnumerator Cleanup(){scope?.Dispose();scope=null;if(host)Object.Destroy(host);if(ownedEvents)Object.Destroy(ownedEvents);yield return null;}
        sealed class Locale:ILocaleService{public string TextLocale=>"zh-CN";public string VoiceLocale=>"ja-JP";public event Action TextChanged{add{}remove{}}public void SelectText(string s){}public void SelectVoice(string s){}public string Resolve(string key)=>key=="tower.default_squad"?"Team{0}":key;}
    }
}
#endif
