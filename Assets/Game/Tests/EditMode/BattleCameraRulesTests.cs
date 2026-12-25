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
