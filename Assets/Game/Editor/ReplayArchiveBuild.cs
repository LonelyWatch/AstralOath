using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using YooAsset;
using YooAsset.Editor;

namespace AstralOath.Editor
{
    public static class ReplayArchiveBuild
    {
        public const string PackageName="ReplayArchive";
        private static readonly Dictionary<string,string> addresses=new Dictionary<string,string>(StringComparer.Ordinal);
        public static bool IsReplayAddress(string address)=>address!=null&&(address.StartsWith("battle/",StringComparison.Ordinal)||address=="code/manifest"||address=="common/source-text-variants");
        internal static string Address(string path)=>addresses.TryGetValue(path,out var address)?address:
            addresses.TryGetValue(AssetNamePaths.Original(path),out address)?address:throw new BuildFailedException("Unknown replay address: "+path);

        internal static string Build(string bundleRoot,BuildTarget target,string version,string output,string baselineId)
        {
            var settings=AssetBundleCollectorSettingData.Setting;
            if(settings.Packages.Any(p=>p.PackageName==PackageName))throw new BuildFailedException("Replay archive package already has an owner.");
            var archive=CreatePackage(settings.BeginCollect("Foundation",true,false).CollectAssets);
            bool unique=settings.UniqueBundleName;settings.Packages.Add(archive);settings.UniqueBundleName=true;
            try
            {
                var build=new ArchiveBuildParams(baselineId,target){BuildOutputRoot=bundleRoot,BuildPipeline=EBuildPipeline.BuiltinBuildPipeline.ToString(),
                    BuildBundleType=(int)EBuildBundleType.AssetBundle,BuildTarget=target,PackageName=PackageName,PackageVersion=version,
                    CompressOption=ECompressOption.LZ4,BuildinFileCopyOption=EBuildinFileCopyOption.None,VerifyBuildingResult=true,IgnoreTypeTreeChanges=false};
                var result=new BuiltinBuildPipeline().Run(build,false);if(!result.Success)throw new BuildFailedException(result.ErrorInfo);
                HotUpdateBuilder.ArchivePackageSources(result.OutputPackageDirectory,version,Path.Combine(output,"sources"),PackageName,"ReplaySources.json");
                return Path.GetRelativePath(output,result.OutputPackageDirectory).Replace('\\','/');
            }
            finally{settings.UniqueBundleName=unique;settings.Packages.Remove(archive);addresses.Clear();}
        }
        internal static AssetBundleCollectorPackage CreatePackage(IEnumerable<CollectAssetInfo> source)
        {
            var chosen=source.Where(a=>IsReplayAddress(a.Address)||a.CollectorType==ECollectorType.DependAssetCollector).ToArray();
            foreach(string required in new[]{"battle/online-scene","battle/online-transition","battle/replay-bar","code/manifest"})
                if(!chosen.Any(a=>a.Address==required))throw new BuildFailedException("Replay archive is missing "+required);
            var archive=new AssetBundleCollectorPackage{PackageName=PackageName,EnableAddressable=true,IncludeAssetGUID=true,AutoCollectShaders=true};
            var group=new AssetBundleCollectorGroup{GroupName="BattleArchive"};archive.Groups.Add(group);
            foreach(var item in chosen)
            {
                string path=item.AssetInfo.AssetPath;
                if(item.CollectorType!=ECollectorType.DependAssetCollector)
                {addresses[path]=item.Address;addresses[AssetNamePaths.Original(path)]=item.Address;}
                group.Collectors.Add(new AssetBundleCollector{CollectPath=path,CollectorGUID=AssetDatabase.AssetPathToGUID(path),
                    CollectorType=item.CollectorType,AddressRuleName=item.CollectorType==ECollectorType.DependAssetCollector?nameof(AddressByFileName):nameof(ReplayAddressRule),PackRuleName=nameof(ReplayBundleRule),UserData=item.BundleName});
            }
            return archive;
        }
        private sealed class ArchiveBuildParams:BuiltinBuildParameters
        {
            private readonly string directory;
            internal ArchiveBuildParams(string baselineId,BuildTarget target)
            {
                string variant=target==BuildTarget.StandaloneWindows64?"Win64":EditorUserBuildSettings.androidBuildSubtarget.ToString();
                directory=Path.GetFullPath(Path.Combine(".artifacts","rb",variant,baselineId,"OutputCache"));
                if(!HotUpdateBuildInputs.FitsWindowsPathBudget(directory+Path.DirectorySeparatorChar,96))throw new BuildFailedException("Replay archive build cache exceeds the supported path budget.");
                // Yoo validates this root even with CopyOption.None. Keep its unused
                // destination inside the owned build cache, away from StreamingAssets.
                BuildinFileRoot=Path.Combine(directory,"Embedded");
            }
            public override string GetPipelineOutputDirectory()=>directory;
        }
    }
    public sealed class ReplayBundleRule:IPackRule
    {
        public PackRuleResult GetPackRuleResult(PackRuleData data)
        {
            string bundle=data.UserData;
            string suffix="."+DefaultPackRule.AssetBundleFileExtension;
            if(string.IsNullOrEmpty(bundle)||!bundle.EndsWith(suffix,StringComparison.Ordinal)||bundle.Length==suffix.Length)
                throw new BuildFailedException("Replay source bundle name is missing or invalid.");
            return new PackRuleResult(bundle.Substring(0,bundle.Length-suffix.Length),DefaultPackRule.AssetBundleFileExtension);
        }
    }
    public sealed class ReplayAddressRule:IAddressRule
    {
        public string GetAssetAddress(AddressRuleData data)=>ReplayArchiveBuild.Address(data.AssetPath);
    }
}
