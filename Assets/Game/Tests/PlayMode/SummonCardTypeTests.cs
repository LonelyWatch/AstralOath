#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Summon;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class SummonCardTypeTests
    {
        private static readonly int[] Counts = { 1, 10 };

        // 对真实卡片检查共用字材质、星级描边和职业属性间距。int count 指定单抽或十连，返回 IEnumerator，驱动揭晓与关闭后的逐帧验证。
        [UnityTest, Timeout(60000)]
        public IEnumerator NamesStarsAndElementRemainLegibleAcrossCardTypes([ValueSource(nameof(Counts))] int count)
        {
            using var render = new AnchorRenderScope(new Vector2Int(2608, 1200));
            Material ink;
            using (var page = new SummonClarityTests.Page(state =>
            {
                state.banners[0].bookmarksPerDraw = 5;
                state.banners[0].payment = "bookmarks";
            }, render, SummonClarityTests.Chinese()))
            {
                var receipt = new SummonReceipt
                {
                    bannerId = "covenant", count = count, payment = "bookmarks", cost = 5 * count, bookmarks = 500 - 5 * count,
                    results = Enumerable.Range(1, count).Select(i => new SummonReward
                    {
                        position = i, kind = i == 7 ? "artifact" : "hero", stars = count == 1 || i is 4 or 7 ? 5 : 3,
                        templateId = count == 1 ? "c5071" : i == 7 ? "efr02" : i == 4 ? "c2049" : "c1001"
                    }).ToArray()
                };
                var reveal = (Task)typeof(SummonWindowBinder).GetMethod("ShowReceipt", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(page.binder, new object[] { receipt, page.scope.Token, false });
                page.map.Require<GameButton>("skip").onClick.Invoke();
                while (!reveal.IsCompleted) yield return null;
                reveal.GetAwaiter().GetResult();
                yield return new WaitForSecondsRealtime(.35f);
                render.Layer();
                Canvas.ForceUpdateCanvases();
                var rows = page.map.Require<RectTransform>("resultItems").GetComponentsInChildren<BindingMap>();
                Assert.That(rows, Has.Length.EqualTo(count));
                if (count == 1)
                {
                    var bounds = (RectTransform)rows[0].transform;
                    Assert.That(Mathf.Abs(bounds.anchoredPosition.x), Is.LessThan(bounds.rect.width * .01f));
                    Assert.That(rows[0].Require<GameText>("name").isTextTruncated, Is.False);
                }
                var output = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
                if (!string.IsNullOrEmpty(output))
                    render.Capture(new AnchorRenderScope.Frame
                    {
                        state = count == 1 ? "SingleResultCardInk" : "ResultCardInk", crop = new Rect(0, 0, 2608, 1200)
                    }, output, null);
                ink = rows[0].Require<GameText>("name").fontSharedMaterial;
                Assert.That(ink.IsKeywordEnabled("OUTLINE_ON"), Is.True);
                Assert.That(ink.IsKeywordEnabled("UNDERLAY_ON"), Is.True);
                Assert.That(ink.GetColor("_OutlineColor"), Is.EqualTo(new Color(0,0,0,.64f)));
                Assert.That(ink.GetFloat("_OutlineWidth"), Is.InRange(.11f, .17f));
                Assert.That(ink.GetFloat("_FaceDilate"), Is.GreaterThanOrEqualTo(ink.GetFloat("_OutlineWidth")));
                Assert.That(ink.GetFloat("_UnderlayOffsetY"), Is.LessThan(0f));
                foreach (var row in rows)
                {
                    Assert.That(row.Require<GameText>("name").fontSharedMaterial, Is.SameAs(ink));
                    foreach (string prefix in new[] { "star", "badgeStar" })
                    {
                        for (int i = 0; i < 6; ++i)
                        {
                            var star = row.Require<Image>(prefix + i);
                            if (!star.enabled || !star.gameObject.activeInHierarchy) continue;
                            var outline = star.GetComponent<Outline>();
                            Assert.That(outline && outline.enabled, Is.True);
                            Assert.That(outline.effectColor.a, Is.InRange(.46f,.67f));
                            Assert.That(outline.effectColor.r + outline.effectColor.g + outline.effectColor.b, Is.Zero);
                        }
                    }
                    if(row.Require<GameObject>("artifact").activeSelf)
                    {
                        var emblem=row.Require<Image>("artifactBadge").rectTransform;
                        var lit=Enumerable.Range(0,6).Select(i=>row.Require<Image>("badgeStar"+i))
                            .Where(x=>x.enabled).Select(x=>x.rectTransform).ToArray();
                        float center=lit.Average(star=>emblem.InverseTransformPoint(star.TransformPoint(star.rect.center)).x);
                        Assert.That(center, Is.EqualTo(emblem.rect.center.x).Within(.7f));
                    }
                    var element = row.Require<Image>("element");
                    if (!element.enabled) continue;
                    var role = row.Require<Image>("role").rectTransform;
                    var card = (RectTransform)row.transform;
                    float gap = element.rectTransform.anchoredPosition.x - role.anchoredPosition.x;
                    Assert.That(gap / card.rect.width, Is.InRange(.084f, .096f));
                    Assert.That(element.rectTransform.rect.height / card.rect.height, Is.InRange(.33f, .37f));
                }
            }
            yield return null;
            Assert.That(!ink, Is.True, "关闭窗口应释放共用结果卡字材质");
        }
    }
}
#endif
