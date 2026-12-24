#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Client.Summon;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Page = AstralOath.Client.Tests.SummonClarityTests.Page;

namespace AstralOath.Client.Tests
{
    public sealed class SummonConversionTests
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        // page 为已打开的召唤界面，cards 为按抽取顺序排列的回执项。返回 RectTransform，指向实际结果列表。
        private static RectTransform Summary(Page page, params SummonReward[] cards)
        {
            var receipt = new SummonReceipt
            {
                results = cards, count = cards.Length, bannerId = "covenant", payment = "bookmarks",
                convertedMaterials = new System.Collections.Generic.Dictionary<string, int> { ["gold"] = 99999 }
            };
            for (int i = 0; i < cards.Length; ++i) cards[i].position = i + 1;
            typeof(SummonWindowBinder).GetField("lastReceipt", Private).SetValue(page.binder, receipt);
            typeof(SummonWindowBinder).GetMethod("ShowSummary", Private).Invoke(page.binder, null);
            return page.map.Require<RectTransform>("resultItems");
        }

        // 无参数，返回 IEnumerator。用不同回执核对勾边、变暗、折算明细、保留卡片及点击详情。
        [UnityTest, Timeout(45000)]
        public IEnumerator ConvertedCardsUseIndividualBenefitsAndRetainTheirDetails()
        {
            using var render = new AnchorRenderScope(new Vector2Int(1920, 1080));
            using var page = new Page(null, render, SummonClarityTests.Chinese());
            var opened = page.ObserveInspections();
            var heroes = JsonConvert.DeserializeObject<SummonReward>(
                @"{'kind':'hero','templateId':'c1001','stars':3,'converted':true,'conversion':{'silverTransmitStones':1,'flowers':4,'flowerId':'ma_elemental_1','gold':800}}");
            var artifact = JsonConvert.DeserializeObject<SummonReward>(
                @"{'kind':'artifact','templateId':'ef302','stars':3,'converted':true,'conversion':{'powder':2,'gold':1200}}");
            var cards = Enumerable.Range(0,10).Select(_ => new SummonReward {kind="hero",templateId="c1001",stars=3}).ToArray();
            cards[0] = heroes;
            cards[1] = artifact;
            var player=(SummonPresentation.Player)typeof(SummonWindowBinder).GetField("player",Private).GetValue(page.binder);
            player.PlaySummary(false);
            var rows = Summary(page, cards);
            var first = rows.GetChild(0);
            var second = rows.GetChild(1);
            var kept = rows.GetChild(2);
            var rim = first.Find("ConversionRim").GetComponent<RawImage>();
            var benefits = first.Find("ConversionBenefits").GetComponent<CanvasGroup>();
            Assert.That(rim.enabled && rim.color.b > rim.color.r, Is.True);
            Assert.That(benefits.alpha, Is.Zero);
            Assert.That(kept.Find("ConversionBenefits"), Is.Null);
            var before = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(before))
            {
                render.Layer();
                Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame { state = "ConversionStart", crop = new Rect(0,0,1920,1080) }, before, null);
            }
            double deadline = Time.realtimeSinceStartupAsDouble + 4;
            while (rim.enabled && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(rim.enabled, Is.False);
            Assert.That(benefits.alpha, Is.EqualTo(1f));
            Assert.That(benefits.GetComponentsInChildren<GameText>().Select(label => label.text),
                Is.EqualTo(new[] { "+1", "+4", "+800" }));
            var sale = second.Find("ConversionBenefits");
            Assert.That(sale.GetComponentsInChildren<GameText>().Select(label => label.text),
                Is.EqualTo(new[] { "+2", "+1200" }));
            var icons = benefits.GetComponentsInChildren<Image>().Concat(sale.GetComponentsInChildren<Image>()).ToArray();
            Assert.That(icons.Length, Is.EqualTo(5));
            Assert.That(icons.All(image => image.sprite && !image.raycastTarget), Is.True);
            Assert.That(icons.Select(image => image.sprite).Distinct().Count(), Is.EqualTo(4));
            var card = first.GetComponent<BindingMap>();
            Assert.That(card.Require<GameText>("name").color.r, Is.InRange(.33f, .37f));
            Assert.That(kept.GetComponent<BindingMap>().Require<GameText>("name").color.r, Is.GreaterThan(.8f));
            var output = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(output))
            {
                render.Layer();
                Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame { state = "Conversions", crop = new Rect(0,0,1920,1080) }, output, null);
            }
            card.Require<GameButton>("button").onClick.Invoke();
            Assert.That(opened, Is.EqualTo(new[] { "c1001" }));
        }

        // 无参数，返回 IEnumerator。单抽显示对应花种，旧回执缺少逐卡明细时不得显示整单总额。
        [UnityTest, Timeout(45000)]
        public IEnumerator SingleConversionAndLegacySummaryStayDistinct()
        {
            using var page = new Page();
            var single = JsonConvert.DeserializeObject<SummonReward>(
                @"{'kind':'hero','templateId':'c1005','stars':4,'converted':true,'conversion':{'silverTransmitStones':10,'flowers':4,'flowerId':'ma_elemental_2','gold':3000}}");
            var row = Summary(page, single).GetChild(0);
            var benefits = row.Find("ConversionBenefits").GetComponent<CanvasGroup>();
            var art = (SummonPresentation)typeof(SummonWindowBinder).GetField("presentation", Private).GetValue(page.binder);
            Assert.That(benefits.GetComponentsInChildren<Image>()[1].sprite, Is.SameAs(art.conversionFlower2));
            var legacy = new SummonReward { kind = "hero", templateId = "c1001", stars = 3, converted = true };
            var rows = Summary(page, legacy);
            yield return null;
            Assert.That(rows.childCount, Is.EqualTo(1));
            Assert.That(rows.GetChild(0).Find("ConversionBenefits"), Is.Null);
        }
    }
}
#endif
