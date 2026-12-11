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
            events=EventSystem.current;if(!events){ownedEvents=new GameObject("RosterEvents",typeof(EventSystem));events=ownedEvents.GetComponent<EventSystem>();}
            host=new GameObject("RosterLayerFixture",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));host.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=host.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
            scope=new BindingScope(default);page=Object.Instantiate(Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab"),host.transform,false).GetComponent<BindingMap>();formation=page.Require<BindingMap>("formation");
            var stage=new DungeonStageDto{id="fixture",typeId="gold",displayName="Fixture",energyCost=4,unlocked=true,battleAvailable=true,unlockRank=1};
            var squads=new DungeonSquadsDto{selectedSquad=1,squads=new[]{new DungeonSquadDto{number=1,name="Team1",heroInstanceIds=new[]{"a","","",""}}}};
            var art=Assets.LoadAssetAtPath<ArenaDraftArt>("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset");Assert.That(art,Is.Not.Null);
            var services=new DungeonUiServices{Art=Assets.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset"),ReadPage=_=>Task.FromResult(new DungeonPageDto{rank=10,energy=100,stages=new[]{stage}}),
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
