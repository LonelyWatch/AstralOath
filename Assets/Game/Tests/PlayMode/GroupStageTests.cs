#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Summon;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Page = AstralOath.Client.Tests.SummonClarityTests.Page;

namespace AstralOath.Client.Tests
{
    public sealed class GroupStageTests
    {
        private static readonly Vector2Int[] Sizes = { new(1920,1080), new(2464,1200), new(1536,1152) };

        // 参数 size（Vector2Int）是渲染尺寸。返回 IEnumerator，检查三栏共用天空、通用星级、神器入口和首抽锁定布局。
        [UnityTest]
        public IEnumerator ThreePortraitsFrameTheChosenPairs([ValueSource(nameof(Sizes))] Vector2Int size)
        {
            var pool = new SummonBanner { id="group", payment="bookmarks", bookmarksPerDraw=5,
                revision="v1", startUtc="2026-12-22T00:00:00Z", endUtc="2027-01-14T00:00:00Z", entries=Array.Empty<SummonEntry>(),
                group=new SummonGroup { drawEndUtc="2027-01-14T00:00:00Z",
                    candidates=new[] {
                        new GroupCandidate { heroId="c5071",artifactId="efr01", limited=true },
                        new GroupCandidate { heroId="c1076",artifactId="efh01", limited=true },
                        new GroupCandidate { heroId="c5050",artifactId="efm01", limited=true }
                    },heroIds=new[]{"c5071","c1076","c5050"}
                }
            };
            using var render = new AnchorRenderScope(size);
            using var page = new Page(state => {
                state.serverTimeUtc = "2026-12-24T03:00:00Z";
                state.bookmarks = 155;
                state.banners = state.banners.Append(pool).ToArray();
            }, render, SummonClarityTests.Chinese());
            yield return null;
            var tab = page.canvas.GetComponentsInChildren<GameText>().Single(text=>text.name=="GroupTab");
            tab.GetComponentInParent<GameButton>().onClick.Invoke();
            yield return page.WaitForBanner();
            yield return new WaitForSecondsRealtime(.5f);
            var stage = page.canvas.GetComponentsInChildren<RectTransform>().Single(node=>node.name=="GroupStage");
            render.Layer();
            Canvas.ForceUpdateCanvases();
            string output = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(output))
                render.Capture(new AnchorRenderScope.Frame {state="GroupBeforeDraw",crop=new Rect(0,0,size.x,size.y)},output,null);
            Assert.That(tab.text, Is.EqualTo("自选\n组合召唤"));
            var sky = stage.Find("Shore").GetComponent<Image>();
            Assert.AreEqual("GroupBeach",sky.sprite.name);
            var gold = page.map.Require<BindingMap>("moonAvatar").Require<Image>("gold").sprite;
            for (int i=0;i<3;i++)
            {
                var slice=stage.Find("Slice"+i);
                Assert.IsNull(slice.Find("Backdrop"),"每栏都应直接露出共用天空");
                Assert.IsNull(slice.Find("Tint"),"不为每栏额外改变天空颜色");
                Assert.That(sky.transform.GetSiblingIndex(),Is.LessThan(slice.GetSiblingIndex()));
                var info=stage.Find("PairInfo"+i);
                var stars=info.Find("Grade").GetComponentsInChildren<Image>();
                Assert.AreEqual(5,stars.Length);
                Assert.IsTrue(stars.All(star=>star.sprite==gold));
                Assert.IsNotNull(info.Find("Artifact").GetComponentInChildren<BindingMap>());
                Assert.IsTrue(info.Find("Artifact").GetComponent<GameButton>().interactable);
                Assert.AreEqual(TMPro.TextAlignmentOptions.Left,info.Find("HeroName").GetComponent<GameText>().alignment);
            }
            Assert.That(stage.Find("Slice0/Portrait").localPosition.y, Is.EqualTo(stage.Find("Slice2/Portrait").localPosition.y));
            Assert.That(stage.Find("PairInfo0").localPosition.y, Is.EqualTo(stage.Find("PairInfo2").localPosition.y));
            Assert.That(stage.Find("PairInfo1").localPosition.y-stage.Find("PairInfo0").localPosition.y, Is.InRange(84f,92f));
            Assert.That(stage.Find("Clock").localPosition.y, Is.InRange(-254f,-244f));
            var clock=stage.Find("Clock").GetComponent<GameText>();
            var icon=stage.Find("ClockIcon").GetComponent<Image>();
            Assert.That(icon.sprite,Is.Not.Null);
            Assert.That(icon.color,Is.EqualTo(Color.white));
            Assert.That(clock.text,Does.Contain("2026/12/").And.Contain("01/"));
            Assert.Less(icon.rectTransform.anchoredPosition.x,clock.rectTransform.anchoredPosition.x-clock.preferredWidth*.5f);
            Assert.That(stage.Find("GroupChoose").GetComponent<GameButton>().interactable, Is.True);
            Assert.That(stage.Find("GroupChoose").localPosition.y, Is.InRange(-174f,-164f));
            Assert.That(stage.Find("PairInfo0/Role").localPosition.x, Is.LessThan(stage.Find("PairInfo0/Element").localPosition.x));
            Assert.That(stage.GetComponentsInChildren<RawImage>().Count(image=>image.name=="Portrait" && image.texture),Is.EqualTo(3));
            Assert.Greater(stage.Find("Slice1/Portrait").localPosition.y,stage.Find("Slice0/Portrait").localPosition.y);

            // 同一三人组合的首抽回执只改变锁定状态，不能因缓存命中而保留改选行。
            pool.group.locked=true;
            var renderMain=typeof(SummonWindowBinder).GetMethod("RenderMain",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            renderMain.Invoke(page.binder,null);
            yield return null;
            var locked=page.canvas.GetComponentsInChildren<RectTransform>().Single(node=>node.name=="GroupStage");
            Assert.That(locked,Is.SameAs(stage),"锁定排版不应重载三个角色");
            Assert.IsFalse(locked.Find("GroupChoose").gameObject.activeInHierarchy);
            Assert.That(clock.text,Does.Contain("20天").And.Not.Contain("2026/"));
            Assert.That(icon.color.g,Is.GreaterThan(Mathf.Max(icon.color.r,icon.color.b)),"个人倒计时应为绿色");
            Assert.AreEqual(clock.color,icon.color);
            Assert.AreEqual(locked.Find("Slice0/Portrait").localPosition.y,locked.Find("Slice1/Portrait").localPosition.y);
            Assert.AreEqual(locked.Find("PairInfo0").localPosition.y,locked.Find("PairInfo1").localPosition.y);
            render.Layer();
            Canvas.ForceUpdateCanvases();
            if (!string.IsNullOrEmpty(output))
                render.Capture(new AnchorRenderScope.Frame {state="GroupLocked",crop=new Rect(0,0,size.x,size.y)},output,null);
        }
    }
}
#endif
