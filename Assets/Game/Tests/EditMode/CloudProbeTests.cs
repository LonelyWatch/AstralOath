using System;
using System.IO;
using System.Reflection;
using AstralOath.Client.FoundationDemo;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    [Explicit("Requires the captured actual two-client cloud receipt in the local D drive artifacts.")]
    public sealed class CloudProbeTests
    {
        private static Type Probe => typeof(FoundationEntry).Assembly.GetType("AstralOath.Client.FoundationDemo.CloudReplayProbe");
        private static string Source => Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/Dec9Replay/Live"));

        [Test]
        public void ColdProbeReusesTheBootPinnedDiskBudget()
        {
            string requested = Path.Combine(Source, "../ProbeBudget", Guid.NewGuid().ToString("N"), "ReplayCache");
            string observed = null;
            var provider = new BudgetProvider { remote = new BudgetFetch { availableBytes = path =>
            {
                Assert.That(Directory.Exists(path), Is.True, "The Windows disk-space API needs an existing directory.");
                observed = path;
                return 17L * 1024 * 1024 * 1024;
            } } };
            var method = Probe.GetMethod("ReadAvailableSpace", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, "Native acceptance must reuse the known Windows implementation, not DriveInfo.");
            Assert.That((long)method.Invoke(null, new object[] { provider, requested }), Is.EqualTo(17L * 1024 * 1024 * 1024));
            Assert.That(observed, Is.Not.Null);
            Assert.That(Directory.Exists(requested), Is.False, "Budget checks cannot create a fake warm cache.");
        }

        private sealed class BudgetProvider { public object remote; }
        private sealed class BudgetFetch { public Func<string, long> availableBytes; }

        [Test]
        public void ActualTwoHttpClientsCanSupplyTheTokenFreeNativeProbe()
        {
            Assert.That(Probe,Is.Not.Null,"A native historical replay must not require the old authenticated account/relay probe.");
            var input=Read(Source);
            Assert.That((string)input["archive"],Is.EqualTo("18088aefe2db47279f8e60bfa281d41d"));
            Assert.That((int)input["frameCount"],Is.EqualTo(4));
            Assert.That((string)input["detailSha"],Is.EqualTo("a089c6739b07d55b18d281d6e2ac390ce26441fd5de1949b047b4378d1706b66"));
        }

        [Test]
        public void AnEditedClientExportCannotBecomeAuthoritativeReplayInput()
        {
            WithCopy(folder=>
            {
                var file=Path.Combine(folder,"demo02Tape.json");
                File.AppendAllText(file," ");
                Assert.That(ReadError(folder),Is.TypeOf<InvalidDataException>());
            });
        }

        [Test]
        public void AnEditedReceiptCannotReauthorizeAnEditedClientExport()
        {
            WithCopy(folder=>
            {
                var receipt=JObject.Parse(File.ReadAllText(Path.Combine(folder,"CloudReceipt.json")));
                receipt["Clients"][1]["Archive"]="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
                File.WriteAllText(Path.Combine(folder,"CloudReceipt.json"),receipt.ToString());
                Assert.That(ReadError(folder),Is.TypeOf<InvalidDataException>());
            });
        }

        [Test]
        public void ExistingReplayCacheCannotPassAsAColdDownload()
        {
            Assert.That(Probe,Is.Not.Null);
            string folder=Path.GetFullPath(Path.Combine(Source,"../ProbeGuards",Guid.NewGuid().ToString("N")));
            try
            {
                Directory.CreateDirectory(folder);
                var method=Probe.GetMethod("RequireFreshDirectory",BindingFlags.Static|BindingFlags.NonPublic);
                Assert.That(method,Is.Not.Null);
                var error=Assert.Throws<TargetInvocationException>(()=>method.Invoke(null,new object[]{folder}));
                Assert.That(error.InnerException,Is.TypeOf<InvalidDataException>());
            }
            finally{if(Directory.Exists(folder))Directory.Delete(folder);}
        }

        private static JObject Read(string folder)
        {
            var method=Probe?.GetMethod("ReadInput",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.That(method,Is.Not.Null,"The probe must validate immutable actual HTTP export bytes before any asset request.");
            return (JObject)method.Invoke(null,new object[]{folder});
        }
        private static Exception ReadError(string folder)
        {
            var error=Assert.Throws<TargetInvocationException>(()=>Read(folder));return error.InnerException;
        }
        private static void WithCopy(Action<string> run)
        {
            string folder=Path.GetFullPath(Path.Combine(Source,"../ProbeGuards",Guid.NewGuid().ToString("N")));
            try
            {
                Directory.CreateDirectory(folder);
                foreach(string file in new[]{"CloudReceipt.json","demo01Detail.json","demo02Detail.json","demo01Tape.json","demo02Tape.json"})
                    File.Copy(Path.Combine(Source,file),Path.Combine(folder,file));
                run(folder);
            }
            finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
        }
    }
}
