using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AstralOath.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;

namespace AstralOath.Client.Tests
{
    public sealed class AndroidSigningTests
    {
        private bool custom;
        private string store, storePass, alias, aliasPass, fixture;

        [SetUp]
        public void Capture()
        {
            custom = PlayerSettings.Android.useCustomKeystore;
            store = FullStorePath();
            storePass = PlayerSettings.Android.keystorePass;
            alias = PlayerSettings.Android.keyaliasName;
            aliasPass = PlayerSettings.Android.keyaliasPass;
            string directory = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", ".artifacts/AndroidSigning"));
            Directory.CreateDirectory(directory);
            fixture = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".keystore");
            File.WriteAllText(fixture, "Signing scope fixture; not an Android certificate.");
        }

        [TearDown]
        public void Restore()
        {
            PlayerSettings.Android.useCustomKeystore = custom;
            PlayerSettings.Android.keystoreName = store;
            PlayerSettings.Android.keystorePass = storePass;
            PlayerSettings.Android.keyaliasName = alias;
            PlayerSettings.Android.keyaliasPass = aliasPass;
            if (fixture != null && File.Exists(fixture)) File.Delete(fixture);
        }

        [Test]
        public void ProductionRequiresExplicitSigningIdentity()
        {
            Assert.Throws<BuildFailedException>(() => AndroidSigning.Apply(false, _ => null));
            AssertOriginal();
        }

        [TestCase("ASTRAL_ANDROID_KEYSTORE")]
        [TestCase("ASTRAL_ANDROID_ALIAS")]
        [TestCase("ASTRAL_ANDROID_STORE_PASS")]
        [TestCase("ASTRAL_ANDROID_ALIAS_PASS")]
        public void PartialIdentityIsRejectedEvenForDevelopment(string missing)
        {
            var values = Identity();
            values.Remove(missing);
            var exception = Assert.Throws<BuildFailedException>(() =>
                AndroidSigning.Apply(true, name => values.TryGetValue(name, out var value) ? value : null));
            Assert.That(exception.Message, Does.Not.Contain("store-test-secret"));
            Assert.That(exception.Message, Does.Not.Contain("alias-test-secret"));
            AssertOriginal();
        }

        [Test]
        public void MissingKeystoreIsRejectedBeforeMutatingSettings()
        {
            var values = Identity();
            values["ASTRAL_ANDROID_KEYSTORE"] = fixture + ".missing";
            Assert.Throws<BuildFailedException>(() => AndroidSigning.Apply(false, name => values[name]));
            AssertOriginal();
        }

        [Test]
        public void DevelopmentWithoutIdentityUsesDebugAndRestoresEverySetting()
        {
            PlayerSettings.Android.useCustomKeystore = true;
            try
            {
                using (AndroidSigning.Apply(true, _ => null))
                    Assert.That(PlayerSettings.Android.useCustomKeystore, Is.False);
                Assert.That(PlayerSettings.Android.useCustomKeystore, Is.True);
                AssertCredentials(store, storePass, alias, aliasPass);
            }
            finally { PlayerSettings.Android.useCustomKeystore = custom; }
            AssertOriginal();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CompleteIdentityIsAppliedAndRestoredAfterFailure(bool development)
        {
            var values = Identity();
            Assert.Throws<InvalidOperationException>(() =>
            {
                using (AndroidSigning.Apply(development, name => values[name]))
                {
                    Assert.That(PlayerSettings.Android.useCustomKeystore, Is.True);
                    AssertCredentials(fixture, "store-test-secret", "signing-test", "alias-test-secret");
                    throw new InvalidOperationException("controlled build failure");
                }
            });
            AssertOriginal();
        }

        [Test]
        public void RelativeKeystoreSnapshotPreservesTheNativeAbsoluteIdentity()
        {
            PlayerSettings.Android.keystoreName = fixture;
            Assert.That(Path.IsPathRooted(PlayerSettings.Android.keystoreName), Is.False,
                "The fixture must exercise Unity's normalized project-relative getter.");
            string expected = FullStorePath();
            using (var scope = AndroidSigning.Apply(true, _ => null))
            {
                string captured = (string)typeof(AndroidSigning).GetField("store", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(scope);
                Assert.That(Path.IsPathRooted(captured), Is.True,
                    "A raw relative getter cannot identify the original project/dedicated keystore root.");
                Assert.That(captured, Is.EqualTo(expected));
            }
            Assert.That(FullStorePath(), Is.EqualTo(expected));
        }

        private Dictionary<string, string> Identity() => new Dictionary<string, string>
        {
            ["ASTRAL_ANDROID_KEYSTORE"] = fixture,
            ["ASTRAL_ANDROID_ALIAS"] = "signing-test",
            ["ASTRAL_ANDROID_STORE_PASS"] = "store-test-secret",
            ["ASTRAL_ANDROID_ALIAS_PASS"] = "alias-test-secret"
        };

        private void AssertOriginal()
        {
            Assert.That(PlayerSettings.Android.useCustomKeystore, Is.EqualTo(custom));
            AssertCredentials(store, storePass, alias, aliasPass);
        }

        private static void AssertCredentials(string expectedStore, string expectedStorePass,
            string expectedAlias, string expectedAliasPass)
        {
            Assert.That(FullStorePath(), Is.EqualTo(expectedStore));
            Assert.That(PlayerSettings.Android.keyaliasName, Is.EqualTo(expectedAlias));
            Assert.That(string.Equals(PlayerSettings.Android.keystorePass, expectedStorePass, StringComparison.Ordinal), Is.True,
                "Keystore password differs; values are deliberately omitted.");
            Assert.That(string.Equals(PlayerSettings.Android.keyaliasPass, expectedAliasPass, StringComparison.Ordinal), Is.True,
                "Alias password differs; values are deliberately omitted.");
        }

        private static string FullStorePath()
        {
            if (string.IsNullOrEmpty(PlayerSettings.Android.keystoreName)) return PlayerSettings.Android.keystoreName;
            var method = typeof(PlayerSettings.Android).GetMethod("GetAndroidKeystoreFullPath",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "The pinned Unity editor must expose its native keystore path resolver.");
            return Path.GetFullPath((string)method.Invoke(null, null));
        }
    }
}
