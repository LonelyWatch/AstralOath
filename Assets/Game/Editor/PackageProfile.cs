using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
namespace AstralOath.Editor
{
    [Serializable]
    public sealed class PackageProfile
    {
        [Serializable]
        public sealed class TargetSettings
        {
            public string ProjectName = "", BaselinePath = "", ManifestUrl = "", SignatureUrl = "";
        }
        public string Unity = "", AppVersion = "", SigningKey = "", ContentPublicKey = "", OutputRoot = "", ReleaseRoot = "";
        public long ContentVersion;
        public int AndroidVersionCode;
        public bool Development, DevelopmentHttp;
        public string GameApiUrl = "";
        public string UiPlatform = "Windows", UiKind = "Full", UiTexture = "Etc2";
        public string AndroidKeystore = "", AndroidAlias = "";
        public TargetSettings Windows = new TargetSettings(), AndroidAstc = new TargetSettings(), AndroidEtc2 = new TargetSettings();
        [NonSerialized] JObject loaded;
        public static PackageProfile Load(string root, string editorPath)
        {
            string local = Path.Combine(root, "UserSettings/PackageLocal.json");
            var document = JObject.Parse(File.ReadAllText(File.Exists(local) ? local : Path.Combine(root, "Tools/Content/PackageExample.json")));
            var profile = document.ToObject<PackageProfile>();
            if (profile == null) throw new InvalidDataException("打包配置必须是 JSON 对象。");
            profile.loaded = document;
            if (!string.IsNullOrWhiteSpace(editorPath)) profile.Unity = editorPath;
            if (string.IsNullOrEmpty(profile.UiPlatform)) profile.UiPlatform = "Windows";
            if (string.IsNullOrEmpty(profile.UiKind)) profile.UiKind = "Full";
            if (string.IsNullOrEmpty(profile.UiTexture)) profile.UiTexture = "Etc2";
            return profile;
        }
        public TargetSettings Target(string platform, string texture) => platform == "Android" ? texture == "Astc" ? AndroidAstc : AndroidEtc2 : Windows;
        public void Save(string root)
        {
            string path = Path.Combine(root, "UserSettings/PackageLocal.json");
            var document = File.Exists(path) ? JObject.Parse(File.ReadAllText(path)) : loaded == null ? new JObject() : (JObject)loaded.DeepClone();
            document.Merge(JObject.FromObject(this), new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace, MergeNullValueHandling = MergeNullValueHandling.Merge });
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = Path.Combine(Path.GetDirectoryName(path), "Package" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) writer.Write(document.ToString(Formatting.Indented));
                Publish(temporary, path);
                loaded = document;
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        static void Publish(string source, string destination, Action<string, string> replace = null)
        {
            source = Path.GetFullPath(source); destination = Path.GetFullPath(destination);
            if (!File.Exists(destination)) { File.Move(source, destination); return; }
            if (source.Equals(destination, StringComparison.OrdinalIgnoreCase) || !Path.GetDirectoryName(source).Equals(Path.GetDirectoryName(destination), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("配置发布必须使用同目录的独立临时文件。");
            string sourceIdentity = Identity(source), destinationIdentity = Identity(destination);
            var elapsed = Stopwatch.StartNew();
            while (true)
            {
                try { if (replace == null) File.Replace(source, destination, null); else replace(source, destination); return; }
                catch (IOException error) when (Environment.OSVersion.Platform == PlatformID.Win32NT && (error.HResult == 1175 || error.HResult == unchecked((int)0x80070497)))
                {
                    RequireIdentity(source, sourceIdentity); RequireIdentity(destination, destinationIdentity);
                    double remaining = 1000 - elapsed.Elapsed.TotalMilliseconds; if (remaining <= 0) throw;
                    Thread.Sleep((int)Math.Ceiling(Math.Min(100, remaining)));
                    RequireIdentity(source, sourceIdentity); RequireIdentity(destination, destinationIdentity);
                    if (elapsed.Elapsed.TotalMilliseconds >= 1000) throw;
                }
            }
        }
        static string Identity(string path) {
            for (string cursor = path; !string.IsNullOrEmpty(cursor); cursor = Path.GetDirectoryName(cursor))
                if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("配置发布路径不能经过链接。");
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > 1024 * 1024) throw new InvalidDataException("配置发布文件不能超过 1 MiB。");
                var bytes = new byte[(int)stream.Length]; int offset = 0, read;
                while (offset < bytes.Length && (read = stream.Read(bytes, offset, bytes.Length - offset)) > 0) offset += read;
                if (offset != bytes.Length || stream.ReadByte() != -1) throw new InvalidDataException("读取配置发布身份时文件发生变化。");
                using (var hash = SHA256.Create()) return bytes.Length + ":" + Convert.ToBase64String(hash.ComputeHash(bytes));
            }
        }
        static void RequireIdentity(string path, string expected) {
            try { if (Identity(path) != expected) throw new InvalidDataException("配置文件已被其他写入修改，停止原子发布。"); }
            catch (IOException error) { throw new InvalidDataException("配置发布已失去原文件，停止保存。", error); }
        }
        static string Resolve(string root, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("请填写完整路径。");
            string full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(root, path));
            foreach (char c in full) if (c < 32 || c > 126) throw new InvalidDataException("物理路径必须只使用 ASCII 字符。");
            return full;
        }
        static bool Child(string path, string parent) => path.StartsWith(parent.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        // 校验并规范打包地址。value 是输入，development 指开发包，developmentHttp 表示允许开发回环 HTTP，
        // gameApi 为 true 时只接受服务根地址。返回 string，成功为规范地址，失败为 null。
        internal static string BuildEndpoint(string value, bool development, bool developmentHttp, bool gameApi)
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !uri.IsWellFormedOriginalString() ||
                uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
                (gameApi && uri.AbsolutePath != "/")) return null;
            if (uri.Scheme != Uri.UriSchemeHttps &&
                !(development && developmentHttp && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) return null;
            string host = uri.IdnHost.TrimEnd('.');
            if (!development && (uri.IsLoopback || host.Length == 0 || host == "0.0.0.0" || host == "::" ||
                host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                host.Equals("invalid", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase)))
                return null;
            return gameApi ? uri.GetLeftPart(UriPartial.Authority) : uri.AbsoluteUri;
        }
        public string Validate(string root, string platform, string kind, string texture)
        {
            try
            {
                if (platform != "Windows" && platform != "Android" && platform != "Both" || kind != "Hot" && kind != "Full" || texture != "Astc" && texture != "Etc2") return "请选择有效的平台、打包类型和 Android 纹理。";
                if (string.IsNullOrWhiteSpace(Unity) || !File.Exists(Resolve(root, Unity))) return "请选择存在的 Unity 编辑器。";
                if (!Version.TryParse(AppVersion, out _)) return "请填写有效的应用版本，例如 0.2.3。";
                if (ContentVersion < 1 || ContentVersion == long.MaxValue) return "资源版本必须是可继续递增的正整数。";
                if (AndroidVersionCode < 1) return "Android versionCode 必须是正整数。";
                if (DevelopmentHttp && !Development) return "使用开发 HTTP 前，请先启用开发构建。";
                if (!Development && BuildEndpoint(GameApiUrl, false, false, true) == null)
                    return "正式构建需要游戏 API 的 HTTPS 根地址，不能使用回环、未指定或占位主机，不能带路径、账号、查询或片段。";
                if (string.IsNullOrWhiteSpace(SigningKey) || !File.Exists(Resolve(root, SigningKey))) return "请选择存在的内容签名私钥文件。";
                if (string.IsNullOrWhiteSpace(ContentPublicKey) || !File.Exists(Resolve(root, ContentPublicKey))) return "请选择存在的客户端公钥 JSON 文件。";
                string artifacts = Path.GetFullPath(Path.Combine(root, ".artifacts"));
                string output = Resolve(root, OutputRoot), release = Resolve(root, ReleaseRoot);
                if (!Child(output, artifacts) || !Child(release, artifacts)) return "构建和签名输出必须位于本工程 .artifacts 内。";
                if (output.Equals(release, StringComparison.OrdinalIgnoreCase) || Child(output, release) || Child(release, output)) return "构建输出和签名输出必须使用独立目录。";
                var targets = platform == "Both" ? new[] { Windows, Target("Android", texture) } : new[] { Target(platform, texture) };
                var mirrors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var target in targets)
                {
                    if (target == null || target.ProjectName == null || !Regex.IsMatch(target.ProjectName, "^Unity[A-Za-z0-9]{1,15}$")) return "每个平台请填写最多 20 个 ASCII 字母数字组成的 Unity 工程名。";
                    if (!mirrors.Add(target.ProjectName)) return "双端必须使用独立的 Unity 工程目录。";
                    if (kind == "Full")
                    {
                        if (BuildEndpoint(target.ManifestUrl, Development, DevelopmentHttp, false) == null ||
                            BuildEndpoint(target.SignatureUrl, Development, DevelopmentHttp, false) == null)
                            return "内容地址需要 HTTPS，不能含账号、查询或片段。正式包不接受本机、未指定或占位主机。开发包可显式启用本机 HTTP。";
                    }
                    else
                    {
                        if (string.IsNullOrWhiteSpace(target.BaselinePath)) return "请先选择完整母包；没有母包时请构建强更包。";
                        string baseline = Resolve(root, target.BaselinePath);
                        foreach (string file in new[] { "baseline.complete.json", "player-baseline.json", "package.complete.json", "PlayerInputs.json", "PlayerTrust.json" })
                            if (!File.Exists(Path.Combine(baseline, file))) return "母包不完整，缺少 " + file + "，请先构建强更包。";
                        if (!Directory.Exists(Path.Combine(baseline, "stripped-aot"))) return "母包缺少完整 AOT 归档，请先构建强更包。";
                    }
                }
                if (platform != "Windows" && kind == "Full" && !string.IsNullOrWhiteSpace(AndroidKeystore) && !File.Exists(Resolve(root, AndroidKeystore))) return "请选择存在的 Android 签名密钥库文件。";
                return null;
            }
            catch (Exception exception) when (exception is InvalidDataException || exception is ArgumentException || exception is IOException || exception is UnauthorizedAccessException || exception is NotSupportedException)
            { return "打包配置无效：" + exception.Message; }
        }
    }
}
