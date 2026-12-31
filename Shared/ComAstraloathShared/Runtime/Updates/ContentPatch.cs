using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace AstralOath.Shared.Updates
{
    // 差分项只参与传输，完整目标仍是唯一能进入安装目录的资源。
    internal sealed class ContentPatch
    {
        private const string Prefix = "yooasset/Foundation/";
        private static readonly Regex Pattern = new Regex(@"\Ayooasset/Foundation/Delta_([0-9a-f]{32})_([0-9a-f]{32})\.bytes\z",
            RegexOptions.CultureInvariant);
        private const long Limit = 128L * 1024 * 1024;
        internal const long SourceLimit = 320L * 1024 * 1024;
        internal string Source;
        internal ContentEntry File;

        // manifest 为已验签并完成路径检查的清单。无返回值，拆出可选传输项，拒绝悬空或歧义映射。
        internal static void Split(ContentManifest manifest)
        {
            var targets = new Dictionary<string, ContentEntry>(StringComparer.Ordinal);
            var required = new List<ContentEntry>();
            var patches = new Dictionary<string, ContentPatch>(StringComparer.Ordinal);
            foreach (var entry in manifest.Files)
            {
                if (!entry.Path.StartsWith(Prefix + "Delta_", StringComparison.OrdinalIgnoreCase))
                {
                    required.Add(entry);
                    targets.Add(entry.Path, entry);
                    continue;
                }
                Match match = Pattern.Match(entry.Path);
                if (!match.Success || match.Groups[1].Value == match.Groups[2].Value || entry.Size <= 0 ||
                    !patches.TryAdd(Prefix + match.Groups[2].Value + ".bundle", new ContentPatch
                    {
                        Source = Prefix + match.Groups[1].Value + ".bundle", File = entry
                    }))
                    throw new InvalidDataException("Invalid or duplicate bundle delta.");
            }
            foreach (var pair in patches)
                if (!targets.TryGetValue(pair.Key, out var target) || target.Size > Limit || target.Size <= pair.Value.File.Size)
                    throw new InvalidDataException("Missing or unsuitable bundle delta target.");
            if (patches.Count != 0) manifest.Files = required.ToArray();
            manifest.Patches = patches;
        }
    }

    public sealed partial class ContentUpdater
    {
        private sealed class Transfer
        {
            internal ContentEntry Target;
            internal long Retained;
            internal ContentPatch Patch;
            internal string Source;
            internal long PatchOffset;
            internal bool UsePatch => Source != null && Patch.File.Size - PatchOffset < Target.Size - Retained;
            internal ContentEntry Entry => UsePatch ? Patch.File : Target;
            internal long Have => UsePatch ? PatchOffset : Retained;
        }

        // staging 为受保护暂存目录，relative 为清单已校验的同级资源名，返回仅供本次安装使用的路径。
        private static string TemporaryBundle(string staging, string relative) =>
            SafePath(staging, "part-" + Path.GetFileName(relative));

        // staging 是独立的暂存根，target 为已验签的目标路径。每个并行任务独占一个临时还原文件。
        private static string DecodingBundle(string staging, string target) =>
            SafePath(staging, "decode-" + Path.GetFileName(target));

        // manifest 指定当前目标，staging 是按清单摘要隔离的目录，token 控制取消。
        // 返回按需核验旧资源的查询函数。只读缺失目标对应的候选，同一源拆成多份时只校验一次。
        private Func<string,string> PatchSources(ContentManifest manifest, string staging,
            (string payload, Dictionary<string, ContentEntry> files) active,
            (string payload, Dictionary<string, ContentEntry> files) previous,
            string baselineId, PlayerBaseline player, CancellationToken token)
        {
            var ready = new Dictionary<string,string>(StringComparer.Ordinal);
            if (manifest.Patches.Count == 0) return _ => null;
            var seeds = new Dictionary<string,ContentEntry>(StringComparer.Ordinal);
            try
            {
                if (File.Exists(SafePath(staging, "seed.json")))
                {
                    var stored = ParseVerified(ReadBounded(SafePath(staging, "seed.json"), MaxManifestBytes),
                        ReadBounded(SafePath(staging, "seed.sig"), trustedKey.KeySize / 8));
                    foreach (var item in stored.Files) seeds.Add(item.Path, item);
                    byte[] bytes = ReadBounded(SafePath(staging, "seed.id"), 4096);
                    if (!seeds.TryGetValue(ReplayArchiveCheck.IdentityFile, out var identity) ||
                        identity.Size != bytes.Length || Digest(bytes) != identity.Sha256 ||
                        !ReplayArchiveCheck.MatchesImport(bytes, player, baselineId, stored.Version))
                        seeds.Clear();
                }
            }
            catch (Exception ex) when (IsCacheError(ex)) { seeds.Clear(); }
            return Resolve;

            // path 为签名补丁声明的旧文件路径。返回核验后的本地路径，未找到或不可信时返回空值。
            string Resolve(string path)
            {
                token.ThrowIfCancellationRequested();
                if (ready.TryGetValue(path, out string known)) return known;
                string cached = Lookup(active) ?? Lookup(previous);
                if (cached == null && seeds.TryGetValue(path, out var seed) && seed.Size > 0 && seed.Size <= ContentPatch.SourceLimit)
                {
                    try
                    {
                        string candidate = TemporaryBundle(staging, path);
                        if (Matches(candidate, seed, token)) cached = candidate;
                    }
                    catch (Exception ex) when (IsCacheError(ex)) { }
                }
                ready.Add(path, cached);
                return cached;

                // source 为本地已验签的版本目录和文件表。仅返回再次校验过的实际源路径。
                string Lookup((string payload, Dictionary<string, ContentEntry> files) source) =>
                    source.files != null && source.files.TryGetValue(path, out var entry) &&
                    entry.Size > 0 && entry.Size <= ContentPatch.SourceLimit ? FindReusableFile(source, entry, token) : null;
            }
        }

        // staging 为暂存目录，item 是当前下载项，path 为已验证旧源的路径。登记可续传长度，不修改旧文件。
        private static void SetSource(string staging, Transfer item, string path)
        {
            item.Source = path;
            string part = TemporaryBundle(staging, item.Patch.File.Path);
            long length = File.Exists(part) ? new FileInfo(part).Length : 0;
            item.PatchOffset = length < item.Patch.File.Size ? length : 0;
        }

        // item 指向已确认的旧源和新目标，patchPath 为已验签的补丁文件，payload 为候选目录。
        // token 控制取消。无返回值，只有还原后的大小和 SHA-256 同时一致才替换原断点。
        private void RestoreBundle(Transfer item, string patchPath, string payload, CancellationToken token)
        {
            string target = ResolveFile(payload, item.Target.Path, true);
            string pending = DecodingBundle(Path.GetDirectoryName(payload), item.Target.Path);
            if (File.Exists(pending)) File.Delete(pending);
            try
            {
                RejectReparsePoint(item.Source);
                using (var source = File.OpenRead(item.Source))
                using (var delta = File.OpenRead(patchPath))
                using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536))
                {
                    BundleDelta.Apply(source, delta, output, item.Target.Size, token);
                    output.Flush(true);
                }
                if (!Matches(pending, item.Target, token)) throw new InvalidDataException("Reconstructed bundle hash mismatch.");
                token.ThrowIfCancellationRequested();
                if (File.Exists(target)) File.Delete(target);
                File.Move(pending, target);
            }
            finally
            {
                if (File.Exists(pending)) File.Delete(pending);
                if (File.Exists(patchPath)) File.Delete(patchPath);
            }
        }

        // staging 为候选根目录，manifest 是签名清单。只清除本次明确允许的临时项，不触及旧客户端缓存。
        private static void ClearParts(string staging, ContentManifest manifest)
        {
            if (manifest.Patches.Count == 0) return;
            foreach (var patch in manifest.Patches.Values)
            {
                Remove(TemporaryBundle(staging, patch.File.Path));
                Remove(TemporaryBundle(staging, patch.Source));
            }
            foreach (string name in new[] { "seed.json", "seed.sig", "seed.id" }) Remove(SafePath(staging, name));

            // path 是明确属于此次安装的临时文件，存在时删除。
            void Remove(string path) { if (File.Exists(path)) File.Delete(path); }
        }
    }
}
