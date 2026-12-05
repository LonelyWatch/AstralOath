using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using System.Reflection;
using AstralOath.Editor;
using NUnit.Framework;
using UnityEditor;
using YooAsset;
using YooAsset.Editor;

namespace AstralOath.Client.Tests
{
    public sealed class ReplayBuildTests
    {
        [Test]
        public void OfflineArchiveParametersSatisfyTheRealYooValidatorWithoutEmbedding()
        {
            var type = typeof(ReplayArchiveBuild).GetNestedType("ArchiveBuildParams", BindingFlags.NonPublic);
            var parameters = (BuiltinBuildParameters)Activator.CreateInstance(type,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                new object[] { "0123456789abcdef0123456789abcdef", BuildTarget.StandaloneWindows64 }, null);
            parameters.BuildOutputRoot = Path.GetFullPath(".artifacts/replay-build-test");
            parameters.BuildPipeline = EBuildPipeline.BuiltinBuildPipeline.ToString();
            parameters.BuildBundleType = (int)EBuildBundleType.AssetBundle;
            parameters.BuildTarget = BuildTarget.StandaloneWindows64;
            parameters.PackageName = ReplayArchiveBuild.PackageName;
            parameters.PackageVersion = "foundation-59";
            parameters.BuildinFileCopyOption = EBuildinFileCopyOption.None;
            Assert.DoesNotThrow(parameters.CheckBuildParameters,
                "Yoo validates the built-in root even when no files are embedded.");
            Assert.That(Path.IsPathRooted(parameters.BuildinFileRoot), Is.True);
            Assert.That(parameters.BuildinFileRoot, Does.Contain(Path.Combine(".artifacts", "rb")));
            Assert.That(parameters.BuildinFileCopyOption, Is.EqualTo(EBuildinFileCopyOption.None));
        }

        [Test]
        public void ReplayCollectAndNativeBuildMapPreserveSourceBundleBoundariesAndAllAddresses()
        {
            var settings=AssetBundleCollectorSettingData.Setting;
            Assert.That(settings.Packages.Any(p=>p.PackageName==ReplayArchiveBuild.PackageName),Is.False);
            bool oldUnique=settings.UniqueBundleName;
            var extras=new List<AssetBundleCollectorGroup>();
            AssetBundleCollectorPackage archive=null;
            string fixture="Assets/__ReplayBundleContract_"+Guid.NewGuid().ToString("N");
            try
            {
                if(!settings.Packages.Single(p=>p.PackageName=="Foundation").Groups.Any(g=>g.GroupName=="BattleCharacterDependencies"))
                {
                    var method=typeof(HotUpdateBuilder).GetMethod("CreateBattleCharacterDependencies",BindingFlags.Static|BindingFlags.NonPublic);
                    Assert.That(method,Is.Not.Null);
                    var dependency=(AssetBundleCollectorGroup)method.Invoke(null,null);
                    settings.Packages.Single(p=>p.PackageName=="Foundation").Groups.Add(dependency);extras.Add(dependency);
                }
                var source=settings.BeginCollect("Foundation",true,false).CollectAssets;
                if(!source.Any(a=>a.Address=="code/manifest"))
                {
                    // An Editor test normally has no generated hot-code package. Only this
                    // required text asset uses a disposable real imported fixture; all
                    // battle assets/dependencies come from the production Foundation collector.
                    Directory.CreateDirectory(fixture);
                    string path=fixture+"/Manifest.json";
                    File.WriteAllText(path,"{}");
                    AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                    source.Add(new CollectAssetInfo(ECollectorType.MainAssetCollector,"hotupdate_manifest.bundle","code/manifest",new YooAsset.Editor.AssetInfo(path),new List<string>()));
                }
                var expected=source.Where(a=>ReplayArchiveBuild.IsReplayAddress(a.Address)||a.CollectorType==ECollectorType.DependAssetCollector).ToArray();
                var originalRoster=source.Where(a=>a.Address.StartsWith("battle/roster/",StringComparison.Ordinal)&&a.Address!="battle/roster/index").ToArray();
                Assert.That(originalRoster.Length,Is.GreaterThan(1),"The real roster must exercise multiple source bundles.");
                Assert.That(originalRoster.Select(a=>a.BundleName).Distinct().Count(),Is.EqualTo(originalRoster.Length));
                var create=typeof(ReplayArchiveBuild).GetMethod("CreatePackage",BindingFlags.Static|BindingFlags.NonPublic);
                Assert.That(create,Is.Not.Null);
                archive=(AssetBundleCollectorPackage)create.Invoke(null,new object[]{source});
                settings.Packages.Add(archive);settings.UniqueBundleName=true;
                var replay=settings.BeginCollect(ReplayArchiveBuild.PackageName,true,false).CollectAssets;
                Assert.That(replay.Select(a=>a.AssetInfo.AssetPath),Is.EquivalentTo(expected.Select(a=>a.AssetInfo.AssetPath)));
                Assert.That(replay.Where(a=>a.CollectorType==ECollectorType.MainAssetCollector).Select(a=>a.Address),
                    Is.EquivalentTo(expected.Where(a=>a.CollectorType==ECollectorType.MainAssetCollector).Select(a=>a.Address)));
                foreach(string address in new[]{"battle/online-scene","battle/online-transition","battle/replay-bar","code/manifest"})
                    Assert.That(replay.Count(a=>a.Address==address),Is.EqualTo(1));
                var replayRoster=replay.Where(a=>a.Address.StartsWith("battle/roster/",StringComparison.Ordinal)&&a.Address!="battle/roster/index").ToArray();
                Assert.That(replayRoster.Select(a=>a.BundleName).Distinct().Count(),Is.EqualTo(originalRoster.Length),
                    "Replay must not collapse independently streamed heroes into one native bundle.");
                var after=replay.ToDictionary(a=>a.AssetInfo.AssetPath,a=>a.BundleName,StringComparer.Ordinal);
                var groups=expected.GroupBy(a=>a.BundleName,StringComparer.Ordinal).ToArray();
                foreach(var group in groups)
                    Assert.That(group.Select(a=>after[a.AssetInfo.AssetPath]).Distinct().Count(),Is.EqualTo(1),"Source bundle split: "+group.Key);
                Assert.That(groups.Select(g=>after[g.First().AssetInfo.AssetPath]).Distinct().Count(),Is.EqualTo(groups.Length),"Different source bundles were merged.");
                var parameters=new BuiltinBuildParameters{BuildTarget=BuildTarget.StandaloneWindows64,PackageName=ReplayArchiveBuild.PackageName,
                    BuildPipeline=EBuildPipeline.BuiltinBuildPipeline.ToString(),BuildBundleType=(int)EBuildBundleType.AssetBundle,
                    EnableSharePackRule=false,SingleReferencedPackAlone=true};
                var map=new TaskGetBuildMap().CreateBuildMap(false,parameters);
                var native=map.GetPipelineBuilds(false);
                var rosterPaths=new HashSet<string>(replayRoster.Select(a=>a.AssetInfo.AssetPath),StringComparer.Ordinal);
                foreach(var hero in replayRoster)
                {
                    var bundle=native.Single(b=>b.assetBundleName==hero.BundleName);
                    Assert.That(bundle.assetNames,Does.Contain(hero.AssetInfo.AssetPath));
                    Assert.That(bundle.assetNames.Count(rosterPaths.Contains),Is.EqualTo(1));
                }
                TestContext.WriteLine("Replay actual source/collect/native-map: sourceRoster="+originalRoster.Length+
                    " replayRosterBundles="+replayRoster.Select(a=>a.BundleName).Distinct().Count()+
                    " directAddresses="+replay.Count(a=>a.CollectorType==ECollectorType.MainAssetCollector)+" nativeBundles="+native.Length);
            }
            finally
            {
                settings.UniqueBundleName=oldUnique;
                if(archive!=null)settings.Packages.Remove(archive);
                var foundation=settings.Packages.Single(p=>p.PackageName=="Foundation");
                foreach(var group in extras)foundation.Groups.Remove(group);
                var addresses=typeof(ReplayArchiveBuild).GetField("addresses",BindingFlags.Static|BindingFlags.NonPublic);
                ((Dictionary<string,string>)addresses.GetValue(null)).Clear();
                if(Directory.Exists(fixture))AssetDatabase.DeleteAsset(fixture);
            }
        }
    }
}
