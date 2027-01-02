using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AstralOath.Tests
{
    public sealed class BattleLateStageTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly Type Preview = Type.GetType(
            "AstralOath.Client.BattleScene.Editor.SkillTimelinePreviewSession, AstralOath.Client.BattleScene.Editor", true);
        private IDisposable session;
        private Renderer body;
        private Camera camera;

        private void Load(string hero, string graph, bool right, bool allies)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("图形预览需要渲染设备。");
            session = (IDisposable)Activator.CreateInstance(Preview, true);
            Preview.GetMethod("Load", Members).Invoke(session, new object[] { hero, graph, null, "c1001", right, true, allies });
            var caster = Preview.GetField("caster", Members).GetValue(session);
            body = (Renderer)caster.GetType().GetProperty("PresentationRenderer", Members).GetValue(caster);
            camera = (Camera)Preview.GetField("camera", Members).GetValue(session);
        }

        // 无参数，返回 void。暗影萝季普攻必须在起跳与回跳之间完整播放主体动作。
        [Test]
        public void ShadowRosePlaysHerResolvedBasicAttack()
        {
            Load("c2003", "c_rose_m_skill_01", false, false);
            var cues = (System.Collections.IEnumerable)Preview.GetProperty("Cues", Members).GetValue(session);
            float? attackDuration = null;
            foreach (var cue in cues)
            {
                var node = (Newtonsoft.Json.Linq.JObject)cue.GetType().GetField("Item2").GetValue(cue);
                if ((string)node["etty"] != "ANI") continue;
                Assert.That((string)node["ani"], Does.Not.Contain("{idx}"));
                if ((string)node["ani"] == "skill1") attackDuration = (float)cue.GetType().GetField("Item3").GetValue(cue);
            }
            Assert.That(attackDuration, Is.GreaterThan(1.1f));
        }

        // 火星可以自然消散，末击、回跳、收镜和白闪必须完整播放。
        [TestCase("c2012", "c_corvus_m_skill_03", 9f, 10.8f)]
        [TestCase("c1047", "c_ken_skill_03", 12.07f, 12.53f)]
        public void AmbientEmbersDoNotBlockTheNextAction(string hero, string graph, float curtainEnd, float full)
        {
            Load(hero, graph, false, false);
            var stage = Preview.GetField("playback", Members).GetValue(session);
            float span = (float)Preview.GetProperty("MainStageDuration", Members).GetValue(session);
            float ready = (float)stage.GetType().GetMethod("IncludeIdleRecovery", Members).Invoke(stage, new object[] { span });
            Assert.That(ready, Is.EqualTo(curtainEnd).Within(.005f), "白闪结束后不应继续等待已发射的火星。");
            Assert.That((float)Preview.GetProperty("StageDuration", Members).GetValue(session),
                Is.GreaterThanOrEqualTo(full - .005f), "保留火星的完整可见寿命。");
        }

        // 无参数，返回 void。已在回跳落地前混完待机时，不应再次增加一段等待。
        [Test]
        public void CompletedIdleDoesNotAddAnEmptyTail()
        {
            Load("c1062", "c_angelica_skill_01", false, false);
            var stage = Preview.GetField("playback", Members).GetValue(session);
            float span = (float)Preview.GetProperty("MainStageDuration", Members).GetValue(session);
            float ready = (float)stage.GetType().GetMethod("IncludeIdleRecovery", Members).Invoke(stage, new object[] { span });
            Assert.That(ready, Is.EqualTo(span).Within(.001f), "已完成待机切换的技能不应增加空窗。");
        }

        // right 为 bool，区分左右阵营。返回 void，验证没有回程 MOVE 时按 jump_back 的起跳和落地事件连续归位。
        [TestCase(false), TestCase(true)]
        public void MissingReturnMoveTravelsDuringJumpBack(bool right)
        {
            using var shot = new BattleStageContactTests.Shot("c1070", "c_krau_skill_02", right, 960);
            var jump = shot.Cues.Last(cue => (string)cue.Node["ani"] == "jump_back");
            var actor = shot.Caster.transform;
            var shadow = (Transform)shot.Caster.GetType().GetProperty("PresentationShadow", Members).GetValue(shot.Caster);
            Vector3 home = actor.position, ground = shadow.position;
            shot.SeekStage(jump.At);
            float distance = Vector3.Distance(actor.position, home);
            Assert.That(distance, Is.GreaterThan(1f));
            shot.SeekStage(jump.At + .2f);
            Assert.That(Vector3.Distance(actor.position, home) / distance, Is.InRange(.35f, .65f), "跳跃中点");
            Assert.That(Vector3.Distance(actor.position - home, shadow.position - ground), Is.LessThan(.01f));
            shot.SeekStage(jump.At + .401f);
            Assert.That(Vector3.Distance(actor.position, home), Is.LessThan(.01f), "落地时已归位");
            shot.SeekStage(jump.At + jump.Duration + .1f);
            Assert.That(shot.Model.CurrentAnimation, Does.Contain("idle"));
            Assert.That(Vector3.Distance(shadow.position, ground), Is.LessThan(.01f));
        }

        // hero、graph 是 string 角色和技能，right 是 bool 镜像阵营。返回 void，检查显式待机晚到时身体不会停在末帧。
        [TestCase("c1071", "c_bellona_skill_02", false)]
        [TestCase("c5071", "c_bellona_a01_skill_02", true)]
        public void DelayedIdleKeepsTheBodyMovingAtHome(string hero, string graph, bool right)
        {
            using var shot = new BattleStageContactTests.Shot(hero, graph, right, 960, true);
            var body = shot.Cues.Last(cue => (string)cue.Node["etty"] == "ANI");
            float end = body.At + body.Duration;
            float idle = shot.Cues.Last(cue => (string)cue.Node["etty"] == "IDLE").At;
            Assert.That(idle - end, Is.GreaterThan(.45f));
            shot.SeekStage(end - .02f);
            Assert.That(shot.Model.CurrentAnimation, Is.EqualTo("skill2"));
            shot.SeekStage(end + .2f);
            Assert.That(shot.Model.CurrentAnimation, Does.Contain("idle"));
            float phase = shot.Model.Time;
            shot.SeekStage(end + .3f);
            Assert.That(shot.Model.Time, Is.GreaterThan(phase));
        }

        // 无参数。返回 void，普通回跳落地后的收势片段已能完成待机混合，不必停在末帧再启动。
        [Test]
        public void LandingTailBlendsBeforeTheJumpClipEnds()
        {
            using var shot = new BattleStageContactTests.Shot("c1001", "c_ras_skill_01", false, 960);
            var jump = shot.Cues.Last(cue => (string)cue.Node["ani"] == "jump_back");
            shot.SeekStage(jump.At + .45f);
            Assert.That(shot.Model.CurrentAnimation, Is.EqualTo("jump_back"));
            shot.SeekStage(jump.At + jump.Duration - .025f);
            Assert.That(shot.Model.CurrentAnimation, Does.Contain("idle"));
            Assert.That(shot.Model.Time, Is.GreaterThan(.09f));
        }

        // 回跳只有落地事件时，移动也应覆盖实际回跳片段，避免在落地帧整段平移。
        [TestCase("c1012", "c_corvus_skill_01")]
        [TestCase("c1013", "c_cartuja_skill_01")]
        [TestCase("c1049", "c_chloe_skill_01")]
        [TestCase("c1049", "c_chloe_skill_02")]
        [TestCase("c2049", "c_chloe_m_skill_01")]
        [TestCase("c4003", "c_onehanded_wind_c_skill_01")]
        public void ReturnFlightUsesTheClipWhenOnlyLandingIsAuthored(string hero, string graph)
        {
            Load(hero, graph, false, false);
            var actor = (Component)Preview.GetField("caster", Members).GetValue(session);
            float home = actor.transform.position.x;
            var cues = (System.Collections.IEnumerable)Preview.GetProperty("Cues", Members).GetValue(session);
            foreach (var cue in cues)
            {
                var node = (Newtonsoft.Json.Linq.JObject)cue.GetType().GetField("Item2").GetValue(cue);
                if ((string)node["etty"] != "MOVE" || (int?)node["location"] != 11) continue;
                float at = (float)cue.GetType().GetField("Item1").GetValue(cue);
                float duration = (float)cue.GetType().GetField("Item3").GetValue(cue);
                Assert.That(duration, Is.GreaterThan(.1f), graph);
                Seek(at);
                float distance = Mathf.Abs(actor.transform.position.x - home);
                Assert.That(distance, Is.GreaterThan(.5f));
                Seek(at + duration * .5f);
                Assert.That(Mathf.Abs(actor.transform.position.x - home), Is.InRange(.1f * distance, .9f * distance));
                Seek(at + duration + .02f);
                Assert.That(actor.transform.position.x, Is.EqualTo(home).Within(.01f));
                return;
            }
            Assert.Fail($"缺少 {graph} 的回场移动。");
        }

        // 无参数，返回 void。主动切到待机后，打断的回跳不再独占后续反馈的时间。
        [Test]
        public void InterruptedReturnDoesNotReserveUnusedClipFrames()
        {
            Load("c1012", "c_corvus_skill_01", false, false);
            var stage = Preview.GetField("playback", Members).GetValue(session);
            float span = (float)Preview.GetProperty("MainStageDuration", Members).GetValue(session);
            float ready = (float)stage.GetType().GetMethod("IncludeIdleRecovery", Members).Invoke(stage, new object[] { span });
            // 镜头跟起跳后 50 毫秒开始回正。1.967 秒切待机，混合到 2.117 秒即可交接，无需等完整片段。
            Assert.That(ready, Is.EqualTo(1.9666f + .15f).Within(.002f));
        }

        // 无参数，返回 void。暗影萝季落地粉尘早于动作末帧，回跳到粉尘点即应停住。
        [Test]
        public void ShadowRoseReachesHomeAtHerDustEvent()
        {
            Load("c2003", "c_rose_m_skill_01", true, false);
            var actor = (Component)Preview.GetField("caster", Members).GetValue(session);
            Vector3 home = actor.transform.position;
            Seek(2.102f);
            Assert.That(Vector3.Distance(home, actor.transform.position), Is.LessThan(.01f));
        }

        [TearDown] public void Close() { session?.Dispose(); session = null; }
        private void Seek(float at) => Preview.GetMethod("SeekStage", Members).Invoke(session, new object[] { at });

        [Test]
        public void PlaybackCrossesBothSidesOfTheCutWithoutSpeedingUpThePortrait()
        {
            Load("c1001", "c_ras_skill_03", false, false);
            var next = Preview.GetMethod("PlaybackCursor", Members);
            Assert.That(next, Is.Not.Null);
            float Cursor(float start, float dt) => (float)next.Invoke(session, new object[] { start, dt });
            var stage = Preview.GetField("playback", Members).GetValue(session);
            var tick = stage.GetType().GetMethod("TickPlayback", Members);
            Assert.That(tick, Is.Not.Null);
            var time = stage.GetType().GetProperty("StageTime", Members);
            float cursor = 0f;
            foreach (var (dt, expectedStage, expectedCursor) in new[]
                { (1f, 1.2f, 1.2f), (.74f, 1.848f, 2.048f), (1.15f, 1.968f, 3.218f) })
            {
                tick.Invoke(stage, new object[] { dt });
                cursor = Cursor(cursor, dt);
                Assert.That((float)time.GetValue(stage), Is.EqualTo(expectedStage).Within(.002f));
                Assert.That(cursor, Is.EqualTo(expectedCursor).Within(.002f));
            }
            Assert.That(Cursor(0f, 2.89f), Is.EqualTo(cursor).Within(.002f));
        }

        [TestCase("c1008", "c_aming_skill_03", .7f, 5.45f)]
        [TestCase("c1017", "c_acha_skill_03", 1.3f, 3.45f)]
        [TestCase("c1031", "c_lots_skill_03", .6f, 2.85f)]
        public void BlackBackdropDoesNotShowThePartyDuringTheSoloShot(string hero, string graph,
            float solo, float reveal)
        {
            Load(hero, graph, false, true);
            var ally = ActorPart("primaryTarget");
            Seek(solo);
            Assert.That(body.forceRenderingOff, Is.False);
            Assert.That(ally.forceRenderingOff, Is.True);
            Seek(reveal);
            Assert.That(ally.forceRenderingOff, Is.False);
        }

        [TestCase("c2008", "c_aming_m_skill_03", false, 5f)]
        [TestCase("c2028", "c_clarisa_m_skill_03", true, 4.2f)]
        [TestCase("c1060", "c_schniel_skill_02", false, 2.2f)]
        [TestCase("c1060", "c_schniel_skill_02", true, 2.2f)]
        public void TeamFadeKeepsThePerformerUntilItsOwnHide(string hero, string graph, bool right, float end)
        {
            Load(hero, graph, right, true);
            var ally = ActorPart("primaryTarget");
            Seek(.8f);
            Assert.That(ally.forceRenderingOff, Is.True);
            Assert.That(body.forceRenderingOff, Is.False);
            if (hero == "c1060")
            {
                Seek(1.51f);
                Assert.That(ally.forceRenderingOff && body.forceRenderingOff, Is.True);
                var world = (Transform)Preview.GetField("world", Members).GetValue(session);
                var gem = world.GetComponentsInChildren<MeshRenderer>().Single(r =>
                    r.name == global::AstralOath.Client.Core.NodeLabel.Format("schniel_skeff_sk2_2"));
                Assert.That(Mathf.Abs(gem.transform.position.x - body.transform.position.x), Is.LessThan(.5f));
            }
            Seek(end);
            Assert.That(ally.forceRenderingOff || body.forceRenderingOff, Is.False);
        }

        [TestCase("c1072", "c_secrete_skill_03", 1.95f)]
        [TestCase("c1074", "c_violetto_skill_03", 1.3f)]
        [TestCase("c1079", "c_chermia_skill_03", 2f)]
        public void TargetShotRevealsTheOnlyOpponent(string hero, string graph, float at)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("图形预览需要渲染设备。");
            session = (IDisposable)Activator.CreateInstance(Preview, true);
            Preview.GetMethod("Load", Members).Invoke(session, new object[] { hero, graph, null, "c1001", false, false, false });
            var target = ActorPart("primaryTarget");
            Seek(.35f);
            Assert.That(target.enabled, Is.False);
            Seek(at);
            Assert.That(target.enabled && !target.forceRenderingOff, Is.True);
        }

        [TestCase("c1005", "c_mercedes_skill_03", 1.1f, 2.5f)]
        [TestCase("c1027", "c_charles_skill_03", 1.6f, 3.6f)]
        [TestCase("c1094", "c_dizzy_skill_03", 1.9f, 6.95f)]
        public void CasterCloseUpDoesNotLeaveDistantOpponentsOnTheEdge(string hero, string graph,
            float close, float impact)
        {
            Load(hero, graph, false, false);
            var target = ActorPart("primaryTarget");
            Seek(close);
            Assert.That(target.enabled, Is.False);
            Seek(impact);
            Assert.That(target.enabled && !target.forceRenderingOff, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void GuardChargesOnTheCasterSide(bool right)
        {
            Load("c3002", "c_onehanded_ice_skill_03", right, false);
            Seek(.2f);
            var world = (Transform)Preview.GetField("world", Members).GetValue(session);
            var charge = world.GetComponentsInChildren<MeshRenderer>().Single(r =>
                r.name == global::AstralOath.Client.Core.NodeLabel.Format("charge_03"));
            Assert.That(Mathf.Abs(charge.transform.position.x - body.transform.position.x), Is.LessThan(1f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RasHatchSurvivesTheJumpButNotTheTargetShot(bool right)
        {
            Load("c1001", "c_ras_skill_03", right, false);
            MeshRenderer Hatch() => camera.GetComponentsInChildren<MeshRenderer>()
                .SingleOrDefault(r => r.sortingOrder == -19);
            Seek(1.65f);
            Assert.That(Hatch(), Is.Not.Null);
            Assert.That(Hatch().GetComponent<MeshFilter>().sharedMesh.colors[0].a, Is.GreaterThan(.9f));
            Seek(1.94f);
            Assert.That(Hatch(), Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DizzyCutsToTheFormationBeforeHidingIt(bool right)
        {
            Load("c1094", "c_dizzy_skill_03", right, false);
            var victim = ActorPart("primaryTarget");
            Seek(2.82f);
            Assert.That(victim.enabled && !victim.forceRenderingOff, Is.True);
            Assert.That(body.enabled, Is.False);
            var actors = (Component[])Preview.GetField("recipients", Members).GetValue(session);
            float centerX = actors.Average(a => camera.WorldToViewportPoint(a.transform.position).x);
            Assert.That(centerX, Is.InRange(.27f, .73f));
            Seek(5.7f);
            Assert.That(body.enabled, Is.False);
            Seek(6.85f);
            Assert.That(body.enabled && victim.enabled, Is.True);
        }

        [TestCase("c1089", "c_lilias_skill_03", 3.25f, 4.25f)]
        [TestCase("c2007", "c_wilderd_m_skill_03", 4.7f, 6.25f)]
        public void TheWideTargetShotDoesNotReintroduceTheCaster(string hero, string graph, float strike, float back)
        {
            Load(hero, graph, false, false);
            Seek(strike);
            Assert.That(body.enabled, Is.False);
            Assert.That(ActorPart("primaryTarget").enabled, Is.True);
            Seek(back);
            Assert.That(body.enabled && !body.forceRenderingOff, Is.True);
        }

        private Renderer ActorPart(string field, string part = "PresentationRenderer")
        {
            var actor = Preview.GetField(field, Members).GetValue(session);
            var component = (Component)actor.GetType().GetProperty(part, Members).GetValue(actor);
            return component.GetComponent<Renderer>();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CharlesArmyReplacesOnlyHisOwnBodyAndShadow(bool right)
        {
            Load("c1027", "c_charles_skill_03", right, false);
            var shadow = ActorPart("caster", "PresentationShadow");
            Seek(.8f);
            Assert.That(body.forceRenderingOff, Is.False);
            Seek(1.73f);
            Assert.That(body.forceRenderingOff && shadow.forceRenderingOff, Is.True);
            Seek(3.4f);
            Assert.That(body.forceRenderingOff || shadow.forceRenderingOff, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DizzyHidesRecipientsOnlyBetweenBlastAndReturn(bool right)
        {
            Load("c1094", "c_dizzy_skill_03", right, false);
            var target = ActorPart("primaryTarget");
            var shadow = ActorPart("primaryTarget", "PresentationShadow");
            Seek(3.3f);
            Assert.That(target.forceRenderingOff, Is.False);
            Seek(4.7f);
            Assert.That(target.forceRenderingOff && shadow.forceRenderingOff, Is.True);
            Assert.That(body.forceRenderingOff, Is.False);
            Seek(6.8f);
            Assert.That(target.forceRenderingOff || shadow.forceRenderingOff, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LulucaTargetFlashesDoNotReplaceTheSameNamedCasterLayer(bool right)
        {
            Load("c1082", "c_luluka_skill_03", right, false);
            var target = ActorPart("primaryTarget");
            Seek(4.25f);
            Assert.That(body.forceRenderingOff && target.forceRenderingOff, Is.True);
            Seek(4.4f);
            Assert.That(body.forceRenderingOff, Is.True);
            Assert.That(target.forceRenderingOff, Is.False);
            Seek(5.7f);
            Assert.That(body.forceRenderingOff || target.forceRenderingOff, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CharlotteShiftsBetweenActorAndVictimDuringTheTwoCuts(bool right)
        {
            Load("c2009", "c_charlotte_m_skill_03", right, false);
            var target = ActorPart("primaryTarget");
            Seek(.7f);
            Assert.That(target.forceRenderingOff && !body.forceRenderingOff, Is.True);
            Seek(2.1f);
            Assert.That(!target.forceRenderingOff && body.forceRenderingOff, Is.True);
            Seek(2.7f);
            Assert.That(target.forceRenderingOff && !body.forceRenderingOff, Is.True);
            Seek(3.2f);
            Assert.That(target.forceRenderingOff && body.forceRenderingOff, Is.True);
            Seek(4.4f);
            Assert.That(target.forceRenderingOff || body.forceRenderingOff, Is.False);
        }

        private Vector3 ShotAnchor(string source)
        {
            var world = (Transform)Preview.GetField("world", Members).GetValue(session);
            var layer = world.GetComponentsInChildren<MeshRenderer>().Single(renderer =>
                renderer.name == AstralOath.Client.Core.NodeLabel.Format(source));
            return camera.WorldToViewportPoint(layer.transform.position);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CharlesArmyAndStarfieldStayCentredOnBothSides(bool right)
        {
            Load("c1027", "c_charles_skill_03", right, false);
            Seek(2.04f);
            var army = ShotAnchor("charles_sk3_1eff_f3");
            var sky = ShotAnchor("charles_sk3eff_b");
            Assert.That(army.x, Is.EqualTo(right ? .74f : .26f).Within(.02f), "The portrait rig drifted to an enemy slot.");
            Assert.That(army.x, Is.EqualTo(sky.x).Within(.001f));
            Assert.That(army.y, Is.EqualTo(.34f).Within(.02f));
            Assert.That(camera.orthographicSize, Is.EqualTo(3.75f).Within(.02f));
            Seek(3.8f);
            Assert.That(ActorPart("primaryTarget").enabled, Is.True);
            Assert.That(camera.orthographicSize, Is.EqualTo(3.2f).Within(.02f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BellonaSeaStaysWithHerAndTheWaveRevealsItsVictims(bool right)
        {
            Load("c5071", "c_bellona_a01_skill_03", right, false);
            var target = ActorPart("primaryTarget");
            Seek(2.32f);
            var sea = ShotAnchor("bellona_a01_sk3_2eff_b");
            Assert.That(sea.x, Is.EqualTo(.5f).Within(.03f));
            Assert.That(sea.y, Is.EqualTo(.23f).Within(.02f));
            Assert.That(camera.orthographicSize, Is.EqualTo(4f).Within(.02f));
            Assert.That(target.enabled, Is.False);
            Seek(2.88f);
            Assert.That(camera.WorldToViewportPoint(body.bounds.center).y, Is.InRange(.42f, .45f));
            Seek(4.56f);
            Assert.That(target.enabled && !target.forceRenderingOff, Is.True);
            Assert.That(body.enabled, Is.False);
            Seek(6.65f);
            Assert.That(body.enabled, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BellonaUnderwaterCloseUpFillsTheFrame(bool right)
        {
            Load("c5071", "c_bellona_a01_skill_03", right, false);
            Seek(4.15f);
            var wave = ShotAnchor("bellona_a01_sk3_3eff_f");
            Assert.That(wave.x, Is.EqualTo(.5f).Within(.05f));
            Assert.That(wave.y, Is.EqualTo(.23f).Within(.05f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CharlesReturnsToHisOwnSlotUnderTheWhiteFlash(bool right)
        {
            Load("c1027", "c_charles_skill_03", right, false);
            var actor = (Component)Preview.GetField("caster", Members).GetValue(session);
            var shadow = ActorPart("caster", "PresentationShadow");
            var start = actor.transform.position;
            var shadowStart = shadow.transform.position;
            Seek(4.2f);
            Assert.That(Vector3.Distance(start, actor.transform.position), Is.GreaterThan(2f));
            Seek(7.07f);
            Assert.That(Vector3.Distance(start, actor.transform.position), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(shadowStart, shadow.transform.position), Is.LessThan(.001f));
        }

        [Test]
        public void CharlesCutsToTheSkyBeforeLooseParticlesExpire()
        {
            Load("c1027", "c_charles_skill_03", false, false);
            Seek(5.30f);
            Assert.That(ShotAnchor("charles_sk3_3eff").y, Is.EqualTo(.5f).Within(.03f));
            var hits = (System.Collections.Generic.IReadOnlyList<float>)Preview.GetProperty("HitTimes", Members).GetValue(session);
            Assert.That(hits.Count, Is.EqualTo(7));
            Assert.That(hits[0], Is.EqualTo(3.8f).Within(.001f));
            Assert.That(hits[1], Is.EqualTo(6.9f).Within(.001f));
            Assert.That(hits[6], Is.EqualTo(7.4f).Within(.001f));
        }

        [TestCase("c1027", "c_charles_skill_03", 1.93f, false)]
        [TestCase("c1027", "c_charles_skill_03", 1.93f, true)]
        [TestCase("c5071", "c_bellona_a01_skill_03", 2.54f, false)]
        [TestCase("c5071", "c_bellona_a01_skill_03", 2.54f, true)]
        public void WideCasterShotHasNoVerticalPlateSeam(string hero, string graph, float at, bool right)
        {
            Load(hero, graph, right, false);
            const int width = 1280, height = 540, strip = 90;
            var old = camera.targetTexture;
            var prev = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var edge = new Texture2D(strip, height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.aspect = (float)width / height;
                Seek(at);
                Preview.GetMethod("Render", Members).Invoke(session, null);
                RenderTexture.active = target;
                edge.ReadPixels(new Rect(right ? width - strip : 0, 0, strip, height), 0, 0, false);
                var pixels = edge.GetPixels32();
                // Average along the horizon for Charles, across sky and clouds for Bellona.
                int start = hero == "c1027" ? 130 : 245;
                int end = hero == "c1027" ? 230 : 490;
                for (int x = 1; x < strip; x++)
                {
                    int jump = 0;
                    for (int y = start; y < end; y++)
                    {
                        var a = pixels[y * strip + x - 1];
                        var b = pixels[y * strip + x];
                        jump += Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
                    }
                    Assert.That(jump / (3f * (end - start)), Is.LessThan(20f), "Vertical edge at " + x);
                }
            }
            finally
            {
                RenderTexture.active = prev;
                camera.targetTexture = old;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(edge);
            }
        }

        private Mesh CutinMesh(int order) => camera.GetComponentsInChildren<MeshRenderer>(true)
            .Single(r => r.sortingOrder == order && r.enabled).GetComponent<MeshFilter>().sharedMesh;

        [TestCase(false)]
        [TestCase(true)]
        public void BaikenPortraitHonoursFixedOrientationAndWarmCurtain(bool right)
        {
            Load("c1093", "c_baiken_skill_03", right, false);
            Preview.GetMethod("Seek", Members).Invoke(session, new object[] { 5f });
            Assert.That(CutinMesh(30000).uv[0].x, Is.Zero);
            var expected = new Color32(255, 252, 219, 255);
            Color rgb = expected;
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) rgb = rgb.linear;
            Assert.That(CutinMesh(29999).colors[0].b, Is.EqualTo(rgb.b).Within(.005f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OrdinaryPortraitStillMirrors(bool right)
        {
            Load("c1027", "c_charles_skill_03", right, false);
            Preview.GetMethod("Seek", Members).Invoke(session, new object[] { 3.6f });
            Assert.That(CutinMesh(30000).uv[0].x, Is.EqualTo(right ? 1f : 0f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RasStaysOffscreenBetweenTheCutAndTheReturn(bool right)
        {
            Load("c1001", "c_ras_skill_03", right, false);
            Seek(1.70f);
            Assert.That(body.enabled, Is.True);
            foreach (float at in new[] { 1.96f, 2.192f, 3.7f, 5.20f })
            {
                Seek(at);
                Assert.That(body.enabled, Is.False, "caster at " + at);
            }
            Seek(5.4f);
            Assert.That(body.enabled, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AngelicaLeavesTheHeldPoseWhenHerPartyReturns(bool right)
        {
            Load("c2062", "c_angelica_m_skill_03", right, true);
            var origin = body.transform.localPosition;
            var scale = body.transform.localScale;
            Seek(4.9f);
            Assert.That(Vector3.Distance(body.transform.localScale, scale), Is.GreaterThan(.01f));
            foreach (float at in new[] { 5.12f, 6.093f })
            {
                Seek(at);
                Assert.That(Vector3.Distance(body.transform.localScale, scale), Is.LessThan(.001f));
                Assert.That(Vector3.Distance(body.transform.localPosition, origin), Is.LessThan(.001f));
            }
        }

        [TestCase(false, 960)]
        [TestCase(true, 960)]
        [TestCase(false, 1280)]
        [TestCase(true, 1280)]
        public void MeadowHasNoBareFloorAtTheWidestPoint(bool right, int width)
        {
            Load("c2022", "c_ruell_m_skill_03", right, true);
            var old = camera.targetTexture;
            var prev = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, 540, 24, RenderTextureFormat.ARGB32);
            var floor = new Texture2D(width, 24, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.aspect = width / 540f;
                foreach (float at in new[] { 4.15f, 4.68f, 4.9f })
                {
                    Seek(at);
                    Preview.GetMethod("Render", Members).Invoke(session, null);
                    RenderTexture.active = target;
                    floor.ReadPixels(new Rect(0,0,width,24),0,0);
                    var pixels = floor.GetPixels32();
                    // The exposed underlay changes from black to dark amber. Count that
                    // range directly. The meadow also contains dark red flowers on wider screens.
                    int exposed = pixels.Count(c => c.r < 75 && c.g < 50 && c.b < 25);
                    Assert.That(exposed, Is.LessThan(pixels.Length * .03f), "Meadow bottom at " + at);
                }
            }
            finally
            {
                RenderTexture.active = prev;
                camera.targetTexture = old;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(floor);
            }
        }
    }
}
