using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using AstralOath.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class PackageProfileTests
    {
        string root, editor;
        string Local => Path.Combine(root, "UserSettings/PackageLocal.json");
        [SetUp] public void SetUp()
        {
            root = Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/QuickPackage/ProfileTests/Test" + Guid.NewGuid().ToString("N").Substring(0, 8)));
            Directory.CreateDirectory(Path.Combine(root, "Tools/Content"));
            Directory.CreateDirectory(Path.Combine(root, "UserSettings"));
            Directory.CreateDirectory(Path.Combine(root, ".artifacts/TestKeys"));
            editor = Path.Combine(root, "Unity.exe");
            File.WriteAllText(editor, "fixture; never executed");
            File.WriteAllText(Path.Combine(root, ".artifacts/TestKeys/Private.key"), "fixture; not a real private key");
            File.WriteAllText(Path.Combine(root, ".artifacts/TestKeys/Public.json"), "{}");
            File.WriteAllText(Path.Combine(root, "Tools/Content/PackageExample.json"), Example().ToString());
        }
        static JObject TargetData(string name) => new JObject { ["ProjectName"] = name, ["BaselinePath"] = "", ["ManifestUrl"] = "https://content.astraloath.com/manifest.json", ["SignatureUrl"] = "https://content.astraloath.com/manifest.sig" };
        static JObject Example() => new JObject {
            ["Unity"] = "Unused.exe", ["AppVersion"] = "1.2.3", ["ContentVersion"] = 99L, ["AndroidVersionCode"] = 123,
            ["GameApiUrl"] = "https://api.astraloath.com:9443/", ["Development"] = false, ["DevelopmentHttp"] = false, ["SigningKey"] = ".artifacts/TestKeys/Private.key", ["ContentPublicKey"] = ".artifacts/TestKeys/Public.json",
            ["OutputRoot"] = ".artifacts/b", ["ReleaseRoot"] = ".artifacts/Releases", ["Windows"] = TargetData("UnityProfileWin"), ["AndroidAstc"] = TargetData("UnityProfileAstc"), ["AndroidEtc2"] = TargetData("UnityProfileEtc2") };
        PackageProfile Load() => PackageProfile.Load(root, editor);
        static void ErrorContains(string error, string text) { Assert.That(error, Is.Not.Null.And.Not.Empty); StringAssert.Contains(text, error); }
        void Mother(PackageProfile profile)
        {
            string directory = Path.Combine(root, ".artifacts/Mother"); Directory.CreateDirectory(directory);
            foreach (string file in new[] { "baseline.complete.json", "player-baseline.json", "package.complete.json", "PlayerInputs.json", "PlayerTrust.json" }) File.WriteAllText(Path.Combine(directory, file), "{}");
            Directory.CreateDirectory(Path.Combine(directory, "stripped-aot"));
            profile.Windows.BaselinePath = ".artifacts/Mother";
        }
        [Test] public void ExampleLoadsAllVersionsAndUsesTheCurrentEditor()
        {
            var profile = Load(); Assert.That(profile.AppVersion, Is.EqualTo("1.2.3")); Assert.That(profile.ContentVersion, Is.EqualTo(99));
            Assert.That(profile.AndroidVersionCode, Is.EqualTo(123)); Assert.That(profile.Unity, Is.EqualTo(editor)); Assert.That(profile.UiTexture, Is.EqualTo("Etc2"));
            Assert.That(profile.SigningKey, Is.EqualTo(".artifacts/TestKeys/Private.key")); Assert.That(profile.OutputRoot, Is.EqualTo(".artifacts/b"));
        }
        [Test] public void LocalProfileOverridesTheExampleWithoutChangingEditorIdentity()
        {
            JObject data = Example(); data["AppVersion"] = "9.8.7"; data["UiPlatform"] = "Both"; File.WriteAllText(Local, data.ToString());
            var profile = Load(); Assert.That(profile.AppVersion, Is.EqualTo("9.8.7")); Assert.That(profile.UiPlatform, Is.EqualTo("Both")); Assert.That(profile.Unity, Is.EqualTo(editor));
        }
        [Test] public void SaveCreatesOnlyLocalProfileAndRoundTripsSelections()
        {
            string example = File.ReadAllText(Path.Combine(root, "Tools/Content/PackageExample.json"));
            var profile = Load(); profile.UiPlatform = "Both"; profile.UiKind = "Hot"; profile.UiTexture = "Astc"; profile.Save(root);
            Assert.That(File.Exists(Local), Is.True); var saved = PackageProfile.Load(root, editor);
            Assert.That(saved.UiPlatform, Is.EqualTo("Both")); Assert.That(saved.UiKind, Is.EqualTo("Hot")); Assert.That(saved.UiTexture, Is.EqualTo("Astc"));
            Assert.That(File.ReadAllText(Path.Combine(root, "Tools/Content/PackageExample.json")), Is.EqualTo(example));
        }
        [Test] public void SavePreservesUnknownRootAndNestedKeys()
        {
            JObject data = Example(); data["FutureOption"] = 7; data["Windows"]["FutureTarget"] = "keep"; File.WriteAllText(Local, data.ToString());
            var profile = Load(); profile.Windows.ProjectName = "UnityChanged"; profile.Save(root); JObject saved = JObject.Parse(File.ReadAllText(Local));
            Assert.That((int)saved["FutureOption"], Is.EqualTo(7)); Assert.That((string)saved["Windows"]["FutureTarget"], Is.EqualTo("keep")); Assert.That((string)saved["Windows"]["ProjectName"], Is.EqualTo("UnityChanged"));
        }
        [Test] public void SaveRemembersOnlyNonsecretAndroidIdentity()
        {
            var profile = Load(); profile.AndroidKeystore = ".artifacts/TestKeys/Fixture.jks"; profile.AndroidAlias = "FixtureAlias"; profile.Save(root);
            Assert.That(File.Exists(Local), Is.True); var saved = PackageProfile.Load(root, editor);
            Assert.That(saved.AndroidKeystore, Is.EqualTo(".artifacts/TestKeys/Fixture.jks")); Assert.That(saved.AndroidAlias, Is.EqualTo("FixtureAlias"));
            Assert.That(JObject.Parse(File.ReadAllText(Local))["AndroidPassword"], Is.Null);
        }
        [TestCase("Windows", "Etc2", "UnityProfileWin")]
        [TestCase("Both", "Astc", "UnityProfileWin")]
        [TestCase("Android", "Astc", "UnityProfileAstc")]
        [TestCase("Android", "Etc2", "UnityProfileEtc2")]
        public void TargetSelectsTheRequestedMirror(string platform, string texture, string expected) => Assert.That(Load().Target(platform, texture).ProjectName, Is.EqualTo(expected));
        [Test] public void ValidFullNeedsOnlyFixtureFileExistenceAndDoesNotReadPrivateKey() => Assert.That(Load().Validate(root, "Both", "Full", "Etc2"), Is.Null);
        [Test] public void MissingSignerHasAnActionableChineseError()
        { var profile = Load(); profile.SigningKey = "Missing.key"; ErrorContains(profile.Validate(root, "Windows", "Full", "Etc2"), "签名"); }
        [Test] public void MissingPublicKeyIsRejected()
        { var profile = Load(); profile.ContentPublicKey = "Missing.json"; ErrorContains(profile.Validate(root, "Windows", "Full", "Etc2"), "公钥"); }
        [TestCase(0)] [TestCase(-1)] public void NonpositiveContentVersionIsRejected(long version)
        { var profile = Load(); profile.ContentVersion = version; ErrorContains(profile.Validate(root, "Windows", "Full", "Etc2"), "版本"); }
        [Test] public void AndroidFullRequiresPositiveVersionCode()
        { var profile = Load(); profile.AndroidVersionCode = 0; ErrorContains(profile.Validate(root, "Android", "Full", "Etc2"), "versionCode"); }
        [Test] public void InvalidApplicationVersionIsRejected()
        { var profile = Load(); profile.AppVersion = "bad"; ErrorContains(profile.Validate(root, "Windows", "Full", "Etc2"), "应用版本"); }
        // 检查正式强更及热更都拒绝不适合作为 API 根地址的输入。address 为配置值，返回 void，通过断言报告结果。
        [TestCase("")]
        [TestCase("api.astraloath.com")]
        [TestCase("http://api.astraloath.com")]
        [TestCase("https://localhost")]
        [TestCase("https://127.0.0.1:7728")]
        [TestCase("https://[::1]")]
        [TestCase("https://0.0.0.0")]
        [TestCase("https://[::]")]
        [TestCase("https://invalid")]
        [TestCase("https://api.invalid.")]
        [TestCase("https://user@api.astraloath.com")]
        [TestCase("https://api.astraloath.com/game")]
        [TestCase("https://api.astraloath.com/?v=1")]
        [TestCase("https://api.astraloath.com/#top")]
        public void ReleaseRequiresAnAbsoluteGameApiOrigin(string address)
        {
            var config = Example();
            config["GameApiUrl"] = address;
            File.WriteAllText(Local, config.ToString());
            var profile = Load();
            Mother(profile);
            foreach (var kind in new[] { "Full", "Hot" })
                ErrorContains(profile.Validate(root, "Windows", kind, "Etc2"), "游戏 API");
        }

        // 确认正式清单和签名均不能指向本机或示例地址。host 为待检查主机，返回 void，通过断言报告结果。
        [TestCase("localhost")]
        [TestCase("127.0.0.1")]
        [TestCase("[::]")]
        [TestCase("0.0.0.0")]
        [TestCase("content.invalid")]
        public void ReleaseRejectsLocalOrPlaceholderContent(string host)
        {
            var profile = Load();
            profile.Windows.ManifestUrl = $"https://{host}/manifest.json";
            ErrorContains(profile.Validate(root, "Windows", "Full", "Etc2"), "HTTPS");
            profile = Load();
            profile.Windows.SignatureUrl = $"https://{host}/manifest.sig";
            ErrorContains(profile.Validate(root, "Windows", "Full", "Etc2"), "HTTPS");
        }

        // 检查未填写 API 的旧开发配置依然可以构建。无参数，返回 void，通过断言报告结果。
        [Test]
        public void DevelopmentRetainsAnImplicitLocalServer()
        {
            var config = Example();
            config.Remove("GameApiUrl");
            config["Development"] = true;
            File.WriteAllText(Local, config.ToString());
            Assert.That(Load().Validate(root, "Windows", "Full", "Etc2"), Is.Null);
        }

        [Test] public void ProductionRejectsHttpEndpoints()
        { var profile = Load(); profile.Windows.ManifestUrl = "http://example.invalid/manifest.json"; ErrorContains(profile.Validate(root, "Windows", "Full", "Etc2"), "HTTPS"); }
        [Test] public void ExplicitDevelopmentAllowsLoopbackHttp()
        { var profile = Load(); profile.Development = profile.DevelopmentHttp = true; profile.Windows.ManifestUrl = "http://127.0.0.1:55000/manifest.json"; profile.Windows.SignatureUrl = "http://127.0.0.1:55000/manifest.sig"; Assert.That(profile.Validate(root, "Windows", "Full", "Etc2"), Is.Null); }
        [Test] public void DevelopmentStillRejectsPublicHttp()
        { var profile = Load(); profile.Development = profile.DevelopmentHttp = true; profile.Windows.ManifestUrl = "http://example.invalid/manifest.json"; ErrorContains(profile.Validate(root, "Windows", "Full", "Etc2"), "HTTPS"); }
        [Test] public void DevelopmentHttpNeedsDevelopment()
        { var profile = Load(); profile.DevelopmentHttp = true; ErrorContains(profile.Validate(root, "Windows", "Full", "Etc2"), "开发"); }
        [TestCase("PlayerInputs.json")] [TestCase("PlayerTrust.json")]
        public void HotRequiresTheCompleteMotherAndInputTrustRecords(string missing)
        { var profile = Load(); Mother(profile); File.Delete(Path.Combine(root, ".artifacts/Mother/" + missing)); ErrorContains(profile.Validate(root, "Windows", "Hot", "Etc2"), "母包"); }
        [Test] public void CompleteMotherPassesLightweightValidation()
        { var profile = Load(); Mother(profile); Assert.That(profile.Validate(root, "Windows", "Hot", "Etc2"), Is.Null); }
        [Test] public void BothRejectsTheSameMirror()
        { var profile = Load(); profile.AndroidEtc2.ProjectName = profile.Windows.ProjectName; ErrorContains(profile.Validate(root, "Both", "Full", "Etc2"), "独立"); }
        [Test] public void OutputCannotEscapeOwnedArtifacts()
        { var profile = Load(); profile.OutputRoot = "../Outside"; ErrorContains(profile.Validate(root, "Windows", "Full", "Etc2"), ".artifacts"); }
        [Test] public void PhysicalOutputMustRemainAscii()
        { var profile = Load(); profile.OutputRoot = ".artifacts/" + '\u4e2d'; ErrorContains(profile.Validate(root, "Windows", "Full", "Etc2"), "ASCII"); }
        [Test] public void ConfiguredAndroidKeystoreMustExist()
        { var profile = Load(); profile.AndroidKeystore = "Missing.jks"; ErrorContains(profile.Validate(root, "Android", "Full", "Etc2"), "密钥库"); }
        [Test] public void RelativeAndroidKeystoreResolvesFromTheRepository()
        { var profile = Load(); profile.AndroidKeystore = ".artifacts/TestKeys/Fixture.jks"; File.WriteAllText(Path.Combine(root, profile.AndroidKeystore), "fixture keystore; never used"); Assert.That(profile.Validate(root, "Android", "Full", "Etc2"), Is.Null); }
        [Test] public void AndroidKeystorePathMustRemainAscii()
        { var profile = Load(); profile.AndroidKeystore = ".artifacts/" + '\u4e2d' + ".jks"; ErrorContains(profile.Validate(root, "Android", "Full", "Etc2"), "ASCII"); }
        void PublishFiles(out string source, out string destination)
        {
            source = Path.Combine(root, "UserSettings/Staged.json"); destination = Path.Combine(root, "UserSettings/Published.json");
            File.WriteAllText(source, "new"); File.WriteAllText(destination, "old");
        }
        static void Publish(string source, string destination, Action<string, string> replace) =>
            typeof(PackageProfile).GetMethod("Publish", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { source, destination, replace });
        static void WindowsRetry()
        { if (Environment.OSVersion.Platform != PlatformID.Win32NT) Assert.Ignore("This retry is restricted to the confirmed Windows 1175 error."); }
        [Test] public void Confirmed1175RetriesTheUnchangedAtomicReplace()
        {
            WindowsRetry(); PublishFiles(out string source, out string destination); int calls = 0;
            Publish(source, destination, (s, d) => { if (++calls == 1) throw new IOException("controlled 1175", unchecked((int)0x80070497)); File.Replace(s, d, null); });
            Assert.That(calls, Is.GreaterThanOrEqualTo(2)); Assert.That(File.ReadAllText(destination), Is.EqualTo("new")); Assert.That(File.Exists(source), Is.False);
        }
        [Test] public void OtherIoErrorsAreRethrownWithoutRetryOrByteChanges()
        {
            PublishFiles(out string source, out string destination); int calls = 0; var error = new IOException("controlled sharing error", unchecked((int)0x80070020));
            var failure = Assert.Throws<TargetInvocationException>(() => Publish(source, destination, (s, d) => { calls++; throw error; }));
            Assert.That(failure.InnerException, Is.SameAs(error)); Assert.That(calls, Is.EqualTo(1));
            Assert.That(File.ReadAllText(source), Is.EqualTo("new")); Assert.That(File.ReadAllText(destination), Is.EqualTo("old"));
        }
        [TestCase(true)] [TestCase(false)] public void RetryRejectsAnExternalSourceOrDestinationWrite(bool changeSource)
        {
            WindowsRetry(); PublishFiles(out string source, out string destination); int calls = 0;
            var failure = Assert.Throws<TargetInvocationException>(() => Publish(source, destination, (s, d) => { calls++; File.WriteAllText(changeSource ? s : d, "external"); throw new IOException("controlled 1175", 1175); }));
            Assert.That(failure.InnerException, Is.TypeOf<InvalidDataException>()); Assert.That(calls, Is.EqualTo(1));
            Assert.That(File.ReadAllText(changeSource ? source : destination), Is.EqualTo("external"));
        }
        [Test] public void Persistent1175StopsWithinTheRetryBudgetWithOriginalFiles()
        {
            WindowsRetry(); PublishFiles(out string source, out string destination); int calls = 0; var error = new IOException("controlled persistent 1175", 1175); var elapsed = Stopwatch.StartNew();
            var failure = Assert.Throws<TargetInvocationException>(() => Publish(source, destination, (s, d) => { calls++; throw error; }));
            Assert.That(failure.InnerException, Is.SameAs(error)); Assert.That(calls, Is.GreaterThan(1)); Assert.That(elapsed.Elapsed.TotalSeconds, Is.LessThan(2));
            Assert.That(File.ReadAllText(source), Is.EqualTo("new")); Assert.That(File.ReadAllText(destination), Is.EqualTo("old"));
        }
    }
}
