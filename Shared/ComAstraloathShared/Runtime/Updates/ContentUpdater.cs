using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Shared.Updates
{
    public sealed class ContentRelease
    {
        internal ContentRelease(long version, string directoryPath, string storageRoot, bool wasActivated = false,string manifestHash=null)
        {
            Version = version;
            DirectoryPath = directoryPath;
            StorageRoot = Path.GetFullPath(storageRoot);
            WasActivated = wasActivated;
            ManifestHash=manifestHash;
        }

        public long Version { get; }
        public string DirectoryPath { get; }
        public string StorageRoot { get; }
        // Set only by InstallAsync after a new selection or payload repair is committed.
        public bool WasActivated { get; }
        internal string ManifestHash { get; }
    }

    public enum ContentProgressStage { Download, Checking, Reusing, Verifying }

    // path 为已检查的文件路径，size 为签名长度，token 控制取消。返回 SHA-256 小写十六进制，null 表示回退到内置算法。
    public delegate string ContentFileDigest(string path, long size, CancellationToken token);

    public readonly struct ContentDownloadProgress
    {
        // received、total 为 long 类型的已处理及总字节数，stage 为当前阶段，构造不可变进度快照。
        internal ContentDownloadProgress(long received, long total, ContentProgressStage stage = ContentProgressStage.Download)
        { Received = received; Total = total; Stage = stage; }
        public long Received { get; }
        public long Total { get; }
        public ContentProgressStage Stage { get; }
    }

    public sealed partial class ContentUpdater
    {
        private const int MaxManifestBytes = 1024 * 1024;
        private const long DiskSafetyBytes = 8 * 1024 * 1024;
        private readonly string store;
        private readonly HttpClient http;
        private readonly RSA trustedKey;
        private readonly int protocolVersion;
        private readonly int schemaVersion;
        private readonly Func<long> availableBytes;
        private readonly Action<ContentDownloadProgress> localProgress;
        private readonly ContentFileDigest fileDigest;

        // storePath 为缓存根，http 为下载客户端，trustedKey 为清单公钥，protocolVersion、schemaVersion 指定兼容版本。
        // availableBytes 探测空间，localProgress 仅接收磁盘阶段，fileDigest 可选用平台 SHA-256。构造实例，不转移调用方资源所有权。
        public ContentUpdater(string storePath, HttpClient http, RSA trustedKey, int protocolVersion, int schemaVersion,
            Func<long> availableBytes, Action<ContentDownloadProgress> localProgress, ContentFileDigest fileDigest)
            : this(storePath, http, trustedKey, protocolVersion, schemaVersion, availableBytes)
        {
            this.localProgress = localProgress;
            this.fileDigest = fileDigest;
        }

        public ContentUpdater(string storePath, HttpClient http, RSA trustedKey, int protocolVersion, int schemaVersion,
            Func<long> availableBytes = null)
        {
            store = Path.GetFullPath(storePath);
            this.http = http ?? throw new ArgumentNullException(nameof(http));
            this.trustedKey = trustedKey ?? throw new ArgumentNullException(nameof(trustedKey));
            this.protocolVersion = protocolVersion;
            this.schemaVersion = schemaVersion;
            this.availableBytes = availableBytes ?? AvailableSpace;
            if (trustedKey.KeySize < 2048 || protocolVersion < 1 || schemaVersion < 1)
                throw new ArgumentException("A 2048-bit RSA key and positive compatibility versions are required.");
        }

        public ContentRelease GetActiveRelease(CancellationToken token = default)
        {
            using (AcquireStore())
            {
                token.ThrowIfCancellationRequested();
                long active = ReadPointer().active;
                return active == 0 ? null : ReadRelease(active, token);
            }
        }

        public ContentRelease GetRelease(long version, CancellationToken token = default)
        {
            using (AcquireStore())
                return ReadRelease(version, token);
        }

        public Task<ContentRelease> ActivateReleaseAsync(long version, CancellationToken token)
        {
            using (AcquireStore())
            {
                var release = ReadRelease(version, token);
                var pointer = ReadPointer();
                token.ThrowIfCancellationRequested();
                if (pointer.active != version)
                    SwitchPointer(version, pointer.active, token);
                return Task.FromResult(release);
            }
        }

        // manifestUri、signatureUri 为清单和签名地址，token 控制取消；validateCandidate 在切换前验证，approveDownload 征求流量许可。
        // downloadProgress 只计下载或导入，bundledVersion 为内置版本，takePackage 提供 ZIP，baselineId 标识本机母包。
        // installingPlayer 用于 ZIP 平台检查、首次安装复用旧缓存和校验最低内容版本。返回安装结果任务，拒绝或无需更新时为 null。
        public async Task<ContentRelease> InstallAsync(Uri manifestUri, Uri signatureUri, CancellationToken token,
            Func<ContentRelease, CancellationToken, Task> validateCandidate = null,
            Func<long, CancellationToken, Task<bool>> approveDownload = null,
            Action<ContentDownloadProgress> downloadProgress = null, long bundledVersion = 0,
            Func<Stream> takePackage = null, string baselineId = null, PlayerBaseline installingPlayer = null)
        {
            RequireHttpUri(manifestUri);
            RequireHttpUri(signatureUri);
            using (AcquireStore())
            {
                var pointer = ReadPointer();
                byte[] bytes = null, signature = null;
                await RunPairAsync(token,
                    async ct => { bytes = await FetchAsync(manifestUri, MaxManifestBytes, ct).ConfigureAwait(false); },
                    async ct => { signature = await FetchAsync(signatureUri, trustedKey.KeySize / 8, ct).ConfigureAwait(false); })
                    .ConfigureAwait(false);
                var manifest = ParseVerified(bytes, signature);
                RequireCompatible(manifest);
                if (installingPlayer != null && manifest.Version < installingPlayer.minimumContentVersion)
                    return null; // 正式服尚未切换，新母包不能激活上一个版本的代码。
                if (manifest.Version <= bundledVersion && pointer.active <= bundledVersion)
                    return null; // The signed release is already covered by the installed application.
                if (manifest.Version < pointer.active)
                    throw new InvalidDataException("Downgrades require an explicit rollback.");

                string releases = SafeDirectory(store, "releases");
                string target = SafePath(releases, VersionName(manifest.Version));
                string recovery = SafePath(releases, VersionName(manifest.Version) + ".repair");
                bool installedTarget = Directory.Exists(target);
                string installedPath = installedTarget ? target : recovery;
                ContentRelease release = null;
                if (Directory.Exists(installedPath))
                {
                    byte[] installed = ReadBounded(SafePath(installedPath, "manifest.json"), MaxManifestBytes);
                    if (Digest(bytes) != Digest(installed))
                        throw new InvalidDataException("This content version already exists with a different manifest.");
                    if (installedTarget)
                    {
                        try { release = ReadRelease(manifest.Version, token); }
                        catch (InvalidDataException) { }
                        catch (FileNotFoundException) { }
                        catch (DirectoryNotFoundException) { }
                    }
                }
                else if (manifest.Version == pointer.active || manifest.Version == pointer.previous)
                {
                    throw new InvalidDataException("The recorded content version has no local manifest to confirm its identity.");
                }

                string stagedRepair = null;
                string quarantined = null;
                bool payloadChanged = release == null;
                if (payloadChanged)
                {
                    string staging = SafePath(SafePath(store, "staging"), Digest(bytes));
                    string payload = SafePath(staging, "files");
                    // Same-version repair retains its original download and recovery path.
                    bool usePriorReleases = manifest.Version > pointer.active;
                    bool firstInstall = pointer.active == 0 && installingPlayer?.requiresDownloadedContent == true && installingPlayer.baselineId == baselineId;
                    var active = firstInstall ? FindPriorCache(installingPlayer, manifest.Version, token) :
                        usePriorReleases ? ReadReuseSource(pointer.active) : default;
                    var previous = usePriorReleases ? ReadReuseSource(pointer.previous) : default;
                    var reuse = new List<(string Path, string Source)>();
                    var downloads = new List<Transfer>();
                    // 上次进程可能在还原过程中终止。清理半成品后再估算空间，即使本次改走完整下载也不带入安装区。
                    if (Directory.Exists(staging))
                        foreach (string targetPath in manifest.Patches.Keys)
                        {
                            token.ThrowIfCancellationRequested();
                            string decoded = DecodingBundle(staging, targetPath);
                            if (File.Exists(decoded)) File.Delete(decoded);
                        }
                    var findSource = PatchSources(manifest, staging, active, previous, baselineId, installingPlayer, token);
                    long patchSpace = 0;
                    long total = 0;
                    long retained = 0;
                    long reuseBytes = 0;
                    long inspected = 0;
                    long scanBytes = active.files != null || previous.files != null || Directory.Exists(payload)
                        ? PayloadSize(manifest) : 0;
                    long required = DiskSafetyBytes + bytes.Length + signature.Length;
                    foreach (var entry in manifest.Files)
                    {
                        if (scanBytes > 0)
                            localProgress?.Invoke(new ContentDownloadProgress(inspected, scanBytes, ContentProgressStage.Checking));
                        inspected += entry.Size;
                        token.ThrowIfCancellationRequested();
                        string local = ResolveFile(payload, entry.Path, false);
                        long have = File.Exists(local) ? new FileInfo(local).Length : 0;
                        if (have == entry.Size && File.Exists(local) && Matches(local, entry, token))
                            continue;
                        string cached = firstInstall && !entry.Path.StartsWith("yooasset/Foundation/", StringComparison.Ordinal)
                            ? null : FindReusableFile(active, entry, token) ?? FindReusableFile(previous, entry, token);
                        if (cached != null)
                        {
                            reuse.Add((entry.Path, cached));
                            reuseBytes += entry.Size;
                            required = checked(required + entry.Size);
                            continue;
                        }
                        if (have >= entry.Size) have = 0;
                        var item = new Transfer { Target = entry, Retained = have };
                        if (manifest.Patches.TryGetValue(entry.Path, out var patch))
                        {
                            item.Patch = patch;
                            string source = findSource(patch.Source);
                            if (source != null) SetSource(staging, item, source);
                            if (item.UsePatch) patchSpace = Math.Max(patchSpace, item.Entry.Size + item.Retained);
                        }
                        downloads.Add(item);
                        total = checked(total + item.Entry.Size);
                        retained = checked(retained + item.Have);
                        required = checked(required + entry.Size - have);
                    }
                    if (scanBytes > 0)
                        localProgress?.Invoke(new ContentDownloadProgress(inspected, scanBytes, ContentProgressStage.Checking));
                    if (total > 0 && approveDownload != null &&
                        !await approveDownload(total - retained, token).ConfigureAwait(false))
                        return null;
                    token.ThrowIfCancellationRequested();
                    string pendingCopy = SafePath(staging, "reuse.pending");
                    if (File.Exists(pendingCopy))
                        File.Delete(pendingCopy);
                    if (availableBytes() < checked(required + 2 * patchSpace))
                        throw new IOException("Insufficient disk space for the remaining content and safety reserve.");
                    SafeDirectory(SafeDirectory(SafeDirectory(store, "staging"), Digest(bytes)), "files");

                    // 先征得本地导入许可，再按线上清单决定剩余流量。选择 ZIP 不代表同意用移动网络补丁。
                    while (total > 0 && takePackage != null && approveDownload != null)
                    {
                        using (var input = takePackage())
                        {
                            if (input == null) break;
                            ImportPackage(input, baselineId, installingPlayer, staging, payload, downloads, downloadProgress, required, token);
                        }
                        total = retained = 0;
                        foreach (var item in downloads)
                        {
                            total += item.Entry.Size;
                            retained += item.Have;
                        }
                        if (total > 0 && !await approveDownload(total - retained, token).ConfigureAwait(false))
                            return null;
                        token.ThrowIfCancellationRequested();
                    }

                    // 先让差异包落盘，避免在首次请求前静默复制整个旧版本。
                    int next = -1;
                    long received = retained;
                    var progressGate = new object();
                    if (total > 0)
                        downloadProgress?.Invoke(new ContentDownloadProgress(received, total));
                    async Task TransferAsync(CancellationToken ct)
                    {
                        int index;
                        while ((index = Interlocked.Increment(ref next)) < downloads.Count)
                        {
                            ct.ThrowIfCancellationRequested();
                            var item = downloads[index];
                            var entry = item.Entry;
                            long prior = item.Have;
                            string local = item.UsePatch ? TemporaryBundle(staging, entry.Path) : ResolveFile(payload, entry.Path, true);
                            if (File.Exists(local) && new FileInfo(local).Length >= entry.Size)
                                File.Delete(local);
                            if (entry.Size == 0)
                                File.Create(local).Dispose();
                            else
                            {
                                await DownloadAsync(new Uri(manifestUri, entry.Path), local, entry, ct, written =>
                                {
                                    // 回调给出单个文件的绝对偏移。重试续传和服务器退回整包时都只计算差额。
                                    lock (progressGate)
                                    {
                                        received += written - prior;
                                        prior = written;
                                        downloadProgress?.Invoke(new ContentDownloadProgress(received, total));
                                    }
                                }).ConfigureAwait(false);
                            }
                            if (!Matches(local, entry, ct))
                            {
                                File.Delete(local);
                                throw new InvalidDataException("Payload hash mismatch: " + entry.Path);
                            }
                            if (item.UsePatch) RestoreBundle(item, local, payload, ct);
                        }
                    }
                    if (downloads.Count > 1)
                        await RunPairAsync(token, TransferAsync, TransferAsync).ConfigureAwait(false);
                    else
                        await TransferAsync(token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    ClearParts(staging, manifest);
                    if (reuse.Count != 0)
                    {
                        long copied = 0;
                        var buffer = new byte[256 * 1024];
                        localProgress?.Invoke(new ContentDownloadProgress(0, reuseBytes, ContentProgressStage.Reusing));
                        foreach (var cached in reuse)
                        {
                            token.ThrowIfCancellationRequested();
                            copied += CopyReusableFile(cached.Source, ResolveFile(payload, cached.Path, true),
                                pendingCopy, buffer, token);
                            localProgress?.Invoke(new ContentDownloadProgress(copied, reuseBytes, ContentProgressStage.Reusing));
                        }
                    }
                    token.ThrowIfCancellationRequested();
                    WriteDurable(SafePath(staging, "manifest.json"), bytes);
                    WriteDurable(SafePath(staging, "manifest.sig"), signature);
                    token.ThrowIfCancellationRequested();
                    VerifyPayload(payload, manifest, token);
                    if (installedTarget)
                    {
                        quarantined = Directory.Exists(recovery)
                            ? SafePath(releases, VersionName(manifest.Version) + ".repair-" + Guid.NewGuid().ToString("N"))
                            : recovery;
                        await ContentDirectoryRollback.MoveAsync(target, quarantined, token, () =>
                        {
                            RejectReparsePoint(store);
                            SafePath(store, "releases");
                            SafePath(releases, Path.GetFileName(target));
                            SafePath(releases, Path.GetFileName(quarantined));
                        }).ConfigureAwait(false);
                    }
                    try
                    {
                        await ContentDirectoryRollback.MoveAsync(staging, target, token, () =>
                        {
                            RejectReparsePoint(store);
                            SafePath(store, "staging");
                            SafePath(Path.GetDirectoryName(staging), Path.GetFileName(staging));
                            SafePath(store, "releases");
                            SafePath(releases, Path.GetFileName(target));
                        }).ConfigureAwait(false);
                        if (quarantined != null || Directory.Exists(recovery))
                            stagedRepair = staging;
                    }
                    catch (Exception installError)
                    {
                        try
                        {
                            if (quarantined != null)
                                await ContentDirectoryRollback.MoveAsync(quarantined, target).ConfigureAwait(false);
                        }
                        catch (Exception rollbackError)
                        {
                            throw new AggregateException("Content installation and directory recovery both failed; local directories were retained.",
                                installError, rollbackError);
                        }
                        throw;
                    }
                    release = new ContentRelease(manifest.Version, SafePath(target, "files"),store,manifestHash:Digest(bytes));
                }

                try
                {
                    if (validateCandidate != null)
                        await validateCandidate(release, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (pointer.active != manifest.Version)
                        SwitchPointer(manifest.Version, pointer.active, token);
                }
                catch (Exception activationError)
                {
                    try
                    {
                        if (stagedRepair != null)
                        {
                            await ContentDirectoryRollback.MoveAsync(target, stagedRepair).ConfigureAwait(false);
                            if (quarantined != null)
                                await ContentDirectoryRollback.MoveAsync(quarantined, target).ConfigureAwait(false);
                        }
                    }
                    catch (Exception rollbackError)
                    {
                        throw new AggregateException("Content activation and directory recovery both failed; local directories were retained.",
                            activationError, rollbackError);
                    }
                    throw;
                }
                return new ContentRelease(release.Version, release.DirectoryPath,release.StorageRoot,
                    payloadChanged || pointer.active != manifest.Version,release.ManifestHash);
            }
        }

        // 两条通道共用调用方生命周期。一条失败时取消另一条，待两条都退出后才能释放安装锁。
        private static async Task RunPairAsync(CancellationToken token,
            Func<CancellationToken, Task> first, Func<CancellationToken, Task> second)
        {
            using (var pair = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                async Task RunAsync(Func<CancellationToken, Task> operation)
                {
                    pair.Token.ThrowIfCancellationRequested();
                    try { await operation(pair.Token).ConfigureAwait(false); }
                    catch
                    {
                        pair.Cancel();
                        throw;
                    }
                }
                await Task.WhenAll(RunAsync(first), RunAsync(second)).ConfigureAwait(false);
            }
        }

        public Task<ContentRelease> RollbackAsync(CancellationToken token)
        {
            using (AcquireStore())
            {
                var pointer = ReadPointer();
                if (pointer.previous == 0)
                    throw new InvalidOperationException("There is no previous release.");
                var previous = ReadRelease(pointer.previous, token);
                SwitchPointer(pointer.previous, pointer.active, token);
                return Task.FromResult(previous);
            }
        }

        private (string payload, Dictionary<string, ContentEntry> files) ReadReuseSource(long version, string root = null)
        {
            if (version == 0)
                return default;
            try
            {
                string path = SafePath(SafePath(root ?? store, "releases"), VersionName(version));
                var manifest = ParseVerified(ReadBounded(SafePath(path, "manifest.json"), MaxManifestBytes),
                    ReadBounded(SafePath(path, "manifest.sig"), trustedKey.KeySize / 8));
                RequireCompatible(manifest);
                if (manifest.Version != version)
                    return default;
                string payload = SafePath(path, "files");
                var files = new Dictionary<string, ContentEntry>(StringComparer.Ordinal);
                foreach (var entry in manifest.Files)
                    files.Add(entry.Path, entry);
                return (payload, files);
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException)
            {
                return default;
            }
        }

        // source 为候选版本的路径和清单，entry 为目标项，token 控制取消。返回经摘要验证的源路径或 null。
        private string FindReusableFile((string payload, Dictionary<string, ContentEntry> files) source,
            ContentEntry entry, CancellationToken token)
        {
            if (source.files == null || !source.files.TryGetValue(entry.Path, out var candidate) ||
                candidate.Size != entry.Size || candidate.Sha256 != entry.Sha256)
                return null;
            try
            {
                string path = ResolveFile(source.payload, entry.Path, false);
                return Matches(path, entry, token) ? path : null;
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException)
            {
                return null;
            }
        }

        // source、destination、pending 分别为旧文件、目标和暂存路径，buffer 为本次安装复用的块缓冲，token 控制取消。
        // 在安装工作线程串行复制，返回实际写入的字节数，保留独立文件和刷盘保证。
        private static long CopyReusableFile(string source, string destination, string pending,
            byte[] buffer, CancellationToken token)
        {
            long copied = 0;
            using (var input = File.OpenRead(source))
            using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    output.Write(buffer, 0, read);
                    copied += read;
                }
                output.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            if (File.Exists(destination))
                File.Replace(pending, destination, null);
            else
                File.Move(pending, destination);
            return copied;
        }

        private ContentRelease ReadRelease(long version, CancellationToken token)
        {
            if (version < 1)
                throw new ArgumentOutOfRangeException(nameof(version));
            token.ThrowIfCancellationRequested();
            string path = SafePath(SafePath(store, "releases"), VersionName(version));
            byte[] bytes=ReadBounded(SafePath(path,"manifest.json"),MaxManifestBytes);
            var manifest = ParseVerified(bytes,
                ReadBounded(SafePath(path, "manifest.sig"), trustedKey.KeySize / 8));
            RequireCompatible(manifest);
            if (manifest.Version != version)
                throw new InvalidDataException("Installed directory and signed version disagree.");
            string payload = SafePath(path, "files");
            VerifyPayload(payload, manifest, token);
            return new ContentRelease(version, payload,store,manifestHash:Digest(bytes));
        }

        // manifest 为已验证且总量受限的清单，返回 long 类型的文件总字节数。
        private static long PayloadSize(ContentManifest manifest)
        {
            long bytes = 0;
            foreach (var entry in manifest.Files) bytes += entry.Size;
            return bytes;
        }

        // payload 为本地目录，manifest 为已验签清单，token 控制取消。逐文件验证并报告实际进度，失败抛出异常，无返回值。
        private void VerifyPayload(string payload, ContentManifest manifest, CancellationToken token)
        {
            long total = PayloadSize(manifest), verified = 0;
            localProgress?.Invoke(new ContentDownloadProgress(0, total, ContentProgressStage.Verifying));
            ValidateTree(payload, manifest.Files, token);
            foreach (var entry in manifest.Files)
            {
                token.ThrowIfCancellationRequested();
                if (!Matches(ResolveFile(payload, entry.Path, false), entry, token))
                    throw new InvalidDataException("Installed payload is corrupt: " + entry.Path);
                verified += entry.Size;
                localProgress?.Invoke(new ContentDownloadProgress(verified, total, ContentProgressStage.Verifying));
            }

        }
    }
}
