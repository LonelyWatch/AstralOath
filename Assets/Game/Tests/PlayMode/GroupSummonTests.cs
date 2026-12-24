#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Client.Summon;
using NUnit.Framework;
using UnityEngine;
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

        // 绑定真实预制和模拟的未开池、选定及锁定快照，验证入口、三席限制和商店。无参数，返回 IEnumerator 供逐帧运行。
        [UnityTest]
        public IEnumerator ChooseThreeAndLockAfterFirstReceipt()
        {
            using var render = new AnchorRenderScope(new Vector2Int(1920,1080));
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var pool = JsonUtility.FromJson<SummonBanner>(@"{ 'id':'group','revision':'v1','payment':'bookmarks','bookmarksPerDraw':5,
                'endUtc':'2027-01-14T00:00:00Z','entries':[], 'group':{'candidates':[
                {'heroId':'c5071','artifactId':'efr01','limited':true},{'heroId':'c1076','artifactId':'efh01','limited':true},
                {'heroId':'c5050','artifactId':'efm01','limited':true},{'heroId':'c1024','artifactId':'efr02'},
                {'heroId':'c1019','artifactId':'efw01'},{'heroId':'c1027','artifactId':'efk02'},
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
            Capture("GroupByArtifact");
            Find("GroupHeroes").onClick.Invoke();
            yield return page.WaitForBanner();
            foreach(string id in new[]{"c5071","c1076","c5050"})
            {
                Find("Pair"+id).onClick.Invoke();
                yield return page.WaitForBanner();
                Find("GroupToggle").onClick.Invoke();
                yield return page.WaitForBanner();
            }
            Assert.IsTrue(Find("GroupConfirm").interactable);
            Capture("GroupSelect");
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
            single.onClick.Invoke();
            yield return page.WaitForBanner();
            StringAssert.Contains("首次召唤",page.map.Require<GameText>("confirmPrompt").text);
            page.map.Require<GameButton>("confirmNo").onClick.Invoke();
            yield return page.WaitForBanner();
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
            Assert.AreEqual(273,pool.group.coins);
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
            binder.GetMethod("ShowPanel",flags).Invoke(page.binder,new object[]{null});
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
