using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace AstralOath.Shared.Updates
{
    public sealed class ReplayArchiveInfo
    {
        public string ArchiveId { get; }
        public string BaselineId { get; }
        public string PackageVersion { get; }
        public string DirectoryPath { get; }
        public const string PackageName="ReplayArchive";
        internal string ManifestHash {get;}
        internal string StorageRoot {get;}
        internal ReplayArchiveInfo(string id, string baselineId, string version, string directory, string manifestHash, string storageRoot)
        {
            ArchiveId = id;
            BaselineId = baselineId;
            PackageVersion = version;
            DirectoryPath = directory;
            ManifestHash = manifestHash;
            StorageRoot = storageRoot;
        }
    }

    public static class ReplayArchiveCheck
    {
        public const string IdentityFile="ReplayIdentity.json";
        public const int PresentationContract = 2;
        private const string CurrentPackage = "Foundation";
        private const int LegacyContract = 1;
        private static readonly Regex BuildId=new Regex(@"\A[a-f0-9]{32}\z",RegexOptions.CultureInvariant);
        private static readonly Regex Version=new Regex(@"\Afoundation-[1-9][0-9]{0,18}\z",RegexOptions.CultureInvariant);
        [DataContract]
        private sealed class Identity
        {
            [DataMember(IsRequired=true)] public string archiveId {get;set;}
            [DataMember(IsRequired=true)] public string baselineId {get;set;}
            [DataMember(IsRequired=true)] public string platform {get;set;}
            [DataMember(IsRequired=true)] public string architecture {get;set;}
            [DataMember(IsRequired=true)] public int presentationContract {get;set;}
            [DataMember(IsRequired=true)] public string packageVersion {get;set;}
            [DataMember(IsRequired=true)] public string presentationPackage {get;set;}
        }
        public static ReplayArchiveInfo Read(ContentUpdater updater,long releaseVersion,string archiveId,PlayerBaseline baseline,CancellationToken token)
        {
            RequireId(archiveId);if(updater==null||baseline==null)throw new ArgumentNullException();
            var release=updater.GetRelease(releaseVersion,token); // Revalidates RSA, paths, schema and every payload SHA; no pointer switch.
            return ReadHistoricalVerified(release, archiveId, baseline, token);
        }

        // Startup uses the current package identity, which must match the actual player baseline.
        public static ReplayArchiveInfo ReadVerified(ContentRelease release, string archiveId, PlayerBaseline baseline, CancellationToken token) =>
            ReadVerified(release, archiveId, baseline, token, requireCurrentMother: true);

        // Historical assets retain their signed source identity and use only the supported presentation contract.
        internal static ReplayArchiveInfo ReadHistoricalVerified(ContentRelease release, string archiveId, PlayerBaseline baseline, CancellationToken token) =>
            ReadVerified(release, archiveId, baseline, token, requireCurrentMother: false);

        // release 为已验签 ContentRelease，archiveId 为 string 表现编号，baseline 为 PlayerBaseline 母包身份，
        // token 为 CancellationToken，requireCurrentMother 为 bool 启动校验模式。返回 ReplayArchiveInfo，包含核对过的实际资源包路径。
        private static ReplayArchiveInfo ReadVerified(ContentRelease release, string archiveId, PlayerBaseline baseline, CancellationToken token,
            bool requireCurrentMother)
        {
            RequireId(archiveId);if(release==null||baseline==null)throw new ArgumentNullException();
            string manifestPath=Path.Combine(release.DirectoryPath,"../manifest.json");
            byte[] manifestBytes=ReadBytes(release.StorageRoot,manifestPath,1024*1024);
            if(string.IsNullOrEmpty(release.ManifestHash)||Digest(manifestBytes)!=release.ManifestHash)throw new InvalidDataException("Verified replay manifest changed.");
            ContentManifest manifest;using(var stream=new MemoryStream(manifestBytes))manifest=(ContentManifest)new DataContractJsonSerializer(typeof(ContentManifest)).ReadObject(stream);
            var identity=ParseIdentity(VerifiedFile(release,manifest,IdentityFile,4096));
            bool supportedPlatform = (identity.platform == "StandaloneWindows64" && identity.architecture == "x64") ||
                (identity.platform == "Android" && identity.architecture == "ARM64");
            // R82 原签名仍可作为当前安装使用。新契约只认证已启动的 Foundation，不能拿去挂载历史包。
            bool current = requireCurrentMother && identity.presentationContract == PresentationContract &&
                identity.presentationPackage == CurrentPackage;
            bool legacy = identity.presentationContract == LegacyContract && identity.presentationPackage == ReplayArchiveInfo.PackageName;
            if (identity.archiveId != archiveId || !BuildId.IsMatch(identity.baselineId ?? "") || !supportedPlatform ||
                identity.platform != baseline.platform || identity.architecture != baseline.architecture ||
                (!current && !legacy) ||
                !Version.IsMatch(identity.packageVersion ?? "") ||
                identity.packageVersion != "foundation-" + release.Version.ToString(CultureInfo.InvariantCulture))
                throw new InvalidDataException("Replay presentation identity or contract is incompatible.");
            if (requireCurrentMother && identity.baselineId != baseline.baselineId)
                throw new InvalidDataException("Current replay presentation does not match the player baseline.");
            string package = current ? CurrentPackage : ReplayArchiveInfo.PackageName;
            string root = Path.Combine(release.DirectoryPath, "yooasset", package);
            string version=Encoding.UTF8.GetString(VerifiedFile(release,manifest,"yooasset/"+package+"/"+package+".version",128)).Trim();
            if(version!=identity.packageVersion)throw new InvalidDataException("Replay package version differs from its signed identity.");
            token.ThrowIfCancellationRequested();
            return new ReplayArchiveInfo(archiveId, identity.baselineId, version, root, release.ManifestHash, release.StorageRoot);
        }
        public static void RequireId(string id)
        {if(!BuildId.IsMatch(id??""))throw new InvalidDataException("Invalid replay archive identity.");}

        // Only a lookup hint. Call Read before opening any asset; this never establishes trust.
        public static string ReadHint(ContentRelease release)
        {if(release==null)throw new ArgumentNullException(nameof(release));return ReadHint(release.StorageRoot,release.Version);}
        public static string ReadHint(string trustedStorageRoot,long releaseVersion)
        {
            if(releaseVersion<1)throw new ArgumentOutOfRangeException(nameof(releaseVersion));
            string file=Path.Combine(trustedStorageRoot,"releases",releaseVersion.ToString(CultureInfo.InvariantCulture),"files",IdentityFile);
            var identity=ParseIdentity(ReadBytes(trustedStorageRoot,file,4096));RequireId(identity.archiveId);return identity.archiveId;
        }
        // bytes 为已验签的 ZIP 身份文件字节，baselineId 为 string 预期母包编号。返回 bool 表示母包是否一致。
        internal static bool MatchesBaseline(byte[] bytes, string baselineId) =>
            !string.IsNullOrWhiteSpace(baselineId) && ParseIdentity(bytes).baselineId == baselineId;
        // bytes 已由 ZIP 签名和摘要验证。与本机 player 核对平台，version 属于来源清单，不要求与安装目标同版。
        // 只有旧调用方不提供平台时，才要求 baselineId 完全相同。返回值仅授权逐文件比对。
        internal static bool MatchesImport(byte[] bytes, PlayerBaseline player, string baselineId, long version)
        {
            if (player == null) return MatchesBaseline(bytes, baselineId);
            var marker = ParseIdentity(bytes);
            bool package = marker.presentationPackage == CurrentPackage && marker.presentationContract > 0 ||
                marker.presentationPackage == ReplayArchiveInfo.PackageName && marker.presentationContract == LegacyContract;
            return player.baselineId == baselineId && BuildId.IsMatch(baselineId ?? "") &&
                BuildId.IsMatch(marker.baselineId ?? "") && BuildId.IsMatch(marker.archiveId ?? "") &&
                !string.IsNullOrEmpty(player.platform) && !string.IsNullOrEmpty(player.architecture) &&
                marker.platform == player.platform && marker.architecture == player.architecture && package &&
                marker.packageVersion == "foundation-" + version.ToString(CultureInfo.InvariantCulture);
        }

        // bytes 已由旧清单签名覆盖。校验旧目录、平台、架构和发布编号，仅允许逐文件复用，不授权载入旧程序集。
        internal static bool MatchesPriorCache(byte[] bytes, PlayerBaseline player, string id, long version)
        {
            var marker = ParseIdentity(bytes);
            return BuildId.IsMatch(id) && marker.baselineId == id && marker.platform == player.platform &&
                marker.architecture == player.architecture && marker.presentationPackage == CurrentPackage &&
                marker.presentationContract == PresentationContract &&
                marker.packageVersion == "foundation-" + version.ToString(CultureInfo.InvariantCulture);
        }

        private static Identity ParseIdentity(byte[] bytes)
        {
            try{using(var stream=new MemoryStream(bytes))return (Identity)new DataContractJsonSerializer(typeof(Identity)).ReadObject(stream)??throw new InvalidDataException("Missing replay identity.");}
            catch(SerializationException error){throw new InvalidDataException("Malformed replay identity.",error);}
        }
        private static byte[] VerifiedFile(ContentRelease release,ContentManifest manifest,string path,int limit)
        {
            var entry=manifest.Files.SingleOrDefault(f=>f.Path==path)??throw new InvalidDataException("Unsigned replay metadata.");
            byte[] bytes=ReadBytes(release.StorageRoot,Path.Combine(release.DirectoryPath,path.Replace('/',Path.DirectorySeparatorChar)),limit);
            if(bytes.LongLength!=entry.Size||Digest(bytes)!=entry.Sha256)throw new InvalidDataException("Signed replay metadata changed.");return bytes;
        }
        internal static string Digest(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
        private static byte[] ReadBytes(string boundary,string path,int limit)
        {
            path=ContentPathGuard.Check(boundary,path);
            using(var stream=File.OpenRead(path))
            {
                if(stream.Length>limit)throw new InvalidDataException("Replay metadata is too large.");
                using(var copy=new MemoryStream()){stream.CopyTo(copy);return copy.ToArray();}
            }
        }
    }
}
