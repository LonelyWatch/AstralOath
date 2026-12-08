#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class EditorServiceTests
    {
        private MethodInfo ensure;
        private string[] before;
        private static readonly string[] Variables = {
            "ASTRAL_FOUNDATION_URL", "ASTRAL_EDITOR_CONTENT", "ASTRAL_TEST_SKIP_ENTRY", "ASTRAL_TEST_REQUIRE_ACCOUNT_ENTRY"
        };

        [SetUp]
        public void LocatePolicyWithoutLaunchingAService()
        {
            before = Array.ConvertAll(Variables, Environment.GetEnvironmentVariable);
            var type = Type.GetType("AstralOath.Editor.EditorPlayStartup, AstralOath.Client.Editor", true);
            ensure = type.GetMethod("EnsureLocalServices", BindingFlags.Static | BindingFlags.NonPublic);
        }

        [TearDown]
        public void SelectionPolicyDoesNotChangeEnvironment()
        {
            Assert.That(Array.ConvertAll(Variables, Environment.GetEnvironmentVariable), Is.EqualTo(before));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("  ")]
        [TestCase("http://127.0.0.1:7728")]
        [TestCase("http://localhost:7728")]
        public void AStoppedDefaultPairIsRecoveredBeforeItIsSelected(string endpoint)
        {
            bool alive = false;
            int starts = 0, observations = 0;
            bool started = Invoke(false, endpoint, null, null,
                () => { observations++; return alive; },
                () => { starts++; alive = true; return true; });
            Assert.That(started, Is.True);
            Assert.That(starts, Is.EqualTo(1));
            Assert.That(observations, Is.EqualTo(2), "Recovery must verify the freshly published pair rather than trust the script exit alone.");
        }

        [Test]
        public void AnExplicitDefaultProfileCanRecoverItsExpiredProcessIdentity()
        {
            string profile = Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/BattleCompat/EditorContent.json"));
            bool alive = false;
            Assert.That(Invoke(false, null, profile, null, () => alive, () => { alive = true; return true; }), Is.True);
        }

        [Test]
        public void AnAlreadyReadyPairDoesNotStartAnotherProcess()
        {
            int starts = 0;
            Assert.That(Invoke(false, null, null, null, () => true, () => { starts++; return true; }), Is.False);
            Assert.That(starts, Is.Zero);
        }

        [TestCase(true, null, null, null)]
        [TestCase(false, "https://game.example.test", null, null)]
        [TestCase(false, "http://127.0.0.1:7860", null, null)]
        [TestCase(false, "https://127.0.0.1:7728", null, null)]
        [TestCase(false, "http://127.0.0.1:7728/other", null, null)]
        [TestCase(false, "http://127.0.0.1:7728/?mode=other", null, null)]
        [TestCase(false, "http://user@127.0.0.1:7728", null, null)]
        [TestCase(false, null, "D:/AstralOathData/OtherProfile.json", null)]
        [TestCase(false, null, null, "1")]
        public void ExplicitChoicesAndIsolatedRunsDoNotTouchLocalServices(bool batch, string endpoint, string profile, string skip)
        {
            int calls = 0;
            Assert.That(Invoke(batch, endpoint, profile, skip,
                () => { calls++; return false; }, () => { calls++; return true; }), Is.False);
            Assert.That(calls, Is.Zero);
        }

        [Test]
        public void AnUnconfiguredWorkspaceKeepsItsExistingManualStartupPath()
        {
            int starts = 0;
            Assert.That(Invoke(false, null, null, null, () => false, () => { starts++; return false; }), Is.False);
            Assert.That(starts, Is.EqualTo(1));
        }

        [Test]
        public void ASuccessfulScriptWithoutAReadyPairCannotPretendToConnect()
        {
            var error = Assert.Throws<TargetInvocationException>(() => Invoke(false, null, null, null, () => false, () => true));
            Assert.That(error.InnerException, Is.TypeOf<InvalidOperationException>());
        }

        [Test]
        public void RecoveryFailurePropagatesBeforeAnyPlayStateIsChanged()
        {
            var failure = new IOException("fixture service failure");
            var error = Assert.Throws<TargetInvocationException>(() => Invoke(false, null, null, null,
                () => false, () => throw failure));
            Assert.That(error.InnerException, Is.SameAs(failure));
        }

        [Test]
        public void ExplicitLocalhostBorrowsTheActualReadyIpv4ContentProfile()
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var type = Type.GetType("AstralOath.Editor.EditorPlayStartup, AstralOath.Client.Editor", true);
            string profile = Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/BattleCompat/EditorContent.json"));
            if (!string.IsNullOrEmpty(SessionState.GetString("AstralOath.EditorPlayStartup.Session", "")))
                Assert.Ignore("Another Play session already owns the startup settings.");
            if (!File.Exists(profile)) Assert.Ignore("The actual local signed-content profile is not prepared.");
            var arguments = new object[] { null, null };
            if (!(bool)type.GetMethod("TryReadReadyDefault", flags).Invoke(null, arguments))
                Assert.Ignore("The actual profile's API/feed processes are not both ready.");
            var actual = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(profile));
            if ((string)actual["apiUrl"] != "http://127.0.0.1:7728")
                Assert.Ignore("The prepared profile belongs to another explicitly selected local endpoint.");
            var scene = EditorSceneManager.playModeStartScene;
            try
            {
                Environment.SetEnvironmentVariable(Variables[0], "http://localhost:7728");
                Environment.SetEnvironmentVariable(Variables[1], null);
                Environment.SetEnvironmentVariable(Variables[2], null);
                Environment.SetEnvironmentVariable(Variables[3], null);
                type.GetMethod("PrepareForPlay", flags).Invoke(null, new object[] { false });
                Assert.That(Environment.GetEnvironmentVariable(Variables[0]), Is.EqualTo("http://localhost:7728"));
                Assert.That(Environment.GetEnvironmentVariable(Variables[1]), Is.EqualTo(profile),
                    "A hostname alias for the same local API must not silently fall back to simulated assets.");
                type.GetMethod("RestoreAfterPlay", flags).Invoke(null, null);
                Assert.That(Environment.GetEnvironmentVariable(Variables[0]), Is.EqualTo("http://localhost:7728"));
            }
            finally
            {
                type.GetMethod("RestoreAfterPlay", flags).Invoke(null, null);
                for (int i = 0; i < Variables.Length; i++) Environment.SetEnvironmentVariable(Variables[i], before[i]);
                EditorSceneManager.playModeStartScene = scene;
            }
        }

        private bool Invoke(bool batch, string endpoint, string profile, string skip, Func<bool> ready, Func<bool> start)
        {
            Assert.That(ensure, Is.Not.Null, "After reboot, ordinary Play must recover its owned local services before selecting the signed profile.");
            return (bool)ensure.Invoke(null, new object[] { batch, endpoint, profile, skip, ready, start });
        }
    }
}
#endif
