using System;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Editor;
using dnlib.DotNet;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class LoadingAssemblyTests
    {
        [Test]
        public void SharedLoadingHintIsAvailableToAotCallers()
        {
            var stable=typeof(GameButton).Assembly;
            Assert.That(stable.GetName().Name,Is.EqualTo("AstralOath.Client.Common"));
            Assert.That(typeof(DelayedLoadingHint).Assembly,Is.SameAs(stable),
                "The shared loading helper must resolve for AOT callers without a hot UI dependency.");
        }

        [Test]
        public void ReleaseHotScriptsCompileWithoutDevelopmentOnlyAudioAccess()
        {
            string output=Path.GetFullPath(".artifacts/ReleaseCompile/"+Guid.NewGuid().ToString("N"));
            Debug.Log("ASTRAL_RELEASE_SCRIPT_CHECK "+output);
            var compile=typeof(HotUpdateBuilder).GetMethod("CompileHotAssemblies",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.That(compile,Is.Not.Null);
            compile.Invoke(null,new object[]{output,BuildTarget.StandaloneWindows64,false});

            var config=JsonUtility.FromJson<ReleaseAssemblies>(File.ReadAllText("Config/HotUpdate/Assemblies.json"));
            foreach(string assembly in config.assemblies)
                Assert.That(File.Exists(Path.Combine(output,assembly+".dll")),Is.True,"Missing release assembly: "+assembly);
            using var bootstrap=ModuleDefMD.Load(Path.Combine(output,"AstralOath.Client.Bootstrap.dll"));
            var audio=bootstrap.GetTypes().Single(type=>type.FullName=="AstralOath.Client.Bootstrap.FmodCharacterAudioService");
            Assert.That(audio.Properties.Any(property=>property.Name=="CapturePerformanceDiagnostics"),Is.False,
                "Release compilation must not retain development audio diagnostics to satisfy a hot caller.");
        }

        [Serializable] private sealed class ReleaseAssemblies { public string[] assemblies; }
    }
}
