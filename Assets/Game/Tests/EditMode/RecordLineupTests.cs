using System.Linq;
using AstralOath.Client.Arena;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class RecordLineupTests
    {
        private static JObject Detail()
        {
            return JObject.FromObject(new
            {
                record = new { mode = "arena" },
                configuration = new
                {
                    formation = new
                    {
                        hostPicks = new[] { "a3", "a5", "a1", "a2", "a4" }, hostBannedHeroId = "a5",
                        guestPicks = new[] { "b2", "b3", "b1", "b5", "b4" }, guestBannedHeroId = "b5"
                    }
                },
                result = new
                {
                    units = Enumerable.Range(1, 4).Reverse().SelectMany(position => new[] { 0, 1 }.Select(side => new
                    {
                        slot = new { side, position },
                        definitionId = (side == 0 ? "a" : "b") + position,
                        contribution = new { damage = 100 * side + position }
                    })).ToArray()
                }
            });
        }

        [Test]
        public void FinalBanStaysInPickOrderAndOnlyCombatantsCarryResultStatistics()
        {
            var detail = Detail();
            var before = detail.DeepClone();
            var host = RecordLineup.Read(detail, 0);
            var guest = RecordLineup.Read(detail, 1);
            Assert.That(host.Select(s => s.HeroId), Is.EqualTo(new[] { "a3", "a5", "a1", "a2", "a4" }));
            Assert.That(guest.Select(s => s.HeroId), Is.EqualTo(new[] { "b2", "b3", "b1", "b5", "b4" }));
            Assert.That(host.Single(s => s.Banned).HeroId, Is.EqualTo("a5"));
            Assert.That(guest.Single(s => s.Banned).HeroId, Is.EqualTo("b5"));
            Assert.That(host[1].Unit, Is.Null);
            Assert.That(guest[3].Unit, Is.Null);
            Assert.That((int)host[0].Unit["contribution"]["damage"], Is.EqualTo(3));
            Assert.That((int)guest[2].Unit["contribution"]["damage"], Is.EqualTo(101));
            Assert.That(JToken.DeepEquals(before, detail), Is.True, "Reading details must not alter replay input.");
        }

        [Test]
        public void TowerCompactsBothTeamsWithoutLosingTheirOriginalSlots()
        {
            var detail = Detail();
            detail["record"]["mode"] = "tower";
            var team = RecordLineup.Read(detail, 1);
            Assert.That(team.Select(s => s.HeroId), Is.EqualTo(new[] { "b1", "b2", "b3", "b4", null }));
            Assert.That(team[4].Unit, Is.Null);
            Assert.That(team.Any(s => s.Banned), Is.False);
            detail["result"]["units"][3].Remove();
            detail["result"]["units"][5].Remove();
            var original = detail.DeepClone();
            var attackers = RecordLineup.Read(detail, 0);
            Assert.That(attackers.Select(s => s.HeroId), Is.EqualTo(new[] { "a2", "a3", "a4", null, null }));
            Assert.That((int)attackers[0].Unit["slot"]["position"], Is.EqualTo(2));
            var defenders = RecordLineup.Read(detail, 1);
            Assert.That(defenders.Select(s => s.HeroId), Is.EqualTo(new[] { "b1", "b2", "b4", null, null }));
            Assert.That((int)defenders[2].Unit["slot"]["position"], Is.EqualTo(4));
            Assert.That(JToken.DeepEquals(original, detail), Is.True);
        }

        [Test]
        public void PrebansBelongToTheSelectingSeatAndFirstPickIsNeverGuessed()
        {
            var detail = Detail();
            var formation = (JObject)detail["configuration"]["formation"];
            Assert.That(RecordLineup.Prebans(detail, 0), Is.Empty);
            Assert.That(RecordLineup.FirstPick(detail), Is.Null);
            formation["guestPrebans"] = new JArray("p2", "p3", "p4");
            formation["hostPrebans"] = new JArray("p1", "p2");
            formation["firstPick"] = "guest";
            Assert.That(RecordLineup.Prebans(detail, 0), Is.EqualTo(new[] { "p1", "p2" }));
            Assert.That(RecordLineup.Prebans(detail, 1), Is.EqualTo(new[] { "p2", "p3", "p4" }));
            Assert.That(RecordLineup.FirstPick(detail), Is.EqualTo(1));
            formation["firstPick"] = "host";
            Assert.That(RecordLineup.FirstPick(detail), Is.EqualTo(0));
            detail["record"]["mode"] = "tower";
            Assert.That(RecordLineup.FirstPick(detail), Is.Null);
            Assert.That(RecordLineup.Prebans(detail, 0), Is.Empty);
        }

        [Test]
        public void DraftUsesFrozenCombatLevelsAndCatalogGradesEvenForTheBannedPick()
        {
            var detail = Detail();
            detail["configuration"]["catalog"] = JObject.FromObject(new
            {
                heroes = new[] { new { id = "a5", level = 45, stars = 5, awakenings = 2 },
                                 new { id = "a3", level = 60, stars = 6, awakenings = 5 } }
            });
            detail["result"]["units"][2]["level"] = 53;
            var host = RecordLineup.Read(detail, 0);
            Assert.That(host[0].Level, Is.EqualTo(53));
            Assert.That(host[0].Stars, Is.EqualTo(6));
            Assert.That(host[0].Awakenings, Is.EqualTo(5));
            Assert.That(host[1].Level, Is.EqualTo(45));
            Assert.That(host[1].Stars, Is.EqualTo(5));
            Assert.That(host[1].Awakenings, Is.EqualTo(2));
        }

        [Test]
        public void TowerGradesFollowTheActualOwnedInstanceSlotAndDefenderOrder()
        {
            var detail = Detail();
            detail["record"]["mode"] = "tower";
            detail["result"]["units"][0]["definitionId"] = "a1";
            detail["configuration"]["formation"] = JObject.FromObject(new
            {
                allies = new[] { new { slot = 4, heroId = "a1", stars = 5, awakenings = 3 },
                                 new { slot = 1, heroId = "a1", stars = 6, awakenings = 6 } },
                defense = new { defenders = new[] { new { heroId = "b1", stars = 4, awakenings = 1 } } }
            });
            var attackers = RecordLineup.Read(detail, 0);
            var defenders = RecordLineup.Read(detail, 1);
            Assert.That(attackers[0].Stars, Is.EqualTo(6));
            Assert.That(attackers[3].Stars, Is.EqualTo(5));
            Assert.That(attackers[3].Awakenings, Is.EqualTo(3));
            Assert.That(defenders[0].Stars, Is.EqualTo(4));
            Assert.That(defenders[0].Awakenings, Is.EqualTo(1));
            Assert.That(defenders[4].Stars, Is.Zero);
        }

        [Test]
        public void MissingOrContradictoryDraftNeverCreatesAFictitiousBan()
        {
            var detail = Detail();
            var formation = (JObject)detail["configuration"]["formation"];
            formation["hostBannedHeroId"] = "a3"; // actually fought
            CheckHost();
            formation["hostBannedHeroId"] = "a5";
            formation["hostPicks"][0] = "a4"; // duplicate pick
            CheckHost();
            formation.Remove("hostPicks");
            formation.Remove("hostBannedHeroId");
            CheckHost();
            Assert.That(RecordLineup.Read(detail, 1)[3].Banned, Is.True);
            ((JObject)detail["configuration"]).Remove("formation");
            CheckHost();

            void CheckHost()
            {
                var slots = RecordLineup.Read(detail, 0);
                Assert.That(slots.Select(s => s.HeroId), Is.EqualTo(new[] { "a1", "a2", "a3", "a4", null }));
                Assert.That(slots.Any(s => s.Banned), Is.False);
            }
        }
    }
}
