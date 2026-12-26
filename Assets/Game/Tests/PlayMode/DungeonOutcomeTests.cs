#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using System.Threading.Tasks;
using UnityEngine.UI;
using AstralOath.Client.Skeletons;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonOutcomeTests
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

        // 验证胜利开场完整播放并及时交给结算，无参数，返回 IEnumerator 等待实际骨骼建立。
        [UnityTest]
        public IEnumerator VictoryOnlyBrieflyHoldsAfterTheOpening()
        {
            var art = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<DungeonWaveArt>(
                "Assets/Game/Modules/BattleScene/Configs/DungeonWaveArt.asset");
            using var render=new AnchorRenderScope(new Vector2Int(2348,1320));
            var type=typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonWaveTransition",true);
            using var wave=(IDisposable)Activator.CreateInstance(type, Flags,null,new object[]{(RectTransform)render.Root.transform,art,null},null);
            int count=0;
            type.GetMethod("BeginClear",Flags).Invoke(wave,new object[]{new Action(()=>count++)});
            var clear=(ISkeletonPlayer)type.GetField("clear",Flags).GetValue(wave);
            float start=clear.Duration;
            var tick=type.GetMethod("Tick",Flags);
            yield return null;
            tick.Invoke(wave,new object[]{start-.02f});
            Assert.That(count,Is.Zero);
            tick.Invoke(wave,new object[]{.5f});
            Assert.That(count,Is.EqualTo(1),"胜利动画播完后不应再多等三秒。");
            tick.Invoke(wave,new object[]{5f});
            Assert.That(count,Is.EqualTo(1));
            Assert.That(clear.Root.activeInHierarchy,Is.True,"等待权威回执时，胜利徽标应继续显示。");
        }

        [Test]
        public void OutcomeDimsTopControlsThenRestoresTheirOriginalOpacity()
        {
            var hud = new GameObject("Hud", typeof(RectTransform), typeof(BindingMap)).GetComponent<BindingMap>();
            try
            {
                foreach(var key in new[] { "Active Unit", "Combat Readiness", "Unit Status", "Soul Gauge", "Skills", "Top Bar" })
                    new GameObject(NodeLabel.Format(key), typeof(RectTransform)).transform.SetParent(hud.transform, false);
                var top = hud.transform.Find(NodeLabel.Path("Top Bar")).gameObject.AddComponent<CanvasGroup>();
                top.alpha = .9f;
                var type = typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonHudCover", true);
                using var cover = (IDisposable)Activator.CreateInstance(type, Flags, null, new object[] { hud }, null);
                void Show(bool visible, bool dim) => type.GetMethod("Show", Flags).Invoke(cover, new object[] { false, visible, dim });
                Show(true,true);
                var dimmed = top.alpha;
                Assert.That(dimmed, Is.InRange(.16f,.4f));
                Show(true,true);
                Assert.That(top.alpha, Is.EqualTo(dimmed), "Do not multiply the dimming each frame.");
                Show(false,false);
                Assert.That(top.alpha, Is.Zero);
                Show(true,false);
                Assert.That(top.alpha, Is.EqualTo(.9f).Within(.001f));
            }
            finally { UnityEngine.Object.DestroyImmediate(hud.gameObject); }
        }

        [UnityTest]
        public IEnumerator DefeatHasItsOwnRigAndCanAdvanceExactlyOnceAfterTheOpening()
        {
            var art = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<DungeonWaveArt>(
                "Assets/Game/Modules/BattleScene/Configs/DungeonWaveArt.asset");
            Assert.That(art.stageFail, Is.Not.Null);
            Assert.That(art.stageFail, Is.Not.SameAs(art.stageClear));
            Assert.That(art.failIntro.document, Is.Not.SameAs(art.clearIntro.document));

            using var render = new AnchorRenderScope(new Vector2Int(2348, 1320));
            using var fixture = new DungeonResultTests.TerminalFixture();
            var root = render.Root;
            var stage = AnchorRenderScope.Box(root.transform, "Stage", new Vector2(1920, 1080), Vector2.zero);
            // In production the stage and actors are world renderers below the
            // HUD canvas (100). Keep the stand-in stage below the HUD as well.
            render.Canvas.sortingOrder = 100;
            var stageLayer = stage.gameObject.AddComponent<Canvas>();
            stageLayer.overrideSorting = true;
            stageLayer.sortingOrder = -100;
            var background = stage.gameObject.AddComponent<Image>();
            background.sprite = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<Sprite>(
                "Assets/Game/Common/Res/Textures/DungeonBackdrops/FrozenLake.png");
            background.color = Color.gray;
            var output = Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
            void Capture(string state)
            {
                if (string.IsNullOrWhiteSpace(output)) return;
                render.Layer();
                Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame { state = state, crop = new Rect(0, 0, 2348, 1320) }, output, null);
            }
            var type = typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonWaveTransition", true);
            var transition = (IDisposable)Activator.CreateInstance(type, Flags, null,
                new object[] { (RectTransform)root.transform, art, null }, null);
            void Call(string name, params object[] args) => type.GetMethod(name, Flags).Invoke(transition, args);
            int completions = 0;
            try
            {
                yield return null;
                Call("BeginDefeat", new Action(() => completions++));
                var failed = (ISkeletonPlayer)type.GetField("fail", Flags).GetValue(transition);
                Assert.That(failed.CurrentAnimation, Is.EqualTo("start"));
                Assert.That(root.transform.Find("DungeonClear").gameObject.activeSelf, Is.False);
                Call("Tick", .18f);
                Call("RequestResult");
                Assert.That(completions, Is.Zero, "Ignore a stale finger on the last attack.");
                Call("Tick", failed.Duration);
                Assert.That(failed.CurrentAnimation, Is.EqualTo("loop"));
                Call("Tick", .1f);
                var stageShade = root.transform.Find("DungeonClearShade").GetComponent<Image>();
                var shadeColor = stageShade.color;
                // An originally white region under the crest peaks around 110/255 on the
                // recorded stage. Check the displayed value rather than a raw alpha byte.
                bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                float transmitted = Mathf.Lerp(1f, linear ? shadeColor.linear.r : shadeColor.r, shadeColor.a);
                float white = 255 * (linear ? Mathf.LinearToGammaSpace(transmitted) : transmitted);
                Assert.That(white, Is.InRange(105f, 119f), "Stage must dim even in linear projects.");
                Capture("DungeonFailed");
                Call("RequestResult");
                Call("RequestResult");
                Call("Tick", 6f);
                Assert.That(completions, Is.EqualTo(1));
                Assert.That(failed.Root.activeInHierarchy, Is.True);
                fixture.View.Root.transform.SetParent(root.transform, false);
                var reveal = new DungeonRewardBinder(fixture.View, fixture.Copy, new DungeonUiServices(),
                    () => Task.CompletedTask).OpenAsync(fixture.Owner,
                    new DungeonRewardDto { battleId = "result-controls", outcome = "enemy_win", energyRefund = 4 },
                    fraction => Call("FadeEmblem", fraction));
                var input = fixture.View.Root.GetComponent<CanvasGroup>();
                Assert.That(input.interactable, Is.False);
                var deadline = Time.realtimeSinceStartup + 5f;
                while (!reveal.IsCompleted && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    Call("Tick", Time.unscaledDeltaTime);
                }
                Assert.That(reveal.IsCompleted, Is.True);
                reveal.GetAwaiter().GetResult();
                Assert.That(input.interactable, Is.True);
                Assert.That(stageShade.color, Is.EqualTo(shadeColor), "Keep the same shade behind FAILED.");
                Assert.That(fixture.View.Root.GetComponent<BindingMap>().Require<GameObject>("backdrop").GetComponent<Image>().isActiveAndEnabled, Is.False,
                    "Refund controls must not add a second shade over the battlefield.");
                var shadeOrder = stageShade.GetComponent<Canvas>();
                var failedMesh = failed.Root.GetComponent<MeshRenderer>();
                Assert.That(shadeOrder.sortingOrder, Is.GreaterThan(stageLayer.sortingOrder));
                Assert.That(failedMesh.sortingOrder, Is.GreaterThan(shadeOrder.sortingOrder));
                Assert.That(failedMesh.sortingOrder, Is.LessThan(render.Canvas.sortingOrder),
                    "FAILED and its shade must render behind the receipt controls.");
                Capture("DungeonDefeatControls");
                fixture.View.Hide();
                Call("ReleaseClear");
                Assert.That(failed.Root.activeSelf, Is.False);
                Call("BeginClear", new Action(() => completions++));
                Call("Tick", .55f);
                Call("RequestResult");
                Assert.That(completions, Is.EqualTo(2), "A tap need not wait for the auto-advance timeout.");
                Assert.That(stageShade.color, Is.EqualTo(shadeColor));
                foreach(float progress in new[] { 0f, .1f, .5f, 1f })
                {
                    Call("FadeEmblem", progress);
                    var crest = root.transform.Find("DungeonClear").GetComponent<MeshRenderer>();
                    Assert.That(crest.sortingOrder, Is.LessThan(render.Canvas.sortingOrder),
                        "The opaque handoff matte must not obscure the incoming MVP page.");
                    Assert.That(crest.sortingOrder, Is.GreaterThan(shadeOrder.sortingOrder));
                    Assert.That(stageShade.color.a, Is.EqualTo(1f), "No battlefield flash under the MVP reveal.");
                    Assert.That(stageShade.color.r * 255, Is.InRange(10f, 15f));
                }
                Call("ReleaseClear");
                Assert.That(root.transform.Find("DungeonClearShade").gameObject.activeSelf, Is.False);
            }
            finally
            {
                transition.Dispose();
            }
        }
    }
}
#endif
