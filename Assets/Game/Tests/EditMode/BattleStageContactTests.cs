using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace AstralOath.Tests
{
    public sealed class BattleStageContactTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private sealed class Shot : IDisposable
        {
            private readonly Type type = Type.GetType(
                "AstralOath.Client.BattleScene.Editor.SkillTimelinePreviewSession, AstralOath.Client.BattleScene.Editor", true);
            private readonly IDisposable session;
            internal readonly Camera Camera;
            internal readonly Transform World;
            internal readonly Component[] Targets;
            internal readonly Component Caster;

            internal Shot(string id, string graph, bool right, int width, bool all = false)
            {
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("镜头验收需要图形设备。");
                session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
                type.GetMethod("Load", Members).Invoke(session, new object[] { id, graph, null, "c1001", right, all, false });
                Camera = (Camera)type.GetField("camera", Members).GetValue(session);
                World = (Transform)type.GetField("world", Members).GetValue(session);
                Targets = (Component[])type.GetField("recipients", Members).GetValue(session);
                Caster = (Component)type.GetField("caster", Members).GetValue(session);
                Camera.aspect = width / 540f;
            }
            internal void Seek(float t) => type.GetMethod("Seek", Members).Invoke(session, new object[] { t });
            internal Vector3 View(Vector3 p) => Camera.WorldToViewportPoint(p);
            internal MeshRenderer Effect(string name) => World.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == global::AstralOath.Client.Core.NodeLabel.Format(name));
            internal Vector3[] AtlasCorners(Transform model, Vector2 atlas, Rect region)
            {
                var mesh = model.GetComponent<MeshFilter>().sharedMesh;
                var vertices = mesh.vertices;
                var uv = mesh.uv;
                return Enumerable.Range(0, uv.Length).Where(i =>
                {
                    float x = uv[i].x * atlas.x, y = (1f - uv[i].y) * atlas.y;
                    return x >= region.xMin - .01f && x <= region.xMax + .01f &&
                           y >= region.yMin - .01f && y <= region.yMax + .01f;
                }).Select(i => View(model.TransformPoint(vertices[i]))).ToArray();
            }
            public void Dispose() => session?.Dispose();
        }

        [TestCase(false, 960), TestCase(true, 960)]
        public void MortDragonShotFollowsTheCasterCameraAndKeepsTheClawInFrame(bool right, int width)
        {
            using var shot = new Shot("c1104", "c_mort_skill_03", right, width, true);
            // In the recordings at 1129.773 and 1130.023 s the iris sits above the center
            // and the horizontal distance from the iris to the snout spans 22–23% of the shot.
            foreach (var (time, x, y) in new[] { (4.95f, .51f, .62f), (5.13243f, .54f, .67f) })
            {
                shot.Seek(time);
                var head = shot.Effect("mort_dragon2").transform;
                var atlas = new Vector2(1855, 840);
                Vector3 Vertex(float u, float v) =>
                    shot.AtlasCorners(head, atlas, new Rect(u - 1f, v - 1f, 2f, 2f)).Single();
                // The iris is vertex 32. The tip at (829,407) lies inside triangle 1,58,0 of drg_head_u.
                var eye = Vertex(674, 354);
                var snout = .12813f * Vertex(726, 498) + .67047f * Vertex(789, 362) + .2014f * Vertex(1027, 498);
                TestContext.WriteLine($"At {time:F3} eye {eye.ToString("F4")} snout {snout.ToString("F4")}.");
                Assert.That(eye.x, Is.EqualTo(right ? 1f - x : x).Within(.04f));
                Assert.That(eye.y, Is.EqualTo(y).Within(.035f));
                Assert.That((snout.x - eye.x) * (right ? -1f : 1f), Is.EqualTo(.226f).Within(.012f));
            }
            shot.Seek(6.30f);
            var hand = shot.AtlasCorners(shot.Effect("mort_dragon3").transform, new Vector2(507, 434), new Rect(2, 2, 273, 348));
            TestContext.WriteLine($"Projected claw x {hand.Min(p => p.x):F4}..{hand.Max(p => p.x):F4}, y {hand.Min(p => p.y):F4}..{hand.Max(p => p.y):F4}.");
            Assert.That(hand.Min(p => p.x), Is.LessThan(.5f));
            Assert.That(hand.Max(p => p.x), Is.GreaterThan(.5f));
        }

        [TestCase(false, 960), TestCase(true, 960)]
        public void MortDragonShotHidesTheFieldActorAndShadowUntilTheNamedStop(bool right, int width)
        {
            using var shot = new Shot("c1104", "c_mort_skill_03", right, width, true);
            var body = (Renderer)shot.Caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(shot.Caster);
            var shadow = ((Transform)shot.Caster.GetType().GetProperty("PresentationShadow", Members).GetValue(shot.Caster)).GetComponent<Renderer>();
            shot.Seek(6.41553f);
            Assert.That(body.forceRenderingOff, Is.True, "The caster should be hidden behind the descending claw.");
            Assert.That(shadow.forceRenderingOff, Is.True, "The white backdrop should have no caster shadow.");
            shot.Seek(8.98175f);
            Assert.That(body.forceRenderingOff, Is.False);
            Assert.That(shadow.forceRenderingOff, Is.False);
        }

        [TestCase(false, 960), TestCase(true, 960)]
        public void DorisSproutShotHidesTheCasterUntilTheSceneSwitch(bool right, int width)
        {
            using var shot = new Shot("c4044", "c_magicbook_light_c_skill_03", right, width);
            var body = (Renderer)shot.Caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(shot.Caster);
            shot.Seek(.94f);
            Assert.That(body.forceRenderingOff, Is.True, "Self layer 14 hides the field actor behind the close-up.");
            shot.Seek(6.7f);
            Assert.That(body.forceRenderingOff, Is.False, "Both named stops must restore the field actor.");
        }

        [TestCase(false, 960), TestCase(true, 960)]
        public void DorisSproutShotFramesBothBootsAroundTheScreenCenter(bool right, int width)
        {
            using var shot = new Shot("c4044", "c_magicbook_light_c_skill_03", right, width);
            // The boots frame the center in the 2240.773 s recording, rather than following an ally.
            shot.Seek(1.38666f);
            var sprout = shot.View(shot.Effect("magicbook_light_c_skill3_1").transform.position);
            var boots = shot.Effect("magicbook_light_c_skill3_boots").transform;
            Vector2 atlas = new Vector2(685, 764);
            var left = shot.AtlasCorners(boots, atlas, new Rect(2, 137, 681, 262));
            var rightBoot = shot.AtlasCorners(boots, atlas, new Rect(2, 401, 630, 361));
            Assert.That(sprout.x, Is.EqualTo(.5f).Within(.015f));
            Assert.That(left.Length, Is.EqualTo(4));
            Assert.That(rightBoot.Length, Is.EqualTo(4));
            Assert.That(left.Min(v => v.y), Is.EqualTo(.22f).Within(.045f));
            Assert.That(rightBoot.Min(v => v.y), Is.EqualTo(.33f).Within(.045f));
        }

        [TestCase(false, 960), TestCase(true, 960)]
        public void DorisSproutShotRestoresHerBelowTheTreeAfterThePortrait(bool right, int width)
        {
            using var shot = new Shot("c4044", "c_magicbook_light_c_skill_03", right, width);
            var body = (Renderer)shot.Caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(shot.Caster);
            foreach (float t in new[] { 4.16f, 4.62f })
            {
                shot.Seek(t);
                var center = shot.View(body.bounds.center);
                var tree = shot.View(shot.Effect("magicbook_light_c_skill3_2-1").transform.position);
                Assert.That(body.forceRenderingOff, Is.False);
                Assert.That(center.x, Is.EqualTo(right ? .76f : .24f).Within(.10f));
                Assert.That(center.y, Is.EqualTo(.38f).Within(.11f));
                Assert.That(tree.x, Is.EqualTo(.50f).Within(.015f));
            }
        }

        [TestCase(false, 960), TestCase(true, 960)]
        public void BloodMoonHasteStaysInsideTheMoonDuringTheSkyShot(bool right, int width)
        {
            using var shot = new Shot("c2039", "c_haste_m_skill_03", right, width);
            var body = (Renderer)shot.Caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(shot.Caster);
            // In the 1904.273 s sample the moon and Haste are both centered near (0.50, 0.56).
            foreach (float at in new[] { 1.33f, 1.58f, 1.93f })
            {
                shot.Seek(at);
                var sky = shot.Effect("haste_m_sk3_bg_b").transform;
                var moon = shot.AtlasCorners(sky, new Vector2(1940, 951), new Rect(842, 498, 431, 449));
                Assert.That(moon.Length, Is.EqualTo(4));
                Vector3 center = moon.Aggregate(Vector3.zero, (sum, point) => sum + point) / moon.Length;
                Vector3 actor = shot.View(body.bounds.center);
                TestContext.WriteLine($"Sky at {at:F3} moon {center.ToString("F4")} caster {actor.ToString("F4")}.");
                // The rotated moon artwork has alpha >= 128 over 396 of its 431 vertical texels.
                // The 960 x 540 reference disk spans 528 pixels. Leave room for the edge glow.
                float diameter = (moon.Max(v => v.y) - moon.Min(v => v.y)) * (396f / 431f);
                TestContext.WriteLine($"Projected moon diameter in screen heights {diameter:F5}.");
                Assert.That(diameter, Is.EqualTo(528f / 540f).Within(.055f));
                Assert.That(center.x, Is.EqualTo(.50f).Within(.04f));
                Assert.That(center.y, Is.EqualTo(.56f).Within(.08f));
                Assert.That(actor.x, Is.EqualTo(center.x).Within(.05f));
                Assert.That(actor.y, Is.EqualTo(center.y).Within(.08f));
                Assert.That(shot.View(body.bounds.max).y, Is.LessThan(1f));
                Assert.That(shot.View(body.bounds.min).y, Is.GreaterThan(0f));
            }
        }

        [TestCase(false, 720), TestCase(true, 720), TestCase(false, 960), TestCase(true, 960)]
        [TestCase(false, 1260), TestCase(true, 1260)]
        public void KayronOpeningKeepsBothRockPlatesBeyondTheViewport(bool right, int width)
        {
            using var shot = new Shot("c1023", "c_kylon_skill_03", right, width);
            foreach (float time in new[] { .65f, 1.25f, 1.60f })
            {
                shot.Seek(time);
                var plate = shot.Effect("kylon_sk3_1eff_b").transform;
                // The two rotated regions occupy x 2..180 and 182..334 of the 1282-wide source atlas.
                foreach (var rectangle in new[] { new Rect(2, 2, 178, 665), new Rect(182, 2, 152, 444) })
                {
                    var corners = shot.AtlasCorners(plate, new Vector2(1282, 1005), rectangle);
                    Assert.That(corners.Length, Is.EqualTo(4));
                    Assert.That(corners.Min(p => p.x), Is.LessThanOrEqualTo(.001f));
                    Assert.That(corners.Max(p => p.x), Is.GreaterThanOrEqualTo(.999f));
                }
            }
        }

        [TestCase(false, 720), TestCase(true, 720), TestCase(false, 960), TestCase(true, 960)]
        [TestCase(false, 1260), TestCase(true, 1260)]
        public void KayronGraspStaysOnTheVictimDuringTheLift(bool right, int width)
        {
            using var shot = new Shot("c1023", "c_kylon_skill_03", right, width);
            foreach (float time in new[] { 1.737f, 1.82f, 2.4f, 3.1f })
            {
                shot.Seek(time);
                var flare = shot.View(shot.Effect("kylon_sk3_2eff_target").transform.position);
                var actor = shot.Targets.Single();
                var arguments = new object[] { "target", Vector3.zero };
                Assert.That(actor.GetType().GetMethod("TryGetPresentationAnchor", Members).Invoke(actor, arguments), Is.True);
                var torso = shot.View((Vector3)arguments[1]);
                Assert.That(Vector2.Distance(flare, torso), Is.LessThan(.012f), $"Grasp and target at {time} s");
                Assert.That((torso.x - .5f) * (right ? -1f : 1f), Is.GreaterThan(0f), "The held target stays across from Kayron.");
            }
        }

        [TestCase(false, 720), TestCase(true, 720), TestCase(false, 960), TestCase(true, 960)]
        [TestCase(false, 1260), TestCase(true, 1260)]
        public void TenebriaMoonPairMeetsAtTheTargetFormation(bool right, int width)
        {
            using var shot = new Shot("c1050", "c_tenebria_skill_03", right, width, true);
            foreach (float time in new[] { 4.0f, 5.3f })
            {
                shot.Seek(time);
                var line = shot.View(shot.Effect("tenebria_skill_03_hori_light").transform.position);
                Assert.That(line.y, Is.EqualTo(.5f).Within(.035f), "The two mirrored moons meet at screen center.");
                Assert.That(shot.Targets.Length, Is.GreaterThanOrEqualTo(3));
                var casterMesh = (Renderer)shot.Caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(shot.Caster);
                Assert.That(casterMesh.enabled && !casterMesh.forceRenderingOff, Is.False, "Only recipients appear in the moon shot.");
                if (time == 4f)
                {
                    // Blue discs are centered at y=.18 and y=.82 in the 26:29.50 reference frame.
                    var moons = shot.World.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == global::AstralOath.Client.Core.NodeLabel.Format("tenebria_skill_03_up_moon")).ToArray();
                    Assert.That(moons.Length, Is.EqualTo(2));
                    foreach (var moon in moons)
                    {
                        var corners = shot.AtlasCorners(moon.transform, new Vector2(698, 969), new Rect(2, 699, 210, 210));
                        Assert.That(corners.Length, Is.EqualTo(4));
                        Assert.That(Mathf.Abs(corners.Average(p => p.y) - line.y), Is.EqualTo(.32f).Within(.04f));
                        Assert.That(corners.All(p => p.y > .01f && p.y < .99f), Is.True);
                    }
                }
                foreach (var actor in shot.Targets)
                    Assert.That(shot.View(((Bounds)actor.GetType().GetProperty("Bounds").GetValue(actor)).center).y, Is.EqualTo(line.y).Within(.06f),
                        $"Target {actor.name} left the horizon at {time} s");
            }
        }
    }
}
