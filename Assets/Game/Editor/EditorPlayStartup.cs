using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using AstralOath.Shared.Updates;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AstralOath.Editor
{
    /// <summary>Owns temporary settings for the local, interactive Editor login flow.</summary>
    [InitializeOnLoad]
    internal static class EditorPlayStartup
    {
        private const string SessionKey = "AstralOath.EditorPlayStartup.Session";
        private const string EndpointVariable = "ASTRAL_FOUNDATION_URL";
        private const string SkipEntryVariable = "ASTRAL_TEST_SKIP_ENTRY";
        private const string AccountEntryVariable = "ASTRAL_TEST_REQUIRE_ACCOUNT_ENTRY";
        private const string ContentProfileVariable = "ASTRAL_EDITOR_CONTENT";
        // Default Editor service; an explicitly configured endpoint retains priority.
        private const string LocalEndpoint = "http://127.0.0.1:7728";
        private const string PreviousLocalEndpoint = "http://127.0.0.1:7853";

        static EditorPlayStartup()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.quitting += RestoreAfterPlay;
            EditorApplication.delayCall += RecoverInterruptedPlay;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                try { PrepareForPlay(Application.isBatchMode); }
                catch (Exception error)
                {
                    EditorApplication.isPlaying = false;
                    UnityEngine.Debug.LogError("Local startup failed; Play was cancelled. " + error.Message);
                }
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
                RestoreAfterPlay();
        }

        internal static void PrepareForPlay(bool batchMode)
        {
            if (batchMode || !string.IsNullOrEmpty(SessionState.GetString(SessionKey, string.Empty)))
                return;

            var home = AssetDatabase.LoadAssetAtPath<SceneAsset>(ArenaUiBuilder.StartupScene);
            if (home == null)
                throw new InvalidOperationException("Editor startup scene is missing: " + ArenaUiBuilder.StartupScene);

            var session = new PlaySession
            {
                StartScenePath = AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene),
                Endpoint = Environment.GetEnvironmentVariable(EndpointVariable),
                SkipEntry = Environment.GetEnvironmentVariable(SkipEntryVariable),
                AccountEntry = Environment.GetEnvironmentVariable(AccountEntryVariable),
                ContentProfile = Environment.GetEnvironmentVariable(ContentProfileVariable)
            };
            session.HadEndpoint = session.Endpoint != null;
            session.HadSkipEntry = session.SkipEntry != null;
            session.HadAccountEntry = session.AccountEntry != null;
            session.AssignedEndpoint = session.Endpoint;
            session.AssignedContentProfile = session.ContentProfile;
            EnsureLocalServices(batchMode || Application.isBatchMode, session.Endpoint, session.ContentProfile, session.SkipEntry,
                () => TryReadReadyDefault(out _, out _), RunServiceStarter);
            if (string.IsNullOrWhiteSpace(session.AssignedEndpoint))
            {
                session.AssignedEndpoint = LocalEndpoint;
                if (!string.IsNullOrEmpty(session.ContentProfile))
                {
                    if (TryReadProfile(session.ContentProfile, out _, out var explicitApi))
                        session.AssignedEndpoint = explicitApi.GetLeftPart(UriPartial.Authority);
                }
                else if (TryReadReadyDefault(out var path, out var defaultApi))
                {
                    session.AssignedEndpoint = defaultApi.GetLeftPart(UriPartial.Authority);
                    session.AssignedContentProfile = path;
                }
            }
            else if (string.IsNullOrEmpty(session.ContentProfile) &&
                TryReadReadyDefault(out var matchingPath, out var pairedApi) &&
                TryLoopback(session.AssignedEndpoint, out var selectedApi) && selectedApi.AbsolutePath == "/" &&
                (selectedApi.GetLeftPart(UriPartial.Authority) == pairedApi.GetLeftPart(UriPartial.Authority) ||
                 IsDefaultLocalApi(selectedApi) && IsDefaultLocalApi(pairedApi)))
            {
                // An explicit API selection still borrows its verified local content pairing.
                // A different explicit endpoint retains priority and receives no guessed assets.
                session.AssignedContentProfile = matchingPath;
            }

            // SessionState survives the domain reload between ExitingEditMode and game startup.
            SessionState.SetString(SessionKey, JsonUtility.ToJson(session));
            EditorSceneManager.playModeStartScene = home;
            Environment.SetEnvironmentVariable(EndpointVariable, session.AssignedEndpoint);
            Environment.SetEnvironmentVariable(ContentProfileVariable, session.AssignedContentProfile);
            Environment.SetEnvironmentVariable(SkipEntryVariable, null);
            Environment.SetEnvironmentVariable(AccountEntryVariable, null);
        }

        private static bool EnsureLocalServices(bool batchMode, string endpoint, string profile, string skipEntry,
            Func<bool> ready, Func<bool> start)
        {
            if (batchMode || skipEntry == "1" || !UsesDefaultProfile(profile) ||
                !string.IsNullOrWhiteSpace(endpoint) && (!TryLoopback(endpoint, out var api) || !IsDefaultLocalApi(api)))
                return false;
            if (ready() || !start()) return false;
            if (!ready()) throw new InvalidOperationException("Local services did not publish a ready signed-content pair.");
            return true;
        }

        private static bool IsDefaultLocalApi(Uri api) => api.Scheme == Uri.UriSchemeHttp && api.Port == 7728 &&
            api.AbsolutePath == "/" && api.UserInfo.Length == 0 && api.Query.Length == 0 && api.Fragment.Length == 0 &&
            (api.Host == "localhost" || api.Host == IPAddress.Loopback.ToString());

        private static string DefaultContentProfile =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/BattleCompat/EditorContent.json"));

        private static bool UsesDefaultProfile(string profile)
        {
            if (string.IsNullOrEmpty(profile)) return true;
            try { return Path.IsPathRooted(profile) && string.Equals(Path.GetFullPath(profile), DefaultContentProfile, StringComparison.OrdinalIgnoreCase); }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
        }

        private static bool RunServiceStarter()
        {
            string repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            if (!File.Exists(Path.Combine(repository, ".artifacts/BattleCompat/ServiceStarter.json"))) return false;
            string executable = Path.Combine(repository, ".tools/powershell/pwsh.exe");
            string script = Path.Combine(repository, "Tools/LocalPlay/EnsureServices.ps1");
            if (!File.Exists(executable) || !File.Exists(script))
                throw new FileNotFoundException("The configured local-service launcher or project PowerShell runtime is missing.");
            using var process = new Process { StartInfo = new ProcessStartInfo(executable,
                "-NoProfile -NonInteractive -File \"" + script + "\"")
            {
                WorkingDirectory = repository, UseShellExecute = false, CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardOutput = true, RedirectStandardError = true
            } };
            // Consume both pipes without publishing private starter diagnostics in Unity's Console.
            process.OutputDataReceived += (_, __) => { };
            process.ErrorDataReceived += (_, __) => { };
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            if (!process.WaitForExit(120000))
            {
                if (!process.HasExited) process.Kill(); // Only this helper, never the services it may have started.
                process.WaitForExit(5000);
                throw new TimeoutException("Local-service recovery exceeded 120 seconds. Play was not started.");
            }
            if (process.ExitCode != 0)
                throw new InvalidOperationException("Local-service recovery failed (exit " + process.ExitCode + "). See the local service logs.");
            return true;
        }

        internal static void RestoreAfterPlay()
        {
            var json = SessionState.GetString(SessionKey, string.Empty);
            if (string.IsNullOrEmpty(json)) return;
            SessionState.EraseString(SessionKey);
            var session = JsonUtility.FromJson<PlaySession>(json);

            // A later owner may have changed settings while playing; restore only our values.
            if (AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) == ArenaUiBuilder.StartupScene)
                EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(session.StartScenePath)
                    ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(session.StartScenePath);
            // A script reload can carry a live Play lease created before AssignedEndpoint existed.
            RestoreVariable(EndpointVariable, session.AssignedEndpoint ?? PreviousLocalEndpoint,
                session.HadEndpoint, session.Endpoint);
            RestoreVariable(ContentProfileVariable, session.AssignedContentProfile, session.ContentProfile != null, session.ContentProfile);
            RestoreVariable(SkipEntryVariable, null, session.HadSkipEntry, session.SkipEntry);
            RestoreVariable(AccountEntryVariable, null, session.HadAccountEntry, session.AccountEntry);
        }

        private static bool TryReadReadyDefault(out string path, out Uri api)
        {
            path = DefaultContentProfile;
            return TryReadProfile(path, out var profile, out api) &&
                TryLoopback(profile.manifestUrl, out var content) && TryLoopback(profile.signatureUrl, out var signature) &&
                content.GetLeftPart(UriPartial.Authority) == signature.GetLeftPart(UriPartial.Authority) &&
                OwnedListener(api, profile.apiPid, profile.apiStartUtcTicks) &&
                OwnedListener(content, profile.feedPid, profile.feedStartUtcTicks);
        }

        private static bool TryReadProfile(string path, out ContentProfile profile, out Uri api)
        {
            profile = null;
            api = null;
            if (!Path.IsPathRooted(path) || !File.Exists(path)) return false;
            try
            {
                using var file = File.OpenRead(ContentPathGuard.Check(path, path));
                if (file.Length > 16 * 1024) return false;
                using var reader = new StreamReader(file);
                profile = JsonUtility.FromJson<ContentProfile>(reader.ReadToEnd());
                return profile != null && TryLoopback(profile.apiUrl, out api) && api.AbsolutePath == "/";
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                return false;
            }
        }

        private static bool TryLoopback(string value, out Uri uri) =>
            Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.IsLoopback &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
            uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0;

        private static bool OwnedListener(Uri address, int pid, string startUtcTicks)
        {
            if (pid < 1 || address.Host != IPAddress.Loopback.ToString() ||
                !long.TryParse(startUtcTicks, NumberStyles.None, CultureInfo.InvariantCulture, out long started)) return false;
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.StartTime.ToUniversalTime().Ticks != started) return false;
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                var attempt = socket.BeginConnect(IPAddress.Loopback, address.Port, null, null);
                using var wait = attempt.AsyncWaitHandle;
                if (!wait.WaitOne(TimeSpan.FromMilliseconds(250))) return false;
                socket.EndConnect(attempt);
                return !process.HasExited;
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
            {
                return false;
            }
        }

        private static void RestoreVariable(string name, string assigned, bool hadValue, string original)
        {
            if (string.Equals(Environment.GetEnvironmentVariable(name), assigned, StringComparison.Ordinal))
                Environment.SetEnvironmentVariable(name, hadValue ? original : null);
        }

        private static void RecoverInterruptedPlay()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                RestoreAfterPlay();
        }

        [Serializable]
        private sealed class ContentProfile
        {
            public string apiUrl, manifestUrl, signatureUrl;
            public int apiPid, feedPid;
            public string apiStartUtcTicks, feedStartUtcTicks;
        }

        [Serializable]
        private sealed class PlaySession
        {
            public string StartScenePath;
            public string Endpoint;
            public string AssignedEndpoint;
            public string ContentProfile, AssignedContentProfile;
            public string SkipEntry;
            public string AccountEntry;
            public bool HadEndpoint;
            public bool HadSkipEntry;
            public bool HadAccountEntry;
        }
    }
}
