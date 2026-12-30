#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Client.Home;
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
        // 无参数，返回 IEnumerator。验证刻印在异步回执后再改颜色、数值和合计战力，重开不回滚。
        [UnityTest] public IEnumerator DungeonFormationImprintSwitchesOnlyAfterReceipt()
        {
            var hero = new DungeonHeroDto {instanceId="a",templateId="c1001",name="A",level=1,stars=3,combatPower=100,formationEffect="HP +5%"};
            hero.imprintRank=1;
            hero.imprintUnlocked=true;
            var result = new TaskCompletionSource<DungeonHeroDto>();
            int writes = 0;
            var opening = Open(configure: services =>
            {
                services.ReadHeroes = _ => Task.FromResult(new[] { hero });
                services.ApplyImprint = (row, self, token) =>
                {
                    Assert.That(row.instanceId,Is.EqualTo("a"));
                    Assert.That(self,Is.True);
                    writes++;
                    return result.Task;
                };
            });
            while(!opening.IsCompleted)yield return null;
            opening.GetAwaiter().GetResult();
            formation.Require<GameButton>("formationEffects").onClick.Invoke();
            var effects=page.Require<BindingMap>("effectPanel");
            var focus=effects.Require<GameObject>("modePanel0").transform.Find("Focus").GetComponent<GameButton>();
            Assert.That(focus && focus.IsInteractable(),Is.True,"已解锁队员应能直接切换自身刻印");
            focus.onClick.Invoke();
            focus.onClick.Invoke();
            Assert.That(writes,Is.EqualTo(1));
            Assert.That(effects.Require<GameText>("effect0").text,Is.EqualTo("HP +5%"));
            Assert.That(formation.Require<GameText>("teamSize").text,Is.EqualTo("100"));
            result.SetResult(new DungeonHeroDto{instanceId="a",templateId="c1001",imprintRank=1,imprintUnlocked=true,imprintSelf=true,formationEffect="ATK +5%",combatPower=127});
            yield return null;
            Assert.That(effects.Require<GameText>("effect0").text,Is.EqualTo("ATK +5%"));
            Assert.That(formation.Require<GameText>("teamSize").text,Is.EqualTo("127"));
            effects.Require<GameButton>("close").onClick.Invoke();
            formation.Require<GameButton>("formationEffects").onClick.Invoke();
            Assert.That(effects.Require<GameText>("effect0").text,Is.EqualTo("ATK +5%"));
        }

        // 无参数，返回 IEnumerator。验证碎片不足与取消均不提交，解锁只写一次，失败保留现状，重试可免费切回。
        [UnityTest] public IEnumerator DungeonFormationUnlockUsesOneConfirmedQuote()
        {
            var hero=new DungeonHeroDto{instanceId="a",templateId="c1001",name="A",level=1,stars=3,combatPower=100,imprintRank=1,formationEffect="HP +5%"};
            int quotes=0,writes=0;
            BindingMap question=null;
            var opening=Open(configure:services=>
            {
                services.ReadHeroes=_=>Task.FromResult(new[]{hero});
                services.ReadImprintUnlock=(row,token)=>
                {
                    quotes++;
                    Action<BindingMap,BindingScope> decorate=(map,owner)=>question=map;
                    return Task.FromResult(quotes==1?("NoShard",(Action<BindingMap,BindingScope>)null):((string)null,decorate));
                };
                services.ApplyImprint=(row,self,token)=>
                {
                    ++writes;
                    if(writes==2)throw new InvalidOperationException("Simulated rejection.");
                    return Task.FromResult(new DungeonHeroDto{instanceId=row.instanceId,templateId=row.templateId,imprintRank=1,
                        imprintUnlocked=true,imprintSelf=self,formationEffect=self?"ATK +5%":"HP +5%",combatPower=self?127:100});
                };
            });
            while(!opening.IsCompleted)yield return null;
            opening.GetAwaiter().GetResult();
            formation.Require<GameButton>("formationEffects").onClick.Invoke();
            var effects=page.Require<BindingMap>("effectPanel");
            var self=effects.Require<GameObject>("modePanel0").transform.Find("Focus").GetComponent<GameButton>();
            var team=effects.Require<Image>("mode0").GetComponent<GameButton>();
            self.onClick.Invoke();
            Assert.That(effects.Require<GameText>("description").text,Is.EqualTo("NoShard"));
            Assert.That(question,Is.Null);
            self.onClick.Invoke();
            Assert.That(question&&question.gameObject.activeInHierarchy,Is.True);
            question.Require<GameButton>("cancel").onClick.Invoke();
            yield return null;
            Assert.That(writes,Is.Zero);
            self.onClick.Invoke();
            question.Require<GameButton>("confirm").onClick.Invoke();
            yield return null;
            Assert.That(writes,Is.EqualTo(1));
            Assert.That(hero.imprintSelf&&hero.imprintUnlocked,Is.True);
            team.onClick.Invoke();
            Assert.That(writes,Is.EqualTo(2));
            Assert.That(hero.imprintSelf,Is.True);
            Assert.That(formation.Require<GameText>("teamSize").text,Is.EqualTo("127"));
            team.onClick.Invoke();
            Assert.That(writes,Is.EqualTo(3));
            Assert.That(hero.imprintSelf,Is.False);
            Assert.That(quotes,Is.EqualTo(3));
            Assert.That(formation.Require<GameText>("teamSize").text,Is.EqualTo("100"));
        }

        string inspectedInstance;
        TaskCompletionSource<bool> heroClosed;
        // 无参，返回 IEnumerator。依次进入阵型效果、场上英雄详情、名册搜索并检查清除、确认和逐层返回。
        [UnityTest] public IEnumerator DetailsAndSearchReturnToTheCurrentFormation()
        {
            var opening=Open();while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();
            formation.Require<GameButton>("formationEffects").onClick.Invoke();
            var effects=page.Require<BindingMap>("effectPanel");
            Assert.That(effects.gameObject.activeInHierarchy,Is.True);
            Assert.That(effects.Require<BindingMap>("hero0").gameObject.activeSelf,Is.True);
            Assert.That(effects.Require<BindingMap>("hero1").gameObject.activeSelf,Is.False);
            effects.Require<GameButton>("close").onClick.Invoke();
            Assert.That(effects.gameObject.activeInHierarchy,Is.False);
            formation.Require<GameButton>("position0").onClick.Invoke();
            var inspect=formation.Require<GameButton>("inspectAlly0");
            Assert.That(inspect.gameObject.activeInHierarchy,Is.True);
            heroClosed=new TaskCompletionSource<bool>();
            inspect.onClick.Invoke();Assert.That(inspectedInstance,Is.EqualTo("a"));
            Assert.That(inspect.interactable,Is.False);
            heroClosed.SetResult(true);yield return null;
            Assert.That(inspect.IsInteractable(),Is.True);
            Assert.That(page.Require<GameObject>("infoPanel").GetComponent<CanvasGroup>().interactable,Is.False);
            var search=formation.Require<GameButton>("search");
            var panel=formation.Require<BindingMap>("searchPanel");
            var query=formation.Require<TMPro.TMP_InputField>("query");
            var add=formation.Require<GameButton>("rosterAction");
            var back=page.Require<GameButton>("back");
            search.onClick.Invoke();yield return new WaitForSecondsRealtime(.25f);
            Assert.That(panel.gameObject.activeInHierarchy,Is.True);
            query.text="not-owned";Assert.That(add.interactable,Is.False);
            panel.Require<GameButton>("clear").onClick.Invoke();
            Assert.That(query.text,Is.Empty);Assert.That(add.interactable,Is.True);
            query.text="A";panel.Require<GameButton>("submit").onClick.Invoke();yield return new WaitForSecondsRealtime(.25f);
            Assert.That(panel.gameObject.activeInHierarchy,Is.False);
            Assert.That(formation.Require<GameText>("searchCaption").text,Is.EqualTo("A"));
            search.onClick.Invoke();yield return new WaitForSecondsRealtime(.25f);
            back.onClick.Invoke();yield return new WaitForSecondsRealtime(.25f);
            Assert.That(panel.gameObject.activeInHierarchy,Is.False);
            Assert.That(search.IsInteractable(),Is.True);
            back.onClick.Invoke();Assert.That(page.Require<GameObject>("infoPanel").GetComponent<CanvasGroup>().interactable,Is.True);
        }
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
        // 无参，返回 IEnumerator。在实际画布上点场景空白处，核验管理入口、名册和临时操作的输入归属。
        [UnityTest] public IEnumerator BlankFieldClosesRosterAndClearsSeatActions()
        {
            var opening=Open();while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();
            var layout=page.Require<RectTransform>("layout");
            var toggle=page.Require<GameButton>("rosterToggle");
            var dismiss=page.Require<GameButton>("dismissRoster");
            var relative=layout.InverseTransformPoint(toggle.transform.position);
            Assert.That(relative.x-layout.rect.xMin,Is.InRange(70f,145f));
            Assert.That(relative.y-layout.rect.yMin,Is.InRange(48f,115f));
            Assert.That(dismiss.targetGraphic.raycastTarget,Is.False);
            formation.Require<GameButton>("position0").onClick.Invoke();yield return null;Canvas.ForceUpdateCanvases();
            Assert.That(formation.Require<GameButton>("remove0").gameObject.activeInHierarchy,Is.True);
            var blank=layout.TransformPoint(new Vector3(86,285,0));
            var pointer=new PointerEventData(events){position=RectTransformUtility.WorldToScreenPoint(null,blank)};
            var hits=new List<RaycastResult>();events.RaycastAll(pointer,hits);
            Assert.That(hits,Is.Not.Empty);
            var target=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.That(target,Is.EqualTo(dismiss.gameObject),"空白点命中了 "+hits[0].gameObject.name);
            ExecuteEvents.Execute(target,pointer,ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(target,pointer,ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(target,pointer,ExecuteEvents.pointerClickHandler);
            Assert.That(page.Require<GameObject>("infoPanel").GetComponent<CanvasGroup>().interactable,Is.True);
            Assert.That(formation.Require<GameButton>("remove0").gameObject.activeInHierarchy,Is.False);
            Assert.That(dismiss.targetGraphic.raycastTarget,Is.False);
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
        // 无参，返回 IEnumerator。指定 ASTRAL_DUNGEON_CAPTURE_DIR 时，用正式预制、编队渲染和本地账号快照留存点击前后画面。
        [UnityTest,Timeout(60000)] public IEnumerator CaptureReadyManagement()
        {
            var folder=Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_CAPTURE_DIR");
            if(string.IsNullOrWhiteSpace(folder))yield break;
            Assert.That(SystemInfo.graphicsDeviceType,Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null));
            Directory.CreateDirectory(folder);
            var camera=new GameObject("DungeonReadyCamera",typeof(Camera)).GetComponent<Camera>();
            if(!Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Any(listener=>listener.isActiveAndEnabled))
                camera.gameObject.AddComponent<AudioListener>();
            var target=RenderTexture.GetTemporary(2348,1320,24);
            camera.targetTexture=target;camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=Color.black;camera.cullingMask=~(1<<30);
            // string name 是当前步骤的文件名。返回 void，导出界面图和可见控件坐标。
            void Frame(string name)
            {
                Canvas.ForceUpdateCanvases();
                camera.Render();
                ArenaReferenceCapture.Measure(folder,name,host.transform,camera,target);
                var previous=RenderTexture.active;
                var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                try
                {
                    RenderTexture.active=target;
                    pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0);pixels.Apply();
                    File.WriteAllBytes(Path.Combine(folder,name+".png"),pixels.EncodeToPNG());
                }
                finally{RenderTexture.active=previous;Object.DestroyImmediate(pixels);}
            }
            try
            {
                var opening=Open(camera);while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();
                yield return new WaitForSecondsRealtime(.4f);
                Frame("DungeonReady");
                var footer=formation.Require<GameText>("teamSize").rectTransform.parent;
                var label=footer.Find(NodeLabel.Format("Combat power")).GetComponent<RectTransform>();
                var icon=footer.Find(NodeLabel.Format("Team symbol")).GetComponent<RectTransform>();
                Assert.That(label.InverseTransformPoint(icon.TransformPoint(icon.rect.max)).x,Is.LessThan(label.rect.xMin));
                page.Require<GameButton>("rosterToggle").onClick.Invoke();yield return new WaitForSecondsRealtime(.6f);
                Assert.That(page.Require<GameObject>("infoPanel").GetComponent<CanvasGroup>().interactable,Is.False);
                Frame("DungeonRoster");
                var padlocks=formation.Require<ScrollRect>("list").content.GetComponentsInChildren<Image>()
                    .Where(image=>image.name=="RosterLock" && image.enabled).ToArray();
                Assert.That(padlocks.Length,Is.EqualTo(1));
                Assert.That(SourceAssetKey.Of(padlocks.Single().sprite),Is.EqualTo("cm_icon_etclock"));
                var plus=formation.Require<GameButton>("rosterAction");
                plus.onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                Assert.That(page.Require<GameObject>("teamNotice").activeInHierarchy,Is.True);
                Frame("DungeonAssigned");
                var cards=formation.Require<ScrollRect>("list").content;
                var reserve=cards.Cast<Transform>().Where(c=>c.gameObject.activeInHierarchy).Select(c=>c.GetComponent<BindingMap>())
                    .First(card=>!card.Require<Image>("pickedIcon").gameObject.activeSelf);
                reserve.Require<GameButton>("button").onClick.Invoke();yield return new WaitForSecondsRealtime(1.5f);
                plus.onClick.Invoke();yield return new WaitForSecondsRealtime(.2f);
                for(int i=0;i<4;i++)Assert.That(formation.Require<GameButton>("change"+i).gameObject.activeInHierarchy,Is.True);
                Frame("DungeonReplace");
                page.Require<GameButton>("dismissRoster").onClick.Invoke();yield return new WaitForSecondsRealtime(.2f);
                Assert.That(page.Require<GameObject>("infoPanel").GetComponent<CanvasGroup>().interactable,Is.True);
                Frame("DungeonCancelled");
                formation.Require<GameButton>("position3").onClick.Invoke();yield return new WaitForSecondsRealtime(.3f);
                Assert.That(formation.Require<GameButton>("remove3").gameObject.activeInHierarchy,Is.True);
                Assert.That(formation.Require<GameButton>("inspectAlly3").gameObject.activeInHierarchy,Is.True);
                Frame("DungeonMember");
            }
            finally{camera.targetTexture=null;RenderTexture.ReleaseTemporary(target);Object.DestroyImmediate(camera.gameObject);}
        }
        // Camera camera 是可选截图相机，Action<DungeonUiServices> configure 可覆盖接口以注入名册与回执。返回 Task，等待准备界面及首帧完成。
        async Task Open(Camera camera=null,Action<DungeonUiServices> configure=null)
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
            var copy=new Locale();
            inspectedInstance=null;
            heroClosed=null;
            services.InspectHero=(hero,_)=>{inspectedInstance=hero.instanceId;return heroClosed?.Task??Task.CompletedTask;};
            Task<bool> firstFrame=null;
            if(camera)
            {
                var canvas=host.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=camera;canvas.planeDistance=1;
                foreach(var path in new[]{"Assets/Game/Modules/Arena/Configs/ArenaZhHans.json","Assets/Game/Modules/Dungeons/Configs/Labels.json"})
                    foreach(var row in Newtonsoft.Json.Linq.JObject.Parse(Assets.LoadAssetAtPath<TextAsset>(path).text)["rows"])
                        copy.Rows[(string)row["key"]]=(string)row["text"];
                var characters=global::AstralOath.Editor.TestCharacterArt.Open(scope);
                var home=Assets.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                var ids=new[]{"c5071","c2074","c1102","c1091","c5004","c2015","c1062","c1001","c1024"};
                var heroes=ids.Select((id,i)=>
                {
                    var source=home.heroes.Single(h=>h.id==id);
                    return new DungeonHeroDto{instanceId="owned"+i,templateId=id,name=source.name,level=60,stars=6,awakenings=6,
                        classId=source.heroClass,elementId=source.elementId,element=source.element,role=source.role,
                        lockBadge=i==0?home.rosterLock:null,combatPower=111578-10000*i,filterEffects=source.filterEffects,skillPlus=i<3?15:0};
                }).ToArray();
                squads=new DungeonSquadsDto{selectedSquad=3,squads=Enumerable.Range(1,5).Select(i=>new DungeonSquadDto{
                    number=i,name="队伍"+i,heroInstanceIds=i==3?heroes.Take(4).Select(h=>h.instanceId).ToArray():new string[4]}).ToArray()};
                stage.typeId="equipment";stage.displayName="入门";stage.energyCost=8;stage.equipmentAvailable=true;
                stage.fixedRewards=new[]{new DungeonItemDto{id="gold",quantity=1500}};
                services.ReadPage=_=>Task.FromResult(new DungeonPageDto{rank=10,energy=3628,naturalEnergyCap=205,stages=new[]{stage}});
                services.ReadHeroes=_=>Task.FromResult(heroes);
                services.AddSquad=_=>
                {
                    int number=squads.squads.Length+1;
                    squads.squads=squads.squads.Append(new DungeonSquadDto{number=number,name="队伍"+number,heroInstanceIds=new string[4]}).ToArray();
                    squads.selectedSquad=number;return Task.FromResult(squads);
                };
                services.InspectEnemy=(_,__)=>Task.CompletedTask;
                services.InspectItem=(_,__,___)=>Task.CompletedTask;
                services.ReadEnemies=(_,__)=>Task.FromResult(new[]{"SkeletonDCMonArt","SkeletonDNMon1Art","UndeadcdDNMon1Art"}.Select((name,i)=>
                {
                    var source=Assets.LoadAssetAtPath<MonsterArt>("Assets/Game/Modules/CharacterPresentation/Res/Monsters/Prepared/Ui/"+name+".asset");
                    return new DungeonEnemyDto{id=source.id,face=source.face,level=1,element="Dark",isBoss=i==0};
                }).ToArray());
                services.RewardIcon=services.Art.Material;services.RewardFrame=services.Art.FrameForItem;
                services.CreateFormationRendering=(map,owned,owner)=>Task.FromResult(FormationPresenter.BindModels(map,characters,art,owner,owned,t=>firstFrame=t));
                services.BindFormationFilter=(map,windows,owner,changed)=>FormationPresenter.BindFilter(map,art,copy,windows,owner,changed);
                services.BindFormationPortrait=(hero,image,owner)=>FormationPresenter.BindPortrait(hero,image,characters,owner);
                services.BindHeader=(header,_)=>
                {
                    AccountHeader.ShowPage(header,AccountHeaderPage.Hero,actionsAvailable:true);
                    var help=(RectTransform)header.Require<GameButton>("help").transform;
                    help.anchoredPosition=new Vector2(378f,help.anchoredPosition.y);
                    AccountHeader.Amount(header,"energy",3628,205);AccountHeader.Amount(header,"gold",980632050);AccountHeader.Amount(header,"crystals",1110476);
                };
            }
            configure?.Invoke(services);
            await new DungeonReadyBinder(new DungeonReady(page),copy,services,()=>Task.CompletedTask).OpenAsync(scope,stage);
            if(camera)Assert.That(firstFrame!=null&&await firstFrame,Is.True);
        }
        [UnityTearDown] public IEnumerator Cleanup(){scope?.Dispose();scope=null;if(host)Object.Destroy(host);if(ownedEvents)Object.Destroy(ownedEvents);yield return null;}
        sealed class Locale:ILocaleService
        {
            public readonly Dictionary<string,string> Rows=new Dictionary<string,string>{{"tower.default_squad","Team{0}"}};
            public string TextLocale=>"zh-CN";public string VoiceLocale=>"ja-JP";
            public event Action TextChanged{add{}remove{}}
            public void SelectText(string s){}public void SelectVoice(string s){}
            // string key 是多语言键。返回 string，截图用真实配置，其余用例透传未覆盖的键。
            public string Resolve(string key)=>Rows.TryGetValue(key,out var value)?value:key;
        }
    }
}
#endif
