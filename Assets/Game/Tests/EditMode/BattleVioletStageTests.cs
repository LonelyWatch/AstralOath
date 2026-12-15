using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace AstralOath.Tests
{
    public sealed class BattleVioletStageTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        [TestCase(false)]
        [TestCase(true)]
        public void FinalSlashCrossesTargetAndWalkCarriesHighlightAndShadow(bool right)
        {
            using var shot = new Shot(right);
            float facing = right ? -1f : 1f;
            float scale = Mathf.Abs(shot.Caster.lossyScale.x);
            float travel = shot.MovePixels * .01f * scale;
            shot.Seek(shot.Walk + .15f);
            foreach (var rig in new[] { "violetto_m_03-3", "violetto_m_03-3_slash",
                         "violetto_m_03-3_rune_back", "violetto_m_03-3_rune_front" })
                Assert.That(Vector3.Distance(shot.Effect(rig).position, shot.Target.position), Is.LessThan(.001f),
                    rig + " must share the camera target origin without inheriting the dash.");
            Assert.That((shot.Caster.position.x - shot.Target.position.x) * facing, Is.EqualTo(travel).Within(.01f));
            shot.Seek(shot.Walk + .67f);
            // The original move, all, beam, beam_line_rotate chain converges at
            // (-8.46, 294.54) px after 20 frames. The flare must intersect the victim.
            Transform effect = shot.Effect("violetto_m_03-3");
            Vector3 flare = effect.TransformPoint(new Vector3(-.0846f, 2.9454f, 0f));
            Assert.That(effect.lossyScale.x * facing, Is.EqualTo(scale).Within(.001f));
            Assert.That(flare.x, Is.EqualTo(shot.Target.position.x).Within(.10f));
            Assert.That(flare.y, Is.InRange(shot.TargetBody.bounds.min.y, shot.TargetBody.bounds.max.y));
            shot.Seek(shot.Walk + 1.1f);
            foreach (var detail in new[] { "violetto_m_03-3_highlight", "violetto_m_03-3_shadow" })
                Assert.That(Vector3.Distance(shot.Effect(detail).position, shot.Body.position), Is.LessThan(.04f),
                    detail + " follows the rendered body, including the walking track.");
            shot.Seek(shot.Walk + 1.75f);
            // The displacement rig reaches 339.72 source pixels at 1.7333 s.
            Assert.That((shot.Body.position.x - shot.Target.position.x) * facing,
                Is.EqualTo(travel + 3.3972f * scale).Within(.02f));
            Vector3 viewport = shot.Camera.WorldToViewportPoint(shot.Body.position);
            Assert.That(viewport.x, Is.InRange(.05f, .95f), "The caster must stay in frame beyond the victim.");
            Assert.That(viewport.y, Is.InRange(.05f, .95f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WhiteCoverRestoresTheCasterAndGroundShadowBeforeFinalImpacts(bool right)
        {
            using var shot = new Shot(right);
            shot.Seek(shot.Reset - .02f);
            Assert.That(Vector3.Distance(shot.Body.position, shot.Home), Is.GreaterThan(2f));
            foreach (float at in new[] { shot.Reset + .04f, shot.Reset + .45f, shot.Reset + .85f })
            {
                shot.Seek(at);
                Assert.That(Vector3.Distance(shot.Body.position, shot.Home), Is.LessThan(.001f),
                    "The caster must be back during the white cover at stage " + at);
                Assert.That(Vector3.Distance(shot.Shadow.position, shot.ShadowHome), Is.LessThan(.001f));
            }
        }

        private sealed class Shot : IDisposable
        {
            private readonly Type type = Type.GetType(
                "AstralOath.Client.BattleScene.Editor.SkillTimelinePreviewSession, AstralOath.Client.BattleScene.Editor", true);
            private readonly IDisposable session;
            private readonly Transform world;
            internal readonly Transform Caster, Body, Shadow, Target;
            internal readonly Camera Camera;
            internal readonly Renderer TargetBody;
            internal readonly Vector3 Home, ShadowHome;
            internal readonly float Walk, Reset, MovePixels;

            internal Shot(bool right)
            {
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("演出回归需要图形设备。");
                session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
                try
                {
                    type.GetMethod("Load", Members).Invoke(session,
                        new object[] { "c2074", "c_violetto_m_skill_03", null, "c1001", right, false, false });
                    world = (Transform)type.GetField("world", Members).GetValue(session);
                    var actor = (Component)type.GetField("caster", Members).GetValue(session);
                    var target = (Component)type.GetField("primaryTarget", Members).GetValue(session);
                    Target = target.transform;
                    TargetBody = (Renderer)target.GetType().GetProperty("PresentationRenderer", Members).GetValue(target);
                    Camera = (Camera)type.GetField("camera", Members).GetValue(session);
                    Caster = actor.transform;
                    Body = ((Renderer)actor.GetType().GetProperty("PresentationRenderer", Members).GetValue(actor)).transform;
                    Shadow = (Transform)actor.GetType().GetProperty("PresentationShadow", Members).GetValue(actor);
                    Home = Caster.position;
                    ShadowHome = Shadow.position;
                    var cues = (IReadOnlyList<(float At, JObject Node, float Duration, JObject[] Modulators)>)
                        type.GetProperty("Cues", Members).GetValue(session);
                    Walk = cues.Single(cue => (int?)cue.Node["guid"] == 53).At;
                    Reset = cues.Single(cue => (int?)cue.Node["guid"] == 16).At;
                    MovePixels = (float)cues.Single(cue => (int?)cue.Node["guid"] == 11).Node["x"];
                }
                catch
                {
                    session.Dispose();
                    throw;
                }
            }

            internal Transform Effect(string name) => world.GetComponentsInChildren<MeshRenderer>()
                .Single(renderer => renderer.name == NodeLabel.Format(name)).transform;
            internal void Seek(float time) => type.GetMethod("SeekStage", Members).Invoke(session, new object[] { time });
            public void Dispose() => session.Dispose();
        }
    }
}
