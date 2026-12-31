using System;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared;
using AstralOath.Shared.Updates;
using UnityEngine;
using UnityEngine.Scripting;

namespace AstralOath.Client.Bootstrap
{
    internal sealed class StartupContentUnavailableException : IOException
    {
        internal StartupContentUnavailableException(string message, Exception inner = null) : base(message, inner) { }
    }

    internal sealed class StartupContent : IDisposable
    {
        private const int SchemaVersion = 3;
        private const string MinimalContentResourceName = "AstralOathMinimalContent";
        private sealed class QuarantinedReleaseException : Exception
        {
            internal QuarantinedReleaseException() : base("该补丁上次启动失败，已隔离。") { }
        }
        [Serializable, Preserve]
        private sealed class ContentSource
        {
            public string manifestUrl;
            public string signatureUrl;
            public string modulus;
            public string exponent;
        }
        private readonly HotUpdateCodeLoader code;
        private readonly CodeBootJournal journal;
        private IDisposable startupLease;
        private StartupContent(YooAssetService assets, HotUpdateCodeLoader code, CodeBootJournal journal, long? version)
        {
            Assets = assets;
            this.code = code;
            this.journal = journal;
            ReleaseVersion = version;
        }
        internal YooAssetService Assets { get; }
        internal CurrentPresentation Presentation { get; private set; } = new CurrentPresentation("");
        internal ReplayArchives ReplayArchives { get; private set; }
        internal long? ReleaseVersion { get; }
        internal bool RestartRequired { get; private set; }
        internal string PackageVersion => Assets.PackageVersion;
        internal IHotUpdateEntry CreateEntry()
        {
#if UNITY_EDITOR
            return HotUpdateCodeLoader.CreateEditorEntry();
#else
            if (ReleaseVersion.HasValue) journal.Begin(ReleaseVersion.Value);
            return code.CreateEntry();
#endif
        }
        internal void ConfirmStartup()
        {
            try
            {
#if !UNITY_EDITOR
                if (ReleaseVersion.HasValue) journal.Confirm(ReleaseVersion.Value);
#endif
            }
            finally { ReleaseStartupLease(); }
        }

        internal void ReleaseStartupLease()
        {
            var lease = startupLease;
            startupLease = null;
            lease?.Dispose();
        }
        internal static async Task<StartupContent> OpenAsync(string manifest, string signature, TextAsset key,
            CancellationToken lifetime, Action<string> failedUpdate,
            Func<long, CancellationToken, Task<bool>> approveDownload = null,
            Action<ContentDownloadProgress> downloadProgress = null, Func<Stream> takePackage = null)
        {
            bool remote = !string.IsNullOrWhiteSpace(manifest) || !string.IsNullOrWhiteSpace(signature) || key;
#if UNITY_EDITOR
            if (remote)
                throw new InvalidOperationException("远端 C# 热更必须使用 IL2CPP Player 验证；编辑器直接使用已编译的 C#，请清空演示场景更新地址。");
#if UNITY_EDITOR_WIN
            string editorProfile = Environment.GetEnvironmentVariable("ASTRAL_EDITOR_CONTENT");
            if (!string.IsNullOrEmpty(editorProfile))
                return await OpenEditorReleaseAsync(editorProfile, lifetime, approveDownload, downloadProgress, takePackage);
#endif
            return await LoadAsync(null, null, null, lifetime);
#else
            var asset = Resources.Load<TextAsset>(PlayerBaseline.ResourceName);
            if (!asset) throw new InvalidDataException("Missing player baseline. Build using Tools/强更包.");
            var baseline = JsonUtility.FromJson<PlayerBaseline>(asset.text);
            if (baseline == null || baseline.formatVersion != 1 || string.IsNullOrWhiteSpace(baseline.baselineId) ||
                baseline.baselineId.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || baseline.baselineId == "." || baseline.baselineId == "..")
                throw new InvalidDataException("Invalid built-in player baseline.");
            string storePath = Path.Combine(Application.persistentDataPath, "FoundationContent", baseline.baselineId);
            var journal = new CodeBootJournal(Path.Combine(storePath, "code-boot.state"));
            IDisposable lease;
            try { lease = await journal.AcquireStartupLeaseAsync(lifetime); }
            catch (TimeoutException error)
            {
                throw new StartupContentUnavailableException("另一个客户端仍在检查或安装更新。请等它完成后再重试。", error);
            }

            StartupContent content = null;
            try
            {
                content = await OpenVersionedAsync(baseline, storePath, journal, remote, manifest, signature,
                    key, lifetime, failedUpdate, approveDownload, downloadProgress, takePackage);
                if (content != null && !content.RestartRequired)
                {
                    if(!string.IsNullOrEmpty(content.Presentation.ArchiveId))
                    {
                        content.ReplayArchives = new ReplayArchives(content.Assets, content.Presentation);
                    }
                    content.startupLease = lease;
                    lease = null;
                }
                return content;
            }
            catch
            {
                content?.Dispose();
                throw;
            }
            finally { lease?.Dispose(); }
#endif
        }

#if UNITY_EDITOR_WIN
        private static async Task<StartupContent> OpenEditorReleaseAsync(string profilePath, CancellationToken lifetime,
            Func<long, CancellationToken, Task<bool>> approveDownload, Action<ContentDownloadProgress> downloadProgress,
            Func<Stream> takePackage)
        {
            lifetime.ThrowIfCancellationRequested();
            var unityContext = SynchronizationContext.Current ?? throw new InvalidOperationException("Start content on the Unity main thread.");
            var profile = ReadEditorSettings<EditorLocalProfile>(profilePath);
            var api = EditorLoopback(profile.apiUrl);
            if (api.AbsolutePath != "/" || api != EditorLoopback(Environment.GetEnvironmentVariable("ASTRAL_FOUNDATION_URL")))
                throw new InvalidDataException("The Editor game endpoint differs from the signed content profile.");
            if (profile.UsesWorkspace(profilePath, api))
            {
                // Local game sessions share an isolated development identity. Never mount it as a signed archive.
                if (!EditorLocalProfile.OwnedListener(api, profile.apiPid, profile.apiStartUtcTicks))
                    throw new InvalidDataException("The workspace game service is no longer available.");
                var workspace = await LoadAsync(null, null, null, lifetime);
                workspace.Presentation = CurrentPresentation.Workspace(profile.presentationId);
                return workspace;
            }
            var manifest = EditorLoopback(profile.manifestUrl);
            var signature = EditorLoopback(profile.signatureUrl);
            if (manifest.GetLeftPart(UriPartial.Authority) != signature.GetLeftPart(UriPartial.Authority))
                throw new InvalidDataException("Editor manifest and signature must use the same content origin.");

            var baseline = ReadEditorSettings<PlayerBaseline>(profile.baselinePath);
            if (baseline.formatVersion != 1 || baseline.platform != "StandaloneWindows64" || baseline.architecture != "x64" ||
                profile.contentVersion < Math.Max(1, baseline.contentVersion))
                throw new InvalidDataException("Editor content requires a compatible Windows x64 baseline and release version.");
            ReplayArchiveCheck.RequireId(baseline.baselineId);

            var key = ReadEditorSettings<ContentSource>(profile.publicKeyPath);
            using var rsa = RSA.Create();
            rsa.ImportParameters(new RSAParameters
            {
                Modulus = Convert.FromBase64String(key.modulus), Exponent = Convert.FromBase64String(key.exponent)
            });
            string store = EditorLocalPath(profile.storePath);
            string installed = ContentPathGuard.Check(store, Path.Combine(store, "releases",
                profile.contentVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
            deadline.CancelAfter(TimeSpan.FromMinutes(20));
            using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
                { Timeout = TimeSpan.FromSeconds(20) };
            var updater = new ContentUpdater(store, http, rsa, (int)FoundationProtocol.Version, SchemaVersion);

            ReplayArchiveInfo VerifyPresentation(ContentRelease release, CancellationToken token)
            {
                if (release.Version != profile.contentVersion)
                    throw new InvalidDataException("The signed Editor content version differs from its configured release.");
                return ReplayArchiveCheck.ReadVerified(release, ReplayArchiveCheck.ReadHint(release), baseline, token);
            }

            var current = Directory.Exists(installed)
                ? await Task.Run(() => updater.GetRelease(profile.contentVersion, deadline.Token), deadline.Token)
                : await updater.InstallAsync(manifest, signature, deadline.Token,
                    (release, token) => Task.Run(() => VerifyPresentation(release, token), token),
                    approveDownload == null ? null : ConfirmAsync, downloadProgress, takePackage: takePackage, baselineId: baseline.baselineId,
                    installingPlayer: baseline);
            if (current == null) return null;
            var identity = await Task.Run(() => VerifyPresentation(current, deadline.Token), deadline.Token);
            var content = await LoadAsync(current, baseline, null, deadline.Token);
            try
            {
                if (content.PackageVersion != identity.PackageVersion || content.Presentation.ArchiveId != identity.ArchiveId)
                    throw new InvalidDataException("The mounted Editor Foundation package differs from its signed presentation.");
                content.ReplayArchives = new ReplayArchives(content.Assets, content.Presentation);
                return content;
            }
            catch
            {
                content.Dispose();
                throw;
            }

            async Task<bool> ConfirmAsync(long bytes, CancellationToken token)
            {
                bool approved = false;
                await OnUnityThread(unityContext, async () =>
                {
                    token.ThrowIfCancellationRequested();
                    approved = await approveDownload(bytes, token);
                }).ConfigureAwait(false);
                return approved;
            }
        }

        private static Uri EditorLoopback(string value)
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !uri.IsLoopback ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
                throw new InvalidDataException("Editor signed content requires explicit loopback URLs.");
            return uri;
        }

        private static T ReadEditorSettings<T>(string path) where T : class
        {
            using var stream = File.OpenRead(EditorLocalPath(path));
            if (stream.Length > 16 * 1024)
                throw new InvalidDataException("Editor signed content settings exceed the size limit.");
            using var reader = new StreamReader(stream);
            return JsonUtility.FromJson<T>(reader.ReadToEnd()) ?? throw new InvalidDataException("Missing Editor signed content settings.");
        }

        private static string EditorLocalPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length < 3 || path[1] != ':' || !char.IsLetter(path[0]) ||
                (path[2] != Path.DirectorySeparatorChar && path[2] != Path.AltDirectorySeparatorChar))
                throw new InvalidDataException("Editor signed content settings require absolute local paths.");
            return ContentPathGuard.Check(path, path);
        }
#endif

#if !UNITY_EDITOR
#if UNITY_ANDROID
        // 无参数。在 Unity 主线程解析应用类并返回由本次启动持有的引用，设备不支持时返回 null。
        private static AndroidJavaClass OpenDigestBridge()
        {
            try { return new AndroidJavaClass("com.unity3d.player.AstralDigest"); }
            catch (AndroidJavaException) { return null; }
        }

        // bridge 为启动时加载的 Java 类，path 为本地路径，size 为签名长度，token 控制取消。
        // 在安装工作线程分段校验，返回小写 SHA-256；小文件或平台异常时返回 null 以使用原有校验器。
        private static string AndroidDigest(AndroidJavaClass bridge, string path, long size, CancellationToken token)
        {
            if (bridge == null || size < 128 * 1024 || AndroidJNI.AttachCurrentThread() != 0) return null;
            try
            {
                using var reader = bridge.CallStatic<AndroidJavaObject>("open", path, size);
                if (reader == null) return null;
                try
                {
                    string digest;
                    do
                    {
                        token.ThrowIfCancellationRequested();
                        digest = reader.Call<string>("next");
                    } while (digest == "");
                    return digest;
                }
                finally { reader.Call("close"); }
            }
            catch (AndroidJavaException) { return null; }
            finally { AndroidJNI.DetachCurrentThread(); }
        }
#endif

        // baseline、storePath、journal 为母包、缓存和启动记录，remote、manifest、signature、key 指定远端与信任材料。
        // lifetime 绑定启动生命周期，failedUpdate 报告失败，approveDownload、downloadProgress 和 takePackage 用于确认、进度和本地包。
        // 返回启动资源任务；拒绝下载时返回 null。等待安装及其所有校验线程退出后才释放平台资源。
        private static async Task<StartupContent> OpenVersionedAsync(PlayerBaseline baseline, string storePath,
            CodeBootJournal journal, bool remote, string manifest, string signature, TextAsset key,
            CancellationToken lifetime, Action<string> failedUpdate,
            Func<long, CancellationToken, Task<bool>> approveDownload, Action<ContentDownloadProgress> downloadProgress,
            Func<Stream> takePackage)
        {
            long? interrupted = journal.RecoverInterruptedBoot();
            if (interrupted.HasValue)
                failedUpdate("上次 C# 启动未完成，已隔离版本 " + interrupted.Value);
            bool minimal = baseline.requiresDownloadedContent;
            if (!remote && !minimal)
                return await LoadAsync(null, baseline, journal, lifetime);
            using var rsa = RSA.Create();
            var (manifestUri, signatureUri) = ConfigureSource(rsa, minimal, manifest, signature, key);
            using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(20) };
            var unityContext = SynchronizationContext.Current ?? throw new InvalidOperationException("Start content on the Unity main thread.");
            ContentFileDigest fileDigest = null;
#if UNITY_ANDROID
            using var bridge = OpenDigestBridge();
            fileDigest = (path, size, token) => SynchronizationContext.Current == unityContext
                ? null : AndroidDigest(bridge, path, size, token);
#endif
            var updater = new ContentUpdater(storePath, http, rsa, (int)FoundationProtocol.Version, SchemaVersion,
                () => AvailableBytes(storePath, unityContext), downloadProgress, fileDigest);
            bool declined = false;
            StartupContent candidate = null;
            try
            {
                if (interrupted.HasValue && journal.LastHealthyVersion.HasValue)
                    await Task.Run(() => updater.ActivateReleaseAsync(journal.LastHealthyVersion.Value, lifetime), lifetime);
                var installed = await Task.Run(() => updater.InstallAsync(manifestUri, signatureUri, lifetime,
                    (release, token) => OnUnityThread(unityContext, async () =>
                    {
                        if (journal.IsRejected(release.Version))
                            throw new QuarantinedReleaseException();
                        candidate = await LoadAsync(release, baseline, journal, token);
                    }), approveDownload == null ? null : ConfirmAsync, downloadProgress,
                    minimal ? 0 : baseline.contentVersion, takePackage, baseline.baselineId, baseline), lifetime);
                lifetime.ThrowIfCancellationRequested();
                if (declined)
                    return null;
                if (installed == null)
                {
                    if (minimal)
                        throw new StartupContentUnavailableException("服务器未提供适用于此客户端的启动资源，请稍后重试。");
                    return await LoadAsync(null, baseline, journal, lifetime);
                }
                if (candidate == null)
                    throw new InvalidOperationException("Candidate was not preflighted.");
                candidate.RestartRequired = approveDownload != null && installed.WasActivated;
                return candidate;
            }
            catch (Exception error)
            {
                candidate?.Dispose();
                lifetime.ThrowIfCancellationRequested();
                bool quarantined = error is QuarantinedReleaseException;
                bool remoteUnavailable = error is HttpRequestException || error is OperationCanceledException;
                if (approveDownload != null && !quarantined && !(minimal && remoteUnavailable))
                {
                    if (minimal && !(error is StartupContentUnavailableException))
                        throw new StartupContentUnavailableException("启动资源更新失败，请检查网络和存储空间后重试。", error);
                    throw;
                }
                failedUpdate(error.Message);
                using var recovery = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
                recovery.CancelAfter(TimeSpan.FromSeconds(30));
                if (minimal && remoteUnavailable)
                {
                    // After a completed update, the active release may not yet have a successful boot.
                    try
                    {
                        var current = await Task.Run(() => updater.GetActiveRelease(recovery.Token), recovery.Token);
                        if (current != null && !journal.IsRejected(current.Version))
                            return await LoadAsync(current, baseline, journal, recovery.Token);
                    }
                    catch (Exception recoveryError) when (!(recoveryError is OperationCanceledException))
                    {
                        failedUpdate("已安装资源无法启动：" + recoveryError.Message);
                    }
                }
                try
                {
                    long? healthy = journal.LastHealthyVersion;
                    var active = healthy.HasValue
                        ? await Task.Run(() => updater.ActivateReleaseAsync(healthy.Value, recovery.Token), recovery.Token)
                        : !minimal ? await Task.Run(() => updater.GetActiveRelease(recovery.Token), recovery.Token) : null;
                    if (active != null && !journal.IsRejected(active.Version))
                        return await LoadAsync(active, baseline, journal, recovery.Token);
                }
                catch (Exception recoveryError) when (!(recoveryError is OperationCanceledException))
                {
                    failedUpdate("本地回退资源不可用：" + recoveryError.Message);
                }
                if (minimal)
                    throw new StartupContentUnavailableException("此安装包需要已验证的启动资源，请检查网络后重试。", error);
                return await LoadAsync(null, baseline, journal, recovery.Token);
            }

            async Task<bool> ConfirmAsync(long bytes, CancellationToken token)
            {
                bool approved = false;
                await OnUnityThread(unityContext, async () =>
                {
                    token.ThrowIfCancellationRequested();
                    approved = await approveDownload(bytes, token);
                }).ConfigureAwait(false);
                declined = !approved;
                return approved;
            }
        }
#endif
        private static (Uri manifest, Uri signature) ConfigureSource(RSA rsa, bool minimal,
            string manifest, string signature, TextAsset key)
        {
            try
            {
                var sourceAsset = minimal ? Resources.Load<TextAsset>(MinimalContentResourceName) : key;
                var source = sourceAsset ? JsonUtility.FromJson<ContentSource>(sourceAsset.text) : null;
                if (minimal)
                {
                    manifest = source?.manifestUrl;
                    signature = source?.signatureUrl;
                }
                if (string.IsNullOrWhiteSpace(source?.modulus) || string.IsNullOrWhiteSpace(source.exponent) ||
                    !Uri.TryCreate(manifest, UriKind.Absolute, out var manifestUri) ||
                    !Uri.TryCreate(signature, UriKind.Absolute, out var signatureUri) ||
                    !IsTrustedTransport(manifestUri) || !IsTrustedTransport(signatureUri))
                {
                    throw new InvalidDataException("Content update requires HTTPS URLs and a pinned RSA public key.");
                }

                rsa.ImportParameters(new RSAParameters
                {
                    Modulus = Convert.FromBase64String(source.modulus),
                    Exponent = Convert.FromBase64String(source.exponent)
                });
                return (manifestUri, signatureUri);
            }
            catch (Exception error) when (minimal && (error is InvalidDataException || error is ArgumentException ||
                error is FormatException || error is CryptographicException))
            {
                throw new StartupContentUnavailableException("安装包缺少可信的资源下载配置，请重新获取客户端。", error);
            }
        }

        private static bool IsTrustedTransport(Uri uri) =>
            uri.Scheme == Uri.UriSchemeHttps || (Debug.isDebugBuild && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);

        private static long AvailableBytes(string directory, SynchronizationContext unityContext)
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (!GetDiskFreeSpaceEx(directory, out ulong available, IntPtr.Zero, IntPtr.Zero))
                throw new IOException("Unable to read content disk space. Windows error " + Marshal.GetLastWin32Error());
            return checked((long)available);
#elif UNITY_ANDROID && !UNITY_EDITOR
            long ReadStat()
            {
                using var stat = new AndroidJavaObject("android.os.StatFs", directory);
                return stat.Call<long>("getAvailableBytes");
            }
            // Create/use the JNI object on Unity's main thread, even when the updater is on a worker.
            if (SynchronizationContext.Current == unityContext) return ReadStat();
            long available = 0;
            OnUnityThread(unityContext, () =>
            {
                available = ReadStat();
                return Task.CompletedTask;
            }).GetAwaiter().GetResult();
            return available;
#else
            return new DriveInfo(Path.GetPathRoot(directory)).AvailableFreeSpace;
#endif
        }

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", CharSet = CharSet.Unicode,
            ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetDiskFreeSpaceEx(string directory, out ulong available,
            IntPtr totalBytes, IntPtr totalFreeBytes);
#endif

        private static Task OnUnityThread(SynchronizationContext context, Func<Task> work)
        {
            var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            context.Post(async _ =>
            {
                try { await work(); result.SetResult(true); }
                catch (Exception error) { result.SetException(error); }
            }, null);
            return result.Task;
        }

        private static async Task<StartupContent> LoadAsync(ContentRelease release, PlayerBaseline baseline,
            CodeBootJournal journal, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string root = release == null ? null : Path.Combine(release.DirectoryPath, "yooasset", YooAssetService.PackageName);
            var assets = new YooAssetService();
            HotUpdateCodeLoader code = null;
            try
            {
                await assets.InitializeAsync(token, root);
#if !UNITY_EDITOR
                using var scope = new BindingScope(token);
                code = await HotUpdateCodeLoader.PrepareAsync(assets, baseline, scope);
#endif
                var content=new StartupContent(assets, code, journal, release?.Version);
                if(release!=null && baseline!=null && File.Exists(Path.Combine(release.DirectoryPath,ReplayArchiveCheck.IdentityFile)))
                {
                    string id=ReplayArchiveCheck.ReadHint(release);
                    var identity=ReplayArchiveCheck.ReadVerified(release,id,baseline,token);
                    content.Presentation=new CurrentPresentation(identity.ArchiveId);
                }
                return content;
            }
            catch
            {
                code?.Dispose();
                assets.Dispose();
                throw;
            }
        }
        public void Dispose()
        {
            try
            {
                code?.Dispose();
                ReplayArchives?.Dispose();
                Assets.Dispose();
            }
            finally { ReleaseStartupLease(); }
        }
    }
}
