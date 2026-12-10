using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using AstralOath.Editor;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class PackageJobTests
    {
        private string root, powershell;
        [SetUp]
        public void Prepare()
        {
            root = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "../.artifacts/PackageJobs/Case" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(Path.Combine(root, "Tools"));
            Directory.CreateDirectory(Path.Combine(root, "UserSettings"));
            for (var owner = new DirectoryInfo(UnityEngine.Application.dataPath).Parent; owner != null; owner = owner.Parent)
            {
                string candidate = Path.Combine(owner.FullName, ".tools/powershell/pwsh.exe");
                if (File.Exists(candidate)) { powershell = candidate; break; }
            }
            Assert.That(File.Exists(powershell), Is.True, "Tests require the existing pinned PS7; no installation is attempted.");
        }
        [Test]
        public void StartInfoKeepsSecretsInEnvironmentAndValuesAsData()
        {
            const string secret = "synthetic-job-password";
            var info = PackageJob.CreateStartInfo(root, powershell, "Both", "Full", "Astc",
                new Dictionary<string, string> { ["ASTRAL_ANDROID_STORE_PASS"] = secret });
            Assert.That(info.Arguments, Does.Not.Contain(secret));
            Assert.That(info.EnvironmentVariables["ASTRAL_ANDROID_STORE_PASS"], Is.EqualTo(secret));
            Assert.That(info.WorkingDirectory, Is.EqualTo(root));
            Assert.That(info.UseShellExecute, Is.False);
            Assert.That(info.RedirectStandardOutput && info.RedirectStandardError, Is.True);
            string command = Encoding.Unicode.GetString(Convert.FromBase64String(info.Arguments.Substring(info.Arguments.LastIndexOf(' ') + 1)));
            Assert.That(command, Does.Contain(Convert.ToBase64String(Encoding.UTF8.GetBytes(Path.Combine(root, "UserSettings/PackageLocal.json")))));
            Assert.That(command, Does.Contain("-Action"));
        }
        [Test]
        public void UnsupportedModesAreRejectedBeforeStarting()
        {
            Assert.Throws<ArgumentException>(() => PackageJob.CreateStartInfo(root, powershell, "Ios", "Full", "Astc"));
        }
        [Test]
        public void RealEchoReadsBothStreamsAndRedactsPasswords()
        {
            Script("[Console]::WriteLine('STDOUT:'+ $Platform + ':' + $Kind + ':' + $Texture); [Console]::Error.WriteLine('STDERR'); [Console]::WriteLine($env:ASTRAL_ANDROID_STORE_PASS); [Console]::WriteLine('尾声')");
            using (var job = PackageJob.Start(root, powershell, "Android", "Hot", "Etc2",
                new Dictionary<string, string> { ["ASTRAL_ANDROID_STORE_PASS"] = "synthetic-job-password" }))
            {
                Finish(job);
                Assert.That(job.ExitCode, Is.EqualTo(0));
                Assert.That(job.Output, Does.Contain("STDOUT:Android:Hot:Etc2"));
                Assert.That(job.Output, Does.Contain("STDERR"));
                Assert.That(job.Output, Does.Contain("尾声"));
                Assert.That(job.Output, Does.Not.Contain("synthetic-job-password"));
                Assert.That(job.Output, Does.Not.Contain("OpenExisting"));
                Assert.That(job.Output, Does.Not.Contain("Package launch gate failed."));
            }
        }
        [Test]
        public void RealFailureRetainsTheExitCodeAndDiagnostics()
        {
            Script("[Console]::Error.WriteLine('controlled failure'); exit 7");
            using (var job = PackageJob.Start(root, powershell, "Windows", "Hot", "Etc2"))
            { Finish(job); Assert.That(job.ExitCode, Is.EqualTo(7)); Assert.That(job.Output, Does.Contain("controlled failure")); }
        }
        [Test]
        public void RealFloodKeepsOnlyBoundedRecentOutput()
        {
            Script("1..4000 | ForEach-Object { [Console]::WriteLine('abcdefghijklmnopqrstuvwxyz0123456789') }; [Console]::WriteLine('FINAL-MARKER')");
            using (var job = PackageJob.Start(root, powershell, "Windows", "Hot", "Etc2"))
            { Finish(job); Assert.That(job.Output.Length, Is.LessThanOrEqualTo(16384)); Assert.That(job.Output, Does.Contain("FINAL-MARKER")); }
        }
        [Test]
        public void CancelStopsOwnedDescendantsAndKeepsUnrelatedProcessAlive()
        {
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes("Start-Sleep -Seconds 60"));
            Script("$child=Start-Process -FilePath (Join-Path $PSHOME 'pwsh.exe') -ArgumentList @('-NoProfile','-EncodedCommand','" + encoded + "') -WindowStyle Hidden -PassThru; [Console]::WriteLine('CHILD:'+$child.Id); Start-Sleep -Seconds 60");
            using (var sentinel = Process.Start(new ProcessStartInfo(powershell, "-NoProfile -EncodedCommand " + encoded) { UseShellExecute=false, CreateNoWindow=true }))
            using (var job = PackageJob.Start(root, powershell, "Windows", "Hot", "Etc2"))
            {
                try
                {
                    Wait(() => { job.Poll(); return job.Output.Contains("CHILD:"); });
                    string output = job.Output;
                    int start = output.IndexOf("CHILD:", StringComparison.Ordinal) + 6;
                    int childId = int.Parse(output.Substring(start).Split(new[] {'\r','\n'}, StringSplitOptions.RemoveEmptyEntries)[0]);
                    using (var child = Process.GetProcessById(childId))
                    {
                        var elapsed = Stopwatch.StartNew(); job.Cancel();
                        Assert.That(elapsed.Elapsed.TotalSeconds, Is.LessThan(5));
                        Wait(() => { job.Poll(); return !job.IsRunning; });
                        Assert.That(child.WaitForExit(2000), Is.True, "The owned descendant must be terminated.");
                        Assert.That(sentinel.HasExited, Is.False, "An unrelated process must survive cancellation.");
                    }
                }
                finally { if (!sentinel.HasExited) { sentinel.Kill(); sentinel.WaitForExit(1000); } }
            }
        }
        [Test]
        public void DisposeCancelsARealSleepingJobWithinABound()
        {
            Script("[Console]::WriteLine('READY'); Start-Sleep -Seconds 60");
            var job = PackageJob.Start(root, powershell, "Windows", "Hot", "Etc2");
            try
            {
                Wait(() => { job.Poll(); return job.Output.Contains("READY"); });
                var elapsed = Stopwatch.StartNew(); job.Dispose(); job.Dispose();
                Assert.That(elapsed.Elapsed.TotalSeconds, Is.LessThan(5));
                Assert.That(job.IsRunning, Is.False);
            }
            finally { job.Dispose(); }
        }
        [Test]
        public void ParentFailureCannotLeaveAnOwnedChildAfterDisposal()
        {
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes("Start-Sleep -Seconds 60"));
            Script("$child=Start-Process -FilePath (Join-Path $PSHOME 'pwsh.exe') -ArgumentList @('-NoProfile','-EncodedCommand','" + encoded + "') -WindowStyle Hidden -PassThru; [Console]::WriteLine('CHILD:'+$child.Id); exit 7");
            var job = PackageJob.Start(root, powershell, "Windows", "Hot", "Etc2");
            Process child = null;
            try
            {
                Wait(() => { job.Poll(); return job.Output.Contains("CHILD:"); });
                int start = job.Output.IndexOf("CHILD:", StringComparison.Ordinal) + 6;
                int id = int.Parse(job.Output.Substring(start).Split(new[] {'\r','\n'}, StringSplitOptions.RemoveEmptyEntries)[0]);
                try { child = Process.GetProcessById(id); } catch (ArgumentException) { }
                Finish(job); job.Dispose();
                Assert.That(job.ExitCode, Is.EqualTo(7));
                Assert.That(child == null || child.WaitForExit(1000), Is.True, "A failed parent must not leave its owned child running.");
            }
            finally
            {
                if (child != null) { if (!child.HasExited) { child.Kill(); child.WaitForExit(1000); } child.Dispose(); }
                job.Dispose();
            }
        }
        private void Script(string body) => File.WriteAllText(Path.Combine(root, "Tools/BuildPackage.ps1"),
            "param([string]$Action,[string]$Platform,[string]$Kind,[string]$Texture,[string]$Config)\n" + body, new UTF8Encoding(false));
        private static void Finish(PackageJob job) => Wait(() => !job.Poll());
        private static void Wait(Func<bool> condition)
        {
            var elapsed = Stopwatch.StartNew();
            while (!condition()) { if (elapsed.Elapsed.TotalSeconds > 10) Assert.Fail("The bounded process probe timed out."); Thread.Sleep(20); }
        }
    }
}
