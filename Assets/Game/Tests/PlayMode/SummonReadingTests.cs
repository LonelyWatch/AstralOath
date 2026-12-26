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
        // 无参数，返回协程。验证普通双 UP 在切池和换底时始终拥有各自的场景底图，且不改变神秘池图层。
        [UnityTest, Timeout(60000)]
        public IEnumerator OrdinaryPickupTabsKeepTheirOwnBackdrop()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2464, 1200));
            SummonBanner Offer(string id, string hero, string artifact) => new SummonBanner
            {
                id = id, featuredHero = hero, featuredArtifact = artifact, bookmarksPerDraw = 5,
                featuredHeroes = new[] { new SummonFeature { heroId = hero, poster = "hero", skillId = hero + ".s3", background = "forest" } },
                entries = new[] { new SummonEntry { kind = "hero", templateId = hero, stars = 5, featured = true } }
            };
            using var page = new SummonClarityTests.Page(state =>
            {
                state.banners[0].bookmarksPerDraw = 5;
                var mystic = Offer("mystic", "c2049", "efm01");
                mystic.payment = "mystic_medals";
                state.banners = new[] { Offer("politis", "c1112", "efm01"), Offer("charles", "c1027", "efk02"),
                    mystic, state.banners[0] };
            }, render, SummonClarityTests.Chinese());
            var first = page.map.Require<GameButton>("iseria");
            var second = first.transform.parent.GetChild(first.transform.GetSiblingIndex() + 1).GetComponent<GameButton>();
            var third = first.transform.parent.GetChild(first.transform.GetSiblingIndex() + 2).GetComponent<GameButton>();
            var output = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            Image Layer(GameButton tab, int child) => tab.transform.GetChild(1).GetChild(child).GetComponent<Image>();
            void Capture(string name)
            {
                render.Layer();
                Canvas.ForceUpdateCanvases();
                if (!string.IsNullOrEmpty(output))
                    render.Capture(new AnchorRenderScope.Frame { state = name, crop = new Rect(0, 0, 2464, 1200) }, output, null);
            }
            yield return null;
            yield return null;
            Capture("First");
            second.onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            Capture("Second");
            page.map.Require<GameButton>("covenant").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            Capture("BothIdle");
            Assert.That(Layer(third, 0).sprite.name, Is.EqualTo("MoonBanner"));
            foreach (var tab in new[] { first, second })
            {
                Assert.That(Layer(tab, 0).isActiveAndEnabled && Layer(tab, 0).sprite, Is.True,
                    "透明人物图下必须保留独立场景。");
                Assert.That(Layer(tab, 0).raycastTarget, Is.False);
                Assert.That(Layer(tab, 1).sprite, Is.Not.Null);
                Assert.That(Layer(tab, 1).preserveAspect, Is.True);
                Assert.That(Layer(tab, 0).transform.parent.GetComponent<Mask>(), Is.Not.Null);
            }
            Assert.That(Layer(first, 0).sprite, Is.Not.SameAs(Layer(second, 0).sprite));
            // 在两张海报背后切换黑白底，检查实际渲染，避免只检查到存在一张透明底图。
            var backing = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Backdrop probe"), typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            backing.transform.SetParent(first.transform.parent, false);
            backing.transform.SetAsFirstSibling();
            backing.rectTransform.sizeDelta = Vector2.one * 5000f;
            var sample = new Texture2D(128, 60, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                Color32[] Read(GameButton tab, Color color)
                {
                    backing.color = color;
                    render.Layer();
                    Canvas.ForceUpdateCanvases();
                    render.Camera.Render();
                    RenderTexture.active = render.Target;
                    var rect = (RectTransform)tab.transform;
                    var center = RectTransformUtility.WorldToScreenPoint(render.Camera, rect.TransformPoint(rect.rect.center));
                    sample.ReadPixels(new Rect(center.x - 135f, center.y - 30f, 128f, 60f), 0, 0);
                    return sample.GetPixels32();
                }
                foreach (var tab in new[] { first, second })
                    CollectionAssert.AreEqual(Read(tab, Color.black), Read(tab, Color.white));
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(sample);
                UnityEngine.Object.DestroyImmediate(backing.gameObject);
            }
        }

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

        // 无参数。模拟离开誓约池后从大厅复用同一窗口，检查各池同格的图、名称、说明、数量和报价。
        [UnityTest, Timeout(45000)]
        public IEnumerator SharedTokenKeepsItsIdentityAcrossPageLifetimes()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2348,1320));
            using var owner = new BindingScope(System.Threading.CancellationToken.None);
            var locale = SummonClarityTests.Chinese();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/ItemTooltip.prefab");
            var output = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            SummonWindow cached = null;
            foreach (bool epic in new[] { true, false, true })
            {
                using (var page = new SummonClarityTests.Page(state =>
                {
                    state.banners[0].allowsEpicBookmarks = epic;
                    state.banners[0].bookmarksPerDraw = 5;
                    state.goldTransmitStones = 0;
                    state.galaxyBookmarks = 0;
                    state.epicBookmarks = 75;
                    state.mysticMedals = 20;
                    state.bookmarks = 30;
                    state.skystones = 130;
                },render,locale,cached: cached,owner: owner))
                {
                    cached ??= page.view;
                    new HeaderItemBinder(page.scope,()=>Task.FromResult(prefab),locale.Resolve)
                        .BindSummon(page.map, () => page.binder.SharedHeaderItemId);
                    var token = page.map.Require<GameText>("mysticBalance").transform.parent.GetComponent<BindingMap>();
                    var hold = token.Require<GameButton>("button").GetComponent<GameLongPress>();
                    var pointer = new PointerEventData(EventSystem.current){ pointerId=4,eligibleForClick=true };
                    yield return null;
                    hold.OnPointerDown(pointer);
                    yield return new WaitForSecondsRealtime(.35f);
                    var tip = page.canvas.transform.GetChild(page.canvas.transform.childCount-1).GetComponent<BindingMap>();
                    string id = epic ? "epicBookmarks" : "mysticMedals";
                    string expected = epic ? "ToEpic" : "TokenTicketSpecial";
                    var icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/ItemIcon/"+expected+".png");
                    if (!string.IsNullOrEmpty(output))
                    {
                        render.Layer();
                        render.Capture(new AnchorRenderScope.Frame {state="Reopen"+id,crop=new Rect(0,0,2348,1320)},output,null);
                    }
                    Assert.That(icon,Is.Not.Null);
                    Assert.That(token.Require<Image>("icon").sprite,Is.SameAs(icon),id);
                    Assert.That(token.Require<GameText>("value").text,Is.EqualTo(epic ? "75" : "20"));
                    Assert.That(tip.Require<Image>("tooltipIcon").sprite,Is.SameAs(icon));
                    Assert.That(tip.Require<GameText>("tooltipName").text,Is.EqualTo(epic ? "史诗书签" : "神秘奖牌"));
                    Assert.That(tip.Require<GameText>("tooltipBody").text,Does.Contain(RewardItemText.Description(id)));
                    var payment = typeof(SummonWindowBinder).GetMethod("PaymentIcon",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    Assert.That(payment.Invoke(page.binder,new object[] {epic ? "epic_bookmarks" : "mystic_medals"}),Is.SameAs(icon));
                    hold.OnPointerUp(pointer);
                }
                yield return null;
            }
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
