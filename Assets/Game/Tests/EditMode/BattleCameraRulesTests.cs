using File = global::AstralOath.Editor.NameFiles;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;
namespace AstralOath.Tests
{
    public sealed class BattleCameraRulesTests
    {
        // right 为 bool 施法方向，width 为 int 画幅宽度（高 540）。返回 void，验证里科黎司回到战场后旧特写不再接管。
        [TestCase(false, 960), TestCase(true, 960), TestCase(false, 1200)]
        public void ClosingCameraDoesNotRestartAnEarlierCloseup(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c4034", "c_spear_light_c_skill_03", right, width, true, "preview.slime");
            shot.SeekStage(5.55f);
            float attackSize = shot.Camera.orthographicSize;
            shot.SeekStage(6.09f);
            float fieldSize = shot.Camera.orthographicSize;
            var position = shot.Camera.transform.position;
            Assert.That(attackSize, Is.LessThan(fieldSize * .95f), "保留文字特写镜头");
            for (int frame = 1; frame <= 14; frame++)
            {
                float at = 6.09f + frame / 60f;
                shot.SeekStage(at);
                Assert.That(shot.Camera.orthographicSize, Is.EqualTo(fieldSize).Within(.025f), $"收尾缩放 t={at:F3}");
                Assert.That(Vector3.Distance(position, shot.Camera.transform.position), Is.LessThan(.05f), $"收尾焦点 t={at:F3}");
            }
        }

        // right 为 bool 镜像朝向，width 为 int 画幅宽度（高 540）。返回 void，检查末击震屏期间题字仍在画面内。
        [TestCase(false, 960), TestCase(true, 960), TestCase(false, 1200), TestCase(true, 1200)]
        public void InscriptionKeepsBothRowsDuringImpactShake(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c4034", "c_spear_light_c_skill_03", right, width, true, "preview.slime");
            foreach (float at in new[] { 5.193f, 5.235f, 5.293f, 5.36f })
            {
                shot.SeekStage(at);
                var lettering = shot.Effect("spear_light_c_skill3-3_text2");
                var corners = shot.AtlasCorners(lettering.transform, new Vector2(424, 468), new Rect(0, 0, 424, 468));
                Assert.That(corners, Has.Length.EqualTo(16));
                float bottom = corners.Min(v => v.y), top = corners.Max(v => v.y);
                TestContext.WriteLine($"震屏 t={at:F3} y=[{bottom:F3},{top:F3}]");
                Assert.That(bottom, Is.GreaterThan(.005f));
                Assert.That(top, Is.LessThan(.995f));
            }
        }

        // right 为 bool 镜像朝向，width 为 int 画幅宽度（高 540）。返回 void，核验里科黎司收招题字的四角、阅读顺序和人物留白。
        [TestCase(false, 960), TestCase(true, 960), TestCase(false, 1200), TestCase(true, 1200)]
        public void InscriptionFitsBothSidesWithoutCoveringTheCaster(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c4034", "c_spear_light_c_skill_03", right, width, true, "preview.slime");
            var actor = shot.Caster;
            var body = (Renderer)actor.GetType().GetProperty("PresentationRenderer",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(actor);
            var atlas = new Vector2(424, 468);
            var regions = new[] { new Rect(2, 2, 216, 240), new Rect(216, 244, 206, 222),
                new Rect(220, 2, 198, 230), new Rect(2, 244, 212, 218) };
            foreach (float at in new[] { 5.635f, 5.693f, 5.75f })
            {
                shot.SeekStage(at);
                var lettering = shot.Effect("spear_light_c_skill3-3_text2");
                Assert.That(lettering.enabled, Is.True);
                var glyphs = regions.Select(region => shot.AtlasCorners(lettering.transform, atlas, region)).ToArray();
                Assert.That(glyphs.All(g => g.Length == 4), Is.True, $"四字完整 t={at:F3}");
                var points = glyphs.SelectMany(g => g).ToArray();
                float left = points.Min(p => p.x), rightEdge = points.Max(p => p.x);
                float bottom = points.Min(p => p.y), top = points.Max(p => p.y);
                float gap = right ? shot.View(body.bounds.min).x - rightEdge : left - shot.View(body.bounds.max).x;
                TestContext.WriteLine($"t={at:F3} x=[{left:F3},{rightEdge:F3}] y=[{bottom:F3},{top:F3}] gap={gap:F3}");
                Assert.That(left, Is.GreaterThan(.005f));
                Assert.That(rightEdge, Is.LessThan(.995f));
                Assert.That(bottom, Is.GreaterThan(.005f));
                Assert.That(top, Is.LessThan(.995f));
                Assert.That(gap, Is.GreaterThan(.005f));
                Assert.That(top - bottom, Is.GreaterThan(.50f), "保持题字可读尺寸");
                Assert.That(glyphs[0].Max(p => p.x), Is.LessThan(glyphs[2].Min(p => p.x)), "题字不可镜像");
            }
            Assert.That(shot.Notes.Where(n => n.Contains("Mixed screen/actor") || n.Contains("EFFECT 72 ")),
                Is.Empty, "四字为独立屏幕层，不与受击层混排");
        }

        // right 为 bool 镜像朝向，width 为 int 画幅宽度（高 540）。返回 void，核对横幅下的施法者和接镜连续性。
        [TestCase(false, 960), TestCase(true, 960), TestCase(false, 1200)]
        public void ClosingCameraKeepsReturningCasterInsideDuringInscription(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c4034", "c_spear_light_c_skill_03", right, width, true, "preview.slime");
            var actor = shot.Caster;
            var body = (Renderer)actor.GetType().GetProperty("PresentationRenderer",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(actor);
            float reset = shot.LastLayoutReset;
            float pan = shot.Cues.First(c => c.At >= reset && (string)c.Node["etty"] == "CAM").At;
            Assert.That(pan - reset, Is.EqualTo(.18f).Within(.001f));
            shot.SeekStage(reset - .3f);
            Vector3 previous = shot.Camera.transform.position;
            float previousSize = shot.Camera.orthographicSize;
            for (float at = reset - .28f; at < pan; at += 1f / 60f)
            {
                shot.SeekStage(at);
                Assert.That(Mathf.Abs(shot.Camera.transform.position.x - previous.x), Is.LessThan(.15f), $"镜头横移 t={at:F3}");
                Assert.That(Mathf.Abs(shot.Camera.orthographicSize - previousSize), Is.LessThan(.15f), $"镜头缩放 t={at:F3}");
                previous = shot.Camera.transform.position;
                previousSize = shot.Camera.orthographicSize;
                if (at <= reset) continue;
                var bounds = body.bounds;
                float margin = right ? 1f - shot.View(bounds.max).x : shot.View(bounds.min).x;
                Assert.That(margin, Is.GreaterThan(.005f), $"横幅内回场 t={at:F3}");
            }
        }

        // id、graph 为 string 角色与技能图，right 为 bool 镜像朝向，width 为 int 画幅宽度（高 540）。
        // 返回 void，检查特写保留施法者全身、敌方阵型和主动离场。
        [TestCase("c1042", "c_tywin_skill_03", false, 960), TestCase("c1042", "c_tywin_skill_03", true, 960)]
        [TestCase("c1092", "c_sol_skill_03", false, 960), TestCase("c1092", "c_sol_skill_03", true, 960)]
        [TestCase("c1042", "c_tywin_skill_03", true, 1200), TestCase("c1092", "c_sol_skill_03", false, 1200)]
        public void ClosingStrikeKeepsCasterInsideBeforeExit(string id, string graph, bool right, int width)
        {
            bool formation = id == "c1042";
            using var shot = new BattleStageContactTests.Shot(id, graph, right, width, formation, "preview.slime");
            // actor 为 Component 参演者。返回 Renderer，读取该演员实际的动画边界。
            Renderer Body(Component actor) => (Renderer)actor.GetType().GetProperty("PresentationRenderer",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(actor);
            Renderer caster = Body(shot.Caster);
            var victims = shot.Targets.Select(Body).ToArray();
            foreach (float at in formation ? new[] { 4.22f, 4.60f, 4.92f, 5.18f } : new[] { 3.36f, 3.63f, 3.87f, 4.12f, 4.39f })
            {
                shot.SeekStage(at);
                var bounds = caster.bounds;
                float left = shot.View(bounds.min).x, rightEdge = shot.View(bounds.max).x;
                string label = $"{graph} right={right} width={width} t={at:F3} x={left:F3}..{rightEdge:F3}";
                TestContext.WriteLine(label);
                Assert.That(caster.enabled, Is.True, label);
                Assert.That(left, Is.GreaterThanOrEqualTo(.005f), label);
                Assert.That(rightEdge, Is.LessThanOrEqualTo(.995f), label);
                if (formation)
                    foreach (var target in victims)
                        Assert.That(shot.View(target.bounds.center).x, Is.InRange(.04f, .96f), label);
            }
            if (!formation && width == 960)
            {
                shot.SeekStage(4.59f);
                float center = shot.View(caster.bounds.center).x;
                Assert.That(right ? 1f - center : center, Is.LessThan(0f), "收拳后仍按原轨迹离开画面");
            }
        }

        // right 为 bool 施法方向，width 为 int 画幅宽度（高 540）。返回 void，区分索尔连续命中和末三击的击飞。
        [TestCase(false, 960), TestCase(true, 960), TestCase(false, 1200)]
        public void ClosingStrikeFramesTargetUntilKnockback(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c1092", "c_sol_skill_03", right, width, false, "preview.slime");
            var target = shot.Targets.Single();
            var body = (Renderer)target.GetType().GetProperty("PresentationRenderer",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(target);
            float[] hits = shot.Cues.Where(c => (string)c.Node["etty"] == "HIT").Select(c => c.At).ToArray();
            Assert.That(hits.Length, Is.EqualTo(16));
            for (int i = 1; i < hits.Length; i++)
            {
                shot.SeekStage(hits[i] + 1f / 60f);
                float x = shot.View(body.bounds.center).x;
                float facingX = right ? 1f - x : x;
                string label = $"hit={i + 1} right={right} width={width} x={facingX:F3}";
                TestContext.WriteLine(label);
                if (i < 13) Assert.That(facingX, Is.InRange(.5f, .95f), label);
                else Assert.That(facingX, Is.GreaterThan(1f), label);
            }
        }

        // hero、graph 为 string 英雄和演出，ms 为 int 舞台毫秒，all、right 为 bool 全体与镜像标记，
        // width 为 int 画幅宽度（高 540）。返回 void，检查同场远程攻击保留施法者身体和受击队形。
        [TestCase("c1004", "c_silk_skill_03", 3073, true, false, 960)]
        [TestCase("c1004", "c_silk_skill_03", 3073, true, true, 960)]
        [TestCase("c1005", "c_mercedes_skill_02", 1667, true, false, 960)]
        [TestCase("c1005", "c_mercedes_skill_02", 1667, true, true, 960)]
        [TestCase("c1005", "c_mercedes_skill_02", 1667, true, true, 1200)]
        [TestCase("c1015", "c_baal_skill_02", 2767, true, false, 960)]
        [TestCase("c1020", "c_schuri_skill_02", 3283, true, false, 960)]
        [TestCase("c1037", "c_dominiel_skill_03", 3722, true, false, 960)]
        [TestCase("c1037", "c_dominiel_skill_03", 3722, true, true, 960)]
        [TestCase("c1043", "c_roman_skill_03", 5563, true, false, 960)]
        [TestCase("c1043", "c_roman_skill_03", 5563, true, true, 960)]
        [TestCase("c2005", "c_mercedes_m_skill_02", 1667, true, false, 960)]
        [TestCase("c2018", "c_iterre_m_skill_02", 1442, false, false, 960)]
        [TestCase("c2018", "c_iterre_m_skill_02", 1442, false, true, 960)]
        [TestCase("c2020", "c_schuri_m_skill_02", 3183, true, false, 960)]
        [TestCase("c3055", "c_staff_dark_skill_03", 3483, true, false, 960)]
        [TestCase("c3061", "c_bow_fire_skill_01", 725, false, false, 960)]
        [TestCase("c3061", "c_bow_fire_skill_01", 725, false, true, 960)]
        [TestCase("c3061", "c_bow_fire_skill_02", 725, false, false, 960)]
        [TestCase("c3062", "c_bow_ice_skill_01", 725, false, false, 960)]
        [TestCase("c3062", "c_bow_ice_skill_02", 725, false, false, 960)]
        [TestCase("c3063", "c_bow_wind_skill_01", 725, false, false, 960)]
        [TestCase("c3064", "c_bow_light_skill_01", 725, false, false, 960)]
        [TestCase("c3065", "c_bow_dark_skill_01", 725, false, false, 960)]
        [TestCase("c3065", "c_bow_dark_skill_02", 725, false, false, 960)]
        [TestCase("c2015", "c_baal_m_skill_02", 2767, true, false, 960)]
        [TestCase("c1094", "c_dizzy_skill_01", 1200, true, false, 960)]
        [TestCase("c1094", "c_dizzy_skill_01", 1200, true, true, 960)]
        [TestCase("c1094", "c_dizzy_skill_01", 1200, true, true, 1200)]
        [TestCase("c2029", "c_leo_m_skill_03", 4532, true, false, 960)]
        [TestCase("c1096", "c_melissa_skill_01", 2025, false, false, 960)]
        [TestCase("c1096", "c_melissa_skill_01", 2025, false, true, 960)]
        [TestCase("c4065", "c_bow_dark_c_skill_01", 725, false, false, 960)]
        [TestCase("c3102", "c_cyborg_ice_skill_03", 2525, true, false, 960)]
        [TestCase("c3105", "c_cyborg_dark_skill_03", 2525, true, false, 960)]
        [TestCase("c1088", "c_vivian_skill_02", 2383, true, false, 960)]
        [TestCase("c1088", "c_vivian_skill_02", 2383, true, true, 960)]
        [TestCase("c3074", "m_banshee_light_skill_03", 1425, true, false, 960)]
        [TestCase("c3074", "m_banshee_light_skill_03", 1425, true, true, 960)]
        public void SharedBattlefieldKeepsStationaryCasterAndTargets(string hero, string graph, int ms, bool all, bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot(hero, graph, right, width, all, "preview.slime");
            var actor = shot.Caster;
            var body = (Renderer)actor.GetType().GetProperty("PresentationRenderer",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(actor);
            shot.SeekStage(ms / 1000f);
            var bounds = body.bounds;
            float margin = right ? 1f - shot.View(bounds.max).x : shot.View(bounds.min).x;
            string label = $"{graph} t={ms} right={right} width={width} margin={margin:F3}";
            TestContext.WriteLine(label);
            Assert.That(body.enabled && !body.forceRenderingOff, Is.True, label);
            Assert.That(margin, Is.GreaterThan(.005f), label);
            foreach (var victim in shot.Targets)
                Assert.That(shot.View(victim.transform.position).x, Is.InRange(.04f, .96f), label);
        }

        // right 为镜像方向，width 为画幅宽度，返回 void。推进期间显示攻击者，敌方特写期间收起，切回时恢复。
        [TestCase(false, 960), TestCase(true, 960), TestCase(false, 1200), TestCase(true, 1200)]
        public void BattersCompletesThePanBeforeTheTargetCloseup(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c3095", "c_batters_skill_02", right, width, true, "preview.slime");
            var actor = shot.Caster;
            var body = (Renderer)actor.GetType().GetProperty("PresentationRenderer",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(actor);
            foreach (float t in new[] { 1.53f, 1.60f, 1.75f, 2.44f, 2.82f, 3.14f })
            {
                shot.SeekStage(t);
                bool closeup = t >= 1.733f && t < 2.833f;
                Assert.That(body.gameObject.activeInHierarchy && body.enabled && !body.forceRenderingOff,
                    Is.EqualTo(!closeup), $"Caster at t={t}");
                if (!closeup) continue;
                foreach (var target in shot.Targets)
                    Assert.That(shot.View(target.transform.position).x, Is.InRange(.04f, .96f), $"Target at t={t}");
            }
        }

        // hero、graph 为 string 英雄与演出，ms 为 int 舞台毫秒，all 为 bool 全体标记。
        // 返回 void，验证箭雨与光束的敌方特写仍将施法者留在画外。
        [TestCase("c3063", "c_bow_wind_skill_02", 2900, true)]
        [TestCase("c3064", "c_bow_light_skill_02", 2900, true)]
        [TestCase("c1110", "c_flan_skill_01", 1183, false)]
        public void TargetCloseupKeepsItsDeliberateExit(string hero, string graph, int ms, bool all)
        {
            using var shot = new BattleStageContactTests.Shot(hero, graph, false, 960, all, "preview.slime");
            shot.SeekStage(ms / 1000f);
            Assert.That(shot.View(shot.Caster.transform.position).x, Is.LessThan(0f));
            Assert.That(shot.View(shot.Targets[0].transform.position).x, Is.InRange(.04f, .96f));
        }

        // 参数 right 指定镜头朝向，width 为 540 高的视口宽度，all 表示预览中包含整队。返回 void。
        // V31 的 446 至 452 秒中，单个敌人从锤前被击飞。镜头切换时角色的逻辑站位不动。
        [TestCase(false, 960, false), TestCase(true, 1200, false), TestCase(false, 960, true)]
        public void DarkCorvusKeepsOneVictimInFrontThroughTheGroundStrikeAndLaunch(bool right, int width, bool all)
        {
            using var shot = new BattleStageContactTests.Shot("c2012", "c_corvus_m_skill_03", right, width, all);
            var target = shot.Targets[0];
            var home = target.transform.position;
            Renderer Body(Component actor) => (Renderer)actor.GetType().GetProperty("PresentationRenderer",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(actor);
            var body = Body(target);
            var others = shot.Targets.Skip(1).Select(Body).ToDictionary(r => r, r => r.transform.position);
            Assert.That((body.transform.position - home).magnitude, Is.LessThan(.001f), "开场不能从实际站位跳到演出的入场原点");
            var errors = new List<string>();
            foreach (float t in new[] { 1.26f, 2.45f, 3.30f, 4.10f, 5.84f, 6.37f, 7.16f })
            {
                shot.SeekStage(t);
                var caster = shot.View(shot.Caster.transform.position);
                var victim = shot.View(body.transform.position);
                float x = right ? 1f - victim.x : victim.x;
                float dx = (victim.x - caster.x) * (right ? -1 : 1);
                string frame = $"{t:F2} victim={victim:F3} caster={caster:F3} dx={dx:F3} scale={shot.Caster.transform.lossyScale.x:F2}";
                TestContext.WriteLine(frame);
                if (dx < .095f || dx > .38f || x < .53f || x > .88f ||
                    (t < 5 ? Mathf.Abs(victim.y - caster.y) > .05f : victim.y < .48f || victim.y > .90f))
                    errors.Add(frame);
                Assert.That((target.transform.position - home).magnitude, Is.LessThan(.001f));
                foreach (var other in others)
                    Assert.That((other.Key.transform.position - other.Value).magnitude, Is.LessThan(.001f));
                if (t == 5.84f)
                    Assert.That(shot.World.GetComponentsInChildren<MeshRenderer>().Any(r =>
                        r.name == global::AstralOath.Client.Core.NodeLabel.Format("corvus_m_sk3eff_hit") &&
                        Mathf.Abs(r.transform.position.x - body.transform.position.x) < .35f), Is.True);
            }
            shot.SeekStage(shot.MainEnd - .01f);
            Assert.That((body.transform.position - home).magnitude, Is.LessThan(.05f));
            if (!right && !all) shot.Capture("DarkCorvus");
            Assert.That(shot.Notes.Where(n => n.Contains("Unmapped CFX action 'Fire'")), Is.Empty);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        // 参数 graph 为普通、偶像或变身演出，right 指定镜像施法，width 是 540 高画面的宽度。
        // 返回 void，按实际图执行镜头，在背景进出场和缩放关键帧检查图集中的底图，排除前景粒子对范围的干扰。
        [TestCase("c_tamarinne_skill_02", false, 960)]
        [TestCase("c_tamarinne_skill_02", true, 1200)]
        [TestCase("c_tamarinne_skill_02_2", false, 960)]
        [TestCase("c_tamarinne_skill_02_2", true, 1200)]
        [TestCase("c_tamarinne_skill_03", false, 960)]
        [TestCase("c_tamarinne_skill_03", true, 1200)]
        public void TamarinneStagePlatesCoverTheCamera(string graph, bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c1067", graph, right, width, true);
            if (!right) shot.Capture(graph);
            TestContext.WriteLine($"{graph} end={shot.MainEnd:F3}");
            if (graph == "c_tamarinne_skill_03")
            {
                // 变身立绘下缘不可在画内横截。白闪消退时必须已经回到队伍，不能等待星屑余辉结束。
                shot.SeekPlayback(4.30f);
                var portrait = shot.Effect("tamarinne_sk3eff_f3").transform;
                var body = shot.AtlasCorners(portrait, new Vector2(1302, 613), new Rect(2, 2, 634, 609));
                var plate = shot.AtlasCorners(portrait, new Vector2(1302, 613), new Rect(1063, 2, 237, 422));
                TestContext.WriteLine($"portrait y={body.Min(p => p.y):F3}…{body.Max(p => p.y):F3}, backdrop x={plate.Min(p => p.x):F3}…{plate.Max(p => p.x):F3} y={plate.Min(p => p.y):F3}…{plate.Max(p => p.y):F3}");
                shot.SeekPlayback(5.05f);
                float revealedSize = shot.Camera.orthographicSize;
                Assert.That(body.Min(p => p.y), Is.LessThanOrEqualTo(0f));
                Assert.That(plate.Min(p => p.y), Is.LessThanOrEqualTo(0f));
                Assert.That(plate.Max(p => p.y), Is.GreaterThanOrEqualTo(1f));
                Assert.That(plate.Min(p => p.x), Is.LessThanOrEqualTo(0f));
                Assert.That(plate.Max(p => p.x), Is.GreaterThanOrEqualTo(1f));
                Assert.That(shot.Notes.Where(n => n.Contains("Mixed screen/actor") || n.Contains("EFFECT 20 ")), Is.Empty);
                shot.ReleaseStage();
                Assert.That(revealedSize, Is.EqualTo(shot.Camera.orthographicSize).Within(.005f), "仍在黑底待机");
                return;
            }

            var gaps = new List<string>();
            void Check(float t, string rig, int w, int h, Rect region)
            {
                shot.SeekStage(t);
                var plate = shot.Effect(rig);
                var points = shot.AtlasCorners(plate.transform, new Vector2(w, h), region);
                Assert.That(points.Length, Is.GreaterThanOrEqualTo(4), $"No backdrop at {t}");
                float left = points.Min(p => p.x), rightEdge = points.Max(p => p.x);
                float low = points.Min(p => p.y), high = points.Max(p => p.y);
                string frame = $"{rig} {t:F3} x={left:F3}…{rightEdge:F3} y={low:F3}…{high:F3}";
                TestContext.WriteLine(frame);
                if (left > .001f || low > .001f || rightEdge < .999f || high < .999f) gaps.Add(frame);
            }
            if (graph == "c_tamarinne_skill_02")
            {
                foreach (float t in new[] { .55f, 1.70f, 2.77f, 3.28f, 3.50f })
                    Check(t, "tamarinne_sk2eff_b", 1512, 537, new Rect(2, 2, 1109, 533));
            }
            else
            {
                foreach (float t in new[] { 1f / 60f, .05f, .18f, .97f, 1.77f, 2.00f })
                    Check(t, "tamarinne_t_skill_02_bg1", 683, 360, new Rect(2, 2, 679, 356));
                foreach (float t in new[] { 2.54f, 2.71f, 3.45f, 3.79f })
                    Check(t, "tamarinne_t_skill_02_bg2_back", 960, 971, new Rect(2, 403, 238, 528));
            }
            Assert.That(gaps, Is.Empty, string.Join("\n", gaps));
            shot.SeekStage(shot.MainEnd - .01f);
            float returnedSize = shot.Camera.orthographicSize;
            Assert.That(shot.Notes.Where(n => n.Contains("Mixed screen/actor") || n.Contains("EFFECT 21 ")), Is.Empty);
            // 预览加载时已执行零秒镜头。用释放演出后恢复的战场视野作基准。
            shot.ReleaseStage();
            Assert.That(returnedSize, Is.EqualTo(shot.Camera.orthographicSize).Within(.005f), "回场后未恢复战场镜头");
        }

        // right 为 bool 镜像朝向，width 为 int，固定高 540 的视口宽度。返回 void，检查切到天空前后底图及角色构图。
        [TestCase(false, 960), TestCase(true, 1260), TestCase(true, 1350)]
        public void SkillBackgroundEntersOnlyWithTheHammerAndCoversTheShot(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c1049", "c_chloe_skill_03", right, width);
            shot.Seek(2.80f);
            var sky = shot.Effect("chloe_sk3_bg");
            Assert.That(GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(shot.Camera), sky.bounds),
                Is.False, "镜头未切换时，不应把在画外候场的天空拉入镜头");
            foreach (float t in new[] { 2.91f, 3.00f, 3.16f })
            {
                shot.Seek(t);
                var corners = shot.AtlasCorners(shot.Effect("chloe_sk3_bg").transform, new Vector2(680, 384), new Rect(2, 2, 676, 380));
                Assert.That(corners.Length, Is.EqualTo(4), $"天空图块缺失 {t:F2}");
                if (width == 1350 && t == 2.91f) shot.Capture("SkyWidth", 291);
                TestContext.WriteLine($"{width} {t:F2} {string.Join(", ", corners.Select(point => point.ToString("F3")))}");
                Assert.That(corners.Min(p => p.x), Is.LessThanOrEqualTo(0f));
                Assert.That(corners.Min(p => p.y), Is.LessThanOrEqualTo(0f));
                Assert.That(corners.Max(p => p.x), Is.GreaterThanOrEqualTo(1f));
                Assert.That(corners.Max(p => p.y), Is.GreaterThanOrEqualTo(1f));
            }
        }

        // hero、graph、source 是 string 角色、演出图与底图骨骼名。tw、th 为 int 图集宽高，
        // x、y、w、h 为 int 原图集矩形坐标与尺寸（含打包旋转）。返回 void，测量朝向镜头的实心底图边界。
        [TestCase("c1100", "c_alensia_skill_03", "alencia_sk3_2eff_b", 255, 1436, 2, 2, 238, 515)]
        [TestCase("c2048", "c_araminta_m_skill_03", "arameenta_m_skill3_2_b", 510, 483, 2, 2, 462, 213)]
        [TestCase("c1093", "c_baiken_skill_03", "baiken_skill_03_lastscene_b", 490, 269, 2, 2, 486, 265)]
        [TestCase("c1103", "c_celine_skill_03", "celine_skill3_3_b2", 1217, 479, 2, 2, 1042, 475)]
        [TestCase("c1027", "c_charles_skill_03", "charles_sk3_2eff_b2", 242, 699, 2, 182, 238, 515)]
        [TestCase("c1027", "c_charles_skill_03", "charles_sk3_3eff", 482, 1920, 2, 847, 238, 515)]
        [TestCase("c1027", "c_charles_skill_03", "charles_sk3eff_b", 489, 669, 2, 2, 238, 515)]
        [TestCase("c2009", "c_charlotte_m_skill_03", "charlotte_m_skeff_sk3_bg", 479, 1430, 2, 2, 475, 1029)]
        [TestCase("c2009", "c_charlotte_m_skill_03", "charlotte_m_skeff_sk3_cuteff_bg", 482, 1282, 2, 444, 238, 515)]
        [TestCase("c1049", "c_chloe_skill_03", "chloe_sk3_bg", 680, 384, 2, 2, 676, 380)]
        [TestCase("c1101", "c_chou_skill_03", "chou_sk03_02_02_eff_bg", 454, 496, 2, 2, 290, 134)]
        [TestCase("c1101", "c_chou_skill_03", "chou_sk03_04_eff_bg", 511, 1684, 2, 2, 507, 990)]
        [TestCase("c1076", "c_diene_skill_03", "diene_skeff_sk3_bg", 908, 1152, 2, 2, 475, 1003)]
        [TestCase("c1094", "c_dizzy_skill_03", "dizzy_sk3_bg_1", 1033, 479, 2, 2, 1029, 475)]
        [TestCase("c1094", "c_dizzy_skill_03", "dizzy_sk3_bg_2", 1033, 479, 2, 2, 1029, 475)]
        [TestCase("c4013", "c_doublesword_wind_c_skill_03", "doublesword_wind_c_sk3_2eff_b2", 809, 308, 2, 2, 634, 304)]
        [TestCase("c1091", "c_elena_skill_03", "ellena_sk03_BG_back02", 1888, 936, 971, 2, 511, 465)]
        [TestCase("c1108", "c_ervalen_skill_03", "ervalen_3skill_1b_spine", 601, 501, 2, 2, 578, 297)]
        [TestCase("c2039", "c_haste_m_skill_03", "haste_m_sk3_bg_b", 1940, 951, 2, 2, 838, 876)]
        [TestCase("c1024", "c_iseria_skill_03", "iseria_skill_03_final_back", 986, 429, 127, 2, 660, 306)]
        [TestCase("c2011", "c_karin_m_skill_03", "karin_m_skeff_sk3_2_b", 995, 1289, 2, 2, 653, 367)]
        [TestCase("c2047", "c_ken_m_skill_03", "ken_m_sk3_2eff_b", 495, 999, 2, 575, 308, 158)]
        [TestCase("c1006", "c_kise_skill_03", "kise_m_skill_03_bg", 996, 993, 2, 2, 660, 589)]
        [TestCase("c1006", "c_kise_skill_03", "kise_m_skill_03_space", 1943, 892, 2, 2, 527, 290)]
        [TestCase("c1107", "c_kizunaai_skill_03", "kizuna_sk3_2eff_b", 1110, 496, 728, 2, 158, 308)]
        [TestCase("c1023", "c_kylon_skill_02", "kylon_sk2eff_bg", 994, 479, 2, 2, 990, 475)]
        [TestCase("c1046", "c_lidica_skill_03", "lidica_bg_sk3_2", 416, 1605, 2, 2, 412, 792)]
        [TestCase("c1046", "c_lidica_skill_02", "lidica_skeff_sk2_2", 471, 993, 2, 2, 321, 698)]
        [TestCase("c1069", "c_ludwig_skill_03", "ludwig_skeff_sk3_2_b", 503, 1666, 2, 910, 237, 515)]
        [TestCase("c1066", "c_lunabianca_skill_03", "lunabianca_skill_03_cloudscroll_b", 946, 252, 2, 2, 537, 248)]
        [TestCase("c1066", "c_lunabianca_skill_03", "lunabianca_skill_03_finalbg", 1496, 511, 2, 2, 659, 364)]
        [TestCase("c2032", "c_maya_m_skill_03", "maya_m_skeff_sk3_bg", 848, 479, 2, 2, 844, 475)]
        [TestCase("c1096", "c_melissa_skill_03", "melisa_sk3eff_b2", 1008, 951, 2, 2, 237, 521)]
        [TestCase("c1104", "c_mort_skill_03", "mort_skeff_sk3_1_bg", 1700, 483, 2, 2, 1029, 475)]
        [TestCase("c1104", "c_mort_skill_03", "mort_skeff_sk3_2_bg", 1034, 566, 2, 2, 1030, 562)]
        [TestCase("c1044", "c_mui_skill_03", "mui_skill_03-3_background_back", 793, 370, 2, 2, 618, 282)]
        [TestCase("c1044", "c_mui_skill_03", "mui_skill_3-2_bg", 1157, 1010, 2, 596, 258, 412)]
        [TestCase("c1112", "c_politis_skill_03", "poli_skeff_sk3_p2_1_1a", 865, 766, 2, 2, 861, 762)]
        [TestCase("c1112", "c_politis_skill_03", "poli_skeff_sk3_p3", 1017, 1401, 2, 2, 660, 430)]
        [TestCase("c1112", "c_politis_skill_03", "poli_skeff_sk3_p4_1", 1330, 1019, 2, 2, 660, 330)]
        [TestCase("c2019", "c_ravi_m_skill_03", "ravi_m_skill_03_4_exp_back", 1643, 913, 629, 296, 246, 114)]
        [TestCase("c1102", "c_roenna_skill_03", "roenna_skill_03_1_back2", 1060, 961, 2, 2, 1056, 957)]
        [TestCase("c1102", "c_roenna_skill_03", "roenna_skill_03_2_space_bg", 954, 865, 2, 2, 950, 861)]
        [TestCase("c1102", "c_roenna_skill_03", "roenna_skill_03_3_space_bg3", 1239, 1124, 2, 2, 1235, 1120)]
        [TestCase("c2043", "c_roman_m_skill_03", "roman_m_skill_03_bg", 341, 164, 2, 2, 337, 160)]
        [TestCase("c2022", "c_ruell_m_skill_03", "ruell_m_sk3_2eff_b", 1151, 487, 2, 2, 515, 238)]
        [TestCase("c1040", "c_serilla_skill_03", "serilla_skill_03_bg", 334, 170, 2, 2, 330, 166)]
        [TestCase("c1034", "c_strage_skill_03", "strageth_skeff_sk3_3b", 945, 1518, 2, 2, 527, 1043)]
        [TestCase("c1034", "c_strage_skill_03", "strageth_skeff_sk3_bg", 475, 926, 2, 2, 237, 521)]
        [TestCase("c2065", "c_surin_m_skill_03", "surin_m_sk3_2eff_b", 1445, 242, 129, 2, 422, 237)]
        [TestCase("c1067", "c_tamarinne_skill_03", "tamarinne_sk3eff_f3", 1302, 613, 1063, 2, 237, 422)]
        [TestCase("c1067", "c_tamarinne_skill_02_2", "tamarinne_t_skill_02_bg1", 683, 360, 2, 2, 679, 356)]
        [TestCase("c1067", "c_tamarinne_skill_02_2", "tamarinne_t_skill_02_bg2_back", 960, 971, 2, 403, 238, 528)]
        [TestCase("c2050", "c_tenebria_m_skill_03", "tenebria_m_sk3_b", 503, 1487, 261, 951, 238, 515)]
        [TestCase("c1050", "c_tenebria_skill_03", "tenebria_skill_03_bg", 532, 400, 2, 2, 528, 396)]
        [TestCase("c1016", "c_yupine_skill_03", "upi_skeff_sk3_bg", 943, 1358, 2, 2, 653, 367)]
        [TestCase("c5016", "c_yupine_a01_skill_03", "upine_a01_sk3_2_b", 844, 267, 2, 2, 548, 263)]
        [TestCase("c2074", "c_violetto_m_skill_03", "violetto_m_03-3_rune_back", 483, 856, 2, 2, 479, 211)]
        [TestCase("c1088", "c_vivian_skill_03", "vivian_skeff_sk3_ph2_2", 1889, 470, 2, 2, 627, 368)]
        [TestCase("c1007", "c_wilderd_skill_03", "wildred_sk3_effB", 1403, 496, 2, 2, 653, 367)]
        [TestCase("c1030", "c_yuna_skill_03", "yuna_skill_03_space_bg", 1033, 498, 2, 2, 1029, 494)]
        [TestCase("c5016", "c_yupine_a01_skill_03", "yupine_a01_skill_03_last_bg", 560, 267, 2, 2, 556, 263)]
        public void SkillPlateAudit(string hero, string graph, string source, int tw, int th, int x, int y, int w, int h)
        {
            using var shot = new BattleStageContactTests.Shot(hero, graph, false, 1350);
            string node = global::AstralOath.Client.Core.NodeLabel.Format(source);
            var atlas = new Vector2(tw, th);
            var region = new Rect(x, y, w, h);
            int visible = 0, gaps = 0;
            string first = null;
            var renderers = new List<MeshRenderer>();
            float duration = shot.MainEnd;
            for (int tick = 1; tick / 60f < duration; ++tick)
            {
                float t = tick / 60f;
                shot.SeekStage(t);
                shot.World.GetComponentsInChildren(false, renderers);
                foreach (var renderer in renderers)
                {
                    if (renderer.name != node || !renderer.enabled) continue;
                    if (!MeasurePlate(shot, renderer, atlas, region, out var gap)) continue;
                    ++visible;
                    if (gap == null) continue;
                    ++gaps;
                    first ??= $"{t:F3} {gap}";
                }
            }
            TestContext.WriteLine($"Plate {source} visible={visible} gaps={gaps} first={first}");
            Assert.That(visible, Is.GreaterThan(0), $"{graph} {source} 未找到可见底图");
            Assert.That(gaps, Is.Zero, $"{graph} {source} {first}");
        }

        // shot 为 Shot 演出上下文，renderer 为 MeshRenderer 骨骼，atlas 为 Vector2 图集尺寸，region 为 Rect 图块。
        // 返回 bool 是否进入整幅底图的取景区。gap 为 string，记录第一个没有落在真实三角面内的视口角。
        private static bool MeasurePlate(BattleStageContactTests.Shot shot, MeshRenderer renderer, Vector2 atlas, Rect region,
            out string gap)
        {
            gap = null;
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            var uv = mesh.uv;
            var colors = mesh.colors;
            var points = new Dictionary<int, Vector2>();
            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            for (int i = 0; i < uv.Length; i++)
            {
                float x = uv[i].x * atlas.x, y = (1f - uv[i].y) * atlas.y;
                if (colors[i].a <= 0f || x < region.xMin - .01f || x > region.xMax + .01f ||
                    y < region.yMin - .01f || y > region.yMax + .01f) continue;
                Vector2 p = shot.View(renderer.transform.TransformPoint(vertices[i]));
                points[i] = p;
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            // 不把候场、移除、掠过画边的图块和小幅道具误作整幅底图。
            if (points.Count < 4 || min.x > .25f || max.x < .75f || min.y > .25f || max.y < .75f) return false;
            var triangles = mesh.triangles;
            for (int j = 0; j < 4; j++)
            {
                var corner = new Vector2(j % 2, j / 2);
                bool covered = false;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    if (!points.TryGetValue(triangles[i], out var a) || !points.TryGetValue(triangles[i + 1], out var b) ||
                        !points.TryGetValue(triangles[i + 2], out var c)) continue;
                    var u = b - a;
                    var v = c - a;
                    var d = corner - a;
                    float area = u.x * v.y - u.y * v.x;
                    if (Mathf.Abs(area) < 1e-8f) continue;
                    float s = (d.x * v.y - d.y * v.x) / area;
                    float t = (u.x * d.y - u.y * d.x) / area;
                    if (s < -.00001f || t < -.00001f || s + t > 1.00001f) continue;
                    covered = true;
                    break;
                }
                if (covered) continue;
                gap = $"corner={corner} x={min.x:F3}…{max.x:F3} y={min.y:F3}…{max.y:F3}";
                break;
            }
            return true;
        }

        // hero、graph、source 为 string 角色、演出图和底图。tw、th 及 x、y、w、h 为 int 图集尺寸及区域。
        // 返回 void，同一骨架的清晰图、模糊图和切换后的第二幅图应在各自可见时完整覆盖视口。
        [TestCase("c2047", "c_ken_m_skill_03", "ken_m_sk3_2eff_b", 495, 999, 2, 415, 308, 158)]
        [TestCase("c1006", "c_kise_skill_03", "kise_m_skill_03_space", 1943, 892, 2, 294, 527, 290)]
        [TestCase("c1107", "c_kizunaai_skill_03", "kizuna_sk3_2eff_b", 1110, 496, 568, 2, 158, 308)]
        [TestCase("c1046", "c_lidica_skill_03", "lidica_bg_sk3_2", 416, 1605, 2, 1102, 396, 206)]
        [TestCase("c2074", "c_violetto_m_skill_03", "violetto_m_03-3_rune_back", 483, 856, 2, 215, 479, 211)]
        public void SkillBackgroundAlternate(string hero, string graph, string source, int tw, int th, int x, int y, int w, int h)
        {
            SkillPlateAudit(hero, graph, source, tw, th, x, y, w, h);
        }

        // hero、graph、source 为 string 角色、演出图和图层名。其余 int 为图集大小及 UV 区域的像素坐标。
        // 返回 void，覆盖由模型时间轴、复用、复合特效和 BGSTAGE 引入的底图，它们不会都出现在 EFFECT 节点清单中。
        [TestCase("c1006", "c_kise_skill_02", "kise_skill_02_back", 1009, 1188, 2, 2, 757, 356)]
        [TestCase("c2006", "c_kise_m_skill_02", "kise_skill_02_back", 1009, 1188, 2, 2, 757, 356)]
        [TestCase("c2006", "c_kise_m_skill_03", "kise_skill_03_bg", 403, 943, 2, 307, 368, 634)]
        [TestCase("c1030", "c_yuna_skill_03", "yuna_fusion_bg", 1033, 498, 2, 2, 1029, 494)]
        [TestCase("c1066", "c_lunabianca_skill_03", "lunabianca_skill_03_sunlight", 261, 123, 2, 2, 257, 119)]
        [TestCase("c2019", "c_ravi_m_skill_03", "ravi_m_skill_03_3_rune", 1376, 495, 1207, 2, 160, 223)]
        [TestCase("c2019", "c_ravi_m_skill_03", "ravi_m_skill_03_4_exp_back", 1643, 913, 719, 578, 95, 206)]
        [TestCase("c2046", "c_lidica_m_skill_02", "lidica_skeff_sk2_2", 471, 993, 2, 2, 321, 698)]
        public void SkillBackgroundIndirect(string hero, string graph, string source, int tw, int th, int x, int y, int w, int h)
        {
            SkillPlateAudit(hero, graph, source, tw, th, x, y, w, h);
        }

        // right 表示施法方向，width 为 540 高的视口宽度。返回 void。
        // 审判者绮世的舞台切换由 BGSTAGE 触发。日蚀应与第二段动作一起出现，照明与底图各一份，归位后退出。
        [TestCase(false, 960), TestCase(true, 1350)]
        public void SkillBackgroundStageTracksTheAuthoredEclipse(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c2006", "c_kise_m_skill_03", right, width, true);
            var stage = shot.Cues.Single(c => (string)c.Node["etty"] == "BGSTAGE");
            var reveal = shot.Cues.Single(c => (string)c.Node["etty"] == "BGSHOW" && (bool?)c.Node["show"] == true);
            var sky = global::AstralOath.Client.Core.NodeLabel.Format("kise_skill_03_bg");
            var glow = global::AstralOath.Client.Core.NodeLabel.Format("kise_skill_03_globalglow");
            MeshRenderer[] Layers() => shot.World.GetComponentsInChildren<MeshRenderer>()
                .Where(r => r.enabled && (r.name == sky || r.name == glow)).ToArray();
            shot.SeekStage(stage.At - .05f);
            Assert.That(Layers(), Is.Empty, "入场时尚未切换到星空");
            foreach (var delta in new[] { .2f, 1.55f, 3.35f, 5.05f })
            {
                shot.SeekStage(stage.At + delta);
                if (!right) shot.Capture("EclipseStage", Mathf.RoundToInt(delta * 100));
                var layers = Layers();
                Assert.That(layers.Select(r => r.name), Is.EquivalentTo(new[] { sky, glow }), $"BGSTAGE +{delta:F2}s");
                var plate = layers.Single(r => r.name == sky);
                Assert.That(plate.sortingOrder, Is.LessThan(layers.Single(r => r.name == glow).sortingOrder));
                Assert.That(MeasurePlate(shot, plate, new Vector2(403, 943), new Rect(2, 307, 368, 634), out var gap), Is.True);
                Assert.That(gap, Is.Null, $"BGSTAGE +{delta:F2}s {gap}");
            }
            shot.SeekStage(reveal.At + .05f);
            Assert.That(Layers(), Is.Empty, "返回战场后不应残留星空或全局照明");
        }

        // flip 为底图朝向，aspect 为画幅，pan 为相机横移量。返回 void，验证两块连续底图在宽屏横移时不露缝。
        [TestCase(-1f, 2.5f, 2f), TestCase(1f, 2.5f, -2f)]
        [TestCase(-1f, 16f / 9f, -2f), TestCase(1f, 4f / 3f, 4f)]
        public void SkillAdaptivePlateKeepsItsJoinDuringPan(float flip, float aspect, float pan)
        {
            var body = Create(false);
            body.position = Vector3.zero;
            body.localScale = new Vector3(flip, 1f, 1f);
            camera.aspect = aspect;
            camera.transform.position += Vector3.right * pan;
            var cover = stage.GetType().Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentation", true)
                .GetMethod("CoverBackdrop", BindingFlags.Static | BindingFlags.NonPublic);
            var left = new[] { -9f,-6f, 0f,-6f, 0f,6f, -9f,6f };
            var right = new[] { 0f,-6f, 9f,-6f, 9f,6f, 0f,6f };
            cover.Invoke(null, new object[] { camera, body, left, 8, -1, 0 });
            cover.Invoke(null, new object[] { camera, body, right, 8, 1, 0 });
            Assert.That(left[0], Is.LessThanOrEqualTo(pan * flip - 5f * aspect));
            Assert.That(right[2], Is.GreaterThanOrEqualTo(pan * flip + 5f * aspect));
            Assert.That(left[2], Is.EqualTo(0f).Within(.001f), "左图内边应保留在原始接缝上。");
            Assert.That(right[0], Is.EqualTo(left[2]).Within(.001f), "左右图不可被推开。");
            Assert.That(left[1], Is.EqualTo(right[1]).Within(.001f), "接缝两侧的地平线必须同高。");
        }

        // right 表示镜像方向，width 为画幅宽度。返回 void，窄屏同框镜头必须保留施法者和命中目标。
        [TestCase(false, 720), TestCase(true, 720), TestCase(false, 960), TestCase(true, 1350)]
        public void SkillAdaptiveFormationKeepsBothSidesInFrame(bool right, int width)
        {
            var target = Create(false);
            var caster = new GameObject("Caster").transform;
            caster.SetParent(root.transform);
            target.position = new Vector3(right ? -4.6f : 4.6f, -3f);
            caster.position = new Vector3(-target.position.x, -3f);
            camera.aspect = width / 540f;
            Call("Begin", caster, new[] {target}, false);
            stage.GetType().GetProperty("FrameFormationWithCaster", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(stage, true);
            Call("Play", JObject.Parse("{'etty':'CAM','location':32,'time':180}"));
            Call("Play", JObject.Parse("{'etty':'ZOOM','scale':1.3,'time':180}"));
            Call("Tick", .2f);
            Assert.That(camera.WorldToViewportPoint(caster.position).x, Is.InRange(.1f,.9f));
            Assert.That(camera.WorldToViewportPoint(target.position).x, Is.InRange(.055f,.945f));
        }

        // 无参数。返回 void，同一张远景的左右镜像拼接，不能各自居中覆盖画面并吞掉拼缝。
        [Test]
        public void SkillBackgroundMirroredSkyKeepsTheMiddleSeam()
        {
            using var shot = new BattleStageContactTests.Shot("c1027", "c_charles_skill_03", false, 1350);
            shot.SeekStage(3.33333f);
            var corners = shot.AtlasCorners(shot.Effect("charles_sk3_2eff_b2").transform,
                new Vector2(242, 699), new Rect(2, 182, 238, 515)).OrderBy(p => p.x).ToArray();
            Assert.That(corners.Length, Is.EqualTo(8));
            Assert.That(corners[5].x - corners[2].x, Is.LessThan(.003f), "镜像星空应只重叠原图的压缝宽度");
            Assert.That(corners.Min(p => p.y), Is.LessThanOrEqualTo(0f));
            Assert.That(corners.Max(p => p.y), Is.GreaterThanOrEqualTo(1f));
        }

        // 无参数。返回 void。新月舞姬铃儿的星空顶边有透明渐变，地面下边却是实边，不能在画幅内截断。
        [Test]
        public void SkillBackgroundCurtainKeepsTheNightFloorAtTheRim()
        {
            SkillPlateAudit("c2054", "c_ring_m_skill_03", "ring_m_skill3_bg", 1033, 479, 2, 2, 1029, 475);
        }

        // right 表示施法方向，width 为视口宽度。返回 void。
        // 肯的书法禁止镜像，左右两侧施法都要覆盖整幅闪电，并且不能把题字推到画面外。
        [TestCase(false, 960), TestCase(true, 960), TestCase(true, 1350)]
        public void SkillBackgroundCurtainKeepsTheFrameAndLetteringTogether(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c1047", "c_ken_skill_03", right, width);
            var atlas = new Vector2(1021, 1005);
            shot.SeekStage(4.4f);
            var artwork = shot.Effect("ken_nbg_tx").transform;
            var left = shot.AtlasCorners(artwork, atlas, new Rect(889, 667, 129, 146));
            var rightEdge = shot.AtlasCorners(artwork, atlas, new Rect(464, 519, 247, 217));
            if (width == 960) shot.Capture(right ? "LightningRight" : "LightningLeft", 440);
            Assert.That(left.Length, Is.GreaterThanOrEqualTo(4));
            Assert.That(rightEdge.Length, Is.GreaterThanOrEqualTo(4));
            Assert.That(left.Min(p => p.x), Is.LessThanOrEqualTo(0f), "左侧闪电");
            Assert.That(rightEdge.Max(p => p.x), Is.GreaterThanOrEqualTo(1f), "右侧闪电");
            Assert.That(left.Min(p => p.y), Is.LessThanOrEqualTo(0f), "闪电下沿");
            var floor = shot.AtlasCorners(shot.Effect("ken_nbg_b").transform, atlas, new Rect(2, 519, 422, 103));
            Assert.That(floor.Length, Is.GreaterThanOrEqualTo(4));
            Assert.That(floor.Min(p => p.y), Is.LessThanOrEqualTo(0f), "地面下沿");
            shot.SeekStage(4.98f);
            if (width == 960) shot.Capture(right ? "LightningRight" : "LightningLeft", 498);
            foreach (var region in new[] { new Rect(718, 690, 169, 238), new Rect(464, 738, 252, 189) })
            {
                var word = shot.AtlasCorners(artwork, atlas, region);
                Assert.That(word.Length, Is.EqualTo(4));
                Assert.That(word.All(p => p.x >= 0f && p.x <= 1f && p.y >= 0f && p.y <= 1f), Is.True, "题字应完整显示");
            }
        }

        // right 表示施法方向，width 为 540 高视口的宽度。返回 void。
        // 兰蒂 S3 的六帧机甲近景属于同一个满屏槽。不要将下方的烟雾、机甲脚下的地面或炮口特效当成底图。
        [TestCase(false, 960), TestCase(true, 1350)]
        public void SkillBackgroundCurtainKeepsEveryMechCloseUpFullBleed(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c1109", "c_landy_skill_03", right, width, true);
            float start = shot.Cues.Single(c => (string)c.Node["source"] == "landy_skill_03_02.cfx").At;
            foreach (var (time, x, y) in new[] { (2.09f, 2, 2), (2.15f, 2, 214), (2.18f, 417, 2),
                         (2.21f, 2, 426), (2.25f, 417, 214), (2.31f, 2, 638) })
            {
                shot.SeekStage(start + time);
                if (!right && time == 2.09f) shot.Capture("MechBand", 209);
                var front = shot.Effect("landy_sk3_2eff_f");
                Assert.That(MeasurePlate(shot, front, new Vector2(1008, 984), new Rect(x, y, 413, 210), out var gap),
                    Is.True, $"机甲近景 {time:F2} 未显示");
                Assert.That(gap, Is.Null, $"机甲近景 {time:F2} {gap}");
            }
        }

        // right 为 bool 施法方向，width 为 int 画幅宽度。返回 void。
        // 查尔斯 S2 全屏刀光中，七帧横向画布应贯穿上下边缘，刀尖与曲线在水平方向保留各自的偏心。
        [TestCase(false, 960), TestCase(true, 1350)]
        public void SkillBackgroundCurtainKeepsTheSlashAcrossTheFullHeight(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c1027", "c_charles_skill_02", right, width);
            float start = shot.Cues.Single(c => (string)c.Node["source"] == "charles_skill_02_blade.cfx").At;
            foreach (var (index, x, y, w, h) in new[] { (1, 377, 639, 310, 237), (3, 987, 761, 284, 238),
                         (5, 2, 556, 238, 441), (7, 397, 2, 485, 238), (9, 689, 761, 296, 238),
                         (10, 884, 2, 350, 238), (11, 874, 242, 339, 237) })
            {
                shot.SeekStage(start + (index - .5f) / 30f);
                if (!right && index == 7) shot.Capture("BladeBand", index);
                var blade = shot.Effect("charles_sk2eff_f2");
                var points = shot.AtlasCorners(blade.transform, new Vector2(1428, 1001), new Rect(x, y, w, h));
                Assert.That(points.Length, Is.GreaterThanOrEqualTo(4), $"刀光第 {index} 帧");
                Assert.That(points.Min(p => p.y), Is.LessThanOrEqualTo(0f), $"刀光第 {index} 帧下沿");
                Assert.That(points.Max(p => p.y), Is.GreaterThanOrEqualTo(1f), $"刀光第 {index} 帧上沿");
            }
        }

        // right 为 bool 施法方向，width 为 int 画幅宽度。返回 void。肯 S3 的渐变与闪光层仅遮色，书法和闪电不跟随扩边。
        [TestCase(false, 960), TestCase(true, 1350)]
        public void SkillBackgroundCurtainKeepsTheLightningWashFullBleed(bool right, int width)
        {
            using var shot = new BattleStageContactTests.Shot("c1047", "c_ken_skill_03", right, width);
            foreach (float time in new[] { 4.4f, 4.98f, 5.24f })
            {
                shot.SeekStage(time);
                if (!right && time == 4.98f) shot.Capture("LightningBand", 498);
                foreach (string source in new[] { "ken_nbg_b", "ken_nbg_tx" })
                {
                    var region = source == "ken_nbg_b" ? new Rect(763, 930, 66, 66) : new Rect(2, 996, 7, 7);
                    var layer = shot.Effect(source);
                    Assert.That(MeasurePlate(shot, layer, new Vector2(1021, 1005), region, out var gap),
                        Is.True, $"{source} {time:F2} 未显示");
                    Assert.That(gap, Is.Null, $"{source} {time:F2} {gap}");
                }
            }
        }

        // 无参数。返回 void，弯曲的星空上下沿中部可能向内凹，即使四角各已覆盖，画面中央仍会露出底色。
        [Test]
        public void SkillBackgroundStageCoversIndentedRimWithoutFlatteningTheMesh()
        {
            var body = Create(false);
            body.position = Vector3.zero;
            var xy = new[] { -10f, -6f, 10f, -6f, 10f, 6f, 0f, 3f, -10f, 6f };
            var presentation = stage.GetType().Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentation", true);
            presentation.GetMethod("CoverBackdrop", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { camera, body, xy, xy.Length, 0, 5 });
            Assert.That(xy[7], Is.GreaterThanOrEqualTo(camera.orthographicSize));
            Assert.That(xy[5] - xy[7], Is.EqualTo((xy[2] - xy[0]) * .15f).Within(.001f), "补边应等比放大并保留轮廓");
        }

        // flip 为 float 底图朝向，aspect 为 float 视口宽高比。返回 void，逐边检查旋转、偏心和镜像后视窗四角。
        [TestCase(1f, 16f / 9f), TestCase(-1f, 21f / 9f)]
        public void SkillBackgroundContainsEveryCornerDuringRotatedPan(float flip, float aspect)
        {
            var body = Create(false);
            body.position = new Vector3(.8f, -.4f);
            body.localScale = new Vector3(flip * 1.1f, .9f, 1f);
            camera.aspect = aspect;
            var rotate = Quaternion.Euler(0f, 0f, 11f);
            var xy = new float[8];
            for (int i = 0; i < 4; i++)
            {
                var corner = rotate * new Vector3(i is 0 or 3 ? -9f : 9f, i < 2 ? -5f : 5f);
                xy[i * 2] = corner.x;
                xy[i * 2 + 1] = corner.y;
            }
            var presentation = stage.GetType().Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentation", true);
            presentation.GetMethod("CoverBackdrop", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { camera, body, xy, 8, 0, 0 });
            for (int i = 0; i < 4; i++)
            {
                var p = body.InverseTransformPoint(camera.ViewportToWorldPoint(new Vector3(i % 2, i / 2, 10)));
                var local = Quaternion.Inverse(rotate) * (p - new Vector3(xy[0], xy[1]));
                var extent = Quaternion.Inverse(rotate) * new Vector3(xy[4] - xy[0], xy[5] - xy[1]);
                Assert.That(local.x, Is.InRange(0f, extent.x));
                Assert.That(local.y, Is.InRange(0f, extent.y));
            }
        }

        private GameObject root;
        private Camera camera;
        private object stage;
        private Sprite sprite;
        private Texture2D texture;
        [TearDown] public void Cleanup()
        {
            (stage as IDisposable)?.Dispose();
            if (root) Object.DestroyImmediate(root);
            if (sprite) Object.DestroyImmediate(sprite);
            if (texture) Object.DestroyImmediate(texture);
        }
        private Transform Create(bool map)
        {
            root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Camera rules"));
            camera = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Camera"), typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(root.transform); camera.transform.position = new Vector3(0,0,-10);
            camera.orthographic = true; camera.orthographicSize = 5; camera.aspect = 16f/9f;
            var target = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Target")).transform; target.SetParent(root.transform); target.position = new Vector3(4,-3,0);
            GameObject background = null;
            if (map)
            {
                background = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Map"), typeof(SpriteRenderer)); background.transform.SetParent(root.transform);
                texture = new Texture2D(2,2); texture.SetPixels(new[]{Color.white,Color.white,Color.white,Color.white}); texture.Apply();
                sprite = Sprite.Create(texture, new Rect(0,0,2,2), Vector2.one*.5f, 1f);
                background.GetComponent<SpriteRenderer>().sprite = sprite; background.transform.localScale = new Vector3(15,10,1);
            }
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleCinematicStage, AstralOath.Client.BattleScene", true);
            stage = Activator.CreateInstance(type, camera, (Action<bool>)(value=>{}), background);
            Call("Begin", target, new[]{target}, false); return target;
        }
        // 无参数，返回 void。逐图检查单目标镜头指令的数值与两侧对称性，实际多人构图另由带资源的演出用例验证。
        [Test]
        public void SkillAdaptiveCameraNodesMirrorAcrossTheCatalog()
        {
            var target = Create(false);
            var caster = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Caster")).transform;
            caster.SetParent(root.transform);
            var actorType = Type.GetType("AstralOath.Client.BattleScene.BattlePreviewActor, AstralOath.Client.BattleScene", true);
            var actor = caster.gameObject.AddComponent(actorType);
            var faceLeft = actorType.GetField("faceLeft", BindingFlags.Instance | BindingFlags.NonPublic);
            var directory = System.IO.Path.Combine(Application.dataPath, "Game/Modules/CharacterPresentation/Res/Characters");
            int total = 0, graphs = 0;
            foreach (var owner in System.IO.Directory.EnumerateDirectories(directory))
            {
                var folder = System.IO.Path.Combine(owner, "Configs/Stagept");
                if (!System.IO.Directory.Exists(folder)) continue;
                foreach (var path in System.IO.Directory.EnumerateFiles(folder, "*.json"))
                {
                    var graph = JObject.Parse(File.ReadAllText(path));
                    var nodes = graph["source"]["entities"].OfType<JObject>()
                        .Where(n => (string)n["etty"] is "CAM" or "ZOOM").ToArray();
                    graphs++;
                    total += nodes.Length;
                    var baseline = new Vector3[nodes.Length];
                    foreach (float aspect in new[] { 4f / 3f, 16f / 9f, 2.5f })
                    foreach (int facing in new[] { 1, -1 })
                    {
                        camera.aspect = aspect;
                        caster.position = new Vector3(-5 * facing, -2, 0);
                        target.position = new Vector3(4 * facing, -3, 0);
                        faceLeft.SetValue(actor, facing < 0);
                        Call("Begin", caster, new[] { target }, false);
                        for (int index = 0; index < nodes.Length; index++)
                        {
                            Call("Play", nodes[index]);
                            Call("Tick", 60f);
                            var p = camera.transform.position;
                            var frame = new Vector3(p.x * facing, p.y, camera.orthographicSize);
                            if (facing == 1) baseline[index] = frame;
                            if (!(frame.z > 0 && Vector3.Distance(baseline[index], frame) < .001f))
                                Assert.Fail($"{path} node {nodes[index]["guid"]} at {aspect}: {baseline[index]} / {frame}");
                        }
                    }
                }
            }
            TestContext.WriteLine($"{graphs} graphs, {total} camera and zoom nodes, 3 aspects, 2 directions");
            Assert.That(graphs, Is.GreaterThanOrEqualTo(591));
            Assert.That(total, Is.GreaterThanOrEqualTo(4793));
        }

        [Test] public void FocusingKeepsTheTargetsOriginalGroundFramingWhileZooming()
        {
            var target=Create(false); float y=camera.WorldToViewportPoint(target.position).y;
            Call("Play", JObject.Parse("{'etty':'CAM','location':12,'time':200}"));
            Call("Play", JObject.Parse("{'etty':'ZOOM','scale':1.3,'time':200}")); Call("Tick",.2f);
            Assert.That(camera.WorldToViewportPoint(target.position).y, Is.EqualTo(y).Within(.005f), "A foot anchor must not become the middle of the screen.");
        }

        [TestCase("c1079", "c_chermia_skill_03", 17)]
        [TestCase("c1081", "c_ceris_skill_02", 15)]
        [TestCase("c1086", "c_kawana_skill_03", 18)]
        [TestCase("c1087", "c_furious_skill_03", 31)]
        public void SingleRecipientCameraTwoFollowsTheTargetInBothDirections(string owner, string graph, int guid)
        {
            var target = Create(false);
            var caster = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Caster")).transform;
            caster.SetParent(root.transform);
            var actorType = Type.GetType("AstralOath.Client.BattleScene.BattlePreviewActor, AstralOath.Client.BattleScene", true);
            var actor = caster.gameObject.AddComponent(actorType);
            var path = System.IO.Path.Combine(Application.dataPath, "Game/Modules/CharacterPresentation/Res/Characters",
                owner, "Configs/stagept", graph + ".graph.json");
            var nodes = (JArray)JObject.Parse(File.ReadAllText(path))["source"]["entities"];
            var node = (JObject)nodes.Single(item => (int)item["guid"] == guid);
            Assert.That((int)node["location"], Is.EqualTo(2));
            foreach (int facing in new[] { 1, -1 })
            {
                Call("Reset");
                caster.position = new Vector3(-5 * facing, -2, 0);
                target.position = new Vector3(4 * facing, -3, 0);
                actorType.GetField("faceLeft", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(actor, facing < 0);
                var baseline = camera.transform.position;
                Call("Begin", caster, new[] { target }, false);
                Call("Play", node);
                Call("Tick", 2f);
                Vector3 expected = new Vector3(target.position.x + ((float?)node["x"] ?? 0f) * .01f * facing,
                    baseline.y + ((float?)node["y"] ?? 0f) * .01f, baseline.z);
                Assert.That(Vector3.Distance(camera.transform.position, expected), Is.LessThan(.001f), graph);
                var motion = new Vector3(facing * .75f, -.5f, 0);
                target.position += motion;
                Call("Tick", .1f);
                Assert.That(Vector3.Distance(camera.transform.position, expected + motion), Is.LessThan(.001f), graph);
                Call("Reset");
                Assert.That(camera.transform.position, Is.EqualTo(baseline));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CameraTwoKeepsAnUnverifiedGroupDistinctFromASingleRecipient(bool removeSecond)
        {
            var first = Create(false);
            var second = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Second target")).transform;
            second.SetParent(root.transform);
            second.position = new Vector3(-2, 1, 0);
            Call("Reset");
            Call("Begin", root.transform, new[] { first, second }, false);
            if (removeSecond) Object.DestroyImmediate(second.gameObject);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, "Unmapped cinematic CAM location 2");
            var anchor = (Vector3)stage.GetType().GetMethod("Anchor", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(stage, new object[] { 2 });
            Assert.That(anchor, Is.EqualTo(camera.transform.position));
        }
        [Test] public void VisibleMapConstrainsRequestedCameraAndHiddenStageDoesNot()
        {
            Create(true);
            Call("Play",JObject.Parse("{'etty':'CAM','x':10000,'y':10000}")); Call("Tick",0f);
            float halfX=camera.orthographicSize*camera.aspect;
            Assert.That(camera.transform.position.x+halfX, Is.LessThanOrEqualTo(15.001f));
            Assert.That(camera.transform.position.y+camera.orthographicSize, Is.LessThanOrEqualTo(10.001f));
            Call("Play",JObject.Parse("{'etty':'BGSHOW','show':false}"));
            Call("Play",JObject.Parse("{'etty':'CAM','x':10000,'y':10000}")); Call("Tick",0f);
            Assert.That(camera.transform.position.x, Is.GreaterThan(90f));
            Call("Reset"); Assert.That(camera.transform.position, Is.EqualTo(new Vector3(0,0,-10)));
        }
        [Test] public void CameraSpineShakeDoesNotAccumulateAndResetsPrecisely()
        {
            Create(false);
            var method=stage.GetType().GetMethod("PlayShake");
            Assert.That(method, Is.Not.Null, "Original camera skeleton curves must execute, rather than warn and skip.");
            var json="{\"skeleton\":{\"spine\":\"2.1.27\",\"hash\":\"\"},\"bones\":[{\"name\":\"root\"},{\"name\":\"camera\",\"parent\":\"root\"}],\"slots\":[],\"skins\":{\"default\":{}},\"animations\":{\"animation\":{\"bones\":{\"camera\":{\"translate\":[{\"time\":0},{\"time\":0.1,\"x\":20,\"y\":10},{\"time\":0.2}]}}}}}";
            var source=new SkeletonPlayerSource(json,"",new Dictionary<string,Texture2D>());
            method.Invoke(stage,new object[]{JObject.Parse("{'etty':'SHAKE','source':'test','timeScale':1}"),source});
            Call("Tick",.1f); Vector3 shaken=camera.transform.position;
            Assert.That(Vector2.Distance(shaken,Vector2.zero), Is.GreaterThan(.05f));
            Call("Tick",0f); Assert.That(camera.transform.position,Is.EqualTo(shaken));
            Call("Tick",.2f); Assert.That(camera.transform.position,Is.EqualTo(new Vector3(0,0,-10)));
            Call("Reset"); Assert.That(camera.transform.position,Is.EqualTo(new Vector3(0,0,-10)));
        }
        [Test] public void HiddenStageRetainsTheRequestedWideZoomAfterAMapConstraint()
        {
            Create(true);
            Call("Play",JObject.Parse("{'etty':'ZOOM','scale':0.25}"));
            Call("Play",JObject.Parse("{'etty':'BGSHOW','show':false}")); Call("Tick",0f);
            Assert.That(camera.orthographicSize,Is.EqualTo(20f).Within(.001f));
        }
        [TestCase("c1008", "boom_cm_power_lf", -1.5f, 0f)]
        [TestCase("c1019", "boom_cm_power_rt", 1.5f, 0f)]
        [TestCase("c1033", "coile_sk3_boom_cm", 0f, -.428f)]
        public void SourceShakeIncludesAuthoredParentTransform(string sourceOwner, string clip, float expectedX, float expectedY)
        {
            Create(false);
            var path = System.IO.Path.Combine(Application.dataPath, "Game/Modules/CharacterPresentation/Res/Characters",
                sourceOwner, "Animations/camera", clip + ".spine.json");
            var source = new SkeletonPlayerSource(File.ReadAllText(path), "", new Dictionary<string,Texture2D>());
            Call("PlayShake", new JObject { ["etty"] = "SHAKE", ["source"] = clip }, source);
            Call("Tick", .0333f);
            Assert.That(camera.transform.position.x, Is.EqualTo(expectedX).Within(.001f));
            Assert.That(camera.transform.position.y, Is.EqualTo(expectedY).Within(.001f));
            Call("Tick", 5f);
            Assert.That(camera.transform.position, Is.EqualTo(new Vector3(0f, 0f, -10f)));
        }
        [Test] public void SezHatchUsesSourceDirectionAndScaleAcrossConsecutiveWideShots()
        {
            Create(false);
            camera.aspect = 21f / 9f;
            string path = System.IO.Path.Combine(Application.dataPath, "Game/Modules/CharacterPresentation/Res/Characters/c1038",
                "Configs/stagept/c_sez_gaien_skill_03.graph.json");
            var nodes = (JArray)JObject.Parse(File.ReadAllText(path))["source"]["entities"];
            texture = new Texture2D(1024, 1024);
            Call("SetHatchTextures", (object)new[] { texture, texture, texture });

            Check(17, new Vector2(0f, 1f), 2.4f);
            Check(18, new Vector2(.7071068f, -.7071068f), 2f);
            Call("Reset");
            Assert.That(camera.transform.childCount, Is.Zero);

            void Check(int guid, Vector2 expectedHorizontalUv, float scale)
            {
                Call("Play", nodes.First(entity => (int)entity["guid"] == guid));
                var filter = camera.transform.GetChild(camera.transform.childCount - 1).GetComponent<MeshFilter>();
                var uv = filter.sharedMesh.uv;
                var right = uv[1] - uv[0];
                Assert.That(right.normalized.x, Is.EqualTo(expectedHorizontalUv.x).Within(.001f));
                Assert.That(right.normalized.y, Is.EqualTo(expectedHorizontalUv.y).Within(.001f));
                Assert.That(right.magnitude, Is.EqualTo(720f * camera.aspect / (1024f * scale)).Within(.001f));
                Assert.That((uv[3] - uv[0]).magnitude, Is.EqualTo(720f / (1024f * scale)).Within(.001f));
                Assert.That(Vector2.Distance((uv[0] + uv[2]) / 2f, Vector2.one * .5f), Is.LessThan(.001f));
                var vertices = filter.sharedMesh.vertices;
                for (int corner = 0; corner < 4; corner++)
                {
                    Vector3 point = camera.WorldToViewportPoint(filter.transform.TransformPoint(vertices[corner]));
                    Assert.That(point.x, Is.EqualTo(corner is 1 or 2 ? 1f : 0f).Within(.001f));
                    Assert.That(point.y, Is.EqualTo(corner >= 2 ? 1f : 0f).Within(.001f));
                }
            }
        }
        [Test] public void SourceFocusFollowsTheMovingVisualActor()
        {
            var target=Create(false); float baseline=camera.WorldToViewportPoint(target.position).y;
            Call("Play",JObject.Parse("{'etty':'CAM','location':11}"));
            target.position+=Vector3.up*10f; Call("Tick",.1f);
            Assert.That(camera.WorldToViewportPoint(target.position).y,Is.EqualTo(baseline).Within(.005f));
        }
        private void Call(string name,params object[] args)=>stage.GetType().GetMethod(name).Invoke(stage,args);
    }
}
