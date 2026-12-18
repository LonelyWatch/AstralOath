#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using AstralOath.Client.BattleScene;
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
                Capture("DungeonDefeatControls");
                fixture.View.Hide();
                Call("ReleaseClear");
                Assert.That(failed.Root.activeSelf, Is.False);
                Call("BeginClear", new Action(() => completions++));
                Call("Tick", .55f);
                Call("RequestResult");
                Assert.That(completions, Is.EqualTo(2), "A tap need not wait for the auto-advance timeout.");
                Call("FadeEmblem", .5f);
                Assert.That(root.transform.Find("DungeonClearShade").GetComponent<UnityEngine.UI.Image>().color.a,
                    Is.EqualTo(97f/255f).Within(.01f));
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
