#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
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
    // Actual nested Ready/TeamFormation and GraphicRaycaster. Services are a declared local UI fixture.
    public sealed class TeamRenameRayTests
    {
        GameObject canvasRoot,ownedEvents;BindingScope scope;BindingMap page,formation;EventSystem events;int inspected,headerHits;
        [UnityTest] public IEnumerator RenameInterceptsTheOuterEnemyInformationHit()=>Run("enemy");
        [UnityTest] public IEnumerator RenameInterceptsThePageHeaderHit()=>Run("more");
        IEnumerator Run(string target)
        {
            var opening=Open();while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();yield return null;Canvas.ForceUpdateCanvases();
            GameButton underneath=target=="more"?page.Require<BindingMap>("header").Require<GameButton>("more"):
                page.Require<BindingMap>("enemyTemplate").transform.parent.GetComponentsInChildren<BindingMap>(false).Single(m=>m.name=="Enemy0").Require<GameButton>("button");
            Assert.That(underneath.IsInteractable(),Is.True,"The intended underlying production control must be usable before the modal.");
            Vector2 point=RectTransformUtility.WorldToScreenPoint(null,underneath.transform.position);
            var before=Hit(point);Assert.That(before.transform.IsChildOf(underneath.transform),Is.True,"Baseline hit must reach the actual external control: "+before.name);
            ExecuteEvents.ExecuteHierarchy(before,new PointerEventData(events){position=point,button=PointerEventData.InputButton.Left},ExecuteEvents.pointerClickHandler);
            Assert.That(target=="more"?headerHits:inspected,Is.EqualTo(1),"The actual underlying Binder listener must have run.");
            formation.Require<GameButton>("rename").onClick.Invoke();yield return new WaitForSecondsRealtime(.23f);Canvas.ForceUpdateCanvases();
            var dialog=formation.Require<GameObject>("renameDialog");Assert.That(dialog.activeInHierarchy,Is.True);
            var actual=Hit(point);
            if(!actual.transform.IsChildOf(dialog.transform))DumpModal(dialog,point);
            Assert.That(actual.transform.IsChildOf(dialog.transform),Is.True,"Opening the shared modal must also intercept its outer page controls. Actual hit: "+PathOf(actual.transform)+"; modal: "+PathOf(dialog.transform));
            ExecuteEvents.ExecuteHierarchy(actual,new PointerEventData(events){position=point,button=PointerEventData.InputButton.Left},ExecuteEvents.pointerClickHandler);
            Assert.That(target=="more"?headerHits:inspected,Is.EqualTo(1),"No underlying request may be dispatched through the rename modal.");
            formation.Require<GameButton>("renameCancel").onClick.Invoke();yield return new WaitForSecondsRealtime(.23f);
            Assert.That(dialog.activeSelf,Is.False);Assert.That(dialog.transform.parent,Is.EqualTo(formation.transform),"The same modal returns to its source owner when closed, so page disposal cannot orphan it in the root canvas.");
        }
        async Task Open()
        {
            events=EventSystem.current;if(!events){ownedEvents=new GameObject("RenameEvents",typeof(EventSystem));events=ownedEvents.GetComponent<EventSystem>();}
            canvasRoot=new GameObject("RenameRayFixture",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));canvasRoot.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvasRoot.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
            scope=new BindingScope(default);page=Object.Instantiate(Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab"),canvasRoot.transform,false).GetComponent<BindingMap>();formation=page.Require<BindingMap>("formation");
            var stage=new DungeonStageDto{id="fixture",typeId="gold",displayName="Fixture",energyCost=4,unlocked=true,battleAvailable=true,unlockRank=1};
            var squads=new DungeonSquadsDto{selectedSquad=1,squads=new[]{new DungeonSquadDto{number=1,name="Team1",heroInstanceIds=new[]{"a","","",""}}}};
            var monsters=Assets.LoadAssetAtPath<MonsterArtIndex>("Assets/Game/Modules/CharacterPresentation/Res/Monsters/Prepared/MonsterArtIndex.asset");Assert.That(monsters,Is.Not.Null);var monster=monsters.entries.First(m=>m&&m.face);
            var services=new DungeonUiServices{Art=Assets.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset"),ReadPage=_=>Task.FromResult(new DungeonPageDto{rank=10,energy=100,stages=new[]{stage}}),
                ReadHeroes=_=>Task.FromResult(new[]{new DungeonHeroDto{instanceId="a",templateId="c1001",name="A",level=1,stars=3}}),ReadSquads=_=>Task.FromResult(squads),SelectSquad=(_,__)=>Task.FromResult(squads),SaveSquad=(_,__)=>Task.FromResult(squads),
                ReadEnemies=(_,__)=>Task.FromResult(new[]{new DungeonEnemyDto{id=monster.id,name=monster.id,level=10,face=monster.face}}),InspectEnemy=(_,__)=>{inspected++;return Task.CompletedTask;},
                BindHeader=(header,owner)=>header.Require<GameButton>("more").Bind(owner,_=>{headerHits++;return Task.CompletedTask;}),CreateFormationRendering=(_,__,___)=>Task.FromResult(new FormationRendering{ShowTeam=_=>{}}),Start=(_,__,___)=>Task.CompletedTask};
            await new DungeonReadyBinder(new DungeonReady(page),new Locale(),services,()=>Task.CompletedTask).OpenAsync(scope,stage);
        }
        GameObject Hit(Vector2 point)
        {var hits=new List<RaycastResult>();events.RaycastAll(new PointerEventData(events){position=point},hits);Assert.That(hits,Is.Not.Empty,"Actual production UI must be hit at "+point);return hits[0].gameObject;}
        static string PathOf(Transform value)=>value.parent?PathOf(value.parent)+"/"+value.name:value.name;
        void DumpModal(GameObject dialog,Vector2 point)
        {
            for(Transform node=dialog.transform;node;node=node.parent)
            {
                var rect=node as RectTransform;var corners=new Vector3[4];if(rect)rect.GetWorldCorners(corners);
                var groups=node.GetComponents<CanvasGroup>().Select(g=>$"alpha={g.alpha:R},blocks={g.blocksRaycasts},interact={g.interactable},ignoreParent={g.ignoreParentGroups}");
                var canvas=node.GetComponent<Canvas>();
                Debug.Log($"MODAL ancestor {PathOf(node)} rect={(rect?rect.rect.ToString():"none")} corners={string.Join(";",corners.Select(c=>RectTransformUtility.WorldToScreenPoint(null,c).ToString()))} groups={string.Join(";",groups)} canvas={(canvas?$"active={canvas.isActiveAndEnabled},override={canvas.overrideSorting},order={canvas.sortingOrder},root={canvas.rootCanvas.name}":"none")}");
            }
            foreach(var graphic in dialog.GetComponentsInChildren<Graphic>(true))
                Debug.Log($"MODAL graphic {PathOf(graphic.transform)} target={graphic.raycastTarget} active={graphic.isActiveAndEnabled} depth={graphic.depth} canvas={(graphic.canvas?graphic.canvas.name:"none")} contains={RectTransformUtility.RectangleContainsScreenPoint(graphic.rectTransform,point,null)} raycast={graphic.Raycast(point,null)} color={graphic.color}");
            var results=new List<RaycastResult>();events.RaycastAll(new PointerEventData(events){position=point},results);
            foreach(var hit in results.Take(12))Debug.Log($"MODAL hit {PathOf(hit.gameObject.transform)} depth={hit.depth} layer={hit.sortingLayer} order={hit.sortingOrder} module={hit.module.name}");
        }
        [UnityTearDown] public IEnumerator Cleanup(){scope?.Dispose();scope=null;if(canvasRoot)Object.Destroy(canvasRoot);if(ownedEvents)Object.Destroy(ownedEvents);yield return null;}
        sealed class Locale:ILocaleService{public string TextLocale=>"zh-CN";public string VoiceLocale=>"ja-JP";public event Action TextChanged{add{}remove{}}public void SelectText(string s){}public void SelectVoice(string s){}public string Resolve(string key)=>key=="tower.default_squad"?"Team{0}":key;}
    }
}
#endif
