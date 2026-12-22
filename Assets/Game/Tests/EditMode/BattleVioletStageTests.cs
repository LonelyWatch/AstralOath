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
        public void ClosingFlareFramesVioletAndTheTargetReturnsOnlyAfterTheWhiteCut(bool right)
        {
            using var shot = new Shot(right);
            float facing = right ? -1f : 1f;
            float scale = Mathf.Abs(shot.Caster.lossyScale.x);
            float FromLeadingEdge(Vector3 point) => right ? 1f - point.x : point.x;
            shot.Seek(shot.Walk + .15f);
            Vector3 origin = shot.Effect("violetto_m_03-3").position;
            foreach (var rig in new[] { "violetto_m_03-3_slash", "violetto_m_03-3_rune_back", "violetto_m_03-3_rune_front" })
                Assert.That(Vector3.Distance(shot.Effect(rig).position, origin), Is.LessThan(.001f),
                    rig + " must not follow the walking caster.");
            Assert.That(Vector3.Distance(shot.Caster.position, origin), Is.LessThan(.01f));
            shot.Seek(shot.Walk + .67f);
            // 39:19.27: the spark in front of the caster is at (107,400) in the 960x540 reference.
            var effect = shot.Effect("violetto_m_03-3");
            var flare = shot.Camera.WorldToViewportPoint(effect.TransformPoint(new Vector3(-.0846f, 2.9454f, 0f)));
            Assert.That(effect.lossyScale.x * facing, Is.EqualTo(scale).Within(.001f));
            Assert.That(FromLeadingEdge(flare), Is.EqualTo(107f / 960f).Within(.022f));
            Assert.That(flare.y, Is.EqualTo(140f / 540f).Within(.022f));
            Assert.That(shot.TargetBody.forceRenderingOff, Is.True, "The victim is not in the closing shot.");
            Assert.That(shot.TargetShadow.forceRenderingOff, Is.True);
            shot.Seek(shot.Walk + 1.1f);
            foreach (var detail in new[] { "violetto_m_03-3_highlight", "violetto_m_03-3_shadow" })
                Assert.That(Vector3.Distance(shot.Effect(detail).position, shot.Body.position), Is.LessThan(.04f),
                    detail + " follows the rendered body, including the walking track.");
            shot.Seek(shot.Walk + 1.75f);
            // The displacement rig reaches 339.72 source pixels at 1.7333 s.
            Assert.That((shot.Body.position.x - origin.x) * facing, Is.EqualTo(3.3972f * scale).Within(.02f));
            Vector3 viewport = shot.Camera.WorldToViewportPoint(shot.Body.position);
            Assert.That(FromLeadingEdge(viewport), Is.InRange(.16f, .22f));
            Assert.That(viewport.y, Is.InRange(.12f, .18f));
            Assert.That(shot.TargetBody.forceRenderingOff, Is.True);
            shot.Seek(shot.Reset + .25f);
            Assert.That(shot.TargetBody.forceRenderingOff, Is.False);
            Assert.That(shot.TargetShadow.forceRenderingOff, Is.False);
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

        [TestCase(false)]
        [TestCase(true)]
        public void FinishingHitsRemainVisibleAboveTheWhiteFlash(bool right)
        {
            using var shot = new Shot(right);
            foreach (var offset in new[] { .36f, .46f, .56f })
            {
                shot.Seek(shot.Reset + offset);
                var flash = shot.Camera.GetComponentsInChildren<MeshRenderer>()
                    .Single(renderer => renderer.name == NodeLabel.Format("DARK 38"));
                var hits = shot.Renderers("hit_new_blunt_01");
                Assert.That(hits, Is.Not.Empty);
                foreach (var hit in hits)
                {
                    Assert.That(hit.sortingLayerID, Is.EqualTo(flash.sortingLayerID));
                    Assert.That(hit.sortingOrder, Is.EqualTo(flash.sortingOrder));
                    Assert.That(hit.sharedMaterials, Is.Not.Empty);
                    foreach (var material in hit.sharedMaterials)
                        Assert.That(material.renderQueue, Is.GreaterThan(flash.sharedMaterial.renderQueue));
                }
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ClosingPetalsAndSlashKeepTheirAuthoredPlanes(bool right)
        {
            using var shot = new Shot(right);
            shot.Seek(shot.Walk + .3f);
            shot.Seek(shot.Reset + .7f);
            Assert.That(shot.Diagnostics.Where(message => message.Contains("External source plane rejected") ||
                message.Contains("EFFECT 49")), Is.Empty);
        }

        private sealed class Shot : IDisposable
        {
            private readonly Type type = Type.GetType(
                "AstralOath.Client.BattleScene.Editor.SkillTimelinePreviewSession, AstralOath.Client.BattleScene.Editor", true);
            private readonly IDisposable session;
            private readonly Transform world;
            internal readonly Transform Caster, Body, Shadow;
            internal readonly Camera Camera;
            internal readonly Renderer TargetBody, TargetShadow;
            internal readonly Vector3 Home, ShadowHome;
            internal readonly float Walk, Reset;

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
                    TargetShadow = ((Transform)target.GetType().GetProperty("PresentationShadow", Members).GetValue(target)).GetComponent<Renderer>();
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
                }
                catch
                {
                    session.Dispose();
                    throw;
                }
            }

            internal MeshRenderer[] Renderers(string name) => world.GetComponentsInChildren<MeshRenderer>()
                .Where(renderer => renderer.name == NodeLabel.Format(name)).ToArray();
            internal Transform Effect(string name) => Renderers(name).Single().transform;
            internal IReadOnlyCollection<string> Diagnostics =>
                (IReadOnlyCollection<string>)type.GetProperty("Diagnostics", Members).GetValue(session);
            internal void Seek(float time) => type.GetMethod("SeekStage", Members).Invoke(session, new object[] { time });
            public void Dispose() => session.Dispose();
        }
    }
}
