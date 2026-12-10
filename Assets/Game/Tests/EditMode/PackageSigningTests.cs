using AstralOath.Editor;
using NUnit.Framework;
using System.Reflection;

namespace AstralOath.Client.Tests
{
    public sealed class PackageSigningTests
    {
        private static string Select(string[] args, string environment, string configured) =>
            (string)typeof(HotUpdateBuilder).Assembly.GetType("AstralOath.Editor.HotUpdateBuildSettings")
                .GetMethod("ResolveSigningKey", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { args, environment, configured });
        [TestCase("environment", "configured")]
        [TestCase(null, "configured")]
        public void ExternalSigningCannotFallBackToAnyStoredPrivateKey(string environment, string configured)
        {
            Assert.That(Select(
                new[] { "-astral-skip-signing" }, environment, configured), Is.EqualTo(""));
        }

        [Test]
        public void ExistingSigningSelectionIsRetainedWithoutTheExplicitSwitch()
        {
            Assert.That(Select(new string[0], "environment", "configured"), Is.EqualTo("environment"));
            Assert.That(Select(new string[0], null, "configured"), Is.EqualTo("configured"));
        }
    }
}
