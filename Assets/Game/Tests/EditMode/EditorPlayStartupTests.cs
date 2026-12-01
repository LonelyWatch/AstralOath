using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#if UNITY_EDITOR
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace AstralOath.Client.Tests
{
    public sealed class EditorPlayStartupTests
    {
        private const string Endpoint = "ASTRAL_FOUNDATION_URL";
        private const string Skip = "ASTRAL_TEST_SKIP_ENTRY";
        private const string Account = "ASTRAL_TEST_REQUIRE_ACCOUNT_ENTRY";
        private const string Home = "Assets/Game/Modules/Home/Scenes/GameHome.unity";
        private Type adapter;
        private string oldEndpoint, oldSkip, oldAccount;
        private SceneAsset oldStartScene;

        [SetUp]
        public void SaveEditorState()
        {
            oldEndpoint = Environment.GetEnvironmentVariable(Endpoint);
            oldSkip = Environment.GetEnvironmentVariable(Skip);
            oldAccount = Environment.GetEnvironmentVariable(Account);
            oldStartScene = EditorSceneManager.playModeStartScene;
            adapter = Type.GetType("AstralOath.Editor.EditorPlayStartup, AstralOath.Client.Editor");
            Assert.That(adapter, Is.Not.Null,
                "Ordinary Editor Play needs an owned startup adapter; the scene still targets the retired 7728 endpoint.");
            Restore();
        }

        [TearDown]
        public void RestoreEditorState()
        {
            if (adapter != null) Restore();
            Environment.SetEnvironmentVariable(Endpoint, oldEndpoint);
            Environment.SetEnvironmentVariable(Skip, oldSkip);
            Environment.SetEnvironmentVariable(Account, oldAccount);
            EditorSceneManager.playModeStartScene = oldStartScene;
        }

        [Test]
        public void OrdinaryPlayUsesTheHomeSceneAndCurrentGameServiceWithoutTestBypasses()
        {
            ArrangePreviousSettings();
            Prepare(false);

            Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene)), Is.EqualTo(Home));
            Assert.That(Environment.GetEnvironmentVariable(Endpoint), Is.EqualTo("http://127.0.0.1:7852"));
            Assert.That(Environment.GetEnvironmentVariable(Skip), Is.Null);
            Assert.That(Environment.GetEnvironmentVariable(Account), Is.Null,
                "Ordinary Play retains the development login flow rather than requiring an account test flag.");
        }

        [Test]
        public void BatchPlayLeavesExplicitTestSceneAndEnvironmentUntouched()
        {
            ArrangePreviousSettings();
            var scene = EditorSceneManager.playModeStartScene;
            Prepare(true);

            Assert.That(EditorSceneManager.playModeStartScene, Is.SameAs(scene));
            Assert.That(Environment.GetEnvironmentVariable(Endpoint), Is.EqualTo("http://127.0.0.4:7728"));
            Assert.That(Environment.GetEnvironmentVariable(Skip), Is.EqualTo("1"));
            Assert.That(Environment.GetEnvironmentVariable(Account), Is.EqualTo("1"));
        }

        [Test]
        public void LeavingPlayRestoresTheSettingsOwnedByThatPlaySession()
        {
            ArrangePreviousSettings();
            var scene = EditorSceneManager.playModeStartScene;
            Prepare(false);
            Restore();

            Assert.That(EditorSceneManager.playModeStartScene, Is.SameAs(scene));
            Assert.That(Environment.GetEnvironmentVariable(Endpoint), Is.EqualTo("http://127.0.0.4:7728"));
            Assert.That(Environment.GetEnvironmentVariable(Skip), Is.EqualTo("1"));
            Assert.That(Environment.GetEnvironmentVariable(Account), Is.EqualTo("1"));
            Restore();
            Assert.That(Environment.GetEnvironmentVariable(Endpoint), Is.EqualTo("http://127.0.0.4:7728"));
        }

        [Test]
        public void PreparingTwiceDoesNotReplaceTheOriginalSettingsWithTheTemporaryOnes()
        {
            ArrangePreviousSettings();
            Prepare(false);
            Prepare(false);
            Restore();

            Assert.That(Environment.GetEnvironmentVariable(Endpoint), Is.EqualTo("http://127.0.0.4:7728"));
            Assert.That(Environment.GetEnvironmentVariable(Skip), Is.EqualTo("1"));
        }

        [Test]
        public void RestorationDoesNotOverwriteValuesChangedByAnotherOwnerDuringPlay()
        {
            ArrangePreviousSettings();
            Prepare(false);
            Environment.SetEnvironmentVariable(Endpoint, "http://127.0.0.9:54321");
            Environment.SetEnvironmentVariable(Skip, "different-owner");
            Environment.SetEnvironmentVariable(Account, "different-owner");
            EditorSceneManager.playModeStartScene = null;
            Restore();

            Assert.That(Environment.GetEnvironmentVariable(Endpoint), Is.EqualTo("http://127.0.0.9:54321"));
            Assert.That(Environment.GetEnvironmentVariable(Skip), Is.EqualTo("different-owner"));
            Assert.That(Environment.GetEnvironmentVariable(Account), Is.EqualTo("different-owner"));
            Assert.That(EditorSceneManager.playModeStartScene, Is.Null);
        }

        private static void ArrangePreviousSettings()
        {
            Environment.SetEnvironmentVariable(Endpoint, "http://127.0.0.4:7728");
            Environment.SetEnvironmentVariable(Skip, "1");
            Environment.SetEnvironmentVariable(Account, "1");
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(
                "Assets/Game/Modules/FoundationDemo/Scenes/FoundationDemo.unity");
        }

        private void Prepare(bool batch) => Call("PrepareForPlay", batch);
        private void Restore() => Call("RestoreAfterPlay");

        private void Call(string method, params object[] arguments)
        {
            var operation = adapter.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(operation, Is.Not.Null, method);
            operation.Invoke(null, arguments);
        }
    }
}
#endif
