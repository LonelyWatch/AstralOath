#if UNITY_EDITOR
using System;
using System.Linq;
using AstralOath.Client.Dungeons;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class TeamFormationTests
    {
        [Test]
        public void RequestedSlotMovesAnotherCopyWithoutLeavingADuplicate()
        {
            var heroes = Heroes();
            var result = DungeonSelection.Assign(new[] { "ras-a", "merc", "", "" }, 4, "ras-b", heroes);
            Assert.That(result, Is.EqualTo(new[] { "", "merc", "", "ras-b" }));
            Assert.That(DungeonSelection.IsValid(result, heroes), Is.True);
        }

        [Test]
        public void ChoosingAnotherCopyRepairsAllOldCopiesWhilePreservingOtherSlots()
        {
            var heroes = Heroes();
            var result = DungeonSelection.Assign(new[] { "ras-a", "ras-c", "merc", "" }, 4, "ras-b", heroes);
            Assert.That(result, Is.EqualTo(new[] { "", "", "merc", "ras-b" }));
            Assert.That(DungeonSelection.IsValid(result, heroes), Is.True);
        }

        static DungeonHeroDto[] Heroes() => new[]
        {
            new DungeonHeroDto { instanceId="ras-a",templateId="c1001" },
            new DungeonHeroDto { instanceId="ras-b",templateId="c1001" },
            new DungeonHeroDto { instanceId="ras-c",templateId="c1001" },
            new DungeonHeroDto { instanceId="merc",templateId="c1005" }
        };
    }
}
#endif
