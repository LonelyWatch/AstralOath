using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.TestTools;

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

        [TestCase(null)]
        [TestCase("")]
        [TestCase("  ")]
        public void OrdinaryPlayUsesTheHomeSceneAndCurrentGameServiceWithoutTestBypasses(string endpoint)
        {
            ArrangePreviousSettings();
            Environment.SetEnvironmentVariable(Endpoint, endpoint);
            Prepare(false);

            Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene)), Is.EqualTo(Home));
            Assert.That(Environment.GetEnvironmentVariable(Endpoint), Is.EqualTo("http://127.0.0.1:7853"));
            Assert.That(Environment.GetEnvironmentVariable(Skip), Is.Null);
            Assert.That(Environment.GetEnvironmentVariable(Account), Is.Null,
                "Ordinary Play retains the development login flow rather than requiring an account test flag.");
        }

        [TestCase("http://127.0.0.1:7860")]
        [TestCase("https://game.example.test")]
        public void ExplicitServerAddressSurvivesPlayPreparationAndRestoration(string endpoint)
        {
            ArrangePreviousSettings();
            Environment.SetEnvironmentVariable(Endpoint, endpoint);
            Prepare(false);
            Assert.That(Environment.GetEnvironmentVariable(Endpoint), Is.EqualTo(endpoint));
            Restore();
            Assert.That(Environment.GetEnvironmentVariable(Endpoint), Is.EqualTo(endpoint));
        }

        [Test]
        public void DefaultServerAddressIsReleasedAfterTheSerializedPlayLeaseEnds()
        {
            ArrangePreviousSettings();
            Environment.SetEnvironmentVariable(Endpoint, null);
            Prepare(false);
            Restore();
            Assert.That(Environment.GetEnvironmentVariable(Endpoint), Is.Null);
            Restore();
            Assert.That(Environment.GetEnvironmentVariable(Endpoint), Is.Null);
        }

        [Test]
        public void InFlightPlayLeaseFromBeforeTheFixStillRestoresItsOriginalEndpoint()
        {
            ArrangePreviousSettings();
            SessionState.SetString("AstralOath.EditorPlayStartup.Session",
                "{\"Endpoint\":\"http://127.0.0.4:7728\",\"HadEndpoint\":true}");
            Environment.SetEnvironmentVariable(Endpoint, "http://127.0.0.1:7852");
            Restore();
            Assert.That(Environment.GetEnvironmentVariable(Endpoint), Is.EqualTo("http://127.0.0.4:7728"));
        }

        [UnityTest]
        public IEnumerator PreparedEditorEndpointReachesTheLiveVersionAndProtobufServices()
        {
            if (Environment.GetEnvironmentVariable("ASTRAL_EDITOR_SERVER_QA") != "1")
                Assert.Ignore("Explicit local-service verification; ordinary unit runs do not require a server.");
            Environment.SetEnvironmentVariable(Endpoint, null);
            Prepare(false);
            string endpoint = Environment.GetEnvironmentVariable(Endpoint);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var type = typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.EntryWebClient");
            var client = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { new Uri(endpoint) }, null);
            var policy = (Task)type.GetMethod("ReadGuestPolicyAsync", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(client, new object[] { timeout.Token });
            while (!policy.IsCompleted) yield return null;
            Assert.That(policy.IsFaulted || policy.IsCanceled, Is.False, "Actual production version request must complete.");
            var value = policy.GetType().GetProperty("Result").GetValue(policy);
            Assert.That(value, Is.Not.Null, "An unreachable endpoint returns no policy; that is not an online connection.");
            Assert.That(value.GetType().GetField("realmId").GetValue(value), Is.EqualTo("undying-memory"));
            var echo = new ProtobufEchoService(endpoint).EchoAsync("editor-connectivity", timeout.Token);
            while (!echo.IsCompleted) yield return null;
            Assert.That(echo.IsFaulted || echo.IsCanceled, Is.False, "Production UnityWebRequest must reach the same server.");
            Assert.That(echo.Result.Message, Is.EqualTo("editor-connectivity"));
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
