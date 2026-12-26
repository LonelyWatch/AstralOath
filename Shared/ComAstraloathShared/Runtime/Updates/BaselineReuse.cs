using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace AstralOath.Shared.Updates
{
    public sealed partial class ContentUpdater
    {
        // player 是安装包内的平台身份，target 为新发布版本。只读同一应用下已验签的旧缓存，
        // 不导入旧清单、启动记录或激活指针。返回最新的可用缓存位置与条目，找不到时走正常下载。
        private (string payload, Dictionary<string, ContentEntry> files) FindPriorCache(
            PlayerBaseline player, long target, CancellationToken token)
        {
            var root = new DirectoryInfo(store);
            if (player == null || !player.requiresDownloadedContent || root.Name != player.baselineId ||
                root.Parent?.Name != "FoundationContent") return default;
            long best = 0;
            (string payload, Dictionary<string, ContentEntry> files) found = default;
            try
            {
                RejectReparsePoint(root.Parent.FullName);
                int checkedCount = 0;
                foreach (var path in Directory.EnumerateDirectories(root.Parent.FullName))
                {
                    token.ThrowIfCancellationRequested();
                    if (++checkedCount > 32) break;
                    string id = Path.GetFileName(path);
                    if (id == player.baselineId || !Guid.TryParseExact(id, "N", out _)) continue;
                    try
                    {
                        RejectReparsePoint(path);
                        long version = ReadPointer(path).active;
                        if (version <= best || version >= target) continue;
                        var source = ReadReuseSource(version, path);
                        if (source.files == null || !source.files.TryGetValue(ReplayArchiveCheck.IdentityFile, out var entry) ||
                            entry.Size > 4096) continue;
                        byte[] bytes = ReadBounded(SafePath(source.payload, entry.Path), 4096);
                        if (bytes.Length != entry.Size || Digest(bytes) != entry.Sha256 ||
                            !ReplayArchiveCheck.MatchesPriorCache(bytes, player, id, version)) continue;
                        found = source;
                        best = version;
                    }
                    catch (Exception ex) when (IsCacheError(ex)) { /* 单个旧目录不可信，继续查找。 */ }
                }
            }
            catch (Exception ex) when (IsCacheError(ex)) { /* 旧缓存不可用不应阻塞在线安装。 */ }
            return found;
        }

        // ex 为读取非必需缓存的异常，返回能否安全忽略。取消请求始终向调用方传播。
        private static bool IsCacheError(Exception ex) =>
            ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException ||
            ex is System.Security.Cryptography.CryptographicException;
    }
}
