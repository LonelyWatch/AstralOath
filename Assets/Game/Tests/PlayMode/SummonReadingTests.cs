#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using AstralOath.Client.Home;
using AstralOath.Client.Summon;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class SummonReadingTests
    {
        // label 是预制体文字。返回 void，检查阴影方向与半透明范围，避免给全局字体写入深色描边。
        static void AssertShadow(GameText label)
        {
            var material = label.fontSharedMaterial;
            Assert.True(material.IsKeywordEnabled("UNDERLAY_ON"), label.name);
            Assert.That(material.GetFloat("_UnderlayOffsetY"), Is.LessThan(0f));
            Assert.That(material.GetColor("_UnderlayColor").a, Is.InRange(.34f, .68f));
        }

        // 无参数，返回 void。检查召唤顶栏所有数字共享阴影材质，解绑后恢复原始材质。
        [Test]
        public void WalletBalancesShareShadowAndRestoreOriginal()
        {
            using var page = new SummonClarityTests.Page(choiceOnly: true);
            var labels = new[] { "transmitBalance", "moonBalance", "mysticBalance", "balance", "skyBalance" }
                .Select(key => page.map.Require<GameText>(key)).ToArray();
            var originals = labels.Select(label => label.fontSharedMaterial).ToArray();
            using (var scope = new BindingScope(page.scope.Token))
            {
                var binder = new HeaderItemBinder(scope, () => Task.FromResult<GameObject>(null), key => key);
                binder.BindSummon(page.map, () => page.binder.SharedHeaderItemId);
                for (int i = 0; i < labels.Length; ++i)
                {
                    AssertShadow(labels[i]);
                    Assert.That(labels[i].fontSharedMaterial, Is.Not.SameAs(originals[i]));
                    if (originals[i] == originals[0])
                        Assert.That(labels[i].fontSharedMaterial, Is.SameAs(labels[0].fontSharedMaterial));
                }
            }
            for (int i = 0; i < labels.Length; ++i)
                Assert.That(labels[i].fontSharedMaterial, Is.SameAs(originals[i]));
        }

        // 无参数，返回 IEnumerator。等待长按触发和松手关闭，验证同一资源格切换史诗书签与神秘奖牌后完整刷新通用物品提示。
        [UnityTest, Timeout(30000)]
        public IEnumerator SharedSummonTokenShowsCurrentItemOnHold()
        {
            using var render=new AnchorRenderScope(new Vector2Int(2348,1320));
            var locale=SummonClarityTests.Chinese();
            SummonState snapshot=null;
            using var page=new SummonClarityTests.Page(state=>
            {
                snapshot=state;
                state.banners[0].allowsEpicBookmarks=true;
                state.epicBookmarks=0;
                state.mysticMedals=530;
                state.bookmarks=35;
            },render,locale);
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/ItemTooltip.prefab");
            new HeaderItemBinder(page.scope,()=>Task.FromResult(prefab),locale.Resolve)
                .BindSummon(page.map, () => page.binder.SharedHeaderItemId);
            var token=page.map.Require<GameText>("mysticBalance").transform.parent.GetComponent<BindingMap>();
            var hold=token.Require<GameButton>("button").GetComponent<GameLongPress>();
            var refresh=typeof(SummonWindowBinder).GetMethod("RenderMain",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var output=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            foreach(var (id,quantity) in new[]{("epicBookmarks",0),("mysticMedals",530),("epicBookmarks",15)})
            {
                bool epic=id=="epicBookmarks";
                snapshot.banners[0].allowsEpicBookmarks=epic;
                if(epic)snapshot.epicBookmarks=quantity;
                refresh.Invoke(page.binder,null);
                yield return null;
                var icon=token.Require<Image>("icon").sprite;
                Assert.That(icon==page.map.Require<Image>("epicCoin").sprite,Is.EqualTo(epic));
                // 资源栏已绘制后，更换报价用图源不应改变格子的物品身份。
                if(epic && quantity>0)page.map.Require<Image>("epicCoin").sprite=null;
                var pointer=new PointerEventData(EventSystem.current){pointerId=2,eligibleForClick=true};
                hold.OnPointerDown(pointer);
                yield return new WaitForSecondsRealtime(.25f);
                var tip=page.canvas.transform.GetChild(page.canvas.transform.childCount-1).GetComponent<BindingMap>();
                if(!string.IsNullOrEmpty(output))
                {
                    render.Layer();
                    render.Capture(new AnchorRenderScope.Frame{state="Held"+id+quantity,crop=new Rect(0,0,2348,1320)},output,null);
                }
                Assert.That(tip.Require<GameText>("tooltipName").text,Is.EqualTo(locale.Resolve("shop.rewardName."+id)));
                Assert.That(tip.Require<GameText>("tooltipKind").text,Is.EqualTo(RewardItemText.Kind(id)));
                Assert.That(tip.Require<GameText>("tooltipBody").text,Is.EqualTo(RewardItemText.Description(id)));
                Assert.That(tip.Require<GameText>("tooltipOwned").text,Is.EqualTo("目前持有"+quantity+"个"));
                Assert.That(tip.Require<Image>("tooltipIcon").sprite,Is.SameAs(icon));
                Assert.That(tip.Require<Image>("tooltipItemBackground").sprite,Is.SameAs(ItemFrames.Resolve(tip,id)));
                hold.OnPointerUp(pointer);
                Assert.False(tip.gameObject.activeSelf);
                Assert.False(pointer.eligibleForClick);
            }
        }

        // 无参数，返回 IEnumerator。检查召唤对话框与真实英雄详情，关闭弹板后仍停留在当前卡。
        [UnityTest, Timeout(45000)]
        public IEnumerator HeroRevealUsesSharedInformationAndSoftDialogue()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2348, 1320));
            var locale = SummonClarityTests.Chinese();
            using var page = new SummonClarityTests.Page(null, render, locale, choiceOnly: true);
            HeroInformation panel = null;
            page.binder.OpenInformation = async (hero, id, token) =>
            {
                if (!hero) return;
                var registry = new UIViewRegistry();
                registry.Register<HeroInformation>();
                var assets = new SummonClarityTests.Assets();
                var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                panel = await registry.CreateAsync<HeroInformation>(assets, page.canvas.transform, page.scope);
                token.ThrowIfCancellationRequested();
                new HeroInformationBinder(panel, art.heroes.Single(h => h.id == id),
                    global::AstralOath.Editor.TestCharacterArt.Open(page.scope), locale, page.scope, () => panel.Hide());
            };
            var playback = page.binder.PlayTicketAsync(page.scope,
                new ChoiceBoxReceipt { kind = "hero", templateId = "c2050", stars = 5 }, false);
            var next = page.map.Require<GameButton>("next");
            var deadline = Time.realtimeSinceStartupAsDouble + 35;
            while (!playback.IsCompleted && !next.isActiveAndEnabled && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            Assert.True(page.map.Require<GameObject>("revealSpeech").activeInHierarchy);
            AssertShadow(page.map.Require<GameText>("revealSpeaker"));
            AssertShadow(page.map.Require<GameText>("revealQuote"));
            var output = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(output))
            {
                render.Layer();
                Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame { state = "HeroDialogueInk", crop = new Rect(0, 0, 2348, 1320) }, output, null);
            }
            page.map.Require<GameButton>("revealDismiss").onClick.Invoke();
            page.map.Require<GameButton>("revealDetails").onClick.Invoke();
            yield return null;
            Assert.That(panel, Is.Not.Null);
            var info = panel.Root.GetComponent<BindingMap>();
            Assert.That(info.Require<GameText>("name").text, Is.EqualTo(page.map.Require<GameText>("revealName").text));
            Assert.False(page.map.Require<GameObject>("revealSpeech").activeSelf);
            info.Require<GameButton>("close").onClick.Invoke();
            Assert.False(playback.IsCompleted);
            next.onClick.Invoke();
            while (!playback.IsCompleted && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.True(playback.IsCompleted);
            playback.GetAwaiter().GetResult();
        }
    }
}
#endif
