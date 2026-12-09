using System;
using System.IO;
using System.Reflection;
using AstralOath.Client.FoundationDemo;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class ProbePathTests
    {
        string artifacts, input;
        static Type Probe => typeof(FoundationEntry).Assembly.GetType("AstralOath.Client.FoundationDemo.CloudReplayProbe", true);
        static object Call(string name, params object[] args)
        {
            var method = Probe.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, "Development paths must derive from explicit configuration, not a personal checkout.");
            return method.Invoke(null, args);
        }
        [SetUp] public void Before()
        {
            artifacts = Environment.GetEnvironmentVariable("ASTRAL_PROBE_ARTIFACTS");
            input = Environment.GetEnvironmentVariable("ASTRAL_CLOUD_REPLAY_INPUT");
            Environment.SetEnvironmentVariable("ASTRAL_PROBE_ARTIFACTS", null);
            Environment.SetEnvironmentVariable("ASTRAL_CLOUD_REPLAY_INPUT", null);
        }
        [TearDown] public void After()
        {
            Environment.SetEnvironmentVariable("ASTRAL_PROBE_ARTIFACTS", artifacts);
            Environment.SetEnvironmentVariable("ASTRAL_CLOUD_REPLAY_INPUT", input);
        }
        [Test] public void ExistingInputChoosesItsOwnWorkspace()
        {
            Environment.SetEnvironmentVariable("ASTRAL_CLOUD_REPLAY_INPUT", "D:/ProbeFixture/.artifacts/Dec9Replay/Live");
            Assert.That(Call("ArtifactBase"), Is.EqualTo(Path.GetFullPath("D:/ProbeFixture/.artifacts")));
        }
        [Test] public void ExplicitRootOverridesTheInputWorkspace()
        {
            Environment.SetEnvironmentVariable("ASTRAL_PROBE_ARTIFACTS", "D:/ProbeFixture/.artifacts");
            Environment.SetEnvironmentVariable("ASTRAL_CLOUD_REPLAY_INPUT", "D:/OtherFixture/.artifacts/Dec9Replay/Live");
            Assert.That(Call("ArtifactBase"), Is.EqualTo(Path.GetFullPath("D:/ProbeFixture/.artifacts")));
        }
        [Test] public void MissingConfigurationDoesNotGuessAPersonalPath() => Reject("ArtifactBase");
        [TestCase("D:/ProbeFixture/.artifacts/Dec9Delivery/Output")]
        [TestCase("D:/ProbeFixture/.artifacts/Dec9ReplayExtra/Output")]
        [TestCase("D:/ProbeFixture/.artifacts/Dec9Replay/../Dec9Delivery/Output")]
        [TestCase("D:/ProbeFixture/.artifacts/Dec9Replay/中文/Output")]
        public void InvalidOutputStaysOutsideTheProbeScope(string value)
        {
            Environment.SetEnvironmentVariable("ASTRAL_PROBE_ARTIFACTS", "D:/ProbeFixture/.artifacts");
            Reject("RequireArtifactPath", value);
        }
        [Test] public void ConfiguredWorkspaceAndShortPolicyCacheAreAccepted()
        {
            Environment.SetEnvironmentVariable("ASTRAL_PROBE_ARTIFACTS", "D:/ProbeFixture/.artifacts");
            Assert.That(Call("RequireArtifactPath", "D:/ProbeFixture/.artifacts/Dec9Replay/NewOutput"), Is.Not.Null);
            Assert.That(Call("RequireArtifactPath", "D:/AstralOathData/ProbeFixture"), Is.Not.Null);
        }
        static void Reject(string name, params object[] args)
        {
            var error = Assert.Throws<TargetInvocationException>(() => Call(name, args));
            Assert.That(error.InnerException, Is.TypeOf<InvalidDataException>());
        }
    }
}
