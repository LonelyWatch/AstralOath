using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using YooAsset.Editor;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

namespace AstralOath.Editor
{
    // 在 Unity 完成原生构建和验证后、YooAsset 计算物理文件名之前选择等价的分块方式。
    // 原始增量缓存只读，包名、地址、Unity CRC 和所有序列化数据保持不变。
    internal sealed class BundleAlignment : TaskUpdateBundleInfo_BBP, IBuildTask
    {
        [Serializable] private sealed class Input { public string name; public string[] assets; }
        [Serializable] private sealed class Job
        {
            public string pipeline, release, report, platform;
            public long version;
            public Input[] bundles;
        }
        [Serializable] private sealed class Record
        {
            public string name, nativeHash, packedHash, fileName;
            public long size, reused;
            public uint crc;
            [NonSerialized] public string sourcePath;
        }
        [Serializable] private sealed class Receipt { public string folder; public Record[] bundles; }
        private readonly string output;
        private readonly string baseline;
        private readonly string release;
        private readonly string report;
        private readonly Dictionary<string,Record> aligned = new Dictionary<string, Record>(StringComparer.Ordinal);
        private const string ReceiptName = "BundleBasis.json";

        // output 为本批唯一产物目录，baseline 为可选母包路径，release 和 report 指定已验证的上版内容与分组。
        private BundleAlignment(string output, string baseline, string release, string report)
        {
            this.output = output;
            this.baseline = baseline;
            this.release = release;
            this.report = report;
        }

        // build 为原有 Unity 构建选项，output 为归档根，baseline 为热更母包路径。返回原生流水线结果。
        internal static BuildResult Build(BuiltinBuildParameters build, string output, string baseline)
        {
            string release = Environment.GetEnvironmentVariable("ASTRAL_BUNDLE_REFERENCE");
            string report = Environment.GetEnvironmentVariable("ASTRAL_BUNDLE_REPORT");
            if (string.IsNullOrEmpty(release) != string.IsNullOrEmpty(report))
                throw new InvalidDataException("An incomplete bundle reference cannot be used.");
            if (string.IsNullOrEmpty(release) && !string.IsNullOrEmpty(baseline) && !File.Exists(Path.Combine(baseline, ReceiptName)))
                return new BuiltinBuildPipeline().Run(build, false);
            var alignment = new BundleAlignment(output, baseline, release, report);
            var tasks = new List<IBuildTask>
            {
                new TaskPrepare_BBP(), new TaskGetBuildMap_BBP(), new TaskBuilding_BBP(),
                new TaskVerifyBuildResult_BBP(), new TaskEncryption_BBP(), alignment,
                new TaskCreateManifest_BBP(), new TaskCreateReport_BBP(), new TaskCreatePackage_BBP(),
                new TaskCopyBuildinFiles_BBP(), new TaskCreateCatalog_BBP()
            };
            var result = new AssetBundleBuilder().Run(build, tasks, false);
            if (result.Success) alignment.Save(result.OutputPackageDirectory);
            return result;
        }

        // context 包含 Unity 输出缓存与分包依赖图。先复用母包中已核验的布局，再处理新资源。无返回值。
        void IBuildTask.Run(BuildContext context)
        {
            var args = context.GetContextObject<BuildParametersContext>();
            string pipeline = Path.GetFullPath(args.GetPipelineOutputDirectory());
            var bundles = context.GetContextObject<BuildMapContext>().Collection.Where(x => !x.Encrypted)
                .ToDictionary(x => x.BundleName, StringComparer.Ordinal);
            if (!string.IsNullOrEmpty(baseline) && File.Exists(Path.Combine(baseline, ReceiptName)))
                ReuseBaseline(baseline, pipeline, bundles);
            if (!string.IsNullOrEmpty(release))
            {
                var job = new Job
                {
                    pipeline = pipeline, release = release, report = report,
                    platform = args.Parameters.BuildTarget.ToString(),
                    version = long.Parse(args.Parameters.PackageVersion.Substring("foundation-".Length),
                        System.Globalization.CultureInfo.InvariantCulture),
                    bundles = bundles.Values.Where(x => !aligned.ContainsKey(x.BundleName) &&
                        new FileInfo(Path.Combine(pipeline, x.BundleName)).Length >= 192 * 1024)
                        .OrderBy(x => x.BundleName, StringComparer.Ordinal)
                        .Select(x => new Input {name = x.BundleName, assets = x.GetBundleContents().Select(a => a.AssetPath).ToArray()})
                        .ToArray()
                };
                if (job.bundles.Length > 0) Align(job, bundles);
            }
            UpdateBundleInfo(context);
            Debug.Log($"ASTRAL_ALIGNED_BUNDLES {aligned.Count} reused={aligned.Values.Sum(x => x.reused)}");
        }

        // root 为本次热更对应的母包，pipeline 为 Unity 缓存，bundles 为当前分包表。只接受原生摘要相同的文件。
        private void ReuseBaseline(string root, string pipeline, Dictionary<string,BuildBundleInfo> bundles)
        {
            var prior = JsonUtility.FromJson<Receipt>(File.ReadAllText(Path.Combine(root, ReceiptName)));
            if (!Regex.IsMatch(prior.folder ?? "", @"\Abundles/(StandaloneWindows64|Android)/Foundation/foundation-[1-9][0-9]*\z"))
                throw new InvalidDataException("Invalid bundle layout archive.");
            foreach (var row in prior.bundles)
            {
                if (!bundles.ContainsKey(row.name) || HotUpdateBuildInputs.Hash(Path.Combine(pipeline, row.name)) != row.nativeHash)
                    continue;
                if (!Regex.IsMatch(row.fileName ?? "", @"\A[0-9a-f]{32}\.bundle\z"))
                    throw new InvalidDataException("Unsafe archived bundle name.");
                row.sourcePath = Path.Combine(root, prior.folder, row.fileName);
                aligned.Add(row.name, row);
            }
        }

        // job 给出两版分组与只读路径，bundles 是实际构建表。只使用仓库锁定的本机解释器及工具，超时即失败。
        private void Align(Job job, Dictionary<string,BuildBundleInfo> bundles)
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
            string tool = Path.Combine(repo, "Tools", "Content", "AlignBundles.py");
            string python = Path.Combine(repo, ".tools", "character-assets", "Scripts", "python.exe");
            string jobPath = Path.Combine(output, "BlockJob.json");
            if (!File.Exists(tool) || !File.Exists(python) ||
                !File.Exists(Path.Combine(Application.dataPath, "..", "PackageOwner.json")))
                throw new InvalidOperationException("Alignment requires the owned package workspace and character tools.");
            File.WriteAllText(jobPath, JsonUtility.ToJson(job));
            using (var process = Process.Start(new ProcessStartInfo
            {
                FileName = python, WorkingDirectory = repo, Arguments = $"-I -B \"{tool}\" \"{jobPath}\"",
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            }))
            {
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(1800000))
                {
                    if (!process.HasExited) process.Kill();
                    throw new TimeoutException("UnityFS alignment timed out.");
                }
                if (process.ExitCode != 0) throw new InvalidDataException("UnityFS alignment failed. " + stderr.GetAwaiter().GetResult());
                Debug.Log(stdout.GetAwaiter().GetResult());
            }
            string store = Path.GetFullPath(Path.Combine(output, "BlockStore"));
            var result = JsonUtility.FromJson<Receipt>(File.ReadAllText(Path.Combine(store, "Results.json")));
            foreach (var row in result.bundles)
            {
                if (!bundles.ContainsKey(row.name) || HotUpdateBuildInputs.Hash(Path.Combine(job.pipeline, row.name)) != row.nativeHash)
                    throw new InvalidDataException("Native bundle changed during alignment.");
                row.sourcePath = Path.Combine(store, row.name);
                aligned.Add(row.name, row);
            }
        }

        // bundleInfo 是当前原生分包，context 为流水线上下文。校验解压 CRC 和实际物理字节，返回 YooAsset 文件哈希。
        protected override string GetBundleFileHash(BuildBundleInfo bundleInfo, BuildContext context)
        {
            if (aligned.TryGetValue(bundleInfo.BundleName, out var row))
            {
                if (bundleInfo.PackageUnityCRC != row.crc || new FileInfo(row.sourcePath).Length != row.size ||
                    HotUpdateBuildInputs.Hash(row.sourcePath) != row.packedHash)
                    throw new InvalidDataException("Bundle CRC or file digest mismatch: " + row.name);
                bundleInfo.PackageSourceFilePath = row.sourcePath;
            }
            string hash = base.GetBundleFileHash(bundleInfo, context);
            if (row != null) row.fileName = hash + ".bundle";
            return hash;
        }

        // folder 指向已打包目录。保存可复验清单后仅清理本次独立临时文件，不更改任何原生缓存或上一版文件。
        private void Save(string folder)
        {
            var receipt = new Receipt
            {
                folder = Path.GetRelativePath(output, folder).Replace('\\','/'),
                bundles = aligned.Values.OrderBy(x => x.name, StringComparer.Ordinal).ToArray()
            };
            foreach (var row in receipt.bundles)
                if (HotUpdateBuildInputs.Hash(Path.Combine(folder, row.fileName)) != row.packedHash)
                    throw new InvalidDataException("Generated bundle differs from the approved layout: " + row.name);
            File.WriteAllText(Path.Combine(output, ReceiptName), JsonUtility.ToJson(receipt));
            string store = Path.GetFullPath(Path.Combine(output, "BlockStore"));
            foreach (var row in receipt.bundles)
                if (Path.GetDirectoryName(row.sourcePath) == store) File.Delete(row.sourcePath);
        }
    }
}
