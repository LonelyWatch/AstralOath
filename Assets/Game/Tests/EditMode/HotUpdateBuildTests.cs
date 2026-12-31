using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
using System;
using System.IO;
using AstralOath.Editor;
using dnlib.DotNet;
using dnlib.DotNet.Emit;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class HotUpdateBuildTests
    {
        // 无参数，返回 void。Android 主 Activity 必须允许系统分屏，分屏可见但失去焦点时保持更新。
        [Test]
        public void AndroidSupportsLiveSplitScreen()
        {
            Assert.That(UnityEditor.PlayerSettings.Android.resizableWindow, Is.True);
            Assert.That(UnityEditor.PlayerSettings.runInBackground, Is.True);
        }

        [Test]
        public void FreshBuildSettingsUseTheProjectsApplicationVersion()
        {
            var type=typeof(HotUpdateBuilder).Assembly.GetType("AstralOath.Editor.HotUpdateBuildSettings",true);
            var settings=Activator.CreateInstance(type,true);
            Assert.That(type.GetField("appVersion").GetValue(settings),Is.EqualTo(UnityEditor.PlayerSettings.bundleVersion));
        }

        [Test]
        public void SavingTheBuildWindowVersionAlsoUpdatesTheProjectVersion()
        {
            const string path="UserSettings/AstralOathBuild.json";
            byte[] prior=File.Exists(path)?File.ReadAllBytes(path):null;
            string projectVersion=UnityEditor.PlayerSettings.bundleVersion;
            try
            {
                var type=typeof(HotUpdateBuilder).Assembly.GetType("AstralOath.Editor.HotUpdateBuildSettings",true);
                var settings=Activator.CreateInstance(type,true);
                type.GetField("appVersion").SetValue(settings,"0.2.71");
                type.GetMethod("Save",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(settings,null);
                Assert.That(UnityEditor.PlayerSettings.bundleVersion,Is.EqualTo("0.2.71"));
            }
            finally
            {
                UnityEditor.PlayerSettings.bundleVersion=projectVersion;
                if(prior!=null)File.WriteAllBytes(path,prior);else File.Delete(path);
            }
        }

        [Test]
        public void SavedMachineSettingsCannotSilentlyPinAnOldApplicationVersion()
        {
            const string path="UserSettings/AstralOathBuild.json";
            byte[] prior=File.Exists(path)?File.ReadAllBytes(path):null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path,"{\"appVersion\":\"0.0.1\",\"contentVersion\":60}");
                var type=typeof(HotUpdateBuilder).Assembly.GetType("AstralOath.Editor.HotUpdateBuildSettings",true);
                var settings=type.GetMethod("LoadLocal",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).Invoke(null,null);
                Assert.That(type.GetField("appVersion").GetValue(settings),Is.EqualTo(UnityEditor.PlayerSettings.bundleVersion));
            }
            finally
            {
                if(prior!=null)File.WriteAllBytes(path,prior);else File.Delete(path);
            }
        }

        [TestCase("../parent")]
        [TestCase("..")]
        [TestCase("broken version")]
        [TestCase("NUL")]
        public void BuildIdentityCannotEscapeTheOutputDirectory(string identity)
        {
            Assert.That(HotUpdateBuildInputs.IsSafeId(identity), Is.False);
            Assert.That(HotUpdateBuildInputs.IsSafeId("win64-1.2.0"), Is.True);
        }

        [Test]
        public void RepeatedFullBuildsGenerateDistinctBaselineIdentities()
        {
            string first = HotUpdateBuildInputs.NewBaselineId();
            string second = HotUpdateBuildInputs.NewBaselineId();
            Assert.That(Guid.TryParseExact(first, "N", out _), Is.True);
            Assert.That(second, Is.Not.EqualTo(first));
        }

        [Test]
        public void WindowsPathBudgetIncludesTheYooAssetCacheBundle()
        {
            Assert.That(HotUpdateBuildInputs.FitsWindowsPathBudget(new string('x', 195), 64), Is.True);
            Assert.That(HotUpdateBuildInputs.FitsWindowsPathBudget(new string('x', 196), 64), Is.False);
        }

        [Test]
        public void ADirectoryWithoutCompletionRecordCannotBeUsedAsBaseline()
        {
            Assert.That(HotUpdateBuildInputs.HasCompletedBaseline(Application.temporaryCachePath), Is.False);
        }

        [TestCase("Android", "ARM64", "Android-ETC2", "Android", "Android-ASTC")]
        [TestCase("Android", "ARM64", "Android-ETC2", "StandaloneWindows64", "Win64")]
        [TestCase("StandaloneWindows64", "ARM64", "Win64", "StandaloneWindows64", "Win64")]
        public void AotBaselineCannotBeReusedForAnIncompatibleTarget(string platform, string architecture,
            string variant, string target, string targetVariant)
        {
            Assert.That(HotUpdateBuildInputs.SupportsTarget(platform, architecture, variant, target, targetVariant), Is.False);
            Assert.That(HotUpdateBuildInputs.SupportsTarget("Android", "ARM64", "Android-ASTC", "Android", "Android-ASTC"), Is.True);
        }

        [Test]
        public void AddressedScriptableObjectsCanUseAssembliesRegisteredByTheSelectedPlayer()
        {
            const string registry = "{\"names\":[\"AstralOath.Client.Home.dll\",\"AstralOath.Client.Arena.dll\"]}";
            Assert.DoesNotThrow(() => HotUpdateBuildInputs.RequireRegisteredScriptAssemblies(registry, new[]
            {
                ("summon/presentation", "Assets/Example.asset", "AstralOath.Client.Home"),
                ("arena/draft-art", "Assets/Draft.asset", "AstralOath.Client.Arena"),
            }));
        }

        [Test]
        public void AddressedScriptableObjectRejectsAnAssemblyMissingFromTheSelectedPlayer()
        {
            const string registry = "{\"names\":[\"AstralOath.Client.Home.dll\"]}";
            var failure = Assert.Throws<UnityEditor.Build.BuildFailedException>(() =>
                HotUpdateBuildInputs.RequireRegisteredScriptAssemblies(registry, new[]
                {
                    ("summon/presentation", "Assets/Example.asset", "AstralOath.Client.Summon"),
                }));
            StringAssert.Contains("summon/presentation", failure.Message);
            StringAssert.Contains("Assets/Example.asset", failure.Message);
            StringAssert.Contains("AstralOath.Client.Summon.dll", failure.Message);
        }

        [TestCase(1)]
        [TestCase(23)]
        public void GenericMetadataAnalysisMustResolveTheArchiveAndReachAFixedPoint(int chainLength)
        {
            string root = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            string aot = Directory.CreateDirectory(Path.Combine(root, "aot")).FullName;
            string hot = Directory.CreateDirectory(Path.Combine(root, "hot")).FullName;
            try
            {
                File.Copy(typeof(object).Assembly.Location, Path.Combine(aot, "mscorlib.dll"));
                using var archived = NewFixtureModule("ArchiveProbe");
                var api = AddFixtureType(archived, "Api");
                MethodDefUser generic = null;
                for (int i = chainLength - 1; i >= 0; i--)
                {
                    var previous = generic;
                    generic = AddFixtureMethod(api, "Identity" + i,
                        MethodSig.CreateStaticGeneric(1, new GenericMVar(0), new GenericMVar(0)));
                    generic.GenericParameters.Add(new GenericParamUser(0, GenericParamAttributes.NonVariant, "T"));
                    generic.Body.Instructions.Add(Instruction.Create(OpCodes.Ldarg_0));
                    if (previous != null)
                    {
                        var next = new MethodSpecUser(previous, new GenericInstMethodSig(new GenericMVar(0)));
                        generic.Body.Instructions.Add(Instruction.Create(OpCodes.Call, next));
                    }
                    generic.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
                }
                archived.Write(Path.Combine(aot, "ArchiveProbe.dll"));

                using var candidate = NewFixtureModule("HotProbe");
                var archiveRef = new AssemblyRefUser("ArchiveProbe", new Version(1, 0, 0, 0));
                var apiRef = new TypeRefUser(candidate, "Fixture", "Api", archiveRef);
                var identity = new MemberRefUser(candidate, generic.Name, generic.MethodSig, apiRef);
                var specialized = new MethodSpecUser(identity, new GenericInstMethodSig(candidate.CorLibTypes.Int32));
                var caller = AddFixtureMethod(AddFixtureType(candidate, "Consumer"), "Call",
                    MethodSig.CreateStatic(candidate.CorLibTypes.Int32));
                caller.Body.Instructions.Add(Instruction.Create(OpCodes.Ldc_I4_1));
                caller.Body.Instructions.Add(Instruction.Create(OpCodes.Call, specialized));
                caller.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
                candidate.Write(Path.Combine(hot, "HotProbe.dll"));

                if (chainLength > 20)
                {
                    Assert.Throws<InvalidDataException>(() => HotUpdateAotMetadata.GetRequiredNames(hot,
                        new[] { "HotProbe" }, aot, new[] { "mscorlib", "ArchiveProbe" }, new[] { "mscorlib" }));
                    return;
                }

                var metadata = HotUpdateAotMetadata.GetRequiredNames(hot, new[] { "HotProbe" }, aot,
                    new[] { "mscorlib", "ArchiveProbe" }, new[] { "mscorlib" });
                Assert.That(metadata, Is.EqualTo(new[] { "ArchiveProbe", "mscorlib" }));
                Assert.Throws<FileNotFoundException>(() => HotUpdateAotMetadata.GetRequiredNames(hot,
                    new[] { "HotProbe" }, aot, new[] { "mscorlib" }, new[] { "mscorlib" }));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AotConstructorsMustExistOnTheDeclaringType(bool keepDerivedConstructor)
        {
            string root = Path.GetFullPath(Path.Combine("Temp", "ConstructorProbe", Guid.NewGuid().ToString("N")));
            string aot = Directory.CreateDirectory(Path.Combine(root, "aot")).FullName;
            string hot = Directory.CreateDirectory(Path.Combine(root, "hot")).FullName;
            try
            {
                File.Copy(typeof(object).Assembly.Location, Path.Combine(aot, "mscorlib.dll"));
                using var archived = NewFixtureModule("ArchiveProbe");
                var parent = AddFixtureType(archived, "Base");
                var child = AddFixtureType(archived, "Derived");
                child.BaseType = parent;
                var signature = MethodSig.CreateInstance(archived.CorLibTypes.Void, archived.CorLibTypes.String);
                void AddConstructor(TypeDef type)
                {
                    var ctor = AddFixtureMethod(type, ".ctor", signature);
                    ctor.Attributes = MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName;
                    ctor.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
                }
                AddConstructor(parent);
                if (keepDerivedConstructor) AddConstructor(child);
                archived.Write(Path.Combine(aot, "ArchiveProbe.dll"));

                using var candidate = NewFixtureModule("HotProbe");
                var archiveRef = new AssemblyRefUser("ArchiveProbe", new Version(1, 0, 0, 0));
                var childRef = new TypeRefUser(candidate, "Fixture", "Derived", archiveRef);
                var member = new MemberRefUser(candidate, ".ctor",
                    MethodSig.CreateInstance(candidate.CorLibTypes.Void, candidate.CorLibTypes.String), childRef);
                var call = AddFixtureMethod(AddFixtureType(candidate, "Consumer"), "Create",
                    MethodSig.CreateStatic(candidate.CorLibTypes.Object));
                call.Body.Instructions.Add(Instruction.Create(OpCodes.Ldstr, "application/x-ndjson"));
                call.Body.Instructions.Add(Instruction.Create(OpCodes.Newobj, member));
                call.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
                candidate.Write(Path.Combine(hot, "HotProbe.dll"));

                void Check() => HotUpdateAotMetadata.GetRequiredNames(hot, new[] { "HotProbe" }, aot,
                    new[] { "mscorlib", "ArchiveProbe" }, new[] { "mscorlib" });
                if (keepDerivedConstructor) Assert.DoesNotThrow(Check);
                else StringAssert.Contains("Fixture.Derived::.ctor", Assert.Throws<InvalidDataException>(Check).Message);
            }
            finally { Directory.Delete(root, true); }
        }

        private static ModuleDefUser NewFixtureModule(string name)
        {
            var module = new ModuleDefUser(name + ".dll") { Kind = ModuleKind.Dll };
            new AssemblyDefUser(name, new Version(1, 0, 0, 0)).Modules.Add(module);
            return module;
        }

        private static TypeDefUser AddFixtureType(ModuleDef module, string name)
        {
            var type = new TypeDefUser("Fixture", name, module.CorLibTypes.Object.TypeDefOrRef)
            {
                Attributes = TypeAttributes.Public
            };
            module.Types.Add(type);
            return type;
        }

        private static MethodDefUser AddFixtureMethod(TypeDef type, string name, MethodSig signature)
        {
            var method = new MethodDefUser(name, signature, MethodImplAttributes.IL, MethodAttributes.Public | MethodAttributes.Static)
            {
                Body = new CilBody()
            };
            type.Methods.Add(method);
            return method;
        }

        [Test]
        public void ModifiedAotBytesFailVerification()
        {
            string file = Path.GetTempFileName();
            try
            {
                const string hash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
                File.WriteAllText(file, "abc");
                Assert.That(HotUpdateBuildInputs.HasMatchingHash(file, hash), Is.True);
                File.WriteAllText(file, "abd");
                Assert.That(HotUpdateBuildInputs.HasMatchingHash(file, hash), Is.False);
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}
