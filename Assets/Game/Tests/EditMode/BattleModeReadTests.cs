using System;
using System.IO;
using System.Reflection;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class BattleModeReadTests
    {
        private static MethodInfo Reader()
        {
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleOnlineSession, AstralOath.Client.BattleScene", true);
            var method = type.GetMethod("ReadSnapshotMode", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "Install the existing strict helper baseline before measuring behavior RED.");
            return method;
        }
        private static BattleMode Read(JToken token, bool replay, uint rules) =>
            (BattleMode)Reader().Invoke(null, new object[] { token, replay, rules });

        [TestCase(1u)]
        [TestCase(20u)]
        [TestCase(21u)]
        public void MissingModeInOlderReplayKeepsLegacyPve(uint rules)
        {
            BattleMode actual = default;
            Assert.DoesNotThrow(() => actual = Read(null, true, rules),
                "Only legacy replay snapshots before mode introduction22 may lack the field.");
            Assert.That(actual, Is.EqualTo(BattleMode.Pve));
        }

        [TestCase(BattleMode.Pvp, true, 21u)]
        [TestCase(BattleMode.Pve, true, 21u)]
        [TestCase(BattleMode.Pvp, false, 22u)]
        [TestCase(BattleMode.Pve, false, 22u)]
        [TestCase(BattleMode.Pvp, true, 23u)]
        public void ExplicitValidModeAlwaysWinsAndAcceptsTheRealNumericWire(BattleMode mode, bool replay, uint rules)
        {
            Assert.That(Read(new JValue((int)mode), replay, rules), Is.EqualTo(mode));
            Assert.That(Read(new JValue(mode.ToString()), replay, rules), Is.EqualTo(mode));
        }

        [TestCase(false, 1u)]
        [TestCase(false, 21u)]
        [TestCase(false, 22u)]
        [TestCase(true, 22u)]
        [TestCase(true, 23u)]
        [TestCase(true, 99u)]
        public void MissingModeStillFailsForLiveOrAnyNewerReplay(bool replay, uint rules)
        {
            Reject(null, replay, rules);
        }

        [Test]
        public void ExplicitNullAndMalformedModeNeverUseTheLegacyFallback()
        {
            foreach (var token in new JToken[]
            {
                JValue.CreateNull(), new JValue(-1), new JValue(2), new JValue("invalid-mode"),
                new JObject(), new JArray(0), new JValue(true)
            })
                Reject(token, true, 21);
        }

        private static void Reject(JToken token, bool replay, uint rules)
        {
            var error = Assert.Throws<TargetInvocationException>(() => Read(token, replay, rules));
            Assert.That(error.InnerException, Is.TypeOf<InvalidDataException>());
        }
    }
}
