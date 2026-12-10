using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using AstralOath.Client.Bootstrap;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class LoginMemoryTests
    {
        private const string Account = "SyntheticLoginOnly";
        private const string Password = "Synthetic password!123 NoRealCredential";
        private string directory;
        private LoginMemory memory;
        [SetUp]
        public void Prepare()
        {
            directory = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath,
                "../.artifacts/LoginMemory/Case" + Guid.NewGuid().ToString("N"), "Record"));
            memory = new LoginMemory(directory, "https://synthetic.invalid/api/entry|test.application");
        }
        [Test]
        public void MissingRecordDoesNotCreateDirectoryOrReturnPartialCredentials()
        {
            Assert.That(memory.TryRead(out var account, out var password), Is.False);
            Assert.That(account, Is.Empty); Assert.That(password, Is.Empty);
            Assert.That(Directory.Exists(directory), Is.False);
        }
        [Test]
        public void WindowsDpapiRoundTripSurvivesANewStoreInstance()
        {
            memory.Save(Account, Password);
            var reopened = new LoginMemory(directory, "https://synthetic.invalid/api/entry|test.application");
            Assert.That(reopened.TryRead(out var account, out var password), Is.True);
            Assert.That(account, Is.EqualTo(Account)); Assert.That(password, Is.EqualTo(Password));
        }
        [TestCase("x")]
        [TestCase(" ")]
        [TestCase("  exact password with spaces  ")]
        public void ExistingLoginPasswordsDoNotAcquireRegistrationRules(string value)
        {
            memory.Save(Account, value);
            Assert.That(memory.TryRead(out _, out var password), Is.True);
            Assert.That(password, Is.EqualTo(value));
        }
        [Test]
        public void EveryOwnedFileContainsOnlyProtectedCredentialBytes()
        {
            memory.Save(Account, Password);
            foreach (string path in Directory.GetFiles(directory))
            {
                byte[] bytes = File.ReadAllBytes(path);
                Assert.That(Contains(bytes, Encoding.UTF8.GetBytes(Password)), Is.False, "A synthetic password must never occur on disk.");
                Assert.That(Contains(bytes, Encoding.UTF8.GetBytes(Account)), Is.False, "Account identity must also be protected.");
                Assert.That(Path.GetFileNameWithoutExtension(path), Does.Match("^[A-Z][A-Za-z0-9]{0,19}$"));
            }
        }
        [Test]
        public void TamperedCiphertextReturnsNoPartialCredential()
        {
            memory.Save(Account, Password);
            string path = Path.Combine(directory, "LoginRecord.bin");
            byte[] bytes = File.ReadAllBytes(path); bytes[bytes.Length / 2] ^= 64; File.WriteAllBytes(path, bytes);
            Assert.That(memory.TryRead(out var account, out var password), Is.False);
            Assert.That(account, Is.Empty); Assert.That(password, Is.Empty);
        }
        [Test]
        public void AnotherScopeCannotDecryptTheRecord()
        {
            memory.Save(Account, Password);
            var other = new LoginMemory(directory, "https://another.invalid/api/entry|test.application");
            Assert.That(other.TryRead(out var account, out var password), Is.False);
            Assert.That(account, Is.Empty); Assert.That(password, Is.Empty);
        }
        [Test]
        public void ASecondSuccessfulSaveAtomicallyReplacesTheRecord()
        {
            memory.Save(Account, Password); memory.Save("NextSyntheticLogin", "Next synthetic password");
            Assert.That(memory.TryRead(out var account, out var password), Is.True);
            Assert.That(account, Is.EqualTo("NextSyntheticLogin")); Assert.That(password, Is.EqualTo("Next synthetic password"));
            Assert.That(Directory.GetFiles(directory, "LoginTmp*.bin"), Is.Empty);
        }
        [Test]
        public void ARealWindowsSharingFailurePreservesThePreviousRecord()
        {
            memory.Save(Account, Password);
            string path = Path.Combine(directory, "LoginRecord.bin"); byte[] before = File.ReadAllBytes(path);
            using (var lease = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Throws<IOException>(() => memory.Save("ChangedSyntheticLogin", "Changed synthetic password"));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
            Assert.That(memory.TryRead(out var account, out var password), Is.True);
            Assert.That(account, Is.EqualTo(Account)); Assert.That(password, Is.EqualTo(Password));
            Assert.That(Directory.GetFiles(directory, "LoginTmp*.bin"), Is.Empty);
        }
        [Test]
        public void ForgetRemovesOnlyTheActiveRecord()
        {
            memory.Save(Account, Password); File.WriteAllText(Path.Combine(directory, "Other.bin"), "Unrelated synthetic data");
            memory.Forget(); memory.Forget();
            Assert.That(memory.TryRead(out var account, out var password), Is.False);
            Assert.That(account, Is.Empty); Assert.That(password, Is.Empty);
            Assert.That(File.Exists(Path.Combine(directory, "Other.bin")), Is.True);
        }
        [Test]
        public void ScopeIsRequired()
        {
            Assert.Throws<ArgumentException>(() => new LoginMemory(directory, ""));
        }
        [Test]
        public void InvalidCredentialLengthsDoNotOverwriteAnExistingRecord()
        {
            memory.Save(Account, Password);
            Assert.Throws<ArgumentException>(() => memory.Save(Account, new string('x', 129)));
            Assert.That(memory.TryRead(out var account, out var password), Is.True);
            Assert.That(account, Is.EqualTo(Account)); Assert.That(password, Is.EqualTo(Password));
        }
        [Test]
        public void CleanupPreservesAnUnownedOrChangedTemporaryFile()
        {
            memory.Save(Account, Password);
            byte[] original = File.ReadAllBytes(Path.Combine(directory, "LoginRecord.bin"));
            string path = Path.Combine(directory, "LoginTmpFixture.bin"); File.WriteAllBytes(path, original);
            var cleanup = typeof(LoginMemory).GetMethod("CleanupTemporary", BindingFlags.Instance | BindingFlags.NonPublic);
            cleanup.Invoke(memory, new object[] { path, original, false });
            Assert.That(File.Exists(path), Is.True, "A failed CreateNew must never authorize cleanup of an existing file.");
            byte[] changed = (byte[])original.Clone(); changed[changed.Length - 1] ^= 1; File.WriteAllBytes(path, changed);
            cleanup.Invoke(memory, new object[] { path, original, true });
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(changed), "Cleanup must recheck the bytes it owns.");
        }
        private static bool Contains(byte[] data, byte[] value) =>
            Enumerable.Range(0, Math.Max(0, data.Length - value.Length + 1)).Any(offset => value.Select((b, i) => data[offset + i] == b).All(equal => equal));
    }
}
