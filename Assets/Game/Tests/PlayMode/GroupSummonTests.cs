#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Client.Summon;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Page = AstralOath.Client.Tests.SummonClarityTests.Page;

namespace AstralOath.Client.Tests
{
    public sealed class GroupSummonTests
    {
        // 从多活动入口切换并恢复未抽的组合，核对临时筛选、取消和跨屏裁切。int width 为像素宽度，返回 IEnumerator 供逐帧验证。
        [UnityTest]
        public IEnumerator GroupTabAlongsideOtherEvents([ValueSource(nameof(Widths))] int width)
        {
            var pool = new SummonBanner { id="group", payment="bookmarks", bookmarksPerDraw=5,
                revision="v1",entries=Array.Empty<SummonEntry>(),group=new SummonGroup {
                    candidates=new[]{
                        new GroupCandidate { heroId="c5071",artifactId="efr01", limited=true },
                        new GroupCandidate { heroId="c1076",artifactId="efh01", limited=true },
                        new GroupCandidate { heroId="c5050",artifactId="efm01", limited=true },
                        new GroupCandidate { heroId="c1024",artifactId="efr02" }
                    },heroIds=new[]{"c5071","c1076","c5050"}
                }
            };
            using var render = new AnchorRenderScope(new Vector2Int(width,1080));
            using var page = new Page(state=>{
                state.banners=state.banners.Append(new SummonBanner {id="ravi",featuredHero="c1019",entries=Array.Empty<SummonEntry>()})
                    .Append(new SummonBanner {id="iseria",featuredHero="c1024",entries=Array.Empty<SummonEntry>()}).Append(pool).ToArray();
                state.ownedWishIds=new[]{"c5071"};
            },render,SummonClarityTests.Chinese());
            yield return null;
            // string name 为按钮名，返回 GameButton，只匹配当前可见的按钮。
            GameButton Find(string name)=>page.canvas.GetComponentsInChildren<GameButton>().First(b=>b.name==name);
            var tab=page.canvas.GetComponentsInChildren<GameText>().Single(x=>x.name=="GroupTab");
            tab.GetComponentInParent<GameButton>().onClick.Invoke();
            yield return page.WaitForBanner();
            yield return new WaitForSecondsRealtime(.26f);
            var output=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            if(!string.IsNullOrEmpty(output)){
                render.Layer(); Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame{state="GroupMulti",crop=new Rect(0,0,width,1080)},output,null);
            }
            Find("GroupChoose").onClick.Invoke();
            yield return page.WaitForBanner();
            Find("OnlyNew").onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.False(page.canvas.GetComponentsInChildren<GameButton>().Any(b=>b.name=="Pairc5071"));
            Find("GroupArtifacts").onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.NotNull(Find("Pairc5071"));
            Find("Removec5071").onClick.Invoke();
            Assert.False(Find("GroupConfirm").interactable);
            Assert.AreEqual(3,pool.group.heroIds.Length);
            Find("GroupClose").onClick.Invoke();
            yield return page.WaitForBanner();
            page.map.Require<GameButton>("iseria").onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.False(page.canvas.GetComponentsInChildren<GameButton>().Any(b=>b.name=="GroupChoose"));
        }
        private static readonly int[] Widths={1600,2348};

        // 无参数。返回 SummonGroup，提供用于预览、滚动和遮罩交互的独立八组候选快照。
        private static SummonGroup ConfiguredGroup()
        {
            return new SummonGroup
            {
                candidates=new[]
                {
                    new GroupCandidate { heroId="c5071", artifactId="efr01", limited=true },
                    new GroupCandidate { heroId="c1076", artifactId="efh01", limited=true },
                    new GroupCandidate { heroId="c5050", artifactId="efm01", limited=true },
                    new GroupCandidate { heroId="c1024", artifactId="efr02" },
                    new GroupCandidate { heroId="c1019", artifactId="efw01" },
                    new GroupCandidate { heroId="c1027", artifactId="efk02" },
                    new GroupCandidate { heroId="c1023", artifactId="efa07" },
                    new GroupCandidate { heroId="c1007", artifactId="efa01" }
                },
                heroIds=Array.Empty<string>(), offers=Array.Empty<GroupOffer>(), drawEndUtc="2027-01-14T00:00:00Z"
            };
        }

        // 无参数。返回 IEnumerator，用实际射线验证外点分层关闭、面板内空白拦截和未提交的草稿丢弃。
        [UnityTest, Timeout(45000)]
        public IEnumerator GroupPickerOutsideTapClosesOnlyTheTopLayer()
        {
            var group=ConfiguredGroup();
            var pool=new SummonBanner { id="group", payment="bookmarks", bookmarksPerDraw=5,
                revision="v1", endUtc=group.drawEndUtc, entries=Array.Empty<SummonEntry>(), group=group };
            using var render=new AnchorRenderScope(new Vector2Int(2350,1285));
            using var page=new Page(state=>{
                state.serverTimeUtc="2026-12-24T03:00:00Z";
                state.banners=state.banners.Append(pool).ToArray();
            },render,SummonClarityTests.Chinese());
            var events=EventSystem.current ? EventSystem.current : render.Root.AddComponent<EventSystem>();
            var raycaster=render.Root.AddComponent<GraphicRaycaster>();
            var pointer=new PointerEventData(events);
            var output=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            // name 为节点名，返回当前可见的 GameButton。
            GameButton Find(string name)=>page.canvas.GetComponentsInChildren<GameButton>().Single(b=>b.name==name);
            // point 为屏幕像素坐标，返回最上层 GameObject，避免直接调用底下的按钮事件。
            GameObject Hit(Vector2 point)
            {
                Canvas.ForceUpdateCanvases();
                pointer.position=point;
                var hits=new System.Collections.Generic.List<RaycastResult>();
                raycaster.Raycast(pointer,hits);
                Assert.That(hits,Is.Not.Empty,point.ToString());
                return hits[0].gameObject;
            }
            // target 为命中节点，返回 void，通过事件系统依次按下、抬起和点击。
            void Tap(GameObject target)
            {
                ExecuteEvents.ExecuteHierarchy(target,pointer,ExecuteEvents.pointerDownHandler);
                ExecuteEvents.ExecuteHierarchy(target,pointer,ExecuteEvents.pointerUpHandler);
                ExecuteEvents.ExecuteHierarchy(target,pointer,ExecuteEvents.pointerClickHandler);
            }
            // state 为截图状态名，返回 void，按原始画布保留整页。
            void Capture(string state)
            {
                if(string.IsNullOrEmpty(output)) return;
                render.Layer(); Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame{state=state,crop=new Rect(0,0,2350,1285)},output,null);
            }
            yield return null;
            page.map.Require<GameButton>("iseria").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            int draws=0;
            foreach(string key in new[]{"single","ten"}) page.map.Require<GameButton>(key).onClick.AddListener(()=>draws++);
            foreach(var edge in new[]{new Vector2(18,640),new Vector2(2330,640),new Vector2(860,1272),new Vector2(1460,12)})
            {
                var entry=Find("GroupChoose");
                var center=RectTransformUtility.WorldToScreenPoint(render.Camera,entry.transform.position);
                var hit=Hit(center);
                Assert.That(hit.GetComponentInParent<GameButton>(),Is.SameAs(entry));
                if(edge.x==18)
                {
                    Capture("ChooserIdle");
                    ExecuteEvents.ExecuteHierarchy(hit,pointer,ExecuteEvents.pointerDownHandler);
                    Capture("ChooserDown");
                    ExecuteEvents.ExecuteHierarchy(hit,pointer,ExecuteEvents.pointerUpHandler);
                    Capture("ChooserUp");
                    Assert.IsFalse(page.canvas.GetComponentsInChildren<GameButton>().Any(b=>b.name=="GroupClose"));
                }
                Tap(hit);
                yield return page.WaitForBanner();
                yield return null;
                var panel=Find("GroupToggle").transform.parent;
                Assert.IsFalse(Find("Pairc5071").transform.Find("Picked").gameObject.activeSelf);
                if(edge.x==18)
                {
                    yield return new WaitForSecondsRealtime(.35f);
                    Capture("ChooserPanel");
                    var skill = panel.Find("Skill1").GetComponentInChildren<BindingMap>().Require<GameButton>("button");
                    var target = Hit(RectTransformUtility.WorldToScreenPoint(render.Camera, skill.transform.position));
                    Assert.That(target.GetComponentInParent<GameButton>(), Is.SameAs(skill));
                    pointer.eligibleForClick = true;
                    ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.pointerDownHandler);
                    yield return new WaitForSecondsRealtime(.38f);
                    var tip = panel.parent.Find(AstralOath.Client.Core.NodeLabel.Path("Battle Inspection"));
                    Assert.That(tip.gameObject.activeInHierarchy, Is.True);
                    Capture("ChooserSkill");
                    ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.pointerUpHandler);
                    Assert.That(pointer.eligibleForClick, Is.False);
                    yield return new WaitForSecondsRealtime(.35f);
                    Assert.That(tip.gameObject.activeInHierarchy, Is.False);
                    Assert.That(panel.gameObject.activeInHierarchy, Is.True);
                    var inner=Hit(RectTransformUtility.WorldToScreenPoint(render.Camera,panel.TransformPoint(new Vector3(-510,300,0))));
                    Assert.AreEqual("Frame",inner.name);
                    Tap(inner);
                    Assert.IsTrue(panel.gameObject.activeInHierarchy);
                    // 名单内起拖，在遮罩上松手，滚动结束不应算成遮罩的一次点击。
                    var roster=panel.Find("Candidates").GetComponent<ScrollRect>();
                    pointer.position=RectTransformUtility.WorldToScreenPoint(render.Camera,roster.transform.position);
                    pointer.pressPosition=pointer.position;
                    ExecuteEvents.Execute(roster.gameObject,pointer,ExecuteEvents.beginDragHandler);
                    pointer.position=edge;
                    ExecuteEvents.Execute(roster.gameObject,pointer,ExecuteEvents.dragHandler);
                    ExecuteEvents.Execute(roster.gameObject,pointer,ExecuteEvents.endDragHandler);
                    Assert.IsTrue(panel.gameObject.activeInHierarchy);
                    Tap(Find("GroupToggle").gameObject);
                    yield return page.WaitForBanner();
                    Assert.IsTrue(Find("Pairc5071").transform.Find("Picked").gameObject.activeSelf);
                    foreach(var (key,layer) in new[]{("Filter","Filters"),("Help","Rules")})
                    {
                        Tap(Find(key).gameObject);
                        yield return page.WaitForBanner();
                        Assert.IsTrue(panel.Find(layer).gameObject.activeSelf);
                        Tap(Hit(edge));
                        yield return page.WaitForBanner();
                        Assert.IsTrue(panel.gameObject.activeInHierarchy);
                        Assert.IsFalse(panel.Find(layer).gameObject.activeSelf,layer);
                    }
                }
                var mask=Hit(edge);
                Assert.AreEqual("Mask",mask.name);
                Tap(mask);
                yield return page.WaitForBanner();
                Assert.IsFalse(panel && panel.gameObject.activeInHierarchy,edge.ToString());
                Assert.IsEmpty(group.heroIds);
                Assert.AreEqual(0,draws);
                yield return null;
            }
            Capture("ChooserDismissed");
        }

        // 无参数。返回 IEnumerator，先按本期八组名单核对两种视角，再用四行名单验证切换与底栏撤销。
        [UnityTest, Timeout(45000)]
        public IEnumerator ConfiguredPairsKeepScrollAndPreview()
        {
            using var render = new AnchorRenderScope(new Vector2Int(1920,1080));
            var group = ConfiguredGroup();
            var pool = new SummonBanner { id="group", payment="bookmarks", bookmarksPerDraw=5,
                revision="v1", endUtc=group.drawEndUtc, entries=Array.Empty<SummonEntry>(), group=group };
            using var page = new Page(state=>{
                state.serverTimeUtc="2026-12-24T03:00:00Z";
                state.banners=state.banners.Append(pool).ToArray();
            },render,SummonClarityTests.Chinese());

            // name 为节点名，返回当前可见的唯一 GameButton。
            GameButton Find(string name)=>page.canvas.GetComponentsInChildren<GameButton>().Single(b=>b.name==name);
            yield return null;
            page.map.Require<GameButton>("iseria").onClick.Invoke();
            yield return page.WaitForBanner();
            Find("GroupChoose").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            var panel=Find("GroupToggle").transform.parent;
            var roster=panel.Find("Candidates/Roster");
            Assert.AreEqual(8,roster.childCount);
            foreach(var pair in group.candidates)
                Assert.AreEqual(pair.limited,Find("Pair"+pair.heroId).transform.Find("LimitedFlag")!=null,pair.heroId);
            var output=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            foreach(bool artifact in new[]{false,true})
            {
                if(artifact)
                {
                    Find("GroupArtifacts").onClick.Invoke();
                    yield return page.WaitForBanner();
                }
                var slot=Find("Pairc1019").transform;
                slot.GetComponent<GameButton>().onClick.Invoke();
                yield return page.WaitForBanner();
                Assert.AreEqual(artifact,slot.Find("Artifact").localScale.x>slot.Find("Face").localScale.x);
                var portrait=panel.Find("ArtClip/Portrait").GetComponent<RawImage>();
                double until=Time.realtimeSinceStartupAsDouble+8;
                while ((!portrait.enabled || !portrait.texture) && Time.realtimeSinceStartupAsDouble<until) yield return null;
                Assert.IsTrue(portrait.enabled && portrait.texture,"预览未就绪");
                yield return new WaitForSecondsRealtime(.25f);
                if(!string.IsNullOrEmpty(output))
                {
                    render.Layer();
                    Canvas.ForceUpdateCanvases();
                    var frame=new AnchorRenderScope.Frame { state=artifact?"GroupConfiguredArtifact":"GroupConfiguredHero",
                        crop=new Rect(0,0,1920,1080) };
                    render.Capture(frame,output,null);
                }
            }
            Find("GroupClose").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;

            // 仅在客户端测试中复用已有神器，补足第四行以产生滚动范围，不作为真实配对提交。
            group.candidates=group.candidates.Concat(new[]
            {
                new GroupCandidate { heroId="c1066", artifactId="efw01" },
                new GroupCandidate { heroId="c1089", artifactId="efk02" },
                new GroupCandidate { heroId="c1040", artifactId="efr01" },
                new GroupCandidate { heroId="c1105", artifactId="efm01" }
            }).ToArray();
            Find("GroupChoose").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            panel=Find("GroupToggle").transform.parent;
            var scroll=panel.Find("Candidates").GetComponent<ScrollRect>();
            Assert.AreEqual(12,scroll.content.childCount);
            if (!string.IsNullOrEmpty(output))
            {
                render.Layer();
                Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame{state="GroupScrollable",crop=new Rect(0,0,1920,1080)},output,null);
            }
            Assert.Greater(scroll.content.rect.height,scroll.viewport.rect.height);
            Find("Pairc5071").onClick.Invoke();
            yield return page.WaitForBanner();
            Find("GroupToggle").onClick.Invoke();
            yield return page.WaitForBanner();
            Find("Pairc1019").onClick.Invoke();
            yield return page.WaitForBanner();
            var nameLabel=panel.Find("Name").GetComponent<GameText>();
            string preview=nameLabel.text;
            Assert.IsNotEmpty(preview);
            Canvas.ForceUpdateCanvases();
            scroll.StopMovement();
            scroll.verticalNormalizedPosition=.30f;
            yield return null;
            float top=scroll.content.anchoredPosition.y;
            Assert.That(scroll.verticalNormalizedPosition,Is.EqualTo(.30f).Within(.01f));
            Find("GroupArtifacts").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            float byArtifact=scroll.content.anchoredPosition.y;
            Find("GroupHeroes").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            float byHero=scroll.content.anchoredPosition.y;
            Find("Removec5071").onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.IsFalse(Find("Pairc5071").transform.Find("Picked").gameObject.activeSelf);
            Assert.AreEqual(preview,nameLabel.text,"从底栏移除其他组合不应切换预览");
            Assert.AreEqual(top,byArtifact,.5f,"切换神器视角后滚动偏移应保留");
            Assert.AreEqual(top,byHero,.5f,"切回英雄视角后滚动偏移应保留");
        }

        // 绑定真实预制和模拟的未开池、选定及锁定快照，验证入口、三席限制和商店。无参数，返回 IEnumerator 供逐帧运行。
        [UnityTest]
        public IEnumerator ChooseThreeAndLockAfterFirstReceipt()
        {
            using var render = new AnchorRenderScope(new Vector2Int(1920,1080));
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var pool = JsonUtility.FromJson<SummonBanner>(@"{ 'id':'group','revision':'v1','payment':'bookmarks','bookmarksPerDraw':5,
                'endUtc':'2027-01-14T00:00:00Z','entries':[], 'group':{'candidates':[
                {'heroId':'c5071','artifactId':'efr01','limited':true},{'heroId':'c1076','artifactId':'efh01','limited':true},
                {'heroId':'c5050','artifactId':'efm01','limited':true},{'heroId':'c1024','artifactId':'efr02','limited':true},
                {'heroId':'c1066','artifactId':'efw01','limited':true},{'heroId':'c1027','artifactId':'efk02','limited':true},
                {'heroId':'c1023','artifactId':'efa07'},{'heroId':'c1007','artifactId':'efa01'}],
                'heroIds':[],'offers':[],'drawEndUtc':'2027-01-14T00:00:00Z'}}".Replace('\'', '"'));
            using var page = new Page(state => {
                state.serverTimeUtc = "2026-12-24T03:00:00Z";
                state.bookmarks=155;
                state.banners=state.banners.Append(pool).ToArray();
            },render,SummonClarityTests.Chinese());
            // 按节点名定位按钮。string name 为节点名，返回 Button，隐藏或已销毁时为空。
            Button Find(string name) => page.canvas.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.name==name);
            // 捕获当前界面。string name 为状态名，返回 void，仅写入测试工作目录。
            void Capture(string name)
            {
                var output=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
                if(string.IsNullOrEmpty(output)) return;
                render.Layer(); Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame {state=name,crop=new Rect(0,0,1920,1080)},output,null);
            }
            yield return null;
            var tab=page.map.Require<GameButton>("iseria");
            Assert.IsTrue(tab.isActiveAndEnabled,"未选人也必须有三合一入口");
            tab.onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.IsFalse(page.map.Require<GameButton>("single").interactable);
            Capture("GroupReady");
            Find("GroupChoose").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            Assert.IsFalse(Find("GroupConfirm").interactable);
            Capture("EmptyGroup");
            Find("GroupArtifacts").onClick.Invoke();
            yield return page.WaitForBanner();
            Find("Pairc1066").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return new WaitForSecondsRealtime(.25f);
            Capture("GroupByArtifact");
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR")))
            {
                yield return new WaitForSecondsRealtime(2.58f);
                Capture("GroupIdle");
            }
            var panel=Find("GroupToggle").transform.parent;
            var frame=(RectTransform)panel.Find("Frame");
            Assert.AreEqual("ChoiceBackdrop",panel.Find("ArtClip/Background").GetComponent<Image>().sprite.name);
            Assert.IsTrue(panel.Find("ContentTag").gameObject.activeInHierarchy);
            Assert.AreEqual("ExpeditionTag",panel.Find("ContentTag/Icon").GetComponent<Image>().sprite.name);
            var previewOnly=Find("Pairc1066").transform.Find("Selection").gameObject.activeSelf;
            var firstPair=Find("Pairc5071").transform;
            Assert.IsNotNull(firstPair.Find("Face").GetComponent<BindingMap>());
            Assert.IsNotNull(firstPair.Find("Artifact").GetComponent<BindingMap>());
            var originalFace=firstPair.Find("Face").GetComponent<BindingMap>().Require<Image>("face").color;
            var originalRelic=firstPair.Find("Artifact").GetComponent<BindingMap>().Require<Image>("icon").color;
            var flag=firstPair.Find("LimitedFlag");
            var originalRibbon=flag.GetComponent<Image>().color;
            var ribbon=flag.GetComponent<Image>().sprite;
            Assert.AreEqual("GachaTitleFlag",ribbon.name);
            var silk=flag.Find("Silk").GetComponent<RawImage>().uvRect;
            var bounds=UnityEngine.Sprites.DataUtility.GetOuterUV(ribbon);
            var padding=UnityEngine.Sprites.DataUtility.GetPadding(ribbon);
            float sourceWidth=ribbon.rect.width-padding.x-padding.z;
            float start=padding.x+(silk.xMin-bounds.x)*sourceWidth/(bounds.z-bounds.x);
            float end=padding.x+(silk.xMax-bounds.x)*sourceWidth/(bounds.z-bounds.x);
            Assert.That(start,Is.InRange(82f,100f),"缎带取样必须落在图集内无字的紫色区域");
            Assert.That(end,Is.InRange(95f,106f));
            var footer=Find("GroupConfirm").transform.parent;
            Assert.AreEqual("PairSlot",footer.Find("Slot/Empty").GetComponent<Image>().sprite.name);
            Find("GroupHeroes").onClick.Invoke();
            yield return page.WaitForBanner();
            foreach(string id in new[]{"c5071","c1076","c5050"})
            {
                Find("Pair"+id).onClick.Invoke();
                yield return page.WaitForBanner();
                if(id=="c5050") Capture("PairInspect");
                Find("GroupToggle").onClick.Invoke();
                yield return page.WaitForBanner();
            }
            Assert.IsTrue(Find("GroupConfirm").interactable);
            Capture("GroupSelect");
            Assert.AreEqual(new Vector2(1140,650),frame.sizeDelta);
            var hovered=Find("Pairc5050").transform;
            var showFrame=hovered.Find("Selection").gameObject.activeSelf;
            var face=hovered.Find("Face").GetComponent<BindingMap>().Require<Image>("face");
            var relic=hovered.Find("Artifact").GetComponent<BindingMap>().Require<Image>("icon");
            var flagImage=hovered.Find("LimitedFlag").GetComponent<Image>();
            var dimmed=face.color.r<.46f && relic.color.r<.46f && flagImage.color.r<.46f;
            var bright=hovered.Find("Picked/Tick").GetComponent<Image>().color.g>.85f;
            var noPlate=!hovered.Find("Picked").GetComponent<Image>();
            Find("GroupToggle").onClick.Invoke();
            yield return page.WaitForBanner();
            Capture("PairUnset");
            Assert.AreEqual(originalFace,face.color);
            Assert.AreEqual(originalRelic,relic.color);
            Assert.AreEqual(originalRibbon,flagImage.color);
            Assert.IsFalse(hovered.Find("Picked").gameObject.activeSelf);
            var stillFocused=hovered.Find("Selection").gameObject.activeSelf;
            Find("GroupToggle").onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.IsTrue(Find("Pairc5050").transform.Find("Selection").gameObject.activeSelf);
            Assert.IsFalse(footer.Find("Slot/Empty").gameObject.activeSelf);
            Assert.IsFalse(panel.Find("ContentTag").gameObject.activeSelf);
            Assert.IsTrue(firstPair.Find("Picked").gameObject.activeInHierarchy);
            var bottom=Find("Removec5071").transform;
            Assert.AreEqual(originalRibbon,bottom.Find("LimitedFlag").GetComponent<Image>().color);
            Assert.AreEqual(originalFace,bottom.Find("Face").GetComponent<BindingMap>().Require<Image>("face").color);
            Assert.AreEqual(originalRelic,bottom.Find("Artifact").GetComponent<BindingMap>().Require<Image>("icon").color);
            Find("GroupArtifacts").onClick.Invoke();
            yield return page.WaitForBanner();
            Capture("PairArtifacts");
            Assert.IsTrue(hovered.Find("Selection").gameObject.activeSelf);
            Assert.IsTrue(hovered.Find("Picked").gameObject.activeSelf);
            Assert.Less(flagImage.color.r,.46f);
            Find("GroupHeroes").onClick.Invoke();
            yield return page.WaitForBanner();
            Find("Pairc1024").onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.IsFalse(Find("GroupToggle").interactable);
            Assert.IsTrue(Find("GroupConfirm").interactable);
            Capture("PairFull");
            var actionLabel=Find("GroupToggle").transform.Find("Action").GetComponent<Graphic>();
            Assert.Greater((actionLabel.color*actionLabel.canvasRenderer.GetColor()).r,.76f,
                "满员灰蓝按钮上的字不应被再次压暗");
            Assert.IsTrue(previewOnly && stillFocused && showFrame,"未满、已选及解除后，当前预览始终保留亮框");
            Assert.IsTrue(dimmed && bright && noPlate,"仅压暗组合图和缎带，保留明亮勾选标记，不能叠加方形按钮底");
            Assert.IsFalse(hovered.Find("Selection").gameObject.activeSelf);
            Assert.IsTrue(hovered.Find("Picked").gameObject.activeSelf);
            Assert.IsTrue(Find("Pairc1024").transform.Find("Selection").gameObject.activeSelf);
            Assert.IsFalse(Find("Pairc1024").transform.Find("Picked").gameObject.activeSelf);
            Find("Removec1076").onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.IsNull(Find("Removec1076"));
            Assert.IsNotNull(Find("Removec5050"));
            Assert.IsTrue(Find("GroupToggle").interactable);
            Assert.IsFalse(Find("GroupConfirm").interactable);
            Assert.That(Find("GroupToggle").transform.parent.Find("Imprint"),Is.Not.Null);
            Find("GroupClose").onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.IsFalse(page.map.Require<GameButton>("single").interactable);

            // 用登录快照恢复三人，确认按钮仍可改选。首次成功回执才开启商店并停止改选。
            pool.group.heroIds=new[]{"c5071","c1076","c5050"};
            pool.revision="v2";
            var binder=typeof(SummonWindowBinder);
            binder.GetMethod("RenderMain",flags).Invoke(page.binder,null);
            yield return new WaitForSecondsRealtime(.42f);
            Assert.IsNotNull(Find("GroupChoose"));
            var single=page.map.Require<GameButton>("single");
            Assert.IsTrue(single.interactable);
            Capture("GroupTrio");
            var ten=page.map.Require<GameButton>("ten");
            var cancel=page.map.Require<GameButton>("confirmNo");
            var prompt=page.map.Require<GameText>("confirmPrompt");
            var sheet=page.map.Require<GameObject>("confirmHeroRow").transform.parent;
            ten.onClick.Invoke();
            yield return page.WaitForBanner();
            Capture("GroupFirstTen");
            Assert.AreEqual("10次召唤",page.map.Require<GameText>("confirmTitle").text);
            Assert.AreEqual("要用圣约书签进行10次召唤吗？",prompt.text);
            var warning=sheet.Find("TargetWarning")?.GetComponent<GameText>();
            Assert.IsTrue(warning && warning.isActiveAndEnabled);
            Assert.AreEqual("进行召唤后，无法变更几率UP目标。",warning.text);
            Assert.Greater(warning.color.r,warning.color.g*1.5f);
            Assert.Less(warning.transform.position.y,prompt.transform.position.y);
            Assert.Greater(warning.transform.position.y,page.map.Require<Image>("confirmCoin").transform.position.y);
            Assert.AreEqual("50",page.map.Require<GameText>("confirmCost").text);
            StringAssert.Contains("155",page.map.Require<GameText>("confirmBody").text);
            var details=Find("GroupDetails");
            Assert.IsNotNull(details);
            details.onClick.Invoke();
            yield return page.WaitForBanner();
            var info=page.map.Require<GameObject>("infoPanel");
            Assert.IsTrue(info.activeInHierarchy);
            Assert.IsTrue(page.map.Require<GameObject>("infoNotes").activeInHierarchy);
            page.map.Require<GameButton>("infoClose").onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.IsFalse(info.activeSelf);
            Assert.IsTrue(warning.isActiveAndEnabled && cancel.isActiveAndEnabled);
            Assert.AreEqual("要用圣约书签进行10次召唤吗？",prompt.text);
            Assert.IsFalse(pool.group.locked);
            cancel.onClick.Invoke();
            yield return page.WaitForBanner();
            // 神秘召唤在下次点选目标时会直接克隆确认框，隐藏父级后仍须清理子节点本身。
            Assert.IsFalse(warning.gameObject.activeSelf);
            Assert.IsFalse(details.transform.parent.gameObject.activeSelf);
            Assert.AreEqual(Vector2.zero,prompt.rectTransform.anchoredPosition);
            Assert.IsFalse(pool.group.locked);
            Assert.IsNotNull(Find("GroupChoose"));
            single.onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.IsTrue(warning.isActiveAndEnabled);
            Assert.AreEqual("要用圣约书签进行召唤吗？",prompt.text);
            Assert.AreEqual("5",page.map.Require<GameText>("confirmCost").text);
            cancel.onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.IsFalse(pool.group.locked);
            var locked=JsonUtility.FromJson<SummonGroup>(JsonUtility.ToJson(pool.group));
            locked.locked=true;
            locked.coins=273;
            locked.powder=321;
            locked.drawEndUtc="2027-01-07T03:00:00Z";
            locked.shopEndUtc="2027-01-14T03:00:00Z";
            locked.offers=locked.heroIds.Select(h=>new GroupOffer{id=h,kind="hero",templateId=h,price=120,currency="coins",quantity=1})
                .Concat(locked.candidates.Take(3).Select(p=>new GroupOffer{id=p.artifactId,kind="artifact",templateId=p.artifactId,
                    price=100,currency="coins",limit=1,quantity=1}))
                .Append(new GroupOffer{id="powder:efr01",kind="artifact",templateId="efr01",price=240,currency="powder",quantity=1,limit=1}).ToArray();
            var receipt=new SummonReceipt{bannerId="group",revision="v2",payment="bookmarks",count=1,cost=5,bookmarks=150,group=locked,
                results=new[]{new SummonReward{position=1,kind="hero",stars=5,templateId="c5071"}}};
            // 目标编号未变但没有锁定的回执不能当作首抽成功，也不能抹掉原来的改选入口。
            receipt.group=pool.group;
            var invalid=(System.Threading.Tasks.Task)binder.GetMethod("ShowReceipt",flags)
                .Invoke(page.binder,new object[]{receipt,page.scope.Token,false});
            Assert.Throws<System.IO.IOException>(()=>invalid.GetAwaiter().GetResult());
            Assert.False(pool.group.locked);
            Assert.IsNotNull(Find("GroupChoose"));
            receipt.group=locked;
            var reveal=(System.Threading.Tasks.Task)binder.GetMethod("ShowReceipt",flags).Invoke(page.binder,new object[]{receipt,page.scope.Token,false});
            page.map.Require<GameButton>("skip").onClick.Invoke();
            while(!reveal.IsCompleted) yield return null;
            reveal.GetAwaiter().GetResult();
            Capture("GroupResult");
            var balance=page.map.Require<GameButton>("resultAgain").transform.Find("GroupContinuation/Coins");
            Assert.IsNotNull(balance);
            Assert.AreEqual("273", balance.GetComponent<GameText>().text);
            page.map.Require<GameButton>("resultClose").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return new WaitForSecondsRealtime(.36f);
            Assert.IsNull(Find("GroupChoose"));
            var stage=page.canvas.GetComponentsInChildren<RectTransform>().Single(rt=>rt.name=="GroupStage");
            Assert.AreEqual(stage.Find("Slice0/Portrait").localPosition.y,stage.Find("Slice1/Portrait").localPosition.y);
            Assert.AreEqual(stage.Find("PairInfo1").localPosition.y,stage.Find("PairInfo2").localPosition.y);
            Assert.IsFalse(stage.Find("PairInfo0/New").gameObject.activeSelf,"获得的目标英雄应立刻移除未获得标记");
            Capture("GroupAfterFirst");
            Assert.AreEqual(273,pool.group.coins);
            Assert.IsTrue(pool.group.locked);
            ten.onClick.Invoke();
            yield return page.WaitForBanner();
            Capture("GroupLockedTen");
            Assert.IsFalse(warning.isActiveAndEnabled);
            Assert.AreEqual("要用圣约书签进行10次召唤吗？",prompt.text);
            StringAssert.Contains("150",page.map.Require<GameText>("confirmBody").text);
            cancel.onClick.Invoke();
            yield return page.WaitForBanner();
            Find("GroupShopButton").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return new WaitForSecondsRealtime(.25f);
            Capture("GroupShop");
            Find("Buy").onClick.Invoke();
            yield return page.WaitForBanner();
            Find("More").onClick.Invoke();
            yield return page.WaitForBanner();
            Capture("GroupBuy");
            Assert.IsFalse(Find("More").interactable);
            Find("Cancel").onClick.Invoke();
            yield return page.WaitForBanner();
            Find("SwitchCurrency").onClick.Invoke();
            yield return page.WaitForBanner();
            Capture("GroupPowder");
            var shop=Find("SwitchCurrency").transform.parent;
            shop.parent.Find("Mask").GetComponent<GameButton>().onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.IsFalse(shop && shop.gameObject.activeInHierarchy);
            var times=(System.Collections.Generic.Dictionary<string,double>)binder.GetField("bannerDeadlines",flags).GetValue(page.binder);
            times[pool.id]=Time.realtimeSinceStartupAsDouble-1;
            binder.GetMethod("RenderMain",flags).Invoke(page.binder,null);
            Assert.IsTrue(pool.group.shopOnly);
            Assert.IsFalse(single.interactable);
            Assert.IsFalse(pool.group.offers.Any(o=>o.currency=="powder"));
            Assert.IsNotNull(Find("GroupShopButton"));
            page.map.Require<GameButton>("covenant").onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.IsTrue(single.interactable);
            Assert.IsNull(Find("GroupShopButton"));
        }
    }
}
#endif
