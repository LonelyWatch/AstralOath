using AstralOath.Shared.Battle;
using Xunit;
using Xunit.Abstractions;

public sealed class BattleBatch02TargetTests
{
    private readonly ITestOutputHelper output;
    public BattleBatch02TargetTests(ITestOutputHelper output) => this.output = output;

    [Theory]
    [InlineData("ally-1")] [InlineData("ally-2")]
    public void LivingPhantomAndColisRealTurnEndStealthBothAcceptSingleTargetCommands(string target)
    {
        {
            // Each attempt replays an independent real formation and the real skill command.
            // No hand-applied statuses, altered source rows, custom speed, or invented targeting priority.
            var match = BattlePreviewFactory.CreateOwnedDuel("phantom-stealth", 17,
                BattleBatch02Tests.Catalog(),
                new[] {
                    new BattleOwnedHero("c2033", 60, 6, 6, null, 0, null,
                        new Dictionary<string, int> { ["c2033.s2"] = 4 }),
                    new BattleOwnedHero("c2050", 60, 6, 6)
                },
                new[] { new BattleOwnedHero("c1006", 60, 6, 6) });
            Assert.Equal("ally-1", match.Snapshot.CurrentActorId);
            var coli = BattleBatch02Tests.Use(match, "c2033.s1", "enemy-1");
            Assert.Contains(coli.Events, e => e.Kind == BattleFlowEventKind.TurnEnded && e.SourceId == "ally-1");
            Assert.Contains(coli.Events, e => e.Kind == BattleFlowEventKind.StatusApplied &&
                e.TargetId == "ally-1" && e.Status?.Kind == BattleStatusKind.Stealth);
            var state = coli.Snapshot;
            Assert.True(state.GetUnit("ally-1").IsAlive);
            Assert.True(state.GetUnit("ally-2").IsAlive);
            Assert.True(state.GetUnit("enemy-1").IsAlive);
            Assert.NotNull(state.GetUnit("ally-1").GetStatus(BattleStatusKind.Stealth));
            Assert.NotNull(state.GetUnit("ally-2").GetStatus(BattleStatusKind.Phantom));
            Assert.Equal("enemy-1", state.CurrentActorId);
            Assert.DoesNotContain(state.GetUnit("enemy-1").Statuses,
                s => s.Kind == BattleStatusKind.Provoke || s.Kind == BattleStatusKind.Silence);
            Assert.Equal(0, state.GetUnit("enemy-1").GetCooldown("c1006.s1"));
            var result = match.Submit(new BattleSkillCommand(state.BattleId, state.RulesVersion,
                state.LastCommandSequence + 1, "single-target-probe", "enemy-1", "c1006.s1", target));
            output.WriteLine($"Kise S1 -> {target}: {result.Status}; Coli HP={state.GetUnit("ally-1").CurrentHealth}; Specter HP={state.GetUnit("ally-2").CurrentHealth}");
            Assert.Equal(BattleCommandStatus.Accepted,result.Status);
        }
        // User confirmed equal priority: each independently replayed command is legal.
    }

    [Theory]
    [InlineData("ally-1", BattleCommandStatus.InvalidAction)]
    [InlineData("ally-2", BattleCommandStatus.InvalidAction)]
    [InlineData("ally-3", BattleCommandStatus.Accepted)]
    public void RealUnprotectedAllyKeepsBothPhantomAndColiStealthProtected(string target, BattleCommandStatus expected)
    {
        var match=Owned(new[]{"c2033","c2050","c1001"});
        Assert.Equal("ally-1",match.Snapshot.CurrentActorId);
        BattleBatch02Tests.Use(match,"c2033.s1","enemy-1");
        Assert.Equal("enemy-1",match.Snapshot.CurrentActorId);
        Assert.NotNull(match.Snapshot.GetUnit("ally-1").GetStatus(BattleStatusKind.Stealth));
        Assert.NotNull(match.Snapshot.GetUnit("ally-2").GetStatus(BattleStatusKind.Phantom));
        Assert.Null(match.Snapshot.GetUnit("ally-3").GetStatus(BattleStatusKind.Stealth));
        Assert.Equal(expected,Probe(match,target).Status);
    }

    [Theory] [InlineData("c2050","ally-1")] [InlineData("c2050","ally-2")]
    [InlineData("c2033","ally-1")] [InlineData("c2033","ally-2")]
    public void EveryUnitIsSelectableWhenTheWholeRealTeamHasOneProtectionKind(string hero,string target)
    {
        var match=Owned(new[]{hero,hero});
        if(hero=="c2033")
            for(int n=0;n<2;n++)
            {
                Assert.StartsWith("ally-",match.Snapshot.CurrentActorId);
                BattleBatch02Tests.Use(match,"c2033.s1","enemy-1");
            }
        Assert.Equal("enemy-1",match.Snapshot.CurrentActorId);
        foreach(var unit in match.Snapshot.Units.Where(u=>u.Slot.Side==BattleSide.Ally))
            Assert.NotNull(unit.GetStatus(hero=="c2033"?BattleStatusKind.Stealth:BattleStatusKind.Phantom));
        Assert.Equal(BattleCommandStatus.Accepted,Probe(match,target).Status);
    }

    private static BattleMatch Owned(string[] heroes)=>BattlePreviewFactory.CreateOwnedDuel("protected-team",17,
        BattleBatch02Tests.Catalog(),heroes.Select(id=>new BattleOwnedHero(id,60,6,6,null,0,null,
            id=="c2033"?new Dictionary<string,int>{{"c2033.s2",4}}:null)).ToArray(),
        new[]{new BattleOwnedHero("c1006",60,6,6)});
    private static BattleCommandResult Probe(BattleMatch match,string target)
    {
        var s=match.Snapshot;
        return match.Submit(new BattleSkillCommand(s.BattleId,s.RulesVersion,s.LastCommandSequence+1,"probe",s.CurrentActorId,"c1006.s1",target));
    }
}