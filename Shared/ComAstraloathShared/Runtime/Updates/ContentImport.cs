using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;

namespace AstralOath.Shared.Updates
{
    public sealed partial class ContentUpdater
    {
        // 同平台旧包只提供字节。安装路径、可复用内容和激活版本均由当前服务器的签名清单决定。
        // input 为已获授权的可定位 Stream，baselineId、player 描述本机，staging、payload 为受保护的暂存目录。
        // downloads 为待下载列表，progress 为进度回调，reserve 保留完整安装空间，token 控制取消。返回 void，成功时移除已验证的文件。
        private void ImportPackage(Stream input, string baselineId, PlayerBaseline player, string staging, string payload,
            List<Transfer> downloads, Action<ContentDownloadProgress> progress, long reserve, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!input.CanRead || !input.CanSeek || input.Length <= 0 || input.Length > 32L * 1024 * 1024 * 1024)
                throw new InvalidDataException("Invalid ZIP size or stream.");
            input.Position = 0;
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, true);
            if (zip.Entries.Count > 4098) throw new InvalidDataException("Unexpected ZIP entry count.");
            var index = ReadImportMetadata(zip, "manifest.json", MaxManifestBytes);
            var signature = ReadImportMetadata(zip, "manifest.sig", trustedKey.KeySize / 8);
            var manifest = ParseVerified(index, signature);
            // 不会执行来源包的代码，协议和表结构兼容性只在安装目标上检查。
            var entries = new Dictionary<string, ContentEntry>(StringComparer.Ordinal);
            foreach (var entry in manifest.Files) entries.Add(entry.Path, entry);
            foreach (var patch in manifest.Patches.Values) entries.Add(patch.File.Path, patch.File);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sources = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            foreach (var item in zip.Entries)
            {
                if (!names.Add(item.FullName)) throw new InvalidDataException("Duplicate ZIP entry.");
                if (item.FullName == "manifest.json" || item.FullName == "manifest.sig") continue;
                if (!entries.TryGetValue(item.FullName, out var signed)) throw new InvalidDataException("Unsigned ZIP entry.");
                if (item.Length == signed.Size && !sources.ContainsKey(signed.Sha256)) sources.Add(signed.Sha256, item);
            }
            const string identity = "ReplayIdentity.json";
            var bytes = ReadImportMetadata(zip, identity, 4096);
            if (!entries.TryGetValue(identity, out var marker) || bytes.Length != marker.Size ||
                Digest(bytes) != marker.Sha256 || !ReplayArchiveCheck.MatchesImport(bytes, player, baselineId, manifest.Version))
                throw new InvalidDataException("ZIP identity or platform does not match this client.");

            string pending = SafePath(staging, "import.pending");
            var imported = new HashSet<string>(StringComparer.Ordinal);
            long received = 0, total = 0;
            // 同一文件在不同版本可能改名。增量 ZIP 的清单可以列出实际未携带的文件。
            var reusable = new List<(Transfer Item, ContentEntry Entry, ZipArchiveEntry Part, bool Seed)>();
            var seeds = new HashSet<string>(StringComparer.Ordinal);
            long extra = availableBytes() - reserve - index.Length - signature.Length - bytes.Length;
            foreach (var item in downloads)
            {
                // 完整 ZIP 优先，不要求持有旧版。只有确有旧源时才应用本轮签名的补丁。
                if (Pick(item.Target, false) || item.Source != null && Pick(item.Patch.File, false)) continue;
                var patch = item.Patch;
                if (patch == null || item.Source != null || !entries.TryGetValue(patch.Source, out var seed) ||
                    seed.Size <= 0 || seed.Size > ContentPatch.SourceLimit || extra < seed.Size + 2 * patch.File.Size ||
                    !seeds.Add(patch.Source)) continue;
                if (Pick(seed, true)) extra -= seed.Size;

                // entry 是期望内容，asSeed 表示临时保留为下一次选包的源。返回是否找到候选。
                bool Pick(ContentEntry entry, bool asSeed)
                {
                    if (!sources.TryGetValue(entry.Sha256, out var part) || part.Length != entry.Size) return false;
                    reusable.Add((item, entry, part, asSeed));
                    total += entry.Size;
                    return true;
                }
            }
            if (seeds.Count > 0)
            {
                // 剩余流量可以拒绝，重启只用这份原始签名再次校验旧源，不会激活旧清单。
                WriteDurable(SafePath(staging, "seed.sig"), signature);
                WriteDurable(SafePath(staging, "seed.id"), bytes);
                WriteDurable(SafePath(staging, "seed.json"), index);
            }
            byte[] buffer = new byte[128 * 1024];
            try
            {
                foreach (var pair in reusable)
                {
                    token.ThrowIfCancellationRequested();
                    if (File.Exists(pending)) File.Delete(pending);
                    var expected = pair.Entry;
                    var part = pair.Part;
                    bool apply = !pair.Seed && expected != pair.Item.Target;
                    string destination = pair.Seed ? TemporaryBundle(staging, expected.Path) :
                        apply ? null : ResolveFile(payload, expected.Path, true);
                    // 不用部分 ZIP 内容拼接 HTTP 断点。坏文件保留原断点，待用户确认后再补齐。
                    try
                    {
                        using var source = part.Open();
                        using var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length);
                        long remaining = expected.Size;
                        while (remaining > 0)
                        {
                            token.ThrowIfCancellationRequested();
                            int n = source.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                            if (n == 0) break;
                            output.Write(buffer, 0, n);
                            remaining -= n;
                            progress?.Invoke(new ContentDownloadProgress(received + expected.Size - remaining, total));
                        }
                        if (remaining != 0 || source.ReadByte() != -1) continue;
                    }
                    catch (InvalidDataException) { continue; }
                    finally { received += expected.Size; }
                    token.ThrowIfCancellationRequested();
                    if (!Matches(pending, expected, token)) continue;
                    if (apply) RestoreBundle(pair.Item, pending, payload, token);
                    else
                    {
                        if (File.Exists(destination)) File.Delete(destination);
                        File.Move(pending, destination);
                    }
                    if (pair.Seed)
                    {
                        foreach (var item in downloads)
                            if (item.Patch?.Source == expected.Path && item.Source == null)
                                SetSource(staging, item, destination);
                    }
                    else imported.Add(pair.Item.Target.Path);
                }
            }
            finally { if (File.Exists(pending)) File.Delete(pending); }
            token.ThrowIfCancellationRequested();
            downloads.RemoveAll(item => imported.Contains(item.Target.Path));
        }

        // zip 为当前只读压缩包，name 是固定元数据名，max 为签名协议长度上限。返回 byte[]，拒绝截断与虚报长度。
        private static byte[] ReadImportMetadata(ZipArchive zip, string name, int max)
        {
            var entry = zip.GetEntry(name);
            if (entry == null || entry.Length < 1 || entry.Length > max)
                throw new InvalidDataException("Missing or oversized ZIP metadata.");
            byte[] bytes = new byte[(int)entry.Length];
            using var source = entry.Open();
            int offset = 0;
            while (offset < bytes.Length)
            {
                int n = source.Read(bytes, offset, bytes.Length - offset);
                if (n == 0) throw new InvalidDataException("Truncated ZIP metadata.");
                offset += n;
            }
            if (source.ReadByte() != -1) throw new InvalidDataException("Oversized ZIP metadata.");
            return bytes;
        }
    }
}
