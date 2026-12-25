using System;
using System.Collections;
using System.IO;
using System.Reflection;
using AstralOath.Editor;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class PackageWindowTests
    {
        private string root, previousRoot;
        private PackageWindow window;
        private const BindingFlags Fields = BindingFlags.NonPublic | BindingFlags.Instance;
        [SetUp]
        public void Setup()
        {
            root = Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/PackageWindowTests/Test" + Guid.NewGuid().ToString("N").Substring(0, 8)));
            Directory.CreateDirectory(Path.Combine(root, "Tools/Content"));
            Directory.CreateDirectory(Path.Combine(root, ".artifacts/Keys"));
            File.WriteAllText(Path.Combine(root, ".artifacts/Keys/Private.key"), "fixture; never signed");
            File.WriteAllText(Path.Combine(root, ".artifacts/Keys/Public.json"), "{}");
            var profile = new PackageProfile {
                Unity = EditorApplication.applicationPath, GameApiUrl = "https://api.astraloath.com/", AppVersion = "1.2.3", ContentVersion = 90, AndroidVersionCode = 1,
                SigningKey = ".artifacts/Keys/Private.key", ContentPublicKey = ".artifacts/Keys/Public.json",
                OutputRoot = ".artifacts/b", ReleaseRoot = ".artifacts/Releases",
                Windows = Target("UnityWindowWin"), AndroidAstc = Target("UnityWindowAstc"), AndroidEtc2 = Target("UnityWindowEtc2")
            };
            File.WriteAllText(Path.Combine(root, "Tools/Content/PackageExample.json"), JsonConvert.SerializeObject(profile));
            profile.Save(root);
            previousRoot = Environment.GetEnvironmentVariable("ASTRAL_BUILD_TOOL_ROOT");
            Environment.SetEnvironmentVariable("ASTRAL_BUILD_TOOL_ROOT", root);
        }
        private static PackageProfile.TargetSettings Target(string name) => new PackageProfile.TargetSettings {
            ProjectName = name, ManifestUrl = "https://content.astraloath.com/manifest.json", SignatureUrl = "https://content.astraloath.com/manifest.sig"
        };
        private PackageProfile Profile => (PackageProfile)typeof(PackageWindow).GetField("profile", Fields).GetValue(window);
        private void Set(string name, object value) => typeof(PackageWindow).GetField(name, Fields).SetValue(window, value);
        private object Call(string name) => typeof(PackageWindow).GetMethod(name, Fields).Invoke(window, null);
        private void Open()
        {
            PackageWindow.Open(); window = EditorWindow.GetWindow<PackageWindow>();
            Assert.That(Profile, Is.Not.Null, "A real local profile must load in the actual Editor window.");
        }
        [TearDown]
        public void Restore()
        {
            if (window != null) window.Close();
            Environment.SetEnvironmentVariable("ASTRAL_BUILD_TOOL_ROOT", previousRoot);
        }
        [Test]
        public void BothToolsMenusOpenTheSameConfiguredWindow()
        {
            Assert.That(EditorApplication.ExecuteMenuItem("Tools/打包工具"), Is.True);
            window = EditorWindow.GetWindow<PackageWindow>();
            Assert.That(Profile, Is.Not.Null);
            int id = window.GetInstanceID();
            Assert.That(EditorApplication.ExecuteMenuItem("Tools/构建设置"), Is.True);
            Assert.That(EditorWindow.GetWindow<PackageWindow>().GetInstanceID(), Is.EqualTo(id));
        }
        [UnityTest]
        public IEnumerator ClosingRemembersParametersAndNeverSavesSessionPasswords()
        {
            Open();
            for (int cycle = 0; cycle < 6; cycle++)
            {
                Profile.UiPlatform = "Android"; Profile.UiKind = "Full"; Profile.UiTexture = "Astc";
                Profile.ContentVersion = 92 + cycle;
                Set("storePassword", "window-store-secret"); Set("aliasPassword", "window-alias-secret"); Set("dirty", true);
                window.Close(); window = null;
                yield return null; // Native window close dispatches OnDisable on the Editor loop.
                string json = File.ReadAllText(Path.Combine(root, "UserSettings/PackageLocal.json"));
                Assert.That(json, Does.Not.Contain("window-store-secret").And.Not.Contain("window-alias-secret"));
                Open();
                Assert.That(Profile.ContentVersion, Is.EqualTo(92 + cycle));
                Assert.That(Profile.UiTexture, Is.EqualTo("Astc"));
                Assert.That((string)typeof(PackageWindow).GetField("storePassword", Fields).GetValue(window), Is.EqualTo(""));
            }
        }
        [Test]
        public void MissingMotherStopsBeforeStartingAnyJob()
        {
            Open(); Profile.UiKind = "Hot";
            StringAssert.Contains("母包", (string)Call("InputError"));
            Call("BeginBuild");
            Assert.That(typeof(PackageWindow).GetField("job", Fields).GetValue(window), Is.Null);
        }
        // 检查正式构建在窗口内拦截空游戏地址。无参数，返回 void，通过断言确认不派发构建。
        [Test]
        public void MissingReleaseGameApiStopsBeforeLaunchingPowerShell()
        {
            Open();
            Profile.GameApiUrl = "";
            StringAssert.Contains("游戏 API", (string)Call("InputError"));
            Call("BeginBuild");
            Assert.That(typeof(PackageWindow).GetField("job", Fields).GetValue(window), Is.Null);
        }

        [Test]
        public void InvalidEndpointHasAnInlineActionableError()
        {
            Open(); Profile.Windows.ManifestUrl = "ftp://example.invalid/manifest.json";
            StringAssert.Contains("HTTPS", (string)Call("InputError"));
            Call("BeginBuild");
            Assert.That(typeof(PackageWindow).GetField("job", Fields).GetValue(window), Is.Null);
        }
        [Test]
        public void PartialManualApkSigningStopsBeforeLaunchingPowerShell()
        {
            Open(); Profile.UiPlatform = "Android"; Profile.AndroidAlias = "ConfiguredAlias";
            StringAssert.Contains("Keystore", (string)Call("InputError"));
            Call("BeginBuild");
            Assert.That(typeof(PackageWindow).GetField("job", Fields).GetValue(window), Is.Null);
        }
        [Test]
        public void SuccessfulJobWithUnreadableUpdatedConfigEndsCleanly()
        {
            Open();
            var job = (PackageJob)Activator.CreateInstance(typeof(PackageJob), true);
            typeof(PackageJob).GetProperty("ExitCode").SetValue(job, (int?)0);
            Set("job", job);
            File.WriteAllText(Path.Combine(root, "UserSettings/PackageLocal.json"), "invalid JSON fixture");
            Assert.DoesNotThrow(() => Call("Poll"));
            StringAssert.Contains("参数读取失败", (string)typeof(PackageWindow).GetField("status", Fields).GetValue(window));
            Assert.That(job.IsRunning, Is.False);
        }
    }
}
