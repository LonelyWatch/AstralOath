using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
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
        // Default Editor service; an explicitly configured endpoint retains priority.
        private const string LocalEndpoint = "http://127.0.0.1:7853";
        private const string PreviousLocalEndpoint = "http://127.0.0.1:7852";

        static EditorPlayStartup()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.quitting += RestoreAfterPlay;
            EditorApplication.delayCall += RecoverInterruptedPlay;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
                PrepareForPlay(Application.isBatchMode);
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
                AccountEntry = Environment.GetEnvironmentVariable(AccountEntryVariable)
            };
            session.HadEndpoint = session.Endpoint != null;
            session.HadSkipEntry = session.SkipEntry != null;
            session.HadAccountEntry = session.AccountEntry != null;
            session.AssignedEndpoint = string.IsNullOrWhiteSpace(session.Endpoint) ? LocalEndpoint : session.Endpoint;

            // SessionState survives the domain reload between ExitingEditMode and game startup.
            SessionState.SetString(SessionKey, JsonUtility.ToJson(session));
            EditorSceneManager.playModeStartScene = home;
            Environment.SetEnvironmentVariable(EndpointVariable, session.AssignedEndpoint);
            Environment.SetEnvironmentVariable(SkipEntryVariable, null);
            Environment.SetEnvironmentVariable(AccountEntryVariable, null);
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
            RestoreVariable(SkipEntryVariable, null, session.HadSkipEntry, session.SkipEntry);
            RestoreVariable(AccountEntryVariable, null, session.HadAccountEntry, session.AccountEntry);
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
        private sealed class PlaySession
        {
            public string StartScenePath;
            public string Endpoint;
            public string AssignedEndpoint;
            public string SkipEntry;
            public string AccountEntry;
            public bool HadEndpoint;
            public bool HadSkipEntry;
            public bool HadAccountEntry;
        }
    }
}
