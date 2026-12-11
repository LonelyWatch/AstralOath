#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Assets = global::AstralOath.Editor.NameAssetDb;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Synthetic contribution values; actual production prefab, transition assets, columns and public entry.
    public sealed class PartyStatAnimTests
    {
        GameObject host;
        IDisposable opened;
        [UnityTest] public IEnumerator PartyStatisticsOpenFromZeroAndUnfoldInDisplayOrder()
        {
            Open(() => { });
            var map=Map();var columns=Columns(map);var alpha=columns.Select(c=>c.GetComponent<CanvasGroup>()).ToArray();
            Assert.That(alpha.All(c=>c.alpha==0),Is.True,"The public party-only entry must run the same column entrance as the result details button.");
            Assert.That(columns.All(c=>c.Require<RectTransform>("bar0").rect.width==0),Is.True,"Contribution bars start at zero.");
            bool staggered=false,partial=false;double start=Time.realtimeSinceStartupAsDouble;
            while(Time.realtimeSinceStartupAsDouble-start<.75)
            {
                float first=columns[0].Require<RectTransform>("bar0").rect.width;
                partial|=first>0&&first<412.49f;
                staggered|=alpha[0].alpha>0&&alpha[3].alpha==0;
                if(alpha.All(c=>c.alpha==1)&&first>=412.49f)break;
                yield return null;
            }
            Assert.That(partial,Is.True,"Bars visibly grow between their endpoints.");
            Assert.That(staggered,Is.True,"The original stagger must remain visible between first and last columns.");
            Assert.That(alpha.All(c=>c.alpha==1),Is.True,"The four columns settle in roughly half a second.");
            Assert.That(columns[0].Require<RectTransform>("bar0").rect.width,Is.EqualTo(412.5f).Within(.05f),"The synthetic strongest contributor uses the actual shared bar scale.");
            Assert.That(map.Require<GameObject>("statistics").GetComponent<CanvasGroup>().alpha,Is.EqualTo(1).Within(.001f));
        }
        [UnityTest] public IEnumerator ClosingDuringEntranceCancelsPendingFramesAndLeavesNoStatistics()
        {
            int closes=0;Open(()=>{closes++;opened?.Dispose();opened=null;});
            var map=Map();var statistics=map.Require<GameObject>("statistics");
            Assert.That(Columns(map).All(c=>c.GetComponent<CanvasGroup>().alpha==0),Is.True,"Lifecycle is tested during the real party entrance, not an already settled panel.");
            yield return new WaitForSecondsRealtime(.12f);
            map.Require<GameButton>("close").onClick.Invoke();
            Assert.That(closes,Is.EqualTo(1));
            yield return null;yield return new WaitForSecondsRealtime(.65f);
            Assert.That(!statistics,Is.True,"Disposed animation must not reactivate or retain the old statistics view.");
            Assert.That(host.GetComponentsInChildren<BindingMap>(true).Any(m=>m.name=="BattleResult"),Is.False);
            LogAssert.NoUnexpectedReceived();
        }
        [UnityTest] public IEnumerator FourPartyColumnsUseTheOriginalFullPanelPitchWithoutChangingTheEightColumnSource()
        {
            var source=Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleResult.prefab").GetComponent<BindingMap>();
            float sourcePitch=((RectTransform)source.Require<BindingMap>("unit1").transform).anchoredPosition.x-
                ((RectTransform)source.Require<BindingMap>("unit0").transform).anchoredPosition.x;
            Assert.That(sourcePitch,Is.EqualTo(165).Within(.01f),"The existing eight-column Arena source remains untouched.");
            Open(()=>{});yield return new WaitForSecondsRealtime(.75f);
            var columns=Columns(Map());var points=columns.Select(c=>((RectTransform)c.transform).anchoredPosition.x).ToArray();
            for(int i=1;i<points.Length;i++)Assert.That(points[i]-points[i-1],Is.EqualTo(sourcePitch*2).Within(.01f),
                "Four-party source/result_stat.csb uses the full panel: stable 13:53.5–13:56 reference pitch is 220 at 1280, or 330 at the 1920 design size.");
            Assert.That(points.Sum(),Is.EqualTo(0).Within(.01f),"The party remains centered in the existing statistics panel.");
            var sourceAfter=Enumerable.Range(0,4).Select(i=>((RectTransform)source.Require<BindingMap>("unit"+i).transform).anchoredPosition.x).ToArray();
            Assert.That(sourceAfter[1]-sourceAfter[0],Is.EqualTo(sourcePitch).Within(.01f),"Instance profiling must not mutate the shared prefab or the eight-column mode.");
        }
        void Open(Action close)
        {
            host=new GameObject("PartyStatFixture",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            var assets=Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            Assert.That(assets&&Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleResult.prefab"),Is.True,"Actual result assets are required; no test prefab substitute.");
            string[] ids={"c1001","c1005","c1007","c1010"};
            var faces=ids.ToDictionary(id=>id+"_s",id=>global::AstralOath.Editor.TestCharacterArt.Thumb(id));
            Assert.That(faces.Values.All(face=>face),Is.True,"The production source portraits must be present.");
            var units=ids.Select((id,i)=>BattlePresentationWire.Unit("fixture"+i,new BattleCatalogData.HeroRow{id=id,nameKey=id},20,BattleElement.Fire,new BattleSlot(BattleSide.Ally,i+1),
                new BattleUnitForm("normal",id,Array.Empty<string>()),new BattleStats(100,1000,100,100),1000,0,new Dictionary<string,int>(),Array.Empty<BattleStatusSnapshot>(),0,0,0,false,false,
                new BattleContribution(1200-i*300,200,100,1,2,0,0,0))).ToArray();
            var snapshot=BattlePresentationWire.Snapshot("PartyStatDisplayFixture",1,1,1,10,"fixture0",BattleOutcome.AllyVictory,0,0,units);
            opened=BattlePartyStats.Open(host.transform,assets,snapshot,faces,close);
        }
        BindingMap Map()=>host.GetComponentsInChildren<BindingMap>(true).Single(m=>m.name=="BattleResult");
        static BindingMap[] Columns(BindingMap map)=>Enumerable.Range(0,4).Select(i=>map.Require<BindingMap>("unit"+i)).ToArray();
        [UnityTearDown] public IEnumerator Cleanup()
        {
            opened?.Dispose();opened=null;if(host)Object.Destroy(host);host=null;yield return null;
        }
    }
}
#endif
