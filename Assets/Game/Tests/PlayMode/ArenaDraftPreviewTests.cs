#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.CharacterPresentation;
using TestArt = global::AstralOath.Editor.TestCharacterArt;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ArenaDraftPreviewTests
    {
        private sealed class DraftAssets : IAssetService
        {
            public int StageRequests;
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                if (address == BattleSkillPreviewDefinition.StageAddress)
                {
                    StageRequests++;
                    return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(BattleSkillPreviewDefinition.StagePath));
                }
                string path = address switch
                {
                    ArenaDraft.Address => "Res/Prefab/ArenaDraft.prefab",
                    ArenaLabels.Address => "Configs/arena-zh-hans.json",
                    _ => throw new ArgumentException(address)
                };
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Arena/" + path));
            }
        }

        private sealed class PendingDraftTransport : System.Net.Http.HttpMessageHandler
        {
            // request 为测试请求，token 为窗口令牌。返回仅在取消时结束的 Task，禁止测试轮询真实房间。
            protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(
                System.Net.Http.HttpRequestMessage request, CancellationToken token)
            {
                await Task.Delay(Timeout.Infinite, token);
                throw new InvalidOperationException();
            }
        }

        // 无参数，返回 IEnumerator。初次恢复、预选、重复帧和批量追帧保持安静，双方新增锁定各触发一次。
        [UnityTest]
        public IEnumerator DraftVoiceOnlyFollowsFreshConfirmedPicks()
        {
            using var screen = new DraftScreen();
            using var owner = new BindingScope(default);
            using var panels = new WindowCoordinator(owner.Token);
            using var api = new ArenaApi(new Uri("http://127.0.0.1:1"), owner.Token, null, new PendingDraftTransport());
            var source = new DraftAssets();
            var labels = ArenaLabels.LoadAsync(source, owner, "zh-Hans", "ja").GetAwaiter().GetResult();
            var binder = new ArenaDraftBinder(screen.View, api, labels, screen.Art, TestArt.Open(owner), panels, source, null, null);
            var pool = new[] { "c5071", "c2074", "c1102", "c1091" }.Concat(screen.Art.Heroes.Select(hero => hero.Id)).Distinct().Take(12).ToArray();
            // offset、count 为 int 起点和人数，返回 ArenaDraftSeat 的已锁定英雄。
            ArenaDraftSeat Seat(int offset, int count) => new ArenaDraftSeat
            {
                player = new ArenaPlayer { avatarId = pool[offset], displayName = pool[offset] },
                picks = pool.Skip(offset).Take(count).ToArray(), prebans = Array.Empty<string>(), formation = Array.Empty<string>()
            };
            // version、own、guest 为 int 状态版本和双方选人数量，返回 ArenaDraftState。
            ArenaDraftState State(int version, int own, int guest) => new ArenaDraftState
            {
                id = "voice", roomId = "room", version = version, phase = "pick", mySide = "host",
                activeSide = own > guest ? "guest" : "host", firstPick = "host", picksRemainingInWindow = 1,
                host = Seat(0, own), guest = Seat(5, guest), eligibleHeroIds = pool
            };
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public;
            // next 为 ArenaDraftState，返回 void。模拟同一房间的下一次应答。
            void Adopt(ArenaDraftState next) => typeof(ArenaDraftBinder).GetMethod("Adopt", flags).Invoke(binder, new object[] { next });
            // 无参数，返回 object 实际持有的音频播放器，静默预载后也可以非空。
            object Playing()
            {
                var player = typeof(ArenaDraftBinder).GetField("pickVoice", flags)?.GetValue(binder);
                var preview = player?.GetType().GetField("audio", flags).GetValue(player);
                return preview?.GetType().GetField("Voice", flags).GetValue(preview);
            }
            // voice 是受检播放器，返回 int 准备语音事件启动次数。
            int Started(object voice) => (int)voice.GetType().GetProperty("StartedTurnReadyCount").GetValue(voice);
            // id 是 string 英雄编号，返回 IEnumerator。等到 FMOD 启动，检查真正播放过一次准备语音。
            IEnumerator Check(string id)
            {
                var started = Time.realtimeSinceStartup;
                while ((Playing() == null || Started(Playing()) == 0) && Time.realtimeSinceStartup - started < 4f)
                    yield return null;
                var voice = Playing();
                Assert.That(voice, Is.Not.Null, "确认选人后未播放对应语音 " + id);
                Assert.That(Started(voice), Is.EqualTo(1));
                var ready = (IDictionary)voice.GetType().GetField("readyVoices", flags).GetValue(voice);
                Assert.That((string)ready[id], Does.EndWith("/ani/b_idle_ready"));
                TestContext.WriteLine($"draft voice {id} {ready[id]} after {(Time.realtimeSinceStartup - started) * 1000:F1}ms");
            }
            try
            {
                binder.OpenAsync(State(1, 1, 0), owner).GetAwaiter().GetResult();
                var preview = State(1, 1, 0);
                preview.previewHeroId = pool[5];
                preview.previewSequence = 1;
                Adopt(preview);
                Assert.That(source.StageRequests, Is.Zero);
                Assert.That(Playing(), Is.Null);
                var until = Time.realtimeSinceStartup + 4f;
                while (Playing() == null && Time.realtimeSinceStartup < until) yield return null;
                var warm = Playing();
                Assert.That(warm, Is.Not.Null, "稳定的预选应预读语音，不等待锁定才加载");
                Assert.That(Started(warm), Is.Zero);
                var service = (FmodCharacterAudioService)warm.GetType().GetField("service", flags).GetValue(warm);
                Assert.That(((ICollection)typeof(FmodCharacterAudioService).GetField("banks", flags).GetValue(service)).Count, Is.EqualTo(4));
                service.CapturePerformanceDiagnostics = true;
                double lockedAt = Time.realtimeSinceStartupAsDouble;
                Adopt(State(2, 1, 1));
                Assert.That(Playing(), Is.SameAs(warm));
                Assert.That(Started(warm), Is.Zero, "锁定闪光应先于语音");
                yield return Check(pool[5]);
                double lag = Time.realtimeSinceStartupAsDouble - lockedAt;
                TestContext.WriteLine($"Lock to ready event {lag:F3}s");
                Assert.That(lag, Is.GreaterThanOrEqualTo(.29d));
                until = Time.realtimeSinceStartup + 2f;
                while (!service.DiagnosticSoundKeys.Any() && Time.realtimeSinceStartup < until) yield return null;
                var samples = string.Join(",", service.DiagnosticSoundKeys);
                TestContext.WriteLine("Draft Japanese sample " + samples);
                Assert.That(samples, Does.Contain("voc_" + pool[5] + "_idle_"));
                Assert.That(service.DiagnosticMissingJapaneseKeys, Is.Empty);
                var first = Playing();
                Adopt(State(2, 1, 1));
                Adopt(State(1, 1, 0));
                Assert.That(Playing(), Is.SameAs(first));
                Assert.That(Started(first), Is.EqualTo(1));
                Adopt(State(3, 2, 1));
                yield return Check(pool[1]);
                Assert.That(first.GetType().GetProperty("IsAvailable").GetValue(first), Is.False);
                Adopt(State(5, 2, 3));
                Assert.That(Playing(), Is.Null, "多次锁定的补帧不应重播历史台词");
                Adopt(State(6, 3, 3));
                owner.Dispose();
                yield return null;
                Assert.That(Playing(), Is.Null, "离开页面后，异步加载不能补播");
            }
            finally { owner.Dispose(); binder.Dispose(); }
        }

        private sealed class DraftScreen : IDisposable
        {
            internal readonly Camera Camera = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Draft viewport"), typeof(Camera)).GetComponent<Camera>();
            private readonly Canvas canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Draft canvas"), typeof(Canvas)).GetComponent<Canvas>();
            private readonly BindingScope lifetime = new(CancellationToken.None);
            internal readonly ArenaDraft View;
            internal readonly BindingMap Map;
            internal readonly ArenaDraftArt Art = AssetDatabase.LoadAssetAtPath<ArenaDraftArt>(
                "Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset");

            internal DraftScreen()
            {
                Camera.enabled = false;
                Camera.orthographic = true;
                Camera.transform.position = new Vector3(0, 0, -10);
                // Screen-space canvases inherit the batchmode Game View's aspect even when
                // their camera points to a 4K texture. Project one canvas unit per physical pixel.
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = Camera;
                var registry = new UIViewRegistry();
                registry.Register<ArenaDraft>();
                View = registry.CreateAsync<ArenaDraft>(new DraftAssets(), canvas.transform, lifetime).GetAwaiter().GetResult();
                View.Show();
                Map = View.Root.GetComponent<BindingMap>();
                Resize(1920, 1080);
            }

            internal void Resize(int width, int height)
            {
                var previous = Camera.targetTexture;
                Camera.targetTexture = new RenderTexture(width, height, 0);
                Camera.aspect = width / (float)height;
                Camera.orthographicSize = height * .5f;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(width, height);
                if (previous) Object.DestroyImmediate(previous);
                Canvas.ForceUpdateCanvases();
                typeof(ArenaDraft).GetMethod("FitLayout", Internal).Invoke(View, null);
                Canvas.ForceUpdateCanvases();
            }

            internal void AssertResolution(RawImage surface)
            {
                var corners = new Vector3[4];
                surface.rectTransform.GetWorldCorners(corners);
                var origin = (Vector2)Camera.WorldToScreenPoint(corners[0]);
                var width = Mathf.RoundToInt(Vector2.Distance(origin, Camera.WorldToScreenPoint(corners[3])));
                var height = Mathf.RoundToInt(Vector2.Distance(origin, Camera.WorldToScreenPoint(corners[1])));
                var texture = (RenderTexture)surface.texture;
                Assert.That(texture, Is.Not.Null, surface.name);
                TestContext.WriteLine($"{Camera.pixelWidth}x{Camera.pixelHeight} {surface.name} projects to {width}x{height}, target {texture.width}x{texture.height}");
                var maxSide = Mathf.Min(4096, SystemInfo.maxTextureSize);
                float scale = Mathf.Min(1f, Mathf.Min(maxSide / (float)Mathf.Max(width, height),
                    Mathf.Sqrt((3840f * 2160f) / ((float)width * height))));
                Assert.That(texture.width, Is.EqualTo(width * scale).Within(1), surface.name + " width");
                Assert.That(texture.height, Is.EqualTo(height * scale).Within(1), surface.name + " height");
            }

            public void Dispose()
            {
                lifetime.Dispose();
                var texture = Camera.targetTexture;
                Camera.targetTexture = null;
                Object.DestroyImmediate(texture);
                Object.DestroyImmediate(canvas.gameObject);
                Object.DestroyImmediate(Camera.gameObject);
            }
        }

        private const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;

        [TestCase(7)]
        [TestCase(30)]
        public void DraftTimersUseTheOriginalDigitBoxesWithOneLabel(int seconds)
        {
            using var screen = new DraftScreen();
            using var lifetime = new BindingScope(CancellationToken.None);
            using var windows = new WindowCoordinator(lifetime.Token);
            var labels = ArenaLabels.LoadAsync(new DraftAssets(), lifetime, "zh-Hans", "ja").GetAwaiter().GetResult();
            var binder = new ArenaDraftBinder(screen.View, null, labels, screen.Art, TestArt.Open(lifetime), windows, null, null, null);
            var binderType = typeof(ArenaDraftBinder);
            binderType.GetMethod("BindClocks", Internal).Invoke(binder, new object[] { lifetime });
            binderType.GetField("deadline", Internal).SetValue(binder, DateTimeOffset.UtcNow.AddSeconds(seconds - .25));
            binderType.GetMethod("UpdateTimer", Internal).Invoke(binder, null);

            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(3440, 1440), new Vector2Int(1440, 1080) })
            {
                screen.Resize(size.x, size.y);
                foreach (string name in new[] { "timer", "preTimer" })
                {
                    var label = screen.Map.Require<GameText>(name);
                    Assert.That(label.text, Is.EqualTo(seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    Assert.That(label.font.name, Is.EqualTo("ScoreClockDigits"));
                    foreach (string role in new[] { "Tens", "Units", "Single" })
                        Assert.That(screen.Map.Require<Image>(name + role).enabled, Is.False);
                    label.ForceMeshUpdate(true, true);
                    Assert.That(label.textInfo.characterCount, Is.EqualTo(label.text.Length));
                    for (int i = 0; i < label.text.Length; i++)
                    {
                        var role = label.text.Length == 1 ? "Single" : i == 0 ? "Tens" : "Units";
                        var slot = screen.Map.Require<Image>(name + role).rectTransform;
                        var character = label.textInfo.characterInfo[i];
                        var vertices = label.textInfo.meshInfo[character.materialReferenceIndex].vertices;
                        Vector3 center = (vertices[character.vertexIndex] + vertices[character.vertexIndex + 2]) * .5f;
                        var fromFont = label.rectTransform.TransformPoint(center);
                        Assert.That(Vector3.Distance(fromFont, slot.TransformPoint(slot.rect.center)), Is.LessThan(.01f), name + role);
                    }
                }
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DraftPortraitTracksItsProjectedPrefabSlotAcrossWindowChanges(bool miniature)
        {
            using var screen = new DraftScreen();
            var surface = miniature ? screen.Map.Require<BindingMap>("formation0").Require<RawImage>("model")
                : screen.Map.Require<RawImage>("featured");
            for (var parent = surface.transform; parent; parent = parent.parent) parent.gameObject.SetActive(true);
            var type = typeof(ArenaDraftArt).Assembly.GetType("AstralOath.Client.Arena.ArenaDraftPortrait", true);
            using var preview = (IDisposable)Activator.CreateInstance(type, Internal, null, new object[] { surface, miniature }, null);
            var source = TestArt.Source(screen.Art.Heroes[0].Id, miniature ? CharacterSkeletonUse.Model : CharacterSkeletonUse.Portrait);
            type.GetMethod("Show", Internal).Invoke(preview, new[] { source, null, null });
            var player = (ISkeletonPlayer)type.GetField("player", Internal).GetValue(preview);
            var tick = type.GetMethod("Tick", Internal);
            var uv = surface.uvRect;
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(3840, 2160), new Vector2Int(5120, 1800) })
            {
                screen.Resize(size.x, size.y);
                tick.Invoke(preview, new object[] { .03f });
                screen.AssertResolution(surface);
                var current = surface.texture;
                tick.Invoke(preview, new object[] { .03f });
                Assert.That(surface.texture, Is.SameAs(current));
                Assert.That(surface.uvRect, Is.EqualTo(uv));
                Assert.That(type.GetField("player", Internal).GetValue(preview), Is.SameAs(player));
                Assert.That(player.Time, Is.GreaterThan(0f));
            }
        }

        [UnityTest]
        public IEnumerator DraftPrebanRevealRendersOnlyVisiblePairsAndResumesAfterAnInterruptedReveal()
        {
            using var screen = new DraftScreen();
            var root = screen.Map.Require<GameObject>("reveal");
            var type = typeof(ArenaDraftArt).Assembly.GetType("AstralOath.Client.Arena.ArenaPrebanReveal", true);
            using var reveal = (IDisposable)Activator.CreateInstance(type, Internal, null,
                new object[] { root, screen.Map.Require<GameObject>("revealHeroes") }, null);
            using var owner = new BindingScope(default);
            var heroes = screen.Art.Heroes.Take(4).ToArray();
            var parameters = new object[] { heroes.Take(2).ToArray(), heroes.Skip(2).ToArray(), screen.Art.FinalBan,
                screen.Art.ParticleTextures.ToDictionary(texture => global::AstralOath.Client.Common.SourceAssetKey.Of(texture), StringComparer.Ordinal), TestArt.Open(owner), owner };
            void Start() => type.GetMethod("Start", Internal).Invoke(reveal, parameters);
            void Tick(float seconds) => type.GetMethod("Tick", Internal).Invoke(reveal, new object[] { seconds });
            var portraitNames = heroes.Select((hero, index) =>
                NodeLabel.Format((index < 2 ? "Own" : "Opponent") + " reveal portrait " + hero.Id)).ToArray();
            RawImage[] Surfaces() => root.GetComponentsInChildren<RawImage>(true)
                .Where(image => portraitNames.Contains(image.name)).ToArray();
            IEnumerator StartReady()
            {
                Start();
                var ready = (Task)type.GetField("ready", Internal).GetValue(reveal);
                float deadline = Time.realtimeSinceStartup + 10f;
                while (!ready.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(ready.IsCompleted, Is.True, "The four requested reveal portraits must finish loading.");
                ready.GetAwaiter().GetResult();
                Canvas.ForceUpdateCanvases();
                Tick(0f);
            }
            yield return StartReady();
            var portraits = Surfaces();
            Assert.That(portraits.Select(image => image.name), Is.EquivalentTo(portraitNames));
            var stamp = root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Preban BANNED stamp")).GetComponent<RawImage>();
            Assert.That(portraits.Count(image => image.texture), Is.EqualTo(2));
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(3840, 2160) })
            {
                screen.Resize(size.x, size.y);
                Tick(.033f);
                screen.AssertResolution(stamp);
                if (SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))
                    Assert.That(((RenderTexture)stamp.texture).format, Is.EqualTo(RenderTextureFormat.ARGBHalf));
                foreach (var surface in portraits.Where(image => image.enabled)) screen.AssertResolution(surface);
            }
            for (int frame = 0; frame < 27; frame++) Tick(1f / 30);
            Assert.That(portraits.Count(image => image.texture), Is.EqualTo(4), "Both pairs share the three-frame crossfade.");
            for (int frame = 0; frame < 4; frame++) Tick(1f / 30);
            Assert.That(portraits.Count(image => image.texture), Is.EqualTo(2));
            type.GetMethod("Clear", Internal).Invoke(reveal, null);
            Assert.That(portraits.All(image => !image.texture), Is.True);
            Assert.That(stamp.texture, Is.Null);
            yield return StartReady();
            Tick(.033f);
            Assert.That(Surfaces().Count(image => image.texture), Is.EqualTo(2));
            screen.AssertResolution(stamp);
        }

        [Test]
        public void PrebanSortsByOriginalStarsAndPlaysTheSelectedPortraitStrike()
        {
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Preban selection test"), typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            using var lifetime = new BindingScope(CancellationToken.None);
            using var windows = new WindowCoordinator(lifetime.Token);
            var assets = new DraftAssets();
            var registry = new UIViewRegistry();
            registry.Register<ArenaDraft>();
            var view = registry.CreateAsync<ArenaDraft>(assets, canvas.transform, lifetime).GetAwaiter().GetResult();
            var locale = ArenaLabels.LoadAsync(assets, lifetime, "zh-Hans", "ja").GetAwaiter().GetResult();
            var art = AssetDatabase.LoadAssetAtPath<ArenaDraftArt>("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset");
            var binder = new ArenaDraftBinder(view, null, locale, art, TestArt.Open(lifetime), windows, null, null, null);
            var bindings = view.Root.GetComponent<BindingMap>();
            var heroes = art.Heroes.OrderBy(hero => hero.BaseStars).Take(3)
                .Concat(art.Heroes.OrderByDescending(hero => hero.BaseStars).Take(3)).ToArray();
            ArenaDraftSeat Seat() => new ArenaDraftSeat { player = new ArenaPlayer { avatarId = heroes[0].Id, displayName = "test" },
                picks = Array.Empty<string>(), prebans = Array.Empty<string>(), formation = Array.Empty<string>() };
            var state = new ArenaDraftState { id = "preban-test", roomId = "room", version = 1, phase = "preban",
                mySide = "host", activeSide = "both", firstPick = "host", host = Seat(), guest = Seat(),
                eligibleHeroIds = heroes.Select(hero => hero.Id).ToArray(), prebanCount = 2 };
            const string recentKey="arena.draft.recent";
            var previous=PlayerPrefs.GetString(recentKey,null);
            string excluded=art.Heroes.First(h=>!state.eligibleHeroIds.Contains(h.Id)).Id;
            PlayerPrefs.SetString(recentKey,excluded+","+heroes[0].Id);
            try
            {
                windows.ShowPageAsync(page => binder.OpenAsync(state, page)).GetAwaiter().GetResult();
                var grid = bindings.Require<ScrollRect>("grid").content;
                var recent = bindings.Require<GameObject>("recent").transform;
                Assert.That(recent.Cast<Transform>().Any(t=>t.name==NodeLabel.Format(excluded)),Is.False,
                    "Recent bans from a full draft must not reintroduce unavailable heroes.");
                var filters = bindings.Require<GameObject>("rosterFilters").GetComponent<BindingMap>();
                var expected = heroes.OrderByDescending(hero => hero.BaseStars).ThenBy(hero => hero.Id, StringComparer.Ordinal);
                Assert.That(grid.Cast<Transform>().Select(row => row.name), Is.EqualTo(
                    expected.Select(hero => global::AstralOath.Client.Core.NodeLabel.Format(hero.Id))));
                bindings.Require<GameButton>("preSort").onClick.Invoke();
                Assert.That(filters.gameObject.activeInHierarchy, Is.True);
                filters.Require<GameButton>("sort_stars").onClick.Invoke();
                filters.Require<GameButton>("close").onClick.Invoke();
                Assert.That(grid.GetChild(0).name, Is.EqualTo(global::AstralOath.Client.Core.NodeLabel.Format(heroes[0].Id)));
                Canvas.ForceUpdateCanvases();
                var choice = grid.GetChild(0).GetComponent<BindingMap>();
                choice.Require<GameButton>("button").onClick.Invoke();
                Canvas.ForceUpdateCanvases();
                var effect = choice.Require<RawImage>("prebanEffect");
                Assert.That(effect.enabled && effect.texture, Is.True);
                Assert.That(grid.GetChild(1).GetComponent<BindingMap>().Require<RawImage>("prebanEffect").enabled, Is.False);
                var tick = typeof(ArenaDraftBinder).GetMethod("Tick", BindingFlags.Instance | BindingFlags.NonPublic);
                for (int frame = 0; frame < 3; frame++) tick.Invoke(binder, new object[] { 1f / 30 });
                var camera = Resources.FindObjectsOfTypeAll<Camera>().Single(candidate => candidate.targetTexture == effect.texture);
                var texture = effect.texture;
                Assert.That(effect.uvRect.width, Is.LessThan(1f), "The impact briefly enlarges the stamp within its cell.");
                for (int frame = 0; frame < 21; frame++) tick.Invoke(binder, new object[] { 1f / 30 });
                Assert.That(effect.enabled, Is.True, "The stamp remains visible after the pulse.");
                Assert.That(effect.uvRect, Is.EqualTo(new Rect(0, 0, 1, 1)));
                Assert.That(effect.texture, Is.SameAs(texture), "Pulsing the stamp must not reallocate its render target.");
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    var idle = ReadStrike(camera, "preban-loop");
                    Assert.That(idle.Count(pixel => pixel.r > pixel.g * 1.7f && pixel.r > 80 && pixel.a > 160),
                        Is.GreaterThan(idle.Length * 500f / (384 * 384)), "The settled stamp requires an opaque red slash across the portrait.");
                }
                Assert.That(bindings.Require<GameText>("preCount").text, Is.EqualTo("(1/2)"));
                choice.Require<GameButton>("button").onClick.Invoke();
                Assert.That(effect.enabled, Is.False);
                Assert.That(effect.texture, Is.Null);
                Assert.That(bindings.Require<GameText>("preCount").text, Is.EqualTo("(0/2)"));
            }
            finally
            {
                if(string.IsNullOrEmpty(previous)) PlayerPrefs.DeleteKey(recentKey);
                else PlayerPrefs.SetString(recentKey,previous);
                lifetime.Dispose();
                binder.Dispose();
                Object.DestroyImmediate(canvas);
            }
        }

        private static Color32[] ReadStrike(Camera camera, string name)
        {
            var target = camera.targetTexture;
            var prior = RenderTexture.active;
            var scan = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                camera.Render();
                RenderTexture.active = target;
                scan.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                scan.Apply();
                var path = Environment.GetEnvironmentVariable("ASTRAL_ARENA_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(path))
                {
                    Directory.CreateDirectory(path);
                    File.WriteAllBytes(System.IO.Path.Combine(path, name + ".png"), scan.EncodeToPNG());
                }
                return scan.GetPixels32();
            }
            finally
            {
                RenderTexture.active = prior;
                Object.DestroyImmediate(scan);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PrebanFlashClearsTheFaceAndLeavesAdjacentPortraitsReadable(bool clickRecent)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Preban compositing requires a graphics device.");
            const string historyKey = "arena.draft.recent";
            var previousHistory = PlayerPrefs.HasKey(historyKey) ? PlayerPrefs.GetString(historyKey) : null;
            var screen = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Preban UI camera"), typeof(Camera)).GetComponent<Camera>();
            var target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            screen.targetTexture = target;
            screen.clearFlags = CameraClearFlags.SolidColor;
            screen.backgroundColor = Color.black;
            screen.enabled = false;
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Preban UI"), typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = screen;
            canvas.planeDistance = 1f;
            using var lifetime = new BindingScope(CancellationToken.None);
            using var windows = new WindowCoordinator(lifetime.Token);
            var assets = new DraftAssets();
            var registry = new UIViewRegistry();
            registry.Register<ArenaDraft>();
            var view = registry.CreateAsync<ArenaDraft>(assets, canvas.transform, lifetime).GetAwaiter().GetResult();
            var labels = ArenaLabels.LoadAsync(assets, lifetime, "zh-Hans", "ja").GetAwaiter().GetResult();
            var art = AssetDatabase.LoadAssetAtPath<ArenaDraftArt>("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset");
            var binder = new ArenaDraftBinder(view, null, labels, art, TestArt.Open(lifetime), windows, null, null, null);
            var ids = art.Heroes.OrderByDescending(hero => hero.BaseStars).ThenBy(hero => hero.Id, StringComparer.Ordinal)
                .Take(18).Select(hero => hero.Id).ToArray();
            ArenaDraftSeat Seat() => new ArenaDraftSeat { player = new ArenaPlayer { avatarId = ids[0], displayName = "test" },
                picks = Array.Empty<string>(), prebans = Array.Empty<string>(), formation = Array.Empty<string>() };
            var state = new ArenaDraftState { id = "strike-footprint", roomId = "room", version = 1, phase = "preban",
                mySide = "host", activeSide = "both", firstPick = "host", host = Seat(), guest = Seat(),
                eligibleHeroIds = ids, prebanCount = 2 };
            var tick = typeof(ArenaDraftBinder).GetMethod("Tick", BindingFlags.Instance | BindingFlags.NonPublic);
            void Advance(float seconds) => tick.Invoke(binder, new object[] { seconds });
            try
            {
                PlayerPrefs.SetString(historyKey, string.Join(",", ids.Take(8)));
                windows.ShowPageAsync(page => binder.OpenAsync(state, page)).GetAwaiter().GetResult();
                Canvas.ForceUpdateCanvases();
                Advance(0f);
                Canvas.ForceUpdateCanvases();
                var bindings = view.Root.GetComponent<BindingMap>();
                var grid = bindings.Require<ScrollRect>("grid").content;
                var recent = bindings.Require<GameObject>("recent").transform;
                var lists = new[] { grid.transform, recent };
                string click = clickRecent ? "recent" : "grid";
                string selectedId = ids[clickRecent ? 2 : 1];
                var cells = lists.Select(list => list.Find(global::AstralOath.Client.Core.NodeLabel.Path(selectedId)).GetComponent<BindingMap>()).ToArray();
                Rect Portrait(Transform cell)
                {
                    var rect = cell.GetComponent<BindingMap>().Require<GameButton>("button").targetGraphic.rectTransform;
                    var corners = new Vector3[4];
                    rect.GetWorldCorners(corners);
                    Vector2 a = screen.WorldToScreenPoint(corners[0]), b = screen.WorldToScreenPoint(corners[2]);
                    return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
                }
                var faces = cells.Select(cell => Portrait(cell.transform)).ToArray();
                var neighbors = lists.Select((list, i) => list.Cast<Transform>()
                    .Where(child => child != cells[i].transform && child.gameObject.activeInHierarchy)
                    .Select(Portrait).Where(face => Vector2.Distance(face.center, faces[i].center) < 1.55f * faces[i].width)
                    .ToArray()).ToArray();
                foreach (var face in faces)
                {
                    Assert.That(face.width, Is.GreaterThan(35), "The test must capture the laid-out portrait.");
                    Assert.That(new Rect(0, 0, target.width, target.height).Contains(face.center), Is.True);
                    TestContext.WriteLine($"{click} face center={face.center} diameter={face.width:F2}");
                }
                Assert.That(neighbors.All(adjacent => adjacent.Length >= 2), Is.True);
                var baseline = ReadStrike(screen, click + "-baseline");
                cells[clickRecent ? 1 : 0].Require<GameButton>("button").onClick.Invoke();
                var effects = cells.Select(cell => cell.Require<RawImage>("prebanEffect")).ToArray();
                var cameras = effects.Select(effect => Resources.FindObjectsOfTypeAll<Camera>()
                    .Single(camera => camera.targetTexture && camera.targetTexture == effect.texture)).ToArray();
                var peak = new float[2];
                var report = new System.Collections.Generic.List<(int List, int Frame, float White, float Neighbor, float Red)>();
                for (int frame = 1; frame <= 24; frame++)
                {
                    Advance(1f / 30f);
                    if (frame > 8 && frame != 11 && frame != 14 && frame != 24) continue;
                    foreach (var camera in cameras) camera.Render();
                    var shown = ReadStrike(screen, click + "-frame-" + frame.ToString("00"));
                    for (int i = 0; i < faces.Length; i++)
                    {
                        float white = ChangedFaceFraction(faces[i], target.width, baseline, shown, white: true);
                        float neighbor = neighbors[i].Max(face => ChangedFaceFraction(face, target.width, baseline, shown, white: true));
                        float red = ChangedFaceFraction(faces[i], target.width, baseline, shown, white: false);
                        if (frame <= 4) peak[i] = Mathf.Max(peak[i], white);
                        report.Add((i, frame, white, neighbor, red));
                        TestContext.WriteLine($"{click} list={i} frame={frame} white={white:F3} neighbor={neighbor:F3} red={red:F3}");
                    }
                }
                for (int i = 0; i < faces.Length; i++)
                {
                    string list = i == 0 ? "main list" : "recent choices";
                    var samples = report.Where(sample => sample.List == i).ToArray();
                    if (i == (clickRecent ? 1 : 0))
                        Assert.That(peak[i], Is.InRange(.03f, .65f), list + " must briefly highlight a portion of the clicked face.");
                    else
                        Assert.That(peak[i], Is.LessThan(.03f), list + " must mirror the ban without replaying the click.");
                    Assert.That(samples.Max(sample => sample.Neighbor), Is.LessThan(.03f),
                        list + " must leave adjacent faces readable even on the first impact frame.");
                    var receding = samples.Single(sample => sample.Frame == 8);
                    Assert.That(receding.White, Is.LessThan(.58f), list + " kept the whole face white after the impact.");
                    Assert.That(samples.Where(sample => sample.Frame >= 8).Max(sample => sample.Neighbor), Is.LessThan(.16f),
                        list + " covered an adjacent portrait after the flash should have receded.");
                    var settled = samples.Single(sample => sample.Frame == 14);
                    Assert.That(settled.White, Is.LessThan(.14f), list + " retained a white disk over the red stamp.");
                    Assert.That(settled.Neighbor, Is.LessThan(.045f), list + " retained white light over a neighboring face.");
                    Assert.That(settled.Red, Is.GreaterThan(.20f), list + " did not reveal the red slash by 0.467 seconds.");
                    Assert.That(samples.Single(sample => sample.Frame == 24).Red, Is.GreaterThan(.25f),
                        list + " failed to retain its red stamp.");
                }
            }
            finally
            {
                if (previousHistory == null) PlayerPrefs.DeleteKey(historyKey);
                else PlayerPrefs.SetString(historyKey, previousHistory);
                lifetime.Dispose();
                binder.Dispose();
                screen.targetTexture = null;
                Object.DestroyImmediate(canvas.gameObject);
                Object.DestroyImmediate(screen.gameObject);
                Object.DestroyImmediate(target);
            }
        }

        private static float ChangedFaceFraction(Rect face, int stride, Color32[] before, Color32[] after, bool white)
        {
            int changed = 0, pixels = 0;
            float radius = Mathf.Min(face.width, face.height) * .48f;
            for (int y = Mathf.CeilToInt(face.yMin); y < face.yMax; y++)
                for (int x = Mathf.CeilToInt(face.xMin); x < face.xMax; x++)
                {
                    if ((new Vector2(x + .5f, y + .5f) - face.center).sqrMagnitude > radius * radius) continue;
                    var a = before[y * stride + x];
                    var b = after[y * stride + x];
                    bool newWhite = b.r >= 245 && b.g >= 235 && b.b >= 215 && (b.b - a.b >= 20 || b.g - a.g >= 20);
                    bool newRed = b.r > 80 && b.r > b.g * 1.65f && b.r > b.b * 1.5f &&
                        (b.r - b.g) - (a.r - a.g) > 15;
                    if (white ? newWhite : newRed) changed++;
                    pixels++;
                }
            return (float)changed / pixels;
        }

        [Test]
        public void DraftGuidesFollowPickOwnershipWithoutReplayingOnRefresh()
        {
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Draft guide regression"), typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            using var lifetime = new BindingScope(CancellationToken.None);
            using var windows = new WindowCoordinator(lifetime.Token);
            var assets = new DraftAssets();
            var registry = new UIViewRegistry();
            registry.Register<ArenaDraft>();
            var view = registry.CreateAsync<ArenaDraft>(assets, canvas.transform, lifetime).GetAwaiter().GetResult();
            var labels = ArenaLabels.LoadAsync(assets, lifetime, "zh-Hans", "ja").GetAwaiter().GetResult();
            var art = AssetDatabase.LoadAssetAtPath<ArenaDraftArt>("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset");
            var binder = new ArenaDraftBinder(view, null, labels, art, TestArt.Open(lifetime), windows, null, null, null);
            var bindings = view.Root.GetComponent<BindingMap>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var update = typeof(ArenaDraftBinder).GetMethod("Adopt", flags);
            void Advance(ArenaDraftState next) => update.Invoke(binder, new object[] { next });
            void Tick(float dt) => typeof(ArenaDraftBinder).GetMethod("Tick", flags).Invoke(binder, new object[] { dt });
            object Guide(string side) => typeof(ArenaDraftBinder).GetField(side + "Guide", flags).GetValue(binder);
            ISkeletonPlayer Player(string side)
            {
                var guide = Guide(side);
                return (ISkeletonPlayer)guide.GetType().GetField("player", flags).GetValue(guide);
            }

            void CheckTrough(string side, RawImage surface)
            {
                if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    TestContext.WriteLine("No graphics device available to sample the " + side + " guide.");
                    return;
                }
                var guide = Guide(side);
                Player(side).Seek(.666f);
                guide.GetType().GetMethod("Tick", flags).Invoke(guide, new object[] { .001f });
                AssertLitGuideCore(surface, side == "blue");
            }

            var blue = bindings.Require<RawImage>("blueGuide");
            var red = bindings.Require<RawImage>("redGuide");
            var pool = art.Heroes.Take(16).Select(hero => hero.Id).ToArray();
            ArenaDraftSeat Seat(string name, int count) => new ArenaDraftSeat {
                player = new ArenaPlayer { avatarId = pool[0], displayName = name },
                picks = pool.Skip(name == "我方" ? 0 : 5).Take(count).ToArray(),
                prebans = Array.Empty<string>(), formation = Array.Empty<string>()
            };
            ArenaDraftState State(int version, string side, int ownPicks = 0, int enemyPicks = 0, string phase = "pick") =>
                new ArenaDraftState { id = "guide-test", roomId = "room", version = version, phase = phase,
                    mySide = "host", activeSide = side, firstPick = "host", picksRemainingInWindow = 1,
                    host = Seat("我方", ownPicks), guest = Seat("对手", enemyPicks), eligibleHeroIds = pool, banProtection = true };
            try
            {
                int presetLevel = art.Heroes[0].Level;
                var owned = State(1, "host");
                owned.ownedHeroes = new[] { new ArenaDraftHeroInfo { heroId = pool[0], level = 24, stars = 5,
                    awakenings = 2, speed = 199, health = 8300, attack = 1800, defense = 940 } };
                binder.OpenAsync(owned, lifetime).GetAwaiter().GetResult();
                var ownStats = (ArenaDraftArt.Hero)typeof(ArenaDraftBinder).GetMethod("GetArt", flags)
                    .Invoke(binder, new object[] { pool[0] });
                Assert.That(ownStats.Level, Is.EqualTo(24));
                Assert.That(ownStats.Speed, Is.EqualTo(199));
                Assert.That(art.Heroes[0].Level, Is.EqualTo(presetLevel), "Do not mutate the shared unrestricted roster.");
                Tick(.38f);
                Assert.That(blue.enabled && blue.texture && !red.enabled, Is.True, "Only the allied first-pick guide is lit.");
                CheckTrough("blue", blue);
                Advance(State(2, "guest", ownPicks: 1));
                Tick(.38f);
                Assert.That(red.enabled && red.texture && !blue.enabled, Is.True, "The guide must switch on handover.");
                Assert.That(bindings.Require<BindingMap>("blue0").Require<RawImage>("confirm").enabled, Is.True,
                    "The previous pick's card feedback can overlap the next side's turn guide.");
                CheckTrough("red", red);
                var previous = Player("red");
                float time = previous.Time;
                var preview = State(2, "guest", ownPicks: 1);
                preview.previewSequence = 1;
                preview.previewHeroId = pool[6];
                Advance(preview);
                Advance(State(3, "guest", ownPicks: 1, enemyPicks: 1));
                Assert.That(Player("red"), Is.SameAs(previous), "A preview or consecutive pick restarted the guide.");
                Assert.That(Player("red").Time, Is.EqualTo(time).Within(.001f));
                Advance(State(4, "host", ownPicks: 1, enemyPicks: 2));
                Assert.That(blue.enabled && !red.enabled, Is.True, "The next allied pick must return the light to blue.");
                Advance(State(5, "", ownPicks: 5, enemyPicks: 5, phase: "ban"));
                Assert.That(blue.enabled || red.enabled, Is.False, "Final ban must clear both pick guides.");
            }
            finally
            {
                lifetime.Dispose();
                binder.Dispose();
                Object.DestroyImmediate(canvas);
            }
        }

        // 验证基本与征兆模式在标准、宽屏、窄屏下四个阵位的实际点击归属和换位。
        // owned 为 bool，true 使用账号的英雄属性，false 使用标准配置。无返回值，错误由断言报告。
        [TestCase(true)]
        [TestCase(false)]
        public void DraftFormationHitsEachHeroInsteadOfItsOverlappingNeighbour(bool owned)
        {
            using var screen = new DraftScreen();
            using var owner = new BindingScope(default);
            using var panels = new WindowCoordinator(owner.Token);
            var labels = ArenaLabels.LoadAsync(new DraftAssets(), owner, "zh-Hans", "ja").GetAwaiter().GetResult();
            var binder = new ArenaDraftBinder(screen.View, null, labels, screen.Art, TestArt.Open(owner), panels, null, null, null);
            var pool = new[] { "c5071", "c2074", "c1102", "c1091" }
                .Concat(screen.Art.Heroes.Select(hero => hero.Id)).Distinct().Take(10).ToArray();
            var state = new ArenaDraftState
            {
                id = "formation", roomId = "room", version = 1, phase = "formation", mySide = "host",
                activeSide = "", firstPick = "host", eligibleHeroIds = pool,
                host = new ArenaDraftSeat { player = new ArenaPlayer { avatarId = pool[0], displayName = "host" },
                    picks = pool.Take(5).ToArray(), ban = pool[9], prebans = Array.Empty<string>() },
                guest = new ArenaDraftSeat { player = new ArenaPlayer { avatarId = pool[5], displayName = "guest" },
                    picks = pool.Skip(5).ToArray(), ban = pool[4], prebans = Array.Empty<string>() }
            };
            if (owned)
            {
                state.ownedHeroes = pool.Select(id => new ArenaDraftHeroInfo
                    { heroId = id, stars = 6, level = 60, awakenings = 6, speed = 183, health = 9300, attack = 2130, defense = 875, power = 86000 }).ToArray();
                state.host.pickedHeroes = state.ownedHeroes.Take(5).ToArray();
                state.guest.pickedHeroes = state.ownedHeroes.Skip(5).ToArray();
            }
            var events = EventSystem.current ? null : new GameObject("FormationEvents", typeof(EventSystem));
            try
            {
                var layer = screen.Map.GetComponentInParent<Canvas>().rootCanvas;
                layer.gameObject.AddComponent<GraphicRaycaster>();
                binder.OpenAsync(state, owner).GetAwaiter().GetResult();
                var slots = Enumerable.Range(0, 4).Select(i => screen.Map.Require<BindingMap>("formation" + i)).ToArray();
                // 点击预制体局部坐标并检查真实投影。index 为 int 阵位，offset 为 Vector2 相对宽高的偏移，无返回值。
                void Tap(int index, Vector2 offset)
                {
                    var expected = slots[index].Require<GameButton>("button");
                    var rect = (RectTransform)expected.transform;
                    var point = rect.TransformPoint(rect.rect.center + Vector2.Scale(rect.rect.size, offset));
                    var pointer = new PointerEventData(EventSystem.current) { position = screen.Camera.WorldToScreenPoint(point) };
                    var hits = new System.Collections.Generic.List<RaycastResult>();
                    EventSystem.current.RaycastAll(pointer, hits);
                    var hit = hits.FirstOrDefault().gameObject;
                    Assert.That(hit, Is.Not.Null, $"{expected.name} at {pointer.position}, depth {rect.GetComponent<Image>().depth}");
                    var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
                    Assert.That(target, Is.SameAs(expected.gameObject), $"{expected.name} at {pointer.position}");
                    pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
                    pointer.pressPosition = pointer.position;
                    pointer.pointerPress = target;
                    pointer.eligibleForClick = true;
                    ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerDownHandler);
                    ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerUpHandler);
                    ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
                }
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(2464, 1200), new Vector2Int(1440, 1080) })
                {
                    screen.Resize(size.x, size.y);
                    // GraphicRaycaster 忽略尚未渲染、depth 仍为 -1 的 Image。批处理禁用相机，需主动生成这一帧。
                    screen.Camera.Render();
                    for (int i = 0; i < slots.Length; i++)
                    {
                        Tap(i, Vector2.zero);
                        Assert.That(slots[i].Require<Image>("selection").enabled, Is.True);
                        Tap(i, new Vector2(.06f, .30f));
                        Assert.That(slots[i].Require<Image>("selection").enabled, Is.False);
                    }
                    Tap(0, Vector2.zero);
                    Tap(1, Vector2.zero);
                    var formation = (string[])typeof(ArenaDraftBinder).GetField("formation", Internal).GetValue(binder);
                    Assert.That(formation.Take(2), Is.EqualTo(new[] { pool[1], pool[0] }));
                    Tap(1, Vector2.zero);
                    Tap(0, Vector2.zero);
                }
            }
            finally
            {
                owner.Dispose();
                binder.Dispose();
                if (events) Object.DestroyImmediate(events);
            }
        }

        // owned（bool）控制是否有己方冻结属性，ownTurn（bool）控制选人轮次。保护锁应跟随卡片，不能阻止出战。
        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(true, true)]
        [TestCase(false, true)]
        public void DraftPickRosterUsesOnlyTheOwnersFrozenImprint(bool owned, bool ownTurn)
        {
            using var screen = new DraftScreen();
            using var owner = new BindingScope(default);
            using var panels = new WindowCoordinator(owner.Token);
            var labels = ArenaLabels.LoadAsync(new DraftAssets(), owner, "zh-Hans", "ja").GetAwaiter().GetResult();
            var binder = new ArenaDraftBinder(screen.View, null, labels, screen.Art, TestArt.Open(owner), panels, null, null, null);
            var badge = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Inventory/Growth/HeroDediAC.png");
            Assert.That(badge, Is.Not.Null);
            binder.ImprintIcon = (nativeStars, rank) => nativeStars == 3 && rank == 2 ? badge : null;
            var padlock = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Arena/Res/Textures/LobbyIcons/CmIconEtclock.png");
            Assert.That(padlock, Is.Not.Null);
            binder.RosterLock = padlock;
            var ras = JsonUtility.FromJson<ArenaDraftHeroInfo>("{\"heroId\":\"c1001\",\"level\":60,\"stars\":6,\"imprintRank\":2,\"locked\":true}");
            var other = new ArenaDraftHeroInfo { heroId = "c3093", level = 60, stars = 6 };
            ArenaDraftSeat Seat() => new ArenaDraftSeat
            {
                player = new ArenaPlayer { avatarId = ras.heroId, displayName = "test" },
                picks = Array.Empty<string>(), prebans = Array.Empty<string>(), formation = Array.Empty<string>()
            };
            try
            {
                binder.OpenAsync(new ArenaDraftState
                {
                    id = "imprint", roomId = "room", version = 1, phase = "pick", mySide = "host",
                    activeSide = ownTurn ? "host" : "guest", firstPick = ownTurn ? "host" : "guest", picksRemainingInWindow = 1,
                    host = Seat(), guest = Seat(), eligibleHeroIds = new[] { ras.heroId, other.heroId },
                    ownedHeroes = owned ? new[] { ras, other } : null
                }, owner).GetAwaiter().GetResult();
                var list = screen.Map.Require<ScrollRect>("roster").content;
                bool Marked(string id) => list.Find(NodeLabel.Format(id)).GetComponentsInChildren<Image>(true)
                    .Any(image => image.enabled && image.sprite == badge);
                Canvas.ForceUpdateCanvases();
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASTRAL_ARENA_CAPTURE_DIR")))
                    ReadStrike(screen.Camera, (owned ? "OwnedDraft" : "OpenDraft") + (ownTurn ? "Active" : ""));
                var row = list.Find(NodeLabel.Format(ras.heroId));
                Assert.That(row.GetComponent<GameButton>().interactable, Is.EqualTo(ownTurn));
                bool Locked(string id) => list.Find(NodeLabel.Format(id)).GetComponentsInChildren<Image>(true)
                    .Any(image => image.enabled && image.sprite == padlock);
                Assert.That(Locked(ras.heroId), Is.EqualTo(owned));
                Assert.That(Locked(other.heroId), Is.False);
                Assert.That(Marked(ras.heroId), Is.EqualTo(owned));
                Assert.That(Marked(other.heroId), Is.False);
                Assert.That(screen.Map.Require<ScrollRect>("grid").content.GetComponentsInChildren<Image>(true)
                    .Any(image => image.sprite == badge || image.sprite == padlock), Is.False);
            }
            finally
            {
                owner.Dispose();
                binder.Dispose();
            }
        }

        [Test]
        public void DraftPickRosterKeepsPortraitSizesThroughSearch()
        {
            using var screen = new DraftScreen();
            using var owner = new BindingScope(default);
            using var panels = new WindowCoordinator(owner.Token);
            var labels = ArenaLabels.LoadAsync(new DraftAssets(), owner, "zh-Hans", "ja").GetAwaiter().GetResult();
            var binder = new ArenaDraftBinder(screen.View, null, labels, screen.Art, TestArt.Open(owner), panels, null, null, null);
            var ids = new[] { "c1001", "c1088", "c3093" };
            ArenaDraftSeat Seat() => new ArenaDraftSeat {
                player = new ArenaPlayer { avatarId = ids[0], displayName = "test" },
                picks = Array.Empty<string>(), prebans = Array.Empty<string>(), formation = Array.Empty<string>()
            };
            try
            {
                binder.OpenAsync(new ArenaDraftState {
                    id = "roster", roomId = "room", version = 1, phase = "pick", mySide = "host",
                    activeSide = "guest", firstPick = "guest", picksRemainingInWindow = 1,
                    host = Seat(), guest = Seat(), eligibleHeroIds = ids
                }, owner).GetAwaiter().GetResult();
                var search = screen.Map.Require<TMPro.TMP_InputField>("search");
                var list = screen.Map.Require<ScrollRect>("roster").content;
                var tick = typeof(ArenaDraftBinder).GetMethod("Tick", Internal);
                Image Portrait(string id) => list.Find(NodeLabel.Format(id)).GetComponent<BindingMap>().Require<Image>("portrait");
                void UpdateRows()
                {
                    Canvas.ForceUpdateCanvases();
                    tick.Invoke(binder, new object[] { .01f });
                    Canvas.ForceUpdateCanvases();
                }
                var wide = Portrait("c1088");
                UpdateRows();
                search.text = "c1001";
                UpdateRows();
                Assert.That(wide.sprite, Is.Null, "A filtered row must release its old portrait.");
                search.text = "";
                UpdateRows();
                if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASTRAL_ARENA_CAPTURE_DIR")) &&
                    SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    ReadStrike(screen.Camera, "DraftPickRoster");
                Assert.That(Portrait("c1088"), Is.SameAs(wide), "Filtering must reuse the row.");
                foreach (string id in ids)
                {
                    var image = Portrait(id);
                    var sprite = TestArt.Sprite(id, CharacterSpriteUse.Card);
                    Assert.That(image.sprite, Is.SameAs(sprite), id);
                    Assert.That(image.rectTransform.rect.size, Is.EqualTo(sprite.rect.size), id);
                }
            }
            finally
            {
                owner.Dispose();
                binder.Dispose();
            }
        }

        private sealed class DeferredRosterArt : IAssetService
        {
            internal readonly TaskCompletionSource<bool> Ready = new();

            public async Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                if (typeof(T) == typeof(Sprite)) await Ready.Task;
                scope.Token.ThrowIfCancellationRequested();
                return TestArt.Read<T>(address);
            }
        }

        [UnityTest]
        public IEnumerator DraftRosterFitsPortraitAfterLoadingAndReentry()
        {
            using var screen = new DraftScreen();
            using var owner = new BindingScope(default);
            var assets = new DeferredRosterArt();
            var art = CharacterUiArt.CreateAsync(assets, owner).GetAwaiter().GetResult();
            var row = Object.Instantiate(screen.Map.Require<GameObject>("row"), screen.View.Root.transform, false);
            row.SetActive(true);
            var map = row.GetComponent<BindingMap>();
            var face = map.Require<Image>("portrait");
            var rect = face.rectTransform;
            float height = rect.rect.height;
            float Right() => rect.anchoredPosition.x + rect.rect.xMax;
            float right = Right();
            var type = typeof(ArenaDraftBinder).GetNestedType("Choice", BindingFlags.NonPublic);
            var choice = Activator.CreateInstance(type, Internal, null,
                new object[] { map, screen.Art, false, false, false, true, null }, null);
            void Visible(bool show) => type.GetMethod("UpdateArt", Internal).Invoke(choice, new object[] { art, owner, show });
            void Select(string id) => type.GetMethod("Set", Internal).Invoke(choice,
                new object[] { id, screen.Art.Heroes.Single(hero => hero.Id == id), true, true, false });

            // 旧请求在滚出视口后才完成，不能把旧图和尺寸写回已经换人的横卡。
            Select("c3093");
            Visible(true);
            Assert.That(face.sprite, Is.Null);
            Visible(false);
            Select("c1088");
            Visible(true);
            assets.Ready.SetResult(true);
            yield return null;

            foreach (string id in new[] { "c1088", "c3093", "c1001", "c1088" })
            {
                Select(id);
                Visible(true);
                var expected = TestArt.Sprite(id, CharacterSpriteUse.Card);
                Assert.That(face.sprite, Is.SameAs(expected), id);
                Assert.That(face.enabled, Is.True);
                Assert.That(rect.rect.width, Is.EqualTo(expected.rect.width).Within(.01f), id);
                Assert.That(rect.rect.height, Is.EqualTo(height).Within(.01f), id);
                Assert.That(Right(), Is.EqualTo(right).Within(.01f), id + " must stay right aligned.");
                Visible(false);
                Assert.That(face.sprite, Is.Null);
                Assert.That(face.enabled, Is.False);
            }
        }

        [TestCase("blue2")]
        [TestCase("red2")]
        public void ProtectedSlotKeepsFullPortraitHeightAcrossDifferentSourceWidths(string slot)
        {
            var art = AssetDatabase.LoadAssetAtPath<ArenaDraftArt>("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset");
            using var owner = new BindingScope(default);
            var characterArt = TestArt.Open(owner);
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab"));
            try
            {
                var card = instance.GetComponent<BindingMap>().Require<BindingMap>(slot);
                var portrait = card.Require<Image>("portrait");
                var rect = portrait.rectTransform;
                var originalEdge = rect.anchorMax.x;
                var originalHeight = rect.rect.height;
                Assert.That(originalHeight, Is.GreaterThan(0));

                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var choice = typeof(ArenaDraftBinder).GetNestedType("Choice", BindingFlags.NonPublic);
                var item = Activator.CreateInstance(choice, flags, null,
                    new object[] { card, art, true, true, false, false, null }, null);
                for (var parent = card.transform; parent; parent = parent.parent) parent.gameObject.SetActive(true);
                foreach (string id in new[] { "c1088", "c1001", "c1088" })
                {
                    var hero = art.Heroes.Single(entry => entry.Id == id);
                    choice.GetMethod("Set", flags).Invoke(item, new object[] { id, hero, true, true, true });
                    choice.GetMethod("UpdateArt", flags).Invoke(item, new object[] { characterArt, owner, true });
                    var expected = TestArt.Sprite(id, CharacterSpriteUse.Card);
                    Assert.That(portrait.sprite, Is.SameAs(expected));
                    Assert.That(rect.rect.width, Is.EqualTo(originalHeight * expected.rect.width / expected.rect.height)
                        .Within(.01f), id + " must use the native face width at the slot's full height.");
                    Assert.That(rect.anchorMax.x, Is.EqualTo(originalEdge));
                    Assert.That(rect.rect.height, Is.EqualTo(originalHeight).Within(.01f));
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private static void AssertLitGuideCore(RawImage surface, bool blue)
        {
            var target = (RenderTexture)surface.texture;
            var camera = Resources.FindObjectsOfTypeAll<Camera>().Single(item => item.targetTexture == target);
            var previous = RenderTexture.active;
            var scan = new Texture2D(target.width, 1, TextureFormat.RGBA32, false);
            try
            {
                camera.Render();
                RenderTexture.active = target;
                scan.ReadPixels(new Rect(0, target.height / 2, target.width, 1), 0, 0);
                scan.Apply();
                // In the original footage even the dimmest phase retains a colored core over gold.
                // Sample the emitted light without the underlying frame or the hero portrait.
                bool lit = scan.GetPixels32().Any(pixel => blue
                    ? pixel.b >= 220 && pixel.g >= 100 && pixel.b - pixel.r >= 60
                    : pixel.r >= 220 && pixel.g >= 140 && pixel.b >= 80);
                Assert.That(lit, Is.True, "The " + (blue ? "blue" : "red") + " guide lost its bright core at the trough.");
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(scan);
            }
        }

        [UnityTest]
        public IEnumerator EveryRosterMiniatureKeepsItsFeetAnchoredWithoutClipping()
        {
            var art = AssetDatabase.LoadAssetAtPath<ArenaDraftArt>("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset");
            var type = typeof(ArenaDraftArt).Assembly.GetType("AstralOath.Client.Arena.ArenaDraftPortrait", true);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Preview regression"), typeof(RectTransform));
            ((RectTransform)root.transform).sizeDelta = new Vector2(240, 240);
            var image = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Battle model"), typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            var surface = image.rectTransform;
            surface.SetParent(root.transform, false);
            surface.anchorMin = Vector2.zero;
            surface.anchorMax = Vector2.one;
            surface.offsetMin = surface.offsetMax = Vector2.zero;
            var expectedFoot = root.transform.TransformPoint(new Vector3(0, -70f, 0));
            var preview = (IDisposable)Activator.CreateInstance(type, flags, null, new object[] { image, true }, null);
            try
            {
                foreach (var hero in art.Heroes)
                {
                    var source = TestArt.Source(hero.Id, CharacterSkeletonUse.Model);
                    Assert.That((bool)type.GetMethod("Show", flags).Invoke(preview, new object[] { source, hero.Element, null }), Is.True, hero.Id);
                    var camera = (Camera)type.GetField("camera", flags).GetValue(preview);
                    var player = (ISkeletonPlayer)type.GetField("player", flags).GetValue(preview);
                    if (player.Animations.Any(clip => clip.Name == "idle"))
                        Assert.That(player.CurrentAnimation, Is.EqualTo("idle"), hero.Id + " formation pose");
                    if (hero.Id == "c3021")
                        Assert.That(player.Root.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(4),
                            "Tieria's body must render with the floor shadow.");
                    Vector3 foot = camera.WorldToViewportPoint(player.Root.transform.position);
                    Assert.That(foot.x, Is.EqualTo(.5f).Within(.001f), hero.Id);
                    Assert.That(foot.y, Is.EqualTo(50f / 240f).Within(.001f), hero.Id);
                    Assert.That(surface.rect.width, Is.EqualTo(360f).Within(.1f), hero.Id + " display width");
                    Assert.That(surface.rect.height, Is.EqualTo(360f).Within(.1f), hero.Id + " display height");
                    var drawnFoot = surface.TransformPoint(surface.rect.min + Vector2.Scale(surface.rect.size, foot));
                    Assert.That(Vector3.Distance(drawnFoot, expectedFoot), Is.LessThan(.1f), hero.Id + " floor anchor");
                    for (int frame = 0; frame < 8; frame++)
                    {
                        type.GetMethod("Tick", flags).Invoke(preview, new object[] { .12f });
                        var bounds = player.Root.GetComponent<MeshFilter>().sharedMesh.bounds;
                        var min = camera.WorldToViewportPoint(player.Root.transform.TransformPoint(bounds.min));
                        var max = camera.WorldToViewportPoint(player.Root.transform.TransformPoint(bounds.max));
                        Assert.That(min.x, Is.GreaterThanOrEqualTo(0), hero.Id + " left crop");
                        Assert.That(min.y, Is.GreaterThanOrEqualTo(0), hero.Id + " feet crop");
                        Assert.That(max.x, Is.LessThanOrEqualTo(1), hero.Id + " right crop");
                        Assert.That(max.y, Is.LessThanOrEqualTo(1), hero.Id + " head crop");
                    }
                    yield return null;
                }
            }
            finally { preview.Dispose(); Object.DestroyImmediate(root); }
        }
    }
}
#endif
