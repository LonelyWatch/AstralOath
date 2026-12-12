#if UNITY_EDITOR
using System;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class RunArrowTests
    {
        const string Path = "Assets/Game/Modules/BattleScene/Configs/DungeonWaveArt.asset";

        [Test]
        public void WaveArtUsesOriginalAnimatedRightArrowAndBothParticleEmitters()
        {
            var art = Assets.LoadAssetAtPath<DungeonWaveArt>(Path);
            Assert.That(art, Is.Not.Null);
            Assert.That(art.runSeconds, Is.EqualTo(3.2f).Within(.017f),
                "The x1 guide stays visible from 12:32.817 to 12:36.017 in the supplied 60 fps recording.");
            object Read(string key)
            {
                var field = typeof(DungeonWaveArt).GetField(key);
                Assert.That(field, Is.Not.Null, "Missing " + key + ". The old game_hud_arrow sprite is a tap gesture.");
                return field.GetValue(art);
            }
            var source = (BattleSkillPresentationAsset)Read("runArrow");
            Assert.That(source.source, Is.EqualTo("effect/ui_move_guide_arrow.scsp"));
            Assert.That(source.document && source.atlas && source.pages[0], Is.True);
            Assert.That(source.pageNames, Is.EqualTo(new[] { "ui_move_guide_arrow.sct" }));
            var parts = JObject.Parse(((TextAsset)Read("runArrowCfx")).text)["primitive"];
            Assert.That((string)parts[0]["ani"], Is.EqualTo("intro,loop"));
            Assert.That((string)parts[1]["attach"], Is.EqualTo("ui_move_guide_arrow/arrow"));
            var particles = JObject.Parse(((TextAsset)Read("runArrowParticles")).text);
            Assert.That(((JArray)particles["emitters"]).Count, Is.EqualTo(2));
            Assert.That(Read("runArrowDot") as Texture2D, Is.Not.Null);
        }

        [Test]
        public void ArrowFollowsRunClockAndIsGoneOnCancelOrArrival()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var art = UnityEngine.Object.Instantiate(Assets.LoadAssetAtPath<DungeonWaveArt>(Path));
            var root = new GameObject("RunArrowTest", typeof(RectTransform), typeof(Canvas));
            var canvas = (RectTransform)root.transform;
            canvas.sizeDelta = new Vector2(2348, 1320);
            var type = typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonWaveTransition", true);
            object fixture = null;
            void Call(string name, params object[] args) => type.GetMethod(name, flags).Invoke(fixture, args);
            void Begin() => Call("Begin", Array.Empty<BattlePreviewActor>(), false, new Action(() => { }));
            try
            {
                fixture = Activator.CreateInstance(type, flags, null, new object[] { canvas, art, null }, null);
                var arrow = type.GetField("arrow", flags).GetValue(fixture) as ISkeletonPlayer;
                Assert.That(arrow, Is.Not.Null, "The moving guide must play the original rig, not the pointing hand.");
                Assert.That(arrow.Root.activeSelf, Is.False);
                Assert.That(arrow.Root.GetComponent<Image>(), Is.Null);
                Begin();
                Assert.That(arrow.Root.activeSelf, Is.True);
                Assert.That(arrow.CurrentAnimation, Is.EqualTo("intro"));
                Call("Tick", .02f);
                Assert.That(arrow.Root.GetComponentsInChildren<MeshRenderer>().Length, Is.EqualTo(1));
                Call("Tick", .73f);
                Assert.That(arrow.CurrentAnimation, Is.EqualTo("loop"));
                Assert.That(arrow.Time, Is.EqualTo(.3f).Within(.001f), "The 2-second source loop takes 100 video frames at x1.");
                Assert.That(arrow.TryGetBoneSkeletonPosition("arrow", out var point), Is.True);
                var center = canvas.InverseTransformPoint(arrow.Root.transform.TransformPoint(point));
                Assert.That(center.x - canvas.rect.xMin, Is.InRange(1952f, 2005f));
                Assert.That(center.y - canvas.rect.yMin, Is.EqualTo(655f).Within(2f));
                Assert.That(arrow.Root.GetComponentsInChildren<MeshRenderer>().Length, Is.EqualTo(3));
                Call("Tick", 100f / 60f);
                Assert.That(arrow.Root.activeSelf, Is.True);
                Assert.That(arrow.Time, Is.EqualTo(.3f).Within(.001f));
                Call("Cancel");
                Assert.That(arrow.Root.activeSelf, Is.False);
                Begin();
                Assert.That(arrow.CurrentAnimation, Is.EqualTo("intro"));
                Call("Tick", art.runSeconds);
                Assert.That(arrow.Root.activeSelf, Is.False);
                Call("BeginArrival", Array.Empty<BattlePreviewActor>(), new Action(() => { }));
                Assert.That(arrow.Root.activeSelf, Is.False);
            }
            finally
            {
                if (fixture != null)
                {
                    Call("Cancel");
                    foreach (string key in new[] { "arrowParticles", "arrow", "encounter", "boss", "clear", "audioOwner" })
                        (type.GetField(key, flags)?.GetValue(fixture) as IDisposable)?.Dispose();
                }
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(art);
            }
        }
    }
}
#endif
