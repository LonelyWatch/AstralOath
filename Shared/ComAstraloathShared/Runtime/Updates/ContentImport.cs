using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;

namespace AstralOath.Shared.Updates
{
    public sealed partial class ContentUpdater
    {
        // 只允许从同一母包的已签名清单复用与当前发布逐字节相符的内容。ZIP 中的名称绝不直接作为落盘路径。
        // input 为已获授权的可定位 Stream，baselineId 是本机母包编号，staging、payload 为受保护的暂存目录。
        // downloads 为待下载列表，progress 为进度回调，token 控制取消。返回 void，成功时移除已验证的文件。
        private void ImportPackage(Stream input, string baselineId, string staging, string payload,
            List<(ContentEntry Entry, long Have)> downloads, Action<ContentDownloadProgress> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!input.CanRead || !input.CanSeek || input.Length <= 0 || input.Length > 32L * 1024 * 1024 * 1024)
                throw new InvalidDataException("Invalid ZIP size or stream.");
            input.Position = 0;
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, true);
            if (zip.Entries.Count > 4098) throw new InvalidDataException("Unexpected ZIP entry count.");
            var manifest = ParseVerified(ReadImportMetadata(zip, "manifest.json", MaxManifestBytes),
                ReadImportMetadata(zip, "manifest.sig", trustedKey.KeySize / 8));
            RequireCompatible(manifest);
            var entries = new Dictionary<string, ContentEntry>(StringComparer.Ordinal);
            foreach (var entry in manifest.Files) entries.Add(entry.Path, entry);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in zip.Entries)
            {
                if (!names.Add(item.FullName) || (item.FullName != "manifest.json" && item.FullName != "manifest.sig" &&
                    !entries.ContainsKey(item.FullName)))
                    throw new InvalidDataException("Unsigned or duplicate ZIP entry.");
            }
            const string identity = "ReplayIdentity.json";
            var bytes = ReadImportMetadata(zip, identity, 4096);
            if (!entries.TryGetValue(identity, out var marker) || bytes.Length != marker.Size ||
                Digest(bytes) != marker.Sha256 || !ReplayArchiveCheck.MatchesBaseline(bytes, baselineId))
                throw new InvalidDataException("ZIP belongs to a different client.");

            string pending = SafePath(staging, "import.pending");
            var imported = new HashSet<string>(StringComparer.Ordinal);
            long received = 0, total = 0;
            foreach (var pair in downloads) total += pair.Entry.Size;
            byte[] buffer = new byte[128 * 1024];
            try
            {
                if (File.Exists(pending)) File.Delete(pending);
                foreach (var pair in downloads)
                {
                    token.ThrowIfCancellationRequested();
                    if (File.Exists(pending)) File.Delete(pending);
                    var expected = pair.Entry;
                    if (!entries.TryGetValue(expected.Path, out var archived) || archived.Size != expected.Size ||
                        archived.Sha256 != expected.Sha256) continue;
                    var part = zip.GetEntry(expected.Path);
                    if (part == null || part.Length != expected.Size) continue;
                    var destination = ResolveFile(payload, expected.Path, true);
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
                    if (File.Exists(destination)) File.Delete(destination);
                    File.Move(pending, destination);
                    imported.Add(expected.Path);
                }
            }
            finally { if (File.Exists(pending)) File.Delete(pending); }
            token.ThrowIfCancellationRequested();
            downloads.RemoveAll(item => imported.Contains(item.Entry.Path));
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
