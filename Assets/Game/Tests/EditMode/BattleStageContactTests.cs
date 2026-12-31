using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace AstralOath.Tests
{
    public sealed class BattleStageContactTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        // right（bool）区分施法方向，width（int）为画幅宽度。检查暗法云层镜头里魔球与受击者的相对位置，无返回值。
        [TestCase(false, 960), TestCase(true, 960), TestCase(false, 1200), TestCase(true, 720)]
        public void SpecterOrbTravelsWithTheLiftedTarget(bool right, int width)
        {
            using var shot = new Shot("c2050", "c_tenebria_m_skill_03", right, width);
            string label = (right ? "DarkRight" : "DarkLeft") + width;
            var target = shot.Targets[0];
            var home = target.transform.position;
            var body = (Renderer)target.GetType().GetProperty("PresentationRenderer", Members).GetValue(target);
            foreach (int frame in new[] { 3, 5, 26, 47, 62, 67, 72, 77, 82, 95, 109 })
            {
                shot.SeekPlayback(frame / 15f);
                if (width == 960 || frame == 72) shot.Capture(label, frame);
                if (frame == 3)
                {
                    var hand = shot.Effect("tenebria_idle_eff");
                    Assert.That(shot.Model.TryGetBoneSkeletonPosition("eff_pos", out var anchor), Is.True);
                    Assert.That(Vector3.Distance(hand.transform.position, shot.Model.Root.transform.TransformPoint(anchor)), Is.LessThan(.02f));
                }
                if (frame == 62)
                    Assert.That(shot.World.GetComponentsInChildren<MeshRenderer>().Count(r =>
                        r.name == global::AstralOath.Client.Core.NodeLabel.Format("tenebria_idle_eff")), Is.Zero);
                if (frame != 72) continue;
                // 4.24 秒的球心 bone201 和受击轨迹 eb 来自两份独立骨骼，原始差值约 (2240,0)。
                var orb = shot.Effect("tenebria_m_sk3_b").transform.TransformPoint(new Vector3(23.2147f, 6.6327f));
                var center = shot.View(orb);
                var plate = shot.AtlasCorners(shot.Effect("tenebria_m_sk3_b").transform,
                    new Vector2(503, 1487), new Rect(261, 951, 238, 515));
                Assert.That(plate, Has.Length.EqualTo(4));
                Assert.That(plate.Min(p => p.y), Is.LessThanOrEqualTo(0f));
                Assert.That(plate.Max(p => p.y), Is.GreaterThanOrEqualTo(1f));
                Assert.That(plate.Min(p => p.x), Is.LessThanOrEqualTo(0f));
                Assert.That(plate.Max(p => p.x), Is.GreaterThanOrEqualTo(1f));
                Assert.That(Vector3.Distance(orb, body.transform.position), Is.LessThan(.08f));
                Assert.That(center.y, Is.InRange(.74f, .88f));
                Assert.That((center.x - .5f) * (right ? -1 : 1) * width, Is.InRange(215f, 295f));
            }
            Assert.That(Vector3.Distance(target.transform.position, home), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(body.transform.position, home), Is.LessThan(.01f));
            Assert.That(shot.Notes.Where(n => n.Contains("has no confirmed default location")), Is.Empty);
        }

        // id、graph、effect、ready 分别为英雄、技能、常态和准备特效的名称（string）。核对切换和隐藏时的可见性，无返回值。
        [TestCase("c2050", "c_tenebria_m_skill_03", "tenebria_idle_eff", "tenebria_idle_eff")]
        [TestCase("c1076", "c_diene_skill_03", "diene_skeff_idle_b", "diene_skeff_bi")]
        [TestCase("c2038", "c_sez_gaien_m_skill_03", "sez_gaien_m_b_idle_readyeff_f", "sez_gaien_m_b_idle_readyeff_b")]
        [TestCase("c5050", "c_tenebria_a01_skill_03", "tenebria_a01_idle_eff", "tenebria_a01_idle_eff")]
        public void HeroTurnEffectsFollowBody(string id, string graph, string effect, string ready)
        {
            using var shot = new Shot(id, graph, false, 960);
            shot.ReleaseStage();
            var actor = shot.Caster;
            var type = actor.GetType();
            var advance = type.GetMethod("AdvanceEditorPreview", Members);
            var turn = type.GetMethod("SetTurnReady", Members);
            var dt = new object[] { 1f / 30f };
            type.GetMethod("ResetReplayPose", Members).Invoke(actor, null);
            turn.Invoke(actor, new object[] { true });
            for (int i = 0; i < 75; i++) advance.Invoke(actor, dt);
            shot.Capture("Ready" + id, 0);
            Assert.That(shot.Effect(ready).enabled, Is.True);
            if (effect != ready) Assert.That(Count(effect), Is.Zero);
            turn.Invoke(actor, new object[] { false });
            for (int i = 0; i < 45; i++) advance.Invoke(actor, dt);
            if (effect != ready) Assert.That(Count(ready), Is.Zero);
            Assert.That(Count(effect), Is.EqualTo(1));
            var body = (Renderer)type.GetProperty("PresentationRenderer", Members).GetValue(actor);
            body.forceRenderingOff = true;
            advance.Invoke(actor, dt);
            Assert.That(Count(effect), Is.Zero);
            body.forceRenderingOff = false;
            advance.Invoke(actor, dt);
            Assert.That(Count(effect), Is.EqualTo(1));

            // name 是挂件名（string），返回当前可见的实例个数（int）。
            int Count(string name) => shot.World.GetComponentsInChildren<MeshRenderer>().Count(r =>
                r.name == global::AstralOath.Client.Core.NodeLabel.Format(name) && r.enabled && !r.forceRenderingOff);
        }

        // id 是英雄，graph 是演出，effect 是待机附加特效名（string）。进入待机后仅保留一个正确的手持物，返回 void。
        [TestCase("c2050", "c_tenebria_m_skill_03", "tenebria_idle_eff")]
        [TestCase("c1076", "c_diene_skill_03", "diene_skeff_idle_f")]
        [TestCase("c1050", "c_tenebria_skill_03", "tenebria_idle_eff")]
        public void HeroIdleKeepsHandEffects(string id, string graph, string effect)
        {
            using var shot = new Shot(id, graph, false, 960);
            shot.ReleaseStage();
            var actor = shot.Caster;
            var type = actor.GetType();
            type.GetMethod("ResetReplayPose", Members).Invoke(actor, null);
            for (int i = 0; i < 50; i++)
                type.GetMethod("AdvanceEditorPreview", Members).Invoke(actor, new object[] { 1f / 30f });
            shot.Capture("Idle" + id, 0);
            // 无参数，返回当前挂件数量。受击后再进待机不能叠出第二份挂件。
            int Visible() => shot.World.GetComponentsInChildren<MeshRenderer>().Count(r =>
                r.name == global::AstralOath.Client.Core.NodeLabel.Format(effect) && r.enabled && !r.forceRenderingOff);
            Assert.That(Visible(), Is.EqualTo(1));
            type.GetMethod("PlayBattleAnimation", Members).Invoke(actor, new object[] { "attacked" });
            type.GetMethod("ResetReplayPose", Members).Invoke(actor, null);
            for (int i = 0; i < 50; i++)
                type.GetMethod("AdvanceEditorPreview", Members).Invoke(actor, new object[] { 1f / 30f });
            Assert.That(Visible(), Is.EqualTo(1));
        }

        [TestCase("c5071", "c_bellona_a01_skill_01")]
        [TestCase("c5071", "c_bellona_a01_skill_02")]
        [TestCase("c2018", "c_iterre_m_skill_01")]
        [TestCase("c2018", "c_iterre_m_skill_02")]
        [TestCase("c2018", "c_iterre_m_skill_03")]
        [TestCase("c2033", "c_collie_m_skill_01")]
        public void HandledHitDoesNotReportMissingListener(string id, string graph)
        {
            using var shot=new Shot(id,graph,false,960);
            Assert.That(shot.Notes.Where(note=>note.Contains("Missing source event")), Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ElenaSkyDoesNotAttachToThePrimaryTarget(bool right)
        {
            using var shot = new Shot("c1091", "c_elena_skill_03", right, 960, true);
            shot.SeekPlayback(3.6f);
            var sky = shot.Effect("ellena_sk03_eff_02").transform;
            var star = shot.View(sky.TransformPoint(Vector3.up * 9.3226f));
            Assert.That(star.x, Is.EqualTo(.5f).Within(.025f));
            Assert.That(star.y, Is.EqualTo(.78f).Within(.04f));
            if (!right) shot.Capture("Elena");
            shot.SeekStage(shot.MainEnd - .01f);
            Assert.That(shot.Notes.Where(note => note.Contains("has no confirmed default location")), Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ElenaHealingBurstUsesThePartyShot(bool right)
        {
            using var shot = new Shot("c1091", "c_elena_skill_02", right, 960, true);
            shot.SeekPlayback(34f / 15f);
            var burst = shot.View(shot.Effect("ellena_sk02_eff_target").transform.position);
            Assert.That(burst.x, Is.InRange(.04f, .96f));
            Assert.That(burst.y, Is.InRange(.05f, .95f));
            if (!right) shot.Capture("ElenaHeal");
            shot.SeekStage(shot.MainEnd - .01f);
            Assert.That(shot.Notes.Where(note => note.Contains("has no confirmed default location")), Is.Empty);
        }

        [Test]
        public void VioletStageNotesStayAvailableWithoutRuntimeWarningSpam()
        {
            var warnings = new System.Collections.Generic.List<string>();
            void Watch(string message, string trace, LogType level)
            {
                if (level == LogType.Warning && message.StartsWith("c_violetto_m_skill_03:", StringComparison.Ordinal))
                    warnings.Add(message);
            }
            Application.logMessageReceived += Watch;
            try
            {
                using var shot = new Shot("c2074", "c_violetto_m_skill_03", false, 960);
                foreach (string note in new[] { "source LAYOUT", "source MOVE", "COLOR_BLEND" })
                {
                    Assert.That(shot.Notes.Any(message => message.Contains(note)), Is.True, note);
                    Assert.That(warnings.Any(message => message.Contains(note)), Is.False, note);
                }
            }
            finally { Application.logMessageReceived -= Watch; }
        }

        // 复现战斗中已支持的合成路径。string id 是施法模板，string graph 是演出标识，string note 是应检查的诊断关键字。
        // 返回 void，确认整段演出可正常结束，已处理的定位或同层合成不会刷屏。
        [TestCase("c1112", "c_politis_skill_03", "EFFECT 26")]
        [TestCase("c1103", "c_celine_skill_02", "EFFECT 45")]
        [TestCase("c1091", "c_elena_skill_03", "NODE_ANI 11")]
        [TestCase("c1109", "c_landy_skill_03", "EFFECT 23")]
        [TestCase("c2065", "c_surin_m_skill_03", "EFFECT 46")]
        [TestCase("c1018", "c_iterre_skill_01", "SHOT 13")]
        [TestCase("c2015", "c_baal_m_skill_02", "EFFECT 10")]
        [TestCase("c2015", "c_baal_m_skill_03", "EFFECT 33")]
        [TestCase("c3013", "c_doublesword_wind_skill_02", "Fire")]
        [TestCase("c3003", "c_onehanded_wind_skill_03", "Fire")]
        public void CoveredStageCuesKeepTheConsoleClear(string id, string graph, string note)
        {
            var warnings = new System.Collections.Generic.List<string>();
            // 记录当前技能的警告。string message 为消息，string trace 为堆栈，LogType level 为级别，返回 void。
            void Watch(string message, string trace, LogType level)
            {
                if (level == LogType.Warning && message.StartsWith(graph + ":", StringComparison.Ordinal))
                    warnings.Add(message);
            }
            Application.logMessageReceived += Watch;
            try
            {
                using var shot = new Shot(id, graph, false, 960, id is "c1112" or "c1091" or "c1109" or "c2065" || graph == "c_baal_m_skill_02");
                if (id is "c1109" or "c2065" or "c1018" or "c2015" or "c3013" or "c3003") shot.Capture(graph);
                shot.SeekStage(shot.MainEnd - .01f);
                if (id == "c1018")
                    Assert.That(shot.Notes.Any(message => message.Contains("SHOT 13 uses the target bounds")), Is.True);
                if (id == "c1091")
                    Assert.That(shot.Notes.Any(message => message.Contains("reconstructed screen-center pivot")), Is.True);
                Assert.That(warnings, Is.Empty);
                Assert.That(shot.Notes.Where(message => message.Contains("External source plane rejected") ||
                    message.Contains("Mixed screen/actor") || message.Contains(note + " has no confirmed default location")), Is.Empty);
            }
            finally { Application.logMessageReceived -= Watch; }
        }

        // string id 为施法模板，string graph 为原始技能图。返回 void，逐段执行并确认已核对的遮幕关系不再触发整个域的回退。
        [TestCase("c5071", "c_bellona_a01_skill_03")]
        [TestCase("c2042", "c_tywin_m_skill_03")]
        [TestCase("c2065", "c_surin_m_skill_03")]
        [TestCase("c1102", "c_roenna_skill_03")]
        public void KnownClosingPlanesKeepTheirSourceLayers(string id, string graph)
        {
            using var shot = new Shot(id, graph, false, 960, true);
            if (id != "c2065") shot.Capture(id);
            shot.SeekStage(shot.MainEnd - .01f);
            Assert.That(shot.Notes.Where(message => message.Contains("External source plane rejected")), Is.Empty);
        }

        // string targetId 是受击模板，string reaction 是期望使用的原生动作。返回 void，验证首选片段、回退及收尾释放。
        [TestCase("c1054", "attacked")]
        [TestCase("c1001", "attacked_damage")]
        public void VioletImpactUsesTheAvailableReaction(string targetId, string reaction)
        {
            using var shot = new Shot("c2074", "c_violetto_m_skill_03", false, 960, targetId: targetId);
            var target = shot.Targets.Single();
            var player = (AstralOath.Client.Skeletons.ISkeletonPlayer)target.GetType().GetField("player", Members).GetValue(target);
            var owner = target.GetType().GetProperty("SourceReactionOwner", Members);
            bool seen = false;
            for (int i = 0; i <= 30; i++)
            {
                shot.SeekStage(1.45f + i * .025f);
                if (owner.GetValue(target) == null) continue;
                Assert.That(player.CurrentAnimation, Is.EqualTo(reaction));
                seen = true;
                break;
            }
            Assert.That(seen, Is.True, "命中时必须接管目标的受击动作。");
            Assert.That(shot.Notes.Where(message => message.Contains("is absent on")), Is.Empty);
            shot.ReleaseStage();
            Assert.That(owner.GetValue(target), Is.Null);
        }

        [Test]
        public void MaidChloeReturnsWithoutCameraSnap()
        {
            using var shot = new Shot("c2049", "c_chloe_m_skill_03", false, 960);
            var body = (Renderer)shot.Caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(shot.Caster);
            Vector3 camera = default;
            for (int i = 0; i <= 24; i++)
            {
                float time = shot.MainEnd - 1.45f + i * .05f;
                shot.SeekStage(time);
                shot.Capture("Maid", i);
                if (i > 0)
                    Assert.That(Vector3.Distance(camera, shot.Camera.transform.position), Is.LessThan(.55f),
                        $"Unexpected camera step at {time:F3}");
                camera = shot.Camera.transform.position;
                if (time > 3.23f && time < 3.34f)
                {
                    float dx = Mathf.Abs(shot.View(body.bounds.center).x - shot.View(shot.Caster.transform.position).x);
                    Assert.That(body.forceRenderingOff || dx < .04f, Is.True, $"Visible off-axis caster at {time:F3}");
                }
                if (time > 3.6f)
                {
                    Assert.That(body.forceRenderingOff, Is.False);
                    Assert.That(shot.View(body.bounds.center).x, Is.EqualTo(shot.View(shot.Caster.transform.position).x).Within(.04f));
                }
            }
            shot.ReleaseStage();
            Assert.That(body.forceRenderingOff, Is.False);
        }

        // right 为镜像阵营。返回 void，检查冲上岩台时人、蓝焰与落脚的平台共用施法者原点。
        [TestCase(false), TestCase(true)]
        public void AdventurerRasClimbsHisOwnRockAndRecoversUnderCover(bool right)
        {
            using var shot = new Shot("c5001", "c_ras_c_skill_03", right, 960, true);
            shot.SeekStage(.65f);
            var rock = shot.Effect("ras_c_sk3_1eff_b");
            float offset = Vector2.Distance(shot.Caster.transform.position, rock.transform.position);
            if (!right) shot.Capture("RasRock", 0);
            shot.SeekStage(1.1f);
            if (!right) shot.Capture("RasRock", 1);
            Assert.That(offset, Is.LessThan(.01f), "岩台不能跟随敌方槽位");
            float rockTop = shot.View(shot.Model.Root.transform.position).y;
            Assert.That(rockTop, Is.InRange(.46f, .66f), "落脚位置应贴合岩台顶端");
            shot.SeekStage(4.24f);
            Assert.That(shot.Model.CurrentAnimation, Is.EqualTo("idle"));
            var body = (Renderer)shot.Caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(shot.Caster);
            Assert.That(Mathf.Abs(shot.View(body.bounds.center).x - shot.View(shot.Caster.transform.position).x), Is.LessThan(.018f));
        }

        // right 为镜像阵营。返回 void，黑场后首个可见帧已在本阵，直到待机交接不再平移。
        [TestCase(false), TestCase(true)]
        public void SurinReturnsDuringTheCutAndStaysInFormation(bool right)
        {
            using var shot = new Shot("c2065", "c_surin_m_skill_03", right, 960, true);
            var home = shot.Caster.transform.localPosition;
            shot.SeekStage(3.9f);
            Assert.That(Vector3.Distance(shot.Caster.transform.localPosition, home), Is.GreaterThan(1f));
            for (int i = 0; i <= 46; i++)
            {
                shot.SeekStage(4.3f + i / 60f);
                if (!right && i % 10 == 0) shot.Capture("SurinReturn", i);
                Assert.That(Vector3.Distance(shot.Caster.transform.localPosition, home), Is.LessThan(.01f), $"回场第 {i} 帧");
                Assert.That(shot.Model.CurrentAnimation, Is.EqualTo("idle"));
            }
        }

        // id、graph、head 是角色、技能与头部骨骼，right 为镜像阵营。落地后追踪待机混合，不依赖武器外接框。
        [TestCase("c1017", "c_acha_skill_01", "Head", false), TestCase("c1017", "c_acha_skill_01", "Head", true)]
        [TestCase("c1062", "c_angelica_skill_01", "head", false), TestCase("c1062", "c_angelica_skill_01", "head", true)]
        public void HealersLandAndBlendToIdleAtHome(string id, string graph, string head, bool right)
        {
            using var shot = new Shot(id, graph, right, 960);
            var home = shot.Caster.transform.localPosition;
            shot.IncludeRecovery();
            Vector3 prior = default;
            for (int i = 0; i <= 18; i++)
            {
                shot.SeekStage(shot.MainEnd - .125f + i / 60f);
                if (!right && i % 3 == 0) shot.Capture(id + "Idle", i);
                Assert.That(shot.Model.TryGetBoneSkeletonPosition(head, out var bone), Is.True);
                var center = shot.View(shot.Model.Root.transform.TransformPoint(bone));
                if (i >= 8) Assert.That(Vector3.Distance(shot.Caster.transform.localPosition, home), Is.LessThan(.01f));
                if (i > 0) Assert.That(Vector2.Distance(center, prior), Is.LessThan(.024f), $"落地第 {i} 帧");
                if (i >= 4) Assert.That(Mathf.Abs(center.x - prior.x) * 960f, Is.LessThan(5f), $"待机前第 {i} 帧横移");
                prior = center;
            }
            Assert.That(shot.Model.CurrentAnimation, Is.EqualTo("idle"));
        }

        // id、graph 是 string 角色与技能图，right、all 是 bool 镜像与全体目标。返回 void，画外的动作不能在回场时重新混入。
        [TestCase("c1015", "c_baal_skill_03", false, true), TestCase("c1015", "c_baal_skill_03", true, true)]
        [TestCase("c1024", "c_iseria_skill_01_2", false, false), TestCase("c1024", "c_iseria_skill_01_2", true, false)]
        public void OffscreenIdleClearsLastPose(string id, string graph, bool right, bool all)
        {
            using var shot = new Shot(id, graph, right, 960, all);
            var caster = shot.Caster;
            var body = (Renderer)caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(caster);
            float idle = shot.Cues.Last(c => (string)c.Node["etty"] == "IDLE").At;
            shot.SeekStage(idle - .025f);
            var before = body.bounds;
            Assert.That(shot.View(before.max).x < 0f || shot.View(before.min).x > 1f, Is.True, "动作应完全离开画面");
            shot.SeekStage(idle + .001f);
            Assert.That(shot.Model.CurrentAnimation, Does.Contain("idle"));
            Vector3 firstCenter = body.bounds.center - caster.transform.position;
            float firstWidth = body.bounds.size.x;
            shot.SeekStage(idle + .175f);
            var settled = body.bounds;
            Assert.That(Vector3.Distance(firstCenter, settled.center - caster.transform.position), Is.LessThan(.2f), "残留攻击姿势");
            Assert.That(firstWidth, Is.LessThan(settled.size.x * 1.3f), "回场瞬间拉伸武器");
        }

        // id、graph 为 string 角色与技能图，right 为 bool 镜像阵营。返回 void，验证镜头回移与角色、影子同步归位。
        [TestCase("c1005", "c_mercedes_skill_03", false), TestCase("c1005", "c_mercedes_skill_03", true)]
        public void VisibleLayoutReturnsWithCamera(string id, string graph, bool right)
        {
            using var shot = new Shot(id, graph, right, 960, true);
            var actor = shot.Caster.transform;
            var shadow = (Transform)shot.Caster.GetType().GetProperty("PresentationShadow", Members).GetValue(shot.Caster);
            Vector3 home = actor.position;
            Vector3 ground = shadow.position;
            var cue = shot.Cues.Last(c => (string)c.Node["etty"] == "LAYOUT" && (int?)c.Node["mode"] == 1);
            Assert.That(cue.Duration, Is.GreaterThan(.05f));
            shot.SeekStage(cue.At - .01f);
            Vector3 offset = actor.position - home;
            Assert.That(offset.magnitude, Is.GreaterThan(1f));
            Vector2 previous = shot.View(actor.position);
            for (int step = 0; step <= 10; step++)
            {
                shot.SeekStage(cue.At + cue.Duration * step / 10f);
                Vector3 remaining = actor.position - home;
                Assert.That(Vector3.Distance(remaining, shadow.position - ground), Is.LessThan(.01f), "影子脱离角色");
                if (step == 0) Assert.That(remaining.magnitude, Is.GreaterThan(offset.magnitude * .92f), "布局切换首帧已瞬移");
                if (step == 5) Assert.That(remaining.magnitude / offset.magnitude, Is.InRange(.32f, .68f));
                Vector2 current = shot.View(actor.position);
                Assert.That(Mathf.Abs(current.x - previous.x), Is.LessThan(.04f), $"镜头回移第 {step} 帧");
                previous = current;
            }
            Assert.That(Vector3.Distance(actor.position, home), Is.LessThan(.01f));
            Assert.That(Vector3.Distance(shadow.position, ground), Is.LessThan(.01f));
            shot.SeekStage(shot.MainEnd - .01f);
            Assert.That(Vector3.Distance(actor.position, home), Is.LessThan(.01f));
            Assert.That(shot.Model.CurrentAnimation, Does.Contain("idle"));
        }

        // id 和 graph 为 string 角色与招式，左右阵营用同一个原图。返回 void，确认回场时身体与影子都已复位，尾部不再跳回。
        [TestCase("c1015", "c_baal_skill_03")]
        [TestCase("c1027", "c_charles_skill_03"), TestCase("c1053", "c_basar_skill_03")]
        [TestCase("c1065", "c_surin_skill_03"), TestCase("c1070", "c_krau_skill_02")]
        [TestCase("c1070", "c_krau_skill_03"), TestCase("c1070", "c_krau_skill_03_2")]
        [TestCase("c1080", "c_pavel_skill_03"), TestCase("c1085", "c_kawazu_skill_03")]
        [TestCase("c1086", "c_kawana_skill_03"), TestCase("c1095", "c_lilivett_skill_03")]
        [TestCase("c1105", "c_elphelt_skill_03"), TestCase("c2002", "c_cecilia_m_03")]
        [TestCase("c2009", "c_charlotte_m_skill_03")]
        [TestCase("c2038", "c_sez_gaien_m_skill_03"), TestCase("c2042", "c_tywin_m_skill_03")]
        [TestCase("c2053", "c_basar_m_skill_03"), TestCase("c2065", "c_surin_m_skill_03")]
        [TestCase("c2074", "c_violetto_m_skill_03"), TestCase("c4001", "c_onehanded_fire_c_skill_03")]
        [TestCase("c4035", "c_spear_dark_c_skill_03"), TestCase("c4071", "c_banshee_fire_c_skill_03")]
        public void LayoutResetReturnsTheCasterBeforeTheLastEffect(string id, string graph)
        {
            foreach (bool right in new[] { false, true })
            {
                using var shot = new Shot(id, graph, right, 960);
                var home = shot.Caster.transform.localPosition;
                var shadow = (Transform)shot.Caster.GetType().GetProperty("PresentationShadow", Members).GetValue(shot.Caster);
                Assert.That(shadow, Is.Not.Null);
                var shadowHome = shadow.position;
                float reset = shot.LastLayoutReset;
                foreach (float time in new[] { reset + .001f, Mathf.Max(reset, shot.MainEnd - .02f), shot.MainEnd + .01f })
                {
                    shot.SeekStage(time);
                    string label = $"{graph} right={right} reset={reset:F3} t={time:F3}";
                    Assert.That(Vector3.Distance(shot.Caster.transform.localPosition, home), Is.LessThan(.01f), label);
                    Assert.That(Vector3.Distance(shadow.position, shadowHome), Is.LessThan(.01f), "影子 " + label);
                }
            }
        }

        // right 为 bool，验证左右阵营。返回 void，流浪者席可升空后只拍中箭者，回到战场时再显示待机人物及影子。
        [TestCase(false), TestCase(true)]
        public void SilkStaysHiddenDuringTheTargetShot(bool right) =>
            CheckTargetShot("c2004", "c_silk_m_skill_03", right, false, 1.2f);

        // id、graph 是 string 角色和演出图，right 为 bool 镜像，all 为 bool 全体目标，time 为 float 回待机后的首个采样秒数。
        // 返回 void，校验原版单体和群体受击镜头中均不应有施法者待机模型。
        [TestCase("c1011", "c_karin_skill_03", false, false, 4.4f)]
        [TestCase("c1011", "c_karin_skill_03", true, false, 4.4f)]
        [TestCase("c1046", "c_lidica_skill_03", false, false, 3.55f)]
        [TestCase("c1046", "c_lidica_skill_03", true, false, 3.55f)]
        [TestCase("c5004", "c_mercedes_a01_skill_03", false, true, 2.55f)]
        [TestCase("c5004", "c_mercedes_a01_skill_03", true, true, 2.55f)]
        public void CasterStaysHiddenDuringTheTargetShot(string id, string graph, bool right, bool all, float time) =>
            CheckTargetShot(id, graph, right, all, time);

        // id、graph 为 string 角色和演出图，right、all 为 bool 镜像和全体目标，time 为 float 受击镜头起始采样秒数。
        // 返回 void，依次检查起手、受击时及恢复后的角色和影子。
        private static void CheckTargetShot(string id, string graph, bool right, bool all, float time)
        {
            using var shot = new Shot(id, graph, right, 960, all);
            var caster = shot.Caster;
            var body = (Renderer)caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(caster);
            var shadow = ((Transform)caster.GetType().GetProperty("PresentationShadow", Members).GetValue(caster)).GetComponent<Renderer>();
            var enemy = shot.Targets[0];
            var target = (Renderer)enemy.GetType().GetProperty("PresentationRenderer", Members).GetValue(enemy);
            shot.SeekStage(.6f);
            Assert.That(body.enabled, Is.True);
            if (id == "c1011")
            {
                shot.SeekStage(3.7f);
                Assert.That(body.enabled, Is.True, "最后一刀结束前仍应可见");
            }
            if (id == "c5004")
            {
                shot.SeekStage(2.08f);
                Assert.That(body.enabled, Is.True, "横移前段需保留施法动作");
            }
            foreach (float at in new[] { time, (time + shot.LastLayoutReset) * .5f, shot.LastLayoutReset - .05f })
            {
                shot.SeekStage(at);
                Assert.That(body.enabled, Is.False, $"施法者提前出现在受击镜头 {at:F2}");
                Assert.That(shadow.enabled, Is.False);
                Assert.That(target.enabled, Is.True);
            }
            shot.SeekStage(shot.LastLayoutReset + .02f);
            Assert.That(body.enabled, Is.True);
            Assert.That(shadow.enabled, Is.True);
            Assert.That(shot.Model.CurrentAnimation, Does.Contain("idle"));
        }

        // right 为 bool 阵营镜像。返回 void，核对铃儿切入前后的奔跑位置，退场时保留空场镜头。
        [TestCase(false), TestCase(true)]
        public void MoonlightRunStaysInFrameAcrossCutin(bool right)
        {
            using var shot = new Shot("c2054", "c_ring_m_skill_03", right, 960, false, "preview.slime");
            var caster = shot.Caster;
            var body = (Renderer)caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(caster);
            Vector3 slot = caster.transform.position;
            foreach (float t in new[] { 2.367f, 2.432f, 2.59f })
            {
                shot.SeekStage(t);
                Vector3 p = shot.View(body.bounds.center);
                TestContext.WriteLine($"铃儿跑动 right={right} t={t:F3} center={p.x:F3}, {p.y:F3}");
                Assert.That(right ? 1f - p.x : p.x, Is.InRange(.53f, .75f));
                Assert.That(p.y, Is.InRange(.25f, .58f));
                Assert.That(body.enabled, Is.True);
            }
            shot.SeekStage(3.6f);
            var exit = shot.View(body.bounds.center);
            Assert.That(right ? 1f - exit.x : exit.x, Is.LessThan(-.05f));
            shot.SeekStage(shot.MainEnd + .02f);
            Assert.That(Vector3.Distance(slot, body.transform.position), Is.LessThan(.01f));
        }

        // id、graph 为 string 角色及技能图，right 为 bool 阵营镜像。返回 void，跟拍连段里的施法者与对手都应在画面内。
        [TestCase("c1092", "c_sol_skill_02", false), TestCase("c1092", "c_sol_skill_02", true)]
        [TestCase("c1093", "c_baiken_skill_02", false), TestCase("c1093", "c_baiken_skill_02", true)]
        public void DuelBodiesStayInsideTheAttackShot(string id, string graph, bool right)
        {
            using var shot = new Shot(id, graph, right, 960, false, right ? "c1001" : "preview.slime");
            var actors = new[] { shot.Caster, shot.Targets.Single() };
            var bodies = actors.Select(actor =>
                (Renderer)actor.GetType().GetProperty("PresentationRenderer", Members).GetValue(actor)).ToArray();
            var slots = actors.Select(actor => actor.transform.position).ToArray();
            var hits = shot.Cues.Where(c => (string)c.Node["etty"] == "HIT").ToArray();
            Assert.That(hits.Length, Is.EqualTo(id == "c1092" ? 11 : 7));
            foreach (var hit in hits)
            {
                shot.SeekStage(hit.At);
                foreach (var body in bodies)
                {
                    Vector3 p = shot.View(body.bounds.center);
                    string label = $"{graph} right={right} t={hit.At:F3} {body.name} {p.x:F3}, {p.y:F3}";
                    TestContext.WriteLine(label);
                    Assert.That(p.x, Is.InRange(.02f, .98f), label);
                    Assert.That(p.y, Is.InRange(.02f, .98f), label);
                }
            }
            shot.SeekStage(shot.MainEnd + .02f);
            for (int i = 0; i < slots.Length; i++)
            {
                Assert.That(Vector3.Distance(slots[i], actors[i].transform.position), Is.LessThan(.01f));
                Assert.That(Vector3.Distance(slots[i], bodies[i].transform.position), Is.LessThan(.01f));
            }
        }

        // id、graph 为 string 角色及技能图，right 为 bool 镜像方向。返回 void，命中段目标在画内，保留终段主动飞出轨迹。
        [TestCase("c4035", "c_spear_dark_c_skill_03", false), TestCase("c4035", "c_spear_dark_c_skill_03", true)]
        [TestCase("c4073", "c_banshee_wind_c_skill_03", false), TestCase("c4073", "c_banshee_wind_c_skill_03", true)]
        public void DisplacedVictimStaysDuringBurst(string id, string graph, bool right)
        {
            using var shot = new Shot(id, graph, right, 960, false, "preview.slime");
            var actor = shot.Targets.Single();
            var body = (Renderer)actor.GetType().GetProperty("PresentationRenderer", Members).GetValue(actor);
            // 萝里娜在第 0 帧已移动受击模型。阵位根保持不动，不能用移动后的模型作为归位基准。
            var slot = actor.transform.position;
            var hits = id == "c4035" ? new[] { 2.8f, 3f, 3.1f, 3.2f, 3.3f } : new[] { 3.166f, 3.366f, 3.566f, 3.666f };
            foreach (float t in hits)
            {
                shot.SeekStage(t);
                Vector3 p = shot.View(body.bounds.center);
                string label = $"{graph} right={right} t={t:F3} center={p.x:F3}, {p.y:F3}";
                TestContext.WriteLine(label);
                Assert.That(p.x, Is.InRange(.08f, .92f), label);
                Assert.That(p.y, Is.InRange(.08f, .94f), label);
            }
            shot.SeekStage(shot.MainEnd + .02f);
            Assert.That(Vector3.Distance(slot, actor.transform.position), Is.LessThan(.01f));
            Assert.That(Vector3.Distance(slot, body.transform.position), Is.LessThan(.01f));
        }

        // right 为 bool 镜像方向。返回 void，核对璐璐卡追赶单人目标时的接触点与二次抛飞。
        [TestCase(false), TestCase(true)]
        public void ModelLulucaReachesHerVictimBeforeTheBlast(bool right)
        {
            using var shot = new Shot("c2082", "c_luluka_m_skill_03", right, 960, false, "preview.slime");
            var enemy = shot.Targets.Single();
            var target = (Renderer)enemy.GetType().GetProperty("PresentationRenderer", Members).GetValue(enemy);
            var caster = (Renderer)shot.Caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(shot.Caster);
            var slot = target.transform.position;
            foreach (float t in new[] { 4.89f, 5.13f, 5.42f, 5.96f })
            {
                shot.SeekStage(t);
                var p = shot.View(target.bounds.center);
                float x = right ? 1f - p.x : p.x;
                TestContext.WriteLine($"璐璐卡 right={right} t={t:F3} center={x:F3}, {p.y:F3}");
                Assert.That(p.y, Is.InRange(.15f, .85f));
                if (t < 5.15f)
                {
                    Assert.That(x, Is.InRange(.08f, .38f));
                    Assert.That(Mathf.Abs(caster.transform.position.x - target.transform.position.x), Is.LessThan(.2f));
                }
                else Assert.That(x, Is.InRange(.35f, .65f));
            }
            shot.SeekStage(shot.MainEnd + .02f);
            Assert.That(Vector3.Distance(slot, target.transform.position), Is.LessThan(.01f));
        }

        // id、graph 为 string 角色及技能图，right 为 bool 阵营镜像。返回 void，核对射线扫过时的整组受击站位及结束归位。
        [TestCase("c1081", "c_ceris_skill_03", false), TestCase("c1081", "c_ceris_skill_03", true)]
        [TestCase("c2024", "c_iseria_m_skill_03", false), TestCase("c2024", "c_iseria_m_skill_03", true)]
        [TestCase("c2070", "c_krau_m_skill_03", false), TestCase("c2070", "c_krau_m_skill_03", true)]
        [TestCase("c2072", "c_secrete_m_skill_03", false), TestCase("c2072", "c_secrete_m_skill_03", true)]
        [TestCase("c5016", "c_yupine_a01_skill_03", false), TestCase("c5016", "c_yupine_a01_skill_03", true)]
        public void FormationRemainsUnderTheBeam(string id, string graph, bool right)
        {
            using var shot = new Shot(id, graph, right, 960, true, "preview.slime");
            var bodies = shot.Targets.Select(actor =>
                (Renderer)actor.GetType().GetProperty("PresentationRenderer", Members).GetValue(actor)).ToArray();
            Assert.That(bodies.Length, Is.GreaterThan(1));
            // 度假风优芬妮的首条阵型位移在 Begin 时已经生效，以每个角色自己的阵位根为准。
            var slots = shot.Targets.Select(actor => actor.transform.position).ToArray();
            var times = id switch
            {
                "c1081" => new[] { 3.034f, 3.634f, 4.37f },
                "c5016" => new[] { 1.5f, 1.6f, 1.7f },
                "c2070" => new[] { 4.9f, 5.1f, 5.3f },
                "c2072" => new[] { 5.477f, 5.877f, 6.477f },
                _ => new[] { 3.843f, 5.21f, 5.61f, 6.21f }
            };
            foreach (float t in times)
            {
                shot.SeekStage(t);
                var points = bodies.Select(body => shot.View(body.bounds.center)).ToArray();
                float x = points.Average(p => right ? 1f - p.x : p.x), y = points.Average(p => p.y);
                string label = $"{graph} right={right} t={t:F3} center={x:F3}, {y:F3}";
                TestContext.WriteLine(label);
                Assert.That(x, Is.InRange(.18f, .70f), label);
                Assert.That(y, Is.InRange(.20f, .72f), label);
                Assert.That(points.All(p => p.x > .04f && p.x < .96f), Is.True, label);
                Assert.That(points.Max(p => p.x) - points.Min(p => p.x), Is.GreaterThan(.006f), label);
            }
            shot.SeekStage(shot.MainEnd + .02f);
            for (int i = 0; i < slots.Length; i++)
            {
                Assert.That(Vector3.Distance(slots[i], shot.Targets[i].transform.position), Is.LessThan(.01f));
                Assert.That(Vector3.Distance(slots[i], bodies[i].transform.position), Is.LessThan(.01f));
            }
        }

        // graph 为 string 技能图，right 为 bool 镜像阵营。返回 void，白幕褪去时不应先在远端显示待机人物。
        [TestCase("c_krau_skill_03", false), TestCase("c_krau_skill_03", true)]
        [TestCase("c_krau_skill_03_2", false), TestCase("c_krau_skill_03_2", true)]
        public void KrauDoesNotReappearAtTheParkedPosition(string graph, bool right)
        {
            using var shot = new Shot("c1070", graph, right, 960);
            var actor = shot.Caster;
            var body = (Renderer)actor.GetType().GetProperty("PresentationRenderer", Members).GetValue(actor);
            var shadow = ((Transform)actor.GetType().GetProperty("PresentationShadow", Members).GetValue(actor)).GetComponent<Renderer>();
            Vector3 home = actor.transform.position;
            float idle = shot.Cues.Last(c => (string)c.Node["etty"] == "IDLE").At;
            shot.SeekStage(idle - .035f);
            Assert.That(body.enabled, Is.True, "冲出画面前仍须保留动作");
            shot.SeekStage(shot.LastLayoutReset - .03f);
            Assert.That(body.enabled, Is.False, "镜头拉远时露出了场外的待机人物");
            Assert.That(shadow.enabled, Is.False);
            shot.SeekStage(shot.LastLayoutReset + .03f);
            Assert.That(body.enabled, Is.True);
            Assert.That(shadow.enabled, Is.True);
            Assert.That(Vector3.Distance(actor.transform.position, home), Is.LessThan(.01f));
        }

        // id、graph、target 为 string 施法者、技能图和受击者。返回 void，冲撞和抛飞每段命中均应保留画内目标。
        [TestCase("c1070", "c_krau_skill_02", "preview.slime"), TestCase("c1070", "c_krau_skill_02", "c1001")]
        [TestCase("c1065", "c_surin_skill_02", "preview.slime"), TestCase("c1065", "c_surin_skill_02", "c1001")]
        [TestCase("c2047", "c_ken_m_skill_02", "preview.slime")]
        [TestCase("c1103", "c_celine_skill_02", "preview.slime"), TestCase("c1103", "c_celine_skill_02", "c1001")]
        public void ChargeKeepsVictimInFrame(string id, string graph, string target)
        {
            foreach (bool right in new[] { false, true })
            {
                using var shot = new Shot(id, graph, right, 960, false, target);
                var enemy = shot.Targets[0];
                var body = (Renderer)enemy.GetType().GetProperty("PresentationRenderer", Members).GetValue(enemy);
                var start = body.transform.position;
                var hits = shot.Cues.Where(c => (string)c.Node["etty"] == "HIT").ToArray();
                Assert.That(hits.Length, Is.GreaterThanOrEqualTo(5));
                foreach (var hit in hits)
                {
                    shot.SeekStage(hit.At);
                    Vector3 center = shot.View(body.bounds.center);
                    string label = $"{graph} right={right} t={hit.At:F3} center={center.x:F3}, {center.y:F3}";
                    TestContext.WriteLine(label);
                    Assert.That(center.x, Is.InRange(.05f, .95f), label);
                    Assert.That(center.y, Is.InRange(.05f, .95f), label);
                }
                shot.SeekStage(shot.MainEnd + .02f);
                Assert.That(Vector3.Distance(body.transform.position, start), Is.LessThan(.01f), "击飞后应回到原位");
            }
        }

        // right 为 bool 阵营镜像，target 为 string 受击者标识。返回 void，检查七次腾空命中与落地，不改动阵型位置。
        [TestCase(false, "preview.slime"), TestCase(true, "preview.slime")]
        [TestCase(false, "c1001"), TestCase(true, "c1001")]
        public void KenKeepsEachKickInFrame(bool right, string target)
        {
            using var shot = new Shot("c1047", "c_ken_skill_02", right, 960, false, target);
            var enemy = shot.Targets[0];
            var body = (Renderer)enemy.GetType().GetProperty("PresentationRenderer", Members).GetValue(enemy);
            var start = body.transform.position;
            var slot = enemy.transform.position;
            var hits = shot.Cues.Where(c => (string)c.Node["etty"] == "HIT").ToArray();
            Assert.That(hits.Length, Is.EqualTo(7));
            foreach (var hit in hits)
            {
                shot.SeekStage(hit.At);
                Vector3 center = shot.View(body.bounds.center);
                TestContext.WriteLine($"肯恩命中 {hit.At:F3} 受击中心 {center.x:F3}, {center.y:F3}");
                Assert.That(center.y, Is.InRange(.25f, .93f), $"命中时目标离开画面 {hit.At:F3}");
                Assert.That(Mathf.Abs(center.x - .5f), Is.LessThan(.2f));
                Assert.That(Vector3.Distance(slot, enemy.transform.position), Is.LessThan(.001f));
            }
            shot.SeekStage(shot.MainEnd + .02f);
            Assert.That(Vector3.Distance(body.transform.position, start), Is.LessThan(.01f), "击飞结束后应回到原位");
        }

        // id、graph 为 string 角色与技能，takeoff、duration 为 float 起跳时刻与空中时长。返回 void，直线回跳不应等到落地瞬移。
        [TestCase("c1101", "c_chou_skill_02", 3.3333f, .4f)]
        [TestCase("c2003", "c_rose_m_skill_02", 2.4666f, .2333f)]
        public void StraightReturnUsesJumpWindow(string id, string graph, float takeoff, float duration)
        {
            foreach (bool right in new[] { false, true })
            {
                using var shot = new Shot(id, graph, right, 960);
                var move = shot.Cues.Last(c => (string)c.Node["etty"] == "MOVE");
                Assert.That(move.At, Is.EqualTo(takeoff).Within(.001f));
                Assert.That(move.Duration, Is.EqualTo(duration).Within(.001f));
                var actor = shot.Caster.transform;
                var shadow = (Transform)shot.Caster.GetType().GetProperty("PresentationShadow", Members).GetValue(shot.Caster);
                Vector3 home = actor.position;
                Vector3 ground = shadow.position;
                shot.SeekStage(takeoff - .015f);
                float distance = Vector3.Distance(actor.position, home);
                float maximumStep = distance * .6f;
                Assert.That(distance, Is.GreaterThan(1f));
                for (int step = 1; step <= 10; step++)
                {
                    shot.SeekStage(takeoff + duration * step / 10f);
                    float remaining = Vector3.Distance(actor.position, home);
                    Assert.That(remaining, Is.LessThanOrEqualTo(distance + .001f));
                    Assert.That(remaining, Is.GreaterThan(distance - maximumStep), $"途中瞬移，第 {step} 段");
                    Assert.That(Vector3.Distance(actor.position - home, shadow.position - ground), Is.LessThan(.01f));
                    distance = remaining;
                }
                Assert.That(distance, Is.LessThan(.01f));
            }
        }

        // right 为 bool，验证左右阵营。返回 void，跳跃与落地之间应在空中回程，影子沿地面跟进。
        [TestCase(false), TestCase(true)]
        public void CartujaUsesTheEntireJumpWindowForHisReturn(bool right)
        {
            using var shot = new Shot("c2013", "c_cartuja_m_skill_03", right, 960);
            var actor = shot.Caster.transform;
            var shadow = (Transform)shot.Caster.GetType().GetProperty("PresentationShadow", Members).GetValue(shot.Caster);
            var home = actor.position;
            float ground = shadow.position.y;
            shot.SeekStage(6.45f);
            float start = actor.position.x;
            Assert.That(Mathf.Abs(start - home.x), Is.GreaterThan(.2f));
            shot.SeekStage(6.632f);
            Assert.That(shot.Model.CurrentAnimation, Is.EqualTo("jump_back"));
            Assert.That(Mathf.InverseLerp(start, home.x, actor.position.x), Is.InRange(.4f, .6f));
            Assert.That(actor.position.y - home.y, Is.GreaterThan(.1f));
            Assert.That(shadow.position.y, Is.EqualTo(ground).Within(.01f));
            shot.SeekStage(6.81f);
            Assert.That(Vector3.Distance(actor.position, home), Is.LessThan(.01f));
            foreach (int node in new[] { 20, 21, 22 })
            {
                var cue = shot.Cues.Single(item => (int)item.Node["guid"] == node);
                Assert.That(cue.At, Is.EqualTo(6.4653f).Within(.001f));
                Assert.That(cue.Duration, Is.EqualTo(.3333f).Within(.001f), $"回跳节点 {node}");
            }
        }

        // id、graph 为 string 角色与招式。返回 void，布局复原时须保留正在移动、同帧起步和稍后开始的原定归位动作。
        [TestCase("c1103", "c_celine_skill_02"), TestCase("c1101", "c_chou_skill_02"), TestCase("c2006", "c_kise_m_skill_03")]
        public void LayoutResetKeepsTheAuthoredReturn(string id, string graph)
        {
            foreach (bool right in new[] { false, true })
            {
                using var shot = new Shot(id, graph, right, 960);
                var home = shot.Caster.transform.localPosition;
                float reset = shot.LastLayoutReset;
                shot.SeekStage(reset - .001f);
                float before = Vector3.Distance(shot.Caster.transform.localPosition, home);
                Assert.That(before, Is.GreaterThan(.1f), "归位前应在演出位置");
                shot.SeekStage(reset + .001f);
                float after = Vector3.Distance(shot.Caster.transform.localPosition, home);
                var move = shot.Cues.Last(c => (string)c.Node["etty"] == "MOVE");
                if (move.At < reset && move.At + move.Duration > reset)
                {
                    // 小泡芙此时已在沿原曲线回跳。预览按帧采样，千分之一世界单位容差只用于已在移动的轨迹。
                    Assert.That(after, Is.LessThanOrEqualTo(before));
                    Assert.That(after, Is.GreaterThan(before * .9f - .001f), "布局复原不能截断正在播放的回跳");
                }
                else Assert.That(after, Is.GreaterThan(before * .9f), "布局复原不能替代后续的归位动作");
                shot.SeekStage(shot.MainEnd + .01f);
                Assert.That(Vector3.Distance(shot.Caster.transform.localPosition, home), Is.LessThan(.01f));
            }
        }

        // right 为镜像阵营。返回 void，斧头从手持插槽消失时投掷轨迹开始，不能迟到落地才出现。
        [TestCase(false), TestCase(true)]
        public void RaviReleasesAxeDuringTheThrow(bool right)
        {
            using var shot = new Shot("c1019", "c_ravi_skill_03", right, 960, true);
            bool Thrown() => shot.World.GetComponentsInChildren<MeshRenderer>()
                .Any(renderer => renderer.name == global::AstralOath.Client.Core.NodeLabel.Format("ravi_skeff_sk3_throw"));
            shot.SeekStage(1.03f);
            Assert.That(shot.Model.CurrentAnimation, Is.EqualTo("skill3_1"));
            Assert.That(Thrown(), Is.False);
            shot.SeekStage(1.09f);
            Assert.That(Thrown(), Is.True);
            var axe = shot.Effect("ravi_skeff_sk3_throw");
            var hand = (Renderer)shot.Caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(shot.Caster);
            Assert.That(Mathf.Abs(shot.View(axe.bounds.center).x - shot.View(hand.bounds.center).x), Is.LessThan(.14f),
                "飞斧不能从施法者身后或画面外飞入");
            shot.SeekStage(1.25f);
            if (!right) shot.Capture("RaviThrow", 0);
            Assert.That(shot.Effect("ravi_skeff_sk3_throw").enabled, Is.True);
        }

        // graph 为魔勒主动或被动演出，right 为镜像阵营。返回 void，检查剑光与施法光层相对本体的位置。
        [TestCase("c_mort_skill_01", false), TestCase("c_mort_skill_01", true)]
        [TestCase("c_mort_skill_02", false), TestCase("c_mort_skill_02", true)]
        public void MortLightsStayWithTheirSource(string graph, bool right)
        {
            using var shot = new Shot("c1104", graph, right, 960);
            bool sword = graph == "c_mort_skill_01";
            string[] expected = sword ? new[] { "mort_skeff_sk1_1", "mort_skeff_sk1_2" } :
                new[] { "mort_skeff_sk2_f", "mort_skeff_sk2_b" };
            var errors = new float[expected.Length];
            var found = new bool[expected.Length];
            for (int i = 1; i < shot.MainEnd * 20; i++)
            {
                shot.SeekStage(i / 20f);
                if (!right && i % 4 == 0) shot.Capture(graph, i);
                var layers = shot.World.GetComponentsInChildren<MeshRenderer>();
                for (int j = 0; j < expected.Length; j++)
                {
                    var effect = layers.FirstOrDefault(r => r.name == global::AstralOath.Client.Core.NodeLabel.Format(expected[j]));
                    if (!effect || found[j]) continue;
                    // 前层光徽的中心在 sk2_glow_c（bone11）的横向 137.35 源像素处，不能只测特效根节点。
                    Vector3 center = effect.transform.position;
                    if (expected[j] == "mort_skeff_sk2_f")
                        center.x = effect.transform.TransformPoint(Vector3.right * 1.3735f).x;
                    errors[j] = Vector2.Distance(center, shot.Caster.transform.position);
                    found[j] = true;
                }
            }
            Assert.That(found, Is.All.True);
            Assert.That(errors, Is.All.LessThan(.02f), string.Join(",", expected));
        }

        internal sealed class Shot : IDisposable
        {
            private readonly Type type = Type.GetType(
                "AstralOath.Client.BattleScene.Editor.SkillTimelinePreviewSession, AstralOath.Client.BattleScene.Editor", true);
            private readonly IDisposable session;
            internal readonly Camera Camera;
            internal readonly Transform World;
            internal readonly Component[] Targets;
            internal readonly Component Caster;

            internal Shot(string id, string graph, bool right, int width, bool all = false, string targetId = "c1001",
                bool targetTwo = false, string graphJson = null)
            {
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("镜头验收需要图形设备。");
                session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
                type.GetMethod("LoadScenario", Members).Invoke(session,
                    new object[] { id, graph, graphJson, targetId, right, all, false, false, targetTwo });
                Camera = (Camera)type.GetField("camera", Members).GetValue(session);
                World = (Transform)type.GetField("world", Members).GetValue(session);
                Targets = (Component[])type.GetField("recipients", Members).GetValue(session);
                Caster = (Component)type.GetField("caster", Members).GetValue(session);
                Camera.aspect = width / 540f;
            }
            internal float MainEnd => (float)type.GetProperty("MainStageDuration", Members).GetValue(session);
            // 无参数。返回预览实际调度的只读节点列表，含起点、持续秒数和调制节点。
            internal IReadOnlyList<(float At, JObject Node, float Duration, JObject[] Modulators)> Cues =>
                (IReadOnlyList<(float, JObject, float, JObject[])>)type.GetProperty("Cues", Members).GetValue(session);
            // 无参数。返回 float，使用图中最后一个恢复战场布局的时间点，不依赖某个角色写死秒数。
            internal float LastLayoutReset =>
                Cues.Last(cue => (string)cue.Node["etty"] == "LAYOUT" && (int?)cue.Node["mode"] == 1).At;
            internal AstralOath.Client.Skeletons.ISkeletonPlayer Model =>
                (AstralOath.Client.Skeletons.ISkeletonPlayer)Caster.GetType().GetField("player", Members).GetValue(Caster);

            // 无参数和返回值。按实战相同的时钟保留最后的待机混合。
            internal void IncludeRecovery()
            {
                var stage = type.GetField("playback", Members).GetValue(session);
                float end = (float)stage.GetType().GetMethod("IncludeIdleRecovery", Members).Invoke(stage, new object[] { MainEnd });
                var total = type.GetProperty("Duration", Members);
                var track = type.GetProperty("StageDuration", Members);
                float before = (float)track.GetValue(session);
                if (end <= before) return;
                total.SetValue(session, (float)total.GetValue(session) + end - before);
                track.SetValue(session, end);
            }
            internal string[] Notes => ((System.Collections.Generic.IEnumerable<string>)type.GetProperty("Diagnostics", Members).GetValue(session)).ToArray();
            internal void SeekPlayback(float elapsed) =>
                Seek((float)type.GetMethod("PlaybackCursor", Members).Invoke(session, new object[] { 0f, elapsed }));
            internal void Seek(float t) => type.GetMethod("Seek", Members).Invoke(session, new object[] { t });
            internal void SeekStage(float t) => type.GetMethod("SeekStage", Members).Invoke(session, new object[] { t });
            internal void ReleaseStage()
            {
                var stage = type.GetField("playback", Members).GetValue(session);
                stage.GetType().GetMethod("EndAction", Members, null, Type.EmptyTypes, null).Invoke(stage, null);
            }
            internal void Capture(string name, int? pose = null)
            {
                string root = Environment.GetEnvironmentVariable("ASTRAL_BATTLE_CAPTURE_DIR");
                if (string.IsNullOrWhiteSpace(root)) return;
                var folder = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, name));
                var render = type.GetMethod("Render", Members);
                var cursor = type.GetMethod("PlaybackCursor", Members);
                var texture = (RenderTexture)type.GetProperty("Texture", Members).GetValue(session);
                float duration = (float)type.GetProperty("Duration", Members).GetValue(session);
                var image = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
                var previous = RenderTexture.active;
                try
                {
                    for (int n = 0; ; n++)
                    {
                        float time = pose.HasValue ? 0f : (float)cursor.Invoke(session, new object[] { 0f, n / 15f });
                        if (pose.HasValue) type.GetField("dirty", Members).SetValue(session, true);
                        else Seek(time);
                        render.Invoke(session, null);
                        RenderTexture.active = texture;
                        image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0, false);
                        image.Apply(false);
                        string file = pose.HasValue ? $"{pose.Value:D2}.png" : $"{n:D4}.png";
                        System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder.FullName, file), image.EncodeToPNG());
                        if (pose.HasValue || time >= duration - .00001f || n >= 15 * duration) break;
                    }
                }
                finally
                {
                    RenderTexture.active = previous;
                    UnityEngine.Object.DestroyImmediate(image);
                }
            }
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
        [TestCase(false, 1260), TestCase(true, 1260)]
        public void ChloeKeepsTheSkyPlateOutOfFrameUntilTheHammerShot(bool right, int width)
        {
            using var shot = new Shot("c1049", "c_chloe_skill_03", right, width);
            // Seek uses the editor timeline. The 2.72 to 2.82 s gap maps to
            // playback 2.353 to 2.437 s at 1.2x stage speed with a 0.52 s cut-in.
            shot.Seek(2.70f);
            var previous = shot.Camera.transform.position;
            shot.Seek(2.74f);
            var sky = shot.Effect("chloe_sk3_bg");
            bool InFrame() => GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(shot.Camera), sky.bounds);
            foreach (float time in new[] { 2.74f, 2.80f })
            {
                shot.Seek(time);
                TestContext.WriteLine($"Chloe {time:F2} s camera {shot.Camera.transform.position}, sky {sky.bounds}");
                Assert.That(InFrame(), Is.False, "The corner of the sky must not leak between shots.");
                Assert.That(Vector3.Distance(previous, shot.Camera.transform.position), Is.LessThan(.05f));
            }
            shot.Seek(2.91f);
            Assert.That(InFrame(), Is.True, "The sky moves into view with the hammer.");
            var actor = (Renderer)shot.Caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(shot.Caster);
            var hammer = shot.View(actor.bounds.center);
            Assert.That(hammer.x, Is.InRange(.25f, .75f));
            Assert.That(hammer.y, Is.InRange(.25f, .75f));
        }


        [Test]
        public void CelineTurnEntryMovesDuringTheOpeningHoldAndKeepsItsClock()
        {
            using var shot = new Shot("c1103", "c_celine_skill_03", false, 960, targetId: "preview.slime");
            shot.ReleaseStage();
            var type = shot.Caster.GetType();
            var ready = type.GetMethod("SetTurnReady", Members);
            var advance = type.GetMethod("AdvanceEditorPreview", Members);
            var body = (AstralOath.Client.Skeletons.ISkeletonPlayer)type.GetField("player", Members).GetValue(shot.Caster);
            body.Play("idle", true);
            float Center()
            {
                Assert.That(body.TryGetBoneSkeletonPosition("center", out var position), Is.True);
                return position.x;
            }
            // Use the actual prepared hero and its autonomous CFX. Exclude GPU readback
            // and PNG encoding from the model transition / pose evaluation samples.
            var timer = System.Diagnostics.Stopwatch.StartNew();
            ready.Invoke(shot.Caster, new object[] { true });
            timer.Stop();
            TestContext.WriteLine($"Celine SetTurnReady + effect {timer.Elapsed.TotalMilliseconds:F3} ms");
            Assert.That(body.CurrentAnimation, Is.EqualTo("b_idle_ready"));
            Assert.That(body.Duration, Is.EqualTo(1f).Within(.001f));
            float start = Center(), early = 0, first = 0;
            shot.Capture("CelineTurn", 0);
            for (int i = 1; i <= 12; i++)
            {
                timer.Restart();
                advance.Invoke(shot.Caster, new object[] { 1f / 60f });
                timer.Stop();
                float center = Center();
                TestContext.WriteLine($"Celine frame={i} time={body.Time:F4} center={center:F5} tickMs={timer.Elapsed.TotalMilliseconds:F3}");
                if (i == 4) early = center;
                if (i == 7) first = center;
                shot.Capture("CelineTurn", i);
            }
            Assert.That(body.Time, Is.EqualTo(.2f).Within(.0001f), "Recover the source clock before its second moving key.");
            advance.Invoke(shot.Caster, new object[] { .79f });
            Assert.That(body.CurrentAnimation, Is.EqualTo("b_idle_ready"));
            advance.Invoke(shot.Caster, new object[] { .02f });
            Assert.That(body.CurrentAnimation, Is.EqualTo("b_idle"));
            Assert.That(type.GetField("player", Members).GetValue(shot.Caster), Is.SameAs(body));
            Assert.That(Mathf.Abs(early - start), Is.GreaterThan(Mathf.Abs(first - start) * .1f),
                "The opening six frames should not hold still and jump on the first change.");
        }

        [TestCase(false, 960), TestCase(true, 960)]
        [TestCase(false, 1260), TestCase(true, 1260)]
        public void CelineKeepsBothFightersAndHerBladeInsideTheChase(bool right, int width)
        {
            // Keep one target identical to the archived SkillPolish capture.
            bool reference = !right && width == 960;
            using var shot = new Shot("c1103", "c_celine_skill_03", right, width,
                targetId: reference ? "preview.slime" : "c1001");
            if (reference)
            {
                shot.Capture("Celine");
                shot.Seek(0f);
            }
            Renderer Body(Component actor) =>
                (Renderer)actor.GetType().GetProperty("PresentationRenderer", Members).GetValue(actor);
            var caster = Body(shot.Caster);
            var target = Body(shot.Targets.Single());
            var home = caster.transform.position;
            var victimHome = target.transform.position;
            // V16 38:34–38:37. The camera follows the nine slashes through the
            // second portrait, then frames both silhouettes before the white flash.
            foreach (float stage in new[] { 1.27f, 1.60f, 1.93f, 2.27f, 2.53f, 2.74f, 3.07f, 3.39f, 3.78f, 4.07f })
            {
                shot.SeekStage(stage);
                Vector3 a = shot.View(caster.bounds.center), b = shot.View(target.bounds.center);
                TestContext.WriteLine($"Celine {stage:F2}s caster={a} target={b}");
                Assert.That(right ? 1f - a.x : a.x, Is.InRange(.04f, .66f), $"Caster at {stage}");
                Assert.That(right ? 1f - b.x : b.x, Is.InRange(.48f, .97f), $"Target at {stage}");
                Assert.That(a.y, Is.InRange(.05f, .92f));
                Assert.That(b.y, Is.InRange(.05f, .98f));
                if (stage != 1.60f) continue;
                var blade = shot.Effect("celine_skill3_2_self");
                Assert.That(Vector3.Distance(blade.transform.position, caster.transform.position), Is.LessThan(.3f));
            }
            shot.SeekStage(5.54f);
            Assert.That(shot.Notes.Where(message => message.Contains("External source plane rejected") ||
                message.Contains("Mixed screen/actor") || message.Contains("EFFECT 25 ") || message.Contains("EFFECT 63 ")), Is.Empty);
            Assert.That(Vector3.Distance(home, caster.transform.position), Is.LessThan(.01f));
            Assert.That(Vector3.Distance(victimHome, target.transform.position), Is.LessThan(.01f));
        }

        [TestCase(false, 960), TestCase(true, 1260)]
        public void TrampleKeepsTheVictimInReachAndLandsAtTheBurst(bool right, int width)
        {
            using var shot = new Shot("c1100", "c_alensia_skill_02", right, width);
            var target = shot.Targets.Single();
            var body = (Renderer)target.GetType().GetProperty("PresentationRenderer", Members).GetValue(target);
            var home = body.transform.position;
            foreach (float at in new[] { .65f, 1f, 1.45f, 2.6f, 3.66f })
            {
                shot.Seek(at);
                Vector3 center = shot.View(body.transform.position);
                Assert.That(center.x, Is.InRange(.12f, .88f), $"Victim outside Trample at {at}s");
                if (at < 3.5f) continue;
                var burst = shot.View(shot.Effect("alencia_sk2_2eff_b").transform.position);
                Assert.That(burst.x, Is.InRange(.33f, .67f));
                Assert.That(center.x, Is.EqualTo(burst.x).Within(.06f));
            }
            shot.Seek(4.65f);
            Assert.That(Vector3.Distance(body.transform.position, home), Is.LessThan(.02f));
        }

        // 以四人阵心和成员缩放核实进入冲击段、切换到飞行段及回到阵型。right 为镜像方向，width 为画幅宽度，返回 void。
        [TestCase(false, 960), TestCase(true, 960), TestCase(false, 1260), TestCase(true, 1260)]
        public void AlenciaCarriesTheFormationBetweenBothSkyTracks(bool right, int width)
        {
            using var shot = new Shot("c1100", "c_alensia_skill_03", right, width, true);
            var actors = shot.Targets;
            Assert.That(actors.Length, Is.EqualTo(4));
            var bodies = actors.Select(a => ((Renderer)a.GetType().GetProperty("PresentationRenderer", Members)
                .GetValue(a)).transform).ToArray();
            var slots = actors.Select(a => a.transform.position).ToArray();
            var starts = bodies.Select(b => b.position).ToArray();
            var scales = bodies.Select(b => b.localScale.x).ToArray();
            foreach (float t in new[] { .64f, .98f, 1.14f, 1.65f, 1.84f, 2.13f, 2.48f })
            {
                shot.SeekStage(t);
                shot.Capture((right ? "AlenSkyR" : "AlenSkyL") + width, Mathf.RoundToInt(t * 1000));
                var frame = bodies.Select(b => shot.View(b.position)).ToArray();
                float mx = frame.Average(p => right ? 1f - p.x : p.x);
                Assert.That(mx, Is.InRange(.24f, .94f), $"Formation center x={mx} at t={t}");
                Assert.That(frame.Max(p => p.x) - frame.Min(p => p.x), Is.GreaterThan(.06f), "Formation collapsed");
                foreach (int i in Enumerable.Range(0, actors.Length))
                {
                    Assert.That(Vector3.Distance(slots[i], actors[i].transform.position), Is.LessThan(.01f));
                    if (t > .9f && t < 2.3f)
                        Assert.That(frame[i].x, Is.InRange(.025f, .975f), $"Slot {i} at t={t}");
                    if (t > 1.9f && t < 2.3f)
                        Assert.That(bodies[i].localScale.x / scales[i], Is.EqualTo(.95f).Within(.02f));
                    if (t > 2.4f)
                        Assert.That(bodies[i].localScale.x / scales[i], Is.EqualTo(.75f).Within(.02f));
                }
            }
            shot.SeekStage(4.69f);
            Assert.That(shot.Notes.Any(n => n.Contains("Unresolved NODE_ANI bone")), Is.False);
            for (int i = 0; i < bodies.Length; ++i)
            {
                Assert.That(Vector3.Distance(bodies[i].position, starts[i]), Is.LessThan(.025f));
                Assert.That(bodies[i].localScale.x / scales[i], Is.EqualTo(1f).Within(.01f));
            }
        }

        // 验证静止根骨的尾帧没有屏蔽真正的受击、晕眩和收尾放大。right 为镜像方向，width 为画幅宽度，返回 void。
        [TestCase(false, 960), TestCase(true, 960), TestCase(false, 1260), TestCase(true, 1260)]
        public void ElpheltS3KeepsTheChildTrackWithAnIdentityRoot(bool right, int width)
        {
            using var shot = new Shot("c1105", "c_elphelt_skill_03", right, width);
            var target = shot.Targets.Single();
            var body = ((Renderer)target.GetType().GetProperty("PresentationRenderer", Members).GetValue(target)).transform;
            var home = body.position;
            var scale = body.localScale;
            var rotation = body.localRotation;
            shot.SeekStage(2f);
            Assert.That(Quaternion.Angle(body.localRotation, rotation), Is.EqualTo(8.2f).Within(.3f));
            shot.SeekStage(3.10f);
            var model = (AstralOath.Client.Skeletons.ISkeletonPlayer)target.GetType().GetField("player", Members).GetValue(target);
            Assert.That(model.CurrentAnimation, Is.EqualTo("groggy"));
            shot.SeekStage(5.69f);
            shot.Capture((right ? "ElphS3R" : "ElphS3L") + width, 5690);
            shot.SeekStage(5.71f);
            shot.Capture((right ? "ElphS3R" : "ElphS3L") + width, 5710);
            float margin = float.PositiveInfinity;
            var casterRenderer = (Renderer)shot.Caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(shot.Caster);
            foreach (int ms in new[] { 5710, 5717, 5724, 5729 })
            {
                if (ms > 5710)
                {
                    shot.SeekStage(ms / 1000f);
                    shot.Capture((right ? "ElphS3R" : "ElphS3L") + width, ms);
                }
                // 花丛前的最后一次放大还未切幕，受击者的手臂和披风应保留在画面内。
                var bounds = body.GetComponent<Renderer>().bounds;
                float edge = Mathf.Min(shot.View(bounds.min).x, 1f - shot.View(bounds.max).x);
                var opposite = casterRenderer.bounds;
                float casterEdge = Mathf.Min(shot.View(opposite.min).x, 1f - shot.View(opposite.max).x);
                TestContext.WriteLine($"width={width} t={ms} margin={edge} caster={casterEdge}");
                Assert.That(casterEdge, Is.GreaterThan(.004f));
                margin = Mathf.Min(margin, edge);
            }
            Assert.That(margin, Is.GreaterThan(.004f));
            Assert.That(body.localScale.x / scale.x, Is.EqualTo(1.417f).Within(.03f));
            Assert.That((body.position.x - home.x) * (right ? -1 : 1), Is.GreaterThan(.5f));
            Assert.That(shot.Notes.Any(n => n.Contains("Unresolved NODE_ANI bone")), Is.False);
            shot.SeekStage(6.10f);
            Assert.That(Vector3.Distance(body.position, home), Is.LessThan(.02f));
            Assert.That(Vector3.Distance(body.localScale, scale), Is.LessThan(.01f));
            Assert.That(Quaternion.Angle(body.localRotation, rotation), Is.LessThan(.1f));
        }

        // 花海加深时，矮目标的头部仍须露出前景。right 为施法方向，返回 void。
        [TestCase(false), TestCase(true)]
        public void ElpheltFlowerCloseupKeepsShortTargetsAboveTheFlowers(bool right)
        {
            using var shot = new Shot("c1105", "c_elphelt_skill_03", right, 960, false, "preview.slime");
            var target = shot.Targets.Single();
            var body = (Renderer)target.GetType().GetProperty("PresentationRenderer", Members).GetValue(target);
            foreach (float at in new[] { 1.68f, 5.62f, 5.69f })
            {
                shot.SeekStage(at);
                shot.Capture(right ? "ShortFlowerR" : "ShortFlowerL", Mathf.RoundToInt(at * 1000));
                float y = shot.View(body.bounds.center).y;
                TestContext.WriteLine($"t={at} h={body.bounds.size.y} center={y} pos={body.transform.position}");
                if (at >= 5f) Assert.That(y, Is.InRange(.36f, .48f), "The head should clear the flower foreground.");
            }
        }

        // 击飞后不能从画面另一端重新露出，归队应发生在切镜时。right 为镜像方向，返回 void。
        [TestCase(false), TestCase(true)]
        public void LorinaWaitsForTheLayoutCutBeforeReleasingTheLaunchedTarget(bool right)
        {
            using var shot = new Shot("c4035", "c_spear_dark_c_skill_03", right, 960, false, "preview.slime");
            var actor = shot.Targets.Single();
            var body = (Renderer)actor.GetType().GetProperty("PresentationRenderer", Members).GetValue(actor);
            var home = actor.transform.position;
            foreach (float at in new[] { 3.73f, 4.10f, 4.90f })
            {
                shot.SeekStage(at);
                float x = shot.View(body.bounds.center).x;
                Assert.That(right ? 1f - x : x, Is.GreaterThan(1f), $"Exit x={x} at {at}s");
            }
            shot.SeekStage(5.25f);
            Assert.That(Vector3.Distance(body.transform.position, home), Is.LessThan(.02f));
        }

        // 落地后随镜头平滑归队，施法者重新出现时受击角色已让开位置。right 为镜像方向，返回 void。
        [TestCase(false), TestCase(true)]
        public void TrampleReturnsWithTheCameraAfterLanding(bool right)
        {
            using var shot = new Shot("c1100", "c_alensia_skill_02", right, 960, false, "preview.slime");
            var actor = shot.Targets.Single();
            var body = (Renderer)actor.GetType().GetProperty("PresentationRenderer", Members).GetValue(actor);
            var home = body.transform.position;
            shot.SeekStage(4.18f);
            var landed = body.transform.position;
            float travel = Vector3.Distance(landed, home);
            Assert.That(travel, Is.GreaterThan(3f));
            shot.SeekStage(4.21f);
            Assert.That(Vector3.Distance(body.transform.position, landed), Is.LessThan(.05f));
            shot.SeekStage(4.27f);
            Assert.That(Vector3.Distance(body.transform.position, landed) / travel, Is.InRange(.07f, .23f));
            shot.SeekStage(4.31f);
            Assert.That(Vector3.Distance(body.transform.position, landed) / travel, Is.InRange(.21f, .45f));
            shot.SeekStage(4.4f);
            Assert.That(Vector3.Distance(body.transform.position, landed) / travel, Is.InRange(.60f, .82f));
            shot.SeekStage(4.51f);
            Assert.That(Vector3.Distance(body.transform.position, home), Is.LessThan(.02f));
        }

        // 验证连续两段位移没有叠加布景父骨的横移。right 为镜像方向，width 为测试画幅宽度，无返回值。
        [TestCase(false, 960), TestCase(true, 960), TestCase(false, 1260), TestCase(true, 1260)]
        public void ElpheltStrikesStayOnTheVictim(bool right, int width)
        {
            using var shot = new Shot("c1105", "c_elphelt_skill_02", right, width);
            var target = shot.Targets.Single();
            var body = (Renderer)target.GetType().GetProperty("PresentationRenderer", Members).GetValue(target);
            var home = body.transform.position;
            foreach (float at in new[] { .533f, .633f, 2.400f, 2.520f })
            {
                shot.SeekStage(at);
                shot.Capture((right ? "LoveRight" : "LoveLeft") + width, Mathf.RoundToInt(at * 1000));
                Vector3 point = shot.View(body.transform.position);
                float signedDistance = (point.x - .5f) * (right ? -1 : 1);
                Assert.That(signedDistance, Is.InRange(.12f, .48f), $"target x={point.x} at {at}");
                Assert.That(point.y, Is.InRange(.03f, .97f), $"target y={point.y} at {at}");
            }
            shot.Seek(4.65f);
            Assert.That(Vector3.Distance(body.transform.position, home), Is.LessThan(.02f));
        }

        // 核对说教末段连续受击时的角色中心。right 为镜像方向，width 为测试画幅宽度，无返回值。
        [TestCase(false, 960), TestCase(true, 960), TestCase(true, 1260)]
        public void ButcherFinisherKeepsItsVictimInFrame(bool right, int width)
        {
            using var shot = new Shot("c4001", "c_onehanded_fire_c_skill_03", right, width, false, "preview.slime");
            var target = shot.Targets.Single();
            var body = (Renderer)target.GetType().GetProperty("PresentationRenderer", Members).GetValue(target);
            foreach (float at in new[] { 3.770f, 3.870f, 3.970f, 4.070f, 4.170f })
            {
                shot.SeekStage(at);
                shot.Capture((right ? "ButcherRight" : "ButcherLeft") + width, Mathf.RoundToInt(at * 1000));
                var center = shot.View(body.bounds.center);
                Assert.That(center.x, Is.InRange(.04f, .96f), $"x={center.x} at {at}");
                Assert.That(center.y, Is.InRange(.04f, .96f), $"y={center.y} at {at}");
            }
        }

        [TestCase(false), TestCase(true)]
        public void RasFlashesAcrossTheLastTwoPortraitFramesThenClears(bool right)
        {
            using var shot = new Shot("c1001", "c_ras_skill_03", right, 960, true);
            float Alpha(float at)
            {
                shot.Seek(at);
                var flash = shot.Camera.GetComponentsInChildren<MeshRenderer>().SingleOrDefault(r => r.sortingOrder == 30001);
                return flash ? flash.GetComponent<MeshFilter>().sharedMesh.colors[0].a : 0f;
            }
            Assert.That(Alpha(2.82f), Is.Zero);
            Assert.That(Alpha(3.035f), Is.GreaterThan(.95f));
            Assert.That(Alpha(3.112f), Is.GreaterThan(.95f));
            Assert.That(Alpha(3.21f), Is.InRange(.25f, .80f));
            Assert.That(Alpha(3.36f), Is.Zero);
        }

        [TestCase(false), TestCase(true)]
        public void AdventurerRasRevealsVictimsUnderTheWhiteFlash(bool right)
        {
            using var shot = new Shot("c5001", "c_ras_c_skill_03", right, 960, true);
            var target = shot.Targets.First();
            var body = (Renderer)target.GetType().GetProperty("PresentationRenderer", Members).GetValue(target);
            shot.Seek(5f);
            Assert.That(body.forceRenderingOff, Is.True);
            shot.Seek(5.82f);
            Assert.That(body.enabled && !body.forceRenderingOff, Is.True);
            Assert.That(shot.View(body.transform.position).x, Is.InRange(.1f, .9f));
        }

        [TestCase(false, 960), TestCase(true, 960)]
        [TestCase(false, 1260), TestCase(true, 1260)]
        // 检查追击、命中标记和收尾。right（bool）为施法方向，width（int）为视口宽度，返回 void。
        public void SezChasesTheAirborneTargetAndReleasesItsShot(bool right, int width)
        {
            using var shot = new Shot("c1038", "c_sez_gaien_skill_03", right, width);
            var target = shot.Targets.Single();
            Renderer Body(Component actor) =>
                (Renderer)actor.GetType().GetProperty("PresentationRenderer", Members).GetValue(actor);
            Vector3 slot = target.transform.position;
            var enemy = Body(target);
            var caster = Body(shot.Caster);
            // In the 2284.42 s recording the victim is airborne by +1.53 s and takes
            // the purple burst at screen center after the portrait (+5.60 s).
            foreach (float t in new[] { .05f, .267f, .43f, 1.03f, 1.60f, 2.50f, 5.60f, 6.07f })
            {
                shot.Seek(t);
                var hit = shot.View(enemy.bounds.center);
                TestContext.WriteLine($"Sez {t:F2} s target {hit} caster {shot.View(caster.bounds.center)}");
                Assert.That(target.transform.position, Is.EqualTo(slot), "The formation slot must stay put.");
                Assert.That(enemy.enabled && !enemy.forceRenderingOff, Is.True, $"Target hidden at {t}s");
                Assert.That(hit.x, Is.InRange(.15f, .85f), $"Victim outside horizontal frame at {t}s");
                Assert.That(hit.y, Is.InRange(.15f, .90f), $"Victim outside vertical frame at {t}s");
                if (t < 1.2f) Assert.That((hit.x - shot.View(caster.bounds.center).x) * (right ? -1f : 1f),
                    Is.GreaterThan(.05f), "The victim stays in front of Sez at first contact.");
                if (t < 2.2f) continue;
                Assert.That(caster.enabled && !caster.forceRenderingOff, Is.False, "The attacker leaves the aerial shot.");
                if (t < 5.5f) continue;
                var burst = shot.View(shot.Effect("sez_gaien_sk3eff_target").transform.position);
                Assert.That(burst.x, Is.EqualTo(.5f).Within(.12f), "The post-portrait burst is centered.");
                Assert.That(burst.y, Is.InRange(.20f, .80f));
                Assert.That(Vector2.Distance(burst, hit), Is.LessThan(.22f));
            }
            shot.Seek(10.6f);
            Assert.That(shot.Notes.Any(message => message.Contains("Unmapped CFX action 'Fire'")), Is.False);
            Assert.That(caster.enabled && !caster.forceRenderingOff, Is.True);
            Assert.That(enemy.enabled && !enemy.forceRenderingOff, Is.True);
            Assert.That(target.transform.position, Is.EqualTo(slot));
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
        // 逐时刻核对屏幕层月亮与人物位置。right（bool）为施法方向，width（int）为视口宽度，返回 void。
        public void BloodMoonHasteStaysInsideTheMoonDuringTheSkyShot(bool right, int width)
        {
            using var shot = new Shot("c2039", "c_haste_m_skill_03", right, width);
            var body = (Renderer)shot.Caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(shot.Caster);
            // In the 1904.273 s sample the moon and Haste are both centered near (0.50, 0.56).
            foreach (float at in new[] { 1.33f, 1.58f, 1.93f })
            {
                shot.Seek(at);
                Assert.That(shot.Notes.Any(message => message.Contains("Mixed screen/actor")), Is.False);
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
