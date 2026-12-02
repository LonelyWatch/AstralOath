using System;
using System.IO;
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
    }
}
