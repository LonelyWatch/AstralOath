#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class AccountLiveTests
    {
        private Scene scene;
        [UnityTest, Timeout(120000)]
        public IEnumerator ProvisionedAccountUsesLoginRealmAndNewestGmHero()
        {
            string path = Environment.GetEnvironmentVariable("ASTRAL_ACCOUNT_QA_CREDENTIALS");
            if (string.IsNullOrWhiteSpace(path)) Assert.Ignore("Explicit private local QA credentials are required.");
            var settings = JObject.Parse(File.ReadAllText(path));
            var account = settings["accounts"].Single(row => (string)row["username"] == "demo02");
            string endpoint = Environment.GetEnvironmentVariable("ASTRAL_FOUNDATION_URL");
            string skip = Environment.GetEnvironmentVariable("ASTRAL_TEST_SKIP_ENTRY");
            string content = Environment.GetEnvironmentVariable("ASTRAL_EDITOR_CONTENT");
            try
            {
                Environment.SetEnvironmentVariable("ASTRAL_FOUNDATION_URL", (string)settings["baseUrl"]);
                Environment.SetEnvironmentVariable("ASTRAL_TEST_SKIP_ENTRY", null);
                Environment.SetEnvironmentVariable("ASTRAL_EDITOR_CONTENT", null);
                scene = AstralOath.Editor.NameScenes.LoadSceneInPlayMode(
                    "Assets/Game/Modules/Home/Scenes/GameHome.unity", new LoadSceneParameters(LoadSceneMode.Additive));
                T Find<T>(string name) where T : Component => scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<T>(true))
                    .FirstOrDefault(value => value.gameObject.activeInHierarchy &&
                        (value.name == AstralOath.Client.Core.NodeLabel.Format(name) ||
                         value.name == AstralOath.Client.Core.NodeLabel.Format(name + "(Clone)")));
                yield return Wait(() => Find<Button>("Login"), "Login entry");
                Find<Button>("Login").onClick.Invoke();
                yield return Wait(() => Find<Button>("Submit account form"), "Account form");
                var inputs = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<TMP_InputField>()).ToArray();
                inputs.Single(field => field.contentType == TMP_InputField.ContentType.Password).text = (string)account["password"];
                inputs.Single(field => field.contentType != TMP_InputField.ContentType.Password).text = (string)account["username"];
                yield return Capture(Find<Button>("Submit account form"), "Login");
                Find<Button>("Submit account form").onClick.Invoke();
                yield return Wait(() => Find<Button>("Select realm"), "Authenticated realm selection");
                Assert.That(Find<BindingMap>("HomeWindow"), Is.Null);
                yield return Capture(Find<Button>("Select realm"), "Realm");
                Find<Button>("Select realm").onClick.Invoke();
                yield return Wait(() => Find<Button>("Tap to start"), "Account ready prompt");
                Assert.That(Find<BindingMap>("HomeWindow"), Is.Null);
                yield return Capture(Find<Button>("Tap to start"), "Ready");
                Find<Button>("Tap to start").onClick.Invoke();
                yield return Wait(() => Find<BindingMap>("HomeWindow"), "Real account Home");
                yield return Wait(() => Find<BindingMap>("DevelopmentGmWindow"), "Current GM resource");
                var gm = Find<BindingMap>("DevelopmentGmWindow");
                gm.Require<GameButton>("entry").onClick.Invoke();
                yield return Wait(() => gm.Require<GameObject>("panel").activeInHierarchy, "GM open");
                yield return Wait(() => gm.Require<GameObject>("panel").GetComponentsInParent<CanvasGroup>(true)
                    .All(group => !group.isActiveAndEnabled || group.alpha >= .99f), "GM fade completed");
                gm.Require<GameButton>("inventory").onClick.Invoke();
                gm.Require<GameButton>("hero").onClick.Invoke();
                gm.Require<TMP_InputField>("filter").text = "c4003";
                yield return Wait(() => gm.Require<ScrollRect>("items").content
                    .GetComponentsInChildren<GameText>().Any(text => text.text.Contains("c4003")), "Newest hero row");
                yield return Capture(gm.Require<GameButton>("close"), "NewestHero");
                gm.Require<GameButton>("close").onClick.Invoke();
            }
            finally
            {
                Environment.SetEnvironmentVariable("ASTRAL_FOUNDATION_URL", endpoint);
                Environment.SetEnvironmentVariable("ASTRAL_TEST_SKIP_ENTRY", skip);
                Environment.SetEnvironmentVariable("ASTRAL_EDITOR_CONTENT", content);
            }
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            var sdk = Type.GetType("YooAsset.YooAssets, YooAsset", true);
            float until = Time.realtimeSinceStartup + 20;
            while ((bool)sdk.GetProperty("Initialized").GetValue(null) && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.That((bool)sdk.GetProperty("Initialized").GetValue(null), Is.False,
                "The live fixture must release its own content before the next scene test.");
        }

        private static IEnumerator Capture(Component value, string name) => MailPresentationTests.Frame(
            value.GetComponentInParent<Canvas>().rootCanvas.gameObject, name, 2464, 1200, "ASTRAL_ACCOUNT_CAPTURE_DIR");

        private static IEnumerator Wait(Func<bool> predicate, string label)
        {
            float until = Time.realtimeSinceStartup + 40;
            while (!predicate() && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(predicate(), Is.True, label);
        }
    }
}
#endif
