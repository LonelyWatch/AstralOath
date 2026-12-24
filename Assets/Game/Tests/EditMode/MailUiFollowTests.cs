using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Mail;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class MailUiFollowTests
    {
        static GameObject Clone()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab");
            Assert.That(prefab,Is.Not.Null);return UnityEngine.Object.Instantiate(prefab);
        }
        static MailWindowBinder DisplayOnly(GameObject root,BindingScope scope)
        {
            var view=new MailWindow();
            typeof(UIBaseView).GetMethod("Attach",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,new object[]{root});
            // Isolate existing display methods against their real prefab. This
            // fixture performs no authority requests; end-to-end captures are separate.
            var binder=(MailWindowBinder)FormatterServices.GetUninitializedObject(typeof(MailWindowBinder));
            Set(binder,"view",view);Set(binder,"scope",scope);
            var tooltip=root.GetComponent<BindingMap>().Require<GameObject>("tooltip");
            Set(binder,"itemTooltip",tooltip.GetComponentInChildren<BindingMap>(true));
            return binder;
        }
        static void Set(object target,string key,object value)=>target.GetType().GetField(key,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(target,value);
        static void Call(object target,string key,object value=null)
        {
            var method=target.GetType().GetMethod(key,BindingFlags.Instance|BindingFlags.NonPublic);
            method.Invoke(target,method.GetParameters().Length==0?null:new[]{value});
        }

        // 验证邮件附件和通用领奖列表嵌入同一份物品预制，数量居中且落在图标下沿。
        // 无参数。返回 void，绑定、布局或复用失效时报告断言失败。
        [Test]
        public void AttachmentQuantityIsCenteredLikeTheSourceMailRow()
        {
            var root=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab");
            var notice=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/RewardNotice.prefab");
            var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/RewardItem.prefab");
            var row=root.GetComponent<BindingMap>().Require<GameObject>("row").GetComponent<BindingMap>();
            var tile=row.Require<BindingMap>("rewardItem");
            Assert.That(source,Is.Not.Null);
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(tile.gameObject),Is.SameAs(source));
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(notice.GetComponent<BindingMap>().Require<BindingMap>("itemTemplate").gameObject),Is.SameAs(source));
            var amount=tile.Require<GameText>("quantity");
            var owned=row.GetComponent<MailLayout>().OwnedRects();
            // Transform 实现了 IEnumerable。按 Unity 对象标识比较，避免 NUnit 递归比较空子节点序列。
            Assert.That(owned.Any(rect=>rect==tile.transform),Is.True);
            Assert.That(owned.Any(rect=>rect==amount.rectTransform),Is.False,"邮件行布局不应覆盖共享物品格的数量位置。");
            Assert.That(row.Require<GameText>("quantity"),Is.SameAs(amount));
            Assert.That(amount.alignment,Is.EqualTo(TextAlignmentOptions.Center));
            Assert.That(amount.enableAutoSizing,Is.True);
            Assert.That(amount.rectTransform.anchoredPosition.y,Is.InRange(-61f,-53f));
            Assert.That(tile.Require<UnityEngine.UI.Image>("frame").preserveAspect,Is.True);
        }

        [Test]
        public void SixClaimedRewardsUseTheThreeByTwoSourceGrid()
        {
            var root=Clone();using var scope=new BindingScope(CancellationToken.None);
            try
            {
                var binder=DisplayOnly(root,scope);
                Set(binder,"shownReceipt",new MailClaimReceipt{rewards=Enumerable.Range(0,6).Select(i=>new MailReward{quantity=i+1}).ToArray()});
                Call(binder,"PresentRewards");
                var map=root.GetComponent<BindingMap>();
                var rects=Enumerable.Range(0,6).Select(i=>(RectTransform)map.Require<GameObject>("rewardTile"+i).transform).ToArray();
                Assert.That(rects.Select(rect=>rect.anchoredPosition.x).Distinct().Count(),Is.EqualTo(3));
                Assert.That(rects.Select(rect=>rect.anchoredPosition.y).Distinct().Count(),Is.EqualTo(2));
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }

        [Test]
        public void SixRewardsKeepTheOriginal96UnitArtAndSeparated100UnitRows()
        {
            var root=Clone();using var scope=new BindingScope(CancellationToken.None);
            try
            {
                var binder=DisplayOnly(root,scope);Set(binder,"shownReceipt",new MailClaimReceipt{rewards=Enumerable.Range(0,6).Select(i=>new MailReward{quantity=i+1}).ToArray()});
                Call(binder,"PresentRewards");var map=root.GetComponent<BindingMap>();
                var first=(RectTransform)map.Require<GameObject>("rewardTile0").transform;
                var second=(RectTransform)map.Require<GameObject>("rewardTile1").transform;
                var lower=(RectTransform)map.Require<GameObject>("rewardTile3").transform;
                Assert.That(first.sizeDelta,Is.EqualTo(Vector2.one*144));
                Assert.That(second.anchoredPosition.x-first.anchoredPosition.x,Is.EqualTo(159).Within(.01f));
                Assert.That(first.anchoredPosition.y-lower.anchoredPosition.y,Is.EqualTo(150).Within(.01f));
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }

        [Test]
        public void RewardBannerUsesOriginalFaintLinesAndOriginalTextInk()
        {
            var root=Clone();
            try
            {
                var map=root.GetComponent<BindingMap>();var panel=map.Require<RectTransform>("rewardItems").parent;
                Assert.That(panel.GetComponent<UnityEngine.UI.Image>().material.shader.name,Is.EqualTo("AstralOath/UI/SourceOverlay"));
                Assert.That((Color32)map.Require<GameText>("rewardBody").color,Is.EqualTo(new Color32(180,180,180,255)));
                var close=map.Require<GameText>("rewardCloseLabel");
                Assert.That((Color32)close.color,Is.EqualTo(new Color32(255,255,255,102)));
                Assert.That(close.fontSharedMaterial.GetColor(ShaderUtilities.ID_FaceColor).a,
                    Is.EqualTo(1f).Within(.001f));
                var title=map.Require<GameText>("rewardTitle");
                Assert.That(title.fontSize,Is.EqualTo(50*.63f*1.5f).Within(.01f));
                Assert.That(title.fontSharedMaterial.GetColor(ShaderUtilities.ID_OutlineColor),Is.EqualTo(Color.white));
                foreach(var row in new[]{("Title rule",18f,127), ("Close rule",15f,51)})
                {
                    var line=panel.Find(global::AstralOath.Client.Core.NodeLabel.Path(row.Item1)).GetComponent<UnityEngine.UI.Image>();
                    Assert.That(line.rectTransform.rect.height,Is.EqualTo(row.Item2).Within(.01f));
                    Assert.That(((Color32)line.color).a,Is.EqualTo(row.Item3));
                    Assert.That(line.material.shader.name,Is.EqualTo("AstralOath/UI/SourceOverlay"));
                }
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }

        [Test]
        public void CloseTextKeepsOriginalVertexOpacityWithoutASecondFaceOpacity()
        {
            var root=Clone();
            try
            {
                var close=root.GetComponent<BindingMap>().Require<GameText>("rewardCloseLabel");
                Assert.That((Color32)close.color,Is.EqualTo(new Color32(255,255,255,102)));
                Assert.That(close.fontSharedMaterial.GetColor(ShaderUtilities.ID_FaceColor).a,Is.EqualTo(1f).Within(.001f),
                    "The source alpha belongs to the vertex; applying it again in the SDF face made the actual caption too dark.");
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }

        [Test]
        public void CloseWhiteArrowKeepsOriginalOpacityAndOrdinaryUiComposition()
        {
            var root=Clone();
            try
            {
                var panel=root.GetComponent<BindingMap>().Require<RectTransform>("rewardItems").parent;
                var arrow=panel.Find(global::AstralOath.Client.Core.NodeLabel.Path("Close arrow")).GetComponent<UnityEngine.UI.Image>();
                Assert.That((Color32)arrow.color,Is.EqualTo(new Color32(255,255,255,102)));
                Assert.That(arrow.material.shader.name,Is.EqualTo("UI/Default"),
                    "White controls must not use the source dark-overlay composition intended for backgrounds.");
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }

        [Test]
        public void MailFlagBalanceAndCapFollowTheActualWalletSummary()
        {
            var root=Clone();using var scope=new BindingScope(CancellationToken.None);
            try
            {
                var binder=DisplayOnly(root,scope);var map=root.GetComponent<BindingMap>();
                Call(binder,"OnSummary",new MailSummary{effectiveCount=2,capacity=100,
                    balances=new MailBalances{flags=70,flagCap=5,gold=123,crystals=45}});
                var flags=map.Require<GameText>("flags");
                Assert.That(flags.text,Does.Contain("70"));Assert.That(flags.text,Does.Contain("/5"));
                Call(binder,"OnSummary",new MailSummary{effectiveCount=2,capacity=100,
                    balances=new MailBalances{flags=3,flagCap=7,gold=456,crystals=78}});
                Assert.That(flags.text,Does.Contain("3"));Assert.That(flags.text,Does.Contain("/7"));
                Assert.That(map.Require<GameText>("gold").text,Is.EqualTo("456"));
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
