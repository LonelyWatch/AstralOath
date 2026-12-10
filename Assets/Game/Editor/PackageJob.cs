using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEditor;

namespace AstralOath.Editor
{
    public sealed class PackageJob : IDisposable
    {
        private const int Limit = 16384;
        private readonly object gate = new object();
        private readonly StringBuilder output = new StringBuilder();
        private Process process;
        private NativeTree tree;
        private EventWaitHandle launch;
        private DateTime started;
        private DateTime? finishedAt;
        private string[] redactions;
        private bool outputClosed, errorClosed, disposed;
        public bool IsRunning { get; private set; }
        public int? ExitCode { get; private set; }
        public string Output { get { lock (gate) return output.ToString(); } }
        private PackageJob() { }

        public static ProcessStartInfo CreateStartInfo(string root, string powershell, string platform,
            string kind, string texture, IDictionary<string, string> secrets = null)
        {
            if (!new[] { "Windows", "Android", "Both" }.Contains(platform) ||
                !new[] { "Hot", "Full" }.Contains(kind) || !new[] { "Astc", "Etc2" }.Contains(texture))
                throw new ArgumentException("Unsupported package platform, kind or texture.");
            root = Path.GetFullPath(root);
            string command = "$ErrorActionPreference='Stop'; [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); " +
                "$OutputEncoding=[Console]::OutputEncoding; & " + Value(Path.Combine(root, "Tools/BuildPackage.ps1")) +
                " -Action Build -Platform " + Value(platform) + " -Kind " + Value(kind) + " -Texture " + Value(texture) +
                " -Config " + Value(Path.Combine(root, "UserSettings/PackageLocal.json")) + "; if ($LASTEXITCODE) { exit $LASTEXITCODE }";
            var info = new ProcessStartInfo
            {
                FileName = Path.GetFullPath(powershell), WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                Arguments = "-NoProfile -NonInteractive -OutputFormat Text -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(command)),
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            if (secrets != null) foreach (var secret in secrets)
            {
                if (!new[] { "ASTRAL_ANDROID_KEYSTORE", "ASTRAL_ANDROID_ALIAS", "ASTRAL_ANDROID_STORE_PASS", "ASTRAL_ANDROID_ALIAS_PASS" }.Contains(secret.Key))
                    throw new ArgumentException("Unsupported signing environment variable.");
                info.EnvironmentVariables[secret.Key] = secret.Value;
            }
            return info;
        }
        public static PackageJob Start(string root, string powershell, string platform,
            string kind, string texture, IDictionary<string, string> secrets = null)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                throw new PlatformNotSupportedException("The package runner requires Windows process-tree cancellation.");
            var info = CreateStartInfo(root, powershell, platform, kind, texture, secrets);
            string gateName = "Local\\AstralPackage" + Guid.NewGuid().ToString("N");
            var launchGate = new EventWaitHandle(false, EventResetMode.ManualReset, gateName);
            string command = Encoding.Unicode.GetString(Convert.FromBase64String(info.Arguments.Substring(info.Arguments.LastIndexOf(' ') + 1)));
            command = "$ErrorActionPreference='Stop'; $astralGate=$null; try { $astralGate=[Threading.EventWaitHandle]::OpenExisting(" + Value(gateName) + "); " +
                "if (-not $astralGate.WaitOne(10000)) { exit 125 } } catch { [Console]::Error.WriteLine('Package launch gate failed.'); exit 125 } " +
                "finally { if ($null -ne $astralGate) { $astralGate.Dispose() } }; " + command;
            info.Arguments = "-NoProfile -NonInteractive -OutputFormat Text -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
            var job = new PackageJob { process = new Process { StartInfo = info }, launch = launchGate };
            job.redactions = new[] { "ASTRAL_ANDROID_STORE_PASS", "ASTRAL_ANDROID_ALIAS_PASS" }
                .Select(key => info.EnvironmentVariables[key]).Where(value => !string.IsNullOrEmpty(value))
                .SelectMany(value => new[] { value }.Concat(value.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)))
                .Distinct().OrderByDescending(value => value.Length).ToArray();
            job.process.OutputDataReceived += (_, data) => job.Receive(data.Data, false);
            job.process.ErrorDataReceived += (_, data) => job.Receive(data.Data, true);
            try
            {
                job.tree = new NativeTree();
                if (!job.process.Start()) throw new InvalidOperationException("PowerShell could not be started.");
                job.IsRunning = true;
                job.started = job.process.StartTime.ToUniversalTime();
                job.tree.Assign(job.process);
                job.process.BeginOutputReadLine(); job.process.BeginErrorReadLine();
                AssemblyReloadEvents.beforeAssemblyReload += job.Dispose;
                EditorApplication.quitting += job.Dispose;
                launchGate.Set();
                return job;
            }
            catch { job.Dispose(); throw; }
        }
        private void Receive(string text, bool error)
        {
            lock (gate)
            {
                if (text == null) { if (error) errorClosed = true; else outputClosed = true; return; }
                foreach (string secret in redactions) text = text.Replace(secret, "[REDACTED]");
                output.AppendLine(text);
                if (output.Length > Limit) output.Remove(0, output.Length - Limit);
            }
        }
        public bool Poll()
        {
            if (!IsRunning || disposed) return false;
            if (!process.HasExited) return true;
            lock (gate)
            {
                finishedAt ??= DateTime.UtcNow;
                if ((!outputClosed || !errorClosed) && (DateTime.UtcNow - finishedAt.Value).TotalSeconds < 1) return true;
            }
            ReleaseTree(); ExitCode = process.ExitCode; IsRunning = false; Unhook(); return false;
        }
        public void Cancel()
        {
            if (disposed) return;
            if (!IsRunning) { ReleaseTree(); return; }
            try
            {
                if (!process.HasExited)
                {
                    using (var current = Process.GetProcessById(process.Id))
                        if (current.StartTime.ToUniversalTime() != started) throw new InvalidOperationException("Owned process identity changed.");
                    using (var killer = Process.Start(new ProcessStartInfo
                    {
                        FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "taskkill.exe"),
                        Arguments = "/PID " + process.Id + " /T /F", UseShellExecute = false, CreateNoWindow = true
                    }))
                        if (killer != null && !killer.WaitForExit(1500)) killer.Kill();
                    if (!process.WaitForExit(500)) process.Kill();
                    process.WaitForExit(500);
                }
            }
            catch (Exception exception) { Receive("Cancel: " + exception.Message, true); }
            finally { ReleaseTree(); }
            if (process.WaitForExit(500)) { ExitCode = process.ExitCode; IsRunning = false; Unhook(); }
        }
        private void Unhook()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
            EditorApplication.quitting -= Dispose;
        }
        private void ReleaseTree() { tree?.Dispose(); launch?.Dispose(); launch = null; }
        public void Dispose()
        {
            if (disposed) return;
            Cancel(); Unhook(); process?.Dispose(); disposed = true;
        }
        private static string Value(string value) => "([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" +
            Convert.ToBase64String(Encoding.UTF8.GetBytes(value)) + "')))";

        private sealed class NativeTree : IDisposable
        {
            private IntPtr handle;
            internal NativeTree()
            {
                handle = CreateJobObject(IntPtr.Zero, null);
                var limits = new Limits { Basic = new BasicLimits { Flags = 0x2000 } }; // Kill owned descendants on close.
                if (handle == IntPtr.Zero || !SetInformationJobObject(handle, 9, ref limits, (uint)Marshal.SizeOf(typeof(Limits))))
                { int error = Marshal.GetLastWin32Error(); Dispose(); throw new Win32Exception(error, "Cannot create the owned package process tree."); }
            }
            internal void Assign(Process owner)
            {
                if (!AssignProcessToJobObject(handle, owner.Handle))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot isolate the package process before launching its script.");
            }
            public void Dispose() { if (handle != IntPtr.Zero) { CloseHandle(handle); handle = IntPtr.Zero; } }
            [StructLayout(LayoutKind.Sequential)] private struct BasicLimits
            {
                public long ProcessTime, JobTime;
                public uint Flags;
                public UIntPtr MinWorkingSet, MaxWorkingSet;
                public uint ActiveLimit;
                public UIntPtr Affinity;
                public uint Priority, Scheduling;
            }
            [StructLayout(LayoutKind.Sequential)] private struct Limits
            {
                public BasicLimits Basic;
                public ulong Reads, Writes, Others, ReadBytes, WriteBytes, OtherBytes;
                public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
            }
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateJobObject(IntPtr attributes, string name);
            [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(IntPtr job, int kind, ref Limits value, uint length);
            [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr owner);
            [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        }
    }
}
