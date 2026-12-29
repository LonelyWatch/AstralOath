#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed partial class HeroInventoryOnlineTests
    {
        // 检查导入后的升光采样，防止仅时长正确的空音轨通过。无参数，无返回值。
        [Test]
        public void MemoryRiseHasAudibleSamplesBeforeResult()
        {
            var clip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(
                "Assets/Game/Common/Res/Sounds/UiAscensionLight.wav");
            Assert.That(clip, Is.Not.Null);
            Assert.That(clip.length, Is.InRange(2.05f, 2.11f));
            var samples = new float[clip.samples * clip.channels];
            Assert.IsTrue(clip.GetData(samples, 0));
            Assert.That(samples.Average(sample => sample * sample), Is.GreaterThan(.0001f));
        }

        // 复现同名英雄刻印。无参数，返回 IEnumerator 等待选择、撤回、确认、回执和结果页。
        [UnityTest, Timeout(35000)]
        public IEnumerator MemoryPreviewTracksBloomReturnsAndSubmission()
        {
            using var scope = new BindingScope(default);
            using var api = new HeroInventoryApi(new Uri("http://127.0.0.1:1"), _ => System.Threading.Tasks.Task.FromResult("test"), scope.Token);
            var wire = new ImprintWire();
            wire.Copy.transferFlower = "ma_elemental_3";
            wire.Copy.transferFlowers = 4;
            var open = OpenImprintWindow(wire, api, scope);
            yield return Wait(() => open.IsCompleted, "Hero window");
            var roster = open.GetAwaiter().GetResult();
            Transform Find(string name) => roster.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == NodeLabel.Format(name));
            GameButton Button(string name) => Find(name)?.GetComponentInChildren<GameButton>();
            void Tap(string name) => Click(Button(name), name);
            Click(roster, "growthHeroTab");
            yield return Wait(() => roster.Require<GameText>("heroGrowthXp").text.Length > 0, "Overview");
            Click(roster, "growthOpenimprint");
            yield return Wait(() => Button("MemorySource0") && Button("MemorySource0").IsInteractable(), "Source");
            Assert.That(Find("BloomCount2"), Is.Not.Null, "Hero mode must show all three returned bloom tiers.");
            Assert.That(Find("BloomCount2").GetComponent<GameText>().text, Is.EqualTo("0"));
            for (int i = 0; i <= 9; i++)
                Assert.That(Find("StatName" + i).GetComponent<GameText>().text, Is.Not.Empty, "Missing stat " + i);
            Tap("MemorySource0");
            Assert.That(Find("BloomCount2").GetComponent<GameText>().text, Is.EqualTo("4"));
            Assert.That(Find("BloomCount0").GetComponent<GameText>().text, Is.EqualTo("0"));
            Tap("MemoryChosen0");
            Assert.That(Find("BloomCount2").GetComponent<GameText>().text, Is.EqualTo("0"));
            Tap("MemoryMode");
            Assert.That(Find("BloomCount2"), Is.Null);
            Assert.That(Find("MemoryHint").GetComponent<GameText>().text, Does.Contain("暂无"));
            Tap("MemoryMode");
            Tap("MemorySource0");
            Tap("MemorySubmit");
            var prompt = roster.Require<BindingMap>("transferQuestion");
            yield return Wait(() => prompt.Require<GameButton>("confirm").IsInteractable(), "Confirm");
            Assert.That(prompt.Require<GameText>("body").text, Does.Contain("× 4"));
            Click(prompt, "confirm");
            yield return Wait(() => wire.Writes == 1, "Write");
            Assert.That(Find("MemoryLight"), Is.Null);
            wire.Accept.TrySetResult(true);
            yield return Wait(() => Find("MemoryLight"), "Flight");
            Assert.That(Find("MemoryStreak"), Is.Not.Null);
            yield return Wait(() => Button("MemoryDismiss") && Button("MemoryDismiss").IsInteractable(), "Result");
            Assert.That(Find("MemoryRefund").GetComponent<GameText>().text, Does.Contain("× 4"));
            Assert.That(wire.Writes, Is.EqualTo(1));
            Tap("MemoryDismiss");
            yield return Wait(() => !Find("MemoryResult"), "Dismiss");
            Assert.That(Find("MemoryHint").GetComponent<GameText>().text, Does.Contain("暂无"));
        }

        // 同名候选沿焦点线滑动，拖动不入槽，选中后紧排且可原位撤回。无参数，返回 IEnumerator 等待真实布局和吸附完成。
        [UnityTest, Timeout(35000)]
        public IEnumerator MemoryRosterScrollPreservesTheFocusedRow()
        {
            using var scope = new BindingScope(default);
            using var api = new HeroInventoryApi(new Uri("http://127.0.0.1:1"), _ => System.Threading.Tasks.Task.FromResult("test"), scope.Token);
            var wire = new ImprintWire { ExtraCopies = 9, EnableMaterials = true };
            var open = OpenImprintWindow(wire, api, scope);
            yield return Wait(() => open.IsCompleted, "Hero window");
            var roster = open.GetAwaiter().GetResult();
            Transform Find(string name) => roster.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == NodeLabel.Format(name));
            GameButton Button(string name) => Find(name)?.GetComponentInChildren<GameButton>();
            void Tap(string name) => Click(Button(name), name);
            Click(roster, "growthHeroTab");
            yield return Wait(() => roster.Require<GameText>("heroGrowthXp").text.Length > 0, "Overview");
            Click(roster, "growthOpenimprint");
            yield return Wait(() => Button("MemorySource0") && Button("MemorySource0").IsInteractable(), "Source");
            yield return Wait(() => roster.Require<BindingMap>("growth").Require<GameObject>("page").GetComponent<CanvasGroup>().alpha > .999f, "Page visible");
            yield return Capture("RosterStart", 2464, 1200);
            var scroll = Find("MemoryViewport").GetComponent<ScrollRect>();
            var focus = scroll.GetComponent<FocusedRosterScroll>();
            Assert.That(focus, Is.Not.Null);
            var template = roster.Require<ScrollRect>("rosterScroll");
            Assert.That(scroll, Is.Not.SameAs(template), "Imprint scrolling must not move the inventory.");
            Assert.That(scroll.viewport.parent, Is.EqualTo(scroll.transform), "Keep the inventory's independent masked viewport.");
            Assert.That(scroll.viewport.name, Is.EqualTo(template.viewport.name));
            Assert.That(scroll.content.parent, Is.EqualTo(scroll.viewport));
            Assert.That(scroll.content.childCount, Is.EqualTo(10), "Never copy the live inventory's populated rows.");
            var firstRow = Button("MemorySource0").GetComponent<BindingMap>();
            Assert.That(firstRow.Require<GameText>("rosterLevel").enabled, Is.True);
            Assert.That(firstRow.Require<GameText>("power").enabled, Is.False);
            Assert.That(firstRow.Require<Image>("selection").sprite.name, Is.EqualTo("ImprintPlate"),
                "Imprint candidates use the dedicated yellow plate on the common roster row.");
            Assert.That(Find("MemoryHalo").GetComponent<Image>().sprite.name, Is.EqualTo("Grow"));
            var mark = (RectTransform)Find("MemorySource0").Find("MemoryUp");
            Assert.That(mark, Is.Not.Null);
            Assert.That(mark.GetComponent<Image>().sprite.name, Is.EqualTo("ImprintTag"));
            Assert.That(mark.GetComponentInChildren<GameText>(), Is.Null, "The badge includes its own lettering.");
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport, mark);
            Assert.That(bounds.min.x, Is.GreaterThanOrEqualTo(scroll.viewport.rect.xMin),
                "The focused Up marker must fit inside the left clipping edge.");
            Assert.That(Find("RosterCount").GetComponent<GameText>().text, Is.EqualTo("+ 10/100"));
            Assert.That(focus.Nearest, Is.Zero);
            Assert.That(Button("MemorySource9").IsInteractable(), Is.False, "Protected copies cannot be consumed");
            Button("MemorySource9").onClick.Invoke();
            Assert.That(Button("MemorySubmit").IsInteractable(), Is.False);
            Assert.That(Find("MemorySource9"), Is.Not.Null);
            Assert.That(Find("MemorySource0").lossyScale.x, Is.GreaterThan(Find("MemorySource2").lossyScale.x));
            var wheel = new PointerEventData(EventSystem.current) { scrollDelta = new Vector2(0, -4.2f) };
            ExecuteEvents.Execute(scroll.gameObject, wheel, ExecuteEvents.scrollHandler);
            yield return new WaitForSecondsRealtime(.44f);
            Assert.That(focus.Nearest, Is.EqualTo(4));
            Assert.That(Button("MemorySubmit").IsInteractable(), Is.False);
            Assert.That(Find("MemorySource4").GetSiblingIndex(), Is.GreaterThan(Find("MemorySource3").GetSiblingIndex()));
            yield return Capture("RosterScroll", 2464, 1200);
            float offset = scroll.content.anchoredPosition.y;
            Tap("MemorySource4");
            Assert.That(Find("MemorySource4"), Is.Null);
            Assert.That(Find("RosterCount").GetComponent<GameText>().text, Is.EqualTo("+ 9/100"));
            Assert.That(Find("MemoryBurst"), Is.Not.Null);
            Assert.That(Find("SlotEdge").GetComponent<Image>().sprite,
                Is.SameAs(firstRow.Require<Image>("focusShade").sprite), "Follow the rounded silhouette of the roster card.");
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(offset).Within(.5f));
            yield return new WaitForSecondsRealtime(.125f);
            yield return Capture("RosterBurst", 2464, 1200);
            yield return new WaitForSecondsRealtime(.25f);
            yield return Capture("RosterPick", 2464, 1200);
            Tap("MemoryChosen0");
            Assert.That(Button("MemorySource4").IsInteractable(), Is.True);
            Assert.That(Find("RosterCount").GetComponent<GameText>().text, Is.EqualTo("+ 10/100"));
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(offset).Within(.5f));
            Tap("MemoryMode");
            Assert.That(Find("MemoryMaterial0").GetComponentInParent<ScrollRect>(), Is.Not.Null);
            Assert.That(Find("MemoryGradient").GetComponent<Image>().sprite, Is.Not.Null);
            Tap("MemoryMode");
            Assert.That(focus.Nearest, Is.EqualTo(4));
            Assert.That(wire.Writes, Is.Zero);
            yield return new WaitForSecondsRealtime(.32f);
            Assert.That(scroll.content.anchoredPosition.x, Is.EqualTo(0).Within(.5f));
            Tap("MemorySource4");
            Tap("MemorySource5");
            // 等待刚启用的第二张卡更新 CanvasRenderer 裁剪，再模拟下一次指针点击。
            yield return null;
            Canvas.ForceUpdateCanvases();
            var second = Button("MemoryChosen1");
            var slot = (RectTransform)second.transform;
            var point = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, slot.TransformPoint(slot.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(point, hits);
            Assert.That(ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits.First().gameObject),
                Is.EqualTo(second.gameObject), "Withdrawal hit path: " + string.Join(", ", hits.Select(hit => hit.gameObject.name)));
            Tap("MemoryChosen1");
            Tap("MemoryChosen0");
            yield return Capture("RosterNarrow", 1600, 1000);
            yield return Capture("RosterWide", 2400, 1080);
            var swipe = new PointerEventData(EventSystem.current) { position = new Vector2(400, 200) };
            ExecuteEvents.Execute(scroll.gameObject, swipe, ExecuteEvents.beginDragHandler);
            swipe.position += new Vector2(0, 1500);
            ExecuteEvents.Execute(scroll.gameObject, swipe, ExecuteEvents.dragHandler);
            ExecuteEvents.Execute(scroll.gameObject, swipe, ExecuteEvents.endDragHandler);
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(focus.Nearest, Is.EqualTo(9));
            Assert.That(Button("MemorySubmit").IsInteractable(), Is.False);
            yield return Capture("RosterEnd", 2464, 1200);
        }

        // 无参数。返回 IEnumerator，等待刻印页按服务端可用分组、名称升序展示，验证满级与同名实例的排布。
        [UnityTest, Timeout(30000)]
        public IEnumerator MemoryRosterSortsNamesWithinAvailability()
        {
            using var scope = new BindingScope(default);
            using var api = new HeroInventoryApi(new Uri("http://127.0.0.1:1"), _ => System.Threading.Tasks.Task.FromResult("test"), scope.Token);
            var wire = new ImprintWire();
            // 测试回执特意允许另一名称的满级材料，前端只按报价判断资格，不根据英雄名或等级重新推断。
            wire.Candidates = new[]
            {
                new HeroInventoryItem { instanceId = "locked", templateId = "c1095", level = 8, stars = 5, locked = true },
                new HeroInventoryItem { instanceId = "allowed", templateId = "c1002", level = 50, stars = 5, canTransfer = true },
                wire.Copy,
                new HeroInventoryItem { instanceId = "another", templateId = "c1095", level = 5, stars = 5, canTransfer = true }
            };
            var open = OpenImprintWindow(wire, api, scope);
            yield return Wait(() => open.IsCompleted, "Hero window");
            var roster = open.GetAwaiter().GetResult();
            BindingMap Row(int index) => roster.GetComponentsInChildren<Transform>()
                .FirstOrDefault(node => node.name == NodeLabel.Format("MemorySource" + index))
                ?.GetComponentInChildren<BindingMap>();
            Click(roster, "growthHeroTab");
            yield return Wait(() => roster.Require<GameText>("heroGrowthXp").text.Length > 0, "Overview");
            Click(roster, "growthOpenimprint");
            yield return Wait(() => Row(3), "Imprint candidates");
            var names = Enumerable.Range(0, 3).Select(i => Row(i).Require<GameText>("name").text).ToArray();
            CollectionAssert.AreEqual(names.OrderBy(name => name, RosterFilterControls.HeroNameComparer), names,
                "Available imprint candidates must follow the shared hero name order.");
            Assert.That(Enumerable.Range(0, 4).Select(i => Row(i).Require<GameText>("rosterLevel").text),
                Is.EqualTo(new[] { "1", "5", "M", "8" }));
            Assert.That(Row(3).Require<GameButton>("button").IsInteractable(), Is.False);
        }

        // 读取本地英雄索引验证同组形态，避免把不同角色当作同组。无参数，无返回值。
        [Test]
        public void MemoryFamiliesIncludeProtectedAlternateHeroes()
        {
            var art = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<HomeHeroArt>(
                "Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            string Family(string id) => art.heroes.Single(hero => hero.id == id).imprintFamily;
            Assert.That(Family("c1071"), Is.Not.Null.And.Not.Empty);
            Assert.That(Family("c5071"), Is.EqualTo(Family("c1071")));
            Assert.That(Family("c5001"), Is.EqualTo(Family("c1001")));
            Assert.That(Family("c1005"), Is.EqualTo(Family("c2005")));
            Assert.That(Family("c5004"), Is.Not.EqualTo(Family("c1005")));
        }

        private static HeroInventoryApi ImprintApi(BindingScope scope)
        {
            string token=Environment.GetEnvironmentVariable("ASTRAL_GROWTH_FIXTURE");
            string address=Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_TEST_URL");
            if(string.IsNullOrWhiteSpace(token) || !Uri.TryCreate(address,UriKind.Absolute,out var endpoint) || !endpoint.IsLoopback)
                Assert.Ignore("Requires an isolated loopback hero account.");
            return new HeroInventoryApi(new Uri(address),_=>System.Threading.Tasks.Task.FromResult(token),scope.Token);
        }

        [UnityTest]
        public IEnumerator HeroEntrySelectsEquipmentAndKeepsOneLevelAndExperienceHeaderAcrossTabs()
        {
            using var scope=new BindingScope(CancellationToken.None);
            using var api=ImprintApi(scope);
            var opening=OpenArtifactWindow(true,scope,api,null,null);
            yield return Wait(()=>opening.IsCompleted,"Hero entry did not open.");
            var page=opening.GetAwaiter().GetResult();
            Assert.That(page.Require<GameObject>("growthEquipmentHighlight").activeInHierarchy,Is.True,
                "The home hero entry must initially select the equipment tab.");
            yield return Wait(()=>page.Require<GameText>("heroGrowthXp").text.Length>0,"Equipment did not load the shared experience header.");
            yield return Capture("entry-equipment",2464,1200);
            var level=page.Require<BindingMap>("overviewLevel");
            Assert.That(level.gameObject.activeInHierarchy,Is.True);
            Assert.That(level.Require<GameText>("value").text,Does.Contain("/"));
            var progress=page.Require<GameText>("heroGrowthXp");
            Assert.That(progress.gameObject.activeInHierarchy,Is.True);
            string before=progress.text;
            var corners=new Vector3[4];
            level.GetComponent<RectTransform>().GetWorldCorners(corners);
            var prior=corners.ToArray();
            ClickVisibleCenter(page,"growthHeroTab");
            var zoomFrames=new Dictionary<string,Texture2D>();
            float zoomStarted=Time.realtimeSinceStartup;
            try
            {
                foreach(int milliseconds in new[]{0,100,200,400})
                {
                    while(Time.realtimeSinceStartup-zoomStarted<milliseconds/1000f)yield return null;
                    yield return Capture("tab-zoom-"+milliseconds,2464,1200,zoomFrames);
                }
                foreach(var frame in zoomFrames)System.IO.File.WriteAllBytes(frame.Key,frame.Value.EncodeToPNG());
            }
            finally{foreach(var frame in zoomFrames.Values)UnityEngine.Object.Destroy(frame);}
            Canvas.ForceUpdateCanvases();
            Assert.That(progress.gameObject.activeInHierarchy,Is.True);
            Assert.That(progress.text,Is.EqualTo(before));
            level.GetComponent<RectTransform>().GetWorldCorners(corners);
            for(int i=0;i<4;i++)Assert.That(Vector3.Distance(prior[i],corners[i]),Is.LessThan(.01f));
            Assert.That(page.Require<GameObject>("growthEquipmentHighlight").activeSelf,Is.False);
            yield return Capture("entry-growth",2464,1200);
            for(int i=0;i<3;i++)
            {
                var button=page.Require<GameButton>("heroGrowthSkill"+i);
                var hold=button.GetComponent<GameLongPress>();
                var pointer=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,button.transform.position)};
                hold.OnPointerDown(pointer);
                yield return new WaitForSecondsRealtime(.70f);
                yield return Capture("overview-skill-hold-"+i,2464,1200);
                hold.OnPointerUp(pointer);
                yield return new WaitForSecondsRealtime(.25f);
            }
        }

        [UnityTest]
        public IEnumerator HeroTrainingSkillsShowTheirSourceFramesForEachSelection()
        {
            using var scope=new BindingScope(CancellationToken.None);
            using var api=ImprintApi(scope);
            var opening=OpenArtifactWindow(true,scope,api,null,null);
            yield return Wait(()=>opening.IsCompleted,"Hero entry did not open.");
            var page=opening.GetAwaiter().GetResult();
            ClickVisibleCenter(page,"growthHeroTab");
            yield return Wait(()=>page.Require<GameText>("heroGrowthXp").text.Length>0,"Hero progress did not load.");
            yield return null;
            ClickVisibleCenter(page,"growthOpenskill");
            var growth=page.Require<BindingMap>("growth");
            yield return Wait(()=>growth.Require<GameObject>("skillPage").activeInHierarchy && growth.Require<GameObject>("page").GetComponent<CanvasGroup>()?.alpha>=.999f,"Skill training did not open.");
            for(int i=0;i<3;i++)
            {
                ClickVisibleCenter(growth,"skill"+i);
                Assert.That(growth.Require<Image>("skillSelection"+i).enabled,Is.True);
                yield return Capture("training-skill-selected-"+i,2464,1200);
            }
        }

        [UnityTest]
        public IEnumerator OpeningImprintFromGrowthKeepsTheGrowthTabSelected() => CheckImprintTab(true);

        [UnityTest]
        public IEnumerator OpeningImprintFromEquipmentKeepsTheEquipmentTabSelected() => CheckImprintTab(false);

        private IEnumerator CheckImprintTab(bool overview)
        {
            using var scope=new BindingScope(CancellationToken.None);
            using var api=ImprintApi(scope);
            var opening=OpenArtifactWindow(true,scope,api,null,null);
            yield return Wait(()=>opening.IsCompleted,"Hero entry did not open.");
            var page=opening.GetAwaiter().GetResult();
            ClickVisibleCenter(page,overview?"growthHeroTab":"growthEquipmentTab");
            if(overview)
                yield return Wait(()=>page.Require<GameText>("heroGrowthXp").text.Length>0,"Growth overview did not finish loading.");
            yield return null;
            var growth=page.Require<BindingMap>("growth");
            if(overview)
            {
                ClickVisibleCenter(page,"growthOpenimprint");
                GameButton Inspector()=>growth.GetComponentsInChildren<GameButton>().FirstOrDefault(x=>x.name=="MemoryInspect");
                yield return Wait(()=>Inspector() && Inspector().IsInteractable(),"Memory selector did not open.");
                Click(Inspector(),"MemoryInspect");
            }
            else ClickVisibleCenter(page,"growthInspectImprint");
            yield return Wait(()=>growth.Require<GameObject>("imprintModal").GetComponent<CanvasGroup>()?.alpha>=.999f,"Imprint did not finish opening.");
            yield return Capture(overview?"imprint-from-growth":"imprint-from-equipment",2464,1200);
            Assert.That(page.Require<GameObject>("growthOverview").activeSelf,Is.EqualTo(overview),"Opening an explanation must not switch its underlying tab.");
            Assert.That(page.Require<GameObject>("growthEquipmentHighlight").activeSelf,Is.EqualTo(!overview));
            Click(growth,"closeImprint");
            yield return Wait(()=>!growth.Require<GameObject>("imprintModal").activeSelf,"Outside dismissal failed.");
            Assert.That(page.Require<GameObject>("growthOverview").activeSelf,Is.EqualTo(overview));
            Assert.That(page.Require<GameObject>("growthEquipmentHighlight").activeSelf,Is.EqualTo(!overview));
        }

        [UnityTest]
        public IEnumerator ImprintFaceConsumesClicksWhileItsOutsideBackdropStillDismisses()
        {
            using var scope=new BindingScope(CancellationToken.None);
            using var api=ImprintApi(scope);
            var opening=OpenArtifactWindow(true,scope,api,null,null);
            yield return Wait(()=>opening.IsCompleted,"Hero entry did not open.");
            var page=opening.GetAwaiter().GetResult();
            ClickVisibleCenter(page,"growthInspectImprint");
            var growth=page.Require<BindingMap>("growth");
            var modal=growth.Require<GameObject>("imprintModal");
            yield return Wait(()=>modal.GetComponent<CanvasGroup>()?.alpha>=.999f,"Imprint did not finish opening.");
            var face=(RectTransform)modal.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Imprint effects"));
            foreach(var normalized in new[]{new Vector2(.5f,.94f),new Vector2(.5f,.5f),new Vector2(.15f,.15f)})
            {
                ClickPoint(face,Rect.NormalizedToPoint(face.rect,normalized),face.gameObject);
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(modal.activeSelf,Is.True,"An inside click must be consumed by the face, not the outside dismissal button.");
            }
            yield return Capture("imprint-after-inside-clicks",2464,1200);
            var outside=(RectTransform)modal.transform;
            ClickPoint(outside,new Vector2(outside.rect.xMin+12,outside.rect.center.y),modal);
            yield return Wait(()=>!modal.activeSelf,"An actual outside click must still dismiss the panel.");
        }

        private static void ClickPoint(RectTransform target,Vector2 local,GameObject expectedHandler)
        {
            Canvas.ForceUpdateCanvases();
            var point=new PointerEventData(EventSystem.current) {position=RectTransformUtility.WorldToScreenPoint(null,target.TransformPoint(local))};
            var hits=new List<RaycastResult>();
            EventSystem.current.RaycastAll(point,hits);
            Assert.That(hits.Count,Is.GreaterThan(0),"Expected an actual UGUI hit.");
            Assert.That(ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject),Is.EqualTo(expectedHandler),
                "Pointer at "+point.position+", hit "+hits[0].gameObject.name+" on "+Screen.width+"x"+Screen.height);
            ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,point,ExecuteEvents.pointerClickHandler);
        }
    }
}
#endif
