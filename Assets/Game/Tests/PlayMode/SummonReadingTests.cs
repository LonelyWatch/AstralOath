#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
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
                binder.BindSummon(page.map);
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
