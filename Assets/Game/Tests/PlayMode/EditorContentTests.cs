#if UNITY_EDITOR_WIN
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Core;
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

        [UnityTest]
        public IEnumerator RealSignedReleaseMountsTheExpectedFoundationAndReplayIdentity()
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
            }
            yield return WaitForAssetsToClose(assets);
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

        private static Task Open(CancellationToken token)
        {
            var type = typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.StartupContent", true);
            var open = type.GetMethod("OpenAsync", BindingFlags.Static | BindingFlags.NonPublic);
            return (Task)open.Invoke(null, new object[] { null, null, null, token, null, null, null });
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
