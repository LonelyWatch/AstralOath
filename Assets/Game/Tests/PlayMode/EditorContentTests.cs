#if UNITY_EDITOR_WIN
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.BattleScene;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Shared;
using AstralOath.Shared.Updates;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class EditorContentTests
    {
        private const string ProfileVariable = "ASTRAL_EDITOR_CONTENT";
        private const string EndpointVariable = "ASTRAL_FOUNDATION_URL";
        private const string Endpoint = "http://127.0.0.1:1";
        private const string BaselineId = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string ArchiveId = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

        [UnityTest]
        public IEnumerator AnUntrustedManifestCannotActivateEditorPresentation() =>
            RejectRelease(BaselineId, true, "Content manifest signature is invalid.");

        [UnityTest]
        public IEnumerator ATrustedManifestForAnotherMotherPackageCannotActivateEditorPresentation() =>
            RejectRelease(ArchiveId, false, "Current replay presentation does not match the player baseline.");

        [UnityTest, Timeout(30000)]
        public IEnumerator ColdEditorDownloadCanBeDeclinedBeforeAnyPayloadRequest()
        {
            using var fixture = new ColdRelease();
            using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            int confirmations = 0, unityThread = Thread.CurrentThread.ManagedThreadId;
            var load = Open(lifetime.Token, (bytes, token) =>
            {
                confirmations++;
                Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(unityThread));
                Assert.That(bytes, Is.EqualTo(fixture.PayloadBytes));
                return Task.FromResult(false);
            });
            while (!load.IsCompleted) yield return null;
            Assert.That(confirmations, Is.EqualTo(1), "Cold Editor installation must ask the existing download confirmation.");
            load.GetAwaiter().GetResult();
            Assert.That(ReadResult(load), Is.Null);
            Assert.That(fixture.PayloadRequests, Is.Zero);
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator ColdEditorDownloadReportsRealBytesAndHonorsLifetimeCancellation()
        {
            using var fixture = new ColdRelease();
            using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            int confirmations = 0, unityThread = Thread.CurrentThread.ManagedThreadId;
            var progress = new List<ContentDownloadProgress>();
            var load = Open(lifetime.Token, (bytes, token) =>
            {
                confirmations++;
                Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(unityThread));
                Assert.That(bytes, Is.EqualTo(fixture.PayloadBytes));
                return Task.FromResult(true);
            }, status =>
            {
                progress.Add(status);
                if (status.Received == status.Total && status.Total > 0) lifetime.Cancel();
            });
            while (!load.IsCompleted) yield return null;
            Assert.That(confirmations, Is.EqualTo(1), "Cold Editor installation must pass through approval.");
            if (load.IsFaulted && !lifetime.IsCancellationRequested) throw load.Exception.GetBaseException();
            Assert.That(progress.Count, Is.GreaterThan(1));
            Assert.That(progress[0].Received, Is.Zero);
            Assert.That(progress[progress.Count - 1].Received, Is.EqualTo(fixture.PayloadBytes));
            Assert.That(progress[progress.Count - 1].Total, Is.EqualTo(fixture.PayloadBytes));
            Assert.Catch<OperationCanceledException>(() => load.GetAwaiter().GetResult());
            Assert.That(fixture.PayloadRequests, Is.EqualTo(2));
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator ColdEditorApprovalWaitIsCancelledWithItsLifetime()
        {
            using var fixture = new ColdRelease();
            using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            bool confirming = false;
            var load = Open(lifetime.Token, async (bytes, token) =>
            {
                confirming = true;
                await Task.Delay(Timeout.Infinite, token);
                return true;
            });
            while (!confirming && !load.IsCompleted) yield return null;
            Assert.That(confirming, Is.True, "Cold Editor installation must wait for confirmation.");
            lifetime.Cancel();
            while (!load.IsCompleted) yield return null;
            Assert.Catch<OperationCanceledException>(() => load.GetAwaiter().GetResult());
            Assert.That(fixture.PayloadRequests, Is.Zero);
        }

        [UnityTest]
        public IEnumerator LocalWorkspaceReadsCurrentHeroBindingsAndLiveStageWithoutSignedArchive()
        {
            string path = Environment.GetEnvironmentVariable(ProfileVariable);
            if (string.IsNullOrEmpty(path) || path != EditorLocalProfile.DefaultPath)
                Assert.Ignore("Requires Play's local workspace profile.");
            var profile = JsonUtility.FromJson<EditorLocalProfile>(File.ReadAllText(path));
            if (profile.mode != "workspace") Assert.Ignore("Run against the project's isolated workspace API.");
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var load = Open(deadline.Token);
            while (!load.IsCompleted) yield return null;
            load.GetAwaiter().GetResult();
            var content = ReadResult(load);
            var assets = ReadProperty<YooAssetService>(content, "Assets");
            using ((IDisposable)content)
            using (var scope = new BindingScope(deadline.Token))
            {
                Assert.That(ReadProperty<long?>(content, "ReleaseVersion"), Is.Null);
                Assert.That(ReadProperty<ReplayArchives>(content, "ReplayArchives"), Is.Null);
                Assert.That(ReadProperty<CurrentPresentation>(content, "Presentation").ArchiveId, Is.EqualTo(profile.presentationId));
                var page = assets.LoadAsync<GameObject>(global::AstralOath.Client.Home.HeroInventory.Address, scope);
                var stage = assets.LoadAsync<BattleSkillPreviewDefinition>(BattleSkillPreviewDefinition.StageAddress, scope);
                var settings = assets.LoadAsync<GameObject>(global::AstralOath.Client.Home.GameSettings.Address, scope);
                while (!page.IsCompleted || !stage.IsCompleted || !settings.IsCompleted) yield return null;
                UIViewRegistry.ValidatePrefab<global::AstralOath.Client.Home.GameSettings>(settings.GetAwaiter().GetResult());
                var map = page.GetAwaiter().GetResult().GetComponent<BindingMap>();
                Assert.That(map.Require<GameButton>("specialtyButton"), Is.Not.Null);
                Assert.That(map.Require<GameText>("specialtyLabel"), Is.Not.Null);
                Assert.That(map.Require<GameObject>("specialtyModal"), Is.Not.Null);
                Assert.That(map.Require<BindingMap>("specialtyConfirm"), Is.Not.Null);
                Assert.That(stage.GetAwaiter().GetResult(), Is.Not.Null);
            }
            yield return WaitForAssetsToClose(assets);
        }

        [UnityTest]
        public IEnumerator RealSignedReleaseMountsTheExpectedFoundationAndReplayIdentity() =>
            CheckSignedRelease(false);

        [UnityTest]
        public IEnumerator SignedDungeonLoadsReadyEnemiesAndRewardTooltip() =>
            CheckSignedRelease(true);

        private static IEnumerator CheckSignedRelease(bool checkDungeon)
        {
            string profilePath = Environment.GetEnvironmentVariable(ProfileVariable);
            string expectedArchive = Environment.GetEnvironmentVariable("ASTRAL_EDITOR_TEST_ARCHIVE");
            if (string.IsNullOrEmpty(profilePath) || string.IsNullOrEmpty(expectedArchive))
                Assert.Ignore("Run with a prepared signed local release and the independently expected archive ID.");

            var profile = JsonUtility.FromJson<EditorContentProfile>(File.ReadAllText(profilePath));
            var baseline = JsonUtility.FromJson<PlayerBaseline>(File.ReadAllText(profile.baselinePath));
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(15));
            var load = Open(deadline.Token);
            while (!load.IsCompleted) yield return null;
            load.GetAwaiter().GetResult();
            var content = ReadResult(load);
            var assets = ReadProperty<YooAssetService>(content, "Assets");
            using ((IDisposable)content)
            {
                Assert.That(ReadProperty<long?>(content, "ReleaseVersion"), Is.EqualTo(profile.contentVersion));
                Assert.That(ReadProperty<CurrentPresentation>(content, "Presentation").ArchiveId, Is.EqualTo(expectedArchive));
                var archives = ReadProperty<ReplayArchives>(content, "ReplayArchives");
                Assert.That(archives.CanOpen(expectedArchive), Is.True);

                using var scope = new BindingScope(deadline.Token);
                var asset = assets.LoadAsync<TextAsset>("code/manifest", scope);
                while (!asset.IsCompleted) yield return null;
                HotUpdateManifest.Parse(asset.GetAwaiter().GetResult().bytes).Validate(baseline.baselineId, baseline.platform, baseline.architecture);

                if (checkDungeon)
                {
                    var enemies = assets.LoadAsync<MonsterArtIndex>(DungeonUiArt.EnemyAddress, scope);
                    while (!enemies.IsCompleted) yield return null;
                    var index = enemies.GetAwaiter().GetResult();
                    Assert.That(index.entries, Is.Not.Empty);
                    Assert.That(index.entries[0].face, Is.Not.Null);
                    foreach (var address in new[] { "dungeons/ready", "common/item-tooltip" })
                    {
                        var loadPrefab = assets.LoadAsync<GameObject>(address, scope);
                        while (!loadPrefab.IsCompleted) yield return null;
                        var prefab = loadPrefab.GetAwaiter().GetResult();
                        Assert.That(prefab.GetComponent<BindingMap>(), Is.Not.Null, address);
                    }
                    var counters = CheckSignedCounters(assets, deadline.Token);
                    while (!counters.IsCompleted) yield return null;
                    counters.GetAwaiter().GetResult();
                }
            }
            yield return WaitForAssetsToClose(assets);
        }

        private static async Task CheckSignedCounters(YooAssetService assets, CancellationToken token)
        {
            // The signed scene and the locally compiled behaviour may belong to different releases.
            var lease = BattleOnlineLaunch.BeginPreload(assets, assets, token, requireDecisionClock: false);
            Assert.That(lease, Is.Not.Null);
            try
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath);
                double until = Time.realtimeSinceStartupAsDouble + 45;
                while (!scene.isLoaded && Time.realtimeSinceStartupAsDouble < until)
                {
                    token.ThrowIfCancellationRequested();
                    await Task.Yield();
                    scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath);
                }
                Assert.That(scene.isLoaded, Is.True);
                var host = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<BattleHudPreview>(true)).Single();
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public;
                var art = (DungeonWaveArt)typeof(BattleHudPreview).GetField("waveArt", flags).GetValue(host);
                var hud = (BindingMap)typeof(BattleHudPreview).GetField("hud", flags).GetValue(host);
                var type = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.DungeonWaveHud", true);
                var counter = hud.Require<GameText>("wave");
                var font = counter.font;
                var material = counter.fontSharedMaterial;
                var color = counter.color;
                using (var view = (IDisposable)Activator.CreateInstance(type, flags, null, new object[] { hud, art }, null))
                {
                    type.GetMethod("SetRoute", flags).Invoke(view, new object[] { 2, 2, true });
                    foreach (float at in new[] { 0f, .5f, -1f })
                        type.GetMethod("SetTravel", flags).Invoke(view, new object[] { at, false });
                    var loot = hud.transform.Find(NodeLabel.Path("Top Bar")).Find("DungeonWaveHud/LootCount").GetComponent<GameText>();
                    var digits = art.counterFont ? art.counterFont : hud.Require<GameText>("activeHp").font;
                    foreach (var label in new[] { counter, loot })
                    {
                        Assert.That(label.font, Is.Not.SameAs(art.levelFont), "Level digits bake orange into the atlas.");
                        Assert.That(label.font, Is.SameAs(digits));
                        Assert.That(label.fontSharedMaterial, Is.SameAs(digits.material));
                        Assert.That(label.color, Is.EqualTo(Color.white));
                        foreach (char glyph in "0123456789/") Assert.That(label.font.HasCharacter(glyph), Is.True, glyph.ToString());
                    }
                }
                Assert.That(counter.font, Is.SameAs(font));
                Assert.That(counter.fontSharedMaterial, Is.SameAs(material));
                Assert.That(counter.color, Is.EqualTo(color));
            }
            finally { await BattleOnlineLaunch.ShutdownAsync(); }
        }

        private static IEnumerator RejectRelease(string signedBaseline, bool damageSignature, string message)
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/EditorContentTests", Guid.NewGuid().ToString("N")));
            string previousProfile = Environment.GetEnvironmentVariable(ProfileVariable);
            string previousEndpoint = Environment.GetEnvironmentVariable(EndpointVariable);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            try
            {
                WriteRelease(root, signedBaseline, damageSignature);
                Environment.SetEnvironmentVariable(ProfileVariable, Path.Combine(root, "Profile.json"));
                Environment.SetEnvironmentVariable(EndpointVariable, Endpoint);

                var load = Open(deadline.Token);
                while (!load.IsCompleted) yield return null;
                if (load.Status == TaskStatus.RanToCompletion)
                {
                    object content = ReadResult(load);
                    if (content is IDisposable disposable)
                    {
                        var assets = ReadProperty<YooAssetService>(content, "Assets");
                        disposable.Dispose();
                        yield return WaitForAssetsToClose(assets);
                    }
                }
                var failure = Assert.Throws<InvalidDataException>(() => load.GetAwaiter().GetResult());
                Assert.That(failure.Message, Is.EqualTo(message));
            }
            finally
            {
                Environment.SetEnvironmentVariable(ProfileVariable, previousProfile);
                Environment.SetEnvironmentVariable(EndpointVariable, previousEndpoint);
                if (Directory.Exists(root))
                {
                    ContentPathGuard.CheckTree(root, root);
                    Directory.Delete(root, true);
                }
            }
        }

        private static Task Open(CancellationToken token,
            Func<long, CancellationToken, Task<bool>> approve = null, Action<ContentDownloadProgress> progress = null)
        {
            var type = typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.StartupContent", true);
            var open = type.GetMethod("OpenAsync", BindingFlags.Static | BindingFlags.NonPublic);
            return (Task)open.Invoke(null, new object[] { null, null, null, token, null, approve, progress });
        }

        private sealed class ColdRelease : IDisposable
        {
            private readonly string root = Path.GetFullPath(Path.Combine(Application.dataPath,
                "../.artifacts/ColdEditor", Guid.NewGuid().ToString("N").Substring(0, 12)));
            private readonly string previousProfile = Environment.GetEnvironmentVariable(ProfileVariable);
            private readonly string previousEndpoint = Environment.GetEnvironmentVariable(EndpointVariable);
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly CancellationTokenSource stop = new CancellationTokenSource();
            private readonly Task serving;
            private readonly string source;
            private int payloadRequests;
            public int PayloadRequests => Volatile.Read(ref payloadRequests);
            public long PayloadBytes { get; }

            internal ColdRelease()
            {
                // A mismatched mother prevents an unfixed updater from reaching YooAsset after silently downloading.
                WriteRelease(root, ArchiveId, false);
                source = Path.Combine(root, "Source");
                Directory.Move(Path.Combine(root, "Store", "releases", "63"), source);
                foreach (string path in Directory.GetFiles(Path.Combine(source, "files"), "*", SearchOption.AllDirectories))
                    PayloadBytes += new FileInfo(path).Length;
                listener.Start();
                string endpoint = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
                string profilePath = Path.Combine(root, "Profile.json");
                var profile = JsonUtility.FromJson<EditorContentProfile>(File.ReadAllText(profilePath));
                profile.apiUrl = endpoint;
                profile.manifestUrl = endpoint + "/manifest.json";
                profile.signatureUrl = endpoint + "/manifest.sig";
                File.WriteAllText(profilePath, JsonUtility.ToJson(profile));
                Environment.SetEnvironmentVariable(ProfileVariable, profilePath);
                Environment.SetEnvironmentVariable(EndpointVariable, endpoint);
                serving = ServeAsync();
            }

            private async Task ServeAsync()
            {
                try
                {
                    while (!stop.IsCancellationRequested)
                    {
                        using var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                        using var stream = client.GetStream();
                        var header = new StringBuilder();
                        var buffer = new byte[4096];
                        while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
                        {
                            int read = await stream.ReadAsync(buffer, 0, buffer.Length, stop.Token).ConfigureAwait(false);
                            if (read == 0) throw new EndOfStreamException();
                            header.Append(Encoding.ASCII.GetString(buffer, 0, read));
                        }
                        string path = header.ToString().Split(' ')[1].TrimStart('/');
                        bool metadata = path == "manifest.json" || path == "manifest.sig";
                        if (!metadata) Interlocked.Increment(ref payloadRequests);
                        string local = Path.Combine(metadata ? source : Path.Combine(source, "files"), path);
                        ContentPathGuard.Check(source, local);
                        byte[] bytes = File.ReadAllBytes(local);
                        byte[] response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: " + bytes.Length +
                            "\r\nConnection: close\r\n\r\n");
                        await stream.WriteAsync(response, 0, response.Length, stop.Token).ConfigureAwait(false);
                        await stream.WriteAsync(bytes, 0, bytes.Length, stop.Token).ConfigureAwait(false);
                    }
                }
                catch (Exception) when (stop.IsCancellationRequested) { }
            }

            public void Dispose()
            {
                Environment.SetEnvironmentVariable(ProfileVariable, previousProfile);
                Environment.SetEnvironmentVariable(EndpointVariable, previousEndpoint);
                stop.Cancel();
                listener.Stop();
                serving.GetAwaiter().GetResult();
                stop.Dispose();
                ContentPathGuard.CheckTree(root, root);
                Directory.Delete(root, true);
            }
        }

        private static object ReadResult(Task task) => task.GetType().GetProperty("Result").GetValue(task);

        private static T ReadProperty<T>(object value, string name) =>
            (T)value.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(value);

        private static IEnumerator WaitForAssetsToClose(YooAssetService assets)
        {
            var close = (Task)typeof(YooAssetService).GetMethod("CloseAsync", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(assets, null);
            while (!close.IsCompleted) yield return null;
            close.GetAwaiter().GetResult();
        }

        private static void WriteRelease(string root, string signedBaseline, bool damageSignature)
        {
            string store = Path.Combine(root, "Store");
            string release = Path.Combine(store, "releases", "63");
            string files = Path.Combine(release, "files");
            const string identityPath = "ReplayIdentity.json";
            const string versionPath = "yooasset/ReplayArchive/ReplayArchive.version";
            Directory.CreateDirectory(Path.Combine(files, "yooasset", "ReplayArchive"));
            byte[] identity = Encoding.UTF8.GetBytes("{\"archiveId\":\"" + ArchiveId + "\",\"baselineId\":\"" + signedBaseline +
                "\",\"platform\":\"StandaloneWindows64\",\"architecture\":\"x64\",\"presentationContract\":1," +
                "\"packageVersion\":\"foundation-63\",\"presentationPackage\":\"ReplayArchive\"}");
            byte[] version = Encoding.UTF8.GetBytes("foundation-63");
            File.WriteAllBytes(Path.Combine(files, identityPath), identity);
            File.WriteAllBytes(Path.Combine(files, versionPath), version);
            byte[] manifest = Encoding.UTF8.GetBytes("{\"version\":63,\"protocolVersion\":" + FoundationProtocol.Version + ",\"schemaVersion\":3,\"files\":[" +
                Entry(identityPath, identity) + "," + Entry(versionPath, version) + "]}");
            File.WriteAllBytes(Path.Combine(release, "manifest.json"), manifest);
            using var key = new RSACryptoServiceProvider(2048);
            byte[] signature = key.SignData(manifest, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            if (damageSignature) signature[0] ^= 1;
            File.WriteAllBytes(Path.Combine(release, "manifest.sig"), signature);

            string baseline = Path.Combine(root, "Baseline.json");
            File.WriteAllText(baseline, JsonUtility.ToJson(new PlayerBaseline
            {
                baselineId = BaselineId, platform = "StandaloneWindows64", architecture = "x64",
                contentVersion = 63, runtimeVersion = "fixture", appVersion = "0.2.0"
            }));
            string trust = Path.Combine(root, "PublicKey.json");
            var publicKey = key.ExportParameters(false);
            File.WriteAllText(trust, "{\"modulus\":\"" + Convert.ToBase64String(publicKey.Modulus) +
                "\",\"exponent\":\"" + Convert.ToBase64String(publicKey.Exponent) + "\"}");
            File.WriteAllText(Path.Combine(root, "Profile.json"), JsonUtility.ToJson(new EditorContentProfile
            {
                apiUrl = Endpoint, contentVersion = 63, storePath = store, baselinePath = baseline,
                publicKeyPath = trust, replayCachePath = Path.Combine(root, "ReplayCache"),
                manifestUrl = Endpoint + "/manifest.json", signatureUrl = Endpoint + "/manifest.sig"
            }));
        }

        private static string Entry(string path, byte[] bytes)
        {
            using var sha = SHA256.Create();
            string digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            return "{\"path\":\"" + path + "\",\"size\":" + bytes.Length + ",\"sha256\":\"" + digest + "\"}";
        }

        [Serializable]
        private sealed class EditorContentProfile
        {
            public string apiUrl, storePath, baselinePath, publicKeyPath, replayCachePath, manifestUrl, signatureUrl;
            public long contentVersion;
        }
    }
}
#endif
