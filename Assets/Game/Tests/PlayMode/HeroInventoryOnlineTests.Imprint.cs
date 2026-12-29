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
