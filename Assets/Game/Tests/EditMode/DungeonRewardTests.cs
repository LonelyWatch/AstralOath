using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    public sealed class DungeonRewardTests
    {
        const string Path="Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReward.prefab";
        [Test]
        public void ActualRewardHasOriginalAccountAndInventoryRegions()
        {
            var map=AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>();
            var account=map.Require<BindingMap>("account");account.Require<Image>("face");account.Require<Image>("progress");account.Require<GameText>("percent");
            map.Require<GameButton>("arrange");map.Require<GameButton>("inventory");map.Require<GameButton>("sell");map.Require<GameObject>("normalActions");map.Require<GameObject>("sellActions");
            for(int i=0;i<4;i++)map.Require<BindingMap>("hero"+i).Require<GameText>("level");
        }
        [UnityTest]
        public IEnumerator MaterialArrangeCannotSellOrInventHeroExperience()
        {
            var root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
            var owner=new BindingScope(default);var map=root.GetComponent<BindingMap>();
            try
            {
                var result=new DungeonRewardDto{battleId="receipt-only",outcome="ally_win",rank=8,accountExperience=3960,
                    items=new[]{new DungeonItemDto{id="gold",quantity=9308}},heroes=new[]{new DungeonRewardHero{hero=new DungeonHeroDto{instanceId="owned",templateId="c1001",name="幻影的泰妮布里雅",level=27,stars=5},experience=null}}};
                int statistics=0;
                var services=new DungeonUiServices{ShowStatistics=(_,__)=>{statistics++;return Task.CompletedTask;}};
                var opening=new DungeonRewardBinder(new DungeonReward(map),new Locale(),services,()=>Task.CompletedTask).OpenAsync(owner,result);
                while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();
                Assert.That(map.Require<BindingMap>("hero0").Require<GameText>("experience").gameObject.activeSelf,Is.False);
                map.Require<GameButton>("arrange").onClick.Invoke();
                Assert.That(map.Require<GameObject>("sellActions").GetComponent<CanvasGroup>().alpha,Is.EqualTo(1));
                Assert.That(map.Require<GameButton>("sell").interactable,Is.False);
                map.Require<GameButton>("arrange").onClick.Invoke();
                Assert.That(map.Require<GameObject>("normalActions").GetComponent<CanvasGroup>().alpha,Is.EqualTo(1));
                map.Require<GameButton>("details").onClick.Invoke();Assert.That(statistics,Is.EqualTo(1),"Cancel must restore a usable existing statistics action.");
                Assert.That(map.Require<BindingMap>("account").Require<GameObject>("progressRoot").activeSelf,Is.False,"Do not invent an account percentage from gained XP alone.");
                var name=map.Require<BindingMap>("hero0").Require<GameText>("name");
                var account=map.Require<BindingMap>("account");
                var prefix=(RectTransform)account.transform.Find("RankPrefix");
                var progress=(RectTransform)account.Require<GameObject>("progressRoot").transform;
                float Left(RectTransform current)=>current.anchoredPosition.x+current.rect.xMin*current.localScale.x;
                Assert.That(name.text,Is.EqualTo("幻影的泰妮布里雅"));
                Assert.That(name.overflowMode,Is.EqualTo(TMPro.TextOverflowModes.Overflow));
                Assert.That(name.rectTransform.localScale.x,Is.LessThan(name.rectTransform.localScale.y));
                Assert.That(name.preferredWidth*name.rectTransform.localScale.x,Is.LessThanOrEqualTo(191f));
                Assert.That(Left(prefix),Is.EqualTo(Left(progress)).Within(1f));
                Assert.That(map.Require<GameText>("rank").rectTransform.anchoredPosition.x-prefix.anchoredPosition.x,Is.EqualTo(74f).Within(1f));
                Assert.That(result.items[0].quantity,Is.EqualTo(9308));LogAssert.NoUnexpectedReceived();
            }
            finally{owner.Dispose();Object.DestroyImmediate(root);}
        }
        // 无参数，返回 IEnumerator。验证混合结算的普通物品走通用格、装备保留角标，整理仅能选择可出售装备。
        [UnityTest]
        public IEnumerator MixedDropsUseSharedQuantityAndOnlyGearCanBeSelected()
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
            var owner = new BindingScope(default);
            var map = root.GetComponent<BindingMap>();
            try
            {
                var result = new DungeonRewardDto { battleId = "mixed", outcome = "ally_win", rank = 8, items = new[]
                {
                    new DungeonItemDto { id = "gold", quantity = 300000 },
                    new DungeonItemDto { id = "equipment", instanceId = "gear", quantity = 1, itemLevel = 85 },
                    new DungeonItemDto { id = "ma_est2e", quantity = 1 },
                    new DungeonItemDto { id = "reforge_crystal", quantity = 4 }
                }};
                var art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
                var services = new DungeonUiServices { RewardIcon = art.Material, RewardFrame = art.FrameForItem,
                    CanSellReward = _ => true, SellRewards = (_, __) => Task.FromResult(true) };
                var opening = new DungeonRewardBinder(new DungeonReward(map), new Locale(), services, () => Task.CompletedTask)
                    .OpenAsync(owner, result);
                while (!opening.IsCompleted) yield return null;
                opening.GetAwaiter().GetResult();
                var rows = map.Require<ScrollRect>("rewardScroll").content.Cast<Transform>()
                    .Where(t => t.gameObject.activeSelf).Select(t => t.GetComponent<BindingMap>()).ToArray();
                Assert.That(rows.Length, Is.EqualTo(4));
                var crystal = rows[3].Require<BindingMap>("item");
                Assert.That(crystal.Require<Image>("icon").sprite, Is.Not.Null.And.SameAs(art.Material("reforge_crystal")));
                Assert.That(crystal.Require<Image>("frame").sprite, Is.Not.Null.And.SameAs(art.Frame("quality5")));
                Assert.That(crystal.Require<GameText>("quantity").text, Is.EqualTo("4"));
                Assert.That(crystal.Require<GameText>("caption").text, Is.Empty);
                Assert.That(rows[0].Require<BindingMap>("item").Require<GameText>("quantity").text, Is.EqualTo("300,000"));
                Assert.That(rows[2].Require<BindingMap>("item").Require<GameText>("quantity").text, Is.EqualTo("1"));
                Assert.That(rows[1].Require<GameText>("level").text, Is.EqualTo("85"));
                Assert.That(rows[1].Require<GameText>("quantity").text, Is.Empty);
                map.Require<GameButton>("arrange").onClick.Invoke();
                Assert.That(rows[0].Require<GameObject>("unsellable").activeSelf, Is.True);
                rows[1].Require<GameButton>("button").onClick.Invoke();
                Assert.That(rows[1].Require<GameObject>("chosen").activeSelf, Is.True);
                Assert.That(rows[2].Require<GameObject>("unsellable").activeSelf, Is.True);
            }
            finally { owner.Dispose(); Object.DestroyImmediate(root); }
        }

        [UnityTest]
        public IEnumerator SaleCancelKeepsSelectionAndOnlyConfirmedAuthorityHidesTheCell()
        {
            var root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Path));var owner=new BindingScope(default);var map=root.GetComponent<BindingMap>();
            try
            {
                int sales=0;bool accepted=false;var item=new DungeonItemDto{id="equipment",instanceId="owned-gear",quantity=1};
                var result=new DungeonRewardDto{battleId="sell-confirm",outcome="ally_win",rank=8,rankExpCurrent=743,rankExpRequired=1000,items=new[]{item}};
                var services=new DungeonUiServices{CanSellReward=row=>row.instanceId=="owned-gear",SellRewards=(items,scope)=>{sales++;Assert.That(items,Is.EqualTo(new[]{item}));return Task.FromResult(accepted);}};
                var opening=new DungeonRewardBinder(new DungeonReward(map),new Locale(),services,()=>Task.CompletedTask).OpenAsync(owner,result);
                while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();
                Assert.That(map.Require<BindingMap>("account").Require<GameText>("percent").text,Is.EqualTo("74.3%"));
                map.Require<GameButton>("arrange").onClick.Invoke();
                var row=map.Require<ScrollRect>("rewardScroll").content.Cast<Transform>().Single(child=>child.gameObject.activeSelf).GetComponent<BindingMap>();
                row.Require<GameButton>("button").onClick.Invoke();Assert.That(map.Require<GameButton>("sell").interactable,Is.True);
                map.Require<GameButton>("sell").onClick.Invoke();yield return null;
                Assert.That(sales,Is.EqualTo(1));Assert.That(row.gameObject.activeSelf,Is.True);Assert.That(row.Require<GameObject>("chosen").activeSelf,Is.True);
                accepted=true;map.Require<GameButton>("sell").onClick.Invoke();yield return null;
                Assert.That(sales,Is.EqualTo(2));Assert.That(row.gameObject.activeSelf,Is.False);
                Assert.That(result.items,Is.EqualTo(new[]{item}),"The persisted receipt is immutable after inventory changes.");Assert.That(item.quantity,Is.EqualTo(1));
                LogAssert.NoUnexpectedReceived();
            }
            finally{owner.Dispose();Object.DestroyImmediate(root);}
        }
        sealed class Locale:ILocaleService
        {
            public string TextLocale=>"zh-CN";public string VoiceLocale=>"ja-JP";public event Action TextChanged{add{}remove{}}
            public void SelectText(string locale){}public void SelectVoice(string locale){}public string Resolve(string key)=>key;
        }
    }
}
