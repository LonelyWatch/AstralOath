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
        // 检查选满三席后的左右对称布局与中间改选入口。无参数，返回 IEnumerator，等待预览加载并完成截图和断言。
        [UnityTest]
        public IEnumerator ThreePortraitsFrameTheChosenPairs()
        {
            var pool = new SummonBanner { id="group", payment="bookmarks", bookmarksPerDraw=5,
                revision="v1", endUtc="2027-01-14T00:00:00Z", entries=Array.Empty<SummonEntry>(),
                group=new SummonGroup { drawEndUtc="2027-01-14T00:00:00Z",
                    candidates=new[] {
                        new GroupCandidate { heroId="c5071",artifactId="efr01", limited=true },
                        new GroupCandidate { heroId="c1076",artifactId="efh01", limited=true },
                        new GroupCandidate { heroId="c5050",artifactId="efm01", limited=true }
                    },heroIds=new[]{"c5071","c1076","c5050"}
                }
            };
            using var render = new AnchorRenderScope(new Vector2Int(1920,1080));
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
                render.Capture(new AnchorRenderScope.Frame {state="GroupTrio",crop=new Rect(0,0,1920,1080)},output,null);
            Assert.That(tab.text, Is.EqualTo("自选\n组合召唤"));
            Assert.That(stage.Find("Slice2/Backdrop").GetComponent<Image>().sprite, Is.Not.Null);
            Assert.That(stage.Find("Slice0/Portrait").localPosition.y, Is.EqualTo(stage.Find("Slice2/Portrait").localPosition.y));
            Assert.That(stage.Find("PairInfo0").localPosition.y, Is.EqualTo(stage.Find("PairInfo2").localPosition.y));
            Assert.That(stage.Find("PairInfo1").localPosition.y-stage.Find("PairInfo0").localPosition.y, Is.InRange(84f,92f));
            Assert.That(stage.Find("Clock").localPosition.y, Is.InRange(-254f,-244f));
            Assert.That(stage.Find("GroupChoose").GetComponent<GameButton>().interactable, Is.True);
            Assert.That(stage.Find("GroupChoose").localPosition.y, Is.InRange(-174f,-164f));
            Assert.That(stage.Find("PairInfo0/Role").localPosition.x, Is.LessThan(stage.Find("PairInfo0/Element").localPosition.x));
            Assert.That(stage.GetComponentsInChildren<RawImage>().Count(image=>image.name=="Portrait" && image.texture),Is.EqualTo(3));
        }
    }
}
#endif
