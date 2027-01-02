#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using EditorSceneManager = global::AstralOath.Editor.NameScenes;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Newtonsoft.Json.Linq;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class ArenaBattlePlaybackTests
    {
        private static readonly BindingFlags Members = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        private const string CatalogPath = "Assets/Game/Modules/BattleScene/Configs/battle-catalog.json";

        [TestCase(true)]
        [TestCase(false)]
        public void ReceivesFullServerBattleAndPreservesAuthorityForBothSeats(bool host)
        {
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(AssetDatabase.LoadAssetAtPath<TextAsset>(CatalogPath).text);
            var match = BattlePreviewFactory.Create("draft-match", 7723, catalog,
                new[] { "c1001", "c1002", "c1008", "c1005" },
                new[] { "c1003", "c1004", "c1062", "c1007" }, duel: true);
            var before = match.Snapshot;
            var actor = before.GetUnit(before.CurrentActorId);
            var skill = actor.Form.SkillIds[0];
            var action = new BattleAiPolicy(catalog).ChooseTarget(before, skill);
            var result = match.Submit(new BattleSkillCommand(before.BattleId, before.RulesVersion, 1, "turn-1",
                before.CurrentActorId, action.SkillId, action.TargetId));
            Assert.That(result.Status, Is.EqualTo(BattleCommandStatus.Accepted));

            var sessionType = typeof(BattleOnlineLaunch).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession", true);
            using var session = (IDisposable)Activator.CreateInstance(sessionType, Members, null,
                new object[] { new Uri("http://localhost"), "room", "draft-match", "test-hash", "token", host,
                    Enum.Parse(sessionType.GetProperty("Mode", Members).PropertyType, "MockArena"), null }, null);
            sessionType.GetField("heroes", Members).SetValue(session, catalog.heroes.ToDictionary(row => row.id, StringComparer.Ordinal));
            var wire = Newtonsoft.Json.Linq.JObject.Parse(JsonConvert.SerializeObject(
                new { ContentHash = "test-hash", Snapshot = result.Snapshot, SnapshotReset = false, Events = result.Events },
                new JsonSerializerSettings { ContractResolver = new CamelCasePropertyNamesContractResolver() }));
            var update = sessionType.GetMethod("Read", Members).Invoke(session, new object[] { wire, true, before.LastEventSequence });
            Assert.That(update.GetType().GetField("Reset", Members).GetValue(update), Is.False);
            var snapshot = (BattleSnapshot)update.GetType().GetField("Snapshot", Members).GetValue(update);
            var events = (BattleFlowEvent[])update.GetType().GetField("Events", Members).GetValue(update);
            var mine = snapshot.Units.Single(unit => unit.Slot.Side == BattleSide.Ally && unit.Slot.Position == 1);
            Assert.That(mine.DefinitionId, Is.EqualTo(host ? "c1001" : "c1003"));
            Assert.That(mine.InstanceId, Is.EqualTo(host ? "ally-1" : "enemy-1"), "The server's IDs still determine legal commands.");
            Assert.That(snapshot.AllySoul, Is.EqualTo(host ? result.Snapshot.AllySoul : result.Snapshot.EnemySoul));
            Assert.That(snapshot.EnemySoul, Is.EqualTo(host ? result.Snapshot.EnemySoul : result.Snapshot.AllySoul));
            var soulEvents = result.Events.Where(item => item.Kind == BattleFlowEventKind.SoulChanged).ToArray();
            Assert.That(soulEvents.Length, Is.Positive);
            Assert.That(events.Where(item => item.Kind == BattleFlowEventKind.SoulChanged).Select(item => item.Side),
                Is.EqualTo(soulEvents.Select(item => host ? item.Side :
                    item.Side == BattleSide.Ally ? BattleSide.Enemy : BattleSide.Ally)));
            Assert.That(snapshot.LastEventSequence, Is.EqualTo(result.Snapshot.LastEventSequence));
            Assert.That(events.Select(item => item.Sequence), Is.EqualTo(result.Events.Select(item => item.Sequence)));

            var gap = sessionType.GetMethod("Read", Members).Invoke(session, new object[] { wire, true, 0UL });
            Assert.That(gap.GetType().GetField("Reset", Members).GetValue(gap), Is.True);
        }

        [UnityTest]
        public IEnumerator NativeGateAndIgnitionPlayAndReleaseTheOverlay()
        {
            var assembly = typeof(BattleOnlineLaunch).Assembly;
            var resource = AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            Assert.That(resource, Is.Not.Null);
            var assetType = resource.GetType();
            var close = (TextAsset)assetType.GetField("closeCfx", Members).GetValue(resource);
            var open = (TextAsset)assetType.GetField("openCfx", Members).GetValue(resource);
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(close), Is.EqualTo("treff_pd_pvp_battle_close.cfx"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(open), Is.EqualTo("treff_pd_pvp_battle_open.cfx"));
            var ignition = (TextAsset)assetType.GetField("ignitionCfx", Members).GetValue(resource);
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(ignition), Is.EqualTo("eff_pvp_intro.cfx"),
                "World Arena uses the white serif intro with red vertical light and translucent strip.");
            var closeAudio = (AudioClip)assetType.GetField("doorClose", Members).GetValue(resource);
            var openAudio = (AudioClip)assetType.GetField("doorOpen", Members).GetValue(resource);
            Assert.That(closeAudio && global::AstralOath.Client.Common.SourceAssetKey.Of(closeAudio) == "DoorClose" && closeAudio.length > 1.5f, Is.True);
            Assert.That(openAudio && global::AstralOath.Client.Common.SourceAssetKey.Of(openAudio) == "DoorOpen" && openAudio.length > 1.5f, Is.True);
            var backdrop = (Sprite)assetType.GetField("arenaBackdrop", Members).GetValue(resource);
            Assert.That(backdrop && global::AstralOath.Client.Common.SourceAssetKey.Of(backdrop) == "rta_021", Is.True);
            var labels = assetType.GetNestedType("Copy", BindingFlags.NonPublic);
            var copy = labels.GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,
                new object[] { assetType.GetField("zhHans", Members).GetValue(resource) });
            Assert.That(labels.GetField("arenaTitle").GetValue(copy), Is.EqualTo("决斗场"));
            var type = assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineGate", true);
            GameObject listener = UnityEngine.Object.FindObjectOfType<AudioListener>() ?
                null : new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Test Audio Listener"), typeof(AudioListener));
            try
            {
                using var gate = (IDisposable)Activator.CreateInstance(type, Members, null, new[] { resource }, null);
                var stage = (GameObject)type.GetField("stage", Members).GetValue(gate);
                var players = (System.Collections.Generic.Dictionary<string, AstralOath.Client.Skeletons.ISkeletonPlayer>)
                    type.GetField("players", Members).GetValue(gate);
                foreach (var shot in new[]
                {
                    (method: "CloseAsync", layer: "treff_pd_pvp_battle_close_f", time: .60f, file: "pvp-gate-closing"),
                    (method: "OpenAsync", layer: "treff_pd_pvp_battle_open_f", time: .35f, file: "pvp-gate-opening"),
                    (method: "IgniteAsync", layer: "eff_pvp_outro_draw", time: .66f, file: "pvp-ignition")
                })
                {
                    var task = (Task)type.GetMethod(shot.method, Members).Invoke(gate, new object[] { CancellationToken.None });
                    float deadline = Time.realtimeSinceStartup + 15f;
                    bool captured = false;
                    while (!task.IsCompleted && Time.realtimeSinceStartup < deadline)
                    {
                        if (!captured && players[shot.layer].Time >= shot.time)
                        {
                            // Wait for the transition camera to render the sampled pose.
                            yield return null;
                            CaptureTransition(gate, type, shot.file, false);
                            captured = true;
                        }
                        yield return null;
                    }
                    Assert.That(captured, Is.True, "The source animation must reach the captured frame.");
                    Assert.That(task.IsCompleted, Is.True, shot.method);
                    task.GetAwaiter().GetResult();
                    if (shot.method == "CloseAsync")
                    {
                        yield return null;
                        var active = stage.GetComponentsInChildren<MeshRenderer>().Select(renderer => renderer.name);
                        Assert.That(active, Is.EquivalentTo(new[]
                        {
                            "treff_pd_pvp_battle_close_b", "treff_pd_pvp_battle_close_f", "treff_pd_pvp_battle_close_m"
                        }.Select(global::AstralOath.Client.Core.NodeLabel.Format)), "The three native loop layers must cover both scenes until reveal.");
                        CaptureTransition(gate, type, "pvp-gate-closed", true);
                    }
                }
                using var cancel = new CancellationTokenSource();
                var interrupted = (Task)type.GetMethod("CloseAsync", Members).Invoke(gate, new object[] { cancel.Token });
                var closingSound = UiAudioLifetimeTests.Playing(closeAudio).Single();
                cancel.Cancel();
                while (!interrupted.IsCompleted) yield return null;
                Assert.That(interrupted.IsCanceled, Is.True);
                gate.Dispose();
                Assert.That(closingSound && closingSound.isPlaying, Is.True);
                yield return new WaitForSecondsRealtime(.27f);
                yield return null;
                Assert.That(!closingSound, Is.True);
            }
            finally
            {
                if (listener) UnityEngine.Object.Destroy(listener);
            }
            yield return null;
            Assert.That(GameObject.Find(global::AstralOath.Client.Core.NodeLabel.Path("Online Battle Gate")), Is.Null);
        }

        [Test]
        public void TeamHealthRetainsTheHitAtTheOuterEdgeBeforeRetracting()
        {
            var art = AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Team HP test"), typeof(RectTransform), typeof(Canvas));
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleHud.prefab");
                var map = UnityEngine.Object.Instantiate(prefab, canvas.transform, false).GetComponent<BindingMap>();
                var load = typeof(BattleOnlineTransitionAssets).GetNestedType("Copy", BindingFlags.NonPublic)
                    .GetMethod("Load", BindingFlags.NonPublic | BindingFlags.Static);
                var copy = load.Invoke(null, new[] { art.GetType().GetField("zhHans", Members).GetValue(art) });
                var type = typeof(BattleOnlineLaunch).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineHud");
                using var view = (IDisposable)Activator.CreateInstance(type, Members, null, new object[] { map, null, copy, null, art, null }, null);
                void Health(long hp) => type.GetMethod("SetHealth", Members).Invoke(view, new object[] { hp, 100L, hp, 100L });
                void Tick(float delta) => type.GetMethod("Tick", Members).Invoke(view, new object[] { delta });
                var images = canvas.GetComponentsInChildren<UnityEngine.UI.Image>(true);
                foreach (string side in new[] { "Local", "Opponent" })
                {
                    var fill = images.Single(image => image.name == global::AstralOath.Client.Core.NodeLabel.Format(side + " Team Health"));
                    Assert.That(fill.fillOrigin, Is.EqualTo(side == "Local" ? 1 : 0), side);
                }
                Health(100);
                Health(75);
                var tail = images.Single(image => image.name == global::AstralOath.Client.Core.NodeLabel.Format("Local Team Damage"));
                Tick(.18f);
                Assert.That(tail.fillAmount, Is.EqualTo(1f));
                Health(75);
                Tick(.72f);
                Assert.That(tail.fillAmount, Is.InRange(.751f, .999f));
                Tick(.55f);
                Assert.That(tail.fillAmount, Is.EqualTo(.75f));
                Health(90);
                Assert.That(tail.fillAmount, Is.EqualTo(.90f).Within(.001f));
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        [UnityTest]
        public IEnumerator CountdownVisiblePixelsCenterOnTheNativeRing()
        {
            const string prefabPath = "Assets/Game/Modules/BattleScene/Res/Prefab/BattleHud.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Countdown test"), typeof(RectTransform), typeof(Canvas));
            var bindings = UnityEngine.Object.Instantiate(prefab, canvas.transform, false).GetComponent<BindingMap>();
            var resource = AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            var assetType = resource.GetType();
            var copyType = assetType.GetNestedType("Copy", BindingFlags.NonPublic);
            var copy = copyType.GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,
                new[] { assetType.GetField("zhHans", Members).GetValue(resource) });
            var type = typeof(BattleOnlineLaunch).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineHud", true);
            try
            {
                using var view = (IDisposable)Activator.CreateInstance(type, Members, null,
                    new object[] { bindings, null, copy, null, resource, null }, null);
                var draw = type.GetMethod("ShowTurn", Members);
                var clockRoot = (RectTransform)type.GetField("clockRoot", Members).GetValue(view);
                var allDigits = clockRoot.GetComponentsInChildren<UnityEngine.UI.Image>(true)
                    .Where(item => global::AstralOath.Client.Core.NodeLabel.Original(item.name).StartsWith("Countdown ", StringComparison.Ordinal)).ToArray();
                foreach (int seconds in new[] { 0, 1, 9, 10, 30, 88, 100, 120, 9 })
                {
                    var clock = new BattleTurnClockView { DecisionSeconds = 120, ServerNowUnixMilliseconds = 1000,
                        DeadlineUnixMilliseconds = 1000 + seconds * 1000L };
                    draw.Invoke(view, new object[] { BattleSide.Ally, true, clock, 0d });
                    var visible = allDigits.Where(item => item.enabled).ToArray();
                    Assert.That(visible.Length, Is.EqualTo(seconds < 10 ? 1 : seconds < 100 ? 2 : 3));
                    Vector2 low = Vector2.one * float.PositiveInfinity;
                    Vector2 high = Vector2.one * float.NegativeInfinity;
                    foreach (var glyph in visible)
                    {
                        // Decode the actual Unity sprite input. Do not test the generated metrics against themselves.
                        var pixels = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        try
                        {
                            Assert.That(pixels.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(glyph.sprite))), Is.True);
                            var colors = pixels.GetPixels32();
                            var rect = glyph.rectTransform;
                            var size = rect.sizeDelta;
                            var origin = rect.anchoredPosition - size * .5f;
                            for (int y = 0; y < pixels.height; y++)
                            for (int x = 0; x < pixels.width; x++)
                            {
                                if (colors[y * pixels.width + x].a <= 15) continue;
                                low = Vector2.Min(low, origin + Vector2.Scale(size, new Vector2(x / (float)pixels.width, y / (float)pixels.height)));
                                high = Vector2.Max(high, origin + Vector2.Scale(size, new Vector2((x + 1f) / pixels.width, (y + 1f) / pixels.height)));
                            }
                        }
                        finally { UnityEngine.Object.Destroy(pixels); }
                    }
                    Assert.That(((low + high) * .5f).magnitude, Is.LessThan(.05f), $"{seconds} must center its visible pixels.");
                }
            }
            finally { UnityEngine.Object.Destroy(canvas); }
            yield return null;
        }

        [TestCase(1920, 1080, 1920, 1080, false)]
        [TestCase(1920, 1080, 1920, 1080, true)]
        [TestCase(3840, 2160, 3840, 2160, false)]
        [TestCase(3840, 2160, 3840, 2160, true)]
        [TestCase(5120, 1800, 4096, 1440, false)]
        [TestCase(1800, 5120, 1440, 4096, true)]
        public void GateRendersViewportPixelsWithAuthoredFraming(int width, int height, int expectedWidth, int expectedHeight, bool ignition)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || SystemInfo.maxTextureSize < Mathf.Max(width, height))
                Assert.Ignore("This graphics device cannot render the requested viewport.");
            var type = typeof(BattleOnlineLaunch).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineGate", true);
            var resource = AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            using var token = new CancellationTokenSource();
            using var gate = (IDisposable)Activator.CreateInstance(type, Members, null, new[] { resource }, null);
            var canvas = ((GameObject)type.GetField("overlay", Members).GetValue(gate)).GetComponent<Canvas>();
            var effectCamera = (Camera)type.GetField("camera", Members).GetValue(gate);
            var viewport = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Gate output camera"), typeof(Camera)).GetComponent<Camera>();
            var output = RenderTexture.GetTemporary(width, height, 0);
            try
            {
                viewport.enabled = false;
                viewport.targetTexture = output;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = viewport;
                Canvas.ForceUpdateCanvases();
                string phase = ignition ? "IgniteAsync" : "OpenAsync";
                var task = (Task)type.GetMethod(phase, Members).Invoke(gate, new object[] { token.Token });
                if (task.IsFaulted) task.GetAwaiter().GetResult();
                var target = effectCamera.targetTexture;
                if (Environment.GetEnvironmentVariable("ASTRAL_ARENA_CAPTURE_DIR") is string captureDir && captureDir.Length > 0)
                {
                    var advance = type.GetMethod("Advance", Members);
                    int frames = ignition ? 40 : 21;
                    for (int frame = 1; frame <= frames; ++frame)
                        advance.Invoke(gate, new object[] { frame / 60f, 1f / 60f });
                    effectCamera.Render();
                    CaptureTransition(gate, type, $"gate-{phase}-{width}x{height}", false);
                }
                var aspect = width / (float)height;
                float frameScale = ignition ? Mathf.Max(1f, (16f / 9f) / aspect) : Mathf.Min(1f, (16f / 9f) / aspect);
                Assert.That(effectCamera.orthographicSize, Is.EqualTo(3.6f * frameScale).Within(.001f));
                Assert.That(new Vector2Int(target.width, target.height), Is.EqualTo(new Vector2Int(expectedWidth, expectedHeight)));
            }
            finally
            {
                token.Cancel();
                viewport.targetTexture = null;
                RenderTexture.ReleaseTemporary(output);
                UnityEngine.Object.Destroy(viewport.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator IgnitionCoversTheCanvasAtWideAndTabletAspectRatios()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("A graphics device is required to check the transition camera.");

            var assembly = typeof(BattleOnlineLaunch).Assembly;
            var type = assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineGate", true);
            var resource = AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            using var cancellation = new CancellationTokenSource();
            using var gate = (IDisposable)Activator.CreateInstance(type, Members, null, new[] { resource }, null);
            var overlay = (GameObject)type.GetField("overlay", Members).GetValue(gate);
            var effectCamera = (Camera)type.GetField("camera", Members).GetValue(gate);
            var canvas = overlay.GetComponent<Canvas>();
            var picture = overlay.GetComponentInChildren<UnityEngine.UI.RawImage>();
            var viewport = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Test viewport"), typeof(Camera));
            var outputCamera = viewport.GetComponent<Camera>();
            outputCamera.enabled = false;
            var task = (Task)type.GetMethod("IgniteAsync", Members).Invoke(gate, new object[] { cancellation.Token });
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = outputCamera;
                foreach (var size in new[] { new Vector2Int(1920, 900), new Vector2Int(2240, 960), new Vector2Int(1440, 1080) })
                {
                    var output = RenderTexture.GetTemporary(size.x, size.y, 0);
                    outputCamera.targetTexture = output;
                    try
                    {
                        Canvas.ForceUpdateCanvases();
                        yield return null;
                        yield return null;
                        var target = effectCamera.targetTexture;
                        float outputAspect = size.x / (float)size.y;
                        Assert.That(target.width / (float)target.height, Is.EqualTo(outputAspect).Within(.003f),
                            "A fixed-size intermediate surface cuts off the native translucent effects inside the visible frame.");
                        Assert.That(effectCamera.aspect, Is.EqualTo(outputAspect).Within(.003f));
                        Assert.That(picture.texture, Is.SameAs(target));
                        var bounds = picture.rectTransform.rect.size;
                        var rootBounds = ((RectTransform)canvas.transform).rect.size;
                        Assert.That(bounds.x, Is.EqualTo(rootBounds.x).Within(1f));
                        Assert.That(bounds.y, Is.EqualTo(rootBounds.y).Within(1f));
                        yield return null;
                        Assert.That(effectCamera.targetTexture, Is.SameAs(target), "Avoid reallocating if the output size is stable.");
                    }
                    finally
                    {
                        outputCamera.targetTexture = null;
                        RenderTexture.ReleaseTemporary(output);
                    }
                }
            }
            finally
            {
                cancellation.Cancel();
                UnityEngine.Object.Destroy(viewport);
            }
        }

        private static void CaptureTransition(IDisposable gate, Type gateType, string filename, bool requireOpaqueCenter)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            string folder = Environment.GetEnvironmentVariable("ASTRAL_ARENA_CAPTURE_DIR");
            if (string.IsNullOrEmpty(folder) && !requireOpaqueCenter) return;
            var target = (RenderTexture)gateType.GetField("texture", Members).GetValue(gate);
            var previous = RenderTexture.active;
            bool full = !string.IsNullOrEmpty(folder);
            int width = full ? target.width : 4;
            int height = full ? target.height : 4;
            var sample = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target;
                sample.ReadPixels(new Rect((target.width - width) / 2, (target.height - height) / 2, width, height), 0, 0);
                if (requireOpaqueCenter)
                {
                    var center = sample.GetPixel(width / 2, height / 2);
                    Assert.That(center.a, Is.GreaterThan(.6f),
                        "The native closed gate must render opaque pixels over the previous screen.");
                    Assert.That(center.b, Is.GreaterThan(center.r + .08f), "The closed gate must show the authored blue diamond.");
                }
                if (full)
                {
                    Directory.CreateDirectory(folder);
                    File.WriteAllBytes(Path.Combine(folder, filename + ".png"), sample.EncodeToPNG());
                }
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.Destroy(sample);
            }
        }

        [UnityTest]
        public IEnumerator FormationPreloadKeepsBattleHiddenAndDiscardsTheUnusedScene()
        {
            var home = SceneManager.GetActiveScene();
            var services = new EditorBattlePreload();
            using var lifetime = new CancellationTokenSource();
            int parsedDefaultRigs = -1;
            void ObserveLoadedScene(Scene loaded, LoadSceneMode mode)
            {
                if (mode != LoadSceneMode.Additive || loaded.path != BattleOnlineLaunch.ScenePath) return;
                parsedDefaultRigs = loaded.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<BattlePreviewActor>(true))
                    .Count(actor => actor.GetComponentsInChildren<MeshFilter>(true).Any(mesh => global::AstralOath.Client.Core.NodeLabel.Original(mesh.name).StartsWith("Skeleton ", StringComparison.Ordinal)));
            }
            // Subscribe before preload parks the roots so a brief default rig allocation cannot go unnoticed.
            SceneManager.sceneLoaded += ObserveLoadedScene;
            var prep = BattleOnlineLaunch.BeginPreload(services, services, lifetime.Token);
            Assert.That(prep, Is.Not.Null);
            try
            {
                float expires = Time.realtimeSinceStartup + 20f;
                Scene scene;
                do
                {
                    Assert.That(Time.realtimeSinceStartup, Is.LessThan(expires), "Preload never settled.");
                    yield return null;
                    scene = SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath);
                } while (!scene.isLoaded || !services.Finished);

                Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(home));
                Assert.That(BattleOnlineLaunch.IsActive, Is.False);
                Assert.That(parsedDefaultRigs, Is.Zero, "The staged scene should not parse its offline demo roster.");
                Assert.That(scene.GetRootGameObjects().All(root => !root.activeSelf), Is.True,
                    "Cameras, input and the offline simulation must stay hidden during formation.");
                Assert.That(scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleHudPreview>(true))
                    .Single().SimulationSnapshot, Is.Null);
                // 模拟战直接复用未激活场景中的音频资源，验证不会额外加载技能预览场景。
                var pending = prep.PreparePickAudioAsync("c5071", lifetime.Token);
                while (!pending.IsCompleted && Time.realtimeSinceStartup < expires) yield return null;
                Assert.That(pending.IsCompleted, Is.True);
                using (var pick = pending.GetAwaiter().GetResult())
                {
                    Assert.That(pick, Is.Not.Null);
                    pick.PlayTurnReady("c5071");
                    pick.Tick();
                    var voice = pick.GetType().GetField("Voice", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(pick);
                    Assert.That(voice.GetType().GetProperty("StartedTurnReadyCount").GetValue(voice), Is.EqualTo(1));
                }
                Assert.That(scene.GetRootGameObjects().All(root => !root.activeSelf), Is.True);
                Assert.That(services.AssetRequests, Is.EqualTo(1));
                lifetime.Cancel();
                prep.Dispose();
                while (scene.isLoaded)
                {
                    Assert.That(Time.realtimeSinceStartup, Is.LessThan(expires), "Unused staged scene never unloaded.");
                    yield return null;
                }
                Assert.That(services.Releases, Is.EqualTo(1));
            }
            finally
            {
                SceneManager.sceneLoaded -= ObserveLoadedScene;
                prep.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator TowerUsesOnlyTheLatestFormationAndReusesReadyModels()
        {
            var task = CompareTowerRosterLoading();
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        private static async Task CompareTowerRosterLoading()
        {
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(AssetDatabase.LoadAssetAtPath<TextAsset>(CatalogPath).text);
            string[] allies = { "c1001", "c1005", "c1062", "c1007" }, enemies = { "c1002", "c1003", "c1001", "c1005" };
            var ids = enemies.Concat(allies).Distinct().ToArray();
            var opening = BattlePreviewFactory.Create("tower-formation", 7723, catalog, allies, enemies, duel:true).Snapshot;
            foreach (bool warm in new[] { false, true })
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                var services = new EditorBattlePreload();
                var lease = BattleOnlineLaunch.BeginPreload(services, services, deadline.Token);
                Assert.That(lease, Is.Not.Null);
                try
                {
                    if (warm)
                    {
                        lease.WarmRoster(new[] { "c1008" });
                        lease.WarmRoster(ids);
                    }
                    await (Task)lease.GetType().GetField("scene", Members).GetValue(lease);
                    var host = services.Scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleHudPreview>(true)).Single();
                    var prepared = (IDictionary)typeof(BattleHudPreview).GetField("preparedModels", Members).GetValue(host);
                    if (warm)
                    {
                        while (!ids.All(id => prepared.Contains(id)))
                        {
                            deadline.Token.ThrowIfCancellationRequested();
                            await Task.Yield();
                        }
                        Assert.That(services.Packs, Does.Not.Contain("c1008"), "A retired team queued before scene load must never fetch its pack.");
                    }
                    var jobs = ids.Where(id => prepared.Contains(id)).ToDictionary(id => id,
                        id => (Task)prepared[id].GetType().GetField("Task", Members).GetValue(prepared[id]));
                    await Task.WhenAll(jobs.Values);
                    Assert.That(jobs.Count, Is.EqualTo(warm ? ids.Length : 0));
                    Assert.That(services.Scene.GetRootGameObjects().All(root => !root.activeSelf), Is.True);
                    double start = Time.realtimeSinceStartupAsDouble;
                    await (Task)typeof(BattleHudPreview).GetMethod("ConfigureOnlineRosterAsync", Members)
                        .Invoke(host, new object[] { opening, deadline.Token });
                    Debug.Log($"ASTRAL_TOWER_ROSTER_PROBE ready={jobs.Count} count={ids.Length} rosterMs={(Time.realtimeSinceStartupAsDouble-start)*1000:F0}");
                    Assert.That(services.Packs, Is.EquivalentTo(ids.Append("shared")), "Each pack should be requested exactly once.");
                    var applied = (IDictionary)typeof(BattleHudPreview).GetField("onlineModels", Members).GetValue(host);
                    foreach (var pair in jobs)
                        Assert.That(applied[pair.Key], Is.SameAs(pair.Value.GetType().GetProperty("Result").GetValue(pair.Value)), pair.Key);
                }
                finally
                {
                    lease.Dispose();
                    await (Task)lease.GetType().GetProperty("Cleanup", Members).GetValue(lease);
                }
                Assert.That(services.Releases, Is.EqualTo(services.AssetRequests));
            }
        }

        [UnityTest]
        public IEnumerator TowerChangingTeamsReleasesRetiredPacksAndCancellingEntryReleasesTheScene()
        {
            var task = ChangeTowerTeam();
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        // 模拟场景已加载后连续切队并取消入场。无参数，返回 Task 表示预热与清理检查完成。
        private static async Task ChangeTowerTeam()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var services = new EditorBattlePreload();
            var lease = BattleOnlineLaunch.BeginPreload(services, services, deadline.Token);
            Assert.That(lease, Is.Not.Null);
            try
            {
                await (Task)lease.GetType().GetField("scene", Members).GetValue(lease);
                lease.WarmRoster(new[] { "c1001", "c1005" });
                Assert.That(services.Packs, Does.Contain("c1001"), "场景就绪时首队首个资源立即开始准备。");
                while (!services.Packs.Contains("c1005"))
                {
                    deadline.Token.ThrowIfCancellationRequested();
                    await Task.Yield();
                }
                Assert.That(services.Packs, Is.EquivalentTo(new[] { "shared", "c1001", "c1005" }));
                lease.WarmRoster(new[] { "c1001", "c1008" });
                await Task.Yield();
                lease.WarmRoster(new[] { "c1001", "c1062" });
                Assert.That(services.Packs, Does.Not.Contain("c1008"), "短暂停留的队伍不应挤掉已加载的模型。");
                while (!services.Packs.Contains("c1062"))
                {
                    deadline.Token.ThrowIfCancellationRequested();
                    await Task.Yield();
                }
                Assert.That(services.Packs, Is.EquivalentTo(new[] { "shared", "c1001", "c1005", "c1062" }));
                Assert.That(services.Releases, Is.EqualTo(1), "An unselected pack must not remain resident until launch.");

                try
                {
                    await BattleOnlineLaunch.LoadTowerAsync(services, services, null, "", "", "", "hash", "",
                        new CancellationToken(true), null, null, prepared:lease);
                    Assert.Fail("Cancelled entry must not connect or activate the scene.");
                }
                catch (OperationCanceledException) { }
                await (Task)lease.GetType().GetProperty("Cleanup", Members).GetValue(lease);
                Assert.That(services.Scene.isLoaded, Is.False);
                Assert.That(services.Releases, Is.EqualTo(services.AssetRequests));
            }
            finally
            {
                lease.Dispose();
                await (Task)lease.GetType().GetProperty("Cleanup", Members).GetValue(lease);
            }
        }

        // 构建只读录像首帧，校验同一持有者连续触发两件神器时，两个图标分别位于对应名称左侧。
        // 无参数，返回 IEnumerator，等待实际回放场景入场与释放。
        [UnityTest, Timeout(90000)]
        public IEnumerator ReplayShowsEachArtifactCombatIconBeforeItsName()
        {
            var task = VerifyReplayArtifactIcons();
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        // 无参数，返回 Task，使用当前工作区配表及实际战斗图标。
        private static async Task VerifyReplayArtifactIcons()
        {
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(AssetDatabase.LoadAssetAtPath<TextAsset>(CatalogPath).text);
            var match = BattlePreviewFactory.Create("artifact-replay", 7723, catalog,
                new[] { "c1001", "c1002", "c1008", "c1005" },
                new[] { "c1003", "c1004", "c1062", "c1007" }, duel: true);
            var serializer = JsonSerializer.Create(new JsonSerializerSettings { ContractResolver = new CamelCasePropertyNamesContractResolver() });
            var state = JObject.FromObject(match.Snapshot, serializer);
            var events = JArray.FromObject(match.OpeningEvents, serializer);
            var gallery = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var ids = new[] { "efm01", "efr02", "efa08" };
            foreach (var id in ids)
            {
                var cue = JObject.FromObject(BattleDualAttackTimingTests.Event(BattleFlowEventKind.ArtifactTriggered,
                    "ally-1", id, null, BattleActionOrigin.Primary, amount: id == "efa08" ? 3 : 0, target: "ally-1"), serializer);
                cue["sequence"] = events.Count + 1;
                events.Add(cue);
            }
            state["lastEventSequence"] = events.Count;
            var hash = new string('b', 64);
            var detail = JObject.FromObject(new {
                record = new { mode = "arena", replayAvailable = true, replayVersion = 1, rulesVersion = match.Snapshot.RulesVersion, contentHash = hash },
                presentation = new { archiveId = new string('a', 32), catalogHash = hash },
                configuration = new { catalog }, initial = state, result = state
            });
            var tape = new JArray(JObject.FromObject(new {
                index = 0, decisionMilliseconds = 0, totalWaitMilliseconds = 0,
                update = new { contentHash = hash, snapshotReset = false, snapshot = state, events }
            }));
            var replay = BattleReplayData.ParseWorkspace(detail.ToString(), tape.ToString());
            var controls = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/ReplayBar.prefab");
            var labels = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/Arena/Configs/BattleRecordText.json").text)["rows"]
                .ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            using var players = new BattleOnlinePlayers("QA 01", "QA 02", "c1001", "c1003",
                global::AstralOath.Editor.TestCharacterArt.Thumb("c1001"), global::AstralOath.Editor.TestCharacterArt.Thumb("c1003"));
            var services = new EditorBattlePreload();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            Assert.That(BattleOnlineLaunch.IsActive, Is.False);
            try
            {
                await BattleOnlineLaunch.LoadReplayAsync(services, services, replay, controls, key => labels[key], deadline.Token,
                    players, gallery.BattleCue);
                var host = services.Scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleHudPreview>(true)).Single();
                var hud = host.GetComponentInChildren<BindingMap>();
                var words = hud.transform.Find(NodeLabel.Path("Unit Status/Allies/01 Front/Effect Words"));
                Canvas.ForceUpdateCanvases();
                foreach (var id in ids)
                {
                    var entry = gallery.Find(id);
                    var caption = words.GetComponentsInChildren<GameText>(true).Single(t => t.text == entry.template.Name + (id == "efa08" ? "x3" : ""));
                    var icon = caption.transform.parent.GetComponentInChildren<UnityEngine.UI.Image>(true);
                    Assert.That(icon.isActiveAndEnabled, Is.True, id);
                    Assert.That(icon.sprite, Is.SameAs(entry.combatIcon), id);
                    Assert.That(icon.rectTransform.anchoredPosition.x + icon.rectTransform.rect.xMax,
                        Is.LessThan(caption.rectTransform.rect.xMin), id);
                }
                var folder = Environment.GetEnvironmentVariable("ASTRAL_ACTION_FEEDBACK_CAPTURE_DIR");
                if (!string.IsNullOrEmpty(folder))
                {
                    await Task.Delay(150, deadline.Token);
                    var capture = BattleActionFeedbackVisualTests.CaptureScene(services.Scene, "replay-artifacts", folder);
                    using var dispose = capture as IDisposable;
                    while (capture.MoveNext()) { deadline.Token.ThrowIfCancellationRequested(); await Task.Yield(); }
                }
            }
            finally { await BattleOnlineLaunch.ShutdownAsync(); }
        }

        private sealed class EditorBattlePreload : IAssetService, ISceneAssetService, ILoadedScene
        {
            internal bool Finished;
            internal int AssetRequests, Releases;
            internal readonly System.Collections.Generic.List<string> Packs = new();
            public Scene Scene { get; private set; }

            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : UnityEngine.Object
            {
                AssetRequests++;
                scope.Add(() => Releases++);
                if (typeof(T) == typeof(BattleHeroAssets))
                {
                    var id = address.Substring("battle/roster/".Length);
                    Packs.Add(id);
                    return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(
                        "Assets/Game/Modules/BattleScene/Res/Roster/" + char.ToUpperInvariant(id[0]) + id.Substring(1) + ".asset"));
                }
                var asset = AssetDatabase.LoadAssetAtPath<T>(
                    "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
                return Task.FromResult(asset);
            }

            public async Task<ILoadedScene> LoadAdditiveAsync(string address, CancellationToken token)
            {
                var loading = EditorSceneManager.LoadSceneAsyncInPlayMode(BattleOnlineLaunch.ScenePath,
                    new LoadSceneParameters(LoadSceneMode.Additive));
                while (!loading.isDone) await Task.Yield();
                Scene = SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath);
                Finished = true;
                return this;
            }

            public async Task UnloadAsync()
            {
                var unloading = SceneManager.UnloadSceneAsync(Scene);
                while (unloading != null && !unloading.isDone) await Task.Yield();
            }
        }

        // 无参数，返回 IEnumerator。使用两套同源萝菲模型，逐站位核对实战大小、外侧留边和实际骨骼比例。
        [UnityTest]
        public IEnumerator RaviVariantsKeepTheirSourceScaleInMatchingBattleSlots()
        {
            Scene scene = default;
            // loaded 是 Scene 新场景，mode 是 LoadSceneMode 加载方式。返回 void，在首次装载模型前指定双方阵容。
            void Configure(Scene loaded, LoadSceneMode mode)
            {
                if (loaded.path != BattleOnlineLaunch.ScenePath) return;
                var host = loaded.GetRootGameObjects().Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
                typeof(BattleHudPreview).GetField("allyHeroIds", Members).SetValue(host, Enumerable.Repeat("c2019", 4).ToArray());
                typeof(BattleHudPreview).GetField("enemyHeroIds", Members).SetValue(host, Enumerable.Repeat("c1019", 4).ToArray());
            }
            SceneManager.sceneLoaded += Configure;
            try
            {
                scene = EditorSceneManager.LoadSceneInPlayMode(BattleOnlineLaunch.ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
                yield return null;
                yield return null;
                var roots = scene.GetRootGameObjects();
                var host = roots.Select(x => x.GetComponent<BattleHudPreview>()).Single(x => x);
                var simulation = typeof(BattleHudPreview).GetField("simulation", Members).GetValue(host);
                simulation.GetType().GetMethod("SetPaused", Members).Invoke(simulation, new object[] { true });
                var viewport = host.GetComponent<Canvas>().worldCamera.GetComponent<BattlePreviewViewport>();
                var units = roots.Single(root => root.name == NodeLabel.Format("Units")).transform;
                var allies = units.Find(NodeLabel.Path("Allies")).GetComponentsInChildren<BattlePreviewActor>();
                var enemies = units.Find(NodeLabel.Path("Enemies")).GetComponentsInChildren<BattlePreviewActor>();
                Assert.That(allies.Length, Is.EqualTo(4));
                Assert.That(enemies.Length, Is.EqualTo(4));
                typeof(BattlePreviewViewport).GetMethod("PositionOnlineFormation", Members).Invoke(viewport, new object[] { allies, enemies });
                var adjust = typeof(BattlePreviewViewport).GetMethod("ApplyOnlineActorScale", Members);
                var scale = typeof(BattlePreviewActor).GetProperty("BattleDisplayScale", Members);
                foreach (var team in new[] { allies, enemies })
                {
                    adjust.Invoke(viewport, new object[] { team });
                    foreach (var actor in team)
                    {
                        var id = (string)typeof(BattlePreviewActor).GetProperty("HeroId", Members).GetValue(actor);
                        Assert.That(id, Is.EqualTo(team == allies ? "c2019" : "c1019"));
                        var size = (float)scale.GetValue(actor);
                        var root = actor.transform.lossyScale.y;
                        var bounds = actor.Bounds;
                        TestContext.WriteLine($"{id} slot={actor.transform.parent.GetSiblingIndex()+1} root={root:F3} display={size:F3} height={bounds.size.y:F3} minX={bounds.min.x:F3} maxX={bounds.max.x:F3}");
                    }
                }
                yield return BattleActionFeedbackVisualTests.CaptureScene(scene, "ravi-slots",
                    Environment.GetEnvironmentVariable("ASTRAL_ACTION_FEEDBACK_CAPTURE_DIR"));
                for (int slot = 0; slot < allies.Length; ++slot)
                {
                    Assert.That((float)scale.GetValue(allies[slot]), Is.EqualTo((float)scale.GetValue(enemies[slot])).Within(.001f),
                        "同一站位的萝菲不能仅因武器差异缩小，站位 " + (slot + 1));
                }
                // 后排再向左移动半个世界单位，斧刃自身已触及原留边，仍须执行缩放保护。
                var rear = allies[3];
                Assert.That((float)scale.GetValue(rear), Is.EqualTo(1.17f).Within(.001f));
                rear.transform.parent.position += Vector3.left * .5f;
                adjust.Invoke(viewport, new object[] { allies });
                Assert.That((float)scale.GetValue(rear), Is.InRange(1f, 1.16f));
            }
            finally
            {
                SceneManager.sceneLoaded -= Configure;
                if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
            }
        }

        [UnityTest]
        public IEnumerator OnlineActorDisplayScalePreservesShadowAndGroundFeet()
        {
            var scene = EditorSceneManager.LoadSceneInPlayMode(BattleOnlineLaunch.ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            try
            {
                yield return null;
                var units = scene.GetRootGameObjects().Single(root => root.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
                var actors = units.GetComponentsInChildren<BattlePreviewActor>(true);
                var scale = typeof(BattlePreviewActor).GetMethod("SetBattleDisplayScale", Members);
                Assert.That(scale, Is.Not.Null);
                Assert.That(actors, Has.Length.EqualTo(8));
                foreach (var actor in actors)
                {
                    var feet = actor.transform.position;
                    var shadow = actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Shadow")).position;
                    var bounds = actor.Bounds;
                    Assert.That(bounds.size.y, Is.GreaterThan(0f));
                    scale.Invoke(actor, new object[] { 1.17f });
                    Assert.That(actor.transform.position, Is.EqualTo(feet));
                    Assert.That(actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Shadow")).position, Is.EqualTo(shadow));
                    Assert.That(actor.Bounds.size.y / bounds.size.y, Is.EqualTo(1.17f).Within(.001f));
                    scale.Invoke(actor, new object[] { 1f });
                    Assert.That(actor.Bounds.size.y, Is.EqualTo(bounds.size.y).Within(.001f));
                }
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
        }

        [UnityTest]
        public IEnumerator ArenaEntryWarnsAlliesRunsEnemiesOnTheGroundAndThenZooms()
        {
            var scene = EditorSceneManager.LoadSceneInPlayMode(BattleOnlineLaunch.ScenePath,
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
            try
            {
                yield return null;
                var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
                var camera = host.GetComponent<Canvas>().worldCamera;
                var viewport = camera.GetComponent<BattlePreviewViewport>();
                float baseline = camera.orthographicSize;
                var units = scene.GetRootGameObjects().Single(root => root.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
                var allies = units.Find(global::AstralOath.Client.Core.NodeLabel.Path("Allies")).GetComponentsInChildren<BattlePreviewActor>(true);
                var enemies = units.Find(global::AstralOath.Client.Core.NodeLabel.Path("Enemies")).GetComponentsInChildren<BattlePreviewActor>(true);
                var allyPositions = allies.Select(actor => actor.transform.position).ToArray();
                var enemyPositions = enemies.Select(actor => actor.transform.position).ToArray();
                var enemyShadows = enemies.Select(actor => actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Shadow")).position).ToArray();
                var type = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineArrival", true);
                var transition = AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>(
                    "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
                Assert.That(transition, Is.Not.Null);
                using (var animation = (IDisposable)Activator.CreateInstance(type, Members, null,
                           new object[] { units, viewport, allies, enemies, transition }, null))
                {
                    float FrontX(BattlePreviewActor actor) => camera.WorldToViewportPoint(actor.Bounds.min).x;
                    bool Flag(string name) => (bool)type.GetProperty(name, Members).GetValue(animation);
                    void Tick(float delta) => type.GetMethod("Tick", Members).Invoke(animation, new object[] { delta });

                    type.GetMethod("Prepare", Members).Invoke(animation, null);
                    float wide = camera.orthographicSize;
                    var warnings = units.GetComponentsInChildren<MeshFilter>(true)
                        .Where(mesh => global::AstralOath.Client.Core.NodeLabel.Original(mesh.name).StartsWith("PvP Arrival Warning ", StringComparison.Ordinal)).ToArray();
                    Assert.That(wide, Is.GreaterThan(baseline));
                    Assert.That(warnings, Has.Length.EqualTo(allies.Length));
                    Assert.That(warnings.All(warning => !warning.gameObject.activeSelf), Is.True);
                    Assert.That(allies.Select(actor => actor.transform.position), Is.EqualTo(allyPositions));
                    Assert.That(enemies.All(actor => FrontX(actor) > 1f), Is.True);
                    Assert.That(enemies.Select(actor => actor.transform.position.y), Is.EqualTo(enemyPositions.Select(pos => pos.y)));
                    Assert.That(enemies.Select(actor => actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Shadow")).position.y),
                        Is.EqualTo(enemyShadows.Select(pos => pos.y)));

                    float firstEnemyStartX = enemies[0].transform.position.x;
                    type.GetMethod("Begin", Members).Invoke(animation, null);
                    Tick(.25f);
                    Assert.That(warnings.All(warning => warning.gameObject.activeSelf && warning.sharedMesh.vertexCount > 0), Is.True);
                    Assert.That(enemies[0].transform.position.x, Is.LessThan(firstEnemyStartX));
                    Assert.That(FrontX(enemies[3]), Is.GreaterThan(1f));
                    Assert.That(enemies[0].transform.position.y, Is.EqualTo(enemyPositions[0].y));
                    Assert.That(camera.orthographicSize, Is.EqualTo(wide));

                    for (int step = 0; step < 30 && !Flag("ActorsReady"); step++)
                        Tick(.04f);
                    Assert.That(Flag("ActorsReady"), Is.True);
                    Assert.That(Flag("CameraBlending"), Is.True);
                    Assert.That(camera.orthographicSize, Is.EqualTo(wide));
                    Assert.That(allies.Select(actor => actor.transform.position), Is.EqualTo(allyPositions));
                    Assert.That(enemies.Select(actor => actor.transform.position), Is.EqualTo(enemyPositions));
                    Assert.That(enemies.Select(actor => actor.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Shadow")).position), Is.EqualTo(enemyShadows));
                    Tick(.17f);
                    var dustTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(
                        "Assets/Game/Modules/BattleScene/Res/Online/AstralOathBattleArrival/dust_landing.png");
                    Assert.That(dustTexture, Is.Not.Null);
                    Assert.That(dustTexture.width, Is.EqualTo(97));
                    Assert.That(units.GetComponentsInChildren<MeshRenderer>()
                        .Where(renderer => renderer.name == global::AstralOath.Client.Core.NodeLabel.Format("Battle Arrival Dust"))
                        .SelectMany(renderer => renderer.sharedMaterials)
                        .Any(material => material.mainTexture == dustTexture), Is.True,
                        "The visible arrival puffs must use the original landing atlas.");
                    Assert.That(camera.orthographicSize, Is.GreaterThan(baseline).And.LessThan(wide));
                    Tick(.3f);
                    Assert.That(Flag("Complete"), Is.True);
                    Assert.That(camera.orthographicSize, Is.EqualTo(baseline).Within(.0001f));
                }
                yield return null;
                Assert.That(units.GetComponentsInChildren<Transform>(true).Any(tr =>
                    tr.name == global::AstralOath.Client.Core.NodeLabel.Format("Battle Arrival Dust") || global::AstralOath.Client.Core.NodeLabel.Original(tr.name).StartsWith("PvP Arrival Warning ", StringComparison.Ordinal)), Is.False);
            }
            finally { UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene); }
        }
    }
}
#endif
