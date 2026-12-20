using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleIntrinsicShareTests
{
    [Theory]
    [InlineData("none", 2, 0, 2300)]
    [InlineData("none", 2, 1, 3000)]
    [InlineData("recipient_back_row", 4, 1, 3000)]
    [InlineData("recipient_back_row", 2, 1, 0)]
    public void ShareUsesTheRecipientsPositionAndTheHoldersRank(string condition, int position, int rank, int bp)
    {
        var result = Hit(position, condition, rank);
        AssertSplit(result, "ward", "holder", bp);
    }

    [Theory]
    [InlineData(1800, "holder", 3000)]
    [InlineData(3900, "second", 3900)]
    public void OnlyTheStrongestEligibleAllyShares(int otherBp, string winner, int bp)
    {
        var result = Hit(rank: 1, competitor: otherBp);
        AssertSplit(result, "ward", winner, bp);
        Assert.Equal(0, Lost(result, winner == "holder" ? "second" : "holder"));
    }

    [Fact]
    public void AnIneligibleStrongerHolderDoesNotSuppressAnotherShare()
    {
        var result = Hit(position: 2, condition: "recipient_back_row", rank: 1, competitor: 1300);
        AssertSplit(result, "ward", "second", 1300);
    }

    [Fact]
    public void ADefeatedHolderCannotShare()
    {
        var result = Hit(dead: true);
        Assert.Equal(0, Lost(result, "holder"));
        Assert.True(Lost(result, "ward") > 0);
    }

    [Fact]
    public void SelfInflictedDamageIsNotTransferredToAnAlly()
    {
        var result = Hit(self: true);
        Assert.True(Lost(result, "actor") > 0);
        Assert.Equal(0, Lost(result, "opposing-holder"));
    }

    [Theory]
    [InlineData("Invincible")]
    [InlineData("SkillNullifier")]
    public void AProtectedRecipientDoesNotTransferZeroDamage(string status)
    {
        var result = Hit(protection: status);
        Assert.Equal(0, Lost(result, "ward"));
        Assert.Equal(0, Lost(result, "holder"));
    }

    [Fact]
    public void TransferredDamageUsesTheHoldersBarrier()
    {
        var result = Hit(holderShield: true);
        Assert.Equal(0, Lost(result, "holder"));
        var absorbed = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.BarrierAbsorbed && e.TargetId == "holder");
        Assert.Equal(Portion(absorbed.Amount + Lost(result, "ward"), 2300), absorbed.Amount);
    }

    [Theory]
    [InlineData(1800, "holder", 2300)]
    [InlineData(4100, "second", 4100)]
    public void EscortAndIntrinsicShareCompeteWithoutStacking(int escort, string winner, int expected)
    {
        var result = Hit(escort: escort);
        AssertSplit(result, "ward", winner, expected);
        Assert.Equal(0, Lost(result, winner == "holder" ? "second" : "holder"));
    }

    [Fact]
    public void LethalTransferReportsTheFullShareButStopsHealthAtZero()
    {
        var result = Hit(fragile: true);
        Assert.Equal(Lost(Hit(), "holder"), Lost(result, "holder"));
        Assert.Equal(0, result.Snapshot.GetUnit("holder").CurrentHealth);
        Assert.True(Lost(result, "ward") > 0);
    }

    private static void AssertSplit(BattleCommandResult result, string recipient, string holder, int bp)
    {
        int taken = Lost(result, recipient);
        int shared = Lost(result, holder);
        Assert.True(taken > 0);
        Assert.Equal(Portion(taken + shared, bp), shared);
        Assert.Equal(0, Lost(result, "opposing-holder"));
    }

    private static int Lost(BattleCommandResult result, string id) =>
        result.Events.Where(e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == id).Sum(e => e.Amount);

    private static int Portion(int damage, int bp) =>
        (int)Math.Round(damage * (decimal)bp / 10000, MidpointRounding.AwayFromZero);

    private static BattleCommandResult Hit(int position = 4, string condition = "none", int rank = 0,
        int competitor = 0, bool dead = false, bool self = false, string? protection = null, bool holderShield = false, int escort = 0, bool fragile = false)
    {
        const string attack = "fixture.share.hit";
        const string intrinsic = "fixture.share.intrinsic";
        var skills = new List<BattleCatalogData.SkillRow>();
        var effects = new List<BattleCatalogData.EffectRow>();
        void Add(string id, string target, string phase, string operation, int value = 0,
            string predicate = "none", string status = "none")
        {
            skills.Add(new() { id = id, slot = target == "passive" ? 2 : 1, target = target,
                attackRateBp = 10000, powerBp = 10000, soulBurnKind = "none",
                casterHealthBarrierBp = status == "Barrier" ? 10000 : null });
            effects.Add(new() { id = id + ".effect", skillId = id, order = 1, phase = phase, operation = operation,
                recipient = phase == "impact" && !self ? "targets" : "self",
                value = value, condition = predicate, chanceBp = 10000, turns = 3, status = status });
        }
        Add(attack, "one_enemy", "impact", "damage");
        Add(intrinsic, "passive", "passive", "passive_damage_share", 2300, condition);
        Add("rival", "passive", "passive", "passive_damage_share", competitor);
        Add("opposing", "passive", "passive", "passive_damage_share", 8900);
        var holderSkills = new List<string> { attack, intrinsic };
        var wardSkills = new List<string> { attack, "opposing" }; // The victim cannot share its own hit.
        if (protection != null)
        {
            Add("protection", "passive", "battle_start", "apply_status", 1, status: protection);
            wardSkills.Add("protection");
        }
        if (holderShield)
        {
            Add("shield", "passive", "battle_start", "apply_status", status: "Barrier");
            holderSkills.Add("shield");
        }
        BattleUnit Unit(string id, BattleSide side, int slot, IEnumerable<string> equipped, int speed = 1) =>
            BattleUnit.CreateMonster(id, new MonsterDefinition(id, id, BattleElement.Dark,
                new BattleUnitForm("normal", id, equipped)), new BattleSlot(side, slot), 60, MonsterRank.Normal,
                new BattleStats(500, 100000, 0, speed, 0));
        var holder = Unit("holder", BattleSide.Enemy, 1, holderSkills);
        if (dead) holder.ApplyDamage(holder.CurrentHealth);
        if (fragile) holder.ApplyDamage(holder.CurrentHealth - 1);
        var secondSkills = new List<string> { attack, "rival" };
        if (escort > 0)
        {
            Add("escort-opening", "passive", "battle_start", "apply_status", escort, status: "Escort");
            secondSkills.Add("escort-opening");
        }
        var units = new[] { Unit("actor", BattleSide.Ally, 1, [attack], 900),
            Unit("opposing-holder", BattleSide.Ally, 3, [attack, "opposing"]),
            Unit("ward", BattleSide.Enemy, position, wardSkills), holder,
            Unit("second", BattleSide.Enemy, 3, secondSkills) };
        var data = new BattleCatalogData { schemaVersion = 2, skills = skills.ToArray(), effects = effects.ToArray(),
            enhancements = [new() { skillId = intrinsic, step = 1, kind = "passive_stat_bp", value = 700 }] };
        var match = new BattleMatch("share-fixture", BattlePreviewFactory.RulesVersion, 17, new BattleFormation(units),
            new BattleSkillResolver(data, enhancementRank: (unit, skill) => unit == "holder" && skill == intrinsic ? rank : 0,
                randomDualChanceBp: 0), new BattleFlowRules(openingReadinessMaxBp: 0));
        var state = match.Snapshot;
        var result = match.Submit(new BattleSkillCommand(state.BattleId, state.RulesVersion,
            state.LastCommandSequence + 1, "attack", "actor", attack, "ward"));
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        return result;
    }
}
